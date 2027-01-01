// MFG Unlock Manager – Komponenten: immer die neuesten Versionen von MFG-Addon, OptiScaler und ReShade
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MFGUnlockManager
{
    class ReleaseAsset
    {
        public string Name, Url, Digest, Tag;
    }

    static class Components
    {
        // Quellen stehen in der Bausteinliste (Catalog.cs, bausteine.json)
        public static string AddonRepo { get { return Catalog.Repo("mfg"); } }
        public static string OptiRepo { get { return Catalog.Repo("optiscaler"); } }
        public static string OptiNightlyRepo { get { return Catalog.Repo("opti-nightly"); } }
        public static string OptiPage { get { return "https://github.com/" + OptiRepo + "/releases"; } }
        public const string OptiMetaKey = "meta:opti";
        public static string FeedRepo { get { return Catalog.Repo("feeder"); } }
        public static string BridgeRepo { get { return Catalog.Repo("bridge"); } }
        public const string FeedMetaKey = "meta:feed";
        public const string BridgeMetaKey = "meta:bridge";
        public const string FeedAddon = "dlss5-feed.addon64";
        public const string BridgeAddon = "dlss5-bridge.addon64";
        public const string BridgeLegacy = "dlss5-dx11-bridge.addon64";
        public static readonly string[] ProxyNames = { "dxgi.dll", "winmm.dll", "d3d12.dll", "version.dll", "dbghelp.dll", "wininet.dll", "winhttp.dll" };

        public static string Dir { get { return Path.Combine(Settings.Dir, "components"); } }

        // ================================================================ GitHub
        // pick: Priorität je Asset-Name (0 = ungeeignet), das höchste gewinnt
        // Neuestes Release (auch Vorabversionen), dessen Tag mit prefix beginnt und ein passendes Asset hat
        public static ReleaseAsset LatestTaggedAsset(string repo, string prefix, Func<string, int> pick)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            IEnumerable list = js.DeserializeObject(Util.DownloadString("https://api.github.com/repos/" + repo + "/releases?per_page=100")) as IEnumerable;
            if (list != null)
                foreach (object o in list)
                {
                    IDictionary<string, object> rel = o as IDictionary<string, object>;
                    if (rel == null || !Util.JsonStr(rel, "tag_name").StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (Catalog.Data.Avoided(repo, Util.JsonStr(rel, "tag_name"))) continue;   // zurückgezogene Fassung
                    object assets;
                    if (!rel.TryGetValue("assets", out assets) || !(assets is IEnumerable)) continue;
                    ReleaseAsset best = null;
                    int bestPrio = 0;
                    foreach (object ao in (IEnumerable)assets)
                    {
                        IDictionary<string, object> a = ao as IDictionary<string, object>;
                        if (a == null) continue;
                        string n = Util.JsonStr(a, "name");
                        int prio = pick(n);
                        if (prio <= bestPrio) continue;
                        bestPrio = prio;
                        best = new ReleaseAsset();
                        best.Name = n;
                        best.Url = Util.JsonStr(a, "browser_download_url");
                        best.Digest = Util.JsonStr(a, "digest");
                        best.Tag = Util.JsonStr(rel, "tag_name");
                    }
                    if (best != null) return best;
                }
            throw new Exception("Kein Release mit „" + prefix + "…“ in " + repo + " gefunden.");
        }

        // Das Original. Gibt es das Projekt nicht mehr (GitHub antwortet mit 404), unsere selbst gebaute Fassung.
        // Kein Netz oder zu viele Anfragen zählen nicht dazu: Dann bleibt alles, wie es ist.
        public static ReleaseAsset Reserve(Settings st, Action<string> log, string repo, Func<string, int> pick) { return Reserve(st, log, repo, "mfg-reserve-", pick); }
        public static ReleaseAsset Reserve(Settings st, Action<string> log, string repo, string prefix, Func<string, int> pick)
        {
            try { return LatestAsset(repo, 0, pick); }
            catch (System.Net.WebException ex)
            {
                System.Net.HttpWebResponse r = ex.Response as System.Net.HttpWebResponse;
                string own = st.Get("upd.repo");
                if (r == null || r.StatusCode != System.Net.HttpStatusCode.NotFound || own.Length == 0) throw;
                ReleaseAsset a = LatestTaggedAsset(own, prefix, pick);
                log("ℹ " + repo + " gibt es auf GitHub nicht mehr – nehme unsere eigene Fassung (" + a.Tag + ").");
                return a;
            }
        }

        public static ReleaseAsset LatestAsset(string repo, int mode, Func<string, int> pick)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            IDictionary<string, object> rel = null;
            bool nightly = mode == 2;
            CatalogEntry part = nightly ? null : Catalog.Data.ByRepo(repo);
            if (part != null && (part.Pin.Length > 0 || part.Avoid.Count > 0))
            {
                // Bausteinliste: feste Fassung oder zurückgezogene Fassungen
                IEnumerable all = js.DeserializeObject(Util.DownloadString("https://api.github.com/repos/" + repo + "/releases?per_page=100")) as IEnumerable;
                List<IDictionary<string, object>> rels = (all ?? new object[0]).OfType<IDictionary<string, object>>()
                    .Where(r => !JsonTrue(r, "draft") && (mode != 0 || part.Pin.Length > 0 || !JsonTrue(r, "prerelease"))).ToList();
                string choice = CatalogData.Choose(rels.Select(r => Util.JsonStr(r, "tag_name")), part);
                rel = rels.FirstOrDefault(r => Util.JsonStr(r, "tag_name") == choice);
                if (rel == null) throw new Exception("Die in der Bausteinliste festgelegte Fassung" + (part.Pin.Length > 0 ? " " + part.Pin : "") + " gibt es in " + repo + " nicht.");
            }
            else if (mode != 0)
            {
                object arr = js.DeserializeObject(Util.DownloadString("https://api.github.com/repos/" + repo + "/releases?per_page=5"));
                IEnumerable list = arr as IEnumerable;
                if (list != null)
                    foreach (object o in list) { rel = o as IDictionary<string, object>; if (rel != null) break; }
            }
            else
            {
                rel = js.Deserialize<Dictionary<string, object>>(Util.DownloadString("https://api.github.com/repos/" + repo + "/releases/latest"));
            }
            if (rel == null) throw new Exception("Kein Release gefunden (" + repo + ").");

            string tag = Util.JsonStr(rel, "tag_name");
            string published = Util.JsonStr(rel, "published_at");
            ReleaseAsset best = null;
            int bestPrio = 0;
            object assets;
            if (rel.TryGetValue("assets", out assets) && assets is IEnumerable)
            {
                foreach (object o in (IEnumerable)assets)
                {
                    IDictionary<string, object> a = o as IDictionary<string, object>;
                    if (a == null) continue;
                    string n = Util.JsonStr(a, "name");
                    int prio = pick(n);
                    if (prio <= bestPrio) continue;
                    bestPrio = prio;
                    best = new ReleaseAsset();
                    best.Name = n;
                    best.Url = Util.JsonStr(a, "browser_download_url");
                    best.Digest = Util.JsonStr(a, "digest");
                    if (nightly) published = Util.JsonStr(a, "updated_at").Length > 0 ? Util.JsonStr(a, "updated_at") : published;
                }
            }
            if (best == null) throw new Exception("Kein passendes Asset im Release " + tag + " (" + repo + ").");
            best.Tag = nightly ? "nightly " + (published.Length >= 16 ? published.Substring(0, 16).Replace('T', ' ') : published) : tag;
            return best;
        }

        static bool JsonTrue(IDictionary<string, object> d, string key) { object o; return d.TryGetValue(key, out o) && o is bool && (bool)o; }

        public static void Download(ReleaseAsset a, string dest, Action<string> log)
        {
            Util.DownloadFile(a.Url, dest);
            if (!string.IsNullOrEmpty(a.Digest) && a.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                string want = a.Digest.Substring(7).Trim().ToLowerInvariant();
                if (Sha256(dest) != want)
                {
                    File.Delete(dest);
                    throw new Exception("Prüfsumme (SHA-256) stimmt nicht – Download von " + a.Name + " verworfen.");
                }
                log("Prüfsumme OK: " + a.Name);
            }
        }

        // ================================================================ Prüfungen
        public static string Sha256(string file)
        {
            using (SHA256 s = SHA256.Create())
            using (FileStream fs = File.OpenRead(file))
                return BitConverter.ToString(s.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        public static bool SameFile(string a, string b)
        {
            try
            {
                if (!File.Exists(a) || !File.Exists(b)) return false;
                if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
                return Sha256(a) == Sha256(b);
            }
            catch { return false; }
        }

        public static bool IsPe32(string file)
        {
            try
            {
                byte[] b = File.ReadAllBytes(file);
                if (b.Length < 0x40 || b[0] != 'M' || b[1] != 'Z') return false;
                int pe = BitConverter.ToInt32(b, 0x3C);
                return pe > 0 && pe + 6 < b.Length && b[pe] == 'P' && b[pe + 1] == 'E' && BitConverter.ToUInt16(b, pe + 4) == 0x014c;
            }
            catch { return false; }
        }

        // Nur 64-Bit-Windows-DLLs dürfen Spieldateien ersetzen
        public static bool IsPe64(string file)
        {
            try
            {
                using (FileStream fs = File.OpenRead(file))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 0x40 || br.ReadUInt16() != 0x5A4D) return false;
                    fs.Position = 0x3C;
                    int off = br.ReadInt32();
                    if (off <= 0 || off > fs.Length - 6) return false;
                    fs.Position = off;
                    if (br.ReadUInt32() != 0x00004550) return false;
                    return br.ReadUInt16() == 0x8664;
                }
            }
            catch { return false; }
        }

        static string Product(string file)
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(file);
                return ((v.ProductName ?? "") + " " + (v.FileDescription ?? "")).Trim();
            }
            catch { return ""; }
        }
        public static bool IsReShadeFile(string f) { return File.Exists(f) && Product(f).IndexOf("ReShade", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static bool IsOptiFile(string f) { return File.Exists(f) && Product(f).IndexOf("OptiScaler", StringComparison.OrdinalIgnoreCase) >= 0; }

        public static List<string> ReShadeFiles(string exeDir)
        {
            List<string> r = new List<string>();
            if (exeDir == null) return r;
            foreach (string n in new[] { "dxgi.dll", "d3d12.dll", "d3d11.dll", "d3d10.dll", "d3d9.dll", "opengl32.dll", "dinput8.dll", "ReShade64.dll", "mfg-reshade32.dll", "mfg-reshade64.dll" })
            {
                string p = Path.Combine(exeDir, n);
                if (IsReShadeFile(p)) r.Add(p);
            }
            return r;
        }

        public static Version ParseVersion(string s)
        {
            Match m = Regex.Match(s ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!m.Success) return null;
            return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
        }

        // ================================================================ Entpacken (.zip nativ, .7z über 7-Zip oder Windows-tar)
        static string Find7z()
        {
            foreach (RegistryKey hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                try
                {
                    using (RegistryKey k = hive.OpenSubKey(@"SOFTWARE\7-Zip"))
                    {
                        if (k == null) continue;
                        foreach (string v in new[] { "Path64", "Path" })
                        {
                            object o = k.GetValue(v);
                            if (o != null && File.Exists(Path.Combine(o.ToString(), "7z.exe"))) return Path.Combine(o.ToString(), "7z.exe");
                        }
                    }
                }
                catch { }
            }
            foreach (string pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
            {
                string p = Path.Combine(pf, @"7-Zip\7z.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static void ResetDir(string d)
        {
            if (Directory.Exists(d)) Directory.Delete(d, true);
            Directory.CreateDirectory(d);
        }

        public static void Extract(string archive, string dest, Action<string> log)
        {
            ResetDir(dest);
            if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                try { ZipFile.ExtractToDirectory(archive, dest); return; }
                catch (Exception ex) { log("ZIP-Entpacken fehlgeschlagen (" + ex.Message + ") – versuche externe Entpacker …"); ResetDir(dest); }
            }
            List<string[]> tools = new List<string[]>();
            string sz = Find7z();
            if (sz != null) tools.Add(new[] { sz, "x \"" + archive + "\" -o\"" + dest + "\" -y", "7-Zip" });
            string tar = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
            if (File.Exists(tar)) tools.Add(new[] { tar, "-xf \"" + archive + "\" -C \"" + dest + "\"", "Windows tar" });
            foreach (string[] t in tools)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(t[0], t[1]);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } }
                        else if (p.ExitCode == 0 && Directory.EnumerateFileSystemEntries(dest).Any()) { log("Entpackt mit " + t[2] + "."); return; }
                    }
                }
                catch { }
                try { ResetDir(dest); } catch { }
            }
            throw new Exception("„" + Path.GetFileName(archive) + "“ konnte nicht entpackt werden. Bitte 7-Zip installieren (7-zip.org) – das in Windows 10 eingebaute tar kann keine .7z-Archive.");
        }

        static string FindFileDir(string root, string name, int depth)
        {
            if (File.Exists(Path.Combine(root, name))) return root;
            if (depth <= 0) return null;
            foreach (string d in Directory.GetDirectories(root))
            {
                string r = FindFileDir(d, name, depth - 1);
                if (r != null) return r;
            }
            return null;
        }

        // ================================================================ Updates holen
        // Rückgabe: true = neue Version geladen
        public static bool UpdateAddon(Settings st, string cacheDir, Action<string> log)
        {
            ReleaseAsset a = LatestAsset(AddonRepo, 0, n =>
                n.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase) ? 2 : n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            string dest = Path.Combine(cacheDir, Util.AddonName);
            if (st.Get("addon.tag") == a.Tag && File.Exists(st.Get("addon")))
            {
                log("MFG-Addon " + a.Tag + " ist aktuell.");
                return false;
            }
            string tmp = Path.Combine(Dir, "addon", a.Name);
            log("Lade MFG-Addon " + a.Tag + " …");
            Download(a, tmp, log);
            string candidate = tmp;
            if (tmp.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                candidate = tmp + ".addon64";
                if (!Util.ExtractEntry(tmp, n => n.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase), candidate))
                    throw new Exception("Keine .addon64-Datei im ZIP.");
            }
            if (!IsPe64(candidate)) throw new Exception("Heruntergeladenes Addon ist keine 64-Bit-Windows-DLL – verworfen.");
            Directory.CreateDirectory(cacheDir);
            File.Copy(candidate, dest, true);
            st.Set("addon", dest);
            st.Set("addon.tag", a.Tag);
            st.Save();
            log("✓ MFG-Addon " + a.Tag + " bereit.");
            return true;
        }

        public const string OptiOwnPrefix = "mfg-optiscaler-";

        // channel: 0 = Original, 1 = Nightly, 2 = selbst gebaut (gleicher Quellcode, Workflow „OptiScaler bauen“)
        public static bool UpdateOpti(Settings st, int channel, Action<string> log)
        {
            Func<string, int> pick = n =>
            {
                string l = n.ToLowerInvariant();
                bool arch = l.EndsWith(".7z") || l.EndsWith(".zip");
                if (!arch) return 0;
                if (l.Contains("int8") || l.Contains("source") || l.Contains("pdb") || l.Contains("debug")) return 1;
                return l.StartsWith("optiscaler") ? 3 : 2;
            };
            ReleaseAsset a = channel == 1 ? LatestAsset(OptiNightlyRepo, 2, pick)
                : channel == 2 ? LatestTaggedAsset(st.Get("upd.repo"), OptiOwnPrefix, pick)
                : Reserve(st, log, OptiRepo, OptiOwnPrefix, pick);
            if (a.Tag.StartsWith(OptiOwnPrefix)) a.Tag = "eigen " + a.Tag.Substring(OptiOwnPrefix.Length);
            string root = st.Get("opti.root");
            if (st.Get("opti.tag") == a.Tag && root.Length > 0 && File.Exists(Path.Combine(root, "OptiScaler.dll")))
            {
                log("OptiScaler " + a.Tag + " ist aktuell.");
                return false;
            }
            string archive = Path.Combine(Dir, "optiscaler", a.Name);
            log("Lade OptiScaler " + a.Tag + " (" + a.Name + ") …");
            Download(a, archive, log);
            string safe = Regex.Replace(a.Tag, @"[^\w\.\-]+", "_");
            string ext = Path.Combine(Dir, "optiscaler", safe);
            Extract(archive, ext, log);
            string pkg = FindFileDir(ext, "OptiScaler.dll", 3);
            if (pkg == null) throw new Exception("OptiScaler.dll im Archiv nicht gefunden.");
            if (!IsPe64(Path.Combine(pkg, "OptiScaler.dll"))) throw new Exception("OptiScaler.dll ist keine 64-Bit-Windows-DLL – verworfen.");
            try { File.Delete(archive); } catch { }
            // ältere entpackte Versionen aufräumen
            foreach (string d in Directory.GetDirectories(Path.Combine(Dir, "optiscaler")))
                if (!string.Equals(d, ext, StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(d, true); } catch { } }
            st.Set("opti.root", pkg);
            st.Set("opti.tag", a.Tag);
            st.Save();
            log("✓ OptiScaler " + a.Tag + " bereit.");
            return true;
        }

        public static bool UpdateReShade(Settings st, Action<string> log)
        {
            string html = Util.DownloadString(Util.ReShadePage);
            Match m = Regex.Match(html, @"downloads/(ReShade_Setup_([\d\.]+)_Addon\.exe)", RegexOptions.IgnoreCase);
            if (!m.Success) throw new Exception("Download-Link auf reshade.me nicht gefunden.");
            string ver = m.Groups[2].Value;
            string dir = Path.Combine(Dir, "reshade");
            string setup = Path.Combine(dir, m.Groups[1].Value);
            bool have = st.Get("rs.ver") == ver && File.Exists(setup);
            if (have && File.Exists(st.Get("rs.dll")) && File.Exists(st.Get("rs.dll32")))
            {
                log("ReShade " + ver + " ist aktuell.");
                return false;
            }
            if (!have)
            {
                log("Lade ReShade " + ver + " (mit Add-on-Support) …");
                Util.DownloadFile(Util.ReShadePage + "downloads/" + m.Groups[1].Value, setup);
            }
            string dll32 = Path.Combine(dir, ver, "ReShade32.dll");
            bool ok32 = false;
            try { ok32 = Util.ExtractEntry(setup, n => n.Equals("ReShade32.dll", StringComparison.OrdinalIgnoreCase), dll32); } catch { }

            // ReShade64.dll aus dem Setup holen (das Setup enthält ein ZIP-Archiv)
            string dll = Path.Combine(dir, ver, "ReShade64.dll");
            bool ok = false;
            try { ok = Util.ExtractEntry(setup, n => n.Equals("ReShade64.dll", StringComparison.OrdinalIgnoreCase), dll); } catch { }
            if (!ok)
            {
                try
                {
                    string tmp = Path.Combine(dir, ver + "_x");
                    Extract(setup, tmp, delegate { });
                    string found = FindFileDir(tmp, "ReShade64.dll", 3);
                    if (found != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dll));
                        File.Copy(Path.Combine(found, "ReShade64.dll"), dll, true);
                        ok = true;
                        if (!ok32 && File.Exists(Path.Combine(found, "ReShade32.dll"))) { File.Copy(Path.Combine(found, "ReShade32.dll"), dll32, true); ok32 = true; }
                    }
                    Directory.Delete(tmp, true);
                }
                catch { }
            }
            if (ok && !IsPe64(dll)) { File.Delete(dll); ok = false; }
            if (ok32 && !IsPe32(dll32)) { File.Delete(dll32); ok32 = false; }
            st.Set("rs.ver", ver);
            st.Set("rs.setup", setup);
            st.Set("rs.dll", ok ? dll : "");
            st.Set("rs.dll32", ok32 ? dll32 : "");
            st.Save();
            log("✓ ReShade " + ver + " bereit" + (ok ? "." : " (nur Setup – Spiele werden nicht automatisch aktualisiert)."));
            return true;
        }

        // ================================================================ OptiScaler pro Spiel
        public static string[] OptiMeta(Dictionary<string, string> manifest)
        {
            string v;
            return manifest.TryGetValue(OptiMetaKey, out v) ? v.Split('|') : null;
        }

        static string ChooseProxy(string exeDir, string wanted, out bool moveReShade, out string note)
        {
            moveReShade = false;
            note = null;
            if (!string.IsNullOrEmpty(wanted) && wanted != "Auto")
            {
                if (IsReShadeFile(Path.Combine(exeDir, wanted))) { moveReShade = true; note = "ReShade belegt " + wanted + " → wird zu ReShade64.dll umbenannt und über OptiScaler geladen (LoadReshade=true)."; }
                return wanted;
            }
            string dxgi = Path.Combine(exeDir, "dxgi.dll");
            if (!File.Exists(dxgi) || IsOptiFile(dxgi)) return "dxgi.dll";
            if (IsReShadeFile(dxgi)) { moveReShade = true; note = "ReShade belegt dxgi.dll → wird zu ReShade64.dll umbenannt und über OptiScaler geladen (LoadReshade=true)."; return "dxgi.dll"; }
            foreach (string n in ProxyNames)
                if (!File.Exists(Path.Combine(exeDir, n))) { note = "dxgi.dll gehört einer anderen Mod → OptiScaler wird als " + n + " installiert."; return n; }
            throw new Exception("Alle möglichen Dateinamen für OptiScaler sind belegt.");
        }

        public static bool SetIniKey(string ini, string key, string value)
        {
            if (!File.Exists(ini)) return false;
            string[] lines = File.ReadAllLines(ini);
            bool found = false;
            Regex rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=", RegexOptions.IgnoreCase);
            for (int i = 0; i < lines.Length; i++)
                if (rx.IsMatch(lines[i])) { lines[i] = key + "=" + value; found = true; }
            if (found) File.WriteAllLines(ini, lines, new UTF8Encoding(false));
            return found;
        }

        // plan != null → nur beschreiben, nichts ändern (Vorschau)
        public static void InstallOpti(GameEntry g, Settings st, string proxyWanted, Action<string> log, List<string> plan)
        {
            if (AltFg.Mode(Util.ReadManifest(g.ExeDir)) == "anr") throw new Exception("OptiScaler gehört hier zu ANR. Erst „Frame Generation ohne MFG-Addon“ › „Zurück zum vorherigen Stand“.");
            InstallOptiFrom(g, st.Get("opti.root"), st.Get("opti.tag"), proxyWanted, log, plan);
        }
        public static void InstallOptiFrom(GameEntry g, string pkg, string tag, string proxyWanted, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            if (plan == null && Bundle.Around(g, log, delegate { InstallOptiFrom(g, pkg, tag, proxyWanted, log, null); })) return;   // ReShade zieht dabei ggf. um
            if (pkg.Length == 0 || !File.Exists(Path.Combine(pkg, "OptiScaler.dll")))
                throw new Exception("OptiScaler ist noch nicht heruntergeladen – bei „Komponenten“ auf „Update“ klicken.");
            string exeDir = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            string[] meta = OptiMeta(man);
            if ((g.FeedTag.Length > 0 || g.FeedPresent) && !Bundle.NativeFiles(g))   // bei eigenem DLSS hält sich der Feeder heraus
                throw new Exception("In diesem Spiel ist der DLSS5-Feeder installiert – er funktioniert nicht mit normalem OptiScaler. Bitte zuerst den Feeder entfernen.");
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;

            bool wasMoved = meta != null && meta.Length > 2 && meta[2] == "1";
            bool move = false;
            string proxy, note = null;
            if (meta != null && meta.Length > 1) { proxy = meta[1]; say("OptiScaler aktualisieren: " + meta[0] + " → " + tag + " (bleibt " + proxy + ")"); }
            else
            {
                if (File.Exists(Path.Combine(exeDir, "OptiScaler.ini"))) say("Hinweis: Es gibt schon eine OptiScaler.ini (manuelle Installation?) – sie bleibt erhalten.");
                proxy = ChooseProxy(exeDir, proxyWanted, out move, out note);
                say("OptiScaler " + tag + " installieren als " + proxy);
            }
            if (note != null) say(note);

            if (move)
            {
                string rsSrc = Path.Combine(exeDir, proxy), rsDst = Path.Combine(exeDir, "ReShade64.dll");
                if (File.Exists(rsDst)) throw new Exception("ReShade64.dll existiert bereits neben der EXE – bitte manuell prüfen.");
                if (!dry) { File.Move(rsSrc, rsDst); MoveMark(man, rsSrc, rsDst); }
                say("ReShade: " + proxy + " → ReShade64.dll");
            }

            int copied = 0, backed = 0;
            foreach (string src in Directory.GetFiles(pkg, "*", SearchOption.AllDirectories))
            {
                string rel = src.Substring(pkg.Length).TrimStart('\\');
                string ext = Path.GetExtension(src).ToLowerInvariant();
                if (ext == ".bat" || ext == ".reg" || ext == ".sh" || ext == ".cmd") continue;
                bool isDll = rel.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase);
                bool isIni = rel.Equals("OptiScaler.ini", StringComparison.OrdinalIgnoreCase);
                string dest = isDll ? Path.Combine(exeDir, proxy) : Path.Combine(exeDir, rel);
                string rec;
                bool ours = man.TryGetValue(dest, out rec) && rec.StartsWith("opti|");
                if (isIni && File.Exists(dest)) continue; // deine OptiScaler-Einstellungen bleiben
                bool existed = File.Exists(dest) && !(move && isDll);
                if (existed && !ours && !File.Exists(dest + Util.BackupExt))
                {
                    if (!dry) File.Copy(dest, dest + Util.BackupExt);
                    backed++;
                    say("Backup der Spieldatei: " + rel);
                }
                if (!dry)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Copy(src, dest, true);
                    Profiles.Accept(dest);
                    man[dest] = ours ? rec : (existed ? "opti|replaced" : "opti|new");
                }
                copied++;
            }
            say(copied + " Dateien aus dem OptiScaler-Paket" + (backed > 0 ? ", " + backed + " Spieldatei(en) gesichert" : "") + ".");

            if (move || wasMoved)
            {
                if (dry) say("OptiScaler.ini: LoadReshade=true");
                else if (SetIniKey(Path.Combine(exeDir, "OptiScaler.ini"), "LoadReshade", "true")) log("OptiScaler.ini: LoadReshade=true");
                else log("⚠ LoadReshade nicht in OptiScaler.ini gefunden – im OptiScaler-Menü (Einfg) „Load ReShade“ aktivieren.");
            }
            if (dry) return;
            man[OptiMetaKey] = tag + "|" + proxy + "|" + (move || wasMoved ? "1" : "0");
            Util.WriteManifest(exeDir, man);
        }

        // Zieht ReShade um, zieht auch der Vermerk mit, dass es von uns ist – sonst ließe es sich später nicht entfernen
        static void MoveMark(Dictionary<string, string> man, string from, string to)
        {
            string v;
            if (!man.TryGetValue(from, out v) || !v.StartsWith("rsinst|")) return;
            man.Remove(from); man[to] = v;
        }

        public static void UninstallOpti(GameEntry g, Action<string> log)
        {
            Mods.Complete(g);
            if (Bundle.Around(g, log, delegate { UninstallOpti(g, log); })) return;
            string exeDir = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            string[] meta = OptiMeta(man);
            if (meta == null) throw new Exception("OptiScaler wurde nicht mit diesem Tool installiert – bitte mit „Remove OptiScaler.bat“ aus dem OptiScaler-Paket entfernen.");
            List<string> dirs = new List<string>();
            int removed = 0;
            foreach (KeyValuePair<string, string> kv in man.ToList())
            {
                if (!kv.Value.StartsWith("opti|")) continue;
                string f = kv.Key;
                if (File.Exists(f)) { File.Delete(f); removed++; }
                if (File.Exists(f + Util.BackupExt)) { File.Move(f + Util.BackupExt, f); log("Wiederhergestellt: " + f.Substring(exeDir.Length).TrimStart('\\')); }
                man.Remove(f);
                dirs.Add(Path.GetDirectoryName(f));
            }
            foreach (string lf in new[] { "OptiScaler.log", "fakenvapi.log" })
            {
                string p = Path.Combine(exeDir, lf);
                if (File.Exists(p)) try { File.Delete(p); } catch { }
            }
            foreach (string d in dirs.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length))
            {
                string cur = d;
                while (cur != null && cur.Length > exeDir.Length && cur.StartsWith(exeDir, StringComparison.OrdinalIgnoreCase))
                {
                    try { if (Directory.Exists(cur) && !Directory.EnumerateFileSystemEntries(cur).Any()) Directory.Delete(cur); else break; }
                    catch { break; }
                    cur = Path.GetDirectoryName(cur);
                }
            }
            if (meta.Length > 2 && meta[2] == "1")
            {
                string rs = Path.Combine(exeDir, "ReShade64.dll"), back = Path.Combine(exeDir, meta[1]);
                if (File.Exists(rs) && !File.Exists(back)) { File.Move(rs, back); MoveMark(man, rs, back); log("ReShade: ReShade64.dll → " + meta[1]); }
            }
            man.Remove(OptiMetaKey);
            AltFg.Forget(g, man, log);
            Util.WriteManifest(exeDir, man);
            log("OptiScaler entfernt (" + removed + " Dateien).");
        }

        // ================================================================ Ladereihenfolge ReShade ↔ OptiScaler
        public const string OrderMetaKey = "meta:optiorder";

        // OptiScaler läuft als Nebenläufer (z. B. winmm.dll), ReShade belegt dxgi.dll → OptiScaler kommt nicht an die
        // Swapchain, sein Menü (Einfg) erscheint nicht. Offizielle Lösung: OptiScaler = dxgi.dll, ReShade = ReShade64.dll, LoadReshade=true
        public static string OptiSideProxy(string exeDir)
        {
            if (exeDir == null) return null;
            foreach (string n in ProxyNames)
            {
                if (n == "dxgi.dll") continue;
                if (IsOptiFile(Path.Combine(exeDir, n))) return n;
            }
            return null;
        }

        public static bool OptiOrderProblem(string exeDir)
        {
            return exeDir != null && IsReShadeFile(Path.Combine(exeDir, "dxgi.dll")) && OptiSideProxy(exeDir) != null;
        }

        public static bool OrderFixed(string exeDir)
        {
            return exeDir != null && Util.ReadManifest(exeDir).ContainsKey(OrderMetaKey);
        }

        public static string ReadIniValue(string ini, string key)
        {
            if (!File.Exists(ini)) return null;
            Match m = Regex.Match(File.ReadAllText(ini), @"(?m)^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$");
            return m.Success ? m.Groups[1].Value : null;
        }

        public static void FixOptiOrder(GameEntry g, Action<string> log)
        {
            string d = g.ExeDir;
            string side = OptiSideProxy(d);
            if (side == null || !IsReShadeFile(Path.Combine(d, "dxgi.dll")))
                throw new Exception("Nichts zu reparieren: ReShade belegt nicht dxgi.dll oder OptiScaler ist bereits dxgi.dll.");
            string rs64 = Path.Combine(d, "ReShade64.dll");
            if (File.Exists(rs64)) throw new Exception("ReShade64.dll existiert bereits neben der EXE – bitte manuell prüfen.");
            string ini = Path.Combine(d, "OptiScaler.ini");
            string oldLr = ReadIniValue(ini, "LoadReshade");
            File.Move(Path.Combine(d, "dxgi.dll"), rs64);
            File.Move(Path.Combine(d, side), Path.Combine(d, "dxgi.dll"));
            log("ReShade: dxgi.dll → ReShade64.dll");
            log("OptiScaler: " + side + " → dxgi.dll");
            if (SetIniKey(ini, "LoadReshade", "true")) log("OptiScaler.ini: LoadReshade=true");
            else log("⚠ LoadReshade nicht in OptiScaler.ini gefunden – im OptiScaler-Menü (Einfg) „Load ReShade“ aktivieren.");
            Dictionary<string, string> man = Util.ReadManifest(d);
            man[OrderMetaKey] = side + "|" + (oldLr ?? "auto");
            Util.WriteManifest(d, man);
        }

        public static void UndoOptiOrder(GameEntry g, Action<string> log)
        {
            string d = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(d);
            string v;
            if (!man.TryGetValue(OrderMetaKey, out v)) throw new Exception("Keine Reparatur der Ladereihenfolge gefunden.");
            string[] p = v.Split('|');
            string side = p[0];
            if (File.Exists(Path.Combine(d, side))) throw new Exception(side + " existiert bereits – bitte manuell prüfen.");
            if (!IsOptiFile(Path.Combine(d, "dxgi.dll")) || !File.Exists(Path.Combine(d, "ReShade64.dll")))
                throw new Exception("dxgi.dll ist nicht mehr OptiScaler oder ReShade64.dll fehlt – bitte manuell prüfen.");
            File.Move(Path.Combine(d, "dxgi.dll"), Path.Combine(d, side));
            File.Move(Path.Combine(d, "ReShade64.dll"), Path.Combine(d, "dxgi.dll"));
            SetIniKey(Path.Combine(d, "OptiScaler.ini"), "LoadReshade", p.Length > 1 ? p[1] : "auto");
            man.Remove(OrderMetaKey);
            Util.WriteManifest(d, man);
            log("Ladereihenfolge zurückgesetzt: OptiScaler → " + side + ", ReShade → dxgi.dll");
        }

        // ================================================================ DLSS-5-Hotkey des OptiScaler-DLSS-NR-Forks
        public static int ParseVk(string v)
        {
            if (string.IsNullOrEmpty(v)) return 0;
            v = v.Trim();
            int n;
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && int.TryParse(v.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out n)) return n > 0 && n < 256 ? n : 0;
            if (int.TryParse(v, out n)) return n > 0 && n < 256 ? n : 0;
            return 0;
        }

        public static string KeyName(int vk)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            return ((System.Windows.Forms.Keys)vk).ToString();
        }

        // Nur bei Spielen ohne RenoDX (sonst würde F6 doppelt schalten)
        public static void SetNrToggleKey(GameEntry g, int vk, Action<string> log)
        {
            string ini = Path.Combine(g.ExeDir, "OptiScaler.ini");
            if (!SetIniKey(ini, "ToggleKey", "0x" + vk.ToString("X2")))
                throw new Exception("ToggleKey nicht in OptiScaler.ini gefunden – dieser OptiScaler-Build hat keinen DLSS-NR-Hotkey.");
            log("OptiScaler.ini: [DlssNr] ToggleKey=0x" + vk.ToString("X2") + " (" + KeyName(vk) + ") – wirkt ab dem nächsten Spielstart.");
        }

        // ================================================================ ReShade pro Spiel aktualisieren
        public static int UpdateReShadeInGame(GameEntry g, Settings st, Action<string> log)
        {
            string dll = st.Get(g.Is32 ? "rs.dll32" : "rs.dll");
            if (dll.Length == 0 || !File.Exists(dll)) return 0;
            Version nv = ParseVersion(st.Get("rs.ver"));
            int n = 0;
            Dictionary<string, string> rman = Util.ReadManifest(g.ExeDir);
            foreach (string f in ReShadeFiles(g.ExeDir))
            {
                if (Bundle.IsBundleFile(f)) continue;   // eigener Build – wird mit dem Tool aktualisiert
                Version cur = Util.GetVersion(f);
                if (nv != null && new Version(cur.Major, cur.Minor, cur.Build < 0 ? 0 : cur.Build) >= nv) continue;
                // Nur fremde Dateien sichern: eine von uns gelegte käme beim Entfernen sonst als „Original“ zurück
                string rrec;
                bool oursRs = rman.TryGetValue(f, out rrec) && rrec.StartsWith("rsinst|");
                if (!oursRs && !File.Exists(f + Util.BackupExt)) File.Copy(f, f + Util.BackupExt);
                File.Copy(dll, f, true);
                Profiles.Accept(f);
                log("ReShade aktualisiert: " + Path.GetFileName(f) + " " + Util.VerText(cur) + " → " + st.Get("rs.ver"));
                n++;
            }
            return n;
        }

        // ================================================================ DLSS5-Feeder / DLSS5-Bridge
        public static bool UpdateFeeder(Settings st, Action<string> log)
        {
            // Feeder veröffentlicht Betas – daher neuestes Release inkl. Vorabversionen.
            // „Eigener Build“: selbst gebauter Feeder aus dem Tool-Repo (Workflow „Feeder bauen“, Tag feeder-…)
            bool own = st.Get("feed.source") == "own" && st.Get("upd.repo").Length > 0;
            ReleaseAsset a = own
                ? LatestTaggedAsset(st.Get("upd.repo"), "feeder-", n => n.ToLowerInvariant().StartsWith("dlss5-feeder-own") && n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 3 : 0)
                : LatestAsset(FeedRepo, 1, n =>
                {
                    string l = n.ToLowerInvariant();
                    if (!l.EndsWith(".zip")) return 0;
                    return l.StartsWith("dlss5-feeder") ? 2 : 1;
                });
            if (own) a.Tag = a.Tag + "-own";
            string root = st.Get("feed.root");
            // ältere Tool-Versionen haben die 32-Bit-Dateien nicht mitkopiert → dann neu entpacken
            if (st.Get("feed.tag") == a.Tag && root.Length > 0 && File.Exists(Path.Combine(root, FeedAddon)) && st.Get("feed.has32").Length > 0)
            {
                log("DLSS5-Feeder " + a.Tag + " ist aktuell.");
                return false;
            }
            string zip = Path.Combine(Dir, "feeder", a.Name);
            log("Lade DLSS5-Feeder " + a.Tag + " …");
            Download(a, zip, log);
            string ext = Path.Combine(Dir, "feeder", Regex.Replace(a.Tag, @"[^\w\.\-]+", "_"));
            Extract(zip, ext, log);
            string addonDir = FindFileDir(ext, FeedAddon, 4);
            if (addonDir == null) throw new Exception(FeedAddon + " im Feeder-Paket nicht gefunden.");
            if (!IsPe64(Path.Combine(addonDir, FeedAddon))) throw new Exception(FeedAddon + " ist keine 64-Bit-Windows-DLL – verworfen.");
            // Paketdateien an einem Ort sammeln
            string pkg = Path.Combine(Dir, "feeder", "current");
            ResetDir(pkg);
            File.Copy(Path.Combine(addonDir, FeedAddon), Path.Combine(pkg, FeedAddon));
            foreach (string name in new[] { "DLSS5_Feed.fx", "ReShade.fxh", "Install-DLSS5Feeder.ps1", "dlss5-feed.addon32" })
            {
                string d = FindFileDir(ext, name, 4);
                if (d != null) File.Copy(Path.Combine(d, name), Path.Combine(pkg, name), true);
            }
            // 32-Bit-Weg: kompletter host64-Ordner des Pakets (Helfer + evtl. Begleitdateien)
            string hostDir = FindFileDir(ext, "dlss5-feed-host64.exe", 5);
            if (hostDir != null)
            {
                string ph = Path.Combine(pkg, "host64");
                Directory.CreateDirectory(ph);
                foreach (string f in Directory.GetFiles(hostDir)) File.Copy(f, Path.Combine(ph, Path.GetFileName(f)), true);
            }
            bool has32 = File.Exists(Path.Combine(pkg, "dlss5-feed.addon32")) && hostDir != null;
            st.Set("feed.has32", has32 ? "1" : "0");
            if (!has32) log("Hinweis: Dieses Feeder-Release enthält keine 32-Bit-Dateien (dlss5-feed.addon32 / host64).");
            try { File.Delete(zip); Directory.Delete(ext, true); } catch { }
            st.Set("feed.root", pkg);
            st.Set("feed.tag", a.Tag);
            st.Save();
            log("✓ DLSS5-Feeder " + a.Tag + " bereit" + (File.Exists(Path.Combine(pkg, "DLSS5_Feed.fx")) ? "." : " (⚠ DLSS5_Feed.fx nicht im Paket gefunden)."));
            return true;
        }

        public static bool UpdateBridge(Settings st, Action<string> log)
        {
            ReleaseAsset a = Reserve(st, log, BridgeRepo, n =>
            {
                string l = n.ToLowerInvariant();
                if (l == BridgeAddon) return 3;
                if (l.EndsWith(".addon64") && !l.Contains("dx11")) return 2;
                return l.EndsWith(".zip") ? 1 : 0;
            });
            string file = Path.Combine(Dir, "bridge", BridgeAddon);
            if (st.Get("bridge.tag") == a.Tag && File.Exists(file))
            {
                log("DLSS5-Bridge " + a.Tag + " ist aktuell.");
                return false;
            }
            string tmp = Path.Combine(Dir, "bridge", a.Name + ".download");
            log("Lade DLSS5-Bridge " + a.Tag + " …");
            Download(a, tmp, log);
            if (a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string t2 = tmp + ".addon64";
                if (!Util.ExtractEntry(tmp, n => n.Equals(BridgeAddon, StringComparison.OrdinalIgnoreCase), t2))
                    throw new Exception(BridgeAddon + " im ZIP nicht gefunden.");
                File.Delete(tmp);
                tmp = t2;
            }
            if (!IsPe64(tmp)) { File.Delete(tmp); throw new Exception("DLSS5-Bridge ist keine 64-Bit-Windows-DLL – verworfen."); }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            st.Set("bridge.tag", a.Tag);
            st.Save();
            log("✓ DLSS5-Bridge " + a.Tag + " bereit.");
            return true;
        }

        // Kopiert eine Paketdatei ins Spiel, sichert vorhandene fremde Dateien, merkt sich alles im Manifest
        internal static void Place(string src, string dest, string prefix, Dictionary<string, string> man, Action<string> say, bool dry, string label)
        {
            string rec;
            bool ours = man.TryGetValue(dest, out rec) && rec.StartsWith(prefix + "|");
            bool existed = File.Exists(dest);
            if (existed && !ours && !File.Exists(dest + Util.BackupExt))
            {
                say("Backup: " + Path.GetFileName(dest));
                if (!dry) File.Copy(dest, dest + Util.BackupExt);
            }
            say(label + " → " + dest);
            if (dry) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            File.Copy(src, dest, true);
            if (ours && File.Exists(dest + Util.PauseExt)) File.Delete(dest + Util.PauseExt);   // abgeschaltete alte Fassung derselben Datei
            man[dest] = ours ? rec : prefix + (existed ? "|replaced" : "|new");
            Profiles.Accept(dest);
        }

        internal static int RemoveByPrefix(string exeDir, Dictionary<string, string> man, string prefix, Action<string> log)
        {
            int removed = 0;
            foreach (KeyValuePair<string, string> kv in man.ToList())
            {
                if (!kv.Value.StartsWith(prefix + "|")) continue;
                string f = kv.Key;
                if (File.Exists(f + Util.PauseExt))
                {
                    // War einzeln abgeschaltet. Liegt unter dem Namen inzwischen etwas anderes, gehört das einem anderen Mod.
                    bool other = File.Exists(f) && !SameFile(f, f + Util.PauseExt);
                    File.Delete(f + Util.PauseExt); removed++;
                    if (other) { man.Remove(f); continue; }
                }
                if (File.Exists(f)) { File.Delete(f); removed++; }
                if (File.Exists(f + Util.BackupExt)) { File.Move(f + Util.BackupExt, f); log("Wiederhergestellt: " + Path.GetFileName(f)); }
                man.Remove(f);
                Profiles.Accept(f);
            }
            return removed;
        }

        // Welcher Neural-Consumer ist im Spiel vorhanden? (wird von Feeder und Bridge benötigt)
        public static string NeuralConsumer(GameEntry g)
        {
            foreach (string f in g.ForeignAddons)
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                if (n.StartsWith("renodx-dlss5")) return "RenoDX DLSS5";
                if (n.Contains("chicken") || n.StartsWith("dfc")) return "Deep Fried Chicken";
            }
            string ini = g.ExeDir != null ? Path.Combine(g.ExeDir, "OptiScaler.ini") : null;
            try { if (ini != null && File.Exists(ini) && File.ReadAllText(ini).IndexOf("[DlssNr]", StringComparison.OrdinalIgnoreCase) >= 0) return "OptiScaler DLSS-NR"; } catch { }
            return null;
        }

        public static bool StockOptiScaler(GameEntry g)
        {
            if (!g.OptiInstalled) return false;
            return NeuralConsumer(g) != "OptiScaler DLSS-NR";
        }

        public static void InstallFeeder(GameEntry g, Settings st, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            if (plan == null && Bundle.Around(g, log, delegate { InstallFeeder(g, st, log, plan); })) return;
            string pkg = st.Get("feed.root");
            string tag = st.Get("feed.tag");
            if (pkg.Length == 0 || !File.Exists(Path.Combine(pkg, FeedAddon)))
                throw new Exception("DLSS5-Feeder ist noch nicht heruntergeladen – bei „Komponenten“ auf „Update“ klicken.");
            if (g.BridgeTag.Length > 0 || g.BridgePresent)
                throw new Exception("In diesem Spiel ist die DLSS5-Bridge installiert. Feeder und Bridge speisen beide den Neural-Consumer – bitte nur eine Quelle verwenden (Bridge zuerst entfernen).");
            if (StockOptiScaler(g))
                throw new Exception("Der Feeder funktioniert nicht mit normalem OptiScaler (nur mit den DLSS-NR-Forks). Bitte OptiScaler zuerst entfernen.");
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            string exeDir = g.ExeDir, addonDir = g.AddonDir ?? exeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            say("DLSS5-Feeder " + tag + (g.FeedTag.Length > 0 ? " (Update von " + g.FeedTag + ")" : ""));
            Place(Path.Combine(pkg, FeedAddon), Path.Combine(addonDir, FeedAddon), "feed", man, say, dry, FeedAddon);
            string shaders = Path.Combine(exeDir, @"reshade-shaders\Shaders");
            if (File.Exists(Path.Combine(pkg, "DLSS5_Feed.fx")))
                Place(Path.Combine(pkg, "DLSS5_Feed.fx"), Path.Combine(shaders, "DLSS5_Feed.fx"), "feed", man, say, dry, "DLSS5_Feed.fx");
            EnsureShaderHeaders(exeDir, man, say, dry, log);
            string consumer = NeuralConsumer(g);
            say(consumer != null ? "Neural-Consumer gefunden: " + consumer : "⚠ Kein Neural-Consumer gefunden (renodx-dlss5, Deep Fried Chicken oder OptiScaler-DLSS-NR-Fork) – ohne ihn passiert nichts.");
            if (!File.Exists(Path.Combine(exeDir, "nvngx_dlssnr.dll"))) say("⚠ nvngx_dlssnr.dll fehlt neben der EXE (auf RTX 40 wird eine angepasste Version benötigt).");
            if (!File.Exists(Path.Combine(exeDir, "nvngx_dlss.dll"))) say("⚠ nvngx_dlss.dll fehlt neben der EXE – der Feeder braucht sie.");
            say("Danach im ReShade-Menü: DLSS5_Feed.fx aktivieren und einen Bewegungsvektor-Anbieter wählen (empfohlen: LumeniteFX, DLSS5_MV_PROVIDER=3), Neural Rendering im Consumer einschalten, MSAA/SSAA im Spiel aus.");
            if (dry) return;
            man[FeedMetaKey] = tag;
            Util.WriteManifest(exeDir, man);
        }

        public static void InstallBridge(GameEntry g, Settings st, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            string file = Path.Combine(Dir, "bridge", BridgeAddon);
            string tag = st.Get("bridge.tag");
            if (tag.Length == 0 || !File.Exists(file))
                throw new Exception("DLSS5-Bridge ist noch nicht heruntergeladen – bei „Komponenten“ auf „Update“ klicken.");
            if (g.FeedTag.Length > 0 || g.FeedPresent)
                throw new Exception("In diesem Spiel ist der DLSS5-Feeder installiert. Feeder und Bridge speisen beide den Neural-Consumer – bitte nur eine Quelle verwenden (Feeder zuerst entfernen).");
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            string exeDir = g.ExeDir, addonDir = g.AddonDir ?? exeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            say("DLSS5-Bridge " + tag + (g.BridgeTag.Length > 0 ? " (Update von " + g.BridgeTag + ")" : ""));
            foreach (string d in new[] { exeDir, addonDir }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string legacy = Path.Combine(d, BridgeLegacy);
                if (!File.Exists(legacy)) continue;
                say("Alte Bridge (" + BridgeLegacy + ") deaktivieren – ReShade würde sonst beide laden.");
                if (!dry) { if (File.Exists(legacy + Util.BackupExt)) File.Delete(legacy + Util.BackupExt); File.Move(legacy, legacy + Util.BackupExt); man[legacy] = "bridge|legacy"; }
            }
            Place(file, Path.Combine(addonDir, BridgeAddon), "bridge", man, say, dry, BridgeAddon);
            if (g.OptiInstalled) say("⚠ OptiScaler ist ebenfalls installiert – diese Kombination ist von der Bridge nicht dokumentiert. Bei Problemen eines von beiden entfernen.");
            string consumer = NeuralConsumer(g);
            say(consumer != null ? "Neural-Consumer gefunden: " + consumer : "⚠ Kein Neural-Consumer gefunden (z. B. renodx-dlss5) – die Bridge macht selbst kein Neural Rendering.");
            if (!File.Exists(Path.Combine(exeDir, "nvngx_dlssnr.dll"))) say("⚠ nvngx_dlssnr.dll fehlt neben der EXE.");
            if (g.SrVersion == null) say("Hinweis: Das Spiel bringt kein DLSS mit – dann nvngx_dlss.dll ab 3.1.13 neben die EXE legen und im Bridge-Menü „Replace DLSS when the game isn't using its own“ aktivieren.");
            say("Die Bridge ist für DirectX-11- und Vulkan-Spiele gedacht. Bei Vulkan wird ReShade über den Vulkan-Layer installiert, nicht als dxgi.dll.");
            if (dry) return;
            man[BridgeMetaKey] = tag;
            Util.WriteManifest(exeDir, man);
        }

        public static void UninstallRoute(GameEntry g, string prefix, string metaKey, string name, Action<string> log)
        {
            Mods.Complete(g);
            Bundle.Suspend(g, log);
            string exeDir = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            if (!man.ContainsKey(metaKey)) throw new Exception(name + " wurde nicht mit diesem Tool installiert – bitte die .addon64-Datei von Hand löschen.");
            // alte Bridge wieder herstellen, falls wir sie deaktiviert hatten
            foreach (KeyValuePair<string, string> kv in man.ToList())
            {
                if (kv.Value != prefix + "|legacy") continue;
                if (File.Exists(kv.Key + Util.BackupExt) && !File.Exists(kv.Key)) File.Move(kv.Key + Util.BackupExt, kv.Key);
                man.Remove(kv.Key);
            }
            int n = RemoveByPrefix(exeDir, man, prefix, log);
            man.Remove(metaKey);
            Util.WriteManifest(exeDir, man);
            log(name + " entfernt (" + n + " Dateien). Einstellungen/Logs des Addons (*.cfg, *.log) bleiben liegen.");
        }

        // ================================================================ Feeder-Pfad für ältere Spiele ohne DLSS
        // Liest die Import-Tabellen (normal + verzögert) einer EXE/DLL, ohne die Datei komplett zu laden
        public static HashSet<string> PeImports(string file, out ushort machine)
        {
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            machine = 0;
            try
            {
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (br.ReadUInt16() != 0x5A4D) return r;
                    fs.Position = 0x3C;
                    int pe = br.ReadInt32();
                    fs.Position = pe;
                    if (br.ReadUInt32() != 0x00004550) return r;
                    machine = br.ReadUInt16();
                    int nSec = br.ReadUInt16();
                    fs.Position += 12;
                    int optSize = br.ReadUInt16();
                    fs.Position += 2;
                    long opt = fs.Position;
                    ushort magic = br.ReadUInt16();
                    long dd = opt + (magic == 0x20b ? 112 : 96);
                    fs.Position = dd + 8;      // [1] Import
                    uint impRva = br.ReadUInt32();
                    fs.Position = dd + 13 * 8; // [13] Delay-Import
                    uint dlyRva = br.ReadUInt32();
                    long sec = opt + optSize;
                    List<uint[]> secs = new List<uint[]>();
                    for (int i = 0; i < nSec; i++)
                    {
                        fs.Position = sec + i * 40 + 8;
                        uint vsize = br.ReadUInt32(), va = br.ReadUInt32(), rawSize = br.ReadUInt32(), raw = br.ReadUInt32();
                        secs.Add(new[] { va, Math.Max(vsize, rawSize), raw });
                    }
                    Func<uint, long> off = rva =>
                    {
                        foreach (uint[] s in secs) if (rva >= s[0] && rva < s[0] + s[1]) return rva - s[0] + s[2];
                        return -1;
                    };
                    Func<uint, string> name = rva =>
                    {
                        long o = off(rva);
                        if (o < 0) return null;
                        fs.Position = o;
                        StringBuilder sb = new StringBuilder();
                        for (int i = 0; i < 260; i++) { int b = fs.ReadByte(); if (b <= 0) break; sb.Append((char)b); }
                        return sb.ToString();
                    };
                    if (impRva != 0)
                    {
                        long o = off(impRva);
                        for (int i = 0; o >= 0 && i < 512; i++)
                        {
                            fs.Position = o + i * 20 + 12;
                            uint n = br.ReadUInt32();
                            if (n == 0) break;
                            string s = name(n);
                            if (!string.IsNullOrEmpty(s)) r.Add(s);
                        }
                    }
                    if (dlyRva != 0)
                    {
                        long o = off(dlyRva);
                        for (int i = 0; o >= 0 && i < 512; i++)
                        {
                            fs.Position = o + i * 32 + 4;
                            uint n = br.ReadUInt32();
                            if (n == 0) break;
                            string s = name(n);
                            if (!string.IsNullOrEmpty(s)) r.Add(s);
                        }
                    }
                }
            }
            catch { }
            return r;
        }

        // Grafik-API aus den Imports der EXE (bzw. UnityPlayer.dll) ableiten
        public static string DetectApi(string exe, out bool is32)
        {
            ushort m;
            HashSet<string> imp = PeImports(exe, out m);
            is32 = m == 0x014c;
            string dir = Path.GetDirectoryName(exe);
            foreach (string extra in new[] { "UnityPlayer.dll", "GameAssembly.dll" })
            {
                string p = Path.Combine(dir, extra);
                if (File.Exists(p)) { ushort m2; imp.UnionWith(PeImports(p, out m2)); }
            }
            List<string> api = new List<string>();
            if (imp.Contains("d3d12.dll")) api.Add("DX12");
            if (imp.Contains("d3d11.dll")) api.Add("DX11");
            if (imp.Contains("d3d10.dll") || imp.Contains("d3d10_1.dll")) api.Add("DX10");
            if (imp.Contains("d3d9.dll")) api.Add("DX9");
            if (imp.Contains("d3d8.dll")) api.Add("DX8");
            if (imp.Contains("ddraw.dll")) api.Add("DDraw");
            if (imp.Contains("vulkan-1.dll")) api.Add("Vulkan");
            if (imp.Contains("opengl32.dll")) api.Add("OpenGL");
            if (api.Count == 0 && imp.Contains("dxgi.dll")) api.Add("DX11/12");
            // Geschützte/gepackte EXE (z. B. Rockstar, Denuvo): Imports leer → an Spieldateien erkennen
            if (api.Count == 0 && (File.Exists(Path.Combine(dir, "sl.interposer.dll")) || File.Exists(Path.Combine(dir, "nvngx_dlssg.dll"))
                || File.Exists(Path.Combine(dir, "dxcompiler.dll")) || Directory.Exists(Path.Combine(dir, "D3D12"))))
                return "DX12 (vermutet)";
            return api.Count == 0 ? "?" : string.Join("/", api.ToArray());
        }

        // Bewegungsvektor-Effekt für den Feeder vorhanden? (LumeniteFX empfohlen)
        public static string MvProvider(string exeDir)
        {
            try
            {
                string preset = FeedPanel.PresetPathIn(exeDir);
                if (File.Exists(preset) && PresetEdit.Provider(File.ReadAllLines(preset).ToList()) == PresetEdit.BuiltIn) return "eingebauter Schätzer";
            }
            catch { }
            if (exeDir == null) return null;
            string sh = Path.Combine(exeDir, @"reshade-shaders\Shaders");
            if (!Directory.Exists(sh)) return null;
            List<string> fx = Util.FindFiles(sh, "*.fx", 3);
            foreach (string[] p in new[] { new[] { "lumenite", "LumeniteFX" }, new[] { "launchpad", "iMMERSE Launchpad" }, new[] { "vort", "VORT" }, new[] { "quint_motionvectors", "qUINT" }, new[] { "dh_uber_motion", "dh_uber_motion" } })
                if (fx.Any(f => Path.GetFileName(f).ToLowerInvariant().Contains(p[0]))) return p[1];
            return null;
        }

        internal static string PickLib(IEnumerable<GameEntry> lib, Func<GameEntry, IEnumerable<string>> sel, bool byVersion)
        {
            string best = null;
            Version bv = null;
            DateTime bt = DateTime.MinValue;
            foreach (GameEntry o in lib)
                foreach (string f in sel(o))
                {
                    if (!File.Exists(f)) continue;
                    if (byVersion)
                    {
                        Version v = Util.GetVersion(f);
                        if (bv == null || v > bv) { bv = v; best = f; }
                    }
                    else
                    {
                        DateTime t = File.GetLastWriteTime(f);
                        if (t > bt) { bt = t; best = f; }
                    }
                }
            return best;
        }

        // PresentMon (Intel, Open Source) für die FPS-Messung
        public static bool UpdatePresentMon(Settings st, Action<string> log)
        {
            ReleaseAsset a = Reserve(st, log, Catalog.Repo("presentmon"), n => Regex.IsMatch(n, @"^PresentMon-[\d.]+-x64\.exe$", RegexOptions.IgnoreCase) ? 3 : 0);
            string folder = Path.Combine(Dir, "presentmon");
            string file = Path.Combine(folder, "PresentMon.exe");
            if (st.Get("pm.tag") == a.Tag && File.Exists(file)) return false;
            Directory.CreateDirectory(folder);
            log("Lade PresentMon " + a.Tag + " …");
            string tmp = file + ".download";
            Download(a, tmp, log);
            if (!IsPe64(tmp)) { File.Delete(tmp); throw new Exception("PresentMon-Download ist keine 64-Bit-EXE."); }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            st.Set("pm.exe", file);
            st.Set("pm.tag", a.Tag);
            st.Save();
            log("✓ PresentMon " + a.Tag + " bereit.");
            return true;
        }

        // Neueste nvngx_dlssg.dll (DLSS Frame Generation) aus RankFTW/rhi-repo im Tool hinterlegen
        public static bool UpdateDlssg(Settings st, string cacheDir, Action<string> log)
        {
            ReleaseAsset a = RenoDX.Find("dlssg-", null, null, n =>
            {
                string l = n.ToLowerInvariant();
                if (l == "nvngx_dlssg.dll") return 3;
                if (l.StartsWith("nvngx_dlssg") && l.EndsWith(".dll")) return 2;
                return l.EndsWith(".zip") ? 1 : 0;
            });
            log("Neueste DLSS-FG im Repo: " + a.Tag + " (" + a.Name + ")");
            string cur = st.Get("dll");
            Version cv = File.Exists(cur) ? Util.GetVersion(cur) : null;
            if (st.Get("dll.tag") == a.Tag && cv != null) { log("nvngx_dlssg.dll " + Util.VerText(cv) + " ist aktuell."); return false; }
            Directory.CreateDirectory(cacheDir);
            string tmp = Path.Combine(cacheDir, a.Name + ".download");
            log("Lade nvngx_dlssg.dll (" + a.Tag + ") …");
            Download(a, tmp, log);
            if (a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string t2 = tmp + ".dll";
                if (!Util.ExtractEntry(tmp, n => string.Equals(n, Util.DllName, StringComparison.OrdinalIgnoreCase), t2)
                    && !Util.ExtractEntry(tmp, n => n.StartsWith("nvngx_dlssg", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase), t2)) { File.Delete(tmp); throw new Exception("Keine nvngx_dlssg.dll im ZIP gefunden."); }
                File.Delete(tmp);
                tmp = t2;
            }
            if (!IsPe64(tmp)) { File.Delete(tmp); throw new Exception(a.Name + " ist keine 64-Bit-Windows-DLL – verworfen."); }
            Version nv = Util.GetVersion(tmp);
            if (cv != null && nv != null && nv <= cv)
            {
                File.Delete(tmp);
                st.Set("dll.tag", a.Tag);
                st.Save();
                log("nvngx_dlssg.dll: hinterlegte " + Util.VerText(cv) + " ist bereits so neu wie " + a.Tag + ".");
                return false;
            }
            string dest = Path.Combine(cacheDir, "nvngx_dlssg_" + Util.VerText(nv) + ".dll");
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
            st.Set("dll", dest);
            st.Set("dll.tag", a.Tag);
            st.Save();
            log("✓ nvngx_dlssg.dll " + Util.VerText(nv) + " hinterlegt – wird bei „Installieren“ und „Alle aktualisieren“ verwendet.");
            return true;
        }

        // ReShade unter einem Proxy-Namen, den das Spiel nie lädt (z. B. d3d9.dll in einem DX12-/Vulkan-Spiel)
        public static string WrongReShadeProxy(GameEntry g)
        {
            string d = g.ExeDir;
            if (d == null) return null;
            string api = g.Api ?? "";
            foreach (string n in new[] { "d3d9.dll", "d3d10.dll" })
            {
                string p = Path.Combine(d, n);
                if (!File.Exists(p) || !IsReShadeFile(p)) continue;
                if (api.Contains(n == "d3d9.dll" ? "DX9" : "DX10")) continue;
                bool modern = api.Contains("DX11") || api.Contains("DX12") || api.Contains("Vulkan") || api.Contains("OpenGL")
                    || g.HasFg || File.Exists(Path.Combine(d, "sl.interposer.dll")) || File.Exists(Path.Combine(d, "nvngx_dlss.dll"))
                    || File.Exists(Path.Combine(d, "dxcompiler.dll"));
                if (modern) return n;
            }
            return null;
        }

        public static string FixReShadeProxy(GameEntry g, Action<string> log)
        {
            Bundle.Suspend(g, log);
            string d = g.ExeDir;
            string wrong = WrongReShadeProxy(g);
            if (wrong == null) throw new Exception("Nichts zu korrigieren: ReShade liegt nicht unter einem falschen Namen.");
            string src = Path.Combine(d, wrong);
            string api = g.Api ?? "";
            Dictionary<string, string> man = Util.ReadManifest(d);
            // Liegt schon ein richtig benanntes ReShade daneben? Dann ist die falsche Kopie nur Ballast.
            string good = ReShadeFiles(d).FirstOrDefault(x => !string.Equals(Path.GetFileName(x), wrong, StringComparison.OrdinalIgnoreCase));
            if (good != null)
            {
                File.Move(src, src + Util.BackupExt);
                log("ReShade ist bereits als " + Path.GetFileName(good) + " installiert – überzählige " + wrong + " → " + wrong + Util.BackupExt);
                man["meta:rsproxy"] = wrong + "|" + wrong + Util.BackupExt;
                Util.WriteManifest(d, man);
                return Path.GetFileName(good);
            }
            if (api.Contains("Vulkan") && !api.Contains("DX"))
                throw new Exception("Vulkan-Spiel: ReShade wird hier über den Vulkan-Layer des offiziellen Setups installiert – bitte „ReShade installieren“ nutzen und danach erneut einrichten.");
            string target = api == "OpenGL" ? "opengl32.dll" : "dxgi.dll";
            string dest = Path.Combine(d, target);
            if (target == "dxgi.dll" && IsOptiFile(dest))
            {
                target = "ReShade64.dll";
                dest = Path.Combine(d, target);
                if (SetIniKey(Path.Combine(d, "OptiScaler.ini"), "LoadReshade", "true")) log("OptiScaler belegt dxgi.dll → ReShade wird über OptiScaler geladen (LoadReshade=true).");
            }
            else if (File.Exists(dest))
            {
                target = api.Contains("DX11") && !api.Contains("DX12") ? "d3d11.dll" : "d3d12.dll";
                dest = Path.Combine(d, target);
            }
            if (File.Exists(dest)) throw new Exception(target + " gehört bereits einer anderen Mod – bitte manuell prüfen.");
            File.Move(src, dest);
            log("ReShade: " + wrong + " → " + target);
            man["meta:rsproxy"] = wrong + "|" + target;
            Util.WriteManifest(d, man);
            return target;
        }

        // ReShade (Add-on-Build) direkt aus dem heruntergeladenen Setup installieren
        // ReShade-Standard-Header (ReShade.fxh, ReShadeUI.fxh) – das offizielle Setup bringt sie mit den
        // Standard-Effekten, ein direkt kopiertes ReShade nicht. Ohne sie kompiliert DLSS5_Feed.fx nicht.
        static readonly string[] Headers = { "ReShade.fxh", "ReShadeUI.fxh" };

        public static void EnsureShaderHeaders(string exeDir, Dictionary<string, string> man, Action<string> say, bool dry, Action<string> log)
        {
            string shaders = Path.Combine(exeDir, @"reshade-shaders\Shaders");
            foreach (string h in Headers)
            {
                string dest = Path.Combine(shaders, h);
                if (File.Exists(dest)) continue;
                string cache = Path.Combine(Dir, "shaders", h);
                if (dry) { say("Shader-Header " + h + " → reshade-shaders\\Shaders (aus crosire/reshade-shaders)"); continue; }
                if (!File.Exists(cache))
                {
                    string pkg = null;
                    foreach (string root in new[] { Path.Combine(Dir, "feeder", "current") })
                        if (File.Exists(Path.Combine(root, h))) pkg = Path.Combine(root, h);
                    Directory.CreateDirectory(Path.GetDirectoryName(cache));
                    if (pkg != null) File.Copy(pkg, cache, true);
                    else
                    {
                        Exception last = null;
                        foreach (string branch in new[] { "slim", "master", "main" })
                        {
                            try { Util.DownloadFile("https://raw.githubusercontent.com/crosire/reshade-shaders/" + branch + "/Shaders/" + h, cache); last = null; break; }
                            catch (Exception ex) { last = ex; }
                        }
                        if (last != null) { log("⚠ " + h + " konnte nicht geladen werden: " + last.Message); continue; }
                    }
                }
                Place(cache, dest, "feed", man, say, false, "Shader-Header " + h);
            }
        }

        // Welcher Proxy-Name lädt ReShade für diese Grafik-API? null = nur über das offizielle Setup (Vulkan) möglich
        public static string ReShadeProxyFor(string api)
        {
            api = api ?? "";
            if (api.Contains("DX12") || api.Contains("DX11") || api.Contains("DX10")) return "dxgi.dll";
            if (api.Contains("DX9")) return "d3d9.dll";
            if (api.Contains("OpenGL")) return "opengl32.dll";
            if (api.Contains("Vulkan")) return null;
            if (api.Contains("DX8") || api.Contains("DDraw")) return null;   // nur mit dgVoodoo2 (dann dxgi.dll)
            return "dxgi.dll";   // unbekannt → häufigster Fall
        }

        // Nur ReShade einrichten – für Spiele ohne (Multi) Frame Generation
        public static void InstallReShadeOnly(GameEntry g, Settings st, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.HasReShade && g.WrongProxy == null) throw new Exception("ReShade ist in diesem Spiel bereits installiert.");
            say("Grafik-API: " + (string.IsNullOrEmpty(g.Api) ? "?" : g.Api) + (g.Is32 ? " · 32-Bit" : " · 64-Bit"));
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            InstallReShadeFor(g, st, man, say, dry);
            EnsureShaderHeaders(g.ExeDir, man, say, dry, log);
            say("Effekte: eigene .fx-Dateien nach reshade-shaders\\Shaders legen. Im Spiel öffnet " + HotKey.ParseReShade(st.Get("hk.rs").Length > 0 ? st.Get("hk.rs") : "36,0,0,0") + " das ReShade-Menü.");
            if (dry) return;
            man["meta:rsonly"] = st.Get("rs.ver");
            Util.WriteManifest(g.ExeDir, man);
        }

        public static void UninstallReShadeOnly(GameEntry g, Action<string> log)
        {
            Mods.Complete(g);
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            if (!man.Values.Any(v => v.StartsWith("rsinst|"))) throw new Exception("ReShade wurde nicht mit diesem Tool installiert – bitte über das offizielle Setup entfernen.");
            if (g.AddonInstalled || g.FeedPresent || g.BridgePresent || RenoDX.Present(g) || g.HasDlss5)
                throw new Exception("In diesem Spiel nutzen noch MFG-Addon, DLSS 5 oder Feeder/Bridge ReShade – diese zuerst entfernen.");
            Bundle.Suspend(g, log);
            int n = RemoveByPrefix(g.ExeDir, man, "rsinst", log) + RemoveByPrefix(g.ExeDir, man, "probe", log);
            // Bis 3.74 ging der Vermerk verloren, wenn OptiScaler dazwischen eingebaut war
            if (man.ContainsKey("meta:rsonly")) foreach (string f in ReShadeFiles(g.ExeDir)) { File.Delete(f); n++; }
            man.Remove("meta:rsonly");
            Util.WriteManifest(g.ExeDir, man);
            log("ReShade entfernt (" + n + " Dateien). Der Ordner reshade-shaders bleibt erhalten.");
        }

        internal static void InstallReShadeFor(GameEntry g, Settings st, Dictionary<string, string> man, Action<string> say, bool dry)
        {
            string rs = st.Get(g.Is32 ? "rs.dll32" : "rs.dll");
            if (rs.Length == 0 || !File.Exists(rs))
                throw new Exception("Die ReShade-DLL (" + (g.Is32 ? "32" : "64") + "-Bit) ist noch nicht im Tool – bei „Komponenten“ in der Zeile ReShade auf „Update“ klicken.");
            string api = g.Api ?? "";
            string name = Legacy.HasDgVoodoo(g.ExeDir) ? "dxgi.dll" : ReShadeProxyFor(api);   // dgVoodoo gibt D3D11 aus
            if (name == null && api.Contains("DX8") && Dxvk.Preferred(g, st)) name = "dxgi.dll";   // nur Zwischenablage: DXVK lädt ReShade gleich als Vulkan-Schicht
            if (name == null)
                throw new Exception((api.Contains("DX8") || api.Contains("DDraw")) ? "DirectX 8 / DirectDraw: ReShade braucht hier zuerst dgVoodoo2 – in der Feeder-Ansicht „DLSS 5 einrichten“ oder „dgVoodoo ▾“ nutzen."
                    : api.Contains("Vulkan") ? "Vulkan-Spiel: ReShade wird hier über den Vulkan-Layer des offiziellen Setups installiert – im Menü von „ReShade“ „Offizielles Setup starten“ wählen."
                    : "Grafik-API " + api + " wird vom automatischen Einrichten nicht unterstützt – bitte das offizielle ReShade-Setup nutzen.");
            string dest = Path.Combine(g.ExeDir, name);
            // Eine 64-Bit-Datei in einem 32-Bit-Spiel (oder umgekehrt) kann das Spiel nie laden, z. B. ein von DLSS5-Autopilot
            // zurückgelegtes RTXMFG in GTA IV: nicht davor kapitulieren, sondern sichern und ersetzen
            if (File.Exists(dest) && !IsReShadeFile(dest) && (g.Is32 ? IsPe64(dest) : IsPe32(dest)))
                say(name + " ist eine " + (g.Is32 ? "64" : "32") + "-Bit-Datei und in diesem Spiel nutzlos – sie wird gesichert und ersetzt.");
            else if (File.Exists(dest) && !IsReShadeFile(dest))
            {
                string alt = api.Contains("DX12") ? "d3d12.dll" : api.Contains("DX11") ? "d3d11.dll" : null;
                if (alt == null || File.Exists(Path.Combine(g.ExeDir, alt)))
                    throw new Exception(name + " gehört bereits einer anderen Mod – ReShade bitte über das offizielle Setup installieren.");
                name = alt;
                dest = Path.Combine(g.ExeDir, alt);
            }
            Place(rs, dest, "rsinst", man, say, dry, "ReShade " + st.Get("rs.ver") + " (mit Add-on-Support, " + (g.Is32 ? "32" : "64") + "-Bit) als " + name);
            if (st.Get("probe") != "0") Probe.Install(g, st, man, say, dry);
            string ini = Path.Combine(g.ExeDir, "ReShade.ini");
            if (!File.Exists(ini))
            {
                say("ReShade.ini anlegen (Effekt-/Texturpfade, Menü-Taste Pos1)");
                if (!dry)
                {
                    File.WriteAllLines(ini, new[] {
                        "[GENERAL]",
                        @"EffectSearchPaths=.\reshade-shaders\Shaders\**",
                        @"TextureSearchPaths=.\reshade-shaders\Textures\**",
                        @"PresetPath=.\ReShadePreset.ini",
                        "",
                        "[INPUT]",
                        "KeyOverlay=" + (st.Get("hk.rs").Length > 0 ? st.Get("hk.rs") : "36,0,0,0") }, new UTF8Encoding(false));
                    man[ini] = "rsinst|new";
                    Directory.CreateDirectory(Path.Combine(g.ExeDir, @"reshade-shaders\Textures"));
                }
            }
        }

        // Alles für DLSS 5 per Feeder: ReShade, Bausteine aus der Bibliothek, Feeder selbst
        public static void SetupFeeder(GameEntry g, Settings st, List<GameEntry> library, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            if (plan == null && Bundle.Around(g, log, delegate { SetupFeeder(g, st, library, log, plan); })) return;
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            string exeDir = g.ExeDir, addonDir = g.AddonDir ?? exeDir;
            if (g.Is32) throw new Exception("32-Bit-Spiel: Der Feeder braucht hier einen 64-Bit-Helfer (host64-Ordner). Das richtet das Tool noch nicht automatisch ein – bitte den offiziellen Feeder-Installer nutzen.");
            if (g.Api == "DX9") throw new Exception("DirectX-9-Spiel: Laut Feeder-Doku zuerst dgVoodoo2 (D3D9 → D3D11) einrichten, danach erneut versuchen.");
            if (StockOptiScaler(g)) throw new Exception("Normales OptiScaler ist installiert – der Feeder funktioniert nur ohne (bzw. mit DLSS-NR-Fork). Bitte OptiScaler zuerst entfernen.");
            List<GameEntry> lib = library.Where(o => !string.Equals(o.Root, g.Root, StringComparison.OrdinalIgnoreCase)).ToList();
            Dictionary<string, string> man = Util.ReadManifest(exeDir);

            say("Grafik-API: " + (g.Api.Length > 0 ? g.Api : "?") + " · 64-Bit");
            if (!g.HasReShade) InstallReShadeFor(g, st, man, say, dry);
            else say("ReShade ist bereits installiert.");

            // Neural-Consumer (genau einer!)
            if (g.Consumer == null)
            {
                string c = PickLib(lib, o => o.ConsumerFiles, false);
                if (c == null) say("⚠ Kein renodx-dlss5 in deiner Bibliothek gefunden – bitte selbst in den Addon-Ordner legen (RenoDX-Discord, #DLSS5).");
                else
                {
                    string dest = Path.Combine(addonDir, Path.GetFileName(c));
                    Place(c, dest, "feedkit", man, say, dry, "Neural-Consumer " + Path.GetFileName(c) + " (aus deiner Bibliothek)");
                    if (!dry) g.ForeignAddons.Add(dest);
                }
            }
            else say("Neural-Consumer vorhanden: " + g.Consumer);

            if (!File.Exists(Path.Combine(exeDir, "nvngx_dlssnr.dll")))
            {
                string nr = PickLib(lib, o => o.NrFiles, false);
                if (nr == null) say("⚠ Keine nvngx_dlssnr.dll in deiner Bibliothek – bitte selbst neben die EXE legen (auf RTX 40 die angepasste Version).");
                else Place(nr, Path.Combine(exeDir, "nvngx_dlssnr.dll"), "feedkit", man, say, dry, "nvngx_dlssnr.dll (aus deiner Bibliothek)");
            }
            if (!File.Exists(Path.Combine(exeDir, "nvngx_dlss.dll")))
            {
                string sr = PickLib(lib, o => o.SrFiles, true);
                if (sr == null) say("⚠ Keine nvngx_dlss.dll in deiner Bibliothek – bitte aus einem DLSS-Spiel neben die EXE kopieren.");
                else Place(sr, Path.Combine(exeDir, "nvngx_dlss.dll"), "feedkit", man, say, dry, "nvngx_dlss.dll " + Util.VerText(Util.GetVersion(sr)) + " (aus deiner Bibliothek)");
            }
            if (!dry) Util.WriteManifest(exeDir, man);

            InstallFeeder(g, st, log, plan);

            if (g.Api.Contains("Vulkan")) say("Vulkan: unter [ADDON] AddonPath=.\\ in der ReShade.ini setzen und NVIDIA Smooth Motion ausschalten.");
            if (g.MvProvider != null) say("Bewegungsvektoren: " + g.MvProvider + " gefunden.");
            else if (!dry && FeedPanel.HasBuiltInMotion(g))
            {
                string pp = FeedPanel.PresetPath(g);
                List<string> pl = File.Exists(pp) ? File.ReadAllLines(pp).ToList() : new List<string>();
                PresetEdit.Configure(pl, PresetEdit.BuiltIn, Lumenite.Technique() + "@" + Lumenite.Fx);
                File.WriteAllLines(pp, pl.ToArray(), new UTF8Encoding(false));
                say("Bewegungsvektoren: eingebauter Schätzer des Feeders (DLSS5_MV_PROVIDER=5), „DLSS 5 Feed“ aktiviert.");
            }
            else
            {
                Dictionary<string, string> m2 = Util.ReadManifest(exeDir);
                try { Lumenite.Install(g, st, m2, say, log, dry); if (!dry) Util.WriteManifest(exeDir, m2); }
                catch (Exception ex) { say("⚠ LumeniteFX konnte nicht eingerichtet werden (" + ex.Message + ") – bitte von Hand installieren, DLSS5_MV_PROVIDER=3."); }
            }
            say("Im Spiel: ReShade-Menü (Pos1) → erst den Bewegungsvektor-Effekt, direkt darunter „DLSS 5 Feed“ aktivieren. Im Spiel MSAA/SSAA aus.");
        }

        public static void RemoveFeederSetup(GameEntry g, Action<string> log)
        {
            Mods.Complete(g);
            Bundle.Suspend(g, log);
            string d = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(d);
            int n = RemoveByPrefix(d, man, "feed", log) + RemoveByPrefix(d, man, "feedkit", log) + RemoveByPrefix(d, man, "rsinst", log) + RemoveByPrefix(d, man, "probe", log) + RemoveByPrefix(d, man, "dgv", log);
            man.Remove(FeedMetaKey);
            Util.WriteManifest(d, man);
            log("Feeder-Einrichtung entfernt (" + n + " Dateien). Logs/Einstellungen (*.cfg, *.log, ReShadePreset.ini) bleiben liegen.");
        }

        // ================================================================ Anti-Cheat erkennen
        public static string DetectAntiCheat(string root, Dictionary<string, List<string>> found)
        {
            if (root == null) return null;
            if (Directory.Exists(Path.Combine(root, "EasyAntiCheat")) || found["EasyAntiCheat_EOS_Setup.exe"].Count > 0 || found["EasyAntiCheat_Setup.exe"].Count > 0) return "EasyAntiCheat";
            if (Directory.Exists(Path.Combine(root, "BattlEye")) || found["BEService_x64.exe"].Count > 0 || found["BEService.exe"].Count > 0) return "BattlEye";
            if (found["vgk.sys"].Count > 0) return "Vanguard";
            return null;
        }
        public static readonly string[] AntiCheatFiles = { "EasyAntiCheat_EOS_Setup.exe", "EasyAntiCheat_Setup.exe", "BEService_x64.exe", "BEService.exe", "vgk.sys" };
    }
}
