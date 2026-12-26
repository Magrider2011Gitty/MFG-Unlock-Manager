// MFG Probe – kleines ReShade-Add-on des MFG Unlock Managers (MIT-Lizenz)
//
// Läuft in jedem eingerichteten Spiel neben den anderen Add-ons mit und
//  1. schreibt einmal pro Sekunde den echten Zustand als JSON nach %TEMP%\MFGUnlockManager\probe\<pid>.json
//     (Grafik-API, Auflösung, Bildrate, Tiefenpuffer/MSAA, alle Effekt-Techniken mit Zustand),
//  2. liest Befehle des Tools aus <pid>.cmd (Einblendung anzeigen, Technik schalten),
//  3. zeichnet Einblendungen über das ReShade-Overlay (funktioniert auch im exklusiven Vollbild),
//  4. schaltet per Taste eine Technik (z. B. „DLSS 5 Feed“) – konfiguriert in ReShade.ini [MFGProbe].
//
// Es greift nicht in DLSS, NGX oder Spieldateien ein; es liest nur und zeigt an.

#define _CRT_SECURE_NO_WARNINGS
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#define ImTextureID ImU64
#include <imgui.h>
#include <reshade.hpp>

#include <windows.h>
#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <vector>

using namespace reshade::api;

extern "C" __declspec(dllexport) const char *NAME = "MFG Probe";
extern "C" __declspec(dllexport) const char *DESCRIPTION = "Status, Live-Einblendungen und Umschalttaste für den MFG Unlock Manager.";

static const char *PROBE_VERSION = "0.3.1";

// ------------------------------------------------------------------ Zustand
namespace
{
    std::mutex g_mutex;
    std::wstring g_dir;          // %TEMP%\MFGUnlockManager\probe
    std::wstring g_exe;          // Pfad der Spiel-EXE
    DWORD g_pid = 0;

    // Bildrate (render thread)
    using clock = std::chrono::steady_clock;
    clock::time_point g_last_present;
    clock::time_point g_window_start;
    uint32_t g_frames_in_window = 0;
    double g_worst_ms_in_window = 0.0;
    double g_fps = 0.0, g_worst_ms = 0.0;
    uint64_t g_total_frames = 0;
    clock::time_point g_last_write;

    // Tiefenpuffer (beliebiger Thread)
    std::atomic<uint32_t> g_depth_count{ 0 };
    std::atomic<uint32_t> g_depth_max_samples{ 0 };
    std::atomic<uint32_t> g_depth_msaa_count{ 0 };
    std::atomic<uint32_t> g_depth_clear_one{ 0 };    // Tiefe auf 1 gelöscht: fern = 1 (üblich)
    std::atomic<uint32_t> g_depth_clear_zero{ 0 };   // auf 0 gelöscht: fern = 0 (umgekehrte Tiefe)

    // Einblendung
    struct toast_t { std::string title, sub; ImU32 color = IM_COL32(118, 185, 0, 255); clock::time_point until; bool active = false; };
    toast_t g_toast;

    // Umschalttaste aus ReShade.ini
    uint32_t g_toggle_key = 0;
    bool g_toggle_ctrl = false, g_toggle_shift = false, g_toggle_alt = false;
    std::string g_toggle_tech;    // Teil des Technik-Namens, z. B. „DLSS5_Feed“
    bool g_show_fps = false;

    // Status-Einblendung (vom Tool gesetzt): bis zu 6 Zeilen, je Kennung eine
    struct status_line { std::string id, text; ImU32 color; };
    std::vector<status_line> g_status;
    bool g_show_status = true;
    int g_status_corner = 0;   // 0 oben links, 1 oben rechts, 2 unten links, 3 unten rechts

    // Letzter vollständiger Stand: beim Beenden sind Auflösung und Effektliste schon abgebaut
    std::string g_last_json;
}

static std::wstring widen(const std::string &s)
{
    if (s.empty()) return std::wstring();
    int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), &w[0], n);
    return w;
}

static std::string narrow(const std::wstring &w)
{
    if (w.empty()) return std::string();
    int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), nullptr, 0, nullptr, nullptr);
    std::string s(n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), &s[0], n, nullptr, nullptr);
    return s;
}

