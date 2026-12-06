// Deck / Riot - switch between saved Riot accounts in one click.
// Passwords are kept by Windows (Credential Manager) and only ever go into the Riot Client's own
// password box. This module makes no network connections.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Deck
{
    class RiotModule : IModule
    {
        DeckApp app;
        public readonly AccountStore Store;

        // What the page shows under the account list while switching or after a failure.
        public bool Busy;
        public string Status = "";
        public bool StatusIsError;
        public event Action Changed;

        // What every saved account's name in Windows Credential Manager starts with.
        public const string CredentialPrefix = "Deck:";

        // credentialPrefix: CredentialPrefix, or another one to keep test accounts apart.
        public RiotModule(string credentialPrefix) { Store = new AccountStore(credentialPrefix); }

        public string Id { get { return "riot"; } }
        public string Title { get { return "Comptes Riot"; } }
        public string Glyph { get { return ""; } }

        public void Start(DeckApp app) { this.app = app; }
        public void Stop() { }

        public Control CreatePage() { return new RiotPage(this, app); }

        // ---------- settings ("riot." keys) ----------

        public bool ShowUsernames { get { return app.Cfg.GetBool("riot.ShowUsernames", true); } set { app.Cfg.Set("riot.ShowUsernames", value); } }
        public bool AskBeforeClosing { get { return app.Cfg.GetBool("riot.AskBeforeClosing", false); } set { app.Cfg.Set("riot.AskBeforeClosing", value); } }

        // The nickname last switched to, marked in the list.
        public string LastAccount { get { return app.Cfg.Get("riot.LastAccount", ""); } set { app.Cfg.Set("riot.LastAccount", value); } }

        // The game the Riot Client opens after sign-in ("valorant.live"), or "" for none.
        public string Launch { get { return app.Cfg.Get("riot.Launch", ""); } set { app.Cfg.Set("riot.Launch", value); } }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle("Afficher les noms d'utilisateur dans la liste", ShowUsernames, delegate(bool on) { ShowUsernames = on; });
            settings.Toggle("Demander avant de fermer un jeu en cours", AskBeforeClosing, delegate(bool on) { AskBeforeClosing = on; });
            settings.Button("Vérifier que Deck voit l'écran de connexion Riot", "Vérifier", CheckSignInScreen);
        }

        async void CheckSignInScreen()
        {
            try
            {
                string report = await Task.Run(delegate { return SignIn.Describe(); });
                Dialogs.Info(app.Window, "Vérification de la connexion Riot", report);
            }
            catch (Exception ex) { Log.Error("riot check", ex); }
        }

        // The saved accounts: clicking one switches to it. The green dot is the account used last.
        public void AddTrayItems(TrayMenu menu)
        {
            List<Account> accounts = Store.List();
            if (accounts.Count == 0) return;
            menu.Label(Title);
            string last = LastAccount;
            bool usernames = ShowUsernames;
            foreach (Account a in accounts)
            {
                string nickname = a.Nickname;
                menu.DotItem(nickname == last ? Theme.Green : Theme.Faint, nickname, usernames ? a.Username : "", !Busy, delegate { SwitchTo(nickname); });
            }
        }

        // ---------- switching ----------

        void SetStatus(string text, bool error)
        {
            Status = text;
            StatusIsError = error;
            if (Changed != null) Changed();
        }

        // Signs the Riot Client in to the saved account nickname. Returns at once; each step and
        // any failure shows in Status (a failure also as a tray notification).
        public async void SwitchTo(string nickname)
        {
            if (Busy) return;
            Busy = true;
            SetStatus("Connexion à " + nickname + "…", false);
            try
            {
                if (AskBeforeClosing)
                {
                    string running = await Task.Run(delegate { return Switcher.RunningGameNames(); });
                    if (running.Length > 0 && !Dialogs.Confirm(app.Window, "Fermer le jeu ?", running + " est en cours d'exécution. Changer de compte le ferme.", "Fermer et changer", true))
                    {
                        Status = "";
                        return;
                    }
                }
                string launch = Launch;
                string note = await Task.Run(delegate { return Switcher.Run(Store, nickname, launch, ShowProgress); });
                LastAccount = nickname;
                Status = note ?? "";
            }
            catch (SwitchException ex) { Fail(ex.Message); }
            catch (Exception ex)
            {
                Log.Error("riot switch", ex);
                Fail("Une erreur s'est produite pendant le changement : " + ex.Message);
            }
            finally
            {
                Busy = false;
                if (Changed != null) Changed();
            }
        }

        // Called from the background thread doing the switch: shows the step it is on.
        void ShowProgress(string step)
        {
            try { app.Window.BeginInvoke((MethodInvoker)delegate { if (Busy) SetStatus(step, false); }); } catch { }
        }

        void Fail(string message)
        {
            Status = message;
            StatusIsError = true;
            app.Notify("Changement de compte impossible", message, true, delegate { app.ShowWindow(Id); });
        }
    }
}
