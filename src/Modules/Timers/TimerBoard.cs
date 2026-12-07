// Deck / Timers - the large view: one card per timer, sized to fill the page, with the time left
// in figures big enough to read from across the room or on a second screen.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class TimerBoard : Canvas
    {
        const int None = 0, Restart = 1, Pencil = 2, Toggle = 3, Body = 4;

        public List<Reminder> Items = new List<Reminder>();
        public event Action<Reminder> Toggled, RestartRequested, EditRequested;

        int hoverCard = -1, hoverPart = None;

        // Where each card goes: as many columns as give the largest cards for the room there is.
        Rectangle[] Cards()
        {
            int n = Items.Count, gap = Theme.Px(14);
            Rectangle[] cards = new Rectangle[n];
            if (n == 0 || Width < 20 || Height < 20) return cards;
            int bestCols = 1;
            double best = -1;
            for (int cols = 1; cols <= n; cols++)
            {
                int rows = (n + cols - 1) / cols;
                double w = (Width - gap * (cols - 1)) / (double)cols, h = (Height - gap * (rows - 1)) / (double)rows;
                double score = Math.Min(w / 1.7, h);   // a card reads best when it is wider than tall
                if (score > best) { best = score; bestCols = cols; }
            }
            int rowCount = (n + bestCols - 1) / bestCols;
            int cw = (Width - gap * (bestCols - 1)) / bestCols, ch = (Height - gap * (rowCount - 1)) / rowCount;
            ch = Math.Min(ch, (int)(cw / 1.45));   // never taller than it is wide; the width is always used in full
            for (int i = 0; i < n; i++)
            {
                cards[i] = new Rectangle((i % bestCols) * (cw + gap), (i / bestCols) * (ch + gap), cw - 1, ch - 1);
            }
            return cards;
        }

        static int Pad(Rectangle card) { return Math.Max(Theme.Px(14), card.Height / 11); }
        static int IconBox(Rectangle card) { return Math.Max(Theme.Px(30), Math.Min(Theme.Px(46), card.Height / 8)); }

        Rectangle PartRect(Rectangle card, int part)
        {
            int pad = Pad(card), box = IconBox(card), y = card.Bottom - pad - box;
            if (part == Toggle)
            {
                int w = box * 13 / 10, h = box * 7 / 10;
                return new Rectangle(card.Right - pad - w, y + (box - h) / 2, w, h);
            }
            if (part == Restart) return new Rectangle(card.X + pad - box / 5, y, box, box);
            return new Rectangle(card.X + pad - box / 5 + box + Theme.Px(4), y, box, box);
        }

        void Track(Point p)
        {
            Rectangle[] cards = Cards();
            int card = -1, part = None;
            for (int i = 0; i < cards.Length; i++)
            {
                if (!cards[i].Contains(p)) continue;
                card = i;
                part = Body;
                for (int k = Restart; k <= Toggle; k++)
                {
                    if (PartRect(cards[i], k).Contains(p)) part = k;
                }
            }
            if (card == hoverCard && part == hoverPart) return;
            hoverCard = card;
            hoverPart = part;
            // The whole card is a button once its timer is ready: clicking it starts the next round.
            bool clickable = card >= 0 && (part != Body || Items[card].Ready);
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
            Hint.Set(this, card < 0 ? null : TimerHints.For(Items[card], part == Restart, part == Pencil, part == Toggle));
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Track(e.Location); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Track(new Point(-1, -1)); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Track(e.Location);
            Hint.Clear();
            if (e.Button != MouseButtons.Left || hoverCard < 0 || hoverCard >= Items.Count) return;
            Reminder r = Items[hoverCard];
            if (hoverPart == Toggle && Toggled != null) Toggled(r);
            else if (hoverPart == Pencil && EditRequested != null) EditRequested(r);
            else if ((hoverPart == Restart || (hoverPart == Body && r.Ready)) && RestartRequested != null) RestartRequested(r);
        }

        // The largest size at which text fits in width, up to most.
        static Font Fit(Graphics g, string text, bool bold, int most, int width)
        {
            int size = Math.Max(Theme.Px(12), most);
            Font f = Theme.Sized(bold, size);
            int w = Measure(g, text, f).Width;
            if (w <= width || w == 0) return f;
            return Theme.Sized(bold, Math.Max(Theme.Px(12), (int)(size * (double)width / w)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Rectangle[] cards = Cards();
            DateTime now = DateTime.Now;
            int level = 0;
            for (int i = 0; i < cards.Length; i++) level = Math.Max(level, DetailLevel(g, Items[i], cards[i]));
            for (int i = 0; i < cards.Length; i++)
            {
                Reminder r = Items[i];
                Rectangle c = cards[i];
                int pad = Pad(c), radius = Theme.Px(12);
                Color accent = !r.On ? Theme.Faint : r.Ready ? Theme.Yellow : Theme.Green;
                bool lit = i == hoverCard && r.Ready;

                Theme.FillRound(g, r.Ready ? Theme.Mix(Theme.Bg, Theme.Yellow, lit ? 0.14f : 0.08f) : Theme.Bg, c, radius);
                Theme.StrokeRound(g, r.Ready ? Theme.Yellow : Theme.Border, c, radius);

                // Top row: what kind of timer it is, its name, and the length on the right.
                Font nameFont = NameFont(c), smallFont = SmallFont(c);
                Size ns = Measure(g, r.Label, nameFont);
                int x = c.X + pad;
                r.Badge.Draw(g, x, c.Y + pad, ns.Height, r.On);
                x += Lead(ns);
                // Top right: the length and the time of day it ends at, as much of it as leaves
                // every card's name whole (the same on all cards, so they read alike).
                string detail = Detail(r, level);
                Size ds = Measure(g, detail, smallFont);
                int detailX = c.Right - pad - ds.Width;
                bool roomForDetail = detail.Length > 0 && detailX - x > Theme.Px(80);
                int nameW = (roomForDetail ? detailX - Theme.Px(12) : c.Right - pad) - x;
                DrawStr(g, r.Label, nameFont, r.On ? Theme.Text : Theme.TextDim, new Rectangle(x, c.Y + pad, Math.Max(10, nameW), ns.Height));
                if (roomForDetail) DrawStr(g, detail, smallFont, Theme.TextDim, detailX, c.Y + pad + (ns.Height - ds.Height) / 2);

                // Bottom row: restart, edit, on/off. Above it, how far the round is.
                int box = IconBox(c);
                Rectangle restart = PartRect(c, Restart), pencil = PartRect(c, Pencil), toggle = PartRect(c, Toggle);
                Icon(g, restart, "\uE72C", i == hoverCard && hoverPart == Restart, box);
                Icon(g, pencil, "\uE70F", i == hoverCard && hoverPart == Pencil, box);
                Switch.Draw(g, toggle, r.On);
                if (r.Ready)
                {
                    // Between the icons and the switch: what a click on the card does now.
                    string hint = L.T("Clique pour relancer");
                    Size hs = Measure(g, hint, smallFont);
                    int free = toggle.Left - pencil.Right;
                    if (hs.Width + Theme.Px(20) <= free) DrawStr(g, hint, smallFont, Theme.Yellow, pencil.Right + (free - hs.Width) / 2, restart.Y + (restart.Height - hs.Height) / 2);
                }

                int barH = Math.Max(Theme.Px(5), c.Height / 45), barY = restart.Y - Math.Max(Theme.Px(10), pad / 2) - barH;
                Rectangle track = new Rectangle(c.X + pad, barY, c.Width - 2 * pad, barH);
                Theme.FillRound(g, Theme.Muted, track, barH / 2);
                double total = Math.Max(1, r.Minutes * 60.0), left = Math.Max(0, (r.Next - now).TotalSeconds);
                double done = !r.On ? 0 : r.Ready ? 1 : Math.Max(0, Math.Min(1, 1 - left / total));
                int fill = (int)Math.Round(track.Width * done);
                if (fill >= barH) Theme.FillRound(g, accent, new Rectangle(track.X, track.Y, fill, barH), barH / 2);

                // The time left, as large as the space between the two rows allows.
                string big = !r.On ? L.T("Arrêté") : r.Ready ? L.T("Prêt") : r.Left(now);
                int areaTop = c.Y + pad + ns.Height, areaH = barY - areaTop;
                Font bigFont = Fit(g, big, true, (int)(areaH * 0.78), c.Width - 2 * pad);
                Size bs = Measure(g, big, bigFont);
                DrawStr(g, big, bigFont, !r.On ? Theme.TextDim : r.Ready ? Theme.Yellow : Theme.Text, c.X + (c.Width - bs.Width) / 2, areaTop + (areaH - bs.Height) / 2);
            }
        }

        // What a card says at its top right, from the most (0) to nothing (3).
        const int NoDetail = 3;

        static string Detail(Reminder r, int level)
        {
            if (level >= NoDetail) return "";
            string length = r.Length() + (r.Repeat ? L.T(", en boucle") : "");
            string key = level == 0 && r.Hotkey.Length > 0 ? "  ·  " + Hotkeys.Display(r.Hotkey) : "";
            if (!r.On || r.Ready) return length + key;   // nothing is running, so there is no end to give
            string end = L.T("fin ") + r.Next.ToString("HH:mm");
            return level == 2 ? end : length + "  ·  " + end + key;
        }

        static Font NameFont(Rectangle c) { return Theme.Sized(true, Math.Max(Theme.Px(14), Math.Min(Theme.Px(30), c.Height / 10))); }
        static Font SmallFont(Rectangle c) { return Theme.Sized(false, Math.Max(Theme.Px(12), Math.Min(Theme.Px(22), c.Height / 14))); }

        // The room the badge takes before a name of this size: as tall as the name, plus a gap.
        static int Lead(Size name) { return name.Height + Math.Max(Theme.Px(8), name.Height / 3); }

        // The most this card can say at its top right with its name still shown in full.
        static int DetailLevel(Graphics g, Reminder r, Rectangle c)
        {
            Font nameFont = NameFont(c), smallFont = SmallFont(c);
            Size ns = Measure(g, r.Label, nameFont);
            int room = c.Right - Pad(c) - (c.X + Pad(c) + Lead(ns)) - ns.Width - Theme.Px(12);
            for (int level = 0; level < NoDetail; level++)
            {
                if (Measure(g, Detail(r, level), smallFont).Width <= room) return level;
            }
            return NoDetail;
        }

        static void Icon(Graphics g, Rectangle r, string glyph, bool lit, int box)
        {
            if (lit) Theme.FillRound(g, Theme.Muted, r, Theme.Px(6));
            Font f = Theme.IconSized(box / 2);
            Size gs = Measure(g, glyph, f);
            DrawStr(g, glyph, f, lit ? Theme.Text : Theme.TextDim, r.X + (r.Width - gs.Width) / 2, r.Y + (r.Height - gs.Height) / 2);
        }
    }
}
