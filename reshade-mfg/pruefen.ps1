# Prüft die fertige DLL in einem Testprogramm (ohne Grafikkarte, Software-Adapter)
param([int]$Bits)
$ErrorActionPreference = 'Stop'
$dll = "fertig\mfg-reshade$Bits.dll"; $fehler = @()
function Neu($name, $ini) {
  $d = "$PWD\$name"; New-Item -ItemType Directory -Force $d | Out-Null
  Copy-Item mfg-fxwarm.exe "$d\iw3sp.exe"; Copy-Item $dll "$d\dxgi.dll"
  Set-Content "$d\ReShadePreset.ini" "PreprocessorDefinitions=DLSS5_MV_PROVIDER=5,RESHADE_DEPTH_INPUT_IS_REVERSED=0`r`nTechniques=DLSS5_Feed@DLSS5_Feed.fx`r`n"
  Set-Content "$d\ReShade.ini" "[GENERAL]`r`nEffectSearchPaths=.\reshade-shaders\Shaders\**`r`nPresetPath=.\ReShadePreset.ini`r`n[OVERLAY]`r`nTutorialProgress=4`r`n$ini"
  return $d
}
function Soll($bed, $text) { if ($bed) { Write-Host "CMP ✓ $text" } else { Write-Host "CMP ✗ $text"; $script:fehler += $text } }

