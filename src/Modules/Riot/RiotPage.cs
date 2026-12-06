// Deck / Riot - the accounts page: the saved accounts (click one to switch), Add account, the
// game to open after sign-in, and what the last switch did.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class RiotPage : Control
    {
        readonly RiotModule module;
        readonly DeckApp app;
        readonly Txt title, subtitle, accountsLabel, actionsLabel, openLabel, status;
        readonly Btn add;
        readonly Rule rule = new Rule();
        readonly AccountList list = new AccountList();
        readonly List<Btn> launchButtons = new List<Btn>();
        readonly List<string> launchIds = new List<string>();

        public RiotPage(RiotModule module, DeckApp app)
        {
            this.module = module;
            this.app = app;
            BackColor = Theme.Bg;

            title = new Txt("Comptes Riot", Theme.Title, Tone.Normal);
            subtitle = new Txt("Clique sur un compte pour fermer le jeu, relancer le Riot Client et s'y connecter.", Theme.Soft, Tone.Dim);
            accountsLabel = new Txt("Comptes", Theme.Label, Tone.Dim);
            list.Picked += delegate(Account a) { module.SwitchTo(a.Nickname); };
            list.EditRequested += Edit;
            actionsLabel = new Txt("Actions", Theme.Label, Tone.Dim);
            add = new Btn("Ajouter un compte", BtnKind.Ghost);
            add.Glyph = "";
            add.AlignLeft = true;
            add.Height = Theme.Px(38);
            add.Click += delegate { Edit(null); };
            openLabel = new Txt("Ouvrir :", Theme.Body, Tone.Dim);
            status = new Txt("", Theme.Body, Tone.Dim);

            Controls.Add(title); Controls.Add(subtitle); Controls.Add(accountsLabel); Controls.Add(list);
            Controls.Add(actionsLabel); Controls.Add(add); Controls.Add(rule); Controls.Add(openLabel); Controls.Add(status);
            BuildLaunchButtons();
            Reload();
            module.Changed += ShowState;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) module.Changed -= ShowState;
            base.Dispose(disposing);
        }

        // "Aucun" (none) plus one button per installed Riot game: VAL, LOL, TFT…
        void BuildLaunchButtons()
        {
            AddLaunchButton("Aucun", "");
            List<RiotGame> games = RiotInstall.InstalledGames();
            games.Sort(delegate(RiotGame a, RiotGame b) { return Rank(a).CompareTo(Rank(b)); });
            foreach (RiotGame game in games)
            {
                if (RiotInstall.LaunchArguments(game.Id) != null) AddLaunchButton(ShortName(game), game.Id);
            }
        }

        static readonly string[] Products = { "valorant", "league_of_legends", "teamfighttactics", "bacon", "lion" };
        static readonly string[] ShortNames = { "VAL", "LOL", "TFT", "LoR", "2XKO" };

        static string Product(RiotGame game) { return game.Id.Substring(0, Math.Max(0, game.Id.LastIndexOf('.'))); }
        static string Patchline(RiotGame game) { return game.Id.Substring(game.Id.LastIndexOf('.') + 1); }

        // Known games first, in a fixed order, the live version before test versions.
        static int Rank(RiotGame game)
        {
            int known = Array.IndexOf(Products, Product(game));
            return (known < 0 ? Products.Length : known) * 2 + (Patchline(game) == "live" ? 0 : 1);
        }

        // "VAL", "LOL", "LOL PBE"; a game Deck doesn't know keeps its full name.
        static string ShortName(RiotGame game)
        {
            int known = Array.IndexOf(Products, Product(game));
            if (known < 0) return game.Name;
            return Patchline(game) == "live" ? ShortNames[known] : ShortNames[known] + " " + Patchline(game).ToUpperInvariant();
        }

        void AddLaunchButton(string text, string id)
        {
            Btn b = new Btn(text, BtnKind.Ghost);
            b.Height = Theme.Px(30);
            b.Width = b.PreferredWidth() - Theme.Px(4);
            b.Click += delegate { module.Launch = id; ShowState(); };
            launchButtons.Add(b);
            launchIds.Add(id);
            Controls.Add(b);
        }

        // Reads the saved accounts again (after adding, editing or removing one).
        void Reload()
        {
            list.Items = module.Store.List();
            ShowState();
            DoLayout();
        }

        void ShowState()
        {
            if (IsDisposed) return;
            list.LastUsed = module.LastAccount;
            list.ShowUsernames = module.ShowUsernames;
            list.Enabled = !module.Busy;
            list.Invalidate();
            add.Enabled = !module.Busy;

            string launch = module.Launch;
            if (!launchIds.Contains(launch)) launch = "";
            for (int i = 0; i < launchButtons.Count; i++) launchButtons[i].SetChecked(launchIds[i] == launch);
            status.Set(module.Status, module.StatusIsError ? Tone.Error : Tone.Dim);
        }

        void Edit(Account account)
        {
            using (AccountDialog dialog = new AccountDialog(module.Store, account))
            {
                if (dialog.ShowOver(app.Window) != DialogResult.OK) return;
                if (account != null && module.LastAccount == account.Nickname) module.LastAccount = dialog.SavedNickname;
            }
            Reload();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || Width < 50) return;
            int m = Theme.Px(28), w = Math.Min(ClientSize.Width - 2 * m, Theme.Px(560));
            int inset = Theme.Px(10);   // rows reach this far left of the labels, so their text lines up with them
            title.Location = new Point(m, Theme.Px(22));
            subtitle.Location = new Point(m, title.Bottom + Theme.Px(4));

            int y = subtitle.Bottom + Theme.Px(26);
            accountsLabel.Location = new Point(m, y);
            y = accountsLabel.Bottom + Theme.Px(8);
            list.Bounds = new Rectangle(m - inset, y, w + 2 * inset, list.PreferredHeight());
            y = list.Bottom + Theme.Px(16);

            actionsLabel.Location = new Point(m, y);
            y = actionsLabel.Bottom + Theme.Px(8);
            add.Bounds = new Rectangle(m - inset, y, w + 2 * inset, add.Height);
            y = add.Bottom + Theme.Px(14);

            rule.Bounds = new Rectangle(m, y, w, 1);
            y += Theme.Px(14);
            int bh = launchButtons[0].Height;
            openLabel.Location = new Point(m, y + (bh - openLabel.Height) / 2);
            int x = m + w;
            for (int i = launchButtons.Count - 1; i >= 0; i--)
            {
                x -= launchButtons[i].Width;
                launchButtons[i].Location = new Point(x, y);
                x -= Theme.Px(2);
            }
            y += bh + Theme.Px(20);
            status.Bounds = new Rectangle(m, y, Math.Max(50, ClientSize.Width - 2 * m), status.Height);
        }
    }

    // The saved accounts, one row each: a dot (green for the account used last), the nickname,
    // the username, and a pencil. Clicking a row switches to it; the pencil edits it.
    class AccountList : Canvas
    {
        public List<Account> Items = new List<Account>();
        public string LastUsed = "";
        public bool ShowUsernames = true;
        public event Action<Account> Picked, EditRequested;

        int hoverRow = -1;
        bool hoverEdit;

        static int RowH { get { return Theme.Px(40); } }

        public int PreferredHeight() { return Math.Max(1, Items.Count) * RowH; }

        Rectangle EditRect(int row)
        {
            int s = Theme.Px(30);
            return new Rectangle(Width - Theme.Px(6) - s, row * RowH + (RowH - s) / 2, s, s);
        }

        void Track(Point p)
        {
            int row = Items.Count > 0 && p.Y >= 0 && p.X >= 0 && p.X < Width ? p.Y / RowH : -1;
            if (row >= Items.Count) row = -1;
            bool edit = row >= 0 && EditRect(row).Contains(p);
            if (row == hoverRow && edit == hoverEdit) return;
            hoverRow = row;
            hoverEdit = edit;
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Track(e.Location); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Track(new Point(-1, -1)); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Track(e.Location);
            if (e.Button != MouseButtons.Left || hoverRow < 0) return;
            Account account = Items[hoverRow];
            if (hoverEdit) { if (EditRequested != null) EditRequested(account); }
            else if (Picked != null) Picked(account);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int pad = Theme.Px(10);

            if (Items.Count == 0)
            {
                Size s = Measure(g, "Aucun compte pour l'instant. Ajoutes-en un ci-dessous.", Theme.Body);
                DrawStr(g, "Aucun compte pour l'instant. Ajoutes-en un ci-dessous.", Theme.Body, Theme.TextDim, pad, (RowH - s.Height) / 2);
                return;
            }

            for (int i = 0; i < Items.Count; i++)
            {
                Account account = Items[i];
                int top = i * RowH;
                if (i == hoverRow && Enabled) Theme.FillRound(g, Theme.Mix(Theme.Bg, Theme.Muted, 0.6f), new Rectangle(0, top + 1, Width - 1, RowH - 3), Theme.Px(6));

                int d = Theme.Px(8);
                using (SolidBrush b = new SolidBrush(account.Nickname == LastUsed ? Theme.Green : Theme.Faint)) g.FillEllipse(b, pad + Theme.Px(2), top + (RowH - d) / 2, d, d);

                int x = pad + Theme.Px(24), right = Width - Theme.Px(44);
                Size ns = Measure(g, account.Nickname, Theme.BodyBold);
                int nameW = Math.Min(ns.Width, right - x);
                DrawStr(g, account.Nickname, Theme.BodyBold, Enabled ? Theme.Text : Theme.TextDim, new Rectangle(x, top + (RowH - ns.Height) / 2 - 1, nameW, ns.Height));
                x += nameW + Theme.Px(10);
                if (ShowUsernames && account.Username.Length > 0 && right - x > Theme.Px(30))
                {
                    Size us = Measure(g, account.Username, Theme.Soft);
                    DrawStr(g, account.Username, Theme.Soft, Theme.TextDim, new Rectangle(x, top + (RowH - us.Height) / 2 - 1, right - x, us.Height));
                }

                Rectangle er = EditRect(i);
                bool lit = i == hoverRow && hoverEdit && Enabled;
                if (lit) Theme.FillRound(g, Theme.Muted, er, Theme.Px(6));
                Size gs = Measure(g, "", Theme.Icons);
                DrawStr(g, "", Theme.Icons, lit ? Theme.Text : Theme.TextDim, er.X + (er.Width - gs.Width) / 2, er.Y + (er.Height - gs.Height) / 2);
            }
        }
    }
}
