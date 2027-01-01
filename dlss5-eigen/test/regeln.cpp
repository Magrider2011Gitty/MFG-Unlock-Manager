// Prüft die reinen Regeln: g++ -std=c++17 regeln.cpp && ./a.out
#include "../src/mfg_nr_rules.hpp"
#include <cmath>
#include <cstdio>
using namespace mfg_nr;
static int bad = 0;
static void must(bool ok, const char *t) { std::printf("CMP %s %s\n", ok ? "✓" : "✗", t); bad += !ok; }
int main()
{
	Shape s; s.color = s.output = { 2560, 1440 }; s.depth = s.motion = { 1280, 720 };
	must(check(s) == Check::ok, "volle Bilddaten, Tiefe und Bewegung in halber Auflösung");
	{ Shape x = s; x.depth = {}; must(check(x) == Check::no_depth, "ohne Tiefe nicht"); x = s; x.motion = {}; must(check(x) == Check::no_motion, "ohne Bewegung nicht"); }
	{ Shape x = s; x.hdr = true; must(check(x) == Check::hdr, "HDR wird abgelehnt"); x = s; x.output = { 1920, 1080 }; must(check(x) == Check::size_differs, "andere Ausgabegröße wird abgelehnt"); }
	{ Shape x = s; x.mv_scale_x = NAN; must(check(x) == Check::bad_scale, "kaputter Maßstab wird abgelehnt"); x = s; x.depth = { 4000, 100 }; must(check(x) == Check::aux_too_big, "zu große Tiefe wird abgelehnt"); }
	must(motion_scale(2560, 1280, 1) == 2 && motion_scale(2560, 2560, -1) == -1, "Bewegung in Bildschirmpixel umgerechnet");
	Facts f; must(ready(f) == Ready::no_interface, "ohne NVIDIAs Schnittstelle aus"); f.interface_built = true; must(ready(f) == Ready::no_file, "ohne Datei aus"); f.file_found = true;
	must(ready(f) == Ready::file_changed, "veränderte Datei wird nie benutzt"); f.available = true; must(ready(f) == Ready::file_changed, "auch nicht, wenn der Treiber ja sagt"); f.file_genuine = true;
	must(ready(f) == Ready::not_asked, "erst den Treiber fragen"); f.asked = true; must(ready(f) == Ready::yes, "Treiber sagt ja: läuft, egal welche Karte"); f.available = false; must(ready(f) == Ready::not_available, "Treiber sagt nein: aus");
	Settings c; c.intensity = 7; c.tone = -1; c.skin = NAN; c = clean(c); must(c.intensity == 1 && c.tone == 0 && c.skin == 0 && c.structure == 1, "Regler bleiben zwischen 0 und 1");
	History h; must(h.reset_for({ 8, 8 }, 1, false), "erstes Bild ohne Verlauf"); h.done(true); must(!h.reset_for({ 8, 8 }, 2, false), "zweites Bild mit Verlauf"); h.done(true);
	must(h.reset_for({ 8, 8 }, 9, false), "nach einem Aussetzer ohne Verlauf"); h.done(true); must(h.reset_for({ 9, 8 }, 10, false), "neue Größe ohne Verlauf");
	h.done(false); h.done(false); must(!h.given_up(), "zwei Fehler sind erlaubt"); h.done(false); must(h.given_up(), "drei Fehler in Folge: aus");
	return bad;
}
