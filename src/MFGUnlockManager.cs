// MFG Unlock Manager – Multi Frame Generation für RTX 40 (Ada) einrichten
// Sprache: C# 5 / .NET Framework 4.x (wird mit dem in Windows enthaltenen csc.exe gebaut, siehe build.bat)
//
// Das Tool patcht selbst nichts. Das Freischalten übernimmt zur Laufzeit das MIT-lizenzierte
// ReShade-Addon "renodx-mfgunlock.addon64" (github.com/mavismmg/MFGAdaUnlock-RenoDx).
// Dieses Tool findet deine Spiele, lädt die nötigen Dateien, sichert/ersetzt nvngx_dlssg.dll,
// legt das Addon ab, schreibt die ReShade.ini und macht alles auf Wunsch rückgängig.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MFGUnlockManager
{
    static class Program
    {
        public const string AppVersion = "3.75";
        public const string DefaultRepo = "Magrider2011Gitty/MFG-Unlock-Manager";

        [STAThread]
        static void Main()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    // ------------------------------------------------------------------ Datenmodell
    class GameEntry
    {
        public string Name;
        public string Platform;
        public string Root;
        public string HintExe;
        public string Exe;
        public List<string> Dlls = new List<string>();
        public List<string> Backups = new List<string>();
        public Version DllVersion;
        public Version OrigVersion;
        public bool Scanned;
        public bool AddonInstalled;
        public bool HasReShade;
        public bool IniEnabled = true;
        public int IniMax = 4;
        public int IniForce;
        public bool IniFlip;
        // Live-Zustand (vom Monitor-Thread gesetzt)
        public volatile bool Running;
        public volatile int LoadState; // 1 = Addon geladen, -1 = Addon-Fehler, -2 = ReShade nicht geladen, 0 = unbekannt
        public DateTime RunStart;
        // Spielstart über den Launcher
        public string AppId = "", EpicNs = "", EpicItem = "", EpicApp = "", GogId = "", UbiId = "";
        // Sitzungsbericht (Start aus dem Tool)
        public DateTime SessionArmed = DateTime.MinValue;
        public bool SessionActive;
        public int SessionLogStart;
        // Live-Zustand von DLSS 5 (aus der ReShade.log mitgelesen): -1 unbekannt, 0 aus, 1 läuft, 2 an, wartet auf erstes Bild
        public volatile int NrState = -1;
        public string NrMode = "";
        public string NrHotkey = "F6";
        public int NrToggleVk;
        // Feeder-Pfad (ältere Spiele ohne DLSS)
        public string Api = "";
        public bool Is32;
        public bool Analyzed;
        public bool HasDlssBeside;
        public string MvProvider;
        public List<string> SrFiles = new List<string>();
        public List<string> NrFiles = new List<string>();
        public List<string> ConsumerFiles = new List<string>();   // Hotkey des OptiScaler-DLSS-NR-Forks ([DlssNr] ToggleKey), 0 = keiner
        public bool NrEvalOk, NrUpscaleBlocked;
        public volatile int MfgLive;

        // Kompatibilität mit anderen ReShade-Addons (z. B. RenoDX DLSS5)
        public string AddonDir;
        public List<string> ForeignAddons = new List<string>();
        public List<string> PausedAddons = new List<string>();
        // Alles, was im Spielordner an Mods liegt (auch fremde), und was sich davon in die Quere kommt
        public volatile List<ModItem> Mods = new List<ModItem>();
        public volatile List<ModWarning> ModWarnings = new List<ModWarning>();
        // Festgehaltene Bausteine (Hold.cs) und davon die, für die ein Update wartet
        public volatile bool DgvWay;   // altes Spiel nimmt dgVoodoo2 statt DXVK (Reserve oder schon so eingerichtet)
        public volatile string AltFg = "";   // Frame Generation ohne MFG-Addon: fsr, xess, dlss (AltFg.cs)
        public StatusInfo EasyInfo; public string EasyKey;   // Merker der einfachen Ansicht
        public bool PicOn;                // eigene Bildverbesserung im Preset eingeschaltet
        public volatile int AnrSeen;       // letzter Lauf mit ANR: 1 geladen, -1 nicht geladen, 0 noch keiner
        public volatile string AltPending = "";   // Wahl, die nach dem Beenden des Spiels nachgeholt wird
        public volatile List<string> Held = new List<string>(), HeldBack = new List<string>();
        // Addons, die neben der EXE liegen, obwohl ReShade über AddonPath woanders sucht → werden NICHT geladen
        public List<string> StrayAddons = new List<string>();
        public string AutopilotNote;
        public bool HasDlss5;
        public Version SlVersion;
        public Version SrVersion;
        public string ConflictWarning;
        public string WrongProxy;      // ReShade liegt unter einem Namen, den das Spiel nie lädt (z. B. d3d9.dll in DX12)
        public string RdxTag = "";     // von uns installiertes RenoDX DLSS5 (Release-Tag)
        public List<string> SlFiles = new List<string>();
        public HotKey FeedToggle;
        public List<string> SiblingExes;   // weitere Spiel-EXEs im selben Ordner (z. B. Einzel-/Mehrspieler)
        public volatile string RunExe;
        public volatile bool SawMfg, SawNr;
        public volatile int GoodDev;          // Abweichungen vom funktionierenden Stand beim Start
        public long HostLen0 = -1;            // Größe von host64\ReShade.log beim Spielstart   // in diesem Lauf nachweislich aktiv (für „lief schon mal“)     // EXE, die gerade tatsächlich läuft
        public volatile string FpsCsv;  // laufende PresentMon-Messung      // Feeder (host64): Effekt-Taste, die „DLSS 5 Feed“ in ReShade an/aus schaltet
        // OptiScaler / Updates / Anti-Cheat
        public bool OptiInstalled;
        public string OptiTag = "";
        public string OptiProxy = "";
        public string AntiCheat;
        public List<string> Outdated = new List<string>();
        // DLSS5-Feeder / DLSS5-Bridge
        public string FeedTag = "";
        public string BridgeTag = "";
        public bool FeedPresent;
        public bool BridgePresent;
        public string Consumer;
        public bool HasDlssnr;

        public bool HasFg { get { return Dlls.Count > 0 || Backups.Count > 0; } }
        public bool DllOk { get { return DllVersion != null && DllVersion.Major >= 310; } }
        public string ExeDir { get { return Exe != null ? System.IO.Path.GetDirectoryName(Exe) : null; } }
        // Bringt das Spiel DLSS in eigenen Ordnern mit? (nvngx_dlss.dll direkt neben EXE oder Add-ons kann auch von uns stammen)
        public bool ShipsDlss
        {
            get
            {
                return SrFiles.Any(f =>
                {
                    string d = System.IO.Path.GetDirectoryName(f);
                    return !Util.SamePath(d, ExeDir) && !Util.SamePath(d, AddonDir) && f.IndexOf("host64", StringComparison.OrdinalIgnoreCase) < 0 && f.IndexOf("Backup", StringComparison.OrdinalIgnoreCase) < 0;
                });
            }
        }
        // Streamline vor 2.7 kennt nur ein Zwischenbild: Das MFG-Addon erzwingt dort nicht mehr als 2x
        public bool OnlyTwo { get { return SlVersion != null && SlVersion < new Version(2, 7); } }
        public string MultText
        {
            get { return OnlyTwo && !OptiInstalled ? "nur 2x möglich" : IniForce >= 2 ? IniForce + "x erzwungen" : "bis " + IniMax + "x"; }
        }
    }

    // ------------------------------------------------------------------ Einstellungen
    class Settings
    {
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MFGUnlockManager"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "settings.txt"); } }

        public string Get(string key)
        {
            string v;
            lock (values) { return values.TryGetValue(key, out v) ? v : ""; }
        }
        public void Set(string key, string value)
        {
            lock (values) { values[key] = value ?? ""; }
        }
        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = line.IndexOf('\t');
                    if (i > 0) values[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { }
        }
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                List<string> lines = new List<string>();
                lock (values) { foreach (KeyValuePair<string, string> kv in values) lines.Add(kv.Key + "\t" + kv.Value); }
                File.WriteAllLines(FilePath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ Hilfsfunktionen
    static class Util
    {
        public static bool SamePath(string a, string b)
        {
            return a != null && b != null && a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        public const string AddonName = "renodx-mfgunlock.addon64";
        public const string DllName = "nvngx_dlssg.dll";
        public const string BackupExt = ".mfgbak";
        public const string IniSection = "RenoDX.MFGUnlock";
        public static readonly string[] IniOrder = { "Enabled", "MaxCount", "ForceFlipMeteringOff", "TemporalFix", "ForceMultiplier", "RaiseFrameCeiling", "ForceOTAPlugins" };

        public static string AddonPage { get { return "https://github.com/" + Catalog.Repo("mfg") + "/releases"; } }
        public const string DllPage = "https://www.techpowerup.com/download/nvidia-dlss-3-frame-generation-dll/";
        public const string ReShadePage = "https://reshade.me/";

        public static Version GetVersion(string path)
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
            }
            catch { return new Version(0, 0, 0, 0); }
        }

        public static string VerText(Version v)
        {
            if (v == null || (v.Major == 0 && v.Minor == 0)) return "?";
            return v.Major + "." + v.Minor + "." + v.Build;
        }

        public static Version MaxVersion(IEnumerable<string> files)
        {
            Version best = null;
            foreach (string f in files)
            {
                Version v = GetVersion(f);
                if (best == null || v > best) best = v;
            }
            return best;
        }

        public static List<string> FindFiles(string root, string pattern, int maxDepth)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;
            Walk(root, pattern, 0, maxDepth, result);
            return result;
        }

        static void Walk(string dir, string pattern, int depth, int maxDepth, List<string> result)
        {
            try { result.AddRange(Directory.GetFiles(dir, pattern)); } catch { }
            if (depth >= maxDepth) return;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { return; }
            foreach (string s in subs)
            {
                if (SkipDir.IsMatch(Path.GetFileName(s))) continue;
                try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; }
                catch { continue; }
                Walk(s, pattern, depth + 1, maxDepth, result);
            }
        }

        // Ordner, in denen andere Tools ihre Sicherungen ablegen (z. B. _DLSS5_Backup) – dort nie etwas anfassen
        public static readonly Regex SkipDir = new Regex(@"backup|^reshade-shaders$|^reshade-presets$|^_mfg", RegexOptions.IgnoreCase);

        // Ein einziger Durchlauf für mehrere Dateinamen
        public static Dictionary<string, List<string>> FindMany(string root, string[] names, int maxDepth)
        {
            Dictionary<string, List<string>> r = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in names) r[n] = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return r;
            WalkMany(root, r, 0, maxDepth);
            return r;
        }
        static void WalkMany(string dir, Dictionary<string, List<string>> r, int depth, int maxDepth)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir))
                {
                    List<string> l;
                    if (r.TryGetValue(Path.GetFileName(f), out l)) l.Add(f);
                }
            }
            catch { }
            if (depth >= maxDepth) return;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { return; }
            foreach (string s in subs)
            {
                if (SkipDir.IsMatch(Path.GetFileName(s))) continue;
                try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; }
                catch { continue; }
                WalkMany(s, r, depth + 1, maxDepth);
            }
        }

        // ReShade lädt Addons aus [ADDON] AddonPath (falls gesetzt), sonst neben der EXE
        public static string AddonDir(string exeDir)
        {
            if (exeDir == null) return null;
            Dictionary<string, string> a = ReadIniSection(Path.Combine(exeDir, "ReShade.ini"), "ADDON");
            string p;
            if (a.TryGetValue("AddonPath", out p))
            {
                p = p.Trim().Trim('"');
                if (p.Length > 0)
                {
                    try
                    {
                        string full = Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(exeDir, p));
                        if (Directory.Exists(full)) return full.TrimEnd('\\');
                    }
                    catch { }
                }
            }
            return exeDir;
        }

        public const string PauseExt = ".mfgpause";

        // Andere ReShade-Addons (aktive und von uns pausierte)
        public static void ForeignAddons(IEnumerable<string> dirs, List<string> active, List<string> paused)
        {
            active.Clear(); paused.Clear();
            foreach (string d in dirs.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string[] files;
                try { files = Directory.GetFiles(d); } catch { continue; }
                foreach (string f in files)
                {
                    string n = Path.GetFileName(f);
                    if (n.Equals(AddonName, StringComparison.OrdinalIgnoreCase) || n.Equals(AddonName + PauseExt, StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".addon", StringComparison.OrdinalIgnoreCase)) active.Add(f);
                    else if (n.EndsWith(".addon64" + PauseExt, StringComparison.OrdinalIgnoreCase) || n.EndsWith(".addon" + PauseExt, StringComparison.OrdinalIgnoreCase)) paused.Add(f);
                }
            }
        }

        // ---- Manifest: welche Dateien hat MFG Unlock ersetzt (Größe + Version), damit die
        //      Deinstallation keine Dateien zurückdreht, die inzwischen ein anderes Tool geändert hat
        public static string ManifestPath(string exeDir) { return Path.Combine(exeDir, "MFGUnlock.manifest"); }

        public static Dictionary<string, string> ReadManifest(string exeDir)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string p = ManifestPath(exeDir);
            if (!File.Exists(p)) return r;
            foreach (string l in File.ReadAllLines(p, Encoding.UTF8))
            {
                int i = l.IndexOf('\t');
                if (i > 0) r[l.Substring(0, i)] = l.Substring(i + 1);
            }
            return r;
        }
        public static void WriteManifest(string exeDir, Dictionary<string, string> m)
        {
            string p = ManifestPath(exeDir);
            if (m.Count == 0) { if (File.Exists(p)) File.Delete(p); return; }
            File.WriteAllLines(p, m.Select(kv => kv.Key + "\t" + kv.Value).ToArray(), Encoding.UTF8);
        }
        public static string Fingerprint(string file)
        {
            return new FileInfo(file).Length + "|" + GetVersion(file);
        }

        static readonly Regex BadExe = new Regex(
            @"unins|crash|report|setup|redist|prereq|easyanticheat|eac_|battleye|beservice|helper|cefprocess|update|install|dotnet|7z|python|ffmpeg|benchmark|launcher|bootstrap|dxwebsetup|ue4game|ue5game|vc_|dxsetup|touchup|cleanup",
            RegexOptions.IgnoreCase);

        // Sucht die EXE, neben die ReShade gehört (bei Unreal die *-Win64-Shipping.exe)
        public static bool IsHelperExe(string p) { return BadExe.IsMatch(Path.GetFileNameWithoutExtension(p)); }

        public static string GuessExe(GameEntry g)
        {
            string best = null;
            double bestScore = double.MinValue;
            foreach (string p in FindFiles(g.Root, "*.exe", 5))
            {
                if (!p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                string fn = Path.GetFileNameWithoutExtension(p);
                if (BadExe.IsMatch(fn)) continue;
                double score = 0;
                if (fn.EndsWith("Shipping", StringComparison.OrdinalIgnoreCase)) score += 1000;
                if (p.IndexOf(@"\Binaries\Win64\", StringComparison.OrdinalIgnoreCase) >= 0) score += 300;
                if (p.IndexOf(@"\Engine\", StringComparison.OrdinalIgnoreCase) >= 0) score -= 500;
                if (g.HintExe != null && string.Equals(p, g.HintExe, StringComparison.OrdinalIgnoreCase)) score += 200;
                int depth = p.Length > g.Root.Length ? p.Substring(g.Root.Length).Count(c => c == '\\') : 0;
                score -= depth * 15;
                try { score += new FileInfo(p).Length / (1024.0 * 1024.0); } catch { }
                if (score > bestScore) { bestScore = score; best = p; }
            }
            if (best == null && g.HintExe != null && File.Exists(g.HintExe)) best = g.HintExe;
            return best;
        }

        public static List<string> DetectReShade(string exeDir)
        {
            List<string> hits = new List<string>();
            if (string.IsNullOrEmpty(exeDir)) return hits;
            foreach (string n in new[] { "dxgi.dll", "d3d12.dll", "d3d11.dll", "d3d10.dll", "d3d9.dll", "opengl32.dll", "dinput8.dll", "ReShade64.dll", "mfg-reshade32.dll", "mfg-reshade64.dll" })
            {
                string p = Path.Combine(exeDir, n);
                if (!File.Exists(p)) continue;
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(p);
                    bool isRs = n == "ReShade64.dll"
                        || (vi.ProductName ?? "").IndexOf("ReShade", StringComparison.OrdinalIgnoreCase) >= 0
                        || (vi.FileDescription ?? "").IndexOf("ReShade", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isRs) hits.Add(n + " " + vi.FileVersion);
                }
                catch { }
            }
            return hits;
        }

        // ---- Netz
        static WebClient Client()
        {
            WebClient wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "MFGUnlockManager/2.0 (Windows)";
            return wc;
        }
        // Mit Ausweichweg: Antwortet GitHub nicht, springt die zweite Ablage ein (Mirror.cs)
        public static string DownloadString(string url) { return Mirror.String(url, RawString); }
        internal static string RawString(string url)
        {
            using (WebClient wc = Client()) { wc.Encoding = Encoding.UTF8; return wc.DownloadString(url); }
        }
        public static void DownloadFile(string url, string dest)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            string tmp = dest + ".part";
            Mirror.File_(url, tmp, RawFile);
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
        }

        internal static void RawFile(string url, string dest) { using (WebClient wc = Client()) wc.DownloadFile(url, dest); }

        public static bool ExtractEntry(string zip, Func<string, bool> match, string dest)
        {
            using (ZipArchive za = ZipFile.OpenRead(zip))
            {
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    if (e.Name.Length == 0 || !match(e.Name)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    return true;
                }
            }
            return false;
        }

        public static string DownloadsFolder()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders"))
                {
                    if (k != null)
                    {
                        object o = k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}");
                        if (o != null && Directory.Exists(o.ToString())) return o.ToString();
                    }
                }
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        public static string JsonStr(IDictionary<string, object> d, string key)
        {
            object o;
            return d != null && d.TryGetValue(key, out o) && o != null ? o.ToString() : "";
        }

        // ---- INI
        public static Dictionary<string, string> ReadIniSection(string iniPath)
        {
            return ReadIniSection(iniPath, IniSection);
        }

        public static Dictionary<string, string> ReadIniSection(string iniPath, string section)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(iniPath)) return r;
            bool inSec = false;
            foreach (string l in File.ReadAllLines(iniPath))
            {
                Match h = Regex.Match(l, @"^\s*\[(.+)\]\s*$");
                if (h.Success) { inSec = string.Equals(h.Groups[1].Value, section, StringComparison.OrdinalIgnoreCase); continue; }
                if (!inSec) continue;
                Match kv = Regex.Match(l, @"^\s*([^=;#]+?)\s*=\s*(.*?)\s*$");
                if (kv.Success) r[kv.Groups[1].Value] = kv.Groups[2].Value;
            }
            return r;
        }

        // values == null entfernt den Abschnitt
        public static void WriteIniSection(string iniPath, Dictionary<string, string> values)
        {
            List<string> outLines = new List<string>();
            if (File.Exists(iniPath))
            {
                bool skip = false;
                foreach (string l in File.ReadAllLines(iniPath))
                {
                    Match h = Regex.Match(l, @"^\s*\[(.+)\]\s*$");
                    if (h.Success) skip = h.Groups[1].Value == IniSection;
                    if (!skip) outLines.Add(l);
                }
            }
            while (outLines.Count > 0 && string.IsNullOrWhiteSpace(outLines[outLines.Count - 1])) outLines.RemoveAt(outLines.Count - 1);
            if (values != null)
            {
                if (outLines.Count > 0) outLines.Add("");
                outLines.Add("[" + IniSection + "]");
                foreach (string k in IniOrder) outLines.Add(k + "=" + values[k]);
            }
            File.WriteAllLines(iniPath, outLines.ToArray(), new UTF8Encoding(false));
        }

        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }
    }

    // ------------------------------------------------------------------ Spiele-Clients auslesen
    static class Libraries
    {
        static string Reg(RegistryKey hive, string path, string name)
        {
            try
            {
                using (RegistryKey k = hive.OpenSubKey(path))
                {
                    if (k == null) return null;
                    object o = k.GetValue(name);
                    return o == null ? null : o.ToString();
                }
            }
            catch { return null; }
        }

        static GameEntry Add(List<GameEntry> list, string name, string platform, string root, string exe)
        {
            if (string.IsNullOrEmpty(root)) return null;
            root = root.Replace('/', '\\');
            if (root.Length > 3) root = root.TrimEnd('\\');
            if (!Directory.Exists(root)) return null;
            foreach (GameEntry g in list)
                if (string.Equals(g.Root, root, StringComparison.OrdinalIgnoreCase)) return null;
            GameEntry e = new GameEntry();
            e.Name = string.IsNullOrEmpty(name) ? Path.GetFileName(root) : name;
            e.Platform = platform;
            e.Root = root;
            e.HintExe = string.IsNullOrEmpty(exe) ? null : exe.Replace('/', '\\');
            list.Add(e);
            return e;
        }

        public static List<GameEntry> DetectAll(Settings settings, Action<string> log)
        {
            List<GameEntry> list = new List<GameEntry>();
            Try("Steam", log, delegate { Steam(list, log); });
            Try("Epic", log, delegate { Epic(list, log); });
            Try("GOG", log, delegate { Gog(list, log); });
            Try("Ubisoft", log, delegate { Ubisoft(list, log); });
            Try("EA", log, delegate { EA(list, log); });
            Try("Xbox", log, delegate { Xbox(list, log); });
            Try("Rockstar", log, delegate { Rockstar(list, log); });
            foreach (string f in settings.Get("folders").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                Add(list, null, "Manuell", f, null);
            foreach (string lib in settings.Get("libdirs").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                Try("Ordner " + lib, log, delegate { FolderLibrary(list, lib, log); });
            list.Sort(delegate (GameEntry a, GameEntry b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        // Rockstar Games Launcher: HKLM\SOFTWARE\WOW6432Node\Rockstar Games\<Spiel>\InstallFolder
        static void Rockstar(List<GameEntry> list, Action<string> log)
        {
            int n = 0;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Rockstar Games"))
            {
                if (k == null) return;
                foreach (string sub in k.GetSubKeyNames())
                {
                    if (Regex.IsMatch(sub, "Launcher|Social Club", RegexOptions.IgnoreCase)) continue;
                    using (RegistryKey gk = k.OpenSubKey(sub))
                    {
                        string dir = gk == null ? null : gk.GetValue("InstallFolder") as string;
                        // Der Launcher nennt oft nur einen Unterordner (…\Grand Theft Auto IV\GTAIV), den Steam oder Epic schon kennt
                        if (list.Any(x => LogParse.Inside(dir, x.Root))) continue;
                        if (Add(list, sub, "Rockstar", dir, null) != null) n++;
                    }
                }
            }
            if (n > 0) log("Rockstar: " + n + " Spiele");
        }

        // Ordner mit mehreren Spielen (z. B. D:\Spiele): jeder Unterordner mit einer EXE ist ein Spiel
        static readonly Regex NotAGame = new Regex(@"^(steamapps|SteamLibrary|Steam|Epic Games|GOG Galaxy|GOG Games|Ubisoft|EA Games|XboxGames|WindowsApps|Rockstar Games Launcher|\$.*|_.*)$", RegexOptions.IgnoreCase);

        static void FolderLibrary(List<GameEntry> list, string lib, Action<string> log)
        {
            if (!Directory.Exists(lib)) { log("Spieleordner nicht gefunden: " + lib); return; }
            int n = 0;
            foreach (string sub in Directory.GetDirectories(lib))
            {
                string name = Path.GetFileName(sub);
                if (NotAGame.IsMatch(name)) continue;
                string prefix = sub.TrimEnd('\\') + "\\";
                if (list.Any(g => g.Root.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) continue;   // enthält bereits erkannte Spiele (z. B. eine Steam-Bibliothek)
                bool exe = false;
                try { exe = Util.FindFiles(sub, "*.exe", 4).Any(p => !Util.IsHelperExe(p)); } catch { }
                if (!exe) continue;
                if (Add(list, name, "Ordner", sub, null) != null) n++;
            }
            log("Spieleordner " + lib + ": " + n + " Spiele");
        }

        static void Try(string what, Action<string> log, Action a)
        {
            try { a(); } catch (Exception ex) { log(what + ": Fehler beim Auslesen – " + ex.Message); }
        }

        static void Steam(List<GameEntry> list, Action<string> log)
        {
            string steam = Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (string.IsNullOrEmpty(steam)) steam = Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            if (string.IsNullOrEmpty(steam)) return;
            steam = steam.Replace('/', '\\');
            if (!Directory.Exists(steam)) return;

            HashSet<string> libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            libs.Add(steam);
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
                    libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));

            int n = 0;
            foreach (string lib in libs)
            {
                string apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                string[] acfs;
                try { acfs = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch { continue; }
                foreach (string acf in acfs)
                {
                    string txt;
                    try { txt = File.ReadAllText(acf); } catch { continue; }
                    Match mn = Regex.Match(txt, "\"name\"\\s+\"(.+?)\"");
                    Match md = Regex.Match(txt, "\"installdir\"\\s+\"(.+?)\"");
                    if (!mn.Success || !md.Success) continue;
                    string name = mn.Groups[1].Value;
                    if (Regex.IsMatch(name, "Redistributable|Steamworks|Proton|Steam Linux Runtime|SteamVR", RegexOptions.IgnoreCase)) continue;
                    int before = list.Count;
                    GameEntry ge = Add(list, name, "Steam", Path.Combine(apps, "common", md.Groups[1].Value), null);
                    if (ge != null)
                    {
                        Match ma = Regex.Match(txt, "\"appid\"\\s+\"(\\d+)\"");
                        ge.AppId = ma.Success ? ma.Groups[1].Value : Regex.Match(Path.GetFileName(acf), @"\d+").Value;
                    }
                    if (list.Count > before) n++;
                }
            }
            log("Steam: " + n + " Spiele in " + libs.Count + " Bibliothek(en)");
        }

        static void Epic(List<GameEntry> list, Action<string> log)
        {
            string appData = Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath");
            string dir = !string.IsNullOrEmpty(appData)
                ? Path.Combine(appData, "Manifests")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            int n = 0;
            foreach (string f in Directory.GetFiles(dir, "*.item"))
            {
                try
                {
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                    string loc = Util.JsonStr(d, "InstallLocation");
                    string exe = Util.JsonStr(d, "LaunchExecutable");
                    if (loc.Length == 0 || exe.Length == 0) continue;
                    int before = list.Count;
                    GameEntry ge = Add(list, Util.JsonStr(d, "DisplayName"), "Epic", loc, Path.Combine(loc, exe));
                    if (ge != null)
                    {
                        ge.EpicNs = Util.JsonStr(d, "CatalogNamespace");
                        ge.EpicItem = Util.JsonStr(d, "CatalogItemId");
                        ge.EpicApp = Util.JsonStr(d, "AppName");
                    }
                    if (list.Count > before) n++;
                }
                catch { }
            }
            log("Epic: " + n + " Spiele");
        }

        static void Gog(List<GameEntry> list, Action<string> log)
        {
            int n = 0;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
            {
                if (k == null) return;
                foreach (string id in k.GetSubKeyNames())
                {
                    using (RegistryKey g = k.OpenSubKey(id))
                    {
                        if (g == null) continue;
                        object name = g.GetValue("gameName"), path = g.GetValue("path"), exe = g.GetValue("exe");
                        if (path == null) continue;
                        int before = list.Count;
                        GameEntry ge = Add(list, name == null ? null : name.ToString(), "GOG", path.ToString(), exe == null ? null : exe.ToString());
                        if (ge != null) ge.GogId = (g.GetValue("gameID") ?? id).ToString();
                        if (list.Count > before) n++;
                    }
                }
            }
            log("GOG: " + n + " Spiele");
        }

        static void Ubisoft(List<GameEntry> list, Action<string> log)
        {
            int n = 0;
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
            {
                if (k == null) return;
                foreach (string id in k.GetSubKeyNames())
                {
                    using (RegistryKey g = k.OpenSubKey(id))
                    {
                        if (g == null) continue;
                        object dir = g.GetValue("InstallDir");
                        if (dir == null) continue;
                        int before = list.Count;
                        GameEntry ge = Add(list, null, "Ubisoft", dir.ToString(), null);
                        if (ge != null) ge.UbiId = id;
                        if (list.Count > before) n++;
                    }
                }
            }
            log("Ubisoft: " + n + " Spiele");
        }

        static void EA(List<GameEntry> list, Action<string> log)
        {
            int n = 0;
            string[] bases =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EA Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Origin Games")
            };
            foreach (string b in bases)
            {
                if (!Directory.Exists(b)) continue;
                foreach (string d in Directory.GetDirectories(b))
                {
                    int before = list.Count;
                    Add(list, null, "EA", d, null);
                    if (list.Count > before) n++;
                }
            }
            if (n > 0) log("EA: " + n + " Spiele");
        }

        static void Xbox(List<GameEntry> list, Action<string> log)
        {
            int n = 0;
            foreach (DriveInfo di in DriveInfo.GetDrives())
            {
                try
                {
                    if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                    string xb = Path.Combine(di.RootDirectory.FullName, "XboxGames");
                    if (!Directory.Exists(xb)) continue;
                    foreach (string d in Directory.GetDirectories(xb))
                    {
                        string content = Path.Combine(d, "Content");
                        int before = list.Count;
                        Add(list, Path.GetFileName(d), "Xbox", Directory.Exists(content) ? content : d, null);
                        if (list.Count > before) n++;
                    }
                }
                catch { }
            }
            if (n > 0) log("Xbox/Game Pass: " + n + " Spiele (Dateizugriff evtl. gesperrt)");
        }
    }
}
