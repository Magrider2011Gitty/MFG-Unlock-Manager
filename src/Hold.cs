// MFG Unlock Manager – Fassung je Spiel festhalten: Updates lassen diesen Baustein in diesem Spiel in Ruhe
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MFGUnlockManager
{
    static class Hold
    {
        // Schlüssel wie in der Mod-Liste, Anzeigename, Einstellung mit der geladenen Fassung, Namen in „Outdated“
        class Part { public string Key, Name, Tag, Meta; public string[] Od; }
        static readonly Part[] Parts = {
            new Part { Key = "mfg", Name = "MFG-Addon", Tag = "addon.tag", Od = new[] { "MFG-Addon" } },
            new Part { Key = "dlssg", Name = "nvngx_dlssg.dll", Tag = "dll.tag", Od = new[] { "DLSS-G" } },
            new Part { Key = "opti", Name = "OptiScaler", Tag = "opti.tag", Meta = Components.OptiMetaKey, Od = new[] { "OptiScaler" } },
            new Part { Key = "reshade", Name = "ReShade", Tag = "mrs.tag", Od = new[] { "ReShade", Bundle.Name } },
            new Part { Key = "dxvk", Name = "DXVK", Tag = "mdx.tag", Od = new[] { Dxvk.Name } },
            new Part { Key = "feeder", Name = "DLSS5-Feeder", Tag = "feed.tag", Meta = Components.FeedMetaKey, Od = new[] { "Feeder" } },
            new Part { Key = "bridge", Name = "DLSS5-Bridge", Tag = "bridge.tag", Meta = Components.BridgeMetaKey, Od = new[] { "Bridge" } },
            new Part { Key = "renodx", Name = "RenoDX DLSS5", Tag = "rdx.tag", Meta = RenoDX.MetaKey, Od = new[] { "RenoDX", RenoDX.HostName } } };

        static string Setting(GameEntry g) { return "hold:" + g.Root; }
        static Part Find(string key) { return Parts.FirstOrDefault(p => p.Key == key); }
        // Der Feeder steckt in „ReShade mit MFG“: Dort hält man die ganze Datei fest
        public static string Norm(GameEntry g, string key) { return key == "feeder" && g.ExeDir != null && Bundle.Active(g) ? "reshade" : key; }
        public static bool Can(string key) { return Find(key) != null; }
        public static string Name(string key) { Part p = Find(key); return p == null ? key : p.Name; }
        public static string MetaOf(string key) { Part p = Find(key); return p == null ? null : p.Meta; }

        public static bool Is(Settings st, GameEntry g, string key) { return RollbackRule.Read(st.Get(Setting(g))).ContainsKey(Norm(g, key)); }
        public static List<string> Keys(Settings st, GameEntry g) { return RollbackRule.Read(st.Get(Setting(g))).Keys.ToList(); }

        public static void Set(Settings st, GameEntry g, string key, bool on)
        {
            key = Norm(g, key);
            Part p = Find(key);
            if (p == null) return;
            Dictionary<string, string> d = RollbackRule.Read(st.Get(Setting(g)));
            if (on) d[key] = st.Get(p.Tag); else d.Remove(key);
            st.Set(Setting(g), RollbackRule.Write(d));
            st.Save();
        }

        // Kam nach dem Festhalten noch eine neuere Fassung heraus?
        public static string Newer(Settings st, GameEntry g, string key)
        {
            string then;
            Part p = Find(Norm(g, key));
            if (p == null || !RollbackRule.Read(st.Get(Setting(g))).TryGetValue(p.Key, out then)) return "";
            string now = st.Get(p.Tag);
            return now.Length > 0 && then.Length > 0 && now != then ? now : "";
        }

        // Festgehaltenes zählt nicht als veraltet. Liefert die Schlüssel, für die ein Update wartet.
        public static List<string> Filter(Settings st, GameEntry g, List<string> outdated)
        {
            List<string> r = new List<string>();
            foreach (string k in Keys(st, g))
            {
                Part p = Find(k);
                if (p != null && outdated.RemoveAll(x => p.Od.Contains(x)) > 0) r.Add(k);
            }
            return r;
        }

        // Zu welchem Baustein gehört die Datei? leer = zu keinem
        public static string KeyOf(GameEntry g, string file, Dictionary<string, string> man)
        {
            ModItem m = g.Mods.FirstOrDefault(x => x.Files.Any(f => f.Path.Equals(file, StringComparison.OrdinalIgnoreCase)));
            if (m != null && Can(m.Key)) return Norm(g, m.Key);
            string n = Path.GetFileName(file).ToLowerInvariant(), rec;
            if (n == Util.DllName) return "dlssg";
            if (n == Bundle.Host.ToLowerInvariant() && g.ExeDir != null && Bundle.Active(g)) return "reshade";
            if (!man.TryGetValue(file, out rec)) return "";
            string pre = rec.Split('|')[0];
            return pre == "feed" && !n.StartsWith("nvngx") && !n.StartsWith("renodx") && n != "dxgi.dll" ? Norm(g, "feeder") : pre == "bridge" ? "bridge" : pre == "opti" ? "opti" : pre == "rsinst" ? "reshade" : pre == "addon" ? "mfg" : "";
        }

        // Manche Schritte erneuern mehrere Bausteine auf einmal. Festgehaltene bekommen danach ihre Dateien zurück.
        public static void Protect(Settings st, GameEntry g, Action work, Action<string> log)
        {
            List<string> keys = Keys(st, g);
            if (keys.Count == 0 || g.ExeDir == null) { work(); return; }
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            string tmp = Path.Combine(Path.GetTempPath(), "mfg-halten-" + Guid.NewGuid().ToString("N"));
            Dictionary<string, string> copies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Directory.CreateDirectory(tmp);
                foreach (string f in Profiles.TrackedFiles(g).Concat(g.Dlls).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (keys.Contains(KeyOf(g, f, man)) && File.Exists(f)) { string c = Path.Combine(tmp, copies.Count + ".bin"); File.Copy(f, c); copies[f] = c; }
                work();
            }
            finally
            {
                Dictionary<string, string> now = Util.ReadManifest(g.ExeDir);
                bool changed = false;
                foreach (KeyValuePair<string, string> kv in copies)
                {
                    if (Components.SameFile(kv.Key, kv.Value)) continue;
                    File.Copy(kv.Value, kv.Key, true);
                    string rec;
                    if (man.TryGetValue(kv.Key, out rec)) { now[kv.Key] = rec; changed = true; }
                    Profiles.Accept(kv.Key);
                    log("  festgehalten: " + Path.GetFileName(kv.Key) + " bleibt auf der bisherigen Fassung");
                }
                foreach (string k in keys)
                {
                    string meta = MetaOf(k), v, w;
                    if (meta == null || !man.TryGetValue(meta, out v) || now.TryGetValue(meta, out w) && w == v) continue;
                    now[meta] = v; changed = true;
                }
                if (changed) Util.WriteManifest(g.ExeDir, now);
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }
}
