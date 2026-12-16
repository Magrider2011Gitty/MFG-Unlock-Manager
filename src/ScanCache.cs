// MFG Unlock Manager – Scan-Ergebnisse zwischenspeichern, damit nicht bei jedem Start alle Spielordner durchsucht werden
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    static class ScanCache
    {
        const int Format = 1;
        static readonly object gate = new object();
        static string FilePath { get { return Path.Combine(Settings.Dir, "scancache.json"); } }

        static long Stamp(string f)
        {
            try { return File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks ^ new FileInfo(f).Length : 0; } catch { return 0; }
        }

        static List<string> Strs(IDictionary<string, object> d, string key)
        {
            List<string> r = new List<string>();
            object o;
            if (d.TryGetValue(key, out o) && o is IEnumerable && !(o is string))
                foreach (object x in (IEnumerable)o) if (x != null) r.Add(x.ToString());
            return r;
        }
        static string Str(IDictionary<string, object> d, string key)
        {
            object o;
            return d.TryGetValue(key, out o) && o != null ? o.ToString() : null;
        }
        static bool Bool(IDictionary<string, object> d, string key)
        {
            object o;
            return d.TryGetValue(key, out o) && o is bool && (bool)o;
        }

        public static Dictionary<string, IDictionary<string, object>> Load()
        {
            Dictionary<string, IDictionary<string, object>> r = new Dictionary<string, IDictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(FilePath)) return r;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                IDictionary<string, object> root = js.DeserializeObject(File.ReadAllText(FilePath, Encoding.UTF8)) as IDictionary<string, object>;
                object fmt, games;
                if (root == null || !root.TryGetValue("format", out fmt) || Convert.ToInt32(fmt) != Format) return r;
                if (!root.TryGetValue("games", out games) || !(games is IEnumerable)) return r;
                foreach (object o in (IEnumerable)games)
                {
                    IDictionary<string, object> d = o as IDictionary<string, object>;
                    string key = d != null ? Str(d, "root") : null;
                    if (key != null) r[key] = d;
                }
            }
            catch { }
            return r;
        }

        public static DateTime Saved()
        {
            try { return File.Exists(FilePath) ? File.GetLastWriteTime(FilePath) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        // Übernimmt das gespeicherte Ergebnis, wenn sich EXE und alle gefundenen DLLs seitdem nicht verändert haben
        public static bool TryApply(GameEntry g, Dictionary<string, IDictionary<string, object>> cache)
        {
            IDictionary<string, object> d;
            if (cache == null || !cache.TryGetValue(g.Root, out d)) return false;
            if (!Directory.Exists(g.Root)) return false;
            string exe = Str(d, "exe");
            if (exe != null && Stamp(exe).ToString() != Str(d, "exeStamp")) return false;
            Dictionary<string, string> stamps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in Strs(d, "stamps"))
            {
                int i = s.LastIndexOf('|');
                if (i > 0) stamps[s.Substring(0, i)] = s.Substring(i + 1);
            }
            foreach (KeyValuePair<string, string> kv in stamps)
                if (Stamp(kv.Key).ToString() != kv.Value) return false;   // Datei geändert, neu oder gelöscht → neu scannen

            g.Dlls = Strs(d, "dlls");
            g.Backups = Strs(d, "backups");
            g.SrFiles = Strs(d, "sr");
            g.NrFiles = Strs(d, "nr");
            g.SlFiles = Strs(d, "sl");
            g.AntiCheat = Str(d, "ac");
            g.DllVersion = Util.MaxVersion(g.Dlls);
            g.OrigVersion = Util.MaxVersion(g.Backups);
            g.SrVersion = Util.MaxVersion(g.SrFiles);
            g.SlVersion = Util.MaxVersion(g.SlFiles);
            if (exe != null && File.Exists(exe)) g.Exe = exe;
            if (Bool(d, "analyzed") && g.Exe != null)
            {
                g.Api = Str(d, "api") ?? "";
                g.Is32 = Bool(d, "is32");
                g.HasDlssBeside = Bool(d, "dlssBeside");
                g.MvProvider = Str(d, "mv");
                g.Analyzed = true;
            }
            return true;
        }

        public static void Save(IEnumerable<GameEntry> games)
        {
            try
            {
                List<object> list = new List<object>();
                foreach (GameEntry g in games)
                {
                    if (!g.Scanned || string.IsNullOrEmpty(g.Root)) continue;
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["root"] = g.Root;
                    d["name"] = g.Name;
                    d["exe"] = g.Exe;
                    d["exeStamp"] = g.Exe != null ? Stamp(g.Exe).ToString() : "";
                    d["dlls"] = g.Dlls.ToArray();
                    d["backups"] = g.Backups.ToArray();
                    d["sr"] = g.SrFiles.ToArray();
                    d["nr"] = g.NrFiles.ToArray();
                    d["sl"] = g.SlFiles.ToArray();
                    d["ac"] = g.AntiCheat;
                    d["stamps"] = g.Dlls.Concat(g.Backups).Concat(g.SrFiles).Concat(g.NrFiles).Concat(g.SlFiles)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Select(f => f + "|" + Stamp(f)).ToArray();
                    d["analyzed"] = g.Analyzed;
                    d["api"] = g.Api;
                    d["is32"] = g.Is32;
                    d["dlssBeside"] = g.HasDlssBeside;
                    d["mv"] = g.MvProvider;
                    list.Add(d);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["format"] = Format;
                root["saved"] = DateTime.Now.ToString("s");
                root["games"] = list;
                string json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(root);
                lock (gate)
                {
                    Directory.CreateDirectory(Settings.Dir);
                    string tmp = FilePath + ".tmp";
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                    File.Move(tmp, FilePath);
                }
            }
            catch { }
        }

        public static void Clear()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        }
    }
}
