// MFG Unlock Manager – installierte Mods eines Spiels: einlesen, Herkunft, Zustand, einzeln abschalten
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Mods
    {
        public const string Tool = "dieses Tool", Autopilot = "DLSS5-Autopilot", Other = "von dir / anderes Programm";

        // Angaben je Datei nur einmal lesen (Größe und Datum als Schlüssel)
        static readonly Dictionary<string, KeyValuePair<string, ModFile>> cache = new Dictionary<string, KeyValuePair<string, ModFile>>(StringComparer.OrdinalIgnoreCase);

        static ModFile Read(string file, bool paused)
        {
            FileInfo fi = new FileInfo(file);
            string stamp = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            lock (cache)
            {
                KeyValuePair<string, ModFile> c;
                if (cache.TryGetValue(file, out c) && c.Key == stamp) return c.Value;
            }
            ModFile f = new ModFile();
            f.Path = paused ? file.Substring(0, file.Length - Util.PauseExt.Length) : file;
            f.Paused = paused;
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(file);
                f.Product = v.ProductName ?? ""; f.Description = v.FileDescription ?? ""; f.Company = v.CompanyName ?? ""; f.Original = v.OriginalFilename ?? "";
                Version n = Util.GetVersion(file);
                f.Version = n != null && n.Major + n.Minor + Math.Max(0, n.Build) + Math.Max(0, n.Revision) > 0 ? Util.VerText(n) : "";
            }
            catch { }
            f.Bits = Bits(file);
            lock (cache) cache[file] = new KeyValuePair<string, ModFile>(stamp, f);
            return f;
        }

        public static int Bits(string file)
        {
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 0x40 || br.ReadUInt16() != 0x5A4D) return 0;
                    fs.Position = 0x3C;
                    int off = br.ReadInt32();
                    if (off <= 0 || off > fs.Length - 6) return 0;
                    fs.Position = off;
                    if (br.ReadUInt32() != 0x00004550) return 0;
                    ushort m = br.ReadUInt16();
                    return m == 0x8664 ? 64 : m == 0x014c ? 32 : 0;
                }
            }
            catch { return 0; }
        }

        static IEnumerable<ModFile> Files(string dir)
        {
            string[] all;
            try { all = Directory.GetFiles(dir); } catch { yield break; }
            foreach (string f in all)
            {
                string n = Path.GetFileName(f);
                bool paused = n.EndsWith(Util.PauseExt, StringComparison.OrdinalIgnoreCase);
                if (paused) n = n.Substring(0, n.Length - Util.PauseExt.Length);
                if (!ModList.Candidate(n)) continue;
                ModFile m = null;
                try { m = Read(f, paused); } catch { }
                if (m != null) yield return m;
            }
        }

        // Mods, die nicht an einer einzelnen DLL hängen
        static readonly string[][] Folders = {
            new[] { ".trex", "remix", "RTX Remix" }, new[] { @"BepInEx\plugins", "bepinex", "BepInEx" }, new[] { "MelonLoader", "melon", "MelonLoader" }, new[] { @"reframework\plugins", "reframework", "REFramework" },
            new[] { @"..\..\Content\Paks\~mods", "paks", "Unreal-Mods (~mods)" }, new[] { @"red4ext\plugins", "red4ext", "RED4ext" }, new[] { @"archive\pc\mod", "redmod", "Archive-Mods" } };

        public static void Scan(GameEntry g)
        {
            List<ModItem> r = new List<ModItem>();
            g.ModWarnings = new List<ModWarning>();
            string dir = g.ExeDir;
            if (dir == null || !Directory.Exists(dir)) { g.Mods = r; return; }

            List<string> dirs = new List<string> { dir, Path.Combine(dir, "plugins"), Path.Combine(dir, "scripts"), Path.Combine(dir, "host64") };
            if (g.AddonDir != null && !dirs.Any(x => Util.SamePath(x, g.AddonDir))) dirs.Add(g.AddonDir);
            // Aus „plugins“ und „host64“ zählen nur Mod-Dateien, keine Programmteile des Spiels
            r = ModList.Merge(dirs.Where(Directory.Exists).SelectMany(d => Files(d).Where(f =>
                Util.SamePath(d, dir) || Util.SamePath(d, g.AddonDir) || Regex.IsMatch(f.Name, Path.GetFileName(d).Equals("host64", StringComparison.OrdinalIgnoreCase) ? @"\.addon64$" : @"\.asi$", RegexOptions.IgnoreCase))));

            foreach (string[] fo in Folders)
            {
                string p = Path.Combine(dir, fo[0]);
                int n = 0;
                try { if (Directory.Exists(p)) n = Directory.GetFileSystemEntries(p).Length; } catch { }
                if (n == 0) continue;
                ModItem m = r.FirstOrDefault(x => x.Key == fo[1]);
                if (m == null) { m = new ModItem { Key = fo[1], Name = fo[2], Order = 38, Fixed = "Mehrere Dateien in einem Ordner – bitte dort verwalten." }; m.Date = Directory.GetLastWriteTime(p); r.Add(m); }
                m.Note = "Inhalt: " + n;
                // Remix wirkt nur über seine eigene d3d9.dll; ohne sie liegt der Ordner ungenutzt da
                if (m.Key == "remix" && !m.Files.Any(f => !f.Paused)) { m.State = ModState.Off; m.Note = "Ordner vorhanden, aber nicht aktiv"; }
            }

            // --- Herkunft und Datum
            Dictionary<string, string> man = Util.ReadManifest(dir);
            string auto = "";
            try { string j = Path.Combine(dir, "dlss5-autopilot.json"); if (File.Exists(j)) auto = File.ReadAllText(j).ToLowerInvariant(); } catch { }
            foreach (ModItem m in r)
            {
                if (m.Files.Count > 0) m.Date = m.Files.Max(f => { try { return File.GetLastWriteTime(Real(f)); } catch { return DateTime.MinValue; } });
                bool ours = m.Files.Any(f => man.ContainsKey(f.Path)) || m.Files.Any(f => Bundle.IsBundleFile(Real(f))) || m.Key == "dxvk" && File.Exists(Path.Combine(dir, Dxvk.Layer));
                m.Origin = ours ? Tool : m.Files.Any(f => auto.Contains("\"" + f.Name.ToLowerInvariant()) || auto.Contains("\\" + f.Name.ToLowerInvariant())) ? Autopilot : Other;
            }

            // --- „ReShade mit MFG“ bringt Feeder und Messfühler schon mit
            ModItem rs = r.FirstOrDefault(m => m.Key == "reshade");
            bool bundle = rs != null && rs.Short == "ReShade+";
            if (bundle && !rs.Off)
            {
                rs.Note = "Menü im Spiel: F8";
                if (Bundle.FeederOn(dir) && !r.Any(m => m.Key == "feeder"))
                    r.Add(new ModItem { Key = "feeder", Name = "DLSS5-Feeder", Short = "Feeder", Part = true, Order = 3, Origin = Tool, Date = rs.Date, Note = "steckt in „ReShade mit MFG“", Fixed = "Der Feeder steckt in „ReShade mit MFG“. DLSS 5 schaltest du im Spiel mit F7 oder im Menü (F8) aus." });
            }

            // --- Was sich nicht durch bloßes Umbenennen abschalten lässt
            foreach (ModItem m in r)
            {
                if (m.Key == "mfg" && !m.Off) m.Fixed = "Das MFG-Addon schaltest du in der Checkliste mit „Addon aktiv“ aus.";
                if (m.Key == "anr" && AltFg.Mode(man) == "anr") m.Fixed = "ANR schaltest du mit Rechtsklick auf „Diagnose“ › „Frame Generation ohne MFG-Addon“ um – nur so kommt auch das MFG-Addon zurück.";
                if (m.Key == "probe") m.Fixed = "Der Messfühler gehört zur Einblendung im Spiel (Rechtsklick auf „Diagnose“).";
                if (m.Key == "dxvk" && File.Exists(Path.Combine(dir, Dxvk.Layer))) m.Fixed = "DXVK schaltest du im Menü „ReShade“ um – nur so kommen auch die vorherigen Dateien zurück.";
                if (m.Key == "opti" && !m.Off && r.Any(x => x.Key == "reshade" && x.Files.Any(f => f.Name.Equals("ReShade64.dll", StringComparison.OrdinalIgnoreCase)))) m.Note = "lädt hier auch ReShade";
            }

            // --- Zustand
            Mark(r, g, "MFG-Addon", "mfg"); Mark(r, g, "OptiScaler", "opti"); Mark(r, g, "ReShade", "reshade"); Mark(r, g, Bundle.Name, "reshade"); Mark(r, g, Dxvk.Name, "dxvk"); Mark(r, g, Anr.Name, "anr");
            Mark(r, g, "Feeder", "feeder"); Mark(r, g, "Bridge", "bridge"); Mark(r, g, "RenoDX", "renodx"); Mark(r, g, RenoDX.HostName, "renodx");

            foreach (ModItem m in r)
            {
                if (!Hold.Can(m.Key) || !g.Held.Contains(Hold.Norm(g, m.Key))) continue;
                m.Held = true;
                m.Note = (m.Note.Length > 0 ? m.Note + "  ·  " : "") + (g.HeldBack.Contains(Hold.Norm(g, m.Key)) ? "festgehalten, Update wartet" : "festgehalten");
            }

            bool nr = false;
            try { nr = RenoDX.OptiNrEnabled(dir); } catch { }
            List<ModWarning> w = ModList.Conflicts(r, g.Analyzed ? (g.Is32 ? 32 : 64) : 0, nr);
            if (g.WrongProxy != null) w.Add(new ModWarning("ReShade liegt als " + g.WrongProxy + " im Ordner. Dieses Spiel lädt diese Datei nie – „Proxy korrigieren“ in der Checkliste behebt das.", "reshade"));
            foreach (string s in g.StrayAddons) w.Add(new ModWarning(Path.GetFileName(s) + " liegt außerhalb des AddonPath und wird nicht geladen.", KeyOf(r, s)));
            // Von uns als ReShade eingetragen, inzwischen aber etwas anderes: ein anderes Programm hat die Datei ersetzt
            foreach (KeyValuePair<string, string> kv in man)
                if (kv.Value.StartsWith("rsinst|") && kv.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && File.Exists(kv.Key) && !Components.IsReShadeFile(kv.Key) && !Components.IsOptiFile(kv.Key) && !Dxvk.IsDxvkFile(kv.Key))
                    w.Add(new ModWarning(Path.GetFileName(kv.Key) + " war ReShade und wurde von einem anderen Programm ersetzt.", KeyOf(r, kv.Key)));
            foreach (ModItem m in r)
                foreach (ModFile f in m.Files.Where(x => x.Paused))
                    if (File.Exists(f.Path)) m.Note = "Unter diesem Namen liegt inzwischen auch eine aktive Datei.";
            foreach (ModItem m in r)
                if (!m.Off && w.Any(x => x.Keys.Contains(m.Key))) m.State = ModState.Problem;

            g.Mods = r.OrderBy(x => x.Order).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            g.ModWarnings = w;
        }

        static string KeyOf(List<ModItem> r, string path)
        {
            ModItem m = r.FirstOrDefault(x => x.Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)));
            return m != null ? m.Key : "";
        }

        static void Mark(List<ModItem> r, GameEntry g, string outdated, string key)
        {
            if (!g.Outdated.Contains(outdated)) return;
            ModItem m = r.FirstOrDefault(x => x.Key == key);
            if (m != null && !m.Off) m.State = ModState.Update;
        }

        // Tatsächlicher Ort der Datei (abgeschaltet = mit Endung)
        public static string Real(ModFile f) { return f.Paused ? f.Path + Util.PauseExt : f.Path; }

        // ------------------------------------------------------------ abschalten / einschalten
        public static bool CanSwitch(ModItem m) { return m.Fixed == null && m.Files.Count > 0; }

        public static void Switch(GameEntry g, ModItem m, bool on, Action<string> log)
        {
            if (g.Running) throw new Exception("Bitte das Spiel zuerst beenden.");
            if (!CanSwitch(m)) throw new Exception(m.Fixed ?? "Dieser Mod lässt sich nicht einzeln abschalten.");
            List<KeyValuePair<string, string>> moves = new List<KeyValuePair<string, string>>();
            List<string> drop = new List<string>();
            foreach (string f in m.Files.Select(x => x.Path).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string off = f + Util.PauseExt, from = on ? off : f, to = on ? f : off;
                if (!File.Exists(from)) continue;
                if (File.Exists(to))
                {
                    if (Components.SameFile(from, to)) { drop.Add(on ? off : to); if (!on) moves.Add(new KeyValuePair<string, string>(from, to)); continue; }
                    throw new Exception(on ? Path.GetFileName(f) + " ist inzwischen von einer anderen Datei belegt. Bitte zuerst den Mod abschalten, der sie benutzt."
                        : Path.GetFileName(off) + " liegt schon im Ordner. Bitte zuerst den abgeschalteten Mod wieder einschalten oder die Datei löschen.");
                }
                moves.Add(new KeyValuePair<string, string>(from, to));
            }
            foreach (string d in drop) File.Delete(d);
            // Ganz oder gar nicht: scheitert eine Datei, geht alles zurück
            List<KeyValuePair<string, string>> done = new List<KeyValuePair<string, string>>();
            try { foreach (KeyValuePair<string, string> v in moves) { File.Move(v.Key, v.Value); done.Add(v); } }
            catch
            {
                foreach (KeyValuePair<string, string> v in done) try { File.Move(v.Value, v.Key); } catch { }
                throw;
            }
            log((on ? "Eingeschaltet: " : "Abgeschaltet: ") + m.Name + " (" + m.FileText + ") in " + g.Name);
        }

        // Vor Umbauten durch das Tool müssen die eigenen Bausteine an ihrem Platz liegen
        public static void Complete(GameEntry g)
        {
            if (g == null || g.ExeDir == null) return;
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            List<string> all = new List<string>();
            foreach (string d in new[] { g.ExeDir, g.AddonDir }.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase))
                try { all.AddRange(Directory.GetFiles(d, "*" + Util.PauseExt)); } catch { }
            foreach (string f in all)
            {
                string orig = f.Substring(0, f.Length - Util.PauseExt.Length);
                // Pausierte Add-ons stören nur, wenn „ReShade mit MFG“ sie selbst mitbringt
                if (!orig.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) { if (Bundle.Parts.Contains(Path.GetFileName(orig).ToLowerInvariant())) throw new Exception(Path.GetFileName(orig) + " ist in diesem Spiel gerade abgeschaltet. Bitte unter „Mods“ zuerst wieder einschalten."); continue; }
                if (man.ContainsKey(orig) || Bundle.IsBundleFile(f) || Components.IsReShadeFile(f) || Dxvk.IsDxvkFile(f) || Legacy.IsDgVoodoo(f))
                    throw new Exception(Path.GetFileName(orig) + " ist in diesem Spiel gerade abgeschaltet. Bitte unter „Mods“ zuerst wieder einschalten.");
            }
        }
    }
}
