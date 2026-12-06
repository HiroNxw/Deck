// Deck - the tray icon's right-click menu: a small rounded popup drawn in the theme, instead of
// the stock Windows menu.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    // What goes in the menu. Modules add their entries through this (IModule.AddTrayItems).
    class TrayMenu
    {
        internal enum Kind { Label, Separator, Item }

        internal class Row
        {
            public Kind Kind;
            public string Glyph = "", Text = "", Detail = "";
            public bool HasDot, Enabled = true;
            public Color Dot;
            public Action Click;
        }

        internal readonly List<Row> Rows = new List<Row>();

        // A small dim heading above a group of entries.
        public void Label(string text)
        {
            Row r = new Row();
            r.Kind = Kind.Label; r.Text = text;
            Rows.Add(r);
        }

        public void Separator()
        {
            if (Rows.Count == 0 || Rows[Rows.Count - 1].Kind == Kind.Separator) return;
            Row r = new Row();
            r.Kind = Kind.Separator;
            Rows.Add(r);
        }

        // An entry with an icon (a character from the "Segoe MDL2 Assets" font).
        public void Item(string glyph, string text, Action click)
        {
            Row r = new Row();
            r.Kind = Kind.Item; r.Glyph = glyph; r.Text = text; r.Click = click;
            Rows.Add(r);
        }

        // An entry with a coloured status dot, a name and a dimmer detail after it.
        public void DotItem(Color dot, string text, string detail, bool enabled, Action click)
        {
            Row r = new Row();
            r.Kind = Kind.Item; r.HasDot = true; r.Dot = dot; r.Text = text; r.Detail = detail; r.Enabled = enabled; r.Click = click;
            Rows.Add(r);
        }
    }

    class TrayPopup : Form
    {
        readonly List<TrayMenu.Row> rows;
        readonly Look look;   // fonts and sizes for the screen the menu opens on
        int hover = -1;
        bool ownBorder = true, closing;

        public TrayPopup(TrayMenu menu, Look look)
        {
            rows = menu.Rows;
            this.look = look;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            int width = look.Px(220), height = 2 * Pad;
            foreach (TrayMenu.Row r in rows)
            {
                height += HeightOf(r);
                int w = Canvas.Measure(r.Text, r.HasDot ? look.BodyBold : look.Body).Width + look.Px(70);
                if (r.Detail.Length > 0) w += Canvas.Measure(r.Detail, look.Soft).Width + look.Px(10);
                width = Math.Max(width, w);
            }
            ClientSize = new Size(Math.Min(width, look.Px(360)), height);
        }

        int Pad { get { return look.Px(6); } }

        int HeightOf(TrayMenu.Row r)
        {
            return look.Px(r.Kind == TrayMenu.Kind.Item ? 34 : r.Kind == TrayMenu.Kind.Label ? 28 : 11);
        }

        // Not in Alt+Tab.
        // In the self check the menu is only there to be pictured: it stays in the background.
        protected override bool ShowWithoutActivation { get { return Snapshot.Quiet; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Snapshot.Quiet) p.ExStyle |= 0x08000000;   // never activated
                p.ExStyle |= 0x80;   // WS_EX_TOOLWINDOW
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ownBorder = !Native.RoundPopup(Handle, Theme.Border);
        }

        // Opens with its bottom-right corner at the mouse, kept inside the screen.
        public void ShowAt(Point cursor)
        {
            Rectangle area = Screen.FromPoint(cursor).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(cursor.X - Width, area.Right - Width));
            int y = Math.Max(area.Top, Math.Min(cursor.Y - Height, area.Bottom - Height));
            Location = new Point(x, y);
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);   // so that clicking anywhere else closes it
        }

        // Opens under a button, its right edge in line with the button's, kept inside the screen.
        public void ShowBelow(Control anchor)
        {
            Rectangle r = anchor.RectangleToScreen(anchor.ClientRectangle);
            Rectangle area = Screen.FromRectangle(r).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(r.Right - Width, area.Right - Width));
            int y = r.Bottom + look.Px(4);
            if (y + Height > area.Bottom) y = Math.Max(area.Top, r.Top - look.Px(4) - Height);
            Location = new Point(x, y);
            Show();
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        void Dismiss()
        {
            if (closing) return;
            closing = true;
            Close();
            Dispose();
        }

        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Dismiss(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Dismiss();
            base.OnKeyDown(e);
        }

        Rectangle RectOf(int index)
        {
            int y = Pad;
            for (int i = 0; i < index; i++) y += HeightOf(rows[i]);
            return new Rectangle(Pad, y, ClientSize.Width - 2 * Pad, HeightOf(rows[index]));
        }

        int Hit(Point p)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Kind == TrayMenu.Kind.Item && rows[i].Enabled && RectOf(i).Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int h = Hit(e.Location);
            if (e.Button != MouseButtons.Left || h < 0) return;
            Action click = rows[h].Click;
            Dismiss();
            if (click != null) click();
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

            for (int i = 0; i < rows.Count; i++)
            {
                TrayMenu.Row row = rows[i];
                Rectangle r = RectOf(i);
                if (row.Kind == TrayMenu.Kind.Separator)
                {
                    using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, r.Y + r.Height / 2, ClientSize.Width, r.Y + r.Height / 2);
                    continue;
                }
                if (row.Kind == TrayMenu.Kind.Label)
                {
                    Size ls = Canvas.Measure(g, row.Text, look.Label);
                    Canvas.DrawStr(g, row.Text, look.Label, Theme.TextDim, r.X + look.Px(10), r.Y + (r.Height - ls.Height) / 2 + look.Px(1));
                    continue;
                }

                if (i == hover) Theme.FillRound(g, Theme.Muted, new Rectangle(r.X, r.Y + 1, r.Width - 1, r.Height - 3), look.Px(6));
                Color fg = row.Enabled ? Theme.Text : Theme.TextDim;
                int box = look.Px(16), x = r.X + look.Px(10);
                if (row.HasDot)
                {
                    int d = look.Px(8);
                    using (SolidBrush b = new SolidBrush(row.Dot)) g.FillEllipse(b, x + (box - d) / 2, r.Y + (r.Height - d) / 2, d, d);
                }
                else
                {
                    Size gs = Canvas.Measure(g, row.Glyph, look.Icons);
                    Canvas.DrawStr(g, row.Glyph, look.Icons, i == hover ? Theme.Text : Theme.TextDim, x + (box - gs.Width) / 2, r.Y + (r.Height - gs.Height) / 2);
                }
                x += box + look.Px(12);
                Font f = row.HasDot ? look.BodyBold : look.Body;
                Size ts = Canvas.Measure(g, row.Text, f);
                int right = r.Right - look.Px(10);
                Canvas.DrawStr(g, row.Text, f, fg, new Rectangle(x, r.Y + (r.Height - ts.Height) / 2, Math.Min(ts.Width + 2, right - x), ts.Height));
                x += ts.Width + look.Px(10);
                if (row.Detail.Length > 0 && right - x > look.Px(20))
                {
                    Size ds = Canvas.Measure(g, row.Detail, look.Soft);
                    Canvas.DrawStr(g, row.Detail, look.Soft, Theme.TextDim, new Rectangle(x, r.Y + (r.Height - ds.Height) / 2, right - x, ds.Height));
                }
            }
        }
    }
}
