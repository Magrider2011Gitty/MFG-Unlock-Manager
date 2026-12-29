// ReShade mit MFG – Vergleichsbilder mit und ohne DLSS 5 (MIT-Lizenz, MFG Unlock Manager)
#pragma once
#include <functional>
#include <string>

namespace reshade::api { struct effect_runtime; }

namespace mfg
{
	// Jedes Bild, nach den Effekten und vor allen Einblendungen. „grab“ liest das Bild als RGBA mit 8 Bit.
	void compare_present(reshade::api::effect_runtime *runtime, unsigned width, unsigned height, bool hdr, const std::function<bool(void *)> &grab);

	// Der Ablauf (umschalten, warten, aufnehmen) gehört zum Menü, das den Schalter kennt (mfg_panel.h)
	void compare_step_with(void (*step)(reshade::api::effect_runtime *));
	void compare_grab(int slot);                      // 0 = ohne DLSS 5, 1 = mit; beim nächsten Bild
	int  compare_grabbed(int slot);                   // 1 aufgenommen, 0 steht noch aus, -1 geht hier nicht
	void compare_drop();
	void compare_save(const char *folder, bool english);   // im Hintergrund; leerer Ordner = Bilder\MFG Vergleich
	int  compare_saved(std::string &where);           // 1 fertig, 0 läuft noch, -1 fehlgeschlagen

	void toast(const char *title, const char *sub, bool good);   // Einblendung oben rechts (mfg_probe.cpp)
}
