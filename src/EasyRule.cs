// MFG Unlock Manager – einfache Ansicht: Was geht in diesem Spiel auf dieser Karte? Reine Regeln (ohne Windows prüfbar)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    enum Gpu { Unknown, Rtx50, Rtx40, Rtx, Gtx, Amd, Intel }

    class EasyFacts
    {
        public Gpu Gpu;
        public string AntiCheat, AltWhy, AnrWhy, ReShadeWhy, Dlss5Why, Mult = "", AltFg = "";
        public bool Is32, HasFg, OnlyTwo, MfgOn, PicOn, DxvkSuits, DxvkOn, Dlss5On, Dlss5Ours;
    }

    class EasyItem
    {
        public string Key, Name, What, By, Cards, Why, Note = "";
        public bool Free, On, Best, Frames;
        public bool Can { get { return Why == null; } }
    }

    static class EasyRule
    {
        public static Gpu Detect(IEnumerable<string> names)
        {
            string a = string.Join(" | ", names.ToArray());
            if (Regex.IsMatch(a, @"RTX\s*[5-9]0\d\d", RegexOptions.IgnoreCase)) return Gpu.Rtx50;   // und neuer
            if (Regex.IsMatch(a, @"RTX\s*40\d\d", RegexOptions.IgnoreCase)) return Gpu.Rtx40;
            if (Regex.IsMatch(a, @"NVIDIA.*RTX", RegexOptions.IgnoreCase)) return Gpu.Rtx;
            if (Regex.IsMatch(a, @"NVIDIA|GeForce", RegexOptions.IgnoreCase)) return Gpu.Gtx;
            if (Regex.IsMatch(a, @"Radeon|AMD", RegexOptions.IgnoreCase)) return Gpu.Amd;
            if (Regex.IsMatch(a, @"Intel", RegexOptions.IgnoreCase)) return Gpu.Intel;
            return Gpu.Unknown;
        }

        // Ein Satz dazu, was mit dieser Karte geht
        public static string Summary(Gpu g)
        {
            switch (g)
            {
                case Gpu.Rtx40: return "alle Wege möglich";
                case Gpu.Rtx50: return "freie Mittel und DLSS 5 möglich, MFG kann deine Karte schon selbst";
                case Gpu.Unknown: return "";
                default: return "freie Mittel möglich";
            }
        }

        public static List<EasyItem> Items(EasyFacts f)
        {
            string ac = f.AntiCheat == null ? null : "Anti-Cheat im Spiel";
            bool nv45 = f.Gpu == Gpu.Rtx40 || f.Gpu == Gpu.Rtx50 || f.Gpu == Gpu.Unknown;
            List<EasyItem> r = new List<EasyItem>();

            r.Add(new EasyItem { Key = "bild", Free = true, Name = "Schöneres Bild", By = "von uns", Cards = "jede Karte",
                What = "Glättet Kanten, schärft und macht das Bild klarer. Kostet wenig Leistung.", On = f.PicOn, Why = ac ?? f.ReShadeWhy, Note = "Im Spiel: F8 öffnet das Menü" });
            r.Add(new EasyItem { Key = "fsr", Free = true, Frames = true, Name = "Mehr Bilder mit FSR", By = "AMD, offen", Cards = "jede Karte",
                What = "Rechnet ein Zwischenbild dazu, das Spiel wirkt flüssiger.", On = f.AltFg == "fsr", Why = ac ?? f.AltWhy, Note = "2x" });
            r.Add(new EasyItem { Key = "xess", Free = true, Frames = true, Name = "Mehr Bilder mit XeSS", By = "Intel", Cards = "jede Karte",
                What = "Wie FSR, aber mit Intels Technik. Gut zum Vergleichen.", On = f.AltFg == "xess", Why = ac ?? f.AltWhy, Note = "2x" });
            r.Add(new EasyItem { Key = "anr", Free = true, Frames = true, Name = "Mehr Bilder mit ANR", By = "Apex Compute, Beta", Cards = "fast jede Karte",
                What = f.AltFg == "anr" ? "DLSS Frame Generation im Spiel einschalten. F11 schaltet die Zwischenbilder aus und ein." : f.OnlyTwo ? "Ein neuronales Netz rechnet die Zwischenbilder. In diesem Spiel 2x." : "Ein neuronales Netz rechnet bis zu fünf Zwischenbilder dazu.", On = f.AltFg == "anr",
                Why = ac ?? f.AnrWhy, Note = f.OnlyTwo ? "2x" : "bis 6x" });
            if (f.DxvkSuits || f.DxvkOn)
                r.Add(new EasyItem { Key = "dxvk", Free = true, Name = "Altes Spiel modern machen", By = "DXVK, offen", Cards = "jede Karte",
                    What = "Übersetzt DirectX 8 und 9 nach Vulkan. Läuft oft runder auf neuen Karten.", On = f.DxvkOn, Why = ac ?? f.ReShadeWhy });

            r.Add(new EasyItem { Key = "mfg", Frames = true, Name = "Mehr Bilder mit MFG", By = "NVIDIA", Cards = "RTX 40",
                What = f.OnlyTwo ? "NVIDIAs Zwischenbilder. Dieses Spiel kann damit höchstens 2x." : "Schaltet NVIDIAs Mehrfach-Zwischenbilder auf deiner Karte frei.", On = f.MfgOn && f.AltFg.Length == 0,
                Why = ac ?? (f.Gpu == Gpu.Rtx50 ? "deine Karte kann das schon ohne dieses Tool" : f.Gpu != Gpu.Rtx40 && f.Gpu != Gpu.Unknown ? "braucht eine RTX 40" : f.Is32 ? "nur für 64-Bit-Spiele" : !f.HasFg ? "dem Spiel fehlt DLSS Frame Generation" : f.ReShadeWhy),
                Note = f.MfgOn && f.AltFg.Length == 0 && f.Mult.Length > 0 ? f.Mult : f.OnlyTwo ? "2x" : "bis 6x" });
            r.Add(new EasyItem { Key = "dlss5", Name = "KI-Bild mit DLSS 5", By = "NVIDIA", Cards = "ab RTX 40",
                What = "Ein neuronales Netz rechnet Licht und Oberflächen neu. Kostet viel Leistung.", On = f.Dlss5On,
                Why = ac ?? (!nv45 ? "braucht eine RTX 40 oder neuer" : f.Dlss5Why), Note = "Im Spiel: F6 oder F7 schaltet" });

            // Was schon an ist, muss sich immer ausschalten lassen – außer ein anderes Programm hat es eingerichtet
            foreach (EasyItem i in r.Where(x => x.On)) i.Why = i.Key == "dlss5" && !f.Dlss5Ours ? "von einem anderen Programm eingerichtet" : null;

            foreach (EasyItem i in r.Where(x => x.Why != null)) i.Why = i.Why.Replace("das Spiel bringt keine DLSS Frame Generation mit", "dem Spiel fehlt DLSS Frame Generation");   // passt in eine Zeile

            EasyItem b = r.FirstOrDefault(x => x.Key == "bild" && x.Can); if (b != null) b.Best = true;
            b = (f.OnlyTwo ? new[] { "fsr" } : new[] { "mfg", "fsr" }).Select(k => r.First(x => x.Key == k)).FirstOrDefault(x => x.Can);
            if (b != null && !(f.OnlyTwo && f.HasFg && nv45)) b.Best = true;   // 2x kann das Spiel auf RTX 40/50 schon selbst
            return r;
        }

        // Kurztext für die Spieleliste
        public static string Short(IEnumerable<EasyItem> items)
        {
            return string.Join(" + ", items.Where(x => x.On).Select(x => Tag(x)).ToArray());
        }
        public static string Tag(EasyItem x)
        {
            return x.Key == "bild" ? "Bild" : x.Key == "dlss5" ? "DLSS 5" : x.Key == "mfg" ? "MFG" + (x.Note.Length > 0 && x.Note.Length < 4 ? " " + x.Note : "") : x.Key.ToUpperInvariant();
        }

        // Für die Statuszeile: was davon frei ist und was NVIDIA braucht
        public static string Split(IEnumerable<EasyItem> items)
        {
            List<EasyItem> on = items.Where(x => x.On).ToList();
            string free = Short(on.Where(x => x.Free)), nv = Short(on.Where(x => !x.Free));
            return (free.Length > 0 ? "Freie Variante: " + free : "") + (free.Length > 0 && nv.Length > 0 ? "  ·  " : "") + (nv.Length > 0 ? "NVIDIA: " + nv : "");
        }
    }
}
