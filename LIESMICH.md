# MFG Unlock Manager 3.25

Windows-Tool, das Multi Frame Generation (3x–6x) auf **RTX-40-Karten** einrichtet. Es liest deine Spielebibliotheken aus, lädt die benötigten Dateien und installiert alles pro Spiel. Mit einem Klick lässt sich alles wieder entfernen.

Das eigentliche Freischalten übernimmt das Open-Source-ReShade-Addon **MFGAdaUnlock-RenoDx** (MIT). Es arbeitet nur im Arbeitsspeicher, auf der Festplatte wird keine NVIDIA-Datei gepatcht.

## EXE erzeugen (einmalig, ca. 5 Sekunden)
1. ZIP entpacken.
2. `build.bat` doppelklicken. Dafür wird der C#-Compiler genutzt, der in jedem Windows 10/11 schon enthalten ist (.NET Framework 4.x). Es muss nichts installiert werden.
3. Danach liegt `MFG-Unlock-Manager.exe` im Ordner und startet automatisch. Die EXE kannst du beliebig verschieben.

> Windows SmartScreen kann bei einer selbst gebauten, unsignierten EXE warnen. Klicke dann auf „Weitere Informationen“ → „Trotzdem ausführen“.

## Autopilot-Funktionen (neu in 3.0)

### Immer die neuesten Komponenten
Der Bereich **Komponenten** prüft beim Start automatisch die neuesten Versionen und lädt sie herunter. Abschalten lässt sich das mit dem Häkchen „Beim Start aktualisieren“. Von Hand geht es jederzeit über „Updates suchen“.

| Komponente | Quelle |
|---|---|
| MFG-Addon | GitHub-Releases `mavismmg/MFGAdaUnlock-RenoDx` |
| OptiScaler | GitHub-Releases `optiscaler/OptiScaler` (Stabil) oder `optiscaler/OptiScaler-nightly` (Nightly), oder selbst gebaut aus diesem Repo (umschaltbar) |
| ReShade | reshade.me (Version mit Add-on-Support). Die `ReShade64.dll` wird automatisch aus dem Setup entnommen. |
| DLSS5-Feeder | GitHub-Releases `jlrouzies-fr/DLSS5-Feeder` (neuestes Release inkl. Beta, da das Projekt Betas veröffentlicht) |
| DLSS5-Bridge | GitHub-Releases `NIGos/dlss5-bridge` (nur stabile Releases) |
| nvngx_dlssg.dll | wie bisher über TechPowerUp oder „Aus Bibliothek“ (NVIDIA bietet keinen direkten Download-Link) |

Jeder Download wird geprüft:
- Wenn GitHub eine SHA-256-Prüfsumme veröffentlicht, wird sie verglichen.
- Jede DLL muss eine echte 64-Bit-Windows-DLL sein, sonst wird sie verworfen.

OptiScaler wird als `.7z` veröffentlicht. Zum Entpacken nutzt das Tool **7-Zip**, falls installiert, sonst das in Windows 11 eingebaute `tar`. Unter Windows 10 ist 7-Zip nötig (kostenlos: 7-zip.org).

### Versionen prüfen und alle aktualisieren
Nach jedem Update-Check vergleicht das Tool, was in deinen Spielen installiert ist, mit den neuesten Versionen. Betroffene Spiele bekommen in der Liste ein gelbes **↑**-Label, die Kopfzeile zählt die Updates. **„Alle aktualisieren“** erneuert:
- das MFG-Addon,
- die von diesem Tool ersetzten DLSS-G-DLLs (nur wenn sie seitdem kein anderes Tool geändert hat),
- OptiScaler,
- auf Wunsch auch ReShade (Häkchen „ReShade in Spielen mitaktualisieren“, standardmäßig aus).

Deine INI-Einstellungen und Backups bleiben dabei erhalten. Laufende Spiele werden übersprungen.

### OptiScaler pro Spiel
Die Checkliste hat eine neue Zeile **OptiScaler** mit einem eigenen Button:
- **Installieren:** Kopiert das aktuelle OptiScaler-Paket neben die Spiel-EXE. Vorhandene Spieldateien (z. B. `libxess.dll`, `amd_fidelityfx_*.dll`) werden vorher als `.mfgbak` gesichert.
- **Dateiname (Auto):** Standard ist `dxgi.dll`. Belegt ReShade bereits `dxgi.dll`, wird ReShade nach der offiziellen OptiScaler-Methode zu `ReShade64.dll` umbenannt und über `LoadReshade=true` geladen. So laufen ReShade, das MFG-Addon und OptiScaler zusammen. Gehört `dxgi.dll` einer anderen Mod, nimmt das Tool automatisch einen freien Namen (`winmm.dll`, `d3d12.dll`, …).
- **Verwalten ▾:** Aktualisieren (deine `OptiScaler.ini` bleibt erhalten), `OptiScaler.ini` öffnen oder Entfernen. Beim Entfernen werden alle gesicherten Spieldateien zurückgespielt und ReShade wieder umbenannt.
- Wenn du DLSS-MFG nutzt, in OptiScaler (Menü im Spiel: Einfg) **keine zusätzliche Frame Generation** einschalten.

### DLSS5-Route: Feeder oder Bridge (neu in 3.1)
Zusätzlich zu OptiScaler gibt es in der Checkliste die Zeile **DLSS5-Route**. Dort wählst du pro Spiel eine der beiden Quellen:

| | DLSS5-Feeder | DLSS5-Bridge |
|---|---|---|
| Wofür | DLSS-5-Neural-Rendering in Spielen **ohne DLSS** | DLSS-5-Neural-Rendering in **DirectX-11- und Vulkan-Spielen mit DLSS** |
| Was das Tool installiert | `dlss5-feed.addon64` in den Addon-Ordner, `DLSS5_Feed.fx` (und ggf. `ReShade.fxh`) nach `reshade-shaders\Shaders` | `dlss5-bridge.addon64` in den Addon-Ordner. Eine alte `dlss5-dx11-bridge.addon64` wird deaktiviert, weil ReShade sonst beide lädt. |
| Danach im Spiel | ReShade-Menü: `DLSS5_Feed.fx` aktivieren, Bewegungsvektor-Anbieter wählen (empfohlen LumeniteFX, `DLSS5_MV_PROVIDER=3`), Neural Rendering im Consumer einschalten, MSAA/SSAA aus | Neural Rendering im Consumer einschalten. Ohne eigenes DLSS: `nvngx_dlss.dll` ab 3.1.13 neben die EXE legen und im Bridge-Menü „Replace DLSS…“ aktivieren. |

**Wichtig:**
- **Neural-Consumer:** Beide brauchen einen Neural-Consumer (renodx-dlss5, Deep Fried Chicken oder einen OptiScaler-DLSS-NR-Fork) und die `nvngx_dlssnr.dll`. Diese Teile sind nicht öffentlich verfügbar, das Tool kann sie also nicht laden. Es erkennt sie aber und warnt, wenn etwas fehlt.
- **RTX 40:** Das Neural-Modell läuft offiziell nur auf RTX 50. Auf RTX 40 ist eine angepasste `nvngx_dlssnr.dll` nötig (Fehlercode `0xbad00001` im Log). Die Diagnose erkennt das.
- **Nur eine Quelle:** Feeder und Bridge schließen sich gegenseitig aus. Der Feeder funktioniert außerdem nicht mit normalem OptiScaler (nur mit den DLSS-NR-Forks). Das Tool verhindert diese Kombinationen.
- **Verwalten ▾:** Hier kannst du aktualisieren, das Log öffnen, den offiziellen Feeder-Installer (`Install-DLSS5Feeder.ps1`) starten, falls er im Paket liegt, oder die Route entfernen.
- **Diagnose:** Wertet zusätzlich `dlss5-feed.log` bzw. `dlss5-bridge.log` aus.
- **Liste:** Spiele ohne Frame Generation werden standardmäßig ausgeblendet. Für den Feeder das Häkchen „Nur mit FG“ entfernen.

### Weitere Funktionen
- **Anti-Cheat-Erkennung:** Spiele mit EasyAntiCheat, BattlEye oder Vanguard bekommen ein rotes **AC**-Label. Vor der Installation fragt das Tool nach.
- **Vorschau:** Zeigt Schritt für Schritt, was „Installieren“ bzw. die OptiScaler-Installation tun würde. Es wird dabei nichts geändert.
- **Diagnose („Hat es funktioniert?“):** Wertet `ReShade.log` und `OptiScaler.log` aus, listet alle Proxy-DLLs neben der EXE auf und nennt die wahrscheinliche Ursache, wenn etwas nicht greift. Mit „Kopieren“ landet der Bericht in der Zwischenablage.

## Status-Anzeige: Wann und wo ist MFG aktiv?
Jedes Spiel in der Liste hat links einen farbigen Streifen und rechts ein Status-Label. Die Kopfzeile zählt mit, wie viele Spiele FG haben, wie viele MFG installiert haben und wie viele es gerade aktiv nutzen.

| Status | Bedeutung |
|---|---|
| 🟢 **MFG AKTIV · bis 4x** (pulsiert) | Das Spiel läuft, und ReShade hat das MFG-Addon geladen. |
| 🟡 **Läuft · wird geprüft** | Das Spiel wurde gerade gestartet. Das Tool wartet noch auf die `ReShade.log`. |
| 🔴 **Läuft · Addon-Fehler / ohne ReShade** | Das Spiel läuft, aber MFG greift nicht. Hinweise stehen in der Checkliste. |
| 🟦 **Installiert · bis 4x** | Alles ist eingerichtet. MFG wird aktiv, sobald du das Spiel startest. |
| 🟠 **Unvollständig** | ReShade fehlt oder die DLL ist älter als 310. |
| ⚪ **Deaktiviert** | MFG ist installiert, aber in der INI ausgeschaltet. |
| 🔵 **Bereit** | Das Spiel hat DLSS-FG, MFG ist aber noch nicht installiert. |

Die Live-Erkennung prüft alle 2 Sekunden, ob die Spiel-EXE läuft. Ob das Addon wirklich geladen wurde, liest sie aus der `ReShade.log`, die ReShade bei jedem Spielstart neu schreibt. Die Checkliste rechts zeigt pro Spiel genau, welcher Baustein passt und welcher fehlt. Das Protokoll unten meldet Ereignisse wie „▶ gestartet“, „✓ MFG AKTIV“ und „■ beendet“.

Hinweis: Das Tool sieht, dass das Addon geladen wurde. Welchen Multiplikator das Spiel gerade tatsächlich nutzt, kann es nicht auslesen. Angezeigt wird der eingestellte Wert („bis 4x“ / „4x erzwungen“).

## Zusammen mit DLSS5-Tools (RenoDX DLSS5, DLSS5-Swapper, RHI …)
Spiele, in denen ein DLSS5-Tool steckt, tragen in der Liste ein lila **DLSS5**-Label. Für sie gilt automatisch ein Kompatibilitätsmodus:

- **Sicherungsordner anderer Tools werden nie angefasst.** Ordner wie `_DLSS5_Backup` oder andere `*backup*`-Ordner sowie `reshade-shaders` werden übersprungen. Frühere Versionen haben dort ebenfalls DLLs ersetzt. Das konnte die Wiederherstellung des DLSS5-Tools durcheinanderbringen.
- **DLL-Satz bleibt zusammen.** Ist die `nvngx_dlssg.dll` bereits 310+ und stammt von einem DLSS5-Tool, ist „nvngx_dlssg.dll ersetzen“ standardmäßig aus. So bleiben Streamline- und NGX-DLLs ein zusammenpassender Satz. Du kannst die Option pro Spiel ändern, die Wahl wird gespeichert.
- **Bekannter Konflikt wird gemeldet:** Streamline 2.14 + DLSS-G 310.9 zusammen mit RenoDX DLSS5 führt laut MFG-Addon-Autor zu starken Menü-Rucklern. Bewährt ist Streamline 2.12.129 + 310.7.129. Auch ein gemischter DLL-Satz wird als Warnung angezeigt.
- **AddonPath wird beachtet.** Hat ein Tool in der `ReShade.ini` unter `[ADDON]` einen eigenen `AddonPath` gesetzt, landet das MFG-Addon dort und genau einmal.
- **„Andere pausieren“:** Benennt die anderen Addons vorübergehend in `*.mfgpause` um, damit du MFG allein testen kannst. Ein zweiter Klick stellt sie wieder her.
- **Sichere Deinstallation:** Eine Manifest-Datei (`MFGUnlock.manifest`) merkt sich, was MFG Unlock ersetzt hat. Hat ein anderes Tool eine Datei danach geändert, wird sie beim Deinstallieren nicht zurückgedreht.
- **ReShade-Setup:** Vor dem Start erscheint ein Hinweis, im Setup nur „Update“ zu wählen. „Uninstall“ oder eine andere API würde DLSS5 entfernen.

