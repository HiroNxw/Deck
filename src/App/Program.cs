// Deck - entry point.
// Command line:
//   --startup             start hidden in the tray (what the "start with Windows" entry passes)
//   --install             install without asking: no desktop shortcut, no start with Windows, not started
//   --uninstall [--quiet] remove the installed program; --quiet asks nothing and keeps settings and accounts
//   --update              install the latest release if it is newer than this copy, then start it
//   --snapshot <folder>   save a picture of every page into <folder> and exit (self check)
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Deck
{
    static class Program
    {
        public const string ShowSignalName = "Local\\DeckShow";

        // Passed to the new exe by an update, so it waits for the old one to exit.
        public const string UpdatedArgument = "--updated";

        // Where a copy that runs in place keeps its settings and logs: "data" next to the exe, or
        // %LocalAppData%\Deck when that folder can't be written.
        static string PortableData(string exeDir)
        {
            string beside = Path.Combine(exeDir, "data");
            try
            {
                Directory.CreateDirectory(beside);
                string probe = Path.Combine(beside, "write-test.tmp");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return beside;
            }
            catch { return Install.DataFolder; }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Options options = new Options();
            bool install = false, uninstall = false, quiet = false, update = false, updated = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == Startup.Argument) options.StartedByWindows = true;
                else if (args[i] == "--snapshot" && i + 1 < args.Length) options.SnapshotDir = Path.GetFullPath(args[++i]);
                else if (args[i] == "--install") install = true;
                else if (args[i] == "--uninstall") uninstall = true;
                else if (args[i] == "--quiet") quiet = true;
                else if (args[i] == "--update") update = true;
                else if (args[i] == UpdatedArgument) updated = true;
            }
            bool snapshot = options.SnapshotDir != null;

            // The interface is in French whatever language Windows is set to (dates, decimal commas).
            CultureInfo french = new CultureInfo("fr-FR");
            CultureInfo.DefaultThreadCurrentCulture = french;
            CultureInfo.DefaultThreadCurrentUICulture = french;
            Thread.CurrentThread.CurrentCulture = french;
            Thread.CurrentThread.CurrentUICulture = french;

            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string exe = Application.ExecutablePath, exeDir = Path.GetDirectoryName(exe);
            bool installed = Install.IsInstalledCopy(exe);

            // Installing and uninstalling: no tray icon, no modules, just the question.
            if (install || uninstall || (!snapshot && !update && !installed && !Install.IsPortable(exeDir)))
            {
                Log.Dir = Path.GetTempPath();
                Theme.Init();
                Theme.Apply("system", Theme.DefaultAccent);
                if (uninstall) Install.Uninstall(quiet);
                else if (install) Install.Run(exe, false, false);
                else Install.Offer(exe);
                return;
            }

            string dataDir = snapshot ? Path.Combine(options.SnapshotDir, "data") : installed ? Install.DataFolder : PortableData(exeDir);
            Directory.CreateDirectory(dataDir);
            Log.Dir = dataDir;

            if (update)
            {
                try
                {
                    if (Install.IsSourceFolder(exeDir)) throw new InvalidOperationException("this copy sits in its source folder: build it instead");
                    Release latest = Updater.Latest();
                    if (!Updater.IsNewer(latest.Version, Info.Version)) Log.Note("update: already on the latest version (" + latest.Version + ")");
                    else
                    {
                        Updater.Install(latest, exe, Path.Combine(dataDir, "update"));
                        Log.Note("update: installed " + latest.Version + " over " + Info.Version);
                    }
                }
                catch (Exception ex) { Log.Error("update", ex); }
                return;
            }

            // One copy at a time. A second launch asks the running copy to show its window.
            bool mine = true;
            Mutex mutex = snapshot ? null : new Mutex(true, "Local\\DeckApp", out mine);
            if (!mine && updated)
            {
                // Just started by an update: the previous version is still closing.
                try { mine = mutex.WaitOne(15000); } catch (AbandonedMutexException) { mine = true; }
            }
            if (!mine)
            {
                if (!options.StartedByWindows)
                {
                    try { EventWaitHandle.OpenExisting(ShowSignalName).Set(); } catch { }
                }
                return;
            }
            Updater.CleanUp(exe);

            // Nothing may take the app down silently: every unexpected error ends up in error.log.
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Log.Error("fatal", e.ExceptionObject as Exception); };
            TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs e) { Log.Error("task", e.Exception); e.SetObserved(); };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log.Error("ui", e.Exception); };

            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            try
            {
                Application.Run(new DeckApp(options, exe, dataDir));
            }
            catch (Exception ex)
            {
                Log.Error("startup", ex);
                throw;
            }
            GC.KeepAlive(mutex);
        }
    }
}
