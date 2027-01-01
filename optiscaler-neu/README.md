# OptiScaler für ANR (eigener Build)

Inoffizieller Build mit einer kleinen Änderung (`patches/0001`: Die Umschalttaste für Frame Generation wirkt mit jeder Streamline-Fassung, nicht erst ab 2.7.1) von [OptiScaler](https://github.com/optiscaler/OptiScaler) (GPL-3.0) aus dem Hauptzweig; welcher Stand, steht in `VERSIONEN`.
Das Tool nimmt ihn nur für „Frame Generation ohne MFG-Addon › ANR“. Für alles andere bleibt es bei der fertigen Fassung (`optiscaler-mfg`).

- Warum: Erst dieser Stand lädt fremde Frame-Generation-Bausteine aus `OptiScaler\custom\<Name>\dlssg` (Einstellung `FGNvngxReplacement`).
- Nicht dabei: Microsofts `D3D12Core.dll`, NVIDIA-Dateien, ANR selbst. ANR lädt das Tool direkt vom Hersteller.
- Der Quellcode dazu liegt als `OptiScaler-Quellcode-….tar.gz` im selben Release, ohne die Fremdprojekte unter `external`, die `.gitmodules` nennt.

Sobald OptiScaler das in einem eigenen Release hat, kann diese zweite Fassung entfallen.