# 1. Alles eingebaut, Gerät wird einmal verworfen (wie CoD4 über dgVoodoo), Menü öffnen und bedienen
$vgl = "CompareKey=122`r`nCompareMods=0`r`nCompareTest=1`r`nCompareFolder=$PWD\vergleich`r`n"   # F11, ohne NVIDIA-Karte
$d = Neu 'spiel' "[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`n$vgl"
if ($Bits -eq 32) { $t = "$d\host64"; New-Item -ItemType Directory -Force $t | Out-Null } else { $t = $d }
$rx = "[RenoDX.DLSS5]`r`nConfigVersion=10`r`nNeuralUplift=1`r`nNRPreset=0`r`nNRStyle=1`r`nNRIntensity=0.85`r`nNRTransferStrength=1`r`nNRColorStrength=1`r`nNRLocalTone=1`r`nNRLocalStructure=1`r`nNRSkinStructure=-1`r`nNRAutoMask=0`r`nNRUICorrection=0`r`nNRPasses=1`r`nNRPaperWhiteScale=1`r`nNRDiffuseWhiteNits=203`r`nNRLookMode=0`r`nNRLookStrength=1`r`nNRLookBrighten=1`r`nNRLookDarken=1`r`nNRLookColour=1`r`nNRLookDetail=1`r`n"
Set-Content "$t\renodx-dlss5.addon64" "Platzhalter"
if ($Bits -eq 32) { Set-Content "$t\ReShade.ini" $rx } else { Add-Content "$d\ReShade.ini" $rx; Rename-Item "$t\renodx-dlss5.addon64" 'renodx-dlss5x.addon64' }
if ($Bits -eq 32) { Copy-Item mfg-host64.exe "$t\dlss5-feed-host64.exe" }   # der echte 64-Bit-Helfer
# Alte Einzeldateien im Ordner dürfen nicht doppelt laden
Set-Content "$d\mfg-probe.addon$Bits" "Platzhalter"; Set-Content "$d\dlss5-feed.addon$Bits" "Platzhalter"
$env:MFG_TWICE = '1'
$env:MFG_STEPS = "w9000 k119 w900 s$d\menue.bmp c1240,110 w900 s$d\aus.bmp c1330,653 w900 s$d\alles.bmp c1330,653 c1150,365 w300 c1150,790 w900 s$d\uebernommen.bmp c1118,308 w300 s$d\profil.bmp c1150,790 w900 k119 w600 k122 w9000 s$d\vergleich-meldung.bmp k119 w600 k36 w800 s$d\pos1.bmp k36 k119 w800 s$d\zu.bmp"
$o = & "$d\iw3sp.exe" 1440 960 28 DLSS5_Feed.fx 300 any; $code = $LASTEXITCODE
Write-Host "CMP Ende=$code $o"
$log = Get-Content "$d\ReShade.log" -Raw; $fl = if (Test-Path "$d\dlss5-feed.log") { Get-Content "$d\dlss5-feed.log" -Raw } else { '' }
Soll ($code -eq 0) 'Effekt aus der DLL übersetzt, Programm sauber beendet'
Soll (([regex]::Matches($log, 'Registered add-on "DLSS 5 Feed" \(built-in\)')).Count -ge 2) 'Feeder eingebaut und nach Gerätewechsel wieder angemeldet'
Soll ($log -match 'Registered add-on "MFG Probe" \(built-in\)') 'Probe eingebaut'
Soll ($log -match "Skipped '.*dlss5-feed\.addon$Bits'") 'Einzeldatei des Feeders wird nicht doppelt geladen'
Soll (($log -replace '.*renodx-dlss5x\.addon64.*', '') -notmatch '\| ERROR \|') 'Keine Fehler in ReShade.log'
Soll ($fl -match 'technique found') 'Feeder findet seinen Effekt'
if ($Bits -eq 32) {
  Soll ($fl -match 'host spawned') '64-Bit-Helfer wird gestartet'
  $hl = if (Test-Path "$t\dlss5-feed-host.log") { Get-Content "$t\dlss5-feed-host.log" -Raw } else { '' }
  # Ohne NVIDIA-Karte kommt er nur bis hier; auf dem Server ist das der erwartete Ausgang
  Soll ($hl -match 'commit mfg-r|dlss5-feed-host64' -and $hl -match 'not an NVIDIA GPU') '64-Bit-Helfer läuft an (und lehnt ohne NVIDIA-Karte ab)'
  Start-Sleep 3; Soll (-not (Get-Process dlss5-feed-host64 -ErrorAction SilentlyContinue)) 'Helfer beendet sich mit dem Spiel'
  if (Test-Path "$t\dlss5-feed-host.log") { Get-Content "$t\dlss5-feed-host.log" | Select-Object -Last 25 | ForEach-Object { Write-Host "HOST $_" } }
}
Soll ($fl -match '\[panel\] shown') 'Menü öffnet mit F8'
Soll ($fl -match 'DLSS 5 switched off') 'Schalter im Menü schaltet DLSS 5'
$js = Get-ChildItem "$env:TEMP\MFGUnlockManager\probe" -Filter *.json -ErrorAction SilentlyContinue
$ini = Get-Content "$t\ReShade.ini" -Raw
Soll ($ini -match 'NRIntensity=0\.[123]' -and $fl -match 'applied to RenoDX') 'Änderung der Stärke kommt bei RenoDX an'
Soll ($js.Count -gt 0) 'Probe schreibt ihren Status'
Soll ($ini -match 'NRLookMode=1' -and $ini -match 'NRLookDarken=0\.6' -and $fl -match 'picture profile: soft') 'Bildprofil „Sanft“ kommt bei RenoDX an'
function Bilder($was) {
  $b = @(Get-ChildItem "$PWD\vergleich" -Filter *.png -ErrorAction SilentlyContinue); $g = $b | Where-Object Name -match 'Vergleich'
  Write-Host "CMP Bilder: $(($b | ForEach-Object { "$($_.Name) $($_.Length)" }) -join ' | ')"
  Add-Type -AssemblyName System.Drawing; $m = ''; if ($g) { $i = [Drawing.Image]::FromFile($g[0].FullName); $m = "$($i.Width)x$($i.Height)"; $i.Dispose() }
  Soll ($b.Count -eq 3 -and $m -eq '2880x1000') "$was ($m)"
  if ($g) { Write-Host "PNG$Bits vergleich-$($was.Substring(0,3)).png $([Convert]::ToBase64String([IO.File]::ReadAllBytes($g[0].FullName)))" }
  Remove-Item "$PWD\vergleich" -Recurse -Force -ErrorAction SilentlyContinue
}
Bilder 'Feeder: Vergleichsbilder ohne und mit DLSS 5 gespeichert'
Soll ($fl -match '\[compare\] asked for \(feeder, DLSS 5 is off\)' -and $fl -match '\[compare\] saved' -and (Get-Content "$d\ReShadePreset.ini" -Raw) -notmatch '(?m)^Techniques=.*DLSS5_Feed@') 'DLSS 5 steht danach wieder wie vorher'

