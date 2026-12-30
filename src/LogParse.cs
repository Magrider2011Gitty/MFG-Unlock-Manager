// MFG Unlock Manager – reine Log-/Datei-Auswertung ohne Oberfläche und ohne Dateizugriff.
// Wird von der Diagnose, der Live-Ansicht und der Spiel-Einblendung benutzt – und von den
// automatischen Tests (tests\Tests.cs), die bei jedem Build mit echten Logs prüfen, dass hier
// das Richtige herauskommt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    // Letzter Stand von RenoDX DLSS 5 im Feeder-Helfer (host64\ReShade.log)
    class NrVerdict
    {
        public string State = "", Stage = "";
        public int Evals;
        public int FpsWith, FpsWithout;   // 0 = unbekannt
        public bool Engaged { get { return State == "ENGAGED"; } }
    }

    static class LogParse
    {
        public const string OutOfMemory = "Speicher voll beim Kompilieren (out of memory)";

        // Effekte, die ReShade nicht übersetzen konnte, mit bis zu 4 Fehlerzeilen je Effekt.
        // Ein Effekt, der später im selben Log erfolgreich übersetzt wurde, zählt nicht mehr.
        public static Dictionary<string, List<string>> CompileErrors(string rsText)
        {
            Dictionary<string, List<string>> errs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            string current = null;
            foreach (string raw in (rsText ?? "").Split('\n'))
            {
                string l = raw.TrimEnd('\r');
                Match ok = Regex.Match(l, @"Successfully compiled\s+'?""?([^'""]+?\.fx)", RegexOptions.IgnoreCase);
                if (ok.Success) { errs.Remove(Path.GetFileName(ok.Groups[1].Value)); current = null; continue; }
                Match m = Regex.Match(l, @"Failed to compile\s+'?""?([^'""]+?\.fx)", RegexOptions.IgnoreCase);
                if (m.Success) { current = Path.GetFileName(m.Groups[1].Value); errs[current] = new List<string>(); continue; }
                if (current != null && Regex.IsMatch(l, @"out of memory|E_OUTOFMEMORY|0x8007000E", RegexOptions.IgnoreCase))
                {
                    if (!errs[current].Contains(OutOfMemory)) errs[current].Add(OutOfMemory);
                    continue;
                }
                if (l.Length > 0 && char.IsDigit(l[0]) && l.Contains("| ")) current = null;   // nächste normale Logzeile beendet den Fehlerblock
                Match e = Regex.Match(l, @"([\w\-]+\.fx[h]?)\((\d+)[^)]*\)\s*:\s*(error|warning)\s+(\w+)\s*:\s*(.*)$", RegexOptions.IgnoreCase);
                if (e.Success && e.Groups[3].Value.Equals("error", StringComparison.OrdinalIgnoreCase))
                {
                    string fx = current ?? e.Groups[1].Value;
                    if (!errs.ContainsKey(fx)) errs[fx] = new List<string>();
                    if (errs[fx].Count < 4) errs[fx].Add(e.Groups[1].Value + "(" + e.Groups[2].Value + "): " + e.Groups[4].Value + " " + e.Groups[5].Value.Trim());
                }
            }
            return errs;
        }

        // Zuletzt gemeldete Übersetzungszeit eines Effekts in Sekunden (-1 = nicht gefunden)
        public static double CompileSeconds(string rsText, string fx)
        {
            Match last = Regex.Matches(rsText ?? "", @"Successfully compiled\s+'?[^']*?" + Regex.Escape(fx) + @"'?\s+in\s+([\d.]+)\s*s", RegexOptions.IgnoreCase).Cast<Match>().LastOrDefault();
            double s;
            return last != null && double.TryParse(last.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out s) ? s : -1;
        }

        // Wird dieser Effekt noch übersetzt? ReShade meldet erst am Ende Erfolg oder Fehler – bis dahin steht nichts im Log.
        public static bool CompilePending(string rsText, string fx)
        {
            return !Regex.IsMatch(rsText ?? "", @"(Successfully compiled|Failed to compile)\s+'?""?[^'""\r\n]*?" + Regex.Escape(fx), RegexOptions.IgnoreCase);
        }

        // Pfad des ReShade, das im Spiel lief, wenn es nicht aus dem Spielordner kam (sonst null)
        public static string ForeignReShade(string rsText, string exeDir)
        {
            Match m = Regex.Match(rsText ?? "", @"Initializing crosire's ReShade[^\r\n]*? loaded from '([^'\r\n]+)'");
            if (!m.Success || string.IsNullOrEmpty(exeDir)) return null;
            string p = m.Groups[1].Value;
            return p.StartsWith(exeDir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ? null : p;
        }

        public static NrVerdict Verdict(string hostRsText)
        {
            Match v = Regex.Matches(hostRsText ?? "", @"NR-VERDICT v\d+ state=(\w+) stage=(\S+)[^\r\n]*?evals=(\d+)").Cast<Match>().LastOrDefault();
            if (v == null) return null;
            NrVerdict r = new NrVerdict();
            r.State = v.Groups[1].Value;
            r.Stage = v.Groups[2].Value;
            r.Evals = int.Parse(v.Groups[3].Value);
            Match cost = Regex.Matches(hostRsText, @"estimate: (\d+) fps without NR, (\d+) fps with it").Cast<Match>().LastOrDefault();
            if (cost != null) { r.FpsWithout = int.Parse(cost.Groups[1].Value); r.FpsWith = int.Parse(cost.Groups[2].Value); }
            return r;
        }

        // Fehlerzeilen im Log von Feeder oder Bridge. Als Fehlercode zählt nur, was einer sein kann (0x8…, 0xBAD…, 0xC0…):
        // Die ersten Bilder unter Vulkan werden mit Speicheradressen protokolliert, die genauso lang sind.
        public static List<string> FeedErrors(string log)
        {
            return (log ?? "").Split('\n').Select(x => x.TrimEnd('\r'))
                .Where(x => Regex.IsMatch(x, @"error|fail|0x(8|bad|c0)[0-9a-f]+\b", RegexOptions.IgnoreCase)
                    && !Regex.IsMatch(x, @"0x0000000[01]\b|shared set ready|the query itself failed|Vulkan capture frame|no error|errors?: 0|\bok\b", RegexOptions.IgnoreCase)).ToList();
        }

        // Der Feeder hat sich herausgehalten, weil das Spiel eigenes DLSS mitbringt (RenoDX arbeitet dann direkt damit)
        public static bool NativeDlss(string feedLog)
        {
            return Regex.IsMatch(feedLog ?? "", @"not opening a second DLSS contract|the game has DLSS of its own: DLSS5_Feed", RegexOptions.IgnoreCase);
        }

        // Endete der letzte Lauf laut RenoDX-DLSS5-crash.log mit einem Zugriffsfehler? Modul, in dem es passierte, sonst leer
        public static string CrashModule(string crashLog)
        {
            string t = crashLog ?? "";
            int i = t.LastIndexOf("[session]", StringComparison.Ordinal);
            if (i < 0) return "";
            t = t.Substring(i);
            if (t.IndexOf("[exit]", StringComparison.Ordinal) >= 0) return "";
            Match m = Regex.Match(t, @"\[[^\]]*(?:chance|crash|fault|unhandled)[^\]]*\][^\n]*?\bat=([^\s+]+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Der Feeder hat in einem Spiel mit eigenem DLSS zuerst bei NGX angeklopft (bis r4), danach startet das DLSS des Spiels nicht mehr
        public static bool FeederTookNgx(string feedLog, string reshadeLog)
        {
            return Regex.IsMatch(feedLog ?? "", @"feed: session open \(same-device") && Regex.IsMatch(reshadeLog ?? "", @"the GAME's own NGX feature did not start", RegexOptions.IgnoreCase);
        }

        // Meldet das MFG-Addon wirklich einen Fehler? Die Suche nach Intels Frame Generation (xmx, libxess_fg.dll) geht auf NVIDIA-Karten immer leer aus.
        public static bool MfgFailed(string line)
        {
            return Regex.IsMatch(line ?? "", "fail|error|unable", RegexOptions.IgnoreCase) && !Regex.IsMatch(line, @"xmx failed|libxess_fg", RegexOptions.IgnoreCase);
        }

        // „1024“, „4096“, „1GB“ → MB; sonst 0
        public static int Megabytes(string v)
        {
            Match m = Regex.Match(v ?? "", @"^\s*(\d{1,6})\s*(GB|MB)?\s*$", RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            return int.Parse(m.Groups[1].Value) * (m.Groups[2].Value.Equals("GB", StringComparison.OrdinalIgnoreCase) ? 1024 : 1);
        }

        // Liegt der Ordner in dem anderen (oder ist es derselbe)?
        public static bool Inside(string dir, string root)
        {
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(root)) return false;
            return (dir.Replace('/', '\\').TrimEnd('\\') + "\\").StartsWith(root.Replace('/', '\\').TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // Begleitprogramm eines Spiels statt des Spiels selbst: Starter (PlayRDR.exe) oder Absturzmelder (RDRMessage.exe)?
        public static bool Companion(string exe, string gameExe)
        {
            string a = System.IO.Path.GetFileNameWithoutExtension(exe ?? ""), b = System.IO.Path.GetFileNameWithoutExtension(gameExe ?? "");
            if (b.Length == 0 || a.Equals(b, StringComparison.OrdinalIgnoreCase)) return false;
            return a.Equals("Play" + b, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(a, @"(Message|CrashReport(er)?|CrashHandler\w*|ErrorReport(er)?|BugReport(er)?)$", RegexOptions.IgnoreCase);
        }

        // Speicherfehler, die „ReShade mit MFG“ (ab r6) mitgeschrieben hat und die abgefangen wurden: Verursacher → Anzahl der Stellen.
        // Windows-Module sind nie der Verursacher, dann zählt der erste fremde Aufrufer.
        // „MFG: saved shaders of the game so far: 2 reused, 2 refused …“ – die letzte Zeile zählt
        public static bool SavedShaders(string reshadeLog, out int reused, out int refused)
        {
            reused = refused = 0;
            MatchCollection all = Regex.Matches(reshadeLog ?? "", @"MFG: saved shaders of the game so far: (\d+) reused, (\d+) refused");
            if (all.Count == 0) return false;
            reused = int.Parse(all[all.Count - 1].Groups[1].Value); refused = int.Parse(all[all.Count - 1].Groups[2].Value);
            return true;
        }

        public static List<string> CaughtFaults(string reshadeLog)
        {
            List<string> r = new List<string>();
            foreach (Match m in Regex.Matches(reshadeLog ?? "", @"MFG: caught access violation at ([^,\r\n]+),[^\r\n]*?Called from: ([^\r\n]*)"))
            {
                IEnumerable<string> chain = new[] { m.Groups[1].Value }.Concat(m.Groups[2].Value.Split(new[] { " < " }, StringSplitOptions.RemoveEmptyEntries));
                string who = chain.Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0 && !Regex.IsMatch(x, @"^(ntdll|kernel32|kernelbase|ucrtbase|vcruntime\w*|msvcp\w*|\?)(\.dll)?\+", RegexOptions.IgnoreCase));
                r.Add(who ?? m.Groups[1].Value.Trim());
            }
            return r.Distinct().ToList();
        }

        // Hinweis des 64-Bit-Helfers vor dem ersten Bild („… is a combination measured to fail …“): Vermutung, kein Fehler
        public static bool HostGuess(string line)
        {
            return (line ?? "").IndexOf("WARNING: renodx-dlss5", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Fassung unseres eigenen Builds, wie sie der Feeder beim Start nennt („… commit mfg-r3 …“), sonst leer
        public static string OwnBuild(string feedLog)
        {
            MatchCollection m = Regex.Matches(feedLog ?? "", @"commit mfg-(r\d+)\b");
            return m.Count == 0 ? "" : m[m.Count - 1].Groups[1].Value;
        }

        // Fehlerzeilen im Helfer-Log, ohne bekannte harmlose Meldungen
        public static List<string> HostErrors(string hostLog)
        {
            return (hostLog ?? "").Split('\n').Select(x => x.TrimEnd('\r'))
                .Where(x => Regex.IsMatch(x, @"\b(error|failed|fault|raised)\b", RegexOptions.IgnoreCase)
                    && !Regex.IsMatch(x, @"nvLoadSignedLibraryW|swscanf_s\(\) failed on snippet|NGXLoadFromPath failed|feature 18 .* query itself failed", RegexOptions.IgnoreCase)).ToList();
        }

        public static bool NeuralActive(string hostLog)
        {
            return Regex.IsMatch(hostLog ?? "", @"neural feature active", RegexOptions.IgnoreCase);
        }

        public static bool SignatureNoise(string hostLog)
        {
            return Regex.IsMatch(hostLog ?? "", @"nvLoadSignedLibraryW\(\) failed[^\r\n]*dlssnr", RegexOptions.IgnoreCase);
        }

        public static bool CustomRuntimeAccepted(string text)
        {
            return Regex.IsMatch(text ?? "", @"custom runtime accepted|signed NR runtime \(nvngx_dlssnr\.dll\) pre-loaded", RegexOptions.IgnoreCase);
        }

        // Start des Spiellaufs laut dlss5-feed.log: erste Zeile „HH:mm:ss.fff …“, Datum aus der Dateizeit (Ende des Laufs)
        public static DateTime FeedStart(string feedLog, DateTime fileEnd)
        {
            string first = (feedLog ?? "").Split('\n').FirstOrDefault() ?? "";
            Match m = Regex.Match(first, @"^(\d{2}):(\d{2}):(\d{2})");
            if (!m.Success) return DateTime.MinValue;
            DateTime start = fileEnd.Date.AddHours(int.Parse(m.Groups[1].Value)).AddMinutes(int.Parse(m.Groups[2].Value)).AddSeconds(int.Parse(m.Groups[3].Value));
            if (start > fileEnd.AddMinutes(1)) start = start.AddDays(-1);
            return start;
        }

        // Gilt ein Helfer-Log als alt (nicht vom letzten Spiellauf)?
        public static bool HostStale(DateTime hostLogTime, DateTime feedStart, DateTime rsLogEnd)
        {
            if (feedStart != DateTime.MinValue && hostLogTime < feedStart) return true;
            return rsLogEnd != DateTime.MinValue && hostLogTime < rsLogEnd.AddHours(-1);
        }

        // Wert aus einer key=value-Datei (dlss5-feed.cfg); null = fehlt
        public static string CfgValue(string cfgText, string key)
        {
            Match m = Regex.Matches(cfgText ?? "", @"^\s*" + Regex.Escape(key) + @"\s*=\s*([^\r\n]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Cast<Match>().LastOrDefault();
            return m == null ? null : m.Groups[1].Value.Trim();
        }

        // Werte in dlss5-feed.cfg setzen. WICHTIG: ohne Leerzeichen um „=“ – der Feeder liest „mode = 2“ nicht (Schlüssel wäre „mode “)
        // und nimmt dann still seinen Standardwert. Vorhandene Zeilen mit Leerzeichen werden dabei mit repariert.
        public static void CfgSet(List<string> lines, IDictionary<string, string> values)
        {
            HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                Match m = Regex.Match(lines[i], @"^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$");
                if (!m.Success) continue;
                string k = m.Groups[1].Value, v = m.Groups[2].Value;
                foreach (KeyValuePair<string, string> kv in values)
                    if (string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase)) { v = kv.Value; done.Add(kv.Key); }
                lines[i] = k + "=" + v;
            }
            foreach (KeyValuePair<string, string> kv in values)
                if (!done.Contains(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
        }

        // Zeilen, die der Feeder wegen Leerzeichen um „=“ ignoriert
        public static bool CfgHasIgnoredLines(string cfgText)
        {
            return Regex.IsMatch(cfgText ?? "", @"^([ \t]+[A-Za-z0-9_]+[ \t]*=|[A-Za-z0-9_]+[ \t]+=)", RegexOptions.Multiline);
        }

        // Feeder-Modus: 0 Inert, 1 Transporttest, 2 voller DLSS-Pfad, -1 unbekannt
        public static int FeedMode(string cfgText)
        {
            int v;
            string s = CfgValue(cfgText, "mode");
            return s != null && int.TryParse(s, out v) ? v : -1;
        }

        // Zeile über das MFG-Addon (renodx-mfgunlock)? Der Ordnername „MFGUnlockManager“ (Statuspfad der MFG Probe) zählt nicht.
        public static bool IsMfgLine(string line)
        {
            return (line ?? "").IndexOf("MFG: caught", StringComparison.Ordinal) < 0 && Regex.IsMatch(line ?? "", @"mfgunlock(?!manager)", RegexOptions.IgnoreCase);
        }

        public static int DepthDirection(int clearedToOne, int clearedToZero)
        {
            long n = (long)clearedToOne + clearedToZero;
            if (n < 200) return -1;
            if (clearedToOne >= n * 0.9) return 0;
            if (clearedToZero >= n * 0.9) return 1;
            return -1;
        }

        // Hat ReShade in diesem Log das Add-on mit diesem Namen registriert?
        public static bool AddonLoaded(string rsText, string addonName)
        {
            return Regex.IsMatch(rsText ?? "", @"Registered add-on """ + Regex.Escape(addonName), RegexOptions.IgnoreCase);
        }
    }
}
