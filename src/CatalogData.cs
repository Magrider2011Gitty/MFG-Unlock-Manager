// MFG Unlock Manager – Bausteinliste (bausteine.json): Aufbau, Prüfung und Zusammenführen, ohne Dateizugriff (siehe tests\Tests.cs)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    class CatalogEntry
    {
        public string Key = "", Name = "", Repo = "", Pin = "", Note = "";
        public List<string> Avoid = new List<string>();
        public CatalogEntry Copy() { CatalogEntry c = (CatalogEntry)MemberwiseClone(); c.Avoid = Avoid.ToList(); return c; }
    }

    // Shader-Speicher eines Spiels: Ordner (mit %APPDATA% usw.) und Dateimuster
    class ShaderRule { public string Exe = "", Folder = "", Files = ""; }

    class CatalogData
    {
        public const int Format = 1;
        public string Date = "";
        public Dictionary<string, CatalogEntry> Parts = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
        public List<ShaderRule> Shaders = new List<ShaderRule>();

        // Eingebaut: gilt, solange noch keine Liste geladen wurde
        public static CatalogData BuiltIn()
        {
            CatalogData d = new CatalogData();
            Action<string, string, string> add = (k, n, r) => d.Parts[k] = new CatalogEntry { Key = k, Name = n, Repo = r };
            add("mfg", "MFG-Addon", "mavismmg/MFGAdaUnlock-RenoDx");
            add("optiscaler", "OptiScaler", "optiscaler/OptiScaler");
            add("opti-nightly", "OptiScaler (Nightly)", "optiscaler/OptiScaler-nightly");
            add("feeder", "DLSS5-Feeder", "jlrouzies-fr/DLSS5-Feeder");
            add("bridge", "DLSS5-Bridge", "NIGos/dlss5-bridge");
            add("renodx", "RenoDX DLSS5", "RankFTW/rhi-repo");
            add("dgvoodoo", "dgVoodoo2", "dege-diosg/dgVoodoo2");
            add("lumenite", "LumeniteFX", "umar-afzaal/LumeniteFX");
            add("anr", "ANR (Apex Compute)", "apex-compute/ANR");
            add("presentmon", "PresentMon", "GameTechDev/PresentMon");
            d.Shaders.Add(new ShaderRule { Exe = "RDR.exe", Folder = @"%APPDATA%\Red Dead Redemption\cache", Files = "*.cache" });
            return d;
        }

        public static bool ValidRepo(string s) { return Regex.IsMatch(s ?? "", @"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9._-]{1,100}$") && !s.Contains(".."); }
        static bool ValidTag(string s) { return Regex.IsMatch(s ?? "", @"^[A-Za-z0-9._+-]{1,80}$"); }

        // Aus der Liste wird später gelöscht: nur Ordner im eigenen Benutzerprofil und nur Muster, die nach Zwischenspeicher aussehen
        public static bool ValidShader(ShaderRule r)
        {
            return Regex.IsMatch(r.Exe, @"^[^\\/:*?""<>|]+\.exe$", RegexOptions.IgnoreCase)
                && Regex.IsMatch(r.Folder, @"^%(APPDATA|LOCALAPPDATA)%(\\[^\\/:*?""<>|%]+)+$", RegexOptions.IgnoreCase) && !r.Folder.Contains("..")
                && Regex.IsMatch(r.Files, @"^\*\.[A-Za-z0-9]*cache$", RegexOptions.IgnoreCase);
        }

        static string Str(IDictionary<string, object> d, string k) { object o; return d.TryGetValue(k, out o) && o is string ? ((string)o).Trim() : ""; }

        // Wirft bei unlesbarem Text oder zu neuem Aufbau; einzelne ungültige Angaben werden nur ausgelassen
        public static CatalogData Parse(string json, List<string> problems)
        {
            IDictionary<string, object> root = new JavaScriptSerializer().DeserializeObject(json ?? "") as IDictionary<string, object>;
            if (root == null) throw new Exception("keine gültige Liste");
            object f;
            if (root.TryGetValue("format", out f) && f is int && (int)f > Format) throw new Exception("Aufbau " + f + " – dafür braucht es eine neuere Version des Tools");
            CatalogData d = new CatalogData();
            d.Date = Str(root, "stand");
            object po;
            IDictionary<string, object> parts = root.TryGetValue("bausteine", out po) ? po as IDictionary<string, object> : null;
            if (parts != null)
                foreach (KeyValuePair<string, object> kv in parts)
                {
                    IDictionary<string, object> v = kv.Value as IDictionary<string, object>;
                    if (v == null) continue;
                    CatalogEntry e = new CatalogEntry { Key = kv.Key, Name = Str(v, "name"), Repo = Str(v, "quelle"), Pin = Str(v, "fassung"), Note = Str(v, "hinweis") };
                    if (e.Repo.Length > 0 && !ValidRepo(e.Repo)) { problems.Add(kv.Key + ": Quelle „" + e.Repo + "“ ist keine GitHub-Angabe (Besitzer/Projekt)"); e.Repo = ""; }
                    if (e.Pin.Length > 0 && !ValidTag(e.Pin)) { problems.Add(kv.Key + ": Fassung „" + e.Pin + "“ ist ungültig"); e.Pin = ""; }
                    object ao;
                    if (v.TryGetValue("meiden", out ao) && ao is IEnumerable && !(ao is string))
                        foreach (object x in (IEnumerable)ao) if (ValidTag(x as string)) e.Avoid.Add((string)x);
                    d.Parts[kv.Key] = e;
                }
            object so;
            if (root.TryGetValue("shaderspeicher", out so) && so is IEnumerable && !(so is string))
                foreach (object x in (IEnumerable)so)
                {
                    IDictionary<string, object> v = x as IDictionary<string, object>;
                    if (v == null) continue;
                    ShaderRule r = new ShaderRule { Exe = Str(v, "exe"), Folder = Str(v, "ordner").TrimEnd('\\'), Files = Str(v, "dateien") };
                    if (ValidShader(r)) d.Shaders.Add(r); else problems.Add("Shader-Speicher „" + r.Folder + "“ ausgelassen (nicht erlaubt)");
                }
            return d;
        }

        // Angaben aus „over“ gehen vor; was dort fehlt, bleibt
        public CatalogData With(CatalogData over)
        {
            CatalogData r = new CatalogData();
            r.Date = over.Date.Length > 0 ? over.Date : Date;
            foreach (KeyValuePair<string, CatalogEntry> kv in Parts) r.Parts[kv.Key] = kv.Value.Copy();
            foreach (KeyValuePair<string, CatalogEntry> kv in over.Parts)
            {
                CatalogEntry e;
                if (!r.Parts.TryGetValue(kv.Key, out e)) { r.Parts[kv.Key] = kv.Value.Copy(); continue; }
                if (kv.Value.Repo.Length > 0) e.Repo = kv.Value.Repo;
                if (kv.Value.Name.Length > 0) e.Name = kv.Value.Name;
                e.Pin = kv.Value.Pin; e.Note = kv.Value.Note; e.Avoid = kv.Value.Avoid.ToList();
            }
            r.Shaders = Shaders.Where(a => !over.Shaders.Any(b => b.Exe.Equals(a.Exe, StringComparison.OrdinalIgnoreCase))).Concat(over.Shaders).ToList();
            return r;
        }

        public CatalogEntry Part(string key) { CatalogEntry e; return Parts.TryGetValue(key, out e) ? e : null; }
        public CatalogEntry ByRepo(string repo) { return Parts.Values.FirstOrDefault(e => e.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase)); }
        public bool Avoided(string repo, string tag) { return Parts.Values.Any(e => e.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase) && e.Avoid.Contains(tag, StringComparer.OrdinalIgnoreCase)); }

        // Welche Fassung nehmen? tags: neueste zuerst. null = keine passende
        public static string Choose(IEnumerable<string> tags, CatalogEntry e)
        {
            if (e == null) return tags.FirstOrDefault();
            if (e.Pin.Length > 0) return tags.FirstOrDefault(t => t.Equals(e.Pin, StringComparison.OrdinalIgnoreCase));
            return tags.FirstOrDefault(t => !e.Avoid.Contains(t, StringComparer.OrdinalIgnoreCase));
        }
    }
}
