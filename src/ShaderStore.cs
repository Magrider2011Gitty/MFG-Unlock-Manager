// MFG Unlock Manager – Shader-Speicher von Spielen und Grafiktreiber leeren
// Manche Spiele erneuern ihren Speicher nach einem Treiberwechsel nicht und bauen dann bei jedem Start alles neu.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MFGUnlockManager
{
    class ShaderPlace
    {
        public string Folder, Pattern;
        public bool Deep;
        public List<string> Files() { List<string> r = new List<string>(); Walk(Folder, r); return r; }
        void Walk(string dir, List<string> r)
        {
            try
            {
                DirectoryInfo d = new DirectoryInfo(dir);
                // Verknüpfte Ordner können woanders hinführen: nicht betreten
                if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return;
                r.AddRange(d.GetFiles(Pattern).Select(f => f.FullName));
                if (Deep) foreach (DirectoryInfo s in d.GetDirectories()) Walk(s.FullName, r);
            }
            catch { }
        }
    }

    static class ShaderStore
    {
        // Speicher, der nur diesem Spiel gehört
        public static List<ShaderPlace> For(GameEntry g)
        {
            List<ShaderPlace> r = new List<ShaderPlace>();
            if (g == null || g.Exe == null) return r;
            string exe = Path.GetFileName(g.Exe);
            foreach (ShaderRule s in Catalog.Data.Shaders)
                if (s.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) r.Add(new ShaderPlace { Folder = Environment.ExpandEnvironmentVariables(s.Folder), Pattern = s.Files, Deep = true });
            // Unreal Engine: …\<Projekt>\Binaries\Win64 → %LOCALAPPDATA%\<Projekt>\Saved\*.upipelinecache
            DirectoryInfo d = new DirectoryInfo(Path.GetDirectoryName(g.Exe));
            if (d.Parent != null && d.Parent.Parent != null && d.Parent.Name.Equals("Binaries", StringComparison.OrdinalIgnoreCase) && d.Name.StartsWith("Win", StringComparison.OrdinalIgnoreCase))
                r.Add(new ShaderPlace { Folder = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), d.Parent.Parent.Name), "Saved"), Pattern = "*.upipelinecache" });
            return r.Where(p => p.Files().Count > 0).ToList();
        }

        // Speicher des NVIDIA-Treibers, gemeinsam für alle Spiele
        public static List<ShaderPlace> Driver()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), low = Path.Combine(Path.GetDirectoryName(local) ?? local, "LocalLow");
            return new[] { Path.Combine(local, @"NVIDIA\DXCache"), Path.Combine(local, @"NVIDIA\GLCache"), Path.Combine(low, @"NVIDIA\PerDriverVersion\DXCache") }
                .Select(f => new ShaderPlace { Folder = f, Pattern = "*", Deep = true }).Where(p => p.Files().Count > 0).ToList();
        }

        public static string Size(IEnumerable<ShaderPlace> p, out int count)
        {
            long n = 0; count = 0;
            foreach (string f in p.SelectMany(x => x.Files())) try { n += new FileInfo(f).Length; count++; } catch { }
            return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.0") + " GB" : Math.Max(1, n >> 20) + " MB";
        }

        // Belegte Dateien bleiben liegen. Rückgabe: gelöscht, übrig
        public static KeyValuePair<int, int> Empty(IEnumerable<ShaderPlace> places)
        {
            int gone = 0, left = 0;
            foreach (string f in places.SelectMany(x => x.Files()).ToList())
                try { File.Delete(f); gone++; } catch { left++; }
            return new KeyValuePair<int, int>(gone, left);
        }
    }
}
