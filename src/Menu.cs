// MFG Unlock Manager – Aussehen der Menüs: gleiche Farben, Schriften und Abstände wie das Hauptfenster
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    static class MenuStyle
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        internal const string HeadTag = "menu-head";
        static readonly Renderer renderer = new Renderer();

        // Überschrift einer Gruppe (nicht anklickbar)
        public static void Head(ToolStrip m, string text)
        {
            m.Items.Add(HeadItem(text));
        }
        public static ToolStripMenuItem HeadItem(string text)
        {
            ToolStripMenuItem h = new ToolStripMenuItem(text);
            h.Tag = HeadTag;
            h.Enabled = false;
            return h;
        }

        // Symbol aus der Windows-Symbolschrift (Windows 10/11); fehlt sie, bleibt der Eintrag ohne Symbol
        public static T Icon<T>(T item, string glyph, Color c) where T : ToolStripItem
        {
            using (Font f = new Font("Segoe MDL2 Assets", 12f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                if (f.Name != "Segoe MDL2 Assets") return item;
                Bitmap b = new Bitmap(16, 16);
                using (Graphics g = Graphics.FromImage(b))
                using (SolidBrush br = new SolidBrush(c))
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    sf.Alignment = sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(glyph, f, br, new RectangleF(0, 0, 16, 16), sf);
                }
                item.Image = b;
                item.ImageScaling = ToolStripItemImageScaling.None;
                item.Disposed += delegate { b.Dispose(); };
            }
            return item;
        }

        public static void Apply(ToolStripDropDown d)
        {
            d.Renderer = renderer;
            d.BackColor = Theme.Card;
            d.ForeColor = Theme.Text;
            d.Font = Theme.Body;
            ToolStripDropDownMenu menu = d as ToolStripDropDownMenu;
            foreach (ToolStripItem it in d.Items)
            {
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi == null) continue;
                bool head = (mi.Tag as string) == HeadTag;
                mi.Padding = head ? new Padding(0, 4, 0, 1) : new Padding(0, 4, 0, 4);
                if (mi.HasDropDownItems) Apply(mi.DropDown);
            }
            if (menu != null) { menu.ShowImageMargin = true; menu.ShowCheckMargin = false; }
            if (d.IsHandleCreated) RoundCorners(d);
            else d.HandleCreated += delegate { RoundCorners(d); };
        }

        // Windows 11: abgerundete Ecken und Rahmenfarbe; Windows 10 kennt das nicht und bleibt eckig
        static void RoundCorners(Control c)
        {
            try
            {
                int round = 3, border = Theme.Border.R | Theme.Border.G << 8 | Theme.Border.B << 16;
                DwmSetWindowAttribute(c.Handle, 33, ref round, 4);
                DwmSetWindowAttribute(c.Handle, 34, ref border, 4);
            }
            catch { }
        }

        class Renderer : ToolStripProfessionalRenderer
        {
            public Renderer() { RoundedEdges = false; }

            static bool IsHead(ToolStripItem i) { return (i.Tag as string) == HeadTag; }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Card); }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (IsHead(e.Item) || !e.Item.Enabled || !(e.Item.Selected || e.Item.Pressed)) return;
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Theme.Round(new Rectangle(4, 1, e.Item.Width - 9, e.Item.Height - 3), 5))
                using (SolidBrush b = new SolidBrush(Theme.Selection))
                using (Pen pen = new Pen(Color.FromArgb(110, Theme.Accent)))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                g.SmoothingMode = SmoothingMode.Default;
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 10, y, e.Item.Width - 11, y);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                Rectangle r = e.ArrowRectangle;
                int x = r.X + r.Width / 2 - 2, y = r.Y + r.Height / 2;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(e.Item.Selected ? Theme.Accent : Theme.Muted, 1.5f))
                    e.Graphics.DrawLines(p, new[] { new Point(x, y - 4), new Point(x + 4, y), new Point(x, y + 4) });
                e.Graphics.SmoothingMode = SmoothingMode.Default;
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle i = e.ImageRectangle;
                Rectangle r = new Rectangle(i.X + i.Width / 2 - 7, e.Item.Height / 2 - 7, 14, 14);
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Theme.Round(r, 4))
                using (SolidBrush b = new SolidBrush(e.Item.Enabled ? Theme.Accent : Theme.Gray)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Bg, 1.8f))
                    g.DrawLines(pen, new[] { new Point(r.X + 3, r.Y + 7), new Point(r.X + 6, r.Y + 10), new Point(r.X + 11, r.Y + 4) });
                g.SmoothingMode = SmoothingMode.Default;
            }

            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
            {
                if (e.Image == null) return;
                ToolStripMenuItem mi = e.Item as ToolStripMenuItem;
                if (mi != null && mi.Checked) return;   // dort steht schon der Haken
                if (e.Item.Enabled) e.Graphics.DrawImage(e.Image, e.ImageRectangle);
                else ControlPaint.DrawImageDisabled(e.Graphics, e.Image, e.ImageRectangle.X, e.ImageRectangle.Y, Theme.Card);
            }

            // Zusätze in Klammern treten zurück: „Live-Ansicht öffnen (aktualisiert sich jede Sekunde)“
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                const TextFormatFlags F = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                Rectangle r = e.TextRectangle;
                string s = e.Text ?? "";
                r = new Rectangle(r.X, 0, e.Item.Width - r.X, e.Item.Height);
                if (IsHead(e.Item))
                {
                    TextRenderer.DrawText(e.Graphics, s.ToUpperInvariant(), Theme.SmallBold, new Rectangle(12, 0, e.Item.Width - 12, e.Item.Height), Theme.Accent, F);
                    return;
                }
                Color c = e.Item.Enabled ? Theme.Text : Theme.Gray;
                int k = s.IndexOf(" (", StringComparison.Ordinal);
                string a = k > 0 ? s.Substring(0, k) : s;
                TextRenderer.DrawText(e.Graphics, a, e.TextFont, r, c, F);
                if (k <= 0) return;
                int w = TextRenderer.MeasureText(e.Graphics, a + " ", e.TextFont, Size.Empty, F).Width;
                TextRenderer.DrawText(e.Graphics, s.Substring(k + 1), e.TextFont, new Rectangle(r.X + w, r.Y, r.Width - w, r.Height), e.Item.Enabled ? Theme.Muted : Theme.Gray, F);
            }
        }
    }
}
