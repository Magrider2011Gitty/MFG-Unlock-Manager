// MFG Unlock Manager – Liste „Installierte Mods“ im Detailbereich
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    class ModsView : Control
    {
        const int RowH = 56, Pad = 8;
        List<ModItem> items = new List<ModItem>();
        List<ModWarning> warn = new List<ModWarning>();
        readonly List<KeyValuePair<Rectangle, ModItem>> hits = new List<KeyValuePair<Rectangle, ModItem>>();
        readonly ToolTip tip = new ToolTip();
        ModItem hot;
        int scroll, total;
        bool drag;
        string root;
        public bool Locked;                     // Spiel läuft: nichts umschalten
        public Action<ModItem, Point> Menu;     // Rechtsklick
        public Action<ModItem, bool> Toggle;    // Mod, gewünschter Zustand

        public ModsView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            tip.AutoPopDelay = 20000;
        }

        public void Show(GameEntry g)
        {
            string r = g == null ? null : g.Root;
            if (r != root) scroll = 0;
            root = r;
            items = g == null ? new List<ModItem>() : g.Mods;
            warn = g == null ? new List<ModWarning>() : g.ModWarnings;
            Locked = g != null && g.Running;
            Invalidate();
        }

        public static Color ColorOf(ModState s) { return s == ModState.Ok ? Theme.Accent : s == ModState.Update ? Theme.Amber : s == ModState.Problem ? Theme.Red : Theme.Gray; }
        static string StateText(ModState s) { return s == ModState.Ok ? "aktiv" : s == ModState.Update ? "Update verfügbar" : s == ModState.Problem ? "Problem" : "abgeschaltet"; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            hits.Clear();
            bool bar = total > Height;
            int w = Width - (bar ? 12 : 0), y = -scroll;
            const TextFormatFlags line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            const TextFormatFlags wrap = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            foreach (ModWarning x in warn)
            {
                string t = I18n.T(x.Text);
                int h = TextRenderer.MeasureText(g, t, Theme.Small, new Size(w - 40, 1000), wrap).Height + 12;
                Rectangle b = new Rectangle(0, y, w - 1, h);
                using (SolidBrush q = new SolidBrush(Color.FromArgb(52, 34, 34))) g.FillRectangle(q, b);
                using (SolidBrush q = new SolidBrush(Theme.Red)) g.FillRectangle(q, b.X, b.Y, 3, b.Height);
                TextRenderer.DrawText(g, "⚠", Theme.Symbol, new Rectangle(8, y + 4, 22, 20), Theme.Red, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, t, Theme.Small, new Rectangle(32, y + 6, w - 40, h - 8), Theme.Text, wrap);
                y += h + 6;
            }

            if (items.Count == 0)
                TextRenderer.DrawText(g, I18n.T("In diesem Spielordner liegen keine Mods, die das Tool erkennt."), Theme.Body, new Rectangle(4, y + 10, w - 8, 40), Theme.Muted, wrap);

            foreach (ModItem m in items)
            {
                Rectangle r = new Rectangle(0, y, w - 1, RowH - 4);
                if (r.Bottom > 0 && r.Top < Height)
                {
                    Color c = ColorOf(m.State);
                    using (SolidBrush q = new SolidBrush(m == hot ? Theme.Input : Theme.CardAlt)) g.FillRectangle(q, r);
                    using (SolidBrush q = new SolidBrush(c)) g.FillRectangle(q, r.X, r.Y, 3, r.Height);
                    int right = r.Right - 52;
                    string st = (m.Held ? "■ " : "") + I18n.T(StateText(m.State));
                    int sw = TextRenderer.MeasureText(g, st, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(g, st, Theme.SmallBold, new Rectangle(right - sw, r.Y + 3, sw + 2, 18), c, line);
                    string name = I18n.T(m.Name);
                    int nw = Math.Min(TextRenderer.MeasureText(g, name, Theme.Bold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 2, right - sw - 20);
                    TextRenderer.DrawText(g, name, Theme.Bold, new Rectangle(12, r.Y + 3, nw, 18), m.Off ? Theme.Muted : Theme.Text, line);
                    // Bausteine des Tools: freie Variante oder an NVIDIA gebunden
                    bool nvidia = m.Short == "MFG" || m.Short == "Feeder" || m.Short == "RenoDX" || m.Short == "Bridge";
                    if (m.Part && (nvidia || m.Short.StartsWith("ReShade") || m.Short == "Opti" || m.Short == "DXVK"))
                    {
                        string k = nvidia ? "NVIDIA" : I18n.T("FREI");
                        Color kc = m.Off ? Theme.Gray : nvidia ? Theme.Accent : Theme.Free;
                        int kw = TextRenderer.MeasureText(g, k, Theme.Tag, Size.Empty, TextFormatFlags.NoPadding).Width + 10;
                        if (12 + nw + 6 + kw < right - sw)
                        {
                            Rectangle kr = new Rectangle(12 + nw + 6, r.Y + 5, kw, 14);
                            using (Pen q = new Pen(kc)) g.DrawRectangle(q, kr);
                            TextRenderer.DrawText(g, k, Theme.Tag, kr, kc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                            nw += kw + 6;
                        }
                    }
                    if (m.Version.Length > 0) TextRenderer.DrawText(g, m.Version, Theme.Small, new Rectangle(12 + nw + 8, r.Y + 3, Math.Max(0, right - sw - 30 - nw), 18), Theme.Muted, line);
                    string info = I18n.T(m.Origin) + (m.Date > new DateTime(1990, 1, 1) ? "  ·  " + m.Date.ToString("dd.MM.yyyy") : "") + (m.Note.Length > 0 ? "  ·  " + I18n.T(m.Note) : "");
                    TextRenderer.DrawText(g, info, Theme.Small, new Rectangle(12, r.Y + 20, right - 14, 15), Theme.Muted, line);
                    if (m.Files.Count > 0) TextRenderer.DrawText(g, m.FileText, Theme.Small, new Rectangle(12, r.Y + 34, right - 14, 15), Theme.Gray, line);
                    DrawSwitch(g, new Rectangle(r.Right - 42, r.Y + (r.Height - 18) / 2, 34, 18), !m.Off, Mods.CanSwitch(m) && !Locked, Theme.Accent);
                }
                hits.Add(new KeyValuePair<Rectangle, ModItem>(r, m));
                y += RowH;
            }

            int sum = y + scroll;
            if (sum != total) { total = sum; Clamp(); Invalidate(); }
            if (bar)
            {
                Rectangle th = Thumb();
                using (SolidBrush q = new SolidBrush(Theme.Input)) g.FillRectangle(q, Width - 7, 0, 7, Height);
                using (SolidBrush q = new SolidBrush(Theme.Gray)) g.FillRectangle(q, th);
            }
        }

        internal static void DrawSwitch(Graphics g, Rectangle r, bool on, bool enabled, Color lit)
        {
            Color c = !enabled ? Theme.Border : on ? lit : Theme.Gray;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(r, r.Height / 2))
            using (SolidBrush b = new SolidBrush(on || !enabled ? c : Theme.Input))
            using (Pen q = new Pen(c)) { g.FillPath(b, p); g.DrawPath(q, p); }
            int d = r.Height - 6;
            using (SolidBrush b = new SolidBrush(!enabled ? Theme.Gray : on ? Theme.Bg : Theme.Muted)) g.FillEllipse(b, on ? r.Right - d - 3 : r.X + 3, r.Y + 3, d, d);
            g.SmoothingMode = SmoothingMode.Default;
        }

        Rectangle Thumb()
        {
            int h = Math.Max(24, Height * Height / Math.Max(1, total));
            return new Rectangle(Width - 7, (int)((long)(Height - h) * scroll / Math.Max(1, total - Height)), 7, h);
        }
        void Clamp() { scroll = Math.Max(0, Math.Min(scroll, total - Height)); }
        public void ScrollBy(int d) { scroll += d; Clamp(); Invalidate(); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Clamp(); }
        protected override void OnMouseWheel(MouseEventArgs e) { ScrollBy(-e.Delta / 120 * RowH); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Form f = FindForm(); if (f != null && Form.ActiveForm == f) Focus(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = null; Cursor = Cursors.Default; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); drag = false; }

        static bool OnSwitch(Rectangle row, Point p) { return row.Contains(p) && p.X >= row.Right - 48; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag) { DragTo(e.Y); return; }
            KeyValuePair<Rectangle, ModItem> h = hits.FirstOrDefault(x => x.Key.Contains(e.Location));
            Cursor = h.Value != null && OnSwitch(h.Key, e.Location) && Mods.CanSwitch(h.Value) && !Locked ? Cursors.Hand : Cursors.Default;
            if (h.Value == hot) return;
            hot = h.Value;
            tip.SetToolTip(this, hot == null ? null : I18n.T(hot.Name) + (hot.Version.Length > 0 ? " " + hot.Version : "") + "\n" + string.Join("\n", hot.Files.Select(f => Mods.Real(f)).ToArray())
                + (hot.Fixed != null ? "\n\n" + I18n.T(hot.Fixed) : hot.Files.Count > 0 ? "\n\n" + I18n.T("Schalter: benennt die Dateien um (Endung .mfgpause) – nichts wird gelöscht.") : "")
                + (Hold.Can(hot.Key) ? "\n" + I18n.T("Rechtsklick: Fassung festhalten oder zurückstellen.") : ""));
            Invalidate();
        }

        void DragTo(int my)
        {
            int h = Thumb().Height;
            scroll = (int)((long)(my - h / 2) * Math.Max(0, total - Height) / Math.Max(1, Height - h));
            Clamp(); Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Right)
            {
                KeyValuePair<Rectangle, ModItem> r = hits.FirstOrDefault(x => x.Key.Contains(e.Location));
                if (r.Value != null && Menu != null) Menu(r.Value, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (total > Height && e.X >= Width - 12) { drag = true; DragTo(e.Y); return; }
            KeyValuePair<Rectangle, ModItem> h = hits.FirstOrDefault(x => OnSwitch(x.Key, e.Location));
            if (h.Value != null && Toggle != null) Toggle(h.Value, h.Value.Off);
        }
    }
}
