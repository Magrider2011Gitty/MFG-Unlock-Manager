// MFG Unlock Manager – Oberfläche (dunkles Design, Live-Status)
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
    // ------------------------------------------------------------------ Farben
    // Kontrollkästchen in den Farben des Tools: Das von Windows zeichnet den Haken in der Textfarbe, also hell auf weiß.
    class DarkCheck : CheckBox
    {
        public DarkCheck()
        {
            SetStyle(ControlStyles.Opaque, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float k = g.DpiX / 96f;
            int s = (int)Math.Round(13 * k), y = (Height - s) / 2;
            Rectangle r = new Rectangle(0, y, s, s);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = !Checked ? Theme.Input : Enabled ? Theme.Accent : Theme.Gray;
            using (GraphicsPath p = Theme.Round(r, 2))
            using (SolidBrush b = new SolidBrush(fill))
            using (Pen q = new Pen(Checked ? fill : Enabled ? Theme.Muted : Theme.Gray))
            {
                g.FillPath(b, p);
                g.DrawPath(q, p);
            }
            if (Checked)
                using (Pen q = new Pen(Theme.Bg, 2f * k))
                    g.DrawLines(q, new[] { new PointF(3f * k, y + 6.5f * k), new PointF(5.6f * k, y + 9.2f * k), new PointF(10.2f * k, y + 3.8f * k) });
            Rectangle t = new Rectangle(s + (int)(4 * k), 0, Width - s - (int)(4 * k), Height);
            TextRenderer.DrawText(g, Text, Font, t, Enabled ? ForeColor : Theme.Gray, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, t, Theme.Text, Theme.Card);
        }
    }

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(18, 20, 24);
        public static readonly Color Card = Color.FromArgb(27, 30, 36);
        public static readonly Color CardAlt = Color.FromArgb(31, 34, 41);
        public static readonly Color Input = Color.FromArgb(38, 42, 50);
        public static readonly Color Border = Color.FromArgb(46, 50, 60);
        public static readonly Color Text = Color.FromArgb(232, 234, 237);
        public static readonly Color Muted = Color.FromArgb(146, 152, 163);
        public static readonly Color Accent = Color.FromArgb(118, 185, 0);   // NVIDIA-Grün
        public static readonly Color Selection = Color.FromArgb(40, 50, 32);
        public static readonly Color Teal = Color.FromArgb(70, 190, 160);
        // Freie Variante: überall dieses Blau, deutlich getrennt vom NVIDIA-Grün
        public static readonly Color Free = Color.FromArgb(64, 186, 255);
        public static readonly Color Amber = Color.FromArgb(240, 172, 46);
        public static readonly Color Red = Color.FromArgb(235, 87, 87);
        public static readonly Color Blue = Color.FromArgb(96, 155, 235);
        public static readonly Color Gray = Color.FromArgb(105, 111, 122);
        public static readonly Color Purple = Color.FromArgb(176, 128, 245);

        public static Font UI(float size, FontStyle st) { return new Font("Segoe UI", size, st); }
        public static readonly Font Body = UI(9f, FontStyle.Regular);
        public static readonly Font Bold = UI(9f, FontStyle.Bold);
        public static readonly Font Small = UI(8f, FontStyle.Regular);
        public static readonly Font SmallBold = UI(8f, FontStyle.Bold);
        public static readonly Font Tag = UI(7f, FontStyle.Bold);
        public static readonly Font Title = UI(15f, FontStyle.Bold);
        public static readonly Font Big = UI(11f, FontStyle.Bold);
        public static readonly Font ToastTitle = UI(15f, FontStyle.Bold);
        public static readonly Font Symbol = new Font("Segoe UI Symbol", 10f, FontStyle.Bold);

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = rad * 2;
            if (d > r.Height) d = r.Height;
            if (d > r.Width) d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Zeichnet eine abgerundete Status-Pille, gibt deren Breite zurück
        public static int Pill(Graphics g, string text, Color c, int x, int yCenter, bool dot, bool glow)
        {
            text = I18n.T(text);
            Size ts = TextRenderer.MeasureText(g, text, SmallBold, Size.Empty, TextFormatFlags.NoPadding);
            int w = ts.Width + 20 + (dot ? 12 : 0), h = 20;
            Rectangle r = new Rectangle(x, yCenter - h / 2, w, h);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, 10))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(40, c)))
            using (Pen pen = new Pen(Color.FromArgb(150, c)))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            int tx = r.X + 10;
            if (dot)
            {
                if (glow) using (SolidBrush gb = new SolidBrush(Color.FromArgb(70, c))) g.FillEllipse(gb, tx - 3, yCenter - 6, 12, 12);
                using (SolidBrush db = new SolidBrush(c)) g.FillEllipse(db, tx, yCenter - 3, 6, 6);
                tx += 12;
            }
            TextRenderer.DrawText(g, text, SmallBold, new Rectangle(tx, r.Y, ts.Width + 4, h), c, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            g.SmoothingMode = SmoothingMode.Default;
            return w;
        }
    }

    // ------------------------------------------------------------------ Status-Logik
    enum St { NoFg, Ready, Disabled, Incomplete, Installed, Starting, Error, Active }

    class StatusInfo
    {
        public St State;
        public string Short;
        public string Title;
        public string Detail;
        public Color Color;
        public List<EasyItem> Parts = new List<EasyItem>();   // einfache Ansicht: was eingeschaltet ist, frei oder NVIDIA

        public static StatusInfo Of(GameEntry g)
        {
            StatusInfo s = new StatusInfo();
            if (g == null) { s.State = St.NoFg; s.Short = ""; s.Title = "KEIN SPIEL AUSGEWÄHLT"; s.Detail = "Wähle links ein Spiel aus."; s.Color = Theme.Gray; return s; }

            if (g.AltFg.Length > 0 && !g.AddonInstalled)
            {
                if (g.AltFg == "anr" && g.AnrSeen < 0 && !g.Running)
                {
                    s.State = St.Installed; s.Short = "ANR nicht geladen"; s.Title = "ANR WURDE IM LETZTEN LAUF NICHT GELADEN"; s.Color = Theme.Amber;
                    s.Detail = "Im Spiel lief die Frame Generation von NVIDIA oder keine. War DLSS Frame Generation im Spiel an? Wenn ja, zeigt „Diagnose“ den Grund."; return s;
                }
                s.State = g.Running ? St.Starting : St.Installed; s.Short = g.AltFg == "anr" && g.OnlyTwo ? "ANR-FG · 2x" : AltFgRule.Label(g.AltFg); s.Title = "FRAME GENERATION OHNE MFG-ADDON · " + (g.AltFg == "fsr" ? "FSR" : g.AltFg == "xess" ? "XESS" : g.AltFg == "anr" ? "ANR" : "DLSS 2X");
                s.Detail = g.AltFg == "dlss" ? "Das Addon ist pausiert, das Spiel nutzt seine eigene DLSS Frame Generation (2x)." : g.AltFg == "anr" ? "Apex Neural Rendering rechnet die Zwischenbilder, das MFG-Addon ist pausiert. DLSS Frame Generation im Spiel einschalten." + (g.OnlyTwo ? " Dieses Spiel kann nur 2x." : "") + (g.AnrSeen > 0 ? " Im letzten Lauf wurde ANR geladen." : "") : "OptiScaler rechnet die Zwischenbilder, das MFG-Addon ist pausiert. Einfg öffnet im Spiel das OptiScaler-Menü.";
                s.Color = g.AltFg == "dlss" ? Theme.Accent : Theme.Free; return s;
            }
            if (!g.AddonInstalled)
            {
                if (!g.HasFg) { s.State = St.NoFg; s.Short = "Kein DLSS-FG"; s.Title = "KEIN DLSS FRAME GENERATION"; s.Detail = "Das Spiel bringt keine nvngx_dlssg.dll mit – MFG ist hier nicht möglich."; s.Color = Theme.Gray; }
                else { s.State = St.Ready; s.Short = "Bereit"; s.Title = "BEREIT ZUR INSTALLATION"; s.Detail = "DLSS Frame Generation gefunden – MFG ist noch nicht installiert."; s.Color = Theme.Blue; }
                return s;
            }
            if (!g.IniEnabled) { s.State = St.Disabled; s.Short = "Deaktiviert"; s.Title = "INSTALLIERT, ABER DEAKTIVIERT"; s.Detail = "In der ReShade.ini ist das Addon ausgeschaltet („Addon aktiv“)."; s.Color = Theme.Gray; return s; }
            if (!g.HasReShade || !g.DllOk || g.WrongProxy != null)
            {
                s.State = St.Incomplete; s.Short = g.WrongProxy != null ? "ReShade nicht geladen" : "Unvollständig"; s.Title = g.WrongProxy != null ? "RESHADE WIRD NICHT GELADEN" : "UNVOLLSTÄNDIG";
                s.Detail = g.WrongProxy != null ? "ReShade liegt als " + g.WrongProxy + " im Spielordner – dieses Spiel nutzt aber DirectX 12/Vulkan und lädt diese Datei nie. Lösung: „Proxy korrigieren“."
                    : !g.HasReShade ? "ReShade (mit Add-on-Support) fehlt neben der Spiel-EXE." : "nvngx_dlssg.dll ist älter als 310 – „↑ Aktualisieren“ bzw. „Installieren“ setzt die im Tool hinterlegte neue DLL ein.";
                s.Color = Theme.Amber; return s;
            }
            if (g.Running)
            {
                switch (g.LoadState)
                {
                    case 1: s.State = St.Active; s.Short = "MFG AKTIV · " + g.MultText; s.Title = "MFG AKTIV · " + g.MultText.ToUpperInvariant(); s.Detail = "Spiel läuft – ReShade hat das MFG-Addon geladen. Multiplikator im Spiel bzw. ReShade-Menü (Pos1) wählen."; s.Color = Theme.Accent; break;
                    case -1: s.State = St.Error; s.Short = "Läuft · Addon-Fehler"; s.Title = "SPIEL LÄUFT · ADDON-FEHLER"; s.Detail = "ReShade konnte das Addon nicht laden. Details in ReShade.log im Spielordner. Ersatz: Rechtsklick auf „Diagnose“ › „Frame Generation ohne MFG-Addon“."; s.Color = Theme.Red; break;
                    case -2: s.State = St.Error; s.Short = "Läuft · ohne ReShade"; s.Title = "SPIEL LÄUFT · RESHADE NICHT GELADEN"; s.Detail = "ReShade wurde beim Start nicht geladen (falsche DLL-Art/API oder Anti-Cheat?)."; s.Color = Theme.Red; break;
                    default: s.State = St.Starting; s.Short = "Läuft · wird geprüft"; s.Title = "SPIEL LÄUFT · WIRD GEPRÜFT …"; s.Detail = "Warte auf ReShade.log …"; s.Color = Theme.Amber; break;
                }
                return s;
            }
            s.State = St.Installed;
            if (g.ConflictWarning != null)
            {
                s.Short = "Installiert · Warnung"; s.Title = "INSTALLIERT · MÖGLICHER KONFLIKT";
                s.Detail = g.ConflictWarning; s.Color = Theme.Amber;
                return s;
            }
            s.Short = "Installiert · " + g.MultText; s.Title = "INSTALLIERT · " + g.MultText.ToUpperInvariant();
            s.Detail = "Alles bereit. Wird aktiv, sobald du das Spiel startest und Frame Generation einschaltest."; s.Color = Theme.Teal;
            return s;
        }
    }

    static class FeederStatus
    {
        public static StatusInfo Of(GameEntry g)
        {
            if (g == null) return StatusInfo.Of(null);
            StatusInfo s = new StatusInfo();
            if (!g.Analyzed) { s.State = St.NoFg; s.Short = "wird analysiert …"; s.Title = "WIRD ANALYSIERT …"; s.Detail = "Grafik-API und Bausteine werden geprüft."; s.Color = Theme.Gray; return s; }
            if (Legacy.NeedsDgVoodoo(g) && !g.Is32 && !g.FeedPresent) { s.State = St.Ready; s.Short = "64-Bit-DX9 · über DXVK"; s.Title = "BEREIT FÜR DLSS 5 (DIRECTX 9, 64-BIT)"; s.Detail = "DXVK übersetzt DirectX 9 nach Vulkan, dort arbeiten ReShade und der Feeder. „DLSS 5 einrichten“ legt alles automatisch an. Neu und noch wenig erprobt."; s.Color = Theme.Blue; return s; }
            if (g.Is32 && !g.FeedPresent)
            {
                bool dgv = Legacy.NeedsDgVoodoo(g);
                s.State = St.Ready; s.Short = dgv ? "32-Bit · " + g.Api + (g.DgvWay ? " · dgVoodoo2 + Helfer" : " · DXVK + Helfer") : "32-Bit · Feeder mit Helfer";
                s.Title = "BEREIT FÜR DLSS 5 (32-BIT)";
                s.Detail = (dgv ? (g.DgvWay ? "dgVoodoo2 übersetzt " + g.Api + " nach Direct3D 11, " : "DXVK übersetzt " + g.Api + " nach Vulkan, ") : "") + "der Feeder läuft im Spiel, DLSS 5 im 64-Bit-Helfer (host64). „DLSS 5 einrichten“ legt alles automatisch an.";
                s.Color = Theme.Blue;
                return s;
            }
            if (MainForm.DirectRdx(g))
            {
                bool rdx = RenoDX.Present(g);
                s.State = rdx ? St.Installed : St.Ready;
                s.Short = rdx ? "RenoDX DLSS5 eingerichtet" : "Hat DLSS · RenoDX direkt";
                s.Title = rdx ? "DLSS 5 ÜBER RENODX EINGERICHTET" : "BEREIT FÜR DLSS 5 ÜBER RENODX";
                s.Detail = rdx ? "Spiel starten, DLSS im Spiel einschalten – F6 schaltet DLSS 5, Pos1 öffnet ReShade."
                    : "Das Spiel bringt DLSS (Super Resolution) mit – DLSS 5 geht hier ohne Feeder direkt über RenoDX DLSS5. „DLSS 5 einrichten (RenoDX)“ installiert bei Bedarf auch ReShade.";
                s.Color = rdx ? Theme.Teal : Theme.Blue;
                if (g.Running && g.NrState == 1) { s.State = St.Active; s.Short = "DLSS 5 AKTIV (RenoDX)"; s.Title = "DLSS 5 AKTIV · RENODX"; s.Color = Theme.Accent; }
                return s;
            }
            if (!g.FeedPresent) { s.State = St.Ready; s.Short = "Bereit für Feeder"; s.Title = "BEREIT FÜR DLSS 5 PER FEEDER"; s.Detail = "Kein DLSS im Spiel – der Feeder baut eine DLSS-Anfrage aus ReShade-Tiefe und Bewegungsvektoren. „DLSS 5 einrichten“ erledigt den Rest."; s.Color = Theme.Blue; return s; }
            List<string> miss = new List<string>();
            if (!g.HasReShade) miss.Add("ReShade");
            if (g.Is32 && g.ExeDir != null)
            {
                string h = Path.Combine(g.ExeDir, "host64");
                if (!File.Exists(Path.Combine(h, Legacy.HostExe))) miss.Add("host64-Helfer");
                if (!Directory.Exists(h) || Directory.GetFiles(h, "*.addon64").Length == 0) miss.Add("Consumer (host64)");
                if (!File.Exists(Path.Combine(h, "nvngx_dlssnr.dll"))) miss.Add("nvngx_dlssnr (host64)");
                if (!File.Exists(Path.Combine(h, "nvngx_dlss.dll"))) miss.Add("nvngx_dlss (host64)");
                if (Legacy.NeedsDgVoodoo(g) && !Legacy.HasDgVoodoo(g.ExeDir)) miss.Add(g.DgvWay ? "dgVoodoo2" : "DXVK");
            }
            else
            {
                if (g.Consumer == null) miss.Add("Consumer");
                if (!g.HasDlssnr) miss.Add("nvngx_dlssnr");
                if (!g.HasDlssBeside) miss.Add("nvngx_dlss");
                if (Legacy.NeedsDgVoodoo(g) && !Legacy.HasDgVoodoo(g.ExeDir)) miss.Add("DXVK");
            }
            if (miss.Count > 0) { s.State = St.Incomplete; s.Short = "Feeder · fehlt: " + string.Join(", ", miss.ToArray()); s.Title = "FEEDER UNVOLLSTÄNDIG"; s.Detail = "Es fehlt noch: " + string.Join(", ", miss.ToArray()) + "."; s.Color = Theme.Amber; return s; }
            if (g.Running)
            {
                if (g.NrState == 1) { s.State = St.Active; s.Short = "DLSS 5 AKTIV (Feeder)"; s.Title = "DLSS 5 AKTIV · FEEDER"; s.Detail = "Neural Rendering läuft über den Feeder. " + g.NrHotkey + " schaltet."; s.Color = Theme.Accent; }
                else if (g.NrState == 0 && g.NrEvalOk) { s.State = St.Starting; s.Short = "DLSS 5 aus (Feeder)"; s.Title = "SPIEL LÄUFT · DLSS 5 AUS"; s.Detail = g.NrHotkey + " schaltet DLSS 5 wieder ein."; s.Color = Theme.Amber; }
                else if (MainForm.FeedCompiling(g)) { s.State = St.Starting; s.Short = "Effekt wird übersetzt …"; s.Title = "EFFEKT WIRD ÜBERSETZT – DLSS 5 LÄUFT NOCH NICHT"; s.Detail = "ReShade übersetzt DLSS5_Feed.fx seit " + Math.Max(0, (int)(DateTime.Now - g.RunStart).TotalMinutes) + " min. Das passiert nur beim ersten Mal; Spiel so lange offen lassen."; s.Color = Theme.Amber; }
                else { s.State = St.Starting; s.Short = "Läuft · wartet auf DLSS 5"; s.Title = "SPIEL LÄUFT · WARTET AUF DLSS 5"; s.Detail = "Im ReShade-Menü (Pos1) erst den Bewegungsvektor-Effekt, darunter „DLSS 5 Feed“ aktivieren."; s.Color = Theme.Amber; }
                return s;
            }
            s.State = St.Installed;
            s.Short = g.MvProvider != null ? "Feeder eingerichtet" : "Feeder · Bewegungsvektoren fehlen";
            s.Title = "FEEDER EINGERICHTET";
            s.Detail = g.MvProvider != null
                ? (g.FeedToggle != null ? "Spiel starten – " + g.FeedToggle + " schaltet DLSS 5 an/aus." : "Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“ › „Empfohlen einstellen“.")
                : "Noch ein Bewegungsvektor-Effekt nötig (empfohlen LumeniteFX). Danach im ReShade-Menü darunter „DLSS 5 Feed“ aktivieren.";
            s.Color = g.MvProvider != null ? Theme.Teal : Theme.Amber;
            bool inGame;
            if (FeedPanel.HostMode(g)) { FeedPanel.Describe(g, out inGame); if (!inGame) s.Detail += " Tipp: „Panel im Spiel“ blendet das DLSS-5-Panel per Taste direkt im Spiel ein statt im Extra-Fenster."; }
            return s;
        }
    }

    // ------------------------------------------------------------------ Windows-API
    static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        public static string ForegroundProcessPath()
        {
            try
            {
                uint pid;
                GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                if (pid == 0) return null;
                IntPtr h = OpenProcess(0x1000, false, (int)pid);
                if (h == IntPtr.Zero) return null;
                try
                {
                    StringBuilder sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
                }
                finally { CloseHandle(h); }
            }
            catch { return null; }
        }
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // Pfad (klein geschrieben) -> Startzeit aller laufenden Prozesse
        public static Dictionary<string, DateTime> RunningProcesses()
        {
            Dictionary<string, DateTime> r = new Dictionary<string, DateTime>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    IntPtr h = OpenProcess(0x1000, false, p.Id); // PROCESS_QUERY_LIMITED_INFORMATION
                    if (h == IntPtr.Zero) continue;
                    try
                    {
                        StringBuilder sb = new StringBuilder(1024);
                        int size = sb.Capacity;
                        if (QueryFullProcessImageName(h, 0, sb, ref size))
                        {
                            long c, e, k, u;
                            DateTime start = GetProcessTimes(h, out c, out e, out k, out u) ? DateTime.FromFileTime(c) : DateTime.Now;
                            r[sb.ToString().ToLowerInvariant()] = start;
                        }
                    }
                    finally { CloseHandle(h); }
                }
                catch { }
                finally { p.Dispose(); }
            }
            return r;
        }

        public static void DarkTitle(IntPtr hwnd)
        {
            try { int on = 1; if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4); } catch { }
        }
        public static void DarkScrollbars(Control c)
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
        public static void CueBanner(TextBox t, string text)
        {
            try { SendMessage(t.Handle, 0x1501, (IntPtr)1, text); } catch { }
        }
    }

    // ------------------------------------------------------------------ Eigene Steuerelemente
    class Card : Panel
    {
        public string Caption;
        public Color Accent = Color.Empty;
        public Card(string caption)
        {
            Caption = caption;
            BackColor = Theme.Card;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (!string.IsNullOrEmpty(Caption))
            {
                if (Accent != Color.Empty) using (SolidBrush ab = new SolidBrush(Accent)) e.Graphics.FillRectangle(ab, 0, 0, 4, Height);
                TextRenderer.DrawText(e.Graphics, I18n.T(Caption).ToUpperInvariant(), Accent != Color.Empty ? Theme.Bold : Theme.SmallBold, new Point(16, 9), Accent != Color.Empty ? Accent : Theme.Muted);
            }
        }
    }

    class Badge : Control
    {
        public StatusInfo Info;
        public bool Pulse;
        public Badge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (Info == null) return;
            Color c = Info.Color;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(r, 8))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(34, c)))
            using (Pen pen = new Pen(Color.FromArgb(170, c), 1.5f))
            {
                g.FillPath(b, p);
                g.DrawPath(pen, p);
            }
            int cy = Height / 2;
            bool live = Info.State == St.Active || Info.State == St.Starting || Info.State == St.Error;
            if (live && Pulse) using (SolidBrush gb = new SolidBrush(Color.FromArgb(60, c))) g.FillEllipse(gb, 10, cy - 11, 22, 22);
            using (SolidBrush db = new SolidBrush(c)) g.FillEllipse(db, 16, cy - 5, 10, 10);
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, I18n.T(Info.Title), Theme.Big, new Rectangle(38, 6, Width - 46, 22), c, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, I18n.T(Info.Detail), Theme.Small, new Rectangle(38, 28, Width - 46, Height - 30), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    // Kleine Einblendung über dem Spiel: oben links, klick-durchlässig, verschwindet nach ein paar Sekunden
    class Toast : Form
    {
        string title = "", sub = "";
        Color color = Theme.Accent;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        DateTime shown;
        public int HoldMs = 3000;
        public string Corner = "tl";

        public Toast()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(18, 20, 24);
            Size = new Size(260, 62);
            Opacity = 0;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            timer.Interval = 30;
            timer.Tick += delegate { Step(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // LAYERED | TRANSPARENT (klick-durchlässig) | TOOLWINDOW | NOACTIVATE | TOPMOST
                cp.ExStyle |= 0x00080000 | 0x00000020 | 0x00000080 | 0x08000000 | 0x00000008;
                return cp;
            }
        }

        public void Pop(string t, string s, Color c)
        {
            title = I18n.T(t); sub = I18n.T(s ?? ""); color = c;
            using (Graphics g = CreateGraphics())
            {
                int w1 = TextRenderer.MeasureText(g, title, Theme.ToastTitle).Width;
                int w2 = sub.Length > 0 ? TextRenderer.MeasureText(g, sub, Theme.Small).Width : 0;
                Width = Math.Max(190, Math.Max(w1, w2) + 58);
            }
            Height = sub.Length > 0 ? 62 : 46;
            using (GraphicsPath p = Theme.Round(new Rectangle(0, 0, Width, Height), 12)) Region = new Region(p);
            Screen sc = Screen.FromHandle(Native.GetForegroundWindow());
            Rectangle b = sc.Bounds;
            int m = 28;
            int x = Corner.EndsWith("r") ? b.Right - Width - m : b.Left + m;
            int y = Corner.StartsWith("b") ? b.Bottom - Height - m - 48 : b.Top + m;
            if (!Visible) { Opacity = 0; Show(); }
            Native.SetWindowPos(Handle, new IntPtr(-1), x, y, Width, Height, 0x0010 | 0x0040); // HWND_TOPMOST, NOACTIVATE | SHOWWINDOW
            shown = DateTime.Now;
            timer.Start();
            Invalidate();
        }

        void Step()
        {
            double ms = (DateTime.Now - shown).TotalMilliseconds;
            if (ms < 180) Opacity = Math.Min(0.94, ms / 180.0 * 0.94);
            else if (ms < 180 + HoldMs) Opacity = 0.94;
            else
            {
                double o = 0.94 - (ms - 180 - HoldMs) / 500.0 * 0.94;
                if (o <= 0) { timer.Stop(); Opacity = 0; Hide(); return; }
                Opacity = o;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Color.FromArgb(170, color), 2f))
            using (GraphicsPath p = Theme.Round(new Rectangle(1, 1, Width - 3, Height - 3), 11))
                g.DrawPath(pen, p);
            using (SolidBrush gl = new SolidBrush(Color.FromArgb(60, color))) g.FillEllipse(gl, 12, Height / 2 - 10, 20, 20);
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, 17, Height / 2 - 5, 10, 10);
            g.SmoothingMode = SmoothingMode.Default;
            TextRenderer.DrawText(g, title, Theme.ToastTitle, new Point(40, sub.Length > 0 ? 7 : 10), color);
            if (sub.Length > 0) TextRenderer.DrawText(g, sub, Theme.Small, new Point(41, 37), Theme.Text);
        }
    }

    class DarkListView : ListView
    {
        public DarkListView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;
        }
    }

    class FlatBtn : Button
    {
        public FlatBtn(string text, Color back, Color fore)
        {
            Text = text;
            FlatStyle = FlatStyle.Flat;
            BackColor = back;
            ForeColor = fore;
            FlatAppearance.BorderColor = back == Theme.Input ? Theme.Border : back;
            FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.25f);
            FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.1f);
            Cursor = Cursors.Hand;
            UseVisualStyleBackColor = false;
        }
    }

    // ------------------------------------------------------------------ Hauptfenster
    partial class MainForm : Form
    {
        readonly Settings settings = new Settings();
        List<GameEntry> games = new List<GameEntry>();
        bool scanning, pulse;
        volatile bool closing;
        string gpuText = "GPU wird erkannt …", scanText = "";
        int cntFg, cntInstalled, cntActive, cntUpd, cntNr;
        Toast toast;
        Button btnOverlay;
        DateTime lastCheck = DateTime.MinValue;
        readonly HashSet<string> newComps = new HashSet<string>();
        class LogTail { public string Path; public long Pos; public string Rest = ""; public bool Catchup = true; }
        readonly Dictionary<string, LogTail> tails = new Dictionary<string, LogTail>(StringComparer.OrdinalIgnoreCase);
        const int HotkeyId = 0xB006;
        bool checking;
        string addonPath = "", dllPath = "";

        Panel header;
        DarkListView lv;
        ComboBox cmbView;
        bool analyzing;
        int ViewMode { get { return easy ? 2 : cmbView == null ? 0 : Math.Min(cmbView.SelectedIndex, 2); } }
        TextBox txtFilter, txtLog;
        Label lblLast;
        Button btnScan, btnInstall, btnIni, btnUninstall, btnRsGame, btnGameUpd;
        Label lblTitle, lblSub, lblExe;
        Badge badge;
        Label[] ckIcon = new Label[8], ckText = new Label[8];
        Button btnRoute;
        ComboBox cmbRoute;
        Label fFeedIcon, fFeedInfo, fBridgeIcon, fBridgeInfo, fRdxIcon, fRdxInfo;
        ComboBox cmbEngine, cmbRdxPin;
        bool engineLock;
        Button btnUpdateAll, btnCheck, btnPreview, btnDiag, btnOpti;
        CheckBox chkAutoUpd, chkRsGames;
        ComboBox cmbChannel, cmbProxy;
        Label fOptiIcon, fOptiInfo, fRsIcon;
        Button btnPause;
        CheckBox chkReplaceDll;
        ToolTip tip = new ToolTip();
        Label fAddonIcon, fAddonInfo, fDllIcon, fDllInfo, fRsInfo;
        ComboBox cmbMax, cmbForce;
        CheckBox chkEnabled, chkFlip, chkTemporal, chkCeiling, chkOta;

        System.Windows.Forms.Timer watchTimer, pulseTimer;
        DateTime watchStart;
        string watchKind;
        int watchTicks;

        static string CacheDir { get { return Path.Combine(Settings.Dir, "downloads"); } }

        public MainForm()
        {
            settings.Load();
            Mirror.Init(settings, Log);
            string lang = settings.Get("lang");
            if (lang.Length == 0) lang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";
            I18n.En = lang == "en";
            Text = "MFG Unlock Manager " + Program.AppVersion + (Util.IsAdmin() ? "  [Administrator]" : "");
            Font = Theme.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1200, 800);
            BuildUi();

            if (File.Exists(settings.Get("addon"))) addonPath = settings.Get("addon");
            if (File.Exists(settings.Get("dll"))) dllPath = settings.Get("dll");
            int vw;
            cmbView.SelectedIndex = int.TryParse(settings.Get("view"), out vw) && vw >= 0 && vw <= 3 ? vw : (settings.Get("onlyFg") == "0" ? 2 : 0);
            chkAutoUpd.Checked = settings.Get("autoUpdate") != "0";
            chkRsGames.Checked = settings.Get("rsGames") == "1";
            UpdateFiles();
            InitLayout();
            ApplyEasy();
            UpdateDetail();
            ApplyLanguage();

            watchTimer = new System.Windows.Forms.Timer();
            watchTimer.Interval = 1000;
            watchTimer.Tick += WatchTick;

            pulseTimer = new System.Windows.Forms.Timer();
            pulseTimer.Interval = 650;
            pulseTimer.Tick += delegate
            {
                if (cntActive == 0 && (badge.Info == null || badge.Info.State != St.Starting)) { if (pulse) { pulse = false; badge.Pulse = false; badge.Invalidate(); } return; }
                pulse = !pulse; badge.Pulse = pulse; badge.Invalidate(); header.Invalidate(); InvalidateActiveRows();
            };
            pulseTimer.Start();

            Shown += delegate
            {
                Log("Achtung: Nicht in Online-Spielen mit Anti-Cheat verwenden – Bann-Risiko.");
                new Thread(CheckGpu) { IsBackground = true }.Start();
                new Thread(MonitorLoop) { IsBackground = true }.Start();
                new Thread(KeyWatchLoop) { IsBackground = true }.Start();
                StartScan();
                if (chkAutoUpd.Checked) CheckUpdates();
                else
                {
                    if (!File.Exists(dllPath)) OnDllDownload(null, null);
                    if (!File.Exists(settings.Get("rs.dll")) || !File.Exists(settings.Get("rs.dll32")))
                        RunBg("ReShade-Download", delegate { Components.UpdateReShade(settings, Log); Ui(delegate { UpdateFiles(); }); }, null);
                }
            };
            FormClosing += delegate { closing = true; settings.Save(); try { Native.UnregisterHotKey(Handle, HotkeyId); } catch { } };
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId) ShowStatusToast(true);
            base.WndProc(ref m);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            CleanupOldExe();
            if (settings.Get("upd.repo").Length == 0 && settings.Get("upd.off") != "1") { settings.Set("upd.repo", Program.DefaultRepo); settings.Save(); }
            StartupUpdateCheck();
            WeeklySafe();
            // Status-Hotkey (Standard Strg+Umschalt+F6) blendet den aktuellen Status im Spiel ein
            RegisterStatusKey();
            Native.DarkTitle(Handle);
        }

        // ================================================================ Aufbau
        Label Lbl(Control parent, string text, int x, int y, int w, int h, Font f, Color c)
        {
            Label l = new Label();
            l.Text = text; l.Location = new Point(x, y); l.Size = new Size(w, h);
            l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent;
            l.TextAlign = ContentAlignment.MiddleLeft; l.AutoEllipsis = true;
            parent.Controls.Add(l);
            return l;
        }
        Button Btn(Control parent, string text, int x, int y, int w, int h, EventHandler click, Color back, Color fore)
        {
            FlatBtn b = new FlatBtn(text, back, fore);
            b.Location = new Point(x, y); b.Size = new Size(w, h);
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }
        Button Sec(Control parent, string text, int x, int y, int w, int h, EventHandler click)
        {
            return Btn(parent, text, x, y, w, h, click, Theme.Input, Theme.Text);
        }
        CheckBox Chk(Control parent, string text, int x, int y, int w, bool on)
        {
            CheckBox c = new DarkCheck();
            c.Text = text; c.Location = new Point(x, y); c.Size = new Size(w, 22); c.Checked = on;
            c.ForeColor = Theme.Text; c.BackColor = Color.Transparent;
            parent.Controls.Add(c);
            return c;
        }
        ComboBox Combo(Control parent, int x, int y, int w, object[] items, int sel)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList; c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Theme.Input; c.ForeColor = Theme.Text;
            c.Location = new Point(x, y); c.Size = new Size(w, 24);
            c.Items.AddRange(items); c.SelectedIndex = sel;
            parent.Controls.Add(c);
            return c;
        }

        // Kennzeichnung der Bausteine: an NVIDIA gebunden oder auf jeder Karte nutzbar
        void CardTag(int y, bool nvidia)
        {
            Label l = Lbl(files, nvidia ? "NVIDIA" : "FREI", 148, y, 56, 26, Theme.Tag, nvidia ? Theme.Accent : Theme.Free);
            SetTip(l, nvidia ? "Nur mit NVIDIA-Grafikkarte nutzbar." : "Freie Variante: läuft auf jeder Grafikkarte, auch von AMD und Intel.");
        }

        void BuildUi()
        {
            // --- Kopfzeile
            header = new Panel();
            header.Location = new Point(0, 0); header.Size = new Size(1200, 70);
            header.BackColor = Theme.Card;
            header.Paint += PaintHeader;
            typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(header, true, null);
            Controls.Add(header);
            header.MouseMove += delegate (object s, MouseEventArgs e)
            {
                bool over = verRect.Contains(e.Location);
                if (over == (header.Cursor == Cursors.Hand)) return;
                header.Cursor = over ? Cursors.Hand : Cursors.Default;
                tip.SetToolTip(header, over ? I18n.T(toolUpdate != null ? "Neue Tool-Version – klicken zum Herunterladen und Neustarten." : "Installierte Tool-Version – klicken, um nach einer neuen zu suchen.") : null);
            };
            header.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && verRect.Contains(e.Location)) RunBg("Tool-Update", delegate { CheckSelfUpdate(true); }, null);
            };
            btnLang = Btn(header, "Sprache: DE", 262, 13, 96, 22, OnLang, Theme.Input, Theme.Text);
            btnLang.Font = Theme.Small;
            SetTip(btnLang, "Deutsch / English");
            btnSafe = Btn(header, "Sicherung", 364, 13, 82, 22, OnSafe, Theme.Input, Theme.Text);
            btnSafe.Font = Theme.Small;
            SetTip(btnSafe, "Sichert Tool, Bausteine und eingerichtete Spiele auf NAS oder zweite Platte.\nWiederherstellen geht auch ohne Internet.");
            PlaceVersion();

            // --- Werkzeugleiste über der Liste
            btnScan = Sec(this, "⟳  Scannen", 16, 82, 110, 28, delegate { StartScan(true); });
            SetTip(btnScan, "Durchsucht alle Spielordner vollständig neu.\nBeim Programmstart werden unveränderte Spiele aus dem Scan-Cache übernommen – das geht deutlich schneller.");
            Sec(this, "+  Ordner", 132, 82, 90, 28, OnAddFolder);
            btnUpdateAll = Btn(this, "↑  Alle aktualisieren", 228, 82, 165, 28, OnUpdateAll, Theme.Input, Theme.Amber);
            btnUpdateAll.FlatAppearance.BorderColor = Color.FromArgb(140, Theme.Amber);
            SetTip(btnUpdateAll, "Bringt alle Spiele, in denen dieses Tool etwas installiert hat, auf die neuesten Komponenten – Einstellungen und Backups bleiben erhalten.");
            cmbView = Combo(this, 401, 85, 122, new object[] { "Ansicht: MFG", "Ansicht: Feeder", "Ansicht: Alle", "Ansicht: Mit Mods" }, 0);
            cmbView.DropDownWidth = 150;
            cmbView.SelectedIndexChanged += delegate { OnViewChanged(); };
            SetTip(cmbView, "MFG = Spiele mit DLSS Frame Generation\nFeeder = alle Spiele ohne Frame Generation – ohne DLSS bekommen sie DLSS 5 über den Feeder, mit DLSS direkt über RenoDX\nAlle = jedes gefundene Spiel\nMit Mods = nur Spiele, in denen Mods liegen\n\nFehlt ein Spiel (z. B. ohne Launcher installiert)? „+ Ordner“ › Ordner mit mehreren Spielen.");
            txtFilter = new TextBox();
            txtFilter.Location = new Point(505, 85); txtFilter.Size = new Size(104, 22);
            btnOverlay = Btn(this, "◉ Overlay", 614, 82, 62, 28, OnOverlayMenu, Theme.Input, Theme.Accent);
            btnOverlay.Font = Theme.SmallBold;
            SetTip(btnOverlay, "Einblendung im Spiel: „DLSS 5 ON/OFF“ und „MFG 6x“ für ein paar Sekunden.\nF6 = DLSS 5 an/aus (Hotkey von RenoDX DLSS5) · " + StatusKey() + " = Status jetzt einblenden\nHier auch: Hotkeys für ReShade-/OptiScaler-Menü festlegen");
            txtFilter.BackColor = Theme.Input; txtFilter.ForeColor = Theme.Text; txtFilter.BorderStyle = BorderStyle.FixedSingle;
            txtFilter.TextChanged += delegate { RefreshList(); };
            Controls.Add(txtFilter);

            // --- Spieleliste
            lv = new DarkListView();
            lv.Location = new Point(16, 118); lv.Size = new Size(660, 316);
            lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = false; lv.HideSelection = false;
            lv.BorderStyle = BorderStyle.FixedSingle; lv.BackColor = Theme.Card; lv.ForeColor = Theme.Text;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lv.OwnerDraw = true;
            ImageList rowH = new ImageList(); rowH.ImageSize = new Size(1, 44); lv.SmallImageList = rowH;
            lv.Columns.Add("SPIEL", 290);
            lv.Columns.Add("PLATTFORM", 85);
            lv.Columns.Add("FG-DLL", 80);
            lv.Columns.Add("MFG-STATUS", 210);
            lv.DrawColumnHeader += LvDrawHeader;
            lv.DrawItem += delegate (object s, DrawListViewItemEventArgs e) { e.DrawDefault = false; };
            lv.DrawSubItem += LvDrawSubItem;
            lv.SelectedIndexChanged += delegate { lv.Invalidate(); UpdateDetail(); };
            lv.MouseMove += delegate (object s, MouseEventArgs e) { ListViewItem it = lv.GetItemAt(e.X, e.Y); if (it != null) { lv.Invalidate(it.Bounds); string mt = ModTip((GameEntry)it.Tag); if (it.ToolTipText != mt) it.ToolTipText = mt; } };
            lv.ShowItemToolTips = true;
            lv.Resize += delegate { FitColumns(); };
            Controls.Add(lv);

            // --- Komponenten (immer die neuesten Versionen)
            files = new Card("▾ Komponenten");
            files.Accent = Theme.Accent;
            files.Location = new Point(16, 444); files.Size = new Size(660, 234);
            Controls.Add(files);
            chkAutoUpd = Chk(files, "Beim Start aktualisieren", 134, 5, 164, true);
            chkAutoUpd.Font = Theme.Small;
            chkAutoUpd.CheckedChanged += delegate { settings.Set("autoUpdate", chkAutoUpd.Checked ? "1" : "0"); settings.Save(); };
            chkRsGames = Chk(files, "ReShade in Spielen mitaktualisieren", 300, 5, 210, false);
            chkRsGames.Font = Theme.Small;
            chkRsGames.CheckedChanged += delegate { settings.Set("rsGames", chkRsGames.Checked ? "1" : "0"); settings.Save(); RecheckAllGames(); };
            btnCheck = Sec(files, "⟳ Updates suchen", 515, 4, 135, 24, delegate { if (toolUpdate != null) RunBg("Tool-Update", delegate { CheckSelfUpdate(true); }, null); else CheckUpdates(); });
            btnCheck.MouseUp += OnCheckMenu;
            SetTip(btnCheck, "Sucht nach neuen Versionen der Komponenten.\nRechtsklick: Tool selbst aktualisieren · Quelle für Tool-Updates festlegen.");
            btnCheck.Font = Theme.Small;

            fAddonIcon = Lbl(files, "", 14, 34, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "MFG-Addon", 38, 34, 110, 26, Theme.Bold, Theme.Text);
            CardTag(34, true);
            fAddonInfo = Lbl(files, "", 206, 34, 279, 26, Theme.Small, Theme.Muted);
            Sec(files, "Update", 490, 34, 95, 26, OnAddonDownload);
            Sec(files, "Wählen…", 590, 34, 60, 26, OnAddonPick);

            fDllIcon = Lbl(files, "", 14, 62, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "nvngx_dlssg.dll", 38, 62, 110, 26, Theme.Bold, Theme.Text);
            CardTag(62, true);
            fDllInfo = Lbl(files, "", 206, 62, 179, 26, Theme.Small, Theme.Muted);
            Sec(files, "Update", 390, 62, 95, 26, OnDllDownload);
            Sec(files, "Aus Bibliothek", 490, 62, 95, 26, OnDllFromLibrary);
            Sec(files, "Wählen…", 590, 62, 60, 26, OnDllPick);

            fOptiIcon = Lbl(files, "", 14, 90, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "OptiScaler", 38, 90, 110, 26, Theme.Bold, Theme.Text);
            CardTag(90, false);
            fOptiInfo = Lbl(files, "", 206, 90, 159, 26, Theme.Small, Theme.Muted);
            cmbChannel = Combo(files, 370, 91, 115, new object[] { "Stabil", "Nightly", "Selbst gebaut" }, settings.Get("optiNightly") == "1" ? 1 : settings.Get("optiNightly") == "2" ? 2 : 0);
            cmbChannel.SelectedIndexChanged += delegate { settings.Set("optiNightly", cmbChannel.SelectedIndex.ToString()); settings.Save(); };
            Sec(files, "Update", 490, 90, 95, 26, delegate { CheckUpdates(); });
            Sec(files, "Seite", 590, 90, 60, 26, delegate { Process.Start(cmbChannel.SelectedIndex == 1 ? "https://github.com/" + Components.OptiNightlyRepo + "/releases" : cmbChannel.SelectedIndex == 2 ? "https://github.com/" + settings.Get("upd.repo") + "/tree/main/optiscaler-mfg" : Components.OptiPage); });

            fRsIcon = Lbl(files, "", 14, 118, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "ReShade", 38, 118, 110, 26, Theme.Bold, Theme.Text);
            CardTag(118, false);
            fRsInfo = Lbl(files, "", 206, 118, 279, 26, Theme.Small, Theme.Muted);
            Sec(files, "Setup starten", 490, 118, 160, 26, OnReShade);

            fFeedIcon = Lbl(files, "", 14, 146, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "DLSS5-Feeder", 38, 146, 110, 26, Theme.Bold, Theme.Text);
            CardTag(146, true);
            fFeedInfo = Lbl(files, "", 206, 146, 279, 26, Theme.Small, Theme.Muted);
            Sec(files, "Update", 490, 146, 95, 26, delegate { CheckUpdates(); });
            Sec(files, "Seite", 590, 146, 60, 26, delegate { Process.Start("https://github.com/" + Components.FeedRepo + "/releases"); });

            fBridgeIcon = Lbl(files, "", 14, 174, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "DLSS5-Bridge", 38, 174, 110, 26, Theme.Bold, Theme.Text);
            CardTag(174, true);
            fBridgeInfo = Lbl(files, "", 206, 174, 279, 26, Theme.Small, Theme.Muted);
            Sec(files, "Update", 490, 174, 95, 26, delegate { CheckUpdates(); });
            Sec(files, "Seite", 590, 174, 60, 26, delegate { Process.Start("https://github.com/" + Components.BridgeRepo + "/releases"); });

            fRdxIcon = Lbl(files, "", 14, 202, 22, 26, Theme.Symbol, Theme.Gray);
            Lbl(files, "RenoDX DLSS5", 38, 202, 110, 26, Theme.Bold, Theme.Text);
            CardTag(202, true);
            fRdxInfo = Lbl(files, "", 206, 202, 179, 26, Theme.Small, Theme.Muted);
            string pin = settings.Get("rdx.pin");
            cmbRdxPin = Combo(files, 390, 203, 95, new object[] { "Neueste", "4.70", "4.55" }, pin == "4.70" ? 1 : pin == "4.55" ? 2 : 0);
            SetTip(cmbRdxPin, "Neueste = jeweils aktuelles RenoDX-DLSS5-Release.\n4.70 / 4.55 = ältere, bewährte Builds (z. B. falls neuere Builds mit deinem Treiber abstürzen).");
            cmbRdxPin.SelectedIndexChanged += delegate
            {
                settings.Set("rdx.pin", cmbRdxPin.SelectedIndex == 0 ? "" : (string)cmbRdxPin.SelectedItem);
                settings.Set("rdx.tag", "");
                settings.Save();
                Log("RenoDX DLSS5: " + (cmbRdxPin.SelectedIndex == 0 ? "neueste Version" : "Version " + cmbRdxPin.SelectedItem) + " gewählt – „Update“ lädt sie.");
                UpdateFiles();
            };
            Sec(files, "Update", 490, 202, 95, 26, delegate { OnRdxDownload(); });
            Sec(files, "Seite", 590, 202, 60, 26, delegate { Process.Start("https://github.com/" + RenoDX.Repo + "/releases"); });

            // --- Detailbereich
            det = new Card(null);
            det.Location = new Point(692, 82); det.Size = new Size(492, 596);
            Controls.Add(det);
            lblTitle = Lbl(det, "", 18, 12, 226, 30, Theme.UI(14f, FontStyle.Bold), Theme.Text);
            btnPlay = Btn(det, "▶ Starten", 248, 15, 78, 24, OnPlay, Theme.Accent, Color.Black);
            btnPlay.Font = Theme.SmallBold;
            btnPlay.MouseUp += OnPlayMenu;
            SetTip(btnPlay, "Linksklick: über Steam/Epic/GOG/Ubisoft starten (sonst EXE direkt). Rechtsklick: EXE direkt, ausführliches Logging, Sitzungsberichte.");
            btnPreview = Sec(det, "Vorschau", 330, 15, 70, 24, OnPreview);
            btnPreview.Font = Theme.Small;
            SetTip(btnPreview, "Zeigt, was „Installieren“ genau tun würde – ohne etwas zu ändern.");
            btnDiag = Sec(det, "Diagnose", 404, 15, 70, 24, OnDiagnose);
            btnDiag.Font = Theme.Small;
            btnDiag.MouseUp += OnDiagMenu;
            SetTip(btnDiag, "Hat es funktioniert? Liest ReShade.log und OptiScaler.log aus und nennt die Ursache.\nRechtsklick: Support-Paket (ZIP), Spielprofil exportieren/importieren, Prüfung vor dem Start.");
            lblSub = Lbl(det, "", 18, 42, 456, 20, Theme.Small, Theme.Muted);
            btnGameUpd = Btn(det, "↑ Aktualisieren", 364, 42, 110, 21, OnGameUpdate, Theme.Amber, Color.Black);
            btnGameUpd.Font = Theme.SmallBold; btnGameUpd.Visible = false;
            badge = new Badge();
            badge.Location = new Point(18, 68); badge.Size = new Size(456, 58);
            det.Controls.Add(badge);

            BuildMods(det);
            for (int i = 0; i < 8; i++)
            {
                ckIcon[i] = Lbl(det, "", 18, 156 + i * 26, 22, 26, Theme.Symbol, Theme.Gray);
                ckText[i] = Lbl(det, "", 42, 156 + i * 26, 320, 26, Theme.Body, Theme.Text);
            }
            ckText[6].Width = 232;
            ckText[7].Width = 232;
            btnRsGame = Btn(det, "ReShade installieren", 364, 157, 110, 24, OnReShade, Theme.Amber, Color.Black);
            btnRsGame.Font = Theme.SmallBold;
            btnFixFlip = Btn(det, "Beheben", 364, 235, 110, 24, OnFixFlip, Theme.Amber, Color.Black);
            btnDll = Btn(det, "DLL ersetzen", 364, 209, 110, 24, OnDllReplace, Theme.Amber, Color.Black);
            btnDll.Visible = false;
            btnMv = Btn(det, "LumeniteFX", 364, 313, 110, 24, OnMv, Theme.Input, Theme.Teal);
            btnMv.Visible = false;
            SetTip(btnMv, "Bewegungsvektoren für den Feeder: LumeniteFX Kernel installieren, DLSS5_MV_PROVIDER=3 setzen und den Kernel vor „DLSS 5 Feed“ einreihen.");
            btnDgv = Btn(det, "dgVoodoo2", 364, 183, 110, 24, OnDgv, Theme.Input, Theme.Teal);
            btnDgv.Visible = false;
            SetTip(btnDgv, "DXVK (eigener Build) übersetzt DirectX 8/9 nach Vulkan – erst damit funktionieren ReShade-Add-ons und der Feeder in älteren Spielen.\ndgVoodoo2 (nach Direct3D 11) bleibt als Reserve und für DirectDraw.");
            btnPanel = Btn(det, "Panel im Spiel", 364, 339, 110, 24, OnFeedPanel, Theme.Input, Theme.Purple);
            btnPanel.Visible = false;
            SetTip(btnPanel, "Ältere Spiele (32-Bit, DX9) nutzen den 64-Bit-Helfer des Feeders – sein DLSS-5-Panel erscheint sonst in einem Extra-Fenster.\nHier stellst du ein, dass es per Taste direkt im Spiel eingeblendet wird.");
            SetTip(btnDll, "Ersetzt die nvngx_dlssg.dll dieses Spiels durch die im Tool hinterlegte neuere Version.\nDas Original wird als .mfgbak gesichert und beim Deinstallieren wiederhergestellt.");
            btnFixFlip.Font = Theme.SmallBold;
            btnFixFlip.Visible = false;
            SetTip(btnFixFlip, "Schaltet „Software-Pacing“ (ForceFlipMeteringOff) aus, damit der erzwungene Multiplikator greift. Wirkt nach dem nächsten Spielstart.");
            btnPause = Btn(det, "Andere pausieren", 364, 287, 110, 24, OnPauseOthers, Theme.Input, Theme.Purple);
            btnPause.Font = Theme.SmallBold;
            btnPause.FlatAppearance.BorderColor = Color.FromArgb(140, Theme.Purple);
            SetTip(btnPause, "Benennt andere ReShade-Addons (z. B. RenoDX DLSS5) vorübergehend um, damit du MFG allein testen kannst. Ein zweiter Klick stellt sie wieder her.");
            cmbProxy = Combo(det, 278, 314, 82, new object[] { "Auto", "dxgi.dll", "winmm.dll", "d3d12.dll", "version.dll", "dbghelp.dll", "wininet.dll", "winhttp.dll" }, 0);
            cmbProxy.Font = Theme.Small;
            SetTip(cmbProxy, "Dateiname, unter dem OptiScaler geladen wird. Auto = dxgi.dll; belegt ReShade dxgi.dll, wird ReShade zu ReShade64.dll und über OptiScaler geladen.");
            cmbEngine = Combo(det, 196, 314, 78, new object[] { "OptiScaler", "RenoDX" }, 0);
            cmbEngine.Font = Theme.Small;
            cmbEngine.Visible = false;
            SetTip(cmbEngine, "DLSS-5-Weg für dieses Spiel:\nOptiScaler = OptiScaler (DLSS-NR-Fork, z. B. von DLSS5-Autopilot)\nRenoDX = RenoDX-DLSS5-Add-on für ReShade (F6 schaltet)\nEs darf nur einer von beiden aktiv sein – beim Wechsel schaltet das Tool den anderen ab.");
            cmbEngine.SelectedIndexChanged += delegate
            {
                if (engineLock) return;
                GameEntry g = Selected();
                if (g == null) return;
                settings.Set("engine:" + g.Root, cmbEngine.SelectedIndex == 1 ? "rdx" : "opti");
                settings.Save();
                UpdateDetail();
            };
            btnOpti = Btn(det, "Installieren", 364, 313, 110, 24, OnOpti, Theme.Input, Theme.Teal);
            btnOpti.Font = Theme.SmallBold;
            btnOpti.FlatAppearance.BorderColor = Color.FromArgb(140, Theme.Teal);
            cmbRoute = Combo(det, 278, 340, 82, new object[] { "Feeder", "Bridge" }, 0);
            cmbRoute.Font = Theme.Small;
            SetTip(cmbRoute, "Feeder: DLSS-5-Neural-Rendering in Spielen OHNE DLSS (Tiefe + Bewegungsvektoren aus ReShade).\nBridge: DLSS-5-Neural-Rendering in DirectX-11- und Vulkan-Spielen MIT DLSS.\nBeide brauchen zusätzlich einen Neural-Consumer (z. B. renodx-dlss5) und nvngx_dlssnr.dll.");
            btnRoute = Btn(det, "Installieren", 364, 339, 110, 24, OnRoute, Theme.Input, Theme.Purple);
            btnRoute.Font = Theme.SmallBold;
            btnRoute.FlatAppearance.BorderColor = Color.FromArgb(140, Theme.Purple);

            Lbl(det, "EXE", 18, 370, 34, 24, Theme.SmallBold, Theme.Muted);
            lblExe = Lbl(det, "", 52, 370, 266, 24, Theme.Small, Theme.Text);
            Sec(det, "Ändern…", 322, 369, 72, 26, OnExePick);
            Sec(det, "Ordner", 400, 369, 74, 26, delegate { GameEntry g = Selected(); if (g != null) Process.Start("explorer.exe", "\"" + (g.ExeDir ?? g.Root) + "\""); });

            Lbl(det, "MFG-EINSTELLUNGEN", 18, 400, 200, 18, Theme.SmallBold, Theme.Muted);
            Lbl(det, "Max. Multiplikator", 18, 418, 150, 24, Theme.Body, Theme.Text);
            cmbMax = Combo(det, 170, 418, 70, new object[] { "2", "3", "4", "5", "6" }, 2);
            Lbl(det, "Erzwingen", 252, 418, 70, 24, Theme.Body, Theme.Text);
            cmbForce = Combo(det, 324, 418, 150, new object[] { "Aus (Spiel wählt)", "2x", "3x", "4x", "5x", "6x" }, 0);
            Lbl(det, "„Erzwingen“ nur, wenn das Spiel FG bloß an/aus anbietet.", 18, 442, 456, 18, Theme.Small, Theme.Muted);

            chkEnabled = Chk(det, "Addon aktiv", 18, 460, 220, true);
            chkFlip = Chk(det, "Software-Pacing (nur bei Freezes)", 18, 482, 220, false);
            SetTip(chkFlip, "ForceFlipMeteringOff: nutzt Streamlines alte Software-Bildtaktung. Nur einschalten, wenn das Spiel bei 3x/4x einfriert.\nAchtung: Solange es an ist, kann das Addon den Multiplikator nicht erzwingen.");
            chkTemporal = Chk(det, "Temporal-Fix", 18, 504, 220, true);
            chkCeiling = Chk(det, "Streamline-Limit auf 6x anheben", 250, 460, 224, false);
            chkOta = Chk(det, "OTA-Plugins erzwingen", 250, 482, 224, false);
            chkReplaceDll = Chk(det, "nvngx_dlssg.dll ersetzen", 250, 504, 224, true);
            SetTip(chkReplaceDll, "Aus = die DLL des Spiels bzw. eines DLSS5-Tools bleibt unangetastet (empfohlen, wenn sie schon 310+ ist und ein anderes Tool einen passenden DLL-Satz installiert hat).");

            btnInstall = Btn(det, "MFG installieren", 18, 538, 200, 40, OnInstall, Theme.Accent, Color.Black);
            btnInstall.Font = Theme.UI(10f, FontStyle.Bold);
            btnIni = Sec(det, "Nur INI speichern", 226, 538, 120, 40, OnIniOnly);
            btnUninstall = Btn(det, "Deinstallieren", 354, 538, 120, 40, OnUninstall, Theme.Input, Theme.Red);
            btnUninstall.FlatAppearance.BorderColor = Color.FromArgb(120, Theme.Red);

            BuildEasy();

            // --- Protokoll
            logCard = new Card(null);
            logCard.Location = new Point(16, 690); logCard.Size = new Size(1168, 96);
            Controls.Add(logCard);
            txtLog = new TextBox();
            txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BorderStyle = BorderStyle.None; txtLog.BackColor = Theme.Card; txtLog.ForeColor = Theme.Muted;
            txtLog.Font = new Font("Consolas", 8.5f);
            txtLog.Location = new Point(10, 8); txtLog.Size = new Size(1150, 82);
            logCard.Controls.Add(txtLog);
            lblLast = Lbl(logCard, "", 10, 4, 1148, 22, Theme.Small, Theme.Muted);   // einfache Ansicht: nur die letzte Meldung
            lblLast.UseMnemonic = false;

            lv.HandleCreated += delegate { Native.DarkScrollbars(lv); };
            txtLog.HandleCreated += delegate { Native.DarkScrollbars(txtLog); };
            txtFilter.HandleCreated += delegate { Native.CueBanner(txtFilter, "Suchen …"); };
        }

        // ================================================================ Zeichnen
        void PaintHeader(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush ab = new SolidBrush(Theme.Accent)) g.FillRectangle(ab, 0, 0, 5, header.Height);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            TextRenderer.DrawText(g, "MFG Unlock Manager", Theme.Title, new Point(22, 10), Theme.Text);
            string vt = VersionText();
            verRect.Width = Theme.Pill(g, vt, toolUpdate != null ? Theme.Amber : Theme.Accent, verRect.X, verRect.Y + 10, false, false);
            TextRenderer.DrawText(g, I18n.T((easy ? "Deine Grafikkarte: " : "") + gpuText + (driverText.Length > 0 ? "  ·  " + driverText + (DriverIssues(null).Count > 0 ? " ⚠" : "") : "") + (scanText.Length > 0 ? "  ·  " + scanText : "")), Theme.Small, new Point(24, 42), Theme.Muted);

            // --- Komponenten-Chips (untere Reihe): sofort sichtbar, welche Version bereitliegt
            int cx = header.Width - 16;
            string[][] comps = {
                new[] { "Addon", settings.Get("addon.tag"), File.Exists(addonPath) ? "1" : "0", "MFG-Addon" },
                new[] { "OptiScaler", settings.Get("opti.tag"), settings.Get("opti.tag").Length > 0 ? "1" : "0", "OptiScaler" },
                new[] { "ReShade", settings.Get("rs.ver"), settings.Get("rs.ver").Length > 0 ? "1" : "0", "ReShade" },
                new[] { "Feeder", settings.Get("feed.tag"), settings.Get("feed.tag").Length > 0 ? "1" : "0", "DLSS5-Feeder" },
                new[] { "Bridge", settings.Get("bridge.tag"), settings.Get("bridge.tag").Length > 0 ? "1" : "0", "DLSS5-Bridge" } };
            if (easy) comps = new string[0][];
            for (int i = comps.Length - 1; i >= 0; i--)
            {
                string ver = comps[i][1].Replace("nightly ", "N ").Replace("eigen ", "E ");
                if (ver.Length > 12) ver = ver.Substring(0, 12);
                bool isNew;
                lock (newComps) isNew = newComps.Contains(comps[i][3]);
                string txt = (isNew ? "↑ " : "") + comps[i][0] + " " + (comps[i][2] == "1" ? ver : "–");
                Color cc = comps[i][2] != "1" ? Theme.Gray : isNew ? Theme.Amber : Theme.Accent;
                Size tsz = TextRenderer.MeasureText(g, txt, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding);
                cx -= tsz.Width + 20;
                Theme.Pill(g, txt, cc, cx, 53, false, false);
                cx -= 6;
            }
            if (easy)
            {
                // Legende zu den Farben in Liste und Schaltern
                foreach (bool free in new[] { false, true })
                {
                    string k = free ? "Freie Variante: jede Grafikkarte" : "NVIDIA: nur mit NVIDIA-Karte";
                    cx -= TextRenderer.MeasureText(g, I18n.T(k), Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width + 32;
                    Theme.Pill(g, k, free ? Theme.Free : Theme.Accent, cx, 53, true, false);
                    cx -= 6;
                }
            }
            if (!easy || checking)
            {
            string chk = checking ? "⟳ prüfe …" : lastCheck == DateTime.MinValue ? "⟳ –" : "⟳ " + lastCheck.ToString("HH:mm");
            Size csz = TextRenderer.MeasureText(g, chk, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding);
            cx -= csz.Width + 20;
            Theme.Pill(g, chk, checking ? Theme.Amber : Theme.Gray, cx, 53, false, false);
            }

            int x = header.Width - 16, cy = 22;
            string[] t = { cntUpd + " Updates", cntFg + " mit FG", cntInstalled + " installiert", cntActive + " aktiv", cntNr + " DLSS 5" };
            Color[] c = { cntUpd > 0 ? Theme.Amber : Theme.Gray, Theme.Blue, Theme.Teal, cntActive > 0 ? Theme.Accent : Theme.Gray, cntNr > 0 ? Theme.Purple : Theme.Gray };
            bool[] dot = { false, false, false, true, true };
            for (int i = 0; i < 5; i++)
            {
                if (easy && (i == 1 || i == 2 || (i == 0 ? cntUpd : i == 3 ? cntActive : cntNr) == 0)) continue;
                Size ts = TextRenderer.MeasureText(g, t[i], Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding);
                int w = ts.Width + 20 + (dot[i] ? 12 : 0);
                x -= w;
                Theme.Pill(g, t[i], c[i], x, cy, dot[i], dot[i] && (i == 3 ? cntActive : cntNr) > 0 && pulse);
                x -= 8;
            }
        }

        void LvDrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(Theme.CardAlt)) e.Graphics.FillRectangle(b, e.Bounds);
            using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            Rectangle r = new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, I18n.T(e.Header.Text), Theme.SmallBold, r, Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        void LvDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            GameEntry g = e.Item.Tag as GameEntry;
            if (g == null) return;
            Rectangle r = e.Bounds;
            if (e.ColumnIndex == 0) r = new Rectangle(e.Bounds.X, e.Bounds.Y, lv.Columns[0].Width, e.Bounds.Height);
            Color bg = e.Item.Selected ? Theme.Selection : (e.ItemIndex % 2 == 0 ? Theme.Card : Theme.CardAlt);
            using (SolidBrush b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, r);

            StatusInfo s = easy ? EasyStatus(g) : StatusFor(g);
            if (e.ColumnIndex == 0)
            {
                // farbiger Streifen links = Status auf einen Blick
                Color strip = s.State == St.NoFg ? Color.Transparent : s.Color;
                if (e.Item.Selected) strip = Theme.Accent;
                if (strip != Color.Transparent) using (SolidBrush sb = new SolidBrush(strip)) e.Graphics.FillRectangle(sb, r.X, r.Y + 3, 3, r.Height - 6);
                Bitmap cover = Covers.Get(g);
                Rectangle cr = new Rectangle(r.X + 9, r.Y + (r.Height - Covers.H) / 2, Covers.W, Covers.H);
                if (cover != null) e.Graphics.DrawImage(cover, cr);
                else using (SolidBrush cb = new SolidBrush(Theme.Input)) e.Graphics.FillRectangle(cb, cr);
                Color tc = s.State == St.NoFg ? Theme.Muted : Theme.Text;
                List<KeyValuePair<string, Color>> tags = new List<KeyValuePair<string, Color>>();
                if (g.AntiCheat != null && !easy) tags.Add(new KeyValuePair<string, Color>("AC", Theme.Red));
                if (g.Outdated.Count > 0) tags.Add(new KeyValuePair<string, Color>(easy ? "Update" : "↑" + g.Outdated.Count, Theme.Amber));
                if (g.HasDlss5 && !easy) tags.Add(new KeyValuePair<string, Color>("DLSS5", Theme.Purple));
                bool two = !easy && g.Mods.Any(m => !m.Part || m.Short.Length > 0);
                int ny = two ? r.Y + 14 : r.Y + r.Height / 2;
                int tx = r.Right - 4;
                e.Graphics.SetClip(r);
                foreach (KeyValuePair<string, Color> tg in tags)
                {
                    Size tsz = TextRenderer.MeasureText(e.Graphics, tg.Key, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding);
                    tx -= tsz.Width + 20;
                    Theme.Pill(e.Graphics, tg.Key, tg.Value, tx, ny, false, false);
                    tx -= 4;
                }
                e.Graphics.ResetClip();
                int tagW = r.Right - 4 - tx;
                TextRenderer.DrawText(e.Graphics, g.Name, s.State == St.Active ? Theme.Bold : Theme.Body, new Rectangle(r.X + 42, ny - 10, r.Width - 46 - tagW, 20), tc, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (two) { e.Graphics.SetClip(r); DrawModTags(e.Graphics, g, r.X + 42, r.Right - 4, r.Y + 32); e.Graphics.ResetClip(); }
            }
            else if (e.ColumnIndex == 3)
            {
                if (easy && s.Short.Length == 0) TextRenderer.DrawText(e.Graphics, "–", Theme.Body, new Rectangle(r.X + 10, r.Y, r.Width - 12, r.Height), Theme.Gray, TextFormatFlags.VerticalCenter);
                if (easy && s.Parts.Count > 0 && s.State != St.Error && s.State != St.Incomplete)
                {
                    // Jeder eingeschaltete Teil einzeln: Blau ist frei, Grün braucht NVIDIA
                    e.Graphics.SetClip(r);
                    int px = r.X + 8;
                    bool run = s.State == St.Active;
                    foreach (EasyItem p in s.Parts) px += Theme.Pill(e.Graphics, EasyRule.Tag(p), p.Free ? Theme.Free : Theme.Accent, px, r.Y + r.Height / 2, run, run && pulse) + 4;
                    e.Graphics.ResetClip();
                }
                else if (s.Short.Length > 0)
                {
                    bool live = s.State == St.Active || s.State == St.Starting || s.State == St.Error;
                    e.Graphics.SetClip(r);
                    Theme.Pill(e.Graphics, s.Short, s.Color, r.X + 8, r.Y + r.Height / 2, live, live && pulse);
                    e.Graphics.ResetClip();
                }
            }
            else
            {
                string text = e.ColumnIndex == 1 ? I18n.T(g.Platform)
                    : FeederMode(g) ? (g.Analyzed ? (g.Api.Length > 0 ? g.Api : "?") + (g.Is32 ? " · 32-Bit" : "") : "…")
                    : (g.Dlls.Count == 0 ? "–" : Util.VerText(g.DllVersion) + (g.Dlls.Count > 1 ? " ×" + g.Dlls.Count : ""));
                Color tc = Theme.Muted;
                if (e.ColumnIndex == 2 && g.Dlls.Count > 0) tc = g.DllOk ? Theme.Accent : Theme.Amber;
                TextRenderer.DrawText(e.Graphics, text, Theme.Body, new Rectangle(r.X + 10, r.Y, r.Width - 12, r.Height), tc, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        void FitColumns()
        {
            if (lv.Columns.Count < 4) return;
            int nameW = 290 + Math.Max(0, lv.Width - 660) * 45 / 100;
            if (lv.Columns[0].Width != nameW) lv.Columns[0].Width = nameW;
            int w = lv.ClientSize.Width - lv.Columns[0].Width - lv.Columns[1].Width - lv.Columns[2].Width;
            if (w > 60 && lv.Columns[3].Width != w) lv.Columns[3].Width = w;
        }

        void InvalidateActiveRows()
        {
            foreach (ListViewItem it in lv.Items)
            {
                GameEntry g = it.Tag as GameEntry;
                if (g != null && g.Running) lv.Invalidate(it.Bounds);
            }
        }

        // ================================================================ Log / Threads
        static string LogPath { get { return Path.Combine(Path.GetDirectoryName(Components.Dir), "protokoll.txt"); } }
        void Log(string msg)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { try { BeginInvoke((MethodInvoker)delegate { Log(msg); }); } catch { } return; }
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "]  " + I18n.T(msg);
            txtLog.AppendText(line + "\r\n");
            lblLast.Text = line.Trim();
            try
            {
                // Auch in eine Datei, damit nach dem Schließen noch nachzulesen ist, was war
                string f = LogPath;
                if (File.Exists(f) && new FileInfo(f).Length > 1000000) { if (File.Exists(f + ".alt")) File.Delete(f + ".alt"); File.Move(f, f + ".alt"); }
                File.AppendAllText(f, DateTime.Now.ToString("dd.MM.yyyy ") + line + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
        void Ui(MethodInvoker a)
        {
            if (IsDisposed || closing || !IsHandleCreated) return;
            try { if (InvokeRequired) BeginInvoke(a); else a(); } catch { }
        }
        void RunBg(string what, ThreadStart work, Action<Exception> onError)
        {
            Thread t = new Thread(delegate ()
            {
                try { work(); }
                catch (Exception ex)
                {
                    Log(what + " fehlgeschlagen: " + ex.Message);
                    if (onError != null) Ui(delegate { onError(ex); });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        void CheckGpu()
        {
            try
            {
                List<string> names = new List<string>(), every = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        object n = mo["Name"];
                        if (n == null) continue;
                        every.Add(n.ToString());
                        if (n.ToString().IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) names.Add(n.ToString());
                    }
                string all = string.Join(", ", names.ToArray());
                bool ada = Regex.IsMatch(all, @"RTX\s*40\d\d");
                Gpu kind = EasyRule.Detect(every);
                string shown = all.Length > 0 ? all : kind == Gpu.Amd || kind == Gpu.Intel ? every.First(x => EasyRule.Detect(new[] { x }) == kind) : "keine bekannte Grafikkarte";
                Ui(delegate { gpuKind = kind; gpuText = shown + (kind == Gpu.Unknown ? "" : "  –  " + EasyRule.Summary(kind)); header.Invalidate(); lv.Invalidate(); UpdateDetail(); });
                // Treiberzeile folgt in CheckDriver()
                Log("GPU: " + shown);
                CheckDriver();
                if (!ada) Log("Hinweis: Keine RTX 40 erkannt. Die freien Mittel (Bildverbesserung, FSR, XeSS, ANR, DXVK) gehen trotzdem. Nur das MFG-Addon ist für RTX 40 gedacht; RTX 50 kann MFG ohne dieses Tool.");
            }
            catch (Exception ex) { Log("GPU-Erkennung fehlgeschlagen: " + ex.Message); }
        }

        // ================================================================ Scan
        void StartScan() { StartScan(false); }

        // full = true: alle Ordner neu durchsuchen; sonst werden unveränderte Spiele aus dem Scan-Cache übernommen
        void StartScan(bool full)
        {
            if (scanning) return;
            scanning = true;
            btnScan.Enabled = false;
            string keep = Selected() != null ? Selected().Root : null;
            new Thread(delegate ()
            {
                try
                {
                    List<GameEntry> found = Libraries.DetectAll(settings, Log);
                    Dictionary<string, IDictionary<string, object>> cache = full ? null : ScanCache.Load();
                    Log("Gefunden: " + found.Count + " installierte Spiele. " + (full ? "Vollständiger Scan …" : "Suche nach DLSS Frame Generation (unveränderte Spiele aus dem Cache) …"));
                    int i = 0, reused = 0;
                    foreach (GameEntry g in found)
                    {
                        i++;
                        int idx = i;
                        if (ScanCache.TryApply(g, cache))
                        {
                            string ov = settings.Get("exe:" + g.Root);
                            if (ov.Length > 0 && File.Exists(ov)) g.Exe = ov;
                            else if (g.Exe == null && g.HasFg) g.Exe = Util.GuessExe(g);
                            RefreshGameState(g);
                            g.Scanned = true;
                            reused++;
                            continue;
                        }
                        Ui(delegate { scanText = "Scanne " + idx + "/" + found.Count + " …"; header.Invalidate(); });
                        ScanGame(g, false);
                    }
                    ScanCache.Save(found);
                    // Frisch gescannte Einträge kennen „läuft gerade“ noch nicht – deshalb hier die Prozesse selbst prüfen
                    string running = "\n" + string.Join("\n", Native.RunningProcesses().Keys.ToArray()).ToLowerInvariant();
                    foreach (GameEntry g in found)
                        if (!running.Contains("\n" + g.Root.TrimEnd('\\').ToLowerInvariant() + "\\"))
                        {
                            AutoDepth(g);
                            try { if (g.FeedPresent) Bundle.NativeHint(g); } catch { }
                        }
                    if (reused > 0) Log(reused + " Spiel(e) aus dem Scan-Cache übernommen, " + (found.Count - reused) + " neu durchsucht. „⟳ Scannen“ durchsucht alles neu.");
                    Log("Fertig: " + found.Count(x => x.HasFg) + " Spiele mit DLSS Frame Generation, " + found.Count(x => x.AddonInstalled) + " mit MFG.");
                    Ui(delegate { games = found; scanText = ""; RefreshList(keep); if (ViewMode != 0) AnalyzeForFeeder(); });
                }
                catch (Exception ex) { Log("Scan fehlgeschlagen: " + ex.Message); }
                finally { Ui(delegate { scanning = false; btnScan.Enabled = true; }); }
            }) { IsBackground = true }.Start();
        }

        void ScanGame(GameEntry g, bool forceExe)
        {
            Dictionary<string, List<string>> f = Util.FindMany(g.Root, new[] { Util.DllName, Util.DllName + Util.BackupExt, "sl.interposer.dll", "nvngx_dlss.dll", "nvngx_dlssnr.dll" }.Concat(Components.AntiCheatFiles).ToArray(), 10);
            g.AntiCheat = Components.DetectAntiCheat(g.Root, f);
            g.Dlls = f[Util.DllName];
            g.Backups = f[Util.DllName + Util.BackupExt];
            g.SlVersion = Util.MaxVersion(f["sl.interposer.dll"]);
            g.SrVersion = Util.MaxVersion(f["nvngx_dlss.dll"]);
            g.SrFiles = f["nvngx_dlss.dll"];
            g.SlFiles = f["sl.interposer.dll"];
            g.NrFiles = f["nvngx_dlssnr.dll"];
            g.DllVersion = Util.MaxVersion(g.Dlls);
            g.OrigVersion = Util.MaxVersion(g.Backups);
            string ov = settings.Get("exe:" + g.Root);
            if (ov.Length > 0 && File.Exists(ov)) g.Exe = ov;
            else if (forceExe || g.HasFg) g.Exe = Util.GuessExe(g);
            RefreshGameState(g);
            g.Scanned = true;
        }

        void RefreshGameState(GameEntry g)
        {
            string dir = g.ExeDir;
            g.EasyKey = null;
            g.AddonInstalled = dir != null && File.Exists(Path.Combine(dir, Util.AddonName));
            g.HasReShade = dir != null && Util.DetectReShade(dir).Count > 0;
            Dictionary<string, string> v = dir != null ? Util.ReadIniSection(Path.Combine(dir, "ReShade.ini")) : new Dictionary<string, string>();
            string s; int n;
            g.IniEnabled = !(v.TryGetValue("Enabled", out s) && s == "0");
            g.IniMax = v.TryGetValue("MaxCount", out s) && int.TryParse(s, out n) ? n : 4;
            g.IniForce = v.TryGetValue("ForceMultiplier", out s) && int.TryParse(s, out n) ? n : 0;
            g.IniFlip = v.TryGetValue("ForceFlipMeteringOff", out s) && s == "1";

            // --- andere ReShade-Addons / DLSS5-Tools
            g.AddonDir = Util.AddonDir(dir);
            if (!g.AddonInstalled && g.AddonDir != null) g.AddonInstalled = File.Exists(Path.Combine(g.AddonDir, Util.AddonName));
            Util.ForeignAddons(new[] { g.AddonDir }, g.ForeignAddons, g.PausedAddons);
            g.StrayAddons = new List<string>();
            if (dir != null && g.AddonDir != null && !string.Equals(dir, g.AddonDir, StringComparison.OrdinalIgnoreCase))
            {
                List<string> strayPaused = new List<string>();
                Util.ForeignAddons(new[] { dir }, g.StrayAddons, strayPaused);
                g.PausedAddons.AddRange(strayPaused);
            }
            g.AutopilotNote = AutopilotCheck(g);
            bool dlss5Files = dir != null && (File.Exists(Path.Combine(dir, "nvngx_dlssnr.dll")) || Directory.Exists(Path.Combine(dir, "_DLSS5_Backup")));
            g.HasDlss5 = dlss5Files || Directory.Exists(Path.Combine(g.Root, "_DLSS5_Backup"))
                || g.ForeignAddons.Concat(g.PausedAddons).Any(x => Path.GetFileName(x).IndexOf("dlss5", StringComparison.OrdinalIgnoreCase) >= 0);

            string w = null;
            if (g.HasDlss5 && g.AddonInstalled)
            {
                bool sl214 = g.SlVersion != null && g.SlVersion.Major == 2 && g.SlVersion.Minor == 14;
                bool fg3109 = g.DllVersion != null && g.DllVersion.Major == 310 && g.DllVersion.Minor == 9;
                if (sl214 && fg3109)
                    w = "Bekannter Konflikt mit RenoDX DLSS5: Streamline 2.14 + DLSS-G 310.9 → starke Ruckler im Menü. Bewährt: Streamline 2.12.129 + DLSS-G 310.7.129.";
                else if (g.Backups.Count > 0 && g.SrVersion != null && g.DllVersion != null && (g.SrVersion.Major != g.DllVersion.Major || g.SrVersion.Minor != g.DllVersion.Minor))
                    w = "Gemischter DLL-Satz: nvngx_dlssg " + Util.VerText(g.DllVersion) + " ≠ nvngx_dlss " + Util.VerText(g.SrVersion) + ". Bei Problemen „nvngx_dlssg.dll ersetzen“ abwählen, deinstallieren und neu anwenden.";
                else if (g.ForeignAddons.Count > 0)
                    w = null;
            }
            if (w == null && g.AddonInstalled && g.AddonDir != null && dir != null && !string.Equals(g.AddonDir, dir, StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.Combine(dir, Util.AddonName)) && File.Exists(Path.Combine(g.AddonDir, Util.AddonName)))
                w = "Das MFG-Addon liegt doppelt (neben der EXE und im AddonPath). „Änderungen anwenden“ räumt das auf.";
            g.ConflictWarning = w;

            // --- OptiScaler
            Dictionary<string, string> man = dir != null ? Util.ReadManifest(dir) : new Dictionary<string, string>();
            string[] om = Components.OptiMeta(man);
            g.OptiInstalled = dir != null && (om != null || File.Exists(Path.Combine(dir, "OptiScaler.ini")));
            g.OptiTag = om != null ? om[0] : "";
            g.OptiProxy = om != null && om.Length > 1 ? om[1] : "";
            g.AltFg = AltFg.Mode(man);
            g.AnrSeen = g.AltFg == "anr" ? Anr.Seen(g) : 0;
            g.PicOn = PictureOn(g);

            // --- Welche installierten Komponenten sind veraltet?
            List<string> od = new List<string>();
            if (g.AddonInstalled && File.Exists(addonPath))
            {
                string inst = Path.Combine(g.AddonDir ?? dir, Util.AddonName);
                if (File.Exists(inst) && !Components.SameFile(inst, addonPath)) od.Add("MFG-Addon");
            }
            if (File.Exists(dllPath) && settings.Get("repl:" + g.Root) != "0" && g.DllVersion != null && Util.GetVersion(dllPath) > g.DllVersion
                && (g.Backups.Count > 0 || (g.AddonInstalled && !g.DllOk && Util.GetVersion(dllPath).Major >= 310))) od.Add("DLSS-G");
            string optiTag = settings.Get("opti.tag");
            if (g.AltFg != "anr" && om != null && optiTag.Length > 0 && om[0] != optiTag) od.Add("OptiScaler");
            if (settings.Get("rsGames") == "1" && dir != null && settings.Get("rs.dll").Length > 0)
            {
                Version nv = Components.ParseVersion(settings.Get("rs.ver"));
                if (nv != null)
                    foreach (string rf in Components.ReShadeFiles(dir))
                    {
                        if (Bundle.IsBundleFile(rf)) continue;
                        Version cv = Util.GetVersion(rf);
                        if (new Version(cv.Major, cv.Minor, cv.Build) < nv) { od.Add("ReShade"); break; }
                    }
            }
            // --- DLSS5-Feeder / Bridge
            string fv, bv;
            g.FeedTag = man.TryGetValue(Components.FeedMetaKey, out fv) ? fv : "";
            g.BridgeTag = man.TryGetValue(Components.BridgeMetaKey, out bv) ? bv : "";
            string ad = g.AddonDir ?? dir;
            g.FeedPresent = (ad != null && (File.Exists(Path.Combine(ad, Components.FeedAddon)) || File.Exists(Path.Combine(dir, Components.FeedAddon)))) || FeedPanel.AddonPresent(g);
            try { g.FeedToggle = g.FeedPresent && FeedPanel.HostMode(g) ? FeedPanel.ReadToggle(g) : null; } catch { g.FeedToggle = null; }
            g.BridgePresent = ad != null && (File.Exists(Path.Combine(ad, Components.BridgeAddon)) || File.Exists(Path.Combine(ad, Components.BridgeLegacy)) || File.Exists(Path.Combine(dir, Components.BridgeAddon)));
            g.Consumer = dir != null ? Components.NeuralConsumer(g) : null;
            g.HasDlssnr = dir != null && File.Exists(Path.Combine(dir, "nvngx_dlssnr.dll"));
            g.HasDlssBeside = dir != null && File.Exists(Path.Combine(dir, "nvngx_dlss.dll"));
            g.MvProvider = Components.MvProvider(dir);
            g.ConsumerFiles = g.ForeignAddons.Concat(g.StrayAddons).Where(x => Path.GetFileName(x).StartsWith("renodx-dlss5", StringComparison.OrdinalIgnoreCase)).ToList();
            if (g.Exe != null && !g.Analyzed)
            {
                bool b32;
                g.Api = Components.DetectApi(g.Exe, out b32);
                g.Is32 = b32;
                g.Analyzed = true;
            }
            g.DgvWay = g.Is32 && Legacy.NeedsDgVoodoo(g) && !Dxvk.Preferred(g, settings);
            g.WrongProxy = dir != null ? Components.WrongReShadeProxy(g) : null;
            g.NrToggleVk = 0;
            if (g.Consumer == "OptiScaler DLSS-NR")
            {
                g.NrToggleVk = Components.ParseVk(Components.ReadIniValue(Path.Combine(dir, "OptiScaler.ini"), "ToggleKey"));
                g.NrHotkey = g.NrToggleVk > 0 ? Components.KeyName(g.NrToggleVk) : "Einfg";
            }
            if (Bundle.Outdated(g)) od.Add(Bundle.Name);
            if (Dxvk.Outdated(g)) od.Add(Dxvk.Name);
            if (g.AltFg == "anr" && Anr.Outdated(g, settings, man)) od.Add(Anr.Name);
            if (!Bundle.Active(g) && g.FeedTag.Length > 0 && settings.Get("feed.tag").Length > 0 && g.FeedTag != settings.Get("feed.tag")) od.Add("Feeder");
            if (g.BridgeTag.Length > 0 && settings.Get("bridge.tag").Length > 0 && g.BridgeTag != settings.Get("bridge.tag")) od.Add("Bridge");
            string rv;
            g.RdxTag = man.TryGetValue(RenoDX.MetaKey, out rv) ? rv : "";
            if (g.RdxTag.Length > 0 && settings.Get("rdx.tag").Length > 0 && g.RdxTag != settings.Get("rdx.tag")) od.Add("RenoDX");
            if (RenoDX.HostOutdated(g)) od.Add(RenoDX.HostName);
            if (g.AddonInstalled && g.IniFlip && settings.Get("flipok:" + g.Root) != "1") od.Add("Pacing-Standard");
            g.HeldBack = Hold.Filter(settings, g, od);
            g.Held = Hold.Keys(settings, g);
            g.Outdated = od;
            try { Mods.Scan(g); } catch { }
        }

        void UpdateCounts()
        {
            cntFg = games.Count(x => x.HasFg);
            cntInstalled = games.Count(x => x.AddonInstalled);
            cntActive = games.Count(x => x.Running && x.LoadState == 1);
            cntNr = games.Count(x => x.Running && x.NrState == 1);
            cntUpd = games.Count(x => x.Outdated.Count > 0);
            btnUpdateAll.Text = cntUpd > 0 ? "↑  Alle aktualisieren (" + cntUpd + ")" : "↑  Alle aktualisieren";
            btnUpdateAll.BackColor = cntUpd > 0 ? Color.FromArgb(60, 48, 20) : Theme.Input;
            TranslateTree(btnUpdateAll);
            header.Invalidate();
        }

        void RefreshList(string keepRoot = null)
        {
            if (keepRoot == null && Selected() != null) keepRoot = Selected().Root;
            string f = txtFilter.Text.Trim();
            // Aktive/installierte Spiele zuerst, dann alphabetisch
            List<GameEntry> sorted = games
                .OrderByDescending(x => SortKey(x))
                .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (GameEntry g in sorted)
            {
                if (!InView(g)) continue;
                if (f.Length > 0 && g.Name.IndexOf(f, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                ListViewItem it = new ListViewItem(new[] { g.Name, g.Platform, "", "" });
                it.Tag = g;
                lv.Items.Add(it);
                if (keepRoot != null && string.Equals(keepRoot, g.Root, StringComparison.OrdinalIgnoreCase)) it.Selected = true;
            }
            lv.EndUpdate();
            FitColumns();
            if (lv.SelectedItems.Count > 0) lv.SelectedItems[0].EnsureVisible();
            UpdateCounts();
            UpdateDetail();
        }

        GameEntry Selected()
        {
            if (lv == null || lv.SelectedItems.Count == 0) return null;
            return lv.SelectedItems[0].Tag as GameEntry;
        }

        // ================================================================ Detailbereich
        void SetCheck(int i, int state, string text)
        {
            // state: 1 ok, 0 fehlt, -1 neutral, 2 live/Warnung
            ckIcon[i].Text = state == 1 ? "✓" : state == 0 ? "✗" : state == 2 ? "●" : "–";
            ckIcon[i].ForeColor = state == 1 ? Theme.Accent : state == 0 ? Theme.Red : state == 2 ? Theme.Amber : Theme.Gray;
            ckText[i].Text = text;
            ckText[i].ForeColor = state == -1 ? Theme.Muted : Theme.Text;
        }

        void UpdateDetail()
        {
            UpdateDetailCore();
            UpdateMods();
            UpdateEasy(Selected());
            TranslateTree(this);
        }

        void UpdateDetailCore()
        {
            GameEntry g = Selected();
            StatusInfo s = easy ? EasyStatus(g) : StatusFor(g);
            badge.Info = s;
            badge.Invalidate();
            bool has = g != null;
            foreach (Control c in new Control[] { btnInstall, btnIni, btnUninstall, btnPreview, btnDiag, cmbMax, cmbForce, chkEnabled, chkFlip, chkTemporal, chkCeiling, chkOta, chkReplaceDll }) c.Enabled = has;

            if (!has)
            {
                lblTitle.Text = "Kein Spiel ausgewählt";
                lblSub.Text = games.Count == 0 ? "Bibliothek wird gescannt …" : easy ? "Wähle links ein Spiel aus." : ViewMode == 1 ? "Wähle links ein älteres Spiel ohne DLSS." : "Wähle links ein Spiel mit DLSS Frame Generation.";
                lblExe.Text = "";
                for (int i = 0; i < 8; i++) SetCheck(i, -1, "");
                btnRoute.Visible = false;
                cmbRoute.Visible = false;
                btnPause.Visible = false;
                btnOpti.Visible = false;
                cmbProxy.Visible = false;
                btnRsGame.Visible = false; ShowGameUpdate(null);
                btnFixFlip.Visible = false;
                btnDll.Visible = false;
                btnPanel.Visible = false;
                btnDgv.Visible = false;
                btnMv.Visible = false;
                cmbEngine.Visible = false;
                ckText[6].Width = 232;
                return;
            }

            if (g.Exe == null) { Cursor = Cursors.WaitCursor; g.Exe = Util.GuessExe(g); RefreshGameState(g); Cursor = Cursors.Default; }
            lblTitle.Text = g.Name;
            lblSub.Text = g.Platform + "  ·  " + g.Root;
            ShowGameUpdate(g);
            if (FeederMode(g)) { UpdateDetailFeeder(g); return; }
            lblExe.Text = g.Exe != null ? Path.GetFileName(g.Exe) + "   (" + g.ExeDir + ")" : "keine EXE gefunden – bitte „Ändern…“";

            ReShadeRow(g, 0, "ReShade fehlt neben der EXE", "ReShade installieren");
            SetCheck(1, g.AddonInstalled ? 1 : 0, g.AddonInstalled ? "MFG-Addon im Spielordner" : "MFG-Addon nicht installiert");
            btnPanel.Visible = false;
            btnDgv.Visible = false;
            btnMv.Visible = false;
            Version cachedV = File.Exists(dllPath) ? Util.GetVersion(dllPath) : null;
            btnDll.Visible = g.HasFg && g.DllVersion != null && (!g.DllOk || (cachedV != null && cachedV > g.DllVersion && g.Outdated.Contains("DLSS-G")));
            btnDll.Text = cachedV == null ? "DLL laden + ersetzen" : "DLL → " + Util.VerText(cachedV);
            if (!g.HasFg) SetCheck(2, 0, "Keine nvngx_dlssg.dll im Spiel");
            else SetCheck(2, g.DllOk ? 1 : 0, "nvngx_dlssg.dll " + Util.VerText(g.DllVersion) + (g.DllOk ? "" : "  (310+ nötig)") + (g.Backups.Count > 0 ? "  ·  Original " + Util.VerText(g.OrigVersion) + " gesichert" : ""));
            if (!g.AddonInstalled) SetCheck(3, -1, "ReShade.ini – noch nicht konfiguriert");
            else if (g.IniEnabled && g.IniFlip && g.IniForce >= 2) SetCheck(3, 0, "Aktiviert · " + g.IniForce + "x blockiert (Software-Pacing an)");
            else SetCheck(3, g.IniEnabled ? 1 : 0, g.IniEnabled ? "In ReShade.ini aktiviert · " + g.MultText : "In ReShade.ini deaktiviert");
            if (!g.Running) SetCheck(4, -1, "Spiel läuft gerade nicht");
            else if (g.LoadState == 1) SetCheck(4, 1, "Spiel läuft · Addon von ReShade geladen");
            else if (g.LoadState < 0) SetCheck(4, 0, g.LoadState == -1 ? "Spiel läuft · Addon-Fehler (ReShade.log)" : "Spiel läuft · ReShade nicht geladen");
            else SetCheck(4, 2, "Spiel läuft · wird geprüft …");

            // Zeile 6: andere Addons / DLSS5
            List<string> names = g.ForeignAddons.Select(x => Path.GetFileNameWithoutExtension(x)).ToList();
            string slTxt = g.SlVersion != null ? "  ·  Streamline " + Util.VerText(g.SlVersion) : "";
            if (g.StrayAddons.Count > 0)
                SetCheck(5, 0, string.Join(", ", g.StrayAddons.Select(x => Path.GetFileNameWithoutExtension(x)).ToArray()) + " liegt außerhalb des AddonPath – wird NICHT geladen");
            else if (g.PausedAddons.Count > 0)
                SetCheck(5, 2, g.PausedAddons.Count + " Addon(s) pausiert – nur MFG wird geladen");
            else if (names.Count == 0)
                SetCheck(5, -1, "Keine weiteren ReShade-Addons" + slTxt);
            else
                SetCheck(5, g.ConflictWarning != null ? 2 : 1, (g.HasDlss5 ? "DLSS5 erkannt: " : "Weitere Addons: ") + string.Join(", ", names.ToArray()) + slTxt);
            if (g.HasDlss5) ckIcon[5].ForeColor = g.ConflictWarning != null || g.PausedAddons.Count > 0 ? Theme.Amber : Theme.Purple;
            string tt = "Addon-Ordner: " + (g.AddonDir ?? "–")
                + (names.Count > 0 ? "\nAktiv: " + string.Join(", ", g.ForeignAddons.Select(x => Path.GetFileName(x)).ToArray()) : "")
                + (g.PausedAddons.Count > 0 ? "\nPausiert: " + string.Join(", ", g.PausedAddons.Select(x => Path.GetFileName(x)).ToArray()) : "")
                + (g.SlVersion != null ? "\nStreamline: " + Util.VerText(g.SlVersion) : "")
                + (g.SrVersion != null ? "\nnvngx_dlss (Super Resolution): " + Util.VerText(g.SrVersion) : "")
                + (g.ConflictWarning != null ? "\n\n⚠ " + g.ConflictWarning : "");
            SetTip(ckText[5], tt);
            btnPause.Visible = g.ForeignAddons.Count > 0 || g.PausedAddons.Count > 0 || g.StrayAddons.Count > 0;
            btnPause.Text = g.StrayAddons.Count > 0 ? "In AddonPath holen" : g.PausedAddons.Count > 0 ? "Fortsetzen (" + g.PausedAddons.Count + ")" : "Andere pausieren";

            string repl = settings.Get("repl:" + g.Root);
            chkReplaceDll.Checked = repl.Length > 0 ? repl == "1" : !(g.HasDlss5 && g.DllOk && g.Backups.Count == 0);
            chkReplaceDll.Enabled = true;

            btnFixFlip.Visible = g.AddonInstalled && g.IniFlip;

            // Zeile 7: OptiScaler
            bool orderBad = g.OptiInstalled && Components.OptiOrderProblem(g.ExeDir);
            if (orderBad)
                SetCheck(6, 0, "OptiScaler-Menü blockiert – ReShade belegt dxgi.dll");
            else if (g.OptiInstalled && g.OptiTag.Length > 0)
                SetCheck(6, g.Outdated.Contains("OptiScaler") ? 2 : 1, "OptiScaler " + g.OptiTag + " · " + g.OptiProxy);
            else if (g.OptiInstalled) SetCheck(6, 2, "OptiScaler (manuell installiert)");
            else SetCheck(6, -1, "OptiScaler – optional");
            SetTip(ckText[6], g.OptiInstalled
                ? "OptiScaler-Menü im Spiel: Einfg (Insert). Bei DLSS-MFG keine zusätzliche Frame Generation in OptiScaler aktivieren."
                : "OptiScaler tauscht den Upscaler (z. B. DLSS ↔ FSR/XeSS) und bietet eigene Optionen. Für MFG nicht nötig.");
            cmbProxy.Visible = !g.OptiInstalled;
            btnOpti.Visible = true;
            btnOpti.Enabled = true;
            btnOpti.Text = !g.OptiInstalled ? "Installieren" : orderBad ? "Reparieren ▾" : g.Outdated.Contains("OptiScaler") ? "Update ▾" : "Verwalten ▾";
            bool rdxOk = RenoDX.Possible(g);
            cmbEngine.Visible = rdxOk;
            ckText[6].Width = rdxOk ? 150 : 232;
            if (rdxOk)
            {
                engineLock = true;
                cmbEngine.SelectedIndex = EngineFor(g) == "rdx" ? 1 : 0;
                engineLock = false;
            }
            if (rdxOk && EngineFor(g) == "rdx") UpdateRdxRow(g);
            else if (orderBad) SetTip(ckText[6], "ReShade ist dxgi.dll, OptiScaler läuft nur nebenher – dadurch erscheint das OptiScaler-Menü (Einfg) nicht.\nAbhilfe laut OptiScaler-Doku: OptiScaler wird dxgi.dll und lädt ReShade als ReShade64.dll (LoadReshade=true).");

            // Zeile 8: DLSS5-Route (Feeder / Bridge)
            string rname = g.FeedTag.Length > 0 || g.FeedPresent ? "DLSS5-Feeder" : g.BridgeTag.Length > 0 || g.BridgePresent ? "DLSS5-Bridge" : null;
            string rtag = g.FeedTag.Length > 0 ? g.FeedTag : g.BridgeTag;
            bool rOurs = rtag.Length > 0;
            if (rname == null)
            {
                if (g.Consumer != null && g.HasDlssnr)
                {
                    if (g.Running && g.NrState == 1) SetCheck(7, 1, "DLSS 5 AN · " + (g.NrMode.Length > 0 ? g.NrMode : "läuft") + " · " + g.NrHotkey + " schaltet");
                    else if (g.Running && g.NrState == 0) SetCheck(7, -1, "DLSS 5 aus – " + g.NrHotkey + " im Spiel schaltet ein");
                    else if (g.Running) SetCheck(7, 2, "DLSS 5 bereit – wartet auf erstes Bild");
                    else if (g.Consumer == "OptiScaler DLSS-NR" && g.NrToggleVk == 0) SetCheck(7, 2, "DLSS 5 bereit (OptiScaler) · kein Hotkey – „Verwalten ▾“ › F6 einrichten");
                    else SetCheck(7, 1, "DLSS 5 bereit (" + g.Consumer + ") · " + g.NrHotkey + " im Spiel");
                }
                else SetCheck(7, -1, "DLSS5-Route – optional");
            }
            else
            {
                bool ok = g.Consumer != null && g.HasDlssnr;
                SetCheck(7, ok && !g.Outdated.Contains("Feeder") && !g.Outdated.Contains("Bridge") ? 1 : 2, rname + (rOurs ? " " + rtag : " (manuell)") + (ok ? "" : " · Consumer fehlt"));
            }
            SetTip(ckText[7], "Neural-Consumer: " + (g.Consumer ?? "keiner gefunden") + "\nnvngx_dlssnr.dll: " + (g.HasDlssnr ? "vorhanden" : "fehlt")
                + "\n\nFeeder = DLSS-5-Neural-Rendering für Spiele ohne DLSS, Bridge = für DX11/Vulkan-Spiele mit DLSS. Nur eines von beiden verwenden.");
            cmbRoute.Visible = rname == null;
            btnRoute.Visible = true;
            btnRoute.Enabled = rname == null || rOurs;
            btnRoute.Text = rname == null ? "Installieren" : (g.Outdated.Contains("Feeder") || g.Outdated.Contains("Bridge")) ? "Update ▾" : "Verwalten ▾";

            btnInstall.Text = g.AddonInstalled ? "Änderungen anwenden" : "MFG installieren";
            btnPlay.Text = g.Running ? "● läuft" : "▶ Starten";
            btnPlay.Enabled = !g.Running && g.Exe != null;
            btnUninstall.Enabled = g.AddonInstalled || g.Backups.Count > 0;
            if (g.ExeDir != null) SetUiFromIni(Util.ReadIniSection(Path.Combine(g.ExeDir, "ReShade.ini")));
        }

        void UpdateFiles()
        {
            bool a = File.Exists(addonPath);
            fAddonIcon.Text = a ? "✓" : "✗"; fAddonIcon.ForeColor = a ? Theme.Accent : Theme.Red;
            string at = settings.Get("addon.tag");
            fAddonInfo.Text = a ? (at.Length > 0 ? at + " · " : "") + "bereit · " + File.GetLastWriteTime(addonPath).ToString("dd.MM.yyyy") : "fehlt – „Update“ lädt das neueste Release";
            fAddonInfo.ForeColor = a ? Theme.Text : Theme.Amber;

            bool d = File.Exists(dllPath);
            Version v = d ? Util.GetVersion(dllPath) : null;
            bool ok = d && v.Major >= 310;
            fDllIcon.Text = ok ? "✓" : "✗"; fDllIcon.ForeColor = ok ? Theme.Accent : Theme.Red;
            fDllInfo.Text = !d ? "fehlt – „Update“ lädt die neueste" : "Version " + Util.VerText(v) + (ok ? " · hinterlegt" : " – zu alt, 310+ nötig");
            fDllInfo.ForeColor = ok ? Theme.Text : Theme.Amber;

            string ot = settings.Get("opti.tag");
            bool o = ot.Length > 0 && File.Exists(Path.Combine(settings.Get("opti.root"), "OptiScaler.dll"));
            fOptiIcon.Text = o ? "✓" : "–"; fOptiIcon.ForeColor = o ? Theme.Accent : Theme.Gray;
            fOptiInfo.Text = o ? ot + " · bereit" : "optional – „Update“ lädt die neueste Version";
            fOptiInfo.ForeColor = o ? Theme.Text : Theme.Muted;

            string rv = settings.Get("rs.ver");
            bool rs = rv.Length > 0 && File.Exists(settings.Get("rs.setup"));
            fRsIcon.Text = rs ? "✓" : "–"; fRsIcon.ForeColor = rs ? Theme.Accent : Theme.Gray;
            bool r64 = File.Exists(settings.Get("rs.dll")), r32 = File.Exists(settings.Get("rs.dll32"));
            fRsInfo.Text = rs ? rv + " · " + (r64 && r32 ? "64+32-Bit hinterlegt" : r64 ? "64-Bit hinterlegt" : "nur Setup") + (Bundle.Rev(settings).Length > 0 ? " · mit MFG: " + Bundle.Rev(settings) : "") : "wird automatisch geladen";
            fRsInfo.ForeColor = rs ? Theme.Text : Theme.Muted;

            string ft = settings.Get("feed.tag");
            bool fe = ft.Length > 0 && File.Exists(Path.Combine(settings.Get("feed.root"), Components.FeedAddon));
            fFeedIcon.Text = fe ? "✓" : "–"; fFeedIcon.ForeColor = fe ? Theme.Accent : Theme.Gray;
            fFeedInfo.Text = fe ? ft + " · bereit" : "optional – für DLSS 5 in Spielen ohne DLSS";
            fFeedInfo.ForeColor = fe ? Theme.Text : Theme.Muted;

            string bt = settings.Get("bridge.tag");
            bool br = bt.Length > 0 && File.Exists(Path.Combine(Components.Dir, "bridge", Components.BridgeAddon));
            fBridgeIcon.Text = br ? "✓" : "–"; fBridgeIcon.ForeColor = br ? Theme.Accent : Theme.Gray;
            fBridgeInfo.Text = br ? bt + " · bereit" : "optional – für DLSS 5 in DX11-/Vulkan-Spielen";
            fBridgeInfo.ForeColor = br ? Theme.Text : Theme.Muted;

            string rt = settings.Get("rdx.tag");
            bool rx = rt.Length > 0 && File.Exists(Path.Combine(Components.Dir, "renodx", RenoDX.Addon));
            fRdxIcon.Text = rx ? "✓" : "–"; fRdxIcon.ForeColor = rx ? Theme.Accent : Theme.Gray;
            fRdxInfo.Text = rx ? RenoDX.ShortTag(rt) + " · bereit" : "optional – DLSS 5 als Alternative zu OptiScaler";
            fRdxInfo.ForeColor = rx ? Theme.Text : Theme.Muted;

            // Fertige Komponenten fett/grün, frisch geladene mit „NEU“
            Label[] infos = { fAddonInfo, fOptiInfo, fRsInfo, fFeedInfo, fBridgeInfo, fRdxInfo };
            Label[] icons = { fAddonIcon, fOptiIcon, fRsIcon, fFeedIcon, fBridgeIcon, fRdxIcon };
            string[] names = { "MFG-Addon", "OptiScaler", "ReShade", "DLSS5-Feeder", "DLSS5-Bridge", "RenoDX DLSS5" };
            for (int i = 0; i < infos.Length; i++)
            {
                bool okc = icons[i].Text == "✓";
                bool isNew;
                lock (newComps) isNew = newComps.Contains(names[i]);
                infos[i].Font = okc ? Theme.SmallBold : Theme.Small;
                if (okc) infos[i].ForeColor = isNew ? Theme.Amber : Theme.Accent;
                if (okc && isNew && !infos[i].Text.StartsWith("NEU")) infos[i].Text = "NEU · " + infos[i].Text;
            }
            fDllInfo.Font = ok ? Theme.SmallBold : Theme.Small;
            if (ok) fDllInfo.ForeColor = Theme.Accent;
            UpdateFold();
            if (header != null) header.Invalidate();
            TranslateTree(this);
        }

        // ================================================================ Einstellungen <-> UI
        Dictionary<string, string> UiValues()
        {
            int force = cmbForce.SelectedIndex <= 0 ? 0 : cmbForce.SelectedIndex + 1;
            int max = int.Parse((string)cmbMax.SelectedItem);
            if (force > max) max = force;
            Dictionary<string, string> v = new Dictionary<string, string>();
            v["Enabled"] = chkEnabled.Checked ? "1" : "0";
            v["MaxCount"] = max.ToString();
            v["ForceFlipMeteringOff"] = chkFlip.Checked ? "1" : "0";
            v["TemporalFix"] = chkTemporal.Checked ? "1" : "0";
            v["ForceMultiplier"] = force.ToString();
            v["RaiseFrameCeiling"] = chkCeiling.Checked ? "1" : "0";
            v["ForceOTAPlugins"] = chkOta.Checked ? "1" : "0";
            return v;
        }

        void SetUiFromIni(Dictionary<string, string> v)
        {
            if (v.Count == 0) return;
            string s;
            if (v.TryGetValue("MaxCount", out s) && cmbMax.Items.Contains(s)) cmbMax.SelectedItem = s;
            int f;
            if (v.TryGetValue("ForceMultiplier", out s) && int.TryParse(s, out f)) cmbForce.SelectedIndex = (f >= 2 && f <= 6) ? f - 1 : 0;
            if (v.TryGetValue("Enabled", out s)) chkEnabled.Checked = s == "1";
            if (v.TryGetValue("ForceFlipMeteringOff", out s)) chkFlip.Checked = s == "1";
            if (v.TryGetValue("TemporalFix", out s)) chkTemporal.Checked = s == "1";
            if (v.TryGetValue("RaiseFrameCeiling", out s)) chkCeiling.Checked = s == "1";
            if (v.TryGetValue("ForceOTAPlugins", out s)) chkOta.Checked = s == "1";
        }

        // ================================================================ Spiel / Ordner
        void OnAddFolder(object sender, EventArgs e)
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = I18n.T("Ordner wählen: den Ordner EINES Spiels oder einen Ordner mit mehreren Spielen (z. B. D:\\Spiele)");
                if (d.ShowDialog(this) != DialogResult.OK) return;
                DialogResult kind = Msg(this, "Was ist „" + d.SelectedPath + "“?\n\nJa = Ordner mit mehreren Spielen (jeder Unterordner ist ein Spiel – ideal für ältere Spiele ohne Launcher)\nNein = Ordner eines einzelnen Spiels", "Ordner hinzufügen", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (kind == DialogResult.Cancel) return;
                if (kind == DialogResult.Yes)
                {
                    List<string> libs = settings.Get("libdirs").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    if (!libs.Contains(d.SelectedPath, StringComparer.OrdinalIgnoreCase)) libs.Add(d.SelectedPath);
                    settings.Set("libdirs", string.Join("|", libs.ToArray()));
                    settings.Save();
                    Log("Spieleordner hinzugefügt: " + d.SelectedPath + " – Unterordner werden als Spiele erkannt.");
                    StartScan();
                    return;
                }
                List<string> folders = settings.Get("folders").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (!folders.Contains(d.SelectedPath, StringComparer.OrdinalIgnoreCase)) folders.Add(d.SelectedPath);
                settings.Set("folders", string.Join("|", folders.ToArray()));
                settings.Save();
                Log("Ordner hinzugefügt: " + d.SelectedPath);
                StartScan();
            }
        }

        void OnExePick(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null) return;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("Spiel-EXE wählen (neben dieser EXE liegt ReShade)");
                d.Filter = I18n.T("Programme (*.exe)|*.exe");
                d.InitialDirectory = g.ExeDir ?? g.Root;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                settings.Set("exe:" + g.Root, d.FileName);
                settings.Save();
                ScanGame(g, true);
                Log(g.Name + ": EXE gesetzt → " + d.FileName);
                RefreshList(g.Root);
            }
        }

        // ================================================================ Dateien: ReShade
        void OnReShade(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g != null && g.WrongProxy != null)
            {
                Guard(delegate
                {
                    string wrong = g.WrongProxy;
                    if (g.Running) throw new Exception("Bitte das Spiel zuerst beenden.");
                    string t = Components.FixReShadeProxy(g, Log);
                    Log("✓ " + g.Name + ": ReShade liegt jetzt als " + t + " neben der EXE (vorher " + wrong + "). Beim nächsten Start sollte das ReShade-Banner erscheinen (Menü: Pos1)."
                        + (g.Api.Contains("vermutet") ? " Im Spiel DirectX 12 als Grafik-API wählen – bei Vulkan lädt ReShade nur über den Vulkan-Layer des offiziellen Setups." : ""));
                    ScanGame(g, false);
                    RefreshList(g.Root);
                });
                return;
            }
            if (g != null && g.HasReShade && g.ExeDir != null) { ReShadeMenu(g); return; }
            if (g != null && g.ExeDir != null && !g.HasReShade)
            {
                if (g.Exe != null && !g.Analyzed) { bool b32; g.Api = Components.DetectApi(g.Exe, out b32); g.Is32 = b32; g.Analyzed = true; }
                if (Components.ReShadeProxyFor(g.Api) != null) { ReShadeChoice(g); return; }
            }
            OfficialReShadeSetup(g);
        }

        // ReShade vollautomatisch aus der Bibliothek des Tools (lädt sie vorher, falls nötig)
        // Noch kein ReShade im Spiel: Original oder unsere Fassung
        void ReShadeChoice(GameEntry g)
        {
            if (settings.Get("upd.repo").Length == 0 || g.AntiCheat != null) { ReShadeAuto(g, false); return; }
            ContextMenuStrip m = new ContextMenuStrip();
            MenuStyle.Head(m, "ReShade installieren");
            m.Items.Add("Original (mit Add-on-Support)").Click += delegate { ReShadeAuto(g, false); };
            m.Items.Add("ReShade mit MFG – unsere Fassung (Menü im Spiel: F8)").Click += delegate { ReShadeAuto(g, true); };
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Offizielles Setup starten").Click += delegate { OfficialReShadeSetup(g); };
            ShowMenu(m, btnRsGame);
        }

        // Unsere Fassung kommt immer über das Original: So führt „Original“ im selben Menü jederzeit zurück
        void InstallRs(GameEntry g, bool bundle)
        {
            if (bundle) NeedBundle();
            Components.InstallReShadeOnly(g, settings, Log, null);
            if (bundle) Bundle.Enable(g, Log);
        }

        void ReShadeAuto(GameEntry g, bool bundle)
        {
            if (g.Running) { Log("Bitte zuerst das Spiel beenden."); return; }
            string key = g.Is32 ? "rs.dll32" : "rs.dll";
            RunBg("ReShade", delegate
            {
                if (!File.Exists(settings.Get(key))) Components.UpdateReShade(settings, Log);
                List<string> plan = new List<string>();
                Components.InstallReShadeOnly(g, settings, Log, plan);
                if (bundle) plan.Add("Danach auf „ReShade mit MFG“ umschalten (das Original bleibt daneben liegen)");
                bool go = false;
                Invoke((MethodInvoker)delegate
                {
                    UpdateFiles();
                    go = Msg(this, "ReShade in „" + g.Name + "“ einrichten:\n\n• " + string.Join("\n• ", plan.ToArray()) + "\n\nFortfahren?", "ReShade installieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                });
                if (!go) return;
                InstallRs(g, bundle);
                Log("✓ " + g.Name + ": ReShade " + settings.Get("rs.ver") + " installiert. Beim Spielstart erscheint oben das ReShade-Banner.");
                Ui(delegate { ScanGame(g, false); RefreshList(g.Root); });
            }, delegate (Exception ex)
            {
                if (Msg(this, "ReShade konnte nicht automatisch eingerichtet werden:\n" + ex.Message + "\n\nStattdessen das offizielle ReShade-Setup starten?", "ReShade", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    OfficialReShadeSetup(g);
            });
        }

        void ReShadeMenu(GameEntry g)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            if (g.Outdated.Contains("ReShade"))
                m.Items.Add("ReShade aktualisieren auf " + settings.Get("rs.ver")).Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                        Components.UpdateReShadeInGame(g, settings, Log);
                        ScanGame(g, false);
                        RefreshList(g.Root);
                    });
                };
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            bool on = Bundle.Active(g);
            if (on || settings.Get("upd.repo").Length > 0)
            {
                MenuStyle.Head(m, "Fassung in diesem Spiel");
                ToolStripMenuItem orig = new ToolStripMenuItem("Original (mit Add-on-Support)");
                orig.Checked = !on; orig.Enabled = !g.Running;
                orig.Click += delegate { if (on) Guard(delegate { SetBundle(g, false, false); }); };
                ToolStripMenuItem own = new ToolStripMenuItem("ReShade mit MFG – unsere Fassung (Menü im Spiel: F8)");
                own.Checked = on; own.Enabled = on || (!g.Running && g.AntiCheat == null);
                own.Click += delegate { if (!on) Guard(delegate { SetBundle(g, true, false); }); };
                m.Items.Add(orig); m.Items.Add(own);
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add("ReShade.log öffnen").Click += delegate
            {
                string lg = Path.Combine(g.ExeDir, "ReShade.log");
                if (File.Exists(lg)) Process.Start("notepad.exe", "\"" + lg + "\""); else Log("Noch keine ReShade.log – das Spiel einmal starten.");
            };
            m.Items.Add("Hotkeys festlegen …").Click += delegate { ShowHotkeys(); };
            m.Items.Add("Offizielles Setup starten").Click += delegate { OfficialReShadeSetup(g); };
            if (Util.ReadManifest(g.ExeDir).Values.Any(v => v.StartsWith("rsinst|"))) m.Items.Add(new ToolStripSeparator());
            if (Util.ReadManifest(g.ExeDir).Values.Any(v => v.StartsWith("rsinst|"))) m.Items.Add("ReShade entfernen").Click += delegate
            {
                Guard(delegate
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    if (Msg(this, "ReShade aus „" + g.Name + "“ entfernen?", "ReShade entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Components.UninstallReShadeOnly(g, Log);
                    ScanGame(g, false);
                    RefreshList(g.Root);
                });
            };
            ShowMenu(m, btnRsGame);
        }

        void OfficialReShadeSetup(GameEntry g)
        {
            string exe = g != null ? g.Exe : null;
            if (g != null && g.HasDlss5 && Msg(this, "In „" + g.Name + "“ nutzt bereits ein DLSS5-Tool ReShade.\n\nIm ReShade-Setup nur „Update“ wählen – nicht „Uninstall“ und keine andere API, sonst funktioniert DLSS5 nicht mehr.\n\nSetup trotzdem starten?", "DLSS5 erkannt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            RunBg("ReShade-Download", delegate
            {
                Components.UpdateReShade(settings, Log);
                string setup = settings.Get("rs.setup");
                Ui(delegate
                {
                    UpdateFiles();
                    if (exe != null)
                    {
                        try { Clipboard.SetText(exe); } catch { }
                        Log("Pfad der Spiel-EXE ist in der Zwischenablage – im ReShade-Setup „Browse…“ wählen und einfügen (Strg+V).");
                    }
                    Log("Starte ReShade-Setup. Danach das Spiel hier erneut anklicken bzw. „Scannen“.");
                    Process.Start(setup);
                });
            }, delegate { Process.Start(Util.ReShadePage); });
        }

        // ================================================================ Dateien: Addon
        void OnAddonDownload(object sender, EventArgs e)
        {
            RunBg("Addon-Download", delegate
            {
                Components.UpdateAddon(settings, CacheDir, Log);
                Ui(delegate { addonPath = settings.Get("addon"); UpdateFiles(); RecheckAllGames(); });
            }, delegate
            {
                Log("Öffne die Release-Seite im Browser. Lade dort renodx-mfgunlock.addon64 – der Download-Ordner wird 5 Minuten überwacht.");
                Process.Start(Util.AddonPage);
                StartWatch("addon");
            });
        }

        // ================================================================ Sprache
        readonly Dictionary<Control, string> origText = new Dictionary<Control, string>();
        readonly Dictionary<Control, string> shownText = new Dictionary<Control, string>();
        readonly Dictionary<Control, string> origTip = new Dictionary<Control, string>();
        Button btnLang, btnPlay;

        void SetTip(Control c, string text)
        {
            origTip[c] = text;
            tip.SetToolTip(c, I18n.T(text));
        }

        DialogResult Msg(IWin32Window owner, string text, string caption, MessageBoxButtons b, MessageBoxIcon i)
        {
            return MessageBox.Show(owner, I18n.T(text), I18n.T(caption), b, i);
        }

        ContextMenuStrip lastMenu;

        void ShowMenu(ContextMenuStrip m, Control at)
        {
            TranslateItems(m.Items);
            MenuStyle.Apply(m);
            lastMenu = m;
            // Würde das Menü rechts aus dem Fenster ragen, schließt es rechtsbündig mit dem Knopf ab
            int w = m.GetPreferredSize(Size.Empty).Width, x = 0;
            if (PointToClient(at.PointToScreen(Point.Empty)).X + w > ClientSize.Width) x = at.Width - w;
            m.Show(at, new Point(x, at.Height + 2));
        }

        static void TranslateItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem it in items)
            {
                it.Text = I18n.T(it.Text);
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null && mi.DropDownItems.Count > 0) TranslateItems(mi.DropDownItems);
            }
        }

        // Übersetzt Beschriftungen; merkt sich den deutschen Ausgangstext, damit man jederzeit zurückschalten kann
        void TranslateTree(Control root)
        {
            if (root == null) return;
            bool skip = root is TextBox || root is ComboBox || root is ListView || root is Badge;
            if (!skip && !(root is Form) && !(root is Panel))
            {
                string shown;
                if (!shownText.TryGetValue(root, out shown) || shown != root.Text) origText[root] = root.Text;
                string o;
                if (origText.TryGetValue(root, out o))
                {
                    string target = I18n.T(o);
                    if (root.Text != target) root.Text = target;
                    shownText[root] = root.Text;
                }
            }
            foreach (Control c in root.Controls) TranslateTree(c);
        }

        void ApplyLanguage()
        {
            TranslateTree(this);
            foreach (KeyValuePair<Control, string> kv in origTip) tip.SetToolTip(kv.Key, I18n.T(kv.Value));
            int fi = cmbForce.SelectedIndex, ci = cmbChannel.SelectedIndex;
            cmbForce.Items[0] = I18n.T("Aus (Spiel wählt)");
            cmbChannel.Items[0] = I18n.T("Stabil");
            int vi = cmbView.SelectedIndex;
            string[] views = { "Ansicht: MFG", "Ansicht: Feeder", "Ansicht: Alle", "Ansicht: Mit Mods" };
            for (int k = 0; k < views.Length; k++) cmbView.Items[k] = I18n.T(views[k]);
            cmbView.SelectedIndex = vi;
            cmbForce.SelectedIndex = fi; cmbChannel.SelectedIndex = ci;
            Native.CueBanner(txtFilter, I18n.T("Suchen …"));
            if (btnLang != null) btnLang.Text = I18n.En ? "Language: EN" : "Sprache: DE";
            header.Invalidate();
            lv.Invalidate();
            badge.Invalidate();
            foreach (Control c in Controls) c.Invalidate(true);
        }

        void OnLang(object sender, EventArgs e)
        {
            I18n.En = !I18n.En;
            settings.Set("lang", I18n.En ? "en" : "de");
            settings.Save();
            UpdateFiles();
            UpdateDetail();
            UpdateCounts();
            ApplyLanguage();
            Log(I18n.En ? "Language: English" : "Sprache: Deutsch");
        }

    }
}
