// MFG Unlock Manager – ältere Spiele: 32-Bit über den Feeder-Helfer (host64) und DirectX 8/9 über dgVoodoo2
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MFGUnlockManager
{
    static class Legacy
    {
        public static string DgvRepo { get { return Catalog.Repo("dgvoodoo"); } }
        public const string HostExe = "dlss5-feed-host64.exe";
        public const string Addon32 = "dlss5-feed.addon32";

        // ------------------------------------------------------------ dgVoodoo2
        public static bool IsDgVoodoo(string file)
        {
            if (!File.Exists(file)) return false;
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(file);
                return (v.ProductName ?? "").IndexOf("dgVoodoo", StringComparison.OrdinalIgnoreCase) >= 0
                    || (v.FileDescription ?? "").IndexOf("dgVoodoo", StringComparison.OrdinalIgnoreCase) >= 0
                    || (v.CompanyName ?? "").IndexOf("Dege", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static bool HasDgVoodoo(string exeDir)
        {
            if (exeDir == null) return false;
            if (Dxvk.Active(exeDir)) return true;   // „DXVK mit MFG“ übernimmt dieselbe Aufgabe
            return new[] { "d3d9.dll", "d3d8.dll", "ddraw.dll" }.Any(n => IsDgVoodoo(Path.Combine(exeDir, n)));
        }

        // Spiel braucht dgVoodoo2 (D3D8/9/DDraw → D3D11), damit ReShade-Add-ons und der Feeder arbeiten können
        public static bool NeedsDgVoodoo(GameEntry g)
        {
            string api = g.Api ?? "";
            bool old = api.Contains("DX9") || api.Contains("DX8") || api.Contains("DDraw");
            bool modern = api.Contains("DX11") || api.Contains("DX12") || api.Contains("DX10") || api.Contains("Vulkan");
            return old && !modern;
        }

        public static bool UpdateDgVoodoo(Settings st, Action<string> log)
        {
            ReleaseAsset a = Components.LatestAsset(DgvRepo, 0, n =>
            {
                string l = n.ToLowerInvariant();
                if (!l.EndsWith(".zip") || l.Contains("dbg") || l.Contains("debug") || l.Contains("api") || l.Contains("src")) return 0;
                return l.StartsWith("dgvoodoo2") ? 3 : 1;
            });
            string root = st.Get("dgv.root");
            if (st.Get("dgv.tag") == a.Tag && Directory.Exists(root)) { log("dgVoodoo2 " + a.Tag + " ist aktuell."); return false; }
            string dir = Path.Combine(Components.Dir, "dgvoodoo", Regex.Replace(a.Tag, @"[^\w.\-]", "_"));
            string zip = Path.Combine(Components.Dir, "dgvoodoo", a.Name);
            log("Lade dgVoodoo2 " + a.Tag + " …");
            Components.Download(a, zip, log);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Components.Extract(zip, dir, log);
            string conf = Util.FindFiles(dir, "dgVoodoo.conf", 3).FirstOrDefault();
            if (conf == null) throw new Exception("dgVoodoo.conf im dgVoodoo2-Paket nicht gefunden.");
            st.Set("dgv.root", Path.GetDirectoryName(conf));
            st.Set("dgv.tag", a.Tag);
            st.Save();
            log("✓ dgVoodoo2 " + a.Tag + " bereit.");
            return true;
        }

        static string DgvFile(Settings st, string rel)
        {
            string p = Path.Combine(st.Get("dgv.root"), rel);
            return File.Exists(p) ? p : null;
        }

        // Kopiert die passenden dgVoodoo-DLLs + konfigurierte dgVoodoo.conf neben die EXE
        public static void InstallDgVoodoo(GameEntry g, Settings st, Dictionary<string, string> man, Action<string> say, Action<string> log, bool dry)
        {
            if (!dry) Bundle.Suspend(g, log);
            if (!g.Is32) throw new Exception("64-Bit-DirectX-9-Spiel: dgVoodoo2 gibt es hier nicht – bitte „DLSS 5 einrichten“ nutzen, das nimmt „DXVK mit MFG“.");
            if (!Directory.Exists(st.Get("dgv.root")))
            {
                if (dry) say("dgVoodoo2 herunterladen (" + DgvRepo + ")");
                else UpdateDgVoodoo(st, log);
            }
            string api = g.Api ?? "";
            List<string> dlls = new List<string>();
            if (api.Contains("DX9")) dlls.Add("D3D9.dll");
            if (api.Contains("DX8")) dlls.Add("D3D8.dll");
            if (api.Contains("DDraw")) { dlls.Add("DDraw.dll"); dlls.Add("D3DImm.dll"); }
            if (dlls.Count == 0) dlls.Add("D3D9.dll");
            string exeDir = g.ExeDir;

            // ReShade lag ggf. als d3d9.dll da – dgVoodoo braucht den Namen, ReShade wird dxgi.dll
            string rs9 = Path.Combine(exeDir, "d3d9.dll");
            if (File.Exists(rs9) && Components.IsReShadeFile(rs9))
            {
                string dxgi = Path.Combine(exeDir, "dxgi.dll");
                if (File.Exists(dxgi)) throw new Exception("ReShade liegt als d3d9.dll da und dxgi.dll ist schon belegt – bitte manuell prüfen.");
                say("ReShade: d3d9.dll → dxgi.dll (dgVoodoo übernimmt d3d9.dll)");
                if (!dry)
                {
                    File.Move(rs9, dxgi);
                    string rec;
                    if (man.TryGetValue(rs9, out rec)) { man.Remove(rs9); man[dxgi] = rec; }
                }
            }
            foreach (string d in dlls)
            {
                string src = dry ? null : DgvFile(st, Path.Combine("MS", "x86", d));
                if (!dry && src == null) throw new Exception("MS\\x86\\" + d + " fehlt im dgVoodoo2-Paket.");
                if (dry) say("dgVoodoo2: MS\\x86\\" + d + " → " + Path.Combine(exeDir, d));
                else Components.Place(src, Path.Combine(exeDir, d), "dgv", man, say, false, "dgVoodoo2 " + d);
            }
            if (!dry)
            {
                string cpl = DgvFile(st, "dgVoodooCpl.exe");
                if (cpl != null) Components.Place(cpl, Path.Combine(exeDir, "dgVoodooCpl.exe"), "dgv", man, say, false, "dgVoodooCpl.exe (Einstellungen)");
                string conf = Path.Combine(exeDir, "dgVoodoo.conf");
                Components.Place(DgvFile(st, "dgVoodoo.conf"), conf, "dgv", man, say, false, "dgVoodoo.conf");
                ConfigureDgVoodoo(conf);
            }
            else say("dgVoodoo.conf: OutputAPI=d3d11_fl11_0, DisableAndPassThru=false, VideoCard=internal3D, VRAM 1 GB, Wasserzeichen aus");
        }

        // Grafikspeicher, den dgVoodoo dem Spiel meldet, in MB (0 = nicht lesbar)
        public static int VramOf(string conf)
        {
            if (!File.Exists(conf)) return 0;
            return LogParse.Megabytes(Ini.Read(conf, "DirectX", "VRAM"));
        }

        public static void SetVram(string exeDir, int mb)
        {
            string conf = Path.Combine(exeDir, "dgVoodoo.conf");
            if (!File.Exists(conf)) throw new Exception("Keine dgVoodoo.conf neben der EXE.");
            Ini.Write(conf, "DirectX", "VRAM", mb.ToString(), true);
        }

        public static void ConfigureDgVoodoo(string conf)
        {
            Ini.Write(conf, "General", "OutputAPI", "d3d11_fl11_0", true);
            Ini.Write(conf, "DirectX", "DisableAndPassThru", "false", true);
            Ini.Write(conf, "DirectX", "VideoCard", "internal3D", true);
            // Ein höherer Wert von früher (eigene Wahl oder anderes Tool) bleibt: Manche Spiele senken bei wenig Speicher die Texturen
            int had = Math.Max(VramOf(conf), VramOf(conf + Util.BackupExt));
            Ini.Write(conf, "DirectX", "VRAM", Math.Max(1024, had).ToString(), true);
            Ini.Write(conf, "DirectX", "dgVoodooWatermark", "false", true);
        }

        public static void SetWatermark(string exeDir, bool on)
        {
            string conf = Path.Combine(exeDir, "dgVoodoo.conf");
            if (!File.Exists(conf)) throw new Exception("Keine dgVoodoo.conf neben der EXE.");
            Ini.Write(conf, "DirectX", "dgVoodooWatermark", on ? "true" : "false", true);
        }

        // ------------------------------------------------------------ 32-Bit über host64
        static string FindInFeeder(Settings st, string name)
        {
            string pkg = st.Get("feed.root");
            if (pkg.Length == 0) return null;
            foreach (string root in new[] { pkg, Path.GetDirectoryName(pkg) })
            {
                if (root == null || !Directory.Exists(root)) continue;
                string f = Util.FindFiles(root, name, 5).FirstOrDefault();
                if (f != null) return f;
            }
            return null;
        }

        static string LatestDlssSr(Settings st, Action<string> log)
        {
            string folder = Path.Combine(Components.Dir, "dlss");
            string file = Path.Combine(folder, "nvngx_dlss.dll");
            if (st.Get("dlss.tag").Length > 0 && File.Exists(file)) return file;
            ReleaseAsset a = RenoDX.Find("dlss-", null, null, n =>
            {
                string l = n.ToLowerInvariant();
                if (l == "nvngx_dlss.dll") return 3;
                if (l.StartsWith("nvngx_dlss") && !l.StartsWith("nvngx_dlssg") && !l.StartsWith("nvngx_dlssnr") && l.EndsWith(".dll")) return 2;
                return l.EndsWith(".zip") ? 1 : 0;
            });
            Directory.CreateDirectory(folder);
            string tmp = Path.Combine(folder, a.Name + ".download");
            log("Lade nvngx_dlss.dll (" + a.Tag + ") …");
            Components.Download(a, tmp, log);
            if (a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string t2 = tmp + ".dll";
                if (!Util.ExtractEntry(tmp, n => n.Equals("nvngx_dlss.dll", StringComparison.OrdinalIgnoreCase), t2)) { File.Delete(tmp); throw new Exception("nvngx_dlss.dll nicht im ZIP gefunden."); }
                File.Delete(tmp);
                tmp = t2;
            }
            if (!Components.IsPe64(tmp)) { File.Delete(tmp); throw new Exception("nvngx_dlss.dll ist keine 64-Bit-DLL."); }
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            st.Set("dlss.tag", a.Tag);
            st.Save();
            return file;
        }

        public static void Setup32(GameEntry g, Settings st, List<GameEntry> library, bool rtx40, Action<string> log, List<string> plan)
        {
            Mods.Complete(g);
            if (plan == null && Bundle.Around(g, log, delegate { Setup32(g, st, library, rtx40, log, plan); })) return;
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : log;
            string exeDir = g.ExeDir;
            if (exeDir == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (st.Get("feed.tag").Length == 0) throw new Exception("DLSS5-Feeder ist noch nicht heruntergeladen – bei „Komponenten“ auf „Update“ klicken.");
            string a32 = FindInFeeder(st, Addon32), host = FindInFeeder(st, HostExe);
            if ((a32 == null || host == null) && !dry && st.Get("feed.has32").Length == 0)
            {
                // Paket stammt von einer älteren Tool-Version (nur 64-Bit-Dateien übernommen) → neu entpacken
                log("Feeder-Paket wird neu entpackt, um die 32-Bit-Dateien zu übernehmen …");
                st.Set("feed.tag", "");
                Components.UpdateFeeder(st, log);
                a32 = FindInFeeder(st, Addon32); host = FindInFeeder(st, HostExe);
            }
            else if ((a32 == null || host == null) && dry && st.Get("feed.has32").Length == 0)
            {
                say("Feeder-Paket neu laden (32-Bit-Dateien) – " + Addon32 + " und host64\\" + HostExe);
                a32 = a32 ?? "?"; host = host ?? "?";
            }
            if (a32 == null || host == null)
                throw new Exception("Das geladene Feeder-Release enthält keine 32-Bit-Dateien (" + Addon32 + " / " + HostExe + "). Bei „Komponenten“ den Feeder aktualisieren oder den offiziellen Installer nutzen.");
            if (Components.StockOptiScaler(g)) throw new Exception("Normales OptiScaler ist installiert – bitte zuerst entfernen.");
            if (g.BridgeTag.Length > 0 || g.BridgePresent) throw new Exception("In diesem Spiel ist die DLSS5-Bridge installiert – bitte nur eine Quelle verwenden.");
            if (!dry && (!File.Exists(st.Get("rs.dll")) || !File.Exists(st.Get("rs.dll32")))) Components.UpdateReShade(st, log);
            Dictionary<string, string> man = Util.ReadManifest(exeDir);
            say("32-Bit-Spiel · Grafik-API " + (string.IsNullOrEmpty(g.Api) ? "?" : g.Api) + " → Feeder mit 64-Bit-Helfer (host64)");

            // 1. DXVK (kommt nach der Einrichtung dazu, siehe Feeder32Setup) oder dgVoodoo2 für D3D8/9/DDraw
            bool viaDxvk = NeedsDgVoodoo(g) && Dxvk.Preferred(g, st);
            if (viaDxvk) { if (dry) say("DXVK mit MFG: DirectX 8/9 → Vulkan (eigener Build), dazu „ReShade mit MFG“ mit Menü auf F8"); }
            else if (NeedsDgVoodoo(g) && !HasDgVoodoo(exeDir)) InstallDgVoodoo(g, st, man, say, log, dry);
            else if (HasDgVoodoo(exeDir)) say("dgVoodoo2 ist bereits eingerichtet.");

            // 2. ReShade 32-Bit neben das Spiel (bei dgVoodoo als dxgi.dll)
            if (!g.HasReShade || g.WrongProxy != null)
            {
                bool dx11 = NeedsDgVoodoo(g) && !viaDxvk;
                if (dry && (dx11 || !File.Exists(st.Get("rs.dll32"))))
                    say("ReShade " + (st.Get("rs.ver").Length > 0 ? st.Get("rs.ver") + " " : "") + "(32-Bit, Add-on-Support) als " + (dx11 ? "dxgi.dll" : Components.ReShadeProxyFor(g.Api) ?? "dxgi.dll"));
                else Components.InstallReShadeFor(g, st, man, say, dry);
            }
            else say("ReShade ist bereits installiert.");

            // 3. Feeder 32-Bit + Shader
            string addonDir = g.AddonDir ?? exeDir;
            Components.Place(a32, Path.Combine(addonDir, Addon32), "feed", man, say, dry, Addon32);
            string pkg = st.Get("feed.root");
            string shaders = Path.Combine(exeDir, @"reshade-shaders\Shaders");
            if (File.Exists(Path.Combine(pkg, "DLSS5_Feed.fx"))) Components.Place(Path.Combine(pkg, "DLSS5_Feed.fx"), Path.Combine(shaders, "DLSS5_Feed.fx"), "feed", man, say, dry, "DLSS5_Feed.fx");
            Components.EnsureShaderHeaders(exeDir, man, say, dry, log);

            // 4. host64: Helfer, 64-Bit-ReShade, Neural-Consumer, DLSS-Laufzeiten
            string h = Path.Combine(exeDir, "host64");
            Components.Place(host, Path.Combine(h, HostExe), "feed", man, say, dry, "host64\\" + HostExe);
            // Begleitdateien aus dem host64-Ordner des Pakets (ohne ReShade/DLSS – die kommen unten)
            if (File.Exists(host)) foreach (string f in Directory.GetFiles(Path.GetDirectoryName(host)))
            {
                string fn = Path.GetFileName(f);
                if (fn.Equals(HostExe, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(fn, @"^(dxgi|ReShade.*|nvngx_.*)\.dll$|\.(log|ini)$", RegexOptions.IgnoreCase)) continue;
                if (File.Exists(Path.Combine(h, fn)) && !dry) continue;
                Components.Place(f, Path.Combine(h, fn), "feed", man, say, dry, "host64\\" + fn);
            }
            if (dry) say("host64\\dxgi.dll ← ReShade " + st.Get("rs.ver") + " (64-Bit)");
            else Components.Place(st.Get("rs.dll"), Path.Combine(h, "dxgi.dll"), "feed", man, say, false, "host64\\dxgi.dll (ReShade 64-Bit)");
            bool hasConsumer = Directory.Exists(h) && (Directory.GetFiles(h, "renodx-dlss5*.addon64").Length > 0 || Directory.GetFiles(h, "deep-fried-chicken*.addon64").Length > 0 || File.Exists(Path.Combine(h, "winmm.dll")));
            if (!hasConsumer)
            {
                string rdx = Path.Combine(Components.Dir, "renodx", RenoDX.Addon);
                if (dry) say("host64\\" + RenoDX.Addon + " ← RenoDX DLSS5 " + (st.Get("rdx.tag").Length > 0 ? RenoDX.ShortTag(st.Get("rdx.tag")) : "(wird geladen)"));
                else
                {
                    if (!File.Exists(rdx) || st.Get("rdx.tag").Length == 0) RenoDX.Update(st, log);
                    Components.Place(rdx, Path.Combine(h, RenoDX.Addon), "feed", man, say, false, "host64\\" + RenoDX.Addon + " (Neural-Consumer)");
                }
            }
            else say("Neural-Consumer in host64 vorhanden.");
            if (!File.Exists(Path.Combine(h, "nvngx_dlssnr.dll")))
            {
                if (dry) say("host64\\nvngx_dlssnr.dll ← " + (rtx40 ? "RTX-40-Variante" : "Standard") + " (ca. 160 MB)");
                else Components.Place(RenoDX.EnsureNr(st, rtx40, log), Path.Combine(h, "nvngx_dlssnr.dll"), "feed", man, say, false, "host64\\nvngx_dlssnr.dll");
            }
            if (!File.Exists(Path.Combine(h, "nvngx_dlss.dll")))
            {
                List<GameEntry> lib = library.Where(o => !string.Equals(o.Root, g.Root, StringComparison.OrdinalIgnoreCase)).ToList();
                string sr = Components.PickLib(lib, o => o.SrFiles, true);
                if (dry) say("host64\\nvngx_dlss.dll ← " + (sr != null ? Util.VerText(Util.GetVersion(sr)) + " aus deiner Bibliothek" : "neueste aus " + RenoDX.Repo));
                else Components.Place(sr ?? LatestDlssSr(st, log), Path.Combine(h, "nvngx_dlss.dll"), "feed", man, say, false, "host64\\nvngx_dlss.dll");
            }

            // 5. Panel im Spiel + Fenstergröße
            say("DLSS-5-Panel im Spiel: F7 (über ReShade, auch Vollbild) – änderbar über „Panel im Spiel“.");
            if (!dry)
            {
                string cfg = Path.Combine(addonDir, FeedPanel.Cfg);
                Dictionary<string, string> cur = FeedPanel.Read(cfg);
                if (!cur.ContainsKey("cast_key"))
                {
                    Dictionary<string, string> v = new Dictionary<string, string>();
                    v["host_window"] = "3"; v["cast_mode"] = "1"; v["cast_key"] = "118"; v["cast_mods"] = "0"; v["cast_anchor"] = "1"; v["cast_scale"] = "100";
                    FeedPanel.Write(cfg, v);
                }
                man[Components.FeedMetaKey] = st.Get("feed.tag");
                Util.WriteManifest(exeDir, man);
            }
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
                try { Lumenite.Install(g, st, man, say, log, dry); if (!dry) Util.WriteManifest(exeDir, man); }
                catch (Exception ex) { say("⚠ LumeniteFX konnte nicht eingerichtet werden (" + ex.Message + ") – bitte von Hand installieren, DLSS5_MV_PROVIDER=3."); }
            }
            say("Im Spiel MSAA/Kantenglättung ausschalten – ReShade kann sonst die Tiefe nicht lesen.");
            say("Im Spiel: Pos1 → Bewegungsvektor-Effekt und direkt darunter „DLSS 5 Feed“ aktivieren. Danach unter „Panel im Spiel“ die DLSS-5-Taste festlegen.");
            if (NeedsDgVoodoo(g) && !viaDxvk) say("Tipp: Erscheint nichts, unter „dgVoodoo ▾“ das Wasserzeichen einschalten – ist es im Spiel sichtbar, läuft dgVoodoo2.");
        }

        public static int RemoveDgVoodoo(GameEntry g, Action<string> log)
        {
            Mods.Complete(g);
            Bundle.Suspend(g, log);
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            int n = Components.RemoveByPrefix(g.ExeDir, man, "dgv", log);
            // ReShade wieder auf d3d9.dll zurück, falls das Spiel D3D9 ohne dgVoodoo nutzt
            string dxgi = Path.Combine(g.ExeDir, "dxgi.dll"), d9 = Path.Combine(g.ExeDir, "d3d9.dll");
            if (n > 0 && (g.Api ?? "").Contains("DX9") && File.Exists(dxgi) && Components.IsReShadeFile(dxgi) && !File.Exists(d9))
            {
                File.Move(dxgi, d9);
                string rec;
                if (man.TryGetValue(dxgi, out rec)) { man.Remove(dxgi); man[d9] = rec; }
                log("ReShade: dxgi.dll → d3d9.dll");
            }
            Util.WriteManifest(g.ExeDir, man);
            return n;
        }
    }
}
