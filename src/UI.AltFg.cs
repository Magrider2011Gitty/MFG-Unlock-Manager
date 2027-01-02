// MFG Unlock Manager – Oberfläche: Frame Generation ohne MFG-Addon
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        void AltFgMenu(ContextMenuStrip m, GameEntry g)
        {
            string why = AltFg.Why(g), cur = g.AltFg;
            if (cur.Length == 0 && !g.HasFg && g.SrVersion == null) return;
            ToolStripMenuItem t = new ToolStripMenuItem("Frame Generation ohne MFG-Addon" + (cur.Length > 0 ? ": " + AltFgRule.Label(cur) : why != null && !g.HasFg ? " (" + why + ")" : ""));
            t.Enabled = !g.Running && (cur.Length > 0 || why == null || g.HasFg);
            string noAnr = Anr.Why(g);
            t.DropDownItems.Add(MenuStyle.HeadItem("Freie Variante: jede Grafikkarte"));
            foreach (string[] o in new[] {
                new[] { "anr", "ANR von Apex Compute über OptiScaler (neuronales Netz, " + (g.OnlyTwo ? "in diesem Spiel nur 2x" : "bis 6x") + ")" },
                new[] { "fsr", "FSR über OptiScaler (AMD, 2x)" },
                new[] { "xess", "XeSS über OptiScaler (Intel, 2x)" },
                new[] { "dlss", "DLSS des Spiels ohne Addon (2x, RTX 40 und 50)" } })
            {
                string mode = o[0];
                if (mode == "dlss") { t.DropDownItems.Add(new ToolStripSeparator()); t.DropDownItems.Add(MenuStyle.HeadItem("NVIDIA: nur mit NVIDIA-Karte")); }
                ToolStripMenuItem i = new ToolStripMenuItem(o[1]);
                i.Checked = cur == mode;
                i.Enabled = cur == mode || (mode == "dlss" ? g.HasFg : mode == "anr" ? noAnr == null : why == null);
                if (mode == "anr" && noAnr != null && cur != mode) i.Text += " – " + noAnr;
                i.Click += delegate { Guard(delegate { SetAltFg(g, cur == mode ? "" : mode, false); }); };
                t.DropDownItems.Add(i);
            }
            t.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem back = t.DropDownItems.Add("Zurück zum vorherigen Stand");
            back.Enabled = cur.Length > 0;
            back.Click += delegate { Guard(delegate { SetAltFg(g, "", false); }); };
            m.Items.Add(t);
        }

        static bool IsRunning(GameEntry g)
        {
            if (g.Running) return true;
            try { return Native.RunningProcesses().Keys.Any(p => Util.SamePath(p, g.Exe)); } catch { return false; }
        }

        // Nach dem Beenden: Nachholen, was warten musste, und sagen, ob ANR wirklich lief
        void AfterAlt(GameEntry g)
        {
            string p = g.AltPending;
            if (p.Length > 0) { g.AltPending = ""; Ui(delegate { Guard(delegate { SetAltFg(g, p, true); }); }); return; }
            if (g.AltFg != "anr") return;
            int seen = Anr.Seen(g);
            if (seen == g.AnrSeen && seen == 0) return;
            g.AnrSeen = seen;
            if (seen > 0) Log("✓ " + g.Name + ": ANR wurde geladen.");
            else if (seen < 0) Log("⚠ " + g.Name + ": ANR wurde NICHT geladen. War DLSS Frame Generation im Spiel eingeschaltet? Wenn ja, bitte „Diagnose“ kopieren.");
            Ui(delegate { lv.Invalidate(); UpdateDetail(); });
        }

        void SetAltFg(GameEntry g, string mode, bool quiet)
        {
            NotRunning(g);
            if (!quiet && (mode == "fsr" || mode == "xess") && g.AltFg.Length == 0
                && Msg(this, "Die Zwischenbilder rechnet dann " + (mode == "fsr" ? "AMDs FSR" : "Intels XeSS") + " statt des MFG-Addons. Das Tool richtet dafür OptiScaler ein und pausiert das Addon; „Zurück zum vorherigen Stand“ macht beides rückgängig.\n\nDas ist als Ersatz gedacht, falls ein Treiber das Addon aussperrt: Es gibt 2x statt bis zu 6x, und feine Kanten oder Anzeigen im Bild können unruhiger sein.\n\nNur für Einzelspieler-Spiele. Fortfahren?",
                    "Frame Generation ohne MFG-Addon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            if (!quiet && mode == "anr" && g.AltFg != "anr"
                && Msg(this, "Die Zwischenbilder rechnet dann „Apex Neural Rendering“ von Apex Compute, ein eigenes neuronales Netz, ohne das MFG-Addon. Das Tool lädt es direkt vom Hersteller (etwa 75 MB), baut dafür unseren OptiScaler ein und pausiert das Addon; „Zurück zum vorherigen Stand“ macht alles rückgängig.\n\nGut zu wissen:\n• Es ist eine frühe Fassung, der Hersteller nennt keine Lizenzbedingungen.\n• Es ersetzt nur die Frame Generation. Hochskalieren und DLSS 5 bleiben bei NVIDIA." + (g.OnlyTwo ? "\n• Dieses Spiel kann nur 2x, auch mit ANR. Hier lohnt es sich nur zum Ausprobieren." : "\n• Welche Faktoren wählbar sind, entscheidet das Menü des Spiels.") + "\n\nNur für Einzelspieler-Spiele. Fortfahren?",
                    "ANR", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int ch = cmbChannel.SelectedIndex;
            RunBg("Frame Generation", delegate
            {
                if (mode == "fsr" || mode == "xess")
                {
                    if (settings.Get("opti.tag").Length == 0 || !File.Exists(Path.Combine(settings.Get("opti.root"), "OptiScaler.dll")) || (mode == "xess" && !AltFg.HasXess(settings)))
                    {
                        // XeSS gibt es nur mit dem vollständigen Original-Paket
                        Components.UpdateOpti(settings, mode == "xess" ? 0 : ch, Log);
                    }
                    AltFg.Enable(g, settings, mode, gpuText.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0, Log);
                }
                else if (mode == "anr")
                {
                    if (!Anr.Ready || settings.Get("anr.tag").Length == 0) Anr.Update(settings, Log);
                    if (IsRunning(g))
                    {
                        // Während des Ladens gestartet: nicht still scheitern, sondern nachholen
                        g.AltPending = mode;
                        Log("⚠ " + g.Name + " läuft schon, ANR ist noch NICHT eingebaut. Das Tool holt es nach, sobald du das Spiel beendest.");
                        Ui(delegate { Msg(this, "„" + g.Name + "“ läuft schon, deshalb ist ANR noch nicht eingebaut.\n\nDas Tool holt es nach, sobald du das Spiel beendest. Lass es dafür geöffnet.", "ANR", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
                        return;
                    }
                    AltFg.Enable(g, settings, mode, true, Log);
                }
                else if (mode == "dlss") AltFg.Enable(g, settings, mode, true, Log);
                else AltFg.Disable(g, Log);
                Ui(delegate { UpdateFiles(); ScanGame(g, false); RefreshList(g.Root); });
            }, EasyError);
        }
    }
}
