// MFG Unlock Manager – zweite Ablage neben GitHub: reine Regeln (ohne Windows prüfbar)
//
// Eine Ablage ist ein Ordner (NAS) oder eine Webadresse mit „ablage.json“: dieselben Angaben wie GitHubs Release-Liste,
// dazu je Datei eine SHA-256-Prüfsumme. Adressen darin sind vollständig oder relativ zur ablage.json.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MFGUnlockManager
{
    static class MirrorRule
    {
        public const string Index = "ablage.json";
        public static JavaScriptSerializer Js() { JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = int.MaxValue; return j; }
        public static string Str(IDictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }

        // Was eine GitHub-Adresse von uns will: „liste“, „neueste“, „tag:x“, „bausteine“, „datei:tag/name“; null = nicht unser Repo oder nicht in der Ablage
        public static string Wants(string url, string repo)
        {
            if (string.IsNullOrEmpty(repo)) return null;
            string r = Regex.Escape(repo);
            Match m = Regex.Match(url, @"^https://api\.github\.com/repos/" + r + @"/releases(/latest|/tags/([^/?]+)|\?[^/]*)?$", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[2].Success ? "tag:" + Uri.UnescapeDataString(m.Groups[2].Value) : m.Groups[1].Value == "/latest" ? "neueste" : "liste";
            if (Regex.IsMatch(url, @"^https://raw\.githubusercontent\.com/" + r + @"/main/bausteine\.json$", RegexOptions.IgnoreCase)) return "bausteine";
            m = Regex.Match(url, @"^https://github\.com/" + r + @"/releases/download/([^/]+)/([^/?]+)$", RegexOptions.IgnoreCase);
            return m.Success ? "datei:" + Uri.UnescapeDataString(m.Groups[1].Value) + "/" + Uri.UnescapeDataString(m.Groups[2].Value) : null;
        }

        // Releases, die sich gegenseitig ablösen: v3.70 → „v“, mfg-reshade-v6.9.1-r8 → „mfg-reshade“, feeder-v2.0.0-r5 → „feeder“
        public static string Family(string tag)
        {
            Match m = Regex.Match(tag ?? "", @"^(.*?)-?v?\d");
            return !m.Success ? tag ?? "" : m.Groups[1].Value.Length == 0 ? "v" : Regex.Replace(m.Groups[1].Value, @"-r$", "");
        }

        public static List<IDictionary<string, object>> Releases(object list)
        {
            return (list as IEnumerable ?? new object[0]).OfType<IDictionary<string, object>>().Where(r => Str(r, "tag_name").Length > 0).ToList();
        }
        public static List<IDictionary<string, object>> Assets(IDictionary<string, object> rel) { object a; return rel.TryGetValue("assets", out a) && a is IEnumerable ? ((IEnumerable)a).OfType<IDictionary<string, object>>().ToList() : new List<IDictionary<string, object>>(); }

        static DateTime Time(string s) { DateTime t; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue; }

        // Neuester bekannter Stand je Familie, als „v=2026-12-31T…;feeder=…“
        public static string Seen(string old, IEnumerable<IDictionary<string, object>> rels)
        {
            Dictionary<string, string> d = Split(old);
            foreach (IDictionary<string, object> r in rels)
            {
                string f = Family(Str(r, "tag_name")), t = Str(r, "published_at"), was;
                if (f.IndexOfAny(new[] { ';', '=' }) < 0 && t.Length > 0 && (!d.TryGetValue(f, out was) || Time(t) > Time(was))) d[f] = t;
            }
            return string.Join(";", d.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value).ToArray());
        }
        static Dictionary<string, string> Split(string s)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string p in (s ?? "").Split(';')) { int i = p.IndexOf('='); if (i > 0) d[p.Substring(0, i)] = p.Substring(i + 1); }
            return d;
        }

        // Eine veraltete Ablage darf nichts zurückdrehen: Familien, von denen schon Neueres bekannt ist, fallen weg
        public static List<IDictionary<string, object>> Fresh(List<IDictionary<string, object>> rels, string seen)
        {
            Dictionary<string, string> d = Split(seen);
            HashSet<string> stale = new HashSet<string>();
            foreach (IGrouping<string, IDictionary<string, object>> g in rels.GroupBy(r => Family(Str(r, "tag_name"))))
            {
                string was;
                if (d.TryGetValue(g.Key, out was) && g.Max(r => Time(Str(r, "published_at"))) < Time(was)) stale.Add(g.Key);
            }
            return rels.Where(r => !stale.Contains(Family(Str(r, "tag_name")))).ToList();
        }

        // Antwort im selben Format wie GitHub, null = hat die Ablage nicht. basis endet auf / oder \
        public static string Answer(string json, string wants, string basis, string seen)
        {
            IDictionary<string, object> idx = Js().DeserializeObject(json) as IDictionary<string, object>;
            if (idx == null || Str(idx, "format") != "1") throw new Exception("Die " + Index + " der zweiten Ablage ist unlesbar oder von einer neueren Tool-Version.");
            if (wants == "bausteine") { string b = Str(idx, "bausteine"); return b.Length > 0 ? b : null; }
            object raw; idx.TryGetValue("releases", out raw);
            List<IDictionary<string, object>> rels = Fresh(Releases(raw).OrderByDescending(r => Time(Str(r, "published_at"))).ToList(), seen);
            foreach (IDictionary<string, object> r in rels)
                foreach (IDictionary<string, object> a in Assets(r))
                {
                    string u = Str(a, "browser_download_url");
                    if (!Regex.IsMatch(u, @"^https?://", RegexOptions.IgnoreCase)) a["browser_download_url"] = Full(basis, u);
                    if (!Regex.IsMatch(Str(a, "digest"), "^sha256:[0-9a-f]{64}$")) a["digest"] = "sha256:fehlt";   // ohne Prüfsumme wird nichts übernommen
                }
            if (wants == "liste") return rels.Count == 0 ? null : Js().Serialize(rels);
            IDictionary<string, object> one = wants == "neueste" ? rels.FirstOrDefault(r => Family(Str(r, "tag_name")) == "v" && Str(r, "prerelease") != "True")
                : wants.StartsWith("tag:") ? rels.FirstOrDefault(r => Str(r, "tag_name") == wants.Substring(4)) : null;
            return one == null ? null : Js().Serialize(one);
        }

        static string Full(string basis, string rel)
        {
            if (rel.Length == 0 || rel.Contains("..") || rel.Contains(":") || rel[0] == '/' || rel[0] == '\\') throw new Exception("Ungültige Adresse in der zweiten Ablage: " + rel);
            return Regex.IsMatch(basis, @"^https?://", RegexOptions.IgnoreCase) ? basis + string.Join("/", rel.Split('/').Select(x => Uri.EscapeDataString(x)).ToArray()) : basis + rel.Replace('/', '\\');
        }

        // Eingabe des Nutzers → Adresse des Ordners mit der ablage.json. Forgejo/Codeberg: Projektseite genügt, die Liste liegt im Zweig „ablage“
        public static string Address(string v)
        {
            v = (v ?? "").Trim();
            if (v.Length == 0) return "";
            Match m = Regex.Match(v, @"^(https?://[^/\s]+)/([\w.-]+)/([\w.-]+?)(\.git)?/?$");
            if (v.EndsWith("/" + Index, StringComparison.OrdinalIgnoreCase)) return v.Substring(0, v.Length - Index.Length);
            if (m.Success && !v.EndsWith("/")) return m.Groups[1].Value + "/" + m.Groups[2].Value + "/" + m.Groups[3].Value + "/raw/branch/ablage/";
            if (!Regex.IsMatch(v, @"^https?://[^/\s]+(/\S*)?$")) throw new Exception("Bitte eine Webadresse eingeben, z. B. https://codeberg.org/name/MFG-Unlock-Manager.");
            return v.EndsWith("/") ? v : v + "/";
        }

        // Welche Releases in die Ablage gehören: je Familie das neueste
        public static List<IDictionary<string, object>> Keep(List<IDictionary<string, object>> rels)
        {
            return rels.Where(r => Str(r, "draft") != "True" && Assets(r).Count > 0).GroupBy(r => Family(Str(r, "tag_name"))).Select(g => g.OrderByDescending(r => Time(Str(r, "published_at"))).First()).ToList();
        }
    }
}
