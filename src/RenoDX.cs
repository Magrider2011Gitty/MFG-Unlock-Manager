// MFG Unlock Manager – RenoDX DLSS5 als Alternative zu OptiScaler DLSS-NR + Hotkeys (ReShade-/OptiScaler-Menü)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    static class RenoDX
    {
        // Hostet renodx-dlss5-* und dlssnr-* (wie RHI / DLSS5oneclick)
        public static string Repo { get { return Catalog.Repo("renodx"); } }
        public const string Addon = "renodx-dlss5.addon64";
        public const string MetaKey = "meta:rdx";               // installierter Tag
        public const string NrOffKey = "meta:rdxoptinr";        // OptiScaler-DLSS-NR wurde von uns abgeschaltet
        const string Prefix = "rdx";

        // ------------------------------------------------------------ Releases
        static bool SameVer(string a, string b)
        {
            Func<string, string> norm = s =>
            {
                Match m = Regex.Match(s ?? "", @"\d+(?:\.\d+)*");
                if (!m.Success) return "";
                string[] p = m.Value.Split('.');
                for (int i = 1; i < p.Length; i++) { p[i] = p[i].TrimEnd('0'); if (p[i].Length == 0) p[i] = "0"; }
                List<string> l = p.ToList();
                while (l.Count > 1 && l[l.Count - 1] == "0") l.RemoveAt(l.Count - 1);
                return string.Join(".", l.ToArray());
            };
            return norm(a) == norm(b);
        }

        // Neuester Release, dessen Tag mit prefix beginnt (optional genau Version pin)
        public static ReleaseAsset Find(string prefix, string pin, Func<string, bool> tagFilter, Func<string, int> pick)
        {
            // Bausteinliste: zurückgezogene Fassungen auslassen; eine dort festgelegte gilt, solange der Nutzer selbst keine gewählt hat
            Func<string, bool> inner = tagFilter;
            string fix = prefix == "renodx-dlss5-" && string.IsNullOrEmpty(pin) ? Catalog.Pin("renodx") : "", repo = Repo;
            tagFilter = t => (inner == null || inner(t)) && (fix.Length > 0 ? t.Equals(fix, StringComparison.OrdinalIgnoreCase) : !string.IsNullOrEmpty(pin) || !Catalog.Data.Avoided(repo, t));
            try { return FindApi(prefix, pin, tagFilter, pick); }
            catch (Exception apiEx)
            {
                // GitHub-API nicht erreichbar oder Limit erreicht (60 Abfragen/Stunde) → Release-Seiten direkt lesen
                try { return FindHtml(prefix, pin, tagFilter, pick); }
                catch (Exception htmlEx) { throw new Exception(apiEx.Message + " / Ausweichweg: " + htmlEx.Message); }
            }
        }

        static ReleaseAsset FindHtml(string prefix, string pin, Func<string, bool> tagFilter, Func<string, int> pick)
        {
            List<string> tags = new List<string>();
            for (int page = 1; page <= 10; page++)
            {
                string html = Util.DownloadString("https://github.com/" + Repo + "/releases?page=" + page);
                int before = tags.Count;
                foreach (Match m in Regex.Matches(html, @"/releases/tag/([^""'?#/\s]+)"))
                {
                    string tag = Uri.UnescapeDataString(m.Groups[1].Value);
                    if (!tags.Contains(tag)) tags.Add(tag);
                }
                if (tags.Count == before) break;
            }
            // Seiten sind nach Datum sortiert (neueste zuerst) → erster Treffer ist der neueste
            foreach (string tag in tags)
            {
                if (!tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (tagFilter != null && !tagFilter(tag)) continue;
                if (!string.IsNullOrEmpty(pin) && !SameVer(tag.Substring(prefix.Length), pin)) continue;
                string html = Util.DownloadString("https://github.com/" + Repo + "/releases/expanded_assets/" + Uri.EscapeDataString(tag));
                ReleaseAsset a = null;
                int prio = 0;
                foreach (Match m in Regex.Matches(html, @"/releases/download/" + Regex.Escape(tag) + @"/([^""'?#/\s]+)"))
                {
                    string n = Uri.UnescapeDataString(m.Groups[1].Value);
                    int p = pick(n);
                    if (p <= prio) continue;
                    prio = p;
                    a = new ReleaseAsset();
                    a.Name = n;
                    a.Url = "https://github.com/" + Repo + "/releases/download/" + tag + "/" + Uri.EscapeDataString(n);
                    a.Tag = tag;
                }
                if (a != null) return a;
            }
            throw new Exception("Kein Release „" + prefix + (string.IsNullOrEmpty(pin) ? "*" : pin) + "“ auf der Release-Seite gefunden.");
        }

        static ReleaseAsset FindApi(string prefix, string pin, Func<string, bool> tagFilter, Func<string, int> pick)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            IDictionary<string, object> best = null;
            string bestTime = "";
            for (int page = 1; page <= 4; page++)
            {
                object[] list = js.DeserializeObject(Util.DownloadString("https://api.github.com/repos/" + Repo + "/releases?per_page=100&page=" + page)) as object[];
                if (list == null || list.Length == 0) break;
                foreach (object o in list)
                {
                    IDictionary<string, object> r = o as IDictionary<string, object>;
                    if (r == null) continue;
                    string tag = Util.JsonStr(r, "tag_name");
                    if (!tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (tagFilter != null && !tagFilter(tag)) continue;
                    if (!string.IsNullOrEmpty(pin) && !SameVer(tag.Substring(prefix.Length), pin)) continue;
                    string t = Util.JsonStr(r, "published_at");
                    if (best == null || string.CompareOrdinal(t, bestTime) > 0) { best = r; bestTime = t; }
                }
                if (list.Length < 100) break;
            }
            if (best == null) throw new Exception("Kein Release „" + prefix + (string.IsNullOrEmpty(pin) ? "*" : pin) + "“ in " + Repo + " gefunden.");
            ReleaseAsset a = null;
            int prio = 0;
            object assets;
            if (best.TryGetValue("assets", out assets) && assets is IEnumerable)
                foreach (object o in (IEnumerable)assets)
                {
                    IDictionary<string, object> d = o as IDictionary<string, object>;
                    if (d == null) continue;
                    string n = Util.JsonStr(d, "name");
                    int p = pick(n);
                    if (p <= prio) continue;
                    prio = p;
                    a = new ReleaseAsset();
                    a.Name = n;
                    a.Url = Util.JsonStr(d, "browser_download_url");
                    a.Digest = Util.JsonStr(d, "digest");
                }
            if (a == null) throw new Exception("Kein passendes Asset im Release " + Util.JsonStr(best, "tag_name") + ".");
            a.Tag = Util.JsonStr(best, "tag_name");
            return a;
        }

        static string Fetch(ReleaseAsset a, string folder, string wanted, Action<string> log)
        {
            string tmp = Path.Combine(folder, a.Name + ".download");
            Components.Download(a, tmp, log);
            if (a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string t2 = tmp + ".bin";
                string stem = Path.GetFileNameWithoutExtension(wanted).ToLowerInvariant(), ext = Path.GetExtension(wanted).ToLowerInvariant();
                if (!Util.ExtractEntry(tmp, n => n.ToLowerInvariant().StartsWith(stem) && n.ToLowerInvariant().EndsWith(ext), t2))
                    throw new Exception(wanted + " im ZIP nicht gefunden.");
                File.Delete(tmp);
                tmp = t2;
            }
            if (!Components.IsPe64(tmp)) { File.Delete(tmp); throw new Exception(a.Name + " ist keine 64-Bit-Windows-DLL – verworfen."); }
            string file = Path.Combine(folder, wanted);
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            return file;
        }

        // RenoDX DLSS5 (Add-on) in den Cache laden – Version: neueste oder fest gewählte (rdx.pin)
        public static bool Update(Settings st, Action<string> log)
        {
            string pin = st.Get("rdx.pin");
            ReleaseAsset a = Find("renodx-dlss5-", pin, null, n =>
            {
                string l = n.ToLowerInvariant();
                if (l == Addon) return 3;
                if (l.StartsWith("renodx-dlss5") && l.EndsWith(".addon64")) return 2;
                return l.EndsWith(".zip") ? 1 : 0;
            });
            string folder = Path.Combine(Components.Dir, "renodx");
            string file = Path.Combine(folder, Addon);
            if (st.Get("rdx.tag") == a.Tag && File.Exists(file)) { log("RenoDX DLSS5 " + a.Tag + " ist aktuell."); return false; }
            log("Lade RenoDX DLSS5 " + a.Tag + " …");
            Fetch(a, folder, Addon, log);
            st.Set("rdx.tag", a.Tag);
            st.Save();
            log("✓ RenoDX DLSS5 " + a.Tag + " bereit.");
            return true;
        }

        // nvngx_dlssnr.dll (Neural-Modell, ca. 160 MB) – auf RTX 40 die angepasste RTX40-Variante
        internal static string EnsureNr(Settings st, bool rtx40, Action<string> log)
        {
            string key = rtx40 ? "nr40" : "nr";
            string folder = Path.Combine(Components.Dir, key);
            string file = Path.Combine(folder, "nvngx_dlssnr.dll");
            if (st.Get(key + ".tag").Length > 0 && File.Exists(file)) return file;
            ReleaseAsset a = Find("dlssnr-", null, t => rtx40 == (t.IndexOf("RTX40", StringComparison.OrdinalIgnoreCase) >= 0), n =>
            {
                string l = n.ToLowerInvariant();
                if (l == "nvngx_dlssnr.dll") return 3;
                if (l.EndsWith(".dll")) return 2;
                return l.EndsWith(".zip") ? 1 : 0;
            });
            log("Lade nvngx_dlssnr.dll (" + a.Tag + ", ca. 160 MB) …");
            Fetch(a, folder, "nvngx_dlssnr.dll", log);
            st.Set(key + ".tag", a.Tag);
            st.Save();
            return file;
        }

        // ------------------------------------------------------------ Zustand im Spiel
        public static bool Possible(GameEntry g)
        {
            return g != null && g.ExeDir != null && !g.Is32 && (g.SrVersion != null || g.FeedPresent || g.BridgePresent || Present(g));
        }

        public static List<string> Files(GameEntry g)
        {
            List<string> r = new List<string>();
            if (g.ExeDir == null) return r;
            foreach (string d in new[] { g.AddonDir ?? g.ExeDir, g.ExeDir }.Distinct(StringComparer.OrdinalIgnoreCase))
                try { r.AddRange(Directory.GetFiles(d, "renodx-dlss5*.addon64")); } catch { }
            return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool Present(GameEntry g) { return Files(g).Count > 0; }

        public static string Tag(GameEntry g)
        {
            string v;
            return g.ExeDir != null && Util.ReadManifest(g.ExeDir).TryGetValue(MetaKey, out v) ? v : "";
        }

        public static string ShortTag(string tag) { return tag.StartsWith("renodx-dlss5-") ? tag.Substring(13) : tag; }

        // ------------------------------------------------------------ 32-Bit-Spiele: RenoDX DLSS5 im 64-Bit-Helfer
        public const string HostName = "RenoDX im Helfer";
        static string HostFile(GameEntry g) { return g.ExeDir == null ? null : Path.Combine(g.ExeDir, "host64", Addon); }
        static string CacheFile { get { return Path.Combine(Components.Dir, "renodx", Addon); } }

        // Nur nach vorn: Eine neuere, selbst hineingelegte Fassung bleibt unangetastet
        public static bool HostOutdated(GameEntry g)
        {
            string f = HostFile(g);
            if (f == null || !g.Is32 || !File.Exists(f) || !File.Exists(CacheFile) || HostKeepsOld(g)) return false;
            Version a = Util.GetVersion(f), b = Util.GetVersion(CacheFile);
            return a != null && b != null && a < b;
        }

        public static void RefreshHost(GameEntry g, Action<string> log)
        {
            string f = HostFile(g);
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            Components.Place(CacheFile, f, "feed", man, log, false, "RenoDX DLSS5 (Helfer)");
            Util.WriteManifest(g.ExeDir, man);
        }

        // Vergleich alt/neu: Die alte Fassung liegt nach dem Update als Sicherung daneben
        const string OldKey = "meta:rdxhost";
        static bool HostKeepsOld(GameEntry g)
        {
            string v;
            return Util.ReadManifest(g.ExeDir).TryGetValue(OldKey, out v) && v == "alt";
        }
        public static bool HostIsOld(GameEntry g) { return HostFile(g) != null && File.Exists(HostFile(g)) && HostKeepsOld(g); }
        public static bool HostCanSwitch(GameEntry g)
        {
            string f = HostFile(g);
            return f != null && g.Is32 && File.Exists(f) && File.Exists(CacheFile) && File.Exists(f + Util.BackupExt) && Util.GetVersion(f + Util.BackupExt) < Util.GetVersion(CacheFile);
        }
        public static void SwitchHost(GameEntry g, bool old, Action<string> log)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            string f = HostFile(g), ini = Path.Combine(g.ExeDir, "host64", "ReShade.ini"), v10 = ini + ".v10-backup", mine = ini + ".mfgneu";
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            if (old)
            {
                // Die neue Fassung hat die Einstellungen umgebaut und die alten selbst gesichert
                if (File.Exists(v10)) { File.Copy(ini, mine, true); File.Copy(v10, ini, true); }
                File.Copy(f + Util.BackupExt, f, true);
                man[OldKey] = "alt";
            }
            else
            {
                if (File.Exists(mine)) File.Copy(mine, ini, true);
                File.Copy(CacheFile, f, true);
                man.Remove(OldKey);
            }
            Profiles.Accept(f);
            Util.WriteManifest(g.ExeDir, man);
            log("✓ " + g.Name + ": RenoDX DLSS5 im Helfer ist jetzt die " + (old ? "ältere" : "neue") + " Fassung – gilt ab dem nächsten Spielstart.");
        }

        public static bool OptiNrEnabled(string exeDir)
        {
            if (exeDir == null) return false;
            string ini = Path.Combine(exeDir, "OptiScaler.ini");
            if (!File.Exists(ini)) return false;
            string v = Ini.Read(ini, "DlssNr", "Enabled");
            return v != null && !v.Equals("false", StringComparison.OrdinalIgnoreCase) && v != "0";
        }

        // ------------------------------------------------------------ Installieren / Entfernen
        public static void Install(GameEntry g, Settings st, bool rtx40, Action<string> log, List<string> plan)
        {
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            string exeDir = g.ExeDir;
            if (exeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.Is32) throw new Exception("32-Bit-Spiel: RenoDX DLSS5 gibt es nur als 64-Bit-Add-on.");
            if (!g.HasReShade || g.WrongProxy != null) throw new Exception("RenoDX DLSS5 ist ein ReShade-Add-on – zuerst ReShade (mit Add-on-Support) installieren bzw. „Proxy korrigieren“.");
            string addonDir = g.AddonDir ?? exeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);

            string src = Path.Combine(Components.Dir, "renodx", Addon);
            if (!File.Exists(src) || st.Get("rdx.tag").Length == 0)
            {
                if (dry) say("RenoDX DLSS5 herunterladen (" + Repo + ", " + (st.Get("rdx.pin").Length > 0 ? "Version " + st.Get("rdx.pin") : "neueste Version") + ")");
                else Update(st, log);
            }
            string tag = st.Get("rdx.tag");
            say("RenoDX DLSS5 " + (tag.Length > 0 ? ShortTag(tag) : "") + " → " + Path.Combine(addonDir, Addon));

            // genau ein Neural-Consumer: andere renodx-dlss5-Varianten und ShortFuse' renodx-dlss parken
            string dest = Path.Combine(addonDir, Addon);
            foreach (string d in new[] { addonDir, exeDir }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                List<string> park = new List<string>();
                try { park.AddRange(Directory.GetFiles(d, "renodx-dlss5*.addon64")); park.AddRange(Directory.GetFiles(d, "renodx-dlss.addon64")); } catch { }
                foreach (string f in park)
                {
                    if (string.Equals(f, dest, StringComparison.OrdinalIgnoreCase)) continue;
                    say("Weiteren Consumer parken: " + Path.GetFileName(f) + " → " + Path.GetFileName(f) + Util.BackupExt + " (ReShade lädt ihn dann nicht)");
                    if (dry) continue;
                    if (File.Exists(f + Util.BackupExt)) File.Delete(f + Util.BackupExt);
                    File.Move(f, f + Util.BackupExt);
                    man[f] = Prefix + "|parked";
                }
            }
            if (!dry)
            {
                string rec;
                bool ours = man.TryGetValue(dest, out rec) && rec.StartsWith(Prefix + "|");
                if (File.Exists(dest) && !ours && !File.Exists(dest + Util.BackupExt)) File.Copy(dest, dest + Util.BackupExt);
                File.Copy(src, dest, true);
                Profiles.Accept(dest);
                man[dest] = Prefix + "|" + Util.Fingerprint(dest);
            }

            string nr = Path.Combine(exeDir, "nvngx_dlssnr.dll");
            if (!File.Exists(nr))
            {
                say("nvngx_dlssnr.dll " + (rtx40 ? "(RTX-40-Variante) " : "") + "neben die EXE legen – wird geladen, ca. 160 MB");
                if (!dry)
                {
                    File.Copy(EnsureNr(st, rtx40, log), nr, true);
                    man[nr] = Prefix + "|" + Util.Fingerprint(nr);
                }
            }
            else say("nvngx_dlssnr.dll ist vorhanden – bleibt unverändert.");

            if (OptiNrEnabled(exeDir))
            {
                say("OptiScaler DLSS-NR abschalten ([DlssNr] Enabled=false) – sonst arbeiten zwei Neural-Consumer gegeneinander.");
                if (!dry && Ini.Write(Path.Combine(exeDir, "OptiScaler.ini"), "DlssNr", "Enabled", "false", false)) man[NrOffKey] = "true";
            }
            else if (Components.StockOptiScaler(g))
                say("⚠ Normales OptiScaler ist installiert. Es fängt die DLSS-Aufrufe ab – falls DLSS 5 nicht startet, OptiScaler testweise entfernen.");
            if (g.FeedPresent) say("DLSS5-Feeder vorhanden – RenoDX wird dort als Neural-Consumer genutzt.");
            if (g.SrVersion == null && !g.FeedPresent) say("⚠ Das Spiel bringt kein eigenes DLSS mit – RenoDX braucht dann den DLSS5-Feeder (Ansicht „Feeder“).");
            string api = g.Api ?? "";
            if ((api.Contains("DX11") || api.Contains("Vulkan")) && !api.Contains("DX12") && !g.BridgePresent)
                say("⚠ DirectX 11/Vulkan: RenoDX DLSS5 braucht hier zusätzlich die DLSS5-Bridge (Checkliste unten).");
            if (rtx40) say("RTX 40: Läuft nur mit der angepassten nvngx_dlssnr.dll; meldet die Log-Datei „NR upscaling is blocked“, hilft NREnableUpscaling=0.");
            say("Im Spiel: DLSS (Super Resolution) einschalten, F6 schaltet DLSS 5 an/aus, Pos1 öffnet ReShade.");
            if (dry) return;
            man[MetaKey] = tag;
            Util.WriteManifest(exeDir, man);
        }

        public static void Uninstall(GameEntry g, Action<string> log)
        {
            string exeDir = g.ExeDir;
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            if (!man.ContainsKey(MetaKey)) throw new Exception("RenoDX DLSS5 wurde nicht mit diesem Tool installiert – bitte die .addon64-Datei von Hand entfernen.");
            int n = 0;
            foreach (KeyValuePair<string, string> kv in man.ToList())
            {
                if (!kv.Value.StartsWith(Prefix + "|")) continue;
                string f = kv.Key;
                if (kv.Value == Prefix + "|parked")
                {
                    if (File.Exists(f + Util.BackupExt) && !File.Exists(f)) { File.Move(f + Util.BackupExt, f); log("Wiederhergestellt: " + Path.GetFileName(f)); }
                }
                else
                {
                    if (File.Exists(f)) { File.Delete(f); n++; }
                    if (File.Exists(f + Util.BackupExt)) { File.Move(f + Util.BackupExt, f); log("Wiederhergestellt: " + Path.GetFileName(f)); }
                }
                man.Remove(f);
            }
            if (man.ContainsKey(NrOffKey))
            {
                if (Ini.Write(Path.Combine(exeDir, "OptiScaler.ini"), "DlssNr", "Enabled", "true", false)) log("OptiScaler DLSS-NR wieder eingeschaltet ([DlssNr] Enabled=true).");
                man.Remove(NrOffKey);
            }
            man.Remove(MetaKey);
            Util.WriteManifest(exeDir, man);
            log("RenoDX DLSS5 entfernt (" + n + " Dateien).");
        }

        public static void DisableOptiNr(GameEntry g, Action<string> log)
        {
            if (!Ini.Write(Path.Combine(g.ExeDir, "OptiScaler.ini"), "DlssNr", "Enabled", "false", false))
                throw new Exception("[DlssNr] Enabled nicht in OptiScaler.ini gefunden.");
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            man[NrOffKey] = "true";
            Util.WriteManifest(g.ExeDir, man);
            log("OptiScaler DLSS-NR abgeschaltet – RenoDX DLSS5 ist jetzt der einzige Neural-Consumer.");
        }
    }

    // ================================================================ INI mit Abschnitten
    static class Ini
    {
        static bool IsSection(string line, out string name)
        {
            string t = line.Trim();
            name = null;
            if (t.Length < 2 || t[0] != '[' || t[t.Length - 1] != ']') return false;
            name = t.Substring(1, t.Length - 2).Trim();
            return true;
        }

        public static string Read(string ini, string section, string key)
        {
            if (!File.Exists(ini)) return null;
            bool inSec = false;
            Regex rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=\s*(.*?)\s*$", RegexOptions.IgnoreCase);
            foreach (string l in File.ReadAllLines(ini))
            {
                string n;
                if (IsSection(l, out n)) { inSec = string.Equals(n, section, StringComparison.OrdinalIgnoreCase); continue; }
                if (!inSec) continue;
                Match m = rx.Match(l);
                if (m.Success) return m.Groups[1].Value;
            }
            return null;
        }

        public static bool Write(string ini, string section, string key, string value, bool create)
        {
            if (!File.Exists(ini) && !create) return false;
            List<string> lines = File.Exists(ini) ? File.ReadAllLines(ini).ToList() : new List<string>();
            int sec = -1, end = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string n;
                if (!IsSection(lines[i], out n)) continue;
                if (sec >= 0) { end = i; break; }
                if (string.Equals(n, section, StringComparison.OrdinalIgnoreCase)) sec = i;
            }
            Regex rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=", RegexOptions.IgnoreCase);
            bool done = false;
            if (sec >= 0)
            {
                for (int i = sec + 1; i < end; i++)
                    if (rx.IsMatch(lines[i])) { lines[i] = key + "=" + value; done = true; break; }
                if (!done)
                {
                    if (!create) return false;
                    int at = end;
                    while (at > sec + 1 && lines[at - 1].Trim().Length == 0) at--;
                    lines.Insert(at, key + "=" + value);
                }
            }
            else
            {
                if (!create) return false;
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + "=" + value);
            }
            File.WriteAllLines(ini, lines.ToArray(), new UTF8Encoding(false));
            return true;
        }
    }

    // ================================================================ Tasten
    class HotKey
    {
        public int Vk;
        public bool Ctrl, Shift, Alt;
        public HotKey(int vk, bool c, bool s, bool a) { Vk = vk; Ctrl = c; Shift = s; Alt = a; }

        public static string Name(int vk)
        {
            switch (vk)
            {
                case 0x24: return "Pos1";
                case 0x2D: return "Einfg";
                case 0x2E: return "Entf";
                case 0x23: return "Ende";
                case 0x21: return "Bild↑";
                case 0x22: return "Bild↓";
                case 0x13: return "Pause";
                case 0x91: return "Rollen";
                case 0xC0: return "Ö";
                case 0xDC: return "^";
            }
            return Components.KeyName(vk);
        }

        public override string ToString()
        {
            if (Vk <= 0) return "–";
            return (Ctrl ? "Strg+" : "") + (Shift ? "Umschalt+" : "") + (Alt ? "Alt+" : "") + Name(Vk);
        }

        public bool Same(HotKey o) { return o != null && o.Vk == Vk && o.Ctrl == Ctrl && o.Shift == Shift && o.Alt == Alt; }

        // ReShade: KeyOverlay=vk,ctrl,shift,alt
        public static HotKey ParseReShade(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            string[] p = v.Split(',');
            int vk;
            if (!int.TryParse(p[0].Trim(), out vk) || vk <= 0) return null;
            Func<int, bool> b = i => p.Length > i && p[i].Trim() == "1";
            return new HotKey(vk, b(1), b(2), b(3));
        }
        public string ToReShade() { return Vk + "," + (Ctrl ? 1 : 0) + "," + (Shift ? 1 : 0) + "," + (Alt ? 1 : 0); }

        // Einstellungen des Tools: vk|mods (MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4)
        public static HotKey ParseSetting(string v, HotKey def)
        {
            string[] p = (v ?? "").Split('|');
            int vk, mods;
            if (p.Length != 2 || !int.TryParse(p[0], out vk) || !int.TryParse(p[1], out mods) || vk <= 0) return def;
            return new HotKey(vk, (mods & 2) != 0, (mods & 4) != 0, (mods & 1) != 0);
        }
        public uint Mods { get { return (uint)((Alt ? 1 : 0) | (Ctrl ? 2 : 0) | (Shift ? 4 : 0)); } }
        public string ToSetting() { return Vk + "|" + Mods; }
    }

    // Eingabefeld, das die nächste gedrückte Taste übernimmt
    class KeyBox : TextBox
    {
        public HotKey Key, Default;
        public bool AllowMods = true;
        public KeyBox()
        {
            ReadOnly = true;
            BackColor = Theme.Input; ForeColor = Theme.Text; BorderStyle = BorderStyle.FixedSingle;
            TextAlign = HorizontalAlignment.Center;
            Cursor = Cursors.Hand;
            ShortcutsEnabled = false;
        }
        public void Set(HotKey k) { Key = k; Text = I18n.T(k != null ? k.ToString() : "–"); }
        protected override bool IsInputKey(Keys keyData) { return true; }
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); BackColor = Color.FromArgb(40, 60, 40); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); BackColor = Theme.Input; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            Keys k = e.KeyCode;
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return;
            if (k == Keys.Back) { Set(Default); return; }
            Set(new HotKey((int)k, AllowMods && e.Control, AllowMods && e.Shift, AllowMods && e.Alt));
        }
        protected override bool ProcessDialogKey(Keys keyData) { return false; }
    }

    // Dialog: Overlay-/Menü-Hotkeys festlegen
    class HotkeyDialog : Form
    {
        public KeyBox kRs, kOpti, kNr, kStatus;
        public CheckBox chkAll;
        readonly GameEntry game;

        Label L(string t, int x, int y, int w, Font f, Color c)
        {
            Label l = new Label();
            l.Text = I18n.T(t); l.Location = new Point(x, y); l.Size = new Size(w, 22);
            l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent; l.TextAlign = ContentAlignment.MiddleLeft; l.AutoEllipsis = true;
            Controls.Add(l);
            return l;
        }
        KeyBox K(int y, HotKey cur, HotKey def, bool mods, bool enabled)
        {
            KeyBox k = new KeyBox();
            k.Location = new Point(220, y); k.Size = new Size(150, 22);
            k.Default = def; k.AllowMods = mods; k.Enabled = enabled;
            k.Set(cur ?? def);
            Controls.Add(k);
            Button b = new Button();
            b.Text = I18n.T("Standard"); b.Location = new Point(378, y - 1); b.Size = new Size(72, 24);
            b.FlatStyle = FlatStyle.Flat; b.BackColor = Theme.Input; b.ForeColor = Theme.Muted; b.Font = Theme.Small; b.Enabled = enabled;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.Click += delegate { k.Set(k.Default); };
            Controls.Add(b);
            return k;
        }

        public HotkeyDialog(GameEntry g, HotKey rs, HotKey opti, HotKey nr, string nrInfo, HotKey status, bool hasRs, bool hasOpti, bool nrEditable)
        {
            game = g;
            Text = I18n.T("Hotkeys festlegen");
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(470, 330);
            BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Body;
            KeyPreview = false;

            L(g != null ? "Spiel: " + g.Name : "Kein Spiel ausgewählt – nur die Tool-Taste ist änderbar.", 16, 12, 440, Theme.SmallBold, Theme.Muted);
            L("Feld anklicken, dann die gewünschte Taste drücken (Rücktaste = Standard).", 16, 34, 440, Theme.Small, Theme.Muted);

            L("ReShade-Menü (Overlay)", 16, 70, 200, Theme.Body, hasRs ? Theme.Text : Theme.Gray);
            kRs = K(70, rs, new HotKey(0x24, false, false, false), true, hasRs);
            L("OptiScaler-Menü", 16, 104, 200, Theme.Body, hasOpti ? Theme.Text : Theme.Gray);
            kOpti = K(104, opti, new HotKey(0x2D, false, false, false), false, hasOpti);
            L("DLSS 5 an/aus", 16, 138, 200, Theme.Body, nrEditable ? Theme.Text : Theme.Gray);
            kNr = K(138, nr, new HotKey(0x75, false, false, false), false, nrEditable);
            L(nrInfo, 16, 162, 440, Theme.Small, Theme.Muted);
            L("Status einblenden (dieses Tool)", 16, 196, 200, Theme.Body, Theme.Text);
            kStatus = K(196, status, new HotKey(0x75, true, true, false), true, true);

            chkAll = new DarkCheck();
            chkAll.Text = I18n.T("ReShade-/OptiScaler-Taste in allen Spielen mit ReShade bzw. OptiScaler setzen");
            chkAll.Location = new Point(16, 234); chkAll.Size = new Size(440, 22);
            chkAll.ForeColor = Theme.Text; chkAll.Font = Theme.Small;
            Controls.Add(chkAll);
            L("Wirkt ab dem nächsten Spielstart. Das Spiel vorher schließen – ReShade speichert seine Einstellungen beim Beenden.", 16, 258, 440, Theme.Small, Theme.Muted).Height = 34;

            Button ok = new Button();
            ok.Text = I18n.T("Übernehmen"); ok.Location = new Point(262, 294); ok.Size = new Size(100, 28);
            ok.FlatStyle = FlatStyle.Flat; ok.BackColor = Theme.Accent; ok.ForeColor = Color.Black; ok.Font = Theme.SmallBold;
            ok.Click += delegate
            {
                string clash = Clash();
                if (clash != null && MessageBox.Show(this, I18n.T(clash + "\n\nTrotzdem übernehmen?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                DialogResult = DialogResult.OK;
            };
            Controls.Add(ok);
            Button cancel = new Button();
            cancel.Text = I18n.T("Abbrechen"); cancel.Location = new Point(368, 294); cancel.Size = new Size(88, 28);
            cancel.FlatStyle = FlatStyle.Flat; cancel.BackColor = Theme.Input; cancel.ForeColor = Theme.Text; cancel.Font = Theme.Small;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
        }

        string Clash()
        {
            List<KeyValuePair<string, HotKey>> l = new List<KeyValuePair<string, HotKey>>();
            if (kRs.Enabled) l.Add(new KeyValuePair<string, HotKey>("ReShade-Menü", kRs.Key));
            if (kOpti.Enabled) l.Add(new KeyValuePair<string, HotKey>("OptiScaler-Menü", kOpti.Key));
            if (kNr.Enabled || (game != null && game.Consumer == "RenoDX DLSS5")) l.Add(new KeyValuePair<string, HotKey>("DLSS 5 an/aus", kNr.Key));
            l.Add(new KeyValuePair<string, HotKey>("Status einblenden", kStatus.Key));
            for (int i = 0; i < l.Count; i++)
                for (int j = i + 1; j < l.Count; j++)
                    if (l[i].Value != null && l[i].Value.Same(l[j].Value))
                        return l[i].Key + " und " + l[j].Key + " nutzen dieselbe Taste (" + l[i].Value + ").";
            return null;
        }
    }
}
