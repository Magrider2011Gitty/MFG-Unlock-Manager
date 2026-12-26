// ReShade mit MFG – fest eingebaute Teile des MFG Unlock Managers (MIT-Lizenz)
#pragma once
#include <filesystem>
#include <string>
#include <vector>

namespace mfg
{
	// Eingebaute Add-ons anmelden bzw. abmelden (aus reshade::load_addons / unload_addons)
	void load(const std::vector<std::string> &disabled_addons);
	void unload();
	// Liegt noch die Einzeldatei eines eingebauten Teils im Ordner? Dann nicht zusätzlich laden.
	bool replaces_file(const std::filesystem::path &file);
	// Der Feeder-Effekt steckt in der DLL: für den Übersetzer als Datei bereitstellen
	void add_effects(std::vector<std::filesystem::path> &effect_files);
	// ReShade wird entladen, während das Spiel weiterläuft
	void detach();
}