static std::string json_escape(const std::string &s)
{
    std::string r;
    r.reserve(s.size() + 8);
    for (char c : s)
    {
        switch (c)
        {
        case '"': r += "\\\""; break;
        case '\\': r += "\\\\"; break;
        case '\n': r += "\\n"; break;
        case '\r': r += "\\r"; break;
        case '\t': r += "\\t"; break;
        default:
            if ((unsigned char)c < 0x20) { char b[8]; std::snprintf(b, sizeof(b), "\\u%04x", c); r += b; }
            else r += c;
        }
    }
    return r;
}

static const char *api_name(device_api api)
{
    switch (api)
    {
    case device_api::d3d9: return "d3d9";
    case device_api::d3d10: return "d3d10";
    case device_api::d3d11: return "d3d11";
    case device_api::d3d12: return "d3d12";
    case device_api::opengl: return "opengl";
    case device_api::vulkan: return "vulkan";
    default: return "unknown";
    }
}

static void log_info(const std::string &msg) { reshade::log::message(reshade::log::level::info, msg.c_str()); }

// ------------------------------------------------------------------ Einblendung
static void show_toast(const std::string &title, const std::string &sub, ImU32 color, double seconds)
{
    std::lock_guard<std::mutex> lock(g_mutex);
    g_toast.title = title;
    g_toast.sub = sub;
    g_toast.color = color;
    g_toast.until = clock::now() + std::chrono::milliseconds((int)(seconds * 1000));
    g_toast.active = true;
}

static ImU32 parse_color(const std::string &hex)
{
    unsigned int v = 0;
    if (hex.size() == 6 && std::sscanf(hex.c_str(), "%06x", &v) == 1)
        return IM_COL32((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF, 255);
    return IM_COL32(118, 185, 0, 255);
}

static void set_status(const std::string &id, const std::string &text, ImU32 color)
{
    std::lock_guard<std::mutex> lock(g_mutex);
    for (size_t i = 0; i < g_status.size(); i++)
        if (g_status[i].id == id)
        {
            if (text.empty()) g_status.erase(g_status.begin() + i);
            else { g_status[i].text = text; g_status[i].color = color; }
            return;
        }
    if (!text.empty() && g_status.size() < 6) g_status.push_back(status_line{ id, text, color });
}

static void draw_status(ImDrawList *dl, const ImVec2 &ds, const std::vector<status_line> &lines, double fps)
{
    if (!g_show_status || lines.empty()) return;
    const float pad = 8.0f, dot = 7.0f, gap = 3.0f;
    char head[64];
    std::snprintf(head, sizeof(head), fps > 0.0 ? "MFG Unlock Manager  %.0f FPS" : "MFG Unlock Manager", fps);
    const ImVec2 hs = ImGui::CalcTextSize(head);
    float w = hs.x, h = hs.y + gap;
    for (const status_line &l : lines)
    {
        const ImVec2 s = ImGui::CalcTextSize(l.text.c_str());
        if (s.x + dot + 6.0f > w) w = s.x + dot + 6.0f;
        h += s.y + gap;
    }
    w += pad * 2.0f;
    h += pad * 2.0f - gap;
    const float x = (g_status_corner & 1) ? ds.x - w - 12.0f : 12.0f;
    const float y = (g_status_corner & 2) ? ds.y - h - 12.0f : 12.0f;
    dl->AddRectFilled(ImVec2(x, y), ImVec2(x + w, y + h), IM_COL32(12, 14, 16, 190), 6.0f);
    float cy = y + pad;
    dl->AddText(ImVec2(x + pad, cy), IM_COL32(160, 160, 160, 230), head);
    cy += hs.y + gap;
    for (const status_line &l : lines)
    {
        const ImVec2 s = ImGui::CalcTextSize(l.text.c_str());
        dl->AddRectFilled(ImVec2(x + pad, cy + (s.y - dot) * 0.5f), ImVec2(x + pad + dot, cy + (s.y + dot) * 0.5f), l.color, 2.0f);
        dl->AddText(ImVec2(x + pad + dot + 6.0f, cy), IM_COL32(235, 235, 235, 240), l.text.c_str());
        cy += s.y + gap;
    }
}

static void on_overlay(effect_runtime *)
{
    toast_t t;
    double fps;
    std::vector<status_line> lines;
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        t = g_toast;
        fps = g_fps;
        lines = g_status;
    }
    ImDrawList *dl = ImGui::GetForegroundDrawList();
    const ImVec2 ds = ImGui::GetIO().DisplaySize;
    draw_status(dl, ds, lines, fps);

    if (g_show_fps && fps > 0.0 && (lines.empty() || !g_show_status))
    {
        char b[32];
        std::snprintf(b, sizeof(b), "%.0f FPS", fps);
        dl->AddText(ImVec2(ds.x - ImGui::CalcTextSize(b).x - 12.0f, 8.0f), IM_COL32(230, 230, 230, 220), b);
    }

    if (!t.active) return;
    const auto now = clock::now();
    if (now >= t.until) return;
    const double left = std::chrono::duration<double>(t.until - now).count();
    const float alpha = left < 0.5 ? (float)(left / 0.5) : 1.0f;

    const float pad = 14.0f;
    const ImVec2 ts = ImGui::CalcTextSize(t.title.c_str());
    const ImVec2 ss = t.sub.empty() ? ImVec2(0, 0) : ImGui::CalcTextSize(t.sub.c_str());
    const float w = (ts.x > ss.x ? ts.x : ss.x) * 1.0f + pad * 2.0f + 6.0f;
    const float h = ts.y + (t.sub.empty() ? 0.0f : ss.y + 4.0f) + pad * 2.0f;
    const ImVec2 p0(ds.x - w - 24.0f, 48.0f), p1(ds.x - 24.0f, 48.0f + h);

    const ImU32 bg = IM_COL32(16, 18, 20, (int)(225 * alpha));
    const ImU32 accent = (t.color & 0x00FFFFFF) | ((ImU32)(255 * alpha) << 24);
    dl->AddRectFilled(p0, p1, bg, 8.0f);
    dl->AddRectFilled(p0, ImVec2(p0.x + 5.0f, p1.y), accent, 8.0f, ImDrawFlags_RoundCornersLeft);
    dl->AddText(ImVec2(p0.x + pad + 6.0f, p0.y + pad), accent, t.title.c_str());
    if (!t.sub.empty())
        dl->AddText(ImVec2(p0.x + pad + 6.0f, p0.y + pad + ts.y + 4.0f), IM_COL32(220, 220, 220, (int)(255 * alpha)), t.sub.c_str());
}