# 1b. Spiel mit eigenem DLSS (RDR): Der Schalter steuert RenoDX, der Feeder-Effekt bleibt aus
if ($Bits -eq 64) {
  Remove-Item env:MFG_TWICE; $dn = Neu 'eigenes' "[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`nNativeDlss=1`r`n"
  Set-Content "$dn\renodx-dlss5x.addon64" 'Platzhalter'; Add-Content "$dn\ReShade.ini" $rx
  $env:MFG_STEPS = "w9000 k119 w1500 s$d\eigenes.bmp c1240,110 w900 s$d\eigenes-aus.bmp k119 w800"
  $o = & "$dn\iw3sp.exe" 1440 960 28 DLSS5_Feed.fx 300 any; $en = $LASTEXITCODE
  $fn = Get-Content "$dn\dlss5-feed.log" -Raw; $pn = Get-Content "$dn\ReShadePreset.ini" -Raw; $in = Get-Content "$dn\ReShade.ini" -Raw
  Write-Host "CMP Eigenes DLSS: Ende=$en"
  Soll ($en -eq 0 -and $fn -match 'is not needed here and was switched off' -and $pn -notmatch '(?m)^Techniques=.*DLSS5_Feed@') 'Eigenes DLSS: Feeder-Effekt wird abgeschaltet'
  Soll ($fn -match 'DLSS 5 switched off' -and $in -match 'NeuralUplift=0') 'Eigenes DLSS: Schalter im Menü steuert RenoDX'
}

# 1c. DirectX 12: Der Feeder-Effekt ist beim Start an, und das Spiel lädt sein DLSS erst später (Absturz in RDR mit r4).
#     Der Feeder darf NVIDIAs Schnittstelle dann nicht anfassen. Gegenprobe: ohne die Dateien versucht er es.
if ($Bits -eq 64) {
  Remove-Item env:MFG_STEPS -ErrorAction SilentlyContinue
  foreach ($fall in 'daneben', 'interposer', 'gefunden', 'gegenprobe') {
    $dx = Neu "zwoelf-$fall" ("[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`n" + $(if ($fall -eq 'gefunden') { "NativeDlss=2`r`n" } else { '' }))
    Remove-Item "$dx\iw3sp.exe"; Copy-Item mfg-d3d12test.exe "$dx\Spiel.exe"
    $arg = @('240')
    if ($fall -eq 'daneben') { Set-Content "$dx\sl.dlss.dll" 'Attrappe' }
    if ($fall -eq 'interposer') { $sl = "$dx\Engine\Streamline"; New-Item -ItemType Directory -Force $sl | Out-Null; Copy-Item "$env:WINDIR\System32\version.dll" "$sl\sl.interposer.dll"; Set-Content "$sl\sl.dlss.dll" 'Attrappe'; $arg += "$sl\sl.interposer.dll" }
    Push-Location $dx; $o = & "$dx\Spiel.exe" @arg; $e12 = $LASTEXITCODE; Pop-Location
    $f12 = if (Test-Path "$dx\dlss5-feed.log") { Get-Content "$dx\dlss5-feed.log" -Raw } else { '' }
    $p12 = Get-Content "$dx\ReShadePreset.ini" -Raw
    Write-Host "CMP DX12 ${fall}: Ende=$e12 $o"
    $ngx = $f12 -match 'NGX init|session open'
    if ($fall -eq 'gegenprobe') { Soll ((Get-Content "$dx\ReShade.log" -Raw) -match "Successfully compiled '.*MFG_Bild\.fx'") 'DX12: Bildverbesserung übersetzt' }
    if ($fall -eq 'gegenprobe') { Soll ($e12 -eq 0 -and $ngx) "DX12 ${fall}: ohne eigenes DLSS arbeitet der Feeder wie bisher" }
    else { Soll ($e12 -eq 0 -and -not $ngx -and $f12 -match 'not opening a second DLSS contract') "DX12 ${fall}: Feeder fasst NVIDIAs Schnittstelle nicht an"
           Soll ($p12 -notmatch '(?m)^Techniques=.*DLSS5_Feed@') "DX12 ${fall}: Effekt wird abgeschaltet" }
    if ($e12 -ne 0 -or $ngx) { $f12 -split "`n" | Select-Object -Last 25 | ForEach-Object { Write-Host "CMP   $_" } }
  }
}

