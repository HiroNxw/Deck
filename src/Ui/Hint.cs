// Deck - a small label that appears under the mouse once it has rested on a button that only
// shows an icon, saying what the button does. It is an ordinary window of Deck's own, never takes
// the focus, and lets clicks through.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class Hint : Form
    {
        static readonly Timer wait = MakeTimer();
        static Hint shown;
        static Control over;
        static string pending;

        readonly Look look;
        readonly string text;
        bool ownBorder = true;

        static Timer MakeTimer()
        {
            Timer t = new Timer();
            t.Interval = 550;
            t.Tick += delegate { Fire(); };
            return t;
        }

        // The mouse is now on a part of c that this text explains; null or "" when it is on nothing
        // that needs explaining. Calling it again with the same text changes nothing.
        public static void Set(Control c, string text)
        {
            if (string.IsNullOrEmpty(text)) { Clear(); return; }
            if (c == over && text == pending) return;
            Clear();
            over = c;
            pending = text;
            wait.Interval = 550;
            wait.Start();
        }

        public static void Clear()
        {
            wait.Stop();
            over = null;
            pending = null;
            if (shown == null) return;
            Hint h = shown;
            shown = null;
            h.Close();
            h.Dispose();
        }

        static void Fire()
        {
            wait.Stop();
            if (shown != null) { Clear(); return; }   // it has been up long enough
            Point p = Cursor.Position;
            if (over == null || over.IsDisposed || !over.Visible || !over.RectangleToScreen(over.ClientRectangle).Contains(p)) { Clear(); return; }
            Hint h = new Hint(pending, Look.At(p));
            Rectangle area = Screen.FromPoint(p).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(p.X - h.Width / 2, area.Right - h.Width));
            int y = p.Y + h.look.Px(22);
            if (y + h.Height > area.Bottom) y = p.Y - h.look.Px(10) - h.Height;
            h.Location = new Point(x, y);
            shown = h;
            h.Show();
            wait.Interval = 6000;   // it never stays up for good, whatever happens to the mouse
            wait.Start();
        }

        // For the self check: a label that is never shown on screen.
        internal static Hint Preview(string text) { return new Hint(text, Look.For(Theme.Scale)); }

        Hint(string text, Look look)
        {
            this.text = text;
            this.look = look;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Muted;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size s = Canvas.Measure(text, look.Soft);
            ClientSize = new Size(s.Width + look.Px(18), s.Height + look.Px(10));
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x08000000 | 0x8 | 0x20;   // tool window, never activated, on top, clicks pass through
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ownBorder = !Native.RoundPopup(Handle, Theme.Border);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Muted);
            if (ownBorder)
            {
                using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
            Size s = Canvas.Measure(g, text, look.Soft);
            Canvas.DrawStr(g, text, look.Soft, Theme.Text, (ClientSize.Width - s.Width) / 2, (ClientSize.Height - s.Height) / 2 - 1);
        }
    }
}
