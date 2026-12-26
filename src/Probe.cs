// MFG Unlock Manager – Anbindung an das eigene ReShade-Add-on „MFG Probe“ (Ordner probe\ im Quellcode)
// Das Add-on schreibt %TEMP%\MFGUnlockManager\probe\<pid>.json und liest Befehle aus <pid>.cmd.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    class ProbeTech
    {
        public string Name, Effect;
        public bool Enabled;
    }

    class ProbeInfo
    {
        public string Version = "", Exe = "", Api = "", File = "";
        public int Pid, Width, Height, DepthMaxSamples, DepthMsaa, ToggleKey;
        public int DepthClearOne, DepthClearZero;
        // Tiefenrichtung des Spiels: 1 = umgekehrt (fern = 0), 0 = üblich (fern = 1), -1 = unklar
        public int DepthReversed { get { return LogParse.DepthDirection(DepthClearOne, DepthClearZero); } }
        public double Fps, WorstMs;
        public long Frames;
        public bool Final;
        public DateTime Time;
        public List<ProbeTech> Techniques = new List<ProbeTech>();

        public bool Alive { get { return !Final && (DateTime.Now - Time).TotalSeconds < 5; } }

        public string ApiText
        {
            get
            {
                switch (Api)
                {
                    case "d3d9": return "Direct3D 9";
                    case "d3d10": return "Direct3D 10";
                    case "d3d11": return "Direct3D 11";
                    case "d3d12": return "Direct3D 12";
                    case "opengl": return "OpenGL";
                    case "vulkan": return "Vulkan";
                    default: return Api;
                }
            }
        }

        public ProbeTech Find(string part)
        {
            return Techniques.FirstOrDefault(t => (t.Name + "@" + t.Effect).IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0
                && t.Name.IndexOf("Restore", StringComparison.OrdinalIgnoreCase) < 0 && t.Name.IndexOf("_Debug", StringComparison.OrdinalIgnoreCase) < 0);
        }
    }

    static class Probe
    {
        public const string Addon64 = "mfg-probe.addon64", Addon32 = "mfg-probe.addon32";
        public static string Dir { get { return Path.Combine(Path.GetTempPath(), "MFGUnlockManager", "probe"); } }

        static object Num(IDictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) ? o : null; }
        static double D(IDictionary<string, object> d, string k) { object o = Num(d, k); try { return o == null ? 0 : Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; } }
        static string S(IDictionary<string, object> d, string k) { object o = Num(d, k); return o == null ? "" : o.ToString(); }

        public static ProbeInfo Parse(string file)
        {
            try
            {
                string json;
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8)) json = sr.ReadToEnd();
                IDictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>;
                if (d == null) return null;
                ProbeInfo p = new ProbeInfo();
                p.File = file;
                p.Version = S(d, "probe");
                p.Pid = (int)D(d, "pid");
                p.Exe = S(d, "exe");
                p.Api = S(d, "api");
                p.Width = (int)D(d, "width");
                p.Height = (int)D(d, "height");
                p.Fps = D(d, "fps");
                p.WorstMs = D(d, "worstMs");
                p.Frames = (long)D(d, "frames");
                p.DepthMaxSamples = (int)D(d, "depthMaxSamples");
                p.DepthMsaa = (int)D(d, "depthMsaa");
                p.DepthClearOne = (int)D(d, "depthClearOne");
                p.DepthClearZero = (int)D(d, "depthClearZero");
                p.ToggleKey = (int)D(d, "toggleKey");
                p.Final = S(d, "final").Equals("True", StringComparison.OrdinalIgnoreCase);
                p.Time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(D(d, "time")).ToLocalTime();
                object techs;
                if (d.TryGetValue("techniques", out techs) && techs is IEnumerable)
                    foreach (object o in (IEnumerable)techs)
                    {
                        IDictionary<string, object> t = o as IDictionary<string, object>;
                        if (t == null) continue;
                        ProbeTech pt = new ProbeTech();
                        pt.Name = S(t, "name");
                        pt.Effect = S(t, "effect");
                        pt.Enabled = S(t, "enabled").Equals("True", StringComparison.OrdinalIgnoreCase);
                        p.Techniques.Add(pt);
                    }
                return p;
            }
            catch { return null; }
        }

        // Neuester Status, dessen EXE im Spielordner liegt (laufend oder zuletzt beendet)
        public static ProbeInfo ForGame(GameEntry g)
        {
            if (g == null || g.Root == null || !Directory.Exists(Dir)) return null;
            ProbeInfo best = null;
            foreach (string f in Directory.GetFiles(Dir, "*.json"))
            {
                DateTime mt = System.IO.File.GetLastWriteTime(f);
                if (best != null && mt <= best.Time.AddSeconds(-2)) continue;
                ProbeInfo p = Parse(f);
                if (p == null || p.Exe.Length == 0) continue;
                bool match = (g.Exe != null && string.Equals(p.Exe, g.Exe, StringComparison.OrdinalIgnoreCase))
                    || p.Exe.StartsWith(g.Root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                if (match && (best == null || p.Time > best.Time)) best = p;
            }
            return best;
        }

        public static bool Alive(ProbeInfo p) { return p != null && p.Alive; }

        static bool Send(ProbeInfo p, string line)
        {
            if (!Alive(p)) return false;
            try
            {
                System.IO.File.AppendAllText(Path.Combine(Dir, p.Pid + ".cmd"), line + "\n", new UTF8Encoding(false));
                return true;
            }
            catch { return false; }
        }

        public static bool Toast(ProbeInfo p, string title, string sub, Color c, double seconds)
        {
            string hex = c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            return Send(p, "toast\t" + Clean(title) + "\t" + Clean(sub) + "\t" + hex + "\t" + seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public static bool SetTechnique(ProbeInfo p, string part, bool on) { return Send(p, "set\t" + Clean(part) + "\t" + (on ? "1" : "0")); }
        public static bool Status(ProbeInfo p, string id, string text, Color c)
        {
            string hex = c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            return Send(p, "status\t" + Clean(id) + "\t" + Clean(text) + "\t" + hex);
        }
        public static bool StatusShow(ProbeInfo p, bool on) { return Send(p, "status_show\t" + (on ? "1" : "0")); }
        public static bool StatusCorner(ProbeInfo p, int corner) { return Send(p, "status_corner\t" + corner); }
        public static bool ShowFps(ProbeInfo p, bool on) { return Send(p, "fps\t" + (on ? "1" : "0")); }

        // ImGui-Schrift von ReShade kennt nur Latin-1 sicher → Sonderzeichen ersetzen
        static string Clean(string s)
        {
            return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ")
                .Replace("–", "-").Replace("—", "-").Replace("…", "...").Replace("✓ ", "").Replace("✗ ", "").Replace("■ ", "").Replace("›", ">");
        }

        // ------------------------------------------------------------ Installation
        public static bool Installed(GameEntry g)
        {
            if (g.ExeDir == null) return false;
            if (Bundle.Active(g)) return true;   // eingebaut
            string name = g.Is32 ? Addon32 : Addon64;
            return Has(g.AddonDir ?? g.ExeDir, name) || Has(g.ExeDir, name);
        }
        static bool Has(string dir, string name) { return dir != null && System.IO.File.Exists(Path.Combine(dir, name)); }

        // Fertige Add-on-Dateien kommen aus dem Release des eigenen GitHub-Repos (Tool-Update-Quelle), gebaut von GitHub Actions
        public static bool Update(Settings st, Action<string> log)
        {
            string repo = st.Get("upd.repo");
            if (repo.Length == 0) return false;
            bool any = false;
            string folder = Path.Combine(Components.Dir, "probe");
            foreach (string name in new[] { Addon64, Addon32 })
            {
                ReleaseAsset a;
                try { a = Components.LatestAsset(repo, 0, n => n.Equals(name, StringComparison.OrdinalIgnoreCase) ? 3 : 0); }
                catch { continue; }
                string dest = Path.Combine(folder, name);
                string tagKey = "probe.tag." + (name == Addon32 ? "32" : "64");   // je Datei – sonst wurde die 32-Bit-Datei nach der 64-Bit-Datei übersprungen
                if (st.Get(tagKey) == a.Tag && System.IO.File.Exists(dest)) continue;
                Directory.CreateDirectory(folder);
                Components.Download(a, dest + ".download", log);
                if (System.IO.File.Exists(dest)) System.IO.File.Delete(dest);
                System.IO.File.Move(dest + ".download", dest);
                st.Set(tagKey, a.Tag);
                st.Set("probe.tag", a.Tag);
                any = true;
            }
            if (any) { st.Save(); log("✓ MFG Probe " + st.Get("probe.tag") + " bereit."); }
            return any;
        }

        public static bool Available(Settings st, bool is32)
        {
            return System.IO.File.Exists(Path.Combine(Components.Dir, "probe", is32 ? Addon32 : Addon64));
        }

        // Ins Spiel legen (neben die anderen Add-ons); gehört zu ReShade und wird mit dessen Entfernen mit entfernt
        public static void Install(GameEntry g, Settings st, Dictionary<string, string> man, Action<string> say, bool dry)
        {
            if (g.ExeDir == null || !Available(st, g.Is32)) return;
            string name = g.Is32 ? Addon32 : Addon64;
            string dest = Path.Combine(g.AddonDir ?? g.ExeDir, name);
            Components.Place(Path.Combine(Components.Dir, "probe", name), dest, "probe", man, say, dry, "MFG Probe (Live-Status, Einblendung auch im Vollbild)");
        }

        // Liegt im Tool eine andere (neuere) Probe als im Spiel?
        public static bool Outdated(GameEntry g, Settings st)
        {
            if (g.ExeDir == null || !Available(st, g.Is32) || Bundle.Active(g)) return false;
            string name = g.Is32 ? Addon32 : Addon64;
            string inGame = Path.Combine(g.AddonDir ?? g.ExeDir, name);
            if (!System.IO.File.Exists(inGame)) inGame = Path.Combine(g.ExeDir, name);
            if (!System.IO.File.Exists(inGame)) return false;
            try { return !System.IO.File.ReadAllBytes(inGame).SequenceEqual(System.IO.File.ReadAllBytes(Path.Combine(Components.Dir, "probe", name))); }
            catch { return false; }
        }

        public static void Refresh(GameEntry g, Settings st, Action<string> log)
        {
            string name = g.Is32 ? Addon32 : Addon64;
            string inGame = Path.Combine(g.AddonDir ?? g.ExeDir, name);
            if (!System.IO.File.Exists(inGame)) inGame = Path.Combine(g.ExeDir, name);
            System.IO.File.Copy(Path.Combine(Components.Dir, "probe", name), inGame, true);
            Profiles.Accept(inGame);
            log("MFG Probe in " + g.Name + " aktualisiert (" + st.Get("probe.tag") + "). Spiel neu starten.");
        }

        public static int Remove(GameEntry g, Action<string> log)
        {
            if (g.ExeDir == null) return 0;
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            int n = Components.RemoveByPrefix(g.ExeDir, man, "probe", log);
            Util.WriteManifest(g.ExeDir, man);
            return n;
        }

        // DLSS-5-Umschalttaste über die Probe (statt ReShade-Effekttaste im Preset)
        public static void SetToggle(GameEntry g, HotKey key, string technique, Action<string> log)
        {
            string ini = Path.Combine(g.ExeDir, "ReShade.ini");
            Ini.Write(ini, "MFGProbe", "ToggleKey", key != null ? key.Vk.ToString() : "0", true);
            Ini.Write(ini, "MFGProbe", "ToggleCtrl", key != null && key.Ctrl ? "1" : "0", true);
            Ini.Write(ini, "MFGProbe", "ToggleShift", key != null && key.Shift ? "1" : "0", true);
            Ini.Write(ini, "MFGProbe", "ToggleAlt", key != null && key.Alt ? "1" : "0", true);
            Ini.Write(ini, "MFGProbe", "ToggleTechnique", technique, true);
            log("MFG Probe: " + (key != null ? key.ToString() : "keine Taste") + " schaltet „" + technique + "“ (mit Einblendung, auch im Vollbild).");
        }
    }
}
