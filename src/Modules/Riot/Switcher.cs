// Deck / Riot - one account switch: close any running Riot game and the Riot Client, then either
//   with a password: forget the client's remembered sign-in, start the client (told to open a
//     game after sign-in when one is chosen), fill in the sign-in form and press sign in; or
//   with a saved session: put that account's remembered sign-in back and start the client,
//     which then signs itself in (see SavedSessions.cs).
// Runs on a background thread.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Deck
{
    // A switch that didn't complete. Message is written for the user.
    class SwitchException : Exception
    {
        public SwitchException(string message) : base(message) { }
    }

    // The saved-session side of one switch. Filled in by RiotModule on the UI thread.
    class SessionPlan
    {
        public string File;          // the target account's saved session, or null when it has none
        public string RefreshFile;   // the saved session of the account the client is signed in to now, to bring up to date first; or null
        public Func<byte[], byte[]> Seal, Open;   // the code lock's extra encryption (Seal is null when the lock is off)
        public bool UsedSession;     // set by Run: the client signed itself in from the saved session
    }

    static class Switcher
    {
        const int SessionWaitMs = 20000;      // with a saved session: no sign-in form this long after the client's window appeared means it signed itself in
        const int SignInTimeoutMs = 120000;   // how long the client gets to show its sign-in screen (it may update itself first)
        const int GameGraceMs = 8000;         // how long a game gets to close normally before it is ended
        const int ResultWaitMs = 12000;       // how long the client gets to leave its sign-in screen after the button is pressed

        // Riot games running now: processes inside an installed game's folder, plus known game
        // executables wherever they run. Never the Riot Client or Vanguard. Keyed by game name.
        static Dictionary<string, List<RunningProcess>> RunningGames()
        {
            List<RiotGame> games = RiotInstall.InstalledGames();
            Dictionary<string, List<RunningProcess>> running = new Dictionary<string, List<RunningProcess>>();

            // The executable names to look for: the known ones, and every exe found in an installed
            // Riot game's folder. Processes with any other name are not opened at all.
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < RiotInstall.KnownGameExes.GetLength(0); i++) names.Add(RiotInstall.KnownGameExes[i, 0]);
            foreach (RiotGame g in games)
            {
                try
                {
                    foreach (string exe in System.IO.Directory.EnumerateFiles(g.Folder, "*.exe", System.IO.SearchOption.AllDirectories)) names.Add(System.IO.Path.GetFileName(exe));
                }
                catch { }
            }
            foreach (string client in RiotInstall.ClientExes) names.Remove(client);

            foreach (RunningProcess p in Processes.Named(names))
            {
                string name = null;
                foreach (RiotGame g in games)
                {
                    if (p.IsInside(g.Folder)) { name = g.Name; break; }
                }
                for (int i = 0; name == null && i < RiotInstall.KnownGameExes.GetLength(0); i++)
                {
                    if (p.Is(RiotInstall.KnownGameExes[i, 0])) name = RiotInstall.KnownGameExes[i, 1];
                }
                if (name == null) { p.Dispose(); continue; }
                if (!running.ContainsKey(name)) running[name] = new List<RunningProcess>();
                running[name].Add(p);
            }
            return running;
        }

        static void Release(Dictionary<string, List<RunningProcess>> games)
        {
            foreach (List<RunningProcess> list in games.Values) Processes.DisposeAll(list);
        }

        // "VALORANT", "VALORANT et League of Legends", "A, B et C".
        static string Names(Dictionary<string, List<RunningProcess>> games)
        {
            List<string> names = new List<string>(games.Keys);
            if (names.Count <= 1) return names.Count == 0 ? "" : names[0];
            return string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + L.T(" et ") + names[names.Count - 1];
        }

        // The Riot games running now, as a phrase ("VALORANT and League of Legends"), or "" when none.
        public static string RunningGameNames()
        {
            Dictionary<string, List<RunningProcess>> games = RunningGames();
            Release(games);
            return Names(games);
        }

        // Switches to the saved account nickname. launchId is a game's id ("valorant.live") for the
        // client to open once signed in, or "" for the client alone. plan says whether the account
        // has a saved session to use. progress is told what is happening, one short line per step.
        // Returns a note for the user when there is something to tell (the client is still on its
        // sign-in screen, the saved session had expired), else null. Throws SwitchException when it
        // can't be done.
        public static string Run(AccountStore store, string nickname, string launchId, SessionPlan plan, Action<string> progress)
        {
            string gone = L.T("Ce compte n'est plus enregistré.");
            string username = store.Username(nickname);
            if (username == null) throw new SwitchException(gone);
            bool hasPassword = store.HasPassword(nickname);
            bool useSession = plan.File != null && SavedSessions.Exists(plan.File);
            if (!useSession && !hasPassword) throw new SwitchException(L.T("Ce compte n'a ni mot de passe ni connexion enregistrée. Modifie-le pour en ajouter."));

            string exe, folder;
            CloseRiot(progress, out exe, out folder);

            // The client refreshes its remembered sign-in while it runs, so the copy kept for the
            // account it was signed in to is brought up to date before anything is replaced.
            if (plan.RefreshFile != null && SavedSessions.Exists(plan.RefreshFile) && SavedSessions.ClientHasSession())
            {
                try { SavedSessions.Capture(plan.RefreshFile, plan.Seal); }
                catch (Exception ex) { Log.Error("riot session refresh", ex); }
            }

            if (useSession)
            {
                progress(L.T("Restauration de la connexion enregistrée…"));
                try { SavedSessions.Restore(plan.File, plan.Open); }
                catch (Exception ex)
                {
                    Log.Error("riot session restore", ex);
                    if (!hasPassword) throw new SwitchException(L.T("La connexion enregistrée de ce compte est illisible. Connecte-toi dans le Riot Client en cochant «\u00a0Rester connecté\u00a0», puis enregistre-la de nouveau."));
                    useSession = false;
                }
            }
            // Without this, a client that remembers a sign-in goes straight back to the old account.
            if (!useSession) RiotSession.Forget();

            StartClient(exe, folder, launchId);

            string note = null;
            SignInForm form;
            if (useSession)
            {
                progress(L.T("En attente du Riot Client…"));
                form = WaitForSessionSignIn(folder);
                if (form == null)
                {
                    plan.UsedSession = true;
                    return null;
                }
                // The sign-in screen came up: the saved session is no longer accepted.
                if (!hasPassword) throw new SwitchException(L.T("La connexion enregistrée n'est plus valable. Connecte-toi dans le Riot Client en cochant «\u00a0Rester connecté\u00a0», puis enregistre-la de nouveau (crayon du compte)."));
                note = L.T("La connexion enregistrée avait expiré\u00a0: le mot de passe a été utilisé. Enregistre-la de nouveau si tu veux t'en resservir.");
            }
            else
            {
                progress(L.T("En attente de l'écran de connexion Riot…"));
                bool sawWindow;
                form = SignIn.WaitForForm(delegate { return ClientWindows(folder); }, SignInTimeoutMs, out sawWindow);
                if (form == null)
                {
                    throw new SwitchException(sawWindow
                        ? L.T("Le Riot Client n'a pas affiché son écran de connexion. S'il s'est connecté tout seul, déconnecte-toi dans le client puis réessaie.")
                        : L.T("Le Riot Client ne s'est pas ouvert en 2 minutes."));
                }
            }
            // The form once the page has stopped changing.
            form = SignIn.Settle(form);
            if (form == null) throw new SwitchException(L.T("L'écran de connexion Riot s'est fermé avant d'être rempli."));

            // Never fill anything in while a game runs, even if something started one in the meantime.
            string started = RunningGameNames();
            if (started.Length > 0) throw new SwitchException(started + L.T(" est en cours d'exécution, rien n'a été rempli."));
            string password;
            try { password = store.Password(nickname); }
            catch (InvalidOperationException ex) { throw new SwitchException(ex.Message); }   // the code lock is closed, or the stored password is damaged
            if (password == null) throw new SwitchException(gone);
            progress(L.T("Remplissage de l'écran de connexion…"));
            SignIn.FillAndSubmit(form, username, password);

            progress(L.T("En attente de la connexion du Riot Client…"));
            return LeftSignInScreen(form.Window)
                ? note
                : L.T("Le Riot Client est toujours sur son écran de connexion. Regarde-le\u00a0: captcha, code, ou mot de passe enregistré incorrect.");
        }

        // Closes the Riot games that are running and the Riot Client. exe and folder: where the
        // client is installed.
        static void CloseRiot(Action<string> progress, out string exe, out string folder)
        {
            exe = RiotInstall.ClientPath();
            if (exe == null) throw new SwitchException(L.T("Riot Client introuvable. Est-il installé\u00a0?"));
            folder = Path.GetDirectoryName(exe);

            Dictionary<string, List<RunningProcess>> games = RunningGames();
            try
            {
                List<RunningProcess> all = new List<RunningProcess>();
                foreach (List<RunningProcess> list in games.Values) all.AddRange(list);
                if (all.Count > 0) progress(L.T("Fermeture de ") + Names(games) + "…");
                if (!Processes.Close(all, GameGraceMs)) throw new SwitchException(Names(games) + L.T(" ne s'est pas fermé, le compte n'a donc pas été changé."));
            }
            finally { Release(games); }

            // The client keeps no unsaved work, and closing its window only hides it in the tray, so it is ended directly.
            progress(L.T("Redémarrage du Riot Client…"));
            List<RunningProcess> client = Processes.Find(RiotInstall.ClientExes, folder);
            try
            {
                if (!Processes.Close(client, 0)) throw new SwitchException(L.T("Le Riot Client ne s'est pas fermé, le compte n'a donc pas été changé."));
            }
            finally { Processes.DisposeAll(client); }
        }

        static void StartClient(string exe, string folder, string launchId)
        {
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(exe);
                start.WorkingDirectory = folder;
                start.UseShellExecute = false;
                start.Arguments = RiotInstall.LaunchArguments(launchId) ?? "";
                using (Process.Start(start)) { }
            }
            catch (Exception ex) { throw new SwitchException(L.T("Impossible de lancer le Riot Client (") + ex.Message + ")."); }
        }

        // After a saved session was put back and the client started: waits to see which way it
        // goes. Returns the sign-in form when the client shows it (the session wasn't accepted),
        // or null when a client window has been up for SessionWaitMs without one (it signed
        // itself in). Throws when no client window appears at all.
        static SignInForm WaitForSessionSignIn(string folder)
        {
            DateTime opened = DateTime.MinValue, deadline = DateTime.UtcNow.AddMilliseconds(SignInTimeoutMs);
            while (true)
            {
                List<IntPtr> windows = ClientWindows(folder);
                foreach (IntPtr w in windows)
                {
                    SignInForm form = SignIn.Find(w);
                    if (form != null) return form;
                }
                DateTime now = DateTime.UtcNow;
                if (windows.Count > 0 && opened == DateTime.MinValue) opened = now;
                if (opened != DateTime.MinValue && (now - opened).TotalMilliseconds >= SessionWaitMs) return null;
                if (opened == DateTime.MinValue && now >= deadline) throw new SwitchException(L.T("Le Riot Client ne s'est pas ouvert en 2 minutes."));
                Thread.Sleep(400);
            }
        }

        static List<IntPtr> ClientWindows(string folder)
        {
            List<RunningProcess> ui = Processes.Find(RiotInstall.ClientUiExes, folder);
            List<IntPtr> windows = Processes.WindowsOf(ui);
            Processes.DisposeAll(ui);
            return windows;
        }

        // True once the sign-in form has gone from the window (the client moved on), false when it
        // is still there after ResultWaitMs.
        static bool LeftSignInScreen(IntPtr window)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(ResultWaitMs);
            int missing = 0;
            while (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(500);
                missing = SignIn.Find(window) == null ? missing + 1 : 0;
                if (missing >= 2) return true;
            }
            return false;
        }
    }
}
