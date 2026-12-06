// Deck - entry point.
// Command line:
//   --startup             start hidden in the tray (what the "start with Windows" entry passes)
//   --install             install without asking: no desktop shortcut, no start with Windows, not started
//   --uninstall [--quiet] remove the installed program; --quiet asks nothing and keeps settings and accounts
//   --update              install the latest release if it is newer than this copy, then start it
//   --snapshot <folder>   save a picture of every page into <folder> and exit (self check)
//       with --scale 1.75 (draw as on a 175% screen), --lang en (in English), --size 1920x1040 (window size)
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

        // Sets the interface language ("fr" or "en"), and with it how dates and numbers are written.
        static void UseLanguage(string code)
        {
            L.Code = code == "en" ? "en" : "fr";
            CultureInfo culture = L.Culture();
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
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
                else if (args[i] == "--scale" && i + 1 < args.Length) float.TryParse(args[++i], NumberStyles.Float, CultureInfo.InvariantCulture, out options.Scale);
                else if (args[i] == "--lang" && i + 1 < args.Length) options.Language = args[++i];
                else if (args[i] == "--screens") options.ScreenTest = true;
                else if (args[i] == "--place") options.PlaceTest = true;
                else if (args[i] == "--size" && i + 1 < args.Length)
                {
                    string[] wh = args[++i].Split('x');
                    int w, h;
                    if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h)) Snapshot.WindowSize = new System.Drawing.Size(w, h);
                }
                else if (args[i] == "--install") install = true;
                else if (args[i] == "--uninstall") uninstall = true;
                else if (args[i] == "--quiet") quiet = true;
                else if (args[i] == "--update") update = true;
                else if (args[i] == UpdatedArgument) updated = true;
            }
            bool snapshot = options.SnapshotDir != null;

            Native.UsePerScreenScaling();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string exe = Application.ExecutablePath, exeDir = Path.GetDirectoryName(exe);
            bool installed = Install.IsInstalledCopy(exe);

            // Installing and uninstalling: no tray icon, no modules, just the question.
            if (install || uninstall || (!snapshot && !update && !installed && !Install.IsPortable(exeDir)))
            {
                Log.Dir = Path.GetTempPath();
                UseLanguage(L.OfWindows());
                Theme.Init();
                Theme.Apply("system", Theme.DefaultAccent);
                if (uninstall) Install.Uninstall(quiet);
                else if (install) Install.Run(exe, false, false, null);
                else Install.Offer(exe);
                return;
            }

            string dataDir = snapshot ? Path.Combine(options.SnapshotDir, "data") : installed ? Install.DataFolder : PortableData(exeDir);
            Directory.CreateDirectory(dataDir);
            Log.Dir = dataDir;

            // The language chosen in Settings. A copy that has never run takes Windows' language;
            // settings from before the choice existed are from the French-only versions.
            string settings = Path.Combine(dataDir, "settings.ini");
            if (snapshot) UseLanguage(options.Language ?? "fr");
            else UseLanguage(File.Exists(settings) ? new Config(settings).Get("app.Language", "fr") : L.OfWindows());

            if (update)
            {
                try
                {
                    if (Install.IsSourceFolder(exeDir)) throw new InvalidOperationException("this copy sits in its source folder: build it instead");
                    Release latest = Updater.Latest();
                    if (!Updater.IsNewer(latest.Version, Info.Version)) Log.Note("update: already on the latest version (" + latest.Version + ")");
                    else
                    {
                        Updater.Install(latest, exe, Path.Combine(dataDir, "update"), null);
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
