// MFG Unlock Manager – Oberfläche: Components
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
        // ================================================================ Komponenten aktualisieren
        void CheckUpdates()
        {
            if (checking) return;
            checking = true;
            UpdateFold();
            btnCheck.Enabled = false;
            int channel = cmbChannel.SelectedIndex;
            lock (newComps) newComps.Clear();
            header.Invalidate();
            Log("Suche nach Updates (MFG-Addon, OptiScaler " + (channel == 1 ? "Nightly" : channel == 2 ? "Selbst gebaut" : "Stabil") + ", ReShade, DLSS5-Feeder, DLSS5-Bridge) …");
            new Thread(delegate ()
            {
                try
                {
                    int n = 0;
                    Catalog.Update(settings, Log);
                    ThreadPool.QueueUserWorkItem(delegate { FillMirror(false); });
                    n += Step("MFG-Addon", delegate { return Components.UpdateAddon(settings, CacheDir, Log); });
                    n += Step("nvngx_dlssg.dll", delegate { return Components.UpdateDlssg(settings, CacheDir, Log); });
                    if (File.Exists(settings.Get("dll"))) dllPath = settings.Get("dll");
                    n += Step("OptiScaler", delegate { return Components.UpdateOpti(settings, channel, Log); });
                    n += Step("ReShade", delegate { return Components.UpdateReShade(settings, Log); });
                    n += Step("DLSS5-Feeder", delegate { return Components.UpdateFeeder(settings, Log); });
                    n += Step("DLSS5-Bridge", delegate { return Components.UpdateBridge(settings, Log); });
                    if (settings.Get("rdx.tag").Length > 0 || settings.Get("rdx.used") == "1") n += Step("RenoDX DLSS5", delegate { return RenoDX.Update(settings, Log); });
                    if (settings.Get("dgv.tag").Length > 0) n += Step("dgVoodoo2", delegate { return Legacy.UpdateDgVoodoo(settings, Log); });
                    if (settings.Get("fps") == "1") n += Step("PresentMon", delegate { return Components.UpdatePresentMon(settings, Log); });
                    if (settings.Get("upd.repo").Length > 0) n += Step("MFG Probe", delegate { return Probe.Update(settings, Log); });
                    if (settings.Get("mrs.tag").Length > 0) n += Step(Bundle.Name, delegate { return Bundle.Update(settings, Log); });
                    if (settings.Get("anr.tag").Length > 0) n += Step(Anr.Name, delegate { return Anr.Update(settings, Log); });
                    if (settings.Get("mdx.tag").Length > 0) n += Step(Dxvk.Name, delegate { return Dxvk.Update(settings, Log); });
                    RefreshProbesEverywhere();
                    if (settings.Get("upd.repo").Length > 0 && !startupUpdateShown) { try { CheckSelfUpdate(false); } catch (Exception ex) { Log("Tool-Update: " + ex.Message); } }
                    if (File.Exists(settings.Get("addon"))) addonPath = settings.Get("addon");
                    foreach (GameEntry g in games.ToList()) if (g.Exe != null) RefreshGameState(g);
                    int outdated = games.Count(x => x.Outdated.Count > 0);
                    Log(n > 0 ? "Update-Prüfung fertig: " + n + " neue Komponente(n) geladen." : "Update-Prüfung fertig: alle Komponenten aktuell.");
                    if (outdated > 0) Log("↑ " + outdated + " Spiel(e) können aktualisiert werden – „Alle aktualisieren“.");
                }
                catch (Exception ex) { Log("Update-Prüfung fehlgeschlagen: " + ex.Message); }
                finally
                {
                    Ui(delegate { checking = false; lastCheck = DateTime.Now; btnCheck.Enabled = true; UpdateFiles(); UpdateCounts(); lv.Invalidate(); UpdateDetail(); header.Invalidate(); });
                }
            }) { IsBackground = true }.Start();
        }

        int Step(string name, Func<bool> f)
        {
            try
            {
                if (!f()) return 0;
                lock (newComps) newComps.Add(name);
                return 1;
            }
            catch (Exception ex) { Log(name + ": " + ex.Message); return 0; }
        }

        void RecheckAllGames()
        {
            List<GameEntry> snap = games.ToList();
            new Thread(delegate ()
            {
                foreach (GameEntry g in snap) { try { if (g.Exe != null) RefreshGameState(g); } catch { } }
                Ui(delegate { UpdateCounts(); lv.Invalidate(); UpdateDetail(); });
            }) { IsBackground = true }.Start();
        }

        // Aktualisiert, was dieses Tool in einem Spiel installiert hat – ohne Einstellungen anzufassen
        int UpdateGame(GameEntry g)
        {
            int n = 0;
            Hold.Protect(settings, g, delegate { n = UpdateGameCore(g); }, Log);
            if (g.Held.Count > 0) ScanGame(g, false);
            return n;
        }

        int UpdateGameCore(GameEntry g)
        {
            Mods.Complete(g);
            string dir = g.ExeDir;
            if (dir == null) return 0;
            int n = 0;
            Dictionary<string, string> man = Util.ReadManifest(dir);
            if (g.Outdated.Contains("MFG-Addon") && File.Exists(addonPath))
            {
                string dest = Path.Combine(g.AddonDir ?? dir, Util.AddonName);
                File.Copy(addonPath, dest, true);
                Profiles.Accept(dest);
                man[dest] = "addon|" + Util.Fingerprint(dest);
                Log("  MFG-Addon → " + settings.Get("addon.tag"));
                n++;
            }
            if (g.Outdated.Contains("DLSS-G") && File.Exists(dllPath))
            {
                foreach (string d in g.Dlls)
                {
                    string rec;
                    if (!man.TryGetValue(d, out rec) || !rec.StartsWith("replaced|"))
                    {
                        // noch nie ersetzt, aber zu alt für MFG → jetzt sichern und ersetzen
                        Version dv = Util.GetVersion(d);
                        if (dv == null || dv.Major >= 310) continue;
                        if (!File.Exists(d + Util.BackupExt)) File.Copy(d, d + Util.BackupExt);
                        File.Copy(dllPath, d, true);
                        Profiles.Accept(d);
                        man[d] = "replaced|" + Util.Fingerprint(d);
                        Log("  nvngx_dlssg.dll " + Util.VerText(dv) + " → " + Util.VerText(Util.GetVersion(d)) + " (Original gesichert)");
                        n++;
                        continue;
                    }
                    if (rec != "replaced|" + Util.Fingerprint(d))
                    {
                        // von Spiel-Update oder anderem Tool (z. B. DLSS5-Autopilot) zurückgetauscht: unter 310 trotzdem ersetzen
                        Version ov = Util.GetVersion(d);
                        if (ov == null || ov.Major >= 310) { Log("  übersprungen (von anderem Tool geändert): " + d); continue; }
                        Log("  " + Util.VerText(ov) + " wurde zurückgetauscht (Spiel-Update oder anderes Tool) – wird erneut ersetzt.");
                    }
                    File.Copy(dllPath, d, true);
                    Profiles.Accept(d);
                    man[d] = "replaced|" + Util.Fingerprint(d);
                    Log("  nvngx_dlssg.dll → " + Util.VerText(Util.GetVersion(d)));
                    n++;
                }
            }
            Util.WriteManifest(dir, man);
            if (g.Outdated.Contains("OptiScaler")) { Components.InstallOpti(g, settings, null, Log, null); n++; }
            if (g.Outdated.Contains("ReShade")) n += Components.UpdateReShadeInGame(g, settings, Log);
            if (g.Outdated.Contains(Bundle.Name)) { Bundle.Refresh(g, settings, Log); n++; }
            if (g.Outdated.Contains(Anr.Name)) { Anr.Install(g, settings, Log); Log("  ANR → " + settings.Get("anr.tag")); n++; man = Util.ReadManifest(dir); }
            if (g.Outdated.Contains(Dxvk.Name)) { Dxvk.Refresh(g, settings, Log); n++; }
            if (g.Outdated.Contains("Feeder"))
            {
                if (g.Is32) Legacy.Setup32(g, settings, games.ToList(), Rtx40, Log, null);   // Add-on, Effekt und Helfer gehören zusammen
                else Components.InstallFeeder(g, settings, Log, null);
                n++;
            }
            if (g.Outdated.Contains(RenoDX.HostName)) { RenoDX.RefreshHost(g, Log); n++; }
            if (g.Outdated.Contains("RenoDX")) { RenoDX.Install(g, settings, Rtx40, Log, null); n++; }
            if (g.Outdated.Contains("Pacing-Standard"))
            {
                string ini = Path.Combine(dir, "ReShade.ini");
                Dictionary<string, string> cur = Util.ReadIniSection(ini);
                Dictionary<string, string> vals = new Dictionary<string, string>();
                string[] defs = { "1", "4", "0", "1", "0", "0", "0" };
                for (int i = 0; i < Util.IniOrder.Length; i++)
                {
                    string cv;
                    vals[Util.IniOrder[i]] = cur.TryGetValue(Util.IniOrder[i], out cv) ? cv : defs[i];
                }
                vals["ForceFlipMeteringOff"] = "0";
                Util.WriteIniSection(ini, vals);
                settings.Set("flipok:" + g.Root, "1");
                settings.Save();
                Log("  Software-Pacing ausgeschaltet (falscher Standard aus Version 3.1) – Erzwingen des Multiplikators wirkt wieder.");
                n++;
            }
            if (g.Outdated.Contains("Bridge")) { Components.InstallBridge(g, settings, Log, null); n++; }
            ScanGame(g, false);
            return n;
        }

        // Zeile „ReShade“ der Checkliste: welche Fassung liegt hier, und was lässt sich damit tun
        void ReShadeRow(GameEntry g, int missing, string missingText, string installText)
        {
            btnRsGame.Visible = !g.HasReShade || g.ExeDir != null;
            btnRsGame.Text = g.HasReShade ? "ReShade ▾" : installText;
            bool calm = g.HasReShade && g.WrongProxy == null && !g.Outdated.Contains("ReShade") && !g.Outdated.Contains(Bundle.Name);
            btnRsGame.BackColor = calm ? Theme.Input : Theme.Amber; btnRsGame.ForeColor = calm ? Theme.Teal : Color.Black;
            btnRsGame.FlatAppearance.BorderColor = calm ? Theme.Border : Theme.Amber;
            btnRsGame.FlatAppearance.MouseOverBackColor = ControlPaint.Light(btnRsGame.BackColor, 0.25f);
            btnRsGame.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(btnRsGame.BackColor, 0.1f);
            if (g.WrongProxy != null) { SetCheck(0, 0, "ReShade als " + g.WrongProxy + " – wird von diesem Spiel nie geladen"); btnRsGame.Visible = true; btnRsGame.Text = "Proxy korrigieren"; }
            else if (!g.HasReShade) SetCheck(0, missing, missingText);
            else if (Bundle.Active(g)) SetCheck(0, g.Outdated.Contains(Bundle.Name) ? 2 : 1, "ReShade mit MFG · " + (g.Outdated.Contains(Bundle.Name) ? "Update verfügbar" : "unsere Fassung " + Bundle.Rev(settings)));
            else
            {
                string f = g.ExeDir == null ? null : Components.ReShadeFiles(g.ExeDir).FirstOrDefault();
                Version v = f == null ? null : Util.GetVersion(f);
                string t = "ReShade " + (v == null ? "" : v.Major + "." + v.Minor + "." + Math.Max(0, v.Build) + " ") + "(Original)";
                SetCheck(0, g.Outdated.Contains("ReShade") ? 2 : 1, g.Outdated.Contains("ReShade") ? t + " · Update auf " + settings.Get("rs.ver") : t);
            }
        }

        // Knopf neben dem Pfad: nur das gewählte Spiel aktualisieren
        void ShowGameUpdate(GameEntry g)
        {
            bool on = g != null && g.Outdated.Count > 0;
            btnGameUpd.Visible = on;
            lblSub.Width = on ? 336 : 456;
            if (!on) return;
            btnGameUpd.Enabled = !g.Running;
            SetTip(btnGameUpd, "Aktualisiert nur dieses Spiel: " + string.Join(", ", g.Outdated.ToArray()) + ".\nEinstellungen und Backups bleiben erhalten.");
        }

        void OnGameUpdate(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null || g.Outdated.Count == 0) return;
            Guard(delegate
            {
                if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                Log("↑ " + g.Name + ": " + string.Join(", ", g.Outdated.ToArray()));
                int n = UpdateGame(g);
                Log("✓ Aktualisierung fertig: " + n + " Komponente(n) erneuert.");
                RefreshList(g.Root);
            });
        }

        void OnUpdateAll(object sender, EventArgs e)
        {
            List<GameEntry> todo = games.Where(x => x.Outdated.Count > 0).ToList();
            if (todo.Count == 0)
            {
                Log("Alle Spiele sind auf dem neuesten Stand." + (checking ? "" : " (Mit „Updates suchen“ prüfen, ob es neue Komponenten gibt.)"));
                return;
            }
            string list = string.Join("\n", todo.Select(x => "• " + x.Name + ": " + string.Join(", ", x.Outdated.ToArray())).ToArray());
            if (Msg(this, "Folgende Spiele werden aktualisiert (Einstellungen und Backups bleiben erhalten):\n\n" + list, "Alle aktualisieren", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
                return;
            int total = 0;
            foreach (GameEntry g in todo)
            {
                if (g.Running) { Log("⏭ " + g.Name + " läuft gerade – übersprungen."); continue; }
                Log("↑ " + g.Name);
                try { total += UpdateGame(g); }
                catch (UnauthorizedAccessException) { Guard(delegate { throw new UnauthorizedAccessException(g.Root); }); return; }
                catch (Exception ex) { Log("  FEHLER: " + ex.Message); }
            }
            Log("✓ Aktualisierung fertig: " + total + " Komponente(n) erneuert.");
            RefreshList();
        }

        void OnAddonPick(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("renodx-mfgunlock.addon64 oder ZIP wählen");
                d.Filter = I18n.T("Addon oder ZIP (*.addon64;*.zip)|*.addon64;*.zip");
                if (d.ShowDialog(this) == DialogResult.OK) Guard(delegate { ImportAddon(d.FileName); });
            }
        }

        void ImportAddon(string src)
        {
            string dest = Path.Combine(CacheDir, Util.AddonName);
            Directory.CreateDirectory(CacheDir);
            if (src.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (!Util.ExtractEntry(src, n => n.EndsWith(".addon64", StringComparison.OrdinalIgnoreCase), dest))
                    throw new Exception("Keine .addon64-Datei im ZIP gefunden.");
            }
            else if (!string.Equals(Path.GetFullPath(src), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(src, dest, true);
            }
            addonPath = dest;
            settings.Set("addon", dest);
            settings.Set("addon.tag", "manuell");
            settings.Save();
            UpdateFiles();
            Log("✓ Addon bereit: " + dest);
        }

        // ================================================================ Dateien: DLL
        bool dllLoading;

        void OnDllDownload(object sender, EventArgs e)
        {
            if (dllLoading) return;
            dllLoading = true;
            RunBg("nvngx_dlssg.dll-Download", delegate
            {
                try
                {
                    bool fresh = Components.UpdateDlssg(settings, CacheDir, Log);
                    Ui(delegate
                    {
                        if (File.Exists(settings.Get("dll"))) dllPath = settings.Get("dll");
                        if (fresh) lock (newComps) newComps.Add("nvngx_dlssg.dll");
                        UpdateFiles();
                        RecheckAllGames();
                    });
                }
                finally { dllLoading = false; }
            }, delegate (Exception ex)
            {
                if (Msg(this, "Die DLL konnte nicht automatisch geladen werden:\n" + ex.Message + "\n\nStattdessen TechPowerUp im Browser öffnen? Der Download-Ordner wird dann 5 Minuten überwacht.", "nvngx_dlssg.dll", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    Process.Start(Util.DllPage);
                    StartWatch("dll");
                }
            });
        }

        void OnDllFromLibrary(object sender, EventArgs e)
        {
            string best = null;
            Version bestV = null;
            foreach (GameEntry g in games)
                foreach (string f in g.Dlls.Concat(g.Backups))
                {
                    Version v = Util.GetVersion(f);
                    if (bestV == null || v > bestV) { bestV = v; best = f; }
                }
            if (best == null) { Log("In deiner Bibliothek wurde keine nvngx_dlssg.dll gefunden."); return; }
            Log("Neueste DLL in deiner Bibliothek: " + Util.VerText(bestV) + " – " + best);
            Guard(delegate { ImportDll(best); });
        }

        void OnDllPick(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("nvngx_dlssg.dll oder ZIP von TechPowerUp wählen");
                d.Filter = I18n.T("nvngx_dlssg.dll oder ZIP|nvngx_dlssg.dll;*.zip|Alle Dateien|*.*");
                if (d.ShowDialog(this) == DialogResult.OK) Guard(delegate { ImportDll(d.FileName); });
            }
        }

        void ImportDll(string src)
        {
            Directory.CreateDirectory(CacheDir);
            string tmp = Path.Combine(CacheDir, Util.DllName + ".new");
            if (src.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (!Util.ExtractEntry(src, n => string.Equals(n, Util.DllName, StringComparison.OrdinalIgnoreCase), tmp))
                    throw new Exception("Keine nvngx_dlssg.dll im ZIP gefunden.");
            }
            else File.Copy(src, tmp, true);

            Version v = Util.GetVersion(tmp);
            string dest = Path.Combine(CacheDir, "nvngx_dlssg_" + Util.VerText(v) + ".dll");
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
            dllPath = dest;
            settings.Set("dll", dest);
            settings.Save();
            UpdateFiles();
            Log("✓ DLL bereit: " + Util.VerText(v));
            if (v.Major < 310) Log("WARNUNG: Für MFG wird 310.x oder neuer benötigt.");
        }

        // ================================================================ Download-Ordner überwachen
        void StartWatch(string kind)
        {
            watchKind = kind;
            watchStart = DateTime.Now.AddSeconds(-5);
            watchTicks = 0;
            watchTimer.Start();
        }

        void WatchTick(object sender, EventArgs e)
        {
            if (++watchTicks > 300) { watchTimer.Stop(); Log("Download-Überwachung beendet – Datei ggf. über „Wählen…“ auswählen."); return; }
            string dl = Util.DownloadsFolder();
            string[] files;
            try { files = Directory.GetFiles(dl); } catch { return; }
            foreach (string f in files)
            {
                FileInfo fi = new FileInfo(f);
                if (fi.LastWriteTime < watchStart || fi.Length < 1024) continue;
                string n = fi.Name.ToLowerInvariant();
                bool match = watchKind == "dll"
                    ? n.StartsWith("nvngx_dlssg") && (n.EndsWith(".zip") || n.EndsWith(".dll"))
                    : n.EndsWith(".addon64") || (n.EndsWith(".zip") && n.Contains("mfg"));
                if (!match) continue;
                try { using (File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                catch { continue; } // wird noch geschrieben
                watchTimer.Stop();
                Log("Download erkannt: " + fi.Name);
                string kind = watchKind;
                Guard(delegate { if (kind == "dll") ImportDll(f); else ImportAddon(f); });
                return;
            }
        }
    }
}
