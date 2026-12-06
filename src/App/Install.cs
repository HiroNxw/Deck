// Deck - installing and uninstalling. Deck.exe is its own installer: started from anywhere else
// (a Downloads folder, say) it offers to install itself for the current Windows user, with no
// administrator rights:
//   program    %LocalAppData%\Programs\Deck\Deck.exe
//   data       %LocalAppData%\Deck                     (settings, logs)
//   shortcut   Start menu, optionally the desktop
//   and an entry in Windows' list of installed apps, whose Uninstall runs "Deck.exe --uninstall".
//
// A copy with a "data" folder next to it, or sitting in its source folder (next to build.ps1),
// is left alone and runs where it is.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Deck
{
    static class Install
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Deck";

        static string LocalAppData { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }

        public static string Folder { get { return Path.Combine(LocalAppData, @"Programs\Deck"); } }
        public static string Exe { get { return Path.Combine(Folder, "Deck.exe"); } }
        public static string DataFolder { get { return Path.Combine(LocalAppData, "Deck"); } }

        static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Deck.lnk"); } }
        static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Deck.lnk"); } }

        public static bool IsInstalledCopy(string exe)
        {
            return string.Equals(Path.GetFullPath(exe), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase);
        }

        // The folder Deck is built in. That copy is updated by building, not from GitHub.
        public static bool IsSourceFolder(string exeDir) { return File.Exists(Path.Combine(exeDir, "build.ps1")); }

        // A copy that runs where it is, without installing.
        public static bool IsPortable(string exeDir) { return Directory.Exists(Path.Combine(exeDir, "data")) || IsSourceFolder(exeDir); }

        // The version of the installed copy, or null when Deck isn't installed.
        public static string InstalledVersion()
        {
            try { return File.Exists(Exe) ? FileVersionInfo.GetVersionInfo(Exe).ProductVersion : null; }
            catch { return null; }
        }

        // Shows the installer window. It installs when confirmed, and the installed copy is
        // started when the user chooses to at the end.
        public static void Offer(string self)
        {
            using (InstallDialog dialog = new InstallDialog(self))
            {
                if (dialog.ShowOver(null) != DialogResult.OK) return;
                try { Process.Start(Exe); }
                catch (Exception ex) { Log.Error("install start", ex); }
            }
        }

        // Copies self into place (replacing an older installed copy) and registers it with
        // Windows. progress is told how far it is (0 to 1) and what it is doing (may be null).
        public static void Run(string self, bool startWithWindows, bool desktopShortcut, Action<float, string> progress)
        {
            if (progress == null) progress = delegate { };
            progress(0.1f, L.T("Préparation…"));
            Directory.CreateDirectory(Folder);
            StopCopiesOf(Exe);
            progress(0.35f, L.T("Copie du programme…"));
            Copy(self, Exe);
            // A downloaded file is marked "from the internet"; the mark would make Windows ask
            // about the installed copy again at every start.
            Native.DeleteFileW(Exe + ":Zone.Identifier");
            progress(0.65f, L.T("Création des raccourcis…"));
            Shortcut(StartMenuLink, Exe);
            if (desktopShortcut) Shortcut(DesktopLink, Exe);
            progress(0.85f, L.T("Enregistrement dans Windows…"));
            Register();
            if (startWithWindows) Startup.Enable(Exe);
            progress(1f, "");
        }

        // The entry in Windows' Settings > Apps > Installed apps. Written again at every start of
        // the installed copy, so the version shown there follows updates.
        public static void Register()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
                {
                    k.SetValue("DisplayName", "Deck");
                    k.SetValue("DisplayVersion", Info.Version);
                    k.SetValue("DisplayIcon", Exe);
                    k.SetValue("InstallLocation", Folder);
                    k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                    k.SetValue("QuietUninstallString", "\"" + Exe + "\" --uninstall --quiet");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { Log.Error("register", ex); }
        }

        // Removes the installed program. quiet: no question, and settings, logs and saved accounts stay.
        public static void Uninstall(bool quiet)
        {
            bool everything = false;
            if (!quiet)
            {
                using (UninstallDialog dialog = new UninstallDialog())
                {
                    if (dialog.ShowOver(null) != DialogResult.OK) return;
                    everything = dialog.RemoveData;
                }
            }
            StopCopiesOf(Exe);
            Startup.Disable(Exe);
            try { File.Delete(StartMenuLink); } catch { }
            try { File.Delete(DesktopLink); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            if (everything)
            {
                try { Directory.Delete(DataFolder, true); } catch { }
                try
                {
                    AccountStore accounts = new AccountStore(RiotModule.CredentialPrefix);
                    foreach (Account a in accounts.List()) accounts.Delete(a.Nickname);
                }
                catch { }
            }
            // A running exe can't delete its own folder, so a hidden command does it a moment later.
            try
            {
                ProcessStartInfo remove = new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Folder + "\"");
                remove.CreateNoWindow = true;
                remove.UseShellExecute = false;
                using (Process.Start(remove)) { }
            }
            catch { }
        }

        // Ends every running Deck started from exe, except this process.
        static void StopCopiesOf(string exe)
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in Process.GetProcessesByName("Deck"))
            {
                try
                {
                    if (p.Id != me && string.Equals(p.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase))
                    {
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        // A file that was just in use can stay locked for a moment, so the copy is retried.
        static void Copy(string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { File.Copy(from, to, true); return; }
                catch (IOException)
                {
                    if (attempt >= 10) throw;
                    Thread.Sleep(300);
                }
            }
        }

        // Writes a .lnk through Windows' own scripting object, so no extra library is needed.
        static void Shortcut(string link, string target)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                Type t = shortcut.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(target) });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch (Exception ex) { Log.Error("shortcut", ex); }
        }
    }

    // The installer window: the question with its two options, then a progress bar while it
    // installs, then "installed" with a button to start Deck.
    class InstallDialog : DialogForm
    {
        readonly string self;
        readonly Switch startup = new Switch(true), desktop = new Switch(false);
        readonly List<Control> question = new List<Control>();
        readonly Bar bar;
        readonly Txt step;
        readonly Para intro, outcome;
        readonly Btn launch, close;
        readonly System.Windows.Forms.Timer glide = new System.Windows.Forms.Timer();
        float target;          // how far the installation really is
        bool working, done;
        string failure;

        // What installs. The self check swaps in a stand-in so the window can be exercised
        // without installing anything.
        internal Action<bool, bool, Action<float, string>> Work;

        public InstallDialog(string self) : base(Install.InstalledVersion() == null ? L.T("Installer Deck") : L.T("Mettre à jour Deck"))
        {
            this.self = self;
            Work = delegate(bool atStartup, bool onDesktop, Action<float, string> report) { Install.Run(this.self, atStartup, onDesktop, report); };
            int m = Theme.Px(22), width = Theme.Px(460), inner = width - 2 * m;
            string installed = Install.InstalledVersion();
            string text = installed == null
                ? "Deck " + Info.Version + L.T(" va s'installer pour ton compte Windows, sans droits administrateur. Il apparaîtra dans le menu Démarrer et dans la liste des applications installées.")
                : "Deck " + installed + L.T(" est déjà installé. Le remplacer par la version ") + Info.Version + L.T("\u00a0? Tes réglages et tes comptes ne changent pas.");
            intro = Paragraph(text, m, m, inner, Tone.Normal);
            int top = intro.Bottom + Theme.Px(18), y = top;
            y = Option(L.T("Lancer Deck à l'ouverture de session Windows"), startup, m, y, width);
            y = Option(L.T("Ajouter un raccourci sur le Bureau"), desktop, m, y, width);
            y += Theme.Px(10);

            Btn install = new Btn(installed == null ? L.T("Installer") : L.T("Mettre à jour"), BtnKind.Primary);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
            install.Width = Math.Max(install.PreferredWidth(), Theme.Px(100));
            cancel.Width = Theme.Px(92);
            install.Location = new Point(width - m - install.Width, y);
            cancel.Location = new Point(install.Left - Theme.Px(8) - cancel.Width, y);
            install.Click += delegate { Begin(); };
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(install); Controls.Add(cancel);
            question.Add(install); question.Add(cancel);
            AcceptButton = install;
            CancelButton = cancel;

            // The progress view takes the place of the options and the buttons.
            step = new Txt(" ", Theme.Body, Tone.Dim);
            step.Location = new Point(m, top + Theme.Px(6));
            step.Width = inner;
            bar = new Bar(inner);
            bar.Location = new Point(m, step.Bottom + Theme.Px(10));
            outcome = Paragraph("", m, top, inner, Tone.Normal);
            launch = new Btn(L.T("Lancer Deck"), BtnKind.Primary);
            close = new Btn(L.T("Fermer"), BtnKind.Outline);
            launch.Width = Math.Max(launch.PreferredWidth(), Theme.Px(110));
            close.Width = Theme.Px(92);
            launch.Location = new Point(width - m - launch.Width, y);
            close.Location = new Point(launch.Left - Theme.Px(8) - close.Width, y);
            launch.DialogResult = DialogResult.OK;
            close.DialogResult = DialogResult.Cancel;
            foreach (Control c in new Control[] { step, bar, outcome, launch, close })
            {
                c.Visible = false;
                Controls.Add(c);
            }
            ClientSize = new Size(width, y + install.Height + m);

            // The steps take a fraction of a second, so the bar glides to where the installation
            // is instead of jumping, and the result shows once it has caught up.
            glide.Interval = 15;
            glide.Tick += delegate { Glide(); };
        }

        int Option(string label, Switch sw, int x, int y, int width)
        {
            Txt text = new Txt(label, Theme.Body, Tone.Normal);
            text.Location = new Point(x, y + (sw.Height - text.Height) / 2);
            sw.Location = new Point(width - x - sw.Width, y);
            Controls.Add(text); Controls.Add(sw);
            question.Add(text); question.Add(sw);
            return y + sw.Height + Theme.Px(14);
        }

        void ShowProgressView()
        {
            foreach (Control c in question) c.Visible = false;
            intro.Set("Deck " + Info.Version);   // the question has been answered
            step.Location = new Point(step.Left, intro.Bottom + Theme.Px(14));
            bar.Location = new Point(bar.Left, step.Bottom + Theme.Px(10));
            outcome.Location = new Point(outcome.Left, intro.Bottom + Theme.Px(14));
            step.Visible = true;
            bar.Visible = true;
            AcceptButton = null;
            CancelButton = null;
        }

        void Begin()
        {
            if (working || done) return;
            working = true;
            ShowProgressView();
            bool atStartup = startup.Checked, onDesktop = desktop.Checked;
            glide.Start();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string problem = null;
                try
                {
                    Work(atStartup, onDesktop, delegate(float fraction, string what)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { target = fraction; if (what.Length > 0) step.Set(what, Tone.Dim); }); } catch { }
                    });
                }
                catch (Exception ex)
                {
                    Log.Error("install", ex);
                    problem = ex.Message;
                }
                try { BeginInvoke((MethodInvoker)delegate { failure = problem; working = false; if (problem == null) target = 1f; }); } catch { }
            });
        }

        void Glide()
        {
            if (bar.Value < target) bar.Value = Math.Min(target, bar.Value + 0.025f);
            if (working || (failure == null && bar.Value < 1f)) return;
            glide.Stop();
            Finish();
        }

        void Finish()
        {
            done = true;
            step.Visible = false;
            bar.Visible = false;
            outcome.Tone = failure == null ? Tone.Normal : Tone.Error;
            outcome.Set(failure == null ? L.T("Deck est installé. Tu le retrouves dans le menu Démarrer.") : L.T("Installation impossible\u00a0: ") + failure);
            outcome.Visible = true;
            close.Visible = true;
            launch.Visible = failure == null;
            AcceptButton = failure == null ? launch : close;
            CancelButton = close;
        }

        // For the self check: runs the window from the click to the end with a stand-in for the
        // installation, and says what the window showed.
        internal string TestRun(bool fail)
        {
            int reports = 0;
            Work = delegate(bool atStartup, bool onDesktop, Action<float, string> report)
            {
                foreach (float f in new float[] { 0.1f, 0.35f, 0.65f, 0.85f })
                {
                    report(f, "step");
                    reports++;
                    System.Threading.Thread.Sleep(40);
                }
                if (fail) throw new InvalidOperationException("stand-in failure");
                report(1f, "");
            };
            Begin();
            bool barShown = bar.Visible, closeBlocked = working;
            DateTime until = DateTime.Now.AddSeconds(8);
            while (!done && DateTime.Now < until)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            return (fail ? "a failing install: " : "an install: ") + (done ? "finished" : "NEVER FINISHED") + ", bar shown " + barShown + ", closing blocked meanwhile " + closeBlocked
                + ", bar reached " + Math.Round(bar.Value * 100) + "%, start button " + (launch.Visible ? "shown" : "hidden") + ", message: " + outcome.Text;
        }

        // For the self check: the window as it looks part-way through.
        internal void PreviewProgress()
        {
            ShowProgressView();
            step.Set(L.T("Copie du programme…"), Tone.Dim);
            bar.Value = 0.45f;
        }

        // For the self check: the window as it looks at the end.
        internal void PreviewDone()
        {
            ShowProgressView();
            Finish();
        }

        // Closing the window half-way would leave a half-installed program.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (working) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) glide.Dispose();
            base.Dispose(disposing);
        }
    }

    // "Uninstall Deck?" with the choice to remove settings, logs and saved accounts too.
    class UninstallDialog : DialogForm
    {
        readonly Switch data = new Switch(false);

        public bool RemoveData { get { return data.Checked; } }

        public UninstallDialog() : base(L.T("Désinstaller Deck"))
        {
            int m = Theme.Px(22), width = Theme.Px(460), inner = width - 2 * m;
            Para intro = Paragraph(L.T("Désinstaller Deck de ce PC ? Le programme, ses raccourcis et son lancement au démarrage seront supprimés."), m, m, inner, Tone.Normal);
            int y = intro.Bottom + Theme.Px(18);
            Txt label = new Txt(L.T("Supprimer aussi mes réglages, journaux et comptes Riot"), Theme.Body, Tone.Normal);
            label.Location = new Point(m, y + (data.Height - label.Height) / 2);
            data.Location = new Point(width - m - data.Width, y);
            Controls.Add(label); Controls.Add(data);
            y += data.Height + Theme.Px(24);

            Btn remove = new Btn(L.T("Désinstaller"), BtnKind.Destructive);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
            remove.Width = Math.Max(remove.PreferredWidth(), Theme.Px(100));
            cancel.Width = Theme.Px(92);
            remove.Location = new Point(width - m - remove.Width, y);
            cancel.Location = new Point(remove.Left - Theme.Px(8) - cancel.Width, y);
            remove.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(remove); Controls.Add(cancel);
            AcceptButton = cancel;
            CancelButton = cancel;
            ClientSize = new Size(width, y + remove.Height + m);
        }
    }
}
