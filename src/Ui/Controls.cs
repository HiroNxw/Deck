// Deck - the custom painted controls every page is built from.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Deck
{
    // Base for flicker-free custom painted controls, and the one place text is drawn.
    //
    // Text is drawn in greyscale, not with Windows' default ClearType: ClearType colours the edges
    // of every letter, which looks rough on a dark background and on screens whose pixels aren't
    // laid out red-green-blue.
    class Canvas : Control
    {
        static readonly StringFormat OneLine = MakeFormat(true);
        static readonly StringFormat Wrapped = MakeFormat(false);
        static readonly Graphics Screen = Graphics.FromHwnd(IntPtr.Zero);   // for measuring outside a paint

        static StringFormat MakeFormat(bool oneLine)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            if (oneLine)
            {
                f.FormatFlags |= StringFormatFlags.NoWrap;
                f.Trimming = StringTrimming.EllipsisCharacter;
            }
            return f;
        }

        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);   // only real text boxes take the keyboard focus
            TabStop = false;
            BackColor = Theme.Bg;
        }

        // The colour behind this control: what its rounded corners show.
        protected Color Backdrop { get { return Parent != null ? Parent.BackColor : Theme.Bg; } }

        // One line at a point.
        public static void DrawStr(Graphics g, string s, Font f, Color c, int x, int y)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, OneLine);
        }

        // One line inside a rectangle, cut off with "…" when it doesn't fit.
        public static void DrawStr(Graphics g, string s, Font f, Color c, Rectangle r)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            if (UiAudit.On)
            {
                int needs = Measure(g, s, f).Width;
                if (needs > r.Width + 2) UiAudit.Cut(s, r.Width, needs);
            }
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, OneLine);
        }

        // Several lines, wrapped to the rectangle's width.
        public static void DrawWrapped(Graphics g, string s, Font f, Color c, Rectangle r)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            if (UiAudit.On)
            {
                int needs = (int)Math.Ceiling(g.MeasureString(s, f, r.Width, Wrapped).Height);
                if (needs > r.Height + 2) UiAudit.Cut(s, r.Height, needs);
            }
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, Wrapped);
        }

        public static Size Measure(Graphics g, string s, Font f)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            return Size.Ceiling(g.MeasureString(s, f, int.MaxValue, OneLine));
        }

        public static Size Measure(string s, Font f) { return Measure(Screen, s, f); }

        // The height of s wrapped to width.
        public static int MeasureWrapped(string s, Font f, int width)
        {
            Screen.TextRenderingHint = TextRenderingHint.AntiAlias;
            return (int)Math.Ceiling(Screen.MeasureString(s, f, width, Wrapped).Height);
        }
    }

    enum Tone { Normal, Dim, Error, Good }

    static class PageHead
    {
        // Puts a page's subtitle under its title, and under any button of the title row that it
        // would otherwise run into: a long subtitle reaches under the buttons at the right, and
        // their boxes are a little taller than the title.
        public static void PlaceSubtitle(Control title, Control subtitle, int x, params Control[] buttons)
        {
            int y = title.Bottom + Theme.Px(4);
            foreach (Control b in buttons)
            {
                if (b != null && b.Visible && b.Left < x + subtitle.Width + Theme.Px(8) && b.Bottom + Theme.Px(3) > y) y = b.Bottom + Theme.Px(3);
            }
            subtitle.Location = new Point(x, y);
        }
    }

    // One line of text.
    class Txt : Canvas
    {
        readonly Font font;
        public Tone Tone;

        public Txt(string text, Font font, Tone tone)
        {
            this.font = font;
            Tone = tone;
            Text = text;
            Fit();
        }

        public void Set(string text, Tone tone)
        {
            if (text == Text && tone == Tone) return;
            Tone = tone;
            Text = text;
            Invalidate();
        }

        // Size the control to its text.
        public void Fit()
        {
            Size s = Measure(Text.Length == 0 ? " " : Text, font);
            Size = new Size(s.Width + 2, s.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Backdrop);
            Color c = Tone == Tone.Dim ? Theme.TextDim : Tone == Tone.Error ? Theme.Red : Tone == Tone.Good ? Theme.Green : Theme.Text;
            DrawStr(e.Graphics, Text, font, c, new Rectangle(0, 0, Width, Height));
        }
    }

    // A paragraph: text wrapped to the control's width. The height follows the text.
    class Para : Canvas
    {
        public Tone Tone;

        public Para(string text, int width, Tone tone)
        {
            Tone = tone;
            Width = width;
            Set(text);
        }

        public void Set(string text)
        {
            Text = text;
            Height = Math.Max(1, MeasureWrapped(text.Length == 0 ? " " : text, Theme.Body, Width));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Backdrop);
            Color c = Tone == Tone.Dim ? Theme.TextDim : Tone == Tone.Error ? Theme.Red : Tone == Tone.Good ? Theme.Green : Theme.Text;
            DrawWrapped(e.Graphics, Text, Theme.Body, c, new Rectangle(0, 0, Width, Height + Theme.Px(2)));
        }
    }

    // A thin horizontal line between groups.
    class Rule : Canvas
    {
        public Rule() { Height = 1; }

        protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(Theme.Border); }
    }

    enum BtnKind { Primary, Outline, Ghost, Destructive }

    // Rounded button. Can also be a toggle (Checked), carry a colour dot or an icon glyph.
    class Btn : Canvas, IButtonControl
    {
        public BtnKind Kind;
        public bool Checked, HasDot;
        public bool AlignLeft;   // content at the left edge instead of centred (for full-width rows)
        public Color DotColor = Theme.Blue;
        public string Glyph = "";
        bool hover;

        public Btn(string text, BtnKind kind)
        {
            Text = text;
            Kind = kind;
            Cursor = Cursors.Hand;
            Height = Theme.Px(32);
            Width = PreferredWidth();
        }

        public void SetChecked(bool v)
        {
            if (Checked == v) return;
            Checked = v;
            Invalidate();
        }

        int ContentWidth()
        {
            int w = Text.Length > 0 ? Measure(Text, Theme.BodyBold).Width : 0;
            if (HasDot) w += Theme.Px(17);
            if (Glyph.Length > 0) w += Theme.Px(16) + (Text.Length > 0 ? Theme.Px(7) : 0);
            return w;
        }

        public int PreferredWidth() { return ContentWidth() + Theme.Px(Text.Length > 0 ? 28 : 16); }

        // IButtonControl: lets a dialog use this as its Enter or Escape button.
        public DialogResult DialogResult { get; set; }
        public void NotifyDefault(bool value) { }
        public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Form f = FindForm();
            if (DialogResult != DialogResult.None && f != null && f.Modal) f.DialogResult = DialogResult;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            int rad = Theme.Px(6);
            bool lit = hover && Enabled;
            Color fg;
            if (Kind == BtnKind.Primary)
            {
                Theme.FillRound(g, lit ? Theme.Mix(Theme.Primary, Theme.Bg, 0.15f) : Theme.Primary, r, rad);
                fg = Theme.PrimaryText;
            }
            else if (Kind == BtnKind.Destructive)
            {
                Theme.FillRound(g, lit ? Theme.Mix(Theme.Red, Theme.Bg, 0.15f) : Theme.Red, r, rad);
                fg = Color.White;
            }
            else
            {
                bool filled = lit || (Checked && !HasDot);
                if (filled) Theme.FillRound(g, Theme.Muted, r, rad);
                // A ticked outline button (one of several that can be on together) gets an accent border.
                if (Kind == BtnKind.Outline) Theme.StrokeRound(g, Checked ? Theme.Primary : Theme.Border, r, rad);
                fg = (filled || Kind == BtnKind.Outline || (HasDot && Checked)) ? Theme.Text : Theme.TextDim;
            }
            if (!Enabled) fg = Theme.Mix(fg, Kind == BtnKind.Primary ? Theme.Primary : Backdrop, 0.5f);

            Font f = Kind == BtnKind.Primary || Kind == BtnKind.Destructive || (Checked && !HasDot) ? Theme.BodyBold : Theme.Body;
            int x = AlignLeft ? Theme.Px(10) : (Width - ContentWidth()) / 2;
            if (HasDot)
            {
                int d = Theme.Px(9);
                using (SolidBrush b = new SolidBrush(Checked ? DotColor : Theme.Border)) g.FillEllipse(b, x, (Height - d) / 2, d, d);
                x += Theme.Px(17);
            }
            if (Glyph.Length > 0)
            {
                Size gs = Measure(g, Glyph, Theme.Icons);
                DrawStr(g, Glyph, Theme.Icons, fg, x + (Theme.Px(16) - gs.Width) / 2, (Height - gs.Height) / 2);
                x += Theme.Px(16) + Theme.Px(AlignLeft ? 12 : 7);
            }
            if (Text.Length > 0)
            {
                Size ts = Measure(g, Text, f);
                DrawStr(g, Text, f, fg, x, (Height - ts.Height) / 2 - 1);
            }
        }
    }

    // On/off switch.
    class Switch : Canvas
    {
        public bool Checked;

        public Switch(bool on)
        {
            Checked = on;
            Size = new Size(Theme.Px(40), Theme.Px(22));
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            Invalidate();
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Backdrop);
            Draw(e.Graphics, new Rectangle(0, 0, Width, Height), Checked);
        }

        // Draws a switch into r. Also used by lists that paint a switch in each row.
        public static void Draw(Graphics g, Rectangle area, bool on)
        {
            Rectangle r = new Rectangle(area.X, area.Y, area.Width - 1, area.Height - 1);
            Theme.FillRound(g, on ? Theme.Primary : Theme.Faint, r, r.Height / 2);
            int d = area.Height - Theme.Px(6);
            int x = on ? area.Right - d - Theme.Px(4) : area.X + Theme.Px(3);
            // White thumb, except on a near-white track (the zinc accent in the dark theme).
            Color thumb = on && Theme.Primary.GetBrightness() > 0.9f ? Theme.PrimaryText : Color.White;
            using (SolidBrush b = new SolidBrush(thumb)) g.FillEllipse(b, x, area.Y + (area.Height - d) / 2, d, d);
        }
    }

    // Text box with a rounded border that lights up when it has the focus.
    class TextInput : Canvas
    {
        public readonly TextBox Box = new TextBox();
        string placeholder = "";

        public TextInput(int width)
        {
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Bg;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Body;
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Box.HandleCreated += delegate { ApplyPlaceholder(); Native.UseGreyscaleFont(Box); };
            Controls.Add(Box);
            Cursor = Cursors.IBeam;
            Size = new Size(width, Theme.Px(34));
        }

        public string Value { get { return Box.Text; } set { Box.Text = value; } }
        public bool Password { set { Box.UseSystemPasswordChar = value; } }
        public string Placeholder { set { placeholder = value; ApplyPlaceholder(); } }

        void ApplyPlaceholder()
        {
            if (Box.IsHandleCreated && placeholder.Length > 0) Native.SendMessageW(Box.Handle, Native.EM_SETCUEBANNER, (IntPtr)1, placeholder);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Box.Bounds = new Rectangle(Theme.Px(10), (Height - Box.PreferredHeight) / 2, Math.Max(10, Width - Theme.Px(20)), Box.PreferredHeight);
        }

        protected override void OnClick(EventArgs e) { Box.Focus(); base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Bg, r, Theme.Px(6));
            Theme.StrokeRound(g, Box.Focused ? Theme.Mix(Theme.Primary, Theme.TextDim, 0.35f) : Theme.Border, r, Theme.Px(6));
        }
    }

    // Shows a keyboard shortcut and lets the user set it: click, then press the keys.
    // Escape leaves it as it was; Backspace or Delete removes the shortcut.
    class HotkeyBox : Canvas
    {
        public string Combo = "";
        public event Action Changed;
        bool capturing;

        public HotkeyBox(int width)
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(width, Theme.Px(34));
        }

        protected override void OnClick(EventArgs e)
        {
            Focus();
            capturing = true;
            Invalidate();
            base.OnClick(e);
        }

        protected override void OnLostFocus(EventArgs e) { capturing = false; Invalidate(); base.OnLostFocus(e); }

        // Runs before the dialog sees the key, so Enter, Escape and Alt combinations reach the box.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!capturing) return base.ProcessCmdKey(ref msg, keyData);
            Keys key = keyData & Keys.KeyCode;
            bool plain = (keyData & Keys.Modifiers) == 0;
            if (plain && key == Keys.Escape) capturing = false;
            else if (plain && (key == Keys.Back || key == Keys.Delete)) Set("");
            else
            {
                string combo = Hotkeys.From(keyData);
                if (combo.Length > 0) Set(combo);
            }
            Invalidate();
            return true;
        }

        void Set(string combo)
        {
            capturing = false;
            if (combo == Combo) return;
            Combo = combo;
            if (Changed != null) Changed();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Bg, r, Theme.Px(6));
            Theme.StrokeRound(g, capturing ? Theme.Mix(Theme.Primary, Theme.TextDim, 0.35f) : Theme.Border, r, Theme.Px(6));
            string text = capturing ? L.T("Appuie sur les touches…") : Combo.Length == 0 ? L.T("Aucun") : Hotkeys.Display(Combo);
            Size ts = Measure(g, text, Theme.Body);
            DrawStr(g, text, Theme.Body, capturing || Combo.Length == 0 ? Theme.TextDim : Theme.Text, new Rectangle(Theme.Px(10), (Height - ts.Height) / 2 - 1, Width - Theme.Px(20), ts.Height));
        }
    }

    // A thin progress bar. Value goes from 0 to 1.
    class Bar : Canvas
    {
        float value;

        public Bar(int width) { Size = new Size(width, Theme.Px(6)); }

        public float Value
        {
            get { return value; }
            set
            {
                float v = Math.Max(0f, Math.Min(1f, value));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            Rectangle track = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, Theme.Muted, track, Height / 2);
            int w = (int)Math.Round((Width - 1) * value);
            if (w >= Height) Theme.FillRound(g, Theme.Primary, new Rectangle(0, 0, w, Height - 1), Height / 2);
        }
    }

    // Round colour button used to pick the accent colour.
    class Swatch : Canvas
    {
        readonly Color color;
        public bool Checked;

        public Swatch(Color color, bool on)
        {
            this.color = color;
            Checked = on;
            Size = new Size(Theme.Px(26), Theme.Px(26));
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Backdrop);
            int ring = Theme.Px(4);
            if (Checked)
            {
                using (Pen p = new Pen(Theme.TextDim, Math.Max(1.5f, Theme.Scale * 1.5f))) g.DrawEllipse(p, 1, 1, Width - 3, Height - 3);
            }
            using (SolidBrush b = new SolidBrush(color)) g.FillEllipse(b, ring, ring, Width - 2 * ring - 1, Height - 2 * ring - 1);
        }
    }
}
