// Deck / Riot - the dialog that adds, changes or removes a saved account.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    class AccountDialog : DialogForm
    {
        readonly AccountStore store;
        readonly Account editing;   // null when adding
        readonly TextInput nickname, username, password;
        readonly Para error;

        // The nickname the account was saved under (it may have been renamed), or "" when removed.
        public string SavedNickname = "";

        public AccountDialog(AccountStore store, Account editing) : base(editing == null ? "Ajouter un compte" : "Modifier le compte")
        {
            this.store = store;
            this.editing = editing;
            int m = Theme.Px(22), width = Theme.Px(420), inner = width - 2 * m;
            int y = m;

            nickname = Field("Surnom", "Main, Smurf…", inner, m, ref y);
            username = Field("Nom d'utilisateur Riot", "", inner, m, ref y);
            password = Field("Mot de passe", editing == null ? "" : "Laisser vide pour garder le mot de passe enregistré", inner, m, ref y);
            password.Password = true;
            nickname.Box.MaxLength = AccountRules.MaxNickname;
            username.Box.MaxLength = AccountRules.MaxUsername;
            password.Box.MaxLength = AccountRules.MaxPassword;
            if (editing != null)
            {
                nickname.Value = editing.Nickname;
                username.Value = editing.Username;
            }

            error = Paragraph("", m, y, inner, Tone.Error);
            y += Theme.Px(44);

            Btn save = new Btn("Enregistrer", BtnKind.Primary);
            Btn cancel = new Btn("Annuler", BtnKind.Outline);
            save.Width = Math.Max(save.PreferredWidth(), Theme.Px(92));
            cancel.Width = Theme.Px(92);
            save.Location = new Point(width - m - save.Width, y);
            cancel.Location = new Point(save.Left - Theme.Px(8) - cancel.Width, y);
            save.Click += delegate { Save(); };
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(save); Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;

            if (editing != null)
            {
                Btn remove = new Btn("Supprimer", BtnKind.Ghost);
                remove.Glyph = "";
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

        void Save()
        {
            string nick = nickname.Value.Trim(), user = username.Value.Trim(), pass = password.Value;
            bool keepPassword = editing != null && pass.Length == 0;
            string problem = AccountRules.Check(nick, user, keepPassword ? -1 : pass.Length, store.List(), editing == null ? null : editing.Nickname);
            if (problem != null) { error.Set(problem); return; }
            try
            {
                if (editing == null) store.Save(nick, user, pass);
                else store.Update(editing.Nickname, nick, user, keepPassword ? null : pass);
            }
            catch (Exception ex) { error.Set(ex.Message); return; }
            SavedNickname = nick;
            DialogResult = DialogResult.OK;
        }

        void Remove()
        {
            if (!Dialogs.Confirm(this, "Supprimer le compte", "Supprimer « " + editing.Nickname + " » de Deck ? Son mot de passe enregistré sera effacé du Gestionnaire d'identification Windows.", "Supprimer", true)) return;
            try { store.Delete(editing.Nickname); }
            catch (Exception ex) { error.Set(ex.Message); return; }
            DialogResult = DialogResult.OK;
        }
    }
}
