// MFG Unlock Manager – Oberfläche: Fassung festhalten, nach einem missglückten Update zurück zur alten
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
        void SetHold(GameEntry g, string key, bool on)
        {
            key = Hold.Norm(g, key);
            Hold.Set(settings, g, key, on);
            Log(on ? g.Name + ": " + Hold.Name(key) + " bleibt auf der jetzigen Fassung – Updates lassen es hier in Ruhe." : g.Name + ": " + Hold.Name(key) + " wird wieder aktualisiert.");
            RefreshGameState(g);
            lv.Invalidate(); UpdateCounts(); UpdateDetail();
        }

        // Rechtsklick auf einen Mod
        void OnModMenu(ModItem m, Point p)
        {
            GameEntry g = Selected();
            if (g == null || !Hold.Can(m.Key)) return;
            ContextMenuStrip c = new ContextMenuStrip();
            MenuStyle.Head(c, m.Name);
            bool held = Hold.Is(settings, g, m.Key);
            ToolStripMenuItem h = new ToolStripMenuItem("Fassung in diesem Spiel festhalten");
            h.Checked = held;
            h.Click += delegate { Guard(delegate { SetHold(g, m.Key, !held); }); };
            c.Items.Add(h);
            AddBack(c.Items, g);
            TranslateItems(c.Items);
            MenuStyle.Apply(c);
            lastMenu = c;
            c.Show(modsView, p);
        }

        void AddBack(ToolStripItemCollection items, GameEntry g)
        {
            GoodState s = Profiles.Load(g);
            List<string> names = Back(g, s);
            if (names.Count == 0) return;
            ToolStripItem b = items.Add("Zurück zur Fassung vor dem Update (" + string.Join(", ", names.ToArray()) + ")");
            b.Enabled = !g.Running;
            b.Click += delegate { Guard(delegate { RollBack(g); }); };
        }

        // Namen der Bausteine, die sich zurückstellen lassen
        List<string> Back(GameEntry g, GoodState s)
        {
            if (s == null || g.ExeDir == null) return new List<string>();
            Dictionary<string, string> man = Util.ReadManifest(g.ExeDir);
            return Profiles.Undoable(g, s).Select(f => Hold.KeyOf(g, f.Path, man)).Where(k => k.Length > 0).Distinct().Select(k => Hold.Name(k)).ToList();
        }

        void HoldMenu(ContextMenuStrip m, GameEntry g)
        {
            List<string> keys = g.Mods.Where(x => Hold.Can(x.Key) && x.Origin == Mods.Tool).Select(x => Hold.Norm(g, x.Key)).ToList();
            if (g.Backups.Count > 0 && g.DllVersion != null) keys.Add("dlssg");
            keys = keys.Concat(Hold.Keys(settings, g)).Distinct().ToList();
            if (keys.Count == 0) return;
            ToolStripMenuItem sub = new ToolStripMenuItem("Fassungen festhalten");
            foreach (string k in keys)
            {
                string key = k;
                bool on = Hold.Is(settings, g, key);
                string nw = Hold.Newer(settings, g, key);
                ToolStripMenuItem i = new ToolStripMenuItem(Hold.Name(key) + (nw.Length > 0 ? "  (neuere Fassung: " + nw + ")" : ""));
                i.Checked = on;
                i.Click += delegate { Guard(delegate { SetHold(g, key, !on); }); };
                sub.DropDownItems.Add(i);
            }
            m.Items.Add(MenuStyle.Icon(sub, "\uE718", Theme.Muted));
        }

        // Dateien vor dem Update zurückholen und diese Bausteine hier festhalten
        internal void RollBack(GameEntry g)
        {
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            GoodState s = Profiles.Load(g);
            List<string> keys = Profiles.Undo(g, s, Log);
            foreach (string k in keys) Hold.Set(settings, g, k, true);
            settings.Set("rb.asked:" + g.Root, "");
            settings.Save();
            Log(keys.Count > 0 ? "✓ " + g.Name + ": zurück auf der vorigen Fassung und festgehalten: " + string.Join(", ", keys.Select(k => Hold.Name(k)).ToArray()) + ". Freigeben: Reiter „Mods“, Rechtsklick auf den Eintrag." : g.Name + ": nichts zurückzustellen.");
            ScanGame(g, false);
            RefreshList(g.Root);
        }

        // Nach dem Spielen (Hintergrund-Thread): Lief vor dem Update etwas, das jetzt fehlt?
        // true = es fehlte etwas; dieser Lauf darf den funktionierenden Stand nicht ersetzen
        bool OfferRollback(GameEntry g, bool nr, bool crashed)
        {
            try
            {
                if (settings.Get("rb.auto") == "0" || g.Running) return false;
                GoodState s = Profiles.Load(g);
                List<string> names = Back(g, s);
                if (names.Count == 0) return false;
                bool off = g.NrState == 0;
                if (!off && g.FeedPresent && !NativeRun(g)) try { off = !FeedPanel.FeedOn(g); } catch { }
                double secs = g.RunStart > DateTime.MinValue ? (DateTime.Now - g.RunStart).TotalSeconds : 0;
                string lost = RollbackRule.Lost(s.Reason, g.SawMfg, nr, off, crashed, secs);
                if (lost.Length == 0) return false;
                // Je Update nur einmal fragen
                string sig = string.Join(",", Profiles.Undoable(g, s).Select(f => f.ToolSha1.Substring(0, Math.Min(8, f.ToolSha1.Length))).OrderBy(x => x).ToArray());
                string what = string.Join(", ", names.ToArray());
                Log("⚠ " + g.Name + ": " + lost + ". Seit dem letzten funktionierenden Lauf aktualisiert: " + what + ".");
                if (settings.Get("rb.asked:" + g.Root) == sig) { Log("  Zurück zur alten Fassung: Reiter „Mods“, Rechtsklick auf einen Eintrag."); return true; }
                settings.Set("rb.asked:" + g.Root, sig);
                settings.Save();
                Ui(delegate
                {
                    if (Msg(this, g.Name + ": " + lost + ".\n\nAm " + s.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm") + " lief es noch (" + s.Reason + "). Seitdem wurde hier aktualisiert:\n• " + string.Join("\n• ", names.ToArray())
                        + "\n\nZur vorigen Fassung zurück und sie in diesem Spiel festhalten?\n(Es kann auch am Spiel oder am Treiber liegen. Freigeben kannst du sie jederzeit.)", "Nach dem Update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    Guard(delegate { RollBack(g); });
                });
                return true;
            }
            catch (Exception ex) { Log("Prüfung nach dem Update: " + ex.Message); return false; }
        }
    }
}
