// Deck / Audio - the page: the outputs and the microphones Windows can use right now. Clicking
// one makes it the default. Each output has a switch that puts it in, or leaves it out of, the
// keyboard shortcut's cycle.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

namespace Deck
{
    // A scrolling panel, because a PC can have many sound devices.
    class AudioPage : Panel
    {
        readonly AudioModule module;
        readonly Txt title, subtitle, outputsLabel, hint, inputsLabel, status;
        readonly DeviceList outputs = new DeviceList(true), inputs = new DeviceList(false);
        readonly Control spacer = new Control();
        readonly Btn settingsLink;
        readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer();
        string shown = null;   // what the lists show, to redraw only when something changed

        public AudioPage(AudioModule module)
        {
            this.module = module;
            BackColor = Theme.Bg;
            settingsLink = module.App.SettingsLink(module.Id);
            Controls.Add(settingsLink);
            AutoScroll = true;

            title = new Txt(L.T("Audio"), Theme.Title, Tone.Normal);
            subtitle = new Txt(L.T("Clique sur un périphérique pour en faire celui par défaut de Windows."), Theme.Soft, Tone.Dim);
            outputsLabel = new Txt(L.T("Sortie (lecture)"), Theme.Label, Tone.Dim);
            hint = new Txt(L.T("Interrupteur\u00a0: la sortie fait partie du cycle du raccourci clavier (Paramètres, section Audio)."), Theme.Sub, Tone.Dim);
            inputsLabel = new Txt(L.T("Entrée (micro)"), Theme.Label, Tone.Dim);
            status = new Txt("", Theme.Body, Tone.Dim);

            outputs.InCycle = module.InCycle;
            outputs.Picked += delegate(AudioDevice d) { module.MakeDefault(d); };
            outputs.Toggled += delegate(AudioDevice d) { module.SetInCycle(d.Id, !module.InCycle(d.Id)); };
            inputs.Picked += delegate(AudioDevice d) { module.MakeDefault(d); };

            Controls.Add(title); Controls.Add(subtitle); Controls.Add(outputsLabel); Controls.Add(outputs); Controls.Add(hint);
            Controls.Add(inputsLabel); Controls.Add(inputs); Controls.Add(status); Controls.Add(spacer);

            Reload();
            module.Changed += Reload;
            // Devices get plugged in and unplugged: look again every two seconds, only while the
            // page is on screen.
            refresh.Interval = 2000;
            refresh.Tick += delegate { if (Visible) Reload(); };
            refresh.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                module.Changed -= Reload;
                refresh.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.StyleScrollBars(Handle, Theme.Dark);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && title != null) Reload();
        }

        // Reads the devices again and redraws when anything differs from what is shown.
        void Reload()
        {
            if (IsDisposed) return;
            string problem;
            List<AudioDevice> render = module.Devices(AudioApi.Render, out problem);
            List<AudioDevice> capture = problem == null ? module.Devices(AudioApi.Capture, out problem) : new List<AudioDevice>();
            string text = problem != null ? L.T("Impossible de lire les périphériques audio\u00a0: ") + problem : module.Status;

            StringBuilder now = new StringBuilder();
            foreach (AudioDevice d in render) now.Append(d.Id).Append('|').Append(d.Name).Append(d.Default ? "|d" : "|-").Append(module.InCycle(d.Id) ? "c\n" : "-\n");
            now.Append('/');
            foreach (AudioDevice d in capture) now.Append(d.Id).Append('|').Append(d.Name).Append(d.Default ? "|d\n" : "|-\n");
            now.Append('/').Append(text);
            if (now.ToString() == shown) return;
            shown = now.ToString();

            outputs.Items = render;
            inputs.Items = capture;
            status.Set(text, text.Length > 0 ? Tone.Error : Tone.Dim);
            DoLayout();
            outputs.Invalidate();
            inputs.Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        void DoLayout()
        {
            if (title == null || status == null || ClientSize.Width < 50) return;
            // Positions are relative to how far the page is scrolled.
            int ox = AutoScrollPosition.X, oy = AutoScrollPosition.Y;
            int m = Theme.Px(28), w = Math.Min(ClientSize.Width - 2 * m, Theme.Px(560));
            int inset = Theme.Px(10);   // rows reach this far left of the labels, so their text lines up with them
            int left = m + ox;
            title.Location = new Point(left, Theme.Px(22) + oy);
            subtitle.Location = new Point(left, title.Bottom + Theme.Px(4));
            settingsLink.Location = new Point(left + w - settingsLink.Width + inset, Theme.Px(18) + oy);
            int y = subtitle.Bottom + Theme.Px(26);
            outputsLabel.Location = new Point(left, y);
            y = outputsLabel.Bottom + Theme.Px(8);
            outputs.Bounds = new Rectangle(left - inset, y, w + 2 * inset, outputs.PreferredHeight());
            y = outputs.Bottom + Theme.Px(6);
            hint.Bounds = new Rectangle(left, y, w, hint.Height);
            y = hint.Bottom + Theme.Px(20);
            inputsLabel.Location = new Point(left, y);
            y = inputsLabel.Bottom + Theme.Px(8);
            inputs.Bounds = new Rectangle(left - inset, y, w + 2 * inset, inputs.PreferredHeight());
            y = inputs.Bottom + Theme.Px(16);
            status.Bounds = new Rectangle(left, y, Math.Max(50, ClientSize.Width - 2 * m), status.Height);
            spacer.Bounds = new Rectangle(ox, status.Bottom, 1, Theme.Px(24));   // a margin under the last line when scrolled to the end
        }
    }

