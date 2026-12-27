# OptiScaler (eigener Build)

[OptiScaler](https://github.com/optiscaler/OptiScaler) (GPL-3.0, © die OptiScaler-Autoren), selbst aus dem Quellcode gebaut
(Workflow „OptiScaler bauen“). Welche Fassung, steht in `VERSIONEN`. Eigene Änderungen lägen als `patches/*.patch` hier; zurzeit gibt es keine.

Dies ist kein offizieller Build. Fehler bitte nicht dort melden, bevor sie auch mit dem Original auftreten.

**Quellcode (GPL-3.0, § 6):** genau die Fassung aus `VERSIONEN` beim Original, dazu `patches/` und der Workflow
`.github/workflows/optiscaler.yml`. Eine Kopie mit allen Untermodulen liegt im Release
[`quellen`](../../../releases/tag/quellen) als `optiscaler-<Fassung>.tar.gz`. Darin fehlen absichtlich:

| Fehlt | Warum | Woher beim Bauen |
|---|---|---|
| `external/nvngx_dlss_sdk` (NVIDIA-Header) | NVIDIA erlaubt keine Weitergabe ohne Vertrag | https://github.com/NVIDIA/DLSS, angepasst durch `nvidia-header.sh` |
| Microsoft-Programme in `shader_tools`, `D3D12Core.dll` | Microsofts Bedingungen | werden zum Bauen nicht gebraucht |

**Im Paket liegen** neben `OptiScaler.dll` und `OptiScaler.ini` die unveränderten Laufzeitdateien von AMD (FidelityFX) und Intel (XeSS),
die beide zur Weitergabe freigegeben sind; ihre Lizenzen stehen im Ordner `Licenses`. Gegenüber dem Original fehlen:

| Fehlt | Wofür das Original sie mitbringt |
|---|---|
| `D3D12_Optiscaler\D3D12Core.dll` (Microsoft) | FSR 4 auf älteren Windows-Fassungen |
| `fakenvapi.dll` | Reflex/Anti-Lag auf AMD- und Intel-Karten |
| `dlssg_to_fsr3_amd_is_better.dll` | DLSS-Frame-Generation über FSR 3 auf Karten ohne eigene |

Auf RTX-40-Karten wird davon nichts gebraucht.
