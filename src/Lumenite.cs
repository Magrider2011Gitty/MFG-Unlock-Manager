// MFG Unlock Manager – Bewegungsvektoren für den Feeder: LumeniteFX Kernel automatisch einrichten
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Lumenite
    {
        public const string Repo = "umar-afzaal/LumeniteFX";
        public const string Fx = "lumenite_Kernel.fx";
        public const int Provider = 3;   // DLSS5_MV_PROVIDER=3 → LumeniteFX Kernel

        // Repository als ZIP laden (Release falls vorhanden, sonst Haupt-Branch) und den Kernel samt Includes im Cache ablegen
        public static bool Update(Settings st, Action<string> log)
        {
            string root = st.Get("lum.root");
            if (root.Length > 0 && File.Exists(Path.Combine(root, "Shaders", Fx)) && (DateTime.Now - File.GetLastWriteTime(Path.Combine(root, Fx))).TotalDays < 7) return false;
            string baseDir = Path.Combine(Components.Dir, "lumenite");
            string zip = Path.Combine(baseDir, "LumeniteFX.zip");
            Directory.CreateDirectory(baseDir);
            Exception last = null;
            string tag = "";
            try
            {
                ReleaseAsset a = Components.LatestAsset(Repo, 0, n => n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 2 : 0);
                Components.Download(a, zip, log);
                tag = a.Tag;
            }
            catch (Exception ex)
            {
                last = ex;
                // keine Releases → Quellcode des Standard-Branches (bei LumeniteFX „mainline“)
                foreach (string url in new[] { "https://github.com/" + Repo + "/archive/HEAD.zip",
                    "https://codeload.github.com/" + Repo + "/zip/refs/heads/mainline",
                    "https://codeload.github.com/" + Repo + "/zip/refs/heads/main",
                    "https://codeload.github.com/" + Repo + "/zip/refs/heads/master" })
                {
                    try { Util.DownloadFile(url, zip); last = null; tag = "HEAD"; break; }
                    catch (Exception ex2) { last = ex2; }
                }
            }
            if (last != null) throw new Exception("LumeniteFX konnte nicht geladen werden: " + last.Message);
            string ext = Path.Combine(baseDir, "extract");
            if (Directory.Exists(ext)) Directory.Delete(ext, true);
            Components.Extract(zip, ext, log);
            string fx = Util.FindFiles(ext, Fx, 6).FirstOrDefault();
            if (fx == null) throw new Exception(Fx + " im LumeniteFX-Paket nicht gefunden.");
            fx = Path.GetFullPath(fx);
            // Kernel + alle (rekursiv) eingebundenen Dateien relativ zum Shader-Ordner sammeln
            string cur = Path.Combine(baseDir, "current");
            if (Directory.Exists(cur)) Directory.Delete(cur, true);
            string curSh = Path.Combine(cur, "Shaders"), curTx = Path.Combine(cur, "Textures");
            Directory.CreateDirectory(curSh);
            Directory.CreateDirectory(curTx);
            // Texturen (z. B. lumenite_bluenoise256.png) gehören nach reshade-shaders\Textures
            foreach (string img in Util.FindFiles(ext, "*.png", 6).Concat(Util.FindFiles(ext, "*.dds", 6)))
                if (Path.GetFileName(img).ToLowerInvariant().Contains("lumenite") || img.IndexOf("Textures", StringComparison.OrdinalIgnoreCase) >= 0)
                    File.Copy(img, Path.Combine(curTx, Path.GetFileName(img)), true);
            // Basis = Ordner „Shaders“ des Pakets (Includes können in Unterordnern liegen)
            string fxDir = Path.GetDirectoryName(fx);
            for (string d = fxDir; d != null && d.Length > ext.Length; d = Path.GetDirectoryName(d))
                if (Path.GetFileName(d).Equals("Shaders", StringComparison.OrdinalIgnoreCase)) { fxDir = d; break; }
            Queue<string> todo = new Queue<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            todo.Enqueue(fx);
            while (todo.Count > 0)
            {
                string f = todo.Dequeue();
                if (!seen.Add(f)) continue;
                string rel = f.Substring(fxDir.Length).TrimStart('\\', '/');
                string dest = Path.Combine(curSh, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(f, dest, true);
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "^\\s*#\\s*include\\s+\"([^\"]+)\"", RegexOptions.Multiline))
                {
                    string inc = m.Groups[1].Value.Replace('/', '\\');
                    string p = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f), inc));
                    if (!File.Exists(p)) p = Path.GetFullPath(Path.Combine(fxDir, inc));
                    if (!File.Exists(p)) p = Path.GetFullPath(Path.Combine(fxDir, "include", Path.GetFileName(inc)));
                    if (File.Exists(p) && p.StartsWith(fxDir, StringComparison.OrdinalIgnoreCase)) todo.Enqueue(p);   // ReShade.fxh u. ä. kommen vom Tool selbst
                }
            }
            try { File.Delete(zip); Directory.Delete(ext, true); } catch { }
            st.Set("lum.root", cur);
            st.Set("lum.tag", tag);
            st.Save();
            log("✓ LumeniteFX Kernel bereit (" + (seen.Count - 1) + " Include-Dateien).");
            return true;
        }

        public static string Technique()
        {
            return "Lumenite_Kernel";
        }

        static string TechniqueFrom(string fx)
        {
            try
            {
                Match m = Regex.Match(File.ReadAllText(fx), @"^\s*technique\s+(\w+)", RegexOptions.Multiline);
                if (m.Success) return m.Groups[1].Value;
            }
            catch { }
            return Technique();
        }

        // Kernel ins Spiel kopieren und das ReShade-Preset einstellen (Provider 3, Kernel vor DLSS5_Feed)
        public static void Install(GameEntry g, Settings st, Dictionary<string, string> man, Action<string> say, Action<string> log, bool dry)
        {
            if (dry)
            {
                say("Bewegungsvektoren: LumeniteFX Kernel (" + Repo + ") → reshade-shaders\\Shaders, DLSS5_MV_PROVIDER=3, Kernel vor „DLSS 5 Feed“");
                return;
            }
            string root = st.Get("lum.root");
            if (root.Length == 0 || !File.Exists(Path.Combine(root, "Shaders", Fx))) { Update(st, log); root = st.Get("lum.root"); }
            foreach (string part in new[] { "Shaders", "Textures" })
            {
                string src = Path.Combine(root, part);
                if (!Directory.Exists(src)) continue;
                foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(src.Length).TrimStart('\\');
                    Components.Place(f, Path.Combine(g.ExeDir, "reshade-shaders", part, rel), "feed", man, say, false, "LumeniteFX " + part + "\\" + rel);
                }
            }
            ConfigurePreset(g, TechniqueFrom(Path.Combine(root, "Shaders", Fx)) + "@" + Fx, log);
        }

        // ReShadePreset.ini: PreprocessorDefinitions DLSS5_MV_PROVIDER=3; Techniques/TechniqueSorting mit Kernel direkt vor der Feeder-Technik
        public static void ConfigurePreset(GameEntry g, string lumTech, Action<string> log)
        {
            string preset = FeedPanel.PresetPath(g);
            string feedTech = FeedPanel.FeedTechnique(g) ?? "DLSS5_Feed@DLSS5_Feed.fx";
            List<string> lines = File.Exists(preset) ? File.ReadAllLines(preset).ToList() : new List<string>();
            int fs = lines.FindIndex(l => l.TrimStart().StartsWith("["));
            if (fs < 0) fs = lines.Count;
            Func<string, int> find = key =>
            {
                for (int i = 0; i < fs; i++) if (Regex.IsMatch(lines[i], "^\\s*" + key + "\\s*=", RegexOptions.IgnoreCase)) return i;
                return -1;
            };
            Action<string, string> set = (key, val) =>
            {
                int i = find(key);
                if (i >= 0) lines[i] = key + "=" + val;
                else { lines.Insert(0, key + "=" + val); fs++; }
            };
            Func<string, List<string>> list = key =>
            {
                int i = find(key);
                if (i < 0) return new List<string>();
                string v = lines[i].Substring(lines[i].IndexOf('=') + 1);
                return v.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            };

            List<string> defs = list("PreprocessorDefinitions").Where(x => !x.StartsWith("DLSS5_MV_PROVIDER", StringComparison.OrdinalIgnoreCase)).ToList();
            defs.Add("DLSS5_MV_PROVIDER=" + Provider);
            set("PreprocessorDefinitions", string.Join(",", defs.ToArray()));

            foreach (string key in new[] { "Techniques", "TechniqueSorting" })
            {
                List<string> t = list(key).Where(x => !x.Equals(lumTech, StringComparison.OrdinalIgnoreCase) && !x.Equals(feedTech, StringComparison.OrdinalIgnoreCase)).ToList();
                t.Add(lumTech);
                t.Add(feedTech);
                set(key, string.Join(",", t.ToArray()));
            }
            if (File.Exists(preset) && !File.Exists(preset + Util.BackupExt)) File.Copy(preset, preset + Util.BackupExt);
            File.WriteAllLines(preset, lines.ToArray(), new UTF8Encoding(false));
            log("ReShade-Preset: DLSS5_MV_PROVIDER=" + Provider + ", „" + lumTech.Split('@')[0] + "“ und „" + feedTech.Split('@')[0] + "“ aktiviert (Kernel zuerst).");
        }
    }
}
