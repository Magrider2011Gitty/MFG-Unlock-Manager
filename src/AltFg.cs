// MFG Unlock Manager – Frame Generation ohne MFG-Addon
//
// Ersatz, falls ein Treiber das MFG-Addon aussperrt: OptiScaler nimmt die Bilddaten des Spiels und lässt AMDs FSR oder
// Intels XeSS die Zwischenbilder rechnen. Das Addon wird dafür nur pausiert, der Rückweg stellt alles wieder her.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MFGUnlockManager
{
    static class AltFg
    {
        public const string MetaKey = "meta:altfg";
        static readonly string[][] Keys = { new[] { "FrameGen", "FGInput" }, new[] { "FrameGen", "FGOutput" }, new[] { "FrameGen", "Enabled" }, new[] { "Upscalers", "Dx12Upscaler" } };

        static string[] State(Dictionary<string, string> man) { string v; return man.TryGetValue(MetaKey, out v) ? AltFgRule.Unpack(v) : null; }
        public static string Mode(Dictionary<string, string> man) { string[] p = State(man); return p == null ? "" : p[0]; }

        internal static string Input(GameEntry g) { return AltFgRule.Input(g.HasFg, g.SlVersion != null ? g.SlVersion.Major : 0, g.SrVersion != null); }

        public static string Why(GameEntry g)
        {
            if (g.ExeDir == null) return "keine Spiel-EXE bekannt";
            return AltFgRule.Why(g.Is32, g.Api, g.AntiCheat != null, g.FeedPresent || g.FeedTag.Length > 0, g.OptiInstalled && g.OptiTag.Length == 0, Input(g));
        }

        // XeSS braucht außer Intels Dateien auch fakenvapi; das liegt nur dem Original-Paket bei
        public static bool HasXess(Settings st)
        {
            string p = st.Get("opti.root");
            return p.Length > 0 && File.Exists(Path.Combine(p, "OptiScaler.dll")) && new[] { "libxess_fg.dll", "libxell.dll", "fakenvapi.dll" }.All(n => Util.FindFiles(p, n, 3).Any());
        }

        static IEnumerable<string> AddonDirs(GameEntry g) { return new[] { g.ExeDir, g.AddonDir }.Where(d => d != null).Distinct(StringComparer.OrdinalIgnoreCase); }

        static bool Pause(GameEntry g, Action<string> log)
        {
            bool any = false;
            foreach (string d in AddonDirs(g))
            {
                string f = Path.Combine(d, Util.AddonName);
                if (!File.Exists(f)) continue;
                if (File.Exists(f + Util.PauseExt)) File.Delete(f + Util.PauseExt);
                File.Move(f, f + Util.PauseExt);
                any = true;
            }
            if (any) log("⏸ MFG-Addon pausiert (bleibt im Ordner).");
            return any;
        }

        static void Resume(GameEntry g, Action<string> log)
        {
            foreach (string d in AddonDirs(g))
            {
                string f = Path.Combine(d, Util.AddonName);
                if (!File.Exists(f + Util.PauseExt)) continue;
                if (File.Exists(f)) File.Delete(f + Util.PauseExt); else File.Move(f + Util.PauseExt, f);
                log("▶ MFG-Addon wieder eingeschaltet.");
            }
        }

        public static void Enable(GameEntry g, Settings st, string mode, bool nvidia, Action<string> log)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            string cur = Mode(Util.ReadManifest(g.ExeDir));
            if (cur == mode) return;
            if (mode == "dlss")
            {
                if (cur.Length > 0) Disable(g, log);
                if (!g.HasFg) throw new Exception("Das Spiel bringt keine DLSS Frame Generation mit.");
                bool p = Pause(g, log);
                Dictionary<string, string> m = Util.ReadManifest(g.ExeDir);
                m[MetaKey] = AltFgRule.Pack(mode, false, p, new[] { "", "", "", "" });
                Util.WriteManifest(g.ExeDir, m);
                log("✓ " + g.Name + ": Das Spiel nutzt seine eigene DLSS Frame Generation (2x, ohne Addon). Im Spiel einschalten.");
                return;
            }
            if (mode == "anr")
            {
                string no = Anr.Why(g);
                if (no != null) throw new Exception("ANR geht hier nicht: " + no + ".");
                if (cur.Length > 0) Disable(g, log);
                bool p = Pause(g, log);
                Dictionary<string, string> m = Util.ReadManifest(g.ExeDir);
                m[MetaKey] = AltFgRule.Pack(mode, true, p, new[] { "", "", "", "" });
                Util.WriteManifest(g.ExeDir, m);
                try { Anr.Install(g, st, log); }
                catch { try { Disable(g, delegate { }); } catch { } throw; }
                log("✓ " + g.Name + ": Frame Generation läuft jetzt über ANR (Apex Compute" + (g.OnlyTwo ? ", in diesem Spiel 2x" : ", bis 6x") + "). Im Spiel DLSS Frame Generation einschalten; Einfg öffnet das OptiScaler-Menü.");
                return;
            }
            if (cur == "dlss" || cur == "anr") Disable(g, log);
            string why = Why(g);
            if (why != null) throw new Exception("Frame Generation über OptiScaler geht hier nicht: " + why + ".");
            if (mode == "xess" && !HasXess(st)) throw new Exception("Für XeSS fehlen Dateien im geladenen OptiScaler-Paket. Bitte bei „Komponenten“ OptiScaler als „Original“ laden.");
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            string[] was = State(man);
            bool own = was != null ? was[1] == "1" : Components.OptiMeta(man) == null;
            string ini = Path.Combine(g.ExeDir, "OptiScaler.ini");
            bool paused = was != null && was[2] == "1";
            string[] old = was != null ? was.Skip(3).ToArray() : null;
            if (was == null && own) Components.InstallOpti(g, st, "Auto", log, null);
            try
            {
                if (old == null) old = Keys.Select(k => Ini.Read(ini, k[0], k[1]) ?? "auto").ToArray();
                paused = Pause(g, log) || paused;
                man = Util.ReadManifest(g.ExeDir);
                man[MetaKey] = AltFgRule.Pack(mode, own, paused, old);
                Util.WriteManifest(g.ExeDir, man);
                string[] now = { Input(g), mode == "xess" ? "xefg" : "fsrfg", "true", nvidia && old[3] == "auto" ? "dlss" : old[3] };
                for (int i = 0; i < Keys.Length; i++) Ini.Write(ini, Keys[i][0], Keys[i][1], now[i], true);
                Profiles.Accept(ini);
            }
            catch
            {
                if (was == null && own) try { Components.UninstallOpti(g, log); } catch { }
                Resume(g, log);
                throw;
            }
            log("✓ " + g.Name + ": Frame Generation läuft jetzt über OptiScaler mit " + (mode == "xess" ? "XeSS (Intel)" : "FSR (AMD, 2x)") + ". Im Spiel "
                + (Input(g) == "dlssg" ? "DLSS und DLSS Frame Generation" : "DLSS") + " einschalten; Einfg öffnet das OptiScaler-Menü.");
        }

        public static void Disable(GameEntry g, Action<string> log)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            string[] was = State(man);
            if (was == null) return;
            if (was[0] == "anr") { Anr.Remove(g, log); man = Util.ReadManifest(g.ExeDir); }   // nimmt OptiScaler samt Vermerk mit
            else if (was[0] != "dlss")
            {
                if (was[1] == "1" && Components.OptiMeta(man) != null) { Components.UninstallOpti(g, log); return; }   // räumt über Forget auch den Rest auf
                string ini = Path.Combine(g.ExeDir, "OptiScaler.ini");
                if (File.Exists(ini)) { for (int i = 0; i < Keys.Length; i++) Ini.Write(ini, Keys[i][0], Keys[i][1], was[i + 3], true); Profiles.Accept(ini); }
            }
            Forget(g, man, log);
            Util.WriteManifest(g.ExeDir, man);
            log("✓ " + g.Name + ": wieder wie vorher.");
        }

        // Auch wenn OptiScaler auf anderem Weg entfernt wird, kommt das MFG-Addon zurück
        public static void Forget(GameEntry g, Dictionary<string, string> man, Action<string> log)
        {
            string[] was = State(man);
            if (was == null) return;
            if (was[2] == "1") Resume(g, log);
            man.Remove(MetaKey);
        }

        public static List<string> Describe(GameEntry g)
        {
            List<string> r = new List<string>();
            string m = Mode(Util.ReadManifest(g.ExeDir));
            if (m.Length == 0) return r;
            r.Add("Frame Generation ohne MFG-Addon: " + AltFgRule.Label(m));
            if (m == "anr") { try { r.AddRange(Anr.Describe(g)); } catch (Exception ex) { r.Add("  ANR: " + ex.Message); } return r; }
            string ini = Path.Combine(g.ExeDir, "OptiScaler.ini"), lf = Path.Combine(g.ExeDir, "OptiScaler.log");
            if (m != "dlss") r.Add("  OptiScaler.ini: " + string.Join(", ", Keys.Select(k => k[1] + "=" + (Ini.Read(ini, k[0], k[1]) ?? "fehlt")).ToArray()));
            try
            {
                if (m != "dlss" && File.Exists(lf))
                {
                    string[] all;
                    using (FileStream fs = new FileStream(lf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader sr = new StreamReader(fs)) all = sr.ReadToEnd().Split('\n');
                    foreach (string l in all.Where(x => x.Contains("Max supported interpolations") || (x.Contains("[E]") && (x.Contains("FG") || x.Contains("wapchain")))).Take(8)) r.Add("  " + l.Trim());
                }
            }
            catch { }
            return r;
        }
    }
}
