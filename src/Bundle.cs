// MFG Unlock Manager – „ReShade mit MFG“: eigener ReShade-Build, in dem Feeder, Probe und Menü schon stecken
//
// Einschalten legt die normalen Dateien nur zur Seite (Endung .mfgstd), Ausschalten holt sie genau so zurück.
// Alles, was die Einrichtung ändert oder entfernt, schaltet vorher auf die normalen Dateien um.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace MFGUnlockManager
{
    static class Bundle
    {
        public const string Name = "ReShade mit MFG", Std = ".mfgstd", Section = "MFG_UNLOCK";
        internal const string Host = "dlss5-feed-host64.exe", HelperAddon = "dlss5-feed-helper.addon64";
        internal static readonly string[] Parts = { "dlss5-feed.addon32", "dlss5-feed.addon64", "dlss5-feed.addon", Probe.Addon32, Probe.Addon64 };

        internal static string Folder { get { return Path.Combine(Components.Dir, "mfg-reshade"); } }
        static string Dll(bool is32) { return Path.Combine(Folder, is32 ? "mfg-reshade32.dll" : "mfg-reshade64.dll"); }
        static string HostFile { get { return Path.Combine(Folder, "mfg-host64.exe"); } }
        public static bool Ready { get { return File.Exists(Dll(true)) && File.Exists(Dll(false)) && File.Exists(HostFile); } }

        // ------------------------------------------------------------ erkennen
        static readonly Dictionary<string, KeyValuePair<string, bool>> cache = new Dictionary<string, KeyValuePair<string, bool>>(StringComparer.OrdinalIgnoreCase);

        public static bool IsBundleFile(string file)
        {
            try
            {
                FileInfo fi = new FileInfo(file);
                if (!fi.Exists) return false;
                string stamp = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                lock (cache)
                {
                    KeyValuePair<string, bool> c;
                    if (cache.TryGetValue(file, out c) && c.Key == stamp) return c.Value;
                }
                bool r = PresetEdit.IsBundleDescription(FileVersionInfo.GetVersionInfo(file).FileDescription);
                lock (cache) cache[file] = new KeyValuePair<string, bool>(stamp, r);
                return r;
            }
            catch { return false; }
        }

        public static string FileIn(string exeDir) { return exeDir == null ? null : Components.ReShadeFiles(exeDir).FirstOrDefault(IsBundleFile); }
        public static bool Active(string exeDir) { return FileIn(exeDir) != null; }
        public static bool Active(GameEntry g) { return g != null && Active(g.ExeDir); }

        // Ist der eingebaute Feeder eingeschaltet?
        public static bool FeederOn(string exeDir)
        {
            return Active(exeDir) && Ini.Read(Path.Combine(exeDir, "ReShade.ini"), Section, "Feeder") == "1";
        }

        // Kurzname der geladenen Fassung, z. B. „r3“
        public static string Rev(Settings st)
        {
            string t = st.Get("mrs.tag");
            return Ready && t.Length > 0 ? t.Substring(t.LastIndexOf('-') + 1) : "";
        }

        // ------------------------------------------------------------ laden
        public static bool Update(Settings st, Action<string> log)
        {
            string repo = st.Get("upd.repo");
            if (repo.Length == 0) throw new Exception("Keine Update-Quelle (GitHub-Repo) eingetragen – „ReShade mit MFG“ kommt von dort.");
            string[] names = { "mfg-reshade32.dll", "mfg-reshade64.dll", "mfg-host64.exe" };
            List<ReleaseAsset> a = names.Select(w => Components.LatestTaggedAsset(repo, "mfg-reshade-", n => n.Equals(w, StringComparison.OrdinalIgnoreCase) ? 3 : 0)).ToList();
            if (a.Any(x => x.Tag != a[0].Tag)) throw new Exception("„ReShade mit MFG“ " + a[0].Tag + " ist noch nicht vollständig hochgeladen – bitte in ein paar Minuten noch einmal versuchen.");
            if (st.Get("mrs.tag") == a[0].Tag && Ready) return false;
            Directory.CreateDirectory(Folder);
            // Erst alles laden, dann austauschen: DLL und Helfer müssen aus derselben Fassung stammen
            for (int i = 0; i < names.Length; i++) Components.Download(a[i], Path.Combine(Folder, names[i] + ".download"), log);
            if (!Components.IsPe32(Path.Combine(Folder, names[0] + ".download")) || !Components.IsPe64(Path.Combine(Folder, names[1] + ".download")) || !Components.IsPe64(Path.Combine(Folder, names[2] + ".download")))
                throw new Exception("„ReShade mit MFG“: Der Download ist beschädigt.");
            foreach (string n in names)
            {
                string dest = Path.Combine(Folder, n);
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(dest + ".download", dest);
            }
            st.Set("mrs.tag", a[0].Tag);
            st.Save();
            log("✓ ReShade mit MFG " + a[0].Tag.Replace("mfg-reshade-", "") + " bereit.");
            return true;
        }

        // ------------------------------------------------------------ umschalten
        static IEnumerable<string> Dirs(GameEntry g)
        {
            List<string> r = new List<string>();
            r.Add(g.ExeDir);
            if (g.AddonDir != null) r.Add(g.AddonDir);
            r.Add(Path.Combine(g.ExeDir, "reshade-shaders", "Shaders"));
            r.Add(Path.Combine(g.ExeDir, "host64"));
            return r.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
        }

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

        // DirectX-12-Spiel mit eigenem DLSS, an denselben Dateien erkannt wie im Feeder (feeder-patches/0008)
        public static bool NativeFiles(GameEntry g)
        {
            if (g.ExeDir == null || g.Is32 || !(g.Api ?? "").Contains("DX12")) return false;
            try
            {
                string cfg = Path.Combine(g.AddonDir ?? g.ExeDir, FeedPanel.Cfg);
                if (File.Exists(cfg) && File.ReadAllLines(cfg).Any(l => l.Replace(" ", "").Equals("native_dlss_ok=1", StringComparison.OrdinalIgnoreCase))) return false;
                string hint = Ini.Read(Path.Combine(g.ExeDir, "ReShade.ini"), Section, "NativeDlss") ?? "";
                if (hint == "0") return false;
                if (hint == "1" || hint == "2" || g.ShipsDlss) return true;
                return g.SlFiles.Select(f => Path.GetDirectoryName(f)).Concat(new[] { g.ExeDir })
                    .Any(d => File.Exists(Path.Combine(d, "sl.dlss.dll")) || File.Exists(Path.Combine(d, "sl.dlss_d.dll")));
            }
            catch { return false; }
        }

        // Sagt dem Feeder vor dem ersten Bild, dass das Spiel eigenes DLSS mitbringt (es lädt es oft erst nach dem Hauptmenü)
        public static void NativeHint(GameEntry g)
        {
            if (g.ExeDir == null || g.Is32) return;
            string ini = Path.Combine(g.ExeDir, "ReShade.ini"), now = Ini.Read(ini, Section, "NativeDlss") ?? "";
            if (now == "0" || now == "1") return;   // von Hand festgelegt
            string want = g.ShipsDlss ? "2" : "";
            if (now != want) Ini.Write(ini, Section, "NativeDlss", want, true);
        }

        public static void Enable(GameEntry g, Action<string> log)
        {
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            if (g.AntiCheat != null) throw new Exception("Gesperrt: Das Spiel nutzt " + g.AntiCheat + ". Ein eigener ReShade-Build kann dort zu einer Sperre führen.");
            if (Active(g)) return;
            Mods.Complete(g);
            if (!Ready) throw new Exception("„ReShade mit MFG“ ist noch nicht heruntergeladen.");
            List<string> rs = Components.ReShadeFiles(g.ExeDir);
            if (rs.Count == 0) throw new Exception("In diesem Spiel ist noch kein ReShade eingerichtet – zuerst „DLSS 5 einrichten“ oder „ReShade installieren“.");
            if (rs.Count > 1) throw new Exception("Neben der EXE liegen mehrere ReShade-Dateien (" + string.Join(", ", rs.Select(x => Path.GetFileName(x)).ToArray()) + ") – bitte erst aufräumen.");
            if (Dirs(g).Any(d => File.Exists(Path.Combine(d, HelperAddon)))) throw new Exception("Der Helfer-Modus für 64-Bit-Spiele (" + HelperAddon + ") lässt sich noch nicht mit „ReShade mit MFG“ kombinieren.");
            bool feeder = FeedPanel.AddonPresent(g);
            string cfg = feeder ? FeedPanel.CfgPath(g) : null;
            try
            {
                foreach (string d in Dirs(g).ToList())
                    foreach (string n in Parts) Park(Path.Combine(d, n));
                if (feeder)
                {
                    Park(Path.Combine(g.ExeDir, "reshade-shaders", "Shaders", "DLSS5_Feed.fx"));
                    string host = Path.Combine(g.ExeDir, "host64", Host);
                    if (File.Exists(host)) Put(HostFile, host);
                }
                string ini = Path.Combine(g.ExeDir, "ReShade.ini");
                Ini.Write(ini, Section, "Feeder", feeder ? "1" : "0", true);
                Ini.Write(ini, Section, "Language", I18n.En ? "en" : "de", true);
                NativeHint(g);
                Put(Dll(g.Is32), rs[0]);
                if (feeder)
                {
                    // Die Einstellungen des eingebauten Feeders liegen neben der DLL
                    string own = Path.Combine(g.ExeDir, FeedPanel.Cfg);
                    if (cfg != null && File.Exists(cfg) && !File.Exists(own)) File.Copy(cfg, own);
                    Keys(g, true);
                }
            }
            catch
            {
                Restore(g);
                throw;
            }
            log("✓ " + g.Name + ": ReShade mit MFG eingerichtet (" + Path.GetFileName(rs[0]) + ")" + (feeder ? " – Feeder, Probe und Menü stecken jetzt in einer Datei. Im Spiel öffnet F8 das Menü, " + (g.SrVersion != null && !g.Is32 && (g.Api ?? "").Contains("DX12") ? "F6" : "F7") + " schaltet DLSS 5." : " – die MFG Probe ist eingebaut."));
        }

        // F8 = eigenes Menü; das große Panel des Helfers wandert auf Umschalt+F8
        static void Keys(GameEntry g, bool on)
        {
            string cfg = Path.Combine(g.ExeDir, FeedPanel.Cfg);
            if (!on && !File.Exists(cfg)) return;
            Dictionary<string, string> v = new Dictionary<string, string>();
            v["panel_key"] = on ? "119" : "67"; v["panel_mods"] = on ? "0" : "1";
            v["cast_key"] = "119"; v["cast_mods"] = on ? "4" : "0";
            FeedPanel.Write(cfg, v);
        }

        static int Restore(GameEntry g)
        {
            int n = 0;
            foreach (string d in Dirs(g).ToList())
                foreach (string f in Directory.GetFiles(d, "*" + Std))
                {
                    string dest = f.Substring(0, f.Length - Std.Length);
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(f, dest);
                    Profiles.Accept(dest);
                    n++;
                }
            return n;
        }

        public static void Disable(GameEntry g, Action<string> log)
        {
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            Mods.Complete(g);
            Dxvk.Disable(g, log);
            string f = FileIn(g.ExeDir);
            if (f == null) return;
            if (!File.Exists(f + Std)) throw new Exception("Die ursprüngliche " + Path.GetFileName(f) + " fehlt (" + Path.GetFileName(f) + Std + ") – bitte „ReShade installieren“ nutzen.");
            bool feeder = FeederOn(g.ExeDir);
            Restore(g);
            Ini.Write(Path.Combine(g.ExeDir, "ReShade.ini"), Section, "Feeder", "0", true);
            if (feeder) Keys(g, false);
            log("✓ " + g.Name + ": wieder normales ReShade mit einzelnen Add-on-Dateien.");
        }

        // Arbeiten an der Einrichtung laufen immer auf den normalen Dateien; danach wieder zurück
        public static bool Around(GameEntry g, Action<string> log, Action work)
        {
            if (!Active(g)) return false;
            bool dxvk = Dxvk.Active(g);
            Disable(g, delegate { });
            try { work(); }
            finally
            {
                try { Enable(g, delegate { }); if (dxvk) Dxvk.Enable(g, delegate { }); log(g.Name + ": „ReShade mit MFG“" + (dxvk ? " und DXVK" : "") + " wieder eingeschaltet."); }
                catch (Exception ex) { log("⚠ " + g.Name + ": „ReShade mit MFG“ konnte nicht wieder eingeschaltet werden: " + ex.Message); }
            }
            return true;
        }

        public static void Suspend(GameEntry g, Action<string> log) { if (Active(g)) Disable(g, log); }

        // ------------------------------------------------------------ aktuell halten
        static bool Same(string a, string b)
        {
            FileInfo x = new FileInfo(a), y = new FileInfo(b);
            return x.Exists && y.Exists && x.Length == y.Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }

        public static bool Outdated(GameEntry g)
        {
            try
            {
                string f = FileIn(g.ExeDir), host = Path.Combine(g.ExeDir ?? "", "host64", Host);
                if (f == null || !Ready) return false;
                return !Same(f, Dll(g.Is32)) || (FeederOn(g.ExeDir) && File.Exists(host) && !Same(host, HostFile));
            }
            catch { return false; }
        }

        public static void Refresh(GameEntry g, Settings st, Action<string> log)
        {
            string f = FileIn(g.ExeDir), host = Path.Combine(g.ExeDir, "host64", Host);
            if (f == null) return;
            if (FeederOn(g.ExeDir)) NativeHint(g);
            File.Copy(Dll(g.Is32), f, true);
            Profiles.Accept(f);
            if (FeederOn(g.ExeDir) && File.Exists(host)) { File.Copy(HostFile, host, true); Profiles.Accept(host); }
            log("ReShade mit MFG in " + g.Name + " aktualisiert (" + st.Get("mrs.tag").Replace("mfg-reshade-", "") + ").");
        }
    }
}
