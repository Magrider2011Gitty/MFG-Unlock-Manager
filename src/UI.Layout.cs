// MFG Unlock Manager – Fenstergröße, einklappbare Komponenten, Ansicht „Mit Mods“
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        const int DetW = 492, DetMin = 596, FilesH = 234, FoldH = 34;
        Card det, files, logCard;
        Label lblFold;
        bool folded, roomy;

        bool OnlyMods { get { return !easy && cmbView != null && cmbView.SelectedIndex == 3; } }

        void InitLayout()
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimumSize = SizeFromClientSize(new Size(1200, 744));

            // Rechte Spalte der Komponenten wandert mit dem Rand, die Texte dazwischen wachsen
            Label[] infos = { fAddonInfo, fDllInfo, fOptiInfo, fRsInfo, fFeedInfo, fBridgeInfo, fRdxInfo };
            foreach (Control c in files.Controls)
                c.Anchor = infos.Contains(c) ? AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right : c.Left >= 370 ? AnchorStyles.Top | AnchorStyles.Right : AnchorStyles.Top | AnchorStyles.Left;

            lblFold = Lbl(files, "", 134, 4, 372, 24, Theme.Small, Theme.Muted);
            lblFold.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblFold.Cursor = Cursors.Hand;
            lblFold.Click += delegate { if (!easy) SetFold(!folded, true); };
            files.MouseMove += delegate (object s, MouseEventArgs e) { files.Cursor = !easy && e.Y < FoldH ? Cursors.Hand : Cursors.Default; };
            files.MouseClick += delegate (object s, MouseEventArgs e) { if (!easy && e.Y < FoldH && e.Button == MouseButtons.Left) SetFold(!folded, true); };
            string f = settings.Get("compFold");
            SetFold(f == "1" || f.Length == 0 && !Missing().Any(x => Needed.Contains(x)), false);

            RestoreWindow();
            SizeChanged += delegate { DoLayout(); };
            FormClosing += delegate { KeepWindow(); };
            Covers.Loaded = delegate { Ui(delegate { lv.Invalidate(); }); };
            DoLayout();
        }

        void DoLayout()
        {
            if (WindowState == FormWindowState.Minimized || det == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            // Höhe über 800 teilt sich auf; darunter gibt nur das Protokoll Platz ab
            int logH = easy ? 30 : h >= 800 ? 96 + (h - 800) / 6 : Math.Max(40, 96 - (800 - h));
            int bottom = h - 14 - logH - 12, left = w - DetW - 48, fh = folded ? FoldH : FilesH;
            SuspendLayout();
            header.Width = w;
            logCard.SetBounds(16, h - 14 - logH, w - 32, logH);
            txtLog.SetBounds(10, 8, w - 50, logH - 14);
            lblLast.Width = w - 52;
            det.SetBounds(w - 16 - DetW, 82, DetW, bottom - 82);
            files.SetBounds(16, bottom - fh, left, fh);
            // Beim Verkleinern erst die Spalten schmaler, sonst bleibt unten ein Rollbalken stehen
            if (left < lv.Width) { lv.Columns[3].Width = 60; lv.Columns[0].Width = 290; }
            lv.SetBounds(16, 118, left, bottom - fh - 10 - 118);

            btnOverlay.Left = 16 + left - btnOverlay.Width;
            txtFilter.Left = easy ? cmbView.Left : cmbView.Right + 4;
            txtFilter.Width = Math.Min(300, (easy ? btnOverlay.Right : btnOverlay.Left - 5) - txtFilter.Left);
            easyView.SetBounds(18, 134, 458, det.Height - 134 - 48);
            btnEasyClear.Top = btnEasyMore.Top = det.Height - 40;

            foreach (Control c in new Control[] { btnInstall, btnIni, btnUninstall }) c.Top = det.Height - 58;
            // Ist das Fenster hoch genug, stehen Checkliste und Mods untereinander statt in Reitern
            roomy = det.Height >= DetMin + 150;
            if (roomy)
            {
                tabMods.Location = new Point(14, 534);
                modsView.SetBounds(14, 562, 464, det.Height - 58 - 10 - 562);
                modsView.Visible = true;
            }
            else
            {
                if (tabMods.Top != 132) modsView.Visible = false;
                tabMods.Location = new Point(122, 132);
                modsView.SetBounds(14, 156, 464, det.Height - 58 - 8 - 156);
            }
            ResumeLayout();
            UpdateMods();
            FitColumns();
            header.Invalidate();
        }

        // ---------------------------------------------------------------- Komponenten einklappen
        List<string> Missing()
        {
            Label[] icons = { fAddonIcon, fDllIcon, fOptiIcon, fRsIcon, fFeedIcon, fBridgeIcon, fRdxIcon };
            string[] names = { "MFG-Addon", "nvngx_dlssg.dll", "OptiScaler", "ReShade", "DLSS5-Feeder", "DLSS5-Bridge", "RenoDX DLSS5" };
            return names.Where((n, i) => icons[i].Text != "✓").ToList();
        }

        // Ohne diese drei geht nichts; der Rest ist je nach Spiel nötig
        static readonly string[] Needed = { "MFG-Addon", "nvngx_dlssg.dll", "ReShade" };

        void SetFold(bool on, bool save)
        {
            folded = on;
            files.Caption = (easy ? "" : on ? "▸ " : "▾ ") + "Komponenten";
            foreach (Control c in files.Controls) c.Visible = c == btnCheck || (c == lblFold ? on : !on);
            if (save) { settings.Set("compFold", on ? "1" : "0"); settings.Save(); }
            UpdateFold();
            DoLayout();
            files.Invalidate();
        }

        void UpdateFold()
        {
            if (lblFold == null) return;
            List<string> miss = Missing(), fresh;
            lock (newComps) fresh = newComps.ToList();
            bool need = miss.Any(x => Needed.Contains(x));
            lblFold.Text = checking ? "Suche nach Updates …" : need ? "Noch nicht geladen: " + string.Join(", ", miss.ToArray())
                : fresh.Count > 0 ? "Neu geladen: " + string.Join(", ", fresh.ToArray()) : "✓ Alles aktuell" + (lastCheck > DateTime.MinValue ? " · geprüft " + lastCheck.ToString("HH:mm") : "") + (miss.Count > 0 ? " · nicht geladen: " + string.Join(", ", miss.ToArray()) : "");
            if (easy && !checking)
            {
                // Hier zählt nur, ob alles da ist – Namen und Fassungen stehen in der Profi-Ansicht
                lblFold.Text = need ? "Wird noch geladen …" : "✓ Alles bereit" + (lastCheck > DateTime.MinValue ? " · geprüft " + lastCheck.ToString("HH:mm") : "");
                lblFold.ForeColor = need ? Theme.Amber : Theme.Accent;
                return;
            }
            lblFold.ForeColor = checking ? Theme.Muted : need || fresh.Count > 0 ? Theme.Amber : Theme.Accent;
        }

        // ---------------------------------------------------------------- Fenstergröße merken
        void KeepWindow()
        {
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.Set("window", r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (WindowState == FormWindowState.Maximized ? "1" : "0"));
            settings.Save();
        }

        void RestoreWindow()
        {
            string[] p = settings.Get("window").Split(',');
            int[] v = new int[5];
            if (p.Length != 5) return;
            for (int i = 0; i < 5; i++) if (!int.TryParse(p[i], out v[i])) return;
            Rectangle r = new Rectangle(v[0], v[1], Math.Max(v[2], MinimumSize.Width), Math.Max(v[3], MinimumSize.Height));
            // Titelleiste muss auf einem angeschlossenen Bildschirm liegen
            if (!Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(r.X + 60, r.Y + 4, r.Width - 120, 24)))) return;
            StartPosition = FormStartPosition.Manual;
            Bounds = r;
            if (v[4] == 1) WindowState = FormWindowState.Maximized;
        }
    }
}
