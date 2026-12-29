// MFG Unlock Manager – kleine Titelbilder für die Spieleliste
// Quelle ist nur, was schon auf dem PC liegt: der Bildspeicher von Steam, sonst das Symbol der Spiel-EXE. Nichts wird heruntergeladen.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace MFGUnlockManager
{
    static class Covers
    {
        public const int W = 26, H = 36;
        static readonly Dictionary<string, Bitmap> done = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string steam;
        public static Action Loaded;            // ein Bild ist fertig (kommt aus einem Hintergrund-Thread)
        public static string SteamDir { get { if (steam == null) steam = Find(); return steam; } set { steam = value; } }

        static string Find()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) return ((k == null ? null : k.GetValue("SteamPath") as string) ?? "").Replace('/', '\\'); }
            catch { return ""; }
        }

        // null = noch nicht da (wird im Hintergrund geladen)
        public static Bitmap Get(GameEntry g)
        {
            string key = g.AppId + "|" + (g.Exe ?? g.Root);
            lock (done)
            {
                Bitmap b;
                if (done.TryGetValue(key, out b)) return b;
                if (!busy.Add(key)) return null;
            }
            string app = g.Platform == "Steam" ? g.AppId : "", exe = g.Exe;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap b = null;
                try { b = FromSteam(app) ?? FromExe(exe); } catch { }
                lock (done) { done[key] = b; busy.Remove(key); }
                Action a = Loaded;
                if (b != null && a != null) a();
            });
            return null;
        }

        // Steam hat den Aufbau mehrfach geändert: <appid>_library_600x900.jpg, <appid>\library_600x900.jpg oder <appid>\<Prüfsumme>\library_…
        public static string SteamFile(string root, string app)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(app)) return null;
            string dir = Path.Combine(root, @"appcache\librarycache");
            if (!Directory.Exists(dir)) return null;
            List<string> all = Directory.GetFiles(dir, app + "_*.jpg").ToList();
            string own = Path.Combine(dir, app);
            if (Directory.Exists(own)) all.AddRange(Directory.GetFiles(own, "*.jpg", SearchOption.AllDirectories));
            foreach (string want in new[] { "library_600x900", "library_capsule", "library_header", "header" })
            {
                string f = all.Where(x => Path.GetFileName(x).IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 && Path.GetFileName(x).IndexOf("blur", StringComparison.OrdinalIgnoreCase) < 0).OrderBy(x => x.Length).FirstOrDefault();
                if (f != null) return f;
            }
            return null;
        }

        static Bitmap FromSteam(string app)
        {
            string f = SteamFile(SteamDir, app);
            if (f == null) return null;
            using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(f)))
            using (Image i = Image.FromStream(ms)) return Fit(i, true);
        }

        static Bitmap FromExe(string exe)
        {
            if (exe == null || !File.Exists(exe)) return null;
            using (Icon i = Icon.ExtractAssociatedIcon(exe))
            using (Bitmap b = i.ToBitmap()) return Fit(b, false);
        }

        // Titelbild füllt die Fläche (Ränder abgeschnitten), ein Symbol sitzt verkleinert in der Mitte
        static Bitmap Fit(Image i, bool fill)
        {
            Bitmap r = new Bitmap(W, H);
            using (Graphics g = Graphics.FromImage(r))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float k = fill ? Math.Max((float)W / i.Width, (float)H / i.Height) : Math.Min((float)W / i.Width, (float)H / i.Height);
                float w = i.Width * k, h = i.Height * k;
                g.DrawImage(i, new RectangleF((W - w) / 2, (H - h) / 2, w, h));
            }
            return r;
        }
    }
}
