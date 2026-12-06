// Deck - the main window: a sidebar with one entry per module, and the selected page next to it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Deck
{
    class MainWindow : Form
    {
        public const string SettingsId = "settings";

        readonly DeckApp app;
        readonly Sidebar sidebar = new Sidebar();
        readonly Panel host = new Panel();
        Control page;
        string pageId;

        public bool AllowClose;

        // The screen scaling the window's size in pixels was made for. Windows resizes a window
        // that is dragged to another screen, but not one that is created or sits hidden on it.
        float sizedFor;

        // The place the window was given back from the settings, and the scaling that place is
        // for, until the user moves or resizes the window. See RestorePlace.
        Rectangle wanted;
        float wantedScale;
        bool placeTried;

        public MainWindow(DeckApp app)
        {
            this.app = app;
            Text = "Deck";
            Font = Theme.Body;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            MinimumSize = new Size(Math.Min(Theme.Px(1080), wa.Width), Math.Min(Theme.Px(640), wa.Height));
            ClientSize = new Size(Math.Min(Theme.Px(1260), wa.Width - Theme.Px(40)), Math.Min(Theme.Px(730), wa.Height - Theme.Px(60)));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            FillSidebar();
            sidebar.Picked += ShowPage;
            Controls.Add(host);
            Controls.Add(sidebar);

            sizedFor = Theme.Scale;
            pageId = app.Cfg.Get("app.Page", SettingsId);
            ApplyColors();
            DoLayout();
        }

        // One entry per module that is switched on, and Settings at the bottom.
        void FillSidebar()
        {
            sidebar.Clear();
            foreach (IModule m in app.ActiveModules()) sidebar.Add(m.Id, m.Title, m.Glyph, false).Watch = m as INeedsAttention;
            sidebar.Add(SettingsId, L.T("Paramètres"), "", true);
        }

        // A module was switched on or off: update the sidebar and build the current page again.
        public void ModulesChanged()
        {
            FillSidebar();
            if (page != null) ShowPage(pageId);
        }

        void ApplyColors()
        {
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            host.BackColor = Theme.Bg;
            if (IsHandleCreated) Native.StyleTitleBar(Handle, Theme.Dark, Theme.Bg, Theme.Text);
            sidebar.Invalidate();
        }

        // After Theme.Apply: recolour the window and build the current page again in the new colours.
        public void ApplyTheme()
        {
            ApplyColors();
            if (page != null) ShowPage(pageId);
        }

        // id: the Id of a module that is switched on, or SettingsId. Anything else opens the
        // first module's page (Settings when every module is off).
        public void ShowPage(string id)
        {
            List<IModule> active = app.ActiveModules();
            Control next = null;
            foreach (IModule m in active) if (m.Id == id) next = m.CreatePage();
            if (next == null && id != SettingsId && active.Count > 0)
            {
                id = active[0].Id;
                next = active[0].CreatePage();
            }
            if (next == null)
            {
                id = SettingsId;
                next = new SettingsPage(app);
            }
            host.SuspendLayout();
            if (page != null)
            {
                host.Controls.Remove(page);
                page.Dispose();
            }
            page = next;
            pageId = id;
            page.Dock = DockStyle.Fill;
            host.Controls.Add(page);
            host.ResumeLayout();
            sidebar.Select(id);
            app.Cfg.Set("app.Page", id);
        }

        // After Theme.SetScale: everything is sized for the new scaling. The page is built again
        // now when the window is showing, otherwise the next time it is shown.
        public void Rescaled()
        {
            Font = Theme.Body;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(Theme.Px(1080), wa.Width), Math.Min(Theme.Px(640), wa.Height));
            DoLayout();
            sidebar.Invalidate();
            if (page == null) return;
            if (Visible) ShowPage(pageId);
            else
            {
                host.Controls.Remove(page);
                page.Dispose();
                page = null;
            }
        }

        // A module's wish for a dot in the sidebar may have changed.
        public void AttentionChanged() { sidebar.Invalidate(); }

        // With the Settings page showing: scrolls it to a module's section.
        public void ScrollSettingsTo(string moduleId)
        {
            SettingsPage settings = page as SettingsPage;
            if (settings != null) settings.ScrollTo(moduleId);
        }

        // For the self check: scrolls the current page to its n-th screenful (0 = top). False when
        // the page doesn't scroll or has no such screenful.
        public bool ScrollPage(int n)
        {
            ScrollableControl s = page as ScrollableControl;
            if (s == null) return false;
            int view = s.ClientSize.Height, most = Math.Max(0, s.DisplayRectangle.Height - view);
            int y = n * (view - Theme.Px(60));
            if (n > 0 && y >= most + view - Theme.Px(60)) return false;
            s.AutoScrollPosition = new Point(0, Math.Min(y, most));
            return true;
        }

        // Before the window is shown: its content and its size are made right for the screen it
        // is on. A new window opens on the screen the mouse is on, which may not be the main one.
        public void FitScreen()
        {
            float scale = Native.ScaleOf(Handle);
            if (scale <= 0) return;
            app.Rescale(scale);
            if (Math.Abs(scale - sizedFor) < 0.01f || WindowState != FormWindowState.Normal) return;
            float ratio = scale / sizedFor;
            sizedFor = scale;
            Rectangle wa = Screen.FromHandle(Handle).WorkingArea;
            int w = Math.Min((int)Math.Round(Width * ratio), wa.Width), h = Math.Min((int)Math.Round(Height * ratio), wa.Height);
            int x = Math.Max(wa.Left, Math.Min(Left + (Width - w) / 2, wa.Right - w)), y = Math.Max(wa.Top, Math.Min(Top + (Height - h) / 2, wa.Bottom - h));
            Bounds = new Rectangle(x, y, w, h);
        }

        // Windows says the window is now on a screen with another scaling (it was dragged there,
        // or the screen's setting changed) and suggests the size and place for it.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DPICHANGED && app.FollowsScreens)
            {
                float scale = ((int)(m.WParam.ToInt64() & 0xFFFF)) / 96f;
                Native.RECT r = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Log.Note("screen scaling for the window: " + Math.Round(scale * 100) + "%, suggested " + (r.Right - r.Left) + "x" + (r.Bottom - r.Top) + " at " + r.Left + "," + r.Top + " (window was " + Width + "x" + Height + ")");
                app.Rescale(scale);
                sizedFor = scale;
                // Windows suggests a size worked out from the old one. A window that was just put
                // back where it was last time already has the right size for this screen.
                if (!wanted.IsEmpty && Math.Abs(scale - wantedScale) < 0.01f) r = Native.RECT.From(wanted);
                Native.SetWindowPos(Handle, IntPtr.Zero, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0014);   // keep its place in front/behind, don't activate
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        // ---------- where the window was ----------
        // Deck remembers the screen, place and size of its window, so that a window kept on a
        // second screen is still there after Deck or the PC restarts.

        // Before the window is first shown. Does nothing when there is no saved place, or when
        // the screen it was on is no longer there.
        public void RestorePlace()
        {
            if (placeTried) return;
            placeTried = true;
            ApplyPlace(app.Cfg.Get("window.Place", ""));
        }

        // place: "x,y,width,height,scaling in percent,1 when maximised". False when it isn't used.
        internal bool ApplyPlace(string place)
        {
            string[] p = place.Split(',');
            int x, y, w, h, percent;
            if (p.Length < 6 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y) || !int.TryParse(p[2], out w) || !int.TryParse(p[3], out h) || !int.TryParse(p[4], out percent)) return false;
            if (w < 300 || h < 200 || percent < 50 || percent > 500) return false;
            Point centre = new Point(x + w / 2, y + h / 2);
            Screen screen = null;
            foreach (Screen s in Screen.AllScreens) if (s.Bounds.Contains(centre)) screen = s;
            if (screen == null) return false;

            // The size was saved in that screen's pixels. If its scaling was changed since, the
            // size follows; and the window is kept on the screen.
            float scale = Native.ScaleAt(centre);
            if (scale <= 0) scale = percent / 100f;
            float ratio = scale / (percent / 100f);
            Rectangle wa = screen.WorkingArea;
            int edge = (int)(10 * scale);   // a window's own frame reaches a few pixels past what is seen of it
            int fw = Math.Min((int)Math.Round(w * ratio), wa.Width + 2 * edge), fh = Math.Min((int)Math.Round(h * ratio), wa.Height + 2 * edge);
            int fx = Math.Max(wa.Left - edge, Math.Min(x, wa.Right + edge - fw)), fy = Math.Max(wa.Top, Math.Min(y, wa.Bottom + edge - fh));
            wanted = new Rectangle(fx, fy, fw, fh);
            wantedScale = scale;

            StartPosition = FormStartPosition.Manual;
            IntPtr handle = Handle;   // the window exists from here on, so Windows knows which screen it is on
            Bounds = wanted;          // on a screen with another scaling, Windows may answer with WM_DPICHANGED
            if (Math.Abs(Native.ScaleOf(handle) - scale) < 0.01f)
            {
                app.Rescale(scale);
                sizedFor = scale;
                Bounds = wanted;      // once more, now that the smallest allowed size is the one for this screen
            }
            if (p[5] == "1") WindowState = FormWindowState.Maximized;
            return true;
        }

        void SavePlace()
        {
            if (!app.FollowsScreens || !Visible || WindowState == FormWindowState.Minimized) return;
            bool max = WindowState == FormWindowState.Maximized;
            Rectangle r = max ? RestoreBounds : Bounds;
            if (r.Width < 300 || r.Height < 200) return;
            app.Cfg.Set("window.Place", r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (int)Math.Round(sizedFor * 100) + "," + (max ? "1" : "0"));
        }

        // The user has finished moving or resizing the window.
        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            wanted = Rectangle.Empty;
            SavePlace();
        }

        void DoLayout()
        {
            if (WindowState == FormWindowState.Minimized) return;
            int sw = Theme.Px(214);
            sidebar.Bounds = new Rectangle(0, 0, sw, ClientSize.Height);
            host.Bounds = new Rectangle(sw, 0, Math.Max(10, ClientSize.Width - sw), ClientSize.Height);
        }

        FormWindowState lastState = FormWindowState.Normal;

        // In the self check the window is only there to be pictured: it stays in the background.
        protected override bool ShowWithoutActivation { get { return Snapshot.Quiet; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                if (Snapshot.Quiet) p.ExStyle |= 0x08000000 | 0x80;   // never activated, and not in Alt+Tab
                return p;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            DoLayout();
            if (WindowState != lastState)   // maximised or put back: that is part of where the window is
            {
                lastState = WindowState;
                SavePlace();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleTitleBar(Handle, Theme.Dark, Theme.Bg, Theme.Text);
        }

        // The page is only built once the window is first shown, so starting in the tray stays light.
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && page == null) ShowPage(pageId);
        }

        // Closing the window only hides it: Deck keeps running in the tray.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                SavePlace();
                Hide();
                app.WindowHidden();
            }
            base.OnFormClosing(e);
        }
    }

    // The navigation column on the left.
    class Sidebar : Canvas
    {
        public class Entry
        {
            public string Id, Title, Glyph;
            public bool Bottom;
            public INeedsAttention Watch;   // draws a dot next to the name while it asks for one
        }

        readonly List<Entry> entries = new List<Entry>();
        string selected = "";
        int hover = -1;

        public event Action<string> Picked;

        public void Clear()
        {
            entries.Clear();
            hover = -1;
        }

        public Entry Add(string id, string title, string glyph, bool bottom)
        {
            Entry e = new Entry();
            e.Id = id; e.Title = title; e.Glyph = glyph; e.Bottom = bottom;
            entries.Add(e);
            return e;
        }

        public void Select(string id)
        {
            selected = id;
            Invalidate();
        }

        Rectangle RectOf(int index)
        {
            int h = Theme.Px(34), step = h + Theme.Px(3), pad = Theme.Px(10);
            int top = 0, bottom = 0;
            for (int i = 0; i < index; i++) { if (entries[i].Bottom) bottom++; else top++; }
            int y = entries[index].Bottom ? Height - Theme.Px(14) - h - bottom * step : Theme.Px(66) + top * step;
            return new Rectangle(pad, y, Width - 2 * pad, h);
        }

        int Hit(Point p)
        {
            for (int i = 0; i < entries.Count; i++) if (RectOf(i).Contains(p)) return i;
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
            int h = Hit(e.Location);
            if (e.Button == MouseButtons.Left && h >= 0 && Picked != null) Picked(entries[h].Id);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Sidebar);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            DrawStr(g, "Deck", Theme.Title, Theme.Text, Theme.Px(20), Theme.Px(18));

            for (int i = 0; i < entries.Count; i++)
            {
                Entry en = entries[i];
                Rectangle r = RectOf(i);
                bool on = en.Id == selected;
                if (on) Theme.FillRound(g, Theme.Muted, r, Theme.Px(6));
                else if (i == hover) Theme.FillRound(g, Theme.Mix(Theme.Sidebar, Theme.Muted, 0.6f), r, Theme.Px(6));
                Color fg = on || i == hover ? Theme.Text : Theme.TextDim;
                Size gs = Measure(g, en.Glyph, Theme.Icons);
                DrawStr(g, en.Glyph, Theme.Icons, fg, r.X + Theme.Px(11), r.Y + (r.Height - gs.Height) / 2);
                Font f = on ? Theme.BodyBold : Theme.Body;
                Size ts = Measure(g, en.Title, f);
                DrawStr(g, en.Title, f, fg, r.X + Theme.Px(38), r.Y + (r.Height - ts.Height) / 2 - 1);
                if (en.Watch != null && en.Watch.NeedsAttention)
                {
                    int d = Theme.Px(8);
                    using (SolidBrush dot = new SolidBrush(Theme.Yellow)) g.FillEllipse(dot, r.Right - Theme.Px(12) - d, r.Y + (r.Height - d) / 2, d, d);
                }
            }
        }
    }
}
