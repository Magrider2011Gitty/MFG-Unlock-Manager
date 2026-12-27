# Eigene Anpassungen am DLSS5-Feeder

Der Workflow `.github/workflows/feeder.yml` baut den DLSS5-Feeder (MIT, © Jean-Laurent Rouzies) aus dem Quellcode
und wendet vorher jede `*.patch`-Datei aus diesem Ordner an. Passt ein Patch nicht zur gebauten Feeder-Version,
wird er übersprungen (Warnung im Build), der Build läuft trotzdem.

| Patch | Zweck |
|---|---|
| `0001-mode-inert-label.patch` | Im Overlay heißt der Modus „Inert“ jetzt „Inert (OFF – feeds nothing, starts no host)“, damit er nicht versehentlich gewählt wird (CoD4, Dez. 2026: Helfer startete deshalb nie). |
| `0002-cfg-spaces.patch` | `dlss5-feed.cfg` darf Leerzeichen um das „=“ haben. Vorher wurden solche Zeilen stillschweigend ignoriert. |
| `0003-restore-matches-late-output.patch` | Über den 64-Bit-Helfer kommt das DLSS-5-Bild ein Bild später zurück. „Restore“ legt jetzt die Details des dazu passenden Bildes darüber, nicht die des nächsten (Nachziehen). |
| `0004-fit-solver-compiles-fast.patch` | ReShade 6.9 brauchte für den Effekt rund 5 Minuten und fast den ganzen Speicher eines 32-Bit-Spiels. Schuld war eine einzige Schleife, deren 920 Runden der HLSL-Compiler vorab durchspielte. Die Rechnung bleibt gleich. |
| `0005` | Anschlüsse für den fest eingebauten Feeder in „ReShade mit MFG“ (eigenes Menü, F8). |
| `0006-vulkan-exit-is-clean.patch` | Beim Beenden eines Vulkan-Spiels (auch über DXVK) gab der Feeder seine Bilder frei, als ReShade das Gerät schon aus seiner Liste gestrichen hatte: Absturz beim Beenden (CoD4, Dez. 2026). „ReShade mit MFG“ räumt deshalb in anderer Reihenfolge auf (`reshade-mfg/patches/0003`). |
| `0007-exact-camera-motion.patch` | Eigene Bewegungserkennung: Aus Tiefenbild und 920 verfolgten Punkten wird jedes Bild die genaue Kamerabewegung berechnet (11 Zahlen, auch beim Laufen und Wackeln). Sie gilt überall, wo sie den Bildpunkt erklärt; Waffe, Anzeigen und Figuren behalten ihre eigene Bewegung. Auf fünf künstlichen Szenen mit bekannter Bewegung sinkt der Anteil falscher Vektoren von 9,4 auf 5,9 %. Ohne brauchbare Tiefe bleibt alles wie vorher. Ersetzt das alte, abgeschaltete Kameramodell (und damit die Schleife aus `0004`). |
| `0008-own-dlss-is-seen-in-time.patch` | Ob ein DirectX-12-Spiel eigenes DLSS mitbringt, wird an den Dateien erkannt (`sl.dlss.dll` neben EXE oder `sl.interposer.dll`, oder `NativeDlss` in der ReShade.ini) und nicht erst, wenn das Spiel sie geladen hat. In Red Dead Redemption passiert das erst beim Laden des Spielstands; der Feeder hatte NGX da schon belegt, und das Spiel stürzte ab. |

Nach jeder Änderung an den Patches die Zahl in `REVISION` erhöhen: Daran erkennt das Tool den neuen Build.

Neuen Patch erstellen: Feeder-Repo klonen, ändern, `git diff > feeder-patches/000N-name.patch`.
