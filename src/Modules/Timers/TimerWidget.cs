// Deck / Timers - the floating countdown: a small window that stays on top of the others and
// lists the timers that are on with the time each has left.
//
// It is an ordinary window of Deck's own, like a sticky note: it never takes the keyboard focus
// and nothing is drawn inside another program. Drag it anywhere to move it; double-click a
// line to restart that timer; right-click to hide it (Settings, the Timers page or the tray
// menu bring it back).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class TimerWidget : Form
    {
        const int Unset = -100000;

        readonly TimersModule module;
        readonly DeckApp app;
        readonly Look fixedLook;   // set by the self check, which draws at one given scaling
        readonly Timer second = new Timer();
        readonly List<Reminder> rows = new List<Reminder>();
        Look look;                 // fonts and sizes for the screen the window is on
        bool ownBorder = true;
        bool pressed, dragging;    // the left button is down on the window; it has moved far enough to be a drag
        Point grabMouse, grabWindow;

        // fixedLook: null to follow the screen the window is on.
        public TimerWidget(TimersModule module, DeckApp app, Look fixedLook)
        {
            this.module = module;
            this.app = app;
            this.fixedLook = fixedLook;
            look = fixedLook ?? Look.For(Theme.Scale);
            Text = "Deck";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            second.Interval = 1000;   // the countdowns
            second.Tick += delegate { if (Visible) Invalidate(); };
            second.Start();
            Fit();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x08000000 | 0x8;   // tool window (not in Alt+Tab), never activated, on top
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ownBorder = !Native.RoundPopup(Handle, Theme.Border);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) second.Dispose();
            base.Dispose(disposing);
        }

        // After a theme change.
        public void Recolour()
        {
            BackColor = Theme.Bg;
            if (IsHandleCreated) ownBorder = !Native.RoundPopup(Handle, Theme.Border);
            Invalidate();
        }

        // ---------- place ----------

        // Puts the window where it was left, or at the top right of the main screen the first
        // time or when that spot is no longer on any screen.
        public void Place()
        {
            int x = app.Cfg.GetInt("timers.WidgetX", Unset, Unset, 100000), y = app.Cfg.GetInt("timers.WidgetY", Unset, Unset, 100000);
            bool saved = x != Unset && y != Unset && OnAScreen(new Point(x, y));
            Rectangle main = Screen.PrimaryScreen.WorkingArea;
            if (fixedLook == null) look = Look.At(saved ? new Point(x, y) : new Point(main.Right - 1, main.Top));
            Fit();
            Location = saved ? new Point(x, y) : new Point(main.Right - Width - look.Px(16), main.Top + look.Px(16));
        }

        // Whether a window with its top-left corner at p could be reached with the mouse.
        static bool OnAScreen(Point p)
        {
            Point grip = new Point(p.X + 20, p.Y + 10);
            foreach (Screen s in Screen.AllScreens)
            {
                if (s.WorkingArea.Contains(grip)) return true;
            }
            return false;
        }

        // The window was dropped somewhere: remember the place, and take the sizes of the screen
        // it is on now.
        void Moved()
        {
            app.Cfg.Set("timers.WidgetX", Left);
            app.Cfg.Set("timers.WidgetY", Top);
            if (fixedLook != null) return;
            Look now = Look.At(new Point(Left + Width / 2, Top + Height / 2));
            if (now == look) return;
            look = now;
            Fit();
        }

        // ---------- content ----------

        int Pad { get { return look.Px(10); } }
        int RowH { get { return look.Px(26); } }
        int Edge { get { return look.Px(6); } }

        // The widest a time can be, so the window doesn't change width as the seconds tick.
        int TimeWidth()
        {
            return Math.Max(Canvas.Measure("0:00:00", look.BodyBold).Width, Canvas.Measure(L.T("Prêt"), look.BodyBold).Width);
        }

        // Takes the timers that are on and sizes the window to them.
        public void Fit()
        {
            rows.Clear();
            foreach (Reminder r in module.Items) if (r.On) rows.Add(r);
            int name = 0;
            foreach (Reminder r in rows) name = Math.Max(name, Canvas.Measure(r.Label, look.Body).Width);
            name = Math.Min(name, look.Px(180));
            int width = Pad + look.Px(7) + look.Px(9) + name + look.Px(14) + TimeWidth() + Pad;
            ClientSize = new Size(Math.Max(width, look.Px(150)), 2 * Edge + Math.Max(1, rows.Count) * RowH);
            Invalidate();
        }

        int RowAt(Point client)
        {
            if (client.X < 0 || client.X >= ClientSize.Width || client.Y < Edge) return -1;
            int row = (client.Y - Edge) / RowH;
            return row < rows.Count ? row : -1;
        }

        // ---------- mouse: drag to move, double-click a line to restart, right-click to hide ----------
        // The window is moved by hand rather than by pretending to be a title bar: a window that
        // never takes the focus is not redrawn by Windows while its title bar is dragged.

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            pressed = true;
            dragging = false;
            grabMouse = Cursor.Position;
            grabWindow = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!pressed) return;
            Point now = Cursor.Position;
            int dx = now.X - grabMouse.X, dy = now.Y - grabMouse.Y;
            if (!dragging && Math.Abs(dx) < look.Px(4) && Math.Abs(dy) < look.Px(4)) return;
            dragging = true;
            Location = new Point(grabWindow.X + dx, grabWindow.Y + dy);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                bool moved = dragging;
                pressed = false;
                dragging = false;
                if (moved) Moved();
            }
            else if (e.Button == MouseButtons.Right && !pressed) module.WidgetOn = false;   // hides this window
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            int row = RowAt(e.Location);
            if (row >= 0) module.Restart(rows[row]);
        }

        // Windows suggests a new size when the window crosses to a screen with another scaling.
        // The size is set in Moved instead, once the window has been dropped.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED) return;
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Bg);
            if (ownBorder)
            {
                using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
            DateTime now = DateTime.Now;
            int timeW = TimeWidth(), d = look.Px(7);
            for (int i = 0; i < rows.Count; i++)
            {
                Reminder r = rows[i];
                int top = Edge + i * RowH;
                using (SolidBrush b = new SolidBrush(r.Ready ? Theme.Yellow : Theme.Green)) g.FillEllipse(b, Pad, top + (RowH - d) / 2, d, d);

                string left = r.Ready ? L.T("Prêt") : r.Left(now);
                Size ls = Canvas.Measure(g, left, look.BodyBold);
                int timeX = ClientSize.Width - Pad - ls.Width;
                Canvas.DrawStr(g, left, look.BodyBold, r.Ready ? Theme.Yellow : Theme.Text, timeX, top + (RowH - ls.Height) / 2 - 1);

                int x = Pad + d + look.Px(9), right = ClientSize.Width - Pad - timeW - look.Px(10);
                Size ns = Canvas.Measure(g, r.Label, look.Body);
                Canvas.DrawStr(g, r.Label, look.Body, Theme.TextDim, new Rectangle(x, top + (RowH - ns.Height) / 2 - 1, Math.Max(10, right - x), ns.Height));
            }
        }
    }
}
