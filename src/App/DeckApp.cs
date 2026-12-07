// Deck - the running app: settings, the list of modules, the tray icon and the main window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Deck
{
    class Options
    {
        public bool StartedByWindows;   // --startup: stay in the tray
        public string SnapshotDir;      // --snapshot <folder>: save pictures of every page there and exit
        public float Scale;             // --scale: draw the snapshot as on a screen at this scaling (0 = this screen's)
        public string Language;         // --lang: the snapshot's language (null = French)
        public bool PlaceTest;          // --place: with --snapshot, check that the window's saved place is given back on every screen (nothing is shown)
        public bool ScreenTest;         // --screens: with --snapshot, move the real window across the screens and record what happens
    }

    class DeckApp : ApplicationContext
    {
        public readonly string ExePath, DataDir;
        public readonly Config Cfg;
        public readonly List<IModule> Modules = new List<IModule>();
        public readonly MainWindow Window;
        public readonly Hotkeys Hotkeys = new Hotkeys();

        // Raised after the colours changed, for anything a module drew itself (tray icons).
        public event Action ThemeChanged;

        readonly NotifyIcon tray;
        readonly Icon appIcon;
        EventWaitHandle showSignal;

        public DeckApp(Options options, string exePath, string dataDir)
        {
            ExePath = exePath;
            DataDir = dataDir;
            bool hadSettings = File.Exists(Path.Combine(dataDir, "settings.ini"));
            Cfg = new Config(Path.Combine(dataDir, "settings.ini"));
            bool snapshot = options.SnapshotDir != null;
            // A copy of the settings as they were at this start, so a bad change can be undone.
            if (!snapshot) Cfg.Backup(BackupDir, 10);
            Hotkeys.Active = !snapshot;
            FollowsScreens = !snapshot || options.ScreenTest || options.PlaceTest;

            if (!snapshot && Cfg.Get("app.Language", "").Length == 0) Cfg.Set("app.Language", L.Code);

            Theme.Init();
            if (snapshot && options.Scale >= 0.5f && options.Scale <= 4f) Theme.SetScale(options.Scale);
            Theme.Apply(Cfg.Get("app.Appearance", "system"), Cfg.Get("app.Accent", Theme.DefaultAccent));

            CreateModules(snapshot);

            Installed = Install.IsInstalledCopy(exePath);
            SourceCopy = Install.IsSourceFolder(Path.GetDirectoryName(exePath));
            if (!snapshot)
            {
                if (Installed) Install.Register();
                Startup.Repair(exePath);
                if (options.StartedByWindows) Cfg.Set("app.LastAutoStart", DateTime.Now.ToString(L.T("d MMM yyyy 'à' HH:mm")));
                Log.Note(options.StartedByWindows ? "started by Windows" : "started by hand");
            }

            Window = new MainWindow(this);
            IntPtr handle = Window.Handle;   // create the window handle now so other threads can reach the UI thread
            GC.KeepAlive(handle);

            try { appIcon = new Icon(Icon.ExtractAssociatedIcon(exePath), SystemInformation.SmallIconSize); } catch { appIcon = SystemIcons.Application; }
            if (!snapshot)
            {
                tray = new NotifyIcon();
                tray.Icon = appIcon;
                tray.Text = "Deck";
                tray.MouseUp += delegate(object s, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) ShowWindow(null);
                    else if (e.Button == MouseButtons.Right) BuildTrayPopup().ShowAt(Cursor.Position);
                };
                tray.BalloonTipClicked += delegate { if (noticeClick != null) noticeClick(); };
                tray.Visible = true;
                noticeTimer.Interval = 6000;
                noticeTimer.Tick += delegate { noticeTimer.Stop(); ShowNextNotice(); };
            }

            foreach (IModule m in ActiveModules())
            {
                try { m.Start(this); } catch (Exception ex) { Log.Error("start " + m.Id, ex); }
            }
            Application.ApplicationExit += delegate { StopModules(); };

            if (snapshot && options.PlaceTest) Snapshot.SchedulePlaceTest(this, options.SnapshotDir);
            else if (snapshot) Snapshot.Schedule(this, options.SnapshotDir, options.ScreenTest);
            else
            {
                // Look for a new version half a minute after starting, then once a day.
                updateTimer.Interval = 30000;
                updateTimer.Tick += delegate
                {
                    updateTimer.Interval = 24 * 60 * 60 * 1000;
                    if (AutoCheckUpdates && !SourceCopy) CheckForUpdates(false);
                };
                updateTimer.Start();
                ListenForShow();
                if (!options.StartedByWindows) ShowWindow(null);
                AnnounceUpdate(hadSettings, options.StartedByWindows);
            }
        }

        // The tools Deck contains. A new module is one more line here.
        void CreateModules(bool snapshot)
        {
            Modules.Add(new NetworkModule());
            Modules.Add(new RiotModule(snapshot ? "DeckSnapshot:" : RiotModule.CredentialPrefix));
            Modules.Add(new TimersModule());
            Modules.Add(new RobRunModule());
            Modules.Add(new AudioModule());
            Modules.Add(new LauncherModule());
            Modules.Add(new StatsModule());
        }

        public T Module<T>() where T : class, IModule
        {
            foreach (IModule m in Modules) if (m is T) return (T)m;
            return null;
        }

        // ---------- switching modules on and off ----------
        // A module that is off is not started: it does nothing in the background and has no
        // sidebar entry, settings or tray menu entries. All are on until switched off in Settings.

        public bool IsEnabled(IModule m) { return Cfg.GetBool("app.Module." + m.Id, true); }

        public List<IModule> ActiveModules()
        {
            List<IModule> active = new List<IModule>();
            foreach (IModule m in Modules) if (IsEnabled(m)) active.Add(m);
            return active;
        }

        public void SetModuleEnabled(IModule m, bool on)
        {
            if (on == IsEnabled(m)) return;
            Cfg.Set("app.Module." + m.Id, on);
            try { if (on) m.Start(this); else m.Stop(); } catch (Exception ex) { Log.Error((on ? "start " : "stop ") + m.Id, ex); }
            Window.ModulesChanged();
        }

        // ---------- updates ----------

        public string BackupDir { get { return Path.Combine(DataDir, "backups"); } }

        // The first start of a new version shows what changed: in a window when the user is
        // there, as a card with a button when Windows started Deck in the background. A first
        // installation shows nothing.
        void AnnounceUpdate(bool hadSettings, bool hidden)
        {
            string seen = Cfg.Get("app.SeenVersion", "");
            if (seen == Info.Version) return;
            Cfg.Set("app.SeenVersion", Info.Version);
            if (!hadSettings || WhatsNew.Since(seen).Count == 0) return;
            if (!hidden)
            {
                Window.BeginInvoke((MethodInvoker)delegate { WhatsNew.Show(Window, seen); });
                return;
            }
            ShowToast(Badge.News, L.T("Deck a été mis à jour"), L.T("Version ") + Info.Version + ".", 30, new string[] { L.T("Voir les nouveautés") },
                new Action[] { delegate { ShowWindow(null); WhatsNew.Show(Window, seen); } }, null);
        }

        // How far the download of an update is, from 0 to 1, or -1 when none is running.
        public float UpdateProgress = -1f;

        // Installed is the copy in %LocalAppData%\Programs\Deck. SourceCopy is one sitting in its
        // source folder: it is updated by building, so it never installs releases.
        public readonly bool Installed, SourceCopy;

        // A newer release found on GitHub, or null. UpdateStatus says in words what the last check found.
        public Release Update;
        public string UpdateStatus = "";
        public event Action UpdateChanged;

        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        bool updating;

        public bool AutoCheckUpdates { get { return Cfg.GetBool("app.CheckUpdates", true); } set { Cfg.Set("app.CheckUpdates", value); } }

        void SetUpdateStatus(string text)
        {
            UpdateStatus = text;
            if (UpdateChanged != null) UpdateChanged();
        }

        // Asks GitHub for the latest release. manual: the user pressed the button, so problems are
        // shown too; a check Deck runs by itself stays quiet unless it finds a new version.
        public async void CheckForUpdates(bool manual)
        {
            if (updating) return;
            updating = true;
            if (manual) SetUpdateStatus(L.T("Recherche de mises à jour…"));
            try
            {
                Release latest = await Task.Run(delegate { return Updater.Latest(); });
                if (Updater.IsNewer(latest.Version, Info.Version))
                {
                    bool news = Update == null || Update.Version != latest.Version;
                    Update = latest;
                    UpdateStatus = L.T("La version ") + latest.Version + L.T(" est disponible.");
                    if (!manual && news) Notify(L.T("Mise à jour disponible"), "Deck " + latest.Version + L.T(" est prêt à être installé."), false, delegate { ShowWindow(MainWindow.SettingsId); });
                }
                else
                {
                    Update = null;
                    UpdateStatus = L.T("Deck est à jour.");
                }
            }
            catch (Exception ex)
            {
                Log.Error("update check", ex);
                if (manual) UpdateStatus = L.T("Impossible de joindre GitHub. Réessaie plus tard.");
            }
            finally
            {
                updating = false;
                SetUpdateStatus(UpdateStatus);
            }
        }

        // Installs the release found by CheckForUpdates, after asking. Deck restarts on the new version.
        public async void InstallUpdate()
        {
            Release release = Update;
            if (release == null || updating) return;
            if (!Dialogs.Confirm(Window, L.T("Installer la mise à jour"), L.T("Installer Deck ") + release.Version + L.T("\u00a0? Deck redémarre juste après. Tes réglages et tes comptes ne changent pas."), L.T("Installer"), false)) return;
            updating = true;
            UpdateProgress = 0f;
            SetUpdateStatus(L.T("Téléchargement de la version ") + release.Version + "…");
            try
            {
                int shown = 0;
                await Task.Run(delegate
                {
                    Updater.Install(release, ExePath, Path.Combine(DataDir, "update"), delegate(float fraction)
                    {
                        // From the download thread: pass on whole percents only.
                        int percent = (int)(fraction * 100);
                        if (percent == shown) return;
                        shown = percent;
                        try { Window.BeginInvoke((MethodInvoker)delegate { UpdateProgress = fraction; SetUpdateStatus(L.T("Téléchargement de la version ") + release.Version + "… " + percent + "\u00a0%"); }); } catch { }
                    });
                });
                Exit();
            }
            catch (Exception ex)
            {
                Log.Error("update install", ex);
                updating = false;
                UpdateProgress = -1f;
                SetUpdateStatus(L.T("La mise à jour a échoué\u00a0: ") + ex.Message);
            }
        }

        // ---------- window ----------

        // ---------- screen scaling ----------
        // Each screen can have its own scaling (100%, 175%...). The main window and its dialogs are
        // drawn at the scaling of the screen the window is on; while it is hidden, at the main
        // screen's, which is where a dialog without the window opens. Controls take their sizes
        // when they are built, so a change builds the window's content again.

        // False in the self check, whose pictures are drawn at one fixed scaling off screen.
        public readonly bool FollowsScreens;

        public void Rescale(float scale)
        {
            if (scale <= 0 || Math.Abs(scale - Theme.Scale) < 0.01f) return;
            Theme.SetScale(scale);
            Window.Rescaled();
        }

        static float MainScreenScale()
        {
            Rectangle area = Screen.PrimaryScreen.Bounds;
            return Native.ScaleAt(new Point(area.Left + area.Width / 2, area.Top + area.Height / 2));
        }

        // Restarts Deck, for the changes that need it (language, imported settings).
        public void Restart()
        {
            try { System.Diagnostics.Process.Start(ExePath, Program.UpdatedArgument); } catch (Exception ex) { Log.Error("restart", ex); return; }
            Exit();
        }

        public void SetLanguage(string code)
        {
            if (code == L.Code) return;
            Cfg.Set("app.Language", code);
            Restart();
        }

        // pageId: the page to open, or null to keep the current one.
        public void ShowWindow(string pageId)
        {
            if (!Window.Visible)
            {
                if (FollowsScreens)
                {
                    Window.RestorePlace();   // the first time: back where it was when Deck last ran
                    Window.FitScreen();
                }
                Window.Show();
            }
            if (Window.WindowState == FormWindowState.Minimized) Window.WindowState = FormWindowState.Normal;
            if (pageId != null) Window.ShowPage(pageId);
            Window.Activate();
            Window.BringToFront();
        }

        // Opens Settings at a module's own section.
        public void ShowSettings(string moduleId)
        {
            ShowWindow(MainWindow.SettingsId);
            Window.ScrollSettingsTo(moduleId);
        }

        // A small "Réglages" button for a module's page, which opens Settings at that module's
        // section, so nobody has to scroll the Settings page looking for it.
        public Btn SettingsLink(string moduleId)
        {
            Btn b = new Btn(L.T("Réglages"), BtnKind.Ghost);
            b.Glyph = "\uE713";
            b.Width = b.PreferredWidth();
            b.Click += delegate { ShowSettings(moduleId); };
            return b;
        }

        public void WindowHidden()
        {
            if (FollowsScreens) Rescale(MainScreenScale());
            if (tray == null || Cfg.GetBool("app.TrayHintShown", false)) return;
            Cfg.Set("app.TrayHintShown", true);
            Notify(L.T("Deck tourne toujours"), L.T("Il reste dans la zone de notification. Clic droit sur l'icône pour quitter."), false, null);
        }

        public void SetTheme(string appearance, string accent)
        {
            Cfg.Set("app.Appearance", appearance);
            Cfg.Set("app.Accent", accent);
            ApplyTheme(appearance, accent);
        }

        public void ApplyTheme(string appearance, string accent)
        {
            Theme.Apply(appearance, accent);
            Window.ApplyTheme();
            if (ThemeChanged != null) ThemeChanged();
        }

        // A second launch (shortcut while already running) signals this event instead of starting twice.
        void ListenForShow()
        {
            try
            {
                showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSignalName);
                Thread t = new Thread(delegate()
                {
                    while (true)
                    {
                        showSignal.WaitOne();
                        try { Window.BeginInvoke((MethodInvoker)delegate { ShowWindow(null); }); } catch { }
                    }
                });
                t.IsBackground = true;
                t.Start();
            }
            catch (Exception ex) { Log.Error("show listener", ex); }
        }

        // ---------- tray, for modules ----------

        // icon: what to show in the tray, or null for Deck's own icon.
        public void SetTrayIcon(Icon icon)
        {
            if (tray != null) tray.Icon = icon ?? appIcon;
        }

        public void SetTrayText(string text)
        {
            if (tray == null) return;
            if (text.Length > 63) text = text.Substring(0, 63);
            if (tray.Text != text) tray.Text = text;
        }

        class Notice
        {
            public string Title, Text;
            public bool Warning;
            public Action Click;
        }

        // Windows shows one notification per tray icon at a time, and a new one replaces the one
        // on screen. So they are shown one after another, a few seconds apart.
        readonly Queue<Notice> notices = new Queue<Notice>();
        readonly System.Windows.Forms.Timer noticeTimer = new System.Windows.Forms.Timer();
        Action noticeClick;

        // A Windows notification from the tray icon. click runs when the user clicks it (may be null).
        public void Notify(string title, string text, bool warning, Action click)
        {
            if (tray == null) return;
            Notice n = new Notice();
            n.Title = title; n.Text = text; n.Warning = warning; n.Click = click;
            notices.Enqueue(n);
            if (!noticeTimer.Enabled) ShowNextNotice();
        }

        void ShowNextNotice()
        {
            if (notices.Count == 0) return;
            Notice n = notices.Dequeue();
            noticeClick = n.Click;
            tray.ShowBalloonTip(5000, n.Title, n.Text, n.Warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
            noticeTimer.Start();
        }

        // Deck's own notification card, with up to two buttons (see Toast). badge says what it is
        // about at a glance (see Badge); null for none.
        public void ShowToast(Badge badge, string title, string text, int seconds, string[] labels, Action[] actions, Action click)
        {
            if (tray == null) return;
            Toast.Show(badge, title, text, seconds, labels, actions, click);
        }

        // The tray icon's right-click menu. Built each time it opens, so module entries (the
        // account list) are always current.
        public TrayPopup BuildTrayPopup()
        {
            TrayMenu menu = new TrayMenu();
            foreach (IModule m in ActiveModules())
            {
                try { m.AddTrayItems(menu); } catch (Exception ex) { Log.Error("tray " + m.Id, ex); }
            }
            menu.Separator();
            menu.Item("\uE8A7", L.T("Ouvrir Deck"), delegate { ShowWindow(null); });
            menu.Item("\uE713", L.T("Paramètres"), delegate { ShowWindow(MainWindow.SettingsId); });
            menu.Item("\uE7E8", L.T("Quitter"), Exit);
            // Drawn for the screen it opens on, which may not be the main window's.
            return new TrayPopup(menu, tray == null ? Look.For(Theme.Scale) : Look.At(Cursor.Position));
        }

        // ---------- exit ----------

        bool stopped;

        void StopModules()
        {
            if (stopped) return;
            stopped = true;
            foreach (IModule m in ActiveModules())
            {
                try { m.Stop(); } catch (Exception ex) { Log.Error("stop " + m.Id, ex); }
            }
        }

        public void Exit()
        {
            if (tray != null) tray.Visible = false;
            Toast.CloseAll();
            StopModules();
            Window.AllowClose = true;
            Window.Close();
            ExitThread();
        }
    }
}
