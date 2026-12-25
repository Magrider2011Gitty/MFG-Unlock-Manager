// MFG Unlock Manager – Status-Einblendung im Spiel (über die MFG Probe)
// Alle ~2 s wird für das laufende Spiel ein kurzer Zustand berechnet und – nur bei Änderungen – an die Probe
// geschickt. Die Probe zeigt ihn als kleine Tafel in einer Bildecke (auch im exklusiven Vollbild).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        static readonly Color StGreen = Color.FromArgb(118, 185, 0), StYellow = Color.FromArgb(230, 160, 40), StRed = Color.FromArgb(220, 70, 60), StGray = Color.FromArgb(150, 150, 150);
        readonly Dictionary<int, Dictionary<string, string>> statusSent = new Dictionary<int, Dictionary<string, string>>();

        static long HostLogLength(GameEntry g)
        {
            try
            {
                if (g.ExeDir == null) return -1;
                string f = Path.Combine(g.ExeDir, "host64", "ReShade.log");
                return File.Exists(f) ? new FileInfo(f).Length : -1;
            }
            catch { return -1; }
        }

        // Übersetzt ReShade in diesem Lauf noch den Feeder-Effekt?
        internal static bool FeedCompiling(GameEntry g)
        {
            try
            {
                if (!g.Running || !g.FeedPresent || g.ExeDir == null) return false;
                string rl = Path.Combine(g.ExeDir, "ReShade.log");
                return File.Exists(rl) && File.GetLastWriteTime(rl) >= g.RunStart.AddSeconds(-10) && LogParse.CompilePending(ReadShared(rl), "DLSS5_Feed.fx");
            }
            catch { return false; }
        }

        void ClearStatusCache(GameEntry g)
        {
            lock (statusSent) statusSent.Clear();
        }

        void PushAllStatus()
        {
            if (settings.Get("ovl.status") == "0") return;
            foreach (GameEntry g in games.Where(x => x.Running).ToList())
            {
                try { PushStatus(g); } catch { }
            }
        }

        // Zustand des laufenden Spiels als Zeilen (Kennung, Text, Farbe); leerer Text = Zeile entfernen
        List<KeyValuePair<string, KeyValuePair<string, Color>>> StatusLines(GameEntry g, ProbeInfo p)
        {
            List<KeyValuePair<string, KeyValuePair<string, Color>>> r = new List<KeyValuePair<string, KeyValuePair<string, Color>>>();
            Action<string, string, Color> add = delegate(string id, string text, Color c) { r.Add(new KeyValuePair<string, KeyValuePair<string, Color>>(id, new KeyValuePair<string, Color>(text, c))); };
            double secs = (DateTime.Now - g.RunStart).TotalSeconds;

            // MFG
            if (g.AddonInstalled)
            {
                if (g.LoadState == 1) add("mfg", "MFG " + g.MultText + " aktiv", StGreen);
                else if (g.LoadState < 0) add("mfg", "MFG nicht geladen – Diagnose ansehen", StRed);
                else add("mfg", "MFG: warte auf ReShade …", StGray);
            }
            else add("mfg", "", StGray);

            // Effekte, die nicht übersetzt wurden
            string rsl = Path.Combine(g.ExeDir, "ReShade.log");
            string fx = "";
            if (File.Exists(rsl) && File.GetLastWriteTime(rsl) >= g.RunStart.AddSeconds(-10))
            {
                Dictionary<string, List<string>> errs = LogParse.CompileErrors(ReadShared(rsl));
                if (errs.Count > 0)
                    fx = "Effekt nicht übersetzt: " + string.Join(", ", errs.Keys.ToArray()) + (errs.Values.Any(v => v.Contains(LogParse.OutOfMemory)) ? " (Speicher voll)" : "");
            }
            add("fx", fx, StRed);

            // Tiefenpuffer
            add("depth", p.DepthMsaa > 0 ? "MSAA an – Effekte bekommen keine Tiefe" : "", StRed);

            // DLSS 5
            if (g.FeedPresent)
            {
                int mode = FeedPanel.Mode(g);
                ProbeTech t = p.Find("DLSS5_Feed");
                if (mode == 0) add("nr", "DLSS 5: Feeder steht auf „Inert“ – Rechtsklick „Diagnose“", StRed);
                else if (mode == 1) add("nr", "DLSS 5: Feeder im Transporttest", StYellow);
                else if (t == null && FeedCompiling(g)) add("nr", "DLSS 5: Effekt wird übersetzt … (" + (int)(secs / 60) + " min)", StYellow);
                else if (t == null) add("nr", secs > 30 ? "DLSS 5: Feed-Effekt nicht geladen" : "DLSS 5: Effekte werden geladen …", secs > 30 ? StRed : StGray);
                else if (!t.Enabled) add("nr", "DLSS 5 aus", StGray);
                else if (g.Is32)
                {
                    string hrs = Path.Combine(g.ExeDir, "host64", "ReShade.log");
                    bool fresh = File.Exists(hrs) && (File.GetLastWriteTime(hrs) >= g.RunStart.AddSeconds(-5) || new FileInfo(hrs).Length != g.HostLen0);
                    NrVerdict v = fresh ? LogParse.Verdict(ReadShared(hrs)) : null;
                    if (v != null && v.Engaged) add("nr", "DLSS 5 aktiv" + (v.FpsWith > 0 ? " · ca. " + v.FpsWith + " FPS laut RenoDX" : ""), StGreen);
                    else if (fresh) add("nr", "DLSS 5: Helfer läuft, wartet auf Bilder …", StYellow);
                    else if (secs > 90) add("nr", "DLSS 5: Helfer läuft nicht – Pos1 › Add-ons › DLSS 5 Feed", StRed);
                    else add("nr", "DLSS 5: Helfer startet …", StGray);
                }
                else add("nr", g.NrState == 1 ? "DLSS 5 aktiv" : g.NrState == 2 ? "DLSS 5: wartet auf erstes Bild" : "DLSS 5: noch keine Bestätigung", g.NrState == 1 ? StGreen : StYellow);
            }
            else if (g.NrState >= 0)
                add("nr", g.NrState == 1 ? "DLSS 5 aktiv" : g.NrState == 2 ? "DLSS 5: wartet auf erstes Bild" : "DLSS 5 aus", g.NrState == 1 ? StGreen : g.NrState == 2 ? StYellow : StGray);
            else add("nr", "", StGray);

            add("good", g.GoodDev > 0 ? "Stand weicht vom funktionierenden ab (" + g.GoodDev + ")" : "", StYellow);
            return r;
        }

        void PushStatus(GameEntry g)
        {
            if (g.ExeDir == null) return;
            ProbeInfo p = Probe.ForGame(g);
            if (!Probe.Alive(p)) return;
            Dictionary<string, string> sent;
            lock (statusSent)
            {
                if (!statusSent.TryGetValue(p.Pid, out sent))
                {
                    sent = new Dictionary<string, string>();
                    statusSent[p.Pid] = sent;
                    int corner;
                    if (int.TryParse(settings.Get("ovl.status.corner"), out corner)) Probe.StatusCorner(p, corner);
                }
            }
            foreach (KeyValuePair<string, KeyValuePair<string, Color>> l in StatusLines(g, p))
            {
                string text = I18n.T(l.Value.Key);
                string key = text + "|" + l.Value.Value.ToArgb();
                string old;
                if (sent.TryGetValue(l.Key, out old) && old == key) continue;
                if (!sent.ContainsKey(l.Key) && text.Length == 0) continue;
                if (Probe.Status(p, l.Key, text, l.Value.Value)) sent[l.Key] = key;
            }
        }

        void StatusMenu(ContextMenuStrip m, GameEntry g)
        {
            ToolStripMenuItem sub = new ToolStripMenuItem("Status-Einblendung im Spiel");
            ToolStripMenuItem on = new ToolStripMenuItem("Anzeigen");
            on.Checked = settings.Get("ovl.status") != "0";
            on.Click += delegate
            {
                bool show = settings.Get("ovl.status") == "0";
                settings.Set("ovl.status", show ? "1" : "0");
                settings.Save();
                ProbeInfo p = null;
                try { p = Probe.ForGame(g); } catch { }
                Probe.StatusShow(p, show);
                ClearStatusCache(g);
            };
            sub.DropDownItems.Add(on);
            string[] corners = { "oben links", "oben rechts", "unten links", "unten rechts" };
            int cur;
            if (!int.TryParse(settings.Get("ovl.status.corner"), out cur)) cur = 0;
            for (int i = 0; i < 4; i++)
            {
                int c = i;
                ToolStripMenuItem it = new ToolStripMenuItem("Ecke: " + corners[i]);
                it.Checked = cur == i;
                it.Click += delegate
                {
                    settings.Set("ovl.status.corner", c.ToString());
                    settings.Save();
                    ProbeInfo p = null;
                    try { p = Probe.ForGame(g); } catch { }
                    Probe.StatusCorner(p, c);
                };
                sub.DropDownItems.Add(it);
            }
            m.Items.Add(MenuStyle.Icon(sub, "\uE7F4", Theme.Muted));
        }
    }
}
