# Prüft DXVK + „ReShade mit MFG“ ohne Grafikkarte: Software-Vulkan (Mesa lavapipe), Programm läuft OHNE Adminrechte,
# weil der Vulkan-Loader Pfade aus der Umgebung bei Administratoren ignoriert.
param([int]$Bits)
$ErrorActionPreference = 'Stop'; $fehler = @()
$x = if ($Bits -eq 32) { 'x86' } else { 'x64' }
function Soll($bed, $text) { if ($bed) { Write-Host "CMP ✓ $text" } else { Write-Host "CMP ✗ $text"; $script:fehler += $text } }
function Starte($d, $argumente, $schritte, $admin) {
  Set-Content "$d\start.cmd" "@echo off`r`ncd /d $d`r`nset MFG_STEPS=$schritte`r`n$(if (!$admin) { "set MFG_NORMAL=1`r`n" })iw3sp.exe $argumente > aus.txt 2>&1`r`necho fertig> fertig.txt" -Encoding oem
  Remove-Item "$d\fertig.txt" -ErrorAction SilentlyContinue
  & icacls $d /grant '*S-1-1-0:(OI)(CI)F' /T /Q | Out-Null
  $p = Start-Process cmd "/c $d\start.cmd" -PassThru
  for ($i = 0; $i -lt 420 -and !(Test-Path "$d\fertig.txt"); $i++) { Start-Sleep 1 }
  if (!(Test-Path "$d\fertig.txt")) { Get-Process iw3sp -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 1 }
  $o = if (Test-Path "$d\aus.txt") { Get-Content "$d\aus.txt" -Raw } else { '(keine Ausgabe)' }
  Write-Host "CMP $(Split-Path $d -Leaf): $($o -replace '\s*\r?\n', ' | ')"; return $o
}
function Neu($name) {
  $d = "C:\mfgtest\$name"; New-Item -ItemType Directory -Force $d | Out-Null
  Copy-Item d3d9test.exe "$d\iw3sp.exe"; Copy-Item "dxvk\d3d9-$Bits.dll" "$d\d3d9.dll"
  Set-Content "$d\dxvk.conf" "dxvk.allowFse = False"
  return $d
}
function Lies($f) { if (Test-Path $f) { Get-Content $f -Raw } else { '' } }

# 1. DXVK allein
$d = Neu 'allein'
$o = Starte $d '1280 720 - 3' "r w300 n w300 s$d\bild.bmp" $false
$dl0 = Lies "$d\iw3sp_d3d9.log"
Soll ($o -match 'Ende 0' -and $dl0 -match 'llvmpipe') 'DXVK allein: DirectX 9 läuft über Vulkan, Reset und neues Gerät klappen'
Soll ($o -match 'Integritaet 0x2000') 'Test läuft ohne Adminrechte'
Soll ((Lies "$d\iw3sp_d3d9.log") -notmatch 'MFG_ReShade.json') 'Ohne MFG_ReShade.json ändert sich nichts'

