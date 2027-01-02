<p align="center"><img src="docs/bilder/header.svg" alt="MFG Unlock Manager: smoother and better-looking games, one switch each" width="100%"></p>

<p align="center"><a href="README.md">Deutsch</a> · <b>English</b></p>

<p align="center">
<a href="../../releases/latest"><b>⬇ Download the latest version</b></a> · <a href="LIESMICH.md">Manual and changelog (German)</a> · <a href="../../issues">Report a problem</a>
</p>

MFG Unlock Manager is a free Windows program for single-player games. It finds your installed games, shows what each one can do, and sets it up with one switch. Everything can be removed again.

![Simple view: games on the left, switches in two groups on the right](docs/bilder/simple.png)

## What runs on which card?

**Free option: not tied to NVIDIA** (blue in the tool, labelled “FREE”)

| Switch | What it does | Cards | Technology by |
|---|---|---|---|
| **Better picture** | smooths edges, sharpens, clears up the picture | any | this project |
| **More frames with FSR** | 2x | any | AMD |
| **More frames with XeSS** | 2x | any | Intel |
| **More frames with ANR** (beta) | up to 6x | RTX 20 to 50, GTX 16, Radeon RX 5000 and newer, Intel Arc | Apex Compute |
| **Modernize an old game** | translates DirectX 8 and 9 to Vulkan | any with a current Vulkan driver | DXVK |

**NVIDIA option** (green in the tool, labelled “NVIDIA”)

| Switch | What it does | Cards |
|---|---|---|
| **More frames with MFG** | Multi Frame Generation up to 6x | RTX 40 (RTX 50 does this without the tool) |
| **AI picture with DLSS 5** | a neural network recalculates light and surfaces, costs a lot of performance | officially RTX 50; on RTX 40 unofficially, with a modified file from a third party |

What works depends on the game. “More frames” usually needs a DirectX 12 game with DLSS, FSR or XeSS, and some games manage 2x at most. The tool tells you before you switch anything on.

## In the game

<img src="docs/bilder/f8-menue.png" alt="In-game menu (German)" width="270" align="right">

**F8** opens a menu inside the game, in fullscreen too. It is available in English and German:

- switch DLSS 5 on and off, set strength, style, details and colour
- picture profiles “Soft”, “Standard” and “Strong”
- our own picture improvement
- comparison pictures with and without DLSS 5

| Key | Effect |
|---|---|
| **F8** | open and close the menu |
| **F6** | DLSS 5 on/off (games with their own DLSS) |
| **F11** | ANR's in-between frames on/off |
| **Ctrl + F8** | take a comparison picture |

A short notice shows what is currently on.

<br clear="right">

## Our own picture improvement

An effect of our own that needs neither NVIDIA nor AI. Left without, right at “Strong” (enlarged detail from our test program, not a game):

![Comparison: stair-stepped edges are smoothed, the pattern becomes clearer](docs/bilder/bildverbesserung.png)

## For those who want more

One click on **“Expert”** shows every setting, component and check (pictured in German).

![Expert view with components, checklist and settings](docs/bilder/profi.png)

- **Mods at a glance:** what is in the game folder, where it came from and what gets in each other's way. Single mods can be paused with a switch.
- **Diagnostics:** reads the logs after you play and names the cause when something did not work.
- **Working state:** the tool remembers what a game ran with and can go back to it.
- **Pinned versions:** hold back or undo new component versions for single games.
- **Backup:** to a NAS or a second drive, restoring works offline.
- **Older games:** including 32-bit games with DirectX 8 and 9.

## Getting started

1. Download and run [`MFG-Unlock-Manager.exe`](../../releases/latest) (Windows 10 or 11, 64-bit). Nothing gets installed.
2. Pick a game on the left, switch on what you want on the right.
3. Start the game. For MFG and ANR also switch on **DLSS Frame Generation** in the game.

Don't like it? **“Remove everything from this game”** takes out everything the tool set up and restores the saved original files.

> Windows warns on first start because the file is not signed: “More info” › “Run anyway”. GitHub builds every version from the source code here; the logs are under [Actions](../../actions).

## Good to know

- **Single-player games only.** Online games with anti-cheat may ban you. If the tool detects such protection, the simple view locks every switch.
- **No miracle at low frame rates:** in-between frames make motion smoother, but the controls do not respond faster. It works best from about 60 real frames per second.
- **Unofficial:** this project is not affiliated with NVIDIA, AMD, Intel or any project named below. Files from NVIDIA and ANR are not in this repository.
- Use at your own risk.

## Built on

[ReShade](https://github.com/crosire/reshade) · [OptiScaler](https://github.com/optiscaler/OptiScaler) · [DXVK](https://github.com/doitsujin/dxvk) · [DLSS5-Feeder](https://github.com/jlrouzies-fr/DLSS5-Feeder) · [DLSS5-Bridge](https://github.com/NIGos/dlss5-bridge) · [MFGAdaUnlock-RenoDx](https://github.com/mavismmg/MFGAdaUnlock-RenoDx) · [ANR](https://github.com/apex-compute/ANR)

Thanks to everyone working on them. We build several of them from source and keep a copy of that source, so the tool keeps working if a project disappears. Licences come with the packages.