    // One row per device: a dot (green for the default), the name, "par défaut" after the
    // default's, and for outputs a switch at the right (in the shortcut's cycle or not).
    // Clicking a row makes that device the default; clicking the switch only flips it.
    class DeviceList : Canvas
    {
        public List<AudioDevice> Items = new List<AudioDevice>();
        public Func<string, bool> InCycle;   // whether a device's switch is on; needed when the list has switches
        public event Action<AudioDevice> Picked, Toggled;

        readonly bool switches;
        int hoverRow = -1;
        bool hoverSwitch;

        public DeviceList(bool switches) { this.switches = switches; }

        static int RowH { get { return Theme.Px(42); } }

        public int PreferredHeight() { return Math.Max(1, Items.Count) * RowH; }

        Rectangle SwitchRect(int row)
        {
            Size s = new Size(Theme.Px(36), Theme.Px(20));
            return new Rectangle(Width - Theme.Px(8) - s.Width, row * RowH + (RowH - s.Height) / 2, s.Width, s.Height);
        }

        void Track(Point p)
        {
            int row = Items.Count > 0 && p.Y >= 0 && p.X >= 0 && p.X < Width ? p.Y / RowH : -1;
            if (row >= Items.Count) row = -1;
            bool onSwitch = switches && row >= 0 && SwitchRect(row).Contains(p);
            if (row == hoverRow && onSwitch == hoverSwitch) return;
            hoverRow = row;
            hoverSwitch = onSwitch;
            Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e) { Track(e.Location); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Track(new Point(-1, -1)); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Track(e.Location);
            if (e.Button != MouseButtons.Left || hoverRow < 0) return;
            // The handler may replace Items (the page reloads), so the device is taken first.
            AudioDevice device = Items[hoverRow];
            if (hoverSwitch) { if (Toggled != null) Toggled(device); }
            else if (Picked != null) Picked(device);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int pad = Theme.Px(10);
            if (Items.Count == 0)
            {
                string none = L.T("Aucun périphérique actif.");
                Size s = Measure(g, none, Theme.Body);
                DrawStr(g, none, Theme.Body, Theme.TextDim, pad, (RowH - s.Height) / 2);
                return;
            }
            for (int i = 0; i < Items.Count; i++)
            {
                AudioDevice device = Items[i];
                int top = i * RowH;
                if (i == hoverRow) Theme.FillRound(g, Theme.Mix(Theme.Bg, Theme.Muted, 0.6f), new Rectangle(0, top + 1, Width - 1, RowH - 3), Theme.Px(6));
                int d = Theme.Px(8);
                using (SolidBrush b = new SolidBrush(device.Default ? Theme.Green : Theme.Faint)) g.FillEllipse(b, pad + Theme.Px(2), top + (RowH - d) / 2, d, d);

                int right = Width - Theme.Px(12);
                if (switches)
                {
                    Rectangle sw = SwitchRect(i);
                    Switch.Draw(g, sw, InCycle == null || InCycle(device.Id));
                    right = sw.X - Theme.Px(12);
                }
                int x = pad + Theme.Px(24);
                Font f = device.Default ? Theme.BodyBold : Theme.Body;
                Size ns = Measure(g, device.Name, f);
                int nameW = Math.Max(0, Math.Min(ns.Width, right - x));
                DrawStr(g, device.Name, f, Theme.Text, new Rectangle(x, top + (RowH - ns.Height) / 2 - 1, nameW, ns.Height));
                x += nameW + Theme.Px(10);
                if (device.Default && right - x > Theme.Px(30))
                {
                    string mark = L.T("par défaut");
                    Size ms = Measure(g, mark, Theme.Soft);
                    DrawStr(g, mark, Theme.Soft, Theme.TextDim, new Rectangle(x, top + (RowH - ms.Height) / 2 - 1, right - x, ms.Height));
                }
            }
        }
    }
}
