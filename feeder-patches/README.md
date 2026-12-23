# Eigene Anpassungen am DLSS5-Feeder

Der Workflow `.github/workflows/feeder.yml` baut den DLSS5-Feeder (MIT, © Jean-Laurent Rouzies) aus dem Quellcode
und wendet vorher jede `*.patch`-Datei aus diesem Ordner an. Passt ein Patch nicht zur gebauten Feeder-Version,
wird er übersprungen (Warnung im Build), der Build läuft trotzdem.

| Patch | Zweck |
|---|---|
| `0001-mode-inert-label.patch` | Im Overlay heißt der Modus „Inert“ jetzt „Inert (OFF – feeds nothing, starts no host)“, damit er nicht versehentlich gewählt wird (CoD4, Dez. 2026: Helfer startete deshalb nie). |

Neuen Patch erstellen: Feeder-Repo klonen, ändern, `git diff > feeder-patches/000N-name.patch`.
