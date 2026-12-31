// Das Menü im Spiel (MIT-Lizenz, MFG Unlock Manager)
//
// Ersetzt die Zeichnung des Feeder-Menüs (feed_panel.h); Taste, Einschieben, Lesen und Übernehmen der Einstellungen
// kommen weiter von dort. Oben das, was man im Spiel wirklich braucht: DLSS 5 an/aus, Status, Stärke, Stil.
// Alles Weitere steckt hinter „Alle Einstellungen“. Deutsch und Englisch.
#pragma once

static int  g_mfg_lang = -1;      // 0 Deutsch, 1 Englisch, -1 noch nicht gelesen
static bool g_mfg_all;            // „Alle Einstellungen“ aufgeklappt
static const char *const kMfgFx = "DLSS5_Feed.fx", *const kMfgTech = "DLSS5_Feed";

static const char *MfgT(const char *de, const char *en)
{
    if (g_mfg_lang < 0)
    {
        char v[16] = "";
        size_t n = sizeof(v) - 1;
        if (reshade::get_config_value(nullptr, "MFG_UNLOCK", "Language", v, &n) && v[0] != '\0') g_mfg_lang = _stricmp(v, "en") == 0 ? 1 : 0;
        else g_mfg_lang = PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_GERMAN ? 0 : 1;
    }
    return g_mfg_lang == 1 ? en : de;
}

// Windows-Schrift statt der Pixelschrift von ReShade. ReShade baut seine Schriftsammlung bei Änderungen neu auf,
// deshalb jedes Mal nachsehen, ob unsere noch darin ist. Fehlt die Datei, bleibt es bei ReShades Schrift.
static ImFont *MfgFont(bool bold)
{
    static ImFont *fonts[2];
    static std::string data[2];
    static bool tried[2];
    ImFontAtlas *atlas = ImGui::GetIO().Fonts;
    if (fonts[bold] != nullptr)
        for (ImFont *f : atlas->Fonts) if (f == fonts[bold]) return f;
    fonts[bold] = nullptr;
    if (!tried[bold])
    {
        tried[bold] = true;
        char path[MAX_PATH] = "";
        GetWindowsDirectoryA(path, MAX_PATH - 32);
        strcat_s(path, bold ? "\\Fonts\\seguisb.ttf" : "\\Fonts\\segoeui.ttf");
        FILE *f = nullptr;
        if (fopen_s(&f, path, "rb") == 0 && f != nullptr)
        {
            char buf[65536];
            for (size_t n; (n = fread(buf, 1, sizeof(buf), f)) > 0;) data[bold].append(buf, n);
            fclose(f);
        }
    }
    if (data[bold].empty()) return nullptr;
    ImFontConfig cfg;
    cfg.FontDataOwnedByAtlas = false;
    fonts[bold] = atlas->AddFontFromMemoryTTF(&data[bold][0], static_cast<int>(data[bold].size()), 16.0f, &cfg);
    return fonts[bold];
}

// Beschriftungen der Einstellungen, die das Feeder-Menü auf Englisch mitbringt
static const char *MfgLabel(const char *en)
{
    static const char *const de[][2] = {
        { "Neural rendering", "Neuronales Rendern" }, { "Preset", "Voreinstellung" }, { "Style", "Stil" }, { "Intensity", "Stärke" },
        { "Tone", "Tonwerte" }, { "Global tone", "Tonwerte (ganzes Bild)" }, { "Structure", "Struktur" }, { "Skin", "Haut" },
        { "Character mask", "Figuren getrennt behandeln" }, { "Keep the HUD as it is", "Anzeigen (HUD) unverändert lassen" },
        { "Passes", "Durchgänge" }, { "Working resolution", "Rechenauflösung" }, { "Detail strength", "Details" }, { "Colour strength", "Farbe" },
        { "Highlight guard", "Lichter schützen" }, { "Paper white", "Weißpunkt" }, { "White point source", "Quelle des Weißpunkts" },
        { "Exposure trim", "Belichtung" }, { "Highlight protection (%)", "Lichter schützen (%)" }, { "Diffuse white (nits)", "Weiß in Nits" },
        { "Unlock up to 10 passes", "Bis zu 10 Durchgänge erlauben" }, { "Separate skin / environment controls", "Haut und Umgebung getrennt" },
        { "Skin detail / lighting", "Haut: Details und Licht" }, { "Skin colour", "Haut: Farbe" }, { "Environment detail / lighting", "Umgebung: Details und Licht" },
        { "Environment colour", "Umgebung: Farbe" }, { "Denoise before upscaling (pre-SR)", "Vor dem Hochskalieren entrauschen" },
        { "Chained temporal history", "Verkettete Bildfolge" }, { "Adjust the model's result", "Ergebnis nachbearbeiten" }, { "Edit strength", "Stärke der Nachbearbeitung" },
        { "Brightening", "Aufhellen" }, { "Darkening", "Abdunkeln" }, { "Colour change", "Farbänderung" }, { "Hue shift", "Farbton" },
        { "Shadows", "Schatten" }, { "Midtones", "Mitteltöne" }, { "Highlights", "Lichter" }, { "Large-scale tone", "Großflächige Tonwerte" },
        { "Fine detail", "Feine Details" }, { "Detail radius", "Detail-Radius" }, { "Max brightening (stops, 0 = none)", "Höchstens aufhellen (Blenden, 0 = frei)" },
        { "Max darkening (stops, 0 = none)", "Höchstens abdunkeln (Blenden, 0 = frei)" }, { "Max colour change (0 = none)", "Höchste Farbänderung (0 = frei)" },
        { "Halo suppression", "Lichtsäume unterdrücken" }, { "Halo next to dark objects", "Säume an dunklen Objekten" }, { "Stabilize", "Beruhigen" },
        { "Stabilize time (ms)", "Beruhigen über (ms)" }, { "Stabilize fine detail too", "Auch feine Details beruhigen" }, { "Detail stability", "Ruhige Details" },
        { "Style highlight guard (stops)", "Lichter beim Stil schützen (Blenden)" }, { "Chroma clamp (stops)", "Farbgrenze (Blenden)" },
        { "LOOK", "Aussehen" }, { "MODEL", "Modell" }, { "PASSES AND COST", "Aufwand" }, { "FINAL PICTURE", "Fertiges Bild" }, { "WHITE POINT", "Weißpunkt" },
        { "PASSES", "Durchgänge" }, { "SKIN AND ENVIRONMENT (FINAL EDIT)", "Haut und Umgebung" }, { "STACKING", "Reihenfolge" },
        { "LOOK OF THE RESULT", "Nachbearbeitung" }, { "STABILITY", "Bildruhe" }, { "HIGHLIGHTS AND COLOUR", "Lichter und Farbe" },
        { "Default", "Standard" }, { "Preset #1", "Voreinstellung 1" }, { "Preset #2", "Voreinstellung 2" }, { "Preset #3", "Voreinstellung 3" },
        { "Natural", "Natürlich" }, { "Cinematic", "Filmisch" }, { "Manual", "Von Hand" }, { "Game exposure", "Belichtung des Spiels" },
        { "Automatic HDR exposure", "Automatisch (HDR)" }, { "Off", "Aus" }, { "Static", "Standbild" }, { "Motion", "Bewegung" }, { "Auto", "Automatisch" }, { "Always", "Immer" },
    };
    if (MfgT("d", "e")[0] == 'e') return en;
    for (const auto &p : de) if (strcmp(p[0], en) == 0) return p[1];
    return en;
}

