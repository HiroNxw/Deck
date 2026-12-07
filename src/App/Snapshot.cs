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
        // --size: the window size for the pictures, instead of the size Deck opens at.
        public static Size WindowSize;

        // True in a self check that only takes pictures: its windows are never brought to the
        // front and never take the keyboard, so it can't pull anyone out of a game.
        public static bool Quiet;

        public static void Schedule(DeckApp app, string folder, bool screenTest)
        {
            Quiet = !screenTest;
            if (screenTest)
            {
                Timer start = new Timer();
                start.Interval = 500;
                start.Tick += delegate
                {
                    start.Stop();
                    try { ScreenTest(app, folder); } catch (Exception ex) { Log.Error("screen test", ex); }
                    app.Exit();
                };
                start.Start();
                return;
            }
            // A stand-in game server, so the network page is pictured with its game tile and line.
            app.Cfg.Set("network.GameTarget", "1.1.1.1");
            app.Window.StartPosition = FormStartPosition.Manual;
            app.Window.Location = new Point(-30000, -30000);   // off screen: nothing flashes up
            if (!WindowSize.IsEmpty) app.Window.Size = WindowSize;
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
            UiAudit.On = true;
            // What the Riot module can see of the Riot Client on this PC right now.
            File.WriteAllText(Path.Combine(folder, "riot-check.txt"), SignIn.Describe());

            // The screens and their scaling, and the size the window ended up with.
            System.Text.StringBuilder screens = new System.Text.StringBuilder();
            foreach (Screen s in Screen.AllScreens)
            {
                screens.AppendLine(s.DeviceName + (s.Primary ? " (main)" : "") + ": " + s.Bounds.Width + "x" + s.Bounds.Height + " at " + s.Bounds.X + "," + s.Bounds.Y
                    + ", scaling " + Math.Round(Native.ScaleAt(new Point(s.Bounds.X + s.Bounds.Width / 2, s.Bounds.Y + s.Bounds.Height / 2)) * 100) + "%");
            }
            screens.AppendLine("drawn at " + Math.Round(Theme.Scale * 100) + "%, window " + app.Window.Width + "x" + app.Window.Height + ", minimum " + app.Window.MinimumSize.Width + "x" + app.Window.MinimumSize.Height + ", at " + app.Window.Left + "," + app.Window.Top);
            File.WriteAllText(Path.Combine(folder, "screen-check.txt"), screens.ToString());

            // Each module's own check of the parts that only run on a real PC.
            Check(folder, "audio-check.txt", AudioModule.SelfCheck);
            Check(folder, "stats-check.txt", StatsModule.SelfCheck);
            Check(folder, "launcher-check.txt", LauncherModule.SelfCheck);
            Check(folder, "session-check.txt", SavedSessions.SelfCheck);
            Check(folder, "settings-check.txt", Config.SelfCheck);
            Check(folder, "update-check.txt", Updater.SelfCheck);
            Check(folder, "installer-check.txt", delegate
            {
                string result;
                using (InstallDialog dialog = new InstallDialog(Application.ExecutablePath)) { dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new Point(-30000, -30000); dialog.Show(); result = dialog.TestRun(false) + "\r\n"; }
                using (InstallDialog dialog = new InstallDialog(Application.ExecutablePath)) { dialog.StartPosition = FormStartPosition.Manual; dialog.Location = new Point(-30000, -30000); dialog.Show(); result += dialog.TestRun(true) + "\r\n"; }
                return result + "what's new for someone coming from 1.2.0: " + WhatsNew.Since("1.2.0").Count + " section(s), from 1.1.0: " + WhatsNew.Since("1.1.0").Count + ", from before it existed: " + WhatsNew.Since("").Count + ", already on " + Info.Version + ": " + WhatsNew.Since(Info.Version).Count + "\r\n";
            });
            Check(folder, "network-check.txt", NetworkModule.SelfCheck);
            LauncherModule launcher = app.Module<LauncherModule>();
            launcher.Add("Bloc-notes", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe"), "");
            launcher.Add("Steam", "steam://open/main", "");

            TimersModule timers = app.Module<TimersModule>();
            CheckTimers(timers, folder);
            Check(folder, "robrun-check.txt", delegate { return RobRunModule.SelfCheck(app); });
            // For the pictures: a server 1 day 19 hours old, three settlements and one more to buy.
            RobRunModule robrun = app.Module<RobRunModule>();
            robrun.SetServerAge(new TimeSpan(1, 19, 0, 0));
            robrun.SetOwned(1, 3);
            robrun.SetBuying(1, 1);
            foreach (int rarity in new int[] { 0, 1, 2 })
            {
                robrun.SetBushes(rarity, new int[] { 12, 6, 2 }[rarity]);
                robrun.SetCrystals(rarity, new int[] { 5, 3, 1 }[rarity]);
                robrun.SetReactors(rarity, new int[] { 1, 1, 0 }[rarity]);
            }
            timers.Add("Minuteur taxe", RobRun.TaxMinutes, Reminder.Tax, 0, false);
            timers.Add("Minuteur drogue", RobRun.GrowMinutes(7), Reminder.Grow, 7, false, "", 3);
            timers.Add(RobRun.DefaultName(Reminder.Reactor), RobRun.Minutes(Reminder.Reactor, 2 | 8), Reminder.Reactor, 2 | 8, false);
            timers.Add(RobRun.DefaultName(Reminder.Freezer), RobRun.Minutes(Reminder.Freezer, 3), Reminder.Freezer, 3, false);

            RiotModule riot = app.Module<RiotModule>();
            riot.Store.Save("Main", "sample-main", "not-a-real-password");
            riot.Store.Save("Smurf", "sample-smurf", "not-a-real-password");
            riot.LastAccount = "Main";
            // Notes, a shortcut and a made-up saved session, so the list shows everything it can.
            riot.AccountSaved(null, "Main", "Diamant, EUW", "Ctrl+Alt+D1");
            riot.AccountSaved(null, "Smurf", "Argent", "");
            string madeUpSession = riot.SessionFile("Smurf");
            Directory.CreateDirectory(Path.GetDirectoryName(madeUpSession));
            File.WriteAllBytes(madeUpSession, new byte[1]);
            try
            {
                // The code lock, on throwaway accounts of the snapshot's own store.
                Check(folder, "lock-check.txt", riot.LockSelfCheck);
                string[][] looks = { new string[] { "dark", "blue" }, new string[] { "light", "blue" } };
                foreach (string[] look in looks)
                {
                    app.ApplyTheme(look[0], look[1]);
                    foreach (IModule m in app.Modules) Page(app, m.Id, folder, look[0]);
                    // The timers page again, as a list.
                    timers.BigView = false;
                    Page(app, timers.Id, folder, look[0] + "-list");
                    timers.BigView = true;
                    // And with one timer ready: its card, and the dot next to "Minuteurs".
                    if (timers.Items.Count > 0)
                    {
                        timers.Items[0].Ready = true;
                        app.Window.AttentionChanged();
                        Page(app, timers.Id, folder, look[0] + "-ready");
                        Page(app, "network", folder, look[0] + "-ready-elsewhere");
                        timers.Items[0].Ready = false;
                        app.Window.AttentionChanged();
                    }
                    // The ROB RUN page: each calculator, then the settlements with nothing to buy,
                    // with a level 1 and a level 3 purchase, and with one too late to pay off.
                    foreach (string tab in new string[] { "lab", "settlements", "wipe" })
                    {
                        robrun.Tab = tab;
                        Page(app, robrun.Id, folder, look[0] + "-" + tab);
                    }
                    robrun.Tab = "settlements";
                    robrun.SetBuying(1, 0);
                    Page(app, robrun.Id, folder, look[0] + "-nothing");
                    robrun.SetBuying(0, 2);
                    robrun.SetBuying(2, 1);
                    Page(app, robrun.Id, folder, look[0] + "-levels");
                    robrun.SetBuying(0, 0);
                    robrun.SetBuying(2, 0);
                    robrun.SetServerAge(new TimeSpan(6, 20, 0, 0));
                    robrun.SetBuying(1, 2);
                    Page(app, robrun.Id, folder, look[0] + "-late");
                    // Before the server's age is known: the button at the top says so, in more words.
                    app.Cfg.Remove("robrun.Wipe");
                    foreach (string tab in new string[] { "wipe", "plants" })
                    {
                        robrun.Tab = tab;
                        Page(app, robrun.Id, folder, look[0] + "-noage-" + tab);
                    }
                    robrun.SetServerAge(new TimeSpan(1, 19, 0, 0));
                    robrun.SetBuying(1, 1);
                    robrun.Tab = "plants";
                    Page(app, MainWindow.SettingsId, folder, look[0]);
                    using (TrayPopup popup = app.BuildTrayPopup())
                    {
                        popup.Location = new Point(-30000, -30000);
                        popup.Show();
                        popup.Update();
                        Capture(popup, Path.Combine(folder, look[0] + "-tray-menu.png"));
                    }
                    using (Toast toast = Toast.Preview(Badge.Money, "Minuteur taxe", L.T("Prêt. Relance-le une fois que c'est fait (") + "1 h).", new string[] { L.T("Relancer"), "+5 min" })) Picture(toast, Path.Combine(folder, look[0] + "-toast.png"));
                    // One card for each kind of badge, to see that every symbol is drawn.
                    Badge[] badges = { Badge.Plant, Badge.Reactor, Badge.Freezer, Badge.Clock, Badge.Warning, Badge.Sound, Badge.News, null };
                    string[] badgeNames = { "plant", "reactor", "freezer", "clock", "warning", "sound", "news", "plain" };
                    for (int b = 0; b < badges.Length; b++)
                    {
                        string[] none = new string[0];
                        using (Toast toast = Toast.Preview(badges[b], "Minuteur drogue \u00d73", L.T("C'est l'heure. Prochain rappel à ") + "18:06.", none)) Picture(toast, Path.Combine(folder, look[0] + "-toast-" + badgeNames[b] + ".png"));
                    }
                    using (Hint hint = Hint.Preview(L.T("Relancer maintenant"))) Picture(hint, Path.Combine(folder, look[0] + "-hint.png"));
                    using (InstallDialog dialog = new InstallDialog(Application.ExecutablePath)) Picture(dialog, Path.Combine(folder, look[0] + "-install-dialog.png"));
                    using (InstallDialog dialog = new InstallDialog(Application.ExecutablePath)) { dialog.PreviewProgress(); Picture(dialog, Path.Combine(folder, look[0] + "-install-progress.png")); }
                    using (InstallDialog dialog = new InstallDialog(Application.ExecutablePath)) { dialog.PreviewDone(); Picture(dialog, Path.Combine(folder, look[0] + "-install-done.png")); }
                    using (WhatsNewDialog dialog = new WhatsNewDialog(WhatsNew.Since(null))) Picture(dialog, Path.Combine(folder, look[0] + "-whats-new.png"));
                    using (UninstallDialog dialog = new UninstallDialog()) Picture(dialog, Path.Combine(folder, look[0] + "-uninstall-dialog.png"));
                    using (TimerWidget countdown = new TimerWidget(timers, app, Look.For(Theme.Scale))) Picture(countdown, Path.Combine(folder, look[0] + "-timer-widget.png"));
                    using (TimerDialog dialog = new TimerDialog(timers.Items[2], Reminder.Reactor)) Picture(dialog, Path.Combine(folder, look[0] + "-timer-reactor-dialog.png"));
                    using (TimerDialog dialog = new TimerDialog(timers.Items[3], Reminder.Freezer)) Picture(dialog, Path.Combine(folder, look[0] + "-timer-freezer-dialog.png"));
                    using (TimerDialog dialog = new TimerDialog(timers.Items[1], Reminder.Grow))
                    {
                        dialog.StartPosition = FormStartPosition.Manual;
                        dialog.Location = new Point(-30000, -30000);
                        dialog.Show();
                        dialog.Update();
                        UiAudit.Begin();
                        Capture(dialog, Path.Combine(folder, look[0] + "-timer-dialog.png"));
                        UiAudit.Check(look[0] + "-timer-dialog", dialog);
                    }
                    // A new timer of each kind, as the "add" menu opens them.
                    foreach (string kind in new string[] { Reminder.Custom, Reminder.Tax, Reminder.Grow })
                    {
                        using (TimerDialog dialog = new TimerDialog(null, kind)) Picture(dialog, Path.Combine(folder, look[0] + "-timer-new-" + (kind.Length == 0 ? "custom" : kind) + "-dialog.png"));
                    }
                    foreach (Account sample in riot.Accounts())
                    {
                        using (AccountDialog dialog = new AccountDialog(riot, sample))
                            Picture(dialog, Path.Combine(folder, look[0] + (sample.HasSession ? "-account-session-dialog.png" : "-account-dialog.png")));
                    }
                    using (SetCodeDialog dialog = new SetCodeDialog()) Picture(dialog, Path.Combine(folder, look[0] + "-lock-set-dialog.png"));
                    using (UnlockDialog dialog = new UnlockDialog(riot.Vault)) Picture(dialog, Path.Combine(folder, look[0] + "-lock-unlock-dialog.png"));
                }
                File.WriteAllText(Path.Combine(folder, "ui-check.txt"), UiAudit.Report());
            }
            finally
            {
                riot.Store.Delete("Main");
                riot.Store.Delete("Smurf");
                try { File.Delete(madeUpSession); } catch { }
            }
        }

        // Shows the real window on each screen in turn (about a second each), the way a user
        // would open it or drag it there, and saves what is actually on screen plus the sizes.
        // This is the only check that needs the window to be visible.
        static void ScreenTest(DeckApp app, string folder)
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            MainWindow w = app.Window;
            w.TopMost = true;
            int step = 0;
            Action<string> record = delegate(string what)
            {
                Wait(700);
                step++;
                report.AppendLine(step + ". " + what + ": content at " + Math.Round(Theme.Scale * 100) + "%, window says " + Math.Round(Native.ScaleOf(w.Handle) * 100)
                    + "%, " + w.Width + "x" + w.Height + " at " + w.Left + "," + w.Top + " on " + Screen.FromHandle(w.Handle).DeviceName);
                using (Bitmap b = new Bitmap(w.Width, w.Height))
                {
                    using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(w.Left, w.Top, 0, 0, b.Size);
                    b.Save(Path.Combine(folder, "screen-" + step + ".png"), ImageFormat.Png);
                }
            };
            app.ShowWindow(MainWindow.SettingsId);
            record("opened where Windows put it");
            foreach (Screen s in Screen.AllScreens)
            {
                Rectangle a = s.WorkingArea;
                w.Location = new Point(a.Left + Math.Max(0, (a.Width - w.Width) / 2), a.Top + Math.Max(0, (a.Height - w.Height) / 2));
                record("moved to " + s.DeviceName + (s.Primary ? " (main)" : ""));
                w.Hide();
                app.WindowHidden();
                Wait(200);
                report.AppendLine("   hidden: content at " + Math.Round(Theme.Scale * 100) + "%");
                app.ShowWindow(null);
                record("hidden and shown again on " + s.DeviceName);
            }
            File.WriteAllText(Path.Combine(folder, "screen-test.txt"), report.ToString());
        }

        // --place: the window is never shown. For every screen, a place on it is given to the
        // window as if it had been saved there, and what the window then says about itself is
        // written down; then back to the first screen, to see the way back too.
        public static void SchedulePlaceTest(DeckApp app, string folder)
        {
            Timer start = new Timer();
            start.Interval = 500;
            start.Tick += delegate
            {
                start.Stop();
                try { PlaceTest(app, folder); } catch (Exception ex) { Log.Error("place test", ex); }
                app.Exit();
            };
            start.Start();
        }

        static void PlaceTest(DeckApp app, string folder)
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            MainWindow w = app.Window;
            System.Collections.Generic.List<Screen> order = new System.Collections.Generic.List<Screen>(Screen.AllScreens);
            order.Add(Screen.AllScreens[0]);
            foreach (Screen s in order)
            {
                Rectangle a = s.WorkingArea;
                float scale = Native.ScaleAt(new Point(a.Left + a.Width / 2, a.Top + a.Height / 2));
                int width = (int)(1300 * scale), height = (int)(760 * scale);
                Rectangle place = new Rectangle(a.Left + (a.Width - width) / 3, a.Top + (a.Height - height) / 3, width, height);
                string saved = place.X + "," + place.Y + "," + place.Width + "," + place.Height + "," + (int)Math.Round(scale * 100) + ",0";
                bool used = w.ApplyPlace(saved);
                Wait(400);
                bool same = w.Bounds == place && Math.Abs(Theme.Scale - scale) < 0.01f && Math.Abs(Native.ScaleOf(w.Handle) - scale) < 0.01f;
                report.AppendLine(s.DeviceName + " at " + Math.Round(scale * 100) + "%: asked " + saved + ", used " + used + ", window " + w.Left + "," + w.Top + "," + w.Width + "," + w.Height
                    + ", content at " + Math.Round(Theme.Scale * 100) + "%, window says " + Math.Round(Native.ScaleOf(w.Handle) * 100) + "%, visible " + w.Visible + ": " + (same ? "OK" : "FAILED"));
            }
            // A place on a screen that isn't there, and nonsense, are both left alone.
            report.AppendLine("place off every screen: " + (w.ApplyPlace("-90000,-90000,1300,760,100,0") ? "FAILED (used)" : "OK (ignored)"));
            report.AppendLine("nonsense: " + (w.ApplyPlace("abc") || w.ApplyPlace("") || w.ApplyPlace("1,2,3,4,100,0") ? "FAILED (used)" : "OK (ignored)"));
            File.WriteAllText(Path.Combine(folder, "place-check.txt"), report.ToString());
        }

        static void Wait(int ms)
        {
            DateTime until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(20);
            }
        }

        static void Check(string folder, string name, Func<string> check)
        {
            string text;
            try { text = check(); } catch (Exception ex) { text = "FAILED: " + ex; }
            File.WriteAllText(Path.Combine(folder, name), text);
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
                ", fan+pump " + RobRun.GrowMinutes(3) + ", fan+uv " + RobRun.GrowMinutes(5) + ", pump+uv " + RobRun.GrowMinutes(6) + ", all " + RobRun.GrowMinutes(7) + "\r\n" +
                "reactor: I " + RobRun.Minutes(Reminder.Reactor, 1) + ", II " + RobRun.Minutes(Reminder.Reactor, 2) + ", III " + RobRun.Minutes(Reminder.Reactor, 4) +
                "; with a laboratory next door: I " + RobRun.Minutes(Reminder.Reactor, 1 | 8) + ", II " + RobRun.Minutes(Reminder.Reactor, 2 | 8) + ", III " + RobRun.Minutes(Reminder.Reactor, 4 | 8) + " (expected 60, 53, 45; 48, 43, 36)\r\n" +
                "freezer: none " + RobRun.Minutes(Reminder.Freezer, 0) + ", evaporator " + RobRun.Minutes(Reminder.Freezer, 1) + ", refrigerant " + RobRun.Minutes(Reminder.Freezer, 2) +
                ", both " + RobRun.Minutes(Reminder.Freezer, 3) + ", laboratory " + RobRun.Minutes(Reminder.Freezer, 4) + ", all three " + RobRun.Minutes(Reminder.Freezer, 7) + " (expected 30, 27, 27, 25, 24, 20)\r\n");
            timers.Remove(waits);
            timers.Remove(repeats);
        }

        static void Page(DeckApp app, string id, string folder, string look)
        {
            app.Window.ShowPage(id);
            app.Window.Update();
            Application.DoEvents();
            UiAudit.Begin();
            Capture(app.Window, Path.Combine(folder, look + "-" + id + ".png"));
            UiAudit.Check(look + "-" + id, app.Window);
            // A page longer than the window: one more picture per screenful.
            for (int n = 1; n < 12 && app.Window.ScrollPage(n); n++)
            {
                app.Window.Update();
                Application.DoEvents();
                Capture(app.Window, Path.Combine(folder, look + "-" + id + "-" + (n + 1) + ".png"));
            }
        }

        // Shows a dialog off screen and saves a picture of it.
        static void Picture(Form dialog, string path)
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-30000, -30000);
            dialog.Show();
            dialog.Update();
            UiAudit.Begin();
            Capture(dialog, path);
            UiAudit.Check(Path.GetFileNameWithoutExtension(path), dialog);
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
