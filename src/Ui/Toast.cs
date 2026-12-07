// Deck - its own notification: a small card at the bottom right of the main screen, with up to
// two buttons (which a Windows tray notification can't have). It never takes the keyboard focus,
// so it doesn't interrupt what you are doing, and it is an ordinary window: nothing is drawn
// inside another program. A thin bar along its bottom edge empties as the time it has left runs
// out (it waits while the mouse is on the card), and "Ignorer" at the top right closes it at once.
// A badge on its left (see Badge) and the colour of that bar say what it is about before any
// word is read: a timer for the plants, the tax, the lab.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class Toast : Form
    {
        const int None = -2, CloseBox = -1;
        static readonly List<Toast> open = new List<Toast>();

        readonly Look look;
        readonly Badge badge;           // may be null
        readonly string title, text;
        readonly string[] labels;
        readonly Action[] actions;
        readonly Action click;
        readonly Timer life = new Timer();
        readonly Rectangle[] buttons;
        Rectangle textArea;
        readonly int closeWidth;
        readonly float total;           // how long the card stays, in milliseconds
        float left;                     // how much of that is left
        DateTime lastTick;
        float age;                      // milliseconds since it appeared
        int hover = None;
        bool ownBorder = true, closed;

        // labels/actions: up to two buttons (may be empty). click: runs when the card itself is
        // clicked (may be null). The card goes away by itself after seconds, unless the mouse is on it.
        public static void Show(Badge badge, string title, string text, int seconds, string[] labels, Action[] actions, Action click)
        {
            while (open.Count >= 4) open[0].Dismiss();
            Toast t = new Toast(badge, title, text, seconds, labels, actions, click);
            open.Add(t);
            Restack();
            t.Opacity = 0.05;   // it fades in
            t.Show();
        }

        // For the self check: a card that is never shown on screen and never counts down.
        internal static Toast Preview(Badge badge, string title, string text, string[] labels)
        {
            Toast t = new Toast(badge, title, text, 0, labels, new Action[labels.Length], null);
            t.life.Stop();
            t.left = t.total * 0.6f;   // so that the bar shows in the picture
            return t;
        }

        public static void CloseAll()
        {
            while (open.Count > 0) open[0].Dismiss();
        }

        Toast(Badge badge, string title, string text, int seconds, string[] labels, Action[] actions, Action click)
        {
            this.badge = badge; this.title = title; this.text = text; this.labels = labels; this.actions = actions; this.click = click;
            total = left = Math.Max(1, seconds) * 1000f;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            look = Look.At(new Point(area.Right - 1, area.Bottom - 1));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            closeWidth = Canvas.Measure(L.T("Ignorer"), look.Soft).Width + Canvas.Measure(CloseGlyph, look.Icons).Width + look.Px(22);
            int pad = look.Px(14), width = look.Px(340), inner = width - 2 * pad - Side;
            int y = pad + Canvas.Measure(title, look.BodyBold).Height + look.Px(4);
            int textH = Canvas.MeasureWrapped(text, look.Body, inner);
            textArea = new Rectangle(pad + Side, y, inner, textH + look.Px(2));
            y = Math.Max(y + textH, badge == null ? 0 : pad + BadgeSize);
            buttons = new Rectangle[labels.Length];
            if (labels.Length > 0)
            {
                y += look.Px(12);
                int x = width - pad;
                for (int i = labels.Length - 1; i >= 0; i--)
                {
                    int w = Canvas.Measure(labels[i], look.BodyBold).Width + look.Px(26);
                    x -= w;
                    buttons[i] = new Rectangle(x, y, w, look.Px(30));
                    x -= look.Px(8);
                }
                y += look.Px(30);
            }
            ClientSize = new Size(width, y + pad + BarHeight);

            lastTick = DateTime.UtcNow;
            life.Interval = 40;
            life.Tick += delegate
            {
                DateTime now = DateTime.UtcNow;
                float passed = (float)(now - lastTick).TotalMilliseconds;
                lastTick = now;
                age += passed;
                bool waiting = Bounds.Contains(Cursor.Position);   // it waits while the mouse is on it
                if (!waiting) left -= Math.Min(passed, 500f);      // a hiccup of the PC never eats the whole time
                if (left <= 0) { Dismiss(); return; }
                // Fades in when it appears, and out over its last moments.
                double see = Math.Min(0.99, Math.Min(age / 160.0, waiting ? 1.0 : left / 300.0));
                if (Math.Abs(Opacity - see) > 0.01) Opacity = Math.Max(0.05, see);
                if (!waiting) Invalidate(BarRect);
            };
            life.Start();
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

        // Newest at the bottom, older ones above it.
        static void Restack()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int y = area.Bottom;
            for (int i = open.Count - 1; i >= 0; i--)
            {
                Toast t = open[i];
                y -= t.Height + t.look.Px(12);
                t.Location = new Point(area.Right - t.Width - t.look.Px(16), y);
            }
        }

        void Dismiss()
        {
            if (closed) return;
            closed = true;
            life.Dispose();
            open.Remove(this);
            Close();
            Dispose();
            Restack();
        }

        const string CloseGlyph = "";

        int BadgeSize { get { return look.Px(34); } }
        int Side { get { return badge == null ? 0 : BadgeSize + look.Px(12); } }   // the room the badge takes on the left
        int BarHeight { get { return look.Px(3); } }
        Rectangle BarRect { get { return new Rectangle(0, ClientSize.Height - BarHeight, ClientSize.Width, BarHeight); } }
        Rectangle CloseRect { get { return new Rectangle(ClientSize.Width - closeWidth - look.Px(8), look.Px(8), closeWidth, look.Px(26)); } }

        int Hit(Point p)
        {
            if (CloseRect.Contains(p)) return CloseBox;
            for (int i = 0; i < buttons.Length; i++) if (buttons[i].Contains(p)) return i;
            return None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = h != None || click != null ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = None; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            Action run = h >= 0 ? actions[h] : h == None ? click : null;
            Dismiss();
            if (run != null)
            {
                try { run(); } catch (Exception ex) { Log.Error("toast", ex); }
            }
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
            int pad = look.Px(14);
            Rectangle close = CloseRect;
            if (badge != null) badge.Draw(g, pad, pad + look.Px(1), BadgeSize, true);
            Canvas.DrawStr(g, title, look.BodyBold, Theme.Text, new Rectangle(pad + Side, pad, close.X - pad - Side - look.Px(4), look.Px(24)));
            if (hover == CloseBox) Theme.FillRound(g, Theme.Muted, close, look.Px(6));
            // "Ignorer" and a cross: closes the card without doing anything else.
            Color closeColor = hover == CloseBox ? Theme.Text : Theme.TextDim;
            Size ws = Canvas.Measure(g, L.T("Ignorer"), look.Soft), cs = Canvas.Measure(g, CloseGlyph, look.Icons);
            int cx = close.X + (close.Width - ws.Width - look.Px(4) - cs.Width) / 2;
            Canvas.DrawStr(g, L.T("Ignorer"), look.Soft, closeColor, cx, close.Y + (close.Height - ws.Height) / 2 - 1);
            Canvas.DrawStr(g, CloseGlyph, look.Icons, closeColor, cx + ws.Width + look.Px(4), close.Y + (close.Height - cs.Height) / 2);
            Canvas.DrawWrapped(g, text, look.Body, Theme.TextDim, textArea);
            for (int i = 0; i < buttons.Length; i++)
            {
                Rectangle r = new Rectangle(buttons[i].X, buttons[i].Y, buttons[i].Width - 1, buttons[i].Height - 1);
                bool primary = i == 0;
                Color fg;
                if (primary)
                {
                    Theme.FillRound(g, hover == i ? Theme.Mix(Theme.Primary, Theme.Bg, 0.15f) : Theme.Primary, r, look.Px(6));
                    fg = Theme.PrimaryText;
                }
                else
                {
                    if (hover == i) Theme.FillRound(g, Theme.Muted, r, look.Px(6));
                    Theme.StrokeRound(g, Theme.Border, r, look.Px(6));
                    fg = Theme.Text;
                }
                Font f = primary ? look.BodyBold : look.Body;
                Size ts = Canvas.Measure(g, labels[i], f);
                Canvas.DrawStr(g, labels[i], f, fg, r.X + (r.Width - ts.Width) / 2, r.Y + (r.Height - ts.Height) / 2 - 1);
            }
            // The time left before the card goes away by itself.
            Rectangle bar = BarRect;
            using (SolidBrush track = new SolidBrush(Theme.Muted)) g.FillRectangle(track, bar);
            int filled = (int)Math.Round(bar.Width * Math.Max(0f, Math.Min(1f, left / total)));
            if (filled > 0)
            {
                using (SolidBrush fill = new SolidBrush(badge != null ? badge.Color : Theme.Primary)) g.FillRectangle(fill, bar.X, bar.Y, filled, bar.Height);
            }
        }
    }
}
