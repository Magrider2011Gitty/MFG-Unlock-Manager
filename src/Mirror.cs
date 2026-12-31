// MFG Unlock Manager – zweite Ablage neben GitHub
//
// Antwortet GitHub nicht oder gibt es unser Projekt dort nicht mehr, kommen Tool, eigene Bausteine und Bausteinliste
// von einem zweiten Anbieter oder vom NAS (Ordner „ablage“ in der Sicherung). GitHub hat immer Vorrang.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Mirror
    {
        static Settings st;
        static Action<string> log = delegate { };
        static DateTime down = DateTime.MinValue;   // GitHub war zuletzt nicht erreichbar
        static string told = "";
        static readonly object gate = new object();
        internal static string TestBlock = "";       // nur für die Prüfung: so tun, als gäbe es diesen Server nicht

        public static void Init(Settings s, Action<string> l) { st = s; log = l; }
        static string Repo { get { return st == null ? "" : st.Get("upd.repo"); } }
        public static string Url { get { return st == null ? "" : st.Get("mirror.url"); } }
        public static bool NasOn { get { return st != null && Safe.On(st) && st.Get("mirror.nas") != "0"; } }
        public static string NasDir { get { return Path.Combine(Safe.Base(st), "ablage"); } }

        static IEnumerable<string[]> Places()
        {
            if (Url.Length > 0) yield return new[] { Url, "zweiter Anbieter (" + new Uri(Url).Host + ")" };
            // Zum Lesen reicht der Ordner, auch wenn das Mitführen abgeschaltet ist
            if (st != null && Safe.On(st)) yield return new[] { NasDir + "\\", "Ablage auf dem NAS" };
        }

        static bool Web(string p) { return p.StartsWith("http", StringComparison.OrdinalIgnoreCase); }
        static string ReadIndex(string basis) { return Web(basis) ? Util.RawString(basis + MirrorRule.Index) : File.ReadAllText(basis + MirrorRule.Index, Encoding.UTF8); }

        // Fehler, bei denen GitHub nicht zuständig ist: nicht erreichbar, Projekt weg, Serverfehler, Abfragegrenze
        static bool Gone(Exception ex)
        {
            WebException w = ex as WebException;
            if (w == null) return false;
            HttpWebResponse r = w.Response as HttpWebResponse;
            if (r == null) return true;
            int c = (int)r.StatusCode;
            return c == 404 || c == 410 || c == 451 || c == 403 || c == 429 || c >= 500;
        }

        public static string String(string url, Func<string, string> load)
        {
            string wants = MirrorRule.Wants(url, Repo);
            if (wants == null) { Check(url); return load(url); }
            Exception first = null;
            if (DateTime.Now - down > TimeSpan.FromMinutes(5))
                try
                {
                    Check(url);
                    string s = load(url);
                    if (wants == "liste") Remember(s);
                    return s;
                }
                catch (Exception ex)
                {
                    if (!Gone(ex) || !Places().Any()) throw;
                    first = ex;
                    if (((WebException)ex).Response == null) down = DateTime.Now;
                }
            foreach (string[] p in Places())
                try
                {
                    string a = MirrorRule.Answer(ReadIndex(p[0]), wants, p[0], st.Get("mirror.seen"));
                    if (a == null) continue;
                    if (told != p[0]) { told = p[0]; log("ℹ GitHub antwortet nicht – nehme " + p[1] + "."); }
                    return a;
                }
                catch (Exception ex) { log("Zweite Ablage: " + p[1] + " nicht nutzbar (" + ex.Message + ")."); }
            throw first ?? new Exception("GitHub ist nicht erreichbar, und die zweite Ablage hat dazu nichts Neueres.");
        }

        public static void File_(string url, string tmp, Action<string, string> load)
        {
            if (!Web(url)) { File.Copy(url, tmp, true); return; }
            string wants = MirrorRule.Wants(url, Repo);
            try { Check(url); load(url, tmp); return; }
            catch (Exception ex)
            {
                if (wants == null || !wants.StartsWith("datei:") || !Gone(ex) || !Places().Any()) throw;
                string tag = wants.Substring(6, wants.IndexOf('/') - 6), name = wants.Substring(wants.IndexOf('/') + 1);
                foreach (string[] p in Places())
                    try
                    {
                        string rel = MirrorRule.Answer(ReadIndex(p[0]), "tag:" + tag, p[0], "");
                        IDictionary<string, object> a = rel == null ? null : MirrorRule.Assets(MirrorRule.Js().DeserializeObject(rel) as IDictionary<string, object>).FirstOrDefault(x => MirrorRule.Str(x, "name") == name);
                        if (a == null) continue;
                        string src = MirrorRule.Str(a, "browser_download_url");
                        if (Web(src)) load(src, tmp); else File.Copy(src, tmp, true);
                        if ("sha256:" + Components.Sha256(tmp) != MirrorRule.Str(a, "digest")) { File.Delete(tmp); throw new Exception("Prüfsumme stimmt nicht: " + name); }
                        log("ℹ " + name + " kommt aus: " + p[1] + ".");
                        return;
                    }
                    catch (Exception e2) { log("Zweite Ablage: " + p[1] + " nicht nutzbar (" + e2.Message + ")."); }
                throw;
            }
        }

        static void Check(string url) { if (TestBlock.Length > 0 && url.Contains(TestBlock)) throw new WebException("Der Remotename konnte nicht aufgelöst werden: '" + new Uri(url).Host + "'", WebExceptionStatus.NameResolutionFailure); }
        internal static void TestReset() { down = DateTime.MinValue; told = ""; }

        static void Remember(string json)
        {
            try
            {
                string now = MirrorRule.Seen(st.Get("mirror.seen"), MirrorRule.Releases(MirrorRule.Js().DeserializeObject(json)));
                if (now != st.Get("mirror.seen")) { st.Set("mirror.seen", now); st.Save(); }
            }
            catch { }
        }

        // ------------------------------------------------------------ Ablage auf dem NAS füllen
        public static int Fill(Action<string> say)
        {
            if (!NasOn || Repo.Length == 0) return 0;
            lock (gate)
            {
                string dir = NasDir, idx = Path.Combine(dir, MirrorRule.Index);
                if (!Directory.Exists(Safe.Base(st))) throw new Exception("„" + Safe.Base(st) + "“ ist nicht erreichbar.");
                string api = "https://api.github.com/repos/" + Repo + "/releases?per_page=100", raw = "https://raw.githubusercontent.com/" + Repo + "/main/bausteine.json";
                Check(api);
                string json = Util.RawString(api);   // immer von GitHub selbst, nie aus einer Ablage
                Remember(json);
                List<IDictionary<string, object>> keep = MirrorRule.Keep(MirrorRule.Releases(MirrorRule.Js().DeserializeObject(json)));
                Directory.CreateDirectory(dir);
                int n = 0;
                List<object> outRel = new List<object>();
                foreach (IDictionary<string, object> r in keep)
                {
                    string tag = MirrorRule.Str(r, "tag_name");
                    if (!Regex.IsMatch(tag, @"^[\w.-]+$") || tag.StartsWith(".")) continue;
                    List<object> outA = new List<object>();
                    foreach (IDictionary<string, object> a in MirrorRule.Assets(r))
                    {
                        string name = MirrorRule.Str(a, "name"), dig = MirrorRule.Str(a, "digest"), rel = tag + "/" + name, dest = Path.Combine(dir, tag, name);
                        if (!Regex.IsMatch(name, @"^[\w.+ -]+$") || name.StartsWith(".") || !Regex.IsMatch(dig, "^sha256:[0-9a-f]{64}$")) continue;
                        long size; long.TryParse(MirrorRule.Str(a, "size"), out size);
                        if (!File.Exists(dest) || new FileInfo(dest).Length != size)
                        {
                            string part = dest + ".part";
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            Util.RawFile(MirrorRule.Str(a, "browser_download_url"), part);
                            if ("sha256:" + Components.Sha256(part) != dig) { File.Delete(part); throw new Exception("Prüfsumme stimmt nicht: " + name); }
                            if (File.Exists(dest)) File.Delete(dest);
                            File.Move(part, dest); n++;
                        }
                        Dictionary<string, object> o = new Dictionary<string, object>();
                        o["name"] = name; o["size"] = size; o["digest"] = dig; o["browser_download_url"] = rel;
                        outA.Add(o);
                    }
                    Dictionary<string, object> q = new Dictionary<string, object>();
                    q["tag_name"] = tag; q["published_at"] = MirrorRule.Str(r, "published_at"); q["prerelease"] = MirrorRule.Str(r, "prerelease") == "True"; q["draft"] = false; q["assets"] = outA;
                    outRel.Add(q);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["format"] = 1; root["quelle"] = Repo; root["releases"] = outRel;
                try { root["bausteine"] = Util.RawString(raw); } catch { }
                string text = MirrorRule.Js().Serialize(root);
                if (!File.Exists(idx) || File.ReadAllText(idx, Encoding.UTF8) != text)
                {
                    File.WriteAllText(idx + ".part", text, new UTF8Encoding(false));
                    if (File.Exists(idx)) File.Replace(idx + ".part", idx, null); else File.Move(idx + ".part", idx);
                }
                // Abgelöste Fassungen räumt nur weg, wer sie selbst angelegt hat: Ordner mit dem Namen eines unserer Releases
                HashSet<string> tags = new HashSet<string>(MirrorRule.Releases(MirrorRule.Js().DeserializeObject(json)).Select(r => MirrorRule.Str(r, "tag_name")).Except(outRel.Cast<Dictionary<string, object>>().Select(q => (string)q["tag_name"])));
                foreach (string d in Directory.GetDirectories(dir)) if (tags.Contains(Path.GetFileName(d))) try { Directory.Delete(d, true); } catch { }
                if (n > 0) say("✓ Ablage auf dem NAS aktualisiert (" + n + " neue Dateien) → " + dir);
                return n;
            }
        }

        // ------------------------------------------------------------ Bericht
        public static string Report()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("GitHub hat immer Vorrang. Antwortet es nicht, geht das Tool die Ablagen der Reihe nach durch.");
            sb.AppendLine();
            try { Util.RawString("https://api.github.com/repos/" + Repo + "/releases/latest"); sb.AppendLine("✓ GitHub (" + Repo + ") antwortet."); }
            catch (Exception ex) { sb.AppendLine("✗ GitHub (" + Repo + "): " + ex.Message); }
            List<string[]> all = Places().ToList();
            foreach (string[] p in all)
            {
                sb.AppendLine();
                try
                {
                    string a = MirrorRule.Answer(ReadIndex(p[0]), "liste", p[0], "");
                    sb.AppendLine("✓ " + p[1] + ":");
                    List<string> old = MirrorRule.Releases(MirrorRule.Js().DeserializeObject(a ?? "[]")).Select(r => MirrorRule.Str(r, "tag_name")).ToList();
                    string f = MirrorRule.Answer(ReadIndex(p[0]), "liste", p[0], st.Get("mirror.seen"));
                    List<string> ok = MirrorRule.Releases(MirrorRule.Js().DeserializeObject(f ?? "[]")).Select(r => MirrorRule.Str(r, "tag_name")).ToList();
                    foreach (string t in old) sb.AppendLine("    " + t + (ok.Contains(t) ? "" : "   (veraltet, wird nicht verwendet)"));
                }
                catch (Exception ex) { sb.AppendLine("✗ " + p[1] + ": " + ex.Message); }
            }
            if (all.Count == 0) { sb.AppendLine(); sb.AppendLine("Noch keine zweite Ablage. Am einfachsten: oben auf „Sicherung“ klicken und einen Ordner auf dem NAS wählen – das Tool führt die Ablage dort dann selbst mit."); }
            sb.AppendLine();
            sb.AppendLine("Darin liegen das Tool und unsere eigenen Bausteine samt Quellcode. Fremde Bausteine (MFG-Addon, RenoDX, NVIDIA-Dateien) sichert „Sicherung“ mit.");
            return sb.ToString();
        }
    }
}
