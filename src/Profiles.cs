// MFG Unlock Manager – „Lief schon mal“: funktionierender Stand pro Spiel
// Wenn MFG oder DLSS 5 in einem Spiel nachweislich lief, merkt sich das Tool den Stand:
//  - gewählte Spiel-EXE und 4-GB-Modus,
//  - alle vom Tool gelegten Dateien (aus MFGUnlock.manifest) mit Größe und Prüfsumme; Dateien bis 16 MB
//    werden zusätzlich gesichert, damit sie sich nach einem Steam-Update 1:1 zurückspielen lassen,
//  - die wichtigen Einstellungen: aktive ReShade-Effekte, AddonPath/EffectSearchPaths, Feeder-Modus.
// Vor dem Start (und in der Diagnose) wird verglichen; „Wiederherstellen“ stellt nur das Abweichende zurück.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    class GoodFile
    {
        public string Path { get; set; }
        public long Size { get; set; }
        public string Sha1 { get; set; }     // leer = zu groß für Prüfsumme/Sicherung
        public bool Saved { get; set; }      // Kopie im Profilordner
        // Vom Tool selbst danach geändert (Update/Einrichtung): 0 = nein, -1 = entfernt, sonst neue Größe
        public long ToolSize { get; set; }
        public string ToolSha1 { get; set; }
    }

    class GoodState
    {
        public string Root { get; set; }
        public string Game { get; set; }
        public DateTime Time { get; set; }
        public string Reason { get; set; }
        public string Exe { get; set; }
        public bool Laa { get; set; }
        public int FeedMode { get; set; }
        public string Techniques { get; set; }
        public string AddonPath { get; set; }
        public string EffectSearchPaths { get; set; }
        public List<GoodFile> Files { get; set; }
        public Dictionary<string, string> Manifest { get; set; }   // Einträge dieser Dateien und die Fassungen („meta:“)
        public GoodState() { Files = new List<GoodFile>(); FeedMode = -1; }
    }

    class Deviation
    {
        public string Text;
        public Action<Action<string>> Fix;   // null = nicht automatisch behebbar
        public Deviation(string t, Action<Action<string>> f) { Text = t; Fix = f; }
    }

    static class Profiles
    {
        const long MaxSaved = 32L * 1024 * 1024;

        static string Dir { get { return Path.Combine(Settings.Dir, "profiles"); } }

        static string Id(string root)
        {
            using (SHA1 s = SHA1.Create())
                return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(root.ToLowerInvariant().TrimEnd('\\')))).Replace("-", "").Substring(0, 16);
        }

        static string FolderFor(string root) { return Path.Combine(Dir, Id(root)); }

        static string Hash(string file)
        {
            using (SHA1 s = SHA1.Create())
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return BitConverter.ToString(s.ComputeHash(fs)).Replace("-", "");
        }

        public static GoodState Load(GameEntry g)
        {
            if (g == null || g.Root == null) return null;
            try
            {
                string f = Path.Combine(FolderFor(g.Root), "state.json");
                return File.Exists(f) ? new JavaScriptSerializer().Deserialize<GoodState>(File.ReadAllText(f, Encoding.UTF8)) : null;
            }
            catch { return null; }
        }

        // Gibt es die Datei zu einem Effekt („Name@Datei.fx“) noch, und wird er in diesem Spiel gebraucht?
        static bool HasEffect(GameEntry g, string technique)
        {
            string fx = technique.Substring(technique.IndexOf('@') + 1);
            if (fx.Equals("DLSS5_Feed.fx", StringComparison.OrdinalIgnoreCase))
            {
                if (MainForm.NativeRun(g)) return false;
                if (Bundle.Active(g)) return true;   // steckt in der DLL
            }
            string dir = Path.Combine(g.ExeDir, "reshade-shaders");
            try { return !Directory.Exists(dir) || Directory.GetFiles(dir, Path.GetFileName(fx), SearchOption.AllDirectories).Length > 0; }
            catch { return true; }
        }

        static string PresetTechniques(GameEntry g)
        {
            try
            {
                string preset = FeedPanel.PresetPath(g);
                if (!File.Exists(preset)) return null;
                foreach (string l in File.ReadAllLines(preset))
                {
                    if (l.TrimStart().StartsWith("[")) break;
                    int i = l.IndexOf('=');
                    if (i > 0 && l.Substring(0, i).Trim().Equals("Techniques", StringComparison.OrdinalIgnoreCase)) return l.Substring(i + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        static void WritePresetTechniques(GameEntry g, string value)
        {
            string preset = FeedPanel.PresetPath(g);
            List<string> lines = File.Exists(preset) ? File.ReadAllLines(preset).ToList() : new List<string>();
            int first = lines.FindIndex(l => l.TrimStart().StartsWith("["));
            if (first < 0) first = lines.Count;
            int at = -1;
            for (int i = 0; i < first; i++)
            {
                int k = lines[i].IndexOf('=');
                if (k > 0 && lines[i].Substring(0, k).Trim().Equals("Techniques", StringComparison.OrdinalIgnoreCase)) { at = i; break; }
            }
            if (at >= 0) lines[at] = "Techniques=" + value; else lines.Insert(first, "Techniques=" + value);
            if (File.Exists(preset) && !File.Exists(preset + Util.BackupExt)) File.Copy(preset, preset + Util.BackupExt);
            File.WriteAllLines(preset, lines.ToArray(), new UTF8Encoding(false));
        }

        internal static IEnumerable<string> TrackedFiles(GameEntry g)
        {
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in Util.ReadManifest(g.ExeDir))
            {
                if (kv.Key.StartsWith("meta:")) continue;
                string ext = Path.GetExtension(kv.Key).ToLowerInvariant();
                if (ext == ".ini" || ext == ".cfg" || ext == ".log" || ext == ".conf") continue;   // Einstellungen werden inhaltlich verglichen
                if (File.Exists(kv.Key)) r.Add(kv.Key);
            }
            // Bausteine ohne Eintrag im Manifest (DXVK, ReShade als Vulkan-Schicht, Helfer)
            foreach (ModItem m in g.Mods.Where(x => x.Part && x.Origin == Mods.Tool))
                foreach (ModFile f in m.Files.Where(x => !x.Paused)) if (File.Exists(f.Path)) r.Add(f.Path);
            string helper = Path.Combine(g.ExeDir, "host64", Bundle.Host);
            if (Bundle.Active(g) && File.Exists(helper)) r.Add(helper);
            foreach (string name in new[] { Probe.Addon32, Probe.Addon64 })
            {
                string p = Path.Combine(g.AddonDir ?? g.ExeDir, name);
                if (File.Exists(p)) r.Add(p);
            }
            return r;
        }

        // Aktuellen Stand als „funktioniert“ speichern
        public static GoodState Capture(GameEntry g, string reason, Action<string> log)
        {
            if (g == null || g.ExeDir == null) throw new Exception("Kein Spiel gewählt.");
            string folder = FolderFor(g.Root);
            string files = Path.Combine(folder, "files");
            Directory.CreateDirectory(folder);
            if (Directory.Exists(files)) Directory.Delete(files, true);
            Directory.CreateDirectory(files);

            GoodState s = new GoodState();
            s.Root = g.Root;
            s.Game = g.Name;
            s.Time = DateTime.Now;
            s.Reason = reason;
            s.Exe = g.Exe;
            s.Laa = g.Is32 && Laa.IsOn(g.Exe);
            s.FeedMode = g.FeedPresent ? FeedPanel.Mode(g) : -1;
            s.Techniques = PresetTechniques(g);
            if (g.FeedPresent && !FeedPanel.FeedOn(g))
            {
                // Beim Beenden per Taste ausgeschaltet: nicht „alles aus“ als funktionierenden Stand merken
                GoodState prev = Load(g);
                s.Techniques = prev != null && !string.IsNullOrEmpty(prev.Techniques) ? prev.Techniques : null;
            }
            string ini = Path.Combine(g.ExeDir, "ReShade.ini");
            s.AddonPath = File.Exists(ini) ? Ini.Read(ini, "ADDON", "AddonPath") : null;
            s.EffectSearchPaths = File.Exists(ini) ? Ini.Read(ini, "GENERAL", "EffectSearchPaths") : null;

            s.Manifest = Util.ReadManifest(g.ExeDir);
            int n = 0;
            foreach (string f in TrackedFiles(g))
            {
                GoodFile gf = new GoodFile();
                gf.Path = f;
                gf.Size = new FileInfo(f).Length;
                if (gf.Size <= MaxSaved)
                {
                    gf.Sha1 = Hash(f);
                    File.Copy(f, Path.Combine(files, gf.Sha1 + ".bin"), true);
                    gf.Saved = true;
                }
                else gf.Sha1 = "";
                s.Files.Add(gf);
                n++;
            }
            File.WriteAllText(Path.Combine(folder, "state.json"), new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
            log("✓ Funktionierender Stand für " + g.Name + " gemerkt (" + reason + ", " + n + " Dateien).");
            return s;
        }

        static readonly object gate = new object();

        // Das Tool hat diese Datei gerade selbst geschrieben oder entfernt → kein Alarm deswegen.
        // Die gesicherte alte Fassung bleibt liegen, bis das Spiel mit der neuen einmal lief (dann neuer Stand).
        public static void Accept(string file)
        {
            try
            {
                if (!Directory.Exists(Dir)) return;
                lock (gate)
                    foreach (string folder in Directory.GetDirectories(Dir))
                    {
                        string sf = Path.Combine(folder, "state.json");
                        if (!File.Exists(sf)) continue;
                        GoodState s = new JavaScriptSerializer().Deserialize<GoodState>(File.ReadAllText(sf, Encoding.UTF8));
                        GoodFile gf = s == null || s.Files == null ? null : s.Files.FirstOrDefault(x => x.Path.Equals(file, StringComparison.OrdinalIgnoreCase));
                        if (gf == null) continue;
                        if (!File.Exists(file)) { gf.ToolSize = -1; gf.ToolSha1 = ""; }
                        else
                        {
                            gf.ToolSize = new FileInfo(file).Length;
                            gf.ToolSha1 = gf.ToolSize <= MaxSaved ? Hash(file) : "";
                        }
                        // JavaScriptSerializer liest Zeiten als UTC und schreibt sie wieder als UTC – Zeitpunkt bleibt gleich
                        File.WriteAllText(sf, new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
                    }
            }
            catch { }
        }

        // Einstellungen (Effekte, Feeder-Modus) hat das Tool selbst geändert → als neuen Sollstand übernehmen
        public static void AcceptSettings(GameEntry g)
        {
            try
            {
                lock (gate)
                {
                    GoodState s = Load(g);
                    if (s == null) return;
                    s.Techniques = PresetTechniques(g);
                    if (g.FeedPresent) s.FeedMode = FeedPanel.Mode(g);
                    File.WriteAllText(Path.Combine(FolderFor(g.Root), "state.json"), new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
                }
            }
            catch { }
        }

        static bool ByTool(GoodFile f)
        {
            if (f.ToolSize == 0) return false;
            if (f.ToolSize < 0) return !File.Exists(f.Path);
            return File.Exists(f.Path) && new FileInfo(f.Path).Length == f.ToolSize && (string.IsNullOrEmpty(f.ToolSha1) || Hash(f.Path) == f.ToolSha1);
        }

        // Dateien, die das Tool seit dem gemerkten Stand aktualisiert hat und die sich zurückdrehen lassen
        public static List<GoodFile> Undoable(GameEntry g, GoodState s)
        {
            if (s == null) return new List<GoodFile>();
            string files = Path.Combine(FolderFor(g.Root), "files");
            return s.Files.Where(f => f.Saved && f.ToolSize > 0 && f.ToolSha1 != f.Sha1 && File.Exists(Path.Combine(files, f.Sha1 + ".bin")) && ByTool(f)).ToList();
        }

        // Rückgabe: Schlüssel der zurückgestellten Bausteine
        public static List<string> Undo(GameEntry g, GoodState s, Action<string> log)
        {
            List<string> keys = new List<string>();
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            foreach (GoodFile f in Undoable(g, s))
            {
                string key = Hold.KeyOf(g, f.Path, man), rec;
                File.Copy(Path.Combine(FolderFor(g.Root), "files", f.Sha1 + ".bin"), f.Path, true);
                Accept(f.Path);
                if (s.Manifest != null && s.Manifest.TryGetValue(f.Path, out rec)) man[f.Path] = rec;
                if (key.Length > 0 && !keys.Contains(key)) keys.Add(key);
                log("→ " + Path.GetFileName(f.Path) + " auf die Fassung vor dem Update zurückgestellt.");
            }
            // Auch die vermerkte Fassung zurück, sonst zeigt das Tool die neue an
            foreach (string k in keys)
            {
                string meta = Hold.MetaOf(k), v;
                if (meta != null && s.Manifest != null && s.Manifest.TryGetValue(meta, out v)) man[meta] = v;
            }
            Util.WriteManifest(g.ExeDir, man);
            return keys;
        }

        // Was weicht vom gemerkten Stand ab?
        public static List<Deviation> Compare(GameEntry g, GoodState s)
        {
            List<Deviation> r = new List<Deviation>();
            if (s == null || g.ExeDir == null) return r;
            string folder = FolderFor(g.Root);

            if (s.Exe != null && g.Exe != null && !s.Exe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase) && File.Exists(s.Exe))
                r.Add(new Deviation("Spiel-EXE ist " + Path.GetFileName(g.Exe) + ", lief aber mit " + Path.GetFileName(s.Exe) + " (über „▶ Starten“ › „Spiel-EXE“ umstellen)", null));
            if (s.Laa && s.Exe != null && File.Exists(s.Exe) && !Laa.IsOn(s.Exe))
            {
                string exe = s.Exe;
                r.Add(new Deviation("4-GB-Modus von " + Path.GetFileName(exe) + " ist weg (Steam-Update oder „Dateien überprüfen“?)", delegate(Action<string> log) { Laa.Enable(exe, log); }));
            }
            foreach (GoodFile f in s.Files)
            {
                bool exists = File.Exists(f.Path);
                bool changed = exists && (new FileInfo(f.Path).Length != f.Size || (f.Sha1.Length > 0 && Hash(f.Path) != f.Sha1));
                if ((exists && !changed) || ByTool(f)) continue;
                string backup = f.Saved ? Path.Combine(folder, "files", f.Sha1 + ".bin") : null;
                GoodFile ff = f;
                string text = Path.GetFileName(f.Path) + (exists ? " wurde ersetzt" : " fehlt");
                if (backup != null && File.Exists(backup))
                    r.Add(new Deviation(text, delegate(Action<string> log)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(ff.Path));
                        if (File.Exists(ff.Path) && !File.Exists(ff.Path + Util.BackupExt)) File.Copy(ff.Path, ff.Path + Util.BackupExt);
                        File.Copy(backup, ff.Path, true);
                        log("→ " + Path.GetFileName(ff.Path) + " aus dem gemerkten Stand zurückgespielt.");
                    }));
                else
                    r.Add(new Deviation(text + " (zu groß zum Sichern – Einrichtung erneut ausführen)", null));
            }
            if (s.FeedMode >= 0 && g.FeedPresent)
            {
                int now = FeedPanel.Mode(g);
                if (now >= 0 && now != s.FeedMode)
                {
                    int want = s.FeedMode;
                    r.Add(new Deviation("Feeder-Modus ist " + now + ", lief mit " + want, delegate(Action<string> log)
                    {
                        Dictionary<string, string> v = new Dictionary<string, string>();
                        v["mode"] = want.ToString();
                        FeedPanel.Write(FeedPanel.CfgPath(g), v);
                        log("→ Feeder-Modus auf " + want + " zurückgestellt.");
                    }));
                }
            }
            if (!string.IsNullOrEmpty(s.Techniques))
            {
                string now = PresetTechniques(g) ?? "";
                List<string> missing = s.Techniques.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)
                    .Where(x => !now.Split(',').Any(y => y.Trim().Equals(x, StringComparison.OrdinalIgnoreCase))).ToList();
                missing.RemoveAll(x => !HasEffect(g, x));   // Effekt eines anderen Tools, dessen Datei es nicht mehr gibt
                if (missing.Count > 0)
                {
                    string want = s.Techniques;
                    r.Add(new Deviation("Effekt(e) nicht mehr aktiv: " + string.Join(", ", missing.Select(x => x.Split('@')[0]).ToArray()), delegate(Action<string> log)
                    {
                        WritePresetTechniques(g, want);
                        log("→ Aktive Effekte wie im gemerkten Stand gesetzt.");
                    }));
                }
            }
            string ini = Path.Combine(g.ExeDir, "ReShade.ini");
            if (File.Exists(ini))
            {
                string ap = Ini.Read(ini, "ADDON", "AddonPath");
                if (!string.IsNullOrEmpty(s.AddonPath) && !string.Equals(ap ?? "", s.AddonPath, StringComparison.OrdinalIgnoreCase))
                {
                    string want = s.AddonPath;
                    r.Add(new Deviation("ReShade-Add-on-Ordner geändert", delegate(Action<string> log) { Ini.Write(ini, "ADDON", "AddonPath", want, true); log("→ AddonPath zurückgestellt."); }));
                }
                string ep = Ini.Read(ini, "GENERAL", "EffectSearchPaths");
                if (!string.IsNullOrEmpty(s.EffectSearchPaths) && !string.Equals(ep ?? "", s.EffectSearchPaths, StringComparison.OrdinalIgnoreCase))
                {
                    string want = s.EffectSearchPaths;
                    r.Add(new Deviation("ReShade-Effektpfad geändert", delegate(Action<string> log) { Ini.Write(ini, "GENERAL", "EffectSearchPaths", want, true); log("→ EffectSearchPaths zurückgestellt."); }));
                }
            }
            return r;
        }

        public static void Forget(GameEntry g)
        {
            string folder = FolderFor(g.Root);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
