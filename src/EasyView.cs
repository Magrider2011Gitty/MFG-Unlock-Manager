// MFG Unlock Manager – einfache Ansicht: große Schalter in zwei Gruppen (jede Grafikkarte / nur NVIDIA)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    class EasyView : Control
    {
        const int RowH = 62, OffH = 24;
        List<EasyItem> items = new List<EasyItem>();
        readonly List<KeyValuePair<Rectangle, EasyItem>> hits = new List<KeyValuePair<Rectangle, EasyItem>>();
        int scroll, total;
        string root;
        EasyItem hot, focus;
        public bool Locked;                 // Spiel läuft oder es wird gerade gearbeitet
        public string LockText = "", Hint = "";
        public Action<EasyItem> Toggle;

        public EasyView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            TabStop = true;
        }

        public void Show(string gameRoot, List<EasyItem> list)
        {
            if (gameRoot != root) { scroll = 0; focus = null; }
            root = gameRoot; items = list;
            string k = focus == null ? null : focus.Key;
            focus = items.FirstOrDefault(x => x.Key == k); hot = null;
            Invalidate();
        }

        const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        const TextFormatFlags Wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        static int Wide(Graphics g, string t, Font f) { return TextRenderer.MeasureText(g, t, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }

        int Chip(Graphics g, string t, Color c, int x, int y, bool full)
        {
            t = I18n.T(t);
            int w = Wide(g, t, Theme.Tag) + 12;
            Rectangle r = new Rectangle(x, y, w, 15);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(r, 4))
            using (SolidBrush b = new SolidBrush(full ? c : Color.FromArgb(40, c)))
            using (Pen q = new Pen(full ? c : Color.FromArgb(120, c))) { g.FillPath(b, p); g.DrawPath(q, p); }
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, t, Theme.Tag, r, full ? Color.Black : c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return w + 5;
        }

        int Group(Graphics g, bool free, int y, int w)
        {
            List<EasyItem> mine = items.Where(x => x.Free == free).ToList();
            if (mine.Count == 0) return y;
            Color c = free ? Theme.Free : Theme.Accent;
            string t = I18n.T(free ? "FREIE VARIANTE" : "NVIDIA-VARIANTE");
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, c))) g.FillRectangle(b, 0, y, w - 1, 24);
            using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, 0, y, 4, 24);
            TextRenderer.DrawText(g, t, Theme.Bold, new Rectangle(12, y, w - 12, 24), c, Line);
            int tw = Wide(g, t, Theme.Bold);
            TextRenderer.DrawText(g, I18n.T(free ? "ohne NVIDIA, läuft auf jeder Grafikkarte" : "braucht eine NVIDIA-Grafikkarte"), Theme.Small, new Rectangle(22 + tw, y, w - tw - 28, 24), Theme.Text, Line);
            y += 30;
            foreach (EasyItem i in mine.Where(x => x.Can || x.On)) { Row(g, i, c, y, w); y += RowH; }
            foreach (EasyItem i in mine.Where(x => !x.Can && !x.On))
            {
                string n = I18n.T(i.Name);
                int cw = Chip(g, free ? "FREI" : "NVIDIA", Theme.Gray, 12, y + 2, false) + 9;
                TextRenderer.DrawText(g, n, Theme.Body, new Rectangle(cw + 4, y, w - cw - 8, OffH - 4), Theme.Gray, Line);
                int nw = Wide(g, n, Theme.Body) + cw - 22;
                TextRenderer.DrawText(g, I18n.T("geht hier nicht: " + i.Why), Theme.Small, new Rectangle(26 + nw + 10, y, w - nw - 40, OffH - 4), Theme.Gray, Line);
                hits.Add(new KeyValuePair<Rectangle, EasyItem>(new Rectangle(0, y, w, OffH), i));
                y += OffH;
            }
            return y + 10;
        }

        void Row(Graphics g, EasyItem i, Color c, int y, int w)
        {
            Rectangle r = new Rectangle(0, y, w - 1, RowH - 6);
            bool can = i.Can && !Locked;
            using (GraphicsPath p = Theme.Round(r, 6))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(i.On ? Color.FromArgb(36, c) : i == hot && can ? Theme.Input : Theme.CardAlt)) g.FillPath(b, p);
                using (Pen q = new Pen(i == focus && Focused ? Theme.Text : i.On ? Color.FromArgb(170, c) : Theme.Border)) g.DrawPath(q, p);
                g.SmoothingMode = SmoothingMode.Default;
            }
            ModsView.DrawSwitch(g, new Rectangle(r.Right - 54, r.Y + 9, 42, 22), i.On, can, c);
            string st = I18n.En ? (i.On ? "on" : "off") : i.On ? "an" : "aus";
            TextRenderer.DrawText(g, st, Theme.Small, new Rectangle(r.Right - 54, r.Y + 34, 42, 15), i.On ? c : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y + 7, 3, r.Height - 14);
            int x = 12, right = r.Right - 64;
            x += Chip(g, i.Free ? "FREI" : "NVIDIA", c, x, r.Y + 8, true) + 3;
            string n = I18n.T(i.Name);
            TextRenderer.DrawText(g, n, Theme.Bold, new Rectangle(x, r.Y + 6, right - x, 18), Theme.Text, Line);
            x += Wide(g, n, Theme.Bold) + 10;
            if (i.Best) x += Chip(g, "EMPFOHLEN", Theme.Amber, x, r.Y + 8, true);
            if (i.Frames && i.Note.Length > 0 && i.Note.Length < 12) x += Chip(g, i.Note, c, x, r.Y + 8, false);
            // Rechts daneben: wer dahintersteckt und welche Karte es braucht
            string by = I18n.T(i.By) + " · " + I18n.T(i.Cards);
            if (Wide(g, by, Theme.Small) >= right - x) by = I18n.T(i.Cards);
            if (Wide(g, by, Theme.Small) < right - x) TextRenderer.DrawText(g, by, Theme.Small, new Rectangle(x, r.Y + 7, right - x, 17), Theme.Muted, Line | TextFormatFlags.Right);
            string what = I18n.T(i.On && i.Why != null ? "Läuft, wurde aber " + i.Why + ". Ausschalten bitte dort." : i.On && !i.Frames && i.Note.Length > 0 ? i.Note + "." : i.What);
            TextRenderer.DrawText(g, what, Theme.Small, new Rectangle(12, r.Y + 26, right - 12, 28), Theme.Muted, Wrap);
            hits.Add(new KeyValuePair<Rectangle, EasyItem>(r, i));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            hits.Clear();
            bool bar = total > Height;
            int w = Width - (bar ? 12 : 0), y = -scroll;
            if (items.Count > 0)
            {
                if (Locked && LockText.Length > 0)
                {
                    TextRenderer.DrawText(g, I18n.T(LockText), Theme.SmallBold, new Rectangle(2, y, w, 20), Theme.Amber, Line);
                    y += 24;
                }
                y = Group(g, true, y, w);
                y = Group(g, false, y, w);
                if (Hint.Length > 0)
                {
                    string t = I18n.T(Hint);
                    int h = TextRenderer.MeasureText(g, t, Theme.Small, new Size(w - 4, 1000), Wrap).Height + 4;
                    TextRenderer.DrawText(g, t, Theme.Small, new Rectangle(2, y, w - 4, h), Theme.Muted, Wrap);
                    y += h;
                }
            }
            int sum = y + scroll;
            if (sum != total) { total = sum; Clamp(); Invalidate(); }
            if (bar)
            {
                int h = Math.Max(24, Height * Height / Math.Max(1, total));
                using (SolidBrush q = new SolidBrush(Theme.Input)) g.FillRectangle(q, Width - 7, 0, 7, Height);
                using (SolidBrush q = new SolidBrush(Theme.Gray)) g.FillRectangle(q, Width - 7, (int)((long)(Height - h) * scroll / Math.Max(1, total - Height)), 7, h);
            }
        }

        void Clamp() { scroll = Math.Max(0, Math.Min(scroll, total - Height)); }
        bool Usable(EasyItem i) { return i != null && i.Can && !Locked; }
        void Fire(EasyItem i) { if (Usable(i) && Toggle != null) Toggle(i); }
        EasyItem At(Point p) { return hits.Where(h => h.Key.Contains(p)).Select(h => h.Value).FirstOrDefault(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); }
        protected override void OnMouseWheel(MouseEventArgs e) { scroll -= e.Delta / 120 * 50; Clamp(); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Form f = FindForm(); if (f != null && Form.ActiveForm == f) Focus(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; Cursor = Cursors.Default; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            EasyItem i = At(e.Location);
            Cursor = Usable(i) ? Cursors.Hand : Cursors.Default;
            if (i == hot) return;
            hot = i; Invalidate();
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) Fire(At(e.Location));
        }

        // Auch ohne Maus bedienbar: Pfeile wählen, Leertaste/Eingabe schaltet
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            List<EasyItem> u = hits.Select(h => h.Value).Where(x => x.Can).ToList();
            if (u.Count == 0) return;
            int at = u.IndexOf(focus);
            if (e.KeyCode == Keys.Down) focus = u[Math.Min(u.Count - 1, at + 1)];
            else if (e.KeyCode == Keys.Up) focus = u[Math.Max(0, at - 1)];
            else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Fire(focus); return; }
            else return;
            Rectangle r = hits.First(h => h.Value == focus).Key;
            if (r.Bottom > Height) scroll += r.Bottom - Height + 6; else if (r.Top < 0) scroll += r.Top - 6;
            Clamp(); Invalidate();
        }
    }
}
