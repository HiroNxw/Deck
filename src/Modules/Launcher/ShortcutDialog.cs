// Deck / Launcher - the dialog that adds, changes or removes a shortcut.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    class ShortcutDialog : DialogForm
    {
        readonly Shortcut editing;   // null when adding
        readonly TextInput name, target, arguments;
        readonly Para error;

        // What was entered, once the dialog closed with OK.
        public string ShortcutName = "", Target = "", Arguments = "";
        public bool Removed;

        public ShortcutDialog(Shortcut editing) : base(editing == null ? L.T("Ajouter un raccourci") : L.T("Modifier le raccourci"))
        {
            this.editing = editing;
            int m = Theme.Px(22), width = Theme.Px(480), inner = width - 2 * m;
            int y = m;

            name = Field(L.T("Nom"), "", inner, m, ref y);
            name.Box.MaxLength = LaunchRules.MaxName;

            // The target and its Browse button share one line.
            Btn browse = new Btn(L.T("Parcourir…"), BtnKind.Outline);
            browse.Width = browse.PreferredWidth();
            int gap = Theme.Px(8), fieldTop = y;
            target = Field(L.T("Cible"), L.T("Un programme, un raccourci ou steam://rungameid/…"), inner - browse.Width - gap, m, ref fieldTop);
            target.Box.MaxLength = LaunchRules.MaxTarget;
            browse.Location = new Point(target.Right + gap, target.Top + (target.Height - browse.Height) / 2);
            browse.Click += delegate { Browse(); };
            Controls.Add(browse);
            y = fieldTop;

            arguments = Field(L.T("Arguments (facultatif)"), "", inner, m, ref y);
            arguments.Box.MaxLength = LaunchRules.MaxArgs;

            if (editing != null)
            {
                name.Value = editing.Name;
                target.Value = editing.Target;
                arguments.Value = editing.Args;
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

        // Picks a file. A shortcut (.lnk) is kept as the shortcut itself, so the folder and
        // options it starts the game with still apply.
        void Browse()
        {
            using (OpenFileDialog pick = new OpenFileDialog())
            {
                pick.Title = L.T("Choisir un programme ou un raccourci");
                pick.Filter = L.T("Programmes et raccourcis") + "|*.exe;*.lnk;*.url|" + L.T("Tous les fichiers") + "|*.*";
                pick.DereferenceLinks = false;
                pick.CheckFileExists = true;
                try
                {
                    string current = LaunchRules.Clean(target.Value);
                    if (current.Length > 0 && !LaunchRules.IsAddress(current))
                    {
                        string folder = System.IO.Path.GetDirectoryName(current);
                        if (!string.IsNullOrEmpty(folder) && System.IO.Directory.Exists(folder)) pick.InitialDirectory = folder;
                    }
                }
                catch { }
                if (pick.ShowDialog(this) != DialogResult.OK) return;
                target.Value = pick.FileName;
                if (name.Value.Trim().Length == 0) name.Value = LaunchRules.NameFor(pick.FileName);
                error.Set("");
            }
        }

        void Save()
        {
            string problem = LaunchRules.Check(name.Value, target.Value);
            if (problem != null) { error.Set(problem); return; }
            ShortcutName = name.Value.Trim();
            Target = LaunchRules.Clean(target.Value);
            Arguments = arguments.Value.Trim();
            DialogResult = DialogResult.OK;
        }

        void Remove()
        {
            if (!Dialogs.Confirm(this, L.T("Supprimer le raccourci"), L.T("Supprimer « ") + editing.Name + L.T(" » de la liste ? Le jeu lui-même n'est pas touché."), L.T("Supprimer"), true)) return;
            Removed = true;
            DialogResult = DialogResult.OK;
        }
    }
}
