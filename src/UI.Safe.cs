// MFG Unlock Manager – Oberfläche: Sicherung auf NAS oder zweite Platte (siehe Safe.cs)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        Button btnSafe;

        string DriverForSafe() { return driverVer == null ? "" : DriverName(driverVer); }

        // Nach einem Lauf, in dem MFG oder DLSS 5 funktioniert hat, und höchstens einmal je Woche beim Start
        void AutoSafe(string reason)
        {
            if (!Safe.Auto(settings)) return;
            try
            {
                if (Safe.Create(settings, games.ToList(), reason, DriverForSafe(), false, null, Log) != null) SafeSources();
                settings.Set("backup.last", DateTime.Now.ToString("yyyy-MM-dd")); settings.Set("backup.fail", ""); settings.Save();
            }
            catch (Exception ex)
            {
                // Das NAS schläft oft; einmal am Tag melden reicht
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                if (settings.Get("backup.fail") == today) return;
                settings.Set("backup.fail", today); settings.Save();
                Log("⚠ Automatische Sicherung nicht möglich: " + ex.Message);
            }
        }

        void SafeSources()
        {
            try { Safe.Sources(settings, Log); }
            catch (Exception ex) { Log("ℹ Quellcode konnte nicht mitgesichert werden (" + ex.Message + ") – die Sicherung selbst ist vollständig."); }
            FillMirror(true);
        }

        // Tool und eigene Bausteine auf dem NAS mitführen, damit es ohne GitHub weitergeht
        void FillMirror(bool always)
        {
            if (!Mirror.NasOn) return;
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (!always && settings.Get("mirror.last") == today) return;
            settings.Set("mirror.last", today); settings.Save();
            try { Mirror.Fill(Log); }
            catch (Exception ex) { Log("ℹ Ablage auf dem NAS nicht aktualisiert: " + ex.Message); }
        }

        void MirrorMenu(ToolStripItemCollection to)
        {
            ToolStripMenuItem m = new ToolStripMenuItem("Zweite Ablage (falls GitHub ausfällt)");
            m.DropDownItems.Add("Prüfen, was dort liegt").Click += delegate { RunBg("Zweite Ablage", delegate { string t = Mirror.Report(); Ui(delegate { ShowText("Zweite Ablage", t); }); }, null); };
            ToolStripMenuItem nas = new ToolStripMenuItem("Auf dem NAS mitführen (Ordner der Sicherung)");
            nas.Checked = Mirror.NasOn; nas.Enabled = Safe.On(settings);
            nas.Click += delegate
            {
                settings.Set("mirror.nas", Mirror.NasOn ? "0" : "1"); settings.Save();
                if (Mirror.NasOn) RunBg("Zweite Ablage", delegate { FillMirror(true); Log("Zweite Ablage: Das NAS führt Tool und eigene Bausteine mit."); }, null);
                else Log("Zweite Ablage: Das NAS wird nicht mehr aktualisiert.");
            };
            m.DropDownItems.Add(nas);
            m.DropDownItems.Add("Zweiten Anbieter festlegen …" + (Mirror.Url.Length > 0 ? " (" + new Uri(Mirror.Url).Host + ")" : "")).Click += delegate
            {
                Guard(delegate
                {
                    string v = Prompt("Projektseite bei Codeberg oder einem eigenen Forgejo, oder die Webadresse eines Ordners mit „ablage.json“ (leer = keiner):", "Zweite Ablage", settings.Get("mirror.typed"));
                    if (v == null) return;
                    string u = MirrorRule.Address(v);
                    settings.Set("mirror.typed", v.Trim()); settings.Set("mirror.url", u); settings.Save();
                    Log(u.Length > 0 ? "Zweite Ablage: " + u : "Zweite Ablage: kein zweiter Anbieter mehr.");
                });
            };
            to.Add(m);
        }

        void WeeklySafe()
        {
            DateTime last;
            if (!Safe.Auto(settings) || (DateTime.TryParse(settings.Get("backup.last"), out last) && (DateTime.Now - last).TotalDays < 7)) return;
            ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(20000); AutoSafe("wöchentlich"); });
        }

        void OnSafe(object sender, EventArgs e)
        {
            using (SafeDialog d = new SafeDialog(this, settings, Selected())) d.ShowDialog(this);
        }

        // ---- vom Dialog aus (Hintergrund-Thread)
        internal void SafeNow(Action<string> log)
        {
            Safe.Create(settings, games.ToList(), "von Hand", DriverForSafe(), true, null, log);
            settings.Set("backup.last", DateTime.Now.ToString("yyyy-MM-dd")); settings.Save();
            SafeSources();
        }

        internal void SafeChoose(string chosen)
        {
            string dir = Safe.Normalize(chosen);
            Safe.Prepare(dir, games.Select(g => g.Root).ToList());
            settings.Set("backup.dir", dir); settings.Save();
            Log("Sicherung liegt jetzt in " + dir + ".");
        }

        internal void SafeRestoreGame(SafeState s, GameEntry g, Action<string> log)
        {
            Safe.Create(settings, games.ToList(), "vor dem Wiederherstellen", DriverForSafe(), false, s.Id, log);
            Safe.RestoreGame(Safe.Base(settings), s, g, log);
            Ui(delegate { ScanGame(g, false); RefreshList(g.Root); });
        }

        internal void SafeRestoreTool(SafeState s, Action<string> log)
        {
            Safe.Create(settings, games.ToList(), "vor dem Wiederherstellen", DriverForSafe(), false, s.Id, log);
            Safe.RestoreTool(Safe.Base(settings), s, settings, log);
            Ui(delegate { UpdateFiles(); StartScan(); });
        }

        internal string CurrentDriver() { return DriverForSafe(); }
        internal void LogFromDialog(string t) { Log(t); }
    }

    class SafeDialog : Form
    {
        readonly MainForm main;
        readonly Settings st;
        readonly GameEntry game;
        TextBox path;
        ListView list;
        Label info, status;
        CheckBox auto;
        Button bNow, bCheck, bGame, bTool, bSet, bPick;
        bool busy;

        Label L(string t, int x, int y, int w, int h, Font f, Color c)
        {
            Label l = new Label();
            l.Text = I18n.T(t); l.Location = new Point(x, y); l.Size = new Size(w, h);
            l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent;
            Controls.Add(l);
            return l;
        }
        Button B(string t, int x, int y, int w, bool strong, EventHandler click)
        {
            Button b = new FlatBtn(I18n.T(t), strong ? Theme.Accent : Theme.Input, strong ? Color.Black : Theme.Text);
            b.Location = new Point(x, y); b.Size = new Size(w, 28); b.Font = strong ? Theme.SmallBold : Theme.Small;
            b.Click += click;
            Controls.Add(b);
            return b;
        }

        public SafeDialog(MainForm m, Settings s, GameEntry g)
        {
            main = m; st = s; game = g;
            Text = I18n.T("Sicherung");
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(680, 470);
            BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Body;

            L("Sichert Tool, Bausteine, Einstellungen und alle eingerichteten Spiele. Wiederherstellen geht ohne Internet.", 16, 12, 648, 18, Theme.Small, Theme.Muted);
            L("Ordner auf dem NAS oder einer anderen Platte", 16, 40, 400, 18, Theme.SmallBold, Theme.Text);
            path = new TextBox();
            path.Location = new Point(16, 62); path.Size = new Size(428, 24); path.BackColor = Theme.Input; path.ForeColor = Theme.Text; path.BorderStyle = BorderStyle.FixedSingle;
            path.Text = Safe.Base(st).Length > 0 ? Safe.Base(st) : "";
            path.TextChanged += delegate { State(); };
            Controls.Add(path);
            bPick = B("Durchsuchen …", 452, 59, 104, false, delegate { Pick(); });
            bSet = B("Übernehmen", 562, 59, 102, true, delegate { Choose(); });
            L("Beispiel: \\\\DISKSTATION\\Sicherung. Das Tool legt dort den Ordner „" + Safe.FolderName + "“ an. Verlangt das NAS eine Anmeldung: den Ordner vorher im Explorer öffnen und „Anmeldedaten speichern“ ankreuzen.", 16, 90, 648, 32, Theme.Small, Theme.Muted);

            auto = new DarkCheck();
            auto.Text = I18n.T("Automatisch sichern, wenn DLSS 5 oder MFG in einem Spiel lief (und wöchentlich)");
            auto.Location = new Point(16, 126); auto.Size = new Size(500, 22); auto.ForeColor = Theme.Text; auto.Font = Theme.Small;
            auto.Checked = st.Get("backup.auto") != "0";
            auto.CheckedChanged += delegate { st.Set("backup.auto", auto.Checked ? "1" : "0"); st.Save(); };
            Controls.Add(auto);
            bNow = B("Jetzt sichern", 562, 122, 102, true, delegate { Work("Sichere …", delegate { main.SafeNow(Say); }); });

            list = new ListView();
            list.Location = new Point(16, 160); list.Size = new Size(648, 176);
            list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false; list.HideSelection = false;
            list.BackColor = Theme.Input; list.ForeColor = Theme.Text; list.BorderStyle = BorderStyle.FixedSingle; list.Font = Theme.Small; list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.Columns.Add(I18n.En ? "Date" : "Stand", 116); list.Columns.Add(I18n.T("Anlass"), 188); list.Columns.Add(I18n.En ? "Games" : "Spiele", 50); list.Columns.Add("Tool", 48); list.Columns.Add(I18n.T("Treiber"), 62); list.Columns.Add(I18n.T("Größe"), 66); list.Columns.Add("PC", 94);
            list.OwnerDraw = true;
            list.DrawColumnHeader += delegate (object o, DrawListViewColumnHeaderEventArgs a)
            {
                using (SolidBrush br = new SolidBrush(Theme.CardAlt)) a.Graphics.FillRectangle(br, a.Bounds);
                TextRenderer.DrawText(a.Graphics, a.Header.Text, Theme.SmallBold, new Rectangle(a.Bounds.X + 4, a.Bounds.Y, a.Bounds.Width - 4, a.Bounds.Height), Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            };
            list.DrawSubItem += delegate (object o, DrawListViewSubItemEventArgs a)
            {
                using (SolidBrush br = new SolidBrush(a.Item.Selected ? Theme.Selection : Theme.Input)) a.Graphics.FillRectangle(br, a.Bounds);
                TextRenderer.DrawText(a.Graphics, a.SubItem.Text, Theme.Small, new Rectangle(a.Bounds.X + 4, a.Bounds.Y, a.Bounds.Width - 4, a.Bounds.Height), a.Item.Selected ? Theme.Accent : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            list.SelectedIndexChanged += delegate { State(); list.Invalidate(); };
            Controls.Add(list);
            info = L("", 16, 342, 648, 48, Theme.Small, Theme.Muted);

            bGame = B("Spiel wiederherstellen", 16, 396, 190, false, delegate { RestoreGame(); });
            bTool = B("Tool wiederherstellen", 212, 396, 190, false, delegate { RestoreTool(); });
            bCheck = B("Stand prüfen", 408, 396, 120, false, delegate { Check(); });
            Button close = B("Schließen", 562, 396, 102, false, delegate { Close(); });
            CancelButton = close;
            status = L("", 16, 434, 648, 30, Theme.Small, Theme.Accent);
            FormClosing += delegate (object o, FormClosingEventArgs a) { if (busy) { a.Cancel = true; status.Text = I18n.T("Bitte warten, bis der Vorgang fertig ist."); } };
            Shown += delegate { Reload(); };
            State();
        }

        SafeState Cur { get { return list.SelectedItems.Count == 0 ? null : (SafeState)list.SelectedItems[0].Tag; } }
        bool Saved { get { return Safe.On(st) && path.Text.Trim() == Safe.Base(st); } }

        void State()
        {
            SafeState s = Cur;
            bool ok = !busy && Saved;
            bSet.BackColor = ok || busy ? Theme.Input : Theme.Accent;   // grün ist immer nur der nächste Schritt
            bNow.BackColor = ok ? Theme.Accent : Theme.Input;
            path.Enabled = bPick.Enabled = !busy;
            bSet.Enabled = !busy && path.Text.Trim().Length > 0 && !Saved;
            bNow.Enabled = ok;
            bCheck.Enabled = bTool.Enabled = ok && s != null;
            SafeGame sg = s == null || game == null ? null : Safe.Find(s, game);
            bGame.Enabled = ok && sg != null && !game.Running && game.AntiCheat == null;
            if (s == null) { info.Text = I18n.T(Saved && list.Items.Count == 0 && !busy ? "Noch kein Stand vorhanden – „Jetzt sichern“ legt den ersten an." : ""); return; }
            string drv = main.CurrentDriver();
            info.Text = I18n.T("Enthalten: ") + (s.Games.Count == 0 ? I18n.T("nur das Tool") : string.Join(", ", s.Games.Select(x => x.Name + (string.IsNullOrEmpty(x.Good) ? "" : " (" + x.Good + ")")).ToArray()))
                + (s.Driver.Length > 0 && drv.Length > 0 && s.Driver != drv ? "\r\n" + I18n.T("Damals lief NVIDIA-Treiber ") + s.Driver + I18n.T(", jetzt ist ") + drv + I18n.T(" installiert. Läuft es nach dem Wiederherstellen nicht, liegt es eher am Treiber.") : "");
        }

        void Say(string t) { main.LogFromDialog(t); Ui(delegate { status.ForeColor = Theme.Accent; status.Text = I18n.T(t); }); }
        void Ui(MethodInvoker a) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { } }

        void Work(string what, ThreadStart work)
        {
            if (busy) return;
            busy = true; State();
            status.ForeColor = Theme.Muted; status.Text = I18n.T(what);
            Thread t = new Thread(delegate ()
            {
                Exception err = null;
                try { work(); } catch (Exception ex) { err = ex; }
                Ui(delegate
                {
                    busy = false;
                    if (err != null) { status.ForeColor = Theme.Amber; status.Text = I18n.T(err.Message); main.LogFromDialog("⚠ Sicherung: " + err.Message); State(); }
                    else Reload();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // Liste im Hintergrund lesen: ein schlafendes NAS darf das Fenster nicht einfrieren
        void Reload()
        {
            if (!Safe.On(st)) { State(); return; }
            string dir = Safe.Base(st), keep = Cur == null ? null : Cur.Id;
            busy = true; State();
            Thread t = new Thread(delegate ()
            {
                List<SafeState> l = new List<SafeState>();
                bool there = false;
                try { there = Directory.Exists(dir); if (there) l = Safe.List(dir); } catch { }
                Ui(delegate
                {
                    busy = false;
                    list.Items.Clear();
                    foreach (SafeState s in l)
                    {
                        ListViewItem i = new ListViewItem(new[] { s.Time.ToString("dd.MM.yyyy HH:mm"), I18n.T(s.Reason ?? ""), s.Games.Count.ToString(), s.Tool, s.Driver, Safe.Mb(s.Bytes()), s.Pc });
                        i.Tag = s; list.Items.Add(i);
                        if (s.Id == keep) i.Selected = true;
                    }
                    if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[0].Selected = true;
                    if (!there) { status.ForeColor = Theme.Amber; status.Text = I18n.T("Der Ordner ist gerade nicht erreichbar. Ist das NAS an und im Explorer angemeldet?"); }
                    State();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void Pick()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = I18n.T("Ordner für die Sicherung wählen (NAS unter „Netzwerk“)");
                if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.SelectedPath;
            }
        }

        void Choose()
        {
            string p = path.Text;
            Work("Prüfe den Ordner …", delegate { main.SafeChoose(p); Ui(delegate { path.Text = Safe.Base(st); }); });
        }

        void Check()
        {
            SafeState s = Cur;
            Work("Lese und prüfe jede Datei …", delegate
            {
                List<string> bad = Safe.Verify(Safe.Base(st), s);
                if (bad.Count > 0) throw new Exception(bad.Count + " Datei(en) fehlen oder sind beschädigt, z. B. " + bad[0] + ". „Jetzt sichern“ schreibt sie neu, soweit sie auf diesem PC noch vorhanden sind.");
                Say("✓ Stand vom " + s.Time.ToString("dd.MM.yyyy HH:mm") + " ist vollständig und unbeschädigt.");
            });
        }

        bool Sure(string t) { return MessageBox.Show(this, I18n.T(t), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }

        void RestoreGame()
        {
            SafeState s = Cur;
            if (!Sure(game.Name + ": Dateien und Einstellungen vom " + s.Time.ToString("dd.MM.yyyy HH:mm") + " wiederherstellen?\n\nDer jetzige Zustand wird vorher gesichert. Spielstände bleiben unberührt.")) return;
            Work("Stelle wieder her …", delegate { main.SafeRestoreGame(s, game, Say); });
        }

        void RestoreTool()
        {
            SafeState s = Cur;
            if (!Sure("Bausteine und Einstellungen des Tools vom " + s.Time.ToString("dd.MM.yyyy HH:mm") + " wiederherstellen?\n\nDer jetzige Zustand wird vorher gesichert. Deine Spiele werden dabei nicht verändert.")) return;
            Work("Stelle wieder her …", delegate { main.SafeRestoreTool(s, Say); });
        }
    }
}
