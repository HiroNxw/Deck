// Deck / ROB RUN - the page: a calculator for each way of making money in the game (plants,
// laboratory, settlements) and the countdown to the server wipe. The figures of the game and the
// sums are in RobRunCalc.cs; the page only asks how many of each thing the user has.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class RobRunPage : Panel
    {
        static readonly string[] TabIds = { "plants", "lab", "settlements", "wipe" };

        readonly RobRunModule module;
        readonly Txt title, subtitle, notorietyLabel;
        readonly Btn settingsLink, wipeChip;
        readonly Btn[] tabButtons, notoriety = new Btn[5];
        readonly RobRunTab[] tabs;
        readonly Control bottom = new Control();
        readonly Timer refresh = new Timer();

        public RobRunPage(RobRunModule module)
        {
            this.module = module;
            BackColor = Theme.Bg;
            AutoScroll = true;

            title = new Txt("ROB RUN", Theme.Title, Tone.Normal);
            subtitle = new Txt(L.T("Ce que rapportent tes plantes, ton labo et tes colonies. Rien n'est lu dans le jeu : tu indiques ce que tu as."), Theme.Soft, Tone.Dim);
            settingsLink = module.App.SettingsLink(module.Id);
            wipeChip = new Btn("", BtnKind.Ghost);
            wipeChip.Glyph = module.Glyph;
            wipeChip.Click += delegate { module.Tab = "wipe"; };

            string[] names = { L.T("Plantes"), L.T("Labo"), L.T("Colonies"), L.T("Wipe") };
            tabButtons = new Btn[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string id = TabIds[i];
                tabButtons[i] = new Btn(names[i], BtnKind.Ghost);
                tabButtons[i].Width = tabButtons[i].PreferredWidth();
                tabButtons[i].Click += delegate { module.Tab = id; };
                Controls.Add(tabButtons[i]);
            }
            notorietyLabel = new Txt(L.T("Notoriété"), Theme.Body, Tone.Dim);
            for (int i = 0; i < notoriety.Length; i++)
            {
                int level = i + 1;
                notoriety[i] = new Btn(level.ToString(), BtnKind.Ghost);
                notoriety[i].Width = Theme.Px(34);
                notoriety[i].Click += delegate { module.Notoriety = level; };
                Controls.Add(notoriety[i]);
            }
            tabs = new RobRunTab[] { new PlantsTab(module), new LabTab(module), new SettlementsTab(module), new WipeTab(module) };

            Controls.Add(title); Controls.Add(subtitle); Controls.Add(settingsLink); Controls.Add(wipeChip); Controls.Add(notorietyLabel);
            foreach (RobRunTab tab in tabs) Controls.Add(tab);
            Controls.Add(bottom);

            ShowFigures();
            module.Changed += OnChanged;
            refresh.Interval = 5000;   // the countdown moves by the minute
            refresh.Tick += delegate { ShowFigures(); };
            refresh.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                module.Changed -= OnChanged;
                refresh.Dispose();
            }
            base.Dispose(disposing);
        }

        int Current
        {
            get
            {
                int i = Array.IndexOf(TabIds, module.Tab);
                return i < 0 ? 0 : i;
            }
        }

        void OnChanged()
        {
            if (IsDisposed) return;
            ShowFigures();
        }

        void ShowFigures()
        {
            if (IsDisposed) return;
            int current = Current;
            string chip = module.WipeKnown ? L.T("Wipe dans ") + RobRunCalc.Span(module.Wipe - DateTime.Now) : L.T("Indiquer l'âge du serveur");
            if (wipeChip.Text != chip)
            {
                wipeChip.Text = chip;
                wipeChip.Width = wipeChip.PreferredWidth();
                wipeChip.Invalidate();
            }
            for (int i = 0; i < tabs.Length; i++)
            {
                tabButtons[i].SetChecked(i == current);
                tabs[i].Visible = i == current;
            }
            // Notoriety only changes what the Fence and the Smuggler pay: plants and laboratory.
            bool sells = current < 2;
            notorietyLabel.Visible = sells;
            for (int i = 0; i < notoriety.Length; i++)
            {
                notoriety[i].Visible = sells;
                notoriety[i].SetChecked(i + 1 == module.Notoriety);
            }
            tabs[current].ShowFigures();
            DoLayout();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || tabs == null || bottom == null || Parent == null || Width < Theme.Px(300)) return;
            int m = Theme.Px(24), w = ClientSize.Width, top = AutoScrollPosition.Y;
            title.Location = new Point(m, top + Theme.Px(22));
            settingsLink.Location = new Point(w - m - settingsLink.Width, top + Theme.Px(20));
            wipeChip.Location = new Point(settingsLink.Left - Theme.Px(8) - wipeChip.Width, settingsLink.Top);
            PageHead.PlaceSubtitle(title, subtitle, m, wipeChip, settingsLink);

            int y = subtitle.Bottom + Theme.Px(18), x = m;
            foreach (Btn b in tabButtons)
            {
                b.Location = new Point(x, y);
                x = b.Right + Theme.Px(2);
            }
            x = w - m;
            for (int i = notoriety.Length - 1; i >= 0; i--)
            {
                x -= notoriety[i].Width;
                notoriety[i].Location = new Point(x, y);
                x -= Theme.Px(2);
            }
            notorietyLabel.Location = new Point(x - Theme.Px(8) - notorietyLabel.Width, y + (tabButtons[0].Height - notorietyLabel.Height) / 2);
            y = tabButtons[0].Bottom + Theme.Px(18);

            RobRunTab tab = tabs[Current];
            int width = Math.Max(100, w - 2 * m), room = ClientSize.Height - (y - top) - Theme.Px(20);
            int height = tab.Arrange(width, room);
            tab.Bounds = new Rectangle(m, y, width, height);
            bottom.Bounds = new Rectangle(0, tab.Bottom, 1, Theme.Px(20));
            // The panel works out how far it scrolls while the controls are still being moved;
            // once more now that they are all in place, or a tab that is shorter than the last
            // one keeps scrolling past its end.
            PerformLayout();
        }

        // A scrolling panel jumps to whichever control takes the focus; this one stays put.
        protected override Point ScrollToControl(Control activeControl) { return DisplayRectangle.Location; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleScrollBars(Handle, Theme.Dark);
        }
    }

    // ---------- the parts the calculators are made of ----------

    // A number with a minus and a plus button around it; it can be typed too.
    class CountBox : Control
    {
        readonly Btn minus = new Btn("\u2212", BtnKind.Outline), plus = new Btn("+", BtnKind.Outline);
        readonly TextInput box;
        readonly int max;
        int value;
        bool filling;

        public event Action<int> Changed;

        public CountBox(int max)
        {
            this.max = max;
            int side = Theme.Px(30);
            box = new TextInput(Theme.Px(58));
            box.Box.MaxLength = max.ToString().Length;
            box.Box.TextAlign = HorizontalAlignment.Center;
            minus.Size = new Size(side, box.Height);
            plus.Size = new Size(side, box.Height);
            minus.Location = new Point(0, 0);
            box.Location = new Point(side + Theme.Px(3), 0);
            plus.Location = new Point(box.Right + Theme.Px(3), 0);
            Size = new Size(plus.Right, box.Height);
            Controls.Add(minus); Controls.Add(box); Controls.Add(plus);
            minus.Click += delegate { Step(-1); };
            plus.Click += delegate { Step(1); };
            box.Box.TextChanged += delegate
            {
                int typed;
                if (filling || !int.TryParse(box.Value.Trim(), out typed) || typed < 0) return;
                typed = Math.Min(max, typed);
                if (typed == value) return;
                value = typed;
                if (Changed != null) Changed(value);
            };
            box.Box.LostFocus += delegate { Write(); };   // whatever was left in the box, the number is shown again
            Write();
        }

        // Shows a number without saying that it changed. The box is left alone while it is typed in.
        public void Show(int number)
        {
            value = Math.Max(0, Math.Min(max, number));
            if (!box.Box.Focused) Write();
        }

        void Write()
        {
            filling = true;
            if (box.Value != value.ToString()) box.Value = value.ToString();
            filling = false;
        }

        void Step(int by)
        {
            int next = Math.Max(0, Math.Min(max, value + by));
            if (next == value) return;
            value = next;
            Write();
            if (Changed != null) Changed(value);
        }
    }

    // An amount of money: "2 M", "200 k" or the whole number, read as it is typed.
    class MoneyBox : TextInput
    {
        double amount;
        bool filling;

        public event Action<double> Changed;

        public MoneyBox(int width) : base(width)
        {
            Box.TextChanged += delegate
            {
                double typed;
                if (filling || !RobRunCalc.ParseMoney(Value, out typed) || typed == amount) return;
                amount = typed;
                if (Changed != null) Changed(amount);
            };
            Box.LostFocus += delegate { Write(); };
        }

        public void Show(double value)
        {
            amount = value;
            if (!Box.Focused) Write();
        }

        void Write()
        {
            filling = true;
            string text = RobRunCalc.Money(amount);
            if (Value != text) Value = text;
            filling = false;
        }
    }

    // A coloured dot and a word: the name of a rarity.
    class DotText : Canvas
    {
        readonly Color dot;
        readonly string text;

        public DotText(Color dot, string text)
        {
            this.dot = dot;
            this.text = text;
            Size s = Measure(text, Theme.Sub);
            Size = new Size(s.Width + Theme.Px(16), s.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int d = Theme.Px(8);
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, 0, (Height - d) / 2, d, d);
            DrawStr(g, text, Theme.Sub, Theme.TextDim, d + Theme.Px(6), 0);
        }
    }

    // One calculator of the page.
    abstract class RobRunTab : Control
    {
        protected readonly RobRunModule module;
        string noteText = "";
        Para note;

        protected RobRunTab(RobRunModule module)
        {
            this.module = module;
            BackColor = Theme.Bg;
        }

        // The figures of the module, into the boxes and the tiles.
        public abstract void ShowFigures();

        // Places everything for this width, with this much height to fill; returns the height used.
        public abstract int Arrange(int width, int room);

        protected T Put<T>(T control) where T : Control { Controls.Add(control); return control; }
        protected Txt Caption(string text) { return Put(new Txt(text, Theme.Sub, Tone.Dim)); }
        protected Txt Heading(string text) { return Put(new Txt(text, Theme.Label, Tone.Dim)); }

        // Tiles side by side over the whole width.
        protected static void Tiles(StatCard[] tiles, int y, int width)
        {
            int gap = Theme.Px(10), w = (width - (tiles.Length - 1) * gap) / tiles.Length;
            for (int i = 0; i < tiles.Length; i++)
            {
                int x = i * (w + gap);
                tiles[i].Bounds = new Rectangle(x, y, i == tiles.Length - 1 ? width - x : w, TileHeight);
            }
        }

        protected static int TileHeight { get { return Theme.Px(98); } }

        // The small print under the tiles: which prices the sums use.
        protected void Note(string text)
        {
            if (note == null) note = Put(new Para(text, Math.Max(100, Width), Tone.Dim));
            if (text == noteText) return;
            noteText = text;
            note.Set(text);
        }

        // Puts the note at y for this width; returns where it ends.
        protected int PlaceNote(int y, int width)
        {
            if (note == null) return y;
            note.Location = new Point(0, y);
            if (note.Width != width)
            {
                note.Width = width;
                note.Set(noteText);
            }
            return note.Bottom;
        }

        // Hours until the wipe, or -1 while the server's age isn't known.
        protected double HoursLeft
        {
            get { return module.WipeKnown ? Math.Max(0, (module.Wipe - DateTime.Now).TotalHours) : -1; }
        }

        // " (vert, violet, légendaire)", and what the notoriety adds when it adds something.
        protected static string Bonus(double share, int notoriety)
        {
            return share > 0 ? L.T(" (vert, violet, légendaire), soit +") + RobRunCalc.Percent(share) + L.T(" % en notoriété ") + notoriety : L.T(" (vert, violet, légendaire)");
        }

        protected static string Three(double[] prices, bool fence, int notoriety)
        {
            string[] parts = new string[3];
            for (int r = 0; r < 3; r++) parts[r] = RobRunCalc.Money(fence ? RobRunCalc.AtFence(prices[r], notoriety) : RobRunCalc.AtSmuggler(prices[r], notoriety));
            return string.Join("  ·  ", parts);
        }
    }

    // Plants: how many bushes of each rarity and which upgrades the tables have, and what the
    // harvests bring. The time a harvest takes is the game's, from the upgrades: it is not typed.
    class PlantsTab : RobRunTab
    {
        readonly DotText[] names;
        readonly CountBox[] bushes = new CountBox[3];
        readonly Txt upgradesCaption;
        readonly Btn[] upgrades;
        readonly StatCard cHarvest, cHour, cWipe, cSell;
        readonly StatCard[] tiles;

        public PlantsTab(RobRunModule module) : base(module)
        {
            names = new DotText[] {
                Put(new DotText(RobRunCalc.RarityColor[0], L.T("Plantes vertes"))), Put(new DotText(RobRunCalc.RarityColor[1], L.T("Plantes violettes"))), Put(new DotText(RobRunCalc.RarityColor[2], L.T("Plantes légendaires"))) };
            for (int i = 0; i < 3; i++)
            {
                int rarity = i;
                bushes[i] = Put(new CountBox(999));
                bushes[i].Changed += delegate(int count) { module.SetBushes(rarity, count); };
            }
            upgradesCaption = Caption(L.T("Améliorations des tables"));
            string[] labels = RobRun.Options(Reminder.Grow);
            upgrades = new Btn[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int bit = 1 << i;
                upgrades[i] = Put(new Btn(labels[i], BtnKind.Outline));
                upgrades[i].Width = upgrades[i].PreferredWidth();
                upgrades[i].Click += delegate { module.GrowMods = module.GrowMods ^ bit; };
            }
            tiles = new StatCard[] {
                cHarvest = Put(new StatCard(L.T("Par récolte, à 3 sacs par plante"))), cHour = Put(new StatCard(L.T("Par heure"))),
                cWipe = Put(new StatCard(L.T("D'ici le wipe"))), cSell = Put(new StatCard(L.T("Si tu vends les plantes"))) };
        }

        public override void ShowFigures()
        {
            int[] have = module.Bushes;
            int mods = module.GrowMods, minutes = module.GrowMinutes, n = module.Notoriety, count = have[0] + have[1] + have[2];
            for (int i = 0; i < 3; i++) bushes[i].Show(have[i]);
            for (int i = 0; i < upgrades.Length; i++) upgrades[i].SetChecked((mods & (1 << i)) != 0);

            double harvest = RobRunCalc.Harvest(have, RobRunCalc.UsualBags, n), hourly = harvest * 60.0 / minutes, left = HoursLeft;
            cHarvest.Set(RobRunCalc.Money(harvest), "", L.T("de ") + RobRunCalc.Money(RobRunCalc.Harvest(have, RobRunCalc.MinBags, n)) + L.T(" à ") + RobRunCalc.Money(RobRunCalc.Harvest(have, RobRunCalc.MaxBags, n)), Theme.Text);
            cHour.Set(RobRunCalc.Money(hourly), "/h", L.T("une récolte toutes les ") + minutes + " min", Theme.Text);
            if (left >= 0) cWipe.Set(RobRunCalc.Money(hourly * left), "", L.T("en récoltant à chaque fois"), Theme.Text);
            else cWipe.Set("–", "", L.T("âge du serveur inconnu"), Theme.Text);
            cSell.Set(RobRunCalc.Money(RobRunCalc.BushesSold(have, n)), "", count + " " + (count > 1 ? L.T("plantes mûres, au Smuggler") : L.T("plante mûre, au Smuggler")), Theme.Text);
            Note(L.T("Un sac au Fence : ") + Three(RobRunCalc.BagPrice, true, n) + Bonus(RobRunCalc.FenceBonus[n - 1], n)
                + L.T(". Une plante donne 2 à 4 sacs (3 en moyenne) et repousse toute seule ; une table en porte 6, une salle 36. La durée d'une pousse est celle du jeu : 1 h, moins les améliorations."));
        }

        public override int Arrange(int width, int room)
        {
            int col = Theme.Px(140), x = 0;
            for (int i = 0; i < 3; i++)
            {
                names[i].Location = new Point(x, 0);
                bushes[i].Location = new Point(x, names[i].Bottom + Theme.Px(6));
                x += col;
            }
            x += Theme.Px(10);
            int needed = -Theme.Px(6), rowBottom = bushes[0].Bottom;
            foreach (Btn b in upgrades) needed += b.Width + Theme.Px(6);
            int captionY = 0, buttonY = bushes[0].Top + (bushes[0].Height - upgrades[0].Height) / 2;
            if (x + needed > width)
            {
                // Not enough room beside the counts: the upgrades get the next row.
                x = 0;
                captionY = bushes[0].Bottom + Theme.Px(14);
                buttonY = captionY + upgradesCaption.Height + Theme.Px(6);
                rowBottom = buttonY + upgrades[0].Height;
            }
            upgradesCaption.Location = new Point(x, captionY);
            foreach (Btn b in upgrades)
            {
                b.Location = new Point(x, buttonY);
                x = b.Right + Theme.Px(6);
            }
            int y = rowBottom + Theme.Px(20);
            Tiles(tiles, y, width);
            return PlaceNote(y + TileHeight + Theme.Px(12), width);
        }
    }

    // Laboratory: the crystals waiting to be sold, and what the reactors turn out.
    class LabTab : RobRunTab
    {
        readonly Txt stockHeading, reactorHeading, laboratoryLabel;
        readonly DotText[] names;
        readonly Txt[] tierNames;
        readonly CountBox[] crystals = new CountBox[3], reactors = new CountBox[3];
        readonly Switch laboratory;
        readonly StatCard cStock, cRun, cBatch, cHour, cWipe;
        readonly StatCard[] tiles;

        public LabTab(RobRunModule module) : base(module)
        {
            stockHeading = Heading(L.T("Cristaux à vendre"));
            names = new DotText[] {
                Put(new DotText(RobRunCalc.RarityColor[0], L.T("Cristaux verts"))), Put(new DotText(RobRunCalc.RarityColor[1], L.T("Cristaux violets"))), Put(new DotText(RobRunCalc.RarityColor[2], L.T("Cristaux légendaires"))) };
            reactorHeading = Heading(L.T("Réacteurs qui tournent"));
            tierNames = new Txt[] { Caption(L.T("Réacteur I")), Caption(L.T("Réacteur II")), Caption(L.T("Réacteur III")) };
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                crystals[i] = Put(new CountBox(9999));
                crystals[i].Changed += delegate(int count) { module.SetCrystals(index, count); };
                reactors[i] = Put(new CountBox(99));
                reactors[i].Changed += delegate(int count) { module.SetReactors(index, count); };
            }
            laboratory = Put(new Switch(module.Laboratory));
            laboratory.Click += delegate { module.Laboratory = laboratory.Checked; };
            laboratoryLabel = Put(new Txt(L.T("Dans un laboratoire (20 % plus rapide)"), Theme.Body, Tone.Normal));
            tiles = new StatCard[] {
                cStock = Put(new StatCard(L.T("Valeur du stock"))), cRun = Put(new StatCard(L.T("Cristaux par tournée"))), cBatch = Put(new StatCard(L.T("Par tournée"))),
                cHour = Put(new StatCard(L.T("Par heure"))), cWipe = Put(new StatCard(L.T("D'ici le wipe"))) };
        }

        public override void ShowFigures()
        {
            int[] stock = module.Crystals, machines = module.Reactors;
            int n = module.Notoriety, inStock = stock[0] + stock[1] + stock[2], run = RobRunCalc.CrystalsARun(machines);
            bool lab = module.Laboratory;
            for (int i = 0; i < 3; i++)
            {
                crystals[i].Show(stock[i]);
                reactors[i].Show(machines[i]);
            }
            if (laboratory.Checked != lab) { laboratory.Checked = lab; laboratory.Invalidate(); }

            double low = RobRunCalc.AtSmuggler(RobRunCalc.CrystalPrice[0], n), high = RobRunCalc.AtSmuggler(RobRunCalc.CrystalPrice[2], n);
            double average = RobRunCalc.AverageCrystal(stock, RobRunCalc.Uncommon, n), hourly = RobRunCalc.CrystalsAnHour(machines, lab), left = HoursLeft;
            cStock.Set(RobRunCalc.Money(RobRunCalc.CrystalsSold(stock, n)), "", inStock + " " + (inStock > 1 ? L.T("cristaux, au Smuggler") : L.T("cristal, au Smuggler")), Theme.Text);
            string times = "";
            string[] roman = { "I", "II", "III" };
            for (int t = 0; t < 3; t++)
            {
                if (machines[t] > 0) times += (times.Length > 0 ? "  ·  " : "") + roman[t] + L.T(" : ") + RobRunCalc.RunMinutes(t, lab) + " min";
            }
            cRun.Set(run.ToString(), "", run > 0 ? times : L.T("aucun réacteur"), Theme.Text);
            string range = L.T("de ") + "{0}" + L.T(" à ") + "{1}";
            cBatch.Set(RobRunCalc.Money(run * average), "", string.Format(range, RobRunCalc.Money(run * low), RobRunCalc.Money(run * high)), Theme.Text);
            cHour.Set(RobRunCalc.Money(hourly * average), "/h", string.Format(range, RobRunCalc.Money(hourly * low), RobRunCalc.Money(hourly * high)), Theme.Text);
            if (left >= 0) cWipe.Set(RobRunCalc.Money(hourly * average * left), "", L.T("en relançant sans pause"), Theme.Text);
            else cWipe.Set("–", "", L.T("âge du serveur inconnu"), Theme.Text);
            Note(L.T("Un cristal au Smuggler : ") + Three(RobRunCalc.CrystalPrice, false, n) + Bonus(RobRunCalc.SmugglerBonus[n - 1], n)
                + L.T(". La rareté d'un cristal est tirée au hasard : le calcul prend la répartition de ton stock, ou le prix d'un cristal vert si le stock est vide. Un réacteur donne 4, 6 ou 8 cristaux par tournée (I, II, III)."));
        }

        public override int Arrange(int width, int room)
        {
            int col = Theme.Px(150), y = 0;
            stockHeading.Location = new Point(0, y);
            y = stockHeading.Bottom + Theme.Px(8);
            for (int i = 0; i < 3; i++)
            {
                names[i].Location = new Point(i * col, y);
                crystals[i].Location = new Point(i * col, names[i].Bottom + Theme.Px(6));
            }
            y = crystals[0].Bottom + Theme.Px(18);
            reactorHeading.Location = new Point(0, y);
            y = reactorHeading.Bottom + Theme.Px(8);
            for (int i = 0; i < 3; i++)
            {
                tierNames[i].Location = new Point(i * col, y);
                reactors[i].Location = new Point(i * col, tierNames[i].Bottom + Theme.Px(6));
            }
            laboratory.Location = new Point(3 * col + Theme.Px(14), reactors[0].Top + (reactors[0].Height - laboratory.Height) / 2);
            laboratoryLabel.Location = new Point(laboratory.Right + Theme.Px(10), reactors[0].Top + (reactors[0].Height - laboratoryLabel.Height) / 2);
            y = reactors[0].Bottom + Theme.Px(20);
            Tiles(tiles, y, width);
            return PlaceNote(y + TileHeight + Theme.Px(12), width);
        }
    }

    // Settlements: what is owned and what would be bought, for each of the three levels, with
    // the chart of what the purchase costs against what it brings in.
    class SettlementsTab : RobRunTab
    {
        readonly Txt[] heads, levels;
        readonly CountBox[] owned = new CountBox[3], buying = new CountBox[3];
        readonly MoneyBox[] research = new MoneyBox[3], price = new MoneyBox[3], hourly = new MoneyBox[3];
        readonly StatCard cIncome, cUntil, cCost, cPayback, cNet;
        readonly StatCard[] tiles;
        readonly PaybackChart chart;
        readonly Txt collectsCaption, collectsNote;
        readonly CountBox collects;

        public SettlementsTab(RobRunModule module) : base(module)
        {
            heads = new Txt[] { Caption(L.T("Tu en as")), Caption(L.T("À acheter")), Caption(L.T("Recherche (une fois)")), Caption(L.T("Prix du titre")), Caption(L.T("Revenu/h, chacune")) };
            levels = new Txt[] { Put(new Txt(L.T("Niveau 1"), Theme.Body, Tone.Normal)), Put(new Txt(L.T("Niveau 2"), Theme.Body, Tone.Normal)), Put(new Txt(L.T("Niveau 3"), Theme.Body, Tone.Normal)) };
            for (int i = 0; i < 3; i++)
            {
                int level = i;
                owned[i] = Put(new CountBox(999));
                owned[i].Changed += delegate(int count) { module.SetOwned(level, count); };
                buying[i] = Put(new CountBox(999));
                buying[i].Changed += delegate(int count) { module.SetBuying(level, count); };
                research[i] = Put(new MoneyBox(Theme.Px(120)));
                research[i].Changed += delegate(double value) { module.SetResearch(level, value); };
                price[i] = Put(new MoneyBox(Theme.Px(120)));
                price[i].Changed += delegate(double value) { module.SetTitlePrice(level, value); };
                hourly[i] = Put(new MoneyBox(Theme.Px(120)));
                hourly[i].Changed += delegate(double value) { module.SetHourly(level, value); };
            }
            collectsCaption = Put(new Txt(L.T("Collectes par jour"), Theme.Body, Tone.Normal));
            collects = Put(new CountBox(24));
            collects.Changed += delegate(int count) { module.CollectsADay = count; };
            collectsNote = Caption(L.T("La taxe ne s'accumule pas : une heure sans collecte ne rapporte rien."));
            tiles = new StatCard[] {
                cIncome = Put(new StatCard(L.T("Revenu actuel"))), cUntil = Put(new StatCard(L.T("D'ici le wipe"))), cCost = Put(new StatCard(L.T("Prix de l'achat"))),
                cPayback = Put(new StatCard(L.T("Rentabilisé en"))), cNet = Put(new StatCard(L.T("Gain net au wipe"))) };
            chart = Put(new PaybackChart());
        }

        static string Count(int n) { return n + " " + (n > 1 ? L.T("colonies") : L.T("colonie")); }

        public override void ShowFigures()
        {
            for (int i = 0; i < 3; i++)
            {
                owned[i].Show(module.Owned(i));
                buying[i].Show(module.Buying(i));
                research[i].Show(module.Research(i));
                price[i].Show(module.TitlePrice(i));
                hourly[i].Show(module.Hourly(i));
            }
            int perDay = module.CollectsADay;
            collects.Show(perDay);
            string pace = perDay >= 24 ? L.T("une collecte par heure") : perDay + L.T(" collectes par jour");
            DateTime now = DateTime.Now;
            double left = HoursLeft, have = module.OwnedHourly, gain = module.BuyingHourly, cost = module.BuyingCost;
            int more = module.BuyingCount;
            bool known = left >= 0;
            double payback = more > 0 ? RobRunCalc.PaybackHours(cost, gain) : -1;
            cIncome.Set(RobRunCalc.Money(have), "/h", Count(module.OwnedCount) + (perDay >= 24 ? "" : ", " + pace), Theme.Text);
            if (known) cUntil.Set(RobRunCalc.Money(have * left), "", pace, Theme.Text);
            else cUntil.Set("–", "", L.T("âge du serveur inconnu"), Theme.Text);
            cCost.Set(more > 0 ? RobRunCalc.Money(cost) : "–", "", more > 0 ? Count(more) + L.T(" en plus") : L.T("rien à acheter"), Theme.Text);
            if (payback >= 0) cPayback.Set(RobRunCalc.Span(TimeSpan.FromHours(payback)), "", L.T("soit ") + RobRunCalc.Day(now.AddHours(payback)), Theme.Text);
            else cPayback.Set("–", "", more > 0 ? L.T("aucun revenu") : L.T("rien à acheter"), Theme.Text);
            if (known && payback >= 0)
            {
                double net = gain * left - cost;
                cNet.Set((net >= 0 ? "+" : "") + RobRunCalc.Money(net), "", net >= 0 ? L.T("limite : ") + RobRunCalc.ShortDay(module.Wipe.AddHours(-payback), now) : L.T("trop tard pour ce wipe"), net >= 0 ? Theme.Green : Theme.Red);
            }
            else cNet.Set("–", "", known ? L.T("rien à acheter") : L.T("âge du serveur inconnu"), Theme.Text);
            chart.Set(known ? Math.Max(1, left) : 48, known, more, cost, gain, have);
        }

        public override int Arrange(int width, int room)
        {
            // A column for the level's name, two for the counts, three for the money.
            int gap = Theme.Px(14), label = Theme.Px(74), count = owned[0].Width;
            int money = Math.Max(Theme.Px(90), Math.Min(Theme.Px(170), (width - label - 2 * count - 5 * gap) / 3));
            int[] xs = new int[5];
            xs[0] = label + gap;
            xs[1] = xs[0] + count + gap;
            xs[2] = xs[1] + count + gap;
            xs[3] = xs[2] + money + gap;
            xs[4] = xs[3] + money + gap;
            for (int c = 0; c < heads.Length; c++) heads[c].Location = new Point(xs[c], 0);
            int y = heads[0].Bottom + Theme.Px(6);
            for (int i = 0; i < 3; i++)
            {
                levels[i].Location = new Point(0, y + (owned[i].Height - levels[i].Height) / 2);
                owned[i].Location = new Point(xs[0], y);
                buying[i].Location = new Point(xs[1], y);
                research[i].Bounds = new Rectangle(xs[2], y, money, research[i].Height);
                price[i].Bounds = new Rectangle(xs[3], y, money, price[i].Height);
                hourly[i].Bounds = new Rectangle(xs[4], y, money, hourly[i].Height);
                y += owned[i].Height + Theme.Px(6);
            }
            y += Theme.Px(6);
            collectsCaption.Location = new Point(0, y + (collects.Height - collectsCaption.Height) / 2);
            collects.Location = new Point(Math.Max(xs[0], collectsCaption.Right + gap), y);
            collectsNote.Location = new Point(collects.Right + gap, y + (collects.Height - collectsNote.Height) / 2);
            y = collects.Bottom + Theme.Px(16);
            Tiles(tiles, y, width);
            y += TileHeight + Theme.Px(10);
            chart.Bounds = new Rectangle(0, y, width, Math.Max(Theme.Px(210), room - y));
            return chart.Bottom;
        }
    }

    // The wipe: the countdown, and the boxes for the server's age.
    class WipeTab : RobRunTab
    {
        readonly StatCard cWipe, cAge;
        readonly Txt ageCaption, unitDays, unitHours, unitMinutes, ageError;
        readonly TextInput days, hours, minutes;
        readonly Btn saveAge, wiped;

        public WipeTab(RobRunModule module) : base(module)
        {
            cWipe = Put(new StatCard(L.T("Wipe dans")));
            cAge = Put(new StatCard(L.T("Âge du serveur")));
            ageCaption = Put(new Txt(L.T("Âge du serveur affiché dans le jeu"), Theme.Body, Tone.Normal));
            days = Put(Small()); hours = Put(Small()); minutes = Put(Small());
            unitDays = Put(new Txt(L.T("j"), Theme.Body, Tone.Dim));
            unitHours = Put(new Txt("h", Theme.Body, Tone.Dim));
            unitMinutes = Put(new Txt("min", Theme.Body, Tone.Dim));
            saveAge = Put(new Btn(L.T("Enregistrer"), BtnKind.Primary));
            saveAge.Width = saveAge.PreferredWidth();
            saveAge.Click += delegate { SaveAge(); };
            wiped = Put(new Btn(L.T("Le serveur a été wipe"), BtnKind.Outline));
            wiped.Width = wiped.PreferredWidth();
            wiped.Click += delegate { AskWiped(); };
            ageError = Put(new Txt("", Theme.Sub, Tone.Error));
            foreach (TextInput box in new TextInput[] { days, hours, minutes })
            {
                box.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveAge(); } };
            }
        }

        static TextInput Small()
        {
            TextInput t = new TextInput(Theme.Px(52));
            t.Box.MaxLength = 2;
            t.Box.TextAlign = HorizontalAlignment.Center;
            return t;
        }

        void SaveAge()
        {
            int d = 0, h = 0, m = 0;
            string sd = days.Value.Trim(), sh = hours.Value.Trim(), sm = minutes.Value.Trim();
            bool numbers = Whole(sd, out d) & Whole(sh, out h) & Whole(sm, out m), any = sd.Length + sh.Length + sm.Length > 0;
            if (!numbers || !any || !module.SetServerAge(new TimeSpan(d, h, m, 0)))
            {
                ageError.Set(numbers && any ? L.T("L'âge doit être plus court que la durée de vie d'un serveur (") + module.WipeDays + L.T(" jours).") : L.T("Recopie l'âge du serveur : jours, heures, minutes."), Tone.Error);
                ageError.Fit();
                return;
            }
            ageError.Set("", Tone.Error);
            days.Value = ""; hours.Value = ""; minutes.Value = "";
        }

        // "" counts as 0.
        static bool Whole(string typed, out int value)
        {
            value = 0;
            return typed.Length == 0 || (int.TryParse(typed, out value) && value >= 0);
        }

        void AskWiped()
        {
            string what = (module.StopTimersAtWipe ? L.T("Tes minuteurs seront arrêtés (pas supprimés), ") : "") + L.T("tes plantes, cristaux, réacteurs et colonies remis à zéro et le compte à rebours effacé.");
            what = char.ToUpper(what[0]) + what.Substring(1);
            if (Dialogs.Confirm(FindForm(), L.T("Le serveur a été wipe"), what, L.T("Confirmer"), false)) module.Wiped(false);
        }

        public override void ShowFigures()
        {
            DateTime now = DateTime.Now;
            string life = L.T("wipe à ") + module.WipeDays + L.T(" jours");
            if (module.WipeKnown)
            {
                TimeSpan left = module.Wipe - now;
                if (left < TimeSpan.Zero) left = TimeSpan.Zero;
                cWipe.Set(RobRunCalc.Span(left), "", RobRunCalc.Day(module.Wipe), left.TotalHours < 3 ? Theme.Red : left.TotalHours < 24 ? Theme.Yellow : Theme.Text);
                cAge.Set(RobRunCalc.Span(module.ServerAge(now)), "", life, Theme.Text);
            }
            else
            {
                cWipe.Set("–", "", L.T("indique l'âge du serveur"), Theme.Text);
                cAge.Set("–", "", life, Theme.Text);
            }
            int warn = module.WarnMinutes;
            Note((module.StopTimersAtWipe ? L.T("Au wipe, Deck arrête tes minuteurs et remet tes plantes, cristaux, réacteurs et colonies à zéro.") : L.T("Au wipe, Deck remet tes plantes, cristaux, réacteurs et colonies à zéro."))
                + (warn > 0 ? L.T(" Tu es prévenu ") + RobRunCalc.Span(TimeSpan.FromMinutes(warn)) + L.T(" avant, ici et sur Discord si un webhook est réglé.") : ""));
        }

        // Places the tiles at this width and the boxes beside them; returns where the row ends.
        int Place(int cw)
        {
            int gap = Theme.Px(10);
            cWipe.Bounds = new Rectangle(0, 0, cw, TileHeight);
            cAge.Bounds = new Rectangle(cWipe.Right + gap, 0, cw, TileHeight);
            int x = cAge.Right + Theme.Px(26);
            ageCaption.Location = new Point(x, Theme.Px(2));
            int by = ageCaption.Bottom + Theme.Px(8), bx = x;
            foreach (Control[] pair in new Control[][] { new Control[] { days, unitDays }, new Control[] { hours, unitHours }, new Control[] { minutes, unitMinutes } })
            {
                pair[0].Location = new Point(bx, by);
                pair[1].Location = new Point(pair[0].Right + Theme.Px(6), by + (pair[0].Height - pair[1].Height) / 2);
                bx = pair[1].Right + Theme.Px(12);
            }
            saveAge.Location = new Point(bx + Theme.Px(2), by + (days.Height - saveAge.Height) / 2);
            wiped.Location = new Point(x, days.Bottom + Theme.Px(10));
            ageError.Location = new Point(wiped.Right + Theme.Px(12), wiped.Top + (wiped.Height - ageError.Height) / 2);
            return saveAge.Right;
        }

        public override int Arrange(int width, int room)
        {
            // The two tiles give up some of their width when the boxes beside them need it.
            int tile = Theme.Px(210);
            int right = Place(tile);
            if (right > width) Place(Math.Max(Theme.Px(150), tile - (right - width + 1) / 2 - 1));
            return PlaceNote(TileHeight + Theme.Px(14), width);
        }
    }

    // What a purchase costs (a flat line) against what it brings in (a rising line), from now to
    // the wipe. Where the two cross, the purchase has paid for itself; what lies above the cost
    // after that is the gain. With nothing to buy: what the settlements owned bring in.
    class PaybackChart : Canvas
    {
        double hours = 48, cost, newHourly, ownedHourly;
        bool toWipe;
        int more;

        public void Set(double hours, bool toWipe, int more, double cost, double newHourly, double ownedHourly)
        {
            if (Math.Abs(hours - this.hours) < 0.02 && toWipe == this.toWipe && more == this.more && cost == this.cost && newHourly == this.newHourly && ownedHourly == this.ownedHourly) return;
            this.hours = hours; this.toWipe = toWipe; this.more = more; this.cost = cost; this.newHourly = newHourly; this.ownedHourly = ownedHourly;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Theme.DrawCard(g, new Rectangle(0, 0, Width - 1, Height - 1));
            int pad = Theme.Px(14);
            bool buying = more > 0 && cost > 0;
            double rate = buying ? newHourly : ownedHourly, end = rate * hours;

            // Legend.
            int lx = pad, ly = pad;
            if (buying) lx = Legend(g, lx, ly, Theme.Red, L.T("Dépense : ") + RobRunCalc.Money(cost));
            lx = Legend(g, lx, ly, Theme.Green, buying ? L.T("Ce que rapportent les nouvelles colonies") : L.T("Ce que rapportent tes colonies"));
            if (buying)
            {
                bool pays = rate > 0 && cost / rate <= hours;
                string verdict = pays ? L.T("Rentabilisé après ") + RobRunCalc.Span(TimeSpan.FromHours(cost / rate)) : toWipe ? L.T("Pas rentabilisé avant le wipe") : L.T("Pas rentabilisé sur cette durée");
                Legend(g, lx, ly, pays ? Theme.Text : Theme.Red, verdict);
            }

            Rectangle plot = Rectangle.FromLTRB(pad + Theme.Px(56), pad + Theme.Px(34), Width - pad - Theme.Px(16), Height - pad - Theme.Px(24));
            if (plot.Width < Theme.Px(80) || plot.Height < Theme.Px(50)) return;
            double top = Math.Max(buying ? cost : 0, end) * 1.12;
            if (top <= 0) top = 1;

            // Money up the side.
            using (Pen grid = new Pen(Theme.Grid))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int gy = plot.Bottom - plot.Height * i / 4;
                    g.DrawLine(grid, plot.Left, gy, plot.Right, gy);
                    string label = RobRunCalc.Money(top * i / 4);
                    Size ls = Measure(g, label, Theme.Sub);
                    DrawStr(g, label, Theme.Sub, Theme.TextDim, plot.Left - Theme.Px(8) - ls.Width, gy - ls.Height / 2);
                }
            }

            // Time along the bottom, from now to the wipe.
            string last = toWipe ? "Wipe" : "+" + RobRunCalc.Span(TimeSpan.FromHours(hours));
            Size es = Measure(g, last, Theme.Sub);
            int lastX = plot.Right - es.Width / 2;
            DrawStr(g, last, Theme.Sub, toWipe ? Theme.Text : Theme.TextDim, lastX, plot.Bottom + Theme.Px(6));
            int step = hours <= 12 ? 2 : hours <= 30 ? 6 : hours <= 72 ? 12 : hours <= 200 ? 24 : 48;
            for (int h = 0; h < hours; h += step)
            {
                int tx = plot.Left + (int)(plot.Width * h / hours);
                string label = h == 0 ? L.T("maintenant") : h % 24 == 0 ? "+" + (h / 24) + " " + L.T("j") : "+" + h + " h";
                Size ls = Measure(g, label, Theme.Sub);
                int labelX = h == 0 ? plot.Left : tx - ls.Width / 2;
                if (labelX + ls.Width + Theme.Px(10) > lastX) break;
                DrawStr(g, label, Theme.Sub, Theme.TextDim, labelX, plot.Bottom + Theme.Px(6));
            }

            Point from = new Point(plot.Left, plot.Bottom), to = new Point(plot.Right, Y(plot, end, top));
            if (buying)
            {
                int costY = Y(plot, cost, top);
                double even = rate > 0 ? cost / rate : double.MaxValue;
                bool paid = even <= hours;
                int evenX = paid ? plot.Left + (int)(plot.Width * even / hours) : plot.Right;
                // Before it has paid for itself: what is still missing. After: the gain.
                using (SolidBrush missing = new SolidBrush(Color.FromArgb(26, Theme.Red)))
                {
                    g.FillPolygon(missing, new Point[] { from, new Point(plot.Left, costY), new Point(evenX, costY), paid ? new Point(evenX, costY) : to });
                }
                if (paid)
                {
                    using (SolidBrush gain = new SolidBrush(Color.FromArgb(34, Theme.Green)))
                    {
                        g.FillPolygon(gain, new Point[] { new Point(evenX, costY), to, new Point(plot.Right, costY) });
                    }
                }
                using (Pen spend = new Pen(Theme.Red, Theme.Px(2))) g.DrawLine(spend, plot.Left, costY, plot.Right, costY);
                using (Pen earn = new Pen(Theme.Green, Theme.Px(2))) g.DrawLine(earn, from, to);
                if (paid)
                {
                    int d = Theme.Px(9);
                    using (SolidBrush dot = new SolidBrush(Theme.Text)) g.FillEllipse(dot, evenX - d / 2, costY - d / 2, d, d);
                    // The gain at the end, written in the gap it measures.
                    if (toWipe && costY - to.Y > Theme.Px(26))
                    {
                        string gain = "+" + RobRunCalc.Money(end - cost);
                        Size gs = Measure(g, gain, Theme.BodyBold);
                        DrawStr(g, gain, Theme.BodyBold, Theme.Green, plot.Right - gs.Width - Theme.Px(8), (costY + to.Y) / 2 - gs.Height / 2 + Theme.Px(6));
                    }
                }
            }
            else
            {
                using (SolidBrush gain = new SolidBrush(Color.FromArgb(30, Theme.Green))) g.FillPolygon(gain, new Point[] { from, to, new Point(plot.Right, plot.Bottom) });
                using (Pen earn = new Pen(Theme.Green, Theme.Px(2))) g.DrawLine(earn, from, to);
            }
        }

        static int Y(Rectangle plot, double value, double top) { return plot.Bottom - (int)Math.Round(plot.Height * Math.Max(0, Math.Min(1, value / top))); }

        // A coloured dot and its text; returns where the next one starts.
        int Legend(Graphics g, int x, int y, Color color, string text)
        {
            int d = Theme.Px(8);
            Size s = Measure(g, text, Theme.Soft);
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, x, y + (s.Height - d) / 2, d, d);
            DrawStr(g, text, Theme.Soft, Theme.Text, x + d + Theme.Px(7), y);
            return x + d + Theme.Px(7) + s.Width + Theme.Px(22);
        }
    }
}
