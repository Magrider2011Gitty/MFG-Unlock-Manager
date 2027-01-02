// Macht Bilder vom Fenster und den Menüs, damit man das Aussehen ohne Windows-PC prüfen kann (nur GitHub Actions).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        static void Grab(string file, Rectangle r)
        {
            r.Intersect(SystemInformation.VirtualScreen);
            using (Bitmap b = new Bitmap(r.Width, r.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(file, ImageFormat.Png);
            }
        }

        static void Wait(int ms) { DateTime t = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < t) { Application.DoEvents(); Thread.Sleep(10); } }

        static int bad;
        static void Must(bool ok, string text) { Console.WriteLine((ok ? "OK   " : "FALSCH ") + text); if (!ok) { bad++; Environment.ExitCode = 1; } }

        static Dictionary<string, string> Snap(string root)
        {
            Dictionary<string, string> r = new Dictionary<string, string>();
            using (System.Security.Cryptography.SHA1 h = System.Security.Cryptography.SHA1.Create())
                foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    if (!f.EndsWith(".ini") && !f.EndsWith(".cfg") && !f.EndsWith(".mfgbak") && !f.EndsWith(".manifest")) r[f] = Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(f)));
            return r;
        }
        static bool Equal(Dictionary<string, string> a, Dictionary<string, string> b) { return a.Count == b.Count && a.All(x => b.ContainsKey(x.Key) && b[x.Key] == x.Value); }

        // „ReShade mit MFG“ einschalten, daran arbeiten, zurückschalten – danach muss jede Datei wieder dieselbe sein
        void BundleTest(GameEntry g)
        {
            string src = Environment.GetEnvironmentVariable("MFG_BUNDLE_DIR"), d = g.ExeDir;
            if (string.IsNullOrEmpty(src)) return;
            Directory.CreateDirectory(Bundle.Folder);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(Bundle.Folder, Path.GetFileName(f)), true);
            settings.Set("mrs.tag", "mfg-reshade-test"); settings.Set("feed.tag", "x"); settings.Save();
            Action<string> log = s => Console.WriteLine("     " + s);
            string shaders = Path.Combine(d, "reshade-shaders", "Shaders"), host = Path.Combine(d, "host64");
            Directory.CreateDirectory(shaders); Directory.CreateDirectory(host);
            for (int i = 0; i < 4 && !File.Exists(settings.Get("rs.dll32")); i++) try { Components.UpdateReShade(settings, log); } catch (Exception ex) { log("ReShade: " + ex.Message); System.Threading.Thread.Sleep(15000); }   // reshade.me antwortet auf dem Server nicht immer
            Must(File.Exists(settings.Get("rs.dll32")), "normales ReShade geladen");
            File.Copy(settings.Get("rs.dll32"), Path.Combine(d, "dxgi.dll"), true);
            File.WriteAllText(Path.Combine(d, "dlss5-feed.addon32"), "feeder"); File.WriteAllText(Path.Combine(d, "mfg-probe.addon32"), "probe");
            File.WriteAllText(Path.Combine(shaders, "DLSS5_Feed.fx"), "DLSS5_MV_PROVIDER == 5"); File.WriteAllText(Path.Combine(shaders, "ReShade.fxh"), "h");
            File.WriteAllText(Path.Combine(host, "dlss5-feed-host64.exe"), "host"); File.WriteAllText(Path.Combine(host, "renodx-dlss5.addon64"), "r");
            File.WriteAllText(Path.Combine(d, "dlss5-feed.cfg"), "mode=2\ncast_key=119\ncast_mods=0\npreset=5\n");
            File.WriteAllText(Path.Combine(d, "ReShade.ini"), "[GENERAL]\r\nPresetPath=.\\ReShadePreset.ini\r\n");
            File.WriteAllText(Path.Combine(d, "ReShadePreset.ini"), "PreprocessorDefinitions=DLSS5_MV_PROVIDER=5\r\nTechniques=DLSS5_Feed@DLSS5_Feed.fx\r\n");
            RefreshGameState(g);
            Must(g.HasReShade && g.FeedPresent && !Bundle.Active(g), "Ausgangslage erkannt");
            Dictionary<string, string> before = Snap(d);

            Bundle.Enable(g, log);
            RefreshGameState(g);
            Must(Bundle.Active(g) && Bundle.FeederOn(d) && g.HasReShade && g.FeedPresent && Probe.Installed(g) && FeedPanel.HasBuiltInMotion(g), "eingeschaltet und überall erkannt");
            Must(Directory.GetFiles(d, "*.addon32").Length == 0 && !File.Exists(Path.Combine(shaders, "DLSS5_Feed.fx")), "keine Einzeldateien mehr aktiv");
            Must(new FileInfo(Path.Combine(host, "dlss5-feed-host64.exe")).Length > 1000, "passender Helfer liegt in host64");
            Must(!Bundle.Outdated(g) && !g.Outdated.Contains(Bundle.Name) && !g.Outdated.Contains("Feeder"), "gilt als aktuell");
            Dictionary<string, string> cfg = FeedPanel.Read(FeedPanel.CfgPath(g));
            Must(cfg["panel_key"] == "119" && cfg["panel_mods"] == "0" && cfg["cast_mods"] == "4" && cfg["preset"] == "5", "F8 = Menü, Umschalt+F8 = Panel, übrige Einstellungen bleiben");
            OptimizeFeeder(g);
            cfg = FeedPanel.Read(FeedPanel.CfgPath(g));
            Must(cfg["cast_mods"] == "4" && cfg["panel_key"] == "119", "„Empfohlen einstellen“ belegt F8 nicht doppelt");
            bool normal = false;
            Bundle.Around(g, log, delegate { normal = !Bundle.Active(g) && File.Exists(Path.Combine(d, "dlss5-feed.addon32")); });
            Must(normal && Bundle.Active(g), "Arbeiten laufen auf den normalen Dateien, danach wieder an");
            File.AppendAllText(Path.Combine(host, "dlss5-feed-host64.exe"), "x");
            Must(Bundle.Outdated(g), "abweichender Helfer wird bemerkt");
            Bundle.Refresh(g, settings, log);
            Must(!Bundle.Outdated(g), "und aktualisiert");
            string diag = Diagnose(g);
            Must(diag.Contains("ReShade mit MFG: Feeder, Probe und Menü in einer Datei"), "Diagnose nennt den Build");

            Bundle.Disable(g, log);
            RefreshGameState(g);
            Must(!Bundle.Active(g) && g.FeedPresent, "zurückgeschaltet");
            Must(Equal(before, Snap(d)), "jede Datei ist wieder die ursprüngliche");
            DxvkTest(g, log);
            RsTest(Path.GetDirectoryName(g.Root), log);
            OptiTest(Path.GetDirectoryName(g.Root), log);
            RefreshGameState(g);
            g.AntiCheat = "Test"; bool blocked = false;
            try { Bundle.Enable(g, log); } catch { blocked = true; }
            g.AntiCheat = null;
            Must(blocked && !Bundle.Active(g), "bei Anti-Cheat gesperrt");
            Bundle.Enable(g, log);
            RefreshGameState(g); RefreshList(g.Root);
            Console.WriteLine(bad == 0 ? "ERG Umschalten: alles in Ordnung" : "ERG Umschalten: " + bad + " Fehler");
        }

        static Dictionary<string, string> Full(string root) { return Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f.Substring(root.Length), f => Components.Sha256(f)); }

        // Sicherung: vollständiger Durchlauf über eine Netzwerkfreigabe, mit Schäden, Umzug und Rückweg
        // GitHub „fällt aus“: Tool und eigene Bausteine kommen aus der Ablage auf dem NAS
        void MirrorTest()
        {
            Action<string> log = t => Console.WriteLine("     " + t);
            string old = settings.Get("backup.dir"), nas = @"C:\mfgnas\ablagetest", repo = "Magrider2011Gitty/MFG-Unlock-Manager", up = settings.Get("upd.repo");
            Directory.CreateDirectory(nas); settings.Set("backup.dir", nas); settings.Set("upd.repo", repo); settings.Set("mirror.seen", ""); Mirror.Init(settings, log);
            try
            {
                int n = Mirror.Fill(log); string a = Mirror.NasDir;
                Must(n > 10 && File.Exists(Path.Combine(a, "ablage.json")) && Directory.GetFiles(a, "*.part", SearchOption.AllDirectories).Length == 0, "Ablage gefüllt: " + n + " Dateien");
                Must(Mirror.Fill(log) == 0, "beim zweiten Mal nichts zu tun");
                Func<string, int> dx = x => x == "d3d9-32.dll" ? 3 : 0, exe = x => x == "MFG-Unlock-Manager.exe" ? 3 : 0;
                ReleaseAsset gh = Components.LatestTaggedAsset(repo, "mfg-dxvk-", dx);
                Mirror.TestBlock = "github"; Mirror.TestReset();
                ReleaseAsset na = Components.LatestTaggedAsset(repo, "mfg-dxvk-", dx), tool = Components.LatestAsset(repo, 0, exe);
                Must(na.Tag == gh.Tag && na.Digest == gh.Digest && na.Url.StartsWith(a) && tool.Tag.StartsWith("v3."), "ohne GitHub: dieselbe Fassung vom NAS (" + na.Tag + ", " + tool.Tag + ")");
                string f = Path.Combine(nas, "probe.dll"); Components.Download(na, f, log); Must(Components.IsPe32(f), "geladen und Prüfsumme richtig");
                File.Delete(f); Util.DownloadFile(gh.Url, f); Must(Components.IsPe32(f), "auch eine alte GitHub-Adresse wird umgeleitet");
                File.AppendAllText(na.Url, "x"); bool no = false; try { Components.Download(na, f, log); } catch { no = true; } Must(no && !File.Exists(f), "beschädigte Datei abgelehnt");
                no = false; try { Components.LatestAsset("optiscaler/OptiScaler", 0, x => 3); } catch { no = true; } Must(no, "fremde Projekte kommen nicht aus der Ablage");
                string rep = Mirror.Report(); Must(rep.Contains("✓ Ablage auf dem NAS") && rep.Contains(na.Tag), "Bericht");
            }
            finally { Mirror.TestBlock = ""; Mirror.TestReset(); settings.Set("backup.dir", old); settings.Set("upd.repo", up); settings.Save(); Directory.Delete(nas, true); }
        }

        void SafeTest(string dir, GameEntry g)
        {
            Action<string> log = s => Console.WriteLine("     " + s);
            string d = g.ExeDir, local = @"C:\mfgnas\Freigabe", unc = @"\\localhost\C$\mfgnas\Freigabe";
            Directory.CreateDirectory(local);
            foreach (string badPath in new[] { "", "Sicherung", @"\\NAS", @"\Sicherung" }) { bool no = false; try { Safe.Normalize(badPath); } catch { no = true; } Must(no, "ungültiger Pfad abgelehnt: „" + badPath + "“"); }
            Must(Safe.Normalize(@"Z:\") == @"Z:\MFG-Backup" && Safe.Normalize(@"\\NAS\x\MFG-Backup\") == @"\\NAS\x\MFG-Backup", "eigener Unterordner, aber nicht doppelt");
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Network\Q")) k.SetValue("RemotePath", @"\\DISKSTATION\daten");
            Must(Safe.Normalize(@"Q:\Tools") == @"\\DISKSTATION\daten\Tools\MFG-Backup" && Safe.Normalize("Q:") == @"\\DISKSTATION\daten\MFG-Backup", "verbundenes Netzlaufwerk → Netzwerkpfad");
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Network\Q");
            bool refused = false; try { SafeChoose(d); } catch { refused = true; } Must(refused, "Spielordner als Ziel abgelehnt");
            refused = false; try { SafeChoose(@"C:\gibtesnicht\x"); } catch { refused = true; } Must(refused && !Safe.On(settings), "nicht erreichbares Ziel abgelehnt");
            SafeChoose(unc);
            string b = Safe.Base(settings);
            games = new List<GameEntry> { g };
            // Ausgangslage: Feeder eingerichtet, dazu eine ersetzte Spieldatei mit Original daneben
            string sub = Path.Combine(d, "Engine", "nvngx_dlssg.dll"); Directory.CreateDirectory(Path.GetDirectoryName(sub));
            Dictionary<string, string> man = Util.ReadManifest(d);
            File.WriteAllText(Path.Combine(d, "dlss5-feed.log"), "log"); File.WriteAllText(Path.Combine(d, "savegame.dat"), "Spielstand 1"); File.WriteAllText(sub, "Original");
            man[Path.Combine(d, "dlss5-feed.addon32")] = "feed|new"; Util.WriteManifest(d, man);
            string ini = Path.Combine(d, "ReShade.ini"); File.AppendAllText(ini, "[ADDON]\r\nAddonPath=" + d + "\r\n");
            RefreshGameState(g);
            SafeState s1 = Safe.Create(settings, games, "Test", "621.47", false, null, log);
            Must(s1 != null && s1.Games.Count == 1 && s1.ToolFiles.Any(f => f.Rel.StartsWith("components")) && File.Exists(Path.Combine(b, Safe.ExeName)) && File.Exists(Path.Combine(b, "LIESMICH.txt")), "erster Stand über Netzwerkpfad");
            Must(!s1.Games[0].Files.Any(f => f.Rel.EndsWith(".log") || f.Rel.EndsWith(".exe") && !f.Rel.Contains("host64") || f.Rel.Contains("savegame")), "weder Logs noch Spiel-EXE noch Spielstände dabei");
            Must(Safe.Create(settings, games, "Test", "621.47", false, null, log) == null && Safe.List(b).Count == 1, "ohne Änderung kein neuer Stand");
            Dictionary<string, string> before = Full(d);
            // Danach: Update des Tools ersetzt die Spieldatei, etwas wird beschädigt, etwas gelöscht, etwas kommt dazu
            File.Copy(sub, sub + Util.BackupExt); File.WriteAllText(sub, "neu"); man[sub] = "replaced|" + Util.Fingerprint(sub);
            string add = Path.Combine(d, "renodx-neu.addon32"); File.WriteAllText(add, "neu"); man[add] = "rdx|" + Util.Fingerprint(add);
            Util.WriteManifest(d, man);
            File.Delete(Path.Combine(d, "dlss5-feed.addon32")); File.WriteAllText(Path.Combine(d, "dxgi.dll"), "kaputt"); File.WriteAllText(ini, "leer");
            Directory.Delete(Path.Combine(d, "reshade-shaders"), true); File.WriteAllText(Path.Combine(d, "savegame.dat"), "Spielstand 2");
            before[@"\savegame.dat"] = Components.Sha256(Path.Combine(d, "savegame.dat"));
            SafeRestoreGame(Safe.List(b)[0], g, log);
            Dictionary<string, string> after = Full(d);
            foreach (string k in before.Keys.Union(after.Keys).Where(k => !before.ContainsKey(k) || !after.ContainsKey(k) || before[k] != after[k])) Console.WriteLine("     anders: " + k);
            Must(Equal(before, after), "Spiel byte-genau wiederhergestellt, Original zurück, Spielstand unberührt");
            Must(Safe.List(b).Count == 2 && Safe.List(b)[0].Reason == "vor dem Wiederherstellen", "Zustand davor wurde gesichert");
            SafeRestoreGame(Safe.List(b)[0], g, log);
            Must(File.ReadAllText(sub) == "neu" && File.Exists(add) && File.ReadAllText(ini) == "leer", "und lässt sich ebenso zurückholen");
            SafeState first = Safe.List(b).Last(); SafeRestoreGame(first, g, log);
            Must(Equal(before, Full(d)), "wieder der erste Stand");
            // Beschädigte Sicherung: nichts anfassen
            string sha = first.Games[0].Files.First(f => f.Rel == "dxgi.dll").Sha, blob = Path.Combine(b, "dateien", sha.Substring(0, 2), sha);
            byte[] raw = File.ReadAllBytes(blob); raw[raw.Length / 2] ^= 1; File.WriteAllBytes(blob, raw);
            refused = false; try { Safe.RestoreGame(b, first, g, log); } catch (Exception ex) { refused = ex.Message.Contains("beschädigt"); }
            Must(refused && Equal(before, Full(d)), "beschädigte Sicherung erkannt, Spiel unverändert");
            Must(Safe.Verify(b, first).Count == 1, "Prüfen findet die beschädigte Datei");
            Safe.Create(settings, games, "Test", "621.47", true, null, log);
            Must(Safe.Verify(b, first).Count == 0, "nächste Sicherung heilt sie");
            // Spiel an anderem Ort: Pfade in den Einstellungen ziehen mit
            string root2 = Path.Combine(dir, "Umgezogen", "CoD 4"); Directory.CreateDirectory(root2); File.Copy(g.Exe, Path.Combine(root2, "iw3sp.exe"));
            GameEntry h = new GameEntry(); h.Name = g.Name; h.Platform = "Steam"; h.Root = root2; h.Exe = Path.Combine(root2, "iw3sp.exe"); h.Is32 = true; h.Analyzed = true;
            Safe.RestoreGame(b, first, h, log);
            Must(File.ReadAllText(Path.Combine(root2, "ReShade.ini")).Contains("AddonPath=" + root2 + "\r\n") && Util.ReadManifest(root2).Keys.All(k => k.StartsWith("meta:") || k.StartsWith(root2)) && File.Exists(Path.Combine(root2, "reshade-shaders", "Shaders", "ReShade.fxh")), "umgezogenes Spiel: Pfade angepasst");
            Directory.Delete(Path.Combine(dir, "Umgezogen"), true);
            // Tool auf neuem PC
            settings.Set("lang.test", "alt"); settings.Save(); Safe.Create(settings, games, "Test", "621.47", true, null, log);
            string comp = Components.Dir, weg = comp + "-weg"; settings.Set("lang.test", "neu"); settings.Save(); Directory.Move(comp, weg);
            Must(!Bundle.Ready, "Bausteine weg");
            Safe.RestoreTool(b, Safe.List(b)[0], settings, log);
            Must(Bundle.Ready && Dxvk.Ready && settings.Get("lang.test") == "alt" && File.Exists(settings.Get("rs.dll32")) && Equal(Full(comp), Full(weg)), "Bausteine und Einstellungen ohne Internet zurück");
            Directory.Delete(weg, true);
            // Aufräumen: höchstens 12 Stände, Dateien der übrigen bleiben vollständig
            foreach (string f in Directory.GetFiles(Path.Combine(b, "dateien"), "*", SearchOption.AllDirectories)) { File.SetCreationTime(f, DateTime.Now.AddDays(-9)); File.SetLastWriteTime(f, DateTime.Now.AddDays(-9)); }
            string old = Safe.List(b).Last().Id;
            for (int i = 0; i < 12; i++) { File.WriteAllText(ini, "Stand " + i); Safe.Create(settings, games, "Test " + i, "621.47", false, i < 11 ? old : null, log); Wait(1100); if (i == 10) Must(Safe.List(b).Any(x => x.Id == old), "geschützter Stand bleibt beim Aufräumen"); }
            List<SafeState> all = Safe.List(b);
            Must(all.Count == Safe.Keep && all.All(x => Safe.Verify(b, x).Count == 0), "12 Stände behalten, alle vollständig");
            Must(!File.Exists(Path.Combine(b, "dateien", "x")) && Directory.GetFiles(Path.Combine(b, "dateien"), "*.part", SearchOption.AllDirectories).Length == 0, "keine Reste");
            File.WriteAllText(Path.Combine(b, "staende", "kaputt.json"), "{"); Safe.Create(settings, games, "Test", "621.47", true, null, log);
            Must(Safe.List(b).Count >= Safe.Keep, "unlesbarer Stand: Rest bleibt nutzbar"); File.Delete(Path.Combine(b, "staende", "kaputt.json"));
            // NAS aus: automatische Sicherung meldet sich einmal, wirft nichts
            string real = Path.GetDirectoryName(b), off = @"C:\mfgnas\aus"; Directory.Move(local, off); AutoSafe("Test"); AutoSafe("Test"); Directory.Move(off, local);
            Must(settings.Get("backup.fail").Length > 0, "NAS aus: gemeldet, kein Absturz");
            int q = Safe.Sources(settings, log);
            Must(q >= 5 && Directory.GetFiles(Path.Combine(b, "quellcode"), "*.part").Length == 0 && Safe.Sources(settings, log) == 0, "Quellcode gesichert, beim zweiten Mal nichts zu tun (" + q + ")");
            RefreshGameState(g);
            Console.WriteLine("ERG Sicherung: " + (bad == 0 ? "alles in Ordnung" : bad + " Fehler"));
        }

        // Auf DXVK umschalten und zurück; auch hier muss danach jede Datei wieder dieselbe sein
        // Selbst gebautes OptiScaler: laden, in ein leeres 64-Bit-Spiel einbauen, spurlos entfernen, zurück zum Original
        void OptiTest(string dir, Action<string> log)
        {
            string d = Path.Combine(dir, "Opti Spiel"); Directory.CreateDirectory(d);
            GameEntry g = new GameEntry(); g.Name = "Opti Spiel"; g.Platform = "Test"; g.Root = d; g.Exe = Path.Combine(d, "Spiel.exe"); g.Analyzed = true;
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe"), g.Exe, true);
            File.WriteAllText(Path.Combine(d, "libxess.dll"), "Datei des Spiels");
            Dictionary<string, string> before = Snap(d);
            if (settings.Get("upd.repo").Length == 0) settings.Set("upd.repo", "Magrider2011Gitty/MFG-Unlock-Manager");
            Must(Components.UpdateOpti(settings, 2, log), "eigenes OptiScaler geladen");
            Must(settings.Get("opti.tag").StartsWith("eigen v") && !Components.UpdateOpti(settings, 2, log), "gemerkt und beim zweiten Mal aktuell: " + settings.Get("opti.tag"));
            Components.InstallOpti(g, settings, "Auto", log, null);
            Must(Components.IsOptiFile(Path.Combine(d, "dxgi.dll")) && File.Exists(Path.Combine(d, "OptiScaler.ini")) && File.Exists(Path.Combine(d, "libxess.dll.mfgbak")), "eingebaut, Datei des Spiels gesichert");
            Components.UninstallOpti(g, log);
            Dictionary<string, string> after = Snap(d); foreach (string k in after.Keys.Where(k => !before.ContainsKey(k))) Console.WriteLine("übrig: " + k);
            Must(Equal(before, after), "entfernt, alles wie vorher");
            Must(Components.UpdateOpti(settings, 0, log) && !settings.Get("opti.tag").StartsWith("eigen"), "zurück zum Original: " + settings.Get("opti.tag"));
            // Frame Generation ohne MFG-Addon, mit „ReShade mit MFG“ im selben Spiel
            string rs = Path.Combine(d, "dxgi.dll"), ini = Path.Combine(d, "OptiScaler.ini"), addon = Path.Combine(d, Util.AddonName);
            g.Api = "DX12"; File.WriteAllText(addon, "addon"); File.WriteAllText(Path.Combine(d, "nvngx_dlssg.dll"), "x"); g.Dlls = new List<string> { Path.Combine(d, "nvngx_dlssg.dll") };
            g.DllVersion = new Version(310, 9, 0, 0); g.SlVersion = new Version(2, 8, 0, 0); g.SrVersion = new Version(310, 9, 0, 0);
            Components.InstallReShadeOnly(g, settings, log, null); Bundle.Enable(g, log); RefreshGameState(g);
            Must(g.AddonInstalled && Bundle.Active(g) && AltFg.Why(g) == null, "Ausgangslage mit Addon und ReShade mit MFG");
            before = Snap(d);
            AltFg.Enable(g, settings, "fsr", true, log); RefreshGameState(g);
            Must(Ini.Read(ini, "FrameGen", "FGInput") == "dlssg" && Ini.Read(ini, "FrameGen", "FGOutput") == "fsrfg" && Ini.Read(ini, "FrameGen", "Enabled") == "true" && Ini.Read(ini, "Upscalers", "Dx12Upscaler") == "dlss", "FSR eingetragen");
            Must(g.AltFg == "fsr" && !g.AddonInstalled && File.Exists(addon + Util.PauseExt) && Components.IsOptiFile(rs) && Bundle.IsBundleFile(Path.Combine(d, "ReShade64.dll")) && Ini.Read(ini, "Plugins", "LoadReshade") == "true", "Addon pausiert, OptiScaler lädt ReShade mit MFG");
            Must(StatusInfo.Of(g).Short.Contains("FSR") && Diagnose(g).Contains("FGOutput=fsrfg"), "Status und Diagnose nennen den Ersatz");
            Must(AltFg.HasXess(settings), "Original-Paket bringt alles für XeSS mit");
            AltFg.Enable(g, settings, "xess", true, log); Must(Ini.Read(ini, "FrameGen", "FGOutput") == "xefg", "auf XeSS gewechselt");
            AltFg.Enable(g, settings, "dlss", true, log); RefreshGameState(g);
            Must(g.AltFg == "dlss" && !g.OptiInstalled && !g.AddonInstalled && Bundle.Active(g), "eigene DLSS-FG des Spiels: OptiScaler weg, Addon pausiert");
            AltFg.Disable(g, log); RefreshGameState(g); after = Snap(d);
            foreach (string k in after.Keys.Union(before.Keys).Where(k => !before.ContainsKey(k) || !after.ContainsKey(k) || before[k] != after[k])) Console.WriteLine("anders: " + k);
            Must(g.AltFg == "" && g.AddonInstalled && Equal(before, after), "zurück: alles wie vorher");
            // ANR: das echte Paket vom Hersteller, über unseren OptiScaler
            string wasRepo = settings.Get("upd.repo"); settings.Set("upd.repo", "Magrider2011Gitty/MFG-Unlock-Manager");
            Must(Anr.Update(settings, log) && Anr.Ready && !Anr.Update(settings, log), "ANR geladen: " + settings.Get("anr.tag") + ", " + settings.Get("anropti.tag"));
            Must(Anr.Why(g) == null, "ANR passt zu diesem Spiel – " + Anr.Why(g));
            AltFg.Enable(g, settings, "anr", true, log); RefreshGameState(g);
            string nd = Path.Combine(d, @"OptiScaler\custom\Apex Neural Rendering\dlssg"), ai = Path.Combine(nd, "nr_fg.ini"), nr = Path.Combine(d, "_nvngx.dll");
            Must(g.AltFg == "anr" && !g.AddonInstalled && g.OptiInstalled && Components.IsPe64(Path.Combine(nd, "nvngx_dlssg.dll")) && Components.IsOptiFile(rs) && Bundle.IsBundleFile(Path.Combine(d, "ReShade64.dll")) && !File.Exists(nr), "ANR über unseren OptiScaler, Addon pausiert, ReShade mit MFG bleibt");
            Must(Ini.Read(ini, "FrameGen", "FGNvngxReplacement") == "Apex Neural Rendering" && Ini.Read(ini, "FrameGen", "FGInput") == "nvngxfg" && Ini.Read(ini, "Upscalers", "Dx12Upscaler") == "dlss" && Ini.Read(ini, "Plugins", "LoadReshade") == "true", "OptiScaler.ini: nur die Frame Generation über ANR");
            Must(Anr.Get(ai, "record") == "0" && Anr.Get(ai, "record_key") == "" && Anr.Get(ai, "capture_key") == "", "F6 und F7 frei");
            Must(Ini.Read(Path.Combine(d, "OptiScaler.ini"), "Menu", "FGShortcutKey") == "0x7A" && Ini.Read(Path.Combine(d, "OptiScaler.ini"), "Log", "LogLevel") == "2", "F11 schaltet ANR, kleines Protokoll");
            Must(!g.Outdated.Contains("OptiScaler") && !g.Outdated.Contains(Anr.Name) && Anr.Seen(g) == 0, "nichts veraltet, noch nicht gespielt");
            File.SetLastWriteTimeUtc(ai, DateTime.UtcNow.AddHours(-1)); File.WriteAllText(Path.Combine(d, "ReShade.log"), "x"); RefreshGameState(g);
            Must(Anr.Seen(g) == -1 && StatusInfo.Of(g).Short == "ANR nicht geladen" && Diagnose(g).Contains("NICHT geladen"), "nicht geladen wird ehrlich gemeldet");
            File.WriteAllText(Path.Combine(nd, "nr_fg-1.log"), "ANR FG ready\r\nerror: x\r\n"); RefreshGameState(g);
            string dg = Diagnose(g); Must(Anr.Seen(g) == 1 && StatusInfo.Of(g).Short.Contains("ANR-FG") && dg.Contains("ANR FG ready") && dg.Contains("wurde im letzten Lauf geladen") && dg.Contains("Tool 3."), "geladen wird erkannt, Diagnose zeigt das Protokoll");
            bool sperr = false; try { Components.InstallOpti(g, settings, "Auto", log, null); } catch { sperr = true; } Must(sperr, "der normale OptiScaler überschreibt ihn nicht");
            string at = settings.Get("anr.tag"); settings.Set("anr.tag", "v9"); RefreshGameState(g); Must(g.Outdated.Contains(Anr.Name), "neue Fassung wird gemeldet");
            UpdateGameCore(g); RefreshGameState(g); Must(!g.Outdated.Contains(Anr.Name) && Anr.Get(ai, "record") == "0" && Ini.Read(ini, "FrameGen", "FGInput") == "nvngxfg", "aktualisiert, Einstellungen bleiben"); settings.Set("anr.tag", at);
            g.SlVersion = new Version(2, 8, 0, 0); g.SrVersion = new Version(310, 9, 0, 0);   // das Aktualisieren liest die Attrappen neu ein
            File.Delete(Path.Combine(d, "ReShade.log"));
            AltFg.Enable(g, settings, "fsr", true, log); RefreshGameState(g); Must(g.AltFg == "fsr" && !Directory.Exists(nd) && !g.AddonInstalled && Ini.Read(ini, "FrameGen", "FGOutput") == "fsrfg", "Wechsel zu FSR räumt ANR weg");
            AltFg.Disable(g, log); RefreshGameState(g); after = Snap(d);
            foreach (string k in after.Keys.Union(before.Keys).Where(k => !before.ContainsKey(k) || !after.ContainsKey(k) || before[k] != after[k])) Console.WriteLine("anders: " + k);
            Must(g.AddonInstalled && Equal(before, after), "nach ANR: alles wie vorher");
            // Wer ANR noch aus 3.73 hat (_nvngx.dll neben der EXE), wird umgestellt
            Dictionary<string, string> am = Util.ReadManifest(d); Directory.CreateDirectory(Path.Combine(d, "anr")); File.WriteAllText(nr, "alt"); File.WriteAllText(Path.Combine(d, "anr", "anr.ini"), "fg = 1"); File.WriteAllText(Path.Combine(d, "anr", "x.log"), "l");
            am[nr] = "anrdatei|v0.2.1"; am[Path.Combine(d, "anr", "anr.ini")] = "anrdatei|v0.2.1"; am[AltFg.MetaKey] = "anr|0|1||||"; Util.WriteManifest(d, am); File.Move(addon, addon + Util.PauseExt); RefreshGameState(g);
            Must(g.AltFg == "anr" && g.Outdated.Contains(Anr.Name) && Diagnose(g).Contains("Weg aus 3.73"), "alter Einbau wird erkannt");
            UpdateGameCore(g); RefreshGameState(g); Must(!File.Exists(nr) && !Directory.Exists(Path.Combine(d, "anr")) && g.OptiInstalled && !g.Outdated.Contains(Anr.Name), "auf OptiScaler umgestellt");
            AltFg.Disable(g, log); RefreshGameState(g); after = Snap(d);
            foreach (string k in after.Keys.Union(before.Keys).Where(k => !before.ContainsKey(k) || !after.ContainsKey(k) || before[k] != after[k])) Console.WriteLine("anders: " + k);
            Must(g.AddonInstalled && Equal(before, after), "auch danach alles wie vorher");
            Must(File.Exists(LogPath), "Protokoll liegt auch als Datei vor");
            settings.Set("upd.repo", wasRepo); g.SlVersion = new Version(2, 8, 0, 0); g.SrVersion = new Version(310, 9, 0, 0);
            // OptiScaler war schon da: bleibt, nur die Werte kommen zurück
            Components.InstallOpti(g, settings, "Auto", log, null); Ini.Write(ini, "FrameGen", "FGInput", "nofg", true); RefreshGameState(g);
            AltFg.Enable(g, settings, "fsr", true, log); AltFg.Disable(g, log); RefreshGameState(g);
            Must(g.OptiInstalled && g.AddonInstalled && Ini.Read(ini, "FrameGen", "FGInput") == "nofg" && Ini.Read(ini, "FrameGen", "FGOutput") == "auto", "vorhandenes OptiScaler bleibt mit seinen Einstellungen");
            AltFg.Enable(g, settings, "fsr", true, log); Components.UninstallOpti(g, log); RefreshGameState(g);
            Must(g.AltFg == "" && g.AddonInstalled && Bundle.Active(g) && Equal(before, Snap(d)), "OptiScaler von Hand entfernt: Addon kommt zurück");
        }

        // ReShade, das nicht vom Tool stammt: einzeln aktualisieren, Fassung umschalten; und unsere Fassung in ein Spiel ohne ReShade
        void RsTest(string dir, Action<string> log)
        {
            string d = Path.Combine(dir, "Rs Spiel"), dll = Path.Combine(d, "dxgi.dll"), ver = settings.Get("rs.ver"), games0 = settings.Get("rsGames");
            Directory.CreateDirectory(d);
            GameEntry g = new GameEntry(); g.Name = "Rs Spiel"; g.Platform = "Test"; g.Root = d; g.Exe = Path.Combine(d, "Spiel.exe"); g.Analyzed = true; g.Api = "DX12";
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe"), g.Exe, true);
            Dictionary<string, string> leer = Snap(d);
            InstallRs(g, true); RefreshGameState(g);
            Must(Bundle.Active(g) && g.HasReShade && File.Exists(dll + Bundle.Std), "unsere Fassung direkt installiert, Original liegt daneben");
            Components.UninstallReShadeOnly(g, log); RefreshGameState(g);
            foreach (string sub in new[] { "reshade-shaders" }) if (Directory.Exists(Path.Combine(d, sub))) Directory.Delete(Path.Combine(d, sub), true);
            Must(!g.HasReShade && Equal(leer, Snap(d)), "und spurlos entfernt");
            // fremdes, „altes“ ReShade
            foreach (string f in Directory.GetFiles(d)) if (f != g.Exe) File.Delete(f);
            File.Copy(settings.Get("rs.dll"), dll); File.AppendAllText(dll, "alt"); File.WriteAllText(Path.Combine(d, "ReShade.ini"), "[GENERAL]\r\n");
            string alt = Components.Sha256(dll);
            settings.Set("rsGames", "1"); settings.Set("rs.ver", "9.9.9");
            RefreshGameState(g);
            List<GameEntry> all = games; games = new List<GameEntry> { g }; RefreshList(d); foreach (ListViewItem it in lv.Items) it.Selected = true; Wait(400);
            Must(Selected() == g && g.Outdated.SequenceEqual(new[] { "ReShade" }) && btnGameUpd.Visible && btnRsGame.Visible && ckText[0].Text.Contains("(Original)"), "fremdes ReShade: Update-Knopf, Menü und Fassung sichtbar – " + ckText[0].Text);
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en"; UpdateDetail(); ReShadeMenu(g); Wait(700);
                Grab(Path.Combine(dir, "reshade-" + lang + ".png"), new Rectangle(0, 0, 1200, 760));
                Must(!lastMenu.Items.OfType<ToolStripMenuItem>().Any(x => x.Text.Contains("entfernen") || x.Text.StartsWith("Remove")), "fremdes ReShade wird nicht zum Entfernen angeboten"); lastMenu.Close();
            }
            I18n.En = false;
            Bundle.Enable(g, log); RefreshGameState(g); UpdateDetail();
            Must(Bundle.Active(g) && !g.Outdated.Contains("ReShade") && ckText[0].Text.Contains("ReShade mit MFG"), "umgeschaltet: " + ckText[0].Text);
            // Eigenes DLSS wird an den Dateien erkannt, auch wenn der Feeder nichts dazu geschrieben hat
            g.FeedPresent = true; bool vorher = NativeRun(g);
            File.WriteAllText(Path.Combine(d, "sl.dlss.dll"), "Attrappe"); bool mit = NativeRun(g);
            StringBuilder q = new StringBuilder(); AppendQuality(q, g);
            Must(!vorher && mit && q.ToString().Contains("eigenes DLSS") && !q.ToString().Contains("Tiefe wird falsch"), "eigenes DLSS ohne Log erkannt, keine Feeder-Warnungen");
            File.Delete(Path.Combine(d, "sl.dlss.dll"));
            // Absturz: Stand wird nicht gemerkt
            File.WriteAllText(Path.Combine(d, "ReShade.log"), ""); File.WriteAllText(Path.Combine(d, "RenoDX-DLSS5-crash.log"), "[session] v10 pid=1\n[first-chance] v10 code=0xC0000005 at=sl.dlss_g.dll+0x1 addon-module=no\n");
            g.SawMfg = true; AutoGood(g);
            Must(LastCrash(g, Path.Combine(d, "ReShade.log")) == "sl.dlss_g.dll" && Profiles.Load(g) == null, "Absturz wird nicht als funktionierender Stand gemerkt");
            g.SawMfg = false; File.Delete(Path.Combine(d, "ReShade.log")); File.Delete(Path.Combine(d, "RenoDX-DLSS5-crash.log"));
            Bundle.Disable(g, log); RefreshGameState(g);
            Must(Components.Sha256(dll) == alt, "zurück: genau die fremde Datei");
            OnGameUpdate(null, EventArgs.Empty);
            Must(Components.Sha256(dll) == Components.Sha256(settings.Get("rs.dll")) && Components.Sha256(dll + Util.BackupExt) == alt, "nur dieses Spiel aktualisiert, alte Datei gesichert");
            settings.Set("rs.ver", ver); settings.Set("rsGames", games0); settings.Save();
            games = all; RefreshList(all[0].Root); foreach (ListViewItem it in lv.Items) it.Selected = true; Wait(300);
        }

        void DxvkTest(GameEntry g, Action<string> log)
        {
            string src = Environment.GetEnvironmentVariable("MFG_DXVK_DIR"), d = g.ExeDir, api = g.Api;
            if (string.IsNullOrEmpty(src)) { Must(false, "DXVK-Build für den Test fehlt"); return; }
            Directory.CreateDirectory(Dxvk.Folder);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(Dxvk.Folder, Path.GetFileName(f)), true);
            settings.Set("mdx.tag", "mfg-dxvk-test"); settings.Save();
            g.Api = "DX9";
            Must(Dxvk.Ready && Dxvk.Suits(g) && !Dxvk.Active(g), "DXVK bereit");
            Dictionary<string, string> before = Snap(d);
            bool no = false; try { Dxvk.Enable(g, log); } catch { no = true; }
            Must(no && Equal(before, Snap(d)), "ohne „ReShade mit MFG“ abgelehnt, nichts verändert");
            Bundle.Enable(g, log);
            Dictionary<string, string> bundle = Snap(d);
            File.WriteAllText(Path.Combine(d, "d3d9.dll"), "fremd"); no = false; try { Dxvk.Enable(g, log); } catch { no = true; }
            File.Delete(Path.Combine(d, "d3d9.dll"));
            Must(no && Equal(bundle, Snap(d)), "fremde d3d9.dll bleibt unangetastet");
            Dxvk.Enable(g, log);
            RefreshGameState(g);
            Must(Dxvk.Active(g) && Bundle.Active(g) && Bundle.FeederOn(d) && g.HasReShade && g.FeedPresent && g.WrongProxy == null && Legacy.HasDgVoodoo(d), "DXVK an, ReShade und Feeder weiter erkannt");
            Must(File.Exists(Path.Combine(d, "mfg-reshade32.dll")) && !File.Exists(Path.Combine(d, "dxgi.dll")) && File.ReadAllText(Path.Combine(d, Dxvk.Layer)).Contains("mfg-reshade32.dll"), "ReShade liegt als Vulkan-Schicht bereit");
            Must(!g.Outdated.Contains(Dxvk.Name) && !g.Outdated.Contains(Bundle.Name), "gilt als aktuell");
            Must(Diagnose(g).Contains("DXVK mit MFG (DirectX 9"), "Diagnose nennt DXVK");
            bool normal = false;
            Bundle.Around(g, log, delegate { normal = !Dxvk.Active(g) && !Bundle.Active(g) && File.Exists(Path.Combine(d, "dxgi.dll")); });
            Must(normal && Dxvk.Active(g) && Bundle.Active(g), "Arbeiten an der Einrichtung schalten beides aus und wieder an");
            File.AppendAllText(Path.Combine(d, "d3d9.dll"), "x");
            Must(Dxvk.Outdated(g), "abweichendes DXVK wird bemerkt"); Dxvk.Refresh(g, settings, log); Must(!Dxvk.Outdated(g), "und aktualisiert");
            Dxvk.Disable(g, log);
            Must(!Dxvk.Active(g) && Bundle.Active(g) && Equal(bundle, Snap(d)), "zurück: jede Datei ist wieder die vorherige");
            Dxvk.Enable(g, log); Bundle.Disable(g, log);
            Must(!Dxvk.Active(g) && !Bundle.Active(g) && Equal(before, Snap(d)), "„ReShade mit MFG“ ausschalten nimmt DXVK mit zurück");
            Bundle.Enable(g, log); g.AntiCheat = "Test"; no = false; try { Dxvk.Enable(g, log); } catch { no = true; } g.AntiCheat = null;
            Must(no && !Dxvk.Active(g), "DXVK bei Anti-Cheat gesperrt");
            Bundle.Disable(g, log);
            // DXVK ist der übliche Weg, dgVoodoo2 die Reserve
            string repo = settings.Get("upd.repo"); settings.Set("upd.repo", "test/test");
            Must(Dxvk.Preferred(g, settings), "altes Spiel ohne Übersetzer: DXVK wird genommen");
            g.AntiCheat = "Test"; bool ac = Dxvk.Preferred(g, settings); g.AntiCheat = null; g.Api = "DDraw"; bool dd = Dxvk.Preferred(g, settings); g.Api = "DX9";
            Must(!ac && !dd, "Anti-Cheat und DirectDraw: weiter dgVoodoo2");
            List<string> plan = new List<string>();
            try { Legacy.Setup32(g, settings, new List<GameEntry>(), true, log, plan); } catch (Exception ex) { plan.Add("Fehler: " + ex.Message); }
            Must(plan.Any(t => t.StartsWith("DXVK mit MFG")) && !plan.Any(t => t.StartsWith("dgVoodoo2:")), "Vorschau nennt DXVK statt dgVoodoo2 – " + string.Join(" | ", plan.Take(4).ToArray()));
            Bundle.Enable(g, log); Dxvk.Enable(g, log);
            string dgv = Path.Combine(Path.GetDirectoryName(d), "dgv-test"), ms = Path.Combine(dgv, @"MS\x86"), oldRoot = settings.Get("dgv.root");
            Directory.CreateDirectory(ms); File.Copy(@"C:\Windows\SysWOW64\notepad.exe", Path.Combine(ms, "D3D9.dll")); File.WriteAllText(Path.Combine(dgv, "dgVoodoo.conf"), "[General]\r\nOutputAPI = bestavailable\r\n[DirectX]\r\nVRAM = 256\r\n");
            settings.Set("dgv.root", dgv);
            ToDgVoodoo(g);
            Must(!Dxvk.Active(g) && Bundle.Active(g) && Components.SameFile(Path.Combine(d, "d3d9.dll"), Path.Combine(ms, "D3D9.dll")) && File.Exists(Path.Combine(d, "dgVoodoo.conf")) && !Dxvk.Preferred(g, settings), "Reserve: dgVoodoo2 übernimmt, ReShade mit MFG bleibt an");
            Legacy.RemoveDgVoodoo(g, log);
            string r9 = Path.Combine(d, "d3d9.dll"), rx = Path.Combine(d, "dxgi.dll");
            Must(File.Exists(r9) && !File.Exists(rx) && Components.IsReShadeFile(r9), "Reserve entfernt: ReShade liegt wieder als d3d9.dll");
            if (File.Exists(r9) && !File.Exists(rx)) File.Move(r9, rx);
            Dictionary<string, string> after = Snap(d);
            string diff = string.Join(", ", before.Keys.Union(after.Keys).Where(k => !before.ContainsKey(k) || !after.ContainsKey(k) || before[k] != after[k]).ToArray());
            Must(diff.Length == 0 || diff.Split(',').All(k => k.Trim().EndsWith("MFGUnlock.manifest", StringComparison.OrdinalIgnoreCase)), "sonst alles wie vorher – anders: " + diff);
            settings.Set("dgv.root", oldRoot); settings.Set("upd.repo", repo); settings.Set(Dxvk.WayKey(g), ""); Directory.Delete(dgv, true);
            // 64-Bit: ReShade liegt als d3d9.dll und macht Platz
            g.Is32 = false; string p = Path.Combine(d, "d3d9.dll"), x = Path.Combine(d, "dxgi.dll"), keep = Path.Combine(Path.GetDirectoryName(d), "keep.dll");
            File.Move(x, keep); File.Copy(settings.Get("rs.dll"), p);
            Dictionary<string, string> b64 = Snap(d);
            Bundle.Enable(g, log); Dxvk.Enable(g, log);
            Must(Dxvk.Active(g) && Bundle.Active(g) && Components.IsPe64(p) && File.Exists(Path.Combine(d, "mfg-reshade64.dll")), "64-Bit-Spiel: DXVK übernimmt d3d9.dll von ReShade");
            Bundle.Disable(g, log);
            Must(Equal(b64, Snap(d)), "64-Bit-Spiel: alles wieder wie vorher");
            File.Delete(p); File.Move(keep, x); g.Is32 = true; g.Api = api;
        }

        // Mods: erkennen, einzeln abschalten und zurück; Bilder vom Reiter
        void ModTest(string dir, GameEntry g)
        {
            Action<string> log = s => Console.WriteLine("     " + s);
            string d = g.ExeDir, plug = Path.Combine(d, "plugins"), sys32 = @"C:\Windows\SysWOW64\", fremd = Path.Combine(d, "dinput8.dll");
            Dictionary<string, string> start = Snap(d);
            Directory.CreateDirectory(plug);
            File.Copy(sys32 + "notepad.exe", Path.Combine(plug, "GTAIV.EFLC.FusionFix.asi")); File.Copy(sys32 + "notepad.exe", Path.Combine(d, "ZolikaPatch.asi")); File.Copy(sys32 + "notepad.exe", Path.Combine(d, "ScriptHook.dll"));
            File.Copy(settings.Get("rs.dll"), fremd);   // 64-Bit im 32-Bit-Spiel
            RefreshGameState(g);
            Console.WriteLine("     Mods: " + string.Join(" | ", g.Mods.Select(m => m.Name + " " + m.Version + " [" + m.Origin + ", " + m.State + "]").ToArray()));
            foreach (ModWarning w in g.ModWarnings) Console.WriteLine("     Warnung: " + w.Text);
            Must(g.Mods.Any(m => m.Key == "feeder") && g.Mods.Any(m => m.Short == "ReShade+") && g.Mods.Count(m => m.Key.StartsWith("asi:")) == 2 && g.Mods.Any(m => m.Key == "scripthook" && m.Origin == Mods.Other), "eigene und fremde Mods erkannt");
            Must(g.ModWarnings.Any(w => w.Text.StartsWith("dinput8.dll") && w.Text.Contains("64-Bit-Datei")), "64-Bit-Datei im 32-Bit-Spiel gemeldet");
            List<GameEntry> all = games;
            GameEntry b = new GameEntry(); b.Name = "Spiel ohne Mods"; b.Platform = "Steam"; b.Root = Path.Combine(dir, "leer"); b.Analyzed = true;
            GameEntry c = new GameEntry(); c.Name = "Ein Spiel mit einem wirklich sehr langen Namen"; c.Platform = "Epic"; c.Root = Path.Combine(dir, "lang"); c.Analyzed = true; c.AntiCheat = "Test"; c.HasDlss5 = true; c.Outdated = new List<string> { "RenoDX" };
            c.Mods = new List<ModItem> { new ModItem { Key = "reshade", Name = "ReShade", Short = "ReShade", Part = true }, new ModItem { Key = "opti", Name = "OptiScaler", Short = "Opti", Part = true, State = ModState.Off }, new ModItem { Key = "renodx", Name = "RenoDX DLSS5", Short = "RenoDX", Part = true, State = ModState.Update },
                new ModItem { Key = "mfg", Name = "MFG-Addon", Short = "MFG", Part = true }, new ModItem { Key = "bridge", Name = "DLSS5-Bridge", Short = "Bridge", Part = true }, new ModItem { Key = "dxvk", Name = "DXVK", Short = "DXVK", Part = true }, new ModItem { Key = "x", Name = "X" } };
            games = new List<GameEntry> { g, b, c }; RefreshList(g.Root);
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en"; ShowMods(true); UpdateDetail(); Wait(500);
                Grab(Path.Combine(dir, "mods-" + lang + ".png"), new Rectangle(Left, Top, Width, Height));
            }
            // Fenster: groß (Checkliste und Mods untereinander), eingeklappt, Titelbild, Ansicht „Mit Mods“
            string st = Path.Combine(dir, "steam"), lib = Path.Combine(st, @"appcache\librarycache\7940\abc123");
            Directory.CreateDirectory(lib);
            using (Bitmap cov = new Bitmap(600, 900)) using (Graphics cg = Graphics.FromImage(cov)) { cg.Clear(Color.SteelBlue); cg.FillEllipse(Brushes.Orange, 100, 250, 400, 400); cov.Save(Path.Combine(lib, "library_600x900.jpg"), ImageFormat.Jpeg); cov.Save(Path.Combine(lib, "library_600x900_blur.jpg"), ImageFormat.Jpeg); }
            Must(Covers.SteamFile(st, "7940") == Path.Combine(lib, "library_600x900.jpg") && Covers.SteamFile(st, "1") == null, "Titelbild im Steam-Ordner gefunden");
            Covers.SteamDir = st; g.AppId = "7940"; I18n.En = false; ApplyLanguage();
            Size old = Size; ShowMods(false); SetFold(true, false); UpdateDetail(); Wait(800);
            Must(Covers.Get(g) != null && Covers.Get(g).GetPixel(13, 18).R > 200, "Titelbild geladen");
            Grab(Path.Combine(dir, "fenster-zu.png"), new Rectangle(Left, Top, Width, Height));
            Size = new Size(1700, 1040); Wait(600);
            Must(roomy && modsView.Visible && det.Bottom < logCard.Top && files.Bottom < logCard.Top && lv.Right < det.Left && btnInstall.Bottom < det.Height, "großes Fenster: nichts überlappt");
            Grab(Path.Combine(dir, "fenster-gross.png"), new Rectangle(Left, Top, Width, Height));
            SetFold(false, false); Size = MinimumSize; Wait(400);
            Must(!roomy && !modsView.Visible && det.Bottom < logCard.Top && files.Bottom < logCard.Top && lv.Height > 200, "kleinstes Fenster passt");
            Grab(Path.Combine(dir, "fenster-klein.png"), new Rectangle(Left, Top, Width, Height));
            Size = old; Wait(200);
            KeepWindow(); Rectangle was = Bounds; Size = MinimumSize; RestoreWindow(); Must(Bounds == was, "Fenstergröße gemerkt");
            settings.Set("window", "9000,9000,1300,900,0"); RestoreWindow(); Must(Bounds == was, "abgesteckter Bildschirm: Fenster bleibt sichtbar"); settings.Set("window", "");
            cmbView.SelectedIndex = 3; Wait(200); Must(lv.Items.Count == 2, "Ansicht „Mit Mods“ zeigt nur Spiele mit Mods"); cmbView.SelectedIndex = 2; ShowMods(true); Wait(200);
            Directory.Delete(st, true);
            I18n.En = false; modsView.ScrollBy(2000); Wait(200);
            Grab(Path.Combine(dir, "mods-unten.png"), new Rectangle(Left + 690, Top + 100, 520, 640));
            ShowMods(false); Wait(200);
            Grab(Path.Combine(dir, "mods-liste.png"), new Rectangle(Left, Top, Width, Height));
            // Jeden Mod einmal aus- und einschalten: danach ist jede Datei wieder da
            Dictionary<string, string> full = Snap(d);
            foreach (string key in g.Mods.Where(Mods.CanSwitch).Select(m => m.Key).ToList())
            {
                Mods.Switch(g, g.Mods.First(m => m.Key == key), false, log); RefreshGameState(g);
                ModItem off = g.Mods.First(m => m.Key == key);
                Must(off.Off && !Equal(full, Snap(d)), key + " aus");
                if (key == "reshade")
                {
                    bool no = false; try { Bundle.Disable(g, log); } catch (Exception ex) { no = ex.Message.Contains("abgeschaltet"); }
                    Must(no && !g.HasReShade, "ReShade aus: Umbau wird mit Hinweis abgelehnt");
                }
                Mods.Switch(g, off, true, log); RefreshGameState(g);
                Must(!g.Mods.First(m => m.Key == key).Off && Equal(full, Snap(d)), key + " wieder an, alles wie vorher");
            }
            // Name inzwischen belegt: nichts überschreiben
            ModItem zp = g.Mods.First(m => m.Key == "asi:zolikapatch.asi");
            Mods.Switch(g, zp, false, log); File.WriteAllText(Path.Combine(d, "ZolikaPatch.asi"), "andere Fassung"); RefreshGameState(g);
            bool refused = false; try { Mods.Switch(g, new ModItem { Name = "Z", Files = zp.Files }, true, log); } catch { refused = true; }
            Must(refused && File.ReadAllText(Path.Combine(d, "ZolikaPatch.asi")) == "andere Fassung", "belegter Name wird nicht überschrieben");
            foreach (string f in Directory.GetFiles(d, "ZolikaPatch*")) File.Delete(f);
            Directory.Delete(plug, true); File.Delete(fremd); File.Delete(Path.Combine(d, "ScriptHook.dll"));
            RefreshGameState(g);
            Must(Equal(start, Snap(d)), "Testdateien weg, Spiel unverändert");
            games = all; RefreshList(g.Root); Wait(200);
        }

        // Fassung festhalten und nach einem Update zurück
        void HoldTest(string dir, GameEntry g)
        {
            Action<string> log = s => Console.WriteLine("     " + s);
            RefreshGameState(g);
            string f = Bundle.FileIn(g.ExeDir), sum = Components.Sha256(f), host = Path.Combine(g.ExeDir, "host64", Bundle.Host);
            Must(Bundle.Active(g) && !g.Outdated.Contains(Bundle.Name) && g.Held.Count == 0, "Ausgangslage: ReShade mit MFG aktuell, nichts festgehalten");
            Profiles.Capture(g, "DLSS 5 lief", log);
            // „Update“: andere Datei, vom Tool gelegt
            using (FileStream s = new FileStream(f, FileMode.Append)) s.WriteByte(1);
            Profiles.Accept(f);
            Must(string.Join(",", Back(g, Profiles.Load(g)).ToArray()) == "ReShade", "Update lässt sich zurücknehmen");
            g.RunStart = DateTime.Now.AddMinutes(-10); g.SawMfg = false; g.NrState = 0;
            Must(!OfferRollback(g, false, false), "DLSS 5 selbst ausgeschaltet: kein Angebot");
            g.NrState = 1;
            Must(!OfferRollback(g, true, false), "DLSS 5 lief: kein Angebot");
            RollBack(g);
            Must(Components.Sha256(f) == sum && Hold.Is(settings, g, "reshade") && Hold.Is(settings, g, "feeder"), "alte Fassung zurück und festgehalten");
            // Ab jetzt gibt es eine „neuere“ (die im Tool): bleibt draußen
            using (FileStream s = new FileStream(f, FileMode.Append)) s.WriteByte(2);
            string old = Components.Sha256(f);
            RefreshGameState(g);
            Must(!g.Outdated.Contains(Bundle.Name) && g.HeldBack.Contains("reshade") && g.Mods.First(m => m.Key == "reshade").Held, "festgehalten: kein Update angeboten, aber angezeigt");
            RefreshProbesEverywhere();
            Must(Components.Sha256(f) == old, "automatisches Erneuern lässt es in Ruhe");
            Hold.Protect(settings, g, delegate { Bundle.Refresh(g, settings, log); }, log);
            Must(Components.Sha256(f) == old, "auch ein Sammel-Update ändert es nicht");
            ShowMods(true); UpdateDetail(); Wait(300);
            Grab(Path.Combine(dir, "mods-halten.png"), new Rectangle(Left, Top, Width, Height));
            OnModMenu(g.Mods.First(m => m.Key == "reshade"), new Point(60, 40)); Wait(400);
            Grab(Path.Combine(dir, "mods-menue.png"), new Rectangle(Left, Top, Width, Height));
            lastMenu.Close(); ShowMods(false);
            SetHold(g, "reshade", false);
            Must(g.Outdated.Contains(Bundle.Name) && g.Held.Count == 0, "freigegeben: Update wird wieder angeboten");
            UpdateGame(g);
            Must(Components.Sha256(f) == sum, "danach normal aktualisiert");
            Profiles.Forget(g); g.RunStart = DateTime.MinValue; g.NrState = -1;
        }

        // Shader-Speicher: nur die richtigen Dateien, eigene Angaben in der Bausteinliste
        void StoreTest(string dir)
        {
            string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string cache = Path.Combine(app, @"Red Dead Redemption\cache"), sub = Path.Combine(cache, "275736473"), saved = Path.Combine(local, @"TestUE\Saved"), keep = Path.Combine(saved, "SaveGames");
            Directory.CreateDirectory(sub); Directory.CreateDirectory(keep);
            File.WriteAllText(Path.Combine(sub, "1.cache"), "x"); File.WriteAllText(Path.Combine(sub, "2.cache"), "x"); File.WriteAllText(Path.Combine(sub, "bleibt.txt"), "x");
            File.WriteAllText(Path.Combine(saved, "TestUE_PCD3D_SM6.upipelinecache"), "x"); File.WriteAllText(Path.Combine(keep, "stand.sav"), "x"); File.WriteAllText(Path.Combine(keep, "falle.upipelinecache"), "x");
            GameEntry r = new GameEntry(); r.Name = "RDR"; r.Exe = @"X:\RDR\RDR.exe"; r.Root = @"X:\RDR";
            GameEntry u = new GameEntry(); u.Name = "UE"; u.Exe = @"X:\UE\TestUE\Binaries\Win64\TestUE-Win64-Shipping.exe"; u.Root = @"X:\UE";
            GameEntry o = new GameEntry(); o.Name = "Anderes"; o.Exe = @"X:\A\a.exe"; o.Root = @"X:\A";
            int n; ShaderStore.Size(ShaderStore.For(r), out n);
            Must(n == 2 && ShaderStore.For(u).Count == 1 && ShaderStore.For(o).Count == 0, "Shader-Speicher gefunden");
            ShaderStore.Empty(ShaderStore.For(r)); ShaderStore.Empty(ShaderStore.For(u));
            Must(Directory.GetFiles(sub).Length == 1 && File.Exists(Path.Combine(keep, "stand.sav")) && File.Exists(Path.Combine(keep, "falle.upipelinecache")) && Directory.GetFiles(saved).Length == 0 && ShaderStore.For(r).Count == 0, "nur Shader-Dateien gelöscht, Spielstände bleiben");
            Directory.Delete(Path.Combine(app, "Red Dead Redemption"), true); Directory.Delete(Path.Combine(local, "TestUE"), true);

            Catalog.SetOwn("feeder", "neu/feeder", "v9");
            Must(Components.FeedRepo == "neu/feeder" && Catalog.Pin("feeder") == "v9" && Catalog.IsOwn("feeder") && Catalog.Describe().Contains("fest auf v9"), "eigene Quelle gilt");
            bool no = false; try { Catalog.SetOwn("feeder", "kein repo", ""); } catch { no = true; }
            Must(no && Components.FeedRepo == "neu/feeder", "ungültige Quelle abgelehnt");
            Catalog.SetOwn("feeder", "", "");
            Must(Components.FeedRepo == CatalogData.BuiltIn().Part("feeder").Repo && !Catalog.IsOwn("feeder"), "wieder wie in der Liste");
        }

        GameEntry Fake(string dir, string name, string api)
        {
            string d = Path.Combine(dir, name); Directory.CreateDirectory(d);
            GameEntry g = new GameEntry(); g.Name = name; g.Platform = "Steam"; g.Root = d; g.Exe = Path.Combine(d, "Spiel.exe"); g.Analyzed = true; g.Api = api;
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe"), g.Exe, true);
            return g;
        }

        // Einfache Ansicht: schalten, alles entfernen, Bilder für RTX 40 und AMD
        void EasyTest(string dir, GameEntry cod)
        {
            Action<string> log = delegate (string s) { Console.WriteLine("     " + s); };
            List<GameEntry> keep = games; Gpu kind = gpuKind; string text = gpuText;
            GameEntry a = Fake(dir, "Star Raiders", "DX12"), b = Fake(dir, "Die alte Burg", "DX11"), c = Fake(dir, "Online Arena", "DX12");
            a.Dlls = new List<string> { Path.Combine(a.Root, "nvngx_dlssg.dll") }; File.WriteAllText(a.Dlls[0], "x"); a.DllVersion = new Version(310, 9, 0, 0); a.SlVersion = new Version(2, 8, 0, 0); a.SrVersion = new Version(310, 9, 0, 0);
            c.AntiCheat = "EasyAntiCheat";
            Dictionary<string, string> leer = Snap(a.Root);
            SetPicture(a, true);
            Must(a.PicOn && Bundle.Active(a) && PictureOn(a), "Bildverbesserung mit einem Schritt eingerichtet");
            SetPicture(a, false); Must(!a.PicOn && Bundle.Active(a), "wieder aus, ReShade bleibt"); SetPicture(a, true);
            AltFg.Enable(a, settings, "fsr", true, Log); RefreshGameState(a);
            List<EasyItem> l = EasyItems(a);
            Must(l.First(x => x.Key == "fsr").On && l.First(x => x.Key == "bild").On && l.First(x => x.Key == "anr").Can && l.First(x => x.Key == "xess").Can, "FSR und Bild an, Wechsel möglich: " + string.Join(" ", l.Where(x => !x.Can).Select(x => x.Key + "=" + x.Why).ToArray()));
            File.WriteAllText(Path.Combine(a.Root, "MeinMod.txt"), "bleibt");
            ClearGame(a);
            Dictionary<string, string> now = Snap(a.Root);
            string[] rest = now.Keys.Where(k => !leer.ContainsKey(k)).ToArray();
            Console.WriteLine("     übrig: " + string.Join(", ", rest));
            foreach (string k in leer.Keys.Where(k => !now.ContainsKey(k) || now[k] != leer[k])) Console.WriteLine("     anders: " + k);
            foreach (KeyValuePair<string, string> k in Util.ReadManifest(a.ExeDir)) Console.WriteLine("     Vermerk: " + k.Key + " = " + k.Value);
            Console.WriteLine("     " + txtLog.Text.Substring(Math.Max(0, txtLog.Text.LastIndexOf("=== Alles"))));
            Must(leer.All(k => now.ContainsKey(k.Key) && now[k.Key] == k.Value) && !rest.Any(k => k.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || k.Contains("addon") || k.Contains("reshade-shaders")) && File.Exists(Path.Combine(a.Root, "MeinMod.txt")) && !a.HasReShade && !HasOurs(a), "alles entfernt, Fremdes bleibt");
            SetPicture(a, true); SetPicture(b, true);
            a.Dlls = new List<string> { Path.Combine(a.Root, "nvngx_dlssg.dll") }; a.DllVersion = new Version(310, 9, 0, 0); a.SlVersion = new Version(2, 8, 0, 0); a.SrVersion = new Version(310, 9, 0, 0);
            games = new List<GameEntry> { a, b, c, cod };
            b.Platform = "GOG"; a.AddonInstalled = true; a.IniEnabled = true; a.IniForce = 4; a.EasyKey = null;
            Must(EasyRule.Split(EasyItems(a)).StartsWith("Freie Variante: Bild") && EasyRule.Split(EasyItems(a)).Contains("NVIDIA: MFG 4x"), "Status trennt frei und NVIDIA");
            WindowState = FormWindowState.Normal; ClientSize = new Size(1200, 800); SetEasy(true);
            foreach (Gpu k in new[] { Gpu.Rtx40, Gpu.Amd })
                foreach (string lang in k == Gpu.Amd ? new[] { "de" } : new[] { "de", "en" })
                {
                    I18n.En = lang == "en"; a.AddonInstalled = k != Gpu.Amd; a.EasyKey = null;
                    gpuKind = k; gpuText = (k == Gpu.Amd ? "AMD Radeon RX 7800 XT" : "NVIDIA GeForce RTX 4090") + "  –  " + EasyRule.Summary(k);
                    RefreshList(a.Root); ApplyLanguage(); header.Invalidate(); Wait(600);
                    Grab(Path.Combine(dir, "einfach-" + k.ToString().ToLowerInvariant() + "-" + lang + ".png"), new Rectangle(Left, Top, Width, Height));
                }
            I18n.En = false; gpuKind = Gpu.Rtx40;
            foreach (string[] q in new[] { new[] { b.Root, "alt" }, new[] { c.Root, "ac" }, new[] { cod.Root, "cod" } })
            {
                RefreshList(q[0]); ApplyLanguage(); Wait(500);
                Must(Selected() != null && Selected().Root == q[0] && badge.Info.Title.Length > 0, "Einfach: " + q[1] + " · " + badge.Info.Title);
                Grab(Path.Combine(dir, "einfach-" + q[1] + ".png"), new Rectangle(Left, Top, Width, Height));
            }
            SetEasy(false); SetFold(false, false); RefreshList(a.Root); Wait(500);
            Grab(Path.Combine(dir, "profi.png"), new Rectangle(Left, Top, Width, Height));
            games = keep; gpuKind = kind; gpuText = text; cmbView.SelectedIndex = 2; RefreshList(cod.Root); Wait(300);
        }

        internal void Shots(string dir)
        {
            Location = Point.Empty;
            Wait(3000); Must(easy && easyView.Visible && !cmbView.Visible, "einfache Ansicht ist der Anfang");
            Wait(6000); SetEasy(false); Must(!easyView.Visible && cmbView.Visible && btnPreview.Visible, "Profi-Ansicht zeigt alles");
            string root = Path.Combine(dir, "Call of Duty 4");
            Directory.CreateDirectory(root);
            string exe = Path.Combine(root, "iw3sp.exe");
            File.Copy(@"C:\Windows\SysWOW64\notepad.exe", exe, true);
            GameEntry g = new GameEntry();
            g.Name = "Call of Duty 4: Modern Warfare"; g.Platform = "Steam"; g.Root = root; g.Exe = exe;
            g.Is32 = true; g.HasReShade = true; g.FeedPresent = true; g.Analyzed = true;
            games = new List<GameEntry> { g };
            cmbView.SelectedIndex = 2;
            RefreshList(root);
            foreach (ListViewItem it in lv.Items) it.Selected = true;
            Wait(500);
            Console.WriteLine("Spiel gewählt: " + (Selected() != null));
            BundleTest(g);
            ModTest(dir, g);
            StoreTest(dir);
            HoldTest(dir, g);
            SafeTest(dir, g);
            MirrorTest();
            EasyTest(dir, g);
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en";
                OnDiagMenu(btnDiag, new MouseEventArgs(MouseButtons.Right, 1, 1, 1, 0));
                Wait(700);
                ToolStripDropDown m = lastMenu;
                int n = 0;
                foreach (ToolStripMenuItem q in m.Items.OfType<ToolStripMenuItem>().Where(x => x.HasDropDownItems).ToList())
                {
                    if (++n == 2) continue;
                    q.Select(); q.ShowDropDown();
                    q.DropDownItems[0].Select();
                    Wait(700);
                    Grab(Path.Combine(dir, "diagnose-" + lang + n + ".png"), new Rectangle(0, 0, 1900, 830));
                    q.HideDropDown();
                }
                m.Close();
            }
            I18n.En = false;
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en";
                using (SafeDialog d = new SafeDialog(this, settings, Selected()))
                {
                    d.Show(this); Wait(2500);
                    Grab(Path.Combine(dir, "sicherung-" + lang + ".png"), new Rectangle(d.Left, d.Top, d.Width, d.Height));
                    d.Close();
                }
            }
            I18n.En = false;
            toolUpdate = "v9.99"; PlaceVersion(); Wait(300);
            Grab(Path.Combine(dir, "update.png"), new Rectangle(0, 0, 700, 110));
        }
    }

    static class ShotsMain
    {
        [STAThread]
        static void Main(string[] a)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm();
            f.Shown += delegate
            {
                f.BeginInvoke(new MethodInvoker(delegate
                {
                    try { f.Shots(a[0]); } catch (Exception ex) { Console.WriteLine(ex); Environment.ExitCode = 1; }
                    Environment.Exit(Environment.ExitCode);
                }));
            };
            Application.Run(f);
        }
    }
}
