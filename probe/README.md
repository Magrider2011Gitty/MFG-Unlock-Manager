# MFG Probe

Kleines ReShade-Add-on (MIT) des MFG Unlock Managers. Es läuft im Spiel neben den anderen Add-ons und

- schreibt jede Sekunde `%TEMP%\MFGUnlockManager\probe\<pid>.json` (API, Auflösung, FPS, Tiefenpuffer/MSAA, Effekte mit Zustand),
- liest Befehle aus `<pid>.cmd` (Zeilen, Tab-getrennt):
  - `toast <Titel> <Untertitel> <RRGGBB> <Sekunden>`
  - `toggle <Technik@Datei>` / `set <Technik@Datei> <0|1>`
  - `fps <0|1>`
- zeichnet Einblendungen über das ReShade-Overlay (auch im exklusiven Vollbild),
- optional: Umschalttaste aus `ReShade.ini`:

```ini
[MFGProbe]
ToggleKey=117          ; VK-Code, 117 = F6
ToggleCtrl=0
ToggleShift=0
ToggleAlt=0
ToggleTechnique=DLSS5_Feed
ShowFps=0
```

Es verändert keine DLSS-/NVIDIA-Dateien und greift nicht in Treiber oder Spielcode ein.

## Bauen

Automatisch über `.github/workflows/build.yml` (Job `probe`, MSVC x64 + x86 gegen das ReShade-SDK `v6.8.0`).
Von Hand (Developer Command Prompt für VS):

```bat
git clone --depth 1 --branch v6.8.0 https://github.com/crosire/reshade.git reshade-sdk
git -C reshade-sdk submodule update --init --depth 1 deps/imgui
cl /nologo /utf-8 /O2 /MT /EHsc /std:c++17 /LD /I reshade-sdk\include /I reshade-sdk\deps\imgui probe\src\probe.cpp /Fe:mfg-probe.dll /link user32.lib
ren mfg-probe.dll mfg-probe.addon64
```

Für 32-Bit dasselbe in der „x86 Native Tools“-Eingabeaufforderung, Ergebnis `mfg-probe.addon32`.
