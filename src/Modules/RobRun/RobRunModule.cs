// Deck / ROB RUN - two helpers for the game. Everything is worked out from what the user types
// in: nothing is read from the game, its files, its window or its memory.
//
//   The wipe. A ROB RUN server is wiped (the "Federal Raid") when its lifetime reaches 7 days.
//   The user enters the lifetime the game shows; Deck then counts down to the wipe, warns before
//   it, and at the wipe switches every timer off (what they timed no longer exists).
//
//   Calculators. What the plants, the laboratory and the settlements bring in, an hour and until
//   the wipe, from how many of each the user says they have. The game's figures and the sums are
//   in RobRunCalc.cs.
using System;
using System.Globalization;
using System.Windows.Forms;

namespace Deck
{
    class RobRunModule : IModule
    {
        DeckApp app;
        readonly Timer clock = new Timer();

        // Raised when the wipe time or a settlement figure changed.
        public event Action Changed;

        public RobRunModule()
        {
            clock.Interval = 20000;
            clock.Tick += delegate { try { Check(DateTime.Now); } catch (Exception ex) { Log.Error("robrun", ex); } };
        }

        public string Id { get { return "robrun"; } }
        public string Title { get { return "ROB RUN"; } }
        public string Glyph { get { return ""; } }
        internal DeckApp App { get { return app; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            clock.Start();
        }

        public void Stop() { clock.Stop(); }

        public Control CreatePage() { return new RobRunPage(this); }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle(L.T("Au wipe, arrêter tous les minuteurs"), StopTimersAtWipe, delegate(bool on) { StopTimersAtWipe = on; });
            settings.Number(L.T("Prévenir avant le wipe (minutes, 0 = jamais)"), WarnMinutes, 0, 1440, delegate(int minutes) { WarnMinutes = minutes; });
            settings.Number(L.T("Durée de vie d'un serveur avant le wipe (jours)"), WipeDays, 1, 60, delegate(int days)
            {
                // The wipe moves with it: the server is as old as it was.
                bool known = WipeKnown;
                TimeSpan age = known ? ServerAge(DateTime.Now) : TimeSpan.Zero;
                app.Cfg.Set("robrun.WipeDays", days);
                if (known) SetServerAge(age);
            });
        }

        public void AddTrayItems(TrayMenu menu)
        {
            if (!WipeKnown) return;
            menu.Label(Title);
            menu.Item(Glyph, L.T("Wipe dans ") + RobRunCalc.Span(Wipe - DateTime.Now), delegate { app.ShowWindow(Id); });
        }

        // ---------- the wipe ----------

        public int WipeDays { get { return app.Cfg.GetInt("robrun.WipeDays", 7, 1, 60); } }
        public bool StopTimersAtWipe { get { return app.Cfg.GetBool("robrun.StopTimers", true); } set { app.Cfg.Set("robrun.StopTimers", value); } }
        public int WarnMinutes { get { return app.Cfg.GetInt("robrun.Warn", 60, 0, 1440); } set { app.Cfg.Set("robrun.Warn", value); app.Cfg.Set("robrun.Warned", false); } }

