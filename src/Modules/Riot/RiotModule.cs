// Deck / Riot - switch between saved Riot accounts in one click.
// Passwords are kept by Windows (Credential Manager) and only ever go into the Riot Client's own
// password box. An account can instead (or also) keep a saved sign-in session, which switches
// with nothing typed. This module makes no network connections.
//
// What Deck adds around an account is kept in settings.ini ("riot." keys), never next to the
// password: "riot.Meta.Count" and "riot.Meta.<i>" = hotkey|note|nickname, in the order the
// accounts are shown. Accounts without a line come after, by name.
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
        public Vault Vault;   // the code lock; set in Start

        // What the page shows under the account list while switching or after a failure.
        public bool Busy;
        public string Status = "";
        public bool StatusIsError;
        public event Action Changed;

        // Raised when an account was added, changed, removed or moved.
        public event Action ListChanged;

        // What every saved account's name in Windows Credential Manager starts with.
        public const string CredentialPrefix = "Deck:";
        const string HotkeyPrefix = "riot:";

        // credentialPrefix: CredentialPrefix, or another one to keep test accounts apart.
        public RiotModule(string credentialPrefix) { Store = new AccountStore(credentialPrefix); }

        public string Id { get { return "riot"; } }
        public string Title { get { return L.T("Comptes Riot"); } }
        public string Glyph { get { return "\uE748"; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Vault = new Vault(app.Cfg);
            Store.Vault = Vault;
            RegisterHotkeys();
        }

        public void Stop()
        {
            app.Hotkeys.ClearAll(HotkeyPrefix);
            if (Vault != null) Vault.Lock();
        }

        public Control CreatePage() { return new RiotPage(this, app); }

        // ---------- settings ("riot." keys) ----------
        public bool ShowUsernames { get { return app.Cfg.GetBool("riot.ShowUsernames", true); } set { app.Cfg.Set("riot.ShowUsernames", value); } }
        public bool AskBeforeClosing { get { return app.Cfg.GetBool("riot.AskBeforeClosing", false); } set { app.Cfg.Set("riot.AskBeforeClosing", value); } }

        // The nickname last switched to, marked in the list.
        public string LastAccount { get { return app.Cfg.Get("riot.LastAccount", ""); } set { app.Cfg.Set("riot.LastAccount", value); } }

        // The nickname whose saved session the Riot Client was last started from by Deck, or "".
        // Only then is the client's remembered sign-in known to be that account's, and copied
        // back into its saved session at the next switch.
        string SessionActive { get { return app.Cfg.Get("riot.SessionActive", ""); } set { app.Cfg.Set("riot.SessionActive", value); } }

        // The game the Riot Client opens after sign-in ("valorant.live"), or "" for none.
        public string Launch { get { return app.Cfg.Get("riot.Launch", ""); } set { app.Cfg.Set("riot.Launch", value); } }

        Btn lockButton;

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle(L.T("Afficher les noms d'utilisateur dans la liste"), ShowUsernames, delegate(bool on) { ShowUsernames = on; });
            settings.Toggle(L.T("Demander avant de fermer un jeu en cours"), AskBeforeClosing, delegate(bool on) { AskBeforeClosing = on; });
            lockButton = settings.Button(L.T("Chiffrer les mots de passe avec un code"), LockButtonText(), ToggleLock);
            // Wide enough for either of its two labels, so it doesn't jump when the text changes.
            int wide = Math.Max(Canvas.Measure(L.T("Définir un code"), Theme.BodyBold).Width, Canvas.Measure(L.T("Retirer le code"), Theme.BodyBold).Width) + Theme.Px(28);
            lockButton.Left -= wide - lockButton.Width;
            lockButton.Width = wide;
            settings.Note(L.T("Deck demande le code une fois par session. Sans le code, les mots de passe sont illisibles."));
            settings.Button(L.T("Vérifier que Deck voit l'écran de connexion Riot"), L.T("Vérifier"), CheckSignInScreen);
        }

        string LockButtonText() { return Vault.Enabled ? L.T("Retirer le code") : L.T("Définir un code"); }

        async void CheckSignInScreen()
        {
            try
            {
                string report = await Task.Run(delegate { return SignIn.Describe(); });
                Dialogs.Info(app.Window, L.T("Vérification de la connexion Riot"), report);
            }
            catch (Exception ex) { Log.Error("riot check", ex); }
        }

        // The saved accounts: clicking one switches to it. The green dot is the account used last.
        public void AddTrayItems(TrayMenu menu)
        {
            List<Account> accounts = Accounts();
            if (accounts.Count == 0) return;
            menu.Label(Title);
            string last = LastAccount;
            bool usernames = ShowUsernames;
            foreach (Account a in accounts)
            {
                string nickname = a.Nickname;
                string detail = usernames ? a.Username : "";
                if (a.Note.Length > 0) detail = detail.Length > 0 ? detail + "  ·  " + a.Note : a.Note;
                menu.DotItem(nickname == last ? Theme.Green : Theme.Faint, nickname, detail, !Busy, delegate { SwitchTo(nickname); });
            }
            if (Vault.Enabled && Vault.Unlocked) menu.Item("\uE72E", L.T("Verrouiller maintenant"), delegate { Vault.Lock(); });
        }

        // ---------- the account list: order, notes, shortcuts ----------

        class Meta
        {
            public string Nickname = "", Hotkey = "", Note = "";
        }

        static bool SameName(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        List<Meta> LoadMeta()
        {
            List<Meta> list = new List<Meta>();
            int count = app.Cfg.GetInt("riot.Meta.Count", 0, 0, 500);
            for (int i = 0; i < count; i++)
            {
                string[] p = app.Cfg.Get("riot.Meta." + i, "").Split(new char[] { '|' }, 3);
                if (p.Length < 3 || p[2].Length == 0) continue;
                Meta m = new Meta();
                uint mods, key;
                m.Hotkey = Hotkeys.Parse(p[0], out mods, out key) ? p[0] : "";
                m.Note = p[1];
                m.Nickname = p[2];
                list.Add(m);
            }
            return list;
        }

        void SaveMeta(List<Meta> list)
        {
            int before = app.Cfg.GetInt("riot.Meta.Count", 0, 0, 500);
            for (int i = 0; i < list.Count; i++) app.Cfg.Set("riot.Meta." + i, list[i].Hotkey + "|" + list[i].Note.Replace('|', '/') + "|" + list[i].Nickname);
            for (int i = list.Count; i < before; i++) app.Cfg.Remove("riot.Meta." + i);
            app.Cfg.Set("riot.Meta.Count", list.Count);
        }

        // The saved accounts in the order the user gave them, with note, shortcut and whether a
        // saved session exists.
        public List<Account> Accounts()
        {
            List<Account> saved = Store.List(), ordered = new List<Account>();
            foreach (Meta m in LoadMeta())
            {
                for (int i = 0; i < saved.Count; i++)
                {
                    if (!SameName(saved[i].Nickname, m.Nickname)) continue;
                    saved[i].Note = m.Note;
                    saved[i].Hotkey = m.Hotkey;
                    ordered.Add(saved[i]);
                    saved.RemoveAt(i);
                    break;
                }
            }
            ordered.AddRange(saved);
            foreach (Account a in ordered) a.HasSession = SavedSessions.Exists(SessionFile(a.Nickname));
            return ordered;
        }

        static List<Meta> MetaOf(List<Account> accounts)
        {
            List<Meta> list = new List<Meta>();
            foreach (Account a in accounts)
            {
                Meta m = new Meta();
                m.Nickname = a.Nickname; m.Hotkey = a.Hotkey; m.Note = a.Note;
                list.Add(m);
            }
            return list;
        }

        void ListWasChanged()
        {
            RegisterHotkeys();
            if (ListChanged != null) ListChanged();
        }

        // Moves the account at index from so that it ends up at index to.
        public void Move(int from, int to)
        {
            List<Account> accounts = Accounts();
            if (from < 0 || from >= accounts.Count || to < 0 || to >= accounts.Count || from == to) return;
            Account moved = accounts[from];
            accounts.RemoveAt(from);
            accounts.Insert(to, moved);
            SaveMeta(MetaOf(accounts));
            ListWasChanged();
        }

        // After an account was saved in Credential Manager: records its note and shortcut, and
        // carries what was attached to its old name over to a new one. oldNickname is null for a
        // new account, which goes to the end of the list.
        public void AccountSaved(string oldNickname, string nickname, string note, string hotkey)
        {
            List<Account> accounts = Accounts();   // the credential already has its new name
            List<Meta> meta = MetaOf(accounts);
            foreach (Meta m in meta)
            {
                if (!SameName(m.Nickname, nickname)) continue;
                m.Note = note;
                m.Hotkey = hotkey;
            }
            // A renamed account keeps its place: it was listed under the old name, which no
            // longer matches a credential, so put the new name where the old one was.
            if (oldNickname != null && !SameName(oldNickname, nickname))
            {
                List<Meta> old = LoadMeta();
                int place = old.FindIndex(delegate(Meta m) { return SameName(m.Nickname, oldNickname); });
                int now = meta.FindIndex(delegate(Meta m) { return SameName(m.Nickname, nickname); });
                if (place >= 0 && now >= 0)
                {
                    Meta moved = meta[now];
                    meta.RemoveAt(now);
                    meta.Insert(Math.Min(place, meta.Count), moved);
                }
                if (SameName(LastAccount, oldNickname)) LastAccount = nickname;
                if (SameName(SessionActive, oldNickname)) SessionActive = nickname;
            }
            else if (oldNickname != null && LastAccount == oldNickname) LastAccount = nickname;   // only the case changed
            SaveMeta(meta);
            ListWasChanged();
        }

        // After an account was deleted from Credential Manager: drops its note, shortcut and
        // saved session.
        public void AccountRemoved(string nickname)
        {
            SavedSessions.Delete(SessionFile(nickname));
            if (SameName(LastAccount, nickname)) LastAccount = "";
            if (SameName(SessionActive, nickname)) SessionActive = "";
            SaveMeta(MetaOf(Accounts()));
            ListWasChanged();
        }

        void RegisterHotkeys()
        {
            app.Hotkeys.ClearAll(HotkeyPrefix);
            foreach (Account a in Accounts())
            {
                if (a.Hotkey.Length == 0) continue;
                string nickname = a.Nickname;
                if (!app.Hotkeys.Set(HotkeyPrefix + nickname, a.Hotkey, delegate { SwitchTo(nickname); })) Log.Note("riot: shortcut " + a.Hotkey + " is taken by another program");
            }
        }

        // Whether combo can be the shortcut of the account currently named nickname (null for a
        // new account).
        public bool HotkeyFree(string combo, string nickname)
        {
            return app.Hotkeys.IsFree(combo, HotkeyPrefix + (nickname ?? ""));
        }

        // ---------- saved sessions ----------

        public string SessionFile(string nickname) { return SavedSessions.FileFor(app.DataDir, nickname); }

        // The code lock's extra encryption for a session saved now, or null when the lock is off.
        public Func<byte[], byte[]> SessionSeal() { return Vault.Enabled ? (Func<byte[], byte[]>)Vault.Seal : null; }

        // ---------- the code lock ----------

        // Makes sure saved passwords can be read and written: asks for the code when the lock
        // is on and still closed. False when the user gave up (nothing should be done then).
        // Must run on the UI thread.
        public bool EnsureUnlocked()
        {
            if (!Vault.Enabled || Vault.Unlocked) return true;
            if (asking) return false;   // a shortcut pressed while the question is already on screen
            asking = true;
            try
            {
                bool forgot;
                using (UnlockDialog dialog = new UnlockDialog(Vault))
                {
                    if (dialog.ShowOver(app.Window) == DialogResult.OK && Vault.Unlocked) return true;
                    forgot = dialog.Forgot;
                }
                if (forgot) ForgetCode();
                return false;
            }
            finally { asking = false; }
        }

        bool asking;

        // The code is lost: what it protected can't be read again. After a confirmation, removes
        // the accounts that depend on it and the lock itself.
        void ForgetCode()
        {
            if (!Dialogs.Confirm(app.Window, L.T("Code oublié"),
                L.T("Sans le code, les mots de passe et les connexions enregistrés sont perdus. Supprimer ces comptes de Deck et retirer le code\u00a0? Tu devras les ajouter de nouveau."),
                L.T("Supprimer et retirer le code"), true)) return;
            foreach (Account a in Store.List())
            {
                try
                {
                    // Every saved session was sealed with the code too.
                    SavedSessions.Delete(SessionFile(a.Nickname));
                    if (Store.IsSealed(a.Nickname) || !Store.HasPassword(a.Nickname)) Store.Delete(a.Nickname);
                }
                catch (Exception ex) { Log.Error("riot forget code", ex); }
            }
            Vault.Disable();
            LastAccount = "";
            SessionActive = "";
            SaveMeta(MetaOf(Accounts()));
            LockChanged();
        }

        void LockChanged()
        {
            if (lockButton != null && !lockButton.IsDisposed)
            {
                lockButton.Text = LockButtonText();
                lockButton.Invalidate();
            }
            ListWasChanged();
        }

        // The settings button: sets a code when there is none, removes it when there is one.
        void ToggleLock()
        {
            if (Busy) return;
            if (Vault.Enabled) RemoveLock(); else SetLock();
        }

        void SetLock()
        {
            string code;
            using (SetCodeDialog dialog = new SetCodeDialog())
            {
                if (dialog.ShowOver(app.Window) != DialogResult.OK) return;
                code = dialog.Code;
            }
            // The lock is written first, so that anything sealed from here on can be opened later.
            Vault.Enable(code);
            int failed = Convert(true);
            LockChanged();
            if (failed > 0) Dialogs.Info(app.Window, L.T("Chiffrer les mots de passe avec un code"), failed + L.T(" compte(s) n'ont pas pu être chiffrés et restent comme avant. Ouvre-les avec le crayon et enregistre-les de nouveau."));
        }

        void RemoveLock()
        {
            if (!EnsureUnlocked()) return;
            int failed = Convert(false);
            if (failed > 0)
            {
                // Removing the lock now would leave those unreadable for good.
                Dialogs.Info(app.Window, L.T("Retirer le code"), failed + L.T(" compte(s) n'ont pas pu être déchiffrés. Le code reste en place pour ne pas les perdre."));
                return;
            }
            Vault.Disable();
            LockChanged();
        }

        // Stores every password and saved session again, sealed with the code or not. Returns
        // how many couldn't be converted (they stay readable as they were).
        int Convert(bool seal)
        {
            int failed = 0;
            foreach (Account a in Store.List())
            {
                try
                {
                    if (Store.HasPassword(a.Nickname) && Store.IsSealed(a.Nickname) != seal) Store.Convert(a.Nickname, seal);
                    string session = SessionFile(a.Nickname);
                    if (SavedSessions.Exists(session)) SavedSessions.Reseal(session, Vault.OpenIfSealed, seal ? (Func<byte[], byte[]>)Vault.Seal : null);
                }
                catch (Exception ex)
                {
                    Log.Error("riot lock convert", ex);
                    failed++;
                }
            }
            return failed;
        }

        // ---------- switching ----------

        void SetStatus(string text, bool error)
        {
            Status = text;
            StatusIsError = error;
            if (Changed != null) Changed();
        }

        // Signs the Riot Client in to the saved account nickname. Returns at once; each step and
        // any failure shows in Status (a failure also as a tray notification). Called on the UI
        // thread (list, tray menu, shortcut), where the code is asked for when the lock is closed.
        public async void SwitchTo(string nickname)
        {
            if (Busy) return;
            if (!EnsureUnlocked()) return;
            Busy = true;
            SetStatus(L.T("Connexion à ") + nickname + "…", false);
            try
            {
                if (AskBeforeClosing)
                {
                    string running = await Task.Run(delegate { return Switcher.RunningGameNames(); });
                    if (running.Length > 0 && !Dialogs.Confirm(app.Window, L.T("Fermer le jeu\u00a0?"), running + L.T(" est en cours d'exécution. Changer de compte le ferme."), L.T("Fermer et changer"), true))
                    {
                        Status = "";
                        return;
                    }
                }
                string launch = Launch, last = LastAccount;
                SessionPlan plan = new SessionPlan();
                plan.File = SessionFile(nickname);
                // Only when Deck itself started the client from that account's session is the
                // sign-in the client remembers now known to be that account's.
                if (last.Length > 0 && SameName(SessionActive, last)) plan.RefreshFile = SessionFile(last);
                plan.Seal = SessionSeal();
                plan.Open = Vault.OpenIfSealed;
                try
                {
                    string note = await Task.Run(delegate { return Switcher.Run(Store, nickname, launch, plan, ShowProgress); });
                    LastAccount = nickname;
                    Status = note ?? "";
                }
                finally { SessionActive = plan.UsedSession ? nickname : ""; }
            }
            catch (SwitchException ex) { Fail(ex.Message); }
            catch (Exception ex)
            {
                Log.Error("riot switch", ex);
                Fail(L.T("Une erreur s'est produite pendant le changement\u00a0: ") + ex.Message);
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
            app.Notify(L.T("Changement de compte impossible"), message, true, delegate { app.ShowWindow(Id); });
        }

        // ---------- self check (snapshot only: made-up accounts under their own prefix) ----------

        // The code lock from end to end through Credential Manager, on one throwaway account in
        // this store, with the lock switched on and off again. Only call this from the snapshot,
        // whose store and settings are its own.
        public string LockSelfCheck()
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder(Vault.SelfCheck());
            const string name = "LockCheck", password = "pässwörd-de-test";
            try
            {
                Store.Save("PlainCheck", "sample-plain", "plain-password");
                Vault.Enable("code de test");
                Store.Save(name, "sample-lock", password);
                report.AppendLine("with the lock on a saved password is sealed in Credential Manager: " + (Store.IsSealed(name) ? "ok" : "FAILED"));
                report.AppendLine("and reads back the same: " + (Store.Password(name) == password ? "ok" : "FAILED"));
                report.AppendLine("a password saved before the lock is still read as plain text: " + (!Store.IsSealed("PlainCheck") && Store.Password("PlainCheck") == "plain-password" ? "ok" : "FAILED"));
                Store.Update(name, "LockCheck2", "sample-lock", null);
                report.AppendLine("renaming keeps the sealed password: " + (Store.IsSealed("LockCheck2") && Store.Password("LockCheck2") == password && Store.Password(name) == null ? "ok" : "FAILED"));
                Store.Update("LockCheck2", name, "sample-lock", null);
                Vault.Lock();
                bool refused = false;
                try { Store.Password(name); } catch (InvalidOperationException) { refused = true; }
                report.AppendLine("locked: the password can't be read, the name still can: " + (refused && Store.Username(name) == "sample-lock" && Store.HasPassword(name) ? "ok" : "FAILED"));
                report.AppendLine("a wrong code is refused: " + (!Vault.Unlock("mauvais code") && !Vault.Unlocked ? "ok" : "FAILED"));
                report.AppendLine("the right code opens it: " + (Vault.Unlock("code de test") && Store.Password(name) == password ? "ok" : "FAILED"));
                Store.Convert("PlainCheck", true);
                report.AppendLine("turning the lock on seals an older password: " + (Store.IsSealed("PlainCheck") && Store.Password("PlainCheck") == "plain-password" ? "ok" : "FAILED"));
                Store.Convert(name, false);
                Store.Convert("PlainCheck", false);
                report.AppendLine("turning it off stores them as plain text again: " + (!Store.IsSealed(name) && Store.Password(name) == password && Store.Password("PlainCheck") == "plain-password" ? "ok" : "FAILED"));
                Store.Save("EmptyCheck", "", "");
                report.AppendLine("an account without a password: " + (!Store.HasPassword("EmptyCheck") && Store.Password("EmptyCheck") == "" && !Store.IsSealed("EmptyCheck") ? "ok" : "FAILED"));
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.Message); }
            finally
            {
                foreach (string n in new string[] { name, "LockCheck2", "PlainCheck", "EmptyCheck" })
                {
                    try { Store.Delete(n); } catch { }
                }
                Vault.Disable();
            }
            return report.ToString();
        }
    }
}
