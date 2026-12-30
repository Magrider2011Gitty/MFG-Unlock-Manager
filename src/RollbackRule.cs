// MFG Unlock Manager – Wann wird nach einem Update die alte Fassung angeboten? (reine Logik, siehe tests\Tests.cs)
using System;
using System.Collections.Generic;

namespace MFGUnlockManager
{
    static class RollbackRule
    {
        public const int MinSeconds = 90;   // kürzer: nur kurz im Menü gewesen, sagt nichts aus

        // before: was beim gemerkten Stand lief („MFG 4x + DLSS 5 lief“). Rückgabe: was diesmal fehlte, sonst leer
        public static string Lost(string before, bool mfg, bool nr, bool nrSwitchedOff, bool crashed, double seconds)
        {
            before = before ?? "";
            List<string> r = new List<string>();
            if (crashed) r.Add("das Spiel ist abgestürzt");
            if (seconds >= MinSeconds)
            {
                if (before.Contains("MFG") && !mfg) r.Add("MFG lief nicht");
                if (before.Contains("DLSS 5") && !nr && !nrSwitchedOff) r.Add("DLSS 5 lief nicht");
            }
            return string.Join(", ", r.ToArray());
        }

        // „renodx@v10.8.0;mfg@v3“ – festgehaltene Bausteine mit der Fassung, die es beim Festhalten schon gab
        public static Dictionary<string, string> Read(string s)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in (s ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = p.IndexOf('@');
                r[i < 0 ? p : p.Substring(0, i)] = i < 0 ? "" : p.Substring(i + 1);
            }
            return r;
        }
        public static string Write(Dictionary<string, string> d)
        {
            List<string> r = new List<string>();
            foreach (KeyValuePair<string, string> kv in d) r.Add(kv.Key + "@" + (kv.Value ?? "").Replace(";", ""));
            return string.Join(";", r.ToArray());
        }
    }
}
