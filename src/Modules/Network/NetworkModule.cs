// Deck / Network - the lag monitor: pings the router and the internet every second (and a game
// server when one is set), logs the results, shows the current ping in the tray icon and lag
// spikes on its page, with where they came from.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace Deck
{
    class NetworkModule : IModule
    {
        DeckApp app;
        internal DeckApp App { get { return app; } }
        public NetworkSettings Cfg;
        public Engine Engine;

        IntPtr numberHandle = IntPtr.Zero;
        string iconKey = "";
        DateTime lastNotice = DateTime.MinValue;

        public string Id { get { return "network"; } }
        public string Title { get { return L.T("Réseau"); } }
        public string Glyph { get { return ""; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Cfg = new NetworkSettings(app.Cfg);
            string logs = Path.Combine(app.DataDir, "logs");
            Directory.CreateDirectory(logs);
            Engine = new Engine(Cfg, logs);
            Engine.SampleAdded += UpdateTray;
            Engine.SpikeStarted += OnSpike;
            app.ThemeChanged += RedrawTray;
            Microsoft.Win32.SystemEvents.SessionEnding += OnSessionEnding;
            Engine.Start();
        }

        public void Stop()
        {
            Microsoft.Win32.SystemEvents.SessionEnding -= OnSessionEnding;
            app.ThemeChanged -= RedrawTray;
            if (Engine != null) Engine.Stop();
            ShowDeckIcon();
            app.SetTrayText("Deck");
        }

        void OnSessionEnding(object sender, Microsoft.Win32.SessionEndingEventArgs e) { Engine.Flush(); }

        public Control CreatePage() { return new NetworkPage(this); }

        public void OpenLogFolder()
        {
            try { Process.Start("explorer.exe", "\"" + Engine.Dir + "\""); } catch { }
        }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle(L.T("Afficher le ping dans la zone de notification (au lieu de l'icône Deck)"), Cfg.TrayNumber, delegate(bool on) { Cfg.TrayNumber = on; RedrawTray(); });
            settings.Toggle(L.T("Me prévenir quand un pic de lag commence"), Cfg.NotifySpikes, delegate(bool on) { Cfg.NotifySpikes = on; });
            settings.Text(L.T("Serveur Internet à pinger"), Cfg.Target, Theme.Px(150), delegate(string typed)
            {
                string target = typed.Trim();
                if (target.Length == 0) target = "1.1.1.1";
                Cfg.Target = target;
                return target;
            });
            // The game server is pinged like the two others, from the next second on. Its address
            // is whatever the game's publisher gives for a ping test; Deck never asks the game.
            TextInput game = settings.Text(L.T("Serveur de jeu à pinger (vide = aucun)"), Cfg.GameTarget, Theme.Px(150), delegate(string typed)
            {
                string target = typed.Trim();
                if (target.Length > 100 || target.IndexOf(' ') >= 0) target = Cfg.GameTarget;   // not an address: keep the old one
                Cfg.GameTarget = target;
                return target;
            });
            // One click fills in the address Riot gives for a ping test of each League of Legends region.
            string[] regions = { "EUW", "EUNE", "NA" }, addresses = { "104.160.141.3", "104.160.142.3", "104.160.131.3" };
            Control[] chips = new Control[regions.Length];
            for (int i = 0; i < regions.Length; i++)
            {
                string address = addresses[i];
                Btn chip = new Btn(regions[i], BtnKind.Outline);
                chip.Height = Theme.Px(30);
                chip.Width = chip.PreferredWidth();
                chip.Click += delegate { Cfg.GameTarget = address; game.Value = address; };
                chips[i] = chip;
            }
            settings.Row(L.T("Raccourcis League of Legends"), SettingsBuilder.Group(Theme.Px(6), chips));
            settings.Number(L.T("Pic de lag au-dessus de (ms)"), Cfg.SpikeMs, 20, 2000, delegate(int ms) { Cfg.SpikeMs = ms; Engine.Data.Rebuild(ms); RedrawTray(); });
            settings.Number(L.T("Avertissement au-dessus de (ms)"), Cfg.WarnMs, 5, 1000, delegate(int ms) { Cfg.WarnMs = ms; RedrawTray(); });
            settings.Number(L.T("Conserver les journaux (jours)"), Cfg.KeepDays, 1, 365, delegate(int days) { Cfg.KeepDays = days; });
            settings.Button(L.T("Journaux (un fichier CSV par jour)"), L.T("Ouvrir le dossier"), OpenLogFolder);
        }

        public void AddTrayItems(TrayMenu menu)
        {
            menu.Label(Title);
            menu.Item("\uE8B7", L.T("Ouvrir le dossier des journaux"), OpenLogFolder);
        }

        void OnSpike(SpikeEvent ev)
        {
            if (!Cfg.NotifySpikes || (DateTime.Now - lastNotice).TotalSeconds < 60) return;
            lastNotice = DateTime.Now;
            string text = "Internet " + PingLook.Ms(Engine.LastI) + L.T("  ·  Routeur ") + PingLook.Ms(Engine.LastR);
            if (Engine.LastG != -2) text += L.T("  ·  Jeu ") + PingLook.Ms(Engine.LastG);
            app.Notify(L.T("Pic de lag"), text, true, delegate { app.ShowWindow(Id); });
        }

        // Self check of the parts that don't need a network: reading old and new log lines, how
        // a spike is attributed, and the summary sentence. Returns "ok"/"FAILED" lines.
        public static string SelfCheck()
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            TimeSpan t; int r, i, g;

            bool six = Store.ParseLine("12:34:56,Ethernet,,1000Mbps,3,25", out t, out r, out i, out g) && t == new TimeSpan(12, 34, 56) && r == 3 && i == 25 && g == -2;
            report.AppendLine((six ? "ok" : "FAILED") + ": a 6-column line (before the game ping) is read, game = not measured");
            bool seven = Store.ParseLine("12:34:56,Wi-Fi,Home,866Mbps,31,2,24", out t, out r, out i, out g) && r == 2 && i == 24 && g == 31;
            report.AppendLine((seven ? "ok" : "FAILED") + ": a 7-column line is read with its game ping");
            bool off = Store.ParseLine("00:00:01,Wi-Fi,Home,866Mbps,-2,-1,-1", out t, out r, out i, out g) && r == -1 && i == -1 && g == -2;
            report.AppendLine((off ? "ok" : "FAILED") + ": a 7-column line without a game server, with both pings lost");
            bool headers = !Store.ParseLine("time,iface,ssid,link,router_ms,internet_ms", out t, out r, out i, out g)
                && !Store.ParseLine("time,iface,ssid,link,game_ms,router_ms,internet_ms", out t, out r, out i, out g)
                && !Store.ParseLine("", out t, out r, out i, out g) && !Store.ParseLine("12:34:56,x,y", out t, out r, out i, out g);
            report.AppendLine((headers ? "ok" : "FAILED") + ": both header lines and broken lines are skipped");

            // Two spikes fed through the store: one with a slow router, one with a slow game server.
            Store store = new Store();
            long second = TimeSpan.TicksPerSecond, start = new DateTime(2026, 1, 1).Ticks;
            store.Add(start, 2, 20, -2, 100);
            store.Add(start + second, 120, 150, -2, 100);
            store.Add(start + 2 * second, 2, 20, 30, 100);
            store.Add(start + 10 * second, 2, -1, 180, 100);
            store.Add(start + 11 * second, 2, 20, 30, 100);
            bool fed = store.Events.Count == 2 && store.Events[0].Local && !store.Events[0].GameSeen && !store.Events[1].Local && store.Events[1].GameBad && store.Events[1].PeakG == 180 && store.Events[1].Lost == 1;
            report.AppendLine((fed ? "ok" : "FAILED") + ": a spike with a slow router is local, one with a good router is not, and the game ping is noted");

            int local, beyond, seen, bad;
            List<SpikeEvent> mixed = new List<SpikeEvent>();
            for (int k = 0; k < 4; k++)
            {
                SpikeEvent e = new SpikeEvent();
                e.Local = k < 3;
                mixed.Add(e);
            }
            Fault.Count(mixed, out local, out beyond, out seen, out bad);
            report.AppendLine((local == 3 && beyond == 1 && seen == 0 ? "ok" : "FAILED") + ": 3 local + 1 beyond the router -> " + Fault.Summary(mixed, true));
            List<SpikeEvent> provider = new List<SpikeEvent>();
            provider.Add(new SpikeEvent()); provider.Add(new SpikeEvent());
            provider[0].GameSeen = provider[1].GameSeen = provider[1].GameBad = true;
            Fault.Count(provider, out local, out beyond, out seen, out bad);
            report.AppendLine((local == 0 && beyond == 2 && seen == 2 && bad == 1 ? "ok" : "FAILED") + ": 2 beyond the router, game server hit once -> " + Fault.Summary(provider, false));
            List<SpikeEvent> onlyLocal = mixed.GetRange(0, 3);
            report.AppendLine((Fault.Summary(onlyLocal, false) != Fault.Summary(onlyLocal, true) ? "ok" : "FAILED") + ": only local, on cable -> " + Fault.Summary(onlyLocal, false));
            string none = Fault.Summary(new List<SpikeEvent>(), true);
            report.AppendLine((none.Length > 0 && none == Fault.Summary(new List<SpikeEvent>(), false) ? "ok" : "FAILED") + ": no spike -> " + none);
            return report.ToString();
        }

        // ---------- tray icon: Deck's own icon, or the current ping as a number ----------

        void RedrawTray()
        {
            iconKey = "";
            UpdateTray();
        }

        void UpdateTray()
        {
            bool number = Cfg.TrayNumber && Engine.HasSample;
            Color colour = PingLook.Of(Engine.LastI, Cfg);
            string key = number ? "n" + Engine.LastI + ":" + colour.ToArgb() : "deck";
            if (key != iconKey)
            {
                iconKey = key;
                if (number) SetNumberIcon(Engine.LastI, colour); else ShowDeckIcon();
            }

            string tip = "Deck";
            if (Engine.HasSample)
            {
                RangeStats st = Engine.Data.Stats(DateTime.Now.Ticks - 600 * TimeSpan.TicksPerSecond);
                tip = "Internet " + PingLook.Ms(Engine.LastI) + L.T("  Routeur ") + PingLook.Ms(Engine.LastR) + "\n" + st.Events + (st.Events > 1 ? L.T(" pics") : L.T(" pic")) + L.T(" sur les 10 dernières min");
            }
            app.SetTrayText(tip);
        }

        void ShowDeckIcon()
        {
            app.SetTrayIcon(null);
            if (numberHandle != IntPtr.Zero) Native.DestroyIcon(numberHandle);
            numberHandle = IntPtr.Zero;
            iconKey = "deck";
        }

        static Bitmap RenderNumber(int ms, Color c, int n)
        {
            string t = ms < 0 ? "X" : (ms > 999 ? "1k" : ms.ToString());
            float px = t.Length >= 3 ? n * 0.56f : n * 0.80f;
            Bitmap b = new Bitmap(n, n);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(t, f, br, new RectangleF(-n, 0, 3 * n, n), sf);
            }
            return b;
        }

        void SetNumberIcon(int ms, Color c)
        {
            using (Bitmap b = RenderNumber(ms, c, SystemInformation.SmallIconSize.Width))
            {
                IntPtr h = b.GetHicon();
                app.SetTrayIcon(Icon.FromHandle(h));
                if (numberHandle != IntPtr.Zero) Native.DestroyIcon(numberHandle);
                numberHandle = h;
            }
        }
    }
}
