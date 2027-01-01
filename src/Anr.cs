// MFG Unlock Manager – Apex Neural Rendering (ANR) von Apex Compute als Ersatz für das MFG-Addon
//
// Ein eigenes neuronales Netz für Zwischenbilder, bis 6x, auf jeder Karte. Das Paket ist nicht offen lizenziert: Es kommt
// immer direkt vom Hersteller und liegt weder in unserem Repo noch in unseren Releases.
//
// Der Weg ins Spiel führt über unseren eigenen OptiScaler (optiscaler-neu), der ANR aus OptiScaler\custom lädt. Die einfache
// Fassung des Herstellers (eine _nvngx.dll neben der EXE, so noch in 3.73) lehnt Streamline ab, weil NVIDIA sie nicht signiert hat.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Anr
    {
        public const string Name = "ANR", Provider = "Apex Neural Rendering", OptiPrefix = "mfg-optineu-";
        const string OldDll = "_nvngx.dll", OldSub = "anr", OldMark = "anrdatei|", MetaKey = "meta:anr";
        static string Folder { get { return Path.Combine(Components.Dir, "anr"); } }
        static string Pkg { get { return Path.Combine(Folder, Provider, "dlssg"); } }   // nur die Frame Generation
        static string OptiFolder { get { return Path.Combine(Components.Dir, "optiscaler-anr"); } }
        public static bool Ready { get { return File.Exists(Path.Combine(Pkg, "nvngx_dlssg.dll")) && File.Exists(Path.Combine(Pkg, "nr_fg.ini")) && File.Exists(Path.Combine(OptiFolder, "OptiScaler.dll")); } }
        static string Dest(GameEntry g) { return Path.Combine(g.ExeDir, "OptiScaler", "custom", Provider, "dlssg"); }
        static string IniOf(GameEntry g) { return Path.Combine(Dest(g), "nr_fg.ini"); }
        static string Tag(Settings st) { return st.Get("anr.tag") + " + " + st.Get("anropti.tag").Replace(OptiPrefix, "OptiScaler "); }

        public static string Why(GameEntry g)
        {
            if (g.ExeDir == null) return "keine Spiel-EXE bekannt";
            bool feeder = (g.FeedPresent || g.FeedTag.Length > 0) && !Bundle.NativeFiles(g);   // bei eigenem DLSS hält sich der Feeder heraus
            bool opti = g.OptiInstalled && g.AltFg != "anr" && g.AltFg != "fsr" && g.AltFg != "xess";
            return AltFgRule.WhyAnr(g.Is32, g.Api, g.AntiCheat != null, feeder, g.HasFg, opti);
        }

        public static bool Update(Settings st, Action<string> log)
        {
            bool any = false;
            string repo = Catalog.Repo("anr");
            Func<string, int> pick = n => Regex.IsMatch(n, @"^anr-[\d.]+-optiscaler-addon\.zip$", RegexOptions.IgnoreCase) ? 3 : 0;
            ReleaseAsset a;
            try { a = Components.LatestAsset(repo, 0, pick); }
            catch (System.Net.WebException) { throw; }
            catch { a = Components.LatestTaggedAsset(repo, "v", pick); }   // „neuestes“ Release ohne dieses Paket
            if (st.Get("anr.tag") != a.Tag || !File.Exists(Path.Combine(Pkg, "nvngx_dlssg.dll")))
            {
                log("Lade ANR " + a.Tag + " von Apex Compute (" + a.Name + ") …");
                Fetch(a, Folder, log, d => Components.IsPe64(Path.Combine(d, Provider, "dlssg", "nvngx_dlssg.dll")) && File.Exists(Path.Combine(d, Provider, "dlssg", "nr_fg.ini")));
                try { string sr = Path.Combine(Folder, Provider, "dlss"); if (Directory.Exists(sr)) Directory.Delete(sr, true); } catch { }   // Hochskalieren bleibt bei NVIDIA
                st.Set("anr.tag", a.Tag); st.Save(); any = true;
            }
            string own = st.Get("upd.repo");
            if (own.Length == 0) { if (Ready) return any; throw new Exception("Für ANR fehlt die Update-Adresse des Tools."); }
            ReleaseAsset o = Components.LatestTaggedAsset(own, OptiPrefix, n => Regex.IsMatch(n, @"^OptiScaler-ANR-.*\.zip$", RegexOptions.IgnoreCase) ? 3 : 0);
            if (st.Get("anropti.tag") != o.Tag || !File.Exists(Path.Combine(OptiFolder, "OptiScaler.dll")))
            {
                log("Lade unseren OptiScaler für ANR (" + o.Name + ") …");
                Fetch(o, OptiFolder, log, d => Components.IsPe64(Path.Combine(d, "OptiScaler.dll")) && File.Exists(Path.Combine(d, "OptiScaler.ini")));
                st.Set("anropti.tag", o.Tag); st.Save(); any = true;
            }
            if (any) log("✓ ANR bereit: " + Tag(st) + ".");
            return any;
        }

        static void Fetch(ReleaseAsset a, string folder, Action<string> log, Func<string, bool> good)
        {
            string zip = Path.Combine(Components.Dir, "anr-laden", a.Name), neu = folder + ".neu";
            Components.Download(a, zip, log);
            Components.Extract(zip, neu, log);
            if (!good(neu)) { Directory.Delete(neu, true); throw new Exception("Das Paket " + a.Name + " ist anders aufgebaut als erwartet – nichts geändert."); }
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.Move(neu, folder);
            try { Directory.Delete(Path.GetDirectoryName(zip), true); } catch { }
        }

        public static void Install(GameEntry g, Settings st, Action<string> log)
        {
            if (!Ready) throw new Exception("ANR ist noch nicht heruntergeladen.");
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            if (RemoveOld(g, man)) Util.WriteManifest(g.ExeDir, man);
            string ini = IniOf(g), keep = File.Exists(ini) ? File.ReadAllText(ini) : null, oi = Path.Combine(g.ExeDir, "OptiScaler.ini");
            bool fresh = Components.OptiMeta(man) == null;
            Components.InstallOptiFrom(g, OptiFolder, st.Get("anropti.tag"), "Auto", log, null);
            man = Util.ReadManifest(g.ExeDir);
            // Eine neue Fassung bringt andere Rechendateien mit; alte dürfen nicht dazwischen liegen
            string dest = Dest(g);
            foreach (string f in man.Keys.Where(k => k.StartsWith(dest + "\\", StringComparison.OrdinalIgnoreCase)).ToList()) { if (File.Exists(f)) File.Delete(f); man.Remove(f); }
            foreach (string src in Directory.GetFiles(Pkg, "*", SearchOption.AllDirectories))
            {
                string f = Path.Combine(dest, src.Substring(Pkg.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                man[f] = "opti|new";   // verschwindet zusammen mit OptiScaler
                File.Copy(src, f, true);
                Profiles.Accept(f);
            }
            man[MetaKey] = Tag(st);
            Util.WriteManifest(g.ExeDir, man);
            if (keep != null) File.WriteAllText(ini, keep);
            else { Set(ini, "record", "0"); Set(ini, "record_key", ""); Set(ini, "capture_key", ""); }   // F6 und F7 starten dort Aufnahmen (viele GB), bei uns schalten sie DLSS 5
            File.SetLastWriteTimeUtc(ini, DateTime.UtcNow);   // ab hier zählt der nächste Lauf (Seen)
            Profiles.Accept(ini);
            // F11 schaltet die Zwischenbilder (ANRs eigene Tasten sind hinter OptiScaler ohne Wirkung); eine selbst gewählte Taste bleibt.
            // Das Protokoll schreibt sonst jedes Bild mit (über 20 MB in drei Minuten).
            foreach (string[] k in new[] { new[] { "Menu", "FGShortcutKey", "0x7A" }, new[] { "Log", "LogLevel", "2" } })
                if (Ini.Read(oi, k[0], k[1]) == "auto") Ini.Write(oi, k[0], k[1], k[2], true);
            Profiles.Accept(oi);
            if (fresh)
            {
                // Nur die Frame Generation; Hochskalieren bleibt bei NVIDIA, damit DLSS 5 (RenoDX) dort weiter ansetzt
                foreach (string[] k in new[] { new[] { "Upscalers", "Dx12Upscaler", "dlss" }, new[] { "FrameGen", "FGInput", "nvngxfg" }, new[] { "FrameGen", "FGOutput", "auto" }, new[] { "FrameGen", "Enabled", "true" },
                    new[] { "FrameGen", "FGNvngxReplacement", Provider }, new[] { "FrameGen", "DisableHudless", "false" }, new[] { "FSR", "FsrAgilitySDKUpgrade", "false" }, new[] { "Log", "LogToFile", "true" }, new[] { "Hotfix", "CheckForUpdate", "false" } })
                    if (Ini.Read(oi, k[0], k[1]) != null) Ini.Write(oi, k[0], k[1], k[2], true);
                if (Ini.Read(oi, "FrameGen", "FGNvngxReplacement") != Provider) throw new Exception("Diese OptiScaler-Fassung kennt fremde Frame-Generation-Bausteine nicht.");
                Profiles.Accept(oi);
            }
        }

        // Werte in Dateien ohne Abschnitte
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

        // Spuren der 3.73: _nvngx.dll und Ordner „anr“ neben der EXE
        static bool RemoveOld(GameEntry g, Dictionary<string, string> man)
        {
            List<string> old = man.Where(x => x.Value.StartsWith(OldMark)).Select(x => x.Key).ToList();
            if (old.Count == 0) return false;
            foreach (string f in old) { if (File.Exists(f)) File.Delete(f); man.Remove(f); }
            string d = Path.Combine(g.ExeDir, OldSub);
            if (Directory.Exists(d)) Directory.Delete(d, true);
            return true;
        }

        public static void Remove(GameEntry g, Action<string> log)
        {
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            RemoveOld(g, man);
            man.Remove(MetaKey);
            Util.WriteManifest(g.ExeDir, man);
            try { foreach (string f in Logs(g).Concat(Directory.Exists(Dest(g)) ? Directory.GetFiles(Dest(g), "*.dmp") : new string[0]).ToList()) File.Delete(f); } catch { }   // sonst bleibt der Ordner stehen
            if (Components.OptiMeta(man) != null) Components.UninstallOpti(g, log);
            foreach (string l in new[] { "OptiScaler.log" }.Select(n => Path.Combine(g.ExeDir, "OptiScaler", n))) try { if (File.Exists(l)) { File.Delete(l); Directory.Delete(Path.GetDirectoryName(l)); } } catch { }
        }

        public static bool Outdated(GameEntry g, Settings st, Dictionary<string, string> man)
        {
            string v;
            return Ready && (!man.TryGetValue(MetaKey, out v) || v != Tag(st));   // auch die Fassung aus 3.73
        }

        static IEnumerable<string> Logs(GameEntry g) { return Directory.Exists(Dest(g)) ? Directory.GetFiles(Dest(g), "nr_fg*.log", SearchOption.AllDirectories) : new string[0]; }

        // Wurde ANR im letzten Lauf geladen? Es schreibt dann ein eigenes Protokoll. Maßstab ist der Einbau: 0 = seitdem nicht gespielt
        public static int Seen(GameEntry g)
        {
            try
            {
                string ini = IniOf(g);
                DateTime since = File.Exists(ini) ? File.GetLastWriteTimeUtc(ini) : File.GetLastWriteTimeUtc(Path.Combine(g.ExeDir, OldSub, "anr.ini"));
                DateTime played = new[] { "ReShade.log", "OptiScaler.log", @"OptiScaler\OptiScaler.log", "ReShade64.log" }.Select(n => Path.Combine(g.ExeDir, n)).Where(File.Exists).Select(f => File.GetLastWriteTimeUtc(f)).DefaultIfEmpty(DateTime.MinValue).Max();
                return AltFgRule.Seen(since, played, Logs(g).Select(f => File.GetLastWriteTimeUtc(f)).DefaultIfEmpty(DateTime.MinValue).Max());
            }
            catch { return 0; }
        }

        public static List<string> Describe(GameEntry g)
        {
            List<string> r = new List<string>();
            string ini = IniOf(g), v;
            if (!Util.ReadManifest(g.ExeDir).TryGetValue(MetaKey, out v)) { r.Add("  ✗ Eingebaut ist noch der Weg aus 3.73, den das Spiel nicht lädt. „Aktualisieren“ stellt auf unseren OptiScaler um."); return r; }
            string oi = Path.Combine(g.ExeDir, "OptiScaler.ini");
            r.Add("  " + v + "  ·  nr_fg.ini: " + string.Join(", ", new[] { "record", "max_generated", "hud_input" }.Select(k => k + "=" + (Get(ini, k) ?? "fehlt")).ToArray()));
            r.Add("  OptiScaler.ini: " + string.Join(", ", new[] { "FGInput", "FGOutput", "FGNvngxReplacement", "Enabled" }.Select(k => k + "=" + (Ini.Read(oi, "FrameGen", k) ?? "fehlt")).ToArray()) + ", LoadReshade=" + (Ini.Read(oi, "Plugins", "LoadReshade") ?? "fehlt"));
            int seen = Seen(g);
            r.Add(seen > 0 ? "  ✓ ANR wurde im letzten Lauf geladen." : seen < 0 ? "  ✗ ANR wurde im letzten Lauf NICHT geladen. War DLSS Frame Generation im Spiel eingeschaltet?" : "  Seit dem Einbau noch nicht gespielt.");
            Tail(r, Logs(g).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault(), "fail|error|does not run|unavailable|exception|fallback", 14);
            string ol = new[] { "OptiScaler.log", @"OptiScaler\OptiScaler.log" }.Select(n => Path.Combine(g.ExeDir, n)).Where(File.Exists).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
            Tail(r, ol, @"Apex|custom|nvngx.?fg|replacement|\[E\]|\[error\]", 0);
            return r;
        }

        static void Tail(List<string> r, string file, string marks, int ends)
        {
            if (file == null) return;
            r.Add("  Protokoll " + Path.GetFileName(file) + ":");
            string[] all;
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs)) all = sr.ReadToEnd().Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            IEnumerable<string> hit = all.Where(x => Regex.IsMatch(x, marks, RegexOptions.IgnoreCase));
            foreach (string x in all.Take(ends).Concat(hit.Take(16)).Concat(all.Skip(Math.Max(ends, all.Length - ends))).Distinct()) r.Add("    " + (x.Length > 260 ? x.Substring(0, 260) + " …" : x));
        }
    }
}
