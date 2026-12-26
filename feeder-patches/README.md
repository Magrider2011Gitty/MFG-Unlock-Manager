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

Nach jeder Änderung an den Patches die Zahl in `REVISION` erhöhen: Daran erkennt das Tool den neuen Build.

Neuen Patch erstellen: Feeder-Repo klonen, ändern, `git diff > feeder-patches/000N-name.patch`.
