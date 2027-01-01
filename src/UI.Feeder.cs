// MFG Unlock Manager – Oberfläche: Feeder
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        // ================================================================ Ansicht / Feeder-Pfad
        static bool FeederCandidate(GameEntry g)
        {
            // alle Spiele ohne Frame Generation: ohne DLSS → Feeder, mit DLSS (Super Resolution) → RenoDX direkt
            return g.FeedPresent || g.FeedTag.Length > 0 || (!g.HasFg && !g.AddonInstalled);
        }

        bool FeederMode(GameEntry g)
        {
            if (g == null) return false;
            if (ViewMode == 1) return true;
            return ViewMode == 2 && !g.HasFg && !g.AddonInstalled && FeederCandidate(g);
        }

        bool InView(GameEntry g)
        {
            if (OnlyMods) return g.Mods.Count > 0;
            if (ViewMode == 0) return g.HasFg || g.AddonInstalled;
            if (ViewMode == 1) return FeederCandidate(g);
            return true;
        }

        int SortKey(GameEntry x)
        {
            if (ViewMode == 1) return x.FeedPresent ? 3 : (x.Analyzed && !x.Is32 && x.Api != "DX9" && x.Api != "?" ? 2 : x.Analyzed ? 1 : 0);
            return (int)StatusInfo.Of(x).State >= (int)St.Installed ? 2 : (x.AddonInstalled ? 1 : 0);
        }

        StatusInfo StatusFor(GameEntry g)
        {
            return FeederMode(g) ? FeederStatus.Of(g) : StatusInfo.Of(g);
        }

        void OnViewChanged()
        {
            if (easy) return;   // merkt sich nur die Wahl in der Profi-Ansicht
            int v = cmbView.SelectedIndex;
            settings.Set("view", v.ToString());
            settings.Save();
            lv.Columns[2].Text = v == 1 ? "API" : "FG-DLL";
            lv.Columns[3].Text = v == 1 ? "FEEDER-STATUS" : "MFG-STATUS";
            RefreshList();
            if (v != 0) AnalyzeForFeeder();
        }

        // Für Spiele ohne DLSS: EXE finden, Grafik-API und Bausteine prüfen (im Hintergrund)
        void AnalyzeForFeeder()
        {
            if (analyzing) return;
            List<GameEntry> todo = games.Where(x => !x.Analyzed && FeederCandidate(x)).ToList();
            if (todo.Count == 0) return;
            analyzing = true;
            new Thread(delegate ()
            {
                try
                {
                    int i = 0;
                    foreach (GameEntry g in todo)
                    {
                        i++;
                        int idx = i;
                        Ui(delegate { scanText = "Analysiere " + idx + "/" + todo.Count + " …"; header.Invalidate(); });
                        if (g.Exe == null) g.Exe = Util.GuessExe(g);
                        RefreshGameState(g);
                        if (!g.Analyzed) { g.Api = "?"; g.Analyzed = true; }
                    }
                }
                catch { }
                finally { Ui(delegate { analyzing = false; scanText = ""; RefreshList(); ScanCache.Save(games.ToList()); }); }
            }) { IsBackground = true }.Start();
        }

        // Spiel bringt DLSS (Super Resolution) mit → DLSS 5 direkt über RenoDX, Feeder nicht nötig
        internal static bool DirectRdx(GameEntry g) { return g.SrVersion != null && !g.FeedPresent && g.FeedTag.Length == 0 && !g.Is32; }

        void UpdateDetailFeeder(GameEntry g)
        {
            lblExe.Text = g.Exe != null ? Path.GetFileName(g.Exe) + "   (" + g.ExeDir + ")" : "keine EXE gefunden – bitte „Ändern…“";
            foreach (Control c in new Control[] { cmbMax, cmbForce, chkEnabled, chkFlip, chkTemporal, chkCeiling, chkOta, chkReplaceDll, btnIni }) c.Enabled = false;
            btnPause.Visible = false; btnOpti.Visible = false; cmbProxy.Visible = false;
            btnRoute.Visible = false; cmbRoute.Visible = false; btnFixFlip.Visible = false;
            cmbEngine.Visible = false; ckText[6].Width = 232; btnDll.Visible = false; btnPanel.Visible = false; btnDgv.Visible = false; btnMv.Visible = false;

            ReShadeRow(g, 2, "ReShade fehlt – wird beim Einrichten installiert", "Nur ReShade");
            bool needDgv = Legacy.NeedsDgVoodoo(g), hasDgv = Legacy.HasDgVoodoo(g.ExeDir);
            bool dxvk = Dxvk.Active(g), apiBad = needDgv && !g.Is32 && !Dxvk.Suits(g);   // 64-Bit-DX9 läuft über DXVK
            SetCheck(1, apiBad && !g.FeedPresent ? 0 : (g.Api == "?" || !g.Analyzed ? 2 : (needDgv && !hasDgv ? 2 : 1)),
                "Grafik-API: " + (g.Analyzed ? g.Api : "…") + (g.Is32 ? " · 32-Bit (Helfer host64)" : " · 64-Bit")
                + (needDgv ? (dxvk ? " · DXVK → Vulkan ✓" : hasDgv ? " · dgVoodoo2 → D3D11 ✓" : g.Is32 && (g.DgvWay || !Dxvk.Suits(g)) ? " · dgVoodoo2 wird eingerichtet" : " · DXVK wird eingerichtet") : ""));
            btnDgv.Visible = g.Is32 ? needDgv || hasDgv : dxvk || (Dxvk.Suits(g) && g.FeedPresent);
            btnDgv.Text = dxvk || !g.Is32 || (!hasDgv && !g.DgvWay && Dxvk.Suits(g)) ? "DXVK ▾" : hasDgv ? "dgVoodoo ▾" : "dgVoodoo2";
            SetCheck(2, g.FeedPresent ? 1 : 0, g.FeedPresent ? "Feeder " + (g.FeedTag.Length > 0 ? g.FeedTag : "(manuell)") + " · DLSS5_Feed.fx" : "Feeder-Addon noch nicht installiert");
            if (g.Is32)
            {
                string h = Path.Combine(g.ExeDir ?? "", "host64");
                bool hx = File.Exists(Path.Combine(h, Legacy.HostExe)), hd = File.Exists(Path.Combine(h, "nvngx_dlss.dll")), hn = File.Exists(Path.Combine(h, "nvngx_dlssnr.dll"));
                SetCheck(3, hx && hd ? 1 : 2, hx ? "host64: Helfer" + (hd ? " + nvngx_dlss.dll" : " – nvngx_dlss.dll fehlt") : "host64-Helfer wird eingerichtet");
                SetCheck(4, hn ? 1 : 2, hn ? "host64: nvngx_dlssnr.dll" : "host64: nvngx_dlssnr.dll wird geladen");
            }
            else
            {
                SetCheck(3, g.HasDlssBeside ? 1 : 2, g.HasDlssBeside ? "nvngx_dlss.dll neben der EXE" : "nvngx_dlss.dll fehlt – kommt aus deiner Bibliothek");
                SetCheck(4, g.HasDlssnr ? 1 : 2, g.HasDlssnr ? "nvngx_dlssnr.dll neben der EXE" : "nvngx_dlssnr.dll fehlt – kommt aus deiner Bibliothek");
            }
            bool hostConsumer = g.Is32 && Directory.Exists(Path.Combine(g.ExeDir ?? "", "host64")) && Directory.GetFiles(Path.Combine(g.ExeDir, "host64"), "*.addon64").Length > 0;
            if (hostConsumer) SetCheck(5, 1, "Neural-Consumer im Helfer (host64)");
            else if (g.Is32) SetCheck(5, 2, "Neural-Consumer (RenoDX) kommt nach host64");
            else if (g.Consumer != null) SetCheck(5, 1, "Neural-Consumer: " + g.Consumer);
            else if (g.StrayAddons.Count > 0) { SetCheck(5, 0, "Consumer liegt außerhalb des AddonPath"); btnPause.Visible = true; btnPause.Text = "In AddonPath holen"; }
            else SetCheck(5, 2, "Neural-Consumer fehlt – renodx-dlss5 aus deiner Bibliothek");
            SetCheck(6, g.MvProvider != null ? 1 : 2, g.MvProvider != null ? "Bewegungsvektoren: " + g.MvProvider : "Kein Bewegungsvektor-Effekt – LumeniteFX empfohlen");
            btnMv.Visible = g.ExeDir != null && (g.FeedPresent || g.FeedTag.Length > 0) && !DirectRdx(g);
            btnMv.Text = g.MvProvider != null ? "Vektoren ▾" : "LumeniteFX";
            SetTip(ckText[6], "Der Feeder braucht Bewegungsvektoren aus einem ReShade-Effekt (DLSS5_MV_PROVIDER):\n0 = qUINT/dh_uber_motion · 1 = iMMERSE Launchpad · 2 = VORT · 3 = LumeniteFX Kernel (empfohlen) · 4 = LumeniteFX QuantMotion\nDer Effekt muss im ReShade-Menü ÜBER „DLSS 5 Feed“ stehen.");
            if (g.Running && g.NrState == 1) SetCheck(7, 1, "DLSS 5 AKTIV (Feeder) · " + g.NrHotkey + " schaltet");
            else if (g.Running) SetCheck(7, 2, "Spiel läuft – wartet auf DLSS 5 (Pos1: „DLSS 5 Feed“ aktiv?)");
            else if (g.FeedPresent && FeedPanel.HostMode(g))
            {
                bool inGame;
                string desc = FeedPanel.Describe(g, out inGame);
                SetCheck(7, inGame ? 1 : 2, desc);
            }
            else SetCheck(7, -1, "Live-Status erscheint beim Spielen");
            SetTip(ckText[7], "");
            btnPanel.Visible = g.FeedPresent && FeedPanel.HostMode(g);

            btnInstall.Enabled = !apiBad && g.Exe != null;
            btnInstall.Text = g.FeedTag.Length > 0 ? "Feeder aktualisieren" : "DLSS 5 einrichten (Feeder)";
            btnUninstall.Enabled = g.FeedTag.Length > 0;
            if (DirectRdx(g))
            {
                bool rdx = RenoDX.Present(g);
                SetCheck(2, 1, "Spiel hat eigenes DLSS " + Util.VerText(g.SrVersion) + " – Feeder nicht nötig");
                SetCheck(3, 1, "nvngx_dlss.dll vom Spiel");
                SetCheck(5, rdx ? 1 : 2, rdx ? "RenoDX DLSS5 " + (g.RdxTag.Length > 0 ? RenoDX.ShortTag(g.RdxTag) : "(manuell)") + " · F6 schaltet" : "RenoDX DLSS5 wird direkt eingerichtet");
                SetCheck(6, -1, "Keine Bewegungsvektoren nötig – kommen vom Spiel-DLSS");
                SetTip(ckText[6], "");
                btnInstall.Enabled = g.Exe != null;
                btnInstall.Text = rdx ? (g.RdxTag.Length > 0 ? "RenoDX aktualisieren" : "RenoDX ersetzen") : "DLSS 5 einrichten (RenoDX)";
                btnUninstall.Enabled = g.RdxTag.Length > 0;
            }
            btnPlay.Text = g.Running ? "● läuft" : "▶ Starten";
            btnPlay.Enabled = !g.Running && g.Exe != null;
        }

        // Spiel mit eigenem DLSS: ReShade (falls nötig) + RenoDX DLSS5, ohne Feeder
        void DirectRdxSetup(GameEntry g)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (g.Exe == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (!g.Analyzed) RefreshGameState(g);
            if (!g.HasReShade || g.WrongProxy != null)
            {
                if (g.WrongProxy != null) { Components.FixReShadeProxy(g, Log); }
                else
                {
                    if (Components.ReShadeProxyFor(g.Api) == null) throw new Exception("Vulkan-Spiel: ReShade bitte zuerst über das offizielle Setup installieren („Nur ReShade“ › offizielles Setup), danach erneut einrichten.");
                    Cursor = Cursors.WaitCursor;
                    try
                    {
                        if (!File.Exists(settings.Get(g.Is32 ? "rs.dll32" : "rs.dll"))) Components.UpdateReShade(settings, Log);
                        Components.InstallReShadeOnly(g, settings, Log, null);
                    }
                    finally { Cursor = Cursors.Default; }
                    Log("✓ ReShade für " + g.Name + " installiert.");
                }
                ScanGame(g, true);
            }
            RdxInstall(g);
        }

        void Feeder32Setup(GameEntry g)
        {
            List<string> plan = new List<string>();
            Legacy.Setup32(g, settings, games.ToList(), Rtx40, Log, plan);
            if (Msg(this, "DLSS 5 für das 32-Bit-Spiel „" + g.Name + "“ einrichten:\n\n• " + string.Join("\n• ", plan.ToArray()) + "\n\nFortfahren?", "DLSS 5 (32-Bit)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Log("=== DLSS 5 per Feeder (32-Bit, host64): " + g.Name + " ===");
            bool r40 = Rtx40;
            List<GameEntry> lib = games.ToList();
            RunBg("DLSS 5 (32-Bit)", delegate
            {
                bool dxvk = Dxvk.Preferred(g, settings) && !Dxvk.Active(g);
                if (dxvk)
                    try
                    {
                        if (!Dxvk.Ready || settings.Get("mdx.tag").Length == 0) Dxvk.Update(settings, Log);
                        NeedBundle();
                    }
                    catch (Exception ex)
                    {
                        // Reserve: ohne DXVK geht es mit dgVoodoo2 weiter
                        dxvk = false;
                        settings.Set(Dxvk.WayKey(g), "dgv"); settings.Save();
                        Log("⚠ DXVK mit MFG ließ sich nicht laden (" + ex.Message + ") – dieses Spiel nimmt dgVoodoo2.");
                    }
                Legacy.Setup32(g, settings, lib, r40, Log, null);
                if (dxvk)
                {
                    RefreshGameState(g);
                    if (!Bundle.Active(g)) Bundle.Enable(g, Log);
                    Dxvk.Enable(g, Log);
                    Log("✓ Eingerichtet. Im Spiel: F8 öffnet das Menü, F7 schaltet DLSS 5. Läuft das Spiel mit DXVK nicht, gibt es unter „DXVK ▾“ dgVoodoo2 als Reserve.");
                    Ui(delegate { Guard(delegate { UpdateFiles(); ScanGame(g, true); RefreshList(g.Root); OptimizeFeeder(g); }); });
                    return;
                }
                Log("✓ Eingerichtet. Spiel starten, Pos1 → Bewegungsvektor-Effekt und darunter „DLSS 5 Feed“ aktivieren; F7 zeigt das DLSS-5-Panel.");
                Ui(delegate { UpdateFiles(); ScanGame(g, true); RefreshList(g.Root); });
            }, null);
        }

        void OnMv(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null || g.ExeDir == null) return;
            Action install = delegate
            {
                Guard(delegate
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    RunBg("LumeniteFX", delegate
                    {
                        Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
                        Lumenite.Install(g, settings, man, Log, Log, false);
                        Util.WriteManifest(g.ExeDir, man);
                        Log("✓ LumeniteFX Kernel eingerichtet. Im Spiel MSAA ausschalten; im ReShade-Menü (Pos1) steht der Kernel jetzt über „DLSS 5 Feed“.");
                        Ui(delegate { ScanGame(g, true); RefreshList(g.Root); });
                    }, null);
                });
            };
            if (g.MvProvider == null) { install(); return; }
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("LumeniteFX installieren / aktualisieren (Provider 3)").Click += delegate { install(); };
            m.Items.Add("Preset reparieren (Provider 3, Kernel vor DLSS 5 Feed)").Click += delegate
            {
                Guard(delegate { Lumenite.ConfigurePreset(g, Lumenite.Technique() + "@" + Lumenite.Fx, Log); });
            };
            ShowMenu(m, btnMv);
        }

        // Reserve: dgVoodoo2 statt DXVK. „ReShade mit MFG“ bleibt an, wenn es an war.
        void UseDgVoodoo(GameEntry g)
        {
            NotRunning(g);
            RunBg("dgVoodoo2", delegate { ToDgVoodoo(g); Ui(delegate { ScanGame(g, true); RefreshList(g.Root); }); }, null);
        }
        void ToDgVoodoo(GameEntry g)
        {
            settings.Set(Dxvk.WayKey(g), "dgv"); settings.Save();
            bool bundle = Bundle.Active(g);
            Dxvk.Disable(g, Log);
            if (!Legacy.HasDgVoodoo(g.ExeDir))
            {
                Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
                Legacy.InstallDgVoodoo(g, settings, man, Log, Log, false);
                Util.WriteManifest(g.ExeDir, man);
                if (bundle && !Bundle.Active(g)) Bundle.Enable(g, Log);
            }
            Log("✓ dgVoodoo2 eingerichtet (" + g.Api + " → Direct3D 11).");
        }

        void OnDgv(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null || g.ExeDir == null) return;
            if (Dxvk.Active(g) || !g.Is32 || (!Legacy.HasDgVoodoo(g.ExeDir) && !g.DgvWay && Dxvk.Suits(g)))
            {
                ContextMenuStrip x = new ContextMenuStrip();
                x.Items.Add(DxvkItem(g));
                x.Items.Add("DXVK-Einstellungen öffnen (dxvk.conf)").Click += delegate { Guard(delegate { Process.Start("notepad.exe", "\"" + Path.Combine(g.ExeDir, Dxvk.Conf) + "\""); }); };
                x.Items[1].Enabled = Dxvk.Active(g);
                if (g.Is32)
                {
                    x.Items.Add(new ToolStripSeparator());
                    ToolStripItem back = x.Items.Add("dgVoodoo2 nehmen (Reserve, falls DXVK Probleme macht)");
                    back.Enabled = !g.Running;
                    back.Click += delegate { Guard(delegate { UseDgVoodoo(g); }); };
                }
                ShowMenu(x, btnDgv);
                return;
            }
            if (!Legacy.HasDgVoodoo(g.ExeDir))
            {
                Guard(delegate { UseDgVoodoo(g); });
                return;
            }
            ContextMenuStrip m = new ContextMenuStrip();
            string conf = Path.Combine(g.ExeDir, "dgVoodoo.conf");
            bool wm = string.Equals(Ini.Read(conf, "DirectX", "dgVoodooWatermark"), "true", StringComparison.OrdinalIgnoreCase);
            m.Items.Add(wm ? "Wasserzeichen ausschalten" : "Wasserzeichen einschalten (zeigt, ob dgVoodoo2 läuft)").Click += delegate
            {
                Guard(delegate { Legacy.SetWatermark(g.ExeDir, !wm); Log("dgVoodoo2-Wasserzeichen " + (wm ? "aus." : "an – unten rechts im Spiel sichtbar, wenn dgVoodoo2 läuft.")); });
            };
            int vram = Legacy.VramOf(conf);
            ToolStripMenuItem vr = new ToolStripMenuItem("Grafikspeicher für das Spiel" + (vram > 0 ? ": " + (vram / 1024.0).ToString("0.#") + " GB" : ""));
            foreach (int gb in new[] { 1, 2, 4 })
            {
                int mb = gb * 1024;
                ToolStripMenuItem it = new ToolStripMenuItem(gb + " GB" + (gb == 4 ? " (schärfere Texturen, z. B. GTA IV)" : gb == 1 ? " (sicher für alte Spiele)" : ""));
                it.Checked = vram == mb;
                it.Click += delegate { Guard(delegate { NotRunning(g); Legacy.SetVram(g.ExeDir, mb); Log("dgVoodoo2 meldet dem Spiel jetzt " + (mb / 1024) + " GB Grafikspeicher. Bitte im Spiel die Texturqualität prüfen."); }); };
                vr.DropDownItems.Add(it);
            }
            m.Items.Add(vr);
            m.Items.Add("dgVoodoo-Einstellungen öffnen").Click += delegate
            {
                string cpl = Path.Combine(g.ExeDir, "dgVoodooCpl.exe");
                if (File.Exists(cpl)) { ProcessStartInfo psi = new ProcessStartInfo(cpl); psi.WorkingDirectory = g.ExeDir; Process.Start(psi); }
                else Log("dgVoodooCpl.exe fehlt neben der EXE.");
            };
            m.Items.Add("Empfohlene Einstellungen wiederherstellen").Click += delegate { Guard(delegate { Legacy.ConfigureDgVoodoo(conf); Log("dgVoodoo.conf: empfohlene Feeder-Einstellungen gesetzt."); }); };
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(DxvkItem(g));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("dgVoodoo2 entfernen").Click += delegate
            {
                Guard(delegate
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    int n = Legacy.RemoveDgVoodoo(g, Log);
                    if (n > 0) { settings.Set(Dxvk.WayKey(g), ""); settings.Save(); }   // nächstes Einrichten nimmt wieder DXVK
                    Log(n > 0 ? "dgVoodoo2 entfernt (" + n + " Dateien)." : "dgVoodoo2 wurde nicht von diesem Tool installiert – bitte von Hand entfernen.");
                    ScanGame(g, true);
                    RefreshList(g.Root);
                });
            };
            ShowMenu(m, btnDgv);
        }

        void FeederSetup(GameEntry g)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (settings.Get("feed.tag").Length == 0) throw new Exception("DLSS5-Feeder ist noch nicht heruntergeladen – bei „Komponenten“ auf „Update“ klicken.");
            if (!g.Analyzed) RefreshGameState(g);
            if (!ConfirmAntiCheat(g)) return;
            if (g.Is32) { Feeder32Setup(g); return; }
            Log("=== DLSS 5 per Feeder: " + g.Name + " ===");
            Components.SetupFeeder(g, settings, games.ToList(), Log, null);
            ScanGame(g, true);
            RefreshList(g.Root);
            if (Dxvk.Suits(g) && !Dxvk.Active(g)) { SetDxvk(g, true); return; }
            Log("✓ Feeder eingerichtet. Spiel starten und im ReShade-Menü (Pos1) den Bewegungsvektor-Effekt und direkt darunter „DLSS 5 Feed“ aktivieren.");
        }

        void RunFeederInstaller(GameEntry g)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            string src = Path.Combine(settings.Get("feed.root"), "Install-DLSS5Feeder.ps1");
            string dest = Path.Combine(g.ExeDir, "Install-DLSS5Feeder.ps1");
            if (Msg(this, "Der offizielle Installer des Feeder-Projekts wird neben die Spiel-EXE kopiert und in PowerShell gestartet. Er führt eigene Schritte aus (z. B. LumeniteFX, Consumer-Einstellungen) und fragt selbst nach.\n\nFortfahren?", "Feeder-Installer", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;
            File.Copy(src, dest, true);
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + dest + "\"");
            psi.WorkingDirectory = g.ExeDir;
            psi.UseShellExecute = true;
            Process.Start(psi);
            Log("Feeder-Installer gestartet. Danach hier „Scannen“, damit der Status aktualisiert wird.");
        }

        void OptiInstall(GameEntry g)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (g.Exe == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (settings.Get("opti.tag").Length == 0) throw new Exception("OptiScaler ist noch nicht geladen – bei „Komponenten“ auf „Update“ klicken.");
            if (!g.OptiInstalled && !ConfirmAntiCheat(g)) return;
            Log("=== OptiScaler: " + g.Name + " ===");
            Components.InstallOpti(g, settings, (string)cmbProxy.SelectedItem, Log, null);
            Log("✓ OptiScaler " + settings.Get("opti.tag") + " installiert. Menü im Spiel: Einfg (Insert). Bei DLSS-MFG in OptiScaler keine zusätzliche Frame Generation aktivieren.");
            ScanGame(g, false);
            RefreshList(g.Root);
        }

        // ---------------- Diagnose („Hat es funktioniert?“)
        static string ReadShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs)) return sr.ReadToEnd();
        }
    }
}
