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

        // Asks, installs when confirmed, and starts the installed copy.
        public static void Offer(string self)
        {
            using (InstallDialog dialog = new InstallDialog())
            {
                if (dialog.ShowOver(null) != DialogResult.OK) return;
                try
                {
                    Run(self, dialog.StartWithWindows, dialog.DesktopShortcut);
                    Process.Start(Exe);
                }
                catch (Exception ex)
                {
                    Log.Error("install", ex);
                    Dialogs.Info(null, L.T("Installation impossible"), ex.Message);
                }
            }
        }

        // Copies self into place (replacing an older installed copy) and registers it with Windows.
        public static void Run(string self, bool startWithWindows, bool desktopShortcut)
        {
            Directory.CreateDirectory(Folder);
            StopCopiesOf(Exe);
            Copy(self, Exe);
            // A downloaded file is marked "from the internet"; the mark would make Windows ask
            // about the installed copy again at every start.
            Native.DeleteFileW(Exe + ":Zone.Identifier");
            Shortcut(StartMenuLink, Exe);
            if (desktopShortcut) Shortcut(DesktopLink, Exe);
            Register();
            if (startWithWindows) Startup.Enable(Exe);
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

    // "Install Deck?" with its two options.
    class InstallDialog : DialogForm
    {
        readonly Switch startup = new Switch(true), desktop = new Switch(false);

        public bool StartWithWindows { get { return startup.Checked; } }
        public bool DesktopShortcut { get { return desktop.Checked; } }

        public InstallDialog() : base(Install.InstalledVersion() == null ? L.T("Installer Deck") : L.T("Mettre à jour Deck"))
        {
            int m = Theme.Px(22), width = Theme.Px(460), inner = width - 2 * m;
            string installed = Install.InstalledVersion();
            string text = installed == null
                ? "Deck " + Info.Version + L.T(" va s'installer pour ton compte Windows, sans droits administrateur. Il apparaîtra dans le menu Démarrer et dans la liste des applications installées.")
                : "Deck " + installed + L.T(" est déjà installé. Le remplacer par la version ") + Info.Version + L.T(" ? Tes réglages et tes comptes ne changent pas.");
            Para intro = Paragraph(text, m, m, inner, Tone.Normal);
            int y = intro.Bottom + Theme.Px(18);
            y = Option(L.T("Lancer Deck à l'ouverture de session Windows"), startup, m, y, width);
            y = Option(L.T("Ajouter un raccourci sur le Bureau"), desktop, m, y, width);
            y += Theme.Px(10);

            Btn install = new Btn(installed == null ? L.T("Installer") : L.T("Mettre à jour"), BtnKind.Primary);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
            install.Width = Math.Max(install.PreferredWidth(), Theme.Px(100));
            cancel.Width = Theme.Px(92);
            install.Location = new Point(width - m - install.Width, y);
            cancel.Location = new Point(install.Left - Theme.Px(8) - cancel.Width, y);
            install.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(install); Controls.Add(cancel);
            AcceptButton = install;
            CancelButton = cancel;
            ClientSize = new Size(width, y + install.Height + m);
        }

        int Option(string label, Switch sw, int x, int y, int width)
        {
            Txt text = new Txt(label, Theme.Body, Tone.Normal);
            text.Location = new Point(x, y + (sw.Height - text.Height) / 2);
            sw.Location = new Point(width - x - sw.Width, y);
            Controls.Add(text); Controls.Add(sw);
            return y + sw.Height + Theme.Px(14);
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
