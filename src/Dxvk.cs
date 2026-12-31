// MFG Unlock Manager – „DXVK mit MFG“: eigener DXVK-Build (DirectX 8/9 → Vulkan) als Alternative zu dgVoodoo2
//
// Setzt auf „ReShade mit MFG“ auf. Einschalten legt dgVoodoo und den ReShade-Proxy nur zur Seite (Endung .mfgdxvk),
// Ausschalten holt sie genau so zurück. ReShade lädt unser DXVK direkt aus dem Spielordner, ohne Eintrag in Windows.
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace MFGUnlockManager
{
    static class Dxvk
    {
        public const string Name = "DXVK mit MFG", Std = ".mfgdxvk", Layer = "MFG_ReShade.json", Conf = "dxvk.conf";
        static readonly string[] Names = { "d3d9-32.dll", "d3d8-32.dll", "d3d9-64.dll", "MFG_ReShade32.json", "MFG_ReShade64.json" };

        internal static string Folder { get { return Path.Combine(Components.Dir, "mfg-dxvk"); } }
        public static bool Ready { get { return Names.All(n => File.Exists(Path.Combine(Folder, n))); } }
        static string Bits(GameEntry g) { return g.Is32 ? "32" : "64"; }
        static string RsName(GameEntry g) { return "mfg-reshade" + Bits(g) + ".dll"; }

        // ------------------------------------------------------------ erkennen
        public static bool IsDxvkFile(string file)
        {
            try { return File.Exists(file) && string.Equals((FileVersionInfo.GetVersionInfo(file).ProductName ?? "").Trim(), "DXVK", StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static bool Active(string exeDir)
        {
            return exeDir != null && File.Exists(Path.Combine(exeDir, Layer)) && IsDxvkFile(Path.Combine(exeDir, "d3d9.dll"));
        }
        public static bool Active(GameEntry g) { return g != null && Active(g.ExeDir); }

        public static bool Suits(GameEntry g)
        {
            string api = g.Api ?? "";
            return Legacy.NeedsDgVoodoo(g) && (api.Contains("DX9") || (g.Is32 && api.Contains("DX8")));
        }

        // DXVK ist bei alten Spielen der übliche Weg. dgVoodoo2 bleibt, wo es schon liegt, wo DXVK nicht passt oder auf Wunsch.
        public static string WayKey(GameEntry g) { return "dx.way:" + g.Root; }
        public static bool Preferred(GameEntry g, Settings st)
        {
            if (Active(g)) return true;
            return Suits(g) && g.AntiCheat == null && st.Get("upd.repo").Length > 0 && st.Get(WayKey(g)) != "dgv" && !Legacy.HasDgVoodoo(g.ExeDir) && !RunsAsAdmin(g.Exe);
        }

        // Windows startet die EXE als Administrator? Dann übergeht der Vulkan-Loader ReShade aus dem Spielordner.
        public static bool RunsAsAdmin(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (RegistryKey k = hive.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers"))
                    {
                        string v = k == null ? null : k.GetValue(exe) as string;
                        if (v != null && v.IndexOf("RUNASADMIN", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        // ------------------------------------------------------------ laden
        public static bool Update(Settings st, Action<string> log)
        {
            string repo = st.Get("upd.repo");
            if (repo.Length == 0) throw new Exception("Keine Update-Quelle (GitHub-Repo) eingetragen – „DXVK mit MFG“ kommt von dort.");
            List<ReleaseAsset> a = Names.Select(w => Components.LatestTaggedAsset(repo, "mfg-dxvk-", n => n.Equals(w, StringComparison.OrdinalIgnoreCase) ? 3 : 0)).ToList();
            if (a.Any(x => x.Tag != a[0].Tag)) throw new Exception("„DXVK mit MFG“ " + a[0].Tag + " ist noch nicht vollständig hochgeladen – bitte in ein paar Minuten noch einmal versuchen.");
            if (st.Get("mdx.tag") == a[0].Tag && Ready) return false;
            Directory.CreateDirectory(Folder);
            for (int i = 0; i < Names.Length; i++) Components.Download(a[i], Path.Combine(Folder, Names[i] + ".download"), log);
            if (!Components.IsPe32(Path.Combine(Folder, Names[0] + ".download")) || !Components.IsPe32(Path.Combine(Folder, Names[1] + ".download")) || !Components.IsPe64(Path.Combine(Folder, Names[2] + ".download")))
                throw new Exception("„DXVK mit MFG“: Der Download ist beschädigt.");
            foreach (string n in Names)
            {
                string dest = Path.Combine(Folder, n);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(dest + ".download", dest);
            }
            st.Set("mdx.tag", a[0].Tag);
            st.Save();
            log("✓ DXVK mit MFG " + a[0].Tag.Replace("mfg-dxvk-", "") + " bereit.");
            return true;
        }

        // ------------------------------------------------------------ umschalten
        static void Park(string file)
        {
            if (!File.Exists(file)) return;
            if (File.Exists(file + Std)) File.Delete(file + Std);
            File.Move(file, file + Std);
            Profiles.Accept(file);
        }

        static void Put(string src, string dest)
        {
            Park(dest);
            File.Copy(src, dest);
            Profiles.Accept(dest);
        }

        public static void Enable(GameEntry g, Action<string> log)
        {
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            if (g.AntiCheat != null) throw new Exception("Gesperrt: Das Spiel nutzt " + g.AntiCheat + ". Ein eigener DXVK-Build kann dort zu einer Sperre führen.");
            if (Active(g)) return;
            Mods.Complete(g);
            if (!Ready) throw new Exception("„DXVK mit MFG“ ist noch nicht heruntergeladen.");
            if (!Suits(g)) throw new Exception("„DXVK mit MFG“ ist nur für Spiele mit DirectX 9 (32-Bit auch DirectX 8) gedacht.");
            if (RunsAsAdmin(g.Exe)) throw new Exception("Windows startet " + Path.GetFileName(g.Exe) + " als Administrator. Dann lädt Vulkan kein ReShade aus dem Spielordner. Bitte das Häkchen „Programm als Administrator ausführen“ in den Eigenschaften der EXE entfernen.");
            string rs = Bundle.FileIn(g.ExeDir);
            if (rs == null) throw new Exception("„DXVK mit MFG“ braucht „ReShade mit MFG“ – das bitte zuerst einschalten.");
            foreach (string n in new[] { "d3d9.dll", "d3d8.dll" })
            {
                string f = Path.Combine(g.ExeDir, n);
                if (File.Exists(f) && !Legacy.IsDgVoodoo(f) && !Bundle.IsBundleFile(f) && !IsDxvkFile(f)) throw new Exception(n + " gehört bereits einer anderen Mod – DXVK braucht diesen Namen.");
            }
            string own = Path.Combine(g.ExeDir, RsName(g)), b = Bits(g);
            bool dx8 = g.Is32 && (g.Api ?? "").Contains("DX8");
            try
            {
                File.Copy(rs, own, true);
                Profiles.Accept(own);
                Park(rs);
                Put(Path.Combine(Folder, "d3d9-" + b + ".dll"), Path.Combine(g.ExeDir, "d3d9.dll"));
                if (dx8) Put(Path.Combine(Folder, "d3d8-" + b + ".dll"), Path.Combine(g.ExeDir, "d3d8.dll"));
                Put(Path.Combine(Folder, "MFG_ReShade" + b + ".json"), Path.Combine(g.ExeDir, Layer));
                string conf = Path.Combine(g.ExeDir, Conf);
                Park(conf);
                File.WriteAllText(conf, "# Angelegt vom MFG Unlock Manager\r\n# Kein exklusives Vollbild: sonst kann der Feeder nicht mitlesen\r\ndxvk.allowFse = False\r\n", new UTF8Encoding(false));
                Profiles.Accept(conf);
            }
            catch
            {
                Restore(g);
                throw;
            }
            log("✓ " + g.Name + ": DXVK mit MFG eingerichtet – DirectX " + (dx8 ? "8/9" : "9") + " läuft jetzt über Vulkan. Menü (F8) und DLSS-5-Taste bleiben gleich.");
        }

        static void Restore(GameEntry g)
        {
            string d = g.ExeDir;
            foreach (string n in new[] { "d3d9.dll", "d3d8.dll" }) { string f = Path.Combine(d, n); if (IsDxvkFile(f)) { File.Delete(f); Profiles.Accept(f); } }
            foreach (string n in new[] { RsName(g), Layer, Conf }) { string f = Path.Combine(d, n); if (File.Exists(f)) { File.Delete(f); Profiles.Accept(f); } }
            foreach (string f in Directory.GetFiles(d, "*" + Std))
            {
                string dest = f.Substring(0, f.Length - Std.Length);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(f, dest);
                Profiles.Accept(dest);
            }
        }

        public static void Disable(GameEntry g, Action<string> log)
        {
            if (!Active(g)) return;
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            if (Directory.GetFiles(g.ExeDir, "*.dll" + Std).Length == 0) throw new Exception("Die zur Seite gelegten Dateien (" + Std + ") fehlen – DXVK bleibt, damit ReShade nicht verloren geht.");
            Restore(g);
            log("✓ " + g.Name + ": DXVK ausgeschaltet, vorherige Dateien wieder da.");
        }

        // ------------------------------------------------------------ aktuell halten
        static bool Same(string a, string b)
        {
            FileInfo x = new FileInfo(a), y = new FileInfo(b);
            return x.Exists && y.Exists && x.Length == y.Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }

        static IEnumerable<KeyValuePair<string, string>> Files(GameEntry g)
        {
            string b = Bits(g);
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            r.Add(new KeyValuePair<string, string>(Path.Combine(Folder, "d3d9-" + b + ".dll"), Path.Combine(g.ExeDir, "d3d9.dll")));
            if (g.Is32 && IsDxvkFile(Path.Combine(g.ExeDir, "d3d8.dll"))) r.Add(new KeyValuePair<string, string>(Path.Combine(Folder, "d3d8-32.dll"), Path.Combine(g.ExeDir, "d3d8.dll")));
            r.Add(new KeyValuePair<string, string>(Path.Combine(Folder, "MFG_ReShade" + b + ".json"), Path.Combine(g.ExeDir, Layer)));
            return r;
        }

        public static bool Outdated(GameEntry g)
        {
            try { return Ready && Active(g) && Files(g).Any(p => !Same(p.Key, p.Value)); }
            catch { return false; }
        }

        public static void Refresh(GameEntry g, Settings st, Action<string> log)
        {
            if (!Active(g)) return;
            foreach (KeyValuePair<string, string> p in Files(g)) { File.Copy(p.Key, p.Value, true); Profiles.Accept(p.Value); }
            log("DXVK mit MFG in " + g.Name + " aktualisiert (" + st.Get("mdx.tag").Replace("mfg-dxvk-", "") + ").");
        }

        // ------------------------------------------------------------ Diagnose
        // Hat statt unserem ein fremdes ReShade (Vulkan-Schicht in Windows) das Spiel übernommen? Liefert dessen Pfad.
        public static string ForeignReShade(GameEntry g, string rsText)
        {
            return Active(g) ? LogParse.ForeignReShade(rsText, g.ExeDir) : null;
        }

        static string ReadAll(string f)
        {
            using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(fs)) return r.ReadToEnd();
        }

        public static void Describe(StringBuilder sb, GameEntry g)
        {
            if (!Active(g)) return;
            sb.AppendLine("DirectX-9-Übersetzer: DXVK mit MFG (DirectX 9 → Vulkan, eigener Build)");
            string log = Path.Combine(g.ExeDir, Path.GetFileNameWithoutExtension(g.Exe) + "_d3d9.log"), rs = Path.Combine(g.ExeDir, "ReShade.log");
            if (!File.Exists(log)) sb.AppendLine("  noch kein DXVK-Log – Spiel einmal starten.");
            else
            {
                string t = "";
                try { t = ReadAll(log); } catch { }
                foreach (string l in t.Split('\n').Where(x => x.Contains("DXVK: v") || x.Contains("Found device:") || x.StartsWith("err:")).Distinct().Take(12)) sb.AppendLine("  " + l.Trim());
                bool layer = t.Contains("MFG_ReShade.json from the game folder");
                // ReShade.log wird bei jedem Start neu geschrieben; über DXVK steht dort der Vulkan-Aufruf
                bool loaded = false;
                string foreign = null;
                try { loaded = File.Exists(rs) && File.GetLastWriteTime(rs) > File.GetLastWriteTime(log).AddHours(-6) && ReadAll(rs).Contains("vkCreateInstance"); if (loaded) foreign = ForeignReShade(g, ReadAll(rs)); } catch { }
                if (foreign != null) sb.AppendLine("  ✗ Ein anderes, in Windows eingetragenes ReShade war schneller: " + foreign + " – darin fehlen Feeder, Probe und Menü. Bitte bei „Komponenten“ auf „Update“ klicken; ab Revision 2 übergeht DXVK mit MFG es im Spiel.");
                else if (layer && !loaded) sb.AppendLine("  ✗ DXVK läuft, aber ReShade wurde nicht geladen. Häufigste Ursache: Steam oder das Spiel läuft als Administrator – bitte normal starten.");
                else if (layer) sb.AppendLine("  ✓ ReShade wird aus dem Spielordner geladen.");
            }
            if (RunsAsAdmin(g.Exe)) sb.AppendLine("  ✗ Die EXE ist auf „als Administrator ausführen“ gestellt – dann lädt Vulkan kein ReShade aus dem Spielordner.");
            sb.AppendLine();
        }
    }
}
