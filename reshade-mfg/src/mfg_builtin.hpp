// Vorspann für Add-on-Quellen, die unverändert in die DLL kompiliert werden (MIT-Lizenz)
#pragma once
#include <windows.h>
#include <process.h>
#include <imgui.h>
#include <reshade.hpp>

extern HMODULE g_module_handle;

namespace reshade
{
	namespace internal
	{
		inline HMODULE get_reshade_module_handle() { return g_module_handle; }
	}
	// Angemeldet hat das Add-on schon mfg_bundle.cpp
	inline bool mfg_register_addon(HMODULE) { return true; }
	inline void mfg_unregister_addon(HMODULE) {}
}
#define register_addon   mfg_register_addon
#define unregister_addon mfg_unregister_addon
// MinHook gehört hier ReShade selbst: Ein Uninitialize des Feeders würde auch ReShades eigene Haken entfernen
#define MH_Uninitialize() MH_OK