Empfohlene Reihenfolge bei Problemen: Spiel beenden → „Andere pausieren“ → testen, ob MFG allein läuft → Addons fortsetzen → bei Rucklern „nvngx_dlssg.dll ersetzen“ abwählen, deinstallieren und neu anwenden.

## Unterstützte Clients
| Client | Quelle |
|---|---|
| Steam | alle Bibliotheksordner (`libraryfolders.vdf` + `appmanifest_*.acf`) |
| Epic Games | Launcher-Manifeste (`*.item`) |
| GOG Galaxy | Registry |
| Ubisoft Connect | Registry |
| EA app / Origin | Standardordner `EA Games` / `Origin Games` |
| Xbox / Game Pass | `X:\XboxGames\…` auf allen Laufwerken (nur wenn der Ordner beschreibbar ist) |
| Andere | „Ordner hinzufügen…“ |

Beim Start werden alle Spiele gescannt. Standardmäßig zeigt die Liste nur Spiele, die eine `nvngx_dlssg.dll` haben, also DLSS Frame Generation unterstützen. Das Tool erkennt die passende EXE selbst, bei Unreal-Spielen die `*-Win64-Shipping.exe`. Über „Ändern…“ kannst du sie korrigieren.

## Dateien besorgen
- **ReShade laden & starten:** Lädt die aktuelle ReShade-Version mit Add-on-Support von reshade.me und startet das Setup. Der Pfad der Spiel-EXE liegt dann in der Zwischenablage.
- **MFG-Addon → Herunterladen:** Holt das neueste Release direkt über die GitHub-API.
- **nvngx_dlssg.dll:**
  - **Aus Bibliothek:** Nimmt die neueste Version, die bereits in einem deiner Spiele liegt. Das geht offline und schnell.
  - **Herunterladen:** Öffnet TechPowerUp im Browser. Dort lädst du die neueste 310.x-ZIP herunter. Das Tool überwacht 5 Minuten lang deinen Download-Ordner und übernimmt die DLL automatisch aus der ZIP. TechPowerUp erlaubt keine direkten Downloads, deshalb dieser Umweg.
  - **Wählen…:** Eine DLL oder ZIP von Hand auswählen.

Downloads und Einstellungen liegen unter `%APPDATA%\MFGUnlockManager`.

## Benutzung
1. Spiel in der Liste anklicken.
2. Falls nötig, ReShade installieren und die drei Dateien besorgen (siehe oben).
3. Einstellungen wählen und **Installieren / Anwenden** klicken.
4. Spiel starten, Frame Generation einschalten und den Multiplikator wählen. Bietet das Spiel nur an/aus, entweder „Multiplikator erzwingen“ setzen oder im ReShade-Menü (Pos1) → *MFG Unlock* einstellen.

**Deinstallieren** stellt die Original-DLLs (`*.mfgbak`) wieder her, löscht das Addon und entfernt den INI-Abschnitt.

## Änderungen in 3.78 – Freie Variante auf einen Blick
- **Eigene Farbe:** Blau steht jetzt überall für „freie Variante“ (läuft auf jeder Grafikkarte), Grün für NVIDIA. Vorher waren sich die beiden Farben zu ähnlich. Oben im Fenster steht die Erklärung dazu.
- **Schild an jedem Schalter:** „FREI“ oder „NVIDIA“, auch bei denen, die im Spiel gerade nicht gehen.
- **Spieleliste:** Jeder eingeschaltete Teil steht einzeln und in seiner Farbe da.
- **Statuszeile:** getrennt nach freier Variante und NVIDIA. Läuft ein Spiel ganz ohne NVIDIA-Technik, steht das dabei.
- Dieselben Schilder tragen in der Profi-Ansicht die Bausteine, die Mod-Übersicht und das Menü „Frame Generation ohne MFG-Addon“.

## Änderungen in 3.77 – DLSS 5 im F8-Menü und F11 für ANR
- **Behoben:** Lief ANR (also OptiScaler) zusammen mit DLSS 5, blieb der Schalter im F8-Menü ohne Wirkung und nur F6 half. ReShade mit MFG r10 findet RenoDX jetzt auch dann.
- **F11 schaltet ANR:** Zwischenbilder aus und wieder an, im laufenden Spiel und auch in Spielen mit älterem Streamline wie Red Dead Redemption (OptiScaler für ANR r2). Eine Einblendung zeigt den Zustand. Wer in der OptiScaler.ini selbst eine Taste gewählt hat, behält sie.
- Das Protokoll von OptiScaler bleibt bei ANR klein. Vorher kamen über 20 MB in drei Minuten zusammen.

## Änderungen in 3.76 – Neuere Karten in der einfachen Ansicht
- Karten nach der RTX 50 (z. B. eine künftige RTX 60) werden richtig eingeordnet. DLSS 5 heißt dort jetzt „ab RTX 40“.

## Änderungen in 3.75: Klarere Oberfläche
- **Einfache Ansicht** (neuer Standard): pro Spiel ein paar große Schalter in Alltagssprache statt aller Einzelheiten. Oben im Fenster schaltet „Einfach / Profi“ um, die Profi-Ansicht zeigt alles wie bisher.
- **Zwei Gruppen:** „Frei – läuft auf jeder Grafikkarte“ (Bildverbesserung, FSR, XeSS, ANR, DXVK) und „Nur mit NVIDIA-Grafikkarte“ (MFG, DLSS 5). Was im gewählten Spiel oder mit der eigenen Karte nicht geht, steht grau darunter, mit Grund.
- **Bildverbesserung mit einem Klick:** Das Tool richtet ReShade mit MFG bei Bedarf gleich mit ein.
- **Alles aus diesem Spiel entfernen:** nimmt alles heraus, was das Tool eingerichtet hat. Mods und Dateien anderer Programme bleiben, ebenso selbst abgelegte Effekte.
- **Behoben:** War OptiScaler zwischendurch eingebaut, ließ sich das vom Tool installierte ReShade danach nicht mehr entfernen.
- **Karten von AMD und Intel** werden erkannt. Statt „nicht unterstützt“ steht dort, was mit ihnen geht.
- In der Profi-Ansicht tragen die Bausteine ein Schild: „NVIDIA“ oder „JEDE GPU“.
- Spiele mit Anti-Cheat sind in der einfachen Ansicht gesperrt.

## Änderungen in 3.74 – ANR über unseren OptiScaler

- **ANR wird jetzt wirklich geladen:** Der einfache Weg aus 3.73 (`_nvngx.dll` neben der EXE) scheitert in Spielen mit Streamline, weil die Datei nicht von NVIDIA signiert ist. ANR läuft deshalb über unseren eigenen OptiScaler. Dafür gibt es eine zweite, neuere Fassung („OptiScaler für ANR“); für FSR und XeSS bleibt es bei 0.9.5.
- Wer ANR schon in 3.73 eingebaut hat: Spiel aktualisieren, das Tool stellt um.
- **Ehrliche Rückmeldung:** Nach dem Spielen sagt das Tool, ob ANR geladen wurde, und zeigt sonst „ANR nicht geladen“. Spiele mit altem Streamline zeigen gleich „nur 2x“.
- **Zu früh gestartet?** Läuft das Spiel schon, während ANR noch lädt, warnt das Tool und holt den Einbau nach dem Beenden nach.
- Das Protokoll des Tools steht jetzt auch in `%APPDATA%\MFGUnlockManager\protokoll.txt`. Die Diagnose nennt die Tool-Version und alle Effekte.

## Änderungen in 3.73 – ANR: Multi Frame Generation ohne MFG-Addon

