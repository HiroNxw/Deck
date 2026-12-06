// Deck / ROB RUN - the game's figures and the sums made with them. Nothing here touches the
// game: these are numbers typed into this file, and what the user types on the page.
//
// Where the figures come from (fan wikis that read the game's data, checked against each other
// in December 2026; the game is patched often, so they can be out of date):
//   - Harvest Bag at the Fence: 4,000 / 6,000 / 8,000 by rarity (uncommon = green, epic =
//     purple, legendary = gold). A bush gives 2 to 4 bags a harvest. A table holds 6 bushes.
//   - Mature Bush at the Smuggler: 30,000 / 45,000 / 60,000.
//   - Hard Crystal at the Smuggler: 30,000 / 45,000 / 75,000. A reactor gives one concentrate
//     (so one crystal) per cycle: 4, 6 or 8 a run for tier I, II, III. Which rarity comes out
//     is random and its odds are not published.
//   - Notoriety (crime level) 1 to 5 raises what the Fence pays by 0 / 10 / 20 / 35 / 50 % and
//     what the Smuggler pays by 0 / 5 / 10 / 15 / 25 %.
//   - Settlement Title: research once, then a price per title: 100 k + 200 k (level 1),
//     500 k + 2 M (level 2), 2 M + 6 M (level 3). What a settlement brings an hour is only known
//     from players, and depends on its residents: most sites give 40 to 60 k (level 1), about
//     250 k (level 2) and about 500 k (level 3). These can all be changed on the page.
//   - The tax of a settlement comes in a batch about once an hour, and no new batch builds up
//     until the last one is collected: an hour without collecting brings nothing.
//   - Grow time: a bare table takes 60 minutes; Fan 12 %, Water Pump 14 %, UV Lamp 24 %. Seven
//     of the ten sites checked take these off the time (all three: 30 minutes), three read them
//     as speed (all three: 40 minutes). The grow timer goes with the seven (RobRun.GrowMinutes).
using System;
using System.Drawing;
using System.Globalization;

namespace Deck
{
    static class RobRunCalc
    {
        public const int Uncommon = 0, Epic = 1, Legendary = 2;
        public static readonly Color[] RarityColor = { Color.FromArgb(0x4a, 0xde, 0x80), Color.FromArgb(0xa8, 0x55, 0xf7), Color.FromArgb(0xea, 0xb3, 0x08) };

        public static readonly double[] BagPrice = { 4000, 6000, 8000 };
        public static readonly double[] MatureBushPrice = { 30000, 45000, 60000 };
        public static readonly double[] CrystalPrice = { 30000, 45000, 75000 };
        public static readonly double[] FenceBonus = { 0, 0.10, 0.20, 0.35, 0.50 };
        public static readonly double[] SmugglerBonus = { 0, 0.05, 0.10, 0.15, 0.25 };
        public static readonly int[] CrystalsPerRun = { 4, 6, 8 };
        public const int MinBags = 2, MaxBags = 4, UsualBags = 3;   // a bush gives 2 to 4 bags: 3 on average

        public static readonly double[] DefaultResearch = { 100000, 500000, 2000000 };
        public static readonly double[] DefaultTitle = { 200000, 2000000, 6000000 };
        public static readonly double[] DefaultHourly = { 50000, 250000, 500000 };

        static int Level(int notoriety) { return Math.Max(1, Math.Min(5, notoriety)) - 1; }
        public static double AtFence(double price, int notoriety) { return price * (1 + FenceBonus[Level(notoriety)]); }
        public static double AtSmuggler(double price, int notoriety) { return price * (1 + SmugglerBonus[Level(notoriety)]); }

        // ---------- plants ----------

        // What one harvest of these bushes sells for, with this many bags from each bush.
        public static double Harvest(int[] bushes, double bagsEach, int notoriety)
        {
            double total = 0;
            for (int r = 0; r < 3; r++) total += bushes[r] * bagsEach * AtFence(BagPrice[r], notoriety);
            return total;
        }

        // What the bushes themselves sell for, mature.
        public static double BushesSold(int[] bushes, int notoriety)
        {
            double total = 0;
            for (int r = 0; r < 3; r++) total += bushes[r] * AtSmuggler(MatureBushPrice[r], notoriety);
            return total;
        }

        // ---------- laboratory ----------

        public static double CrystalsSold(int[] crystals, int notoriety)
        {
            double total = 0;
            for (int r = 0; r < 3; r++) total += crystals[r] * AtSmuggler(CrystalPrice[r], notoriety);
            return total;
        }

