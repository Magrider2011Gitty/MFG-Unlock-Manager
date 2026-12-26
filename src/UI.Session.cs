// MFG Unlock Manager – Oberfläche: Session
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
        // ================================================================ Spiel starten + Sitzungsbericht
        static string GalaxyPath()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\GalaxyClient\paths"))
                {
                    object o = k != null ? k.GetValue("client") : null;
                    if (o == null) return null;
                    string p = Path.Combine(o.ToString(), "GalaxyClient.exe");
                    return File.Exists(p) ? p : null;
                }
            }
            catch { return null; }
        }

        static string LaunchMethod(GameEntry g)
        {
            if (g.Platform == "Steam" && g.AppId.Length > 0) return "Steam";
            if (g.Platform == "Epic" && g.EpicApp.Length > 0) return "Epic";
            if (g.Platform == "Ubisoft" && g.UbiId.Length > 0) return "Ubisoft Connect";
            if (g.Platform == "GOG" && g.GogId.Length > 0 && GalaxyPath() != null) return "GOG Galaxy";
            return null;
        }

        void OnPlay(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g != null) Guard(delegate { Launch(g, false, false); });
        }

        void OnPlayMenu(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            GameEntry g = Selected();
            if (g == null) return;
            ContextMenuStrip m = new ContextMenuStrip();
            string via = LaunchMethod(g);
            if (via != null) m.Items.Add("Über " + via + " starten").Click += delegate { Guard(delegate { Launch(g, false, false); }); };
            m.Items.Add("EXE direkt starten" + (g.Exe != null ? " (" + Path.GetFileName(g.Exe) + ")" : "")).Click += delegate { Guard(delegate { Launch(g, true, false); }); };
            ExeMenu(m, g);
            m.Items.Add("EXE direkt starten – ausführliches Logging (NGX)").Click += delegate { Guard(delegate { Launch(g, true, true); }); };
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem pf = new ToolStripMenuItem("Vor dem Start prüfen");
            pf.Checked = settings.Get("preflight") != "0";
            pf.Click += delegate { settings.Set("preflight", pf.Checked ? "0" : "1"); settings.Save(); };
            m.Items.Add(pf);
            ToolStripMenuItem fps = new ToolStripMenuItem("FPS messen (PresentMon, fragt nach Admin-Rechten)");
            fps.Checked = settings.Get("fps") == "1";
            fps.Click += delegate { settings.Set("fps", fps.Checked ? "0" : "1"); settings.Save(); Log(fps.Checked ? "FPS-Messung aus." : "FPS-Messung an – beim nächsten Start über das Tool misst PresentMon mit."); };
            m.Items.Add(fps);
            m.Items.Add(new ToolStripSeparator());
            ToolStripItem last = m.Items.Add("Letzten Sitzungsbericht öffnen");
            string lastDir = settings.Get("lastSession");
            last.Enabled = lastDir.Length > 0 && File.Exists(Path.Combine(lastDir, "Sitzungsbericht.txt"));
            last.Click += delegate { Process.Start("notepad.exe", "\"" + Path.Combine(lastDir, "Sitzungsbericht.txt") + "\""); };
            m.Items.Add("Ordner mit Sitzungsberichten öffnen").Click += delegate
            {
                string d = Path.Combine(Settings.Dir, "sessions");
                Directory.CreateDirectory(d);
                Process.Start("explorer.exe", "\"" + d + "\"");
            };
            m.Items.Add("Bericht jetzt erstellen").Click += delegate
            {
                FinishSession(g, g.RunStart != DateTime.MinValue ? g.RunStart : DateTime.Now.AddHours(-1));
            };
            ShowMenu(m, btnPlay);
        }

        void Launch(GameEntry g, bool direct, bool verbose)
        {
            if (g.Running) throw new Exception("Das Spiel läuft bereits.");
            if (g.Exe == null || !File.Exists(g.Exe)) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.AntiCheat != null && (g.AddonInstalled || g.OptiInstalled || g.FeedPresent || g.BridgePresent) && !ConfirmAntiCheat(g)) return;
            AutoDepth(g);
            if (!RunPreflight(g)) return;
            string via = direct ? null : LaunchMethod(g);
            if (via != null && settings.Get("exe:" + g.Root).Length > 0 && GameExes(g).Count > 1)
            {
                Log("Eigene Spiel-EXE gewählt (" + Path.GetFileName(g.Exe) + ") – starte sie direkt, damit " + via + " nicht eine andere EXE öffnet.");
                via = null;
            }
            g.SessionArmed = DateTime.Now;
            g.SessionLogStart = txtLog.TextLength;
            try
            {
                if (via == "Steam") Process.Start("steam://rungameid/" + g.AppId);
                else if (via == "Epic")
                {
                    string id = g.EpicNs.Length > 0 && g.EpicItem.Length > 0 ? g.EpicNs + ":" + g.EpicItem + ":" + g.EpicApp : g.EpicApp;
                    Process.Start("com.epicgames.launcher://apps/" + Uri.EscapeDataString(id) + "?action=launch&silent=true");
                }
                else if (via == "Ubisoft Connect") Process.Start("uplay://launch/" + g.UbiId + "/0");
                else if (via == "GOG Galaxy")
                {
                    ProcessStartInfo pg = new ProcessStartInfo(GalaxyPath(), "/command=runGame /gameId=" + g.GogId + " /path=\"" + g.Root + "\"");
                    pg.UseShellExecute = false;
                    Process.Start(pg);
                }
            }
            catch (Exception)
            {
                Log("Spielstart fehlgeschlagen – kein passender Launcher gefunden, starte EXE direkt.");
                via = null;
            }
            if (via == null)
            {
                ProcessStartInfo psi = new ProcessStartInfo(g.Exe);
                psi.WorkingDirectory = Path.GetDirectoryName(g.Exe);
                psi.UseShellExecute = false;
                if (verbose) psi.EnvironmentVariables["DLSS5_FEED_NGX_VERBOSE"] = "1";
                Process.Start(psi);
                via = "EXE direkt" + (verbose ? " (ausführliches Logging)" : "");
            }
            Log("▶ Starte " + g.Name + " über " + via + " – nach dem Beenden wird automatisch ein Sitzungsbericht erstellt.");
        }

        // Nach dem Beenden: Diagnose + alle relevanten Logs in einen eigenen Ordner sichern
        void FinishSession(GameEntry g, DateTime start)
        {
            try
            {
                if (g.ExeDir == null) return;
                RefreshGameState(g);
                string dir = Path.Combine(Settings.Dir, "sessions", Regex.Replace(g.Name, @"[^\w\-]+", "_") + "_" + start.ToString("yyyyMMdd_HHmmss"));
                Directory.CreateDirectory(dir);
                TimeSpan dur = DateTime.Now - start;
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("MFG Unlock Manager – Sitzungsbericht");
                sb.AppendLine("Spiel: " + g.Name + " (" + g.Platform + ")");
                sb.AppendLine("Start: " + start.ToString("dd.MM.yyyy HH:mm:ss") + "   Dauer: " + (int)dur.TotalMinutes + " min " + dur.Seconds + " s");
                if (dur.TotalSeconds < 30) sb.AppendLine("⚠ Das Spiel lief weniger als 30 Sekunden – möglicher Absturz beim Start.");
                sb.AppendLine("GPU: " + gpuText + (driverText.Length > 0 ? "   " + driverText : ""));
                string fpsLine = FpsReport(g);
                if (fpsLine != null) { sb.AppendLine(fpsLine); Log("⏱ " + g.Name + ": " + fpsLine); }
                foreach (string w in DriverIssues(g)) sb.AppendLine("⚠ " + w);
                sb.AppendLine("Komponenten: Addon " + settings.Get("addon.tag") + " · OptiScaler " + settings.Get("opti.tag") + " · ReShade " + settings.Get("rs.ver") + " · Feeder " + settings.Get("feed.tag") + " · Bridge " + settings.Get("bridge.tag"));
                sb.AppendLine("Live erkannt: MFG " + (g.MfgLive > 1 ? g.MfgLive + "x" : "–") + " · DLSS 5 " + (g.NrEvalOk ? "lief (" + g.NrMode + ")" : "nicht erkannt"));
                sb.AppendLine(new string('=', 78));
                sb.AppendLine(Diagnose(g));
                sb.AppendLine(new string('=', 78));
                sb.AppendLine("Protokoll des Tools während der Sitzung:");
                int from = Math.Max(0, Math.Min(g.SessionLogStart, txtLog.TextLength));
                sb.AppendLine(txtLog.Text.Substring(from));
                File.WriteAllText(Path.Combine(dir, "Sitzungsbericht.txt"), I18n.T(sb.ToString()), new UTF8Encoding(true));
                foreach (string f in new[] { "ReShade.log", "ReShade64.log", "ReShade.ini", "OptiScaler.log", "OptiScaler.ini", "dlss5-feed.log", "dlss5-bridge.log", "MFGUnlock.manifest" })
                    foreach (string src in new[] { Path.Combine(g.ExeDir, f), Path.Combine(g.AddonDir ?? g.ExeDir, f) }.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!File.Exists(src)) continue;
                        bool cfg = f.EndsWith(".ini") || f.EndsWith(".manifest");
                        if (!cfg && File.GetLastWriteTime(src) < start.AddMinutes(-1)) continue; // alte Logs gehören nicht zu dieser Sitzung
                        try { File.Copy(src, Path.Combine(dir, f), true); } catch { }
                    }
                try
                {
                    foreach (string csv in Directory.GetFiles(Path.Combine(Settings.Dir, "sessions"), "fps_*.csv"))
                        if (File.GetLastWriteTime(csv) >= start.AddMinutes(-1)) File.Move(csv, Path.Combine(dir, Path.GetFileName(csv)));
                }
                catch { }
                settings.Set("lastSession", dir);
                settings.Save();
                Log("✎ Sitzungsbericht gespeichert: " + dir);
                if (dur.TotalSeconds < 30) Log("⚠ " + g.Name + " lief nur " + (int)dur.TotalSeconds + " s – im Bericht stehen die Logs zum Absturz.");
            }
            catch (Exception ex) { Log("Sitzungsbericht fehlgeschlagen: " + ex.Message); }
        }
    }
}
