// MFG Unlock Manager – Sicherung auf NAS, zweite Platte oder USB-Laufwerk
//
// Gesichert wird alles, was für einen laufenden Stand nötig ist: das Tool selbst, seine Bausteine und Einstellungen und
// je Spiel die vom Tool gelegten Dateien. Wiederherstellen braucht kein Internet.
//
// Aufbau im Zielordner „MFG-Backup“:
//   dateien\ab\<sha256>        jede Datei genau einmal, auch wenn sie in mehreren Ständen oder Spielen vorkommt
//   staende\<Zeit>_<PC>.json   ein Stand: welche Datei wohin gehört. Wird zuletzt geschrieben – es gibt keine halben Stände.
//   quellcode\                 Quellcode des Tools und der offenen Bausteine
//   MFG-Unlock-Manager.exe     zum direkten Starten auf einem neuen PC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    class SafeFile
    {
        public string Rel { get; set; }      // relativ zum Spielordner bzw. zum Einstellungsordner des Tools
        public string Sha { get; set; }
        public long Size { get; set; }
    }

    class SafeGame
    {
        public string Name { get; set; }
        public string Root { get; set; }
        public string Exe { get; set; }      // relativ zu Root
        public bool Laa { get; set; }
        public string Good { get; set; }     // „DLSS 5 lief, 26.12.2026 19:21“ oder leer
        public List<SafeFile> Files { get; set; }
        public SafeGame() { Files = new List<SafeFile>(); }
    }

    class SafeState
    {
        public int Format { get; set; }
        public string Id { get; set; }
        public DateTime Time { get; set; }
        public string Reason { get; set; }
        public string Pc { get; set; }
        public string Tool { get; set; }
        public string Driver { get; set; }
        public string ToolDir { get; set; }
        public List<SafeFile> ToolFiles { get; set; }
        public List<SafeGame> Games { get; set; }
        public SafeState() { Format = 1; ToolFiles = new List<SafeFile>(); Games = new List<SafeGame>(); }
        public long Bytes() { return All().GroupBy(f => f.Sha).Sum(x => x.First().Size); }
        public IEnumerable<SafeFile> All() { return ToolFiles.Concat(Games.SelectMany(g => g.Files)); }
    }

    static class Safe
    {
        public const string FolderName = "MFG-Backup", ExeName = "MFG-Unlock-Manager.exe";
        public const int Keep = 12;
        static readonly object gate = new object();

        // ------------------------------------------------------------ Zielordner
        public static string Base(Settings st) { return st.Get("backup.dir"); }
        public static bool On(Settings st) { return Base(st).Length > 0; }
        public static bool Auto(Settings st) { return On(st) && st.Get("backup.auto") != "0"; }

        // Gewählter Ordner → Ordner der Sicherung. Der eigene Unterordner sorgt dafür, dass nie zwischen fremden Dateien aufgeräumt wird.
        public static string Normalize(string chosen)
        {
            string d = (chosen ?? "").Trim().Trim('"').TrimEnd('\\', '/').Replace('/', '\\');
            if (d.Length > 1 && d[1] == ':') d = Unmap(d);
            if (d.Length == 2 && d[1] == ':') d += "\\";
            if (d.Length == 0) throw new Exception("Kein Ordner angegeben.");
            if (!Path.IsPathRooted(d) || d.StartsWith("\\") && !d.StartsWith("\\\\")) throw new Exception("Bitte den vollständigen Pfad angeben, zum Beispiel \\\\NAS\\Sicherung oder Z:\\Sicherung.");
            if (d.StartsWith("\\\\") && d.Substring(2).Split('\\').Count(x => x.Length > 0) < 2) throw new Exception("Beim NAS fehlt der freigegebene Ordner, zum Beispiel \\\\NAS\\Sicherung.");
            return Path.GetFileName(d).Equals(FolderName, StringComparison.OrdinalIgnoreCase) ? d : Path.Combine(d, FolderName);
        }

        // Verbundene Netzlaufwerke (Z:) sieht ein Programm mit Adminrechten nicht. Der Netzwerkpfad dahinter funktioniert.
        static string Unmap(string d)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Network\" + d[0]))
                {
                    string unc = k == null ? null : k.GetValue("RemotePath") as string;
                    if (!string.IsNullOrEmpty(unc) && unc.StartsWith("\\\\")) return (unc.TrimEnd('\\') + d.Substring(2)).TrimEnd('\\');
                }
            }
            catch { }
            return d;
        }

        static bool Under(string path, string dir) { return (path.TrimEnd('\\') + "\\").StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        // Ist der Ordner erreichbar und beschreibbar? Legt ihn an.
        public static void Prepare(string dir, IEnumerable<string> gameRoots)
        {
            if (Under(dir, Settings.Dir) || gameRoots.Any(r => r != null && Under(dir, r))) throw new Exception("Die Sicherung darf nicht im Tool- oder in einem Spielordner liegen.");
            string parent = Path.GetDirectoryName(dir);
            if (parent != null && !Directory.Exists(parent)) throw new Exception("„" + parent + "“ ist nicht erreichbar. Ist das NAS an? Im Explorer einmal öffnen, anmelden und dabei „Anmeldedaten speichern“ ankreuzen, dann noch einmal versuchen.");
            Directory.CreateDirectory(Path.Combine(dir, "dateien"));
            Directory.CreateDirectory(Path.Combine(dir, "staende"));
            string t = Path.Combine(dir, "schreibtest.tmp");
            try { File.WriteAllText(t, "x"); File.Delete(t); }
            catch (Exception ex) { throw new Exception("In „" + dir + "“ darf nicht geschrieben werden: " + ex.Message); }
        }

        static void Reachable(string dir)
        {
            if (!Directory.Exists(Path.Combine(dir, "staende"))) throw new Exception("Die Sicherung unter „" + dir + "“ ist nicht erreichbar. Ist das NAS an und im Explorer angemeldet?");
        }

        static string Blob(string dir, string sha) { return Path.Combine(dir, "dateien", sha.Substring(0, 2), sha); }

        // ------------------------------------------------------------ was gehört dazu?
        static readonly Regex Junk = new Regex(@"\.(log\d*|dmp|tmp|part|download|new|old|etl)$|^thumbs\.db$|^desktop\.ini$", RegexOptions.IgnoreCase);
        static readonly Regex OwnName = new Regex(
            @"^(dxgi|d3d8|d3d9|d3d10|d3d10_1|d3d10core|d3d11|d3d12|ddraw|d3dimm|opengl32|dinput8|winmm|version|dbghelp|wininet|winhttp)\.dll$" +
            @"|^(reshade(32|64)?|mfg-reshade(32|64)|optiscaler|fakenvapi|nvngx_\w+|nvngx|dlssg_to_\w+)\.dll$" +
            @"|\.(addon|addon32|addon64)$|\.(mfgstd|mfgdxvk|mfgpause|mfgbak)$" +
            @"|^(mfg_reshade\.json|mfgunlock\.manifest|dgvoodoocpl\.exe)$", RegexOptions.IgnoreCase);
        static readonly Regex Config = new Regex(@"^(reshade.*\.ini|.*preset.*\.ini|optiscaler\.ini|fakenvapi\.ini|dlss5.*\.(cfg|ini|json)|renodx.*\.ini|dxvk\.conf|dgvoodoo\.conf)$", RegexOptions.IgnoreCase);
        static readonly string[] SubDirs = { "host64", "reshade-shaders", "D3D12_Optiscaler" };

        static bool IsExeCopy(string name) { return name.EndsWith(".exe" + Util.BackupExt, StringComparison.OrdinalIgnoreCase); }

        // Vermerk im Manifest: „…|new“, „…|replaced“ (Original als .mfgbak daneben) oder mit Größe und Version am Ende
        static bool StillOurs(string file, string note)
        {
            if (note.StartsWith("replaced|") || note.EndsWith("|replaced")) return File.Exists(file + Util.BackupExt) && (note.EndsWith("|replaced") || note.EndsWith(Util.Fingerprint(file)));
            return note.EndsWith("|new") || note.EndsWith(Util.Fingerprint(file));
        }

        // Dateien des Tools in einem Spiel: volle Pfade innerhalb des Spielordners.
        // strict = nur solche, die sicher vom Tool stammen (die nimmt Wiederherstellen zurück, wenn sie im Stand fehlen)
        public static HashSet<string> GameFiles(GameEntry g, bool strict)
        {
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (g.ExeDir == null || !Directory.Exists(g.ExeDir)) return r;
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            foreach (string f in man.Keys)
            {
                if (f.StartsWith("meta:")) continue;
                // Seit dem Einrichten von anderer Seite geändert (Steam-Update)? Dann ist es nicht mehr unsere Datei
                if (File.Exists(f) && (!strict || StillOurs(f, man[f] ?? ""))) r.Add(f);
                if (!strict && File.Exists(f + Util.BackupExt)) r.Add(f + Util.BackupExt);
            }
            foreach (string d in new[] { g.ExeDir, g.AddonDir }.Where(x => x != null && Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (string f in Directory.GetFiles(d))
                {
                    string n = Path.GetFileName(f);
                    bool parked = Regex.IsMatch(n, @"\.(mfgstd|mfgdxvk|mfgpause)$|^mfg", RegexOptions.IgnoreCase);
                    bool ours = parked || Bundle.IsBundleFile(f) || Dxvk.IsDxvkFile(f) || Legacy.IsDgVoodoo(f) || n.Equals(Dxvk.Conf, StringComparison.OrdinalIgnoreCase);
                    if (strict ? ours : OwnName.IsMatch(n) || Config.IsMatch(n)) r.Add(f);
                }
                if (strict) continue;
                foreach (string s in SubDirs)
                {
                    string p = Path.Combine(d, s);
                    if (Directory.Exists(p)) foreach (string f in Directory.GetFiles(p, "*", SearchOption.AllDirectories)) r.Add(f);
                }
            }
            r.RemoveWhere(f => Junk.IsMatch(Path.GetFileName(f)) || IsExeCopy(Path.GetFileName(f)) || !Under(f, g.Root) || string.Equals(f, g.Exe, StringComparison.OrdinalIgnoreCase));
            return r;
        }

        static IEnumerable<string> ToolFiles()
        {
            string d = Settings.Dir;
            List<string> r = new List<string>();
            if (!Directory.Exists(d)) return r;
            foreach (string sub in new[] { "components", "profiles" })
                if (Directory.Exists(Path.Combine(d, sub))) r.AddRange(Directory.GetFiles(Path.Combine(d, sub), "*", SearchOption.AllDirectories));
            r.AddRange(Directory.GetFiles(d));
            return r.Where(f => !Junk.IsMatch(Path.GetFileName(f)) && !Path.GetFileName(f).Equals("scancache.json", StringComparison.OrdinalIgnoreCase));
        }

        static bool Worth(GameEntry g)
        {
            return g.Root != null && g.ExeDir != null && (File.Exists(Util.ManifestPath(g.ExeDir)) || g.FeedPresent || g.AddonInstalled || Bundle.Active(g));
        }

        // ------------------------------------------------------------ sichern
        static string HashOf(Stream s) { using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }

        static SafeFile Store(string dir, string file, string root, ref long written)
        {
            SafeFile sf = new SafeFile();
            sf.Rel = file.Substring(root.TrimEnd('\\').Length + 1);
            // Während des Kopierens bleibt die Quelle offen, damit Prüfsumme und Inhalt zusammenpassen
            using (FileStream src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                sf.Size = src.Length;
                sf.Sha = HashOf(src);
                string blob = Blob(dir, sf.Sha);
                FileInfo fi = new FileInfo(blob);
                if (fi.Exists && fi.Length == sf.Size) return sf;
                Directory.CreateDirectory(Path.GetDirectoryName(blob));
                string part = blob + ".part";
                src.Position = 0;
                using (FileStream dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None)) { src.CopyTo(dst, 1 << 20); dst.Flush(true); }
                using (FileStream chk = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read))
                    if (HashOf(chk) != sf.Sha) throw new Exception("„" + Path.GetFileName(file) + "“ kam nicht fehlerfrei im Zielordner an.");
                if (File.Exists(blob)) File.Delete(blob);
                File.Move(part, blob);
                written += sf.Size;
            }
            return sf;
        }

        static string Fingerprint(SafeState s)
        {
            // settings.txt ändert sich ständig (Fenster, letzte Prüfung) – allein deswegen kein neuer Stand
            return string.Join("\n", s.ToolFiles.Where(f => !f.Rel.Equals("settings.txt", StringComparison.OrdinalIgnoreCase)).Select(f => f.Rel + f.Sha)
                .Concat(s.Games.SelectMany(g => g.Files.Select(f => g.Root + f.Rel + f.Sha).Concat(new[] { g.Root + g.Laa }))).OrderBy(x => x, StringComparer.Ordinal).ToArray()) + s.Driver + s.Tool;
        }

        static JavaScriptSerializer Js() { JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = int.MaxValue; return j; }

        static string Utc(DateTime t) { return t.ToString("yyyy-MM-dd_HHmmss"); }

        // Liefert den neuen Stand oder null, wenn sich seit dem letzten nichts geändert hat
        public static SafeState Create(Settings st, List<GameEntry> games, string reason, string driver, bool always, string protect, Action<string> log)
        {
            lock (gate)
            {
                string dir = Base(st);
                if (dir.Length == 0) throw new Exception("Noch kein Ordner für die Sicherung gewählt.");
                Prepare(dir, games.Select(g => g.Root));
                st.Save();
                SafeState s = new SafeState();
                s.Time = DateTime.Now; s.Reason = reason; s.Pc = Environment.MachineName; s.Tool = Program.AppVersion; s.Driver = driver ?? ""; s.ToolDir = Settings.Dir;
                long written = 0;
                foreach (string f in ToolFiles()) s.ToolFiles.Add(Store(dir, f, Settings.Dir, ref written));
                foreach (GameEntry g in games.Where(Worth))
                {
                    if (g.Running) { log("ℹ Sicherung: " + g.Name + " läuft gerade und ist diesmal nicht dabei."); Carry(dir, s, g); continue; }
                    SafeGame sg = new SafeGame();
                    sg.Name = g.Name; sg.Root = g.Root;
                    sg.Exe = g.Exe != null && Under(g.Exe, g.Root) ? g.Exe.Substring(g.Root.TrimEnd('\\').Length + 1) : null;
                    sg.Laa = g.Is32 && Laa.IsOn(g.Exe);
                    GoodState good = Profiles.Load(g);
                    sg.Good = good == null ? "" : good.Reason + ", " + good.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
                    foreach (string f in GameFiles(g, false).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) sg.Files.Add(Store(dir, f, g.Root, ref written));
                    if (sg.Files.Count > 0) s.Games.Add(sg);
                }
                SafeState last = List(dir).FirstOrDefault(x => x.Pc == s.Pc);
                if (!always && last != null && Fingerprint(last) == Fingerprint(s)) return null;
                string name = Utc(s.Time) + "_" + Regex.Replace(s.Pc, @"[^\w\-]+", "_");
                s.Id = name;
                for (int i = 2; File.Exists(Path.Combine(dir, "staende", s.Id + ".json")); i++) s.Id = name + "_" + i;
                Extras(dir);
                string js = Path.Combine(dir, "staende", s.Id + ".json");
                File.WriteAllText(js + ".part", Js().Serialize(s), Encoding.UTF8);
                File.Move(js + ".part", js);
                Prune(dir, protect, log);
                log("✓ Sicherung angelegt: " + s.Games.Count + " Spiel(e), " + s.All().Count() + " Dateien, neu übertragen " + Mb(written) + " → " + dir);
                return s;
            }
        }

        // Ein laufendes Spiel übernimmt seinen Stand aus der letzten Sicherung
        static void Carry(string dir, SafeState s, GameEntry g)
        {
            SafeState last = List(dir).FirstOrDefault(x => x.Pc == s.Pc && x.Games.Any(y => y.Root.Equals(g.Root, StringComparison.OrdinalIgnoreCase)));
            if (last != null) s.Games.Add(last.Games.First(y => y.Root.Equals(g.Root, StringComparison.OrdinalIgnoreCase)));
        }

        public static string Mb(long b) { return b >= 1L << 30 ? (b / 1073741824.0).ToString("0.0") + " GB" : (b / 1048576.0).ToString(b < 10 << 20 ? "0.0" : "0") + " MB"; }

        static void Extras(string dir)
        {
            string me = System.Reflection.Assembly.GetExecutingAssembly().Location, exe = Path.Combine(dir, ExeName);
            if (File.Exists(me) && !Components.SameFile(me, exe)) File.Copy(me, exe, true);
            File.WriteAllText(Path.Combine(dir, "LIESMICH.txt"),
                "Sicherung des MFG Unlock Managers\r\n\r\n" +
                "Wiederherstellen (auch ohne Internet, auch auf einem neuen PC):\r\n" +
                "1. " + ExeName + " aus diesem Ordner auf den PC kopieren und starten.\r\n" +
                "2. Oben auf „Sicherung“ klicken und diesen Ordner wählen.\r\n" +
                "3. „Tool wiederherstellen“ holt Bausteine und Einstellungen zurück.\r\n" +
                "4. Im Hauptfenster ein Spiel wählen, dann „Spiel wiederherstellen“.\r\n\r\n" +
                "Bitte in „dateien“ und „staende“ nichts umbenennen oder löschen. Das Tool behält die letzten " + Keep + " Stände je PC und räumt ältere selbst auf.\r\n" +
                "Der Ordner enthält auch Dateien von NVIDIA und anderen Herstellern: nur für dich, bitte nicht weitergeben.\r\n", new UTF8Encoding(true));
        }

        // ------------------------------------------------------------ Stände lesen, aufräumen, prüfen
        static SafeState Read(string f)
        {
            SafeState s = Js().Deserialize<SafeState>(File.ReadAllText(f, Encoding.UTF8));
            if (s == null || s.Id == null || s.ToolFiles == null || s.Games == null) throw new Exception("beschädigt");
            if (s.Format > 1) throw new Exception("von einer neueren Tool-Version");
            foreach (SafeFile x in s.All())
                if (x.Rel == null || x.Sha == null || !Regex.IsMatch(x.Sha, "^[0-9a-f]{64}$") || Path.IsPathRooted(x.Rel) || x.Rel.Split('\\', '/').Contains("..")) throw new Exception("ungültiger Eintrag");
            s.Time = s.Time.ToLocalTime();
            return s;
        }

        public static List<SafeState> List(string dir)
        {
            List<SafeState> r = new List<SafeState>();
            string d = Path.Combine(dir, "staende");
            if (!Directory.Exists(d)) return r;
            foreach (string f in Directory.GetFiles(d, "*.json")) try { r.Add(Read(f)); } catch { }
            return r.OrderByDescending(x => x.Time).ToList();
        }

        static void Prune(string dir, string protect, Action<string> log)
        {
            string d = Path.Combine(dir, "staende");
            List<SafeState> all = new List<SafeState>();
            foreach (string f in Directory.GetFiles(d, "*.json"))
            {
                // Ein nicht lesbarer Stand könnte noch Dateien brauchen: dann lieber gar nicht aufräumen
                try { all.Add(Read(f)); } catch { log("⚠ Sicherung: " + Path.GetFileName(f) + " ist nicht lesbar – alte Dateien werden deshalb nicht aufgeräumt."); return; }
            }
            foreach (IGrouping<string, SafeState> pc in all.GroupBy(x => x.Pc).ToList())
                foreach (SafeState old in pc.OrderByDescending(x => x.Time).Skip(Keep).Where(x => x.Id != protect)) { File.Delete(Path.Combine(d, old.Id + ".json")); all.Remove(old); }
            HashSet<string> used = new HashSet<string>(all.SelectMany(x => x.All()).Select(f => f.Sha));
            DateTime young = DateTime.Now.AddDays(-1);   // ein anderer PC könnte gerade sichern
            foreach (string sub in Directory.GetDirectories(Path.Combine(dir, "dateien")))
                foreach (string b in Directory.GetFiles(sub))
                    if (Regex.IsMatch(Path.GetFileName(b), @"^[0-9a-f]{64}(\.part)?$") && !used.Contains(Path.GetFileName(b)) && File.GetLastWriteTime(b) < young && File.GetCreationTime(b) < young) try { File.Delete(b); } catch { }
        }

        // Liest jede Datei eines Stands und vergleicht die Prüfsumme. Beschädigtes wird entfernt, damit die nächste Sicherung es neu schreibt.
        public static List<string> Verify(string dir, SafeState s)
        {
            lock (gate)
            {
                Reachable(dir);
                List<string> bad = new List<string>();
                foreach (SafeFile f in s.All().GroupBy(x => x.Sha).Select(x => x.First()))
                {
                    string b = Blob(dir, f.Sha);
                    if (File.Exists(b))
                    {
                        string h;
                        using (FileStream fs = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.Read)) h = HashOf(fs);
                        if (h == f.Sha) continue;
                        File.Delete(b);
                    }
                    bad.Add(f.Rel);
                }
                return bad;
            }
        }

        // ------------------------------------------------------------ wiederherstellen
        // Holt alle Dateien zuerst in einen Zwischenordner auf demselben Laufwerk und prüft sie. Erst danach wird etwas ersetzt.
        static void Fetch(string dir, List<SafeFile> files, string stage)
        {
            Directory.CreateDirectory(stage);
            foreach (SafeFile f in files)
            {
                string b = Blob(dir, f.Sha), t = Path.Combine(stage, f.Sha);
                if (File.Exists(t)) continue;
                if (!File.Exists(b)) throw new Exception("In der Sicherung fehlt „" + f.Rel + "“. Es wurde nichts verändert.");
                File.Copy(b, t);
                using (FileStream fs = new FileStream(t, FileMode.Open, FileAccess.Read, FileShare.Read))
                    if (HashOf(fs) != f.Sha) throw new Exception("„" + f.Rel + "“ ist in der Sicherung beschädigt. Es wurde nichts verändert.");
            }
        }

        static readonly Regex TextFile = new Regex(@"\.(ini|cfg|conf|json|txt|manifest)$", RegexOptions.IgnoreCase);

        static void Place(List<SafeFile> files, string stage, string root, string oldRoot)
        {
            bool moved = oldRoot != null && !oldRoot.TrimEnd('\\').Equals(root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            foreach (SafeFile f in files)
            {
                string dest = Path.Combine(root, f.Rel), t = Path.Combine(stage, f.Sha);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                if (File.Exists(dest)) File.SetAttributes(dest, FileAttributes.Normal);
                File.Copy(t, dest, true);
                if (moved && f.Size < 4 << 20 && TextFile.IsMatch(f.Rel)) Repath(dest, oldRoot.TrimEnd('\\'), root.TrimEnd('\\'));
            }
        }

        // Spiel oder Benutzerordner liegt jetzt woanders: absolute Pfade in Einstellungen mitziehen (auch in JSON mit doppeltem \)
        static void Repath(string file, string from, string to)
        {
            byte[] b = File.ReadAllBytes(file);
            bool bom = b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
            string t = new UTF8Encoding(false).GetString(b, bom ? 3 : 0, b.Length - (bom ? 3 : 0));
            if (t.IndexOf('\uFFFD') >= 0) return;   // kein UTF-8: nicht anfassen
            string n = Regex.Replace(t, Regex.Escape(from.Replace("\\", "\\\\")) + @"(?=\\|""|$)", delegate { return to.Replace("\\", "\\\\"); }, RegexOptions.IgnoreCase | RegexOptions.Multiline);
            n = Regex.Replace(n, Regex.Escape(from) + @"(?=[\\"",;\r\n\t]|$)", delegate { return to; }, RegexOptions.IgnoreCase);
            if (n != t) File.WriteAllText(file, n, new UTF8Encoding(bom));
        }

        public static SafeGame Find(SafeState s, GameEntry g)
        {
            return s.Games.FirstOrDefault(x => x.Root.TrimEnd('\\').Equals((g.Root ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                ?? s.Games.FirstOrDefault(x => x.Name.Equals(g.Name, StringComparison.OrdinalIgnoreCase));
        }

        public static void RestoreGame(string dir, SafeState s, GameEntry g, Action<string> log)
        {
            lock (gate)
            {
                Reachable(dir);
                SafeGame sg = Find(s, g);
                if (sg == null) throw new Exception("In diesem Stand ist " + g.Name + " nicht enthalten.");
                if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
                if (g.AntiCheat != null) throw new Exception("Gesperrt: Das Spiel nutzt " + g.AntiCheat + ".");
                if (g.Root == null || !Directory.Exists(g.Root)) throw new Exception("Der Spielordner ist nicht da – das Spiel zuerst installieren.");
                string stage = Path.Combine(g.Root, ".mfg-wiederherstellen");
                try
                {
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                    Fetch(dir, sg.Files, stage);
                    HashSet<string> want = new HashSet<string>(sg.Files.Select(f => Path.Combine(g.Root, f.Rel)), StringComparer.OrdinalIgnoreCase);
                    List<string> extra = GameFiles(g, true).Where(f => !want.Contains(f)).ToList();
                    foreach (string f in extra)
                    {
                        // Vom Tool erst nach diesem Stand gelegt. Hat es dabei eine Spieldatei ersetzt, kommt das Original zurück
                        string bak = f + Util.BackupExt;
                        File.SetAttributes(f, FileAttributes.Normal);
                        if (File.Exists(bak)) { File.Copy(bak, f, true); if (!want.Contains(bak)) { File.SetAttributes(bak, FileAttributes.Normal); File.Delete(bak); } }
                        else File.Delete(f);
                        Profiles.Accept(f);
                    }
                    Place(sg.Files, stage, g.Root, sg.Root);
                    foreach (string f in want) Profiles.Accept(f);
                    log("✓ " + g.Name + ": " + sg.Files.Count + " Dateien vom " + s.Time.ToString("dd.MM.yyyy HH:mm") + " wiederhergestellt" + (extra.Count > 0 ? ", " + extra.Count + " spätere zurückgenommen" : "") + ".");
                    if (sg.Laa && sg.Exe != null)
                    {
                        string exe = Path.Combine(g.Root, sg.Exe);
                        if (File.Exists(exe) && !Laa.IsOn(exe)) Laa.Enable(exe, log);
                    }
                }
                finally { try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { } }
            }
        }

        public static void RestoreTool(string dir, SafeState s, Settings st, Action<string> log)
        {
            lock (gate)
            {
                Reachable(dir);
                string stage = Path.Combine(Settings.Dir, ".wiederherstellen"), auto = st.Get("backup.auto");
                try
                {
                    if (Directory.Exists(stage)) Directory.Delete(stage, true);
                    Fetch(dir, s.ToolFiles, stage);
                    Place(s.ToolFiles, stage, Settings.Dir, s.ToolDir);
                }
                finally { try { if (Directory.Exists(stage)) Directory.Delete(stage, true); } catch { } }
                st.Load();
                st.Set("backup.dir", dir); st.Set("backup.auto", auto);   // auf einem neuen PC kann das NAS anders heißen
                st.Save();
                log("✓ Bausteine und Einstellungen vom " + s.Time.ToString("dd.MM.yyyy HH:mm") + " wiederhergestellt (" + s.ToolFiles.Count + " Dateien).");
            }
        }

        // ------------------------------------------------------------ Quellcode
        public static int Sources(Settings st, Action<string> log)
        {
            string repo = st.Get("upd.repo"), dir = Path.Combine(Base(st), "quellcode");
            if (repo.Length == 0) return 0;
            Directory.CreateDirectory(dir);
            int n = 0;
            string tool = "tool-v" + Program.AppVersion + ".zip";
            if (!File.Exists(Path.Combine(dir, tool)))
            {
                string p = Path.Combine(dir, tool + ".part");
                try { Util.DownloadFile("https://codeload.github.com/" + repo + "/zip/refs/tags/v" + Program.AppVersion, p); }
                catch { Util.DownloadFile("https://codeload.github.com/" + repo + "/zip/refs/heads/main", p); }   // selbst gebaute Fassung ohne Release
                File.Move(p, Path.Combine(dir, tool)); n++;
            }
            IDictionary<string, object> rel = Js().DeserializeObject(Util.DownloadString("https://api.github.com/repos/" + repo + "/releases/tags/quellen")) as IDictionary<string, object>;
            object assets;
            if (rel != null && rel.TryGetValue("assets", out assets) && assets is IEnumerable)
                foreach (object o in (IEnumerable)assets)
                {
                    IDictionary<string, object> a = o as IDictionary<string, object>;
                    if (a == null) continue;
                    ReleaseAsset ra = new ReleaseAsset();
                    ra.Name = Path.GetFileName(Util.JsonStr(a, "name")); ra.Url = Util.JsonStr(a, "browser_download_url"); ra.Digest = Util.JsonStr(a, "digest");
                    object size; a.TryGetValue("size", out size);
                    string dest = Path.Combine(dir, ra.Name);
                    if (File.Exists(dest) && new FileInfo(dest).Length == Convert.ToInt64(size)) continue;
                    Components.Download(ra, dest + ".part", delegate { });
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(dest + ".part", dest); n++;
                }
            if (n > 0) log("✓ Quellcode gesichert (" + n + " neue Archive) → " + dir);
            return n;
        }
    }
}