static const char *const kMfgRows[] = { "Intensity", "Style", "Preset", "Detail strength", "Colour strength" };   // in dieser Reihenfolge
static bool MfgSimpleRow(int i)
{
    for (const char *r : kMfgRows) if (strcmp(kBridge[i].label, r) == 0) return BridgeKey(i) != nullptr;
    return false;
}
// Der wahre Zustand von RenoDX DLSS5 im laufenden Spiel (auch nach F6): 1 an, 0 aus, -1 unbekannt
#ifdef MFG_PANEL_NATIVE
#include "mfg_guard.hpp"
static int  MfgRenoState() { return mfg::renodx_state(); }
static int  MfgRenoKey()   // seine Umschalttaste, 0 = keine belegt
{
    static ULONGLONG next = 0;
    static int       key = VK_F6;
    const ULONGLONG  now = GetTickCount64();
    if (now < next) return key;
    next = now + 2000;
    char v[16] = "";
    size_t n = sizeof(v) - 1;
    key = reshade::get_config_value(nullptr, "RenoDX.DLSS5", "NRToggleKey", v, &n) && v[0] != '\0' ? atoi(v) : VK_F6;
    return key;
}
#else
static int  MfgRenoState() { return -1; }
#endif

static bool MfgRowShown(int i, bool all)
{
    if (BridgeKey(i) == nullptr) return false;
    if (MfgRenoState() >= 0 && strcmp(kBridge[i].label, "Neural rendering") == 0) return false;   // dafür gibt es den großen Schalter
    if (MfgSimpleRow(i)) return !all;     // steht schon oben
    const BridgeItem &it = kBridge[i];
    return all && (it.need_row < 0 || static_cast<int>(g_br[it.need_row]) == it.need_item);
}

// Eine Zeile: Beschriftung links, Wert rechts, darunter der Regler
static bool MfgRow(int i, float w, const ImVec4 &muted, bool star)
{
    const BridgeItem &it = kBridge[i];
    const BridgeSide &side = BridgeSideOf(i);
    bool commit = false;
    char id[128];
    if (it.kind == BR_BOOL)
    {
        bool v = g_br[i] != 0.0f;
        sprintf_s(id, "%s%s##m%d", MfgLabel(it.label), star ? " *" : "", i);
        if (ImGui::Checkbox(id, &v)) { g_br[i] = v ? 1.0f : 0.0f; commit = true; }
        return commit;
    }
    sprintf_s(id, "##m%d", i);
    ImGui::TextColored(muted, "%s%s", MfgLabel(it.label), star ? " *" : "");
    ImGui::SetNextItemWidth(w);
    if (it.kind == BR_COMBO)
    {
        const char *const *names = side.items != nullptr ? side.items : it.items;
        const int count = side.items != nullptr ? side.item_count : it.item_count;
        const char *shown[8];
        for (int k = 0; k < count && k < 8; ++k) shown[k] = MfgLabel(names[k]);
        int v = static_cast<int>(g_br[i]);
        if (v < 0 || v >= count) v = 0;
        if (ImGui::Combo(id, &v, shown, count < 8 ? count : 8, -1)) { g_br[i] = static_cast<float>(v); commit = true; }
    }
    else if (it.whole)
    {
        float hi = side.hi;
        if (g_br_backend == BR_BACKEND_OPTI)
            for (int k = 0; k < kBridgeCount; ++k)
                if (kBridge[k].opti.key != nullptr && strcmp(kBridge[k].opti.key, "UnlockPasses") == 0 && g_br[k] != 0.0f) hi = 10.0f;
        int v = static_cast<int>(g_br[i]);
        if (ImGui::SliderInt(id, &v, static_cast<int>(side.lo), static_cast<int>(hi), "%d", ImGuiSliderFlags_None)) g_br[i] = static_cast<float>(v);
        if (ImGui::IsItemDeactivatedAfterEdit()) commit = true;
    }
    else
    {
        // Stärken von 0 bis 1 oder 2 liest man als Prozent
        const bool pct = side.lo == 0.0f && side.hi <= 2.0f && side.def == 1.0f && !it.log;
        if (pct)
        {
            float v = g_br[i] * 100.0f;
            if (ImGui::SliderFloat(id, &v, 0.0f, side.hi * 100.0f, "%.0f %%", ImGuiSliderFlags_None)) g_br[i] = floorf(v + 0.5f) / 100.0f;
        }
        else ImGui::SliderFloat(id, &g_br[i], side.lo, side.hi, it.format != nullptr ? it.format : "%.2f", it.log ? ImGuiSliderFlags_Logarithmic : ImGuiSliderFlags_None);
        if (ImGui::IsItemDeactivatedAfterEdit()) commit = true;
    }
    return commit;
}

// Bringt ein DirectX-12-Spiel sein eigenes DLSS mit, hält sich der Feeder heraus: RenoDX hängt sich direkt an das DLSS des
// Spiels. Dann schaltet der große Schalter RenoDX und nicht den Effekt, der dort nur Rechenzeit kosten würde.
// [MFG_UNLOCK] NativeDlss=0|1 legt es von Hand fest; 2 trägt das Tool ein, wenn es DLSS in den Spielordnern gefunden hat.
#ifdef MFG_PANEL_NATIVE
static bool FeedFindNativeDlss(wchar_t *found, size_t found_len);
static bool MfgNativeAllowed();     // native_dlss_ok=1: Der Feeder soll trotzdem arbeiten
#endif
static bool MfgNative(reshade::api::effect_runtime *rt)
{
#ifdef MFG_PANEL_NATIVE
    static ULONGLONG next = 0;
    static bool      native = false;
    const ULONGLONG  now = GetTickCount64();
    if (now < next) return native;
    next = now + 2000;
    if (!native)
    {
        char v[8] = "";
        size_t n = sizeof(v) - 1;
        const bool set = reshade::get_config_value(nullptr, "MFG_UNLOCK", "NativeDlss", v, &n) && v[0] != '\0';
        wchar_t found[MAX_PATH] = {};
        native = set && v[0] != '2' ? v[0] == '1' : rt->get_device()->get_api() == reshade::api::device_api::d3d12 && !MfgNativeAllowed() && FeedFindNativeDlss(found, MAX_PATH);
    }
    if (native)
    {
        const reshade::api::effect_technique tech = rt->find_technique(kMfgFx, kMfgTech);
        if (tech.handle != 0 && rt->get_technique_state(tech))
        {
            rt->set_technique_state(tech, false);
            rt->save_current_preset();
            if (g_panel_env.log != nullptr) g_panel_env.log("[panel] the game has DLSS of its own: DLSS5_Feed.fx is not needed here and was switched off");
        }
    }
    return native;
#else
    (void)rt;
    return false;
#endif
}

