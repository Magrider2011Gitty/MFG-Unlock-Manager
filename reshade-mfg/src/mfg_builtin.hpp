// Vorspann für Add-on-Quellen, die unverändert in die DLL kompiliert werden (MIT-Lizenz)
#pragma once
#include <windows.h>
#include <process.h>
#include <imgui.h>
#include <reshade.hpp>
#include <MinHook.h>

// ReShade schaltet Teile von windows.h ab (NOMENUS, NOKEYSTATES), die der Feeder braucht
#ifndef MK_LBUTTON
#define MK_LBUTTON 0x0001
#define MK_RBUTTON 0x0002
#define MK_SHIFT   0x0004
#define MK_CONTROL 0x0008
#define MK_MBUTTON 0x0010
#endif
#ifndef SC_CLOSE
#define SC_CLOSE 0xF060
#endif
#define ImDrawFlags_RoundCornersLeft ImDrawFlags_RoundLeft   // älterer Name (Probe)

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
