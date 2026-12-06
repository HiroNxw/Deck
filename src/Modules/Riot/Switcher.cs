// Deck / Riot - one account switch: close any running Riot game and the Riot Client, forget the
// client's remembered sign-in, start the client (told to open a game after sign-in when one is
// chosen), fill in the sign-in form and press sign in. Runs on a background thread.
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

    static class Switcher
    {
        const int SignInTimeoutMs = 120000;   // how long the client gets to show its sign-in screen (it may update itself first)
        const int GameGraceMs = 8000;         // how long a game gets to close normally before it is ended
        const int ResultWaitMs = 12000;       // how long the client gets to leave its sign-in screen after the button is pressed

        // Riot games running now: processes inside an installed game's folder, plus known game
        // executables wherever they run. Never the Riot Client or Vanguard. Keyed by game name.
        static Dictionary<string, List<RunningProcess>> RunningGames()
        {
            List<RiotGame> games = RiotInstall.InstalledGames();
            Dictionary<string, List<RunningProcess>> running = new Dictionary<string, List<RunningProcess>>();
            foreach (RunningProcess p in Processes.All())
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
            return string.Join(", ", names.GetRange(0, names.Count - 1).ToArray()) + " et " + names[names.Count - 1];
        }

        // The Riot games running now, as a phrase ("VALORANT and League of Legends"), or "" when none.
        public static string RunningGameNames()
        {
            Dictionary<string, List<RunningProcess>> games = RunningGames();
            Release(games);
            return Names(games);
        }

        // Switches to the saved account nickname. launchId is a game's id ("valorant.live") for the
        // client to open once signed in, or "" for the client alone. progress is told what is
        // happening, one short line per step. Returns a note for the user when the client is still
        // on its sign-in screen afterwards, else null. Throws SwitchException when it can't be done.
        public static string Run(AccountStore store, string nickname, string launchId, Action<string> progress)
        {
            const string gone = "Ce compte n'est plus enregistré.";
            string username = store.Username(nickname);
            if (username == null) throw new SwitchException(gone);

            SignInForm form = OpenSignInScreen(launchId, progress);

            // Never fill anything in while a game runs, even if something started one in the meantime.
            string started = RunningGameNames();
            if (started.Length > 0) throw new SwitchException(started + " est en cours d'exécution, rien n'a été rempli.");
            string password = store.Password(nickname);
            if (password == null) throw new SwitchException(gone);
            progress("Remplissage de l'écran de connexion…");
            SignIn.FillAndSubmit(form, username, password);

            progress("En attente de la connexion du Riot Client…");
            return LeftSignInScreen(form.Window)
                ? null
                : "Le Riot Client est toujours sur son écran de connexion. Regarde-le : captcha, code, ou mot de passe enregistré incorrect.";
        }

        // Closes the games and the client, forgets the client's remembered sign-in, starts the
        // client again and returns its sign-in form once it has stopped changing.
        public static SignInForm OpenSignInScreen(string launchId, Action<string> progress)
        {
            string exe = RiotInstall.ClientPath();
            if (exe == null) throw new SwitchException("Riot Client introuvable. Est-il installé ?");
            string folder = Path.GetDirectoryName(exe);

            Dictionary<string, List<RunningProcess>> games = RunningGames();
            try
            {
                List<RunningProcess> all = new List<RunningProcess>();
                foreach (List<RunningProcess> list in games.Values) all.AddRange(list);
                if (all.Count > 0) progress("Fermeture de " + Names(games) + "…");
                if (!Processes.Close(all, GameGraceMs)) throw new SwitchException(Names(games) + " ne s'est pas fermé, le compte n'a donc pas été changé.");
            }
            finally { Release(games); }

            // The client keeps no unsaved work, and closing its window only hides it in the tray, so it is ended directly.
            progress("Redémarrage du Riot Client…");
            List<RunningProcess> client = Processes.Find(RiotInstall.ClientExes, folder);
            try
            {
                if (!Processes.Close(client, 0)) throw new SwitchException("Le Riot Client ne s'est pas fermé, le compte n'a donc pas été changé.");
            }
            finally { Processes.DisposeAll(client); }

            // Without this, a client that remembers a sign-in goes straight back to the old account.
            RiotSession.Forget();

            try
            {
                ProcessStartInfo start = new ProcessStartInfo(exe);
                start.WorkingDirectory = folder;
                start.UseShellExecute = false;
                start.Arguments = RiotInstall.LaunchArguments(launchId) ?? "";
                using (Process.Start(start)) { }
            }
            catch (Exception ex) { throw new SwitchException("Impossible de lancer le Riot Client (" + ex.Message + ")."); }

            progress("En attente de l'écran de connexion Riot…");
            bool sawWindow;
            SignInForm form = SignIn.WaitForForm(delegate { return ClientWindows(folder); }, SignInTimeoutMs, out sawWindow);
            if (form == null)
            {
                throw new SwitchException(sawWindow
                    ? "Le Riot Client n'a pas affiché son écran de connexion. S'il s'est connecté tout seul, déconnecte-toi dans le client puis réessaie."
                    : "Le Riot Client ne s'est pas ouvert en 2 minutes.");
            }
            form = SignIn.Settle(form);
            if (form == null) throw new SwitchException("L'écran de connexion Riot s'est fermé avant d'être rempli.");
            return form;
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