static int MfgNeuralRow()
{
    for (int i = 0; i < kBridgeCount; ++i) if (strcmp(kBridge[i].label, "Neural rendering") == 0 && BridgeKey(i) != nullptr) return i;
    return -1;
}

// ---- Bildprofile: Nachbearbeitung des Ergebnisses von RenoDX DLSS5 (ab v8) in drei festen Stufen.
// „Stil“ und „Stärke“ bleiben unberührt. Eigene Werte merkt sich das Menü, sie sind mit „Eigenes“ wieder da.
static const char *const kMfgLook[] = { "Adjust the model's result", "Edit strength", "Brightening", "Darkening", "Colour change", "Fine detail" };
static const int kMfgLookN = 6;
static const float kMfgLooks[3][kMfgLookN] = {
    { 1.0f, 1.0f, 1.0f, 0.6f, 0.85f, 1.0f },     // Sanft: dunkelt weniger ab, Farben näher am Spiel
    { 0.0f, 1.0f, 1.0f, 1.0f, 1.0f, 1.0f },      // Standard: Ergebnis des Modells unverändert
    { 1.0f, 1.0f, 1.1f, 1.0f, 1.15f, 1.3f } };   // Kräftig: mehr Farbe und feine Details
static int MfgLookRow(int k)
{
    for (int i = 0; i < kBridgeCount; ++i) if (strcmp(kBridge[i].label, kMfgLook[k]) == 0) return BridgeKey(i) != nullptr ? i : -1;
    return -1;
}
// 0 bis 2 = Profil, 3 = eigene Werte, -1 = diese Fassung kennt die Einstellungen nicht
static int MfgLookNow()
{
    int rows[kMfgLookN];
    for (int k = 0; k < kMfgLookN; ++k) if ((rows[k] = MfgLookRow(k)) < 0) return -1;
    if (g_br[rows[0]] == 0.0f) return 1;      // ausgeschaltet: die übrigen Werte wirken nicht
    for (int p = 0; p < 3; p += 2)
    {
        bool same = true;
        for (int k = 0; k < kMfgLookN; ++k) same = same && fabsf(g_br[rows[k]] - kMfgLooks[p][k]) < 0.005f;
        if (same) return p;
    }
    return 3;
}
static bool MfgLookOwn(float (&v)[kMfgLookN], bool save)
{
    char t[128] = "";
    if (save)
    {
        for (int k = 0; k < kMfgLookN; ++k) sprintf_s(t + strlen(t), sizeof(t) - strlen(t), k != 0 ? " %.3f" : "%.3f", v[k]);
        reshade::set_config_value(nullptr, "MFG_UNLOCK", "OwnLook", static_cast<const char *>(t));
        return true;
    }
    size_t n = sizeof(t) - 1;
    return reshade::get_config_value(nullptr, "MFG_UNLOCK", "OwnLook", t, &n) &&
           sscanf_s(t, "%f %f %f %f %f %f", &v[0], &v[1], &v[2], &v[3], &v[4], &v[5]) == kMfgLookN;
}
static bool MfgLooks(float w, float gap, float h, const ImVec4 &muted, ImU32 on_back)
{
    const int now = MfgLookNow();
    if (now < 0) return false;
    static bool  own_known = false, own_there = false;
    static float own[kMfgLookN];
    if (!own_known) { own_known = true; own_there = MfgLookOwn(own, false); }
    const char *names[4] = { MfgT("Sanft##mfgl", "Soft##mfgl"), MfgT("Standard##mfgl", "Default##mfgl"), MfgT("Kräftig##mfgl", "Strong##mfgl"), MfgT("Eigenes##mfgl", "Own##mfgl") };
    const int   count = own_there || now == 3 ? 4 : 3;
    const float bw = (w - gap * (count - 1)) / count;
    int want = -1;
    ImGui::TextColored(muted, "%s", MfgT("Bildprofil", "Picture profile"));
    for (int p = 0; p < count; ++p)
    {
        if (p != 0) ImGui::SameLine(0.0f, gap);
        if (p == now) { ImGui::PushStyleColor(ImGuiCol_Button, on_back); ImGui::PushStyleColor(ImGuiCol_ButtonHovered, on_back); }
        if (ImGui::Button(names[p], ImVec2(bw, h)) && p != now) want = p;
        if (p == now) ImGui::PopStyleColor(2);
    }
    if (want < 0) return false;
    if (now == 3)
    {
        for (int k = 0; k < kMfgLookN; ++k) own[k] = g_br[MfgLookRow(k)];
        own_there = MfgLookOwn(own, true);
    }
    const float *v = want == 3 ? own : kMfgLooks[want];
    for (int k = 0; k < kMfgLookN; ++k) g_br[MfgLookRow(k)] = v[k];
    if (g_panel_env.log != nullptr) g_panel_env.log("[panel] picture profile: %s", want == 0 ? "soft" : want == 1 ? "default" : want == 2 ? "strong" : "own");
    return true;
}

