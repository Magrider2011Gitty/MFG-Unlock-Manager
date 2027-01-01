// Eigene DLSS-5-Stufe: reine Regeln, ohne Windows und ohne NVIDIA prüfbar
#pragma once
#include <cstdint>

namespace mfg_nr
{
	// Was die Stufe über die Bilddaten eines Bildes wissen muss. Größen in Pixeln.
	struct Size { uint32_t w = 0, h = 0; };
	struct Shape
	{
		Size color, output, depth, motion;
		bool hdr = false;              // Farbe außerhalb 0–1 (scRGB, PQ)
		bool same_format = true;       // Farbe und Ausgabe lassen sich direkt kopieren
		float mv_scale_x = 1, mv_scale_y = 1;
	};

	enum class Check { ok, no_color, no_output, size_differs, no_depth, no_motion, aux_too_big, hdr, bad_scale };

	// Laut NVIDIAs Beispiel (nvpro-samples/vk_gltf_renderer, docs/denoising.md): Farbe nach dem Tonemapping, 0–1, in Bildschirmgröße.
	// Ohne Tiefe und Bewegung flackert das Ergebnis, deshalb sind beide hier Pflicht.
	inline Check check(const Shape &s)
	{
		if (s.color.w == 0 || s.color.h == 0) return Check::no_color;
		if (s.output.w == 0 || s.output.h == 0) return Check::no_output;
		if (s.color.w != s.output.w || s.color.h != s.output.h) return Check::size_differs;
		if (s.hdr) return Check::hdr;
		if (s.depth.w == 0 || s.depth.h == 0) return Check::no_depth;
		if (s.motion.w == 0 || s.motion.h == 0) return Check::no_motion;
		if (s.depth.w > s.color.w || s.depth.h > s.color.h || s.motion.w > s.color.w || s.motion.h > s.color.h) return Check::aux_too_big;
		if (!(s.mv_scale_x * 0 == 0) || !(s.mv_scale_y * 0 == 0)) return Check::bad_scale;   // NaN oder unendlich
		return Check::ok;
	}
	inline const char *text(Check c)
	{
		switch (c)
		{
		case Check::ok:           return "ok";
		case Check::no_color:     return "no colour";
		case Check::no_output:    return "no output";
		case Check::size_differs: return "colour and output differ in size";
		case Check::no_depth:     return "no depth";
		case Check::no_motion:    return "no motion vectors";
		case Check::aux_too_big:  return "depth or motion larger than the picture";
		case Check::hdr:          return "HDR picture (the model wants 0-1)";
		case Check::bad_scale:    return "motion scale is not a number";
		}
		return "?";
	}

	// Bewegung liegt in Pixeln ihrer eigenen Auflösung vor; gebraucht wird sie in Bildschirmpixeln
	inline float motion_scale(uint32_t display, uint32_t motion, float own) { return motion == 0 ? own : own * static_cast<float>(display) / static_cast<float>(motion); }

	// Regler wie in NVIDIAs Beispiel, alle 0–1
	struct Settings { float intensity = 1, tone = 1, structure = 1, skin = 1; uint32_t preset = 0; bool auto_mask = false; };
	inline float unit(float v) { return v > 0 ? (v < 1 ? v : 1) : 0; }   // NaN wird 0
	inline Settings clean(Settings s) { s.intensity = unit(s.intensity); s.tone = unit(s.tone); s.structure = unit(s.structure); s.skin = unit(s.skin); return s; }

	// Darf diese Stufe laufen? Entschieden wird nach NVIDIAs eigener Auskunft, nie nach dem Namen der Karte:
	// So gehen kommende Karten von selbst, und die RTX 40, sobald NVIDIA sie freigibt.
	struct Facts { bool interface_built = false, file_found = false, file_genuine = false, asked = false, available = false; };
	enum class Ready { yes, no_interface, no_file, file_changed, not_asked, not_available };
	inline Ready ready(const Facts &f)
	{
		if (!f.interface_built) return Ready::no_interface;
		if (!f.file_found) return Ready::no_file;
		if (!f.file_genuine) return Ready::file_changed;
		if (!f.asked) return Ready::not_asked;
		return f.available ? Ready::yes : Ready::not_available;
	}
	inline const char *text(Ready r)
	{
		switch (r)
		{
		case Ready::yes:           return "ready";
		case Ready::no_interface:  return "built without NVIDIA's DLSS 5 interface (not public yet)";
		case Ready::no_file:       return "nvngx_dlssnr.dll not found";
		case Ready::file_changed:  return "nvngx_dlssnr.dll is not NVIDIA's unchanged file";
		case Ready::not_asked:     return "driver not asked yet";
		case Ready::not_available: return "the driver does not offer DLSS 5 on this card";
		}
		return "?";
	}

	// Verlauf verwerfen: erstes Bild, neue Größe, Aussetzer oder ausdrücklicher Wunsch. Nach drei Fehlern in Folge ist Schluss.
	class History
	{
	public:
		bool reset_for(Size s, uint64_t frame, bool wanted)
		{
			const bool r = wanted || !_ran || s.w != _size.w || s.h != _size.h || frame != _frame + 1;
			_size = s; _frame = frame;
			return r;
		}
		void drop() { _ran = false; }   // dieses Bild fiel aus
		void done(bool ok) { _ran = ok; _fails = ok ? 0 : _fails + 1; }
		bool given_up() const { return _fails >= 3; }
	private:
		Size _size; uint64_t _frame = 0; bool _ran = false; int _fails = 0;
	};
}
