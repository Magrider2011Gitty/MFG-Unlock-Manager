// MFG Unlock Manager – Bausteinliste: Woher kommt welcher Baustein, welche Fassung gilt?
// Reihenfolge: eigene Datei des Nutzers (bausteine-eigene.json) vor der geladenen Liste (bausteine.json aus dem Tool-Repo) vor der
// eingebauten. Zieht ein Projekt um oder ist eine Fassung kaputt, reicht eine geänderte Zeile im Repo statt einer neuen Tool-Version.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    static class Catalog
    {
        public static string LoadedFile { get { return Path.Combine(Settings.Dir, "bausteine.json"); } }
        public static string OwnFile { get { return Path.Combine(Settings.Dir, "bausteine-eigene.json"); } }

        static CatalogData data;
        static readonly object gate = new object();
        public static readonly List<string> Problems = new List<string>();

        public static CatalogData Data { get { lock (gate) { if (data == null) data = Load(); return data; } } }
        public static void Reset() { lock (gate) data = null; }

        static CatalogData Load()
        {
            CatalogData d = CatalogData.BuiltIn();
            Problems.Clear();
            foreach (string f in new[] { LoadedFile, OwnFile })
                try { if (File.Exists(f)) d = d.With(CatalogData.Parse(File.ReadAllText(f, Encoding.UTF8), Problems)); }
                catch (Exception ex) { Problems.Add(Path.GetFileName(f) + ": " + ex.Message); }
            return d;
        }

        public static string Repo(string key) { CatalogEntry e = Data.Part(key); return e != null && e.Repo.Length > 0 ? e.Repo : CatalogData.BuiltIn().Part(key).Repo; }
        public static string Pin(string key) { CatalogEntry e = Data.Part(key); return e == null ? "" : e.Pin; }

        // Neue Liste holen. Ohne Netz bleibt die vorhandene.
        public static void Update(Settings st, Action<string> log)
        {
            string repo = st.Get("upd.repo");
            if (repo.Length > 0)
                try
                {
                    string json = Util.DownloadString("https://raw.githubusercontent.com/" + repo + "/main/bausteine.json");
                    List<string> bad = new List<string>();
                    CatalogData.Parse(json, bad);   // unlesbar oder zu neu: nicht übernehmen
                    CatalogData old = Data;
                    if (!File.Exists(LoadedFile) || File.ReadAllText(LoadedFile, Encoding.UTF8) != json)
                    {
                        Directory.CreateDirectory(Settings.Dir);
                        File.WriteAllText(LoadedFile, json, new UTF8Encoding(false));
                        Reset();
                        foreach (CatalogEntry e in Data.Parts.Values)
                        {
                            CatalogEntry o = old.Part(e.Key);
                            if (o == null) continue;
                            if (o.Repo != e.Repo) log("Bausteinliste: " + e.Name + " kommt jetzt von " + e.Repo + " (bisher " + o.Repo + ").");
                            if (o.Pin != e.Pin) log("Bausteinliste: " + e.Name + (e.Pin.Length > 0 ? " bleibt vorerst auf Fassung " + e.Pin + "." : " folgt wieder der neuesten Fassung."));
                            foreach (string a in e.Avoid.Except(o.Avoid)) log("Bausteinliste: " + e.Name + " " + a + " wird nicht mehr verwendet." + (e.Note.Length > 0 ? " " + e.Note : ""));
                        }
                    }
                }
                catch (Exception ex) { log("Bausteinliste nicht geladen (" + ex.Message + ") – es gilt die vorhandene."); }
            CatalogData now = Data;
            foreach (string p in Problems) log("⚠ Bausteinliste: " + p);
        }

        public static string Describe()
        {
            StringBuilder sb = new StringBuilder();
            CatalogData d = Data;
            sb.AppendLine("Woher die Bausteine kommen" + (d.Date.Length > 0 ? " (Stand der Liste: " + d.Date + ")" : " (eingebaute Liste)"));
            sb.AppendLine();
            foreach (CatalogEntry e in d.Parts.Values)
            {
                sb.AppendLine(e.Name);
                sb.AppendLine("  Quelle:  github.com/" + e.Repo);
                sb.AppendLine("  Fassung: " + (e.Pin.Length > 0 ? "fest auf " + e.Pin : "neueste") + (e.Avoid.Count > 0 ? ", ausgelassen: " + string.Join(", ", e.Avoid.ToArray()) : ""));
                if (e.Note.Length > 0) sb.AppendLine("  Hinweis: " + e.Note);
            }
            sb.AppendLine();
            sb.AppendLine("Eigene Angaben: " + (File.Exists(OwnFile) ? OwnFile : "keine"));
            foreach (string p in Problems) sb.AppendLine("⚠ " + p);
            return sb.ToString();
        }

        // Eigene Quelle oder feste Fassung setzen; beides leer = wieder wie in der Liste
        public static void SetOwn(string key, string repo, string pin)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            IDictionary<string, object> root = null;
            try { if (File.Exists(OwnFile)) root = js.DeserializeObject(File.ReadAllText(OwnFile, Encoding.UTF8)) as IDictionary<string, object>; } catch { }
            if (root == null) root = new Dictionary<string, object>();
            root["format"] = CatalogData.Format;
            object po;
            IDictionary<string, object> parts = root.TryGetValue("bausteine", out po) ? po as IDictionary<string, object> : null;
            if (parts == null) root["bausteine"] = parts = new Dictionary<string, object>();
            if (repo.Length == 0 && pin.Length == 0) parts.Remove(key);
            else
            {
                Dictionary<string, object> e = new Dictionary<string, object>();
                if (repo.Length > 0) e["quelle"] = repo;
                if (pin.Length > 0) e["fassung"] = pin;
                parts[key] = e;
            }
            string json = js.Serialize(root);
            List<string> bad = new List<string>();
            CatalogData.Parse(json, bad);
            if (bad.Count > 0) throw new Exception(string.Join("; ", bad.ToArray()));
            Directory.CreateDirectory(Settings.Dir);
            File.WriteAllText(OwnFile, json, new UTF8Encoding(false));
            Reset();
        }

        public static bool IsOwn(string key)
        {
            try { return File.Exists(OwnFile) && CatalogData.Parse(File.ReadAllText(OwnFile, Encoding.UTF8), new List<string>()).Part(key) != null; } catch { return false; }
        }
    }
}