// ---- Vergleichsbilder: dieselbe Stelle einmal ohne und einmal mit DLSS 5. Taste: [MFG_UNLOCK] CompareKey/CompareMods
// (Vorgabe Strg+F8; 1 Alt, 2 Strg, 4 Umschalt; 0 = keine Taste). Läuft nach den Effekten und vor allen Einblendungen.
#include "mfg_compare.hpp"
static bool g_mfg_cmp_ask;      // Knopf im Menü gedrückt
static int  g_mfg_cmp_step;     // 0 = nichts zu tun
static int MfgIni(const char *key, int def)
{
    char v[16] = "";
    size_t n = sizeof(v) - 1;
    return reshade::get_config_value(nullptr, "MFG_UNLOCK", key, v, &n) && v[0] != '\0' ? atoi(v) : def;
}
static int MfgDlssOn(reshade::api::effect_runtime *rt, bool native)
{
    if (native) return MfgRenoState();
    const reshade::api::effect_technique tech = rt->find_technique(kMfgFx, kMfgTech);
    return tech.handle == 0 ? -1 : rt->get_technique_state(tech) ? 1 : 0;
}
static bool MfgDlssSwitch(reshade::api::effect_runtime *rt, bool native, bool on)
{
#ifdef MFG_PANEL_NATIVE
    if (native) return mfg::renodx_toggle(MfgRenoKey());
#else
    if (native) return false;
#endif
    rt->set_technique_state(rt->find_technique(kMfgFx, kMfgTech), on);
    return true;
}
static void MfgCompareKeyName(char *out, size_t n)
{
    static const int k = MfgIni("CompareKey", VK_F8), m = MfgIni("CompareMods", 2);
    char key[64] = "";
    if (k > 0) GetKeyNameTextA(static_cast<LONG>(MapVirtualKeyA(static_cast<UINT>(k), MAPVK_VK_TO_VSC) << 16), key, sizeof(key));
    sprintf_s(out, n, "%s%s%s%s", (m & 2) != 0 ? MfgT("Strg+", "Ctrl+") : "", (m & 1) != 0 ? "Alt+" : "", (m & 4) != 0 ? MfgT("Umschalt+", "Shift+") : "", key);
}
static void MfgCompareStep(reshade::api::effect_runtime *rt)
{
    static const int key = MfgIni("CompareKey", VK_F8), mods = MfgIni("CompareMods", 2);
    static const bool test = MfgIni("CompareTest", 0) != 0;      // Prüfung ohne NVIDIA-Karte
    static reshade::api::effect_runtime *who = nullptr;
    static bool      native = false, first = false, reopen = false;
    static int       frames = 0;
    static ULONGLONG since = 0;
    int &step = g_mfg_cmp_step;
    const ULONGLONG now = GetTickCount64();
    const auto go = [&](int s) { step = s; frames = 0; since = now; };
    const auto stop = [&](const char *why)
    {
        mfg::compare_drop();
        mfg::toast(MfgT("Kein Vergleichsbild", "No comparison picture"), why, false);
        if (g_panel_env.log != nullptr) g_panel_env.log("[compare] stopped at step %d", step);
        step = 0;
    };
    if (step == 0)
    {
        const int held = (rt->is_key_down(VK_MENU) ? 1 : 0) | (rt->is_key_down(VK_CONTROL) ? 2 : 0) | (rt->is_key_down(VK_SHIFT) ? 4 : 0);
        const bool pressed = key > 0 && rt->is_key_pressed(static_cast<uint32_t>(key)) && held == (mods & 7);
        if (!pressed && !g_mfg_cmp_ask) return;
        g_mfg_cmp_ask = false;
        who = rt;
        native = MfgNative(rt);
        const int on = MfgDlssOn(rt, native);
        if (g_panel_env.log != nullptr) g_panel_env.log("[compare] asked for (%s, DLSS 5 is %s)", native ? "the game's own DLSS" : "feeder", on > 0 ? "on" : on == 0 ? "off" : "unknown");
        if (on < 0) { stop(MfgT("DLSS 5 ist hier noch nicht bereit.", "DLSS 5 is not ready here yet.")); return; }
        if (!native && on > 0 && !test && g_panel_env.running != nullptr && !g_panel_env.running()) { stop(MfgT("DLSS 5 läuft noch nicht.", "DLSS 5 is not running yet.")); return; }
        first = on > 0;
        reopen = g_panel_wanted;
        g_panel_wanted = false;
        go(1);
        return;
    }
    if (rt != who) return;
    ++frames;
    const ULONGLONG ms = now - since;
    const int slot = first ? 1 : 0;
    switch (step)
    {
    case 1:     // Menü ist weg, erste Aufnahme
        if (g_panel_t > 0.0f && ms < 1500) return;
        if (frames < 3) return;
        mfg::compare_grab(slot);
        go(2);
        return;
    case 2:
        if (mfg::compare_grabbed(slot) == 0) return;
        if (mfg::compare_grabbed(slot) < 0) { stop(MfgT("Bei HDR geht das nicht.", "This does not work with HDR.")); return; }
        if (!MfgDlssSwitch(rt, native, !first)) { stop(MfgT("DLSS 5 ließ sich nicht umschalten.", "DLSS 5 could not be switched.")); return; }
        go(3);
        return;
    case 3:     // umgeschaltet; beim Einschalten braucht das Modell etwas, bis das Bild steht
    {
        const bool there = MfgDlssOn(rt, native) == (first ? 0 : 1) && (first || native || test || g_panel_env.running == nullptr || g_panel_env.running());
        if (!there)
        {
            if (ms < 8000) return;
            if (!first) MfgDlssSwitch(rt, native, false);
            stop(MfgT("DLSS 5 ließ sich nicht umschalten.", "DLSS 5 could not be switched."));
            return;
        }
        // Bei sehr wenig Bildern pro Sekunde zählt die Zeit
        if (first ? frames < 10 || ms < 200 : (frames < 45 || ms < 1500) && (frames < 6 || ms < 4000)) return;
        mfg::compare_grab(1 - slot);
        go(4);
        return;
    }
    case 4:
        if (mfg::compare_grabbed(1 - slot) == 0) return;
        MfgDlssSwitch(rt, native, first);
        if (mfg::compare_grabbed(1 - slot) < 0) { stop(MfgT("Das Bild ließ sich nicht lesen.", "The picture could not be read.")); return; }
        {
            char dir[512] = "";
            size_t n = sizeof(dir) - 1;
            reshade::get_config_value(nullptr, "MFG_UNLOCK", "CompareFolder", dir, &n);
            mfg::compare_save(dir, MfgT("d", "e")[0] == 'e');
        }
        go(5);
        return;
    default:
        std::string where;
        const int r = mfg::compare_saved(where);
        if (r == 0) return;
        mfg::toast(r > 0 ? MfgT("Vergleichsbild gespeichert", "Comparison picture saved") : MfgT("Vergleichsbild nicht gespeichert", "Comparison picture not saved"), where.c_str(), r > 0);
        if (g_panel_env.log != nullptr) g_panel_env.log("[compare] %s", r > 0 ? "saved" : "could not be saved");
        if (reopen) FeedPanelShow(true);
        step = 0;
        return;
    }
}
static const bool g_mfg_cmp_there = (mfg::compare_step_with(&MfgCompareStep), true);