// ------------------------------------------------------------------ Techniken
struct tech_info { std::string name, effect; bool enabled; effect_technique handle; };

static std::vector<tech_info> list_techniques(effect_runtime *runtime)
{
    std::vector<tech_info> r;
    runtime->enumerate_techniques(nullptr, [&r](effect_runtime *rt, effect_technique tech) {
        tech_info i;
        char buf[256] = "";
        size_t size = sizeof(buf);
        rt->get_technique_name(tech, buf, &size);
        i.name = buf;
        char eff[256] = "";
        size = sizeof(eff);
        rt->get_technique_effect_name(tech, eff, &size);
        i.effect = eff;
        i.enabled = rt->get_technique_state(tech);
        i.handle = tech;
        r.push_back(i);
    });
    return r;
}

static bool contains_nocase(const std::string &hay, const std::string &needle)
{
    if (needle.empty()) return false;
    auto lower = [](std::string s) { for (auto &c : s) c = (char)tolower((unsigned char)c); return s; };
    return lower(hay).find(lower(needle)) != std::string::npos;
}

// Schaltet alle Techniken, deren „Name@Datei“ den Suchtext enthält (Restore-Varianten ausgenommen); Rückgabe: neuer Zustand, -1 = nichts gefunden
static int toggle_technique(effect_runtime *runtime, const std::string &pattern, int force /* -1 umschalten, 0 aus, 1 an */)
{
    std::vector<tech_info> techs = list_techniques(runtime);
    int state = -1;
    for (const tech_info &t : techs)
    {
        const std::string full = t.name + "@" + t.effect;
        if (!contains_nocase(full, pattern) || contains_nocase(t.name, "Restore") || contains_nocase(t.name, "_Debug")) continue;
        const bool on = force < 0 ? !t.enabled : force == 1;
        runtime->set_technique_state(t.handle, on);
        state = on ? 1 : 0;
    }
    return state;
}

