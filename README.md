<p align="center"><img src="docs/bilder/kopf.svg" alt="MFG Unlock Manager: flüssigere und schönere Spiele, pro Spiel per Schalter" width="100%"></p>

<p align="center"><b>Deutsch</b> · <a href="README.en.md">English</a></p>

<p align="center">
<a href="../../releases/latest"><b>⬇ Neueste Version herunterladen</b></a> · <a href="LIESMICH.md">Anleitung und alle Änderungen</a> · <a href="../../issues">Fehler melden</a>
</p>

Der MFG Unlock Manager ist ein kostenloses Windows-Programm für Einzelspieler-Spiele. Er findet deine installierten Spiele, zeigt, was bei jedem möglich ist, und richtet es mit einem Schalter ein. Alles lässt sich wieder entfernen.

![Einfache Ansicht: links die Spiele, rechts die Schalter in zwei Gruppen](docs/bilder/einfach.png)

## Was läuft auf welcher Karte?

**Freie Variante: nicht an NVIDIA gebunden** (im Tool blau, Schild „FREI“)

| Schalter | Was es bringt | Karten | Technik von |
|---|---|---|---|
| **Schöneres Bild** | glättet Kanten, schärft, macht das Bild klarer | jede | diesem Projekt |
| **Mehr Bilder mit FSR** | 2x | jede | AMD |
| **Mehr Bilder mit XeSS** | 2x | jede | Intel |
| **Mehr Bilder mit ANR** (Beta) | bis 6x | RTX 20 bis 50, GTX 16, Radeon ab RX 5000, Intel Arc | Apex Compute |
| **Altes Spiel modern machen** | übersetzt DirectX 8 und 9 nach Vulkan | jede mit aktuellem Vulkan-Treiber | DXVK |

**NVIDIA-Variante** (im Tool grün, Schild „NVIDIA“)

| Schalter | Was es bringt | Karten |
|---|---|---|
| **Mehr Bilder mit MFG** | Multi Frame Generation bis 6x | RTX 40 (RTX 50 kann das ohne dieses Tool) |
| **KI-Bild mit DLSS 5** | ein neuronales Netz rechnet Licht und Oberflächen neu, kostet viel Leistung | offiziell RTX 50; auf RTX 40 inoffiziell, mit einer angepassten Datei aus fremder Quelle |

Was in einem Spiel geht, hängt vom Spiel ab. „Mehr Bilder“ braucht meist ein DirectX-12-Spiel mit DLSS, FSR oder XeSS, und manche Spiele schaffen höchstens 2x. Das Tool zeigt das an, bevor du etwas einschaltest.

Mit einer Karte von AMD oder Intel sieht dieselbe Ansicht so aus:

![Dieselbe Ansicht mit einer AMD-Karte](docs/bilder/einfach-amd.png)

## Im Spiel

<img src="docs/bilder/f8-menue.png" alt="Menü im Spiel" width="270" align="right">

**F8** öffnet ein Menü direkt im Spiel, auch im Vollbild:

- DLSS 5 an- und ausschalten, Stärke, Stil, Details und Farbe einstellen
- Bildprofile „Sanft“, „Standard“ und „Kräftig“
- die eigene Bildverbesserung
- Vergleichsbilder mit und ohne DLSS 5

| Taste | Wirkung |
|---|---|
| **F8** | Menü öffnen und schließen |
| **F6** | DLSS 5 an/aus (bei Spielen mit eigenem DLSS) |
| **F11** | Zwischenbilder von ANR an/aus |
| **Strg + F8** | Vergleichsbild aufnehmen |

Eine kurze Einblendung zeigt, was gerade an ist.

<br clear="right">

## Eigene Bildverbesserung

Ein eigener Effekt, der ohne NVIDIA und ohne KI auskommt. Links ohne, rechts mit Stufe „Kräftig“ (vergrößerter Ausschnitt aus unserem Testprogramm, kein Spiel):