// ---- Eigene Bildverbesserung (MFG_Bild.fx): läuft ohne NVIDIA auf jeder Karte, unabhängig von DLSS 5 und zusätzlich dazu
static const char *const kMfgPicFx = "MFG_Bild.fx";
static const int kMfgPicN = 5;
static const char *const kMfgPicVar[kMfgPicN] = { "Sharp", "Smooth", "Clarity", "Contrast", "Vivid" };
static const float kMfgPics[3][kMfgPicN] = { { 0.35f, 0.50f, 0.15f, 0.00f, 0.00f }, { 0.50f, 0.75f, 0.30f, 0.15f, 0.20f }, { 0.75f, 0.90f, 0.55f, 0.35f, 0.40f } };
static void MfgPicture(reshade::api::effect_runtime *rt, float w, float gap, float h, const ImVec4 &muted, const ImVec4 &head, ImU32 on_back)
{
    ImGui::TextColored(head, "%s", MfgT("Bildverbesserung", "Picture improvement"));
    const reshade::api::effect_technique tech = rt->find_technique(kMfgPicFx, "MFG_Bild");
    if (tech.handle == 0) { ImGui::TextColored(muted, "%s", MfgT("wird noch übersetzt …", "still compiling …")); return; }
    bool on = rt->get_technique_state(tech);
    if (ImGui::Checkbox(MfgT("Eigener Effekt, ohne NVIDIA##mfgp", "Own effect, without NVIDIA##mfgp"), &on))
    {
        rt->set_technique_state(tech, on);
        rt->save_current_preset();
        if (g_panel_env.log != nullptr) g_panel_env.log("[picture] switched %s", on ? "on" : "off");
    }
    if (!on) return;
    reshade::api::effect_uniform_variable var[kMfgPicN];
    float v[kMfgPicN];
    for (int k = 0; k < kMfgPicN; ++k)
    {
        var[k] = rt->find_uniform_variable(kMfgPicFx, kMfgPicVar[k]);
        if (var[k].handle == 0) return;
        rt->get_uniform_value_float(var[k], &v[k], 1);
    }
    bool save = false;
    const char *names[3] = { MfgT("Sanft##mfgp", "Soft##mfgp"), MfgT("Klar##mfgp", "Clear##mfgp"), MfgT("Kräftig##mfgp", "Strong##mfgp") };
    const float bw = (w - gap * 2.0f) / 3.0f;
    for (int p = 0; p < 3; ++p)
    {
        bool same = true;
        for (int k = 0; k < kMfgPicN; ++k) same = same && fabsf(v[k] - kMfgPics[p][k]) < 0.005f;
        if (p != 0) ImGui::SameLine(0.0f, gap);
        if (same) { ImGui::PushStyleColor(ImGuiCol_Button, on_back); ImGui::PushStyleColor(ImGuiCol_ButtonHovered, on_back); }
        if (ImGui::Button(names[p], ImVec2(bw, h)) && !same)
        {
            for (int k = 0; k < kMfgPicN; ++k) { v[k] = kMfgPics[p][k]; rt->set_uniform_value_float(var[k], &v[k], 1); }
            save = true;
            if (g_panel_env.log != nullptr) g_panel_env.log("[picture] profile %s", p == 0 ? "soft" : p == 1 ? "clear" : "strong");
        }
        if (same) ImGui::PopStyleColor(2);
    }
    const char *labels[kMfgPicN] = { MfgT("Schärfe", "Sharpness"), MfgT("Kanten glätten", "Smooth edges"), MfgT("Klarheit", "Clarity"), MfgT("Kontrast", "Contrast"), MfgT("Farbe", "Colour") };
    for (int k = 0; k < kMfgPicN; ++k)
    {
        char id[32]; sprintf_s(id, "##mfgp%d", k);
        float pct = v[k] * 100.0f;
        ImGui::TextColored(muted, "%s", labels[k]);
        ImGui::SetNextItemWidth(w);
        if (ImGui::SliderFloat(id, &pct, 0.0f, 100.0f, "%.0f %%", ImGuiSliderFlags_None))
        {
            v[k] = floorf(pct + 0.5f) / 100.0f;
            rt->set_uniform_value_float(var[k], &v[k], 1);
        }
        if (ImGui::IsItemDeactivatedAfterEdit()) save = true;
    }
    if (save) rt->save_current_preset();
}