// ------------------------------------------------------------------ Befehle vom Tool
static void process_commands(effect_runtime *runtime)
{
    const std::wstring cmd = g_dir + L"\\" + std::to_wstring(g_pid) + L".cmd";
    const std::wstring taken = cmd + L".work";
    if (GetFileAttributesW(cmd.c_str()) == INVALID_FILE_ATTRIBUTES) return;
    DeleteFileW(taken.c_str());
    if (!MoveFileW(cmd.c_str(), taken.c_str())) return;

    FILE *f = _wfopen(taken.c_str(), L"rb");
    if (f == nullptr) return;
    std::string all;
    char buf[1024];
    size_t n;
    while ((n = std::fread(buf, 1, sizeof(buf), f)) > 0) all.append(buf, n);
    std::fclose(f);
    DeleteFileW(taken.c_str());

    size_t pos = 0;
    while (pos < all.size())
    {
        size_t eol = all.find('\n', pos);
        std::string line = all.substr(pos, eol == std::string::npos ? std::string::npos : eol - pos);
        pos = eol == std::string::npos ? all.size() : eol + 1;
        if (!line.empty() && line.back() == '\r') line.pop_back();
        std::vector<std::string> p;
        size_t s = 0;
        for (;;)
        {
            size_t t = line.find('\t', s);
            p.push_back(line.substr(s, t == std::string::npos ? std::string::npos : t - s));
            if (t == std::string::npos) break;
            s = t + 1;
        }
        if (p.empty()) continue;
        if (p[0] == "toast" && p.size() >= 2)
            show_toast(p[1], p.size() > 2 ? p[2] : "", p.size() > 3 ? parse_color(p[3]) : IM_COL32(118, 185, 0, 255), p.size() > 4 ? std::atof(p[4].c_str()) : 3.0);
        else if (p[0] == "toggle" && p.size() >= 2)
            toggle_technique(runtime, p[1], -1);
        else if (p[0] == "set" && p.size() >= 3)
            toggle_technique(runtime, p[1], p[2] == "1" ? 1 : 0);
        else if (p[0] == "fps" && p.size() >= 2)
            g_show_fps = p[1] == "1";
        else if (p[0] == "status" && p.size() >= 3)
            set_status(p[1], p[2], p.size() > 3 ? parse_color(p[3]) : IM_COL32(118, 185, 0, 255));
        else if (p[0] == "status_clear")
        {
            std::lock_guard<std::mutex> lock(g_mutex);
            g_status.clear();
        }
        else if (p[0] == "status_show" && p.size() >= 2)
            g_show_status = p[1] == "1";
        else if (p[0] == "status_corner" && p.size() >= 2)
            g_status_corner = std::atoi(p[1].c_str()) & 3;
    }
}

// ------------------------------------------------------------------ Status-Datei
static void write_file(const std::string &j)
{
    CreateDirectoryW(g_dir.c_str(), nullptr);
    const std::wstring file = g_dir + L"\\" + std::to_wstring(g_pid) + L".json";
    const std::wstring tmp = file + L".tmp";
    FILE *f = _wfopen(tmp.c_str(), L"wb");
    if (f == nullptr) return;
    std::fwrite(j.data(), 1, j.size(), f);
    std::fclose(f);
    MoveFileExW(tmp.c_str(), file.c_str(), MOVEFILE_REPLACE_EXISTING);
}

