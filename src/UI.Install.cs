// MFG Unlock Manager – Oberfläche: Install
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
        // ================================================================ Installieren / Deinstallieren
        void Guard(MethodInvoker a)
        {
            try { a(); }
            catch (UnauthorizedAccessException ex)
            {
                Log("Zugriff verweigert: " + ex.Message);
                if (!Util.IsAdmin() && Msg(this, "Windows verweigert den Schreibzugriff auf den Spielordner.\n\nAls Administrator neu starten?", "Zugriff verweigert", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    try
                    {
                        settings.Save();
                        ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                        psi.Verb = "runas"; psi.UseShellExecute = true;
                        Process.Start(psi);
                        Application.Exit();
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log("FEHLER: " + ex.Message); EasyError(ex); }
        }

        GameEntry RequireGame()
        {
            GameEntry g = Selected();
            if (g == null) throw new Exception("Bitte zuerst ein Spiel in der Liste auswählen.");
            if (g.Exe == null || !File.Exists(g.Exe)) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            return g;
        }

        bool ConfirmAntiCheat(GameEntry g)
        {
            if (g.AntiCheat == null) return true;
            return Msg(this, "„" + g.Name + "“ nutzt " + g.AntiCheat + ".\n\nReShade, das MFG-Addon und OptiScaler können in Online-Modi zu einem Bann führen. Nur offline bzw. im Einzelspieler verwenden.\n\nTrotzdem fortfahren?", "Anti-Cheat erkannt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        void OnInstall(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                if (FeederMode(g) && MainForm.DirectRdx(g)) { DirectRdxSetup(g); return; }
                if (FeederMode(g)) { FeederSetup(g); return; }
                if (g.Running && Msg(this, "„" + g.Name + "“ läuft gerade. DLLs lassen sich nur bei geschlossenem Spiel ersetzen.\n\nTrotzdem fortfahren?", "Spiel läuft", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                if (!File.Exists(addonPath)) throw new Exception("Das MFG-Addon fehlt – bei „Komponenten“ auf „Update“ klicken.");
                if (!g.AddonInstalled && !ConfirmAntiCheat(g)) return;
                if (g.AltFg.Length > 0) { AltFg.Disable(g, Log); RefreshGameState(g); }   // Addon und Ersatz schließen sich aus
                if (!g.HasReShade && Util.DetectReShade(g.ExeDir).Count == 0 &&
                    Msg(this, "Neben der Spiel-EXE wurde kein ReShade gefunden.\nOhne ReShade (mit Add-on-Support) wird das Addon nicht geladen.\n\nTrotzdem fortfahren?", "ReShade fehlt", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;

                bool replace = chkReplaceDll.Checked;
                settings.Set("repl:" + g.Root, replace ? "1" : "0");
                settings.Set("flipok:" + g.Root, "1");
                settings.Save();
                if (chkFlip.Checked && cmbForce.SelectedIndex > 0)
                    Log("⚠ Software-Pacing ist an – damit erzwingt das Addon keinen Multiplikator. Für " + cmbForce.SelectedItem + " das Häkchen „Software-Pacing“ entfernen.");

                Log("=== Installation: " + g.Name + " ===");
                InstallCore(g, replace, UiValues(), null);

                ScanGame(g, false);
                StatusInfo s = StatusInfo.Of(g);
                Log(s.State == St.Installed && g.ConflictWarning == null ? "✓ " + g.Name + ": MFG installiert (" + g.MultText + "). Spiel starten – der Status springt dann auf „MFG AKTIV“." : "⚠ " + g.Name + ": " + s.Detail);
                if (g.HasDlss5 && g.ForeignAddons.Count > 0)
                    Log("Tipp: Bei Problemen erst MFG allein testen („Andere pausieren“), dann DLSS5 wieder dazunehmen.");
                RefreshList(g.Root);
            });
        }

        // plan != null → Vorschau: nur beschreiben, nichts ändern
        void InstallCore(GameEntry g, bool replace, Dictionary<string, string> iniValues, List<string> plan)
        {
            bool dry = plan != null;
            Action<string> say = dry ? new Action<string>(plan.Add) : new Action<string>(Log);
            string exeDir = g.ExeDir;
            RefreshGameState(g);
            string addonDir = g.AddonDir ?? exeDir;
            if (g.HasDlss5) say("DLSS5-Tool erkannt – Kompatibilitätsmodus: Sicherungsordner anderer Tools bleiben unberührt, Addon kommt in den AddonPath (" + addonDir + ").");

            Dictionary<string, string> manifest = Util.ReadManifest(exeDir);
            if (replace && File.Exists(dllPath))
            {
                Version nv = Util.GetVersion(dllPath);
                if (!Components.IsPe64(dllPath)) throw new Exception("Die gewählte nvngx_dlssg.dll ist keine 64-Bit-Windows-DLL.");
                List<string> dlls = Util.FindFiles(g.Root, Util.DllName, 10);
                if (dlls.Count == 0)
                {
                    string dest = Path.Combine(exeDir, Util.DllName);
                    say("nvngx_dlssg.dll " + Util.VerText(nv) + " neu ablegen (Spiel hat keine): " + dest);
                    if (!dry) { File.Copy(dllPath, dest, true); manifest[dest] = "new|" + Util.Fingerprint(dest); }
                }
                foreach (string d in dlls)
                {
                    if (Util.GetVersion(d) == nv && new FileInfo(d).Length == new FileInfo(dllPath).Length) { say("Bereits aktuell: " + d); continue; }
                    if (g.HasDlss5 && File.Exists(Path.Combine(Path.GetDirectoryName(d), "sl.interposer.dll")))
                        say("Hinweis: " + Path.GetFileName(Path.GetDirectoryName(d)) + " enthält einen Streamline-Satz – bei Problemen „nvngx_dlssg.dll ersetzen“ abwählen.");
                    string bak = d + Util.BackupExt;
                    if (!File.Exists(bak)) { say("Backup: " + bak + " (" + Util.VerText(Util.GetVersion(d)) + ")"); if (!dry) File.Copy(d, bak); }
                    say("Ersetzen → " + Util.VerText(nv) + ": " + d);
                    if (!dry) { File.Copy(dllPath, d, true); manifest[d] = "replaced|" + Util.Fingerprint(d); }
                }
            }
            else if (!replace) say("nvngx_dlssg.dll bleibt unverändert (" + Util.VerText(g.DllVersion) + ") – Option „ersetzen“ ist aus.");
            else say("Keine neue DLL gewählt – vorhandene nvngx_dlssg.dll bleibt (für MFG meist 310.x nötig).");

            if (!Components.IsPe64(addonPath)) throw new Exception("Das MFG-Addon ist keine 64-Bit-Windows-DLL.");
            string addonDest = Path.Combine(addonDir, Util.AddonName);
            say("MFG-Addon " + settings.Get("addon.tag") + " → " + addonDest);
            string stray = Path.Combine(exeDir, Util.AddonName);
            bool hasStray = !string.Equals(stray, addonDest, StringComparison.OrdinalIgnoreCase) && File.Exists(stray);
            if (hasStray) say("Doppeltes Addon neben der EXE entfernen.");
            say("ReShade.ini: [" + Util.IniSection + "] " + string.Join(" ", Util.IniOrder.Select(k => k + "=" + iniValues[k]).ToArray()));
            if (dry) return;

            Directory.CreateDirectory(addonDir);
            File.Copy(addonPath, addonDest, true);
            manifest[addonDest] = "addon|" + Util.Fingerprint(addonDest);
            if (hasStray) File.Delete(stray);
            Util.WriteIniSection(Path.Combine(exeDir, "ReShade.ini"), iniValues);
            Util.WriteManifest(exeDir, manifest);
        }

        void OnPreview(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                if (FeederMode(g))
                {
                    List<string> fp = new List<string>();
                    fp.Add("Vorschau für „" + g.Name + "“ – es wird nichts geändert.");
                    fp.Add("");
                    fp.Add("— DLSS 5 per Feeder einrichten —");
                    try { Components.SetupFeeder(g, settings, games.ToList(), Log, fp); }
                    catch (Exception ex) { fp.Add("✗ " + ex.Message); }
                    ShowText("Vorschau – " + g.Name, string.Join("\r\n", fp.ToArray()));
                    return;
                }
                List<string> plan = new List<string>();
                plan.Add("Vorschau für „" + g.Name + "“ – es wird nichts geändert.");
                plan.Add("");
                if (g.AntiCheat != null) plan.Add("⚠ Anti-Cheat erkannt: " + g.AntiCheat + " – nur offline verwenden.");
                if (!g.HasReShade) plan.Add("⚠ ReShade fehlt neben der EXE – ohne ReShade wird das Addon nicht geladen.");
                if (g.WrongProxy != null) plan.Add("⚠ ReShade liegt unter einem falschen Namen – ohne Korrektur wird das Addon nicht geladen („Proxy korrigieren“).");
                if (g.Running) plan.Add("⚠ Das Spiel läuft – bitte vorher beenden.");
                if (!File.Exists(addonPath)) plan.Add("⚠ MFG-Addon noch nicht geladen.");
                plan.Add("— MFG installieren / anwenden —");
                if (File.Exists(addonPath)) InstallCore(g, chkReplaceDll.Checked, UiValues(), plan);
                plan.Add("");
                plan.Add("— OptiScaler (separat, Button in der Checkliste) —");
                try { Components.InstallOpti(g, settings, (string)cmbProxy.SelectedItem, Log, plan); }
                catch (Exception ex) { plan.Add(ex.Message); }
                plan.Add("");
                string route = (string)cmbRoute.SelectedItem;
                bool feed = g.FeedTag.Length > 0 || (g.BridgeTag.Length == 0 && route == "Feeder");
                plan.Add("— DLSS5-" + (feed ? "Feeder" : "Bridge") + " (separat, Button in der Checkliste) —");
                try { if (feed) Components.InstallFeeder(g, settings, Log, plan); else Components.InstallBridge(g, settings, Log, plan); }
                catch (Exception ex) { plan.Add(ex.Message); }
                if (g.Outdated.Count > 0) { plan.Add(""); plan.Add("— „Alle aktualisieren“ würde erneuern: " + string.Join(", ", g.Outdated.ToArray())); }
                ShowText("Vorschau – " + g.Name, string.Join("\r\n", plan.ToArray()));
            });
        }

        // ---------------- OptiScaler
        void OnOpti(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null) return;
            if (RenoDX.Possible(g) && EngineFor(g) == "rdx") { OnRdx(g); return; }
            if (!g.OptiInstalled) { Guard(delegate { OptiInstall(g); }); return; }
            ContextMenuStrip m = new ContextMenuStrip();
            string latest = settings.Get("opti.tag");
            if (Components.OptiOrderProblem(g.ExeDir))
            {
                m.Items.Add("Ladereihenfolge reparieren (OptiScaler lädt ReShade)").Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                        if (Msg(this, "OptiScaler wird zur dxgi.dll und lädt ReShade (inkl. MFG-Addon) als ReShade64.dll über LoadReshade=true.\nSo erscheint das OptiScaler-Menü (Einfg). Rückgängig jederzeit über dasselbe Menü.\n\nFortfahren?", "Ladereihenfolge reparieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        Log("=== Ladereihenfolge: " + g.Name + " ===");
                        Components.FixOptiOrder(g, Log);
                        Log("Fertig. Spiel starten – Einfg öffnet jetzt das OptiScaler-Menü, Pos1 weiterhin ReShade.");
                        ScanGame(g, false);
                        RefreshList(g.Root);
                    });
                };
                m.Items.Add(new ToolStripSeparator());
            }
            if (Components.OrderFixed(g.ExeDir))
            {
                m.Items.Add("Ladereihenfolge zurücksetzen").Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                        Components.UndoOptiOrder(g, Log);
                        ScanGame(g, false);
                        RefreshList(g.Root);
                    });
                };
                m.Items.Add(new ToolStripSeparator());
            }
            if (g.Consumer == "OptiScaler DLSS-NR")
            {
                ToolStripItem hk = m.Items.Add(g.NrToggleVk == 0x75 ? "DLSS-5-Hotkey: F6 ✓" : "F6 als DLSS-5-Hotkey einrichten (ToggleKey)");
                hk.Enabled = g.NrToggleVk != 0x75;
                hk.Click += delegate
                {
                    Guard(delegate
                    {
                        Components.SetNrToggleKey(g, 0x75, Log);
                        RefreshGameState(g);
                        UpdateDetail();
                        if (g.Running) Log("Spiel neu starten, damit OptiScaler den Hotkey übernimmt.");
                    });
                };
                m.Items.Add(new ToolStripSeparator());
            }
            ToolStripItem up = m.Items.Add(g.Outdated.Contains("OptiScaler") ? "Aktualisieren auf " + latest : "Neu installieren (" + latest + ")");
            up.Enabled = g.AltFg != "anr" && latest.Length > 0 && (g.OptiTag.Length > 0 || !g.OptiInstalled); // fremde Installationen (z. B. DLSS-NR-Fork) nicht überschreiben
            up.Click += delegate { Guard(delegate { OptiInstall(g); }); };
            AltFgMenu(m, g);
            m.Items.Add("OptiScaler.ini öffnen").Click += delegate
            {
                string ini = Path.Combine(g.ExeDir, "OptiScaler.ini");
                if (File.Exists(ini)) Process.Start("notepad.exe", "\"" + ini + "\"");
            };
            m.Items.Add("Hotkeys festlegen … (OptiScaler-Menü, DLSS 5)").Click += delegate { ShowHotkeys(); };
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Entfernen").Click += delegate
            {
                Guard(delegate
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    if (Msg(this, "OptiScaler aus „" + g.Name + "“ entfernen?\nGesicherte Spieldateien werden wiederhergestellt.", "OptiScaler entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Log("=== OptiScaler entfernen: " + g.Name + " ===");
                    Components.UninstallOpti(g, Log);
                    ScanGame(g, false);
                    RefreshList(g.Root);
                });
            };
            ShowMenu(m, btnOpti);
        }

        void OnRoute(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null) return;
            bool hasFeed = g.FeedTag.Length > 0, hasBridge = g.BridgeTag.Length > 0;
            if (!hasFeed && !hasBridge) { Guard(delegate { RouteInstall(g, (string)cmbRoute.SelectedItem == "Feeder"); }); return; }
            bool feed = hasFeed;
            string name = feed ? "DLSS5-Feeder" : "DLSS5-Bridge";
            string latest = settings.Get(feed ? "feed.tag" : "bridge.tag");
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripItem up = m.Items.Add(g.Outdated.Contains(feed ? "Feeder" : "Bridge") ? "Aktualisieren auf " + latest : "Neu installieren (" + latest + ")");
            up.Enabled = latest.Length > 0;
            up.Click += delegate { Guard(delegate { RouteInstall(g, feed); }); };
            if (feed && File.Exists(Path.Combine(settings.Get("feed.root"), "Install-DLSS5Feeder.ps1")))
            {
                m.Items.Add("Offiziellen Feeder-Installer ausführen …").Click += delegate { Guard(delegate { RunFeederInstaller(g); }); };
            }
            m.Items.Add("Log öffnen").Click += delegate
            {
                string lg = Path.Combine(g.AddonDir ?? g.ExeDir, feed ? "dlss5-feed.log" : "dlss5-bridge.log");
                if (!File.Exists(lg)) lg = Path.Combine(g.ExeDir, feed ? "dlss5-feed.log" : "dlss5-bridge.log");
                if (File.Exists(lg)) Process.Start("notepad.exe", "\"" + lg + "\""); else Log("Noch kein Log vorhanden – das Spiel einmal mit " + name + " starten.");
            };
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Entfernen").Click += delegate
            {
                Guard(delegate
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    if (Msg(this, name + " aus „" + g.Name + "“ entfernen?", name + " entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Log("=== " + name + " entfernen: " + g.Name + " ===");
                    if (feed) Components.UninstallRoute(g, "feed", Components.FeedMetaKey, name, Log);
                    else Components.UninstallRoute(g, "bridge", Components.BridgeMetaKey, name, Log);
                    ScanGame(g, false);
                    RefreshList(g.Root);
                });
            };
            ShowMenu(m, btnRoute);
        }

        void RouteInstall(GameEntry g, bool feed)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (g.Exe == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            string name = feed ? "DLSS5-Feeder" : "DLSS5-Bridge";
            if (settings.Get(feed ? "feed.tag" : "bridge.tag").Length == 0) throw new Exception(name + " ist noch nicht geladen – bei „Komponenten“ auf „Update“ klicken.");
            bool first = feed ? g.FeedTag.Length == 0 : g.BridgeTag.Length == 0;
            if (first)
            {
                if (!ConfirmAntiCheat(g)) return;
                List<string> missing = new List<string>();
                if (g.Consumer == null) missing.Add("• kein Neural-Consumer (renodx-dlss5, Deep Fried Chicken oder OptiScaler-DLSS-NR-Fork)");
                if (!g.HasDlssnr) missing.Add("• nvngx_dlssnr.dll fehlt neben der EXE");
                if (!g.HasReShade) missing.Add("• kein ReShade (mit Add-on-Support) neben der EXE gefunden");
                if (Regex.IsMatch(gpuText, @"RTX\s*40\d\d")) missing.Add("• Hinweis RTX 40: Das Neural-Modell läuft offiziell nur auf RTX 50 – nötig ist eine angepasste nvngx_dlssnr.dll");
                if (missing.Count > 0 && Msg(this, name + " allein bewirkt nichts – es fehlt noch:\n\n" + string.Join("\n", missing.ToArray())
                        + "\n\nDiese Teile kann das Tool nicht laden (nicht öffentlich verfügbar). Trotzdem installieren?", name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            Log("=== " + name + ": " + g.Name + " ===");
            if (feed) Components.InstallFeeder(g, settings, Log, null);
            else Components.InstallBridge(g, settings, Log, null);
            ScanGame(g, false);
            RefreshList(g.Root);
        }

        void OnIniOnly(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                Util.WriteIniSection(Path.Combine(g.ExeDir, "ReShade.ini"), UiValues());
                settings.Set("flipok:" + g.Root, "1");
                settings.Save();
                if (chkFlip.Checked && cmbForce.SelectedIndex > 0)
                    Log("⚠ Software-Pacing ist an – damit erzwingt das Addon keinen Multiplikator.");
                RefreshGameState(g);
                Log("INI gespeichert (" + g.MultText + ")." + (g.Running ? " Wirkt nach Spielneustart." : ""));
                lv.Invalidate();
                UpdateDetail();
            });
        }

        // Andere ReShade-Addons vorübergehend umbenennen, um MFG allein zu testen
        void OnPauseOthers(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                RefreshGameState(g);
                if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden – geladene Addons lassen sich nicht umbenennen.");
                if (g.StrayAddons.Count > 0)
                {
                    if (Msg(this, "ReShade lädt Addons in diesem Spiel nur aus:\n" + g.AddonDir + "\n\nFolgende Addons liegen neben der EXE und werden deshalb nie geladen:\n\n"
                            + string.Join("\n", g.StrayAddons.Select(x => Path.GetFileName(x)).ToArray()) + "\n\nIn den AddonPath verschieben?", "Addons im falschen Ordner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        return;
                    foreach (string f in g.StrayAddons)
                    {
                        string dest = Path.Combine(g.AddonDir, Path.GetFileName(f));
                        if (File.Exists(dest)) { Log("Übersprungen (liegt schon im AddonPath): " + Path.GetFileName(f)); continue; }
                        File.Move(f, dest);
                        Log("→ In AddonPath verschoben: " + Path.GetFileName(f));
                    }
                    RefreshGameState(g);
                    lv.Invalidate();
                    UpdateDetail();
                    return;
                }
                if (g.PausedAddons.Count > 0)
                {
                    foreach (string p in g.PausedAddons)
                    {
                        string orig = p.Substring(0, p.Length - Util.PauseExt.Length);
                        if (File.Exists(orig)) { Log("Übersprungen (existiert bereits): " + Path.GetFileName(orig)); continue; }
                        File.Move(p, orig);
                        Log("▶ Fortgesetzt: " + Path.GetFileName(orig));
                    }
                }
                else
                {
                    if (Msg(this, "Folgende Addons werden pausiert (umbenannt in *.mfgpause):\n\n" + string.Join("\n", g.ForeignAddons.Select(x => Path.GetFileName(x)).ToArray()) + "\n\nSo lässt sich MFG allein testen. Ein zweiter Klick stellt sie wieder her.", "Andere Addons pausieren", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                        return;
                    foreach (string f in g.ForeignAddons)
                    {
                        File.Move(f, f + Util.PauseExt);
                        Log("⏸ Pausiert: " + Path.GetFileName(f));
                    }
                }
                RefreshGameState(g);
                lv.Invalidate();
                UpdateDetail();
            });
        }

        void OnUninstall(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                if (FeederMode(g) && MainForm.DirectRdx(g) && g.RdxTag.Length > 0)
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    if (Msg(this, "RenoDX DLSS5 aus „" + g.Name + "“ entfernen?", "RenoDX DLSS5 entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    RenoDX.Uninstall(g, Log);
                    ScanGame(g, true);
                    RefreshList(g.Root);
                    return;
                }
                if (FeederMode(g))
                {
                    if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                    if (Msg(this, "DLSS-5-Feeder-Einrichtung aus „" + g.Name + "“ entfernen?\n\nEntfernt werden nur Dateien, die dieses Tool dafür abgelegt hat (Feeder, Bausteine aus der Bibliothek, ReShade falls vom Tool installiert).", "Feeder entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Log("=== Feeder entfernen: " + g.Name + " ===");
                    Components.RemoveFeederSetup(g, Log);
                    ScanGame(g, true);
                    RefreshList(g.Root);
                    return;
                }
                if (Msg(this, "MFG für „" + g.Name + "“ entfernen?\n\nDas Addon wird gelöscht, der INI-Abschnitt entfernt und die Original-DLLs aus den Backups wiederhergestellt – aber nur dort, wo seitdem kein anderes Tool (z. B. ein DLSS5-Installer) die Datei geändert hat.", "Deinstallieren", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                RemoveMfg(g);
                ScanGame(g, false);
                RefreshList(g.Root);
            });
        }

        void RemoveMfg(GameEntry g)
        {
            {
                Log("=== Deinstallation: " + g.Name + " ===");
                RefreshGameState(g);
                Dictionary<string, string> manifest = Util.ReadManifest(g.ExeDir);

                foreach (string b in Util.FindFiles(g.Root, Util.DllName + Util.BackupExt, 10))
                {
                    string orig = b.Substring(0, b.Length - Util.BackupExt.Length);
                    string rec;
                    if (manifest.TryGetValue(orig, out rec) && File.Exists(orig) && !rec.EndsWith("|" + Util.Fingerprint(orig)))
                    {
                        Log("Übersprungen: " + orig + " wurde nach MFG Unlock von einem anderen Tool geändert (" + Util.VerText(Util.GetVersion(orig)) + ") – bleibt so, Backup bleibt als .mfgbak liegen.");
                        continue;
                    }
                    File.Copy(b, orig, true);
                    File.Delete(b);
                    manifest.Remove(orig);
                    Log("Wiederhergestellt: " + orig + " (" + Util.VerText(Util.GetVersion(orig)) + ")");
                }
                // von uns neu abgelegte DLLs (Spiel hatte keine) wieder entfernen
                foreach (KeyValuePair<string, string> kv in manifest.ToList())
                {
                    if (!kv.Value.StartsWith("new|")) continue;
                    if (File.Exists(kv.Key) && kv.Value == "new|" + Util.Fingerprint(kv.Key)) { File.Delete(kv.Key); Log("Entfernt: " + kv.Key); }
                    manifest.Remove(kv.Key);
                }

                foreach (string dir in new[] { g.ExeDir, g.AddonDir }.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string addonDest = Path.Combine(dir, Util.AddonName);
                    if (File.Exists(addonDest)) { File.Delete(addonDest); Log("Addon entfernt: " + addonDest); }
                    manifest.Remove(addonDest);
                }
                foreach (string p in g.PausedAddons)
                {
                    string orig = p.Substring(0, p.Length - Util.PauseExt.Length);
                    if (!File.Exists(orig)) { File.Move(p, orig); Log("▶ Pausiertes Addon wiederhergestellt: " + Path.GetFileName(orig)); }
                }
                string ini = Path.Combine(g.ExeDir, "ReShade.ini");
                if (File.Exists(ini)) { Util.WriteIniSection(ini, null); Log("INI-Abschnitt entfernt (andere Abschnitte, z. B. von DLSS5, bleiben)."); }
                Util.WriteManifest(g.ExeDir, manifest.Where(m => (m.Value.StartsWith("replaced|") && File.Exists(m.Key + Util.BackupExt)) || m.Value.StartsWith("opti|") || m.Value.StartsWith("feed|") || m.Value.StartsWith("feedkit|") || m.Value.StartsWith("rsinst|") || m.Value.StartsWith("probe|") || m.Value.StartsWith("bridge|") || m.Key.StartsWith("meta:")).ToDictionary(m => m.Key, m => m.Value, StringComparer.OrdinalIgnoreCase));
                Log("Fertig. ReShade selbst bleibt installiert.");
            }
        }
    }
}
