// MFG Unlock Manager – ReShade-Preset für den DLSS5-Feeder einstellen (reine Textbearbeitung, ohne Dateizugriff)
// Wird von tests\Tests.cs mit einem echten CoD4-Preset geprüft.
// Reihenfolge, die der Feeder braucht: andere Effekte → Bewegungsvektor-Effekt → DLSS5_Feed → DLSS5_Feed_Restore → Debug.
// Steht „Restore“ vor „DLSS5_Feed“, mischt es Details eines früheren Bildes in das aktuelle.
using System;
using System.Collections.Generic;
using System.Linq;

namespace MFGUnlockManager
{
    static class PresetEdit
    {
        public const string DefaultFeed = "DLSS5_Feed@DLSS5_Feed.fx";
        public const int BuiltIn = 5;    // DLSS5_MV_PROVIDER=5: Schätzer in DLSS5_Feed.fx selbst
        public const int Lumenite = 3;

        static bool Has(string s, string part) { return s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // Die eigentliche Feeder-Technik – nicht „…_Restore“ oder „…_Debug“
        public static bool IsFeed(string tech)
        {
            string n = tech.Split('@')[0];
            return tech.Contains("@") && Has(n, "DLSS5") && Has(n, "Feed") && !Has(n, "Restore") && !Has(n, "Debug");
        }

        static int TopEnd(List<string> lines)
        {
            int i = lines.FindIndex(l => l.TrimStart().StartsWith("["));
            return i < 0 ? lines.Count : i;
        }

        static int Find(List<string> lines, string key)
        {
            int end = TopEnd(lines);
            for (int i = 0; i < end; i++)
            {
                int k = lines[i].IndexOf('=');
                if (k > 0 && Same(lines[i].Substring(0, k).Trim(), key)) return i;
            }
            return -1;
        }

        public static string Get(List<string> lines, string key)
        {
            int i = Find(lines, key);
            return i < 0 ? null : lines[i].Substring(lines[i].IndexOf('=') + 1).Trim();
        }

        public static void Set(List<string> lines, string key, string value)
        {
            int i = Find(lines, key);
            if (value == null) { if (i >= 0) lines.RemoveAt(i); return; }
            if (i >= 0) { lines[i] = key + "=" + value; return; }
            int at = TopEnd(lines);
            while (at > 0 && lines[at - 1].Trim().Length == 0) at--;
            lines.Insert(at, key + "=" + value);
        }

        public static List<string> Items(List<string> lines, string key)
        {
            return (Get(lines, key) ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        public static string FeedTechnique(List<string> lines)
        {
            return Items(lines, "Techniques").Concat(Items(lines, "TechniqueSorting")).FirstOrDefault(IsFeed);
        }

        // Zeile „PreprocessorDefinitions“ im Abschnitt des Feeder-Effekts ([DLSS5_Feed.fx]), -1 = keine.
        // Sie hat bei ReShade Vorrang vor der allgemeinen: Beide müssen zusammenpassen.
        static int EffectDefs(List<string> lines)
        {
            bool inside = false;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("[")) inside = Has(t, "DLSS5") && Has(t, "Feed") && Has(t, ".fx");
                else if (inside && t.StartsWith("PreprocessorDefinitions=", StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        static List<string> EffectItems(List<string> lines)
        {
            int i = EffectDefs(lines);
            return i < 0 ? new List<string>() : lines[i].Substring(lines[i].IndexOf('=') + 1).Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }

        // Verlangt der Effekt LumeniteFX, obwohl es nicht eingeschaltet ist? Dann läuft DLSS 5 ganz ohne Bewegungsvektoren.
        public static bool NoMotion(List<string> lines)
        {
            return Provider(lines) == Lumenite && Items(lines, "Techniques").Any(IsFeed) && !Items(lines, "Techniques").Any(x => Has(x, "lumenite_Kernel"));
        }

        public static string Definition(List<string> lines, string name)
        {
            string e = EffectItems(lines).FirstOrDefault(x => Same(x.Split('=')[0].Trim(), name));
            if (e != null && e.Contains("=")) return e.Substring(e.IndexOf('=') + 1).Trim();
            string d = Items(lines, "PreprocessorDefinitions").FirstOrDefault(x => Same(x.Split('=')[0].Trim(), name));
            return d == null || !d.Contains("=") ? null : d.Substring(d.IndexOf('=') + 1).Trim();
        }

        public static void Define(List<string> lines, string name, string value)
        {
            List<string> d = Items(lines, "PreprocessorDefinitions").Where(x => !Same(x.Split('=')[0].Trim(), name)).ToList();
            if (value != null) d.Add(name + "=" + value);
            Set(lines, "PreprocessorDefinitions", string.Join(",", d.ToArray()));
            // Dieselbe Angabe beim Effekt selbst würde die neue überstimmen
            int i = EffectDefs(lines);
            if (i < 0) return;
            List<string> e = EffectItems(lines).Where(x => !Same(x.Split('=')[0].Trim(), name)).ToList();
            if (e.Count == 0) lines.RemoveAt(i); else lines[i] = "PreprocessorDefinitions=" + string.Join(",", e.ToArray());
        }

        public static int Provider(List<string> lines)
        {
            int p;
            return int.TryParse(Definition(lines, "DLSS5_MV_PROVIDER"), out p) ? p : -1;
        }

        static bool RestoreActive(List<string> lines, string feed)
        {
            return Items(lines, "Techniques").Any(x => Same(x, RestoreOf(feed)));
        }

        static string RestoreOf(string feed) { return "DLSS5_Feed_Restore@" + feed.Split('@').Last(); }

        // Läuft „Restore“ fälschlich vor der Feeder-Technik?
        public static bool RestoreBeforeFeed(List<string> lines)
        {
            List<string> t = Items(lines, "Techniques");
            int f = t.FindIndex(IsFeed), r = t.FindIndex(x => Has(x, "DLSS5_Feed_Restore"));
            return f >= 0 && r >= 0 && r < f;
        }

        // Vektor-Anbieter wählen, Feeder aktivieren und alles in die richtige Reihenfolge bringen.
        // provider 5: LumeniteFX wird abgewählt (kostet sonst nur Leistung). Andere Effekte bleiben, wie sie sind.
        public static void Configure(List<string> lines, int provider, string lumTech)
        {
            string feed = FeedTechnique(lines) ?? DefaultFeed;
            string fx = feed.Split('@').Last();
            string restore = RestoreOf(feed), debug = "DLSS5_Feed_Debug@" + fx;
            Define(lines, "DLSS5_MV_PROVIDER", provider.ToString());
            foreach (string key in new[] { "Techniques", "TechniqueSorting" })
            {
                bool sorting = key == "TechniqueSorting";
                List<string> old = Items(lines, key);
                List<string> n = old.Where(x => !Same(x, feed) && !Same(x, restore) && !Same(x, debug) && !Has(x, "lumenite_Kernel")).ToList();
                if (provider == Lumenite) n.Add(lumTech);
                else if (sorting) n.AddRange(old.Where(x => Has(x, "lumenite_Kernel")));
                n.Add(feed);
                if (sorting || old.Any(x => Same(x, restore))) n.Add(restore);
                if (sorting || old.Any(x => Same(x, debug))) n.Add(debug);
                // Die eigene Bildverbesserung gehört hinter DLSS 5
                List<string> own = n.Where(x => x.StartsWith("MFG_Bild@", StringComparison.OrdinalIgnoreCase)).ToList();
                n.RemoveAll(x => own.Contains(x)); n.AddRange(own);
                Set(lines, key, string.Join(",", n.ToArray()));
            }
            // Vorhandene Umschalttaste auf beide Techniken übertragen
            string k = Get(lines, "Key" + feed);
            if (k != null) SetToggle(lines, k);
        }

        // Eigene Bildverbesserung (steckt in „ReShade mit MFG“): immer als letzter Effekt
        public const string Picture = "MFG_Bild@MFG_Bild.fx";
        public static bool PictureOn(List<string> lines) { return Items(lines, "Techniques").Any(x => x.StartsWith("MFG_Bild@", StringComparison.OrdinalIgnoreCase)); }
        public static void SetPicture(List<string> lines, bool on)
        {
            foreach (string key in new[] { "Techniques", "TechniqueSorting" })
            {
                if (key == "TechniqueSorting" && Get(lines, key) == null) continue;   // ReShade legt sie selbst an
                List<string> n = Items(lines, key).Where(x => !x.StartsWith("MFG_Bild@", StringComparison.OrdinalIgnoreCase)).ToList();
                if (on || key == "TechniqueSorting") n.Add(Picture);
                Set(lines, key, string.Join(",", n.ToArray()));
            }
        }

        // Eigener Feeder-Build ab r2: „Restore“ passt zum verspäteten Bild des Helfers, der Effekt übersetzt unter ReShade 6.9 schnell
        public static bool OwnShader(string text) { return text != null && text.Contains("DLSS5_OUTPUT_LATE"); }

        // Dateibeschreibung des eigenen ReShade-Builds („ReShade mit MFG“)
        public static bool IsBundleDescription(string d) { return d != null && d.StartsWith("ReShade mit MFG", StringComparison.Ordinal); }

        public static bool RestoreOn(List<string> lines) { return RestoreActive(lines, FeedTechnique(lines) ?? DefaultFeed); }

        // „Restore“ an/aus. Beim Weg über den 64-Bit-Helfer (async_home=1) kommt das DLSS-5-Bild ein Bild später zurück,
        // „Restore“ legt aber Details des aktuellen Bildes darüber – in Bewegung liegen beide versetzt übereinander.
        public static void SetRestore(List<string> lines, bool on)
        {
            string feed = FeedTechnique(lines) ?? DefaultFeed, r = RestoreOf(feed);
            List<string> t = Items(lines, "Techniques").Where(x => !Same(x, r)).ToList();
            if (on) { int i = t.FindIndex(IsFeed); if (i >= 0) t.Insert(i + 1, r); else t.Add(r); }
            Set(lines, "Techniques", string.Join(",", t.ToArray()));
            string k = Get(lines, "Key" + feed);
            if (k != null) SetToggle(lines, k);
        }

        // Taste für DLSS 5 an/aus. Ist „Restore“ aktiv, muss es mitschalten: allein würde es veraltete Bilddetails einblenden.
        public static bool SetToggle(List<string> lines, string reshadeKey)
        {
            string feed = FeedTechnique(lines);
            if (feed == null) return false;
            Set(lines, "Key" + feed, reshadeKey);
            Set(lines, "Key" + RestoreOf(feed), RestoreActive(lines, feed) ? reshadeKey : null);
            return true;
        }
    }
}