static void write_status(effect_runtime *runtime, bool final_write)
{
    if (final_write && !g_last_json.empty())
    {
        std::string j = g_last_json;
        const size_t p = j.find("\"final\":false");
        if (p != std::string::npos) j.replace(p, 13, "\"final\":true");
        write_file(j);
        return;
    }
    uint32_t w = 0, h = 0;
    runtime->get_screenshot_width_and_height(&w, &h);
    const device_api api = runtime->get_device()->get_api();
    std::vector<tech_info> techs = list_techniques(runtime);

    std::string j = "{";
    j += "\"probe\":\"" + std::string(PROBE_VERSION) + "\",";
    j += "\"pid\":" + std::to_string(g_pid) + ",";
    j += "\"exe\":\"" + json_escape(narrow(g_exe)) + "\",";
    j += "\"time\":" + std::to_string((long long)std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::system_clock::now().time_since_epoch()).count()) + ",";
    j += "\"final\":" + std::string(final_write ? "true" : "false") + ",";
    j += "\"api\":\"" + std::string(api_name(api)) + "\",";
    j += "\"width\":" + std::to_string(w) + ",\"height\":" + std::to_string(h) + ",";
    char num[64];
    std::snprintf(num, sizeof(num), "%.1f", g_fps);
    j += "\"fps\":" + std::string(num) + ",";
    std::snprintf(num, sizeof(num), "%.1f", g_worst_ms);
    j += "\"worstMs\":" + std::string(num) + ",";
    j += "\"frames\":" + std::to_string(g_total_frames) + ",";
    j += "\"depthBuffers\":" + std::to_string(g_depth_count.load()) + ",";
    j += "\"depthMaxSamples\":" + std::to_string(g_depth_max_samples.load()) + ",";
    j += "\"depthMsaa\":" + std::to_string(g_depth_msaa_count.load()) + ",";
    j += "\"depthClearOne\":" + std::to_string(g_depth_clear_one.load()) + ",\"depthClearZero\":" + std::to_string(g_depth_clear_zero.load()) + ",";
    j += "\"toggleKey\":" + std::to_string(g_toggle_key) + ",";
    j += "\"toggleTechnique\":\"" + json_escape(g_toggle_tech) + "\",";
    j += "\"techniques\":[";
    for (size_t i = 0; i < techs.size(); i++)
    {
        if (i) j += ",";
        j += "{\"name\":\"" + json_escape(techs[i].name) + "\",\"effect\":\"" + json_escape(techs[i].effect) + "\",\"enabled\":" + (techs[i].enabled ? "true" : "false") + "}";
    }
    j += "]}";
    if (w != 0 && h != 0) g_last_json = j;
    write_file(j);
}

// ------------------------------------------------------------------ Ereignisse
static void load_config(effect_runtime *runtime)
{
    int key = 0;
    if (reshade::get_config_value(runtime, "MFGProbe", "ToggleKey", key)) g_toggle_key = (uint32_t)key;
    bool b = false;
    if (reshade::get_config_value(runtime, "MFGProbe", "ToggleCtrl", b)) g_toggle_ctrl = b;
    if (reshade::get_config_value(runtime, "MFGProbe", "ToggleShift", b)) g_toggle_shift = b;
    if (reshade::get_config_value(runtime, "MFGProbe", "ToggleAlt", b)) g_toggle_alt = b;
    char tech[256] = "";
    size_t size = sizeof(tech);
    if (reshade::get_config_value(runtime, "MFGProbe", "ToggleTechnique", tech, &size)) g_toggle_tech = tech;
    if (reshade::get_config_value(runtime, "MFGProbe", "ShowFps", b)) g_show_fps = b;
    if (reshade::get_config_value(runtime, "MFGProbe", "ShowStatus", b)) g_show_status = b;
    int corner = 0;
    if (reshade::get_config_value(runtime, "MFGProbe", "StatusCorner", corner)) g_status_corner = corner & 3;
}

static void on_init_effect_runtime(effect_runtime *runtime)
{
    load_config(runtime);
    g_window_start = g_last_present = g_last_write = clock::now();
    log_info(std::string("MFG Probe ") + PROBE_VERSION + ": aktiv (" + api_name(runtime->get_device()->get_api()) + "), Status nach " + narrow(g_dir));
}

static void on_destroy_effect_runtime(effect_runtime *runtime)
{
    write_status(runtime, true);
}