        // Minutes for a full run of a reactor (tier 0 to 2), as the reactor timer counts them.
        public static int RunMinutes(int tier, bool laboratory) { return RobRun.Minutes(Reminder.Reactor, (1 << tier) | (laboratory ? 8 : 0)); }

        public static int CrystalsARun(int[] reactors)
        {
            int total = 0;
            for (int t = 0; t < 3; t++) total += reactors[t] * CrystalsPerRun[t];
            return total;
        }

        // Crystals an hour when every reactor is started again the moment it finishes.
        public static double CrystalsAnHour(int[] reactors, bool laboratory)
        {
            double total = 0;
            for (int t = 0; t < 3; t++) total += reactors[t] * CrystalsPerRun[t] * 60.0 / RunMinutes(t, laboratory);
            return total;
        }

        // What a crystal is worth on average: by the mix of the crystals in stock, or the given
        // rarity for all of them when there is no stock to go by.
        public static double AverageCrystal(int[] stock, int otherwise, int notoriety)
        {
            int count = stock[0] + stock[1] + stock[2];
            return count > 0 ? CrystalsSold(stock, notoriety) / count : AtSmuggler(CrystalPrice[otherwise], notoriety);
        }

        // ---------- settlements ----------

        // Buying `more` settlements of one level: the research is paid once, by whoever has none yet.
        public static double SettlementCost(int owned, int more, double research, double title)
        {
            return more <= 0 ? 0 : (owned == 0 ? research : 0) + more * title;
        }

        // Hours until what was bought has brought in what it cost; -1 when it never does.
        public static double PaybackHours(double cost, double hourly) { return hourly <= 0 || cost < 0 ? -1 : cost / hourly; }

        // ---------- words ----------

        // "600 k", "2,5 M", "850".
        public static string Money(double value)
        {
            double abs = Math.Abs(value);
            string sign = value < 0 ? "-" : "";
            // Three figures are enough to read an amount by.
            if (abs >= 999500) return sign + (abs / 1000000).ToString(abs >= 99950000 ? "0" : abs >= 9995000 ? "0.#" : "0.##") + " M";
            if (abs >= 1000) return sign + (abs / 1000).ToString(abs >= 99950 ? "0" : "0.#") + " k";
            return sign + abs.ToString("0");
        }

        // What Money writes, and what people type: "2500000", "2 500 000", "2,5 M", "2.5m", "200k".
        public static bool ParseMoney(string typed, out double value)
        {
            value = 0;
            string t = (typed ?? "").Replace(" ", "").Replace(" ", "").Replace(" ", "").Replace("$", "").ToLowerInvariant();
            double times = 1;
            if (t.EndsWith("m")) { times = 1000000; t = t.Substring(0, t.Length - 1); }
            else if (t.EndsWith("k")) { times = 1000; t = t.Substring(0, t.Length - 1); }
            if (t.Length == 0) return false;
            // A comma or a point is a decimal sign in front of k or M; without one they only group the digits.
            if (times == 1) t = t.Replace(",", "").Replace(".", "");
            else t = t.Replace(',', '.');
            double number;
            if (!double.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)) return false;
            value = number * times;
            return value >= 0 && value <= 1e12;
        }

        // "5 j 4 h", "3 h 12 min", "12 min".
        public static string Span(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int minutes = (int)Math.Round(t.TotalMinutes);
            int d = minutes / 1440, h = minutes % 1440 / 60, m = minutes % 60;
            if (d > 0) return d + " " + L.T("j") + (h > 0 ? " " + h + " h" : "");
            if (h > 0) return h + " h" + (m > 0 ? " " + m + " min" : "");
            return m + " min";
        }

        static CultureInfo Culture { get { return new CultureInfo(L.Code == "en" ? "en-GB" : "fr-FR"); } }

        // "dim. 13 déc. 22:40" in the language Deck is shown in.
        public static string Day(DateTime when) { return when.ToString("ddd d MMM HH:mm", Culture); }

        // "ven. 12:45" for a time within the coming six days, else as Day.
        public static string ShortDay(DateTime when, DateTime now)
        {
            if (when < now || (when - now).TotalDays >= 6) return Day(when);
            return when.ToString("ddd HH:mm", Culture);
        }

        // "35" for 0.35.
        public static string Percent(double share) { return Math.Round(share * 100).ToString("0"); }
    }
}
