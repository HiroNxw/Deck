// Deck / Timers - the page: the timers with their countdown, restart, edit and a switch for
// each; Add timer, the floating countdown and the ready-made ROB RUN timers. Plus the dialog
// that adds or edits one.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class TimersPage : Panel
    {
        readonly TimersModule module;
        readonly DeckApp app;
        readonly Txt title, subtitle, listLabel, actionsLabel, gameLabel;
        readonly Btn add, widgetRow, addTax, addGrow, addReactor, addFreezer;
        readonly TimerList list = new TimerList();
        readonly TimerBoard board = new TimerBoard();
        readonly Btn viewList, viewBig, addQuick, settingsLink;
        readonly Control bottom = new Control();
        readonly System.Windows.Forms.Timer second = new System.Windows.Forms.Timer();

        public TimersPage(TimersModule module, DeckApp app)
        {
            this.module = module;
            this.app = app;
            BackColor = Theme.Bg;

            title = new Txt(L.T("Minuteurs"), Theme.Title, Tone.Normal);
            subtitle = new Txt(L.T("Des rappels. Quand l'un arrive à zéro : une notification et un son."), Theme.Soft, Tone.Dim);
            listLabel = new Txt(L.T("Minuteurs"), Theme.Label, Tone.Dim);
            list.Items = module.Items;
            list.Toggled += delegate(Reminder r) { module.SetOn(r, !r.On); };
            list.RestartRequested += delegate(Reminder r) { module.Restart(r); };
            list.EditRequested += delegate(Reminder r) { Edit(r, r.Kind); };
            board.Items = module.Items;
            board.Toggled += delegate(Reminder r) { module.SetOn(r, !r.On); };
            board.RestartRequested += delegate(Reminder r) { module.Restart(r); };
            board.EditRequested += delegate(Reminder r) { Edit(r, r.Kind); };

            // Top right: the two ways to show the timers, and a quick "add" for the large view,
            // whose page has no room for the rows that add one.
            viewBig = new Btn(L.T("Grand"), BtnKind.Ghost);
            viewList = new Btn(L.T("Liste"), BtnKind.Ghost);
            viewBig.Click += delegate { SetView(true); };
            viewList.Click += delegate { SetView(false); };
            addQuick = new Btn(L.T("Ajouter"), BtnKind.Outline);
            addQuick.Glyph = "\uE710";
            addQuick.Width = addQuick.PreferredWidth();
            addQuick.Click += delegate { ShowAddMenu(); };
            settingsLink = app.SettingsLink(module.Id);
            Controls.Add(viewBig); Controls.Add(viewList); Controls.Add(addQuick); Controls.Add(settingsLink); Controls.Add(board);

            actionsLabel = new Txt(L.T("Actions"), Theme.Label, Tone.Dim);
            add = Row(L.T("Ajouter un minuteur"), Reminder.Custom);
            widgetRow = new Btn("", BtnKind.Ghost);
            widgetRow.Glyph = "\uE718";
            widgetRow.AlignLeft = true;
            widgetRow.Height = Theme.Px(38);
            widgetRow.Click += delegate { module.WidgetOn = !module.WidgetOn; };
            Controls.Add(widgetRow);
            ShowWidgetState();
            gameLabel = new Txt("ROB RUN", Theme.Label, Tone.Dim);
            addTax = Row(L.T("Minuteur taxe (1 heure)"), Reminder.Tax);
            addGrow = Row(L.T("Minuteur drogue (table de culture, selon les modifications)"), Reminder.Grow);
            addReactor = Row(L.T("Minuteur réacteur (labo, selon le niveau du réacteur)"), Reminder.Reactor);
            addFreezer = Row(L.T("Minuteur congélateur (labo, selon les améliorations)"), Reminder.Freezer);
            AutoScroll = true;   // many timers scroll instead of running off the window

            Controls.Add(title); Controls.Add(subtitle); Controls.Add(listLabel); Controls.Add(list);
            Controls.Add(actionsLabel); Controls.Add(gameLabel); Controls.Add(bottom);
            DoLayout();

            module.Changed += OnChanged;
            second.Interval = 1000;   // the countdowns
            second.Tick += delegate { if (Visible) { list.Invalidate(); board.Invalidate(); } };
            second.Start();
        }

        // A full-width "+ ..." row that opens the dialog for a new timer of that kind.
        Btn Row(string text, string kind)
        {
            Btn b = new Btn(text, BtnKind.Ghost);
            b.Glyph = "";
            b.AlignLeft = true;
            b.Height = Theme.Px(38);
            b.Click += delegate { Edit(null, kind); };
            Controls.Add(b);
            return b;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                module.Changed -= OnChanged;
                second.Dispose();
            }
            base.Dispose(disposing);
        }

        // The row that shows or hides the floating countdown says which of the two it will do.
        void ShowWidgetState()
        {
            widgetRow.Text = module.WidgetOn ? L.T("Masquer le compte à rebours flottant") : L.T("Afficher le compte à rebours flottant");
            widgetRow.Invalidate();
        }

        void OnChanged()
        {
            if (IsDisposed) return;
            ShowWidgetState();
            DoLayout();
            list.Invalidate();
            board.Invalidate();
        }

        // The large view's "Ajouter": everything the list view's rows offer, in a menu.
        void ShowAddMenu()
        {
            TrayMenu menu = new TrayMenu();
            menu.Item("\uE710", L.T("Minuteur personnalisé"), delegate { Edit(null, Reminder.Custom); });
            menu.Label("ROB RUN");
            menu.Item("\uE710", L.T("Taxe (1 heure)"), delegate { Edit(null, Reminder.Tax); });
            menu.Item("\uE710", L.T("Drogue (table de culture)"), delegate { Edit(null, Reminder.Grow); });
            menu.Item("\uE710", L.T("Réacteur (labo)"), delegate { Edit(null, Reminder.Reactor); });
            menu.Item("\uE710", L.T("Congélateur (labo)"), delegate { Edit(null, Reminder.Freezer); });
            menu.Separator();
            menu.Item("\uE718", module.WidgetOn ? L.T("Masquer le compte à rebours flottant") : L.T("Afficher le compte à rebours flottant"), delegate { module.WidgetOn = !module.WidgetOn; });
            new TrayPopup(menu, Look.For(Theme.Scale)).ShowBelow(addQuick);
        }

        void SetView(bool big)
        {
            if (module.BigView == big) return;
            module.BigView = big;
            AutoScrollPosition = new Point(0, 0);
            DoLayout();
        }

        // timer: the one to change, or null to add one of the given kind.
        void Edit(Reminder timer, string kind)
        {
            // A new timer goes at the end of the list, so that is where its shortcut will be registered.
            int index = timer == null ? module.Items.Count : module.Items.IndexOf(timer);
            using (TimerDialog dialog = new TimerDialog(timer, kind, app.Hotkeys, TimersModule.HotkeyId(index)))
            {
                if (dialog.ShowOver(app.Window) != DialogResult.OK) return;
                if (dialog.Removed) module.Remove(timer);
                else if (timer == null) module.Add(dialog.TimerName, dialog.Minutes, kind, dialog.Mods, dialog.Repeat, dialog.Hotkey, dialog.Count);
                else module.Update(timer, dialog.TimerName, dialog.Minutes, dialog.Mods, dialog.Repeat, dialog.Hotkey, dialog.Count);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || addFreezer == null || widgetRow == null || viewBig == null || Width < 50) return;
            int m = Theme.Px(28), w = Math.Min(ClientSize.Width - 2 * m, Theme.Px(560));
            int inset = Theme.Px(10);
            // The large view needs timers to show; with none, the list and its "add" rows are shown.
            bool big = module.BigView && module.Items.Count > 0;
            int top = big ? 0 : AutoScrollPosition.Y;   // 0, or negative once the page is scrolled down
            title.Location = new Point(m, top + Theme.Px(22));
            subtitle.Location = new Point(m, title.Bottom + Theme.Px(4));

            viewBig.SetChecked(module.BigView);
            viewList.SetChecked(!module.BigView);
            int right = ClientSize.Width - m;
            viewList.Location = new Point(right - viewList.Width, top + Theme.Px(20));
            viewBig.Location = new Point(viewList.Left - Theme.Px(2) - viewBig.Width, viewList.Top);
            addQuick.Location = new Point(viewBig.Left - Theme.Px(12) - addQuick.Width, viewList.Top);
            settingsLink.Location = new Point((big ? addQuick.Left : viewBig.Left) - Theme.Px(8) - settingsLink.Width, viewList.Top);
            addQuick.Visible = big;
            PageHead.PlaceSubtitle(title, subtitle, m, settingsLink, addQuick, viewBig, viewList);

            foreach (Control c in new Control[] { listLabel, list, actionsLabel, add, widgetRow, gameLabel, addTax, addGrow, addReactor, addFreezer, bottom }) c.Visible = !big;
            board.Visible = big;
            addQuick.Visible = big;
            if (big)
            {
                int boardTop = subtitle.Bottom + Theme.Px(22);
                board.Bounds = new Rectangle(m, boardTop, Math.Max(100, ClientSize.Width - 2 * m), Math.Max(Theme.Px(160), ClientSize.Height - boardTop - Theme.Px(26)));
                return;
            }

            int y = subtitle.Bottom + Theme.Px(26);
            listLabel.Location = new Point(m, y);
            y = listLabel.Bottom + Theme.Px(8);
            list.Bounds = new Rectangle(m - inset, y, w + 2 * inset, list.PreferredHeight());
            y = list.Bottom + Theme.Px(16);

            actionsLabel.Location = new Point(m, y);
            y = actionsLabel.Bottom + Theme.Px(8);
            add.Bounds = new Rectangle(m - inset, y, w + 2 * inset, add.Height);
            widgetRow.Bounds = new Rectangle(m - inset, add.Bottom + Theme.Px(2), w + 2 * inset, widgetRow.Height);
            y = widgetRow.Bottom + Theme.Px(16);

            gameLabel.Location = new Point(m, y);
            y = gameLabel.Bottom + Theme.Px(8);
            foreach (Btn row in new Btn[] { addTax, addGrow, addReactor, addFreezer })
            {
                row.Bounds = new Rectangle(m - inset, y, w + 2 * inset, row.Height);
                y = row.Bottom + Theme.Px(2);
            }
            bottom.Bounds = new Rectangle(0, y, 1, Theme.Px(20));   // room under the last row when the page scrolls
        }

        // A scrolling panel jumps to whichever control takes the focus; this one stays put.
        protected override Point ScrollToControl(Control activeControl) { return DisplayRectangle.Location; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleScrollBars(Handle, Theme.Dark);
        }
    }

    // What the icons of a timer's row or card do, for the label that appears under the mouse.
    static class TimerHints
    {
        public static string For(Reminder r, bool restart, bool pencil, bool toggle)
        {
            if (restart) return L.T("Relancer maintenant");
            if (pencil) return L.T("Modifier ou supprimer");
            if (toggle) return r.On ? L.T("Arrêter ce minuteur") : L.T("Remettre en marche");
            return null;
        }
    }

    // One row per timer: a dot (green while running, yellow when ready), the name, its length,
    // the time left, then restart, edit and an on/off switch.
    class TimerList : Canvas
    {
        const int None = 0, Restart = 1, Pencil = 2, Toggle = 3;

        public List<Reminder> Items = new List<Reminder>();
        public event Action<Reminder> Toggled, RestartRequested, EditRequested;

        int hoverRow = -1, hoverPart = None;

        static int RowH { get { return Theme.Px(44); } }

        public int PreferredHeight() { return Math.Max(1, Items.Count) * RowH; }

        Rectangle PartRect(int row, int part)
        {
            int top = row * RowH, s = Theme.Px(30), right = Width - Theme.Px(8);
            Size sw = new Size(Theme.Px(36), Theme.Px(20));
            if (part == Toggle) return new Rectangle(right - sw.Width, top + (RowH - sw.Height) / 2, sw.Width, sw.Height);
            int x = right - sw.Width - Theme.Px(10) - s;
            if (part == Restart) x -= s + Theme.Px(2);
            return new Rectangle(x, top + (RowH - s) / 2, s, s);
        }

        void Track(Point p)
        {
            int row = Items.Count > 0 && p.Y >= 0 && p.X >= 0 && p.X < Width ? p.Y / RowH : -1;
            if (row >= Items.Count) row = -1;
            int part = None;
            for (int k = Restart; row >= 0 && k <= Toggle; k++)
            {
                if (PartRect(row, k).Contains(p)) part = k;
            }
            if (row == hoverRow && part == hoverPart) return;
            hoverRow = row;
            hoverPart = part;
            Cursor = part != None ? Cursors.Hand : Cursors.Default;
            Hint.Set(this, row < 0 ? null : TimerHints.For(Items[row], part == Restart, part == Pencil, part == Toggle));
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Track(e.Location); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Track(new Point(-1, -1)); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Track(e.Location);
            Hint.Clear();
            if (e.Button != MouseButtons.Left || hoverRow < 0) return;
            Reminder r = Items[hoverRow];
            if (hoverPart == Toggle && Toggled != null) Toggled(r);
            else if (hoverPart == Restart && RestartRequested != null) RestartRequested(r);
            else if (hoverPart == Pencil && EditRequested != null) EditRequested(r);
        }

        void Icon(Graphics g, int row, int part, string glyph)
        {
            Rectangle r = PartRect(row, part);
            bool lit = row == hoverRow && part == hoverPart;
            if (lit) Theme.FillRound(g, Theme.Muted, r, Theme.Px(6));
            Size gs = Measure(g, glyph, Theme.Icons);
            DrawStr(g, glyph, Theme.Icons, lit ? Theme.Text : Theme.TextDim, r.X + (r.Width - gs.Width) / 2, r.Y + (r.Height - gs.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int pad = Theme.Px(10);

            if (Items.Count == 0)
            {
                Size s = Measure(g, L.T("Aucun minuteur pour l'instant. Ajoutes-en un ci-dessous."), Theme.Body);
                DrawStr(g, L.T("Aucun minuteur pour l'instant. Ajoutes-en un ci-dessous."), Theme.Body, Theme.TextDim, pad, (RowH - s.Height) / 2);
                return;
            }

            DateTime now = DateTime.Now;
            for (int i = 0; i < Items.Count; i++)
            {
                Reminder r = Items[i];
                int top = i * RowH;
                if (i == hoverRow) Theme.FillRound(g, Theme.Mix(Theme.Bg, Theme.Muted, 0.6f), new Rectangle(0, top + 1, Width - 1, RowH - 3), Theme.Px(6));

                int d = Theme.Px(8);
                Color dot = !r.On ? Theme.Faint : r.Ready ? Theme.Yellow : Theme.Green;
                using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, pad + Theme.Px(2), top + (RowH - d) / 2, d, d);

                // Right side first, so the name knows how much room is left.
                Rectangle restart = PartRect(i, Restart);
                string left = !r.On ? L.T("Arrêté") : r.Ready ? L.T("Prêt") : r.Left(now);
                Size ls = Measure(g, left, Theme.Body);
                int leftX = restart.X - Theme.Px(14) - ls.Width;
                DrawStr(g, left, Theme.Body, !r.On ? Theme.TextDim : r.Ready ? Theme.Yellow : Theme.Text, leftX, top + (RowH - ls.Height) / 2 - 1);
                Icon(g, i, Restart, "");
                Icon(g, i, Pencil, "");
                Switch.Draw(g, PartRect(i, Toggle), r.On);

                int x = pad + Theme.Px(24), right = leftX - Theme.Px(12);
                Size ns = Measure(g, r.Label, Theme.BodyBold);
                int nameW = Math.Min(ns.Width, right - x);
                DrawStr(g, r.Label, Theme.BodyBold, r.On ? Theme.Text : Theme.TextDim, new Rectangle(x, top + (RowH - ns.Height) / 2 - 1, nameW, ns.Height));
                x += nameW + Theme.Px(10);
                if (right - x > Theme.Px(30))
                {
                    string detail = r.Length() + (r.Repeat ? L.T(", en boucle") : "") + (r.Hotkey.Length > 0 ? "  ·  " + Hotkeys.Display(r.Hotkey) : "");
                    Size es = Measure(g, detail, Theme.Soft);
                    DrawStr(g, detail, Theme.Soft, Theme.TextDim, new Rectangle(x, top + (RowH - es.Height) / 2 - 1, right - x, es.Height));
                }
            }
        }
    }

    // Adds a timer, or changes or removes one. A ready-made ROB RUN timer also shows its choices
    // (the grow table's modifications, the reactor's tier, the freezer's upgrades): ticking
    // them works out the minutes.
    class TimerDialog : DialogForm
    {
        readonly TextInput name, amount, count;
        readonly Btn minutes, hours;
        readonly Txt fixedLength;
        readonly Btn[] mods;
        readonly string kind;
        readonly Switch repeat;
        readonly HotkeyBox hotkey;
        readonly Para error;
        readonly Hotkeys hotkeys;   // to check that a shortcut is free; null in the self check
        readonly string hotkeyId;   // the id this timer's shortcut is registered under

        // What was entered, once the dialog closed with OK.
        public string TimerName = "", Hotkey = "";
        public int Minutes, Mods, Count = 1;
        public bool Repeat, Removed;

        public TimerDialog(Reminder editing, string kind) : this(editing, kind, null, "") { }

        // editing: the timer to change, or null to add one. kind: one of Reminder's kinds.
        public TimerDialog(Reminder editing, string kind, Hotkeys hotkeys, string hotkeyId) : base(editing == null ? L.T("Ajouter un minuteur") : L.T("Modifier le minuteur"))
        {
            this.hotkeys = hotkeys;
            this.hotkeyId = hotkeyId;
            int m = Theme.Px(22), width = Theme.Px(470), inner = width - 2 * m;
            int y = m;
            this.kind = kind;
            string[] options = RobRun.Options(kind);
            mods = new Btn[options.Length];

            y = Caption(L.T("Nom"), m, y);
            name = new TextInput(inner);
            name.Box.MaxLength = 40;
            name.Location = new Point(m, y);
            Controls.Add(name);
            y = name.Bottom + Theme.Px(14);

            if (options.Length > 0)
            {
                y = Caption(RobRun.OptionsCaption(kind), m, y);
                int x = m, either = RobRun.EitherOr(kind);
                for (int i = 0; i < mods.Length; i++)
                {
                    Btn b = new Btn(options[i], BtnKind.Outline);
                    int index = i;
                    b.Width = b.PreferredWidth() - Theme.Px(8);
                    if (x > m && x + b.Width > m + inner)   // the row is full: go on below
                    {
                        x = m;
                        y += Theme.Px(32) + Theme.Px(6);
                    }
                    b.Location = new Point(x, y);
                    b.Click += delegate
                    {
                        if (index < either)
                        {
                            for (int k = 0; k < either; k++) mods[k].SetChecked(k == index);   // one tier at a time
                        }
                        else b.SetChecked(!b.Checked);
                        ShowMinutes(RobRun.Minutes(this.kind, TickedMods()));
                    };
                    Controls.Add(b);
                    mods[i] = b;
                    x += b.Width + Theme.Px(6);
                }
                y += Theme.Px(32) + Theme.Px(14);
            }

            y = Caption(RobRun.LengthCaption(kind), m, y);
            amount = new TextInput(Theme.Px(84));
            amount.Box.MaxLength = 5;
            amount.Location = new Point(m, y);
            Controls.Add(amount);
            minutes = new Btn(L.T("minutes"), BtnKind.Ghost);
            hours = new Btn(L.T("heures"), BtnKind.Ghost);
            minutes.Location = new Point(amount.Right + Theme.Px(10), y + (amount.Height - minutes.Height) / 2);
            hours.Location = new Point(minutes.Right + Theme.Px(2), minutes.Top);
            minutes.Click += delegate { SetUnit(false); };
            hours.Click += delegate { SetUnit(true); };
            Controls.Add(minutes); Controls.Add(hours);
            // A ready-made timer's length is the game's, worked out from the choices above: it is
            // shown, not typed. Only a custom timer has a length to enter.
            fixedLength = new Txt("", Theme.BodyBold, Tone.Normal);
            fixedLength.Location = new Point(m, y + (amount.Height - fixedLength.Height) / 2);
            Controls.Add(fixedLength);
            bool typed = kind == Reminder.Custom;
            amount.Visible = typed; minutes.Visible = typed; hours.Visible = typed;
            fixedLength.Visible = !typed;
            y = amount.Bottom + Theme.Px(14);

            // Several of the same thing on one clock (three grow tables started together).
            Txt countLabel = new Txt(L.T("Combien en même temps (affiché ×3)"), Theme.Body, Tone.Normal);
            count = new TextInput(Theme.Px(60));
            count.Box.MaxLength = 2;
            count.Value = (editing != null ? editing.Count : 1).ToString();
            countLabel.Location = new Point(m, y + (count.Height - countLabel.Height) / 2);
            count.Location = new Point(width - m - count.Width, y);
            Controls.Add(countLabel); Controls.Add(count);
            y = count.Bottom + Theme.Px(14);

            Txt repeatLabel = new Txt(L.T("Relancer automatiquement"), Theme.Body, Tone.Normal);
            repeat = new Switch(false);
            repeatLabel.Location = new Point(m, y + (repeat.Height - repeatLabel.Height) / 2);
            repeat.Location = new Point(width - m - repeat.Width, y);
            Controls.Add(repeatLabel); Controls.Add(repeat);
            y = repeat.Bottom + Theme.Px(4);
            Txt repeatNote = new Txt(L.T("Désactivé : il reste sur Prêt jusqu'à ce que tu le relances."), Theme.Sub, Tone.Dim);
            repeatNote.Location = new Point(m, y);
            Controls.Add(repeatNote);
            y = repeatNote.Bottom + Theme.Px(14);

            y = Caption(L.T("Raccourci pour relancer (facultatif)"), m, y);
            hotkey = new HotkeyBox(Theme.Px(190));
            hotkey.Combo = editing != null ? editing.Hotkey : "";
            hotkey.Location = new Point(m, y);
            Controls.Add(hotkey);
            Txt hotkeyNote = new Txt(L.T("Clique, puis appuie sur les touches."), Theme.Sub, Tone.Dim);
            hotkeyNote.Location = new Point(hotkey.Right + Theme.Px(12), y + (hotkey.Height - hotkeyNote.Height) / 2);
            Controls.Add(hotkeyNote);
            y = hotkey.Bottom + Theme.Px(10);

            // Starting values: the timer being edited, or the defaults for its kind.
            int startMods = editing != null ? editing.Mods : RobRun.DefaultMods(kind);
            int startMinutes = kind != Reminder.Custom ? RobRun.Minutes(kind, startMods) : editing != null ? editing.Minutes : 60;
            name.Value = editing != null ? editing.Name : RobRun.DefaultName(kind);
            if (kind == Reminder.Custom) name.Placeholder = L.T("Rappel de quoi\u00a0?");
            repeat.Checked = editing != null ? editing.Repeat : kind == Reminder.Custom;
            for (int i = 0; i < mods.Length; i++) mods[i].Checked = (startMods & (1 << i)) != 0;
            ShowMinutes(startMinutes);

            error = Paragraph("", m, y, inner, Tone.Error);
            y += Theme.Px(30);

            Btn save = new Btn(L.T("Enregistrer"), BtnKind.Primary);
            Btn cancel = new Btn(L.T("Annuler"), BtnKind.Outline);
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
                Btn remove = new Btn(L.T("Supprimer"), BtnKind.Ghost);
                remove.Glyph = "";
                remove.Width = remove.PreferredWidth();
                remove.Location = new Point(m - Theme.Px(6), y);
                remove.Click += delegate { Removed = true; DialogResult = DialogResult.OK; };
                Controls.Add(remove);
            }
            ClientSize = new Size(width, y + save.Height + m);
        }

        // A field label; returns where the field below it goes.
        int Caption(string text, int x, int y)
        {
            Txt t = new Txt(text, Theme.Body, Tone.Normal);
            t.Location = new Point(x, y);
            Controls.Add(t);
            return t.Bottom + Theme.Px(6);
        }

        int TickedMods()
        {
            int value = 0;
            for (int i = 0; i < mods.Length; i++)
            {
                if (mods[i] != null && mods[i].Checked) value |= 1 << i;
            }
            return value;
        }

        // Puts a length in the box: in hours when it is a whole number of them, else in minutes.
        void ShowMinutes(int total)
        {
            bool inHours = total % 60 == 0;
            amount.Value = (inHours ? total / 60 : total).ToString();
            SetUnit(inHours);
            fixedLength.Set(Reminder.LengthText(total), Tone.Normal);
            fixedLength.Fit();
        }

        void SetUnit(bool inHours)
        {
            hours.SetChecked(inHours);
            minutes.SetChecked(!inHours);
        }

        void Save()
        {
            string n = name.Value.Trim();
            int value;
            if (n.IndexOf('|') >= 0) { error.Set(L.T("Le nom ne peut pas contenir le caractère |.")); return; }
            if (kind != Reminder.Custom) value = RobRun.Minutes(kind, TickedMods());
            else if (!int.TryParse(amount.Value.Trim(), out value) || value < 1) { error.Set(L.T("Saisis un nombre entier, 1 ou plus.")); return; }
            int howMany;
            if (count.Value.Trim().Length == 0) howMany = 1;
            else if (!int.TryParse(count.Value.Trim(), out howMany) || howMany < 1) { error.Set(L.T("Le nombre doit être un entier, 1 ou plus.")); return; }
            long total = kind != Reminder.Custom ? value : (long)value * (hours.Checked ? 60 : 1);
            if (total > TimersModule.MaxMinutes) { error.Set(L.T("Un minuteur ne peut pas dépasser 7 jours.")); return; }
            string combo = hotkey.Combo;
            if (hotkeys != null && combo.Length > 0 && !hotkeys.IsFree(combo, hotkeyId)) { error.Set(L.T("Raccourci déjà pris par Deck ou un autre programme.")); return; }
            // No name given: it is named after its length ("Minuteur 45 min").
            TimerName = n.Length > 0 ? n : L.T("Minuteur") + " " + Reminder.LengthText((int)total);
            Hotkey = combo;
            Count = howMany;
            Minutes = (int)total;
            Mods = TickedMods();
            Repeat = repeat.Checked;
            DialogResult = DialogResult.OK;
        }
    }
}