static void FeedPanelDraw(reshade::api::effect_runtime *rt)
{
    ImGuiIO &io = ImGui::GetIO();
    const bool native = MfgNative(rt);
    if (g_panel_t <= 0.0f)
    {
        if (g_br_cursor_forced) { io.MouseDrawCursor = false; g_br_cursor_forced = false; }
        return;
    }
    if (g_panel_wanted && !io.MouseDrawCursor) { io.MouseDrawCursor = true; g_br_cursor_forced = true; }

    const ImVec2 disp = io.DisplaySize;
    const bool   right = g_panel_side != 0;
    const float  s = FeedPanelScale(disp.y, FeedPanelDpiScale(static_cast<HWND>(rt->get_hwnd())));
    const auto   S = [s](float v) { return floorf(v * s + 0.5f); };
    float w = S(400.0f);
    if (w > disp.x * 0.9f) w = disp.x * 0.9f;
    {
        const ImGuiStyle &st = ImGui::GetStyle();
        const float mult = st.FontSizeBase > 0.0f ? ImGui::GetFontSize() / st.FontSizeBase : 1.0f;
        ImGui::PushFont(MfgFont(false), 16.0f * s / (mult > 0.0f ? mult : 1.0f));
    }
    ImFont *const bold = MfgFont(true);
    const float u = 1.0f - g_panel_t, ease = 1.0f - u * u * u;
    const float x = right ? disp.x - w * ease : -w * (1.0f - ease);

    // Dieselben Farben wie das Tool unter Windows
    const ImU32 c_accent = IM_COL32(118, 185, 0, 255), c_card = IM_COL32(27, 30, 36, 255), c_border = IM_COL32(46, 50, 60, 255),
                c_text = IM_COL32(232, 234, 237, 255), c_muted = IM_COL32(146, 152, 163, 255), c_amber = IM_COL32(240, 172, 46, 255), c_gray = IM_COL32(70, 75, 86, 255);
    const ImVec4 muted(0.573f, 0.596f, 0.639f, 1.0f), amber(0.941f, 0.675f, 0.180f, 1.0f), green(0.463f, 0.725f, 0.0f, 1.0f);

    ImGui::SetNextWindowPos(ImVec2(x, 0.0f), ImGuiCond_Always, ImVec2(0.0f, 0.0f));
    ImGui::SetNextWindowSize(ImVec2(w, disp.y), ImGuiCond_Always);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 0.0f);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.0f);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(S(20.0f), S(18.0f)));
    ImGui::PushStyleVar(ImGuiStyleVar_ItemSpacing, ImVec2(S(10.0f), S(8.0f)));
    ImGui::PushStyleVar(ImGuiStyleVar_FramePadding, ImVec2(S(10.0f), S(6.0f)));
    ImGui::PushStyleVar(ImGuiStyleVar_FrameRounding, S(6.0f));
    ImGui::PushStyleVar(ImGuiStyleVar_GrabRounding, S(6.0f));
    ImGui::PushStyleVar(ImGuiStyleVar_GrabMinSize, S(16.0f));
    ImGui::PushStyleVar(ImGuiStyleVar_ScrollbarSize, S(10.0f));
    ImGui::PushStyleVar(ImGuiStyleVar_ItemInnerSpacing, ImVec2(S(8.0f), S(4.0f)));
    ImGui::PushStyleColor(ImGuiCol_WindowBg,         IM_COL32(18, 20, 24, 248));
    ImGui::PushStyleColor(ImGuiCol_ChildBg,          IM_COL32(0, 0, 0, 0));
    ImGui::PushStyleColor(ImGuiCol_Text,             c_text);
    ImGui::PushStyleColor(ImGuiCol_FrameBg,          IM_COL32(38, 42, 50, 255));
    ImGui::PushStyleColor(ImGuiCol_FrameBgHovered,   IM_COL32(48, 53, 63, 255));
    ImGui::PushStyleColor(ImGuiCol_FrameBgActive,    IM_COL32(56, 62, 74, 255));
    ImGui::PushStyleColor(ImGuiCol_SliderGrab,       c_accent);
    ImGui::PushStyleColor(ImGuiCol_SliderGrabActive, IM_COL32(150, 220, 20, 255));
    ImGui::PushStyleColor(ImGuiCol_CheckMark,        c_accent);
    ImGui::PushStyleColor(ImGuiCol_Button,           IM_COL32(38, 42, 50, 255));
    ImGui::PushStyleColor(ImGuiCol_ButtonHovered,    IM_COL32(54, 60, 71, 255));
    ImGui::PushStyleColor(ImGuiCol_ButtonActive,     IM_COL32(66, 73, 87, 255));
    ImGui::PushStyleColor(ImGuiCol_PopupBg,          IM_COL32(27, 30, 36, 252));
    ImGui::PushStyleColor(ImGuiCol_Header,           IM_COL32(40, 50, 32, 255));
    ImGui::PushStyleColor(ImGuiCol_HeaderHovered,    IM_COL32(60, 86, 20, 255));
    ImGui::PushStyleColor(ImGuiCol_NavCursor,        c_accent);
    ImGui::PushStyleColor(ImGuiCol_ScrollbarBg,      IM_COL32(0, 0, 0, 0));
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrab,    IM_COL32(56, 62, 74, 255));
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrabHovered, IM_COL32(80, 87, 102, 255));
    ImGui::PushStyleColor(ImGuiCol_ScrollbarGrabActive,  c_accent);
    const float cw = w - S(40.0f);
    bool apply = false, neural_apply = false;

    if (ImGui::Begin("##mfg_panel", nullptr, ImGuiWindowFlags_NoTitleBar | ImGuiWindowFlags_NoResize | ImGuiWindowFlags_NoMove |
                                             ImGuiWindowFlags_NoCollapse | ImGuiWindowFlags_NoSavedSettings | ImGuiWindowFlags_NoScrollbar))
    {
        ImDrawList *dl = ImGui::GetWindowDrawList();
        const float fs = ImGui::GetFontSize();
        const float ex = right ? x : x + w - S(3.0f);
        dl->AddRectFilled(ImVec2(ex, 0.0f), ImVec2(ex + S(3.0f), disp.y), c_accent);

        // ---- Kopf
        {
            const ImVec2 p = ImGui::GetCursorScreenPos();
            dl->AddText(bold, fs * 1.6f, p, c_text, "DLSS 5", nullptr, 0.0f, nullptr);
            dl->AddText(ImVec2(p.x, p.y + fs * 1.6f + S(3.0f)), c_muted, "MFG Unlock Manager", nullptr);
            const float bs = S(28.0f);
            ImGui::SetCursorScreenPos(ImVec2(p.x + cw - bs, p.y));
            if (ImGui::Button("##mfgx", ImVec2(bs, bs))) FeedPanelShow(false);
            const ImVec2 c(p.x + cw - bs * 0.5f, p.y + bs * 0.5f);
            const float d = S(5.0f);
            dl->AddLine(ImVec2(c.x - d, c.y - d), ImVec2(c.x + d, c.y + d), c_text, 1.6f * s);
            dl->AddLine(ImVec2(c.x - d, c.y + d), ImVec2(c.x + d, c.y - d), c_text, 1.6f * s);
            const char *lang = MfgT("DE", "EN");
            ImGui::SetCursorScreenPos(ImVec2(p.x + cw - bs - S(48.0f), p.y));
            char lb[32]; sprintf_s(lb, "%s##mfglang", lang);
            if (ImGui::Button(lb, ImVec2(S(40.0f), bs)))
            {
                g_mfg_lang = g_mfg_lang == 1 ? 0 : 1;
                reshade::set_config_value(nullptr, "MFG_UNLOCK", "Language", g_mfg_lang == 1 ? "en" : "de");
            }
            ImGui::SetCursorScreenPos(ImVec2(p.x, p.y + fs * 2.6f + S(14.0f)));
        }

        // ---- Großer Schalter: DLSS 5 an/aus
        const reshade::api::effect_technique tech = rt->find_technique(kMfgFx, kMfgTech);
        const int  nrow = native && g_br_backend != BR_BACKEND_NONE ? MfgNeuralRow() : -1;
#ifdef MFG_PANEL_NATIVE
        // RenoDX nimmt das Umschalten im Spiel nur über seine Taste an; die Datei liest es erst beim nächsten Start
        const bool live = native && nrow >= 0 && MfgRenoState() >= 0 && MfgRenoKey() != 0;
        const bool busy = live && mfg::renodx_busy(), mute = live && !busy && mfg::renodx_failed();
        if (live)
        {
            const float now = static_cast<float>(MfgRenoState());
            if (now != g_br[nrow] && g_panel_env.log != nullptr) g_panel_env.log("[panel] RenoDX DLSS5 reports: %s", now != 0.0f ? "on" : "off");
            g_br[nrow] = g_br_saved[nrow] = now;
        }
#else
        const bool live = false, busy = false, mute = false;
#endif
        const bool have = native ? nrow >= 0 : tech.handle != 0, on = native ? nrow >= 0 && g_br[nrow] != 0.0f : have && rt->get_technique_state(tech);
        const bool running  = g_panel_env.running == nullptr || g_panel_env.running();
        const bool starting = g_panel_env.starting != nullptr && g_panel_env.starting();
        // Der Helfer: fehlt er ganz, oder meldet er sich seit einer Weile nicht?
        static ULONGLONG looked = 0, waiting = 0;
        static bool      host_there = true;
        const ULONGLONG  tick = GetTickCount64();
        if (g_panel_env.helper && tick - looked > 2000)
        {
            looked = tick;
            char hp[MAX_PATH];
            sprintf_s(hp, "%sdlss5-feed-host64.exe", g_panel_env.tool_dir);
            host_there = GetFileAttributesA(hp) != INVALID_FILE_ATTRIBUTES;
        }
        if (!on || running) waiting = 0; else if (waiting == 0) waiting = tick;
        {
            const ImVec2 p = ImGui::GetCursorScreenPos();
            const float  h = S(64.0f);
            if (ImGui::InvisibleButton("##mfgtoggle", ImVec2(cw, h), ImGuiButtonFlags_None) && have)
            {
#ifdef MFG_PANEL_NATIVE
                if (live) mfg::renodx_toggle(MfgRenoKey());
                else
#endif
                if (native)
                {
                    g_br[nrow] = on ? 0.0f : 1.0f;
                    neural_apply = true;
                    if (!BridgeLive() && !g_br_rowlive[nrow]) g_br_apply_full = true;
                }
                else
                {
                    rt->set_technique_state(tech, !on);
                    rt->save_current_preset();
                }
                if (g_panel_env.log != nullptr) g_panel_env.log(live ? "[panel] asked RenoDX DLSS5 to switch %s" : "[panel] DLSS 5 switched %s", on ? "off" : "on");
            }
            const bool   hot = ImGui::IsItemHovered(ImGuiHoveredFlags_None) && have;
            const ImVec2 q(p.x + cw, p.y + h);
            dl->AddRectFilled(p, q, on ? IM_COL32(40, 50, 32, 255) : c_card, S(8.0f));
            dl->AddRect(p, q, on || hot ? c_accent : c_border, S(8.0f), 1.2f * s, ImDrawFlags_None);
            const char *title = on ? MfgT("DLSS 5 ist an", "DLSS 5 is on") : MfgT("DLSS 5 ist aus", "DLSS 5 is off");
            const char *sub = native && nrow < 0 ? MfgT("RenoDX DLSS5 fehlt", "RenoDX DLSS5 is missing")
                            : mute ? MfgT("RenoDX reagiert nicht, bitte F6 drücken", "RenoDX does not answer, please press F6")
                            : busy ? MfgT("wird umgeschaltet …", "switching …")
                            : live && on ? MfgT("läuft über das DLSS des Spiels", "running through the game's own DLSS")
                            : native && !on ? MfgT("Du siehst das normale Spielbild", "You see the game's normal picture")
                            : native && !BridgeLive() && !g_br_rowlive[nrow] ? MfgT("gilt ab dem nächsten Spielstart", "counts from the next start of the game")
                            : native ? MfgT("über das DLSS des Spiels", "through the game's own DLSS")
                            : !have ? MfgT("Der Effekt wird noch übersetzt …", "The effect is still compiling …")
                            : !on ? MfgT("Du siehst das normale Spielbild", "You see the game's normal picture")
                            : g_br_backend == BR_BACKEND_NONE ? MfgT("RenoDX DLSS5 fehlt", "RenoDX DLSS5 is missing")
                            : running ? MfgT("läuft", "running")
                            : !host_there ? MfgT("Der 64-Bit-Helfer fehlt", "The 64-bit helper is missing")
                            : waiting != 0 && tick - waiting > 30000 ? MfgT("Der Helfer antwortet nicht (dlss5-feed.log)", "The helper does not answer (dlss5-feed.log)")
                            : starting ? MfgT("Der Helfer startet …", "The helper is starting …") : MfgT("Der Helfer startet neu …", "The helper is restarting …");
            dl->AddText(bold, fs * 1.15f, ImVec2(p.x + S(16.0f), p.y + S(11.0f)), c_text, title, nullptr, 0.0f, nullptr);
            dl->AddText(ImVec2(p.x + S(16.0f), p.y + S(14.0f) + fs * 1.15f), on && running && g_br_backend != BR_BACKEND_NONE ? c_accent : !on && have ? c_muted : c_amber, sub, nullptr);
            // Schieber
            const float  tw = S(46.0f), th = S(24.0f), r = th * 0.5f;
            const ImVec2 t(q.x - S(16.0f) - tw, p.y + (h - th) * 0.5f);
            dl->AddRectFilled(t, ImVec2(t.x + tw, t.y + th), on ? c_accent : c_gray, r);
            dl->AddCircleFilled(ImVec2(on ? t.x + tw - r : t.x + r, t.y + r), r - S(3.0f), IM_COL32(255, 255, 255, have ? 255 : 90), 24);
        }

        // ---- Status in vier Feldern
        {
            char v[4][48];
            const float gpu = g_panel_env.gpu_ms != nullptr ? g_panel_env.gpu_ms() : 0.0f;
            sprintf_s(v[0], "%.0f", io.Framerate);
            if (on && gpu > 0.0f) sprintf_s(v[1], "%.1f ms", gpu); else strcpy_s(v[1], "-");
            const int mode = g_panel_env.mv_mode != nullptr ? g_panel_env.mv_mode() : -1;
            strcpy_s(v[2], native ? MfgT("vom Spiel", "from the game") : mode < 0 ? "-" : mode == 5 ? MfgT("eingebaut", "built in") : g_panel_env.mv_name());
            char dv[16] = "";
            const bool dh = rt->get_preprocessor_definition_for_effect(kMfgFx, "RESHADE_DEPTH_INPUT_IS_REVERSED", dv) ||
                            rt->get_preprocessor_definition("RESHADE_DEPTH_INPUT_IS_REVERSED", dv);
            strcpy_s(v[3], native ? MfgT("vom Spiel", "from the game") : !have ? "-" : dh && atoi(dv) == 0 ? MfgT("üblich", "normal") : MfgT("umgekehrt", "reversed"));
            const char *k[4] = { MfgT("Bilder/s", "Frames/s"), MfgT("Kosten je Bild", "Cost per frame"), MfgT("Bewegung", "Motion"), MfgT("Tiefe", "Depth") };
            const ImVec2 p = ImGui::GetCursorScreenPos();
            const float  gap = S(8.0f), bw = (cw - gap) * 0.5f, bh = fs * 2.0f + S(20.0f);
            for (int i = 0; i < 4; ++i)
            {
                const ImVec2 a(p.x + (i % 2) * (bw + gap), p.y + (i / 2) * (bh + gap));
                dl->AddRectFilled(a, ImVec2(a.x + bw, a.y + bh), c_card, S(6.0f));
                dl->AddText(ImVec2(a.x + S(12.0f), a.y + S(8.0f)), c_muted, k[i], nullptr);
                dl->AddText(ImVec2(a.x + S(12.0f), a.y + S(12.0f) + fs), c_text, v[i], nullptr);
            }
            ImGui::Dummy(ImVec2(cw, bh * 2.0f + gap));
        }

        // ---- Regler
        const float foot = S(34.0f) + ImGui::GetFrameHeight() + fs * 5.0f + S(46.0f);
        const bool  mixed = !BridgeLive() && BridgeAnyLive();
        bool        commit = false;
        ImGui::BeginChild("##mfgrows", ImVec2(0.0f, ImGui::GetContentRegionAvail().y - foot), 0, 0);
        const float rw = ImGui::GetContentRegionAvail().x;
        if (g_br_backend == BR_BACKEND_NONE)
        {
            ImGui::PushTextWrapPos(0.0f);
            ImGui::TextColored(amber, "%s", MfgT("Neben dem Feeder liegt kein RenoDX DLSS5. Bitte im MFG Unlock Manager „DLSS 5 einrichten“ ausführen.",
                                                 "There is no RenoDX DLSS5 beside the feeder. Please run “Set up DLSS 5” in the MFG Unlock Manager."));
            ImGui::PopTextWrapPos();
        }
        else
        {
            commit |= MfgLooks(rw, S(6.0f), S(30.0f), muted, IM_COL32(92, 146, 0, 255));
            for (const char *r : kMfgRows) for (int i = 0; i < kBridgeCount; ++i)
                if (strcmp(kBridge[i].label, r) == 0 && MfgRowShown(i, false)) commit |= MfgRow(i, rw, muted, mixed && !g_br_rowlive[i]);
            ImGui::Dummy(ImVec2(1.0f, S(2.0f)));
            {
                const float half = (rw - S(6.0f)) * 0.5f;
                if (ImGui::Button(MfgT("Vergleichsbild##mfgcmp", "Compare##mfgcmp"), ImVec2(half, S(32.0f)))) g_mfg_cmp_ask = true;
                ImGui::SameLine(0.0f, S(6.0f));
                if (ImGui::Button(g_mfg_all ? MfgT("Weniger anzeigen##mfgall", "Show less##mfgall") : MfgT("Alle Einstellungen##mfgall", "All settings##mfgall"), ImVec2(half, S(32.0f)))) g_mfg_all = !g_mfg_all;
            }
            if (g_mfg_all)
            {
                const char *group = nullptr;
                for (int i = 0; i < kBridgeCount; ++i)
                {
                    if (!MfgRowShown(i, true)) continue;
                    if (group == nullptr || strcmp(group, kBridge[i].group) != 0)
                    {
                        group = kBridge[i].group;
                        ImGui::Dummy(ImVec2(1.0f, S(4.0f)));
                        ImGui::TextColored(green, "%s", MfgLabel(group));
                    }
                    commit |= MfgRow(i, rw, muted, mixed && !g_br_rowlive[i]);
                }
            }
        }
        ImGui::Dummy(ImVec2(1.0f, S(2.0f)));
        MfgPicture(rt, rw, S(6.0f), S(30.0f), muted, green, IM_COL32(92, 146, 0, 255));
        ImGui::EndChild();

        // ---- Fuß: Übernehmen (nur wenn nötig), Hinweis, Größe
        ImGui::Dummy(ImVec2(1.0f, S(2.0f)));
        const bool dirty = BridgeDirtyRest(), restarts = g_panel_env.restart_tool != nullptr;
        if (BridgeLive()) apply = commit && BridgeDirty() && !starting;
        else
        {
            if (mixed && commit && BridgeDirtyLive() && !starting) apply = true;
            const float bw = (cw - S(8.0f)) * 0.5f;
            const bool  can = dirty && g_br_backend != BR_BACKEND_NONE && !starting;
            if (!can) ImGui::BeginDisabled(true);
            ImGui::PushStyleColor(ImGuiCol_Button, IM_COL32(92, 146, 0, 255));
            ImGui::PushStyleColor(ImGuiCol_ButtonHovered, IM_COL32(110, 172, 0, 255));
            ImGui::PushStyleColor(ImGuiCol_ButtonActive, IM_COL32(128, 200, 0, 255));
            if (ImGui::Button(MfgT("Übernehmen##mfga", "Apply##mfga"), ImVec2(bw, S(34.0f)))) { g_br_note[0] = '\0'; apply = true; g_br_apply_full = true; }
            ImGui::PopStyleColor(3);
            ImGui::SameLine(0.0f, S(8.0f));
            if (ImGui::Button(MfgT("Verwerfen##mfgr", "Revert##mfgr"), ImVec2(bw, S(34.0f)))) { for (int i = 0; i < kBridgeCount; ++i) g_br[i] = g_br_saved[i]; }
            if (!can) ImGui::EndDisabled();
        }
        {
            const char *note = "";
            if (dirty) note = restarts ? MfgT("„Übernehmen“ startet den Helfer kurz neu, das Spiel läuft weiter.", "“Apply” restarts the helper briefly; the game keeps running.")
                                       : MfgT("„Übernehmen“ speichert, es gilt ab dem nächsten Spielstart.", "“Apply” saves; it counts from the next start of the game.");
            else if (BridgeLive()) note = MfgT("Änderungen wirken sofort.", "Changes take effect at once.");
            else if (mixed) note = MfgT("Änderungen wirken sofort. Zeilen mit * brauchen „Übernehmen“.", "Changes take effect at once. Rows marked * need “Apply”.");
            else if (g_br_backend != BR_BACKEND_NONE) note = MfgT("Änderungen gelten nach „Übernehmen“.", "Changes count after “Apply”.");
            const ImVec2 p = ImGui::GetCursorScreenPos();
            dl->AddText(nullptr, fs, p, dirty ? c_amber : c_muted, note, nullptr, cw, nullptr);
            ImGui::Dummy(ImVec2(cw, fs * 2.1f));
        }
        {
            const int   now = static_cast<int>(s * 100.0f + 0.5f);
            int         want = -1;
            const float fh = ImGui::GetFrameHeight();
            ImGui::AlignTextToFramePadding();
            ImGui::TextColored(muted, "%s", MfgT("Größe", "Size"));
            ImGui::SameLine(0.0f, S(10.0f));
            if (ImGui::Button("-##mfgsz", ImVec2(fh, fh))) want = ((now + 5) / 10) * 10 - 10;
            ImGui::SameLine(0.0f, S(6.0f));
            ImGui::AlignTextToFramePadding();
            ImGui::Text("%d %%", now);
            ImGui::SameLine(0.0f, S(6.0f));
            if (ImGui::Button("+##mfgsz", ImVec2(fh, fh))) want = ((now + 5) / 10) * 10 + 10;
            ImGui::SameLine(0.0f, S(6.0f));
            if (ImGui::Button("Auto##mfgsz", ImVec2(0.0f, fh))) want = 0;
            if (want >= 0)
            {
                g_panel_scale = want == 0 ? 0 : want < 50 ? 50 : want > 400 ? 400 : want;
                FeedPanelSaveCfg("panel_scale", g_panel_scale);
            }
        }
        {
            char key[96], line[256];
            FeedPanelKeyName(key, sizeof(key));
            char kn[96] = "";
            MfgCompareKeyName(kn, sizeof(kn));
            sprintf_s(line, MfgT("%s oder Esc schließt · Pos1: ReShade", "%s or Esc closes · Home: ReShade"), key);
            if (kn[0] != '\0') sprintf_s(line + strlen(line), sizeof(line) - strlen(line), MfgT(" · %s: Vergleich", " · %s: compare"), kn);
            const ImVec2 p = ImGui::GetCursorScreenPos();
            dl->AddText(p, c_muted, line, nullptr);
            dl->AddText(nullptr, fs * 0.85f, ImVec2(p.x, p.y + fs + S(4.0f)), IM_COL32(105, 111, 122, 255), MfgT("Basiert auf ReShade (crosire) und DLSS5-Feeder (J.-L. Rouzies)", "Based on ReShade (crosire) and DLSS5-Feeder (J.-L. Rouzies)"), nullptr, 0.0f, nullptr);
            ImGui::Dummy(ImVec2(cw, fs * 2.0f));
        }

        if (apply || neural_apply)
        {
            if (g_panel_env.schedule_apply != nullptr) g_panel_env.schedule_apply();
            else FeedPanelApply();
        }
    }
    ImGui::End();
    ImGui::PopStyleColor(20);
    ImGui::PopStyleVar(10);
    ImGui::PopFont();
}
