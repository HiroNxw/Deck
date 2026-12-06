// Deck / Stats - the page: one tile per figure, refreshed every second and a half while the
// page is showing, and the names of the processor and the graphics card under them.
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Deck
{
    class StatsPage : Control
    {
        const double Gigabyte = 1024.0 * 1024.0 * 1024.0;

        readonly Txt title, subtitle, names;
        readonly Para note;
        readonly StatCard cCpu, cMemory, cGpu, cTemperature, cVideo;
        readonly StatCard[] cards;
        readonly StatsReader reader = new StatsReader();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly string noteText;
        volatile bool reading, closed;
        bool namesAsked;
        int ticks;

        public StatsPage()
        {
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            title = new Txt(L.T("Système"), Theme.Title, Tone.Normal);
            subtitle = new Txt(L.T("L'activité du PC en direct, tant que cette page est ouverte."), Theme.Soft, Tone.Dim);
            cards = new StatCard[] {
                cCpu = new StatCard(L.T("Processeur")), cMemory = new StatCard(L.T("Mémoire")), cGpu = new StatCard(L.T("Carte graphique")),
                cTemperature = new StatCard(L.T("Température GPU")), cVideo = new StatCard(L.T("Mémoire vidéo")) };
            names = new Txt("", Theme.Soft, Tone.Dim);
            noteText = L.T("La température du processeur demande un pilote que Deck n'installe pas\u00a0: Windows Defender signale ce type de pilote et un anti-triche peut le refuser.");
            note = new Para(noteText, Theme.Px(600), Tone.Dim);

            Controls.Add(title); Controls.Add(subtitle);
            foreach (StatCard c in cards) Controls.Add(c);
            Controls.Add(names); Controls.Add(note);
            Apply(new StatsReading());
            DoLayout();

            timer.Tick += delegate { Tick(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closed = true;
                timer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || note == null || Width < 50) return;
            int m = Theme.Px(24), gap = Theme.Px(10), w = ClientSize.Width;
            title.Location = new Point(m, Theme.Px(22));
            subtitle.Location = new Point(m, title.Bottom + Theme.Px(4));

            int cy = subtitle.Bottom + Theme.Px(22), ch = Theme.Px(98);
            int cw = (w - 2 * m - (cards.Length - 1) * gap) / cards.Length;
            for (int i = 0; i < cards.Length; i++)
            {
                int x = m + i * (cw + gap);
                cards[i].Bounds = new Rectangle(x, cy, i == cards.Length - 1 ? w - m - x : cw, ch);
            }

            int inner = Math.Max(50, w - 2 * m);
            names.Bounds = new Rectangle(m, cy + ch + Theme.Px(18), inner, names.Height);
            note.Location = new Point(m, names.Bottom + Theme.Px(8));
            if (note.Width != inner)
            {
                note.Width = inner;
                note.Set(noteText);   // wraps to the new width
            }
        }

        // ---------- reading ----------
        // Readings are taken only while the page can be seen (it is also hidden while the Deck
        // window is). The slow parts run on a background thread, one reading at a time.

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Sync(); }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Sync(); }

        void Sync()
        {
            bool run = Visible && IsHandleCreated && !closed;
            if (run == timer.Enabled) return;
            if (!run) { timer.Stop(); return; }
            reader.Reset();         // use figures are measured between two readings: start afresh
            ticks = 0;
            timer.Interval = 400;   // the second reading, the first with every figure, comes quickly
            timer.Start();
            Tick();
            if (namesAsked) return;
            namesAsked = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] found = StatsReader.Names();
                Post(delegate { ShowNames(found[0], found[1]); });
            });
        }

        void Tick()
        {
            if (++ticks == 2) timer.Interval = 1500;
            if (reading || closed) return;
            reading = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                StatsReading r = null;
                try { r = reader.Read(); } catch (Exception ex) { Log.Error("stats", ex); }
                bool posted = Post(delegate
                {
                    reading = false;
                    if (r != null) Apply(r);
                });
                if (!posted) reading = false;
            });
        }

        // Runs action on the UI thread, unless the page has been closed meanwhile. False when it
        // could not be handed over.
        bool Post(MethodInvoker action)
        {
            try
            {
                if (closed || IsDisposed || !IsHandleCreated) return false;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (closed || IsDisposed) return;
                    action();
                });
                return true;
            }
            catch (ObjectDisposedException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        void ShowNames(string cpu, string gpu)
        {
            string text = cpu;
            if (gpu.Length > 0) text += (text.Length > 0 ? "  \u00b7  " : "") + gpu;
            names.Set(text, Tone.Dim);
        }

        void Apply(StatsReading r)
        {
            string none = "\u2013", unknown = L.T("non disponible"), gb = L.T("Go");

            if (r.Cpu < 0) cCpu.Set(none, "", Environment.ProcessorCount + " " + L.T("threads"), Theme.Text);
            else cCpu.Set(Math.Round(r.Cpu).ToString("0"), "%", Environment.ProcessorCount + " " + L.T("threads"), Theme.Text);

            if (r.MemoryLoad < 0) cMemory.Set(none, "", unknown, Theme.Text);
            else
            {
                cMemory.Set((r.MemoryUsed / Gigabyte).ToString("0.0"), gb,
                    L.T("sur ") + (r.MemoryTotal / Gigabyte).ToString("0.0") + " " + gb + "  \u00b7  " + r.MemoryLoad + " %",
                    r.MemoryLoad > 90 ? Theme.Yellow : Theme.Text);
            }

            if (r.Gpu < 0) cGpu.Set(none, "", L.T("rendu 3D"), Theme.Text);
            else cGpu.Set(Math.Round(r.Gpu).ToString("0"), "%", L.T("rendu 3D"), Theme.Text);

            if (r.Temperature < 0) cTemperature.Set(none, "", unknown, Theme.Text);
            else
            {
                cTemperature.Set(Math.Round(r.Temperature).ToString("0"), "\u00b0C", L.T("capteur de la carte"),
                    r.Temperature > 95 ? Theme.Red : r.Temperature > 85 ? Theme.Yellow : Theme.Text);
            }

            if (r.VideoMemory < 0) cVideo.Set(none, "", unknown, Theme.Text);
            else cVideo.Set((r.VideoMemory / Gigabyte).ToString("0.0"), gb, L.T("mémoire dédiée"), Theme.Text);
        }
    }
}
