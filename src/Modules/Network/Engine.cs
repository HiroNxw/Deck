// Deck / Network - the ping engine and its sample store.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace Deck
{
    struct Sample
    {
        public long T;    // local time, in ticks
        public short R;   // router ping in ms, -1 = lost
        public short I;   // internet ping in ms, -1 = lost
        public short G;   // game server ping in ms, -1 = lost, -2 = not measured (no game server set)
    }

    // One lag spike: consecutive seconds where the internet ping was above the threshold or lost.
    class SpikeEvent
    {
        public long Start, End;
        public int PeakI = -1, PeakR = -1, PeakG = -1, Lost, Seconds;
        public bool Local;      // the router ping was bad too, so the problem is between the PC and the router
        public bool GameSeen;   // the game server was being pinged during the spike
        public bool GameBad;    // and its ping was above the threshold or lost too
    }

    // Says in words where the lag spikes of a period came from. It only reads what the pings
    // show: a spike during which the router answered badly too is on the local side (the Wi-Fi
    // or the cable, or the router itself); one during which the router answered well is beyond it.
    static class Fault
    {
        public static void Count(List<SpikeEvent> spikes, out int local, out int beyond, out int gameSeen, out int gameBad)
        {
            local = 0; beyond = 0; gameSeen = 0; gameBad = 0;
            foreach (SpikeEvent e in spikes)
            {
                if (e.Local) local++; else beyond++;
                if (e.GameSeen) gameSeen++;
                if (e.GameBad) gameBad++;
            }
        }

        // spikes: the spikes of the period. wireless: the PC is on Wi-Fi.
        // The counts use the same two words as the list below it, then one sentence of verdict.
        public static string Summary(List<SpikeEvent> spikes, bool wireless)
        {
            int local, beyond, seen, bad;
            Count(spikes, out local, out beyond, out seen, out bad);
            if (local + beyond == 0) return L.T("Aucun pic de lag sur cette période : la connexion est restée stable.");

            string link = wireless ? "Wi-Fi" : L.T("câble");
            string text = local + L.T(" réseau local, ") + beyond + L.T(" côté Internet. ");
            if (beyond == 0) text += L.T("Ça vient de chez toi (") + link + L.T(" ou routeur), pas du fournisseur.");
            else if (local == 0) text += L.T("Routeur hors de cause : fournisseur ou Internet.");
            else if (local > beyond) text += L.T("Surtout chez toi (") + link + L.T(" ou routeur).");
            else if (beyond > local) text += L.T("Surtout le fournisseur ou Internet.");
            else text += L.T("Autant l'un que l'autre.");
            if (seen > 0) text += L.T(" Serveur de jeu touché : ") + bad + L.T(" sur ") + seen + ".";
            return text;
        }
    }

    class RangeStats
    {
        public int Count, Lost, Worst = -1, Events, EventSeconds;
        public long WorstAt;
        public double Avg;
    }

    // How a ping value or a connection state is shown.
    static class PingLook
    {
        // Colour for a single ping value
        public static Color Of(int ms, NetworkSettings s)
        {
            if (ms < 0 || ms > s.SpikeMs) return Theme.Red;
            if (ms > s.WarnMs) return Theme.Yellow;
            return Theme.Green;
        }

        // Colour for a connection state: 0 good, 1 warning, 2 spike, 3 no data
        public static Color OfLevel(int level)
        {
            if (level == 0) return Theme.Green;
            if (level == 1) return Theme.Yellow;
            if (level == 2) return Theme.Red;
            return Theme.Grey;
        }

        public static string Ms(int ms) { return ms < 0 ? L.T("PERDU") : ms.ToString(CultureInfo.InvariantCulture) + " ms"; }
    }

    // Up to 24 hours of samples in memory, in time order.
    class Store
    {
        public readonly List<Sample> S = new List<Sample>(90000);
        public readonly List<SpikeEvent> Events = new List<SpikeEvent>();
        public int Version;

        static short Clamp(int v) { return (short)Math.Max(-1, Math.Min(30000, v)); }

        // Like Clamp, but keeps -2 (not measured).
        static short ClampGame(int v) { return (short)Math.Max(-2, Math.Min(30000, v)); }

        public void Add(long t, int r, int i, int g, int spikeMs)
        {
            Sample s;
            s.T = t; s.R = Clamp(r); s.I = Clamp(i); s.G = ClampGame(g);
            S.Add(s);
            Feed(s, spikeMs);
            if (S.Count > 89000) Trim(t - TimeSpan.TicksPerDay);
        }

        void Trim(long before)
        {
            int idx = IndexFrom(before);
            if (idx > 0) S.RemoveRange(0, idx);
            int e = 0;
            while (e < Events.Count && Events[e].End < before) e++;
            if (e > 0) { Events.RemoveRange(0, e); Version++; }
        }

        void Feed(Sample s, int spikeMs)
        {
            bool bad = s.I < 0 || s.I > spikeMs;
            if (!bad) return;
            SpikeEvent e = Events.Count > 0 ? Events[Events.Count - 1] : null;
            if (e == null || s.T - e.End > 25000000L)   // more than 2.5 s since the last bad second: a new spike
            {
                e = new SpikeEvent();
                e.Start = s.T;
                Events.Add(e);
            }
            e.End = s.T;
            e.Seconds++;
            if (s.I < 0) e.Lost++; else if (s.I > e.PeakI) e.PeakI = s.I;
            if (s.R > e.PeakR) e.PeakR = s.R;
            if (s.R < 0 || s.R > spikeMs) e.Local = true;
            if (s.G != -2)
            {
                e.GameSeen = true;
                if (s.G > e.PeakG) e.PeakG = s.G;
                if (s.G < 0 || s.G > spikeMs) e.GameBad = true;
            }
            Version++;
        }

        public void Rebuild(int spikeMs)
        {
            Events.Clear();
            for (int i = 0; i < S.Count; i++) Feed(S[i], spikeMs);
            Version++;
        }

        // Index of the first sample at or after t
        public int IndexFrom(long t)
        {
            int lo = 0, hi = S.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (S[mid].T < t) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        public RangeStats Stats(long from)
        {
            RangeStats st = new RangeStats();
            long sum = 0; int ok = 0;
            for (int i = IndexFrom(from); i < S.Count; i++)
            {
                Sample s = S[i];
                st.Count++;
                if (s.I < 0) { st.Lost++; continue; }
                sum += s.I; ok++;
                if (s.I > st.Worst) { st.Worst = s.I; st.WorstAt = s.T; }
            }
            st.Avg = ok > 0 ? (double)sum / ok : 0;
            for (int e = Events.Count - 1; e >= 0 && Events[e].End >= from; e--) { st.Events++; st.EventSeconds += Events[e].Seconds; }
            return st;
        }

        // One line of a daily log. Router and internet are always the last two columns. Logs
        // written since the game server ping exists have seven columns, with the game ping third
        // from the end; older lines have six and no game ping (g = -2). False for the header
        // line and anything else that isn't a sample.
        public static bool ParseLine(string line, out TimeSpan time, out int r, out int i, out int g)
        {
            time = TimeSpan.Zero; r = -1; i = -1; g = -2;
            if (line == null || line.Length < 12 || line[2] != ':') return false;
            string[] p = line.Split(',');
            if (p.Length < 6) return false;
            if (!TimeSpan.TryParseExact(p[0], "hh\\:mm\\:ss", CultureInfo.InvariantCulture, out time)) return false;
            if (!int.TryParse(p[p.Length - 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) return false;
            if (!int.TryParse(p[p.Length - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return false;
            if (p.Length >= 7)
            {
                int game;
                if (int.TryParse(p[p.Length - 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out game) && game >= -2) g = game;
            }
            return true;
        }

        // Read the last 24 hours back from the daily CSV logs so the graph is not empty after a restart.
        public void LoadHistory(string dir, int spikeMs)
        {
            DateTime now = DateTime.Now;
            long min = now.Ticks - TimeSpan.TicksPerDay;
            for (int d = 1; d >= 0; d--)
            {
                DateTime day = now.Date.AddDays(-d);
                string f = Path.Combine(dir, "netlog_" + day.ToString("yyyy-MM-dd") + ".csv");
                if (!File.Exists(f)) continue;
                try
                {
                    using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (StreamReader rd = new StreamReader(fs))
                    {
                        string line;
                        while ((line = rd.ReadLine()) != null)
                        {
                            TimeSpan ts; int r, i, g;
                            if (!ParseLine(line, out ts, out r, out i, out g)) continue;
                            long t = day.Ticks + ts.Ticks;
                            if (t < min || t > now.Ticks) continue;
                            Sample s;
                            s.T = t; s.R = Clamp(r); s.I = Clamp(i); s.G = ClampGame(g);
                            S.Add(s);
                        }
                    }
                }
                catch (Exception ex) { Log.Error("history", ex); }
            }
            S.Sort(delegate(Sample a, Sample b) { return a.T.CompareTo(b.T); });
            Rebuild(spikeMs);
        }
    }

    // One second's pings, kept until every reply is in.
    class Probe
    {
        public DateTime At;
        public Ping RP, IP, GP;
        public Task<PingReply> RT, IT, GT;
        public bool Game;   // a game server was set when this probe was sent
    }

    // Sends one ping to the router and one to the internet every second (and one to a game server
    // when its address is set in Settings) and records the results in memory and in a daily CSV
    // file (netlog_yyyy-MM-dd.csv). A ping is the same small network message the "ping" command
    // sends; nothing here looks at a game or its files.
    // The round-trip time is measured by Windows itself, so running at low priority does not distort it.
    class Engine
    {
        public readonly NetworkSettings Cfg;
        public readonly Store Data = new Store();
        public readonly string Dir;

        public string Router = "", Iface = "", Ssid = "", LinkText = "", LinkCsv = "";
        public bool Wireless;
        public int LastR = -1, LastI = -1, LastG = -2;
        public bool HasSample;

        public event Action SampleAdded;
        public event Action<SpikeEvent> SpikeStarted;

        const int TimeoutMs = 2500;   // no reply within this = lost
        readonly Queue<Probe> queue = new Queue<Probe>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        StreamWriter writer;
        string day = "";
        DateTime nextDue;
        int sent, connCalls, sinceFlush;
        volatile string ssidResult;
        volatile string ssidFor;

        public Engine(NetworkSettings cfg, string dir) { Cfg = cfg; Dir = dir; }

        public void Start()
        {
            Data.LoadHistory(Dir, Cfg.SpikeMs);
            UpdateConnection();
            nextDue = DateTime.Now;
            timer.Interval = 200;
            timer.Tick += delegate { try { Tick(); } catch (Exception ex) { Log.Error("tick", ex); } };
            timer.Start();
        }

        public void Flush()
        {
            try { if (writer != null) writer.Flush(); } catch { }
        }

        public void Stop()
        {
            timer.Stop();
            try { if (writer != null) { writer.Flush(); writer.Close(); } } catch { }
            writer = null;
        }

        // 0 good, 1 warning, 2 spike, 3 no live data. Looks at the last 12 seconds.
        public int Level()
        {
            List<Sample> s = Data.S;
            long from = DateTime.Now.Ticks - 12 * TimeSpan.TicksPerSecond;
            int worst = 0, n = 0; bool lost = false;
            for (int i = s.Count - 1; i >= 0 && s[i].T >= from; i--)
            {
                n++;
                if (s[i].I < 0) lost = true; else if (s[i].I > worst) worst = s[i].I;
            }
            if (n == 0 || !HasSample) return 3;
            if (lost || worst > Cfg.SpikeMs) return 2;
            if (worst > Cfg.WarnMs) return 1;
            return 0;
        }

        void Tick()
        {
            DateTime now = DateTime.Now;
            if (now >= nextDue)
            {
                Send(now);
                nextDue = nextDue.AddSeconds(1);
                if (nextDue < now) nextDue = now.AddSeconds(1);   // after sleep or a stall: do not send a burst
                if (++sent % 10 == 0) UpdateConnection();
            }
            Drain(now);
            string res = ssidResult;
            if (res != null)
            {
                if (ssidFor == Iface) Ssid = res;
                ssidResult = null;
            }
        }

        void Send(DateTime now)
        {
            Probe p = new Probe();
            p.At = now;
            if (Router.Length > 0)
            {
                try { p.RP = new Ping(); p.RT = p.RP.SendPingAsync(Router, TimeoutMs); } catch { p.RT = null; }
            }
            try { p.IP = new Ping(); p.IT = p.IP.SendPingAsync(Cfg.Target, TimeoutMs); } catch { p.IT = null; }
            string game = Cfg.GameTarget;
            if (game.Length > 0)
            {
                p.Game = true;
                try { p.GP = new Ping(); p.GT = p.GP.SendPingAsync(game, TimeoutMs); } catch { p.GT = null; }   // a name that can't be looked up counts as lost
            }
            queue.Enqueue(p);
        }

        // Record finished probes in the order they were sent, so the log stays in time order.
        void Drain(DateTime now)
        {
            while (queue.Count > 0)
            {
                Probe p = queue.Peek();
                bool done = (p.RT == null || p.RT.IsCompleted) && (p.IT == null || p.IT.IsCompleted) && (p.GT == null || p.GT.IsCompleted);
                if (!done && (now - p.At).TotalSeconds < 4) break;
                queue.Dequeue();
                Record(p.At, Ms(p.RT), Ms(p.IT), p.Game ? Ms(p.GT) : -2);
                try { if (p.RP != null) p.RP.Dispose(); } catch { }
                try { if (p.IP != null) p.IP.Dispose(); } catch { }
                try { if (p.GP != null) p.GP.Dispose(); } catch { }
            }
        }

        static int Ms(Task<PingReply> t)
        {
            if (t == null || !t.IsCompleted || t.IsCanceled) return -1;
            if (t.IsFaulted) { GC.KeepAlive(t.Exception); return -1; }
            PingReply r = t.Result;
            return (r != null && r.Status == IPStatus.Success) ? (int)Math.Min(30000L, r.RoundtripTime) : -1;
        }

        void Record(DateTime at, int r, int i, int g)
        {
            string d = at.ToString("yyyy-MM-dd");
            if (d != day) OpenLog(at, d);
            if (writer != null)
            {
                try
                {
                    writer.WriteLine(at.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "," + Iface.Replace(',', ' ') + "," + Ssid.Replace(',', ' ') + "," + LinkCsv + ","
                        + g.ToString(CultureInfo.InvariantCulture) + "," + r.ToString(CultureInfo.InvariantCulture) + "," + i.ToString(CultureInfo.InvariantCulture));
                    if (++sinceFlush >= 10) { writer.Flush(); sinceFlush = 0; }
                }
                catch (Exception ex) { Log.Error("write", ex); }
            }
            int before = Data.Events.Count;
            Data.Add(at.Ticks, r, i, g, Cfg.SpikeMs);
            LastR = r; LastI = i; LastG = g; HasSample = true;
            if (Data.Events.Count > before && SpikeStarted != null) SpikeStarted(Data.Events[Data.Events.Count - 1]);
            if (SampleAdded != null) SampleAdded();
        }

        void OpenLog(DateTime at, string d)
        {
            try { if (writer != null) { writer.Flush(); writer.Close(); } } catch { }
            writer = null;
            day = d;
            try
            {
                string f = Path.Combine(Dir, "netlog_" + d + ".csv");
                bool isNew = !File.Exists(f);
                writer = new StreamWriter(new FileStream(f, FileMode.Append, FileAccess.Write, FileShare.Read));
                if (isNew) writer.WriteLine("time,iface,ssid,link,game_ms,router_ms,internet_ms");   // game_ms: -2 = no game server set
                DateTime limit = at.Date.AddDays(-Cfg.KeepDays);
                foreach (string old in Directory.GetFiles(Dir, "netlog_*.csv"))
                {
                    string name = Path.GetFileNameWithoutExtension(old);
                    DateTime fd;
                    if (name.Length == 17 && DateTime.TryParseExact(name.Substring(7), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out fd) && fd < limit)
                        File.Delete(old);
                }
            }
            catch (Exception ex) { Log.Error("log", ex); }
        }

        // Which connection is in use (wired wins over Wi-Fi), its gateway and link speed.
        void UpdateConnection()
        {
            try
            {
                NetworkInterface best = null; string gw = null;
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    if (n.NetworkInterfaceType != NetworkInterfaceType.Ethernet && n.NetworkInterfaceType != NetworkInterfaceType.Wireless80211) continue;
                    string g = null;
                    foreach (GatewayIPAddressInformation gi in n.GetIPProperties().GatewayAddresses)
                    {
                        if (gi.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && gi.Address.ToString() != "0.0.0.0") { g = gi.Address.ToString(); break; }
                    }
                    if (g == null) continue;
                    if (best == null || (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && best.NetworkInterfaceType != NetworkInterfaceType.Ethernet)) { best = n; gw = g; }
                }
                if (best == null)
                {
                    Iface = "offline"; Router = ""; Ssid = ""; LinkText = ""; LinkCsv = ""; Wireless = false;
                    return;
                }
                bool changed = best.Name != Iface;
                Iface = best.Name;
                Router = gw;
                Wireless = best.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                long mbps = (long)Math.Round(best.Speed / 1000000.0);
                LinkCsv = mbps.ToString(CultureInfo.InvariantCulture) + "Mbps";
                LinkText = mbps >= 1000 ? (mbps / 1000.0).ToString("0.#") + " Gbit/s" : mbps + " Mbit/s";
                if (changed) Ssid = "";
                if (Wireless && (changed || Ssid.Length == 0 || connCalls % 3 == 0)) QuerySsid(Iface);
                connCalls++;
            }
            catch (Exception ex) { Log.Error("conn", ex); }
        }

        // The Wi-Fi network name, read in the background from the Windows network profile.
        void QuerySsid(string alias)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string name = "";
                try
                {
                    using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(
                        @"root\StandardCimv2", "SELECT Name, InterfaceAlias FROM MSFT_NetConnectionProfile"))
                    {
                        foreach (System.Management.ManagementBaseObject o in q.Get())
                        {
                            if (string.Equals(Convert.ToString(o["InterfaceAlias"]), alias, StringComparison.OrdinalIgnoreCase))
                            {
                                name = Convert.ToString(o["Name"]);
                                break;
                            }
                        }
                    }
                }
                catch { }
                ssidFor = alias;
                ssidResult = name;
            });
        }
    }
}
