// Deck / Network - this module's settings ("network." keys in data\settings.ini).
using System;

namespace Deck
{
    class NetworkSettings
    {
        static readonly int[] ValidRanges = { 60, 300, 900, 3600, 21600, 86400 };
        readonly Config c;

        public NetworkSettings(Config c) { this.c = c; }

        // Internet ping target.
        public string Target { get { return c.Get("network.Target", "1.1.1.1"); } set { c.Set("network.Target", value); } }

        // Optional third ping target: a game server's address. Empty = not measured.
        public string GameTarget { get { return c.Get("network.GameTarget", ""); } set { c.Set("network.GameTarget", value); } }

        // Above this (or lost) counts as a lag spike.
        public int SpikeMs { get { return c.GetInt("network.SpikeMs", 100, 20, 2000); } set { c.Set("network.SpikeMs", value); } }

        // Above this shows as a warning. Always below SpikeMs.
        public int WarnMs
        {
            get
            {
                int warn = c.GetInt("network.WarnMs", 50, 5, 1000), spike = SpikeMs;
                return warn >= spike ? Math.Max(5, spike / 2) : warn;
            }
            set { c.Set("network.WarnMs", value); }
        }

        // Daily logs older than this are deleted.
        public int KeepDays { get { return c.GetInt("network.KeepDays", 14, 1, 365); } set { c.Set("network.KeepDays", value); } }

        // The period the graph shows, in seconds.
        public int RangeSec
        {
            get
            {
                int v = c.GetInt("network.RangeSec", 300, 60, 86400);
                return Array.IndexOf(ValidRanges, v) < 0 ? 300 : v;
            }
            set { c.Set("network.RangeSec", value); }
        }

        public bool TrayNumber { get { return c.GetBool("network.TrayNumber", false); } set { c.Set("network.TrayNumber", value); } }
        public bool NotifySpikes { get { return c.GetBool("network.NotifySpikes", false); } set { c.Set("network.NotifySpikes", value); } }
        public bool CapChart { get { return c.GetBool("network.CapChart", false); } set { c.Set("network.CapChart", value); } }
        public bool ShowInternet { get { return c.GetBool("network.ShowInternet", true); } set { c.Set("network.ShowInternet", value); } }
        public bool ShowRouter { get { return c.GetBool("network.ShowRouter", true); } set { c.Set("network.ShowRouter", value); } }
        public bool ShowGame { get { return c.GetBool("network.ShowGame", true); } set { c.Set("network.ShowGame", value); } }
    }
}
