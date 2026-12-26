# DXVK mit MFG

Eigener Build von [DXVK](https://github.com/doitsujin/dxvk) (zlib-Lizenz) als offene Alternative zu dgVoodoo2.

- `VERSIONEN`: DXVK-Fassung und unsere Revision (`REV` nach jeder Änderung erhöhen).
- `patches/0001-…`: Liegt `MFG_ReShade.json` neben der `d3d9.dll`, wird der Ordner per `VK_ADD_IMPLICIT_LAYER_PATH` beim Vulkan-Loader angemeldet. So lädt ReShade ohne Registry-Eintrag. Andere ReShade-Schichten aus der Registry werden nur für diesen Prozess ausgeblendet (`VK_LOADER_LAYERS_DISABLE`), denn ReShade erlaubt nur eine Instanz. Der Loader übergeht die Variable, wenn das Spiel als Administrator läuft.
- `pruefen.ps1`: Test auf GitHub mit Software-Vulkan (Mesa lavapipe) und `tools/d3d9test`.
- Quellen kommen über `tools/quelle.sh`: erst Original, sonst Release `quellen` in diesem Repo (Workflow „Quellen sichern“).

Nicht prüfbar ohne NVIDIA-Karte: der Bildaustausch mit dem 64-Bit-Helfer und DLSS 5 selbst.
