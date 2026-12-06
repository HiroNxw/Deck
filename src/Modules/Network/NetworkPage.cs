// Deck / Network - the lag monitor page: live status, stat tiles, the ping graph and the spike
// list with a line saying where the spikes came from. When a game server is set in Settings it
// gets a tile and a line in the graph too.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace Deck
{
    class NetworkPage : Control
    {
        static readonly int[] Ranges = { 60, 300, 900, 3600, 21600, 86400 };
        static readonly string[] RangeNames = { "1 min", "5 min", "15 min", "1 h", "6 h", "24 h" };
        static readonly int[] XSteps = { 10, 60, 180, 600, 3600, 10800 };
        static readonly int[] YSteps = { 50, 100, 150, 200, 300, 500, 750, 1000, 1500, 2000, 3000 };
        static readonly int[] YInts = { 10, 25, 50, 50, 100, 100, 250, 250, 500, 500, 1000 };

        readonly NetworkModule module;
        readonly Engine eng;
        readonly NetworkSettings cfg;
        StatusHeader header;
        Btn btnLogs, settingsLink, tInternet, tRouter, tGame, tCap;
        Btn[] rangeBtns;
        StatCard cInternet, cRouter, cGame, cAvg, cWorst, cSpikes, cLoss;
        StatCard[] cards;
        Chart chart;
        ChartArea area;
        Series sFill, sInet, sRouter, sGame, sLost;
        StripLine thr;
        SpikePanel spikes;
        Txt hint;
        string listKey = "";
        readonly bool game;   // a game server is set: it has its own tile, graph line and on/off button

        public NetworkPage(NetworkModule module)
        {
            this.module = module;
            eng = module.Engine;
            cfg = module.Cfg;
            game = cfg.GameTarget.Length > 0;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            Build();
            DoLayout();
            eng.SampleAdded += RefreshLive;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) eng.SampleAdded -= RefreshLive;
            base.Dispose(disposing);
        }

        // The period as it reads in a sentence.
        static string RangeSub(int index)
        {
            switch (index)
            {
                case 0: return L.T("dernière minute");
                case 1: return L.T("5 dernières min");
                case 2: return L.T("15 dernières min");
                case 3: return L.T("dernière heure");
                case 4: return L.T("6 dernières heures");
                default: return L.T("24 dernières heures");
            }
        }

        static Color GameColor { get { return Theme.AccentColor("violet", Theme.Dark); } }

        // How many of the graph's lines are switched on.
        int LinesShown() { return (cfg.ShowInternet ? 1 : 0) + (cfg.ShowRouter ? 1 : 0) + (game && cfg.ShowGame ? 1 : 0); }

        void Build()
        {
            header = new StatusHeader();
            btnLogs = new Btn(L.T("Ouvrir les journaux"), BtnKind.Outline);
            btnLogs.Click += delegate { module.OpenLogFolder(); };

            cInternet = new StatCard("Internet"); cRouter = new StatCard(L.T("Routeur")); cAvg = new StatCard(L.T("Moyenne"));
            cWorst = new StatCard(L.T("Pire")); cSpikes = new StatCard(L.T("Pics de lag"));
            // With the game tile there are seven across, so the last one gets a shorter caption.
            cLoss = new StatCard(game ? L.T("Pertes") : L.T("Perte de paquets"));
            if (game)
            {
                cGame = new StatCard(L.T("Jeu"));
                cards = new StatCard[] { cInternet, cRouter, cGame, cAvg, cWorst, cSpikes, cLoss };
            }
            else cards = new StatCard[] { cInternet, cRouter, cAvg, cWorst, cSpikes, cLoss };

            // The line that was left on may have been the game's, and the game server is gone.
            if (LinesShown() == 0) cfg.ShowInternet = true;

            tInternet = new Btn("Internet", BtnKind.Ghost); tInternet.HasDot = true; tInternet.DotColor = Theme.Blue;
            tRouter = new Btn(L.T("Routeur"), BtnKind.Ghost); tRouter.HasDot = true; tRouter.DotColor = Theme.Orange;
            tInternet.Click += delegate
            {
                if (cfg.ShowInternet && LinesShown() == 1) return;   // keep at least one line visible
                cfg.ShowInternet = !cfg.ShowInternet; RefreshAll();
            };
            tRouter.Click += delegate
            {
                if (cfg.ShowRouter && LinesShown() == 1) return;
                cfg.ShowRouter = !cfg.ShowRouter; RefreshAll();
            };
            if (game)
            {
                tGame = new Btn(L.T("Jeu"), BtnKind.Ghost); tGame.HasDot = true; tGame.DotColor = GameColor;
                tGame.Click += delegate
                {
                    if (cfg.ShowGame && LinesShown() == 1) return;
                    cfg.ShowGame = !cfg.ShowGame; RefreshAll();
                };
            }
            tCap = new Btn(L.T("Limiter à 200 ms"), BtnKind.Ghost);
            tCap.Click += delegate { cfg.CapChart = !cfg.CapChart; RefreshAll(); };

            rangeBtns = new Btn[Ranges.Length];
            for (int i = 0; i < Ranges.Length; i++)
            {
                int sec = Ranges[i];
                Btn b = new Btn(RangeNames[i], BtnKind.Ghost);
                b.Click += delegate { cfg.RangeSec = sec; RefreshAll(); };
                rangeBtns[i] = b;
            }

            BuildChart();
            spikes = new SpikePanel();
            hint = new Txt("", Theme.Sub, Tone.Dim);

            settingsLink = module.App.SettingsLink(module.Id);
            Controls.Add(header); Controls.Add(btnLogs); Controls.Add(settingsLink);
            foreach (StatCard c in cards) Controls.Add(c);
            Controls.Add(tInternet); Controls.Add(tRouter); Controls.Add(tCap);
            if (game) Controls.Add(tGame);
            foreach (Btn b in rangeBtns) Controls.Add(b);
            Controls.Add(chart); Controls.Add(spikes); Controls.Add(hint);
        }

        void BuildChart()
        {
            chart = new Chart();
            chart.BackColor = Theme.Bg;
            chart.AntiAliasing = AntiAliasingStyles.All;
            chart.TextAntiAliasingQuality = TextAntiAliasingQuality.High;

            area = new ChartArea("main");
            area.BackColor = Theme.Bg;
            area.BorderWidth = 0;
            area.Position = new ElementPosition(0f, 1f, 100f, 98f);   // use the whole control, no outer margin
            Axis ax = area.AxisX, ay = area.AxisY;
            ax.LineColor = Theme.Border;
            ay.LineColor = Theme.Bg;
            ax.MajorGrid.Enabled = false;
            ay.MajorGrid.LineColor = Theme.Grid;
            ax.MajorTickMark.Enabled = false;
            ay.MajorTickMark.Enabled = false;
            ax.LabelStyle.ForeColor = Theme.TextDim;
            ay.LabelStyle.ForeColor = Theme.TextDim;
            ax.LabelStyle.Font = Theme.Sub;
            ay.LabelStyle.Font = Theme.Sub;
            // Left on, the chart replaces the font with one of its own sizes, which is tiny on a scaled screen.
            ax.IsLabelAutoFit = false;
            ay.IsLabelAutoFit = false;
            ax.LabelStyle.Format = "HH:mm";
            ay.LabelStyle.Format = "0' ms'";
            ax.IsMarginVisible = false;
            ay.Minimum = 0; ay.Maximum = 50; ay.Interval = 10;

            // Dashed line at the spike threshold
            thr = new StripLine();
            thr.Interval = 0;
            thr.StripWidth = 0;
            thr.BorderWidth = 1;
            thr.BorderDashStyle = ChartDashStyle.Dash;
            thr.BorderColor = Color.FromArgb(140, Theme.Red);
            thr.IntervalOffset = cfg.SpikeMs;
            ay.StripLines.Add(thr);
            chart.ChartAreas.Add(area);

            sFill = NewSeries("fill", SeriesChartType.Area, Color.FromArgb(Theme.Dark ? 50 : 35, Theme.Blue), 0);
            sRouter = NewSeries("router", SeriesChartType.Line, Theme.Orange, Math.Max(1, Theme.Px(1)));
            sGame = NewSeries("game", SeriesChartType.Line, GameColor, Math.Max(1, Theme.Px(1)));   // stays empty without a game server
            sInet = NewSeries("internet", SeriesChartType.Line, Theme.Blue, Math.Max(2, Theme.Px(2)));
            sInet.ToolTip = "Internet  #VALX{HH:mm:ss}  ·  #VALY{0} ms";
            sRouter.ToolTip = L.T("Routeur  #VALX{HH:mm:ss}  ·  #VALY{0} ms");
            sGame.ToolTip = L.T("Jeu  #VALX{HH:mm:ss}  ·  #VALY{0} ms");

            sLost = new Series("lost");
            sLost.ChartType = SeriesChartType.Point;
            sLost.XValueType = ChartValueType.DateTime;
            sLost.MarkerStyle = MarkerStyle.Cross;
            sLost.MarkerSize = Theme.Px(8);
            sLost.MarkerColor = Theme.Red;
            sLost.Color = Theme.Red;
            sLost.ToolTip = L.T("Paquet perdu  #VALX{HH:mm:ss}");
            chart.Series.Add(sLost);
        }

        Series NewSeries(string name, SeriesChartType type, Color color, int width)
        {
            Series s = new Series(name);
            s.ChartType = type;
            s.XValueType = ChartValueType.DateTime;
            s.Color = color;
            s.BorderWidth = width;
            s.EmptyPointStyle.Color = Color.Transparent;
            s.EmptyPointStyle.BorderWidth = 0;
            s.EmptyPointStyle.MarkerStyle = MarkerStyle.None;
            chart.Series.Add(s);
            return s;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (header == null || settingsLink == null || Width < 50 || Height < 50) return;
            int m = Theme.Px(24), gap = Theme.Px(10), w = ClientSize.Width, h = ClientSize.Height;
            int bh = Theme.Px(32);

            btnLogs.Bounds = new Rectangle(w - m - btnLogs.PreferredWidth(), Theme.Px(22), btnLogs.PreferredWidth(), bh);
            settingsLink.Bounds = new Rectangle(btnLogs.Left - gap - settingsLink.Width, btnLogs.Top, settingsLink.Width, bh);
            header.Bounds = new Rectangle(m, Theme.Px(14), Math.Max(50, settingsLink.Left - m - gap), Theme.Px(56));

            int cy = Theme.Px(84), ch = Theme.Px(98);
            int cw = (w - 2 * m - (cards.Length - 1) * gap) / cards.Length;
            for (int i = 0; i < cards.Length; i++)
            {
                int x = m + i * (cw + gap);
                cards[i].Bounds = new Rectangle(x, cy, i == cards.Length - 1 ? w - m - x : cw, ch);
            }

            int ty = cy + ch + Theme.Px(14);
            int tx = m;
            int bw = tInternet.PreferredWidth(); tInternet.Bounds = new Rectangle(tx, ty, bw, bh); tx += bw + Theme.Px(4);
            bw = tRouter.PreferredWidth(); tRouter.Bounds = new Rectangle(tx, ty, bw, bh); tx += bw + Theme.Px(4);
            if (game) { bw = tGame.PreferredWidth(); tGame.Bounds = new Rectangle(tx, ty, bw, bh); }
            int rx = w - m;
            bw = tCap.PreferredWidth(); rx -= bw; tCap.Bounds = new Rectangle(rx, ty, bw, bh); rx -= Theme.Px(12);
            for (int i = rangeBtns.Length - 1; i >= 0; i--)
            {
                bw = rangeBtns[i].PreferredWidth();
                rx -= bw;
                rangeBtns[i].Bounds = new Rectangle(rx, ty, bw, bh);
                rx -= Theme.Px(2);
            }

            int top = ty + bh + Theme.Px(10);
            int sw = Theme.Px(280);
            int hintH = Theme.Px(20);
            spikes.Bounds = new Rectangle(w - m - sw, top, sw, Math.Max(40, h - m - top));
            chart.Bounds = new Rectangle(m - Theme.Px(8), top, Math.Max(60, w - 2 * m - sw - gap + Theme.Px(8)), Math.Max(40, h - m - hintH - top));
            hint.Bounds = new Rectangle(m, chart.Bottom + Theme.Px(2), Math.Max(20, chart.Width - Theme.Px(8)), hintH);
        }

        // Show the current state as soon as the page exists, not only when the next ping comes in.
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RefreshAll(); }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible) RefreshAll(); }

        void RefreshAll()
        {
            if (rangeBtns == null) return;
            for (int i = 0; i < Ranges.Length; i++) rangeBtns[i].SetChecked(Ranges[i] == cfg.RangeSec);
            tInternet.SetChecked(cfg.ShowInternet);
            tRouter.SetChecked(cfg.ShowRouter);
            if (game) tGame.SetChecked(cfg.ShowGame);
            tCap.SetChecked(cfg.CapChart);
            listKey = "";
            RefreshLive();
        }

        void RefreshLive()
        {
            if (!Visible || IsDisposed) return;
            try { UpdateHeader(); UpdateCards(); UpdateChart(); UpdateSpikes(); }
            catch (Exception ex) { Log.Error("refresh", ex); }
        }

        int RangeIndex() { return Math.Max(0, Array.IndexOf(Ranges, cfg.RangeSec)); }

        void UpdateHeader()
        {
            int level = eng.Level();
            string title;
            if (level == 3) title = eng.Iface == "offline" ? L.T("Hors ligne") : L.T("Démarrage…");
            else if (eng.LastI < 0 && eng.LastR < 0) title = L.T("Connexion perdue");
            else if (level == 2) title = L.T("Pic de lag détecté");
            else if (level == 1) title = L.T("Instable");
            else title = "Stable";

            string sub;
            if (eng.Iface == "offline" || eng.Iface.Length == 0) sub = L.T("Aucune connexion réseau");
            else
            {
                sub = eng.Wireless ? "Wi-Fi" : "Ethernet";
                if (eng.Ssid.Length > 0) sub += "  ·  " + eng.Ssid;
                if (eng.LinkText.Length > 0) sub += "  ·  " + eng.LinkText;
                sub += L.T("  ·  routeur ") + eng.Router;
            }
            header.Set(title, sub, PingLook.OfLevel(level));
        }

        void UpdateCards()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            long from = DateTime.Now.Ticks - cfg.RangeSec * TimeSpan.TicksPerSecond;
            RangeStats st = eng.Data.Stats(from);
            string period = RangeSub(RangeIndex());
            string target = cfg.Target;

            if (eng.HasSample)
            {
                cInternet.Set(eng.LastI < 0 ? L.T("PERDU") : eng.LastI.ToString(inv), eng.LastI < 0 ? "" : "ms", L.T("vers ") + target, PingLook.Of(eng.LastI, cfg));
                cRouter.Set(eng.LastR < 0 ? L.T("PERDU") : eng.LastR.ToString(inv), eng.LastR < 0 ? "" : "ms",
                    eng.Router.Length > 0 ? L.T("vers ") + eng.Router : L.T("aucun routeur trouvé"), PingLook.Of(eng.LastR, cfg));
            }
            else
            {
                cInternet.Set("–", "", L.T("vers ") + target, Theme.Text);
                cRouter.Set("–", "", "", Theme.Text);
            }
            if (game)
            {
                // -2: the first ping to the game server hasn't come back yet.
                string to = L.T("vers ") + cfg.GameTarget;
                if (!eng.HasSample || eng.LastG == -2) cGame.Set("–", "", to, Theme.Text);
                else cGame.Set(eng.LastG < 0 ? L.T("PERDU") : eng.LastG.ToString(inv), eng.LastG < 0 ? "" : "ms", to, PingLook.Of(eng.LastG, cfg));
            }

            bool any = st.Count - st.Lost > 0;
            cAvg.Set(any ? st.Avg.ToString("0.0") : "–", any ? "ms" : "", period, Theme.Text);
            cWorst.Set(any ? st.Worst.ToString(inv) : "–", any ? "ms" : "",
                any ? L.T("à ") + new DateTime(st.WorstAt).ToString("HH:mm:ss") : period, any ? PingLook.Of(st.Worst, cfg) : Theme.Text);
            cSpikes.Set(st.Events.ToString(inv), "",
                st.Events > 0 ? st.EventSeconds + L.T(" s de lag  ·  ") + period : period, st.Events > 0 ? Theme.Red : Theme.Green);
            double loss = st.Count > 0 ? 100.0 * st.Lost / st.Count : 0;
            cLoss.Set(loss.ToString(loss < 10 ? "0.0" : "0"), "%", st.Lost + (st.Lost > 1 ? L.T(" pings perdus sur ") : L.T(" ping perdu sur ")) + st.Count, st.Lost > 0 ? Theme.Red : Theme.Green);
        }

        static DataPoint Gap(double x)
        {
            DataPoint p = new DataPoint(x, 0);
            p.IsEmpty = true;
            return p;
        }

        static void Fill(Series s, List<DataPoint> pts)
        {
            s.Points.Clear();
            for (int i = 0; i < pts.Count; i++) s.Points.Add(pts[i]);
        }

        // Rebuilds the graph for the selected period. Long periods are grouped into at most ~600 slices,
        // each showing its worst ping, so a spike is never averaged away and the redraw stays instant.
        void UpdateChart()
        {
            long nowT = DateTime.Now.Ticks;
            int range = cfg.RangeSec, spikeMs = cfg.SpikeMs;
            long fromT = nowT - range * TimeSpan.TicksPerSecond;
            int w = Math.Max(1, (int)Math.Ceiling(range / 600.0));
            long wT = w * TimeSpan.TicksPerSecond;
            long gapT = (long)(Math.Max(5.0, 2.5 * w) * TimeSpan.TicksPerSecond);
            bool showI = cfg.ShowInternet, showR = cfg.ShowRouter, showG = game && cfg.ShowGame, capped = cfg.CapChart;
            int cap = capped ? 200 : int.MaxValue;

            List<Sample> S = eng.Data.S;
            int n = S.Count;
            List<DataPoint> pf = new List<DataPoint>(700), pi = new List<DataPoint>(700), pr = new List<DataPoint>(700), pg = new List<DataPoint>(showG ? 700 : 0);
            List<double> lostX = new List<double>();
            int vmax = 0;
            long curB = 0, prevT = 0;
            bool any = false, lost = false;
            int mi = -1, mr = -1, mg = -1;

            for (int i = eng.Data.IndexFrom(fromT); i <= n; i++)
            {
                bool end = i == n;
                Sample s = end ? default(Sample) : S[i];
                long b = end ? 0 : s.T / wT;
                if (any && (end || b != curB))
                {
                    double x = new DateTime(curB * wT + (w > 1 ? wT / 2 : 0)).ToOADate();
                    if (showI)
                    {
                        if (mi >= 0)
                        {
                            int y = Math.Min(mi, cap);
                            pf.Add(new DataPoint(x, y)); pi.Add(new DataPoint(x, y));
                            if (y > vmax) vmax = y;
                        }
                        else { pf.Add(Gap(x)); pi.Add(Gap(x)); }
                        if (lost) lostX.Add(x);
                    }
                    if (showR)
                    {
                        if (mr >= 0)
                        {
                            int y = Math.Min(mr, cap);
                            pr.Add(new DataPoint(x, y));
                            if (y > vmax) vmax = y;
                        }
                        else pr.Add(Gap(x));
                    }
                    if (showG)
                    {
                        // A slice with no game ping (lost, or from before the server was set) leaves a gap.
                        if (mg >= 0)
                        {
                            int y = Math.Min(mg, cap);
                            pg.Add(new DataPoint(x, y));
                            if (y > vmax) vmax = y;
                        }
                        else pg.Add(Gap(x));
                    }
                    if (!end && s.T - prevT > gapT)   // Deck was not running: break the lines
                    {
                        double gx = new DateTime((prevT + s.T) / 2).ToOADate();
                        pf.Add(Gap(gx)); pi.Add(Gap(gx)); pr.Add(Gap(gx));
                        if (showG) pg.Add(Gap(gx));
                    }
                    mi = -1; mr = -1; mg = -1; lost = false;
                }
                if (end) break;
                curB = b; any = true;
                if (s.I < 0) lost = true; else if (s.I > mi) mi = s.I;
                if (s.R > mr) mr = s.R;
                if (s.G > mg) mg = s.G;   // -1 (lost) and -2 (not measured) never count
                prevT = s.T;
            }

            int ymax = 50, yint = 10;
            if (capped) { ymax = 200; yint = 50; }
            else
            {
                for (int k = 0; k < YSteps.Length; k++)
                {
                    ymax = YSteps[k]; yint = YInts[k];
                    if (YSteps[k] >= vmax * 1.08) break;
                }
            }

            chart.Series.SuspendUpdates();
            Fill(sFill, pf); Fill(sInet, pi); Fill(sRouter, pr); Fill(sGame, pg);
            sLost.Points.Clear();
            for (int i = 0; i < lostX.Count; i++) sLost.Points.AddXY(lostX[i], ymax * 0.965);

            Axis ax = area.AxisX, ay = area.AxisY;
            ax.Maximum = new DateTime(nowT).ToOADate();   // maximum first: it only ever moves forward
            ax.Minimum = new DateTime(fromT).ToOADate();
            int step = XSteps[RangeIndex()];
            long stepT = step * TimeSpan.TicksPerSecond;
            long first = ((fromT + stepT - 1) / stepT) * stepT;   // labels sit on round times
            ax.IntervalType = DateTimeIntervalType.Seconds;
            ax.Interval = step;
            ax.IntervalOffsetType = DateTimeIntervalType.Seconds;
            ax.IntervalOffset = (first - fromT) / (double)TimeSpan.TicksPerSecond;
            ax.LabelStyle.Format = range <= 60 ? "HH:mm:ss" : "HH:mm";
            ay.Maximum = ymax;
            ay.Interval = yint;
            thr.IntervalOffset = spikeMs;
            thr.BorderColor = spikeMs < ymax ? Color.FromArgb(140, Theme.Red) : Color.Transparent;
            chart.Series.ResumeUpdates();

            string text = w > 1 ? L.T("Chaque point est le pire ping d'une tranche de ") + w + L.T(" secondes.") : L.T("Un point par seconde.");
            text += L.T("   Pointillés = seuil de pic (") + spikeMs + L.T(" ms).   Croix rouges = paquets perdus.");
            hint.Set(text, Tone.Dim);
        }

        void UpdateSpikes()
        {
            long from = DateTime.Now.Ticks - cfg.RangeSec * TimeSpan.TicksPerSecond;
            List<SpikeEvent> evs = eng.Data.Events;
            int first = evs.Count;
            while (first > 0 && evs[first - 1].End >= from) first--;
            string key = eng.Data.Version + ":" + first + ":" + evs.Count + ":" + cfg.RangeSec + ":" + eng.Wireless;
            if (key == listKey) return;
            listKey = key;
            List<SpikeEvent> show = new List<SpikeEvent>();
            for (int i = evs.Count - 1; i >= first && show.Count < 300; i--) show.Add(evs[i]);
            spikes.SetTitle(L.T("Pics de lag  ·  ") + RangeSub(RangeIndex()));
            // Where the period's spikes came from, over all of them (the list shows the latest 300).
            spikes.SetSummary(Fault.Summary(evs.GetRange(first, evs.Count - first), eng.Wireless));
            spikes.SetEvents(show);
        }
    }

    // A stat tile: caption, big value with unit, and a small line below
    class StatCard : Canvas
    {
        readonly string caption;
        string value = "–", unit = "", sub = "";
        Color color = Theme.Text;

        public StatCard(string caption) { this.caption = caption; }

        public void Set(string value, string unit, string sub, Color color)
        {
            if (value == this.value && unit == this.unit && sub == this.sub && color == this.color) return;
            this.value = value; this.unit = unit; this.sub = sub; this.color = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Theme.DrawCard(g, new Rectangle(0, 0, Width - 1, Height - 1));
            int x = Theme.Px(14);
            DrawStr(g, caption, Theme.Label, Theme.TextDim, new Rectangle(x, Theme.Px(11), Width - x - Theme.Px(8), Theme.Px(18)));
            int vy = Theme.Px(26);
            DrawStr(g, value, Theme.Value, color, x - Theme.Px(1), vy);
            if (unit.Length > 0)
            {
                Size vs = Measure(g, value, Theme.Value);
                Size us = Measure(g, unit, Theme.Unit);
                DrawStr(g, unit, Theme.Unit, Theme.TextDim, x + vs.Width + Theme.Px(3), vy + vs.Height - us.Height - Theme.Px(5));
            }
            DrawStr(g, sub, Theme.Sub, Theme.TextDim, new Rectangle(x, Height - Theme.Px(26), Width - x - Theme.Px(8), Theme.Px(18)));
        }
    }

    // Status dot + title + connection line at the top of the page
    class StatusHeader : Canvas
    {
        string title = L.T("Démarrage…"), subtitle = "";
        Color dot = Theme.Grey;

        public void Set(string title, string subtitle, Color dot)
        {
            if (title == this.title && subtitle == this.subtitle && dot == this.dot) return;
            this.title = title; this.subtitle = subtitle; this.dot = dot;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Size ts = Measure(g, title, Theme.Title);
            int d = Theme.Px(12), halo = Theme.Px(4);
            int dx = Theme.Px(5), dy = Theme.Px(2) + (ts.Height - d) / 2 + Theme.Px(1);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(55, dot))) g.FillEllipse(b, dx - halo, dy - halo, d + 2 * halo, d + 2 * halo);
            using (SolidBrush b = new SolidBrush(dot)) g.FillEllipse(b, dx, dy, d, d);
            DrawStr(g, title, Theme.Title, Theme.Text, dx + d + Theme.Px(12), Theme.Px(2));
            DrawStr(g, subtitle, Theme.Soft, Theme.TextDim, new Rectangle(Theme.Px(1), Theme.Px(2) + ts.Height + Theme.Px(3), Width - Theme.Px(2), Theme.Px(22)));
        }
    }

    // The list of recent lag spikes on the right of the graph, under a line or two saying where
    // the period's spikes came from.
    class SpikePanel : Canvas
    {
        public readonly ListBox List = new ListBox();
        string title = L.T("Pics de lag"), summary = "";

        public SpikePanel()
        {
            List.DrawMode = DrawMode.OwnerDrawFixed;
            List.ItemHeight = Theme.Px(46);
            List.BorderStyle = BorderStyle.None;
            List.BackColor = Theme.Bg;
            List.ForeColor = Theme.Text;
            List.IntegralHeight = false;
            List.Visible = false;
            List.DrawItem += DrawItem;
            List.HandleCreated += delegate { Native.StyleScrollBars(List.Handle, Theme.Dark); };
            Controls.Add(List);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        int TextWidth { get { return Math.Max(40, Width - Theme.Px(28)); } }

        // The list starts under the summary, whose height depends on how it wraps.
        void Place()
        {
            int top = Theme.Px(36);
            if (summary.Length > 0) top = Theme.Px(34) + MeasureWrapped(summary, Theme.Sub, TextWidth) + Theme.Px(8);
            List.Bounds = new Rectangle(Theme.Px(6), top, Math.Max(10, Width - Theme.Px(12)), Math.Max(10, Height - top - Theme.Px(8)));
        }

        // Where the spikes of the period came from, in a sentence or two (see Fault.Summary).
        public void SetSummary(string text)
        {
            if (text == summary) return;
            summary = text;
            Place();
            Invalidate();
        }

        public void SetTitle(string t)
        {
            if (t == title) return;
            title = t;
            Invalidate();
        }

        // Newest first. The items are live objects, so an unchanged list only needs a repaint.
        public void SetEvents(List<SpikeEvent> evs)
        {
            bool same = evs.Count == List.Items.Count;
            for (int i = 0; same && i < evs.Count; i++) if (!ReferenceEquals(evs[i], List.Items[i])) same = false;
            if (same) { List.Invalidate(); return; }
            int top = List.TopIndex;
            List.BeginUpdate();
            List.Items.Clear();
            foreach (SpikeEvent ev in evs) List.Items.Add(ev);
            List.EndUpdate();
            if (top > 0 && top < List.Items.Count) List.TopIndex = top;
            List.Visible = evs.Count > 0;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Theme.DrawCard(g, new Rectangle(0, 0, Width - 1, Height - 1));
            DrawStr(g, title, Theme.Label, Theme.TextDim, Theme.Px(14), Theme.Px(12));
            int x = Theme.Px(14);
            if (List.Items.Count == 0)
            {
                // No spikes: the summary says so (it is the "stable" sentence), larger, then a hint.
                string none = summary.Length > 0 ? summary : L.T("Aucun pic de lag sur cette période");
                int h = MeasureWrapped(none, Theme.Body, TextWidth);
                DrawWrapped(g, none, Theme.Body, Theme.TextDim, new Rectangle(x, Theme.Px(42), TextWidth, h + Theme.Px(2)));
                int y = Theme.Px(42) + h + Theme.Px(8);
                DrawStr(g, L.T("Ils s'afficheront ici avec l'heure"), Theme.Sub, Theme.TextDim, x, y);
                DrawStr(g, L.T("et leur origine."), Theme.Sub, Theme.TextDim, x, y + Theme.Px(18));
            }
            else if (summary.Length > 0)
            {
                int h = MeasureWrapped(summary, Theme.Sub, TextWidth);
                DrawWrapped(g, summary, Theme.Sub, Theme.TextDim, new Rectangle(x, Theme.Px(34), TextWidth, h + Theme.Px(2)));
            }
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= List.Items.Count) return;
            SpikeEvent ev = (SpikeEvent)List.Items[e.Index];
            Graphics g = e.Graphics;
            Rectangle r = e.Bounds;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush b = new SolidBrush(sel ? Theme.Muted : Theme.Bg)) g.FillRectangle(b, r);
            using (SolidBrush b = new SolidBrush(ev.Local ? Theme.Orange : Theme.Blue))
                g.FillRectangle(b, r.X + Theme.Px(5), r.Y + Theme.Px(8), Theme.Px(3), r.Height - Theme.Px(16));

            DateTime start = new DateTime(ev.Start);
            string time = start.Date == DateTime.Today ? start.ToString("HH:mm:ss") : start.ToString("ddd HH:mm:ss");
            string peak = ev.PeakI >= 0 ? ev.PeakI + " ms" : L.T("PERDU");
            string detail = (ev.Local ? L.T("Réseau local") : L.T("Côté Internet")) + "  ·  " + ev.Seconds + " s";
            if (ev.Lost > 0 && ev.PeakI >= 0) detail += "  ·  " + ev.Lost + (ev.Lost > 1 ? L.T(" perdus") : L.T(" perdu"));

            int x = r.X + Theme.Px(17);
            DrawStr(g, time, Theme.BodyBold, Theme.Text, x, r.Y + Theme.Px(5));
            Size ps = Measure(g, peak, Theme.BodyBold);
            DrawStr(g, peak, Theme.BodyBold, Theme.Red, r.Right - Theme.Px(10) - ps.Width, r.Y + Theme.Px(5));
            DrawStr(g, detail, Theme.Sub, Theme.TextDim, new Rectangle(x, r.Y + Theme.Px(25), r.Width - Theme.Px(27), Theme.Px(18)));
        }
    }
}