# 2. DXVK mit „ReShade mit MFG“ im Spielordner, Feeder eingebaut
$d = Neu 'spiel'
Copy-Item "rsmfg\mfg-reshade$Bits.dll" $d; Copy-Item "mfg-dxvk\MFG_ReShade$Bits.json" "$d\MFG_ReShade.json"
Set-Content "$d\ReShadePreset.ini" "PreprocessorDefinitions=DLSS5_MV_PROVIDER=5,RESHADE_DEPTH_INPUT_IS_REVERSED=0`r`nTechniques=DLSS5_Feed@DLSS5_Feed.fx`r`n"
$ini = "[GENERAL]`r`nEffectSearchPaths=.\reshade-shaders\Shaders\**`r`nPresetPath=.\ReShadePreset.ini`r`n[OVERLAY]`r`nTutorialProgress=4`r`n[MFG_UNLOCK]`r`nFeeder=1`r`nProbe=1`r`nLanguage=de`r`n"
$rx = "[RenoDX.DLSS5]`r`nConfigVersion=10`r`nNeuralUplift=1`r`nNRIntensity=0.85`r`n"
if ($Bits -eq 32) {
  New-Item -ItemType Directory -Force "$d\host64" | Out-Null; Copy-Item rsmfg\mfg-host64.exe "$d\host64\dlss5-feed-host64.exe"
  Set-Content "$d\host64\renodx-dlss5.addon64" 'Platzhalter'; Set-Content "$d\host64\ReShade.ini" $rx
} else { $ini += $rx }
Set-Content "$d\ReShade.ini" $ini
$o = Starte $d '1440 960 DLSS5_Feed.fx 300' "w9000 k119 w900 s$d\menue.bmp k119 r w900 k36 w900 s$d\pos1.bmp k36 w500" $false
$log = Lies "$d\ReShade.log"; $fl = Lies "$d\dlss5-feed.log"; $dl = Lies "$d\iw3sp_d3d9.log"
Soll ($o -match 'Ende 0') 'Effekt übersetzt, Zurücksetzen klappt, Programm sauber beendet'
Soll ($dl -match 'MFG_ReShade.json from the game folder') 'DXVK meldet ReShade aus dem Spielordner an'
Soll ($log -match 'vkCreateInstance' -and $log -match 'vkCreateSwapchainKHR') 'ReShade läuft als Vulkan-Schicht, ohne Eintrag in Windows'
Soll ($log -match 'Registered add-on "DLSS 5 Feed" \(built-in\)') 'Feeder eingebaut'
Soll ($fl -match 'technique found') 'Feeder findet seinen Effekt'
$pj = Get-ChildItem "$env:TEMP\MFGUnlockManager\probe" -Filter *.json -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
$pt = if ($pj) { Get-Content $pj.FullName -Raw } else { '' }
Write-Host "CMP Probe: $(($pt -split ',"toggleKey')[0])"
# DXVK füllt neue Bilder einmal mit 0, deshalb zählt das Verhältnis (wie im Tool)
$eins = if ($pt -match '"depthClearOne":(\d+)') { [int]$Matches[1] } else { 0 }; $null_ = if ($pt -match '"depthClearZero":(\d+)') { [int]$Matches[1] } else { 0 }
Soll ($eins -ge 20 -and $eins -ge 0.9 * ($eins + $null_)) 'Probe misst die Tiefenrichtung über Vulkan'
Soll ($fl -notmatch 'EXCEPTION RECORDED') 'Kein Absturz im Feeder beim Beenden'
Soll ($fl -match '\[panel\] shown') 'Menü öffnet mit F8'
# Software-Vulkan kann keine Bilder mit anderen Programmen teilen; genau dort und erst dort muss der Feeder aufhören
if ($Bits -eq 32) { Soll ($fl -match 'vkCreateDevice hook installed' -and $fl -match 'first frame fed' -and $fl -match 'external_memory_win32\s+unsupported by driver') 'Feeder erreicht den Austausch mit dem 64-Bit-Helfer (mehr geht ohne NVIDIA-Karte nicht)' }
$reg = foreach ($k in 'HKCU:\Software\Khronos\Vulkan\ImplicitLayers', 'HKLM:\Software\Khronos\Vulkan\ImplicitLayers', 'HKLM:\Software\WOW6432Node\Khronos\Vulkan\ImplicitLayers') { if (Test-Path $k) { (Get-Item $k).Property } }
Soll (-not ($reg -match 'ReShade')) 'Kein Eintrag in der Registry'

# 3. Als Administrator: Spiel muss laufen, nur ohne ReShade
$d3 = 'C:\mfgtest\admin'; Copy-Item $d $d3 -Recurse; Remove-Item "$d3\*.log", "$d3\*.bmp"
$o = Starte $d3 '1280 720 - 3' '' $true
Write-Host "CMP Als Administrator: ReShade $(if (Test-Path "$d3\ReShade.log") { 'geladen' } else { 'nicht geladen' })"
Soll ($o -match 'Ende 0') 'Als Administrator läuft das Spiel weiter'

