// Macht Bilder vom Fenster und den Menüs, damit man das Aussehen ohne Windows-PC prüfen kann (nur GitHub Actions).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MFGUnlockManager
{
    partial class MainForm
    {
        static void Grab(string file, Rectangle r)
        {
            r.Intersect(SystemInformation.VirtualScreen);
            using (Bitmap b = new Bitmap(r.Width, r.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(file, ImageFormat.Png);
            }
        }

        static void Wait(int ms) { DateTime t = DateTime.Now.AddMilliseconds(ms); while (DateTime.Now < t) { Application.DoEvents(); Thread.Sleep(10); } }

        internal void Shots(string dir)
        {
            Location = Point.Empty;
            Wait(9000);
            string root = Path.Combine(dir, "Call of Duty 4");
            Directory.CreateDirectory(root);
            string exe = Path.Combine(root, "iw3sp.exe");
            File.Copy(@"C:\Windows\SysWOW64\notepad.exe", exe, true);
            GameEntry g = new GameEntry();
            g.Name = "Call of Duty 4: Modern Warfare"; g.Platform = "Steam"; g.Root = root; g.Exe = exe;
            g.Is32 = true; g.HasReShade = true; g.FeedPresent = true; g.Analyzed = true;
            games = new List<GameEntry> { g };
            cmbView.SelectedIndex = 2;
            RefreshList(root);
            foreach (ListViewItem it in lv.Items) it.Selected = true;
            Wait(500);
            Console.WriteLine("Spiel gewählt: " + (Selected() != null));
            foreach (string lang in new[] { "de", "en" })
            {
                I18n.En = lang == "en";
                OnDiagMenu(btnDiag, new MouseEventArgs(MouseButtons.Right, 1, 1, 1, 0));
                Wait(700);
                ToolStripDropDown m = lastMenu;
                int n = 0;
                foreach (ToolStripMenuItem q in m.Items.OfType<ToolStripMenuItem>().Where(x => x.HasDropDownItems).ToList())
                {
                    if (++n == 2) continue;
                    q.Select(); q.ShowDropDown();
                    q.DropDownItems[0].Select();
                    Wait(700);
                    Grab(Path.Combine(dir, "diagnose-" + lang + n + ".png"), new Rectangle(0, 0, 1900, 830));
                    q.HideDropDown();
                }
                m.Close();
            }
            I18n.En = false;
            toolUpdate = "v9.99"; PlaceVersion(); Wait(300);
            Grab(Path.Combine(dir, "update.png"), new Rectangle(0, 0, 700, 110));
        }
    }

    static class ShotsMain
    {
        [STAThread]
        static void Main(string[] a)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm();
            f.Shown += delegate
            {
                f.BeginInvoke(new MethodInvoker(delegate
                {
                    try { f.Shots(a[0]); } catch (Exception ex) { Console.WriteLine(ex); Environment.ExitCode = 1; }
                    Environment.Exit(Environment.ExitCode);
                }));
            };
            Application.Run(f);
        }
    }
}