# 1d. RenoDX im laufenden Spiel umschalten: Der Schalter im Menü löst seine Taste aus und folgt seinem wahren Zustand
if ($Bits -eq 64) {
  $ds = Neu 'schalter' "[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`nNativeDlss=1`r`n$vgl"
  Copy-Item mfg-renotest.dll "$ds\renodx-dlss5x.addon64"; Add-Content "$ds\ReShade.ini" $rx
  $env:MFG_STEPS = "w9000 k122 w5000 k119 w1500 s$d\umschalten-an.bmp c1240,110 w900 s$d\umschalten-aus.bmp c1240,110 w900 c1240,110 w900 k119 w800"
  $o = & "$ds\iw3sp.exe" 1440 960 28 DLSS5_Feed.fx 300 any; $es = $LASTEXITCODE
  $ls = Get-Content "$ds\ReShade.log" -Raw; $fs = Get-Content "$ds\dlss5-feed.log" -Raw; $is = Get-Content "$ds\ReShade.ini" -Raw
  $um = @([regex]::Matches($ls, 'NR toggled (ON|OFF)') | ForEach-Object { $_.Groups[1].Value }) -join ','
  Write-Host "CMP Umschalten: Ende=$es RenoDX=$um"
  Soll ($es -eq 0 -and $um -eq 'OFF,ON,OFF,ON,OFF') 'Schalter im Menü schaltet RenoDX im laufenden Spiel'
  Soll ($fs -match 'RenoDX DLSS5 reports: off' -and $fs -match 'RenoDX DLSS5 reports: on' -and $is -match 'NeuralUplift=1') 'Menü zeigt den wahren Zustand von RenoDX'
  Bilder 'Eigenes DLSS: Vergleichsbilder über RenoDX'
  if ($um -ne 'OFF,ON,OFF,ON,OFF') { $fs -split "`n" | Select-Object -Last 20 | ForEach-Object { Write-Host "CMP   $_" } }
  # Dasselbe, wenn OptiScaler zwischen RenoDX und der Tastenabfrage sitzt (RDR mit ANR)
  $dz = Neu 'schalter-opti' "[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`nNativeDlss=1`r`n"
  Copy-Item mfg-renotest.dll "$dz\renodx-dlss5x.addon64"; Add-Content "$dz\ReShade.ini" $rx; Copy-Item mfg-zwischen.dll "$dz\zwischen.dll"
  $env:RENOTEST_VIA = "$dz\zwischen.dll"; $env:MFG_STEPS = "w9000 k119 w1500 c1240,110 w1800 c1240,110 w1800 c1240,110 w1800 k119 w800"
  Push-Location $dz; $o = & "$dz\iw3sp.exe" 1440 960 28 DLSS5_Feed.fx 300 any; $ez = $LASTEXITCODE; Pop-Location
  Remove-Item env:RENOTEST_VIA
  $uz = @([regex]::Matches((Get-Content "$dz\ReShade.log" -Raw), 'NR toggled (ON|OFF)') | ForEach-Object { $_.Groups[1].Value }) -join ','
  $zz = Get-Content "$dz\zwischen.txt" -ErrorAction SilentlyContinue
  Write-Host "CMP Umschalten hinter OptiScaler: Ende=$ez RenoDX=$uz eigene Abfrage=$zz"
  Soll ($ez -eq 0 -and $uz -eq 'OFF,ON,OFF') 'Schalter im Menü schaltet RenoDX auch hinter OptiScaler'
  Soll ("$zz" -eq '0') 'Die gespielte Taste sieht nur RenoDX, nicht OptiScaler'
}

