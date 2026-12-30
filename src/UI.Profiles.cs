// MFG Unlock Manager – Oberfläche: „Lief schon mal“-Profil (siehe Profiles.cs)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        // Lief DLSS 5 im Feeder-Helfer in diesem Spiellauf? (für 32-Bit-Spiele, deren DLSS 5 im host64 läuft)
        static bool FeederHostEngaged(GameEntry g)
        {
            try
            {
                if (!g.FeedPresent || g.ExeDir == null) return false;
                string h64 = Path.Combine(g.ExeDir, "host64");
                string hrs = Path.Combine(h64, "ReShade.log");
                if (!File.Exists(hrs)) return false;
                string fl = Path.Combine(g.AddonDir ?? g.ExeDir, "dlss5-feed.log");
                DateTime start = File.Exists(fl) ? LogParse.FeedStart(ReadShared(fl), File.GetLastWriteTime(fl)) : DateTime.MinValue;
                if (LogParse.HostStale(File.GetLastWriteTime(hrs), start, DateTime.MinValue)) return false;
                NrVerdict v = LogParse.Verdict(ReadShared(hrs));
                return v != null && v.Engaged && v.Evals > 0;
            }
            catch { return false; }
        }

        // Stammt das Log des Helfers aus dem letzten Lauf? Ein älteres sagt nichts darüber, ob DLSS 5 diesmal lief.
        static bool HostLogFresh(GameEntry g)
        {
            string f = Path.Combine(g.ExeDir ?? "", "host64", "ReShade.log");
            return File.Exists(f) && File.GetLastWriteTime(f) >= g.RunStart.AddSeconds(g.RunStart > DateTime.MinValue ? -10 : 0);
        }

        // Nach dem Beenden: lief es? Dann Stand merken (Hintergrund-Thread)
        // Modul, in dem der Lauf zu dieser ReShade.log abstürzte (laut RenoDX DLSS5), sonst leer
        static string LastCrash(GameEntry g, string reshadeLog)
        {
            try
            {
                string f = Path.Combine(g.AddonDir ?? g.ExeDir, "RenoDX-DLSS5-crash.log");
                if (!File.Exists(f) || !File.Exists(reshadeLog)) return "";
                return Math.Abs((File.GetLastWriteTime(f) - File.GetLastWriteTime(reshadeLog)).TotalMinutes) < 2 ? LogParse.CrashModule(ReadShared(f)) : "";
            }
            catch { return ""; }
        }

        void AutoGood(GameEntry g)
        {
            try
            {
                Thread.Sleep(3000);   // Logs fertig schreiben lassen
                string crash = LastCrash(g, Path.Combine(g.ExeDir, "ReShade.log"));
                if (crash.Length > 0) { Log("✗ " + g.Name + ": Absturz in " + crash + " – dieser Stand wird nicht als funktionierend gemerkt."); OfferRollback(g, false, true); return; }
                bool nr = g.SawNr || (HostLogFresh(g) && FeederHostEngaged(g));
                if (OfferRollback(g, nr, false) || settings.Get("good.auto") == "0") return;
                List<string> why = new List<string>();
                if (g.SawMfg) why.Add("MFG " + g.MultText);
                if (nr) why.Add("DLSS 5");
                if (why.Count == 0) return;
                Profiles.Capture(g, string.Join(" + ", why.ToArray()) + " lief", Log);
                AutoSafe(g.Name + ": " + string.Join(" + ", why.ToArray()) + " lief");
            }
            catch (Exception ex) { Log("Funktionierender Stand konnte nicht gemerkt werden: " + ex.Message); }
        }

        // Beim Spielstart (auch über Steam): weicht der Stand ab? Dann melden
        void CheckGoodOnStart(GameEntry g)
        {
            try
            {
                GoodState s = Profiles.Load(g);
                if (s == null) return;
                List<Deviation> d = Profiles.Compare(g, s);
                g.GoodDev = d.Count;
                if (d.Count == 0) return;
                Log("⚠ " + g.Name + ": Stand weicht vom funktionierenden (" + s.Time.ToLocalTime().ToString("dd.MM. HH:mm") + ") ab – " + string.Join("; ", d.Select(x => x.Text).ToArray()) + ". Spiel beenden und Rechtsklick auf „Diagnose“ › „Funktionierender Stand“ › „Wiederherstellen“.");
                Ui(delegate { Pop("Stand weicht ab", d.Count + " Abweichung(en) vom funktionierenden Stand – Tool öffnen", Color.FromArgb(230, 160, 40)); });
            }
            catch { }
        }

        void AppendGood(StringBuilder sb, GameEntry g)
        {
            GoodState s = Profiles.Load(g);
            if (s == null) return;
            List<Deviation> d = Profiles.Compare(g, s);
            sb.AppendLine("Funktionierender Stand (" + s.Reason + ", " + s.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm") + "):");
            int upd = Profiles.Undoable(g, s).Count;
            if (upd > 0) sb.AppendLine("  ℹ " + upd + " Datei(en) seitdem vom Tool aktualisiert – noch nicht im Spiel bestätigt (rücknehmbar über „Funktionierender Stand“).");
            if (d.Count == 0) sb.AppendLine(upd > 0 ? "  ✓ Sonst alles wie damals." : "  ✓ Alles wie damals.");
            else
            {
                foreach (Deviation x in d) sb.AppendLine("  ✗ " + x.Text + (x.Fix != null ? "  [wiederherstellbar]" : ""));
                sb.AppendLine("  → Rechtsklick auf „Diagnose“ › „Funktionierender Stand“ › „Wiederherstellen“.");
            }
            sb.AppendLine();
        }

        void AppendHeld(StringBuilder sb, GameEntry g)
        {
            if (g.Held.Count == 0) return;
            sb.AppendLine("Festgehaltene Fassungen: " + string.Join(", ", g.Held.Select(k => Hold.Name(k) + (g.HeldBack.Contains(k) ? " (Update wartet)" : "")).ToArray()));
            sb.AppendLine();
        }

        void RestoreGood(GameEntry g)
        {
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            GoodState s = Profiles.Load(g);
            if (s == null) throw new Exception("Für dieses Spiel ist noch kein funktionierender Stand gemerkt.");
            List<Deviation> d = Profiles.Compare(g, s);
            if (d.Count == 0) { Log("✓ " + g.Name + ": alles wie im funktionierenden Stand."); return; }
            foreach (Deviation x in d)
            {
                if (x.Fix == null) { Log("⚠ nicht automatisch: " + x.Text); continue; }
                try { x.Fix(Log); }
                catch (Exception ex) { Log("✗ " + x.Text + " – " + ex.Message); }
            }
            ScanGame(g, false);
            RefreshList(g.Root);
            Log("Funktionierender Stand für " + g.Name + " wiederhergestellt.");
        }

        void GoodMenu(ContextMenuStrip m, GameEntry g)
        {
            GoodState s = Profiles.Load(g);
            ToolStripMenuItem sub = new ToolStripMenuItem("Funktionierender Stand" + (s != null ? " (" + s.Time.ToLocalTime().ToString("dd.MM.") + ")" : ""));
            if (s != null)
                sub.DropDownItems.Add("Wiederherstellen").Click += delegate { Guard(delegate { RestoreGood(g); }); };
            int undo = Profiles.Undoable(g, s).Count;
            if (undo > 0)
                sub.DropDownItems.Add("Letztes Komponenten-Update zurücknehmen (" + undo + ")").Click += delegate { Guard(delegate { RollBack(g); }); };
            sub.DropDownItems.Add("Aktuellen Stand als funktionierend merken").Click += delegate { Guard(delegate { Profiles.Capture(g, "von Hand gemerkt", Log); }); };
            if (s != null)
                sub.DropDownItems.Add("Gemerkten Stand vergessen").Click += delegate { Guard(delegate { Profiles.Forget(g); Log(g.Name + ": gemerkter Stand gelöscht."); }); };
            ToolStripMenuItem auto = new ToolStripMenuItem("Automatisch merken, wenn es lief");
            auto.Checked = settings.Get("good.auto") != "0";
            auto.Click += delegate { settings.Set("good.auto", auto.Checked ? "0" : "1"); settings.Save(); };
            sub.DropDownItems.Add(auto);
            ToolStripMenuItem rb = new ToolStripMenuItem("Nach einem Update anbieten, zurückzugehen, wenn etwas fehlt");
            rb.Checked = settings.Get("rb.auto") != "0";
            rb.Click += delegate { settings.Set("rb.auto", rb.Checked ? "0" : "1"); settings.Save(); };
            sub.DropDownItems.Add(rb);
            m.Items.Add(MenuStyle.Icon(sub, "\uE81C", Theme.Muted));
        }
    }
}
