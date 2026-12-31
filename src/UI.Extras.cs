// MFG Unlock Manager – Prüfung vor dem Start, Support-Paket, Treiber-Warnung, Spielprofile, FPS-Messung, Selbst-Update
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        // ================================================================ Treiber
        string driverText = "";
        Version driverVer;

        // Windows meldet z. B. 32.0.16.1664 → NVIDIA-Version 616.64 (letzte Ziffer des 3. Teils + 4. Teil)
        static Version NvDriver(string winVer)
        {
            string[] p = (winVer ?? "").Split('.');
            if (p.Length < 4 || p[2].Length == 0) return null;
            string d4 = p[3].PadLeft(4, '0');
            string s = p[2].Substring(p[2].Length - 1) + d4;   // "61664"
            int major, minor;
            if (s.Length != 5 || !int.TryParse(s.Substring(0, 3), out major) || !int.TryParse(s.Substring(3), out minor)) return null;
            return new Version(major, minor);
        }

        static string DriverName(Version v) { return v == null ? "?" : v.Major + "." + v.Minor.ToString("00"); }

        void CheckDriver()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, DriverVersion FROM Win32_VideoController"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        object n = mo["Name"], dv = mo["DriverVersion"];
                        if (n == null || n.ToString().IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0 || dv == null) continue;
                        driverVer = NvDriver(dv.ToString());
                        break;
                    }
                if (driverVer == null) return;
                driverText = "Treiber " + DriverName(driverVer);
                Log("NVIDIA-Treiber: " + DriverName(driverVer));
                foreach (string w in DriverIssues(null)) Log("⚠ " + w);
                Ui(delegate { header.Invalidate(); });
            }
            catch (Exception ex) { Log("Treiber-Erkennung fehlgeschlagen: " + ex.Message); }
        }

        // Bekannte Probleme zwischen Treiber und Komponenten (g == null: nur allgemeine)
        List<string> DriverIssues(GameEntry g)
        {
            List<string> r = new List<string>();
            if (driverVer == null) return r;
            if (driverVer.Major < 570)
                r.Add("Treiber " + DriverName(driverVer) + " ist zu alt für DLSS 4 / Multi Frame Generation – mindestens 570 installieren.");
            if (g == null) return r;
            bool rdx = RenoDX.Present(g) || g.Consumer == "RenoDX DLSS5";
            string tag = g.RdxTag.Length > 0 ? RenoDX.ShortTag(g.RdxTag) : "";
            if (rdx && driverVer >= new Version(616, 64) && (tag.StartsWith("4.6") || tag.StartsWith("4.7")))
                r.Add("Treiber " + DriverName(driverVer) + " + RenoDX DLSS5 " + tag + ": Die DLSS-5-Berechnung stürzt ab Treiber 616.64 im NVIDIA-Runtime ab. Abhilfe: RenoDX-Version „Neueste“ (ab 6.1) wählen oder Treiber 616.56.");
            return r;
        }

        // ================================================================ NVIDIA-Signaturprüfung (NGX)
        // Die angepasste RTX-40-nvngx_dlssnr.dll ist nicht mehr von NVIDIA signiert. Lädt NGX sie selbst
        // (z. B. im Feeder-Helfer host64), lehnt der Treiber sie ab: „nvLoadSignedLibraryW() failed … Signatur“.
        // Der bekannte Registry-Schalter EnableSignatureOverride (wie bei DLSSTweaks) erlaubt das – er betrifft
        // nur NVIDIAs eigene Prüfung der DLSS-DLLs, nicht Windows, und lässt sich wieder ausschalten.
        static readonly string[] NgxKeys = { @"SOFTWARE\NVIDIA Corporation\Global\NGXCore", @"SOFTWARE\WOW6432Node\NVIDIA Corporation\Global\NGXCore" };

        static bool SigOverrideOn()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(NgxKeys[0]))
                {
                    object v = k == null ? null : k.GetValue("EnableSignatureOverride");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        // Signaturfehler in den Logs eines Spiels (Spielordner + host64)?
        static bool SignatureRejected(GameEntry g)
        {
            if (g.ExeDir == null) return false;
            // RenoDX (v6+) lädt die angepasste nvngx_dlssnr.dll selbst und akzeptiert sie („custom runtime accepted“) –
            // die NGX-Zeilen „nvLoadSignedLibraryW() failed“ sind dann nur Rauschen vom NGX-Snippet-Scan.
            foreach (string f in new[] { Path.Combine(g.ExeDir, "host64", "ReShade.log"), Path.Combine(g.ExeDir, "ReShade.log") })
            {
                try { if (File.Exists(f) && LogParse.CustomRuntimeAccepted(ReadShared(f))) return false; }
                catch { }
            }
            foreach (string f in new[] { Path.Combine(g.ExeDir, "host64", "dlss5-feed-host.log"), Path.Combine(g.ExeDir, "host64", "ReShade.log"),
                Path.Combine(g.AddonDir ?? g.ExeDir, "dlss5-feed.log"), Path.Combine(g.ExeDir, "ReShade.log"), Path.Combine(g.ExeDir, "OptiScaler.log") })
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    string t = ReadShared(f);
                    if (Regex.IsMatch(t, @"nvLoadSignedLibraryW\(\) failed[^\r\n]*dlssnr", RegexOptions.IgnoreCase)) return true;
                }
                catch { }
            }
            return false;
        }

        // Schreibt/entfernt den Schalter mit Administratorrechten (UAC-Abfrage). true = erledigt
        bool SetSigOverride(bool on)
        {
            StringBuilder cmd = new StringBuilder("/c ");
            foreach (string k in NgxKeys)
            {
                if (cmd.Length > 3) cmd.Append(" & ");
                cmd.Append(on ? "reg add \"HKLM\\" + k + "\" /v EnableSignatureOverride /t REG_DWORD /d 1 /f"
                              : "reg delete \"HKLM\\" + k + "\" /v EnableSignatureOverride /f");
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmd.ToString());
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi)) { p.WaitForExit(15000); }
            }
            catch (Exception ex) { Log("Signatur-Schalter nicht geändert: " + ex.Message); return false; }
            bool now = SigOverrideOn();
            Log(now == on ? (on ? "✓ NVIDIA-Signaturprüfung für DLSS-DLLs gelockert (EnableSignatureOverride=1). Wirkt ab dem nächsten Spielstart." : "✓ NVIDIA-Signaturprüfung wieder normal (EnableSignatureOverride entfernt).")
                : "✗ Signatur-Schalter wurde nicht geändert (Administratorabfrage abgelehnt?).");
            return now == on;
        }

        bool AskSigOverride()
        {
            return Msg(this, "Der NVIDIA-Treiber lehnt die angepasste RTX-40-nvngx_dlssnr.dll ab, weil sie nicht mehr von NVIDIA signiert ist (im Feeder-Helfer lädt NGX sie selbst).\n\n"
                + "Abhilfe ist der Registry-Schalter „EnableSignatureOverride“ unter HKLM\\SOFTWARE\\NVIDIA Corporation\\Global\\NGXCore – derselbe, den z. B. DLSSTweaks nutzt. "
                + "Er betrifft nur NVIDIAs eigene Prüfung der DLSS-DLLs (nicht die Windows-Signaturprüfung) und gilt systemweit. "
                + "Spiele mit Anti-Cheat können veränderte DLSS-DLLs dann ebenfalls laden – dort keine fremden DLLs verwenden.\n\n"
                + "Rückgängig jederzeit: Rechtsklick auf „Diagnose“ › „NVIDIA-Signaturprüfung …“.\n\nJetzt setzen? (Windows fragt nach Administratorrechten)",
                "NVIDIA-Signaturprüfung", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        // ================================================================ Prüfung vor dem Start
        class PreCheck
        {
            public string Text;
            public bool Error;
            public Action Fix;
            public PreCheck(string t, bool err, Action fix) { Text = t; Error = err; Fix = fix; }
        }

        List<PreCheck> Preflight(GameEntry g)
        {
            List<PreCheck> r = new List<PreCheck>();
            RefreshGameState(g);
            // DLL frisch lesen – Spiel-Updates tauschen sie gern zurück
            List<string> dlls = g.Root != null ? Util.FindFiles(g.Root, Util.DllName, 10) : new List<string>();
            Version dv = Util.MaxVersion(dlls);
            Version min = dlls.Count > 0 ? dlls.Select(d => Util.GetVersion(d)).Where(v => v != null).DefaultIfEmpty(null).Min() : null;

            if (g.WrongProxy != null)
                r.Add(new PreCheck("ReShade liegt als " + g.WrongProxy + " im Ordner – das Spiel lädt es nie.", true, delegate { Components.FixReShadeProxy(g, Log); }));
            if (g.AddonInstalled && !g.HasReShade && g.WrongProxy == null)
                r.Add(new PreCheck("ReShade fehlt – das MFG-Addon wird nicht geladen.", true, null));
            if (g.AddonInstalled && min != null && min.Major < 310 && settings.Get("repl:" + g.Root) != "0")
                r.Add(new PreCheck("nvngx_dlssg.dll ist " + Util.VerText(min) + " (unter 310) – vermutlich von einem Spiel-Update oder anderen Tool zurückgetauscht.", true, delegate { ReplaceDllsNow(g); }));
            if (g.StrayAddons.Count > 0)
                r.Add(new PreCheck(string.Join(", ", g.StrayAddons.Select(x => Path.GetFileName(x)).ToArray()) + " liegt außerhalb des AddonPath und wird nicht geladen.", true, delegate
                {
                    foreach (string f in g.StrayAddons)
                    {
                        string dest = Path.Combine(g.AddonDir, Path.GetFileName(f));
                        if (!File.Exists(dest)) { File.Move(f, dest); Log("→ In AddonPath verschoben: " + Path.GetFileName(f)); }
                    }
                }));
            try
            {
                GoodState good = Profiles.Load(g);
                foreach (Deviation d in Profiles.Compare(g, good))
                {
                    Deviation dd = d;
                    r.Add(new PreCheck("Anders als im funktionierenden Stand: " + d.Text, true, dd.Fix == null ? null : (Action)delegate { dd.Fix(Log); }));
                }
            }
            catch { }
            if (g.FeedPresent)
            {
                int fm = FeedPanel.Mode(g);
                if (fm == 0) r.Add(new PreCheck("Feeder steht auf Modus „Inert“ – er macht nichts und startet den DLSS-5-Helfer nie.", true, delegate { FeedPanel.SetFullMode(g, Log); }));
                else if (fm == 1) r.Add(new PreCheck("Feeder steht auf „Transport test“ – nur ein Test ohne DLSS (linke Bildhälfte).", true, delegate { FeedPanel.SetFullMode(g, Log); }));
            }
            if (RenoDX.Present(g) && RenoDX.OptiNrEnabled(g.ExeDir))
                r.Add(new PreCheck("RenoDX DLSS5 und OptiScaler-DLSS-NR sind beide aktiv.", true, delegate { RenoDX.DisableOptiNr(g, Log); }));
            if (g.OptiInstalled && Components.OptiOrderProblem(g.ExeDir))
                r.Add(new PreCheck("OptiScaler und ReShade stören sich in der Ladereihenfolge (Menü/DLSS 5 fehlen sonst).", false, delegate { Components.FixOptiOrder(g, Log); }));
            if (g.AddonInstalled && g.IniFlip && g.IniForce >= 2)
                r.Add(new PreCheck("Software-Pacing ist an – " + g.IniForce + "x wird dann nicht erzwungen.", false, delegate
                {
                    string ini = Path.Combine(g.ExeDir, "ReShade.ini");
                    Dictionary<string, string> cur = Util.ReadIniSection(ini);
                    cur["ForceFlipMeteringOff"] = "0";
                    Util.WriteIniSection(ini, cur);
                    settings.Set("flipok:" + g.Root, "1");
                }));
            if (!SigOverrideOn() && SignatureRejected(g))
                r.Add(new PreCheck("Der NVIDIA-Treiber hat die angepasste nvngx_dlssnr.dll abgelehnt (Signatur) – DLSS 5 startet so nicht.", true, delegate
                {
                    if (AskSigOverride()) SetSigOverride(true);
                }));
            if ((g.FeedPresent || g.FeedTag.Length > 0) && !g.HasFg && g.MvProvider == null && !MainForm.DirectRdx(g))
                r.Add(new PreCheck("Kein Bewegungsvektor-Effekt – DLSS 5 bekommt Bewegungsvektoren = 0 (Schlieren).", true, delegate
                {
                    Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
                    Lumenite.Install(g, settings, man, Log, Log, false);
                    Util.WriteManifest(g.ExeDir, man);
                }));
            foreach (string w in DriverIssues(g))
                r.Add(new PreCheck(w, w.Contains("stürzt"), w.Contains("„Neueste“") && g.RdxTag.Length > 0 ? new Action(delegate
                {
                    settings.Set("rdx.pin", "");
                    settings.Set("rdx.tag", "");
                    RenoDX.Install(g, settings, Rtx40, Log, null);
                }) : null));
            return r;
        }

        // true = starten
        bool RunPreflight(GameEntry g)
        {
            if (settings.Get("preflight") == "0") return true;
            List<PreCheck> checks = Preflight(g);
            if (checks.Count == 0) { Log("✓ Prüfung vor dem Start: alles in Ordnung."); return true; }
            bool fixable = checks.Any(c => c.Fix != null);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Vor dem Start von „" + g.Name + "“ ist aufgefallen:");
            sb.AppendLine();
            foreach (PreCheck c in checks) sb.AppendLine((c.Error ? "✗ " : "⚠ ") + c.Text + (c.Fix != null ? "  [behebbar]" : ""));
            sb.AppendLine();
            sb.AppendLine(fixable ? "Ja = beheben und starten · Nein = trotzdem starten · Abbrechen" : "Ja/Nein = trotzdem starten · Abbrechen");
            DialogResult res = Msg(this, sb.ToString(), "Prüfung vor dem Start", MessageBoxButtons.YesNoCancel, checks.Any(c => c.Error) ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            if (res == DialogResult.Cancel) return false;
            if (res == DialogResult.Yes && fixable)
            {
                Cursor = Cursors.WaitCursor;
                try
                {
                    foreach (PreCheck c in checks)
                    {
                        if (c.Fix == null) continue;
                        try { c.Fix(); Log("✓ behoben: " + c.Text); }
                        catch (Exception ex) { Log("✗ nicht behoben: " + c.Text + " – " + ex.Message); }
                    }
                    settings.Save();
                    ScanGame(g, false);
                    RefreshList(g.Root);
                }
                finally { Cursor = Cursors.Default; }
            }
            return true;
        }

        // nvngx_dlssg.dll im Spiel sofort ersetzen (synchron; lädt die DLL bei Bedarf)
        int ReplaceDllsNow(GameEntry g)
        {
            if (!File.Exists(dllPath) || Util.GetVersion(dllPath) == null || Util.GetVersion(dllPath).Major < 310)
            {
                Components.UpdateDlssg(settings, CacheDir, Log);
                if (File.Exists(settings.Get("dll"))) dllPath = settings.Get("dll");
            }
            if (!File.Exists(dllPath)) throw new Exception("Keine neue nvngx_dlssg.dll im Tool.");
            Version nv = Util.GetVersion(dllPath);
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            int n = 0;
            foreach (string d in Util.FindFiles(g.Root, Util.DllName, 10))
            {
                Version v = Util.GetVersion(d);
                if (v != null && v >= nv) continue;
                if (!File.Exists(d + Util.BackupExt)) File.Copy(d, d + Util.BackupExt);
                File.Copy(dllPath, d, true);
                man[d] = "replaced|" + Util.Fingerprint(d);
                Log("  nvngx_dlssg.dll " + Util.VerText(v) + " → " + Util.VerText(nv) + ": " + d);
                n++;
            }
            Util.WriteManifest(g.ExeDir, man);
            settings.Set("repl:" + g.Root, "1");
            return n;
        }

        // ================================================================ Menü am Diagnose-Knopf (Rechtsklick)
        void OnDiagMenu(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            GameEntry g = Selected();
            if (g == null) return;
            ContextMenuStrip m = new ContextMenuStrip();
            MenuStyle.Head(m, "Prüfen");
            MenuStyle.Icon(m.Items.Add("Prüfung vor dem Start jetzt ausführen"), "\uE73E", Theme.Muted).Click += delegate
            {
                Guard(delegate
                {
                    List<PreCheck> c = Preflight(g);
                    ShowText("Prüfung – " + g.Name, c.Count == 0 ? "Alles in Ordnung." : string.Join("\r\n", c.Select(x => (x.Error ? "✗ " : "⚠ ") + x.Text + (x.Fix != null ? "  [beim Start behebbar]" : "")).ToArray()));
                });
            };
            MenuStyle.Icon(m.Items.Add("Live-Ansicht öffnen (aktualisiert sich jede Sekunde)"), "\uE7B3", Theme.Muted).Click += delegate { Guard(delegate { OpenLiveView(g); }); };
            MenuStyle.Icon(m.Items.Add("Support-Paket (ZIP) erstellen …"), "\uE7B8", Theme.Muted).Click += delegate { Guard(delegate { ExportSupportZip(g); }); };
            m.Items.Add(new ToolStripSeparator());
            MenuStyle.Head(m, "Dieses Spiel");
            QualityMenu(m, g);
            GoodMenu(m, g);
            HoldMenu(m, g);
            AltFgMenu(m, g);
            ToolStripMenuItem sh = new ToolStripMenuItem("Shader-Speicher leeren");
            ToolStripItem shGame = sh.DropDownItems.Add("Nur dieses Spiel …");
            shGame.Enabled = !g.Running && ShaderStore.For(g).Count > 0;
            shGame.Click += delegate { Guard(delegate { EmptyShaders(g, false); }); };
            sh.DropDownItems.Add("NVIDIA-Treiber (alle Spiele) …").Click += delegate { Guard(delegate { EmptyShaders(g, true); }); };
            m.Items.Add(MenuStyle.Icon(sh, "\uE75C", Theme.Muted));
            if (g.FeedPresent && FeedPanel.Mode(g) >= 0 && FeedPanel.Mode(g) != 2)
                MenuStyle.Icon(m.Items.Add("Feeder auf vollen DLSS-Pfad stellen (Mode = Full DLSS path)"), "\uE90F", Theme.Muted).Click += delegate { Guard(delegate { FeedPanel.SetFullMode(g, Log); }); };
            if (g.Is32 && Laa.Applicable(g.Exe))
            {
                bool laaOn = Laa.IsOn(g.Exe);
                ToolStripMenuItem laa = new ToolStripMenuItem(laaOn ? (Laa.ByTool(g.Exe) ? "4-GB-Modus ausschalten (Original-EXE zurück)" : "4-GB-Modus: EXE nutzt bereits 4 GB") : "4-GB-Modus für " + Path.GetFileName(g.Exe) + " einschalten …");
                laa.Enabled = !laaOn || Laa.ByTool(g.Exe);
                laa.Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
                        if (laaOn) { Laa.Disable(g.Exe, Log); return; }
                        if (g.AntiCheat != null || ExeHint(g.Exe).Contains("Mehrspieler"))
                            throw new Exception("Nicht für Mehrspieler-/Anti-Cheat-EXEs: eine veränderte EXE kann online zu einer Sperre führen. Erst über „▶ Starten“ › „Spiel-EXE“ die Einzelspieler-EXE wählen.");
                        if (Msg(this, "4-GB-Modus für " + Path.GetFileName(g.Exe) + " einschalten?\n\n"
                            + "Das setzt ein einzelnes Bit in der EXE („Large Address Aware“). Das 32-Bit-Spiel kann dann 4 statt 2 GB nutzen – genug, damit ReShade große Effekte wie DLSS5_Feed.fx übersetzen kann.\n\n"
                            + "• Die Original-EXE wird gesichert (.mfgbak) und lässt sich hier jederzeit zurückholen.\n"
                            + "• Nur für Einzelspieler verwenden – nie für Online-Spiele mit Anti-Cheat.\n"
                            + "• Manche Steam-EXEs mit Kopierschutz starten danach nicht mehr – dann hier wieder ausschalten.\n"
                            + "• „Dateien überprüfen“ in Steam oder ein Spiel-Update macht die Änderung rückgängig.",
                            "4-GB-Modus", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        Laa.Enable(g.Exe, Log);
                    });
                };
                m.Items.Add(MenuStyle.Icon(laa, "\uE950", Theme.Muted));
            }
            MenuStyle.Icon(m.Items.Add("Spielprofil exportieren …"), "\uEDE1", Theme.Muted).Click += delegate { Guard(delegate { ExportProfile(g); }); };
            MenuStyle.Icon(m.Items.Add("Spielprofil importieren …"), "\uE8B5", Theme.Muted).Click += delegate { Guard(delegate { ImportProfile(g); }); };
            m.Items.Add(new ToolStripSeparator());
            MenuStyle.Head(m, "Einblendung im Spiel");
            StatusMenu(m, g);
            ToolStripMenuItem fpsItem = new ToolStripMenuItem("FPS-Anzeige im Spiel (über MFG Probe)");
            ProbeInfo live = null;
            try { live = Probe.ForGame(g); } catch { }
            fpsItem.Enabled = Probe.Alive(live);
            fpsItem.Click += delegate { Probe.ShowFps(live, settings.Get("probe.fps") != "1"); settings.Set("probe.fps", settings.Get("probe.fps") == "1" ? "0" : "1"); settings.Save(); };
            m.Items.Add(MenuStyle.Icon(fpsItem, "\uEC4A", Theme.Muted));
            bool probeIn = Probe.Installed(g);
            bool bundled = Bundle.Active(g);   // eingebaut: nichts einzeln zu verwalten
            if (probeIn && !bundled)
                MenuStyle.Icon(m.Items.Add("MFG Probe hier aktualisieren"), "\uE72C", Theme.Muted).Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
                        if (settings.Get("upd.repo").Length > 0) Probe.Update(settings, Log);
                        if (Probe.Outdated(g, settings)) Probe.Refresh(g, settings, Log);
                        else Log("MFG Probe in " + g.Name + " ist aktuell (" + settings.Get("probe.tag") + ").");
                    });
                };
            if (bundled) { }
            else if (probeIn)
                MenuStyle.Icon(m.Items.Add("MFG Probe aus diesem Spiel entfernen"), "\uE74D", Theme.Muted).Click += delegate { Guard(delegate { Log("MFG Probe entfernt (" + Probe.Remove(g, Log) + " Datei)."); RefreshGameState(g); UpdateDetail(); }); };
            else if (g.HasReShade && Probe.Available(settings, g.Is32))
                MenuStyle.Icon(m.Items.Add("MFG Probe hier installieren (Live-Status + Vollbild-Einblendung)"), "\uE896", Theme.Muted).Click += delegate
                {
                    Guard(delegate
                    {
                        Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
                        Probe.Install(g, settings, man, Log, false);
                        Util.WriteManifest(g.ExeDir, man);
                        RefreshGameState(g); UpdateDetail();
                    });
                };
            else if (g.HasReShade)
            {
                ToolStripMenuItem pi = new ToolStripMenuItem(settings.Get("upd.repo").Length > 0 ? "MFG Probe laden (aus dem Tool-Release)" : "MFG Probe: erst Update-Quelle (GitHub-Repo) eintragen");
                pi.Enabled = settings.Get("upd.repo").Length > 0;
                pi.Click += delegate { Guard(delegate { if (!Probe.Update(settings, Log)) Log("MFG Probe: im Release von " + settings.Get("upd.repo") + " nicht gefunden."); }); };
                m.Items.Add(MenuStyle.Icon(pi, "\uE896", Theme.Muted));
            }
            m.Items.Add(new ToolStripSeparator());
            MenuStyle.Head(m, "Windows");
            bool sig = SigOverrideOn();
            ToolStripMenuItem sigItem = new ToolStripMenuItem(sig ? "NVIDIA-Signaturprüfung wieder normal stellen" : "NVIDIA-Signaturprüfung für DLSS-DLLs lockern (RTX-40-DLSS-5) …");
            sigItem.Click += delegate { if (sig) SetSigOverride(false); else if (AskSigOverride()) SetSigOverride(true); };
            m.Items.Add(MenuStyle.Icon(sigItem, "\uEA18", Theme.Muted));
            ShowMenu(m, btnDiag);
        }

        // ================================================================ Support-Paket
        void ExportSupportZip(GameEntry g)
        {
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt.");
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "ZIP|*.zip";
            d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            d.FileName = "MFG-Support_" + Regex.Replace(g.Name, @"[^\w\-]+", "_") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".zip";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            RefreshGameState(g);
            if (File.Exists(d.FileName)) File.Delete(d.FileName);
            int files = 0;
            using (ZipArchive z = ZipFile.Open(d.FileName, ZipArchiveMode.Create))
            {
                Action<string, string> text = (name, content) =>
                {
                    ZipArchiveEntry en = z.CreateEntry(name);
                    using (StreamWriter w = new StreamWriter(en.Open(), new UTF8Encoding(true))) w.Write(content);
                };
                StringBuilder info = new StringBuilder();
                info.AppendLine("MFG Unlock Manager " + Program.AppVersion);
                info.AppendLine("Erstellt: " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss"));
                info.AppendLine("Windows: " + Environment.OSVersion.VersionString);
                info.AppendLine("GPU: " + gpuText + "   " + driverText);
                info.AppendLine("Komponenten: Addon " + settings.Get("addon.tag") + " · DLL " + (File.Exists(dllPath) ? Util.VerText(Util.GetVersion(dllPath)) : "–") + " · OptiScaler " + settings.Get("opti.tag")
                    + " · ReShade " + settings.Get("rs.ver") + " · Feeder " + settings.Get("feed.tag") + " · Bridge " + settings.Get("bridge.tag") + " · RenoDX " + settings.Get("rdx.tag") + (settings.Get("rdx.pin").Length > 0 ? " (fest " + settings.Get("rdx.pin") + ")" : ""));
                info.AppendLine("Spiel: " + g.Name + " (" + g.Platform + ")   Ordner: " + g.Root);
                info.AppendLine("DLSS-5-Weg: " + (RenoDX.Possible(g) ? EngineFor(g) : "–") + "   Ersetzen der DLL: " + (settings.Get("repl:" + g.Root).Length > 0 ? settings.Get("repl:" + g.Root) : "Standard"));
                foreach (string w in DriverIssues(g)) info.AppendLine("⚠ " + w);
                text("Info.txt", info.ToString());
                text("Diagnose.txt", I18n.T(Diagnose(g)));
                text("Protokoll.txt", txtLog.Text);

                // Dateiliste: DLLs/Add-ons neben der EXE mit Version
                StringBuilder fl = new StringBuilder();
                foreach (string f in Directory.GetFiles(g.ExeDir).OrderBy(x => x))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".dll" && !ext.StartsWith(".addon") && ext != ".asi" && ext != ".mfgbak" && ext != ".ini" && ext != ".cfg" && ext != ".log") continue;
                    FileInfo fi = new FileInfo(f);
                    string ver = "";
                    try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(f); ver = (v.ProductName ?? "") + " " + (v.FileVersion ?? ""); } catch { }
                    fl.AppendLine(Path.GetFileName(f).PadRight(44) + fi.Length.ToString().PadLeft(12) + "  " + fi.LastWriteTime.ToString("dd.MM.yyyy HH:mm") + "  " + ver.Trim());
                }
                text("Dateiliste.txt", fl.ToString());

                List<string> dirs = new List<string> { g.ExeDir };
                if (g.AddonDir != null) dirs.Add(g.AddonDir);
                foreach (string dd in dirs.ToList())
                {
                    string h = Path.Combine(dd, "host64");
                    if (Directory.Exists(h)) dirs.Add(h);
                }
                string[] names = { "ReShade.log", "ReShade64.log", "ReShade32.log", "ReShade.ini", "ReShadePreset.ini", "OptiScaler.log", "OptiScaler.ini",
                    "dlss5-feed.log", "dlss5-feed.cfg", "dlss5-feed-host.log", "dlss5-bridge.log", "MFGUnlock.manifest", "dlss5-dlss-update.json" };
                HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string dd in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
                    foreach (string n in names)
                    {
                        string p = Path.Combine(dd, n);
                        if (!File.Exists(p) || !done.Add(p) || new FileInfo(p).Length > 20 * 1024 * 1024) continue;
                        string rel = (dd.Equals(g.ExeDir, StringComparison.OrdinalIgnoreCase) ? "" : Path.GetFileName(dd) + "/") + n;
                        try
                        {
                            ZipArchiveEntry en = z.CreateEntry("Spiel/" + rel);
                            using (FileStream src = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (Stream dst = en.Open()) src.CopyTo(dst);
                            files++;
                        }
                        catch { }
                    }
                string last = settings.Get("lastSession");
                if (last.Length > 0 && Directory.Exists(last) && Path.GetFileName(last).StartsWith(Regex.Replace(g.Name, @"[^\w\-]+", "_")))
                {
                    string rep = Path.Combine(last, "Sitzungsbericht.txt");
                    if (File.Exists(rep)) { z.CreateEntryFromFile(rep, "Letzte-Sitzung/Sitzungsbericht.txt"); files++; }
                    foreach (string csv in Directory.GetFiles(last, "fps*.csv"))
                        if (new FileInfo(csv).Length < 30 * 1024 * 1024) { z.CreateEntryFromFile(csv, "Letzte-Sitzung/" + Path.GetFileName(csv)); files++; }
                }
            }
            Log("✓ Support-Paket erstellt (" + files + " Dateien + Diagnose): " + d.FileName);
            Process.Start("explorer.exe", "/select,\"" + d.FileName + "\"");
        }

        // ================================================================ Spielprofile
        void ExportProfile(GameEntry g)
        {
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt.");
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["format"] = 1;
            p["tool"] = Program.AppVersion;
            p["game"] = g.Name;
            p["exe"] = g.Exe != null && g.Exe.StartsWith(g.Root, StringComparison.OrdinalIgnoreCase) ? g.Exe.Substring(g.Root.Length).TrimStart('\\') : "";
            string rsIni = Path.Combine(g.ExeDir, "ReShade.ini");
            if (File.Exists(rsIni))
            {
                Dictionary<string, string> mfg = Util.ReadIniSection(rsIni);
                if (mfg.Count > 0) p["mfg"] = mfg;
                string ko = Ini.Read(rsIni, "INPUT", "KeyOverlay");
                if (ko != null) p["reshadeKey"] = ko;
            }
            string engine = settings.Get("engine:" + g.Root);
            if (engine.Length > 0) p["engine"] = engine;
            string repl = settings.Get("repl:" + g.Root);
            if (repl.Length > 0) p["replaceDll"] = repl;
            string optiIni = Path.Combine(g.ExeDir, "OptiScaler.ini");
            if (File.Exists(optiIni))
            {
                Dictionary<string, string> o = new Dictionary<string, string>();
                string v = Components.ReadIniValue(optiIni, "ShortcutKey"); if (v != null) o["ShortcutKey"] = v;
                v = Ini.Read(optiIni, "DlssNr", "ToggleKey"); if (v != null) o["ToggleKey"] = v;
                v = Ini.Read(optiIni, "DlssNr", "Enabled"); if (v != null) o["DlssNrEnabled"] = v;
                v = Components.ReadIniValue(optiIni, "LoadReshade"); if (v != null) o["LoadReshade"] = v;
                if (o.Count > 0) p["optiscaler"] = o;
            }
            string cfg = FeedPanel.CfgPath(g);
            if (cfg != null && File.Exists(cfg))
            {
                Dictionary<string, string> c = FeedPanel.Read(cfg).Where(kv => kv.Key == "host_window" || kv.Key.StartsWith("cast_")).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (c.Count > 0) p["feederPanel"] = c;
                HotKey t = FeedPanel.ReadToggle(g);
                if (t != null) p["feederToggle"] = t.ToReShade();
            }
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "MFG-Profil|*.mfgprofile.json|JSON|*.json";
            d.InitialDirectory = Path.Combine(Settings.Dir, "profiles");
            Directory.CreateDirectory(d.InitialDirectory);
            d.FileName = Regex.Replace(g.Name, @"[^\w\-]+", "_") + ".mfgprofile.json";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string json = new JavaScriptSerializer().Serialize(p);
            File.WriteAllText(d.FileName, PrettyJson(json), new UTF8Encoding(false));
            Log("✓ Profil gespeichert: " + d.FileName + " (" + (p.Count - 4) + " Bereiche)");
        }

        static string PrettyJson(string json)
        {
            StringBuilder sb = new StringBuilder();
            int ind = 0;
            bool q = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) q = !q;
                if (q) { sb.Append(c); continue; }
                if (c == '{' || c == '[') { sb.Append(c).Append("\r\n").Append(new string(' ', ++ind * 2)); }
                else if (c == '}' || c == ']') { sb.Append("\r\n").Append(new string(' ', --ind * 2)).Append(c); }
                else if (c == ',') { sb.Append(c).Append("\r\n").Append(new string(' ', ind * 2)); }
                else if (c == ':') sb.Append(": ");
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static Dictionary<string, string> Strs(object o)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            IDictionary<string, object> d = o as IDictionary<string, object>;
            if (d != null) foreach (KeyValuePair<string, object> kv in d) if (kv.Value != null) r[kv.Key] = kv.Value.ToString();
            return r;
        }

        void ImportProfile(GameEntry g)
        {
            if (g.ExeDir == null) throw new Exception("Keine Spiel-EXE bekannt.");
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            OpenFileDialog d = new OpenFileDialog();
            d.Filter = "MFG-Profil|*.mfgprofile.json;*.json";
            d.InitialDirectory = Path.Combine(Settings.Dir, "profiles");
            if (d.ShowDialog(this) != DialogResult.OK) return;
            IDictionary<string, object> p = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(d.FileName)) as IDictionary<string, object>;
            if (p == null || !p.ContainsKey("format")) throw new Exception("Keine gültige Profildatei.");
            string name = p.ContainsKey("game") ? p["game"].ToString() : "?";
            if (!string.Equals(name, g.Name, StringComparison.OrdinalIgnoreCase)
                && Msg(this, "Das Profil gehört zu „" + name + "“, ausgewählt ist „" + g.Name + "“. Trotzdem übernehmen?", "Profil importieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            List<string> done = new List<string>(), skipped = new List<string>();
            string rsIni = Path.Combine(g.ExeDir, "ReShade.ini");
            object o;
            if (p.TryGetValue("mfg", out o))
            {
                if (File.Exists(rsIni) && g.AddonInstalled) { Util.WriteIniSection(rsIni, Strs(o)); done.Add("MFG-Einstellungen"); }
                else skipped.Add("MFG-Einstellungen (MFG-Addon ist nicht installiert)");
            }
            if (p.TryGetValue("reshadeKey", out o))
            {
                if (File.Exists(rsIni)) { Ini.Write(rsIni, "INPUT", "KeyOverlay", o.ToString(), true); done.Add("ReShade-Menütaste"); }
                else skipped.Add("ReShade-Menütaste (kein ReShade)");
            }
            if (p.TryGetValue("engine", out o)) { settings.Set("engine:" + g.Root, o.ToString()); done.Add("DLSS-5-Weg (" + o + ")"); }
            if (p.TryGetValue("replaceDll", out o)) { settings.Set("repl:" + g.Root, o.ToString()); done.Add("DLL-Ersetzen"); }
            if (p.TryGetValue("optiscaler", out o))
            {
                string optiIni = Path.Combine(g.ExeDir, "OptiScaler.ini");
                if (File.Exists(optiIni))
                {
                    Dictionary<string, string> v = Strs(o);
                    string s;
                    if (v.TryGetValue("ShortcutKey", out s)) Components.SetIniKey(optiIni, "ShortcutKey", s);
                    if (v.TryGetValue("ToggleKey", out s)) Ini.Write(optiIni, "DlssNr", "ToggleKey", s, false);
                    if (v.TryGetValue("DlssNrEnabled", out s)) Ini.Write(optiIni, "DlssNr", "Enabled", s, false);
                    if (v.TryGetValue("LoadReshade", out s)) Components.SetIniKey(optiIni, "LoadReshade", s);
                    done.Add("OptiScaler-Tasten");
                }
                else skipped.Add("OptiScaler-Einstellungen (OptiScaler ist nicht installiert)");
            }
            if (p.TryGetValue("feederPanel", out o) || p.ContainsKey("feederToggle"))
            {
                string cfg = FeedPanel.CfgPath(g);
                if (cfg != null)
                {
                    if (o != null && p.ContainsKey("feederPanel")) { FeedPanel.Write(cfg, Strs(p["feederPanel"])); done.Add("Feeder-Panel"); }
                    object t;
                    if (p.TryGetValue("feederToggle", out t))
                    {
                        try { FeedPanel.SetToggle(g, HotKey.ParseReShade(t.ToString()), Log); done.Add("Feeder DLSS-5-Taste"); }
                        catch (Exception ex) { skipped.Add("Feeder DLSS-5-Taste (" + ex.Message + ")"); }
                    }
                }
                else skipped.Add("Feeder-Einstellungen (Feeder ist nicht eingerichtet)");
            }
            settings.Save();
            ScanGame(g, false);
            RefreshList(g.Root);
            Log("✓ Profil übernommen: " + (done.Count > 0 ? string.Join(", ", done.ToArray()) : "nichts"));
            if (skipped.Count > 0) Log("  Übersprungen: " + string.Join(" · ", skipped.ToArray()) + " – nach dem Installieren der Komponente das Profil erneut importieren.");
        }

        // ================================================================ FPS-Messung (PresentMon)
        void StartFps(GameEntry g)
        {
            if (settings.Get("fps") != "1" || g.Exe == null) return;
            string exeName = Path.GetFileName(g.Exe);
            string csv = Path.Combine(Settings.Dir, "sessions", "fps_" + Regex.Replace(g.Name, @"[^\w\-]+", "_") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
            g.FpsCsv = csv;
            Thread t = new Thread(delegate ()
            {
                try
                {
                    string pm = settings.Get("pm.exe");
                    if (!File.Exists(pm)) { Components.UpdatePresentMon(settings, Log); pm = settings.Get("pm.exe"); }
                    Directory.CreateDirectory(Path.GetDirectoryName(csv));
                    ProcessStartInfo psi = new ProcessStartInfo(pm, "--process_name \"" + exeName + "\" --output_file \"" + csv + "\" --terminate_on_proc_exit --stop_existing_session --session_name MFGUnlockManager");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";                 // PresentMon braucht Administratorrechte für die Messung
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    Process.Start(psi);
                    Log("⏱ FPS-Messung läuft (PresentMon) – Ergebnis im Sitzungsbericht.");
                }
                catch (Exception ex)
                {
                    g.FpsCsv = null;
                    Log("FPS-Messung nicht gestartet: " + ex.Message);
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        class FpsResult { public double Avg, Low1, Base; public int Frames; public double Seconds; public string Column; }

        static FpsResult ParseFps(string csv, int mult)
        {
            // Warten, bis PresentMon die Datei fertig geschrieben hat
            long last = -1;
            for (int i = 0; i < 10; i++)
            {
                long len = File.Exists(csv) ? new FileInfo(csv).Length : -1;
                if (len > 0 && len == last) break;
                last = len;
                Thread.Sleep(400);
            }
            if (!File.Exists(csv)) return null;
            List<double> ms = new List<double>();
            string col = null;
            using (FileStream fs = new FileStream(csv, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs))
            {
                string head = sr.ReadLine();
                if (head == null) return null;
                string[] h = head.Split(',');
                int idx = -1;
                foreach (string c in new[] { "MsBetweenDisplayChange", "DisplayedTime", "MsBetweenPresents", "FrameTime" })
                {
                    idx = Array.FindIndex(h, x => x.Trim().Equals(c, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) { col = c; break; }
                }
                if (idx < 0) return null;
                string line;
                System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
                while ((line = sr.ReadLine()) != null)
                {
                    string[] f = line.Split(',');
                    double v;
                    if (f.Length > idx && double.TryParse(f[idx], System.Globalization.NumberStyles.Float, inv, out v) && v > 0.05 && v < 1000) ms.Add(v);
                }
            }
            if (ms.Count < 60) return null;
            FpsResult r = new FpsResult();
            r.Column = col;
            r.Frames = ms.Count;
            r.Seconds = ms.Sum() / 1000.0;
            r.Avg = ms.Count / r.Seconds;
            List<double> sorted = ms.OrderBy(x => x).ToList();
            double p99 = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99))];
            r.Low1 = 1000.0 / p99;
            r.Base = mult > 1 ? r.Avg / mult : 0;
            return r;
        }

        string FpsReport(GameEntry g)
        {
            if (string.IsNullOrEmpty(g.FpsCsv)) return null;
            FpsResult r = ParseFps(g.FpsCsv, g.MfgLive);
            g.FpsCsv = null;
            if (r == null) return "FPS-Messung: keine verwertbaren Daten (PresentMon nicht gestartet, Admin-Abfrage abgelehnt oder Spiel zu kurz).";
            string s = "FPS (angezeigt): Ø " + r.Avg.ToString("0") + " · 1%-Low " + r.Low1.ToString("0") + " · " + r.Frames + " Bilder in " + (int)(r.Seconds / 60) + " min " + (int)(r.Seconds % 60) + " s";
            if (r.Base > 0) s += "   →   gerendert ca. " + r.Base.ToString("0") + " FPS bei MFG " + g.MfgLive + "x (" + r.Base.ToString("0") + " → " + r.Avg.ToString("0") + ")";
            return s;
        }

        // ================================================================ Selbst-Update
        void OnCheckMenu(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            ContextMenuStrip m = new ContextMenuStrip();
            string repo = settings.Get("upd.repo");
            ToolStripItem now = m.Items.Add("Tool jetzt aktualisieren" + (repo.Length > 0 ? " (" + repo + ")" : ""));
            now.Enabled = repo.Length > 0;
            now.Click += delegate { RunBg("Tool-Update", delegate { CheckSelfUpdate(true); }, null); };
            m.Items.Add("Quelle für Tool-Updates festlegen …").Click += delegate
            {
                string v = Prompt("GitHub-Repository mit den Releases dieses Tools (z. B. deinname/MFG-Unlock-Manager):", "Tool-Update", repo);
                if (v == null) return;
                v = Regex.Replace(v.Trim(), @"^https?://github\.com/", "").Trim('/');
                settings.Set("upd.repo", v);
                settings.Set("upd.off", v.Length == 0 ? "1" : "0");
                settings.Save();
                Log(v.Length > 0 ? "Tool-Updates kommen jetzt aus " + v + " (Version " + Program.AppVersion + " installiert)." : "Tool-Updates ausgeschaltet.");
            };
            if (toolUpdate != null) m.Items.Add("Komponenten nach Updates durchsuchen").Click += delegate { CheckUpdates(); };
            ToolStripMenuItem fsrc = new ToolStripMenuItem("DLSS5-Feeder-Quelle");
            bool ownFeed = settings.Get("feed.source") == "own";
            ToolStripMenuItem fo = new ToolStripMenuItem("Offizielles Release (jlrouzies-fr)");
            fo.Checked = !ownFeed;
            fo.Click += delegate { settings.Set("feed.source", "official"); settings.Set("feed.tag", ""); settings.Save(); Log("Feeder kommt wieder aus dem offiziellen Release – „Updates suchen“ lädt ihn."); };
            ToolStripMenuItem fb = new ToolStripMenuItem("Eigener Build (aus " + (repo.Length > 0 ? repo : "dem Tool-Repo") + ", mit eigenen Anpassungen)");
            fb.Checked = ownFeed;
            fb.Enabled = repo.Length > 0;
            fb.Click += delegate { settings.Set("feed.source", "own"); settings.Set("feed.tag", ""); settings.Save(); Log("Feeder kommt jetzt aus dem eigenen Build – „Updates suchen“ lädt ihn, danach im Spiel „DLSS 5 einrichten“ erneut ausführen."); };
            fsrc.DropDownItems.Add(fo);
            fsrc.DropDownItems.Add(fb);
            m.Items.Add(fsrc);
            ToolStripMenuItem cat = new ToolStripMenuItem("Bausteinliste (Quellen und Fassungen)");
            cat.DropDownItems.Add("Ansehen").Click += delegate { ShowText("Bausteinliste", Catalog.Describe()); };
            cat.DropDownItems.Add(new ToolStripSeparator());
            foreach (CatalogEntry ce in Catalog.Data.Parts.Values)
            {
                CatalogEntry c = ce;
                ToolStripMenuItem ci = new ToolStripMenuItem(c.Name);
                ci.Checked = Catalog.IsOwn(c.Key);
                ci.DropDownItems.Add("Andere Quelle festlegen …").Click += delegate { Guard(delegate { OwnSource(c, true); }); };
                ci.DropDownItems.Add("Feste Fassung festlegen …").Click += delegate { Guard(delegate { OwnSource(c, false); }); };
                ToolStripItem back = ci.DropDownItems.Add("Wieder wie in der Liste");
                back.Enabled = ci.Checked;
                back.Click += delegate { Guard(delegate { Catalog.SetOwn(c.Key, "", ""); Log("Bausteinliste: " + c.Name + " wieder wie in der Liste – „Updates suchen“ übernimmt es."); }); };
                cat.DropDownItems.Add(ci);
            }
            m.Items.Add(cat);
            MirrorMenu(m.Items);
            ToolStripMenuItem st = new ToolStripMenuItem("Beim Start nach Tool-Updates suchen");
            st.Checked = settings.Get("upd.startup") != "0";
            st.Click += delegate { settings.Set("upd.startup", st.Checked ? "0" : "1"); settings.Save(); };
            m.Items.Add(st);
            ShowMenu(m, btnCheck);
        }

        void OwnSource(CatalogEntry c, bool source)
        {
            string v = Prompt(source ? "GitHub-Projekt, aus dem dieser Baustein kommen soll (Besitzer/Projekt):" : "Name des Releases, auf dem dieser Baustein bleiben soll (leer = immer die neueste Fassung):", c.Name, source ? c.Repo : c.Pin);
            if (v == null) return;
            v = Regex.Replace(v.Trim(), @"^https?://github\.com/", "").Trim('/');
            if (source && !CatalogData.ValidRepo(v)) throw new Exception("„" + v + "“ ist keine GitHub-Angabe (Besitzer/Projekt).");
            if (source && Msg(this, c.Name + " künftig aus „" + v + "“ laden?\n\nDas Tool legt Dateien aus dieser Quelle in deine Spielordner. Nimm nur Projekte, denen du vertraust.", "Andere Quelle", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            Catalog.SetOwn(c.Key, source ? v : Catalog.IsOwn(c.Key) ? c.Repo : "", source ? "" : v);
            Log("Bausteinliste: " + c.Name + (source ? " kommt jetzt von " + v : v.Length > 0 ? " bleibt auf Fassung " + v : " folgt der neuesten Fassung") + " – „Updates suchen“ übernimmt es.");
        }

        // Shader-Speicher leeren: erst zeigen, was wegkommt
        void EmptyShaders(GameEntry g, bool driver)
        {
            if (!driver && g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            List<ShaderPlace> p = driver ? ShaderStore.Driver() : ShaderStore.For(g);
            if (p.Count == 0) throw new Exception(driver ? "Der Shader-Speicher des Treibers ist schon leer." : "Für dieses Spiel ist kein eigener Shader-Speicher bekannt oder er ist schon leer.");
            int n;
            string size = ShaderStore.Size(p, out n);
            if (Msg(this, (driver ? "Shader-Speicher des NVIDIA-Treibers leeren? Das betrifft alle Spiele." : "Shader-Speicher von „" + g.Name + "“ leeren?") + "\n\n" + n + " Dateien, " + size + "\n" + string.Join("\n", p.Select(x => "• " + x.Folder).ToArray())
                + "\n\nSpielstände und Einstellungen sind nicht betroffen. Der nächste Start dauert einmal länger, weil die Shader neu gebaut werden.", "Shader-Speicher leeren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            KeyValuePair<int, int> r = ShaderStore.Empty(p);
            Log("✓ Shader-Speicher geleert: " + r.Key + " Dateien gelöscht" + (r.Value > 0 ? ", " + r.Value + " gerade in Benutzung" : "") + ".");
        }

        string Prompt(string text, string title, string def)
        {
            using (Form f = new Form())
            {
                f.Text = I18n.T(title); f.FormBorderStyle = FormBorderStyle.FixedDialog; f.StartPosition = FormStartPosition.CenterParent;
                f.ClientSize = new Size(460, 120); f.MaximizeBox = false; f.MinimizeBox = false;
                f.BackColor = Theme.Card; f.ForeColor = Theme.Text; f.Font = Theme.Body;
                Label l = new Label(); l.Text = I18n.T(text); l.Location = new Point(12, 10); l.Size = new Size(436, 36); f.Controls.Add(l);
                TextBox t = new TextBox(); t.Text = def ?? ""; t.Location = new Point(12, 50); t.Size = new Size(436, 24); t.BackColor = Theme.Input; t.ForeColor = Theme.Text; f.Controls.Add(t);
                Button ok = new Button(); ok.Text = "OK"; ok.DialogResult = DialogResult.OK; ok.Location = new Point(286, 84); ok.Size = new Size(76, 26); ok.FlatStyle = FlatStyle.Flat; f.Controls.Add(ok);
                Button ca = new Button(); ca.Text = I18n.T("Abbrechen"); ca.DialogResult = DialogResult.Cancel; ca.Location = new Point(370, 84); ca.Size = new Size(78, 26); ca.FlatStyle = FlatStyle.Flat; f.Controls.Add(ca);
                f.AcceptButton = ok; f.CancelButton = ca;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        // Neuere Version im eigenen GitHub-Repo? Dann EXE tauschen und neu starten.
        void CheckSelfUpdate(bool manual)
        {
            string repo = settings.Get("upd.repo");
            if (repo.Length == 0) { if (manual) Log("Keine Quelle für Tool-Updates festgelegt (Rechtsklick auf „Updates suchen“)."); return; }
            ReleaseAsset a = Components.LatestAsset(repo, 0, n => n.Equals("MFG-Unlock-Manager.exe", StringComparison.OrdinalIgnoreCase) ? 3 : 0);
            Version cur = Components.ParseVersion(Program.AppVersion), nv = Components.ParseVersion(a.Tag);
            if (nv == null || cur == null || nv <= cur) { Log("MFG Unlock Manager " + Program.AppVersion + " ist aktuell" + (nv != null ? " (neueste: " + a.Tag + ")" : "") + "."); return; }
            bool go = false;
            Invoke((MethodInvoker)delegate
            {
                go = Msg(this, "Neue Version " + a.Tag + " des MFG Unlock Managers ist verfügbar (installiert: " + Program.AppVersion + ").\n\nJetzt herunterladen und neu starten?", "Tool-Update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            });
            if (!go) return;
            string exe = Application.ExecutablePath;
            string tmp = exe + ".new";
            Components.Download(a, tmp, Log);
            if (!Components.IsPe64(tmp)) { File.Delete(tmp); throw new Exception("Die geladene Datei ist keine gültige 64-Bit-EXE – Update abgebrochen."); }
            string old = exe + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);           // eine laufende EXE darf umbenannt werden
            File.Move(tmp, exe);
            Log("✓ Update auf " + a.Tag + " installiert – starte neu …");
            Invoke((MethodInvoker)delegate
            {
                Process.Start(exe);
                Application.Exit();
            });
        }

        static void CleanupOldExe()
        {
            try { string old = Application.ExecutablePath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
        }
    }
}