# 1e. Spielstart wie in RDR: mehrere Geräte werden verworfen, und der Absturzmelder des Spiels hört bei jedem Speicherfehler mit
if ($Bits -eq 64) {
  Remove-Item env:MFG_STEPS -ErrorAction SilentlyContinue; $env:MFG_RDR = '1'
  $mu = "$PWD\mfgu"; New-Item -ItemType Directory -Force $mu | Out-Null
  gh release download -R mavismmg/MFGAdaUnlock-RenoDx -p '*' -D $mu 2>&1 | Out-Host
  Get-ChildItem $mu -Filter *.zip | ForEach-Object { Expand-Archive $_.FullName "$mu\zip" -Force }
  $mfgu = Get-ChildItem $mu -Recurse -Filter '*mfgunlock*.addon64' | Select-Object -First 1
  Write-Host "CMP MFG Unlock: $($mfgu.FullName) $($mfgu.Length)"
  # NVIDIAs Streamline, wie RDR es mitbringt (nur für den Test, wird nicht weitergegeben)
  gh release download v2.4.0 -R NVIDIAGameWorks/Streamline -p '*.zip' -D "$mu\sl" 2>&1 | Out-Host
  Get-ChildItem "$mu\sl" -Filter *.zip -ErrorAction SilentlyContinue | ForEach-Object { Expand-Archive $_.FullName "$mu\sl\aus" -Force }
  $slb = Get-ChildItem "$mu\sl" -Recurse -Filter sl.interposer.dll -ErrorAction SilentlyContinue | Where-Object { $_.FullName -match 'x64' } | Select-Object -First 1
  Write-Host "CMP Streamline: $($slb.FullName)"
  foreach ($fall in 'bisher', 'ruhig', 'schreiber', 'fenster', 'bisher-sl', 'ruhig-sl') {
    $dr = Neu "start-$fall" ("[MFG_UNLOCK]`r`nFeeder=1`r`nNativeDlss=1`r`n" + $(if ($fall -like 'bisher*') { "KeepAddons=0`r`n" } elseif ($fall -eq 'fenster') { "QuietFaults=0`r`n" } else { '' }))
    Remove-Item "$dr\iw3sp.exe"; Copy-Item mfg-d3d12test.exe "$dr\Spiel.exe"
    if ($mfgu) { Copy-Item $mfgu.FullName "$dr\renodx-mfgunlock.addon64" }
    Copy-Item mfg-renotest.dll "$dr\renodx-dlss5x.addon64"
    $av = $fall -in 'schreiber', 'fenster'
    $env:RENOTEST_AV = $(if ($av) { '1' } else { $null }); $env:MFG_EIGEN = $env:RENOTEST_AV; $env:MFG_PSO = $env:RENOTEST_AV; $env:RENOTEST_PSO = $env:RENOTEST_AV
    $ar = @('15'); if ($fall -like '*-sl' -and $slb) { Copy-Item "$($slb.DirectoryName)\*.dll" $dr; $ar += "$dr\sl.interposer.dll" }
    Push-Location $dr; $o = & "$dr\Spiel.exe" @ar; $er = $LASTEXITCODE; Pop-Location
    $lr = Get-Content "$dr\ReShade.log" -Raw
    $laden = ([regex]::Matches($lr, 'Loading add-on from .*renodx-dlss5x')).Count
    Write-Host "CMP Start ${fall}: Ende=$er geladen=$laden $o"
    $lr -split "`n" | Select-String 'MFG: ' | ForEach-Object { Write-Host "CMP   $_" }
    if ($fall -eq 'bisher') { Soll ($er -eq 0 -and $laden -ge 3) 'Gegenprobe: ohne die Neuerung wird bei jedem Gerät neu geladen' }
    if ($fall -like 'ruhig*') { Soll ($er -eq 0 -and $laden -eq 1 -and $lr -match 'the add-ons stay loaded') 'Add-ons werden beim Spielstart nur einmal geladen'; Soll ("$o" -match 'MELDER 0') 'Kein Speicherfehler beim Start, der Melder des Spiels bleibt still' }
    $fa = Test-Path "$dr\fenster-addon.txt"; $fs2 = Test-Path "$dr\fenster-spiel.txt"
    if ($av) { Write-Host "CMP   Fenster: Add-on=$fa Spiel=$fs2" }
    if ($fall -eq 'fenster') { Soll ($fa -and $fs2) 'Gegenprobe: ohne die Neuerung öffnet das Spiel sein Absturzfenster' }
    if ($fall -eq 'schreiber') {
      Soll (!$fa -and $lr -match 'held back the game') 'Fehler im Add-on, den es selbst abfängt: kein Absturzfenster'
      Soll $fs2 'Fehler im Spiel selbst: das Absturzfenster kommt weiterhin'
      Soll ("$o" -match 'SHADER ok' -and $lr -match 'saved shaders of the game so far: 2 reused, 2 refused') 'Gespeicherte Shader des Spiels werden genutzt, unbrauchbare neu gebaut'
    }
    if ($fall -eq 'schreiber') { Soll ($lr -match 'MFG: caught access violation at .*renotest') 'Abgefangener Fehler wird mit Verursacher aufgeschrieben' }
  }
  Remove-Item env:MFG_RDR, env:RENOTEST_AV, env:MFG_EIGEN, env:MFG_PSO, env:RENOTEST_PSO -ErrorAction SilentlyContinue
}

