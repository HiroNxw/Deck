// Deck - self check: "Deck.exe --snapshot <folder>" saves a picture of every page, in the dark
// and the light theme, plus what it can see of the Riot Client, into <folder> and exits. It runs apart from the real app: its own data
// folder (<folder>\data), no tray icon, no startup entry, and two made-up Riot accounts under
// their own Credential Manager prefix that are removed again at the end.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Deck
{
    static class Snapshot
    {
        public static void Schedule(DeckApp app, string folder)
        {
            app.Window.StartPosition = FormStartPosition.Manual;
            app.Window.Location = new Point(-30000, -30000);   // off screen: nothing flashes up
            app.Window.ShowInTaskbar = false;
            app.Window.Show();

            Timer t = new Timer();
            t.Interval = 4000;   // long enough for a few pings to come in
            t.Tick += delegate
            {
                t.Stop();
                try { Run(app, folder); } catch (Exception ex) { Log.Error("snapshot", ex); }
                app.Exit();
            };
            t.Start();
        }

        static void Run(DeckApp app, string folder)
        {
            // What the Riot module can see of the Riot Client on this PC right now.
            File.WriteAllText(Path.Combine(folder, "riot-check.txt"), SignIn.Describe());

            TimersModule timers = app.Module<TimersModule>();
            CheckTimers(timers, folder);
            timers.Add("Minuteur taxe", RobRun.TaxMinutes, Reminder.Tax, 0, false);
            timers.Add("Minuteur drogue", RobRun.GrowMinutes(7), Reminder.Grow, 7, false);

            RiotModule riot = app.Module<RiotModule>();
            riot.Store.Save("Main", "sample-main", "not-a-real-password");
            riot.Store.Save("Smurf", "sample-smurf", "not-a-real-password");
            riot.LastAccount = "Main";
            try
            {
                string[][] looks = { new string[] { "dark", "blue" }, new string[] { "light", "blue" } };
                foreach (string[] look in looks)
                {
                    app.ApplyTheme(look[0], look[1]);
                    foreach (IModule m in app.Modules) Page(app, m.Id, folder, look[0]);
                    Page(app, MainWindow.SettingsId, folder, look[0]);
                    using (TrayPopup popup = app.BuildTrayPopup())
                    {
                        popup.Location = new Point(-30000, -30000);
                        popup.Show();
                        popup.Update();
                        Capture(popup, Path.Combine(folder, look[0] + "-tray-menu.png"));
                    }
                    using (InstallDialog dialog = new InstallDialog()) Picture(dialog, Path.Combine(folder, look[0] + "-install-dialog.png"));
                    using (UninstallDialog dialog = new UninstallDialog()) Picture(dialog, Path.Combine(folder, look[0] + "-uninstall-dialog.png"));
                    using (TimerDialog dialog = new TimerDialog(timers.Items[1], Reminder.Grow))
                    {
                        dialog.StartPosition = FormStartPosition.Manual;
                        dialog.Location = new Point(-30000, -30000);
                        dialog.Show();
                        dialog.Update();
                        Capture(dialog, Path.Combine(folder, look[0] + "-timer-dialog.png"));
                    }
                    Account sample = new Account();
                    sample.Nickname = "Main"; sample.Username = "sample-main";
                    using (AccountDialog dialog = new AccountDialog(riot.Store, sample))
                    {
                        dialog.StartPosition = FormStartPosition.Manual;
                        dialog.Location = new Point(-30000, -30000);
                        dialog.Show();
                        dialog.Update();
                        Capture(dialog, Path.Combine(folder, look[0] + "-account-dialog.png"));
                    }
                }
            }
            finally
            {
                riot.Store.Delete("Main");
                riot.Store.Delete("Smurf");
            }
        }

        // Lets two timers run out and writes down what each did: one that waits at Ready and one
        // that starts again by itself.
        static void CheckTimers(TimersModule timers, string folder)
        {
            timers.PlaySound = false;
            Reminder waits = timers.Add("waits", 60, Reminder.Custom, 0, false);
            Reminder repeats = timers.Add("repeats", 5, Reminder.Custom, 0, true);
            waits.Next = repeats.Next = DateTime.Now.AddSeconds(-1);
            DateTime until = DateTime.Now.AddSeconds(2.5);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(50);
            }
            File.WriteAllText(Path.Combine(folder, "timers-check.txt"),
                "timer that waits: ready = " + waits.Ready + "\r\n" +
                "timer that repeats: ready = " + repeats.Ready + ", next round in " + Math.Round((repeats.Next - DateTime.Now).TotalMinutes, 1) + " min (expected about 5)\r\n" +
                "grow times: none " + RobRun.GrowMinutes(0) + ", fan " + RobRun.GrowMinutes(1) + ", pump " + RobRun.GrowMinutes(2) + ", uv " + RobRun.GrowMinutes(4) +
                ", fan+pump " + RobRun.GrowMinutes(3) + ", fan+uv " + RobRun.GrowMinutes(5) + ", pump+uv " + RobRun.GrowMinutes(6) + ", all " + RobRun.GrowMinutes(7) + "\r\n");
            timers.Remove(waits);
            timers.Remove(repeats);
        }

        static void Page(DeckApp app, string id, string folder, string look)
        {
            app.Window.ShowPage(id);
            app.Window.Update();
            Application.DoEvents();
            Capture(app.Window, Path.Combine(folder, look + "-" + id + ".png"));
        }

        // Shows a dialog off screen and saves a picture of it.
        static void Picture(Form dialog, string path)
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-30000, -30000);
            dialog.Show();
            dialog.Update();
            Capture(dialog, path);
        }

        static void Capture(Form f, string path)
        {
            using (Bitmap b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                b.Save(path, ImageFormat.Png);
            }
        }
    }
}
