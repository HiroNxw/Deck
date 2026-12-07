// Deck - a small coloured square with a symbol, which says at a glance what a notification or a
// timer is about: a plant for the grow table, a dollar for the tax, a snowflake for the freezer.
// The symbols are Windows' own emoji font, drawn in one colour (the outlines every Windows 10 and
// 11 has; this kind of drawing never shows the coloured version), so nothing is bundled.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace Deck
{
    class Badge
    {
        public readonly string Symbol;
        public readonly Color Color;

        Badge(int symbol, string color)
        {
            Symbol = char.ConvertFromUtf32(symbol);
            Color = ColorTranslator.FromHtml(color);
        }

        public static readonly Badge Money = new Badge(0x1F4B2, "#d9a406");     // heavy dollar sign
        public static readonly Badge Plant = new Badge(0x1F33F, "#22c55e");     // herb
        public static readonly Badge Reactor = new Badge(0x1F9EA, "#f97316");   // test tube
        public static readonly Badge Freezer = new Badge(0x2744, "#3b82f6");    // snowflake
        public static readonly Badge Clock = new Badge(0x23F0, "#71717a");      // alarm clock
        public static readonly Badge Warning = new Badge(0x26A0, "#ef4444");    // warning sign
        public static readonly Badge Sound = new Badge(0x1F50A, "#a855f7");     // speaker
        public static readonly Badge News = new Badge(0x2728, "#14b8a6");       // sparkles

        static readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();
        static readonly StringFormat centred = MakeCentred();

        static StringFormat MakeCentred()
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = StringAlignment.Center;
            f.LineAlignment = StringAlignment.Center;
            f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            return f;
        }

        // A square of this side at x, y. on = false draws it greyed (a timer that is stopped).
        public void Draw(Graphics g, int x, int y, int side, bool on)
        {
            Rectangle r = new Rectangle(x, y, side, side);
            Theme.FillRound(g, on ? Color : Theme.Faint, r, Math.Max(2, side / 4));
            Font f;
            if (!fonts.TryGetValue(side, out f))
            {
                f = new Font("Segoe UI Emoji", Math.Max(6f, side * 0.56f), FontStyle.Regular, GraphicsUnit.Pixel);
                fonts[side] = f;
            }
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (SolidBrush b = new SolidBrush(on ? System.Drawing.Color.White : Theme.Bg)) g.DrawString(Symbol, f, b, new RectangleF(x, y, side, side), centred);
        }
    }
}
