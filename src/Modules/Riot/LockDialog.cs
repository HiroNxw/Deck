// Deck / Riot - the two dialogs of the code lock: choosing a code, and typing it to unlock.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    // Asks for a new code, twice.
    class SetCodeDialog : DialogForm
    {
        readonly TextInput first, second;
        readonly Para error;

        // The code that was chosen, once the dialog closed with OK.
        public string Code = "";

        public SetCodeDialog() : base(L.T("Définir un code"))
        {
            int m = Theme.Px(22), width = Theme.Px(460), inner = width - 2 * m;
            Para intro = Paragraph(L.T("Avec un code, les mots de passe enregistrés sont chiffrés. Deck le demande une fois par session, avant d'utiliser un compte."), m, m, inner, Tone.Normal);
            int y = intro.Bottom + Theme.Px(16);
            first = Field(L.T("Code"), inner, m, ref y);
            second = Field(L.T("Encore une fois"), inner, m, ref y);
            Para advice = Paragraph(L.T("Une phrase longue protège aussi contre un programme qui lirait tes mots de passe sur ce PC. Un code court n'arrête que quelqu'un devant le clavier. Si tu l'oublies, les comptes devront être ajoutés de nouveau."), m, y, inner, Tone.Dim);
            y = advice.Bottom + Theme.Px(10);
            error = Paragraph("", m, y, inner, Tone.Error);
            y += Theme.Px(30);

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
            ClientSize = new Size(width, y + save.Height + m);
        }

        TextInput Field(string label, int width, int x, ref int y)
        {
            Txt caption = new Txt(label, Theme.Body, Tone.Normal);
            caption.Location = new Point(x, y);
            Controls.Add(caption);
            y = caption.Bottom + Theme.Px(6);
            TextInput input = new TextInput(width);
            input.Password = true;
            input.Box.MaxLength = 128;
            input.Location = new Point(x, y);
            Controls.Add(input);
            y = input.Bottom + Theme.Px(14);
            return input;
        }

        void Save()
        {
            if (first.Value.Length < Vault.MinCodeLength) { error.Set(L.T("Le code doit avoir au moins ") + Vault.MinCodeLength + L.T(" caractères.")); return; }
            if (first.Value != second.Value) { error.Set(L.T("Les deux saisies ne sont pas identiques.")); return; }
            Code = first.Value;
            DialogResult = DialogResult.OK;
        }
    }

    // Asks for the code and opens the lock with it. Closes with OK once the lock is open.
    class UnlockDialog : DialogForm
    {
        readonly Vault vault;
        readonly TextInput code;
        readonly Para error;

        // The user pressed "Code oublié" instead.
        public bool Forgot;

        public UnlockDialog(Vault vault) : base(L.T("Comptes Riot verrouillés"))
        {
            this.vault = vault;
            int m = Theme.Px(22), width = Theme.Px(460), inner = width - 2 * m;
            Para intro = Paragraph(L.T("Saisis le code qui protège tes comptes Riot."), m, m, inner, Tone.Normal);
            int y = intro.Bottom + Theme.Px(12);
            code = new TextInput(inner);
            code.Password = true;
            code.Box.MaxLength = 128;
            code.Location = new Point(m, y);
            Controls.Add(code);
            y = code.Bottom + Theme.Px(10);
            error = Paragraph("", m, y, inner, Tone.Error);
            y += Theme.Px(30);

            Btn unlock = new Btn(L.T("Déverrouiller"), BtnKind.Primary);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
            Btn forgot = new Btn(L.T("Code oublié"), BtnKind.Ghost);
            unlock.Width = Math.Max(unlock.PreferredWidth(), Theme.Px(92));
            cancel.Width = Math.Max(cancel.PreferredWidth(), Theme.Px(92));
            forgot.Width = forgot.PreferredWidth();
            unlock.Location = new Point(width - m - unlock.Width, y);
            cancel.Location = new Point(unlock.Left - Theme.Px(8) - cancel.Width, y);
            forgot.Location = new Point(m - Theme.Px(6), y);
            unlock.Click += delegate { TryUnlock(); };
            cancel.DialogResult = DialogResult.Cancel;
            forgot.Click += delegate { Forgot = true; DialogResult = DialogResult.Cancel; };
            Controls.Add(unlock); Controls.Add(cancel); Controls.Add(forgot);
            AcceptButton = unlock;
            CancelButton = cancel;
            ClientSize = new Size(width, y + unlock.Height + m);
        }

        void TryUnlock()
        {
            if (code.Value.Length == 0) return;
            // Making the key from the code takes a moment on purpose (see Vault).
            Cursor = Cursors.WaitCursor;
            bool ok;
            try { ok = vault.Unlock(code.Value); }
            finally { Cursor = Cursors.Default; }
            if (ok) { DialogResult = DialogResult.OK; return; }
            error.Set(L.T("Ce n'est pas le bon code."));
            code.Value = "";
            code.Box.Focus();
        }
    }
}
