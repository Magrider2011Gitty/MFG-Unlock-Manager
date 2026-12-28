// ReShade mit MFG – ruhiger Spielstart, Fehlerschreiber und RenoDX-Schalter (MIT-Lizenz, MFG Unlock Manager)
#pragma once

namespace mfg
{
	// Manche Spiele (Red Dead Redemption) legen beim Start mehrere Grafikgeräte an und verwerfen sie wieder. ReShade
	// entlädt und lädt dabei jedes Mal alle Add-ons, mitten in deren laufende Hintergrundarbeit. Solange das Spiel noch
	// kein Bild gezeigt hat, bleiben sie deshalb geladen. [MFG_UNLOCK] KeepAddons=0 schaltet das ab.
	bool keep_addons();    // unload_addons: nichts entladen?
	bool addons_kept();    // load_addons: sind sie noch da?

	// Schreibt abgefangene Speicherfehler mit Verursacher in die ReShade.log. Spiele mit eigenem Absturzmelder zeigen
	// dafür ein Fehlerfenster, obwohl nichts abgestürzt ist; sonst wüsste niemand, von wem sie kommen.
	void guard_start();
	void guard_flush();
	void guard_stop();
	void present();

	// RenoDX DLSS5 im laufenden Spiel umschalten: Es nimmt das nur über seine Taste an.
	void renodx_log(const char *message);      // liest den wahren Zustand aus seinen Meldungen
	int  renodx_state();                       // 1 an, 0 aus, -1 unbekannt
	bool renodx_toggle(int key);               // löst seine Taste aus, ohne dass das Spiel etwas davon merkt
	bool renodx_busy();                        // ausgelöst, aber noch nicht beantwortet
	bool renodx_failed();                      // die letzte Auslösung blieb ohne Antwort
	bool fake_key(int key, const void *caller);
}
