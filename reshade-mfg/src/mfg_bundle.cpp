// ReShade mit MFG – fest eingebaute Teile des MFG Unlock Managers (MIT-Lizenz)
//
// Feeder und Probe sind sonst eigene Add-on-Dateien: ReShade lädt sie bei jedem neuen Grafikgerät und entlädt sie
// wieder, und jedes Laden beginnt mit frischen Variablen. Fest eingebaut gibt es nur EIN Laden pro Spielstart.
// Deshalb werden sie einmal gestartet und danach nur noch an- und abgemeldet; ihre Aufräumarbeit hängt ohnehin an
// den Ereignissen „Gerät zerstört“ und „Laufzeit zerstört“.
#include "reshade.hpp"
#include "addon_manager.hpp"
#include "dll_log.hpp"
#include "dll_resources.hpp"
#include "ini_file.hpp"
#include "mfg_bundle.hpp"
#include "mfg_guard.hpp"
#include <algorithm>
#include <cstring>
#include <cwctype>
#include <Windows.h>

extern HMODULE g_module_handle;

BOOL APIENTRY mfg_feed_main(HMODULE module, DWORD reason, LPVOID reserved);
BOOL APIENTRY mfg_probe_main(HMODULE module, DWORD reason, LPVOID reserved);

namespace
{
	struct part
	{
		const char *name, *description, *author;
		const char *key;          // Schalter in ReShade.ini [MFG_UNLOCK]
		bool on_by_default;
		const wchar_t *file;      // Name der Einzeldatei ohne Endung
		BOOL(APIENTRY *main)(HMODULE, DWORD, LPVOID);

		bool started = false, active = false;
		std::vector<std::pair<uint32_t, void *>> events;
		void(*settings)(reshade::api::effect_runtime *) = nullptr;
		std::vector<reshade::addon_info::overlay_callback> overlays;
	};

	part s_parts[] = {
		{ "DLSS 5 Feed", "Bringt DLSS 5 in Spiele ohne eigene Unterstützung (DLSS5-Feeder, fest eingebaut).", "jlrouzies-fr", "Feeder", false, L"dlss5-feed", &mfg_feed_main },
		{ "MFG Probe", "Status, Einblendungen und Umschalttaste für den MFG Unlock Manager (fest eingebaut).", "MFG Unlock Manager", "Probe", true, L"mfg-probe", &mfg_probe_main },
	};

	bool feeder_active() { return s_parts[0].active; }
}

void mfg::load(const std::vector<std::string> &disabled_addons)
{
	guard_start();
	for (part &p : s_parts)
	{
		bool on = p.on_by_default;
		reshade::global_config().get("MFG_UNLOCK", p.key, on);

		reshade::addon_info &info = reshade::addon_loaded_info.emplace_back();
		info.name = p.name;
		info.description = p.description;
		info.author = p.author;
		info.api_version = RESHADE_API_VERSION;
		info.external = false;
		p.active = false;

		if (!on || std::find(disabled_addons.cbegin(), disabled_addons.cend(), info.name) != disabled_addons.cend())
			continue;

		// Rückrufe landen beim zuletzt eingetragenen Add-on dieses Moduls, also bei diesem
		info.handle = g_module_handle;

		if (!p.started)
		{
			if (!p.main(g_module_handle, DLL_PROCESS_ATTACH, nullptr))
			{
				reshade::log::message(reshade::log::level::error, "Built-in add-on \"%s\" failed to start.", p.name);
				continue;
			}
			p.started = true;
		}
		else
		{
			for (const std::pair<uint32_t, void *> &ev : p.events)
				ReShadeRegisterEventForAddon(g_module_handle, static_cast<reshade::addon_event>(ev.first), ev.second);
			reshade::addon_info &again = reshade::addon_loaded_info.back();
			again.settings_overlay_callback = p.settings;
			again.overlay_callbacks = p.overlays;
		}
		p.active = true;
		// Gleicher Wortlaut wie bei Add-on-Dateien, damit Diagnosen beide Formen erkennen
		reshade::log::message(reshade::log::level::info, "Registered add-on \"%s\" (built-in) using ReShade API version %u.", p.name, static_cast<uint32_t>(RESHADE_API_VERSION));
	}
}

void mfg::unload()
{
	guard_flush();
	for (part &p : s_parts)
	{
		if (!p.active)
			continue;
		p.active = false;

		const auto it = std::find_if(reshade::addon_loaded_info.begin(), reshade::addon_loaded_info.end(),
			[&p](const reshade::addon_info &i) { return i.handle == g_module_handle && i.name == p.name; });
		if (it == reshade::addon_loaded_info.end())
			continue;

		p.events = it->event_callbacks;
		p.settings = it->settings_overlay_callback;
		p.overlays = it->overlay_callbacks;
		for (const std::pair<uint32_t, void *> &ev : p.events)
		{
			std::vector<void *> &list = reshade::addon_event_list[ev.first];
			list.erase(std::remove(list.begin(), list.end(), ev.second), list.end());
		}
		it->event_callbacks.clear();
		reshade::log::message(reshade::log::level::info, "Unregistered add-on \"%s\" (built-in).", p.name);
	}
}

