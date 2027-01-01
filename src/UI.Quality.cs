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
                settings.Set("depth.manual:" + g.Root, ""); settings.Save();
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
                // F8 gehört bei „ReShade mit MFG“ dem eigenen Menü, das Panel des Helfers liegt dann auf Umschalt+F8
                bool bundle = Bundle.FeederOn(g.ExeDir);
                v["cast_key"] = "119"; v["cast_mods"] = bundle ? "4" : "0";
                // dgVoodoo meldet immer „Vollbild“ – ohne host_window=3 startet der Helfer dann ohne Panel
                if (Legacy.HasDgVoodoo(g.ExeDir)) { v["host_window"] = "3"; v["cast_mode"] = "1"; }
                FeedPanel.Write(FeedPanel.CfgPath(g), v);
                Log(bundle ? "Menü im Spiel: F8 (Panel des Helfers: Umschalt+F8)." : "DLSS-5-Panel im Spiel: F8.");
            }
            Profiles.AcceptSettings(g);
            Log("✓ " + g.Name + ": Feeder optimiert – F7 schaltet DLSS 5 an/aus.");
            ScanGame(g, false);
            RefreshList(g.Root);
        }

        // Schaltet ein Spiel auf „ReShade mit MFG“ um oder zurück (danach auf Wunsch gleich „Empfohlen einstellen“)
        void SetBundle(GameEntry g, bool on, bool optimize)
        {
            NotRunning(g);
            RunBg(Bundle.Name, delegate
            {
                if (on)
                {
                    NeedBundle();
                    Bundle.Enable(g, Log);
                }
                else Bundle.Disable(g, Log);
                Ui(delegate
                {
                    Guard(delegate
                    {
                        ScanGame(g, false);
                        RefreshList(g.Root);
                        if (optimize) OptimizeFeeder(g);
                    });
                });
            }, null);
        }

        void NeedBundle() { if (!Bundle.Ready || settings.Get("mrs.tag").Length == 0) Bundle.Update(settings, Log); }

        ToolStripMenuItem BundleItem(GameEntry g)
        {
            bool on = Bundle.Active(g);
            ToolStripMenuItem i = new ToolStripMenuItem("ReShade mit MFG (alles in einer Datei, Menü im Spiel: F8)");
            i.Checked = on;
            i.Enabled = g.HasReShade && !g.Running && (on || (g.AntiCheat == null && settings.Get("upd.repo").Length > 0));
            i.Click += delegate { Guard(delegate { SetBundle(g, !on, false); }); };
            return i;
        }

        // Schaltet auf „DXVK mit MFG“ um oder zurück. „ReShade mit MFG“ gehört dazu und wird bei Bedarf mit eingeschaltet.
        void SetDxvk(GameEntry g, bool on)
        {
            NotRunning(g);
            RunBg(Dxvk.Name, delegate
            {
                if (on)
                {
                    if (!Dxvk.Ready || settings.Get("mdx.tag").Length == 0) Dxvk.Update(settings, Log);
                    bool had = Bundle.Active(g);
                    if (!had)
                    {
                        NeedBundle();
                        Bundle.Enable(g, Log);
                    }
                    try { Dxvk.Enable(g, Log); settings.Set(Dxvk.WayKey(g), ""); settings.Save(); }
                    catch { if (!had) Bundle.Disable(g, Log); throw; }
                }
                else Dxvk.Disable(g, Log);
                Ui(delegate { ScanGame(g, false); RefreshList(g.Root); });
            }, EasyError);
        }

        ToolStripMenuItem DxvkItem(GameEntry g)
        {
            bool on = Dxvk.Active(g);
            ToolStripMenuItem i = new ToolStripMenuItem(g.Is32 ? "DXVK statt dgVoodoo2 (Vulkan, empfohlen)" : "DXVK (DirectX 9 über Vulkan)");
            i.Checked = on;
            i.Enabled = !g.Running && (on || (Dxvk.Suits(g) && g.HasReShade && g.AntiCheat == null && settings.Get("upd.repo").Length > 0));
            i.Click += delegate
            {
                Guard(delegate
                {
                    if (!on && Msg(this, "„DXVK mit MFG“ ist unser eigener DXVK-Build. Er übersetzt DirectX 9 nach Vulkan" + (g.Is32 ? " und ersetzt dafür dgVoodoo2" : "") + ". „ReShade mit MFG“ wird mit eingeschaltet, falls es noch aus ist.\n\nDie jetzigen Dateien werden nur zur Seite gelegt; ein Klick im selben Menü holt sie zurück. Nur für Einzelspieler-Spiele.\n\nJetzt laden und einschalten?", Dxvk.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    SetDxvk(g, !on);
                });
            };
            return i;
        }

        // „Empfohlen einstellen“: bietet vorher „ReShade mit MFG“ an, wenn das Spiel es noch nicht hat
        void RecommendFeeder(GameEntry g)
        {
            NotRunning(g);
            if (!Bundle.Active(g) && g.AntiCheat == null && settings.Get("upd.repo").Length > 0
                && Msg(this, "„ReShade mit MFG“ ist unser eigener ReShade-Build: Feeder, Probe und ein deutsches Menü (F8) stecken in einer Datei, und der Effekt ist nach etwa einer halben Minute übersetzt.\n\nDie jetzigen Dateien werden nur zur Seite gelegt; ein Klick im selben Menü holt sie zurück. Nur für Einzelspieler-Spiele.\n\nJetzt laden und einschalten?", Bundle.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                SetBundle(g, true, true);
                return;
            }
            OptimizeFeeder(g);
        }

        // Die Richtung lässt sich erst messen, wenn das Spiel mit der Probe lief – also meist nach „Empfohlen einstellen“.
        // Deshalb nach jedem Spielende und Scan nachziehen, außer jemand hat die Richtung von Hand gewählt.
        void AutoDepth(GameEntry g)
        {
            try
            {
                if (g.Running || !g.FeedPresent || g.ExeDir == null || settings.Get("depth.manual:" + g.Root) == "1") return;
                int dir = DepthDir(g);
                if (dir < 0) return;
                List<string> l = PresetLines(g);
                if (PresetEdit.Provider(l) < 0 || DepthSetting(g, l) == dir) return;
                PresetEdit.Define(l, "RESHADE_DEPTH_INPUT_IS_REVERSED", dir.ToString());
                SavePreset(g, l);
                Log("✓ " + g.Name + ": Tiefenrichtung nach Messung korrigiert (" + (dir == 1 ? "umgekehrt" : "üblich") + ") – gilt ab dem nächsten Start, der Effekt wird dabei einmal neu übersetzt.");
            }
            catch (Exception ex) { Log("Tiefenrichtung in " + g.Name + " konnte nicht korrigiert werden: " + ex.Message); }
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
            sub.DropDownItems.Add("Empfohlen einstellen (weniger Nachziehen, F7 = an/aus)").Click += delegate { Guard(delegate { RecommendFeeder(g); }); };
            sub.DropDownItems.Add(BundleItem(g));
            if (RenoDX.HostCanSwitch(g))
            {
                bool old = RenoDX.HostIsOld(g);
                sub.DropDownItems.Add(old ? "RenoDX im Helfer: wieder die neue Fassung nehmen" : "RenoDX im Helfer: ältere Fassung nehmen (zum Vergleichen)").Click += delegate
                {
                    Guard(delegate { RenoDX.SwitchHost(g, !old, Log); ScanGame(g, false); RefreshList(g.Root); });
                };
            }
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
                    settings.Set("depth.manual:" + g.Root, "1"); settings.Save();   // nicht mehr automatisch ändern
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
            m.Items.Add(MenuStyle.Icon(sub, "\uE790", Theme.Accent));
        }

        // Lief der Feeder zuletzt in einem Spiel mit eigenem DLSS? Dann gelten seine Regeln (Tiefe, Bewegung, Taste) hier nicht.
        // Zuerst zählen die Dateien des Spiels: Ist der Feeder-Effekt aus, steht im Log des Feeders nichts davon.
        internal static bool NativeRun(GameEntry g)
        {
            if (!g.FeedPresent || g.ExeDir == null) return false;
            if (Bundle.NativeFiles(g)) return true;
            try { string f = g.FeedPresent && g.ExeDir != null ? Path.Combine(g.AddonDir ?? g.ExeDir, "dlss5-feed.log") : null; return f != null && File.Exists(f) && LogParse.NativeDlss(ReadShared(f)); }
            catch { return false; }
        }

        void AppendQuality(StringBuilder sb, GameEntry g)
        {
            if (!g.FeedPresent) return;
            if (NativeRun(g))
            {
                sb.AppendLine("DLSS 5 in diesem Spiel:");
                sb.AppendLine("  ✓ Das Spiel hat eigenes DLSS, RenoDX arbeitet direkt damit. Bewegung und Tiefe kommen vom Spiel, der Feeder hält sich heraus.");
                sb.AppendLine("  DLSS muss im Spiel eingeschaltet sein. Taste " + (g.FeedToggle == null ? g.NrHotkey : "F6") + " schaltet DLSS 5 an/aus" + (Bundle.FeederOn(g.ExeDir) ? ", F8 öffnet das Menü." : "."));
                sb.AppendLine();
                return;
            }
            try
            {
                List<string> l = PresetLines(g);
                List<string> r = new List<string>();
                if (PresetEdit.RestoreBeforeFeed(l)) r.Add("  ✗ „Restore“ läuft VOR „DLSS 5 Feed“ – es mischt dann Details eines früheren Bildes ein (Nachziehen).");
                bool own = FeedPanel.OwnBuild(g);
                r.Add(Bundle.FeederOn(g.ExeDir) ? "  ✓ ReShade mit MFG: Feeder, Probe und Menü in einer Datei (Menü im Spiel: F8)." : own ? "  ✓ Eigener Feeder-Build (schneller Effektstart)." : "  ⚠ Offizielles Feeder-Paket: ReShade 6.9 übersetzt den Effekt damit mehrere Minuten – der eigene Build braucht rund eine halbe.");
                if (!own && FeedPanel.HostMode(g) && PresetEdit.RestoreOn(l)) r.Add("  ⚠ „Restore“ ist an – über den 64-Bit-Helfer kommt das DLSS-5-Bild ein Bild später, in Bewegung kann das doppeln.");
                string ct = FeedPanel.CfgPath(g) != null && File.Exists(FeedPanel.CfgPath(g)) ? File.ReadAllText(FeedPanel.CfgPath(g)) : "";
                if (LogParse.CfgHasIgnoredLines(ct)) r.Add("  ✗ dlss5-feed.cfg enthält Zeilen mit Leerzeichen um „=“ (Fehler älterer Tool-Versionen) – der Feeder ignoriert sie.");
                int dd = DepthDir(g);
                if (dd < 0) r.Add("  Tiefenrichtung: noch nicht gemessen (MFG Probe ab 0.3.0, einmal eine Szene spielen).");
                else if (dd == DepthSetting(g, l)) r.Add("  ✓ Tiefenrichtung stimmt (gemessen: " + (dd == 1 ? "umgekehrt" : "üblich") + ").");
                else r.Add("  ✗ Tiefe wird falsch herum gelesen (gemessen: " + (dd == 1 ? "umgekehrt" : "üblich") + ") – Kanten bewegter Objekte ziehen dann nach.");
                if (PresetEdit.NoMotion(l)) r.Add("  ✗ Keine Bewegungserkennung aktiv: Der Effekt erwartet LumeniteFX, das ist aber ausgeschaltet. DLSS 5 läuft so mit schlechterem Bild in Bewegung.");
                else if (PresetEdit.Provider(l) == PresetEdit.Lumenite && FeedPanel.HasBuiltInMotion(g)) r.Add("  ⚠ Bewegungsvektoren kommen von LumeniteFX – der Feeder empfiehlt inzwischen seinen eingebauten Schätzer (genauer bei Bewegung).");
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