# 4. In Windows ist schon ein anderes ReShade für Vulkan eingetragen (z. B. vom DLSS5-Autopilot)
New-Item -ItemType Directory -Force C:\fremd | Out-Null
Copy-Item "rsmfg\mfg-reshade$Bits.dll" "C:\fremd\ReShade$Bits.dll"
(Get-Content "mfg-dxvk\MFG_ReShade$Bits.json" -Raw) -replace 'mfg-reshade', 'ReShade' -replace 'mfg_reshade', 'reshade' | Set-Content "C:\fremd\ReShade$Bits.json"
$kk = if ($Bits -eq 32) { 'HKLM:\Software\WOW6432Node\Khronos\Vulkan\ImplicitLayers' } else { 'HKLM:\Software\Khronos\Vulkan\ImplicitLayers' }
New-Item $kk -Force | Out-Null; New-ItemProperty $kk -Name "C:\fremd\ReShade$Bits.json" -Value 0 -PropertyType DWord -Force | Out-Null
$d4 = 'C:\mfgtest\ohneeigenes'; Copy-Item $d $d4 -Recurse; Remove-Item "$d4\*.log*", "$d4\*.bmp", "$d4\MFG_ReShade.json", "$d4\mfg-reshade*.dll"
$o = Starte $d4 '1280 720 - 3' '' $false
Soll ((Lies "$d4\ReShade.log") -match 'loaded from .C:\\fremd') 'Gegenprobe: Das fremde ReShade lädt, solange kein eigenes im Ordner liegt'
$d5 = 'C:\mfgtest\fremd'; Copy-Item $d $d5 -Recurse; Remove-Item "$d5\*.log*", "$d5\*.bmp"
$o = Starte $d5 '1440 960 DLSS5_Feed.fx 300' '' $false
$l5 = Lies "$d5\ReShade.log"
Write-Host "CMP $(($l5 -split "`n")[0])"
Soll ($o -match 'Ende 0' -and $l5 -match 'loaded from .C:\\mfgtest\\fremd\\mfg-reshade' -and $l5 -match 'DLSS 5 Feed" \(built-in\)' -and !(Test-Path "$d5\ReShade.log1")) 'Eigenes ReShade gewinnt, das fremde bleibt draußen'
Soll ((Get-Item $kk).Property -contains "C:\fremd\ReShade$Bits.json") 'Der fremde Eintrag in Windows bleibt bestehen'

# 5. Ein Add-on gibt sein Bild erst beim Ende des Geräts frei, wie der Feeder (Absturz beim Beenden in CoD4)
$d6 = 'C:\mfgtest\ende'; Copy-Item $d $d6 -Recurse; Remove-Item "$d6\*.log*", "$d6\*.bmp"; Copy-Item "vkexit.addon$Bits" $d6
$o = Starte $d6 '1280 720 - 3' '' $false
$v = (Lies "$d6\vkexit.txt") -replace '\s+', ' '; Write-Host "CMP Ende: $v"
Soll ($o -match 'Ende 0' -and $v -match 'angelegt freigegeben') 'Eigene Bilder lassen sich beim Beenden freigeben, ohne Absturz'

Add-Type -AssemblyName System.Drawing
Get-ChildItem C:\mfgtest\*\*.bmp | ForEach-Object {
  $b = [Drawing.Image]::FromFile($_.FullName); $p = $_.FullName -replace 'bmp$', 'png'; $b.Save($p, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
  Write-Host "PNG$Bits $($_.Directory.Name)-$($_.BaseName).png $([Convert]::ToBase64String([IO.File]::ReadAllBytes($p)))"
}
$log -split "`n" | Select-Object -Last 70 | ForEach-Object { Write-Host "LOG $_" }
$fl -split "`n" | Select-Object -Last 60 | ForEach-Object { Write-Host "FEED $_" }
$dl -split "`n" | Select-Object -First 60 | ForEach-Object { Write-Host "DXVK $_" }
if ($fehler.Count) { Write-Error "$($fehler.Count) Prüfung(en) fehlgeschlagen"; exit 1 }
