// MFG Unlock Manager – DLSS 5 über den Feeder: Bildqualität (Nachziehen) und Tasten
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        static List<string> PresetLines(GameEntry g)
        {
            string p = FeedPanel.PresetPath(g);
            return File.Exists(p) ? File.ReadAllLines(p).ToList() : new List<string>();
        }

        static void SavePreset(GameEntry g, List<string> lines)
        {
            string p = FeedPanel.PresetPath(g);
            if (File.Exists(p) && !File.Exists(p + Util.BackupExt)) File.Copy(p, p + Util.BackupExt);
            File.WriteAllLines(p, lines.ToArray(), new UTF8Encoding(false));
            Profiles.AcceptSettings(g);
        }

        static void NotRunning(GameEntry g)
        {
            // ReShade schreibt sein Preset beim Beenden selbst – Änderungen von außen gingen verloren
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
        }

        void SetProvider(GameEntry g, int provider)
        {
            NotRunning(g);
            if (provider == PresetEdit.BuiltIn && !FeedPanel.HasBuiltInMotion(g))
                throw new Exception("Diese DLSS5_Feed.fx hat noch keinen eingebauten Bewegungsschätzer – zuerst den Feeder aktualisieren.");
            if (provider == PresetEdit.Lumenite && !File.Exists(Path.Combine(g.ExeDir, "reshade-shaders", "Shaders", Lumenite.Fx)))
                throw new Exception("LumeniteFX ist in diesem Spiel nicht installiert (Knopf „Vektoren ▾“ in der Checkliste).");
            List<string> l = PresetLines(g);
            PresetEdit.Configure(l, provider, Lumenite.Technique() + "@" + Lumenite.Fx);
            SavePreset(g, l);
            Log(g.Name + ": Bewegungsvektoren → " + (provider == PresetEdit.BuiltIn ? "eingebaut (Provider 5)" : "LumeniteFX (Provider 3)") + ". Der erste Start danach dauert länger, weil ReShade den Effekt neu übersetzt.");
        }

        void OptimizeFeeder(GameEntry g)
        {
            NotRunning(g);
            if (FeedPanel.HasBuiltInMotion(g)) SetProvider(g, PresetEdit.BuiltIn);
            else
            {
                List<string> l = PresetLines(g);
                PresetEdit.Configure(l, PresetEdit.Lumenite, Lumenite.Technique() + "@" + Lumenite.Fx);
                SavePreset(g, l);
            }
            bool host = FeedPanel.HostMode(g);
            {
                List<string> l = PresetLines(g);
                if (host) PresetEdit.SetRestore(l, false);
                int dir = DepthDir(g);
                if (dir >= 0 && dir != DepthSetting(g, l))
                {
                    PresetEdit.Define(l, "RESHADE_DEPTH_INPUT_IS_REVERSED", dir.ToString());
                    Log(g.Name + ": Tiefenrichtung nach Messung der MFG Probe gesetzt (" + (dir == 1 ? "umgekehrt" : "üblich") + ") – ReShade übersetzt den Effekt beim nächsten Start einmal neu.");
                }
                SavePreset(g, l);
            }
            // F7 = DLSS 5 an/aus, F8 = Panel (nur beim Weg über den 64-Bit-Helfer)
            FeedPanel.SetToggle(g, new HotKey(0x76, false, false, false), Log);
            if (host)
            {
                Dictionary<string, string> v = new Dictionary<string, string>();
                v["preset"] = "5";   // DLSS-Modell E: verwirft alte Bildinhalte schneller
                v["cast_key"] = "119"; v["cast_mods"] = "0";
                // dgVoodoo meldet immer „Vollbild“ – ohne host_window=3 startet der Helfer dann ohne Panel
                if (Legacy.HasDgVoodoo(g.ExeDir)) { v["host_window"] = "3"; v["cast_mode"] = "1"; }
                FeedPanel.Write(FeedPanel.CfgPath(g), v);
                Log("DLSS-5-Panel im Spiel: F8.");
            }
            Profiles.AcceptSettings(g);
            Log("✓ " + g.Name + ": Feeder optimiert – F7 schaltet DLSS 5 an/aus.");
            ScanGame(g, false);
            RefreshList(g.Root);
        }

        // Gemessene Tiefenrichtung (MFG Probe ab 0.3.0), -1 = unbekannt
        static int DepthDir(GameEntry g)
        {
            try { ProbeInfo p = Probe.ForGame(g); return p == null ? -1 : p.DepthReversed; } catch { return -1; }
        }

        // Eingestellte Richtung; ohne Angabe gilt bei ReShade „umgekehrt“
        static int DepthSetting(GameEntry g, List<string> preset)
        {
            string v = PresetEdit.Definition(preset, "RESHADE_DEPTH_INPUT_IS_REVERSED");
            if (v == null)
            {
                string ini = Path.Combine(g.ExeDir, "ReShade.ini");
                string defs = File.Exists(ini) ? Ini.Read(ini, "GENERAL", "PreprocessorDefinitions") : null;
                foreach (string d in (defs ?? "").Split(','))
                    if (d.Trim().StartsWith("RESHADE_DEPTH_INPUT_IS_REVERSED=", StringComparison.OrdinalIgnoreCase)) v = d.Substring(d.IndexOf('=') + 1).Trim();
            }
            return v == "0" ? 0 : 1;
        }

        void QualityMenu(ContextMenuStrip m, GameEntry g)
        {
            if (!g.FeedPresent || g.ExeDir == null) return;
            ToolStripMenuItem sub = new ToolStripMenuItem("DLSS 5: Bildqualität und Tasten");
            sub.DropDownItems.Add("Empfohlen einstellen (weniger Nachziehen, F7 = an/aus)").Click += delegate { Guard(delegate { OptimizeFeeder(g); }); };
            sub.DropDownItems.Add(new ToolStripSeparator());
            List<string> l = PresetLines(g);
            int p = PresetEdit.Provider(l);

            ToolStripMenuItem b = new ToolStripMenuItem("Bewegungsvektoren: eingebaut (Empfehlung des Feeders)");
            b.Checked = p == PresetEdit.BuiltIn;
            b.Click += delegate { Guard(delegate { SetProvider(g, PresetEdit.BuiltIn); ScanGame(g, false); RefreshList(g.Root); }); };
            ToolStripMenuItem lu = new ToolStripMenuItem("Bewegungsvektoren: LumeniteFX");
            lu.Checked = p == PresetEdit.Lumenite;
            lu.Click += delegate { Guard(delegate { SetProvider(g, PresetEdit.Lumenite); ScanGame(g, false); RefreshList(g.Root); }); };
            sub.DropDownItems.Add(b);
            sub.DropDownItems.Add(lu);
            sub.DropDownItems.Add(new ToolStripSeparator());

            bool ro = PresetEdit.RestoreOn(l);
            ToolStripMenuItem re = new ToolStripMenuItem("„Restore“ (schärft HUD und Text nach, kann in Bewegung doppeln)");
            re.Checked = ro;
            re.Click += delegate
            {
                Guard(delegate
                {
                    NotRunning(g);
                    List<string> x = PresetLines(g);
                    PresetEdit.SetRestore(x, !ro);
                    SavePreset(g, x);
                    Log(g.Name + ": Restore " + (ro ? "aus" : "an") + ".");
                });
            };
            sub.DropDownItems.Add(re);
            bool normal = PresetEdit.Definition(l, "RESHADE_DEPTH_INPUT_IS_REVERSED") == "0";
            ToolStripMenuItem d = new ToolStripMenuItem("Tiefe andersherum lesen (wenn die Tiefenansicht Fernes hell zeigt)");
            d.Checked = normal;
            d.Click += delegate
            {
                Guard(delegate
                {
                    NotRunning(g);
                    List<string> x = PresetLines(g);
                    PresetEdit.Define(x, "RESHADE_DEPTH_INPUT_IS_REVERSED", normal ? null : "0");
                    SavePreset(g, x);
                    Log(g.Name + ": Tiefenrichtung " + (normal ? "auf ReShade-Standard" : "umgedreht (RESHADE_DEPTH_INPUT_IS_REVERSED=0)") + ".");
                });
            };
            sub.DropDownItems.Add(d);

            string cfg = FeedPanel.CfgPath(g);
            string model = cfg != null && File.Exists(cfg) ? LogParse.CfgValue(File.ReadAllText(cfg), "preset") : null;
            bool e = model == "5";
            ToolStripMenuItem me = new ToolStripMenuItem("DLSS-Modell E statt L (schärfer, hält alte Bilder kürzer)");
            me.Checked = e;
            me.Enabled = cfg != null;
            me.Click += delegate
            {
                Guard(delegate
                {
                    NotRunning(g);
                    Dictionary<string, string> v = new Dictionary<string, string>();
                    v["preset"] = e ? "0" : "5";
                    FeedPanel.Write(cfg, v);
                    Log(g.Name + ": DLSS-Modell " + (e ? "L (Standard)" : "E") + ".");
                });
            };
            sub.DropDownItems.Add(me);
            m.Items.Add(sub);
        }

        void AppendQuality(StringBuilder sb, GameEntry g)
        {
            if (!g.FeedPresent) return;
            try
            {
                List<string> l = PresetLines(g);
                List<string> r = new List<string>();
                if (PresetEdit.RestoreBeforeFeed(l)) r.Add("  ✗ „Restore“ läuft VOR „DLSS 5 Feed“ – es mischt dann Details eines früheren Bildes ein (Nachziehen).");
                if (FeedPanel.HostMode(g) && PresetEdit.RestoreOn(l)) r.Add("  ⚠ „Restore“ ist an – über den 64-Bit-Helfer kommt das DLSS-5-Bild ein Bild später, in Bewegung kann das doppeln.");
                string ct = FeedPanel.CfgPath(g) != null && File.Exists(FeedPanel.CfgPath(g)) ? File.ReadAllText(FeedPanel.CfgPath(g)) : "";
                if (LogParse.CfgHasIgnoredLines(ct)) r.Add("  ✗ dlss5-feed.cfg enthält Zeilen mit Leerzeichen um „=“ (Fehler älterer Tool-Versionen) – der Feeder ignoriert sie.");
                int dd = DepthDir(g);
                if (dd < 0) r.Add("  Tiefenrichtung: noch nicht gemessen (MFG Probe ab 0.3.0, einmal eine Szene spielen).");
                else if (dd == DepthSetting(g, l)) r.Add("  ✓ Tiefenrichtung stimmt (gemessen: " + (dd == 1 ? "umgekehrt" : "üblich") + ").");
                else r.Add("  ✗ Tiefe wird falsch herum gelesen (gemessen: " + (dd == 1 ? "umgekehrt" : "üblich") + ") – Kanten bewegter Objekte ziehen dann nach.");
                if (PresetEdit.Provider(l) == PresetEdit.Lumenite && FeedPanel.HasBuiltInMotion(g)) r.Add("  ⚠ Bewegungsvektoren kommen von LumeniteFX – der Feeder empfiehlt inzwischen seinen eingebauten Schätzer (genauer bei Bewegung).");
                HotKey k = FeedPanel.ReadToggle(g);
                r.Add(k != null ? "  Taste " + k + " schaltet DLSS 5 an/aus." : "  ⚠ Keine Taste für DLSS 5 an/aus eingerichtet.");
                string cfg = FeedPanel.CfgPath(g);
                if (FeedPanel.HostMode(g) && cfg != null && File.Exists(cfg) && Legacy.HasDgVoodoo(g.ExeDir) && (LogParse.CfgValue(File.ReadAllText(cfg), "host_window") ?? "0") == "0")
                    r.Add("  ⚠ Das DLSS-5-Panel kann nicht erscheinen: dgVoodoo meldet Vollbild, der Helfer startet dann ohne Fenster.");
                sb.AppendLine("Bildqualität und Tasten (Feeder):");
                foreach (string x in r) sb.AppendLine(x);
                if (r.Any(x => x.Contains("✗") || x.Contains("⚠"))) sb.AppendLine("  → Rechtsklick auf „Diagnose“ › „DLSS 5: Bildqualität und Tasten“ › „Empfohlen einstellen“.");
                sb.AppendLine();
            }
            catch { }
        }
    }
}
