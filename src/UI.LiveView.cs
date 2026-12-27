// MFG Unlock Manager – Live-Ansicht: Fenster, das sich während des Spiels jede Sekunde aktualisiert
// Quellen: MFG Probe (FPS, API, Auflösung, Tiefe, Effekte), Feeder-Helfer (RenoDX-Status), Status-Zeilen der Einblendung.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        Form liveView;

        void OpenLiveView(GameEntry g)
        {
            if (liveView != null && !liveView.IsDisposed) { liveView.Close(); }
            Form f = new Form();
            f.Text = I18n.T("Live-Ansicht – ") + g.Name;
            f.Size = new Size(620, 640);
            f.StartPosition = FormStartPosition.CenterParent;
            f.BackColor = Theme.Bg; f.ForeColor = Theme.Text; f.Font = Theme.Body;
            f.MinimizeBox = true; f.ShowInTaskbar = true; f.TopMost = settings.Get("live.top") == "1";

            List<double> fpsHist = new List<double>();
            Panel graph = new Panel();
            graph.Dock = DockStyle.Top; graph.Height = 120; graph.BackColor = Theme.Card;
            typeof(Panel).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(graph, true, null);
            graph.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics gr = e.Graphics;
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = graph.ClientRectangle;
                r.Inflate(-10, -10);
                using (Brush mut = new SolidBrush(Theme.Muted))
                {
                    if (fpsHist.Count < 2) { gr.DrawString(I18n.T("FPS-Verlauf – wartet auf Daten der MFG Probe …"), Theme.Small, mut, r.X, r.Y); return; }
                    double max = Math.Max(30, fpsHist.Max() * 1.15);
                    PointF[] pts = new PointF[fpsHist.Count];
                    for (int i = 0; i < fpsHist.Count; i++)
                        pts[i] = new PointF(r.X + r.Width * i / 119f, (float)(r.Bottom - r.Height * Math.Min(1.0, fpsHist[i] / max)));
                    using (Pen grid = new Pen(Theme.Border))
                        foreach (double lv in new[] { 30.0, 60.0, 120.0, 240.0 })
                            if (lv < max)
                            {
                                float y = (float)(r.Bottom - r.Height * lv / max);
                                gr.DrawLine(grid, r.X, y, r.Right, y);
                                gr.DrawString(lv.ToString("0"), Theme.Small, mut, r.Right - 24, y - 13);
                            }
                    using (Pen p = new Pen(Theme.Accent, 2f)) gr.DrawLines(p, pts);
                    gr.DrawString(fpsHist[fpsHist.Count - 1].ToString("0") + " FPS", Theme.Bold, Brushes.White, r.X, r.Y);
                }
            };

            TextBox t = new TextBox();
            t.Multiline = true; t.ReadOnly = true; t.ScrollBars = ScrollBars.Vertical; t.WordWrap = false;
            t.Font = new Font("Consolas", 9.5f); t.BackColor = Theme.Card; t.ForeColor = Theme.Text; t.BorderStyle = BorderStyle.None;
            t.Dock = DockStyle.Fill;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom; bottom.Height = 40; bottom.BackColor = Theme.Card;
            CheckBox top = new DarkCheck();
            top.Text = I18n.T("Immer im Vordergrund"); top.ForeColor = Theme.Text; top.AutoSize = true; top.Location = new Point(10, 11);
            top.Checked = f.TopMost;
            top.CheckedChanged += delegate { f.TopMost = top.Checked; settings.Set("live.top", top.Checked ? "1" : "0"); settings.Save(); };
            bottom.Controls.Add(top);

            Panel gap = new Panel(); gap.Dock = DockStyle.Top; gap.Height = 6; gap.BackColor = Theme.Bg;
            f.Controls.Add(t);
            f.Controls.Add(gap);
            f.Controls.Add(graph);
            f.Controls.Add(bottom);

            Timer timer = new Timer();
            timer.Interval = 1000;
            string lastText = null;
            long lastFrames = -1;
            timer.Tick += delegate
            {
                try
                {
                    ProbeInfo p = Probe.ForGame(g);
                    if (p != null && p.Alive && p.Frames != lastFrames)
                    {
                        lastFrames = p.Frames;
                        fpsHist.Add(p.Fps);
                        if (fpsHist.Count > 120) fpsHist.RemoveAt(0);
                        graph.Invalidate();
                    }
                    string text = I18n.T(LiveText(g, p)).Replace("\r\n", "\n").Replace("\n", "\r\n");
                    if (text != lastText) { int sel = t.SelectionStart; t.Text = text; t.SelectionStart = Math.Min(sel, t.Text.Length); lastText = text; }
                }
                catch (Exception ex) { t.Text = ex.Message; }
            };
            f.FormClosed += delegate { timer.Stop(); timer.Dispose(); };
            liveView = f;
            f.Show(this);
            timer.Start();
        }

        string LiveText(GameEntry g, ProbeInfo p)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(g.Name + (g.Running ? "  ● läuft" + (g.RunExe != null ? " (" + Path.GetFileName(g.RunExe) + ")" : "") + " seit " + g.RunStart.ToString("HH:mm:ss") : "  ○ läuft nicht"));
            sb.AppendLine();
            if (p == null)
                sb.AppendLine(Probe.Installed(g) ? "MFG Probe: noch keine Meldung – Spiel starten." : "MFG Probe ist in diesem Spiel nicht installiert (Rechtsklick auf „Diagnose“ › „MFG Probe hier installieren“) – ohne sie gibt es hier nur die Log-Auswertung.");
            else
            {
                sb.AppendLine("MFG Probe " + p.Version + (p.Alive ? "  ● live" : "  (Stand " + p.Time.ToString("HH:mm:ss") + ")"));
                sb.AppendLine("  " + p.ApiText + " · " + p.Width + "×" + p.Height + " · " + p.Fps.ToString("0") + " FPS · schlechtestes Bild " + p.WorstMs.ToString("0.0") + " ms · " + p.Frames + " Bilder");
                sb.AppendLine("  Tiefenpuffer: " + (p.DepthMaxSamples == 0 ? "keiner gesehen" : p.DepthMsaa > 0 ? "mit MSAA (" + p.DepthMaxSamples + "x) – Tiefe fehlt den Effekten" : "vorhanden, ohne MSAA"));
                sb.AppendLine();
                sb.AppendLine("Effekte (" + p.Techniques.Count(y => y.Enabled) + " von " + p.Techniques.Count + " aktiv):");
                foreach (ProbeTech x in p.Techniques.OrderByDescending(y => y.Enabled).ThenBy(y => y.Name).Take(30))
                    sb.AppendLine("  " + (x.Enabled ? "● " : "○ ") + x.Name + "  (" + x.Effect + ")");
            }
            sb.AppendLine();

            if (g.FeedPresent && g.Is32 && g.ExeDir != null)
            {
                string hrs = Path.Combine(g.ExeDir, "host64", "ReShade.log");
                bool fresh = g.Running && File.Exists(hrs) && (File.GetLastWriteTime(hrs) >= g.RunStart.AddSeconds(-5) || new FileInfo(hrs).Length != g.HostLen0);
                NrVerdict v = fresh ? LogParse.Verdict(ReadShared(hrs)) : null;
                sb.AppendLine("DLSS 5 im 64-Bit-Helfer:");
                if (!g.Running) sb.AppendLine("  –");
                else if (!fresh) sb.AppendLine("  Helfer hat in diesem Lauf noch nichts geschrieben.");
                else if (v == null) sb.AppendLine("  Helfer läuft, noch kein Status von RenoDX.");
                else sb.AppendLine("  RenoDX: " + v.State + (v.Engaged ? "" : " (Stufe " + v.Stage + ")") + " · " + v.Evals + " Berechnungen" + (v.FpsWith > 0 ? " · ca. " + v.FpsWith + " FPS mit / " + v.FpsWithout + " ohne DLSS 5" : ""));
                int mode = FeedPanel.Mode(g);
                sb.AppendLine("  Feeder-Modus: " + (mode == 2 ? "Full DLSS path" : mode == 1 ? "Transport test" : mode == 0 ? "Inert (macht nichts!)" : "?"));
                sb.AppendLine();
            }

            if (p != null && p.Alive)
            {
                sb.AppendLine("Einblendung im Spiel:");
                foreach (KeyValuePair<string, KeyValuePair<string, Color>> l in StatusLines(g, p))
                    if (l.Value.Key.Length > 0)
                    {
                        Color c = l.Value.Value;
                        string mark = c.ToArgb() == StGreen.ToArgb() ? "✓" : c.ToArgb() == StRed.ToArgb() ? "✗" : c.ToArgb() == StYellow.ToArgb() ? "⚠" : "·";
                        sb.AppendLine("  " + mark + " " + l.Value.Key);
                    }
                sb.AppendLine();
            }

            GoodState s = Profiles.Load(g);
            if (s != null) sb.AppendLine("Funktionierender Stand: " + s.Reason + " (" + s.Time.ToLocalTime().ToString("dd.MM. HH:mm") + ")" + (g.GoodDev > 0 ? " – " + g.GoodDev + " Abweichung(en) beim Start" : ""));
            return sb.ToString();
        }
    }
}
