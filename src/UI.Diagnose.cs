// MFG Unlock Manager – Oberfläche: Diagnose
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        // DLSS5-Autopilot für eine andere EXE installiert (z. B. den Starter statt der *-Shipping.exe)?
        // Effekte, die ReShade nicht kompilieren konnte – mit Ursache, soweit erkennbar
        static List<string> CompileFindings(GameEntry g, string rsText)
        {
            List<string> r = new List<string>();
            Dictionary<string, List<string>> errs = LogParse.CompileErrors(rsText);
            foreach (KeyValuePair<string, List<string>> kv in errs)
            {
                r.Add("  ✗ Effekt nicht kompiliert: " + kv.Key);
                foreach (string x in kv.Value) r.Add("      " + x);
                string all = string.Join(" ", kv.Value.ToArray());
                if (all.Contains("out of memory") && g.Is32 && g.Exe != null && Laa.Applicable(g.Exe) && !Laa.IsOn(g.Exe))
                    r.Add("    → Das 32-Bit-Spiel hat nur 2 GB Adressraum, das reicht nicht zum Übersetzen des großen Effekts. Abhilfe für Einzelspieler-EXEs: Rechtsklick auf „Diagnose“ › „4-GB-Modus … einschalten“ (Original wird gesichert, jederzeit umkehrbar).");
                else if (all.Contains("out of memory"))
                    r.Add(g.Is32 ? "    → Das 32-Bit-Spiel hat beim Übersetzen des großen Effekts keinen Adressraum mehr (max. 2–4 GB, das Spiel belegt selbst schon viel). Abhilfe: andere ReShade-Effekte abschalten, die Einzelspieler-EXE statt Mehrspieler nutzen oder das Spiel neu starten (ReShade speichert den fertig übersetzten Effekt dann im Cache). Die EXE nicht „4GB-patchen“, wenn das Spiel online gespielt wird."
                        : "    → Speicher voll beim Übersetzen des Effekts – andere Programme schließen und das Spiel neu starten.");
                else if (Regex.IsMatch(all, @"ReShade(UI)?\.fxh|include file|X1507|cannot open", RegexOptions.IgnoreCase))
                    r.Add("    → Shader-Header fehlen (ReShade.fxh / ReShadeUI.fxh). „DLSS 5 einrichten“ erneut ausführen – das Tool legt sie jetzt an.");
                else if (Regex.IsMatch(all, @"compute|storage|X3663|X3507|shader model|not supported", RegexOptions.IgnoreCase) || rsText.IndexOf("IDirect3DDevice9", StringComparison.OrdinalIgnoreCase) >= 0)
                    r.Add("    → ReShade läuft auf Direct3D 9 – der Feeder braucht Direct3D 11. dgVoodoo2 greift nicht: unter „dgVoodoo ▾“ das Wasserzeichen einschalten und prüfen, ob es im Spiel erscheint.");
                else if (kv.Key.IndexOf("DLSS5", StringComparison.OrdinalIgnoreCase) >= 0 && g.MvProvider == null && Regex.IsMatch(all, @"undeclared|X3004|X3000|unknown", RegexOptions.IgnoreCase))
                    r.Add("    → Kein Bewegungsvektor-Effekt installiert – DLSS5_Feed.fx erwartet einen (empfohlen LumeniteFX, DLSS5_MV_PROVIDER=3).");
            }
            if (rsText.IndexOf("IDirect3DDevice9", StringComparison.OrdinalIgnoreCase) >= 0 && Legacy.HasDgVoodoo(g.ExeDir))
                r.Add("  ⚠ ReShade hängt an Direct3D 9, obwohl dgVoodoo2 eingerichtet ist – dgVoodoo2 wird offenbar nicht geladen (Wasserzeichen prüfen, ggf. EXE liegt in einem Unterordner).");
            return r;
        }

        static string AutopilotCheck(GameEntry g)
        {
            if (g.Exe == null) return null;
            foreach (string d in new[] { g.Root, g.ExeDir }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string j = Path.Combine(d, "dlss5-autopilot.json");
                if (!File.Exists(j)) continue;
                try
                {
                    Match m = Regex.Match(File.ReadAllText(j), "\"exe\"\\s*:\\s*\"([^\"]+)\"");
                    if (!m.Success) continue;
                    string exe = Path.GetFileName(m.Groups[1].Value);
                    if (!string.Equals(d, g.ExeDir, StringComparison.OrdinalIgnoreCase) || !string.Equals(exe, Path.GetFileName(g.Exe), StringComparison.OrdinalIgnoreCase))
                        return "DLSS5-Autopilot hat für „" + exe + "“ in „" + d + "“ installiert – das Spiel läuft aber als „" + Path.GetFileName(g.Exe) + "“ aus „" + g.ExeDir
                            + "“. Die dort abgelegten Dateien (z. B. dxgi.dll, nvngx_dlssnr.dll) werden vom Spiel nie geladen.";
                }
                catch { }
            }
            return null;
        }

        // Log älter als der letzte Spielstart (ReShade.log)? → stammt von einem früheren Versuch
        // Start des letzten Spiellaufs laut dlss5-feed.log (erste Zeile „HH:mm:ss.fff …“, Datum aus der Dateizeit)
        static DateTime FeedSessionStart(GameEntry g)
        {
            try
            {
                string fl = Path.Combine(g.AddonDir ?? g.ExeDir, "dlss5-feed.log");
                return File.Exists(fl) ? LogParse.FeedStart(ReadShared(fl), File.GetLastWriteTime(fl)) : DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        static string StaleNote(string log, DateTime session)
        {
            if (session == DateTime.MinValue) return "";
            return File.GetLastWriteTime(log) < session.AddHours(-1) ? " (ALT – nicht vom letzten Spielstart)" : "";
        }

        void OnDiagnose(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                RefreshGameState(g);
                ShowText("Diagnose – " + g.Name, Diagnose(g));
            });
        }

        // Eigenes Add-on „MFG Probe“: echter Zustand aus dem laufenden Spiel statt Log-Auswertung
        void AppendProbe(StringBuilder sb, GameEntry g)
        {
            ProbeInfo p = null;
            try { p = Probe.ForGame(g); } catch { }
            bool inst = Probe.Installed(g);
            if (p == null && !inst) return;
            sb.AppendLine("Live-Messfühler (MFG Probe" + (p != null ? " " + p.Version : "") + "):");
            if (p == null) { sb.AppendLine("  installiert, aber noch keine Meldung – Spiel einmal starten (ReShade muss geladen werden)."); sb.AppendLine(); return; }
            sb.AppendLine("  " + (p.Alive ? "● läuft jetzt" : "Stand " + p.Time.ToString("dd.MM. HH:mm:ss") + (p.Final ? " (Spiel beendet)" : "")) + "  ·  " + p.ApiText + "  ·  " + p.Width + "×" + p.Height
                + (p.Fps > 0 ? "  ·  " + p.Fps.ToString("0") + " FPS (schlechtestes Bild " + p.WorstMs.ToString("0.0") + " ms)" : ""));
            string short_ = p.Api == "d3d9" ? "DX9" : p.Api == "d3d10" ? "DX10" : p.Api == "d3d11" ? "DX11" : p.Api == "d3d12" ? "DX12" : p.Api == "vulkan" ? "Vulkan" : p.Api == "opengl" ? "OpenGL" : "";
            if (short_.Length > 0 && g.Api.Length > 0 && g.Api.IndexOf(short_, StringComparison.OrdinalIgnoreCase) < 0)
                sb.AppendLine("  Hinweis: Scan vermutete " + g.Api + ", ReShade läuft tatsächlich auf " + p.ApiText + (Dxvk.Active(g) ? " (über DXVK – so gewollt)." : Legacy.HasDgVoodoo(g.ExeDir) ? " (über dgVoodoo – so gewollt)." : "."));
            if (p.DepthMaxSamples == 0) sb.AppendLine("  ⚠ Kein Tiefenpuffer gesehen – Effekte mit Tiefe (DLSS 5 Feed, Lumenite) bekommen keine Tiefe.");
            else if (p.DepthMsaa > 0) sb.AppendLine("  ✗ Tiefenpuffer mit MSAA (" + p.DepthMaxSamples + "x) – im Spiel Kantenglättung/MSAA ausschalten, sonst sieht ReShade keine Tiefe.");
            else sb.AppendLine("  ✓ Tiefenpuffer vorhanden (ohne MSAA).");
            if (p.Techniques.Count == 0) sb.AppendLine("  Keine Effekte geladen.");
            else
            {
                sb.AppendLine("  Effekte (" + p.Techniques.Count(x => x.Enabled) + " von " + p.Techniques.Count + " aktiv):");
                foreach (ProbeTech t in p.Techniques.OrderByDescending(x => x.Enabled).ThenByDescending(x => x.Name.StartsWith("MFG_Bild")))
                    sb.AppendLine("    " + (t.Enabled ? "● " : "○ ") + t.Name + "  (" + t.Effect + ")");
                if (g.FeedPresent && p.Find("DLSS5_Feed") == null && p.Find("DLSS5") == null)
                    sb.AppendLine("  ✗ Die Feeder-Technik ist nicht unter den geladenen Effekten – DLSS5_Feed.fx kompiliert nicht oder liegt nicht im Effektpfad.");
            }
            sb.AppendLine();
        }

        string Diagnose(GameEntry g)
        {
            StringBuilder sb = new StringBuilder();
            string dir = g.ExeDir;
            StatusInfo st = FeederMode(g) || (!g.HasFg && (g.FeedPresent || g.FeedTag.Length > 0)) ? FeederStatus.Of(g) : StatusInfo.Of(g);
            sb.AppendLine("Status: " + st.Title);
            sb.AppendLine(st.Detail);
            sb.AppendLine();
            sb.AppendLine("Tool " + Program.AppVersion + "  ·  " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            sb.AppendLine("Spiel-EXE:  " + g.Exe);
            if (driverText.Length > 0) sb.AppendLine("NVIDIA-" + driverText);
            foreach (string w in DriverIssues(g)) sb.AppendLine("⚠ " + w);
            sb.AppendLine("Grafik-API: " + (g.Api.Length > 0 ? g.Api : "?") + (g.Is32 ? " · 32-Bit" : " · 64-Bit"));
            sb.AppendLine("Addon-Ordner: " + (g.AddonDir ?? dir));
            sb.AppendLine("nvngx_dlssg.dll: " + (g.Dlls.Count == 0 ? "keine" : g.Dlls.Count + "x, " + Util.VerText(g.DllVersion)) + (g.SlVersion != null ? "   ·   Streamline " + Util.VerText(g.SlVersion) : ""));
            if (dir != null) foreach (string l in AltFg.Describe(g)) sb.AppendLine(l);
            try { if (Bundle.Active(g) && PresetEdit.Items(PresetLines(g), "Techniques").Any(x => x.StartsWith("MFG_Bild@", StringComparison.OrdinalIgnoreCase))) sb.AppendLine("Bildverbesserung (eigener Effekt, ohne NVIDIA): eingeschaltet"); }
            catch { }
            sb.AppendLine();
            sb.AppendLine("Proxy-DLLs neben der EXE:");
            bool anyProxy = false;
            foreach (string n in new[] { "dxgi.dll", "d3d12.dll", "d3d11.dll", "d3d10.dll", "d3d9.dll", "opengl32.dll", "winmm.dll", "version.dll", "dbghelp.dll", "wininet.dll", "winhttp.dll", "dinput8.dll", "ReShade64.dll", "mfg-reshade32.dll", "mfg-reshade64.dll" })
            {
                string p = Path.Combine(dir, n);
                if (!File.Exists(p)) continue;
                anyProxy = true;
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(p);
                string prod = (v.ProductName ?? "").Trim();
                sb.AppendLine("  " + n.PadRight(14) + (Bundle.IsBundleFile(p) ? Bundle.Name : prod.Length > 0 ? prod : "unbekannt") + " " + v.FileVersion);
            }
            if (!anyProxy) sb.AppendLine("  keine – weder ReShade noch OptiScaler sind installiert.");
            if (g.WrongProxy != null)
                sb.AppendLine("  ✗ ReShade liegt als " + g.WrongProxy + " im Ordner. Das Spiel nutzt DirectX 12/Vulkan und lädt diese Datei nie – deshalb erscheint im Spiel nichts."
                    + " Abhilfe: in der Checkliste „Proxy korrigieren“ (benennt sie in dxgi.dll um). Im Spiel DirectX 12 wählen; für Vulkan das offizielle ReShade-Setup mit „Vulkan“ nutzen.");
            sb.AppendLine();
            Dxvk.Describe(sb, g);
            AppendProbe(sb, g);
            AppendGood(sb, g);
            AppendHeld(sb, g);
            AppendQuality(sb, g);

            DateTime session = DateTime.MinValue;
            string rl = Path.Combine(dir, "ReShade.log"), rl64 = Path.Combine(dir, "ReShade64.log");
            if (File.Exists(rl64) && (!File.Exists(rl) || File.GetLastWriteTime(rl64) > File.GetLastWriteTime(rl))) rl = rl64;
            if (!File.Exists(rl))
                sb.AppendLine("✗ Keine ReShade.log – ReShade wurde hier noch nie geladen (falsche EXE, falsche API, ReShade ohne Add-on-Support oder Anti-Cheat?).");
            else
            {
                session = File.GetLastWriteTime(rl);
                sb.AppendLine(Path.GetFileName(rl) + " vom " + session.ToString("dd.MM.yyyy HH:mm:ss") + ":");
                try
                {
                    if (File.ReadAllText(rl).IndexOf("ReShade was not loaded", StringComparison.OrdinalIgnoreCase) >= 0)
                        sb.AppendLine("  ✗ Das ist nur der Platzhalter des ReShade-Setups – ReShade wurde vom Spiel NICHT geladen (falscher DLL-Name/falsche API, falsche EXE oder Anti-Cheat).");
                }
                catch { }
                bool mfg = false, mfgErr = false;
                List<string> hits = new List<string>();
                string rsText = ReadShared(rl);
                foreach (string raw in rsText.Split('\n'))
                {
                    string l = raw.TrimEnd('\r');
                    if (LogParse.IsMfgLine(l))
                    {
                        if (LogParse.MfgFailed(l)) mfgErr = true; else mfg = true;
                        hits.Add(l);
                    }
                    else if (Regex.IsMatch(l, @"Reference count for|vtable::|DLSS 5 Neural Rendering|DLSS5 Generic", RegexOptions.IgnoreCase)) { }
                    else if (Regex.IsMatch(l, @"\|\s*(ERROR|WARN)\s*\||add-on", RegexOptions.IgnoreCase)) hits.Add(l);
                }
                foreach (string line in CompileFindings(g, rsText)) sb.AppendLine(line);
                if (FeedCompiling(g)) sb.AppendLine("  ⏳ DLSS5_Feed.fx wird noch übersetzt – bis dahin läuft DLSS 5 NICHT, das Bild ist das normale Spielbild. Spiel offen lassen (nur beim ersten Mal nötig).");
                else if (g.FeedPresent && !g.Running && Dxvk.ForeignReShade(g, rsText) == null && LogParse.CompilePending(rsText, "DLSS5_Feed.fx")) sb.AppendLine("  ⚠ Das Spiel wurde beendet, bevor DLSS5_Feed.fx fertig übersetzt war – DLSS 5 lief in diesem Durchgang nicht.");
                if (mfgErr) sb.AppendLine("  ✗ Das MFG-Addon konnte nicht geladen werden (Zeilen unten).");
                else if (mfg) sb.AppendLine("  ✓ Das MFG-Addon wurde von ReShade geladen.");
                else if (!g.AddonInstalled) sb.AppendLine("  – MFG-Addon ist in diesem Spiel nicht eingerichtet (für DLSS 5 nicht nötig).");
                else sb.AppendLine("  ✗ Keine Spur vom MFG-Addon. Liegt es im Addon-Ordner? Ist ReShade die Version „with full add-on support“?");
                if (hits.Count > 0)
                {
                    sb.AppendLine("  Relevante Zeilen (zuletzt):");
                    foreach (string h in hits.Skip(Math.Max(0, hits.Count - 15))) sb.AppendLine("    " + h.Trim());
                }

                string feedNow = Path.Combine(dir, "dlss5-feed.log"), crashIn = g.Running ? "" : LastCrash(g, rl);
                bool took = File.Exists(feedNow) && LogParse.FeederTookNgx(ReadShared(feedNow), rsText);
                if (crashIn.Length > 0) { sb.AppendLine(); sb.AppendLine("✗ LETZTER LAUF: Absturz in " + crashIn + "."); }
                List<string> caught = LogParse.CaughtFaults(rsText);
                if (caught.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("ℹ ABGEFANGENE SPEICHERFEHLER (kein Absturz), ausgelöst von: " + string.Join(", ", caught.Take(6).ToArray()));
                    if (rsText.Contains("MFG: held back the game's crash window")) sb.AppendLine("  Das Absturzfenster des Spiels wurde dafür zurückgehalten, es wäre ein Fehlalarm gewesen.");
                    else sb.AppendLine("  Manche Spiele (z. B. Red Dead Redemption) öffnen dafür ein Fehlerfenster, laufen aber normal weiter. Bitte diese Zeile weitergeben, falls das Fenster stört.");
                }
                int reused, refused;
                if (LogParse.SavedShaders(rsText, out reused, out refused))
                {
                    sb.AppendLine();
                    sb.AppendLine("Gespeicherte Shader des Spiels: " + reused + " wiederverwendet, " + refused + " vom Treiber abgelehnt.");
                    if (refused > reused) sb.AppendLine("  → Der Shader-Speicher des Spiels ist veraltet (z. B. von einem älteren Treiber). Leerst du ihn einmal, baut das Spiel ihn neu auf und startet danach schneller: Rechtsklick auf „Diagnose“ › „Shader-Speicher leeren“.");
                }
                if (took) sb.AppendLine("  → Ursache: Der Feeder hat sich vor dem Spiel bei NVIDIAs DLSS angemeldet, danach startete das DLSS des Spiels nicht mehr. Behoben ab „ReShade mit MFG“ r5 – bitte aktualisieren.");

                // --- Auswertung bekannter Meldungen des MFG-Addons
                List<string> tips = new List<string>();
                if (rsText.IndexOf("NOT forcing the multiplier", StringComparison.OrdinalIgnoreCase) >= 0)
                    tips.Add("Der erzwungene Multiplikator wurde NICHT angewendet, weil „Software-Pacing“ (ForceFlipMeteringOff=1) aktiv ist. "
                        + "Diese Option ist nur für Freezes gedacht – in der Checkliste „Beheben“ klicken, dann greift " + (g.IniForce >= 2 ? g.IniForce + "x" : "das Erzwingen") + " beim nächsten Start.");
                if (rsText.IndexOf("leaving slDLSSGGetState native", StringComparison.OrdinalIgnoreCase) >= 0)
                    tips.Add("Für dieses Spiel lässt das Addon das Frame-Generation-Menü des Spiels unverändert. Das Spielmenü zeigt daher nur die eigenen Stufen (oft bis 4x) – mehr geht über „Erzwingen“.");
                if (rsText.IndexOf("has no multi-frame generation; not forcing more than 2x", StringComparison.OrdinalIgnoreCase) >= 0)
                    tips.Add("Dieses Spiel kann nur 2x: Sein Streamline" + (g.SlVersion != null ? " " + Util.VerText(g.SlVersion) : "") + " kennt noch keine Multi Frame Generation (die gibt es ab 2.7). „Erzwingen“ hat hier keine Wirkung.");
                // Hat das Erzwingen tatsächlich gegriffen?
                int forcedTo = 0, forcedFrom = 0, maxPresented = 0;
                foreach (Match fm in Regex.Matches(rsText, @"overriding DLSS-G numFramesToGenerate from \d+ \((\d+)x\) to \d+ \((\d+)x\)\. slDLSSGSetOptions accepted", RegexOptions.IgnoreCase))
                {
                    forcedFrom = int.Parse(fm.Groups[1].Value);
                    forcedTo = int.Parse(fm.Groups[2].Value);
                }
                foreach (Match pm in Regex.Matches(rsText, @"reports (\d+) frame\(s\) actually presented", RegexOptions.IgnoreCase))
                {
                    int pv = int.Parse(pm.Groups[1].Value);
                    if (pv > maxPresented) maxPresented = pv;
                }
                if (forcedTo > 0)
                    tips.Add("✓ Erzwingen hat gegriffen: " + forcedFrom + "x → " + forcedTo + "x" + (maxPresented > 1 ? ", bis zu " + maxPresented + " ausgegebene Bilder pro Spielbild gemessen." : "."));
                else if (maxPresented > 1)
                    tips.Add("✓ Frame Generation läuft: bis zu " + maxPresented + " ausgegebene Bilder pro Spielbild (" + maxPresented + "x).");
                if (rsText.IndexOf("still loaded! Application may crash on exit", StringComparison.OrdinalIgnoreCase) >= 0 || rsText.IndexOf("Reference count for", StringComparison.OrdinalIgnoreCase) >= 0)
                    tips.Add("Die ReShade-Warnungen „Reference count … inconsistent“ / „Add-ons are still loaded“ beim Beenden sind üblich und harmlos.");
                bool stuck = forcedTo == 0 && maxPresented > 0 && maxPresented <= 4;
                if ((g.IniForce > 4 || g.IniMax > 4) && g.SlVersion != null && (stuck || (forcedTo == 0 && maxPresented == 0 && g.IniForce > 4)))
                    tips.Add("Das Spiel bringt Streamline " + Util.VerText(g.SlVersion) + " mit. Ältere Streamline-Plugins haben teils ein fest eingebautes Limit (z. B. GTA V: maximal 3 Zwischenbilder). "
                        + "Bleibt es nach dem Ausschalten des Software-Pacings bei 4x, „Streamline-Limit auf 6x anheben“ testen – das kann manche Spiele instabil machen.");
                List<string> nr = rsText.Split('\n').Select(x => x.TrimEnd('\r'))
                    .Where(x => x.IndexOf("mfgunlock", StringComparison.OrdinalIgnoreCase) < 0 && x.IndexOf("vtable::", StringComparison.OrdinalIgnoreCase) < 0
                        && Regex.IsMatch(x, @"renodx|dlss5|neural|dlssnr|feature 18", RegexOptions.IgnoreCase)
                        && Regex.IsMatch(x, @"toggled|succeeded|failed|fell back|runtime initialized|hotkeys:|\|\s*ERROR\s*\||Registered add-on", RegexOptions.IgnoreCase))
                    .GroupBy(x => Regex.Replace(x, @"^[\d:]+\s*\[\s*\d+\]\s*", "")).Select(gr => gr.Last()).ToList();
                // --- Auswertung DLSS 5
                List<string> nrTips = new List<string>();
                int nrOk = 0;
                foreach (Match om in Regex.Matches(rsText, @"inline feature 18 evaluation succeeded \(count=(\d+)", RegexOptions.IgnoreCase))
                    nrOk = Math.Max(nrOk, int.Parse(om.Groups[1].Value));
                int nrFail = Regex.Matches(rsText, @"feature 18 evaluate failed", RegexOptions.IgnoreCase).Count;
                Match rv = Regex.Match(rsText, @"RenoDX DLSS5 \w* ?v([\d\.]+)", RegexOptions.IgnoreCase);
                Match hk = Regex.Match(rsText, @"hotkeys: NR toggle (\w+)", RegexOptions.IgnoreCase);
                MatchCollection tg = Regex.Matches(rsText, @"NR toggled (ON|OFF) via", RegexOptions.IgnoreCase);
                if (nrOk > 0) nrTips.Add("✓ DLSS 5 Neural Rendering lief: " + nrOk + "+ erfolgreiche Durchläufe" + (rsText.IndexOf("[native]", StringComparison.OrdinalIgnoreCase) >= 0 ? " im nativen Modus." : "."));
                else if (rv.Success) nrTips.Add("✗ " + "RenoDX DLSS5 wurde geladen, aber Neural Rendering hat noch kein Bild erzeugt (im Spiel mit " + (hk.Success ? hk.Groups[1].Value : "F6") + " einschalten und DLSS im Spiel aktivieren).");
                if (tg.Count > 0) nrTips.Add("Zuletzt per Hotkey " + (tg[tg.Count - 1].Groups[1].Value.ToUpperInvariant() == "ON" ? "EINgeschaltet" : "AUSgeschaltet") + " (" + (hk.Success ? hk.Groups[1].Value : "F6") + ").");
                if (nrFail > 0 && rsText.IndexOf("upscaling is blocked", StringComparison.OrdinalIgnoreCase) >= 0)
                    nrTips.Add("NR-Upscaling wurde " + nrFail + "× abgelehnt (0xbad00005) – die RTX-40-Laufzeit nimmt das niedrig aufgelöste Bild nicht an. RenoDX läuft dann nativ weiter, das Bild bleibt korrekt. "
                        + "Wer die Fehlversuche vermeiden will: NREnableUpscaling=0 unter [RenoDX.DLSS5] in der ReShade.ini.");
                if (rv.Success && Regex.IsMatch(rv.Groups[1].Value, @"^4\.[67]") && nrOk == 0)
                    nrTips.Add("RenoDX DLSS5 v" + rv.Groups[1].Value + ": Laut Feeder-Projekt schlagen v4.6/v4.7 ab Treiber 616.64 beim Evaluate fehl – v6.1 oder neuer verwenden (oder Treiber 616.56).");
                if (nrTips.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("AUSWERTUNG DLSS 5:");
                    foreach (string tp in nrTips) sb.AppendLine("  → " + tp);
                }
                sb.AppendLine();
                if (nr.Count > 0)
                {
                    sb.AppendLine("  Neural-Consumer / DLSS 5 in der ReShade.log (zuletzt):");
                    foreach (string h in nr.Skip(Math.Max(0, nr.Count - 12))) sb.AppendLine("    " + h.Trim());
                }
                else if (g.Consumer != null && g.Consumer != "OptiScaler DLSS-NR")
                    sb.AppendLine("  ✗ " + g.Consumer + " liegt im Addon-Ordner, taucht in der ReShade.log aber nicht auf – ReShade hat es nicht geladen (falscher Ordner, falsche Build oder Absturz beim Laden).");
                if (tips.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("AUSWERTUNG MFG:");
                    foreach (string tp in tips) sb.AppendLine("  → " + tp);
                }
            }

            if (g.OptiInstalled)
            {
                sb.AppendLine();
                string ol = Path.Combine(dir, "OptiScaler.log");
                if (!File.Exists(ol)) sb.AppendLine("OptiScaler.log fehlt – OptiScaler wurde noch nicht geladen. Anderen Dateinamen versuchen (OptiScaler entfernen, z. B. winmm.dll wählen, neu installieren).");
                else
                {
                    List<string> errs = ReadShared(ol).Split('\n').Select(x => x.TrimEnd('\r')).Where(x => Regex.IsMatch(x, @"\berror\b|\bfailed\b", RegexOptions.IgnoreCase)).ToList();
                    sb.AppendLine("OptiScaler.log vom " + File.GetLastWriteTime(ol).ToString("dd.MM.yyyy HH:mm:ss") + StaleNote(ol, session) + ": " + (errs.Count == 0 ? "✓ keine Fehler" : errs.Count + " Zeile(n) mit [error]:"));
                    if (errs.Count > 0 && errs.All(x => x.IndexOf("readServerManifest", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("getResourceSize", StringComparison.OrdinalIgnoreCase) >= 0))
                        sb.AppendLine("    (nur harmlose Streamline-Meldungen: OTA-Manifest / Ressourcengröße – kein Grund zur Sorge)");
                    foreach (string h in errs.Skip(Math.Max(0, errs.Count - 10))) sb.AppendLine("    " + h.Trim());
                    string otext = ReadShared(ol);
                    MatchCollection runs = Regex.Matches(otext, @"DLSS-NR running at (\d+x\d+)", RegexOptions.IgnoreCase);
                    List<string> nrErr = otext.Split('\n').Where(x => x.IndexOf("DLSS-NR", StringComparison.OrdinalIgnoreCase) >= 0
                        && Regex.IsMatch(x, @"\b(failed|error)\b", RegexOptions.IgnoreCase)).Select(x => x.TrimEnd('\r')).ToList();
                    if (otext.IndexOf("DlssNr.Enabled: true", StringComparison.OrdinalIgnoreCase) >= 0 || runs.Count > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine("AUSWERTUNG DLSS 5 (OptiScaler DLSS-NR):");
                        if (runs.Count > 0)
                            sb.AppendLine("  → ✓ DLSS 5 lief über OptiScaler DLSS-NR (" + string.Join(", ", runs.Cast<Match>().Select(x => x.Groups[1].Value).Distinct().ToArray()) + "). Ein/Aus im OptiScaler-Menü (Einfg) unter „DLSS Neural Rendering“.");
                        else
                            sb.AppendLine("  → ✗ DLSS-NR ist aktiviert, hat aber noch kein Bild erzeugt – im Spiel DLSS als Upscaler wählen und im OptiScaler-Menü (Einfg) „Enable Neural Rendering“ prüfen.");
                        foreach (string h in nrErr.Skip(Math.Max(0, nrErr.Count - 6))) sb.AppendLine("    " + h.Trim());
                    }
                }
            }

            foreach (string lgName in new[] { "dlss5-feed.log", "dlss5-bridge.log" })
            {
                string lg = Path.Combine(g.AddonDir ?? dir, lgName);
                if (!File.Exists(lg)) lg = Path.Combine(dir, lgName);
                if (!File.Exists(lg)) continue;
                string lgText = ReadShared(lg);
                List<string> errs = LogParse.FeedErrors(lgText);
                sb.AppendLine();
                string stale = StaleNote(lg, session);
                sb.AppendLine(lgName + " vom " + File.GetLastWriteTime(lg).ToString("dd.MM.yyyy HH:mm:ss") + stale + ": " + (errs.Count == 0 ? "✓ keine Fehler" : errs.Count + " Fehlerzeile(n):"));
                if (LogParse.OwnBuild(lgText).Length > 0) sb.AppendLine("  ReShade mit MFG, zuletzt gelaufene Fassung: " + LogParse.OwnBuild(lgText));
                foreach (string h in errs.Skip(Math.Max(0, errs.Count - 8))) sb.AppendLine("    " + h.Trim());
                if (errs.Any(x => Regex.IsMatch(x, "0xbad00001|0xbad00012", RegexOptions.IgnoreCase)))
                    sb.AppendLine("    → Feature 18 (Neural Rendering) wird von dieser GPU/DLL nicht unterstützt. Das Neural-Modell läuft offiziell nur auf RTX 50 – auf RTX 40 wird eine angepasste nvngx_dlssnr.dll benötigt.");
                if (stale.Length > 0) sb.AppendLine("    → Dieses Log stammt von einem früheren Versuch – beim letzten Spielstart wurde " + (lgName.StartsWith("dlss5-feed") ? "der Feeder" : "die Bridge") + " nicht geladen.");
            }
            if (g.StrayAddons.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("✗ ADDONS IM FALSCHEN ORDNER: ReShade lädt hier nur aus " + g.AddonDir + " (AddonPath in ReShade.ini).");
                sb.AppendLine("  Nicht geladen: " + string.Join(", ", g.StrayAddons.Select(x => Path.GetFileName(x)).ToArray()));
                sb.AppendLine("  → In der Checkliste „In AddonPath holen“ klicken.");
            }
            if (g.AutopilotNote != null) { sb.AppendLine(); sb.AppendLine("⚠ " + g.AutopilotNote); }
            sb.AppendLine();
            sb.AppendLine("DLSS 5 (Neural Rendering):");
            string strayConsumer = g.StrayAddons.Select(x => Path.GetFileName(x)).FirstOrDefault(x => x.StartsWith("renodx-dlss5", StringComparison.OrdinalIgnoreCase));
            string h64 = Path.Combine(dir, "host64");
            string hostConsumer = Directory.Exists(h64) ? Directory.GetFiles(h64, "*.addon64").Select(x => Path.GetFileName(x)).FirstOrDefault() : null;
            bool hostNr = File.Exists(Path.Combine(h64, "nvngx_dlssnr.dll"));
            if (g.Is32 || hostConsumer != null)
            {
                sb.AppendLine("  32-Bit: Neural-Consumer läuft im Helfer (host64)");
                sb.AppendLine("  host64\\" + Legacy.HostExe + ": " + (File.Exists(Path.Combine(h64, Legacy.HostExe)) ? "vorhanden" : "FEHLT"));
                sb.AppendLine("  host64-Consumer: " + (hostConsumer ?? "FEHLT"));
                sb.AppendLine("  host64\\nvngx_dlssnr.dll: " + (hostNr ? "vorhanden" : "FEHLT") + " · nvngx_dlss.dll: " + (File.Exists(Path.Combine(h64, "nvngx_dlss.dll")) ? "vorhanden" : "FEHLT"));
                string hl = Path.Combine(h64, "dlss5-feed-host.log");
                if (File.Exists(hl))
                {
                    string htext = ReadShared(hl);
                    List<string> hErr = LogParse.HostErrors(htext);
                    string hStale = StaleNote(hl, session);
                    if (hStale.Length == 0 && LogParse.HostStale(File.GetLastWriteTime(hl), FeedSessionStart(g), DateTime.MinValue)) hStale = " (ALT – nicht vom letzten Spielstart)";
                    sb.AppendLine("  host64\\dlss5-feed-host.log vom " + File.GetLastWriteTime(hl).ToString("dd.MM.yyyy HH:mm:ss") + hStale + ": " + (hErr.Count == 0 ? "✓ keine Fehler" : hErr.Count + " Fehlerzeile(n)"));
                    if (hStale.Length > 0)
                        sb.AppendLine("    → Der 64-Bit-Helfer lief beim letzten Spielstart NICHT – ohne ihn kein DLSS 5. Im Spiel: Pos1 › Add-ons › „DLSS 5 Feed“ – dort den Helfer starten und prüfen, dass die Technik „DLSS 5 Feed“ aktiv ist; dann in einer Spielszene (nicht im Menü) 1–2 Minuten spielen.");
                    if (LogParse.SignatureNoise(htext))
                        sb.AppendLine("    ℹ NGX meldet „Signatur nicht bestätigt“ für die angepasste nvngx_dlssnr.dll – harmlos, wenn RenoDX sie selbst lädt (host64\\ReShade.log: „custom runtime accepted“).");
                    NrVerdict verdict = hStale.Length > 0 || !File.Exists(Path.Combine(h64, "ReShade.log")) ? null : LogParse.Verdict(ReadShared(Path.Combine(h64, "ReShade.log")));
                    if (verdict != null)
                    {
                        sb.AppendLine("    " + (verdict.Engaged ? "✓ " : "") + "RenoDX im Helfer: " + verdict.State
                            + (verdict.Engaged ? " – DLSS 5 Neural Rendering lief (" + verdict.Evals + " Berechnungen)." : " (Stufe " + verdict.Stage + ", " + verdict.Evals + " Berechnungen) – hat noch keine Bilder vom Spiel bekommen."));
                        if (verdict.Engaged && verdict.FpsWith > 0)
                            sb.AppendLine("    Kosten: ca. " + verdict.FpsWith + " FPS mit DLSS 5, " + verdict.FpsWithout + " FPS ohne (Schätzung von RenoDX).");
                    }
                    foreach (string x in hErr.Skip(Math.Max(0, hErr.Count - 6))) sb.AppendLine("    " + x.Trim());
                }
                if (SignatureRejected(g))
                    sb.AppendLine(SigOverrideOn()
                        ? "  ⚠ Ältere Log-Zeilen zeigen eine abgelehnte Signatur – der Schalter EnableSignatureOverride ist inzwischen gesetzt; Spiel erneut starten."
                        : "  ✗ Der NVIDIA-Treiber lehnt die angepasste nvngx_dlssnr.dll ab („digitale Signatur … nicht bestätigt“). Abhilfe: Rechtsklick auf „Diagnose“ › „NVIDIA-Signaturprüfung für DLSS-DLLs lockern“ (EnableSignatureOverride, wie bei DLSSTweaks) – oder beim nächsten Start über die Prüfung.");
                if (g.FeedPresent)
                {
                    int fm = FeedPanel.Mode(g);
                    if (fm == 0) sb.AppendLine("  ✗ Feeder-Modus „Inert“ (dlss5-feed.cfg: mode=0) – der Feeder tut nichts und startet den Helfer nie, auch nicht über den Knopf im Overlay. Abhilfe: Rechtsklick auf „Diagnose“ › „Feeder auf vollen DLSS-Pfad stellen“ (oder im Overlay bei „Mode“ „Full DLSS path“ wählen).");
                    else if (fm == 1) sb.AppendLine("  ⚠ Feeder-Modus „Transport test“ (mode=1) – nur ein Test ohne DLSS. Für DLSS 5: Rechtsklick auf „Diagnose“ › „Feeder auf vollen DLSS-Pfad stellen“.");
                }
                string fl = Path.Combine(g.AddonDir ?? dir, "dlss5-feed.log");
                if (File.Exists(fl) && Regex.IsMatch(ReadShared(fl), @"host ngx 0x00000001", RegexOptions.IgnoreCase))
                    sb.AppendLine("  ✓ Der Helfer hat NGX erfolgreich gestartet (host ngx 0x00000001 = Erfolg).");
            }
            else
            sb.AppendLine("  Neural-Consumer: " + (g.Consumer ?? (strayConsumer != null ? "FEHLT im AddonPath – " + strayConsumer + " liegt im falschen Ordner (siehe oben)" : "FEHLT (kein renodx-dlss5, Deep Fried Chicken oder OptiScaler-DLSS-NR-Fork gefunden)")));
            if (!(g.Is32 || hostConsumer != null)) sb.AppendLine("  nvngx_dlssnr.dll: " + (g.HasDlssnr ? "vorhanden" : "FEHLT"));
            if (g.Outdated.Contains(RenoDX.HostName)) sb.AppendLine("  ⚠ Im Helfer (host64) steckt ein älteres RenoDX DLSS5. Mit dem neueren wirken die Regler im F8-Menü sofort – „↑ Aktualisieren“ oben rechts tauscht es aus.");
            bool route = g.FeedTag.Length > 0 || g.BridgeTag.Length > 0 || g.FeedPresent || g.BridgePresent;
            sb.AppendLine("  Route: " + (NativeRun(g) ? "direkt über das DLSS des Spiels (RenoDX) – der Feeder wird hier nicht gebraucht" : g.FeedPresent ? "DLSS5-Feeder" : g.BridgePresent ? "DLSS5-Bridge" : "keine"));
            if (g.OptiInstalled && Components.OptiOrderProblem(dir))
                sb.AppendLine("  → OptiScaler-Menü (Einfg) erscheint nicht: ReShade belegt dxgi.dll, OptiScaler läuft nur als " + Components.OptiSideProxy(dir)
                    + ". Abhilfe: in der Checkliste bei OptiScaler „Reparieren ▾“ › „Ladereihenfolge reparieren“ (OptiScaler wird dxgi.dll und lädt ReShade über LoadReshade=true).");
            if (RenoDX.Present(g) && RenoDX.OptiNrEnabled(dir))
                sb.AppendLine("  ✗ RenoDX DLSS5 UND OptiScaler-DLSS-NR sind aktiv – zwei Neural-Consumer stören sich. Abhilfe: in der Checkliste DLSS-5-Weg „RenoDX“ › „Beheben ▾“ (schaltet OptiScaler-DLSS-NR ab) oder RenoDX entfernen.");
            if (g.Consumer == "OptiScaler DLSS-NR")
                sb.AppendLine("  → DLSS 5 läuft in diesem Spiel über OptiScaler DLSS-NR (" + (g.OptiProxy.Length > 0 ? g.OptiProxy : "Proxy-DLL") + "), nicht über ReShade – Ein/Aus im OptiScaler-Menü (Einfg), nicht mit F6.");
            if (g.SrVersion != null && !route)
                sb.AppendLine(g.Consumer != null && g.HasDlssnr
                    ? "  → Das Spiel hat eigenes DLSS – bei DirectX 12 braucht es weder Feeder noch Bridge, " + g.Consumer + " arbeitet direkt mit dem DLSS des Spiels."
                    : "  → Das Spiel hat eigenes DLSS. Bei DirectX 12 sind Feeder und Bridge nicht nötig – der Neural-Consumer (z. B. renodx-dlss5) gehört in den Addon-Ordner, nvngx_dlssnr.dll neben die EXE.");
            bool consumerOk = (g.Is32 || hostConsumer != null) ? hostConsumer != null && hostNr : g.Consumer != null && g.HasDlssnr;
            if (!consumerOk)
                sb.AppendLine("  → Ohne Neural-Consumer und nvngx_dlssnr.dll bleiben die DLSS-5-Funktionen aus. „DLSS 5 einrichten“ (Feeder) bzw. der DLSS-5-Weg „RenoDX“ lädt beides automatisch.");
            // Feeder-Hinweise aus der ReShade.log: Bewegungsvektoren, MSAA
            string rlog = Path.Combine(dir, "ReShade.log");
            string rtext = File.Exists(rlog) ? ReadShared(rlog) : "";
            if (!NativeRun(g) && (rtext.IndexOf("no known texMotionVectors shader is installed", StringComparison.OrdinalIgnoreCase) >= 0 || (g.FeedPresent && g.MvProvider == null)))
                sb.AppendLine("  ✗ Kein Bewegungsvektor-Effekt – DLSS 5 bekommt Bewegungsvektoren = 0 (Schlieren/Ghosting). Abhilfe: Knopf „LumeniteFX“ in der Checkliste (setzt DLSS5_MV_PROVIDER=3 und die Reihenfolge).");
            if (Regex.IsMatch(rtext, @"multisampled depth|depth buffer with \d+ samples", RegexOptions.IgnoreCase))
                sb.AppendLine("  ✗ Das Spiel nutzt MSAA – ReShade kann diese Tiefe nicht lesen. Im Spiel Kantenglättung/MSAA ausschalten (DLSS glättet selbst, das kostet nichts).");
            if (Regex.IsMatch(gpuText, @"RTX\s*40\d\d"))
                sb.AppendLine("  → RTX 40: Das Neural-Modell läuft offiziell nur auf RTX 50 – nötig ist eine angepasste nvngx_dlssnr.dll.");
            if (Components.StockOptiScaler(g) && g.AltFg != "anr" && (g.FeedPresent || g.Consumer != null))
                sb.AppendLine("  → Normales OptiScaler ist installiert. Der Feeder funktioniert damit nicht; bei Problemen mit DLSS 5 OptiScaler testweise entfernen.");

            sb.AppendLine();
            if (g.ConflictWarning != null) sb.AppendLine("⚠ " + g.ConflictWarning);
            if (g.AntiCheat != null) sb.AppendLine("⚠ Anti-Cheat erkannt: " + g.AntiCheat + " – nur offline verwenden.");
            if (g.ForeignAddons.Count > 0) sb.AppendLine("Weitere Addons: " + string.Join(", ", g.ForeignAddons.Select(x => Path.GetFileName(x)).ToArray()) + " – bei Problemen „Andere pausieren“ und MFG allein testen.");
            if (g.Outdated.Count > 0) sb.AppendLine("↑ Updates verfügbar: " + string.Join(", ", g.Outdated.ToArray()));
            return sb.ToString();
        }

        void ShowText(string title, string text)
        {
            Form f = new Form();
            f.Text = I18n.T(title);
            f.Size = new Size(820, 560);
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Theme.Bg; f.ForeColor = Theme.Text; f.Font = Theme.Body;
            f.MinimizeBox = false; f.ShowInTaskbar = false;

            TextBox t = new TextBox();
            t.Multiline = true; t.ReadOnly = true; t.ScrollBars = ScrollBars.Both; t.WordWrap = false;
            t.Font = new Font("Consolas", 9f); t.BackColor = Theme.Card; t.ForeColor = Theme.Text; t.BorderStyle = BorderStyle.None;
            t.Text = I18n.T(text).Replace("\r\n", "\n").Replace("\n", "\r\n");
            t.Dock = DockStyle.Fill;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom; bottom.Height = 46; bottom.BackColor = Theme.Card;
            FlatBtn copy = new FlatBtn(I18n.T("Kopieren"), Theme.Input, Theme.Text);
            copy.Size = new Size(100, 30); copy.Location = new Point(10, 8);
            copy.Click += delegate { try { Clipboard.SetText(t.Text); } catch { } };
            FlatBtn close = new FlatBtn(I18n.T("Schließen"), Theme.Accent, Color.Black);
            close.Size = new Size(100, 30); close.Location = new Point(f.ClientSize.Width - 112, 8);
            close.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            close.Click += delegate { f.Close(); };
            bottom.Controls.Add(copy);
            bottom.Controls.Add(close);

            f.Controls.Add(t);
            f.Controls.Add(bottom);
            f.HandleCreated += delegate { Native.DarkTitle(f.Handle); };
            t.HandleCreated += delegate { Native.DarkScrollbars(t); };
            f.ShowDialog(this);
            f.Dispose();
        }
    }
}
