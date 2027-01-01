// MFG Unlock Manager – Oberfläche: Live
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
        // ================================================================ Live-Überwachung
        void MonitorLoop()
        {
            while (!closing)
            {
                try
                {
                    List<GameEntry> snap = games;
                    Dictionary<string, DateTime> procs = Native.RunningProcesses();
                    bool changed = false;
                    foreach (GameEntry g in snap)
                    {
                        DateTime start = DateTime.MinValue;
                        bool run = g.Exe != null && procs.TryGetValue(g.Exe.ToLowerInvariant(), out start);
                        string runExe = run ? g.Exe : null;
                        if (!run && g.Exe != null)
                        {
                            if (g.SiblingExes == null) g.SiblingExes = GameExes(g).Where(x => !LogParse.Companion(x, g.Exe)).ToList();
                            foreach (string alt in g.SiblingExes)
                                if (!alt.Equals(g.Exe, StringComparison.OrdinalIgnoreCase) && procs.TryGetValue(alt.ToLowerInvariant(), out start)) { run = true; runExe = alt; break; }
                        }
                        if (run && runExe != g.RunExe && runExe != null && !runExe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase))
                            Log("ℹ " + g.Name + " läuft als " + Path.GetFileName(runExe) + " (eingestellt ist " + Path.GetFileName(g.Exe) + " – im Startmenü-Rechtsklick unter „Spiel-EXE“ umstellbar).");
                        g.RunExe = run ? runExe : null;
                        int load = run && g.AddonInstalled ? AddonLoadState(g.ExeDir, start) : 0;
                        if (run && g.Running && g.NrState == 1) g.SawNr = true;   // bei jedem Durchlauf, nicht nur bei Zustandswechseln
                        if (run != g.Running || load != g.LoadState)
                        {
                            changed = true;
                            if (run && !g.Running) Log("▶ " + g.Name + " gestartet");
                            if (!run && g.Running) Log("■ " + g.Name + " beendet");
                            if (run && load != g.LoadState)
                            {
                                if (load == 1) Log("✓ MFG AKTIV in " + g.Name + " (" + g.MultText + ")");
                                else if (load == -1) Log("✗ " + g.Name + ": Addon konnte nicht geladen werden – ReShade.log prüfen");
                                else if (load == -2) Log("✗ " + g.Name + ": ReShade wurde nicht geladen");
                            }
                            if (run && !g.Running)
                            {
                                g.RunStart = start;
                                g.SawMfg = false;
                                g.SawNr = false;
                                g.GoodDev = 0;
                                g.HostLen0 = HostLogLength(g);
                                ClearStatusCache(g);
                                ResetLive(g);
                                GameEntry gc = g;
                                ThreadPool.QueueUserWorkItem(delegate { CheckGoodOnStart(gc); });
                                if (g.SessionArmed != DateTime.MinValue && (DateTime.Now - g.SessionArmed).TotalMinutes < 5)
                                {
                                    g.SessionActive = true;
                                    g.SessionArmed = DateTime.MinValue;
                                    Log("● Sitzung läuft: " + g.Name + " – Bericht wird nach dem Beenden erstellt.");
                                    GameEntry gf = g;
                                    if (settings.Get("fps") == "1") Ui(delegate { StartFps(gf); });
                                }
                            }
                            if (!run && g.Running && g.SessionActive)
                            {
                                g.SessionActive = false;
                                GameEntry gs = g;
                                DateTime st0 = g.RunStart;
                                Ui(delegate { FinishSession(gs, st0); });
                            }
                            if (run && load == 1) g.SawMfg = true;
                            if (!run && g.Running)
                            {
                                GameEntry ge = g;
                                ThreadPool.QueueUserWorkItem(delegate
                                {
                                    Thread.Sleep(3000); AutoDepth(ge); AutoGood(ge);
                                    AfterAlt(ge);
                                });
                            }
                            if (run && load == -1 && g.LoadState != -1 && g.AddonInstalled)
                                Log("⚠ " + g.Name + ": Das MFG-Addon wurde nicht geladen. Hilft auch ein Update nicht, gibt es Ersatz: Spiel beenden, Rechtsklick auf „Diagnose“ › „Frame Generation ohne MFG-Addon“.");
                            g.Running = run;
                            g.LoadState = load;
                        }
                    }
                    if (changed) Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); });
                }
                catch { }
                for (int i = 0; i < 20 && !closing; i++)
                {
                    if (i % 5 == 0) TailLogs();
                    if (i == 10) PushAllStatus();
                    Thread.Sleep(100);
                }
            }
        }

        // Wertet die ReShade.log neben der EXE aus (ReShade schreibt sie bei jedem Spielstart neu)
        static int AddonLoadState(string exeDir, DateTime procStart)
        {
            try
            {
                string log = Path.Combine(exeDir, "ReShade.log");
                string log64 = Path.Combine(exeDir, "ReShade64.log");
                if (File.Exists(log64) && (!File.Exists(log) || File.GetLastWriteTime(log64) > File.GetLastWriteTime(log))) log = log64;
                if (!File.Exists(log)) return (DateTime.Now - procStart).TotalSeconds > 25 ? -2 : 0;
                if (File.GetLastWriteTime(log) < procStart.AddSeconds(-5)) return (DateTime.Now - procStart).TotalSeconds > 25 ? -2 : 0;
                string text;
                using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs)) text = sr.ReadToEnd();
                int state = 0;
                foreach (string line in text.Split('\n'))
                {
                    if (!LogParse.IsMfgLine(line)) continue;
                    if (LogParse.MfgFailed(line)) return -1;
                    state = 1;
                }
                return state;
            }
            catch { return 0; }
        }

        // ================================================================ Live-Einblendung
        static void ResetLive(GameEntry g)
        {
            g.NrState = -1; g.NrMode = ""; g.NrEvalOk = false; g.NrUpscaleBlocked = false; g.MfgLive = 0;
        }

        // Liest neue Zeilen der ReShade.log laufender Spiele (alle 0,5 s) und erkennt DLSS-5-/MFG-Ereignisse
        void TailLogs()
        {
            try
            {
                foreach (GameEntry g in games.ToList())
                {
                    if (!g.Running || g.ExeDir == null) continue;
                    try { TailOpti(g); } catch { }
                    try { TailFeed(g); } catch { }
                    string log = Path.Combine(g.ExeDir, "ReShade.log"), log64 = Path.Combine(g.ExeDir, "ReShade64.log");
                    if (File.Exists(log64) && (!File.Exists(log) || File.GetLastWriteTime(log64) > File.GetLastWriteTime(log))) log = log64;
                    if (!File.Exists(log)) continue;
                    LogTail t;
                    if (!tails.TryGetValue(g.Root, out t) || t.Path != log) { t = new LogTail(); t.Path = log; tails[g.Root] = t; }
                    long len = new FileInfo(log).Length;
                    if (len < t.Pos) { t.Pos = 0; t.Rest = ""; t.Catchup = true; ResetLive(g); }
                    if (len == t.Pos) continue;
                    string chunk;
                    using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.Seek(t.Pos, SeekOrigin.Begin);
                        byte[] buf = new byte[Math.Min(len - t.Pos, 8 * 1024 * 1024)];
                        int read = 0;
                        while (read < buf.Length) { int r = fs.Read(buf, read, buf.Length - read); if (r <= 0) break; read += r; }
                        t.Pos += read;
                        chunk = Encoding.UTF8.GetString(buf, 0, read);
                    }
                    string all = t.Rest + chunk;
                    int nl = all.LastIndexOf('\n');
                    if (nl < 0) { t.Rest = all; continue; }
                    t.Rest = all.Substring(nl + 1);
                    string lastNr = null, lastMfg = null;
                    foreach (string raw in all.Substring(0, nl).Split('\n'))
                    {
                        string ev = ParseLiveLine(g, raw.TrimEnd('\r'));
                        if (ev == null) continue;
                        if (ev == "mfg") lastMfg = ev; else lastNr = ev;
                    }
                    // Beim ersten Einlesen eines schon länger laufenden Spiels nichts einblenden
                    bool quiet = t.Catchup && (DateTime.Now - g.RunStart).TotalSeconds > 40;
                    t.Catchup = false;
                    string show = lastNr ?? lastMfg;
                    if (show == null) continue;
                    GameEntry gg = g;
                    Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); if (!quiet) LiveToast(gg, show); });
                    if (show == "nr_on" || show == "nr_ok") Log("✓ DLSS 5 AN in " + g.Name + (g.NrMode.Length > 0 ? " (" + g.NrMode + ")" : ""));
                    else if (show == "nr_off") Log("■ DLSS 5 AUS in " + g.Name);
                    else if (show == "nr_err") Log("⚠ " + g.Name + ": DLSS-5-Upscaling abgelehnt – läuft im nativen Modus weiter");
                }
            }
            catch { }
        }

        // Der OptiScaler-DLSS-NR-Fork protokolliert sein Umschalten nicht. Deshalb erkennt das Tool den Hotkey selbst –
        // nur wenn das Spiel im Vordergrund ist; die Taste wird dabei nicht abgefangen, das Spiel bekommt sie normal.
        void KeyWatchLoop()
        {
            bool wasDown = false;
            while (!closing)
            {
                try
                {
                    GameEntry g = games.FirstOrDefault(x => x.Running && x.NrToggleVk > 0 && x.Consumer == "OptiScaler DLSS-NR");
                    HotKey fk = null;
                    if (g == null)
                    {
                        g = games.FirstOrDefault(x => x.Running && x.FeedToggle != null);
                        if (g != null) fk = g.FeedToggle;
                    }
                    if (g == null) { wasDown = false; Thread.Sleep(500); continue; }
                    int vk = fk != null ? fk.Vk : g.NrToggleVk;
                    bool down = (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
                    if (down && fk != null)
                    {
                        Func<int, bool> held = k => (Native.GetAsyncKeyState(k) & 0x8000) != 0;
                        down = held(0x11) == fk.Ctrl && held(0x10) == fk.Shift && held(0x12) == fk.Alt;
                    }
                    if (down && !wasDown)
                    {
                        string fg = Native.ForegroundProcessPath();
                        if (fg != null && g.Exe != null && string.Equals(fg, g.Exe, StringComparison.OrdinalIgnoreCase))
                        {
                            if (fk != null && !g.NrEvalOk)
                            {
                                // Noch kein einziges DLSS-5-Bild in diesem Lauf: nicht „AN“ behaupten
                                string head = "DLSS 5 noch nicht bereit", why = "Effekt wird noch übersetzt – beim ersten Mal dauert das mehrere Minuten";
                                if (!FeedCompiling(g))
                                {
                                    Thread.Sleep(1300);   // Probe meldet jede Sekunde den echten Zustand
                                    ProbeInfo p0 = Probe.ForGame(g);
                                    ProbeTech t0 = Probe.Alive(p0) ? p0.Find("DLSS5_Feed") : null;
                                    if (t0 != null && t0.Enabled) { head = "DLSS 5 startet …"; why = "Der Helfer braucht einige Sekunden"; }
                                    else if (t0 != null) { head = "DLSS 5 AUS"; why = fk + " schaltet wieder ein"; }
                                    else why = "DLSS 5 hat in diesem Lauf noch kein Bild berechnet";
                                }
                                Log("… " + g.Name + ": " + fk + " gedrückt – " + head + " (" + why + ").");
                                Ui(delegate { Pop(head, why, StYellow); });
                                wasDown = down;
                                continue;
                            }
                            bool on = g.NrState == 0; // unbekannt/an → aus, aus → an
                            if (fk != null && g.NrState == -1) { bool cur = true; try { cur = FeedPanel.FeedOn(g); } catch { } on = !cur; }
                            if (fk != null)
                            {
                                ProbeInfo pi = Probe.ForGame(g);
                                if (Probe.Alive(pi))
                                {
                                    Thread.Sleep(1300);   // ReShade schaltet im nächsten Bild, die Probe meldet jede Sekunde
                                    pi = Probe.ForGame(g);
                                    string tech = null;
                                    try { tech = FeedPanel.FeedTechnique(g); } catch { }
                                    ProbeTech pt = pi != null ? pi.Find(string.IsNullOrEmpty(tech) ? "DLSS5_Feed" : tech) : null;
                                    if (pt != null) on = pt.Enabled;
                                }
                                g.NrHotkey = fk.ToString(); g.NrMode = "Feeder";
                            }
                            g.NrState = on ? (g.NrEvalOk || fk != null ? 1 : 2) : 0;
                            GameEntry gg = g;
                            string ev = on ? "nr_on" : "nr_off";
                            Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); LiveToast(gg, ev); });
                            Log((on ? "✓ DLSS 5 AN in " : "■ DLSS 5 AUS in ") + g.Name + " (" + g.NrHotkey + (fk != null ? ", Feeder" : ", OptiScaler DLSS-NR") + ")");
                        }
                    }
                    wasDown = down;
                }
                catch { }
                Thread.Sleep(40);
            }
        }

        // Feeder: Start von DLSS 5 steht in dlss5-feed.log (Spiel) bzw. im host64-Ordner (Helfer mit dem Neural-Consumer)
        void TailFeed(GameEntry g)
        {
            if (!g.FeedPresent) return;
            string ad = g.AddonDir ?? g.ExeDir;
            List<string> logs = new List<string>();
            string fl = Path.Combine(ad, "dlss5-feed.log");
            if (!File.Exists(fl)) fl = Path.Combine(g.ExeDir, "dlss5-feed.log");
            logs.Add(fl);
            foreach (string d in new[] { ad, g.ExeDir }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string h = Path.Combine(d, "host64");
                if (!Directory.Exists(h)) continue;
                logs.Add(Path.Combine(h, "dlss5-feed-host.log"));
                logs.Add(Path.Combine(h, "ReShade.log"));
                break;
            }
            string ev = null;
            foreach (string log in logs)
            {
                if (!File.Exists(log)) continue;
                string key = g.Root + "|feed|" + log;
                LogTail t;
                if (!tails.TryGetValue(key, out t)) { t = new LogTail(); t.Path = log; tails[key] = t; }
                long len = new FileInfo(log).Length;
                if (len < t.Pos) { t.Pos = 0; t.Rest = ""; }
                if (File.GetLastWriteTime(log) < g.RunStart.AddSeconds(-10)) { t.Pos = len; continue; }   // Log vom letzten Start
                if (len == t.Pos) continue;
                string chunk;
                using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(t.Pos, SeekOrigin.Begin);
                    byte[] buf = new byte[Math.Min(len - t.Pos, 8 * 1024 * 1024)];
                    int read = 0;
                    while (read < buf.Length) { int r = fs.Read(buf, read, buf.Length - read); if (r <= 0) break; read += r; }
                    t.Pos += read;
                    chunk = Encoding.UTF8.GetString(buf, 0, read);
                }
                string all = t.Rest + chunk;
                int nl = all.LastIndexOf('\n');
                if (nl < 0) { t.Rest = all; continue; }
                t.Rest = all.Substring(nl + 1);
                bool hostRs = log.EndsWith("ReShade.log", StringComparison.OrdinalIgnoreCase);
                foreach (string raw in all.Substring(0, nl).Split('\n'))
                {
                    string l = raw.TrimEnd('\r');
                    if (hostRs)
                    {
                        string e2 = ParseLiveLine(g, l);
                        if (e2 != null && e2 != "mfg") ev = e2;
                        continue;
                    }
                    bool ready = l.IndexOf("delivered", StringComparison.OrdinalIgnoreCase) >= 0
                        || l.IndexOf("feature ready", StringComparison.OrdinalIgnoreCase) >= 0
                        || l.IndexOf("evaluation succeeded", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (ready && !g.NrEvalOk)
                    {
                        g.NrEvalOk = true;
                        g.NrState = 1;
                        g.NrMode = "Feeder";
                        if (g.FeedToggle != null) g.NrHotkey = g.FeedToggle.ToString();
                        ev = "nr_ok";
                    }
                    else if (l.IndexOf("nvLoadSignedLibraryW() failed", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("NGXLoadFromPath failed", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // NGX-Snippet-Scan: harmlos, RenoDX lädt die angepasste nvngx_dlssnr.dll selbst
                    }
                    else if (!LogParse.HostGuess(l) && Regex.IsMatch(l, @"\b(failed|fault|raised 0x)", RegexOptions.IgnoreCase) && l.IndexOf("evaluate", StringComparison.OrdinalIgnoreCase) >= 0 && !g.NrUpscaleBlocked)
                    {
                        g.NrUpscaleBlocked = true;
                        if (ev == null) ev = "nr_err_feed";
                    }
                }
            }
            if (ev == null) return;
            if (ev == "nr_ok" || ev == "nr_on") { g.NrMode = "Feeder"; if (g.FeedToggle != null) g.NrHotkey = g.FeedToggle.ToString(); }
            GameEntry gg = g;
            string show = ev;
            Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); LiveToast(gg, show); });
            if (show == "nr_err_sig") { Log("✗ " + g.Name + ": Der NVIDIA-Treiber lehnt die angepasste nvngx_dlssnr.dll ab (Signatur) – Rechtsklick auf „Diagnose“ › „NVIDIA-Signaturprüfung für DLSS-DLLs lockern“."); return; }
            Log(show == "nr_err_feed" ? "⚠ " + g.Name + ": Feeder meldet einen Fehler bei der DLSS-5-Berechnung – siehe dlss5-feed.log / host64\\dlss5-feed-host.log"
                : show == "nr_off" ? "■ DLSS 5 AUS in " + g.Name : "✓ DLSS 5 AN in " + g.Name + " (Feeder)");
        }

        // OptiScaler-DLSS-NR schreibt nicht in die ReShade.log, sondern in die OptiScaler.log
        void TailOpti(GameEntry g)
        {
            bool anr = g.AltFg == "anr";
            if (g.Consumer != "OptiScaler DLSS-NR" && !anr) return;
            string log = Path.Combine(g.ExeDir, "OptiScaler.log");
            if (!File.Exists(log)) return;
            string key = g.Root + "|opti";
            LogTail t;
            if (!tails.TryGetValue(key, out t) || t.Path != log) { t = new LogTail(); t.Path = log; tails[key] = t; }
            long len = new FileInfo(log).Length;
            if (len < t.Pos) { t.Pos = 0; t.Rest = ""; t.Catchup = true; }
            if (File.GetLastWriteTime(log) < g.RunStart.AddSeconds(-10)) { t.Pos = len; return; } // Log vom letzten Start
            if (len == t.Pos) return;
            string chunk;
            using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Seek(t.Pos, SeekOrigin.Begin);
                byte[] buf = new byte[Math.Min(len - t.Pos, 8 * 1024 * 1024)];
                int read = 0;
                while (read < buf.Length) { int r = fs.Read(buf, read, buf.Length - read); if (r <= 0) break; read += r; }
                t.Pos += read;
                chunk = Encoding.UTF8.GetString(buf, 0, read);
            }
            string all = t.Rest + chunk;
            int nl = all.LastIndexOf('\n');
            if (nl < 0) { t.Rest = all; return; }
            t.Rest = all.Substring(nl + 1);
            string ev = null;
            foreach (string raw in all.Substring(0, nl).Split('\n'))
            {
                string l = raw.TrimEnd('\r');
                if (anr)
                {
                    Match k = Regex.Match(l, @"MFG: frame generation (ON|OFF) via key, the game has it (on|off)");
                    if (k.Success) ev = k.Groups[2].Value == "off" ? "anr_none" : k.Groups[1].Value == "ON" ? "anr_on" : "anr_off";
                    continue;
                }
                if (l.IndexOf("DLSS-NR running at", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bool first = !g.NrEvalOk;
                    bool wasOff = g.NrState == 0;
                    g.NrEvalOk = true;
                    g.NrMode = "OptiScaler";
                    if (g.NrToggleVk == 0) g.NrHotkey = "Einfg";
                    g.NrState = 1;
                    if (first) ev = "nr_ok";
                    else if (wasOff) ev = "nr_on";
                }
                else if (l.IndexOf("DLSS-NR", StringComparison.OrdinalIgnoreCase) >= 0 && !g.NrUpscaleBlocked
                    && Regex.IsMatch(l, @"\b(failed|error)\b", RegexOptions.IgnoreCase))
                {
                    g.NrUpscaleBlocked = true;
                    if (ev == null) ev = "nr_err_opti";
                }
            }
            bool quiet = t.Catchup && (DateTime.Now - g.RunStart).TotalSeconds > 40;
            t.Catchup = false;
            if (ev == null) return;
            GameEntry gg = g;
            string show = ev;
            Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); if (!quiet) LiveToast(gg, show); });
            if (anr) { Log(ev == "anr_on" ? "✓ ANR AN in " + g.Name : ev == "anr_off" ? "■ ANR AUS in " + g.Name : "⚠ " + g.Name + ": F11 gedrückt, aber DLSS Frame Generation ist im Spiel aus."); return; }
            Log(ev == "nr_ok" ? "✓ DLSS 5 AN in " + g.Name + " (OptiScaler DLSS-NR)" : "⚠ " + g.Name + ": OptiScaler DLSS-NR meldet einen Fehler – siehe OptiScaler.log");
        }

        static string ParseLiveLine(GameEntry g, string l)
        {
            if (l.Length == 0) return null;
            Match m;
            if (l.IndexOf("hotkeys: NR toggle", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                m = Regex.Match(l, @"hotkeys: NR toggle (\w+)", RegexOptions.IgnoreCase);
                if (m.Success) g.NrHotkey = m.Groups[1].Value;
                return null;
            }
            if (l.IndexOf("DLSS5 active settings", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                m = Regex.Match(l, @"enabled=(ON|OFF)", RegexOptions.IgnoreCase);
                if (m.Success) g.NrState = m.Groups[1].Value.ToUpperInvariant() == "ON" ? (g.NrEvalOk ? 1 : 2) : 0;
                return null;
            }
            if (Regex.IsMatch(l, @"NR toggled ON via", RegexOptions.IgnoreCase)) { g.NrState = g.NrEvalOk ? 1 : 2; return "nr_on"; }
            if (Regex.IsMatch(l, @"NR toggled OFF via", RegexOptions.IgnoreCase)) { g.NrState = 0; return "nr_off"; }
            if (l.IndexOf("feature 18 evaluation succeeded", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool first = !g.NrEvalOk;
                g.NrEvalOk = true;
                if (l.IndexOf("[native]", StringComparison.OrdinalIgnoreCase) >= 0) g.NrMode = "nativ";
                else if (l.IndexOf("upscal", StringComparison.OrdinalIgnoreCase) >= 0) g.NrMode = "Upscaling";
                if (g.NrState != 0) g.NrState = 1;
                return first ? "nr_ok" : null;
            }
            if (l.IndexOf("feature 18 evaluate failed", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (g.NrUpscaleBlocked) return null;
                g.NrUpscaleBlocked = true;
                return "nr_err";
            }
            m = Regex.Match(l, @"overriding DLSS-G numFramesToGenerate from \d+ \(\d+x\) to \d+ \((\d+)x\)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int to = int.Parse(m.Groups[1].Value);
                if (to == g.MfgLive) return null;
                g.MfgLive = to;
                return "mfg";
            }
            m = Regex.Match(l, @"reports (\d+) frame\(s\) actually presented", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value);
                if (n > 1 && g.MfgLive == 0) { g.MfgLive = n; return "mfg"; }
            }
            return null;
        }

        int OverlayHold()
        {
            int s;
            return int.TryParse(settings.Get("ovlHold"), out s) && s > 0 ? s * 1000 : 3000;
        }

        void Pop(string title, string sub, Color c)
        {
            // Läuft im Spiel die MFG Probe, zeichnet sie die Einblendung selbst (auch im exklusiven Vollbild)
            if (settings.Get("ovl.probe") != "0")
            {
                try
                {
                    GameEntry run = games.FirstOrDefault(x => x.Running);
                    if (run != null && Probe.Toast(Probe.ForGame(run), I18n.T(title), I18n.T(sub ?? ""), c, OverlayHold() / 1000.0)) return;
                }
                catch { }
            }
            if (toast == null || toast.IsDisposed) toast = new Toast();
            toast.HoldMs = OverlayHold();
            toast.Corner = settings.Get("ovlCorner").Length > 0 ? settings.Get("ovlCorner") : "tl";
            toast.Pop(title, sub, c);
        }

        static string Join2(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a + "  ·  " + b;
        }

        void LiveToast(GameEntry g, string ev)
        {
            if (settings.Get("ovl") == "0") return;
            string mfg = g.MfgLive > 1 ? "MFG " + g.MfgLive + "x" : "";
            if (ev == "nr_off") Pop("DLSS 5 OFF", Join2(mfg, g.NrHotkey + " = wieder an"), Theme.Gray);
            else if (ev == "nr_ok" && g.NrMode == "OptiScaler") Pop("DLSS 5 ON", Join2("OptiScaler DLSS-NR · Menü: Einfg", mfg), Theme.Accent);
            else if (ev == "nr_on" || ev == "nr_ok") Pop("DLSS 5 ON", Join2(g.NrMode.Length > 0 ? "Neural Rendering · " + g.NrMode : "Neural Rendering", mfg), Theme.Accent);
            else if (ev == "nr_err") Pop("DLSS 5 · nativ", "Upscaling abgelehnt – läuft nativ weiter", Theme.Amber);
            else if (ev == "anr_on") Pop("ANR AN", "Zwischenbilder laufen  ·  F11 schaltet", Theme.Teal);
            else if (ev == "anr_off") Pop("ANR AUS", "F11 = wieder an", Theme.Gray);
            else if (ev == "anr_none") Pop("ANR", "Erst DLSS Frame Generation im Spiel einschalten", Theme.Amber);
            else if (ev == "mfg") Pop("MFG " + g.MfgLive + "x AKTIV", g.Name, Theme.Accent);
            else if (ev == "nr_err_opti") Pop("DLSS 5 FEHLER", "OptiScaler DLSS-NR – siehe OptiScaler.log", Theme.Red);
            else if (ev == "nr_err_sig") Pop("DLSS 5 FEHLER", "Treiber lehnt nvngx_dlssnr.dll ab (Signatur)", Theme.Red);
            else if (ev == "nr_err_feed") Pop("DLSS 5 FEHLER", "Feeder – siehe dlss5-feed.log", Theme.Red);
        }

        void ShowStatusToast(bool manual)
        {
            GameEntry g = games.FirstOrDefault(x => x.Running);
            if (g == null) { if (manual) Pop("Kein Spiel läuft", "MFG Unlock Manager", Theme.Gray); return; }
            string mfg = g.MfgLive > 1 ? "MFG " + g.MfgLive + "x" : g.AddonInstalled && g.LoadState == 1 ? "MFG " + g.MultText : "";
            if (g.NrState == 1) Pop("DLSS 5 ON", Join2(g.NrMode.Length > 0 ? "nativ".Equals(g.NrMode) ? "Neural Rendering · nativ" : "Neural Rendering · " + g.NrMode : "Neural Rendering", mfg), Theme.Accent);
            else if (g.NrState == 0) Pop("DLSS 5 OFF", Join2(mfg, g.NrHotkey + " = an"), Theme.Gray);
            else if (g.NrState == 2) Pop("DLSS 5 bereit", Join2(mfg, "wartet auf erstes Bild"), Theme.Amber);
            else Pop(mfg.Length > 0 ? mfg + " AKTIV" : g.Name, mfg.Length > 0 ? g.Name : "kein DLSS 5 erkannt", mfg.Length > 0 ? Theme.Accent : Theme.Gray);
        }

        void OnOverlayMenu(object sender, EventArgs e)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripMenuItem on = new ToolStripMenuItem("Einblendung im Spiel (DLSS 5 / MFG)");
            on.Checked = settings.Get("ovl") != "0";
            on.Click += delegate { settings.Set("ovl", settings.Get("ovl") == "0" ? "1" : "0"); settings.Save(); Log("Einblendung im Spiel: " + (settings.Get("ovl") == "0" ? "aus" : "an")); };
            m.Items.Add(on);
            ToolStripMenuItem pos = new ToolStripMenuItem("Position");
            string cur = settings.Get("ovlCorner").Length > 0 ? settings.Get("ovlCorner") : "tl";
            foreach (string[] c in new[] { new[] { "tl", "oben links" }, new[] { "tr", "oben rechts" }, new[] { "bl", "unten links" }, new[] { "br", "unten rechts" } })
            {
                string code = c[0];
                ToolStripMenuItem it = new ToolStripMenuItem(c[1]);
                it.Checked = cur == code;
                it.Click += delegate { settings.Set("ovlCorner", code); settings.Save(); TestToast(); };
                pos.DropDownItems.Add(it);
            }
            m.Items.Add(pos);
            ToolStripMenuItem dur = new ToolStripMenuItem("Anzeigedauer");
            foreach (int sec in new[] { 2, 3, 5 })
            {
                int s2 = sec;
                ToolStripMenuItem it = new ToolStripMenuItem(s2 + " Sekunden");
                it.Checked = OverlayHold() == s2 * 1000;
                it.Click += delegate { settings.Set("ovlHold", s2.ToString()); settings.Save(); TestToast(); };
                dur.DropDownItems.Add(it);
            }
            m.Items.Add(dur);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Test-Einblendung anzeigen").Click += delegate { TestToast(); };
            m.Items.Add("Hotkeys festlegen … (ReShade, OptiScaler, DLSS 5, Status)").Click += delegate { ShowHotkeys(); };
            string shots = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "MFG Vergleich");
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Vergleichsbilder öffnen (im Spiel: Strg+F8)").Click += delegate
            {
                Guard(delegate
                {
                    if (!System.IO.Directory.Exists(shots)) throw new Exception("Es gibt noch keine Vergleichsbilder. Im Spiel Strg+F8 drücken (braucht „ReShade mit MFG“ ab r7) – aufgenommen wird dieselbe Stelle einmal ohne und einmal mit DLSS 5.");
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + shots + "\"");
                });
            };
            m.Items.Add(new ToolStripSeparator());
            ToolStripItem i1 = m.Items.Add("F6 im Spiel = DLSS 5 an/aus (Hotkey von RenoDX DLSS5)");
            i1.Enabled = false;
            ToolStripItem i2 = m.Items.Add(StatusKey() + " = aktuellen Status einblenden");
            i2.Enabled = false;
            ToolStripItem i3 = m.Items.Add("Hinweis: In exklusivem Vollbild ggf. unsichtbar – randloses Fenster nutzen");
            i3.Enabled = false;
            ShowMenu(m, btnOverlay);
        }

        void TestToast()
        {
            Pop("DLSS 5 ON", "Neural Rendering · nativ  ·  MFG 6x", Theme.Accent);
        }
    }
}
