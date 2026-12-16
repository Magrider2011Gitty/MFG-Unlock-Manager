// MFG Unlock Manager – DLSS-5-Panel des Feeder-Helfers (host64) direkt im Spiel anzeigen statt im Extra-Fenster
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    // Einstellungen in dlss5-feed.cfg (flache "key = value"-Datei neben dem Feeder-Add-on, nur für den host64-Weg)
    //   host_window : 0 Helfer hinter dem Spiel · 1 eigenes sichtbares Fenster · 2 ohne Fenster · 3 wie 0, aber nie --hide bei Vollbild
    //   cast_mode   : 0 Desktop-Vorschau des Helferfensters (nur Fenster/rahmenlos) · 1 Kopie über das ReShade des Spiels (auch Vollbild, nicht D3D10)
    //   cast_key / cast_mods : Taste (VK) und Modifikatoren (1 Alt, 2 Strg, 4 Umschalt) zum Ein-/Ausblenden
    //   cast_anchor : 0 oben links · 1 oben rechts · 2 unten links · 3 unten rechts
    //   cast_scale  : Größe in Prozent (25–300)
    static class FeedPanel
    {
        public const string Cfg = "dlss5-feed.cfg";
        static readonly string[] AddonNames = { "dlss5-feed.addon32", "dlss5-feed.addon64", "dlss5-feed.addon" };

        static IEnumerable<string> Dirs(GameEntry g)
        {
            List<string> r = new List<string>();
            if (g.AddonDir != null) r.Add(g.AddonDir);
            if (g.ExeDir != null) r.Add(g.ExeDir);
            return r.Distinct(StringComparer.OrdinalIgnoreCase);
        }

        public static bool AddonPresent(GameEntry g)
        {
            return Dirs(g).Any(d => AddonNames.Any(n => File.Exists(Path.Combine(d, n))));
        }

        public static string CfgPath(GameEntry g)
        {
            foreach (string d in Dirs(g)) if (File.Exists(Path.Combine(d, Cfg))) return Path.Combine(d, Cfg);
            foreach (string d in Dirs(g)) if (AddonNames.Any(n => File.Exists(Path.Combine(d, n)))) return Path.Combine(d, Cfg);
            return null;
        }

        // Läuft der Feeder über den 64-Bit-Helfer (32-Bit-Spiel, DX9 über dgVoodoo2, Host-Modus)?
        public static bool HostMode(GameEntry g)
        {
            if (g.ExeDir == null) return false;
            if (g.Is32) return true;
            foreach (string d in Dirs(g)) if (Directory.Exists(Path.Combine(d, "host64"))) return true;
            return File.Exists(Path.Combine(g.ExeDir, "dlss5-feed.addon32"));
        }

        public static Dictionary<string, string> Read(string cfg)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (cfg == null || !File.Exists(cfg)) return r;
            foreach (string l in File.ReadAllLines(cfg))
            {
                Match m = Regex.Match(l, @"^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$");
                if (m.Success) r[m.Groups[1].Value] = m.Groups[2].Value;
            }
            return r;
        }

        // Feeder-„Mode“ (dlss5-feed.cfg): 0 = Inert (macht nichts, startet keinen Helfer), 1 = Transporttest, 2 = voller DLSS-Pfad
        public static int Mode(GameEntry g)
        {
            try
            {
                string cfg = CfgPath(g);
                if (cfg == null || !File.Exists(cfg)) return -1;
                Dictionary<string, string> d = Read(cfg);
                string v;
                int m;
                return d.TryGetValue("mode", out v) && int.TryParse(v.Trim(), out m) ? m : -1;
            }
            catch { return -1; }
        }

        public static void SetFullMode(GameEntry g, Action<string> log)
        {
            string cfg = CfgPath(g);
            if (cfg == null) throw new Exception("dlss5-feed.cfg nicht gefunden.");
            Dictionary<string, string> v = new Dictionary<string, string>();
            v["mode"] = "2";
            Write(cfg, v);
            log("Feeder-Modus auf „Full DLSS path“ gestellt (dlss5-feed.cfg: mode=2). Wirkt sofort bzw. beim nächsten Spielstart.");
        }

        public static void Write(string cfg, Dictionary<string, string> values)
        {
            List<string> lines = File.Exists(cfg) ? File.ReadAllLines(cfg).ToList() : new List<string>();
            HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Count; i++)
            {
                Match m = Regex.Match(lines[i], @"^\s*([A-Za-z0-9_]+)\s*=");
                if (!m.Success || !values.ContainsKey(m.Groups[1].Value)) continue;
                string k = m.Groups[1].Value;
                lines[i] = k + " = " + values[k];
                done.Add(k);
            }
            foreach (KeyValuePair<string, string> kv in values)
                if (!done.Contains(kv.Key)) lines.Add(kv.Key + " = " + kv.Value);
            if (File.Exists(cfg) && !File.Exists(cfg + Util.BackupExt)) File.Copy(cfg, cfg + Util.BackupExt);
            File.WriteAllLines(cfg, lines.ToArray(), new UTF8Encoding(false));
        }

        static int Int(Dictionary<string, string> d, string k, int def)
        {
            string v;
            int n;
            return d.TryGetValue(k, out v) && int.TryParse(v, out n) ? n : def;
        }

        // Kurzbeschreibung für die Checkliste
        public static string Describe(GameEntry g, out bool inGame)
        {
            Dictionary<string, string> c = Read(CfgPath(g));
            int hw = Int(c, "host_window", 0), key = Int(c, "cast_key", 0), mods = Int(c, "cast_mods", 0);
            inGame = hw != 1 && key > 0;
            if (hw == 1) return "DLSS-5-Panel im Extra-Fenster";
            if (key <= 0) return "DLSS-5-Panel: keine Taste – nur über das Overlay";
            HotKey k = new HotKey(key, (mods & 2) != 0, (mods & 4) != 0, (mods & 1) != 0);
            HotKey t = g.FeedToggle;
            return "Panel " + k + (t != null ? " · DLSS 5 an/aus " + t : " · kein DLSS-5-Umschalter");
        }

        // ---------------------------------------------------------------- DLSS 5 an/aus im host64-Weg
        // Der Feeder entbindet im Helfer die RenoDX-Hotkeys (F6), damit ein Tastendruck im Spiel nicht unbemerkt
        // im Hintergrund umschaltet. Ein Umschalter im Spiel ist daher die ReShade-Effekttaste der Feeder-Technik:
        // Technik aus → keine Bilder an den Helfer → normales Bild; an → DLSS 5.
        public static string PresetPath(GameEntry g)
        {
            string ini = Path.Combine(g.ExeDir, "ReShade.ini");
            string p = Ini.Read(ini, "GENERAL", "PresetPath");
            if (string.IsNullOrEmpty(p)) p = "ReShadePreset.ini";
            p = p.Trim().Trim('"');
            if (p.StartsWith(".\\") || p.StartsWith("./")) p = p.Substring(2);
            return Path.IsPathRooted(p) ? p : Path.Combine(g.ExeDir, p);
        }

        static List<string> TopLevel(string preset, out int firstSection)
        {
            List<string> lines = File.Exists(preset) ? File.ReadAllLines(preset).ToList() : new List<string>();
            firstSection = lines.FindIndex(l => l.TrimStart().StartsWith("["));
            if (firstSection < 0) firstSection = lines.Count;
            return lines;
        }

        // z. B. "DLSS5_Feed@DLSS5_Feed.fx" oder (ältere Feeder) "DLSS5_AIO_Feed@DLSS5_AIO_Feed.fx"
        public static string FeedTechnique(GameEntry g)
        {
            string preset = PresetPath(g);
            int fs;
            List<string> lines = TopLevel(preset, out fs);
            for (int i = 0; i < fs; i++)
            {
                Match m = Regex.Match(lines[i], @"^\s*(Techniques|TechniqueSorting)\s*=\s*(.*)$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                foreach (string t in m.Groups[2].Value.Split(','))
                {
                    string tt = t.Trim();
                    if (tt.IndexOf("DLSS5", StringComparison.OrdinalIgnoreCase) >= 0 && tt.IndexOf("Feed", StringComparison.OrdinalIgnoreCase) >= 0 && tt.Contains("@")) return tt;
                }
            }
            foreach (string d in new[] { Path.Combine(g.ExeDir, "reshade-shaders", "Shaders"), g.ExeDir })
            {
                if (!Directory.Exists(d)) continue;
                foreach (string fx in Directory.GetFiles(d, "DLSS5*Feed*.fx"))
                {
                    Match m = Regex.Match(File.ReadAllText(fx), @"^\s*technique\s+(\w+)", RegexOptions.Multiline);
                    if (m.Success) return m.Groups[1].Value + "@" + Path.GetFileName(fx);
                }
            }
            return null;
        }

        public static HotKey ReadToggle(GameEntry g)
        {
            string tech = FeedTechnique(g);
            if (tech == null) return null;
            int fs;
            List<string> lines = TopLevel(PresetPath(g), out fs);
            string prefix = "Key" + tech + "=";
            for (int i = 0; i < fs; i++)
                if (lines[i].Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return HotKey.ParseReShade(lines[i].Trim().Substring(prefix.Length));
            return null;
        }

        public static bool FeedOn(GameEntry g)
        {
            string tech = FeedTechnique(g);
            if (tech == null) return false;
            int fs;
            List<string> lines = TopLevel(PresetPath(g), out fs);
            for (int i = 0; i < fs; i++)
            {
                Match m = Regex.Match(lines[i], @"^\s*Techniques\s*=\s*(.*)$", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.Split(',').Any(t => string.Equals(t.Trim(), tech, StringComparison.OrdinalIgnoreCase));
            }
            return false;
        }

        public static void SetToggle(GameEntry g, HotKey key, Action<string> log)
        {
            string tech = FeedTechnique(g);
            string preset = PresetPath(g);
            if (tech == null || !File.Exists(preset))
                throw new Exception("Die Feeder-Technik wurde im ReShade-Preset noch nicht gefunden. Das Spiel einmal starten, im ReShade-Menü (Pos1) „DLSS 5 Feed“ aktivieren und das Spiel beenden – dann erneut einstellen.");
            int fs;
            List<string> lines = TopLevel(preset, out fs);
            string prefix = "Key" + tech + "=";
            string val = key != null && key.Vk > 0 ? key.ToReShade() : "0,0,0,0";
            int at = -1;
            for (int i = 0; i < fs; i++) if (lines[i].Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
            if (at >= 0) lines[at] = prefix + val;
            else
            {
                int ins = fs;
                while (ins > 0 && lines[ins - 1].Trim().Length == 0) ins--;
                lines.Insert(ins, prefix + val);
            }
            if (!File.Exists(preset + Util.BackupExt)) File.Copy(preset, preset + Util.BackupExt);
            File.WriteAllLines(preset, lines.ToArray(), new UTF8Encoding(false));
            g.FeedToggle = key != null && key.Vk > 0 ? key : null;
            log("DLSS 5 an/aus: " + (g.FeedToggle != null ? g.FeedToggle.ToString() : "keine Taste") + " schaltet „" + tech.Split('@')[0] + "“ in " + Path.GetFileName(preset) + ".");
        }

        public static void Apply(GameEntry g, int mode, HotKey key, int anchor, int scale, Action<string> log)
        {
            string cfg = CfgPath(g);
            if (cfg == null) throw new Exception("Feeder-Add-on (dlss5-feed.addon32/64) nicht gefunden – zuerst den Feeder einrichten.");
            Dictionary<string, string> v = new Dictionary<string, string>();
            if (mode == 2) v["host_window"] = "1";
            else
            {
                v["host_window"] = mode == 1 ? "3" : "0";   // Textur: Helfer bleibt auch bei Vollbild aktiv
                v["cast_mode"] = mode == 1 ? "1" : "0";
                v["cast_key"] = key != null && key.Vk > 0 ? key.Vk.ToString() : "0";
                v["cast_mods"] = key != null ? ((key.Alt ? 1 : 0) | (key.Ctrl ? 2 : 0) | (key.Shift ? 4 : 0)).ToString() : "0";
                v["cast_anchor"] = Math.Max(0, Math.Min(3, anchor)).ToString();
                v["cast_scale"] = Math.Max(25, Math.Min(300, scale)).ToString();
            }
            Write(cfg, v);
            log("DLSS-5-Panel (" + Path.GetFileName(cfg) + "): " + string.Join(", ", v.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
        }
    }

    class FeedPanelDialog : Form
    {
        public ComboBox cmbMode, cmbCorner;
        public KeyBox kKey, kToggle;
        public NumericUpDown numScale;

        Label L(string t, int x, int y, int w, Font f, Color c)
        {
            Label l = new Label();
            l.Text = I18n.T(t); l.Location = new Point(x, y); l.Size = new Size(w, 22);
            l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent; l.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(l);
            return l;
        }

        public FeedPanelDialog(GameEntry g, bool dx10)
        {
            Text = I18n.T("DLSS-5-Panel im Spiel");
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(480, 380);
            BackColor = Theme.Card; ForeColor = Theme.Text; Font = Theme.Body;

            Dictionary<string, string> c = FeedPanel.Read(FeedPanel.CfgPath(g));
            Func<string, int, int> get = (k, d) => { string s; int n; return c.TryGetValue(k, out s) && int.TryParse(s, out n) ? n : d; };
            int hw = get("host_window", 0), cm = get("cast_mode", dx10 ? 0 : 1), key = get("cast_key", 0), mods = get("cast_mods", 0);

            L("Spiel: " + g.Name, 16, 12, 450, Theme.SmallBold, Theme.Muted);
            L("Das Feeder-Panel (Neural-Consumer-Einstellungen) läuft im 64-Bit-Helfer. Hier wählst du, ob es im Spiel eingeblendet wird.", 16, 34, 450, Theme.Small, Theme.Muted).Height = 34;

            L("Anzeige", 16, 80, 120, Theme.Body, Theme.Text);
            cmbMode = new ComboBox();
            cmbMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbMode.Location = new Point(150, 80); cmbMode.Size = new Size(310, 24);
            cmbMode.BackColor = Theme.Input; cmbMode.ForeColor = Theme.Text; cmbMode.FlatStyle = FlatStyle.Flat;
            cmbMode.Items.AddRange(new object[] {
                I18n.T("Im Spiel – Vorschau (Fenster/rahmenlos)"),
                I18n.T("Im Spiel – über ReShade (auch Vollbild)"),
                I18n.T("Eigenes Fenster (wie bisher)") });
            cmbMode.SelectedIndex = hw == 1 ? 2 : (cm == 1 && !dx10 ? 1 : 0);
            Controls.Add(cmbMode);
            if (dx10) L("Direct3D 10: „über ReShade“ ist hier nicht verfügbar.", 150, 104, 310, Theme.Small, Theme.Amber);

            L("Panel-Taste", 16, 130, 120, Theme.Body, Theme.Text);
            kKey = new KeyBox();
            kKey.Location = new Point(150, 130); kKey.Size = new Size(150, 22);
            kKey.Default = new HotKey(0x76, false, false, false);   // F7 – F6 schaltet DLSS 5, Pos1 öffnet ReShade
            kKey.Set(key > 0 ? new HotKey(key, (mods & 2) != 0, (mods & 4) != 0, (mods & 1) != 0) : kKey.Default);
            Controls.Add(kKey);
            L("(Rücktaste = F7)", 310, 130, 150, Theme.Small, Theme.Muted);

            L("Ecke", 16, 166, 120, Theme.Body, Theme.Text);
            cmbCorner = new ComboBox();
            cmbCorner.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbCorner.Location = new Point(150, 166); cmbCorner.Size = new Size(150, 24);
            cmbCorner.BackColor = Theme.Input; cmbCorner.ForeColor = Theme.Text; cmbCorner.FlatStyle = FlatStyle.Flat;
            cmbCorner.Items.AddRange(new object[] { I18n.T("oben links"), I18n.T("oben rechts"), I18n.T("unten links"), I18n.T("unten rechts") });
            cmbCorner.SelectedIndex = Math.Max(0, Math.Min(3, get("cast_anchor", 1)));
            Controls.Add(cmbCorner);

            L("Größe (%)", 16, 200, 120, Theme.Body, Theme.Text);
            numScale = new NumericUpDown();
            numScale.Location = new Point(150, 200); numScale.Size = new Size(80, 24);
            numScale.Minimum = 25; numScale.Maximum = 300; numScale.Increment = 10;
            numScale.Value = Math.Max(25, Math.Min(300, get("cast_scale", 100)));
            numScale.BackColor = Theme.Input; numScale.ForeColor = Theme.Text;
            Controls.Add(numScale);

            EventHandler sync = delegate
            {
                bool inGame = cmbMode.SelectedIndex != 2;
                kKey.Enabled = inGame; cmbCorner.Enabled = inGame; numScale.Enabled = inGame;
            };
            cmbMode.SelectedIndexChanged += sync;
            sync(null, EventArgs.Empty);

            L("DLSS 5 an/aus", 16, 236, 120, Theme.Body, Theme.Text);
            kToggle = new KeyBox();
            kToggle.Location = new Point(150, 236); kToggle.Size = new Size(150, 22);
            kToggle.Default = new HotKey(0x75, false, false, false);   // F6 – im Helfer ist RenoDX' F6 abgeschaltet
            HotKey cur = FeedPanel.ReadToggle(g);
            kToggle.Set(cur ?? kToggle.Default);
            Controls.Add(kToggle);
            L("(Rücktaste = F6)", 310, 236, 150, Theme.Small, Theme.Muted);
            L("Schaltet den Effekt „DLSS 5 Feed“ in ReShade – aus = normales Bild, an = DLSS 5. Das Tool blendet dabei „DLSS 5 ON/OFF“ ein.", 150, 260, 310, Theme.Small, Theme.Muted).Height = 34;

            L("Im Spiel: Panel-Taste blendet das Panel ein, Esc blendet es aus. Wirkt ab dem nächsten Spielstart.", 16, 300, 450, Theme.Small, Theme.Muted).Height = 34;

            Button ok = new Button();
            ok.Text = I18n.T("Übernehmen"); ok.Location = new Point(272, 340); ok.Size = new Size(100, 28);
            ok.FlatStyle = FlatStyle.Flat; ok.BackColor = Theme.Accent; ok.ForeColor = Color.Black; ok.Font = Theme.SmallBold;
            ok.Click += delegate
            {
                if (dx10 && cmbMode.SelectedIndex == 1) { MessageBox.Show(this, I18n.T("Direct3D 10: „über ReShade“ ist hier nicht verfügbar."), Text); return; }
                HotKey k = kKey.Key;
                if (k != null && kToggle.Key != null && k.Same(kToggle.Key)) { MessageBox.Show(this, I18n.T("Panel-Taste und DLSS-5-Taste müssen verschieden sein."), Text); return; }
                if (cmbMode.SelectedIndex != 2 && k != null && !k.Ctrl && !k.Shift && !k.Alt && (k.Vk == 0x75 || k.Vk == 0x24 || k.Vk == 0x1B)
                    && MessageBox.Show(this, I18n.T("Diese Taste nutzt schon DLSS 5 (F6), ReShade (Pos1) oder das Panel selbst (Esc). Trotzdem übernehmen?"), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
                DialogResult = DialogResult.OK;
            };
            Controls.Add(ok);
            Button cancel = new Button();
            cancel.Text = I18n.T("Abbrechen"); cancel.Location = new Point(378, 340); cancel.Size = new Size(88, 28);
            cancel.FlatStyle = FlatStyle.Flat; cancel.BackColor = Theme.Input; cancel.ForeColor = Theme.Text; cancel.Font = Theme.Small;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
        }
    }
}