![Vergleich: Treppenstufen an den Kanten werden geglättet, das Muster wird deutlicher](docs/bilder/bildverbesserung.png)

## Für alle, die mehr wollen

Ein Klick auf **„Profi“** zeigt jede Einstellung, jeden Baustein und jede Prüfung.

![Profi-Ansicht mit Bausteinen, Checkliste und Einstellungen](docs/bilder/profi.png)

<img src="docs/bilder/mods.png" alt="Mod-Übersicht eines Spiels" width="380" align="right">

- **Mods auf einen Blick:** was im Spielordner liegt, von wem es stammt und was sich gegenseitig stört. Einzelne Mods lassen sich per Schalter pausieren.
- **Diagnose:** liest die Protokolle nach dem Spielen aus und nennt die Ursache, wenn etwas nicht lief.
- **Funktionierender Stand:** Das Tool merkt sich, womit ein Spiel lief, und kann dorthin zurück.
- **Fassungen festhalten:** Neue Versionen der Bausteine lassen sich für einzelne Spiele aufhalten oder zurücknehmen.
- **Sicherung:** auf NAS oder eine zweite Platte, Wiederherstellen geht ohne Internet.
- **Ältere Spiele:** auch 32-Bit-Spiele mit DirectX 8 und 9.
- **Deutsch und Englisch**, umschaltbar im Fenster.

<br clear="right">

## Loslegen

1. [`MFG-Unlock-Manager.exe`](../../releases/latest) herunterladen und starten (Windows 10 oder 11, 64-Bit). Es wird nichts installiert.
2. Links ein Spiel wählen, rechts einschalten, was du möchtest.
3. Spiel starten. Bei „Mehr Bilder mit MFG“ und „… mit ANR“ zusätzlich im Spiel **DLSS Frame Generation** einschalten.

Gefällt es dir nicht: **„Alles aus diesem Spiel entfernen“** nimmt alles wieder heraus, was das Tool eingerichtet hat, und stellt gesicherte Originaldateien zurück.

> Windows warnt beim ersten Start, weil die Datei nicht signiert ist: „Weitere Informationen“ › „Trotzdem ausführen“. Jede Version baut GitHub aus dem Quellcode hier; das Protokoll steht unter [Actions](../../actions).

## Gut zu wissen

- **Nur für Einzelspieler-Spiele.** In Online-Spielen mit Anti-Cheat droht eine Sperre. Erkennt das Tool so einen Schutz, sperrt die einfache Ansicht alle Schalter.
- **Kein Wunder bei niedriger Bildrate:** Zwischenbilder machen die Bewegung flüssiger, die Steuerung reagiert dadurch nicht schneller. Am besten wirkt es ab etwa 60 echten Bildern pro Sekunde.
- **Inoffiziell:** Das Projekt gehört weder zu NVIDIA, AMD, Intel noch zu einem der unten genannten Projekte. Dateien von NVIDIA und ANR liegen nicht in diesem Repo.
- Benutzung auf eigene Gefahr.

## Worauf es aufbaut

[ReShade](https://github.com/crosire/reshade) · [OptiScaler](https://github.com/optiscaler/OptiScaler) · [DXVK](https://github.com/doitsujin/dxvk) · [DLSS5-Feeder](https://github.com/jlrouzies-fr/DLSS5-Feeder) · [DLSS5-Bridge](https://github.com/NIGos/dlss5-bridge) · [MFGAdaUnlock-RenoDx](https://github.com/mavismmg/MFGAdaUnlock-RenoDx) · [ANR](https://github.com/apex-compute/ANR)

Danke an alle, die daran arbeiten. Mehrere davon bauen wir selbst aus dem Quellcode und sichern diesen, damit das Tool weiterläuft, falls ein Projekt einmal verschwindet. Die Lizenzen liegen den jeweiligen Paketen bei.
