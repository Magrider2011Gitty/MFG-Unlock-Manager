// MFG Unlock Manager – Mods in der Oberfläche: Reiter im Detailbereich, Kürzel in der Spieleliste
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        Button tabCheck, tabMods;
        ModsView modsView;

        void BuildMods(Control det)
        {
            tabCheck = Btn(det, "CHECKLISTE", 14, 132, 106, 22, delegate { ShowMods(false); }, Theme.Card, Theme.Text);
            tabMods = Btn(det, "MODS", 122, 132, 130, 22, delegate { ShowMods(true); }, Theme.Card, Theme.Muted);
            tabCheck.Font = tabMods.Font = Theme.SmallBold;
            SetTip(tabMods, "Alles, was in diesem Spielordner an Mods liegt – auch von anderen Programmen.\nEinzeln abschaltbar, mit Warnung bei Konflikten.");
            modsView = new ModsView();
            modsView.SetBounds(14, 160, 464, 372);
            modsView.Visible = false;
            modsView.Toggle = OnModToggle;
            modsView.Menu = OnModMenu;
            det.Controls.Add(modsView);
            modsView.BringToFront();
        }

        void ShowMods(bool on)
        {
            on |= roomy;
            modsView.Visible = on;
            if (on) modsView.BringToFront();
            UpdateMods();
        }

        void UpdateMods()
        {
            GameEntry g = Selected();
            modsView.Show(g);
            int n = g == null ? 0 : g.Mods.Count;
            bool bad = g != null && g.ModWarnings.Count > 0;
            tabMods.Text = "MODS" + (n > 0 ? " (" + n + ")" : "") + (bad ? "  ⚠" : "");
            tabMods.ForeColor = bad ? Theme.Red : modsView.Visible ? Theme.Text : Theme.Muted;
            tabCheck.ForeColor = modsView.Visible && !roomy ? Theme.Muted : Theme.Text;
            tabMods.BackColor = modsView.Visible ? Theme.Input : Theme.Card;
            tabCheck.BackColor = modsView.Visible && !roomy ? Theme.Card : Theme.Input;
            tabMods.FlatAppearance.BorderColor = tabCheck.FlatAppearance.BorderColor = Theme.Border;
        }

        void OnModToggle(ModItem m, bool on)
        {
            GameEntry g = Selected();
            if (g == null) return;
            Guard(delegate
            {
                Mods.Switch(g, m, on, Log);
                RefreshGameState(g);
                lv.Invalidate();
                UpdateCounts();
                UpdateDetail();
            });
        }

        // Kleine Kürzel unter dem Spielnamen: bekannte Bausteine einzeln, alles andere als Anzahl
        void DrawModTags(Graphics g, GameEntry e, int x, int right, int yCenter)
        {
            List<KeyValuePair<string, ModState>> t = e.Mods.Where(m => m.Part && m.Short.Length > 0).Select(m => new KeyValuePair<string, ModState>(m.Short, m.State)).ToList();
            List<ModItem> rest = e.Mods.Where(m => !m.Part).ToList();
            if (rest.Count > 0)
                t.Add(new KeyValuePair<string, ModState>((t.Count > 0 ? "+" : "") + rest.Count + " " + I18n.T(rest.Count == 1 ? "Mod" : "Mods"),
                    rest.Any(m => m.State == ModState.Problem) ? ModState.Problem : rest.All(m => m.Off) ? ModState.Off : ModState.Ok));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < t.Count; i++)
            {
                int w = TextRenderer.MeasureText(g, t[i].Key, Theme.Tag, Size.Empty, TextFormatFlags.NoPadding).Width + 10;
                bool last = i == t.Count - 1;
                if (x + w > right - (last ? 0 : 16)) { TextRenderer.DrawText(g, "…", Theme.Tag, new Point(x, yCenter - 8), Theme.Muted, TextFormatFlags.NoPadding); break; }
                Color c = ModsView.ColorOf(t[i].Value);
                Rectangle r = new Rectangle(x, yCenter - 7, w, 14);
                using (GraphicsPath p = Theme.Round(r, 3))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(t[i].Value == ModState.Off ? 0 : 40, c)))
                using (Pen q = new Pen(Color.FromArgb(130, c))) { g.FillPath(b, p); g.DrawPath(q, p); }
                TextRenderer.DrawText(g, t[i].Key, Theme.Tag, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                x += w + 4;
            }
            g.SmoothingMode = SmoothingMode.Default;
        }

        static string ModTip(GameEntry g)
        {
            if (g.Mods.Count == 0) return g.Name;
            return g.Name + "\n" + string.Join("\n", g.Mods.Select(m => (m.Off ? "○ " : m.State == ModState.Problem ? "⚠ " : m.State == ModState.Update ? "↑ " : "● ") + I18n.T(m.Name) + (m.Version.Length > 0 ? " " + m.Version : "")).ToArray());
        }
    }
}
