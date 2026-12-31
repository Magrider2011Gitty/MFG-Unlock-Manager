// MFG Unlock Manager – Mods erkennen und Konflikte finden (reine Logik ohne Dateizugriff, siehe tests\Tests.cs)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    enum ModState { Ok, Update, Problem, Off }

    // Was eine Datei über sich selbst sagt
    class ModFile
    {
        public string Path = "", Product = "", Description = "", Company = "", Original = "", Version = "";
        public int Bits;            // 32, 64 oder 0 = unbekannt
        public bool Paused;         // von uns abgeschaltet (*.mfgpause)
        public string Name { get { int i = Path.LastIndexOfAny(new[] { '\\', '/' }); return i < 0 ? Path : Path.Substring(i + 1); } }
        public string Folder { get { int i = Path.LastIndexOfAny(new[] { '\\', '/' }); return i < 0 ? "" : Path.Substring(0, i); } }
    }

    class ModItem
    {
        public string Key = "", Name = "", Short = "", Version = "", Origin = "", Note = "";
        public bool Part;           // Baustein, den dieses Tool kennt und selbst einrichtet (eigenes Kürzel in der Liste)
        public int Order = 50;
        public ModState State = ModState.Ok;
        public List<ModFile> Files = new List<ModFile>();
        public DateTime Date;
        public string Fixed;        // Grund, warum sich der Mod nicht einzeln abschalten lässt; null = abschaltbar
        public bool Held;           // Fassung in diesem Spiel festgehalten
        public bool Off { get { return State == ModState.Off; } }
        public string FileText { get { return string.Join(", ", Files.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()); } }
    }

    class ModWarning
    {
        public string Text;
        public string[] Keys;       // betroffene Mods
        public ModWarning(string text, params string[] keys) { Text = text; Keys = keys; }
    }

    static class ModList
    {
        // Namen, unter denen Mods sich vom Spiel laden lassen, weil Windows sonst seine eigene Datei nähme
        public static readonly string[] Proxies = { "dxgi.dll", "d3d8.dll", "d3d9.dll", "d3d10.dll", "d3d10_1.dll", "d3d10core.dll", "d3d11.dll", "d3d12.dll", "ddraw.dll", "d3dimm.dll", "opengl32.dll",
            "dinput.dll", "dinput8.dll", "dsound.dll", "winmm.dll", "version.dll", "wininet.dll", "winhttp.dll", "dbghelp.dll", "xinput1_1.dll", "xinput1_2.dll", "xinput1_3.dll", "xinput1_4.dll",
            "xinput9_1_0.dll", "vorbisfile.dll", "msacm32.dll", "bink2w64.dll", "xlive.dll" };

        static bool Has(string s, string part) { return (s ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
        static bool Ends(string s, string part) { return (s ?? "").EndsWith(part, StringComparison.OrdinalIgnoreCase); }

        static ModItem Make(ModFile f, string key, string name, string kurz, bool part, int order)
        {
            ModItem m = new ModItem();
            m.Key = key; m.Name = name; m.Short = kurz; m.Part = part; m.Order = order; m.Version = f.Version ?? "";
            m.Files.Add(f);
            return m;
        }

        public static bool Candidate(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            return Proxies.Contains(n) || n.EndsWith(".asi") || Regex.IsMatch(n, @"\.addon(32|64)?$") || n.StartsWith("scripthook") && n.EndsWith(".dll")
                || n == "optiscaler.dll" || n == "_nvngx.dll" || n == "reshade32.dll" || n == "reshade64.dll" || n == "mfg-reshade32.dll" || n == "mfg-reshade64.dll" || n == "enbhelper.dll" || n == "dlsstweaks.dll";
        }

        // Zu welchem Mod gehört die Datei? null = Datei des Spiels oder von Windows/NVIDIA
        public static ModItem Identify(ModFile f)
        {
            string n = f.Name.ToLowerInvariant(), all = f.Product + "|" + f.Description + "|" + f.Original + "|" + f.Company;
            string bare = Regex.Replace(f.Name, @"\.(addon(32|64)?|asi|dll)$", "", RegexOptions.IgnoreCase);

            // ReShade-Add-ons
            if (Regex.IsMatch(n, @"\.addon(32|64)?$"))
            {
                if (n.StartsWith("renodx-mfgunlock")) return Make(f, "mfg", "MFG-Addon", "MFG", true, 5);
                if (n.StartsWith("renodx-dlss5")) return Make(f, "renodx", "RenoDX DLSS5", "RenoDX", true, 4);
                if (n.StartsWith("dlss5-feed")) return Make(f, "feeder", "DLSS5-Feeder", "Feeder", true, 3);
                if (n.StartsWith("dlss5-bridge") || n.StartsWith("dlss5bridge")) return Make(f, "bridge", "DLSS5-Bridge", "Bridge", true, 6);
                if (n.StartsWith("mfg-probe")) return Make(f, "probe", "MFG Probe (Messfühler)", "", true, 20);
                if (n.StartsWith("dlss5-probe")) return Make(f, "dlss5-probe", "DLSS5 Probe", "", false, 60);
                if (n.StartsWith("renodx-")) return Make(f, "addon:" + n, "RenoDX: " + bare.Substring(7), "", false, 40);
                return Make(f, "addon:" + n, (Useful(f.Product) ? f.Product : bare) + " (ReShade-Add-on)", "", false, 45);
            }
            if (n.EndsWith(".asi")) return Make(f, "asi:" + n, bare + " (ASI)", "", false, 70);

            if (Has(f.Description, "ReShade mit MFG") || Has(f.Description, "ReShade with MFG")) return Make(f, "reshade", "ReShade mit MFG", "ReShade+", true, 0);
            if (Has(f.Product, "ReShade")) return Make(f, "reshade", "ReShade", "ReShade", true, 0);
            if (Has(f.Product, "dgVoodoo") || Has(f.Description, "dgVoodoo")) return Make(f, "dgvoodoo", "dgVoodoo2", "dgVoodoo", true, 1);
            if (Has(all, "RTX Remix") || Has(all, "Remix Bridge") || Has(all, "dxvk-remix") || Has(all, "bridge-remix")) return Make(f, "remix", "RTX Remix", "", false, 30);
            if (string.Equals((f.Product ?? "").Trim(), "DXVK", StringComparison.OrdinalIgnoreCase)) return Make(f, "dxvk", "DXVK", "DXVK", true, 1);
            if (Has(all, "VKD3D")) return Make(f, "vkd3d", "VKD3D-Proton", "", false, 30);
            if (Has(all, "OptiScaler") || n == "optiscaler.dll") return Make(f, "opti", "OptiScaler", "Opti", true, 2);
            if (Has(all, "RTXMFG")) return Make(f, "rtxmfg", "RTXMFG", "", false, 30);
            if (Has(all, "ASI Loader") || Has(all, "ASI-Loader")) return Make(f, "asiloader", "ASI-Loader", "", false, 35);
            if (Has(all, "ENBSeries") || n == "enbhelper.dll") return Make(f, "enb", "ENBSeries", "", false, 30);
            if (Has(all, "Special K") || Has(all, "SpecialK")) return Make(f, "specialk", "Special K", "", false, 30);
            if (Has(all, "DLSSTweaks") || n == "dlsstweaks.dll") return Make(f, "dlsstweaks", "DLSSTweaks", "", false, 30);
            if (Has(all, "REFramework")) return Make(f, "reframework", "REFramework", "", false, 30);
            if (Has(all, "MelonLoader")) return Make(f, "melon", "MelonLoader", "", false, 30);
            if (Has(all, "Doorstop")) return Make(f, "bepinex", "BepInEx", "", false, 30);
            if (n.StartsWith("scripthook")) return Make(f, "scripthook", "ScriptHook", "", false, 36);

            if (n == "_nvngx.dll" && !Has(f.Company, "NVIDIA")) return Make(f, "anr", "ANR (Frame Generation, Apex Compute)", "", false, 7);

            if (!Proxies.Contains(n)) return null;
            // Windows, Grafiktreiber und mitgelieferte Laufzeiten sind keine Mods
            if (Has(f.Company, "Microsoft") || Has(f.Product, "Microsoft") || Has(f.Company, "NVIDIA") || Has(f.Company, "Advanced Micro Devices") || Has(f.Company, "RAD Game Tools") || Has(f.Company, "Epic Games")) return null;
            // Diese Namen liefern Spiele auch selbst mit, dann ohne Angaben: kein Verdacht ohne Beleg
            bool told = Useful(f.Product) || Useful(f.Description);
            if (!told && Regex.IsMatch(n, @"^(xinput|dbghelp|vorbisfile|bink2w64|msacm32)")) return null;
            if (n == "xlive.dll") return Make(f, "xlive", "xlive-Ersatz (ohne Games for Windows Live)", "", false, 37);
            if (n == "vorbisfile.dll" || n == "bink2w64.dll") return null;
            return Make(f, "proxy:" + n, told ? (Useful(f.Product) ? f.Product : f.Description).Trim() + " (" + f.Name + ")" : "Unbekannter Mod (" + f.Name + ")", "", false, 32);
        }

        static bool Useful(string s) { return !string.IsNullOrEmpty(s) && s.Trim().Length > 2 && !Regex.IsMatch(s.Trim(), @"^(dynamic link library|todo|product name|dll|\W+)", RegexOptions.IgnoreCase); }

        // Mehrere Dateien desselben Mods werden eine Zeile; abgeschaltet nur, wenn keine Datei mehr aktiv ist
        public static List<ModItem> Merge(IEnumerable<ModFile> files)
        {
            List<ModItem> r = new List<ModItem>();
            foreach (ModFile f in files)
            {
                ModItem m = Identify(f);
                if (m == null) continue;
                ModItem have = r.FirstOrDefault(x => x.Key == m.Key);
                if (have == null) { r.Add(m); continue; }
                // Die aktive Datei bestimmt Namen und Version
                if (have.Files.All(x => x.Paused) && !f.Paused || m.Short == "ReShade+" && !f.Paused) { have.Name = m.Name; have.Short = m.Short; have.Version = m.Version; }
                have.Files.Add(f);
            }
            foreach (ModItem m in r) if (m.Files.All(x => x.Paused)) m.State = ModState.Off;
            return r.OrderBy(x => x.Order).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        // Konflikte unter den aktiven Mods. gameBits: 32 oder 64 (0 = unbekannt)
        public static List<ModWarning> Conflicts(List<ModItem> mods, int gameBits, bool optiNr)
        {
            List<ModWarning> r = new List<ModWarning>();
            List<ModItem> on = mods.Where(m => !m.Off).ToList();

            if (gameBits != 0)
                foreach (ModItem m in on)
                    foreach (ModFile f in m.Files.Where(x => !x.Paused && x.Bits != 0 && x.Bits != gameBits))
                    {
                        // Der Helfer in host64 ist immer 64-Bit; fremde Kopien neben der EXE (ReShade64.dll) lädt das Spiel nie
                        if (Has(f.Folder, "host64") || Regex.IsMatch(f.Name, @"^(ReShade(32|64)|mfg-reshade(32|64))\.dll$", RegexOptions.IgnoreCase)) continue;
                        // ASI-Loader mit irreführender Beschreibung zählt nach seinem echten Format, das steht in Bits
                        r.Add(new ModWarning(f.Name + " (" + m.Name + ") ist eine " + f.Bits + "-Bit-Datei, das Spiel ist " + gameBits + "-Bit: Es kann sie nicht laden." + (Proxies.Contains(f.Name.ToLowerInvariant()) ? " Sie blockiert den Dateinamen für andere Mods." : ""), m.Key));
                    }

            ModItem rs = on.FirstOrDefault(m => m.Key == "reshade");
            if (rs != null)
            {
                List<string> hooks = rs.Files.Where(f => !f.Paused && (gameBits == 0 || f.Bits == 0 || f.Bits == gameBits) && !Has(f.Folder, "host64") && Proxies.Contains(f.Name.ToLowerInvariant())).Select(f => f.Name).ToList();
                bool layer = rs.Files.Any(f => !f.Paused && f.Name.StartsWith("mfg-reshade", StringComparison.OrdinalIgnoreCase));
                if (hooks.Count > 1 || hooks.Count == 1 && layer)
                    r.Add(new ModWarning("ReShade liegt doppelt im Spielordner (" + rs.FileText + "). Nur eine Datei sollte aktiv sein, sonst laufen Effekte zweimal oder das Spiel stürzt ab.", "reshade"));
            }

            ModItem dg = on.FirstOrDefault(m => m.Key == "dgvoodoo"), dx = on.FirstOrDefault(m => m.Key == "dxvk");
            if (dg != null && dx != null && dx.Files.Any(f => !f.Paused && Regex.IsMatch(f.Name, @"^(d3d9|d3d8)\.dll$", RegexOptions.IgnoreCase)) && dg.Files.Any(f => !f.Paused && Regex.IsMatch(f.Name, @"^(d3d9|d3d8)\.dll$", RegexOptions.IgnoreCase)))
                r.Add(new ModWarning("dgVoodoo2 und DXVK übersetzen beide DirectX 8/9. Bitte nur einen davon verwenden.", "dgvoodoo", "dxvk"));

            ModItem rdx = on.FirstOrDefault(m => m.Key == "renodx");
            if (rdx != null && optiNr && on.Any(m => m.Key == "opti"))
                r.Add(new ModWarning("DLSS 5 ist doppelt eingerichtet: in OptiScaler und über RenoDX DLSS5. Bitte einen Weg abschalten.", "opti", "renodx"));
            if (on.Any(m => m.Key == "feeder") && on.Any(m => m.Key == "bridge"))
                r.Add(new ModWarning("DLSS5-Feeder und DLSS5-Bridge schließen sich aus. Bitte nur einen davon verwenden.", "feeder", "bridge"));
            if (on.Any(m => m.Key == "rtxmfg") && on.Any(m => m.Key == "mfg"))
                r.Add(new ModWarning("RTXMFG und das MFG-Addon schalten beide Frame Generation frei und kommen sich in die Quere.", "rtxmfg", "mfg"));

            ModItem asi = mods.FirstOrDefault(m => m.Key == "asiloader");
            if (asi != null && asi.Off && on.Any(m => m.Key.StartsWith("asi:")))
                r.Add(new ModWarning("Der ASI-Loader ist abgeschaltet – alle ASI-Mods werden dadurch nicht geladen.", "asiloader"));

            foreach (ModItem m in on)
                foreach (IGrouping<string, ModFile> g in m.Files.Where(f => !f.Paused && Regex.IsMatch(f.Name, @"\.addon(32|64)?$", RegexOptions.IgnoreCase) && !Has(f.Folder, "host64")).GroupBy(f => f.Name.ToLowerInvariant()))
                    if (g.Count() > 1) r.Add(new ModWarning(g.First().Name + " liegt doppelt: " + string.Join(" · ", g.Select(f => f.Folder).ToArray()), m.Key));
            return r;
        }
    }
}
