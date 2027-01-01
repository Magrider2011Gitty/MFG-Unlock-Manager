// MFG Unlock Manager – Update-Hinweis beim Start, Probe überall aktuell halten
using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        volatile string toolUpdate;          // neuere Tool-Version, die beim Start gefunden wurde
        volatile bool startupUpdateShown;

        // Versionsnummer in der Kopfzeile, rechts neben dem Namen; gibt es eine neuere, steht sie gleich daneben
        Rectangle verRect = new Rectangle(240, 14, 60, 20);

        string VersionText()
        {
            string u = toolUpdate;
            return "v" + Program.AppVersion + (u != null ? " → " + u : "");
        }

        void PlaceVersion()
        {
            verRect.X = 22 + TextRenderer.MeasureText("MFG Unlock Manager", Theme.Title).Width + 4;
            verRect.Width = TextRenderer.MeasureText(VersionText(), Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width + 20;
            btnLang.Left = verRect.Right + 12;
            btnSafe.Left = btnLang.Right + 6;
            if (btnEasy != null) { btnEasy.Left = btnSafe.Right + 18; btnPro.Left = btnEasy.Right - 1; }
            header.Invalidate();
        }

        // Kurz nach dem Start leise nachsehen, ob es eine neue Tool-Version gibt; dann den Update-Knopf hervorheben
        void StartupUpdateCheck()
        {
            if (settings.Get("upd.repo").Length == 0 || settings.Get("upd.startup") == "0") return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(4000);
                    ReleaseAsset a = Components.LatestAsset(settings.Get("upd.repo"), 0, n => n.Equals("MFG-Unlock-Manager.exe", StringComparison.OrdinalIgnoreCase) ? 3 : 0);
                    Version cur = Components.ParseVersion(Program.AppVersion), nv = Components.ParseVersion(a.Tag);
                    if (nv == null || cur == null || nv <= cur) return;
                    toolUpdate = a.Tag;
                    startupUpdateShown = true;
                    Log("⬆ Neue Version " + a.Tag + " des MFG Unlock Managers verfügbar – oben auf „⬆ Update " + a.Tag + "“ klicken.");
                    Ui(delegate
                    {
                        PlaceVersion();
                        btnCheck.Text = I18n.T("⬆ Update ") + a.Tag;
                        btnCheck.BackColor = Color.FromArgb(118, 185, 0);
                        btnCheck.ForeColor = Color.Black;
                        SetTip(btnCheck, "Neue Tool-Version " + a.Tag + " – klicken zum Herunterladen und Neustarten.\nRechtsklick: Komponenten prüfen · Update-Quelle festlegen.");
                    });
                }
                catch { }
            });
        }

        // Liegt im Tool eine neuere Probe, wird sie in allen Spielen ersetzt, die gerade nicht laufen
        void RefreshProbesEverywhere()
        {
            int n = 0;
            foreach (GameEntry g in games.ToList())
            {
                try
                {
                    if (!g.Running && !Hold.Is(settings, g, "dxvk") && Dxvk.Outdated(g)) Dxvk.Refresh(g, settings, Log);
                    if (!g.Running && !Hold.Is(settings, g, "reshade") && Bundle.Outdated(g)) { Bundle.Refresh(g, settings, Log); continue; }
                    if (g.Running || g.ExeDir == null || !Probe.Installed(g) || !Probe.Outdated(g, settings)) continue;
                    Probe.Refresh(g, settings, Log);
                    n++;
                }
                catch (Exception ex) { Log("MFG Probe in " + g.Name + ": " + ex.Message); }
            }
            if (n > 0) Log("✓ MFG Probe in " + n + " Spiel(en) aktualisiert.");
        }
    }
}
