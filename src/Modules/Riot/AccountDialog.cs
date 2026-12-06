// Deck / Riot - the dialog that adds, changes or removes a saved account.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    class AccountDialog : DialogForm
    {
        readonly RiotModule module;
        readonly AccountStore store;
        readonly Account editing;   // null when adding
        readonly TextInput nickname, username, password, note;
        readonly HotkeyBox hotkey;
        readonly Switch session;
        readonly Para error;

        // The nickname the account was saved under (it may have been renamed), or "" when removed.
        public string SavedNickname = "";

        public AccountDialog(RiotModule module, Account editing) : base(editing == null ? L.T("Ajouter un compte") : L.T("Modifier le compte"))
        {
            this.module = module;
            this.store = module.Store;
            this.editing = editing;
            int m = Theme.Px(22), width = Theme.Px(470), inner = width - 2 * m;
            int y = m;
            bool hasPassword = editing != null && store.HasPassword(editing.Nickname);
            nickname = Field(L.T("Surnom"), "Main, Smurf…", inner, m, ref y);
            username = Field(L.T("Nom d'utilisateur Riot"), "", inner, m, ref y);
            password = Field(L.T("Mot de passe"), editing == null ? "" : hasPassword ? L.T("Laisser vide pour garder le mot de passe enregistré") : L.T("Aucun pour l'instant"), inner, m, ref y);
            password.Password = true;
            note = Field(L.T("Note (facultatif)"), L.T("Rang, région, main ou smurf…"), inner, m, ref y);
            nickname.Box.MaxLength = AccountRules.MaxNickname;
            username.Box.MaxLength = AccountRules.MaxUsername;
            password.Box.MaxLength = AccountRules.MaxPassword;
            note.Box.MaxLength = AccountRules.MaxNote;

            Txt hotkeyLabel = new Txt(L.T("Raccourci (facultatif)"), Theme.Body, Tone.Normal);
            hotkeyLabel.Location = new Point(m, y);
            Controls.Add(hotkeyLabel);
            y = hotkeyLabel.Bottom + Theme.Px(6);
            hotkey = new HotkeyBox(Theme.Px(220));
            hotkey.Location = new Point(m, y);
            Controls.Add(hotkey);
            y = hotkey.Bottom + Theme.Px(16);

            // Switching without a password, from the sign-in the Riot Client remembers.
            session = new Switch(editing != null && editing.HasSession);
            Txt sessionLabel = new Txt(L.T("Sans mot de passe (connexion mémorisée)"), Theme.Body, Tone.Normal);
            sessionLabel.Width = Math.Min(sessionLabel.Width, inner - session.Width - Theme.Px(10));
            sessionLabel.Location = new Point(m, y + (session.Height - sessionLabel.Height) / 2);
            session.Location = new Point(width - m - session.Width, y);
            Controls.Add(sessionLabel); Controls.Add(session);
            y = session.Bottom + Theme.Px(6);
            Para sessionNote = Paragraph(L.T("Connecte-toi d'abord à ce compte dans le Riot Client en cochant «\u00a0Rester connecté\u00a0». Deck garde cette connexion et la remet en place pour changer de compte."), m, y, inner, Tone.Dim);
            y = sessionNote.Bottom + Theme.Px(10);
            if (editing != null && editing.HasSession)
            {
                Btn refresh = new Btn(L.T("Enregistrer la connexion actuelle du Riot Client"), BtnKind.Outline);
                refresh.Width = refresh.PreferredWidth();
                refresh.Location = new Point(m, y);
                refresh.Click += delegate { SaveSessionNow(); };
                Controls.Add(refresh);
                y = refresh.Bottom + Theme.Px(10);
            }

            if (editing != null)
            {
                nickname.Value = editing.Nickname;
                username.Value = editing.Username;
                note.Value = editing.Note;
                hotkey.Combo = editing.Hotkey;
            }

            error = Paragraph("", m, y, inner, Tone.Error);
            y += Theme.Px(44);

            Btn save = new Btn(L.T("Enregistrer"), BtnKind.Primary);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
            save.Width = Math.Max(save.PreferredWidth(), Theme.Px(92));
            cancel.Width = Math.Max(cancel.PreferredWidth(), Theme.Px(92));
            save.Location = new Point(width - m - save.Width, y);
            cancel.Location = new Point(save.Left - Theme.Px(8) - cancel.Width, y);
            save.Click += delegate { Save(); };
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(save); Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;

            if (editing != null)
            {
                Btn remove = new Btn(L.T("Supprimer"), BtnKind.Ghost);
                remove.Glyph = "\uE74D";
                remove.Width = remove.PreferredWidth();
                remove.Location = new Point(m - Theme.Px(6), y);
                remove.Click += delegate { Remove(); };
                Controls.Add(remove);
            }
            ClientSize = new Size(width, y + save.Height + m);
        }

        TextInput Field(string label, string placeholder, int width, int x, ref int y)
        {
            Txt caption = new Txt(label, Theme.Body, Tone.Normal);
            caption.Location = new Point(x, y);
            Controls.Add(caption);
            y = caption.Bottom + Theme.Px(6);
            TextInput input = new TextInput(width);
            if (placeholder.Length > 0) input.Placeholder = placeholder;
            input.Location = new Point(x, y);
            Controls.Add(input);
            y = input.Bottom + Theme.Px(14);
            return input;
        }

        void Say(string text, Tone tone)
        {
            error.Tone = tone;
            error.Set(text);
        }

        // Replaces this account's saved session with the sign-in the Riot Client remembers now.
        void SaveSessionNow()
        {
            try
            {
                SavedSessions.Capture(module.SessionFile(editing.Nickname), module.SessionSeal());
                Say(L.T("Connexion enregistrée."), Tone.Good);
            }
            catch (Exception ex) { Say(ex.Message, Tone.Error); }
        }

        void Save()
        {
            string nick = nickname.Value.Trim(), user = username.Value.Trim(), pass = password.Value;
            string remark = note.Value.Replace('|', '/').Trim(), combo = hotkey.Combo;
            bool hadSession = editing != null && editing.HasSession, wantSession = session.Checked;
            bool keepPassword = editing != null && pass.Length == 0;
            int length = pass.Length > 0 ? pass.Length : keepPassword && store.HasPassword(editing.Nickname) ? -1 : 0;
            string problem = AccountRules.Check(nick, user, length, module.Accounts(), editing == null ? null : editing.Nickname, wantSession);
            if (problem == null && combo.Length > 0 && !module.HotkeyFree(combo, editing == null ? null : editing.Nickname))
                problem = L.T("Ce raccourci est déjà pris, par Deck ou par un autre programme.");
            if (problem != null) { Say(problem, Tone.Error); return; }

            string oldFile = editing == null ? null : module.SessionFile(editing.Nickname), newFile = module.SessionFile(nick);
            bool captured = false;
            try
            {
                // First the step most likely to fail, so nothing is half saved when it does.
                if (wantSession && !hadSession)
                {
                    SavedSessions.Capture(newFile, module.SessionSeal());
                    captured = true;
                }
                if (editing == null) store.Save(nick, user, pass);
                else store.Update(editing.Nickname, nick, user, keepPassword ? null : pass);
            }
            catch (Exception ex)
            {
                if (captured) SavedSessions.Delete(newFile);
                Say(ex.Message, Tone.Error);
                return;
            }
            if (hadSession)
            {
                if (wantSession) SavedSessions.Move(oldFile, newFile); else SavedSessions.Delete(oldFile);
            }
            module.AccountSaved(editing == null ? null : editing.Nickname, nick, remark, combo);
            SavedNickname = nick;
            DialogResult = DialogResult.OK;
        }

        void Remove()
        {
            if (!Dialogs.Confirm(this, L.T("Supprimer le compte"), L.T("Supprimer «\u00a0") + editing.Nickname + L.T("\u00a0» de Deck\u00a0? Son mot de passe enregistré sera effacé du Gestionnaire d'identification Windows."), L.T("Supprimer"), true)) return;
            try { store.Delete(editing.Nickname); }
            catch (Exception ex) { Say(ex.Message, Tone.Error); return; }
            module.AccountRemoved(editing.Nickname);
            DialogResult = DialogResult.OK;
        }
    }
}