void mfg::detach()
{
	guard_stop();
	for (part &p : s_parts)
	{
		if (p.started)
			p.main(g_module_handle, DLL_PROCESS_DETACH, nullptr);
		p.started = false;
	}
}

bool mfg::replaces_file(const std::filesystem::path &file)
{
	std::wstring stem = file.stem().wstring();
	std::transform(stem.begin(), stem.end(), stem.begin(), [](wchar_t c) { return static_cast<wchar_t>(std::towlower(c)); });
	for (const part &p : s_parts)
	{
		if (stem != p.file)
			continue;
		// Ist der eingebaute Feeder aus, darf eine Einzeldatei weiter laufen
		if (!p.active)
			return false;
		reshade::log::message(reshade::log::level::info, "Skipped '%s': this add-on is built in.", file.u8string().c_str());
		return true;
	}
	return false;
}

static bool write_if_changed(const std::filesystem::path &path, const reshade::resources::data_resource &res)
{
	HANDLE f = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
	if (f != INVALID_HANDLE_VALUE)
	{
		LARGE_INTEGER size = {};
		bool same = GetFileSizeEx(f, &size) && static_cast<size_t>(size.QuadPart) == res.data_size;
		if (same)
		{
			std::vector<char> have(res.data_size);
			DWORD n = 0;
			same = ReadFile(f, have.data(), static_cast<DWORD>(have.size()), &n, nullptr) && n == res.data_size && std::memcmp(have.data(), res.data, n) == 0;
		}
		CloseHandle(f);
		if (same)
			return true; // Unberührt lassen: der Zeitstempel ist Teil des Schlüssels für den Zwischenspeicher
	}
	f = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
	if (f == INVALID_HANDLE_VALUE)
		return false;
	DWORD n = 0;
	const bool ok = WriteFile(f, res.data, static_cast<DWORD>(res.data_size), &n, nullptr) && n == res.data_size;
	CloseHandle(f);
	return ok;
}

// Legt die eingebauten Effekte in einen Ordner, der nach ihrem Inhalt heißt: Zwei Spiele mit verschiedenen Fassungen
// kommen sich nicht in die Quere, und der Zwischenspeicher von ReShade bleibt gültig.
static void add_effect(std::vector<std::filesystem::path> &effect_files, const wchar_t *name, int id)
{
	for (const std::filesystem::path &file : effect_files)
		if (_wcsicmp(file.filename().c_str(), name) == 0)
		{
			reshade::log::message(reshade::log::level::info, "Using '%s' instead of the built-in effect.", file.u8string().c_str());
			return;
		}

	const reshade::resources::data_resource fx = reshade::resources::load_data_resource(id);
	const reshade::resources::data_resource fxh = reshade::resources::load_data_resource(IDR_MFG_RESHADE_FXH);

	uint64_t hash = 14695981039346656037ull;
	for (const reshade::resources::data_resource &r : { fx, fxh })
		for (size_t i = 0; i < r.data_size; ++i)
			hash = (hash ^ static_cast<const uint8_t *>(r.data)[i]) * 1099511628211ull;
	wchar_t temp[MAX_PATH + 1] = L"", key[32];
	GetTempPathW(MAX_PATH, temp);
	swprintf_s(key, L"%016llx", static_cast<unsigned long long>(hash));

	std::error_code ec;
	const std::filesystem::path dir = std::filesystem::path(temp) / L"MFGUnlockManager" / L"effects" / key;
	std::filesystem::create_directories(dir, ec);
	if (!write_if_changed(dir / L"ReShade.fxh", fxh) || !write_if_changed(dir / name, fx))
	{
		reshade::log::message(reshade::log::level::error, "Failed to write the built-in effect to '%s'!", dir.u8string().c_str());
		return;
	}
	effect_files.push_back(dir / name);
}

void mfg::add_effects(std::vector<std::filesystem::path> &effect_files)
{
	if (feeder_active())
		add_effect(effect_files, L"DLSS5_Feed.fx", IDR_MFG_FEED_FX);
	// Eigene Bildverbesserung; läuft auf jeder Karte und auch ohne den Feeder
	bool picture = true;
	reshade::global_config().get("MFG_UNLOCK", "Picture", picture);
	if (picture)
		add_effect(effect_files, L"MFG_Bild.fx", IDR_MFG_BILD_FX);
}
