// Deck - the Settings page: general options first, then whatever each module adds.
// Every change applies straight away; there is no Save button.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Deck
{
    // Lays out settings rows: a label on the left, a control on the right. Modules use it too.
    class SettingsBuilder
    {
        readonly Control parent;
        readonly int left, width;
        int y;
        bool any;

        public SettingsBuilder(Control parent, int left, int width, int top)
        {
            this.parent = parent; this.left = left; this.width = width;
            y = top;
        }

        public int Bottom { get { return y; } }

        public void Section(string title)
        {
            if (any)
            {
                y += Theme.Px(12);
                Rule rule = new Rule();
                rule.Bounds = new Rectangle(left, y, width, 1);
                parent.Controls.Add(rule);
                y += Theme.Px(16);
            }
            any = true;
            Txt caption = new Txt(title, Theme.Label, Tone.Dim);
            caption.Location = new Point(left, y);
            parent.Controls.Add(caption);
            y += Theme.Px(26);
        }

        public void Row(string label, Control right)
        {
            int rowH = Theme.Px(42);
            Txt text = new Txt(label, Theme.Body, Tone.Normal);
            text.Width = Math.Min(text.Width, width - right.Width - Theme.Px(16));
            text.Location = new Point(left, y + (rowH - text.Height) / 2);
            right.Location = new Point(left + width - right.Width, y + (rowH - right.Height) / 2);
            parent.Controls.Add(text);
            parent.Controls.Add(right);
            y += rowH;
        }

        public Switch Toggle(string label, bool on, Action<bool> changed)
        {
            Switch sw = new Switch(on);
            sw.Click += delegate { changed(sw.Checked); };
            Row(label, sw);
            return sw;
        }

        // A whole number between min and max, applied when the box loses the focus or on Enter.
        public void Number(string label, int value, int min, int max, Action<int> changed)
        {
            Text(label, value.ToString(), Theme.Px(84), delegate(string typed)
            {
                int v;
                if (!int.TryParse(typed.Trim(), out v)) v = value;
                v = Math.Max(min, Math.Min(max, v));
                if (v != value) { value = v; changed(v); }
                return v.ToString();
            });
        }

        // Free text. commit gets what was typed and returns what the box should show.
        public TextInput Text(string label, string value, int boxWidth, Func<string, string> commit)
        {
            TextInput input = new TextInput(boxWidth);
            input.Value = value;
            EventHandler apply = delegate { input.Value = commit(input.Value); };
            input.Box.LostFocus += apply;
            input.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                apply(s, e);
            };
            Row(label, input);
            return input;
        }

        public Btn Button(string label, string buttonText, Action click)
        {
            Btn b = new Btn(buttonText, BtnKind.Outline);
            b.Click += delegate { click(); };
            Row(label, b);
            return b;
        }

        // A keyboard shortcut. changed gets the new combination ("" for none) and returns the one
        // to show: the same when it was accepted, the old one when it wasn't.
        public HotkeyBox Hotkey(string label, string combo, Func<string, string> changed)
        {
            HotkeyBox box = new HotkeyBox(Theme.Px(190));
            box.Combo = combo;
            box.Changed += delegate { box.Combo = changed(box.Combo); box.Invalidate(); };
            Row(label, box);
            return box;
        }

        // A dim explanatory line under the previous row.
        public Txt Note(string text)
        {
            Txt note = new Txt(text, Theme.Sub, Tone.Dim);
            note.Location = new Point(left, y - Theme.Px(2));   // clear of a text box or button in the row above
            note.Width = width;
            parent.Controls.Add(note);
            y += Theme.Px(24);
            return note;
        }

        // Several controls side by side, to use as the right-hand side of a Row.
        public static Control Group(int gap, params Control[] items)
        {
            Panel p = new Panel();
            p.BackColor = Theme.Bg;
            int x = 0, h = 0;
            foreach (Control c in items)
            {
                c.Location = new Point(x, 0);
                x += c.Width + gap;
                h = Math.Max(h, c.Height);
                p.Controls.Add(c);
            }
            foreach (Control c in items) c.Top = (h - c.Height) / 2;
            p.Size = new Size(Math.Max(1, x - gap), h);
            return p;
        }
    }

    class SettingsPage : Panel
    {
        readonly DeckApp app;
        Txt startupNote, updateNote;
        Btn updateButton;
        Bar updateBar;
        readonly System.Collections.Generic.Dictionary<string, int> sections = new System.Collections.Generic.Dictionary<string, int>();

        // Scrolls to the section of the module with this id, if it has one.
        public void ScrollTo(string moduleId)
        {
            int y;
            if (sections.TryGetValue(moduleId, out y)) AutoScrollPosition = new Point(0, Math.Max(0, y));
        }

        public SettingsPage(DeckApp app)
        {
            this.app = app;
            BackColor = Theme.Bg;
            AutoScroll = true;

            int m = Theme.Px(28);
            Txt title = new Txt(L.T("Paramètres"), Theme.Title, Tone.Normal);
            title.Location = new Point(m, Theme.Px(22));
            Controls.Add(title);

            SettingsBuilder b = new SettingsBuilder(this, m, Theme.Px(620), title.Bottom + Theme.Px(18));
            b.Section(L.T("Général"));
            b.Row(L.T("Apparence"), AppearanceButtons());
            b.Row(L.T("Couleur d'accent"), AccentSwatches());
            b.Row(L.T("Langue"), LanguageButtons());
            b.Toggle(L.T("Lancer Deck à l'ouverture de session Windows"), Startup.State() == StartupState.On, delegate(bool on)
            {
                if (on) Startup.Enable(app.ExePath); else Startup.Disable();
                ShowStartupNote();
            });
            startupNote = b.Note("");
            ShowStartupNote();

            b.Section(L.T("Modules"));
            foreach (IModule module in app.Modules)
            {
                IModule target = module;
                b.Toggle(target.Title, app.IsEnabled(target), delegate(bool on)
                {
                    // Switching a module rebuilds this page, so it runs after the click has finished.
                    BeginInvoke((MethodInvoker)delegate { app.SetModuleEnabled(target, on); });
                });
            }
            b.Note(L.T("Un module désactivé ne fait rien en arrière-plan et disparaît de la barre latérale et du menu."));

            foreach (IModule module in app.ActiveModules())
            {
                sections[module.Id] = b.Bottom;   // where this module's section starts
                module.AddSettings(b);
            }

            b.Section(L.T("À propos"));
            updateButton = b.Button("Deck " + Info.Version, L.T("Vérifier les mises à jour"), delegate
            {
                if (app.Update != null) app.InstallUpdate(); else app.CheckForUpdates(true);
            });
            // Wide enough for either of its two labels, so it doesn't jump when the text changes.
            int wide = Math.Max(updateButton.Width, Canvas.Measure(L.T("Installer la version 00.00.00"), Theme.BodyBold).Width + Theme.Px(28));
            updateButton.Left -= wide - updateButton.Width;
            updateButton.Width = wide;
            updateNote = b.Note("");
            // The download's progress, under the button, only while an update is coming in.
            updateBar = new Bar(updateButton.Width);
            updateBar.Location = new Point(updateButton.Left, updateNote.Top + (updateNote.Height - updateBar.Height) / 2);
            updateBar.Visible = false;
            Controls.Add(updateBar);
            b.Button(L.T("Nouveautés de cette version"), L.T("Voir"), delegate { WhatsNew.Show(app.Window, null); });
            b.Toggle(L.T("Chercher les mises à jour au démarrage"), app.AutoCheckUpdates, delegate(bool on) { app.AutoCheckUpdates = on; });
            b.Button(L.T("Réglages et journaux"), L.T("Ouvrir le dossier"), delegate
            {
                try { Process.Start("explorer.exe", "\"" + app.DataDir + "\""); } catch { }
            });
            Btn export = new Btn(L.T("Exporter"), BtnKind.Outline), import = new Btn(L.T("Importer"), BtnKind.Outline);
            export.Click += delegate { ExportSettings(); };
            import.Click += delegate { ImportSettings(); };
            b.Row(L.T("Réglages (sans comptes ni mots de passe)"), SettingsBuilder.Group(Theme.Px(8), export, import));
            b.Button(L.T("Sauvegardes automatiques des réglages"), L.T("Restaurer…"), RestoreBackup);
            b.Note(L.T("Une copie est gardée à chaque lancement de Deck (les 10 dernières)."));
            ShowUpdateState();
            app.UpdateChanged += ShowUpdateState;

            Control spacer = new Control();
            spacer.Bounds = new Rectangle(0, b.Bottom, 1, Theme.Px(24));
            Controls.Add(spacer);
        }

        Control AppearanceButtons()
        {
            string current = app.Cfg.Get("app.Appearance", "system");
            string[] names = { L.T("Système"), L.T("Clair"), L.T("Sombre") };
            Control[] buttons = new Control[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string value = Theme.Appearances[i];
                Btn b = new Btn(names[i], BtnKind.Ghost);
                b.Checked = value == current;
                b.Click += delegate { ChangeTheme(value, app.Cfg.Get("app.Accent", Theme.DefaultAccent)); };
                buttons[i] = b;
            }
            return SettingsBuilder.Group(Theme.Px(2), buttons);
        }

        // Changing the language restarts Deck, so every page is built in the new one.
        Control LanguageButtons()
        {
            Control[] buttons = new Control[L.Codes.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                string code = L.Codes[i];
                Btn b = new Btn(L.Names[i], BtnKind.Ghost);
                b.Checked = code == L.Code;
                b.Click += delegate { BeginInvoke((MethodInvoker)delegate { app.SetLanguage(code); }); };
                buttons[i] = b;
            }
            return SettingsBuilder.Group(Theme.Px(2), buttons);
        }

        void ExportSettings()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = L.T("Exporter les réglages");
                dialog.Filter = L.T("Réglages Deck") + " (*.ini)|*.ini";
                dialog.FileName = "deck-settings.ini";
                if (dialog.ShowDialog(app.Window) != DialogResult.OK) return;
                try { app.Cfg.Export(dialog.FileName); }
                catch (Exception ex) { Dialogs.Info(app.Window, L.T("Exporter les réglages"), L.T("L'export a échoué\u00a0: ") + ex.Message); }
            }
        }

        // Puts back one of the copies Deck made of its settings at an earlier start.
        void RestoreBackup()
        {
            if (!System.IO.Directory.Exists(app.BackupDir) || System.IO.Directory.GetFiles(app.BackupDir, "settings-*.ini").Length == 0)
            {
                Dialogs.Info(app.Window, L.T("Restaurer une sauvegarde"), L.T("Il n'y a pas encore de sauvegarde."));
                return;
            }
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = L.T("Restaurer une sauvegarde");
                dialog.InitialDirectory = app.BackupDir;
                dialog.Filter = L.T("Réglages Deck") + " (*.ini)|*.ini";
                if (dialog.ShowDialog(app.Window) != DialogResult.OK) return;
                if (!Dialogs.Confirm(app.Window, L.T("Restaurer une sauvegarde"), L.T("Remplacer tous tes réglages actuels par ceux de cette sauvegarde\u00a0? Deck redémarre juste après. Les mots de passe enregistrés ne sont pas concernés."), L.T("Restaurer"), false)) return;
                try
                {
                    if (app.Cfg.RestoreFrom(dialog.FileName) == 0) Dialogs.Info(app.Window, L.T("Restaurer une sauvegarde"), L.T("Ce fichier ne contient aucun réglage Deck."));
                    else
                    {
                        app.Cfg.Freeze();
                        app.Restart();
                    }
                }
                catch (Exception ex) { Dialogs.Info(app.Window, L.T("Restaurer une sauvegarde"), L.T("La restauration a échoué\u00a0: ") + ex.Message); }
            }
        }

        void ImportSettings()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = L.T("Importer des réglages");
                dialog.Filter = L.T("Réglages Deck") + " (*.ini)|*.ini";
                if (dialog.ShowDialog(app.Window) != DialogResult.OK) return;
                if (!Dialogs.Confirm(app.Window, L.T("Importer des réglages"), L.T("Remplacer tes réglages actuels par ceux de ce fichier\u00a0? Deck redémarre juste après. Les comptes et les mots de passe ne sont pas concernés."), L.T("Importer"), false)) return;
                try
                {
                    if (app.Cfg.Import(dialog.FileName) == 0) Dialogs.Info(app.Window, L.T("Importer des réglages"), L.T("Ce fichier ne contient aucun réglage Deck."));
                    else app.Restart();
                }
                catch (Exception ex) { Dialogs.Info(app.Window, L.T("Importer des réglages"), L.T("L'import a échoué\u00a0: ") + ex.Message); }
            }
        }

        Control AccentSwatches()
        {
            string current = app.Cfg.Get("app.Accent", Theme.DefaultAccent);
            Control[] swatches = new Control[Theme.Accents.Length];
            for (int i = 0; i < swatches.Length; i++)
            {
                string value = Theme.Accents[i];
                Swatch s = new Swatch(Theme.AccentColor(value, Theme.Dark), value == current);
                s.Click += delegate { ChangeTheme(app.Cfg.Get("app.Appearance", "system"), value); };
                swatches[i] = s;
            }
            return SettingsBuilder.Group(Theme.Px(4), swatches);
        }

        // Changing the theme rebuilds this page, so it runs after the click has finished.
        void ChangeTheme(string appearance, string accent)
        {
            BeginInvoke((MethodInvoker)delegate { app.SetTheme(appearance, accent); });
        }

        void ShowStartupNote()
        {
            StartupState state = Startup.State();
            string last = app.Cfg.Get("app.LastAutoStart", "");
            string text = "";
            if (state == StartupState.DisabledInWindows) text = L.T("Désactivé dans les paramètres de démarrage de Windows. Réactive-le ici.");
            else if (state == StartupState.On) text = last.Length > 0 ? L.T("Dernier lancement par Windows : ") + last + "." : L.T("Windows n'a pas encore lancé Deck. Cette ligne se met à jour à la prochaine ouverture de session.");
            startupNote.Set(text, Tone.Dim);
        }

        // The update row: what the last check found, and a button that checks or installs.
        void ShowUpdateState()
        {
            if (IsDisposed) return;
            if (app.SourceCopy)
            {
                updateButton.Enabled = false;
                updateNote.Set(L.T("Copie de développement\u00a0: elle se met à jour avec build.ps1, pas depuis GitHub."), Tone.Dim);
                return;
            }
            updateButton.Text = app.Update != null ? L.T("Installer la version ") + app.Update.Version : L.T("Vérifier les mises à jour");
            updateButton.Invalidate();
            // While the bar shows, the note makes room for it.
            updateNote.Width = app.UpdateProgress >= 0 ? updateButton.Left - updateNote.Left - Theme.Px(12) : updateButton.Right - updateNote.Left;
            updateBar.Visible = app.UpdateProgress >= 0;
            if (app.UpdateProgress >= 0) updateBar.Value = app.UpdateProgress;
            updateNote.Set(app.UpdateStatus, Tone.Dim);
        }

        // A scrolling panel jumps to whichever control takes the keyboard focus, which would
        // open the page scrolled down to its first text box. It stays where the user put it.
        protected override Point ScrollToControl(Control activeControl) { return DisplayRectangle.Location; }

        protected override void Dispose(bool disposing)
        {
            if (disposing) app.UpdateChanged -= ShowUpdateState;
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleScrollBars(Handle, Theme.Dark);
        }
    }
}
