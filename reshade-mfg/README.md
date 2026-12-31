# ReShade mit MFG

Inoffizieller Build von [ReShade](https://github.com/crosire/reshade) (BSD-3-Clause, Copyright Patrick Mours) mit fest eingebautem
[DLSS5-Feeder](https://github.com/jlrouzies-fr/DLSS5-Feeder) (MIT, Copyright Jean-Laurent Rouzies), der MFG Probe und einem eigenen Menü im Spiel (F8).
Nur für Einzelspieler-Spiele. Fehler bitte hier melden, nicht bei den Originalprojekten.

| Datei | Zweck |
|---|---|
| `VERSIONEN` | Welche Fassungen gebaut werden. Nach jeder Änderung `REV` erhöhen. |
| `patches/0001-loops-compile-fast.patch` | ReShade 6.9 gibt Schleifen als `[loop]` an den HLSL-Compiler, der sie dann vorab durchspielt (Minuten, viel Speicher). Hier wieder `[fastopt]` wie in 6.8. |
| `patches/0002-built-in-feeder-and-probe.patch` | Meldet die eingebauten Teile an, lädt ihre Einzeldateien nicht doppelt und stellt den eingebetteten Effekt bereit. |
| `src/mfg_bundle.*` | Lebenszyklus der eingebauten Teile. |
| `src/mfg_feed32/64.cpp`, `mfg_probe.cpp` | Kompilieren die unveränderten Add-on-Quellen in die DLL. |
| `src/mfg_panel.h` | Das Menü im Spiel. |
| `src/MFG_Bild.fx` | Eigene Bildverbesserung ohne NVIDIA: Kanten glätten, Schärfe, Klarheit, Kontrast, Farbe. |
| `pruefen.ps1` | Prüfung nach jedem Bau in einem Testprogramm. |

Schalter in `ReShade.ini`: `[MFG_UNLOCK] Feeder=1` (ohne ihn bleibt der Feeder aus), `Probe=0`, `Picture=0` (eigene Bildverbesserung nicht laden), `Language=de|en`, `NativeDlss=0|1` (Spiel hat eigenes DLSS; das Tool trägt 2 ein, wenn es welches in den Spielordnern findet: Der Schalter im Menü steuert dann RenoDX statt des Feeder-Effekts; normalerweise automatisch).