        // When the server will be wiped; DateTime.MinValue while the user hasn't said how old it is.
        public DateTime Wipe
        {
            get
            {
                long ticks;
                if (!long.TryParse(app.Cfg.Get("robrun.Wipe", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) || ticks <= 0) return DateTime.MinValue;
                try { return new DateTime(ticks); } catch { return DateTime.MinValue; }
            }
        }

        public bool WipeKnown { get { return Wipe != DateTime.MinValue; } }

        public TimeSpan ServerAge(DateTime now) { return TimeSpan.FromDays(WipeDays) - (Wipe - now); }

        // The lifetime the game shows for the server right now. False when it is not between
        // nothing and the server's full life.
        public bool SetServerAge(TimeSpan age)
        {
            if (age < TimeSpan.Zero || age >= TimeSpan.FromDays(WipeDays)) return false;
            app.Cfg.Set("robrun.Wipe", (DateTime.Now + TimeSpan.FromDays(WipeDays) - age).Ticks.ToString(CultureInfo.InvariantCulture));
            app.Cfg.Set("robrun.Warned", false);
            if (Changed != null) Changed();
            return true;
        }

        // Every 20 seconds: the warning before the wipe, and the wipe itself.
        internal void Check(DateTime now)
        {
            if (!WipeKnown) return;
            TimeSpan left = Wipe - now;
            if (left <= TimeSpan.Zero) { Wiped(true); return; }
            int warn = WarnMinutes;
            if (warn > 0 && left.TotalMinutes <= warn && !app.Cfg.GetBool("robrun.Warned", false))
            {
                app.Cfg.Set("robrun.Warned", true);
                Announce(L.T("Wipe du serveur dans ") + RobRunCalc.Span(left), L.T("Dépense ce qu'il te reste : tout repart de zéro."));
            }
        }

        // The server was wiped (the countdown ran out, or the user says so): the timers stop,
        // the settlements are gone and the countdown waits for the new server's lifetime.
        // Returns how many timers were stopped.
        public int Wiped(bool announce)
        {
            int stopped = 0;
            TimersModule timers = app.Module<TimersModule>();
            if (StopTimersAtWipe && timers != null && app.IsEnabled(timers)) stopped = timers.StopAll();
            app.Cfg.Remove("robrun.Wipe");
            app.Cfg.Set("robrun.Warned", false);
            ForgetPossessions();
            if (announce)
            {
                Announce(L.T("Le serveur ROB RUN a été wipe"), stopped > 0 ? L.T("Tes minuteurs sont arrêtés. Indique l'âge du nouveau serveur pour relancer le compte à rebours.")
                    : L.T("Indique l'âge du nouveau serveur pour relancer le compte à rebours."));
            }
            if (Changed != null) Changed();
            return stopped;
        }

        // A Deck notification, and the Discord channel of the timers when one is set.
        void Announce(string title, string text)
        {
            app.ShowToast(Badge.Warning, title, text, 30, new string[0], new Action[0], delegate { app.ShowWindow(Id); });
            TimersModule timers = app.Module<TimersModule>();
            if (timers == null || !app.IsEnabled(timers)) return;
            string url = timers.Webhook;
            if (url.Length > 0) Pusher.Send(url, timers.DiscordId, title, text, null);
        }

        // ---------- what the calculators keep ----------

        int Number(string key, int fallback, int max) { return app.Cfg.GetInt("robrun." + key, fallback, 0, max); }
        void SetNumber(string key, int value, int max) { app.Cfg.Set("robrun." + key, Math.Max(0, Math.Min(max, value))); Raise(); }

        double Figure(string key, double fallback)
        {
            double v;
            return double.TryParse(app.Cfg.Get("robrun." + key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 1e12 ? v : fallback;
        }

        void SetFigure(string key, double value)
        {
            app.Cfg.Set("robrun." + key, Math.Max(0, Math.Min(1e12, value)).ToString("0.##", CultureInfo.InvariantCulture));
            Raise();
        }

        void Raise() { if (Changed != null) Changed(); }

        // Which calculator the page shows: "plants", "lab", "settlements" or "wipe".
        public string Tab { get { return app.Cfg.Get("robrun.Tab", "plants"); } set { app.Cfg.Set("robrun.Tab", value); Raise(); } }

        // Notoriety (crime level), 1 to 5: it raises what the Fence and the Smuggler pay.
        public int Notoriety { get { return Math.Max(1, Number("Notoriety", 1, 5)); } set { SetNumber("Notoriety", Math.Max(1, value), 5); } }

        // Bushes on the grow tables, by rarity. To start with: one full table of green ones.
        public int[] Bushes { get { return new int[] { Number("Bush.0", 6, 999), Number("Bush.1", 0, 999), Number("Bush.2", 0, 999) }; } }
        public void SetBushes(int rarity, int count) { SetNumber("Bush." + rarity, count, 999); }

        // The upgrades on the grow tables (bit 0 Fan, 1 Water Pump, 2 UV Lamp), which set how long
        // a harvest takes. Until the user picks them here: those of their grow table timer.
        public int GrowMods
        {
            get
            {
                int saved = app.Cfg.GetInt("robrun.GrowMods", -1, -1, 7);
                if (saved >= 0) return saved;
                TimersModule timers = app.Module<TimersModule>();
                if (timers != null) foreach (Reminder r in timers.Items) if (r.Kind == Reminder.Grow) return r.Mods & 7;
                return 0;
            }
            set { app.Cfg.Set("robrun.GrowMods", value & 7); Raise(); }
        }

        // Minutes from one harvest to the next, as the grow table timer counts them.
        public int GrowMinutes { get { return RobRun.GrowMinutes(GrowMods); } }

        // Hard crystals waiting to be sold, by rarity.
        public int[] Crystals { get { return new int[] { Number("Crystal.0", 0, 9999), Number("Crystal.1", 0, 9999), Number("Crystal.2", 0, 9999) }; } }
        public void SetCrystals(int rarity, int count) { SetNumber("Crystal." + rarity, count, 9999); }

        // Reactors of tier I, II and III. To start with: one tier I.
        public int[] Reactors { get { return new int[] { Number("Reactor.0", 1, 99), Number("Reactor.1", 0, 99), Number("Reactor.2", 0, 99) }; } }
        public void SetReactors(int tier, int count) { SetNumber("Reactor." + tier, count, 99); }

        // A Laboratory building of the map stands next to the base, which makes the reactors a
        // fifth faster. Most bases have none.
        public bool Laboratory { get { return app.Cfg.GetBool("robrun.Laboratory", false); } set { app.Cfg.Set("robrun.Laboratory", value); Raise(); } }

        // Settlements, by level 0 to 2 (the game's level 1 to 3).
        public int Owned(int level) { return Number("S" + level + ".Owned", 0, 999); }
        public void SetOwned(int level, int count) { SetNumber("S" + level + ".Owned", count, 999); }
        public int Buying(int level) { return Number("S" + level + ".Buying", 0, 999); }
        public void SetBuying(int level, int count) { SetNumber("S" + level + ".Buying", count, 999); }
        public double Research(int level) { return Figure("S" + level + ".Research", RobRunCalc.DefaultResearch[level]); }
        public void SetResearch(int level, double value) { SetFigure("S" + level + ".Research", value); }
        public double TitlePrice(int level) { return Figure("S" + level + ".Title", RobRunCalc.DefaultTitle[level]); }
        public void SetTitlePrice(int level, double value) { SetFigure("S" + level + ".Title", value); }
        public double Hourly(int level) { return Figure("S" + level + ".Hourly", RobRunCalc.DefaultHourly[level]); }
        public void SetHourly(int level, double value) { SetFigure("S" + level + ".Hourly", value); }

        // How many times a day the tax is collected. A batch is ready about once an hour and the
        // next one only builds up once it is collected, so 24 is someone who never misses one.
        public int CollectsADay { get { return Math.Max(1, Number("Collects", 24, 24)); } set { SetNumber("Collects", Math.Max(1, value), 24); } }

        // What the settlements owned bring in for each hour of the day, what the ones to buy would
        // bring, and their cost. An hour without a collection brings nothing.
        public double OwnedHourly { get { double t = 0; for (int l = 0; l < 3; l++) t += Owned(l) * Hourly(l); return t * CollectsADay / 24.0; } }
        public double BuyingHourly { get { double t = 0; for (int l = 0; l < 3; l++) t += Buying(l) * Hourly(l); return t * CollectsADay / 24.0; } }
        public double BuyingCost { get { double t = 0; for (int l = 0; l < 3; l++) t += RobRunCalc.SettlementCost(Owned(l), Buying(l), Research(l), TitlePrice(l)); return t; } }
        public int OwnedCount { get { return Owned(0) + Owned(1) + Owned(2); } }
        public int BuyingCount { get { return Buying(0) + Buying(1) + Buying(2); } }

        // A wipe takes everything the user had: the counts go back to nothing, the prices stay.
        void ForgetPossessions()
        {
            foreach (string key in new string[] { "Bush.0", "Bush.1", "Bush.2", "Crystal.0", "Crystal.1", "Crystal.2", "Reactor.0", "Reactor.1", "Reactor.2", "S0.Owned", "S1.Owned", "S2.Owned" })
            {
                app.Cfg.Set("robrun." + key, 0);
            }
        }

        // ---------- self check ----------
        // The sums against figures worked out by hand, and a wipe on two throwaway timers.
        public static string SelfCheck(DeckApp app)
        {
            System.Text.StringBuilder t = new System.Text.StringBuilder();
            Func<bool, string> ok = delegate(bool good) { return good ? "OK" : "FAILED"; };
            CultureInfo inv = CultureInfo.InvariantCulture;

            // Plants: a full room of 36 green bushes at 3 bags is 432 k, half more at notoriety 5.
            int[] room = { 36, 0, 0 }, mixed = { 12, 6, 2 };
            t.AppendLine("36 green bushes, 3 bags each: " + RobRunCalc.Harvest(room, 3, 1).ToString(inv) + " at notoriety 1, " + RobRunCalc.Harvest(room, 3, 5).ToString(inv) + " at 5: "
                + ok(RobRunCalc.Harvest(room, 3, 1) == 432000 && RobRunCalc.Harvest(room, 3, 5) == 648000 && RobRunCalc.Harvest(room, 2, 1) == 288000 && RobRunCalc.Harvest(room, 4, 1) == 576000));
            t.AppendLine("12 green, 6 purple, 2 gold at 3 bags: " + RobRunCalc.Harvest(mixed, 3, 1).ToString(inv) + " (expected 300000), sold as bushes " + RobRunCalc.BushesSold(mixed, 1).ToString(inv) + " (expected 750000): "
                + ok(RobRunCalc.Harvest(mixed, 3, 1) == 300000 && RobRunCalc.BushesSold(mixed, 1) == 750000 && RobRunCalc.BushesSold(mixed, 5) == 937500));
            RobRunModule plants = app.Module<RobRunModule>();
            int bare = plants.GrowMinutes;
            plants.GrowMods = 3;
            int fanAndPump = plants.GrowMinutes;
            plants.GrowMods = 7;
            int allThree = plants.GrowMinutes;
            app.Cfg.Remove("robrun.GrowMods");
            t.AppendLine("grow time from the table upgrades: none " + bare + " min, fan and pump " + fanAndPump + ", all three " + allThree + ": " + ok(bare == 60 && fanAndPump == 45 && allThree == 30 && plants.GrowMods == 0));
            // Laboratory.
            int[] stock = { 5, 3, 1 }, none = { 0, 0, 0 }, oneOfEach = { 1, 1, 1 };
            t.AppendLine("5 green, 3 purple, 1 gold crystal: " + RobRunCalc.CrystalsSold(stock, 1).ToString(inv) + " (expected 360000), at notoriety 5 " + RobRunCalc.CrystalsSold(stock, 5).ToString(inv) + " (expected 450000): "
                + ok(RobRunCalc.CrystalsSold(stock, 1) == 360000 && RobRunCalc.CrystalsSold(stock, 5) == 450000));
            t.AppendLine("a run: reactor I " + RobRunCalc.RunMinutes(0, false) + " min, II " + RobRunCalc.RunMinutes(1, false) + ", III " + RobRunCalc.RunMinutes(2, false) + "; in a laboratory " + RobRunCalc.RunMinutes(0, true) + ", " + RobRunCalc.RunMinutes(1, true) + ", " + RobRunCalc.RunMinutes(2, true)
                + "; one of each gives " + RobRunCalc.CrystalsARun(oneOfEach) + " crystals a run: " + ok(RobRunCalc.RunMinutes(0, false) == 60 && RobRunCalc.RunMinutes(0, true) == 48 && RobRunCalc.RunMinutes(2, true) == 36 && RobRunCalc.CrystalsARun(oneOfEach) == 18));
            t.AppendLine("one reactor I without a laboratory: " + RobRunCalc.CrystalsAnHour(new int[] { 1, 0, 0 }, false).ToString(inv) + " crystals an hour, in one: " + RobRunCalc.CrystalsAnHour(new int[] { 1, 0, 0 }, true).ToString(inv) + ": "
                + ok(RobRunCalc.CrystalsAnHour(new int[] { 1, 0, 0 }, false) == 4 && RobRunCalc.CrystalsAnHour(new int[] { 1, 0, 0 }, true) == 5));
            t.AppendLine("average crystal: by the stock " + RobRunCalc.AverageCrystal(stock, 0, 1).ToString(inv) + " (expected 40000), with no stock the given rarity " + RobRunCalc.AverageCrystal(none, 2, 1).ToString(inv) + ": "
                + ok(RobRunCalc.AverageCrystal(stock, 0, 1) == 40000 && RobRunCalc.AverageCrystal(none, 2, 1) == 75000 && RobRunCalc.AverageCrystal(none, 0, 1) == 30000));
            // Settlements.
            t.AppendLine("settlements: first level 2 = " + RobRunCalc.SettlementCost(0, 1, 500000, 2000000).ToString(inv) + ", one more = " + RobRunCalc.SettlementCost(3, 1, 500000, 2000000).ToString(inv) + ", three from nothing = " + RobRunCalc.SettlementCost(0, 3, 500000, 2000000).ToString(inv)
                + ", none = " + RobRunCalc.SettlementCost(2, 0, 500000, 2000000).ToString(inv) + ": " + ok(RobRunCalc.SettlementCost(0, 1, 500000, 2000000) == 2500000 && RobRunCalc.SettlementCost(3, 1, 500000, 2000000) == 2000000 && RobRunCalc.SettlementCost(0, 3, 500000, 2000000) == 6500000 && RobRunCalc.SettlementCost(2, 0, 500000, 2000000) == 0));
            t.AppendLine("payback: 2 M at 200 k an hour = " + RobRunCalc.PaybackHours(2000000, 200000).ToString(inv) + " h, with no income " + RobRunCalc.PaybackHours(2000000, 0).ToString(inv) + ": " + ok(RobRunCalc.PaybackHours(2000000, 200000) == 10 && RobRunCalc.PaybackHours(2000000, 0) == -1));
            // Money as typed and as shown.
            string[] typed = { "2500000", "2 500 000", "2,5 M", "2.5m", "200k", "200 k", "0", "1.000.000", "$40,000", "abc", "", "-5", "3 M" };
            double[] expected = { 2500000, 2500000, 2500000, 2500000, 200000, 200000, 0, 1000000, 40000, -1, -1, -1, 3000000 };
            bool allTyped = true;
            for (int i = 0; i < typed.Length; i++)
            {
                double v;
                bool parsed = RobRunCalc.ParseMoney(typed[i], out v);
                bool good = parsed ? v == expected[i] : expected[i] < 0;
                if (!good) { allTyped = false; t.AppendLine("typed \"" + typed[i] + "\": " + (parsed ? v.ToString(inv) : "refused") + ": FAILED"); }
            }
            t.AppendLine(typed.Length + " ways of typing money: " + ok(allTyped));
            bool allShown = true;
            foreach (double amount in new double[] { 0, 850, 200000, 600000, 2500000, 2000000, 76500000, 123456789 })
            {
                double back;
                string shown = RobRunCalc.Money(amount);
                if (!RobRunCalc.ParseMoney(shown, out back) || Math.Abs(back - amount) > amount * 0.006) { allShown = false; t.AppendLine("shown " + amount.ToString(inv) + " as \"" + shown + "\", read back as " + back.ToString(inv) + ": FAILED"); }
            }
            t.AppendLine("money shown and read back: " + ok(allShown));

            // The wipe.
            RobRunModule module = app.Module<RobRunModule>();
            TimersModule timers = app.Module<TimersModule>();
            t.AppendLine("server age refused when it is the whole life or more: " + ok(!module.SetServerAge(TimeSpan.FromDays(7)) && !module.SetServerAge(TimeSpan.FromDays(-1)) && !module.WipeKnown));
            module.SetServerAge(new TimeSpan(1, 19, 0, 0));
            TimeSpan left = module.Wipe - DateTime.Now;
            t.AppendLine("server 1 d 19 h old: wipe in " + RobRunCalc.Span(left) + " (expected 5 d 5 h): " + ok(Math.Abs(left.TotalMinutes - (5 * 24 + 5) * 60) < 1));
            Reminder one = timers.Add("wipe test 1", 60, Reminder.Custom, 0, false), two = timers.Add("wipe test 2", 30, Reminder.Custom, 0, true, "", 3);
            module.SetOwned(1, 4);
            module.SetBushes(2, 7);
            module.SetCrystals(0, 9);
            module.SetTitlePrice(1, 2100000);
            double everyHour = module.OwnedHourly;
            module.CollectsADay = 12;
            double halfTheTime = module.OwnedHourly;
            module.CollectsADay = 24;
            t.AppendLine("level 2: 4 owned bring " + everyHour.ToString(inv) + " an hour collected every hour, " + halfTheTime.ToString(inv) + " with 12 collections a day; buying 2 costs " + RobRunCalc.SettlementCost(module.Owned(1), 2, module.Research(1), module.TitlePrice(1)).ToString(inv) + ": "
                + ok(everyHour == 4 * RobRunCalc.DefaultHourly[1] && halfTheTime == everyHour / 2 && RobRunCalc.SettlementCost(module.Owned(1), 2, module.Research(1), module.TitlePrice(1)) == 4200000));
            module.Check(DateTime.Now.AddDays(1));
            t.AppendLine("a day later: still counting, timers still on: " + ok(module.WipeKnown && one.On && two.On));
            module.Check(module.Wipe.AddSeconds(1));
            t.AppendLine("at the wipe: timers off " + (!one.On && !two.On) + ", countdown cleared " + !module.WipeKnown + ", settlements " + module.OwnedCount + ", gold bushes " + module.Bushes[2] + ", crystals " + module.Crystals[0] + ", title price kept " + module.TitlePrice(1).ToString(inv) + ": "
                + ok(!one.On && !two.On && !module.WipeKnown && module.OwnedCount == 0 && module.Bushes[2] == 0 && module.Crystals[0] == 0 && module.TitlePrice(1) == 2100000));
            module.SetTitlePrice(1, RobRunCalc.DefaultTitle[1]);
            t.AppendLine("a timer for three shows as \"" + two.Label + "\": " + ok(two.Label == "wipe test 2 \u00d73" && one.Label == "wipe test 1"));
            timers.Remove(one);
            timers.Remove(two);
            return t.ToString();
        }
    }
}
