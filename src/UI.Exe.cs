// MFG Unlock Manager – Auswahl der Spiel-EXE (z. B. Einzel- und Mehrspieler im selben Ordner)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        // Spiel-EXEs neben der aktuellen EXE (ohne Starter, Installer, Crash-Reporter usw.)
        static List<string> GameExes(GameEntry g)
        {
            List<string> r = new List<string>();
            string dir = g.ExeDir ?? g.Root;
            if (dir == null || !Directory.Exists(dir)) return r;
            try
            {
                foreach (string p in Directory.GetFiles(dir, "*.exe"))
                {
                    if (Util.IsHelperExe(p)) continue;
                    string fn = Path.GetFileName(p).ToLowerInvariant();
                    if (fn.StartsWith("dgvoodoo") || fn.StartsWith("unins") || fn.Contains("setup") || fn.Contains("redist") || fn.StartsWith("mfg-unlock")) continue;
                    r.Add(p);
                }
            }
            catch { }
            if (g.Exe != null && !r.Contains(g.Exe, StringComparer.OrdinalIgnoreCase) && File.Exists(g.Exe)) r.Insert(0, g.Exe);
            return r.OrderBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase).ToList();
        }

        void ExeMenu(ContextMenuStrip m, GameEntry g)
        {
            List<string> exes = GameExes(g);
            ToolStripMenuItem sub = new ToolStripMenuItem("Spiel-EXE");
            foreach (string p in exes)
            {
                string path = p;
                ToolStripMenuItem it = new ToolStripMenuItem(Path.GetFileName(p) + ExeHint(p));
                it.Checked = g.Exe != null && g.Exe.Equals(p, StringComparison.OrdinalIgnoreCase);
                it.Click += delegate { Guard(delegate { SetExe(g, path); }); };
                sub.DropDownItems.Add(it);
            }
            if (exes.Count > 0) sub.DropDownItems.Add(new ToolStripSeparator());
            sub.DropDownItems.Add("Andere Datei wählen …").Click += delegate { OnExePick(null, EventArgs.Empty); };
            if (settings.Get("exe:" + g.Root).Length > 0)
                sub.DropDownItems.Add("Automatisch wählen (Standard)").Click += delegate
                {
                    Guard(delegate
                    {
                        settings.Set("exe:" + g.Root, "");
                        settings.Save();
                        ScanGame(g, true);
                        g.SiblingExes = null;
                        Log(g.Name + ": EXE wird wieder automatisch gewählt → " + (g.Exe != null ? Path.GetFileName(g.Exe) : "–"));
                        RefreshList(g.Root);
                    });
                };
            if (exes.Count > 1)
                foreach (string p in exes)
                {
                    if (g.Exe != null && g.Exe.Equals(p, StringComparison.OrdinalIgnoreCase)) continue;
                    string path = p;
                    m.Items.Add(Path.GetFileName(p) + " starten" + ExeHint(p)).Click += delegate { Guard(delegate { SetExe(g, path); Launch(g, true, false); }); };
                }
            m.Items.Add(sub);
        }

        // Bekannte Paare kurz erklären
        static string ExeHint(string p)
        {
            string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
            if (n.EndsWith("sp") || n.Contains("single")) return "  (Einzelspieler)";
            if (n.EndsWith("mp") || n.Contains("multi") || n.Contains("online")) return "  (Mehrspieler)";
            return "";
        }

        void SetExe(GameEntry g, string path)
        {
            if (g.Running) throw new Exception("Das Spiel läuft gerade – erst beenden.");
            settings.Set("exe:" + g.Root, path);
            settings.Save();
            ScanGame(g, true);
            g.SiblingExes = null;
            Log(g.Name + ": Spiel-EXE → " + Path.GetFileName(path) + ExeHint(path));
            RefreshList(g.Root);
        }
    }
}
