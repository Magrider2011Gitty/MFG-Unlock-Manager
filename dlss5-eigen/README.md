# Eigene DLSS-5-Stufe (zurückgestellt, nicht im Tool)

Ruht, bis NVIDIA die Schnittstelle öffentlich anbietet.

Ziel: DLSS 5 ohne RenoDX, über NVIDIAs offiziellen Weg und mit NVIDIAs unveränderter Datei. Für RTX 50 und neuer, und für RTX 40, sobald NVIDIA sie freigibt.

## Stand am 01.01.2027
| Teil | Stand |
|---|---|
| Bilddaten prüfen, Bewegung umrechnen, Verlauf verwerfen (`mfg_nr_rules.hpp`) | fertig, geprüft |
| Ablauf in Direct3D 12 mit Rückfall auf das Spielbild (`mfg_nr_stage.hpp`) | fertig, mit Platzhalter-Modell auf WARP geprüft |
| Echtheit der NVIDIA-Datei (`mfg_nr_trust.hpp`) | fertig, geprüft |
| Anschluss an NVIDIA (`mfg_nr_nvidia.hpp`) | **fehlt**: NVIDIAs Schnittstelle ist nicht öffentlich |
| Einbau in „ReShade mit MFG“ | offen |
| Lauf auf einer echten Karte | offen |

Öffentlich sind bisher nur der Name `sl.dlss_nr` und die Nummer `kFeatureDLSS_NR = 1004` in Streamline 2.14. Kopfdatei, Anleitung, Plug-in und Laufzeitdatei fehlen dort. `fruehwarnung.yml` sieht jede Woche nach und legt ein Issue an, sobald sie auftauchen.

## Regeln
- Nur NVIDIAs Datei mit gültiger Unterschrift. Veränderte Fassungen werden abgelehnt.
- Ob eine Karte DLSS 5 kann, sagt der Treiber. Hier steht keine Liste mit Kartennamen.
- Keine aus der DLL gelesenen Namen oder Nummern. Die Zuordnung unten stammt aus NVIDIAs öffentlichem Beispiel.
- NVIDIA-Dateien kommen nicht in dieses Repo.

## Zuordnung
Quelle: [nvpro-samples/vk_gltf_renderer](https://github.com/nvpro-samples/vk_gltf_renderer) (Apache-2.0), `docs/denoising.md` und `src/dlss.cpp`. Das Beispiel nutzt Vulkan; ob die Namen für Direct3D 12 gleich lauten, zeigt erst die Kopfdatei.

| Bei uns | Bei NVIDIA | Hinweis |
|---|---|---|
| `Frame::color` | `pInColor` | nach dem Tonemapping, 0–1, Bildschirmgröße. HDR stört das Modell. |
| `Frame::output` | `pInOutput` | im Beispiel ein Fließkomma-Zwischenbild, danach zurückkopiert |
| `Frame::depth`, `depth_reversed` | `pInDepth`, `InDepthInverted` | ohne Tiefe flackert es |
| `Frame::motion`, `mv_scale_*` | `pInMVec`, `InMVecScaleX/Y` | in Bildschirmpixeln |
| `Frame::reset` | `InReset` | |
| `Settings::intensity`, `tone`, `structure`, `skin` | `InIntensity`, `InLocalToneStrength`, `InLocalStructureStrength`, `InSkinStructureStrength` | 0–1 |
| `Settings::preset` | `DLSSNR.Hint.Render.Preset` | beim Anlegen, Wechsel legt neu an |
| `Settings::auto_mask` | `InUseAutoMask` | |

## Einbaustelle
Im Feeder geht jedes Bild durch `SafeEvaluateDLSS`. Dort liegen Farbe, Tiefe, Bewegung und Ausgabe in denselben Zuständen vor, die `Stage::run` erwartet. Bei `Result::crashed` muss der Aufrufer die Befehlsliste wegwerfen (`AbortCommands`).
