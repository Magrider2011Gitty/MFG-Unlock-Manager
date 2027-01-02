// MFG Unlock Manager – einfache Ansicht: Anbindung (Zustand sammeln, schalten, alles entfernen)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        bool easy, easyBusy;
        EasyView easyView;
        Button btnEasy, btnPro, btnEasyClear, btnEasyMore;
        Gpu gpuKind = Gpu.Unknown;

        void BuildEasy()
        {
            easy = settings.Get("easy") != "0";
            btnEasy = Btn(header, "Einfach", 452, 13, 66, 22, delegate { SetEasy(true); }, Theme.Input, Theme.Text);
            btnPro = Btn(header, "Profi", 517, 13, 52, 22, delegate { SetEasy(false); }, Theme.Input, Theme.Text);
            btnEasy.Font = btnPro.Font = Theme.SmallBold;
            SetTip(btnEasy, "Nur das Wichtigste: pro Spiel ein paar Schalter.");
            SetTip(btnPro, "Alle Einstellungen, Bausteine und Prüfungen.");
            PlaceVersion();
            easyView = new EasyView();
            easyView.Toggle = OnEasy;
            det.Controls.Add(easyView);
            btnEasyClear = Btn(det, "Alles aus diesem Spiel entfernen", 18, 560, 226, 28, OnEasyClear, Theme.Input, Theme.Red);
            btnEasyMore = Btn(det, "Mehr Einstellungen …", 320, 560, 154, 28, delegate { SetEasy(false); }, Theme.Input, Theme.Text);
            btnEasyClear.Font = btnEasyMore.Font = Theme.Small;
            SetTip(btnEasyClear, "Nimmt alles heraus, was dieses Tool in den Spielordner gelegt hat, und stellt gesicherte Originaldateien wieder her.\nMods und Dateien anderer Programme bleiben.");
        }

        void SetEasy(bool on)
        {
            if (easy == on) return;
            easy = on;
            settings.Set("easy", on ? "1" : "0"); settings.Save();
            ApplyEasy();
            lv.Columns[2].Text = !easy && ViewMode == 1 ? "API" : "FG-DLL";
            RefreshList();
            if (ViewMode != 0) AnalyzeForFeeder();
        }

        void ApplyEasy()
        {
            foreach (Button b in new[] { btnEasy, btnPro })
            {
                bool sel = (b == btnEasy) == easy;
                b.BackColor = sel ? Theme.Accent : Theme.Input; b.ForeColor = sel ? Color.Black : Theme.Muted;
                b.FlatAppearance.BorderColor = sel ? Theme.Accent : Theme.Border;
            }
            cmbView.Visible = !easy; btnOverlay.Visible = !easy;
            easyView.Visible = btnEasyClear.Visible = btnEasyMore.Visible = easy;
            foreach (Control c in new Control[] { btnPreview, btnInstall, btnIni, btnUninstall, tabCheck, tabMods }) c.Visible = !easy;
            btnPlay.Left = easy ? 308 : 248;
            btnDiag.SetBounds(easy ? 390 : 404, 15, easy ? 84 : 70, 24);
            txtLog.Visible = !easy; lblLast.Visible = easy;
            if (!easy) { txtLog.SelectionStart = txtLog.TextLength; txtLog.ScrollToCaret(); }
            lblTitle.Width = easy ? 286 : 226;
            lv.Columns[1].Width = 85; lv.Columns[2].Width = easy ? 0 : 80;
            lv.Columns[3].Text = easy ? "EINGESCHALTET" : ViewMode == 1 ? "FEEDER-STATUS" : "MFG-STATUS";
            if (easy) foreach (Control c in new Control[] { easyView, btnEasyClear, btnEasyMore }) c.BringToFront();
            string f = settings.Get("compFold");
            SetFold(easy || f == "1" || f.Length == 0 && !Missing().Any(x => Needed.Contains(x)), false);
        }

        // ---------------------------------------------------------------- Zustand
        static bool PictureOn(GameEntry g)
        {
            try { return g.ExeDir != null && Bundle.Active(g) && PresetEdit.PictureOn(PresetLines(g)); } catch { return false; }
        }

        EasyFacts FactsOf(GameEntry g)
        {
            EasyFacts f = new EasyFacts();
            f.Gpu = gpuKind;
            f.AntiCheat = g.AntiCheat;
            f.Is32 = g.Is32; f.HasFg = g.HasFg; f.OnlyTwo = g.OnlyTwo;
            f.AltFg = g.AltFg; f.AltWhy = AltFg.Why(g); f.AnrWhy = Anr.Why(g);
            // „Mehr Bilder“ löst sich gegenseitig ab: Ein eigener Ersatz ist kein Hindernis für den anderen
            if (g.AltFg == "anr") f.AltWhy = AltFgRule.Why(g.Is32, g.Api, g.AntiCheat != null, g.FeedPresent, false, AltFg.Input(g));
            if (g.AltFg == "fsr" || g.AltFg == "xess") f.AnrWhy = AltFgRule.WhyAnr(g.Is32, g.Api, g.AntiCheat != null, g.FeedPresent, g.HasFg, false);
            f.MfgOn = g.AddonInstalled && g.IniEnabled;
            f.Mult = g.IniForce >= 2 ? g.IniForce + "x" : g.OnlyTwo ? "2x" : "bis " + g.IniMax + "x";
            f.PicOn = g.PicOn;
            f.DxvkSuits = Dxvk.Suits(g); f.DxvkOn = Dxvk.Active(g);
            bool old = Legacy.NeedsDgVoodoo(g), viaDxvk = old && (Dxvk.Active(g) || Dxvk.Preferred(g, settings));
            if (!g.HasReShade && !viaDxvk && Components.ReShadeProxyFor(g.Api) == null)
                f.ReShadeWhy = (g.Api ?? "").Contains("Vulkan") ? "bei Vulkan-Spielen erst ReShade über dessen Setup einrichten" : "für diese alte DirectX-Fassung nicht möglich";
            if (g.Exe == null) f.ReShadeWhy = f.AltWhy = f.AnrWhy = "keine Spiel-EXE gefunden";
            f.Dlss5On = g.FeedPresent || RenoDX.Present(g) || (g.Consumer != null && g.HasDlssnr);
            f.Dlss5Ours = g.FeedTag.Length > 0 || g.RdxTag.Length > 0;
            f.Dlss5Why = g.Exe == null ? "keine Spiel-EXE gefunden" : g.AltFg.Length > 0 && !DirectRdx(g) ? "nicht zusammen mit FSR, XeSS oder ANR" : old && !g.Is32 && !Dxvk.Suits(g) ? "für diese alte DirectX-Fassung nicht möglich" : f.ReShadeWhy;
            return f;
        }

        List<EasyItem> EasyItems(GameEntry g) { return EasyRule.Items(FactsOf(g)); }

        // Die Liste zeichnet oft; gerechnet wird nur, wenn sich etwas geändert hat
        StatusInfo EasyStatus(GameEntry g)
        {
            if (g == null) return StatusFor(g);
            string key = g.Running + "|" + g.LoadState + "|" + g.NrState + "|" + g.AnrSeen + "|" + gpuKind + "|" + g.Analyzed + "|" + g.PicOn;
            StatusInfo s = g.EasyInfo;
            if (s == null || g.EasyKey != key) { s = EasyStatusOf(g); g.EasyInfo = s; g.EasyKey = key; }
            return s;
        }

        StatusInfo EasyStatusOf(GameEntry g)
        {
            StatusInfo real = StatusFor(g);
            StatusInfo s = new StatusInfo();
            s.Parts = EasyItems(g).Where(x => x.On).ToList();
            string on = EasyRule.Short(s.Parts), split = EasyRule.Split(s.Parts);
            bool free = s.Parts.Count > 0 && s.Parts.All(x => x.Free);
            s.Short = on;
            if (g.AntiCheat != null && on.Length == 0) { s.State = St.Disabled; s.Short = "Anti-Cheat"; s.Title = "GESPERRT – ONLINE-SCHUTZ ERKANNT"; s.Detail = "Das Spiel nutzt " + g.AntiCheat + ". Eingriffe können dort zu einer Sperre führen, deshalb bleibt hier alles aus."; s.Color = Theme.Red; return s; }
            bool ours = g.AddonInstalled || g.FeedPresent || g.AltFg.Length > 0;
            if (ours && (real.State == St.Error || real.State == St.Incomplete || (g.AltFg == "anr" && g.AnrSeen < 0 && !g.Running)))
            {
                s.State = real.State; s.Title = real.State == St.Error ? "ETWAS STIMMT NICHT" : g.AltFg == "anr" ? "ANR LIEF BEIM LETZTEN MAL NICHT" : "ES FEHLT NOCH ETWAS"; s.Detail = real.Detail; s.Color = real.Color; return s;
            }
            if (g.Running) { s.State = St.Starting; s.Title = "SPIEL LÄUFT"; s.Detail = on.Length > 0 ? split : "Ohne Zusätze gestartet."; s.Color = free ? Theme.Free : Theme.Accent; if (on.Length > 0) s.State = St.Active; return s; }
            if (on.Length > 0) { s.State = St.Installed; s.Title = free ? "EINGERICHTET – LÄUFT OHNE NVIDIA" : "EINGERICHTET"; s.Detail = split; s.Color = free ? Theme.Free : Theme.Accent; return s; }
            s.State = St.Ready; s.Title = "NOCH NICHTS EINGESCHALTET"; s.Detail = "Wähle unten, was du möchtest. Alles lässt sich wieder ausschalten."; s.Color = Theme.Muted;
            return s;
        }

        void UpdateEasy(GameEntry g)
        {
            if (!easy || easyView == null) return;
            if (modsView != null) modsView.Visible = false;
            foreach (Control c in new Control[] { easyView, btnEasyClear, btnEasyMore }) c.BringToFront();
            if (g == null) { easyView.Show(null, new List<EasyItem>()); btnEasyClear.Enabled = false; return; }
            List<EasyItem> l = EasyItems(g);
            easyView.Locked = g.Running || easyBusy;
            easyView.LockText = g.Running ? "Das Spiel läuft. Zum Umschalten bitte erst beenden." : easyBusy ? "Einen Moment, das Tool arbeitet …" : "";
            easyView.Hint = l.Count(x => x.Frames && x.Can) > 1 ? "Von „Mehr Bilder“ läuft immer nur eines: Einschalten löst das andere ab." : "";
            easyView.Show(g.Root, l);
            btnEasyClear.Enabled = !g.Running && !easyBusy && HasOurs(g);
        }

        static bool HasOurs(GameEntry g)
        {
            return g.ExeDir != null && (g.AddonInstalled || g.AltFg.Length > 0 || Util.ReadManifest(g.ExeDir).Count > 0);
        }

        // ---------------------------------------------------------------- Schalten
        void EasyRun(GameEntry g, string what, Action work, Action then)
        {
            easyBusy = true; UpdateEasy(g);
            RunBg(what, delegate
            {
                try { work(); }
                catch (Exception ex) { EasyError(ex); throw; }
                finally
                {
                    Ui(delegate
                    {
                        easyBusy = false;
                        Guard(delegate { UpdateFiles(); ScanGame(g, false); RefreshList(g.Root); });
                    });
                }
                if (then != null) Ui(delegate { Guard(delegate { then(); }); });
            }, null);
        }

        // In der einfachen Ansicht ist das Protokoll klein: Fehler deshalb auch als Meldung
        void EasyError(Exception ex)
        {
            if (!easy) return;
            Ui(delegate { Msg(this, "Das hat nicht geklappt:\n\n" + ex.Message, "MFG Unlock Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
        }

        void OnEasy(EasyItem i)
        {
            GameEntry g = Selected();
            if (g == null || easyBusy) return;
            Guard(delegate
            {
                RequireGame();
                NotRunning(g);
                switch (i.Key)
                {
                    case "bild": EasyRun(g, "Bildverbesserung", delegate { SetPicture(g, !i.On); }, null); break;
                    case "dxvk": if (i.On) SetDxvk(g, false); else EasyRun(g, Dxvk.Name, delegate { NeedReShade(g); }, delegate { SetDxvk(g, true); }); break;
                    case "mfg": if (i.On) OnUninstall(null, null); else EasyRun(g, "ReShade", delegate { NeedReShade(g); }, delegate { chkEnabled.Checked = true; OnInstall(null, null); }); break;
                    case "dlss5": if (i.On) EasyDlss5Off(g); else if (DirectRdx(g)) DirectRdxSetup(g); else FeederSetup(g); break;
                    default: SetAltFg(g, i.On ? "" : i.Key, false); break;
                }
            });
        }

        // ReShade gehört zu fast allem dazu; die einfache Ansicht nimmt gleich unsere Fassung
        internal void NeedReShade(GameEntry g)
        {
            if (!g.Analyzed) RefreshGameState(g);
            if (g.WrongProxy != null) { Components.FixReShadeProxy(g, Log); RefreshGameState(g); }
            if (g.HasReShade) return;
            if (!File.Exists(settings.Get(g.Is32 ? "rs.dll32" : "rs.dll"))) Components.UpdateReShade(settings, Log);
            InstallRs(g, settings.Get("upd.repo").Length > 0 && g.AntiCheat == null);
            RefreshGameState(g);
        }

        internal void SetPicture(GameEntry g, bool on)
        {
            if (on)
            {
                NeedReShade(g);
                if (!Bundle.Active(g)) { NeedBundle(); Bundle.Enable(g, Log); }
            }
            List<string> l = PresetLines(g);
            PresetEdit.SetPicture(l, on);
            SavePreset(g, l);
            RefreshGameState(g);
            Log("✓ " + g.Name + ": Bildverbesserung " + (on ? "eingeschaltet. Im Spiel öffnet F8 das Menü mit „Sanft“, „Klar“ und „Kräftig“." : "ausgeschaltet."));
        }

        void EasyDlss5Off(GameEntry g)
        {
            if (Msg(this, "DLSS 5 aus „" + g.Name + "“ entfernen?\n\nEs verschwinden nur Dateien, die dieses Tool dafür abgelegt hat.", "DLSS 5", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            EasyRun(g, "DLSS 5", delegate { RemoveDlss5(g); }, null);
        }

        internal void RemoveDlss5(GameEntry g)
        {
            bool pic = g.PicOn;
            if (g.RdxTag.Length > 0) { RenoDX.Uninstall(g, Log); RefreshGameState(g); }
            if (g.FeedTag.Length > 0)
            {
                Components.RemoveFeederSetup(g, Log); RefreshGameState(g);
                // Der Feeder nimmt sein ReShade mit. Was noch darauf aufbaut, bekommt es zurück.
                if (pic || g.AddonInstalled) { NeedReShade(g); if (pic) SetPicture(g, true); }
            }
        }

        void OnEasyClear(object sender, EventArgs e)
        {
            Guard(delegate
            {
                GameEntry g = RequireGame();
                NotRunning(g);
                if (Msg(this, "Alles, was dieses Tool in „" + g.Name + "“ eingerichtet hat, wird entfernt. Gesicherte Originaldateien kommen zurück.\n\nMods und Dateien anderer Programme bleiben unberührt. Fortfahren?", "Alles entfernen", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                EasyRun(g, "Alles entfernen", delegate { ClearGame(g); }, null);
            });
        }

        // Hilfsdateien der Effekte, danach leere Ordner. Was jemand selbst dort abgelegt hat, bleibt.
        static void ClearRest(GameEntry g)
        {
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            if (!g.HasReShade) foreach (string p in new[] { "feed", "feedkit", "probe" }) Components.RemoveByPrefix(g.ExeDir, man, p, delegate { });
            Util.WriteManifest(g.ExeDir, man);
            string sh = Path.Combine(g.ExeDir, "reshade-shaders");
            if (!Directory.Exists(sh)) return;
            foreach (string d in Directory.GetDirectories(sh, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).Concat(new[] { sh }))
                if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
        }

        // Reihenfolge wie beim Ausziehen: das zuletzt Übergezogene zuerst
        internal void ClearGame(GameEntry g)
        {
            Log("=== Alles entfernen: " + g.Name + " ===");
            List<string> bad = new List<string>();
            Action<bool, string, Action> step = delegate (bool need, string what, Action a)
            {
                if (!need) return;
                try { a(); } catch (UnauthorizedAccessException) { throw; } catch (Exception ex) { bad.Add(what + " (" + ex.Message + ")"); }
                RefreshGameState(g);
            };
            RefreshGameState(g);
            step(g.AltFg.Length > 0, "Frame Generation", delegate { AltFg.Disable(g, Log); });
            step(g.AddonInstalled || g.Backups.Count > 0, "MFG-Addon", delegate { RemoveMfg(g); ScanGame(g, false); });
            step(Dxvk.Active(g), Dxvk.Name, delegate { Dxvk.Disable(g, Log); });
            step(g.RdxTag.Length > 0, "RenoDX DLSS5", delegate { RenoDX.Uninstall(g, Log); });
            step(g.FeedTag.Length > 0, "DLSS5-Feeder", delegate { Components.RemoveFeederSetup(g, Log); });
            step(g.BridgeTag.Length > 0, "DLSS5-Bridge", delegate { Components.UninstallRoute(g, "bridge", Components.BridgeMetaKey, "DLSS5-Bridge", Log); });
            step(g.OptiTag.Length > 0, "OptiScaler", delegate { Components.UninstallOpti(g, Log); });
            step(Bundle.Active(g), Bundle.Name, delegate { List<string> l = PresetLines(g); if (PresetEdit.PictureOn(l)) { PresetEdit.SetPicture(l, false); SavePreset(g, l); } Bundle.Disable(g, Log); });
            step(Util.ReadManifest(g.ExeDir).Values.Any(v => v.StartsWith("rsinst|")), "ReShade", delegate { Components.UninstallReShadeOnly(g, Log); });
            step(true, "Effekt-Dateien", delegate { ClearRest(g); });
            if (bad.Count > 0) Log("⚠ Nicht entfernt: " + string.Join("; ", bad.ToArray()));
            else Log("✓ " + g.Name + ": alles entfernt, was dieses Tool eingerichtet hat.");
        }
    }
}
