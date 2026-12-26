// Macht Bilder vom Fenster und den Menüs, damit man das Aussehen ohne Windows-PC prüfen kann (nur GitHub Actions).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        static void Grab(string file, Rectangle r)
        {
            r.Intersect(SystemInformation.VirtualScreen);
            using (Bitmap b = new Bitmap(r.Width, r.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(file, ImageFormat.Png);
            }
        }

        static void Wait(int ms) { DateTime t = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < t) { Application.DoEvents(); Thread.Sleep(10); } }

        static int bad;
        static void Must(bool ok, string text) { Console.WriteLine((ok ? "OK   " : "FALSCH ") + text); if (!ok) { bad++; Environment.ExitCode = 1; } }

        static Dictionary<string, string> Snap(string root)
        {
            Dictionary<string, string> r = new Dictionary<string, string>();
            using (System.Security.Cryptography.SHA1 h = System.Security.Cryptography.SHA1.Create())
                foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    if (!f.EndsWith(".ini") && !f.EndsWith(".cfg") && !f.EndsWith(".mfgbak") && !f.EndsWith(".manifest")) r[f] = Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(f)));
            return r;
        }
        static bool Equal(Dictionary<string, string> a, Dictionary<string, string> b) { return a.Count == b.Count && a.All(x => b.ContainsKey(x.Key) && b[x.Key] == x.Value); }

        // „ReShade mit MFG“ einschalten, daran arbeiten, zurückschalten – danach muss jede Datei wieder dieselbe sein
        void BundleTest(GameEntry g)
        {
            string src = Environment.GetEnvironmentVariable("MFG_BUNDLE_DIR"), d = g.ExeDir;
            if (string.IsNullOrEmpty(src)) return;
            Directory.CreateDirectory(Bundle.Folder);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(Bundle.Folder, Path.GetFileName(f)), true);
            settings.Set("mrs.tag", "mfg-reshade-test"); settings.Set("feed.tag", "x"); settings.Save();
            Action<string> log = s => Console.WriteLine("     " + s);
            string shaders = Path.Combine(d, "reshade-shaders", "Shaders"), host = Path.Combine(d, "host64");
            Directory.CreateDirectory(shaders); Directory.CreateDirectory(host);
            Must(File.Exists(settings.Get("rs.dll32")), "normales ReShade geladen");
            File.Copy(settings.Get("rs.dll32"), Path.Combine(d, "dxgi.dll"), true);
            File.WriteAllText(Path.Combine(d, "dlss5-feed.addon32"), "feeder"); File.WriteAllText(Path.Combine(d, "mfg-probe.addon32"), "probe");
            File.WriteAllText(Path.Combine(shaders, "DLSS5_Feed.fx"), "DLSS5_MV_PROVIDER == 5"); File.WriteAllText(Path.Combine(shaders, "ReShade.fxh"), "h");
            File.WriteAllText(Path.Combine(host, "dlss5-feed-host64.exe"), "host"); File.WriteAllText(Path.Combine(host, "renodx-dlss5.addon64"), "r");
            File.WriteAllText(Path.Combine(d, "dlss5-feed.cfg"), "mode=2\ncast_key=119\ncast_mods=0\npreset=5\n");
            File.WriteAllText(Path.Combine(d, "ReShade.ini"), "[GENERAL]\r\nPresetPath=.\\ReShadePreset.ini\r\n");
            File.WriteAllText(Path.Combine(d, "ReShadePreset.ini"), "PreprocessorDefinitions=DLSS5_MV_PROVIDER=5\r\nTechniques=DLSS5_Feed@DLSS5_Feed.fx\r\n");
            RefreshGameState(g);
            Must(g.HasReShade && g.FeedPresent && !Bundle.Active(g), "Ausgangslage erkannt");
            Dictionary<string, string> before = Snap(d);

            Bundle.Enable(g, log);
            RefreshGameState(g);
            Must(Bundle.Active(g) && Bundle.FeederOn(d) && g.HasReShade && g.FeedPresent && Probe.Installed(g) && FeedPanel.HasBuiltInMotion(g), "eingeschaltet und überall erkannt");
            Must(Directory.GetFiles(d, "*.addon32").Length == 0 && !File.Exists(Path.Combine(shaders, "DLSS5_Feed.fx")), "keine Einzeldateien mehr aktiv");
            Must(new FileInfo(Path.Combine(host, "dlss5-feed-host64.exe")).Length > 1000, "passender Helfer liegt in host64");
            Must(!Bundle.Outdated(g) && !g.Outdated.Contains(Bundle.Name) && !g.Outdated.Contains("Feeder"), "gilt als aktuell");
            Dictionary<string, string> cfg = FeedPanel.Read(FeedPanel.CfgPath(g));
            Must(cfg["panel_key"] == "119" && cfg["panel_mods"] == "0" && cfg["cast_mods"] == "4" && cfg["preset"] == "5", "F8 = Menü, Umschalt+F8 = Panel, übrige Einstellungen bleiben");
            OptimizeFeeder(g);
            cfg = FeedPanel.Read(FeedPanel.CfgPath(g));
            Must(cfg["cast_mods"] == "4" && cfg["panel_key"] == "119", "„Empfohlen einstellen“ belegt F8 nicht doppelt");
            bool normal = false;
            Bundle.Around(g, log, delegate { normal = !Bundle.Active(g) && File.Exists(Path.Combine(d, "dlss5-feed.addon32")); });
            Must(normal && Bundle.Active(g), "Arbeiten laufen auf den normalen Dateien, danach wieder an");
            File.AppendAllText(Path.Combine(host, "dlss5-feed-host64.exe"), "x");
            Must(Bundle.Outdated(g), "abweichender Helfer wird bemerkt");
            Bundle.Refresh(g, settings, log);
            Must(!Bundle.Outdated(g), "und aktualisiert");
            string diag = Diagnose(g);
            Must(diag.Contains("ReShade mit MFG: Feeder, Probe und Menü in einer Datei"), "Diagnose nennt den Build");

            Bundle.Disable(g, log);
            RefreshGameState(g);
            Must(!Bundle.Active(g) && g.FeedPresent, "zurückgeschaltet");
            Must(Equal(before, Snap(d)), "jede Datei ist wieder die ursprüngliche");
            DxvkTest(g, log);
            RefreshGameState(g);
            g.AntiCheat = "Test"; bool blocked = false;
            try { Bundle.Enable(g, log); } catch { blocked = true; }
            g.AntiCheat = null;
            Must(blocked && !Bundle.Active(g), "bei Anti-Cheat gesperrt");
            Bundle.Enable(g, log);
            RefreshGameState(g); RefreshList(g.Root);
            Console.WriteLine(bad == 0 ? "ERG Umschalten: alles in Ordnung" : "ERG Umschalten: " + bad + " Fehler");
        }

        // Auf DXVK umschalten und zurück; auch hier muss danach jede Datei wieder dieselbe sein
        void DxvkTest(GameEntry g, Action<string> log)
        {
            string src = Environment.GetEnvironmentVariable("MFG_DXVK_DIR"), d = g.ExeDir, api = g.Api;
            if (string.IsNullOrEmpty(src)) { Must(false, "DXVK-Build für den Test fehlt"); return; }
            Directory.CreateDirectory(Dxvk.Folder);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(Dxvk.Folder, Path.GetFileName(f)), true);
            settings.Set("mdx.tag", "mfg-dxvk-test"); settings.Save();
            g.Api = "DX9";
            Must(Dxvk.Ready && Dxvk.Suits(g) && !Dxvk.Active(g), "DXVK bereit");
            Dictionary<string, string> before = Snap(d);
            bool no = false; try { Dxvk.Enable(g, log); } catch { no = true; }
            Must(no && Equal(before, Snap(d)), "ohne „ReShade mit MFG“ abgelehnt, nichts verändert");
            Bundle.Enable(g, log);
            Dictionary<string, string> bundle = Snap(d);
            File.WriteAllText(Path.Combine(d, "d3d9.dll"), "fremd"); no = false; try { Dxvk.Enable(g, log); } catch { no = true; }
            File.Delete(Path.Combine(d, "d3d9.dll"));
            Must(no && Equal(bundle, Snap(d)), "fremde d3d9.dll bleibt unangetastet");
            Dxvk.Enable(g, log);
            RefreshGameState(g);
            Must(Dxvk.Active(g) && Bundle.Active(g) && Bundle.FeederOn(d) && g.HasReShade && g.FeedPresent && g.WrongProxy == null && Legacy.HasDgVoodoo(d), "DXVK an, ReShade und Feeder weiter erkannt");
            Must(File.Exists(Path.Combine(d, "mfg-reshade32.dll")) && !File.Exists(Path.Combine(d, "dxgi.dll")) && File.ReadAllText(Path.Combine(d, Dxvk.Layer)).Contains("mfg-reshade32.dll"), "ReShade liegt als Vulkan-Schicht bereit");
            Must(!g.Outdated.Contains(Dxvk.Name) && !g.Outdated.Contains(Bundle.Name), "gilt als aktuell");
            Must(Diagnose(g).Contains("DXVK mit MFG (DirectX 9"), "Diagnose nennt DXVK");
            bool normal = false;
            Bundle.Around(g, log, delegate { normal = !Dxvk.Active(g) && !Bundle.Active(g) && File.Exists(Path.Combine(d, "dxgi.dll")); });
            Must(normal && Dxvk.Active(g) && Bundle.Active(g), "Arbeiten an der Einrichtung schalten beides aus und wieder an");
            File.AppendAllText(Path.Combine(d, "d3d9.dll"), "x");
            Must(Dxvk.Outdated(g), "abweichendes DXVK wird bemerkt"); Dxvk.Refresh(g, settings, log); Must(!Dxvk.Outdated(g), "und aktualisiert");
            Dxvk.Disable(g, log);
            Must(!Dxvk.Active(g) && Bundle.Active(g) && Equal(bundle, Snap(d)), "zurück: jede Datei ist wieder die vorherige");
            Dxvk.Enable(g, log); Bundle.Disable(g, log);
            Must(!Dxvk.Active(g) && !Bundle.Active(g) && Equal(before, Snap(d)), "„ReShade mit MFG“ ausschalten nimmt DXVK mit zurück");
            Bundle.Enable(g, log); g.AntiCheat = "Test"; no = false; try { Dxvk.Enable(g, log); } catch { no = true; } g.AntiCheat = null;
            Must(no && !Dxvk.Active(g), "DXVK bei Anti-Cheat gesperrt");
            Bundle.Disable(g, log);
            // 64-Bit: ReShade liegt als d3d9.dll und macht Platz
            g.Is32 = false; string p = Path.Combine(d, "d3d9.dll"), x = Path.Combine(d, "dxgi.dll"), keep = Path.Combine(Path.GetDirectoryName(d), "keep.dll");
            File.Move(x, keep); File.Copy(settings.Get("rs.dll"), p);
            Dictionary<string, string> b64 = Snap(d);
            Bundle.Enable(g, log); Dxvk.Enable(g, log);
            Must(Dxvk.Active(g) && Bundle.Active(g) && Components.IsPe64(p) && File.Exists(Path.Combine(d, "mfg-reshade64.dll")), "64-Bit-Spiel: DXVK übernimmt d3d9.dll von ReShade");
            Bundle.Disable(g, log);
            Must(Equal(b64, Snap(d)), "64-Bit-Spiel: alles wieder wie vorher");
            File.Delete(p); File.Move(keep, x); g.Is32 = true; g.Api = api;
        }

        internal void Shots(string dir)
        {
            Location = Point.Empty;
            Wait(9000);
            string root = Path.Combine(dir, "Call of Duty 4");
            Directory.CreateDirectory(root);
            string exe = Path.Combine(root, "iw3sp.exe");
            File.Copy(@"C:\Windows\SysWOW64\notepad.exe", exe, true);
            GameEntry g = new GameEntry();
            g.Name = "Call of Duty 4: Modern Warfare"; g.Platform = "Steam"; g.Root = root; g.Exe = exe;
            g.Is32 = true; g.HasReShade = true; g.FeedPresent = true; g.Analyzed = true;
            games = new List<GameEntry> { g };
            cmbView.SelectedIndex = 2;
            RefreshList(root);
            foreach (ListViewItem it in lv.Items) it.Selected = true;
            Wait(500);
            Console.WriteLine("Spiel gewählt: " + (Selected() != null));
            BundleTest(g);
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en";
                OnDiagMenu(btnDiag, new MouseEventArgs(MouseButtons.Right, 1, 1, 1, 0));
                Wait(700);
                ToolStripDropDown m = lastMenu;
                int n = 0;
                foreach (ToolStripMenuItem q in m.Items.OfType<ToolStripMenuItem>().Where(x => x.HasDropDownItems).ToList())
                {
                    if (++n == 2) continue;
                    q.Select(); q.ShowDropDown();
                    q.DropDownItems[0].Select();
                    Wait(700);
                    Grab(Path.Combine(dir, "diagnose-" + lang + n + ".png"), new Rectangle(0, 0, 1900, 830));
                    q.HideDropDown();
                }
                m.Close();
            }
            I18n.En = false;
            toolUpdate = "v9.99"; PlaceVersion(); Wait(300);
            Grab(Path.Combine(dir, "update.png"), new Rectangle(0, 0, 700, 110));
        }
    }

    static class ShotsMain
    {
        [STAThread]
        static void Main(string[] a)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm();
            f.Shown += delegate
            {
                f.BeginInvoke(new MethodInvoker(delegate
                {
                    try { f.Shots(a[0]); } catch (Exception ex) { Console.WriteLine(ex); Environment.ExitCode = 1; }
                    Environment.Exit(Environment.ExitCode);
                }));
            };
            Application.Run(f);
        }
    }
}