# 1f. Eigene Bildverbesserung: läuft ohne NVIDIA und ohne RenoDX, wird im Menü bedient und merkt sich ihren Stand
Remove-Item env:MFG_TWICE -ErrorAction SilentlyContinue; $env:MFG_TESTBILD = '1'
$db = Neu 'bild' "[MFG_UNLOCK]`r`nFeeder=1`r`nLanguage=de`r`n"
Set-Content "$db\ReShadePreset.ini" "PreprocessorDefinitions=DLSS5_MV_PROVIDER=5,RESHADE_DEPTH_INPUT_IS_REVERSED=0`r`nTechniques=`r`n"
$env:MFG_STEPS = "w9000 s$d\bild-roh.bmp k119 w1200 s$d\bild-menue.bmp c1065,$(if ($env:BILD_Y) { $env:BILD_Y } else { 353 }) w700 s$d\bild-an.bmp k119 w900 s$d\bild-klar.bmp"
$o = & "$db\iw3sp.exe" 1440 960 28 MFG_Bild.fx 300 any; $eb = $LASTEXITCODE
$pb = Get-Content "$db\ReShadePreset.ini" -Raw; $fb = Get-Content "$db\dlss5-feed.log" -Raw
Write-Host "CMP Ende Bildverbesserung: $eb"
Soll ($eb -eq 0 -and $fb -match '\[picture\] switched on' -and $pb -match '(?m)^Techniques=.*MFG_Bild@MFG_Bild\.fx') 'Bildverbesserung lässt sich im Menü einschalten und wird gemerkt'
# Ohne Feeder: derselbe Effekt allein, Stufe „Kräftig“ aus dem Preset
$dk = Neu 'bild-stark' ''
Set-Content "$dk\ReShadePreset.ini" "Techniques=MFG_Bild@MFG_Bild.fx`r`n`r`n[MFG_Bild.fx]`r`nSharp=0.75`r`nSmooth=0.9`r`nClarity=0.55`r`nContrast=0.35`r`nVivid=0.4`r`n"
$env:MFG_STEPS = "w5000 s$d\bild-kraeftig.bmp"
$o = & "$dk\iw3sp.exe" 1440 960 28 MFG_Bild.fx 300 any; $ek = $LASTEXITCODE; $lk = Get-Content "$dk\ReShade.log" -Raw
Remove-Item env:MFG_TESTBILD
Soll ($ek -eq 0 -and $lk -match "Successfully compiled '.*MFG_Bild\.fx'" -and $lk -notmatch 'DLSS5_Feed\.fx') 'Bildverbesserung läuft auch ohne Feeder'
Add-Type -AssemblyName System.Drawing
function Stufen($datei) {   # Kanten: Anteil der Zwischentöne an den Streifen; Muster: Streuung der Helligkeit
  $b = New-Object Drawing.Bitmap $datei; $zw = 0; $n = 0; $s = 0.0; $q = 0.0; $m = 0
  for ($y = 200; $y -lt 800; $y += 7) { for ($x = 30; $x -lt 440; $x += 1) { $r = $b.GetPixel($x, $y).R; $n++; if ($r -gt 118 -and $r -lt 195) { $zw++ } } }
  for ($y = 120; $y -lt 460; $y += 11) { for ($x = 540; $x -lt 840; $x += 3) { $h = $b.GetPixel($x, $y).G; $s += $h; $q += $h * $h; $m++ } }
  $b.Dispose(); return @(($zw / $n), [Math]::Sqrt([Math]::Max(0, $q / $m - ($s / $m) * ($s / $m))))
}
$r0 = Stufen "$d\bild-roh.bmp"; $r1 = Stufen "$d\bild-klar.bmp"; $r2 = Stufen "$d\bild-kraeftig.bmp"
Write-Host ('CMP Bilder: Zwischentöne an Kanten {0:P2} / {1:P2} / {2:P2}, feines Muster {3:N2} / {4:N2} / {5:N2}' -f $r0[0], $r1[0], $r2[0], $r0[1], $r1[1], $r2[1])
Soll ($r1[0] -gt $r0[0] + 0.001 -and $r2[1] -gt $r0[1] * 1.15) 'Bildverbesserung wirkt: Kanten geglättet, feines Muster deutlicher'