- **Neue Wahl unter „Frame Generation ohne MFG-Addon“: ANR** (Apex Neural Rendering von [Apex Compute](https://github.com/apex-compute/ANR)). Ein eigenes neuronales Netz rechnet die Zwischenbilder, bis 6x und auf jeder Karte.
- Das Tool lädt das Paket direkt vom Hersteller, denn es ist nicht offen lizenziert. In unserem Repo, in den Releases und in der zweiten Ablage liegt nichts davon.
- Eingeschaltet wird nur die Frame Generation. Hochskalieren, Raytracing-Filter und DLSS 5 bleiben bei NVIDIA. Die Aufnahmetasten F6 und F7 von ANR sind abgeschaltet, damit sie nicht mit DLSS 5 zusammenstoßen.
- Voraussetzung: 64-Bit-Spiel mit eigener DLSS Frame Generation unter DirectX 12 oder Vulkan, ohne Anti-Cheat. „Zurück zum vorherigen Stand“ entfernt alles und schaltet das MFG-Addon wieder ein.
- „Diagnose“ zeigt die Fassung, die Schalter und das Wichtigste aus dem Protokoll von ANR.

## Änderungen in 3.72 – Eigene Bildverbesserung ohne NVIDIA

- **Neuer Effekt im F8-Menü (ReShade mit MFG r9): „Bildverbesserung“.** Er glättet Kanten, schärft feine Details und hebt Klarheit, Kontrast und blasse Farben an. Drei Stufen (Sanft, Klar, Kräftig) und fünf Regler, alles wirkt sofort.
- Er läuft auf jeder Karte und mit jedem Treiber, allein oder zusätzlich zu DLSS 5. **Er ersetzt DLSS 5 nicht:** Er verbessert das vorhandene Bild, erfindet aber keine neuen Details und kein neues Licht.
- Ab Werk ist er aus. In Spielen ohne Feeder steht er im ReShade-Menü (Pos1) als „MFG Bild“. `Picture=0` unter `[MFG_UNLOCK]` in der ReShade.ini lässt ihn ganz weg.
- „Vergleichsbild“ und „Alle Einstellungen“ stehen im F8-Menü jetzt nebeneinander.

## Änderungen in 3.71 – Zweite Ablage neben GitHub

- **Fällt GitHub aus oder gibt es das Projekt dort nicht mehr, geht es trotzdem weiter:** Tool-Updates, unsere eigenen Bausteine (ReShade mit MFG, DXVK, OptiScaler, Feeder …) und die Bausteinliste kommen dann aus einer zweiten Ablage.
- **NAS:** Ist „Sicherung“ eingerichtet, führt das Tool dort den Ordner `ablage` selbst mit (etwa 0,5 GB, je Baustein die neueste Fassung samt Quellcode).
- **Zweiter Anbieter (auf Wunsch):** Codeberg oder ein eigenes Forgejo, etwa auf dem NAS. Der Workflow „Zweite Ablage“ spiegelt Quellcode und Releases jede Nacht dorthin, sobald in den Repo-Einstellungen `SPIEGEL_URL` (Variable) und `SPIEGEL_TOKEN` (Secret) stehen. Im Tool: Rechtsklick auf „Updates suchen“ › „Zweite Ablage“.
- Jede Datei wird mit ihrer SHA-256-Prüfsumme verglichen. Eine veraltete Ablage kann nichts auf eine ältere Fassung zurückdrehen.
- Fremde Bausteine (MFG-Addon, RenoDX, NVIDIA-Dateien) liegen aus Lizenzgründen nicht in der Ablage. Die sichert „Sicherung“ mit.

## Änderungen in 3.70 – Frame Generation ohne MFG-Addon

- **Ersatz, falls ein Treiber das MFG-Addon aussperrt:** Rechtsklick auf „Diagnose“ (oder das OptiScaler-Menü) › „Frame Generation ohne MFG-Addon“.
  - **FSR** (AMD, 2x) oder **XeSS** (Intel, 2x) über OptiScaler; beide laufen auf jeder Karte und auch in Spielen, die nur DLSS, aber keine Frame Generation haben.
  - **DLSS des Spiels**: die normale 2x Frame Generation, die RTX 40 ohne Addon kann.
- Das Addon wird nur pausiert. „Zurück zum vorherigen Stand“ stellt alles wieder her; ein schon vorhandenes OptiScaler behält seine Einstellungen.
- Geht mit 64-Bit-Spielen unter DirectX 12, nicht zusammen mit dem Feeder und nicht bei Anti-Cheat. Meldet das Tool einen Addon-Fehler, weist es auf den Ersatz hin.
- OptiScaler lässt sich jetzt auch in Spielen mit „ReShade mit MFG“ sauber ein- und ausbauen.

## Änderungen in 3.69 – DXVK als Standard bei alten Spielen

- **DirectX 8/9 läuft jetzt über DXVK** (unser eigener Build, DirectX → Vulkan) statt über dgVoodoo2. „DLSS 5 einrichten“ richtet DXVK, „ReShade mit MFG“ und die empfohlenen Einstellungen in einem Zug ein.
- **dgVoodoo2 bleibt als Reserve:** für DirectDraw, bei Anti-Cheat, wenn DXVK nicht geladen werden kann oder das Spiel als Administrator startet. Von Hand: „DXVK ▾“ › „dgVoodoo2 nehmen“.
- Spiele, in denen dgVoodoo2 schon läuft, bleiben unverändert. Umstellen geht dort wie bisher über „dgVoodoo ▾“ › „DXVK statt dgVoodoo2“.

## Änderungen in 3.68 – Fassungen festhalten und zurückgehen

- **Fassung je Spiel festhalten:** Reiter „Mods“, Rechtsklick auf einen Eintrag (oder „Diagnose“ › „Fassungen festhalten“). Updates lassen diesen Baustein in diesem Spiel in Ruhe, andere Spiele werden normal aktualisiert. Festgehaltenes trägt ein ■, und das Tool zeigt, wenn ein Update wartet.
- **Rückweg nach einem Update:** Lief MFG oder DLSS 5 vor einem Update und danach nicht mehr, oder stürzt das Spiel ab, bietet das Tool nach dem Beenden an, zur vorigen Fassung zurückzugehen und sie festzuhalten. Es fragt je Update nur einmal, und nicht, wenn du DLSS 5 selbst ausgeschaltet hast oder nur kurz (unter 90 Sekunden) im Spiel warst. Abschalten: „Diagnose“ › „Funktionierender Stand“.
- Ein Lauf, in dem etwas fehlt, überschreibt den gemerkten funktionierenden Stand nicht mehr, solange ein Update rücknehmbar ist. Gesichert werden jetzt Dateien bis 32 MB und auch DXVK.

## Änderungen in 3.67 – Bausteinliste und Shader-Speicher

- **Bausteinliste als Datei** (`bausteine.json` im Repo): Quelle und Fassung jedes Bausteins stehen nicht mehr fest im Programm. Zieht ein Projekt um oder ist eine Fassung kaputt, reicht eine geänderte Zeile – das Tool übernimmt sie bei der nächsten Update-Suche, ohne neue Tool-Version. Ohne Netz gilt die zuletzt geladene, sonst die eingebaute Liste.
- **Eigene Quellen:** Rechtsklick auf „Updates suchen“ › „Bausteinliste“. Dort kannst du je Baustein ein anderes GitHub-Projekt oder eine feste Fassung eintragen und wieder zurücknehmen. Deine Angaben gehen immer vor.
- **Shader-Speicher leeren:** Rechtsklick auf „Diagnose“ › „Shader-Speicher leeren“ – für dieses Spiel (Red Dead Redemption und Spiele mit Unreal Engine) oder für den NVIDIA-Treiber. Vorher zeigt das Tool Ordner, Anzahl und Größe. Spielstände bleiben unberührt.

## Änderungen in 3.66 – Red Dead Redemption: falsches Fehlerfenster, Shader beim Start

Beides steckt in „ReShade mit MFG“ r8; im Spiel kommt es mit „↑ Aktualisieren“ an.

- **„Red Dead Redemption exited unexpectedly“:** RenoDX DLSS5 stößt beim Spielstart auf einen Speicherfehler, den es selbst abfängt. Das Spiel öffnete trotzdem sofort sein Absturzfenster – hinter dem Spiel, deshalb sah man es erst nach dem Beenden. Es wird jetzt zurückgehalten, wenn der Fehler aus einem Add-on kommt. Fehler im Spiel selbst meldet das Fenster weiterhin. Abschalten: `[MFG_UNLOCK] QuietFaults=0`.
- **Gespeicherte Shader:** ReShade ließ den Shader-Speicher von DirectX-12-Spielen weg, sobald ein Add-on die Shader beobachtet. Jetzt bekommt ihn der Treiber wieder; lehnt er etwas ab, wird es wie bisher neu gebaut. Die Diagnose nennt die Zahlen und meldet einen veralteten Speicher.
- **Red Dead Redemption** erneuert seinen Shader-Speicher offenbar nie von selbst. Einmal leeren: bei beendetem Spiel den Ordner `%APPDATA%\Red Dead Redemption\cache` löschen (keine Spielstände). Der nächste Start dauert einmal länger.

## Änderungen in 3.65 – Bildprofile und Vergleichsbilder

Beides steckt in „ReShade mit MFG“ r7. Das Tool lädt die neue Fassung von selbst; im Spiel kommt sie mit „↑ Aktualisieren“ an.

- **Bildprofile im F8-Menü:** „Sanft“ (dunkelt weniger ab, Farben näher am Spiel), „Standard“ (Ergebnis unverändert) und „Kräftig“ (mehr Farbe und feine Details). „Stil“ und „Stärke“ bleiben, wie sie sind. Hast du die Werte selbst eingestellt, merkt sich das Menü sie als „Eigenes“. Braucht RenoDX DLSS5 ab v8. Nimmt RenoDX die Werte im laufenden Spiel an (ab v10), wirkt es sofort; sonst sagt das Menü, dass „Übernehmen“ nötig ist.
- **Vergleichsbilder:** Strg+F8 oder der Knopf im F8-Menü. Dieselbe Stelle wird einmal ohne und einmal mit DLSS 5 aufgenommen und unter `Bilder\MFG Vergleich` gespeichert: beide einzeln und nebeneinander in einem Bild, ohne Menüs und Einblendungen von ReShade. Zwischen den Aufnahmen vergeht ein kurzer Moment – also am besten stillstehen. HDR wird nicht unterstützt. Im Tool: „Overlay“ › „Vergleichsbilder öffnen“.
- Tasten ändern: `[MFG_UNLOCK] CompareKey` und `CompareMods` in der `ReShade.ini` (0 = keine Taste).

## Änderungen in 3.64 – Mehr Platz und Übersicht

- **Fenster frei vergrößerbar** und maximierbar; Größe und Position werden gemerkt. Die Spieleliste bekommt den Platz. Ist das Fenster hoch genug (ab etwa 1000 Punkten), stehen Checkliste und Mods untereinander statt in zwei Reitern.
- **Komponenten einklappbar:** Klick auf „Komponenten“. Eingeklappt bleibt eine Zeile, z. B. „✓ Alles aktuell · geprüft 19:40“ – fehlt etwas oder kam etwas Neues, steht es dort. Ist beim Start alles da, ist der Bereich eingeklappt; deine Wahl wird gemerkt.
- **Titelbilder** in der Spieleliste: aus dem Bildspeicher von Steam auf deinem PC, sonst das Symbol der Spiel-EXE. Es wird nichts heruntergeladen.
- **Neue Ansicht „Mit Mods“:** zeigt nur Spiele, in deren Ordner Mods liegen.

## Änderungen in 3.63 – Mods auf einen Blick

- **Kürzel in der Spieleliste:** Unter jedem Spielnamen steht, was eingebaut ist (ReShade, ReShade+ = „ReShade mit MFG“, DXVK, dgVoodoo, Feeder, RenoDX, Opti, MFG …) und wie viele weitere Mods im Ordner liegen. Grün = aktuell, gelb = Update verfügbar, rot = Problem, grau = abgeschaltet.
- **Neuer Reiter „Mods“** neben der Checkliste: jeder erkannte Mod mit Version, Datum, Dateien und Herkunft (dieses Tool, DLSS5-Autopilot oder von dir) – auch fremde wie FusionFix, ScriptHook, ZolikaPatch, ASI-Loader, ENB oder Special K.
- **Konfliktwarnung:** 64-Bit-Datei im 32-Bit-Spiel, ReShade doppelt, dgVoodoo und DXVK gleichzeitig, DLSS 5 doppelt eingerichtet, Add-ons an der falschen Stelle, von anderen Programmen überschriebene Dateien.
- **Einzeln abschalten:** Der Schalter benennt die Dateien nur um (`.mfgpause`), gelöscht wird nichts. Ein belegter Name wird nie überschrieben, und Umbauten am Spiel sind gesperrt, solange ein dafür nötiger Baustein abgeschaltet ist.

## Änderungen in 3.62 – Unpassende dxgi.dll blockiert nicht mehr
- Liegt neben einem 32-Bit-Spiel eine 64-Bit-`dxgi.dll` (oder umgekehrt), kann das Spiel sie nie laden. Das Tool sichert sie jetzt und setzt ReShade an ihre Stelle, statt mit „gehört bereits einer anderen Mod“ abzubrechen. In GTA IV passierte das, nachdem DLSS5 Autopilot beim Entfernen ein altes RTXMFG zurückgelegt hatte.

## Änderungen in 3.61 – Bewegungserkennung lief in manchen Spielen nicht
- **Behoben:** Stand die Bewegungsquelle zusätzlich im Abschnitt `[DLSS5_Feed.fx]` des ReShade-Presets (zum Beispiel nach DLSS5 Autopilot), blieb „Empfohlen einstellen“ dort wirkungslos und schaltete zugleich LumeniteFX ab. DLSS 5 lief dann ganz ohne Bewegungsvektoren. Beide Stellen werden jetzt gemeinsam geändert.
- **Diagnose:** meldet „Keine Bewegungserkennung aktiv“, wenn der Effekt LumeniteFX erwartet, es aber aus ist.
- Die Einblendung im Spiel zeigt keine Bildrate „laut RenoDX“ mehr. Die Schätzung konnte weit danebenliegen, die gemessene Bildrate steht direkt darüber.

## Änderungen in 3.60 – Bildqualität vergleichen (32-Bit-Spiele)
- **Grafikspeicher für das Spiel:** dgVoodoo2 meldete dem Spiel immer 1 GB. Spiele wie GTA IV können deshalb die Texturen senken. Neu im dgVoodoo-Menü: 1, 2 oder 4 GB. Ein höherer Wert aus einer früheren Einrichtung bleibt jetzt erhalten.
- **RenoDX im Helfer alt/neu:** Nach einem Update lässt sich die vorherige Fassung mit einem Klick zurückholen (Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“) und ebenso wieder wechseln. Die Einstellungen beider Fassungen bleiben getrennt.

## Änderungen in 3.59 – Schalter im Spiel, ruhiger Start
- **Großer Schalter im F8-Menü (Spiele mit eigenem DLSS, „ReShade mit MFG“ r6):** schaltet RenoDX DLSS5 jetzt sofort, so wie F6. Bisher landete die Änderung nur in der Datei und galt erst ab dem nächsten Spielstart. Der Schalter zeigt den wahren Zustand, auch nach F6.
- **Ruhiger Spielstart (r6):** Verwirft ein Spiel beim Start mehrere Grafikgeräte (Red Dead Redemption tut das dreimal), bleiben die Add-ons geladen, statt jedes Mal entladen und neu geladen zu werden. Abschalten: `KeepAddons=0` unter `[MFG_UNLOCK]` in der ReShade.ini.
- **Fehlerfenster trotz laufendem Spiel:** r6 schreibt abgefangene Speicherfehler mit Verursacher in die ReShade.log, die Diagnose nennt ihn. RDR öffnet sein Fenster „exited unexpectedly“ beim ersten solchen Fehler, auch wenn nichts abgestürzt ist.
- **32-Bit-Spiele:** Steckt im Helfer (`host64`) ein älteres RenoDX DLSS5, bietet das Tool das Update an. Die alte Datei wird gesichert.
- Fehlalarme behoben: „Addon konnte nicht geladen werden“ bei RDR, „Feeder meldet einen Fehler“ bei GTA IV. Starter und Absturzmelder (`PlayRDR.exe`, `RDRMessage.exe`) zählen nicht mehr als laufendes Spiel. GTA IV steht nur noch einmal in der Liste.

## Änderungen in 3.58 – Diagnose und „Funktionierender Stand“
- Spiele mit eigenem DLSS werden an ihren Dateien erkannt. Die Diagnose zeigt die Feeder-Warnungen dort auch dann nicht mehr, wenn der Feeder-Effekt von Anfang an aus war.
- Ein Lauf, der laut RenoDX DLSS5 mit einem Absturz endete, wird nicht mehr als „Funktionierender Stand“ gemerkt.

## Änderungen in 3.57 – Absturz in Spielen mit eigenem DLSS behoben
- **Behoben („ReShade mit MFG“ r5, eigener Feeder r5):** War der Feeder-Effekt schon beim Spielstart eingeschaltet, meldete sich der Feeder bei NVIDIAs DLSS an, bevor das Spiel sein eigenes geladen hatte. Danach startete das DLSS des Spiels nicht mehr und es stürzte in `sl.dlss_g.dll` ab (gesehen in Red Dead Redemption). Der Feeder schaut jetzt vorher in die Spielordner statt nur auf bereits geladene Dateien. Neuer Prüflauf mit DirectX 12 dafür.
- **Nur 2x möglich:** Spiele mit Streamline vor 2.7 kennen keine Multi Frame Generation. Das Tool zeigt dort jetzt „nur 2x möglich“ statt „4x erzwungen“.
- **Diagnose** nennt einen Absturz beim letzten Lauf mit dem betroffenen Modul.

## Änderungen in 3.56 – Spiele mit eigenem DLSS (z. B. Red Dead Redemption)
- **Menü im Spiel (F8), „ReShade mit MFG“ r4:** Hat ein DirectX-12-Spiel eigenes DLSS, steuert der große Schalter jetzt RenoDX. Bisher schaltete er dort den Feeder-Effekt ein, den solche Spiele nicht brauchen und der nur Rechenzeit kostet. Läuft dieser Effekt noch, schaltet r4 ihn dort ab.
- **Diagnose:** In solchen Spielen gibt es keine Warnungen mehr zu Tiefenrichtung, Bewegungsvektoren und fehlender Taste, denn das alles kommt vom Spiel. „Das MFG-Addon konnte nicht geladen werden“ erscheint nicht mehr, nur weil Intels `libxess_fg.dll` fehlt.
- „Funktionierender Stand“ vermisst keine Effekte mehr, deren Datei es im Spiel gar nicht mehr gibt.

## Änderungen in 3.55 – ReShade-Fassung wählen, einzelnes Spiel aktualisieren
- **ReShade-Fassung per Klick:** Die Zeile „ReShade“ der Checkliste zeigt jetzt, was im Spiel liegt (Original mit Versionsnummer oder „ReShade mit MFG“). „ReShade ▾“ schaltet zwischen beiden um, auch bei ReShade, das nicht dieses Tool eingebaut hat. Die vorherigen Dateien werden nur zur Seite gelegt. Hat ein Spiel noch kein ReShade, lässt sich die Fassung beim Installieren wählen.
- **Nur dieses Spiel aktualisieren:** neuer Knopf „↑ Aktualisieren“ oben rechts, wenn es für das gewählte Spiel etwas gibt. „Alle aktualisieren“ bleibt wie bisher.
- Häkchen sind gut zu erkennen (vorher hellgrau auf weiß).

## Änderungen in 3.54 – Diagnose ohne Fehlalarm
- Läuft der Feeder über Vulkan, meldete die Diagnose bis zu drei „Fehlerzeilen“, die nur Speicheradressen enthielten. Behoben.
- Die Diagnose nennt jetzt, welche Fassung von „ReShade mit MFG“ zuletzt im Spiel lief.

## Änderungen in 3.53 – unabhängiger: Bewegungserkennung, OptiScaler, Reserve
- **Eigene Bewegungserkennung deutlich genauer** („ReShade mit MFG“ r3, eigener Feeder r4): Aus dem Tiefenbild wird jedes Bild die genaue Kamerabewegung berechnet, auch beim Laufen und Wackeln. Waffe, Anzeigen und Figuren behalten ihre eigene Bewegung. Auf dem Prüfstand (fünf künstliche Szenen mit bekannter Bewegung) sinkt der Anteil falscher Vektoren von 9,4 auf 5,9 %. Ohne brauchbares Tiefenbild bleibt alles wie vorher. Abschaltbar im ReShade-Menü bei DLSS5_Feed („Work out the camera's motion …“).
- **OptiScaler auch selbst gebaut:** in der Komponentenliste „Selbst gebaut“ wählen, zurück geht es jederzeit mit „Stabil“. Gleicher Quellcode und gleiche Einstellungen wie beim Original. Drei Dateien für AMD-/Intel-Karten und ältere Windows-Fassungen fehlen im Paket, siehe `optiscaler-mfg/README.md`. Zum Entpacken ist kein 7-Zip nötig.
- **Reserve:** Verschwindet das Original-Projekt von OptiScaler, DLSS5-Bridge oder PresentMon, lädt das Tool automatisch unsere selbst gebaute Fassung. Bei Netzfehlern bleibt alles, wie es ist.
- **Frühwarnung im Repo:** Jede Woche werden neue Fassungen von ReShade, Feeder, DXVK, Bridge und OptiScaler probeweise mit unseren Teilen gebaut und geprüft. Das Ergebnis steht als Issue im Repo, umgestellt wird nichts von allein.
- Die Quellcode-Sicherung ließ sich beim Bauen auf Windows nicht benutzen (es wurde unbemerkt das Original genommen). Behoben und mit allen Bausteinen geprüft.

## Änderungen in 3.52 – Sicherung auf NAS oder zweite Platte
- **Neuer Knopf „Sicherung“ oben im Fenster.** Gesichert werden das Tool selbst, alle Bausteine, die Einstellungen und je Spiel die vom Tool gelegten Dateien. Dazu kommen Treiberversion und Datum. Spielstände, Logs und die Spiel-EXE sind nicht dabei.
- **Wiederherstellen ohne Internet:** einzeln je Spiel oder für das ganze Tool, auch auf einem neuen PC und wenn Spiel oder Benutzerordner woanders liegen. Der jetzige Zustand wird vorher gesichert.
- **Automatisch:** wenn DLSS 5 oder MFG in einem Spiel lief und mindestens einmal pro Woche. Nur Geändertes wird übertragen, 12 Stände je PC bleiben erhalten.
- Jede Datei wird beim Schreiben und vor dem Wiederherstellen per Prüfsumme (SHA-256) geprüft. Ist etwas beschädigt, wird im Spiel nichts angefasst.
- Der Quellcode des Tools und der offenen Bausteine kommt mit in die Sicherung.
- Der Ordner enthält auch Dateien von NVIDIA und anderen Herstellern: bitte nicht weitergeben.

## Änderungen in 3.51 – DXVK: sauber beenden, Tiefenrichtung messen
- DLSS 5 lief erstmals über „DXVK mit MFG“ (Call of Duty 4, RTX 4090). Beim Beenden stürzte der Feeder dabei ab, weil ReShade das Vulkan-Gerät schon aus seiner Liste gestrichen hatte. Behoben in „ReShade mit MFG“ r2 und im eigenen Feeder r3.
- Die MFG Probe 0.3.1 misst die Tiefenrichtung auch unter Vulkan.

## Änderungen in 3.50 – DXVK verträgt sich mit einem ReShade in Windows
- Ist in Windows schon ein ReShade für Vulkan eingetragen (zum Beispiel vom DLSS5-Autopilot), kam es bei „DXVK mit MFG“ zuerst dran, und Feeder, Probe und Menü fehlten im Spiel. DXVK r2 übergeht es jetzt, nur in diesem Spiel. Der Eintrag in Windows bleibt unverändert.
- Die Diagnose nennt ein solches fremdes ReShade mit Pfad.
- „Funktionierender Stand“ wird beim Feeder nur noch gemerkt, wenn DLSS 5 im letzten Lauf wirklich gerechnet hat. Vorher konnte das Log eines früheren Laufs genügen.

## Änderungen in 3.49 – unabhängiger: eigenes DXVK und Quellcode-Sicherung
- **„DXVK mit MFG“** ist ein eigener Build von DXVK 3.2.1 (DirectX 8/9 → Vulkan) als Alternative zu dgVoodoo2. Unsere Änderung: ReShade wird direkt aus dem Spielordner geladen, ohne Eintrag in Windows.
- **Einschalten bei 32-Bit-Spielen:** „dgVoodoo ▾“ › „DXVK statt dgVoodoo2“. Derselbe Eintrag schaltet zurück; die vorherigen Dateien werden nur zur Seite gelegt (`*.mfgdxvk`).
- **64-Bit-Spiele mit DirectX 9** richtet „DLSS 5 einrichten“ jetzt ebenfalls ein, über DXVK.
- Spiel und Steam dabei nicht als Administrator starten: Vulkan lädt ReShade sonst nicht. Das Spiel läuft dann trotzdem, nur ohne DLSS 5. Die Diagnose weist darauf hin.
- **Quellcode-Sicherung:** ReShade, DLSS5-Feeder, DXVK und die nötigen Zusätze liegen als Kopie in diesem Repo (Release „quellen“). Verschwindet ein Original, bauen wir daraus weiter.
- Gesperrt für Spiele mit Anti-Cheat. Nur für Einzelspieler-Spiele. DXVK: zlib-Lizenz (Philip Rebohle u. a.), inoffizieller Build – Fehler bitte hier melden, nicht dort.

## Änderungen in 3.48 – ReShade mit MFG: alles in einer Datei
- **„ReShade mit MFG“** ist ein eigener Build von ReShade 6.9.1. DLSS5-Feeder, dessen Effekt, die MFG Probe und ein eigenes Menü sind fest eingebaut. Im Spielordner liegt dann nur noch eine ReShade-DLL (bei 32-Bit-Spielen zusätzlich der Ordner `host64`).
- **Eigenes Menü im Spiel: F8.** DLSS 5 an/aus, Status, Stärke, Stil; unter „Alle Einstellungen“ der Rest. Deutsch und Englisch. Pos1 öffnet weiterhin das ReShade-Menü, das Panel des Helfers liegt auf Umschalt+F8.
- **Einschalten:** Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“ › „Empfohlen einstellen“ (bietet es an) oder dort bzw. im Menü von „ReShade“ auf „ReShade mit MFG“. Derselbe Eintrag schaltet zurück: Die normalen Dateien werden nur zur Seite gelegt (`*.mfgstd`).
- Der Effekt-Übersetzer von ReShade ist repariert, dadurch laden auch andere große Effekte schneller.
- Gesperrt für Spiele mit Anti-Cheat. Nur für Einzelspieler-Spiele.
- „Feeder aktualisieren“ bei 32-Bit-Spielen aktualisiert jetzt auch Add-on und Helfer im Ordner `host64`.
- Lizenzen: ReShade BSD-3-Clause (Patrick Mours), DLSS5-Feeder MIT (Jean-Laurent Rouzies). Es ist ein inoffizieller Build – Fehler bitte hier melden, nicht dort.

## Änderungen in 3.47 – Tiefenrichtung automatisch
- Die Tiefenrichtung lässt sich erst messen, nachdem das Spiel einmal mit der MFG Probe lief. Das Tool trägt sie jetzt nach dem Spielende und beim Scan selbst ein; „Empfohlen einstellen“ muss dafür nicht noch einmal geklickt werden.
- Wer die Richtung im Menü von Hand umstellt, behält seine Wahl, bis er wieder „Empfohlen einstellen“ klickt.

## Änderungen in 3.46 – Versionsanzeige und Menüs
- Die installierte Version steht oben neben dem Namen und im Fenstertitel. Gibt es eine neuere, wird die Anzeige gelb und nennt beide (z. B. „v3.46 → v3.47“). Ein Klick darauf sucht nach Updates.
- Alle Menüs haben jetzt das Aussehen des Hauptfensters. Das Menü an „Diagnose“ (Rechtsklick) ist in Gruppen geordnet und hat Symbole.

## Änderungen in 3.45 – Eigener Feeder-Build
- Neuer eigener Feeder-Build (`feeder-v2.0.0-r2`): Der Effekt ist unter ReShade 6.9 nach rund 30 Sekunden übersetzt statt nach etwa 5 Minuten (gemessen mit einem 32-Bit-Testprogramm auf GitHub: 285 s → 27 s) und braucht dabei viel weniger Speicher.
- „Restore“ nimmt im eigenen Build bei Spielen über den 64-Bit-Helfer die Details des passenden Bildes statt des nächsten. Noch nicht im Spiel getestet, deshalb lässt „Empfohlen einstellen“ es vorerst aus.
- Einrichten: Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“ › „Empfohlen einstellen“ (bietet den Build an) oder dort „Eigener Feeder-Build“.
- Die Diagnose zeigt, welcher Feeder im Spiel steckt.

## Änderungen in 3.44 – Nachziehen, Teil 2
- Behoben: Das Tool schrieb `dlss5-feed.cfg` mit Leerzeichen um „=“. Der Feeder ignoriert solche Zeilen – Panel-Taste, Anzeige-Art und DLSS-Modell aus dem Tool wirkten deshalb nicht.
- „Empfohlen einstellen“ schaltet bei Spielen über den 64-Bit-Helfer „Restore“ aus (das DLSS-5-Bild kommt dort ein Bild später zurück) und wählt DLSS-Modell E.
- MFG Probe 0.3.0 misst, wie herum das Spiel die Tiefe speichert; Diagnose und „Empfohlen einstellen“ nutzen das.
- „Lief schon mal“ merkt sich nicht mehr „alle Effekte aus“, wenn DLSS 5 beim Beenden per Taste aus war.

## Änderungen in 3.43
- „DLSS 5 AKTIV“ erscheint bei Feeder-Spielen erst, wenn wirklich ein Bild berechnet wurde. Vorher reichte ein Druck auf die Umschalttaste, auch wenn der Effekt noch gar nicht geladen war (betraf auch „Lief schon mal“).
- Solange ReShade den Feeder-Effekt übersetzt, zeigen Tool, Status-Tafel und Diagnose das mit Dauer an.

## Änderungen in 3.42 – Nachziehen und Umschalttaste (Feeder)
- Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“ › „Empfohlen einstellen“: eingebauter Bewegungsschätzer des Feeders statt LumeniteFX, richtige Effekt-Reihenfolge, F7 = DLSS 5 an/aus, F8 = Panel. Einzeln umstellbar, dazu Tiefenrichtung und DLSS-Modell.
- Behoben: „DLSS 5 Feed – Restore“ konnte vor „DLSS 5 Feed“ landen und mischte dann Details früherer Bilder ein.
- Behoben: Die Umschalttaste konnte an „Restore“ statt an „DLSS 5 Feed“ gebunden werden – sichtbar passierte dann nichts.
- Die Diagnose nennt Reihenfolge, Vektor-Quelle und Tasten; Neueinrichtungen nutzen den eingebauten Schätzer.

## Änderungen in 3.41
- „Das MFG-Addon wurde geladen“ wurde fälschlich gemeldet, sobald die MFG Probe lief (ihr Statuspfad enthält „MFGUnlockManager“). Betraf Diagnose, Live-Status und „Lief schon mal“. Behoben und als Test hinterlegt.
- „Lief schon mal“: Updates und Einrichtungen durch das Tool selbst gelten nicht mehr als Abweichung. Die alte Fassung bleibt gesichert, bis das Spiel mit der neuen lief; Rechtsklick auf „Diagnose“ › „Funktionierender Stand“ › „Letztes Komponenten-Update zurücknehmen“.
- „Lief schon mal“ merkt sich jetzt auch 64-Bit-Spiele, in denen nur DLSS 5 lief.
- ReShade-Update: Eine vom Tool installierte ReShade-DLL wird nicht mehr als „Original“ gesichert (kam sonst beim Entfernen zurück).

## Änderungen in 3.40 – großes Verbesserungspaket
- **„Lief schon mal“:** Lief MFG oder DLSS 5 in einem Spiel nachweislich, merkt sich das Tool beim Beenden den Stand (Spiel-EXE, 4-GB-Modus, alle eingerichteten Dateien mit Prüfsumme – kleine werden gesichert –, aktive Effekte, Feeder-Modus, ReShade-Pfade). Weicht er später ab (Steam-Update, „Dateien überprüfen“, versehentlich umgestellt), meldet das Tool es beim Spielstart und in der Prüfung vor dem Start; Rechtsklick auf „Diagnose“ › „Funktionierender Stand“ › „Wiederherstellen“ stellt nur das Abweichende zurück.
- **Status-Tafel im Spiel (MFG Probe 0.2.0):** kleine Tafel in einer Bildecke mit MFG-Stufe, DLSS-5-Zustand (inkl. Feeder-Helfer), FPS und roten Hinweisen (Feeder „Inert“, Helfer läuft nicht, Effekt nicht übersetzt, MSAA, Stand weicht ab). Rechtsklick auf „Diagnose“ › „Status-Einblendung im Spiel“: an/aus, Ecke.
- **Live-Ansicht:** Rechtsklick auf „Diagnose“ › „Live-Ansicht öffnen“ – Fenster mit FPS-Verlauf, Effekten, Tiefenpuffer, Helfer-Status; aktualisiert sich jede Sekunde.
- **Automatische Tests:** Die Log-Auswertung steckt jetzt in `src\LogParse.cs` und wird bei jedem Build mit echten CoD4-Logs (`tests\fixtures`, ohne Benutzernamen) geprüft. Schlägt ein Test fehl, entsteht kein Release.
- **Probe überall aktuell:** „Updates suchen“ ersetzt eine neuere MFG Probe in allen Spielen, die gerade nicht laufen.
- **Update-Hinweis beim Start:** Gibt es eine neue Tool-Version, wird der Knopf grün („⬆ Update …“); ein Klick lädt sie. Abschaltbar im Rechtsklick-Menü.
- **DLSS5-Feeder selbst gebaut (Stufe 2):** Workflow „Feeder bauen“ baut den Feeder (MIT) aus dem Quellcode, wendet `feeder-patches\` an (erste Anpassung: „Inert“ heißt im Overlay jetzt „Inert (OFF – …)“) und legt ihn als Vorab-Release `feeder-…` ab. Rechtsklick auf „⟳ Nach Updates suchen“ › „DLSS5-Feeder-Quelle“ › „Eigener Build“.

## Änderungen in 3.34
- MFG Probe: Die 32-Bit-Datei wurde beim Aktualisieren übersprungen (gemeinsame Versionsmarke mit der 64-Bit-Datei). Jetzt je Datei.
- „MFG Probe hier aktualisieren“ steht immer im Rechtsklick-Menü von „Diagnose“, sobald die Probe im Spiel liegt, und lädt vorher selbst die neueste Version.

## Änderungen in 3.33
- Feeder-Modus wird geprüft: steht dlss5-feed.cfg auf „Inert“ (mode=0), tut der Feeder nichts und startet den DLSS-5-Helfer nie („host not running“). Diagnose und Startprüfung melden das; Rechtsklick auf „Diagnose“ › „Feeder auf vollen DLSS-Pfad stellen“ behebt es.
- Helfer-Status: Ein Helfer-Log, das älter als der letzte Spielstart ist, gilt jetzt als ALT – das alte „ENGAGED“ wird dann nicht mehr angezeigt.

## Änderungen in 3.32
- Diagnose: RenoDX-Status im Feeder-Helfer wurde falsch als „NOT_ENGAGED“ angezeigt, obwohl DLSS 5 lief (Zeilen mit „stage=-“ wurden übersehen). Jetzt zählt der letzte Stand; dazu die FPS-Schätzung mit/ohne DLSS 5.

## Änderungen in 3.31 – 4-GB-Modus für 32-Bit-Spiele
- Rechtsklick auf „Diagnose“ › „4-GB-Modus … einschalten“: setzt das „Large Address Aware“-Bit der 32-Bit-EXE (4 statt 2 GB Adressraum), damit ReShade große Effekte wie DLSS5_Feed.fx übersetzen kann (CoD4: „out of memory during compilation“).
- Original-EXE wird als .mfgbak gesichert, Ausschalten stellt sie wieder her. Gesperrt für Mehrspieler-/Anti-Cheat-EXEs.
- Die Diagnose schlägt den Modus vor, wenn der Speicherfehler auftritt und die EXE nur 2 GB nutzt.

## Änderungen in 3.30 – Spiel-EXE wählen
- Rechtsklick auf „▶ Starten“: Untermenü „Spiel-EXE“ mit allen Spiel-EXEs im Ordner (z. B. iw3sp.exe = Einzelspieler, iw3mp.exe = Mehrspieler), dazu je ein Eintrag „… starten“ zum direkten Starten einer anderen EXE.
- Ist eine EXE fest gewählt und liegen mehrere im Ordner, startet „▶ Starten“ diese EXE direkt statt über Steam & Co. (der Launcher würde sonst ggf. die andere öffnen).
- Läuft das Spiel unter einer anderen EXE als eingestellt, erkennt das Tool es trotzdem als „läuft“ und meldet das im Protokoll.
- „Automatisch wählen (Standard)“ hebt die feste Wahl wieder auf.

## Änderungen in 3.29
- MFG Probe 0.1.1: Beim Beenden des Spiels bleibt der letzte vollständige Stand (Auflösung, Effektliste) erhalten statt „0×0 / keine Effekte“.
- Rechtsklick auf „Diagnose“ › „MFG Probe hier aktualisieren“, wenn im Tool eine neuere Probe liegt.

## Änderungen in 3.28
- Diagnose erkennt „out of memory during compilation“ (32-Bit-Spiele wie CoD4 mit großem DLSS5_Feed.fx) und nennt Ursache und Abhilfe.

## Änderungen in 3.27
- Update-Quelle ist jetzt fest voreingestellt (Magrider2011Gitty/MFG-Unlock-Manager) – Tool-Updates und MFG Probe kommen ohne Eintragen.
- Ändern/abschalten: Rechtsklick auf „⟳ Nach Updates suchen“ › „Quelle für Tool-Updates festlegen …“ (Tooltip am Knopf weist darauf hin).

## Änderungen in 3.26 – eigenes ReShade-Add-on „MFG Probe“ (Stufe 1)
- Neuer Quellcode-Ordner `probe\` (C++, MIT): ein kleines eigenes ReShade-Add-on, das im Spiel mitläuft. Es greift nicht in DLSS/NGX ein, es misst und zeigt nur an.
- Es meldet jede Sekunde den **echten** Zustand an das Tool: Grafik-API, Auflösung, FPS, Tiefenpuffer/MSAA und alle geladenen Effekte mit an/aus. Die Diagnose zeigt das als Abschnitt „Live-Messfühler“ – damit muss nicht mehr aus Logdateien geraten werden.
- Einblendungen („DLSS 5 ON“, „MFG 4x AKTIV“) zeichnet die Probe direkt im Spiel – auch im exklusiven Vollbild, wo das Tool-Fenster nicht sichtbar ist.
- Feeder-Spiele: nach dem DLSS-5-Umschalter liest das Tool den tatsächlichen Zustand der Technik aus der Probe statt ihn zu schätzen.
- Rechtsklick auf „Diagnose“: Probe installieren/entfernen, FPS-Anzeige im Spiel.
- Die fertigen Dateien `mfg-probe.addon64/.addon32` baut GitHub Actions (Workflow `build.yml`, Job „probe“) und hängt sie an jedes Release. Das Tool lädt sie über die eingetragene Update-Quelle; neue ReShade-Installationen des Tools bekommen sie automatisch mit.

## Änderungen in 3.25 – Korrektur zur Signatur, Helfer-Status

- **Korrektur zu 3.24:** Die NGX-Zeilen „nvLoadSignedLibraryW() failed … Signatur“ sind harmlos. RenoDX (ab v6) lädt die angepasste `nvngx_dlssnr.dll` selbst und akzeptiert sie („custom runtime accepted“). Der Registry-Schalter `EnableSignatureOverride` ist dafür **nicht nötig**; Diagnose, Startprüfung und Einblendung melden diese Zeilen nicht mehr als Fehler. Wer den Schalter gesetzt hat, kann ihn über Rechtsklick „Diagnose“ › „NVIDIA-Signaturprüfung wieder normal stellen“ entfernen.
- **Diagnose 32-Bit:** zeigt, ob der 64-Bit-Helfer beim letzten Spielstart überhaupt lief (Log-Datum), und den Zustand von RenoDX im Helfer (`NR-VERDICT`: z. B. NOT_ENGAGED = noch keine Bilder vom Spiel).

## Änderungen in 3.24 – NVIDIA-Signaturprüfung (RTX 40, 32-Bit-Feeder)

- Die angepasste RTX-40-`nvngx_dlssnr.dll` ist nicht mehr von NVIDIA signiert. Im Feeder-Helfer (`host64`) lädt NGX sie selbst und der Treiber lehnt sie ab („nvLoadSignedLibraryW() failed … digitale Signatur … nicht bestätigt“, `0xBAD00000`).
- Neu: Rechtsklick auf „Diagnose“ › **„NVIDIA-Signaturprüfung für DLSS-DLLs lockern“** setzt nach Rückfrage (Administratorrechte) den bekannten Schalter `EnableSignatureOverride=1` unter `HKLM\SOFTWARE\NVIDIA Corporation\Global\NGXCore` (wie DLSSTweaks). Er betrifft nur NVIDIAs Prüfung der DLSS-DLLs, nicht Windows, und lässt sich im selben Menü wieder entfernen. Hinweis: gilt systemweit – in Spielen mit Anti-Cheat keine veränderten DLLs verwenden.
- Diagnose, Prüfung vor dem Start und Live-Einblendung erkennen den Signaturfehler und bieten die Lösung an.

## Änderungen in 3.22/3.23 – Bewegungsvektoren automatisch, Diagnose für 32-Bit

- 3.23: LumeniteFX-Download korrigiert (404) – das Repository hat keine Releases und den Standard-Branch `mainline`; geladen wird jetzt der Quellcode des Standard-Branches.

- **LumeniteFX Kernel automatisch:** Fehlt ein Bewegungsvektor-Effekt, lädt die Feeder-Einrichtung (32/64-Bit) LumeniteFX (`umar-afzaal/LumeniteFX`), kopiert `lumenite_Kernel.fx` samt Include-Dateien und Texturen nach `reshade-shaders` und stellt das ReShade-Preset ein: `DLSS5_MV_PROVIDER=3`, Kernel aktiv und direkt vor „DLSS 5 Feed“. Ohne Bewegungsvektoren bekommt DLSS 5 nur Nullen (Schlieren).
- Neuer Knopf **„LumeniteFX“ / „Vektoren ▾“** in der Feeder-Checkliste (Zeile Bewegungsvektoren): installieren/aktualisieren, Preset reparieren. Auch die Prüfung vor dem Start bietet das an.
- **Diagnose 32-Bit:** prüft Consumer, `nvngx_dlssnr.dll`/`nvngx_dlss.dll` und `dlss5-feed-host.log` im Ordner `host64` (statt fälschlich „FEHLT“), erkennt `host ngx 0x00000001` als Erfolg, zeigt den Feeder-Status statt „Kein DLSS FG“, meldet fehlende Bewegungsvektoren und **MSAA** (im Spiel ausschalten – ReShade kann multigesampelte Tiefe nicht lesen).

## Änderungen in 3.21 – DLSS5_Feed.fx kompiliert nicht

- **Shader-Header:** Ein direkt kopiertes ReShade bringt – anders als das offizielle Setup – keine Standard-Header mit. Fehlen `ReShade.fxh`/`ReShadeUI.fxh`, kompiliert `DLSS5_Feed.fx` nicht. Feeder-Einrichtung (32/64-Bit) und „Nur ReShade“ legen sie jetzt automatisch an (aus dem Feeder-Paket oder `crosire/reshade-shaders`).
- **Diagnose:** listet Effekte, die ReShade nicht kompilieren konnte, mit den ersten Fehlerzeilen und Ursache (fehlende Header, ReShade hängt an Direct3D 9 weil dgVoodoo2 nicht greift, fehlender Bewegungsvektor-Effekt).

## Änderungen in 3.19/3.20 – 32-Bit-Spiele und dgVoodoo2 automatisch

- 3.20: Behoben – beim Feeder-Download wurden nur die 64-Bit-Dateien übernommen. Jetzt kommen `dlss5-feed.addon32` und der komplette `host64`-Ordner mit; ein vorhandenes Paket wird beim ersten 32-Bit-Einrichten automatisch neu geladen.

- **32-Bit-Spiele:** „DLSS 5 einrichten“ legt jetzt alles nach der Feeder-Anleitung an – ohne offiziellen Installer:
  - neben die EXE: ReShade **32-Bit** (Add-on-Support), `dlss5-feed.addon32`, `DLSS5_Feed.fx`;
  - Ordner `host64\`: `dlss5-feed-host64.exe`, ReShade **64-Bit** als `dxgi.dll`, Neural-Consumer `renodx-dlss5.addon64`, `nvngx_dlssnr.dll` (RTX 40: RTX40-Variante) und `nvngx_dlss.dll` (aus deiner Bibliothek oder neueste aus `RankFTW/rhi-repo`);
  - DLSS-5-Panel im Spiel auf F7 (über ReShade, auch Vollbild).
- **DirectX 9 / 8 / DirectDraw (32-Bit):** dgVoodoo2 wird automatisch geladen (`dege-diosg/dgVoodoo2`) und eingerichtet: `MS\x86\D3D9.dll` (bzw. D3D8/DDraw+D3DImm), `dgVoodoo.conf` mit `OutputAPI=d3d11_fl11_0`, `DisableAndPassThru=false`, `VideoCard=internal3D`, 1 GB VRAM, `dgVoodooCpl.exe`. ReShade kommt dann als `dxgi.dll` (dgVoodoo belegt `d3d9.dll`; eine vorhandene ReShade-`d3d9.dll` wird umbenannt).
- **„dgVoodoo ▾“** (Checkliste, Zeile Grafik-API): Wasserzeichen an/aus (zeigt, ob dgVoodoo2 läuft), Einstellungen öffnen, Empfehlungen wiederherstellen, entfernen.
- Erkennung von DirectX 8 und DirectDraw; 64-Bit-DirectX-9-Spiele werden als „DXVK nötig“ markiert (nicht automatisiert).
- Feeder entfernen nimmt auch dgVoodoo2 wieder heraus.

## Änderungen in 3.18 – mehr Spiele in der Feeder-Ansicht

- **Spiele mit DLSS, aber ohne Frame Generation** fehlten bisher in der Feeder-Ansicht (und in der MFG-Ansicht). Jetzt erscheinen dort alle Spiele ohne Frame Generation:
  - ohne DLSS → DLSS 5 über den **Feeder** (wie bisher),
  - mit DLSS (Super Resolution) → DLSS 5 **direkt über RenoDX**, ohne Feeder und ohne Bewegungsvektoren. „DLSS 5 einrichten (RenoDX)“ installiert bei Bedarf auch ReShade.
- **Spiele ohne Launcher:** „+ Ordner“ fragt jetzt, ob es der Ordner eines Spiels oder ein **Ordner mit mehreren Spielen** ist (z. B. `D:\Spiele`). Bei Letzterem wird jeder Unterordner mit einer EXE als Spiel erkannt – ideal für ältere Spiele von CD/DVD, GOG-Offline-Installern usw.
- **Rockstar Games Launcher** wird zusätzlich zu Steam, Epic, GOG, Ubisoft, EA und Xbox ausgelesen.

## Änderungen in 3.17 – Prüfung vor dem Start, Support-Paket, Treiber, Profile, FPS, Auto-Build

- **Prüfung vor dem Start:** „▶ Starten“ prüft vorher: ReShade unter falschem Namen, nvngx_dlssg.dll unter 310 (z. B. nach Spiel-Update zurückgetauscht), Add-ons außerhalb des AddonPath, RenoDX + OptiScaler-DLSS-NR gleichzeitig, OptiScaler-Ladereihenfolge, Software-Pacing, Treiberprobleme. „Ja“ behebt alles Behebbare und startet. Abschaltbar per Rechtsklick auf „▶ Starten“ › „Vor dem Start prüfen“.
- **Support-Paket:** Rechtsklick auf „Diagnose“ › „Support-Paket (ZIP) erstellen“ – Diagnose, Protokoll, Dateiliste mit Versionen, alle Logs/INIs (auch `host64`), letzter Sitzungsbericht. Dateien über 20 MB (z. B. Crash-Dumps) bleiben draußen.
- **Treiber-Warnung:** NVIDIA-Treiberversion steht oben in der Kopfzeile. Bekannte Probleme werden gemeldet (Treiber unter 570 für DLSS 4/MFG; RenoDX 4.6/4.7 ab Treiber 616.64 → „Neueste“ wählen) – auch in Diagnose, Sitzungsbericht und Startprüfung (dort mit Ein-Klick-Lösung).
- **Spielprofile:** Rechtsklick auf „Diagnose“ › „Spielprofil exportieren/importieren“ (`*.mfgprofile.json`): MFG-Werte, ReShade-Menütaste, DLSS-5-Weg, DLL-Ersetzen, OptiScaler-Tasten, Feeder-Panel und DLSS-5-Taste. Nicht installierte Teile werden übersprungen und gemeldet.
- **FPS-Messung:** Rechtsklick auf „▶ Starten“ › „FPS messen“. Beim Start über das Tool misst PresentMon (wird automatisch geladen, fragt einmal nach Administratorrechten) mit. Im Sitzungsbericht: Ø-FPS, 1%-Low und bei MFG die geschätzte gerenderte Bildrate („48 → 290“). Die CSV liegt im Sitzungsordner.
- **Automatischer Bau (GitHub Actions):** `.github/workflows/build.yml` baut die EXE bei jedem Push auf einem Windows-Server von GitHub. Ein Tag `v3.17` (muss zu `AppVersion` in `src\MFGUnlockManager.cs` passen) erstellt ein Release mit der EXE.
- **Selbst-Update:** Rechtsklick auf „⟳ Nach Updates suchen“ › „Quelle für Tool-Updates festlegen“ (dein Repository). Danach prüft der Update-Check auch das Tool selbst, lädt die neue EXE, tauscht sie aus und startet neu.
- **Intern:** Die Oberfläche ist auf mehrere Dateien verteilt (`UI.cs`, `UI.Live.cs`, `UI.Diagnose.cs`, `UI.Install.cs`, `UI.Components.cs`, `UI.RenoDX.cs`, `UI.Feeder.cs`, `UI.Session.cs`, `UI.Extras.cs`). `build.bat` baut weiterhin alles aus `src\*.cs`.

### GitHub einrichten (einmalig)
1. Auf github.com ein neues Repository anlegen, z. B. `MFG-Unlock-Manager` (privat geht auch – dann funktionieren Tool-Updates ohne Anmeldung allerdings nicht; für Selbst-Update öffentlich wählen).
2. Den Inhalt dieses Ordners hochladen (GitHub Desktop: „Add existing repository“ → „Publish“; oder im Browser „Add file › Upload files“, dabei den Ordner `.github` mitnehmen).
3. Unter „Actions“ läuft „Build“ los; das Ergebnis (EXE) liegt danach unter dem Lauf bei „Artifacts“.
4. Für ein Release: „Releases › Draft a new release“, Tag `v3.17` anlegen und veröffentlichen – der Workflow hängt die EXE an.
5. Im Tool: Rechtsklick auf „⟳ Nach Updates suchen“ › Quelle festlegen: `deinname/MFG-Unlock-Manager`.

## Änderungen in 3.16 – DLSS 5 an/aus und „DLSS 5 ON“-Einblendung beim Feeder

- **Warum F6 im host64-Weg nicht geht:** Der Feeder schaltet die RenoDX-Hotkeys im Helfer bewusst ab, damit ein Tastendruck im Spiel nicht unbemerkt im Hintergrund umschaltet.
- **Neuer Umschalter:** Im Dialog „Panel im Spiel“ gibt es jetzt **„DLSS 5 an/aus“** (Standard F6). Das Tool legt die Taste als ReShade-Effekttaste auf die Feeder-Technik (`Key<Technik>@<Datei>.fx` im ReShade-Preset; erkennt `DLSS5_Feed` und das ältere `DLSS5_AIO_Feed`). Technik aus = normales Bild, an = DLSS 5. Panel-Taste (F7) und DLSS-5-Taste müssen verschieden sein. Voraussetzung: „DLSS 5 Feed“ wurde im ReShade-Menü einmal aktiviert (dann steht die Technik im Preset).
- **Einblendung:** Das Tool liest jetzt auch `dlss5-feed.log` sowie `host64\dlss5-feed-host.log` und `host64\ReShade.log` und blendet „DLSS 5 ON“ ein, sobald der Feeder liefert; beim Drücken der DLSS-5-Taste erscheint „DLSS 5 ON/OFF“. Fehler bei der Berechnung werden als „DLSS 5 FEHLER“ gemeldet.
- Hinweis: Die Einblendung des Tools ist ein Fenster über dem Spiel – im **exklusiven Vollbild** ist sie nicht sichtbar. Dafür das Spiel auf **Rahmenlos/Fenster** stellen.

## Änderungen in 3.15 – DLSS-5-Panel des Feeders im Spiel

- Ältere Spiele (32-Bit, DX9 über dgVoodoo2) laufen beim Feeder über den 64-Bit-Helfer `host64`. Dessen DLSS-5-Panel (Einstellungen des Neural-Consumers) lag bisher in einem Extra-Fenster.
- Neu in der Feeder-Ansicht: **„Panel im Spiel“** (Checkliste, letzte Zeile). Schreibt in `dlss5-feed.cfg`:
  - **Im Spiel – über ReShade** (`cast_mode=1`, `host_window=3`): Panel wird über das ReShade des Spiels gezeichnet, funktioniert auch im exklusiven Vollbild (nicht bei Direct3D 10).
  - **Im Spiel – Vorschau** (`cast_mode=0`): Live-Vorschau des Helferfensters, nur Fenster/rahmenlos.
  - **Eigenes Fenster** (`host_window=1`): wie bisher.
  - Taste (`cast_key`/`cast_mods`, Standard F7), Ecke (`cast_anchor`) und Größe (`cast_scale`).
- Im Spiel: Taste blendet das Panel ein, Esc blendet es aus. Gilt ab dem nächsten Spielstart; die alte cfg wird einmalig als `.mfgbak` gesichert.
- 32-Bit-/DX9-Spiele, in denen der Feeder (z. B. über den offiziellen Installer) bereits läuft, werden nicht mehr als „Helfer nötig“ markiert; `dlss5-feed.addon32` wird erkannt.

## Änderungen in 3.14 – ReShade vollautomatisch aus der Bibliothek

- **ReShade im Tool hinterlegt:** Wie die nvngx_dlssg.dll lädt das Tool ReShade (mit Add-on-Support) automatisch und speichert **ReShade64.dll und ReShade32.dll** bei sich. Fehlt etwas beim Start, wird es von selbst geladen; „Updates suchen“ hält es aktuell.
- **„Nur ReShade“** – auch für Spiele ohne Multi Frame Generation (Ansicht „Feeder“ oder „Alle“): Ein Klick richtet ReShade ohne das offizielle Setup ein. Das Tool erkennt die Grafik-API und wählt den passenden Namen: `dxgi.dll` (DX10/11/12), `d3d9.dll` (DX9), `opengl32.dll` (OpenGL) – bei 32-Bit-Spielen mit ReShade32. Vorher zeigt es alle Schritte an; eine ReShade.ini mit deiner Menütaste wird angelegt.
- **Vulkan** geht weiterhin nur über das offizielle Setup – das Tool bietet es dann direkt an (auch wenn das automatische Einrichten scheitert).
- **„ReShade ▾“** bei vom Tool installiertem ReShade: aktualisieren, ReShade.log öffnen, Hotkeys, offizielles Setup, **entfernen** (Originale werden wiederhergestellt, `reshade-shaders` bleibt).
- Auch das MFG-Einrichten nutzt jetzt bei DX9-Spielen `d3d9.dll` und bei 32-Bit-Spielen ReShade32.

## Änderungen in 3.12/3.13 – DLL im Tool hinterlegt, Scan-Cache

- **nvngx_dlssg.dll automatisch:** „Update“ in der Zeile nvngx_dlssg.dll (und „⟳ Nach Updates suchen“) lädt die neueste DLSS-FG-DLL aus `RankFTW/rhi-repo` und hinterlegt sie im Tool. Fehlt beim Start noch eine DLL, wird sie automatisch geladen. Scheitert der Download, bietet das Tool wie bisher TechPowerUp mit Download-Überwachung an.
- **Zu alte DLL in Spielen beheben:** Spiele mit MFG-Addon und nvngx_dlssg.dll unter 310 bekommen das ↑-Symbol. „Alle aktualisieren“ (oder „Installieren“) sichert die Original-DLL (`.mfgbak`) und setzt die hinterlegte neue ein. Wer „nvngx_dlssg.dll ersetzen“ für ein Spiel abgewählt hat, bleibt verschont.
- **„DLL ersetzen“ pro Spiel:** In der Checkliste (Zeile nvngx_dlssg.dll) erscheint bei zu alter DLL ein Knopf, der sie sofort ersetzt (lädt die neue vorher, falls nötig). DLLs, die ein Spiel-Update oder ein anderes Tool (z. B. DLSS5-Autopilot) auf eine Version unter 310 zurückgetauscht hat, werden von „Alle aktualisieren“ jetzt ebenfalls wieder ersetzt.
- Ist die GitHub-API gesperrt (Limit 60 Abfragen/Stunde), liest das Tool die Release-Seite direkt.
- **Scan-Cache:** Die Ergebnisse werden in `%APPDATA%\MFGUnlockManager\scancache.json` gespeichert. Beim Start werden Spiele, deren EXE und gefundene DLLs sich nicht verändert haben, direkt übernommen – nur geänderte oder neue Spiele werden durchsucht. „⟳ Scannen“ durchsucht weiterhin alles vollständig neu.

## Änderungen in 3.11 – RenoDX DLSS5 als Alternative zu OptiScaler, Hotkeys

- **DLSS-5-Weg pro Spiel:** In der Checkliste (Zeile OptiScaler) gibt es jetzt die Auswahl **OptiScaler / RenoDX**, sobald beides möglich ist (64-Bit-Spiel mit eigenem DLSS, oder Feeder/Bridge vorhanden).
  - **RenoDX → „Installieren“:** lädt das RenoDX-DLSS5-Add-on aus `RankFTW/rhi-repo` (dieselbe Quelle wie RHI und DLSS5oneclick), legt es als `renodx-dlss5.addon64` in den AddonPath und ergänzt `nvngx_dlssnr.dll`, falls sie fehlt (auf RTX 40 die RTX40-Variante, ca. 160 MB). Vorher zeigt das Tool alle Schritte an.
  - **Nur ein Neural-Consumer:** Ein aktives OptiScaler-DLSS-NR wird abgeschaltet (`[DlssNr] Enabled=false`), andere `renodx-dlss5*`-Varianten und `renodx-dlss.addon64` werden geparkt (`.mfgbak`). „Entfernen – zurück zu OptiScaler“ macht alles rückgängig.
  - Sind beide gleichzeitig aktiv, zeigt die Checkliste das rot an, „Beheben ▾“ schaltet OptiScaler-DLSS-NR ab. Auch die Diagnose meldet das.
- **Komponenten:** neue Zeile **RenoDX DLSS5** mit Versionswahl *Neueste / 4.70 / 4.55* (ältere Builds, falls neuere mit deinem Treiber abstürzen). „Alle aktualisieren“ bringt installierte Spiele auf die gewählte Version.
- **Hotkeys festlegen** („◉ Overlay“ › „Hotkeys festlegen …“ oder im OptiScaler-/RenoDX-Menü):
  - ReShade-Menü/Overlay (`KeyOverlay` in der ReShade.ini, Standard Pos1, auch mit Strg/Umschalt/Alt),
  - OptiScaler-Menü (`ShortcutKey`, Standard Einfg),
  - DLSS 5 an/aus beim OptiScaler-DLSS-NR (`ToggleKey`; bei RenoDX ist F6 fest eingebaut),
  - Status-Einblendung dieses Tools (Standard Strg+Umschalt+F6).
  - Optional für alle Spiele auf einmal; neue ReShade.ini-Dateien bekommen die gewählte Menütaste automatisch.

## Änderungen in 3.10 – ReShade unter falschem DLL-Namen

- **Erkennung:** Liegt ReShade als `d3d9.dll` oder `d3d10.dll` in einem DirectX-12-/Vulkan-Spiel (z. B. Red Dead Redemption), lädt das Spiel die Datei nie – im Spiel erscheint nichts. Das Tool zeigt jetzt „RESHADE WIRD NICHT GELADEN“ und in der Checkliste den Knopf **„Proxy korrigieren“** (benennt die Datei in `dxgi.dll` um; ist dxgi.dll von OptiScaler belegt, wird sie zu `ReShade64.dll` mit `LoadReshade=true`).
- **Geschützte EXEs** (Rockstar, Denuvo …) ohne lesbare Imports werden anhand von Streamline/`nvngx_dlssg.dll`/`dxcompiler.dll` als „DX12 (vermutet)“ erkannt statt „?“.
- **Diagnose:** listet auch d3d9/d3d10/opengl32-Proxys und erkennt die Platzhalter-`ReShade.log` des Setups („ReShade was not loaded“).
- Hinweis: Spiele mit Vulkan-Modus im Spiel auf **DirectX 12** stellen – als dxgi.dll greift ReShade nur unter DX12. Für Vulkan das offizielle Setup mit „Vulkan“ verwenden.

## Änderungen in 3.9 – Feeder-Pfad für ältere Spiele ohne DLSS
- **Ansichts-Umschalter** in der Werkzeugleiste (ersetzt „Nur mit FG“):
  - **Ansicht: MFG** zeigt Spiele mit DLSS Frame Generation, wie bisher.
  - **Ansicht: Feeder** zeigt ältere Spiele ohne jedes DLSS. Sie bekommen DLSS 5 über den DLSS5-Feeder.
  - **Ansicht: Alle** zeigt jedes gefundene Spiel. Spiele ohne DLSS laufen dort automatisch im Feeder-Modus.
- **Automatische Analyse:** Für jedes Spiel ohne DLSS findet das Tool im Hintergrund die EXE und liest deren Grafik-API aus der Import-Tabelle (DX12/DX11/DX10/DX9/Vulkan/OpenGL, 32- oder 64-Bit). Die Liste zeigt die API und einen eigenen Feeder-Status:
  - „Bereit für Feeder“
  - „Feeder · fehlt: …“
  - „Feeder eingerichtet“
  - „DLSS 5 AKTIV (Feeder)“
  - „32-Bit · Helfer nötig“
  - „DX9 · dgVoodoo2 nötig“
- **Eigene Checkliste im Feeder-Modus:** ReShade, Grafik-API, Feeder-Addon, `nvngx_dlss.dll`, `nvngx_dlssnr.dll`, Neural-Consumer, Bewegungsvektor-Effekt, Live-Status.
- **„DLSS 5 einrichten (Feeder)“** erledigt alles in einem Schritt:
  1. **ReShade** (Version mit Add-on-Support) direkt installieren, als `dxgi.dll` bzw. `opengl32.dll`, inklusive einfacher `ReShade.ini`.
  2. **Bausteine aus deiner Bibliothek** übernehmen: `renodx-dlss5` als Neural-Consumer, `nvngx_dlssnr.dll` und die neueste `nvngx_dlss.dll`, jeweils aus einem anderen Spiel, in dem sie schon liegen (z. B. Titan Quest II).
  3. **Feeder** installieren (`dlss5-feed.addon64` + `DLSS5_Feed.fx`).

  Alles wird gesichert und im Manifest vermerkt. „Deinstallieren“ entfernt genau diese Dateien wieder. Mit „Vorschau“ siehst du vorher jeden Schritt.
- **Was noch von Hand nötig ist:**
  - **Bewegungsvektoren:** einen Bewegungsvektor-Effekt installieren (empfohlen LumeniteFX) und im ReShade-Menü (Pos1) über „DLSS 5 Feed“ aktivieren.
  - **32-Bit-Spiele:** brauchen den 64-Bit-Helfer des offiziellen Feeder-Installers.
  - **DX9-Spiele:** brauchen dgVoodoo2.
  - **Vulkan:** ReShade dort über das offizielle Setup installieren.

## Änderungen in 3.8
- **DLSS-5-Hotkey auch für OptiScaler DLSS-NR:** Der Fork hat einen eigenen Eintrag `[DlssNr] ToggleKey`, der standardmäßig leer ist. Über **„Verwalten ▾“ › „F6 als DLSS-5-Hotkey einrichten“** wird er auf F6 gesetzt (`0x75`). Damit schaltest du in allen Spielen gleich, egal ob über RenoDX oder OptiScaler.
- **Einblendung beim Umschalten:** Der Fork schreibt sein Ein- und Ausschalten nicht ins Log. Das Tool erkennt den F6-Druck deshalb selbst, aber nur wenn das Spiel im Vordergrund ist. Die Taste wird dabei nicht abgefangen, das Spiel erhält sie wie gewohnt. Eingeblendet wird „DLSS 5 ON“ bzw. „DLSS 5 OFF“.
- Hinweis: Wird DLSS-NR stattdessen im OptiScaler-Menü ausgeschaltet, sieht das Tool das nicht. Das Wiedereinschalten erkennt es, sobald OptiScaler dazu eine Zeile ins Log schreibt.

## Änderungen in 3.7
- **OptiScaler-Menü (Einfg) öffnet sich nicht:** Das passiert, wenn ReShade `dxgi.dll` belegt und OptiScaler nur nebenher als `winmm.dll` o. ä. läuft. OptiScaler kommt dann nicht an die Bildausgabe und kann sein Menü nicht zeichnen. DLSS-NR läuft trotzdem.
  - Das Tool erkennt das und markiert es rot in der Checkliste.
  - **„Reparieren ▾“ › „Ladereihenfolge reparieren“** setzt die Methode aus der OptiScaler-Doku um: OptiScaler wird zur `dxgi.dll`, ReShade zur `ReShade64.dll`, und in der `OptiScaler.ini` wird `LoadReshade=true` gesetzt. ReShade (mit MFG-Addon) wird dann von OptiScaler geladen. Das lässt sich jederzeit über dasselbe Menü zurücksetzen.
  - Fremde OptiScaler-Installationen, z. B. der DLSS-NR-Fork von DLSS5-Autopilot, werden nicht durch das normale OptiScaler überschrieben.
- **Software-Pacing:** Steht `ForceFlipMeteringOff=1` in der INI, ist die Zeile in der Checkliste jetzt rot und hat den Button **„Beheben“**. Ein Klick schaltet es aus, damit der erzwungene Multiplikator greift.

## Änderungen in 3.6
- **DLSS 5 über OptiScaler DLSS-NR wird erkannt:** Manche Spiele, z. B. von DLSS5-Autopilot eingerichtet, nutzen statt RenoDX DLSS5 (ReShade) den OptiScaler-DLSS-NR-Fork. Der schreibt in die `OptiScaler.log`, nicht in die `ReShade.log`. Das Tool liest jetzt auch diese mit:
  - Die Einblendung zeigt „DLSS 5 ON · OptiScaler DLSS-NR · Menü: Einfg“.
  - Die Checkliste zeigt den Live-Status.
  - Die Diagnose hat einen eigenen Abschnitt „AUSWERTUNG DLSS 5 (OptiScaler DLSS-NR)“.

  Bisher hieß es dort fälschlich „nicht geladen“.
- **Hinweis:** Bei OptiScaler DLSS-NR wird DLSS 5 im OptiScaler-Menü (Taste Einfg) ein- und ausgeschaltet, bei RenoDX DLSS5 mit F6.

## Änderungen in 3.5
- **Spiel direkt aus dem Tool starten:** In der Detailansicht gibt es oben den Button **„▶ Starten“**.
  - **Linksklick** startet das Spiel über seinen Launcher: Steam (`steam://rungameid/…`), Epic, Ubisoft Connect oder GOG Galaxy. Damit funktionieren DRM, Cloud-Saves und Overlays wie gewohnt. Ohne passenden Launcher wird die EXE direkt gestartet.
  - **Rechtsklick** öffnet weitere Optionen: „EXE direkt starten“, „EXE direkt starten – ausführliches Logging (NGX)“ (setzt `DLSS5_FEED_NGX_VERBOSE=1`), „Letzten Sitzungsbericht öffnen“, „Ordner mit Sitzungsberichten öffnen“ und „Bericht jetzt erstellen“.
- **Sitzungsberichte:** Wird ein Spiel aus dem Tool gestartet, erstellt das Tool nach dem Beenden automatisch einen Bericht unter `%APPDATA%\MFGUnlockManager\sessions\<Spiel>_<Datum>`. Er enthält:
  - die Diagnose,
  - Spieldauer, Komponenten-Versionen, live erkanntes MFG/DLSS 5 und das Tool-Protokoll der Sitzung,
  - Kopien der passenden Logs (`ReShade.log`, `OptiScaler.log`, Feeder/Bridge-Logs) und Konfigurationen.

  Läuft ein Spiel kürzer als 30 Sekunden, weist der Bericht auf einen möglichen Absturz hin. Für Fehlermeldungen reicht dann der Ordner bzw. `Sitzungsbericht.txt`.
- **Sprache Deutsch / English:** Der Button **„Sprache: DE“ / „Language: EN“** in der Kopfzeile schaltet das ganze Tool sofort um, ohne Neustart. Das betrifft Oberfläche, Meldungen, Protokoll, Diagnose, Sitzungsberichte und die Einblendung im Spiel. Beim ersten Start richtet sich die Sprache nach Windows, die Wahl wird gespeichert. Bereits geschriebene Protokollzeilen bleiben in der alten Sprache.

## Änderungen in 3.4
- **Einblendung im Spiel:** Während ein Spiel läuft, liest das Tool die `ReShade.log` alle 0,5 Sekunden mit. Bei Ereignissen erscheint oben links für ein paar Sekunden eine kleine Einblendung:
  - **„DLSS 5 ON“** bzw. **„DLSS 5 OFF“**, sobald Neural Rendering anspringt oder du es umschaltest,
  - **„DLSS 5 · nativ“**, wenn das Upscaling abgelehnt wird und RenoDX nativ weiterläuft,
  - **„MFG 6x AKTIV“**, wenn das Erzwingen greift.

  Die Einblendung ist klick-durchlässig und nimmt dem Spiel nicht den Fokus. Einstellungen gibt es über **„◉ Overlay“** in der Werkzeugleiste: an/aus, Ecke, Anzeigedauer (2/3/5 s), Test-Einblendung.
- **Hotkeys:**
  - **F6** schaltet DLSS 5 im Spiel an und aus. Das ist der eingebaute Hotkey von RenoDX DLSS5, das Tool erkennt jedes Umschalten und blendet den neuen Zustand ein.
  - **Strg+Umschalt+F6** blendet jederzeit den aktuellen Status ein (DLSS 5 + MFG).
- **Live-Status:** Die Checkliste zeigt „DLSS 5 AN · nativ · F6 schaltet“, die Kopfzeile zählt Spiele mit laufendem DLSS 5.
- **Komponenten besser sichtbar:** Die Kopfzeile zeigt alle Komponenten mit Version als farbige Chips (grün = bereit, gelb „↑“ = gerade neu geladen, grau = fehlt) und die Uhrzeit des letzten Update-Checks. Der Komponenten-Bereich ist farbig hervorgehoben, Versionen sind fett, frisch geladene Teile tragen „NEU“.
- **Diagnose „AUSWERTUNG DLSS 5“:** Erfolgreiche Neural-Rendering-Durchläufe, letzter F6-Zustand, abgelehntes Upscaling (mit Tipp `NREnableUpscaling=0`) und der Hinweis auf RenoDX v4.6/4.7 mit neueren Treibern. Wiederholte Meldungen (`vtable`, `Reference count`) werden ausgeblendet.
- **Hinweis:** Die Einblendung ist ein eigenes Fenster über dem Spiel. Im randlosen Vollbild bzw. Fenstermodus wird sie angezeigt, in echtem exklusivem Vollbild unter Umständen nicht.

## Änderungen in 3.3
- **Addons im falschen Ordner:** Ist in der `ReShade.ini` ein `AddonPath` gesetzt, lädt ReShade Addons nur von dort. Addons, die trotzdem neben der EXE liegen (z. B. `renodx-dlss5.addon64`), werden jetzt erkannt und rot markiert („wird NICHT geladen“). Ein Klick auf **„In AddonPath holen“** verschiebt sie an die richtige Stelle. Als Neural-Consumer zählt nur noch, was ReShade tatsächlich laden kann.
- **DLSS5-Autopilot-Fehlinstallation:** Hat Autopilot für eine andere EXE installiert (z. B. den Starter `TQ2.exe` statt `TQ2-Win64-Shipping.exe`), weist die Diagnose darauf hin.
- **Diagnose bestätigt MFG:** Sie meldet „Erzwingen hat gegriffen: 2x → 6x“ samt gemessener Bildzahl und zeigt die Log-Zeilen des Neural-Consumers. Der Streamline-Hinweis erscheint nur noch, wenn es wirklich bei 4x hängt.

## Änderungen in 3.2
- **Fehler behoben:** „Software-Pacing“ (`ForceFlipMeteringOff`) war fälschlich standardmäßig eingeschaltet. Laut Addon-Doku ist der Standard `0`, die Option ist nur für Freezes bei 3x/4x gedacht. Solange sie aktiv ist, erzwingt das Addon keinen Multiplikator. Betroffene Spiele erscheinen mit **↑ Pacing-Standard**, „Alle aktualisieren“ korrigiert das (übrige Einstellungen bleiben).
- **Diagnose wertet MFG-Meldungen aus:** blockiertes Erzwingen, Spiele mit eigener Menü-Kompatibilität (z. B. Star Wars Outlaws), alte Streamline-Version mit festem Limit.
- **Alte Logs** von früheren Versuchen werden als „ALT“ markiert und nicht mehr als aktueller Fehler gewertet.
- **DLSS 5 wird immer bewertet:** Neural-Consumer, `nvngx_dlssnr.dll`, passende Route. Hinweis, dass DX12-Spiele mit eigenem DLSS weder Feeder noch Bridge brauchen.

## Hinweise
- **Nur RTX 40.** RTX 50 kann MFG nativ, RTX 30 wird nicht unterstützt.
- **Anti-Cheat:** Nicht in Online-Spielen verwenden, es besteht Bann-Risiko.
- Ein Spiel-Update oder „Dateien überprüfen“ setzt die DLL zurück. Dann einfach erneut installieren.
- Schreibschutz (z. B. unter `Program Files`): Das Tool bietet dann selbst einen Neustart als Administrator an.

Inoffiziell, nicht von NVIDIA. Es werden keine NVIDIA-Dateien mitgeliefert.
