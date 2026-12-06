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
    }

    class DeckApp : ApplicationContext
    {
        public readonly string ExePath, DataDir;
        public readonly Config Cfg;
        public readonly List<IModule> Modules = new List<IModule>();
        public readonly MainWindow Window;

        // Raised after the colours changed, for anything a module drew itself (tray icons).
        public event Action ThemeChanged;

        readonly NotifyIcon tray;
        readonly Icon appIcon;
        EventWaitHandle showSignal;

        public DeckApp(Options options, string exePath, string dataDir)
        {
            ExePath = exePath;
            DataDir = dataDir;
            Cfg = new Config(Path.Combine(dataDir, "settings.ini"));
            bool snapshot = options.SnapshotDir != null;

            Theme.Init();
            Theme.Apply(Cfg.Get("app.Appearance", "system"), Cfg.Get("app.Accent", Theme.DefaultAccent));

            CreateModules(snapshot);

            Installed = Install.IsInstalledCopy(exePath);
            SourceCopy = Install.IsSourceFolder(Path.GetDirectoryName(exePath));
            if (!snapshot)
            {
                if (Installed) Install.Register();
                Startup.Repair(exePath);
                if (options.StartedByWindows) Cfg.Set("app.LastAutoStart", DateTime.Now.ToString("d MMM yyyy 'à' HH:mm"));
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

            if (snapshot) Snapshot.Schedule(this, options.SnapshotDir);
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
            }
        }

        // The tools Deck contains. A new module is one more line here.
        void CreateModules(bool snapshot)
        {
            Modules.Add(new NetworkModule());
            Modules.Add(new RiotModule(snapshot ? "DeckSnapshot:" : RiotModule.CredentialPrefix));
            Modules.Add(new TimersModule());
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
            if (manual) SetUpdateStatus("Recherche de mises à jour…");
            try
            {
                Release latest = await Task.Run(delegate { return Updater.Latest(); });
                if (Updater.IsNewer(latest.Version, Info.Version))
                {
                    bool news = Update == null || Update.Version != latest.Version;
                    Update = latest;
                    UpdateStatus = "La version " + latest.Version + " est disponible.";
                    if (!manual && news) Notify("Mise à jour disponible", "Deck " + latest.Version + " est prêt à être installé.", false, delegate { ShowWindow(MainWindow.SettingsId); });
                }
                else
                {
                    Update = null;
                    UpdateStatus = "Deck est à jour.";
                }
            }
            catch (Exception ex)
            {
                Log.Error("update check", ex);
                if (manual) UpdateStatus = "Impossible de joindre GitHub. Réessaie plus tard.";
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
            if (!Dialogs.Confirm(Window, "Installer la mise à jour", "Installer Deck " + release.Version + "\u00a0? Deck redémarre juste après. Tes réglages et tes comptes ne changent pas.", "Installer", false)) return;
            updating = true;
            SetUpdateStatus("Téléchargement de la version " + release.Version + "…");
            try
            {
                await Task.Run(delegate { Updater.Install(release, ExePath, Path.Combine(DataDir, "update")); });
                Exit();
            }
            catch (Exception ex)
            {
                Log.Error("update install", ex);
                updating = false;
                SetUpdateStatus("La mise à jour a échoué\u00a0: " + ex.Message);
            }
        }

        // ---------- window ----------

        // pageId: the page to open, or null to keep the current one.
        public void ShowWindow(string pageId)
        {
            if (!Window.Visible) Window.Show();
            if (Window.WindowState == FormWindowState.Minimized) Window.WindowState = FormWindowState.Normal;
            if (pageId != null) Window.ShowPage(pageId);
            Window.Activate();
            Window.BringToFront();
        }

        public void WindowHidden()
        {
            if (tray == null || Cfg.GetBool("app.TrayHintShown", false)) return;
            Cfg.Set("app.TrayHintShown", true);
            Notify("Deck tourne toujours", "Il reste dans la zone de notification. Clic droit sur l'icône pour quitter.", false, null);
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
            menu.Item("\uE8A7", "Ouvrir Deck", delegate { ShowWindow(null); });
            menu.Item("\uE713", "Paramètres", delegate { ShowWindow(MainWindow.SettingsId); });
            menu.Item("\uE7E8", "Quitter", Exit);
            return new TrayPopup(menu);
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
            StopModules();
            Window.AllowClose = true;
            Window.Close();
            ExitThread();
        }
    }
}
