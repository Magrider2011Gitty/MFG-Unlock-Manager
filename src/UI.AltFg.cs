// MFG Unlock Manager – Oberfläche: Frame Generation ohne MFG-Addon
using System;
using System.IO;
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
            foreach (string[] o in new[] {
                new[] { "fsr", "FSR über OptiScaler (AMD, 2x, jede Karte)" },
                new[] { "xess", "XeSS über OptiScaler (Intel, 2x, jede Karte)" },
                new[] { "dlss", "DLSS des Spiels ohne Addon (2x, RTX 40)" } })
            {
                string mode = o[0];
                ToolStripMenuItem i = new ToolStripMenuItem(o[1]);
                i.Checked = cur == mode;
                i.Enabled = mode == "dlss" ? g.HasFg : why == null;
                i.Click += delegate { Guard(delegate { SetAltFg(g, cur == mode ? "" : mode, false); }); };
                t.DropDownItems.Add(i);
            }
            t.DropDownItems.Add(new ToolStripSeparator());
            ToolStripItem back = t.DropDownItems.Add("Zurück zum vorherigen Stand");
            back.Enabled = cur.Length > 0;
            back.Click += delegate { Guard(delegate { SetAltFg(g, "", false); }); };
            m.Items.Add(t);
        }

        void SetAltFg(GameEntry g, string mode, bool quiet)
        {
            NotRunning(g);
            if (!quiet && (mode == "fsr" || mode == "xess") && g.AltFg.Length == 0
                && Msg(this, "Die Zwischenbilder rechnet dann " + (mode == "fsr" ? "AMDs FSR" : "Intels XeSS") + " statt des MFG-Addons. Das Tool richtet dafür OptiScaler ein und pausiert das Addon; „Zurück zum vorherigen Stand“ macht beides rückgängig.\n\nDas ist als Ersatz gedacht, falls ein Treiber das Addon aussperrt: Es gibt 2x statt bis zu 6x, und feine Kanten oder Anzeigen im Bild können unruhiger sein.\n\nNur für Einzelspieler-Spiele. Fortfahren?",
                    "Frame Generation ohne MFG-Addon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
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
                else if (mode == "dlss") AltFg.Enable(g, settings, mode, true, Log);
                else AltFg.Disable(g, Log);
                Ui(delegate { UpdateFiles(); ScanGame(g, false); RefreshList(g.Root); });
            }, null);
        }
    }
}