static void on_reshade_present(effect_runtime *runtime)
{
    const auto now = clock::now();
    const double ms = std::chrono::duration<double, std::milli>(now - g_last_present).count();
    g_last_present = now;
    g_total_frames++;
    g_frames_in_window++;
    if (ms > g_worst_ms_in_window && ms < 2000.0) g_worst_ms_in_window = ms;

    const double win = std::chrono::duration<double>(now - g_window_start).count();
    if (win >= 1.0)
    {
        std::lock_guard<std::mutex> lock(g_mutex);
        g_fps = g_frames_in_window / win;
        g_worst_ms = g_worst_ms_in_window;
        g_frames_in_window = 0;
        g_worst_ms_in_window = 0.0;
        g_window_start = now;
    }

    // Umschalttaste
    if (g_toggle_key != 0 && !g_toggle_tech.empty() && runtime->is_key_pressed(g_toggle_key)
        && runtime->is_key_down(VK_CONTROL) == g_toggle_ctrl && runtime->is_key_down(VK_SHIFT) == g_toggle_shift && runtime->is_key_down(VK_MENU) == g_toggle_alt)
    {
        const int state = toggle_technique(runtime, g_toggle_tech, -1);
        if (state >= 0)
        {
            show_toast(state ? "DLSS 5 ON" : "DLSS 5 OFF", g_toggle_tech, state ? IM_COL32(118, 185, 0, 255) : IM_COL32(150, 150, 150, 255), 2.5);
            log_info(std::string("MFG Probe: ") + g_toggle_tech + (state ? " an" : " aus") + " (Taste)");
        }
        else
            show_toast("DLSS 5", "Technik \"" + g_toggle_tech + "\" nicht gefunden", IM_COL32(220, 80, 60, 255), 3.0);
    }

    if (std::chrono::duration<double>(now - g_last_write).count() >= 1.0)
    {
        g_last_write = now;
        process_commands(runtime);
        write_status(runtime, false);
    }
}

static void on_init_resource(device *, const resource_desc &desc, const subresource_data *, resource_usage, resource)
{
    if (desc.type != resource_type::texture_2d) return;
    if ((static_cast<uint32_t>(desc.usage) & static_cast<uint32_t>(resource_usage::depth_stencil)) == 0) return;
    g_depth_count++;
    const uint32_t s = desc.texture.samples;
    uint32_t cur = g_depth_max_samples.load();
    while (s > cur && !g_depth_max_samples.compare_exchange_weak(cur, s)) {}
    if (s > 1) g_depth_msaa_count++;
}

// Nur mitzählen, nie eingreifen (false = Löschen normal ausführen)
static bool on_clear_depth(command_list *, resource_view, const float *depth, const uint8_t *, uint32_t, const rect *)
{
    if (depth != nullptr)
    {
        if (*depth >= 0.999f) g_depth_clear_one++;
        else if (*depth <= 0.001f) g_depth_clear_zero++;
    }
    return false;
}

// Vulkan (auch über DXVK) löscht die Tiefe meist beim Beginn eines Render-Durchgangs statt mit einem eigenen Befehl
static bool on_begin_render_pass(command_list *cmd, uint32_t, const render_pass_render_target_desc *, const render_pass_depth_stencil_desc *ds, render_pass_flags)
{
    if (ds != nullptr && ds->view.handle != 0 && ds->depth_load_op == render_pass_load_op::clear)
        on_clear_depth(cmd, ds->view, &ds->clear_depth, nullptr, 0, nullptr);
    return false;
}

// ------------------------------------------------------------------ Einstieg
BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    switch (reason)
    {
    case DLL_PROCESS_ATTACH:
    {
        if (!reshade::register_addon(module)) return FALSE;
        g_pid = GetCurrentProcessId();
        wchar_t path[MAX_PATH] = L"";
        GetModuleFileNameW(nullptr, path, MAX_PATH);
        g_exe = path;
        wchar_t tmp[MAX_PATH] = L"";
        GetTempPathW(MAX_PATH, tmp);
        g_dir = std::wstring(tmp) + L"MFGUnlockManager";
        CreateDirectoryW(g_dir.c_str(), nullptr);
        g_dir += L"\\probe";
        CreateDirectoryW(g_dir.c_str(), nullptr);

        reshade::register_event<reshade::addon_event::init_effect_runtime>(on_init_effect_runtime);
        reshade::register_event<reshade::addon_event::destroy_effect_runtime>(on_destroy_effect_runtime);
        reshade::register_event<reshade::addon_event::reshade_present>(on_reshade_present);
        reshade::register_event<reshade::addon_event::reshade_overlay>(on_overlay);
        reshade::register_event<reshade::addon_event::init_resource>(on_init_resource);
        reshade::register_event<reshade::addon_event::clear_depth_stencil_view>(on_clear_depth);
        reshade::register_event<reshade::addon_event::begin_render_pass>(on_begin_render_pass);
        break;
    }
    case DLL_PROCESS_DETACH:
        reshade::unregister_addon(module);
        break;
    }
    return TRUE;
}
