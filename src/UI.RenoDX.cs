// MFG Unlock Manager – Oberfläche: RenoDX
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
        // ================================================================ RenoDX DLSS5 (Alternative zu OptiScaler)
        bool Rtx40 { get { return Regex.IsMatch(gpuText, @"RTX\s*40\d\d"); } }

        string EngineFor(GameEntry g)
        {
            string e = settings.Get("engine:" + g.Root);
            if (e == "rdx" || e == "opti") return e;
            return RenoDX.Present(g) ? "rdx" : "opti";
        }

        void UpdateRdxRow(GameEntry g)
        {
            bool present = RenoDX.Present(g);
            bool optiNr = RenoDX.OptiNrEnabled(g.ExeDir);
            bool ours = g.RdxTag.Length > 0;
            if (present && optiNr)
                SetCheck(6, 0, "RenoDX + OptiScaler-DLSS-NR gleichzeitig aktiv");
            else if (present)
                SetCheck(6, g.Outdated.Contains("RenoDX") ? 2 : 1, "RenoDX DLSS5 " + (ours ? RenoDX.ShortTag(g.RdxTag) : "(manuell)") + " · F6");
            else
                SetCheck(6, -1, "RenoDX DLSS5 – statt OptiScaler");
            SetTip(ckText[6], "RenoDX DLSS5: ReShade-Add-on für DLSS 5 (Neural Rendering) in Spielen mit eigenem DLSS.\nIm Spiel DLSS einschalten, F6 schaltet DLSS 5 an/aus, Pos1 öffnet ReShade."
                + "\n\nNur EIN Neural-Consumer: Beim Installieren schaltet das Tool OptiScaler-DLSS-NR ab ([DlssNr] Enabled=false), beim Entfernen wieder ein."
                + (Rtx40 ? "\nRTX 40: Es wird die angepasste nvngx_dlssnr.dll (RTX40-Variante) verwendet, falls noch keine vorhanden ist." : "")
                + (present && optiNr ? "\n\n⚠ Gerade sind beide aktiv – „Beheben ▾“ schaltet OptiScaler-DLSS-NR ab." : ""));
            cmbProxy.Visible = false;
            btnOpti.Visible = true;
            btnOpti.Enabled = true;
            btnOpti.Text = !present ? "Installieren" : optiNr ? "Beheben ▾" : g.Outdated.Contains("RenoDX") ? "Update ▾" : "Verwalten ▾";
        }

        void OnRdxDownload()
        {
            settings.Set("rdx.used", "1");
            RunBg("RenoDX-DLSS5-Download", delegate
            {
                RenoDX.Update(settings, Log);
                Ui(delegate { lock (newComps) newComps.Add("RenoDX DLSS5"); UpdateFiles(); RecheckAllGames(); });
            }, null);
        }

        void RdxInstall(GameEntry g)
        {
            if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
            if (g.Exe == null) throw new Exception("Keine Spiel-EXE bekannt – bitte über „Ändern…“ wählen.");
            if (g.RdxTag.Length == 0 && !ConfirmAntiCheat(g)) return;
            List<string> plan = new List<string>();
            RenoDX.Install(g, settings, Rtx40, Log, plan);
            if (Msg(this, "RenoDX DLSS5 in „" + g.Name + "“ einrichten:\n\n• " + string.Join("\n• ", plan.ToArray()) + "\n\nFortfahren?", "RenoDX DLSS5", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            settings.Set("rdx.used", "1");
            settings.Set("engine:" + g.Root, "rdx");
            settings.Save();
            Log("=== RenoDX DLSS5: " + g.Name + " ===");
            bool r40 = Rtx40;
            RunBg("RenoDX DLSS5", delegate
            {
                RenoDX.Install(g, settings, r40, Log, null);
                Log("Fertig. Spiel starten, DLSS einschalten – F6 schaltet DLSS 5, Pos1 öffnet ReShade.");
                Ui(delegate { UpdateFiles(); ScanGame(g, false); RefreshList(g.Root); });
            }, null);
        }

        void OnRdx(GameEntry g)
        {
            bool present = RenoDX.Present(g), ours = g.RdxTag.Length > 0, optiNr = RenoDX.OptiNrEnabled(g.ExeDir);
            if (!present) { Guard(delegate { RdxInstall(g); }); return; }
            ContextMenuStrip m = new ContextMenuStrip();
            if (optiNr)
            {
                m.Items.Add("OptiScaler-DLSS-NR abschalten (nur RenoDX nutzen)").Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                        RenoDX.DisableOptiNr(g, Log);
                        ScanGame(g, false);
                        RefreshList(g.Root);
                    });
                };
                m.Items.Add(new ToolStripSeparator());
            }
            string latest = settings.Get("rdx.tag");
            ToolStripItem up = m.Items.Add(g.Outdated.Contains("RenoDX") ? "Aktualisieren auf " + RenoDX.ShortTag(latest) : ours ? "Neu installieren" : "Durch Tool-Version ersetzen");
            up.Click += delegate { Guard(delegate { RdxInstall(g); }); };
            m.Items.Add("ReShade.log öffnen").Click += delegate
            {
                string lg = Path.Combine(g.ExeDir, "ReShade.log");
                if (File.Exists(lg)) Process.Start("notepad.exe", "\"" + lg + "\""); else Log("Noch keine ReShade.log – das Spiel einmal starten.");
            };
            m.Items.Add("Hotkeys festlegen …").Click += delegate { ShowHotkeys(); };
            if (ours)
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(g.OptiInstalled ? "Entfernen – zurück zu OptiScaler" : "Entfernen").Click += delegate
                {
                    Guard(delegate
                    {
                        if (g.Running) throw new Exception("Bitte zuerst das Spiel beenden.");
                        if (Msg(this, "RenoDX DLSS5 aus „" + g.Name + "“ entfernen?" + (g.OptiInstalled ? "\nOptiScaler-DLSS-NR wird wieder eingeschaltet, falls das Tool es abgeschaltet hatte." : ""), "RenoDX DLSS5 entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        Log("=== RenoDX DLSS5 entfernen: " + g.Name + " ===");
                        RenoDX.Uninstall(g, Log);
                        settings.Set("engine:" + g.Root, "opti");
                        settings.Save();
                        ScanGame(g, false);
                        RefreshList(g.Root);
                    });
                };
            }
            ShowMenu(m, btnOpti);
        }

        // ================================================================ Hotkeys
        HotKey StatusHotKey() { return HotKey.ParseSetting(settings.Get("hk.status"), new HotKey(0x75, true, true, false)); }
        string StatusKey() { return StatusHotKey().ToString(); }

        void RegisterStatusKey()
        {
            try { Native.UnregisterHotKey(Handle, HotkeyId); } catch { }
            HotKey k = StatusHotKey();
            if (!Native.RegisterHotKey(Handle, HotkeyId, k.Mods | 0x4000, (uint)k.Vk))
                Log("Hinweis: Status-Hotkey " + k + " ist bereits von einem anderen Programm belegt.");
        }

        void ShowHotkeys()
        {
            GameEntry g = Selected();
            string dir = g != null ? g.ExeDir : null;
            bool hasRs = dir != null && g.HasReShade && g.WrongProxy == null;
            bool hasOpti = dir != null && File.Exists(Path.Combine(dir, "OptiScaler.ini"));
            string rsIni = dir != null ? Path.Combine(dir, "ReShade.ini") : null, optiIni = dir != null ? Path.Combine(dir, "OptiScaler.ini") : null;
            HotKey rs = hasRs ? HotKey.ParseReShade(Ini.Read(rsIni, "INPUT", "KeyOverlay")) : null;
            if (rs == null) rs = HotKey.ParseReShade(settings.Get("hk.rs"));
            HotKey opti = null;
            if (hasOpti) { int vk = Components.ParseVk(Components.ReadIniValue(optiIni, "ShortcutKey")); if (vk > 0) opti = new HotKey(vk, false, false, false); }
            bool nrEdit = g != null && g.Consumer == "OptiScaler DLSS-NR";
            HotKey nr = nrEdit && g.NrToggleVk > 0 ? new HotKey(g.NrToggleVk, false, false, false) : null;
            string nrInfo = g == null ? "" : nrEdit ? "OptiScaler DLSS-NR: ToggleKey in OptiScaler.ini (das Tool zeigt beim Drücken „DLSS 5 ON/OFF“ an)."
                : g.Consumer == "RenoDX DLSS5" ? "RenoDX DLSS5: F6 ist im Add-on fest eingebaut und lässt sich hier nicht ändern."
                : "Kein DLSS-5-Consumer in diesem Spiel.";
            using (HotkeyDialog d = new HotkeyDialog(g, rs, opti, nr, nrInfo, StatusHotKey(), hasRs, hasOpti, nrEdit))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Guard(delegate
                {
                    if (g != null && g.Running) Log("⚠ " + g.Name + " läuft – Änderungen greifen nach einem Neustart des Spiels. ReShade kann die ReShade.ini beim Beenden überschreiben, dann bitte erneut setzen.");
                    HotKey st = d.kStatus.Key;
                    if (!st.Same(StatusHotKey())) { settings.Set("hk.status", st.ToSetting()); RegisterStatusKey(); Log("Status-Hotkey: " + st); }
                    List<GameEntry> targets = d.chkAll.Checked ? games.Where(x => x.ExeDir != null).ToList() : new List<GameEntry>();
                    if (g != null && !targets.Contains(g)) targets.Insert(0, g);
                    if (d.kRs.Enabled && d.kRs.Key != null)
                    {
                        settings.Set("hk.rs", d.kRs.Key.ToReShade());
                        int n = 0;
                        foreach (GameEntry t in targets)
                        {
                            string ini = Path.Combine(t.ExeDir, "ReShade.ini");
                            if (!File.Exists(ini) || Util.DetectReShade(t.ExeDir).Count == 0) continue;
                            if (Ini.Write(ini, "INPUT", "KeyOverlay", d.kRs.Key.ToReShade(), true)) n++;
                        }
                        Log("ReShade-Menü: " + d.kRs.Key + " (KeyOverlay) in " + n + " Spiel(en).");
                    }
                    if (d.kOpti.Enabled && d.kOpti.Key != null)
                    {
                        string v = "0x" + d.kOpti.Key.Vk.ToString("X2");
                        int n = 0;
                        foreach (GameEntry t in targets)
                        {
                            string ini = Path.Combine(t.ExeDir, "OptiScaler.ini");
                            if (!File.Exists(ini)) continue;
                            if (Components.SetIniKey(ini, "ShortcutKey", v) || Ini.Write(ini, "Menu", "ShortcutKey", v, true)) n++;
                        }
                        Log("OptiScaler-Menü: " + d.kOpti.Key + " (ShortcutKey=" + v + ") in " + n + " Spiel(en).");
                    }
                    if (d.kNr.Enabled && d.kNr.Key != null && g != null && d.kNr.Key.Vk != g.NrToggleVk)
                        Components.SetNrToggleKey(g, d.kNr.Key.Vk, Log);
                    settings.Save();
                    SetTip(btnOverlay, "Einblendung im Spiel: „DLSS 5 ON/OFF“ und „MFG 6x“ für ein paar Sekunden.\nF6 = DLSS 5 an/aus (Hotkey von RenoDX DLSS5) · " + StatusKey() + " = Status jetzt einblenden\nHier auch: Hotkeys für ReShade-/OptiScaler-Menü festlegen");
                    if (g != null) { RefreshGameState(g); UpdateDetail(); }
                });
            }
        }

        Button btnFixFlip, btnDll, btnPanel, btnDgv, btnMv;

        void OnFeedPanel(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null) return;
            bool dx10 = (g.Api ?? "").Contains("DX10") && !(g.Api ?? "").Contains("DX11") && !(g.Api ?? "").Contains("DX12");
            using (FeedPanelDialog d = new FeedPanelDialog(g, dx10))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Guard(delegate
                {
                    FeedPanel.Apply(g, d.cmbMode.SelectedIndex, d.kKey.Key, d.cmbCorner.SelectedIndex, (int)d.numScale.Value, Log);
                    try { FeedPanel.SetToggle(g, d.kToggle.Key, Log); }
                    catch (Exception ex) { Log("⚠ " + ex.Message); }
                    Log(d.cmbMode.SelectedIndex == 2 ? g.Name + ": DLSS-5-Panel bleibt im eigenen Fenster (Pos1 im Helferfenster öffnet es)."
                        : "✓ " + g.Name + ": DLSS-5-Panel erscheint im Spiel mit " + d.kKey.Key + " – Esc blendet es aus. Gilt ab dem nächsten Spielstart.");
                    if (g.Running) Log("⚠ Das Spiel läuft – der Helfer liest die Einstellung erst beim nächsten Start.");
                    UpdateDetail();
                });
            }
        }

        // nvngx_dlssg.dll dieses Spiels direkt durch die hinterlegte ersetzen (lädt sie vorher, falls nötig)
        void OnDllReplace(object sender, EventArgs e)
        {
            GameEntry g = Selected();
            if (g == null) return;
            if (g.Running) { Log("Bitte zuerst das Spiel beenden."); return; }
            btnDll.Enabled = false;
            RunBg("DLL ersetzen", delegate
            {
                try
                {
                    if (!File.Exists(dllPath) || Util.GetVersion(dllPath).Major < 310)
                    {
                        Components.UpdateDlssg(settings, CacheDir, Log);
                        if (File.Exists(settings.Get("dll"))) dllPath = settings.Get("dll");
                    }
                    if (!File.Exists(dllPath)) throw new Exception("Keine neue nvngx_dlssg.dll im Tool – „Aus Bibliothek“ oder „Wählen…“ nutzen.");
                    Version nv = Util.GetVersion(dllPath);
                    if (!Components.IsPe64(dllPath)) throw new Exception("Die hinterlegte nvngx_dlssg.dll ist keine 64-Bit-Windows-DLL.");
                    Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
                    int n = 0;
                    foreach (string d in Util.FindFiles(g.Root, Util.DllName, 10))
                    {
                        Version dv = Util.GetVersion(d);
                        if (dv != null && dv >= nv) { Log("  bereits " + Util.VerText(dv) + ": " + d); continue; }
                        if (!File.Exists(d + Util.BackupExt)) File.Copy(d, d + Util.BackupExt);
                        File.Copy(dllPath, d, true);
                        man[d] = "replaced|" + Util.Fingerprint(d);
                        Log("  nvngx_dlssg.dll " + Util.VerText(dv) + " → " + Util.VerText(Util.GetVersion(d)) + ": " + d);
                        n++;
                    }
                    Util.WriteManifest(g.ExeDir, man);
                    settings.Set("repl:" + g.Root, "1");
                    settings.Save();
                    Log(n > 0 ? "✓ " + g.Name + ": " + n + " DLL(s) auf " + Util.VerText(nv) + " gebracht (Original gesichert)." : g.Name + ": nichts zu ersetzen.");
                    Ui(delegate { UpdateFiles(); ScanGame(g, false); RefreshList(g.Root); });
                }
                finally { Ui(delegate { btnDll.Enabled = true; }); }
            }, delegate (Exception ex)
            {
                Msg(this, "nvngx_dlssg.dll konnte nicht ersetzt werden:\n" + ex.Message, "DLL ersetzen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
        }


        void OnFixFlip(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                string ini = Path.Combine(g.ExeDir, "ReShade.ini");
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
                chkFlip.Checked = false;
                Log("✓ " + g.Name + ": Software-Pacing ausgeschaltet – " + (g.IniForce >= 2 ? g.IniForce + "x" : "der Multiplikator") + " wird ab dem nächsten Spielstart erzwungen." + (g.Running ? " (Spiel läuft – bitte neu starten.)" : ""));
                RefreshGameState(g);
                lv.Invalidate();
                UpdateDetail();
            });
        }
    }
}
