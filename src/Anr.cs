// MFG Unlock Manager – Apex Neural Rendering (ANR) von Apex Compute als Ersatz für das MFG-Addon
//
// Ein eigenes neuronales Netz für Zwischenbilder, bis 6x, auf jeder Karte. Das Paket ist nicht offen lizenziert: Es kommt
// immer direkt vom Hersteller und liegt weder in unserem Repo noch in unseren Releases.
// Eine _nvngx.dll neben der EXE fängt die DLSS-Aufrufe des Spiels ab; was abgeschaltet ist, reicht sie an NVIDIA weiter.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Anr
    {
        public const string Name = "ANR", Dll = "_nvngx.dll", Sub = "anr";
        static string Folder { get { return Path.Combine(Components.Dir, "anr"); } }
        static string Pkg { get { return Path.Combine(Folder, "game"); } }
        public static bool Ready { get { return File.Exists(Path.Combine(Pkg, Dll)) && File.Exists(Path.Combine(Pkg, Sub, "anr.ini")); } }
        static string IniOf(GameEntry g) { return Path.Combine(g.ExeDir, Sub, "anr.ini"); }

        public static string Why(GameEntry g)
        {
            if (g.ExeDir == null) return "keine Spiel-EXE bekannt";
            bool feeder = (g.FeedPresent || g.FeedTag.Length > 0) && !Bundle.NativeFiles(g);   // bei eigenem DLSS hält sich der Feeder heraus
            bool foreign = g.AltFg != "anr" && (File.Exists(Path.Combine(g.ExeDir, Dll)) || Directory.Exists(Path.Combine(g.ExeDir, Sub)));
            return AltFgRule.WhyAnr(g.Is32, g.Api, g.AntiCheat != null, feeder, g.HasFg, foreign);
        }

        public static bool Update(Settings st, Action<string> log)
        {
            string repo = Catalog.Repo("anr");
            Func<string, int> pick = n => Regex.IsMatch(n, @"^anr-[\d.]+-standalone\.zip$", RegexOptions.IgnoreCase) ? 3 : 0;
            ReleaseAsset a;
            try { a = Components.LatestAsset(repo, 0, pick); }
            catch (System.Net.WebException) { throw; }
            catch { a = Components.LatestTaggedAsset(repo, "v", pick); }   // „neuestes“ Release ohne dieses Paket
            if (st.Get("anr.tag") == a.Tag && Ready) return false;
            string zip = Path.Combine(Components.Dir, "anr-laden", a.Name), neu = Folder + ".neu";
            log("Lade ANR " + a.Tag + " von Apex Compute (" + a.Name + ") …");
            Components.Download(a, zip, log);
            Components.Extract(zip, neu, log);
            string dll = Path.Combine(neu, "game", Dll);
            if (!Components.IsPe64(dll) || !File.Exists(Path.Combine(neu, "game", Sub, "anr.ini"))) { Directory.Delete(neu, true); throw new Exception("Das ANR-Paket ist anders aufgebaut als erwartet – nichts geändert."); }
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.Move(neu, Folder);
            try { Directory.Delete(Path.GetDirectoryName(zip), true); } catch { }
            st.Set("anr.tag", a.Tag); st.Save();
            log("✓ ANR " + a.Tag + " bereit.");
            return true;
        }

        static IEnumerable<string> Files() { return Directory.GetFiles(Pkg, "*", SearchOption.AllDirectories).Select(f => f.Substring(Pkg.Length).TrimStart('\\')); }

        public static void Install(GameEntry g, Settings st, Action<string> log)
        {
            if (!Ready) throw new Exception("ANR ist noch nicht heruntergeladen.");
            string ini = IniOf(g), keep = File.Exists(ini) ? File.ReadAllText(ini) : null;
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            // Eine neue Fassung bringt andere Rechendateien mit; alte dürfen nicht dazwischen liegen
            foreach (string f in man.Where(x => x.Value.StartsWith("anrdatei|")).Select(x => x.Key).ToList()) { if (File.Exists(f)) File.Delete(f); man.Remove(f); }
            foreach (string rel in Files())
            {
                string dest = Path.Combine(g.ExeDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                man[dest] = "anrdatei|" + st.Get("anr.tag");
                Util.WriteManifest(g.ExeDir, man);   // vor dem Kopieren: Bricht es ab, findet der Rückweg jede Datei
                File.Copy(Path.Combine(Pkg, rel), dest, true);
                Profiles.Accept(dest);
            }
            if (keep != null) File.WriteAllText(ini, keep);
            else
            {
                // Nur die Frame Generation; Hochskalieren und Raytracing-Filter bleiben bei NVIDIA, damit DLSS 5 (RenoDX) dort weiter ansetzt
                Set(ini, "sr", "0"); Set(ini, "rr", "0"); Set(ini, "fg", "1");
                // F6 und F7 starten dort Aufnahmen (viele GB). Bei uns schalten sie DLSS 5
                Set(ini, "record", "0"); Set(ini, "record_key", ""); Set(ini, "capture_key", "");
            }
            Profiles.Accept(ini);
        }

        // Die Datei hat keine Abschnitte, die [Name]-Suche von Ini passt deshalb nicht
        static void Set(string ini, string key, string value)
        {
            List<string> l = File.ReadAllLines(ini).ToList();
            int i = l.FindIndex(x => Regex.IsMatch(x, @"^\s*" + key + @"\s*="));
            if (i >= 0) l[i] = key + " = " + value; else l.Add(key + " = " + value);
            File.WriteAllLines(ini, l.ToArray());
        }
        public static string Get(string ini, string key)
        {
            if (!File.Exists(ini)) return null;
            Match m = File.ReadAllLines(ini).Select(x => Regex.Match(x, @"^\s*" + key + @"\s*=\s*(.*?)\s*$")).FirstOrDefault(x => x.Success);
            return m == null ? null : m.Groups[1].Value;
        }

        public static bool Hud(GameEntry g) { return Get(IniOf(g), "overlay") != "0"; }
        public static void SetHud(GameEntry g, bool on) { Set(IniOf(g), "overlay", on ? "1" : "0"); Profiles.Accept(IniOf(g)); }

        public static void Remove(GameEntry g, Dictionary<string, string> man)
        {
            foreach (string f in man.Where(x => x.Value.StartsWith("anrdatei|")).Select(x => x.Key).ToList()) { if (File.Exists(f)) File.Delete(f); man.Remove(f); }
            string d = Path.Combine(g.ExeDir, Sub);
            if (Directory.Exists(d)) Directory.Delete(d, true);   // Einstellungen, Protokolle; der Ordner war vorher nicht da (Why)
        }

        public static bool Outdated(GameEntry g, Settings st, Dictionary<string, string> man)
        {
            string v;
            return Ready && man.TryGetValue(Path.Combine(g.ExeDir, Dll), out v) && v.StartsWith("anrdatei|") && v.Substring(9) != st.Get("anr.tag");
        }

        public static List<string> Describe(GameEntry g)
        {
            List<string> r = new List<string>();
            string ini = IniOf(g), d = Path.GetDirectoryName(ini), v;
            Util.ReadManifest(g.ExeDir).TryGetValue(Path.Combine(g.ExeDir, Dll), out v);
            r.Add("  Fassung " + (v == null ? "?" : v.Substring(9)) + ", anr.ini: " + string.Join(", ", new[] { "fg", "sr", "rr", "record", "overlay" }.Select(k => k + "=" + (Get(ini, k) ?? "fehlt")).ToArray()));
            FileInfo log = Directory.Exists(d) ? new DirectoryInfo(d).GetFiles("anr-*.log").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            if (log == null) { r.Add("  noch kein ANR-Protokoll – Spiel starten und dort DLSS Frame Generation einschalten."); return r; }
            r.Add("  Protokoll " + log.Name + ":");
            string[] all;
            using (FileStream fs = new FileStream(log.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs)) all = sr.ReadToEnd().Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            List<string> bad = all.Where(x => Regex.IsMatch(x, "fail|error|does not run|unavailable|exception|fallback", RegexOptions.IgnoreCase)).Take(12).ToList();
            foreach (string x in all.Take(14).Concat(bad).Concat(all.Skip(Math.Max(14, all.Length - 14))).Distinct()) r.Add("    " + (x.Length > 260 ? x.Substring(0, 260) + " …" : x));
            return r;
        }
    }
}
