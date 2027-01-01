// Anschluss an NVIDIAs DLSS 5. Die öffentliche Schnittstelle fehlt noch (Stand 01.01.2027: Streamline 2.14.16, DLSS 310.9.16).
// Hier wird nichts geraten: keine aus der DLL gelesenen Namen, keine undokumentierten Nummern.
// Sobald NVIDIA den Kopf veröffentlicht, meldet das die Frühwarnung. Dann kommt hier ein „Model“ hinein (Zuordnung: README.md).
#pragma once
#include "mfg_nr_stage.hpp"

#if defined(__has_include)
#if __has_include(<nvsdk_ngx_helpers_dlssnr.h>) || __has_include(<nvsdk_ngx_helpers_dlssnr_d3d.h>) || __has_include(<sl_dlss_nr.h>)
#pragma message("NVIDIAs DLSS-5-Schnittstelle ist da: mfg_nr_nvidia.hpp kann jetzt fertig werden.")
#endif
#endif

namespace mfg_nr
{
	constexpr bool interface_built = false;
	inline Model *create_nvidia_model() { return nullptr; }
}