# 2. Ohne Schalter bleibt der Feeder aus (ReShade allein, z. B. für MFG)
Remove-Item env:MFG_TWICE -ErrorAction SilentlyContinue; $env:MFG_STEPS = "k119 w300 s$PWD\ohne\bild.bmp"
$d2 = Neu 'ohne' ''
New-Item -ItemType Directory -Force "$d2\reshade-shaders\Shaders" | Out-Null
Set-Content "$d2\reshade-shaders\Shaders\Mini.fx" 'float4 P(float4 p:SV_Position):SV_Target{return p.x;} void V(uint i:SV_VertexID,out float4 p:SV_Position){p=float4(i==2?3:-1,i==1?-3:1,0,1);} technique T{pass{VertexShader=V;PixelShader=P;}}'
$o = & "$d2\iw3sp.exe" 1280 720 28 Mini.fx 60 any
Write-Host "CMP Ohne: Ende=$LASTEXITCODE $o"
$ende2 = $LASTEXITCODE
$log2 = Get-Content "$d2\ReShade.log" -Raw
Soll ($ende2 -eq 0 -and $log2 -notmatch 'Registered add-on "DLSS 5 Feed' -and $log2 -match 'Registered add-on "MFG Probe' -and !(Test-Path "$d2\dlss5-feed.log")) 'Ohne Schalter bleibt der Feeder aus'

Add-Type -AssemblyName System.Drawing
Get-ChildItem "$d\*.bmp" | ForEach-Object {
  $b = [Drawing.Image]::FromFile($_.FullName); $p = $_.FullName -replace 'bmp$', 'png'; $b.Save($p, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
  Write-Host "PNG$Bits $($_.BaseName).png $([Convert]::ToBase64String([IO.File]::ReadAllBytes($p)))"
}
Write-Host '--- ReShade.log'; $log -split "`n" | Select-Object -Last 60 | ForEach-Object { Write-Host "LOG $_" }
Write-Host '--- dlss5-feed.log'; $fl -split "`n" | Select-Object -Last 60 | ForEach-Object { Write-Host "FEED $_" }
if ($fehler.Count) { Write-Error "$($fehler.Count) Prüfung(en) fehlgeschlagen"; exit 1 }
