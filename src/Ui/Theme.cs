// Deck - colours, fonts and drawing helpers shared by every page.
// A zinc-grey palette with an accent colour, in a dark and a light variant, set in the Geist
// font. Controls read these fields when they paint, so a theme change only needs a repaint.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Deck
{
    static class Theme
    {
        // Surfaces and text. Set by Apply.
        public static Color Bg, Sidebar, Muted, Border, Grid, Text, TextDim, Faint, Primary, PrimaryText;

        // Status and chart colours, the same in both variants.
        public static readonly Color Green = Hex("#4ade80"), Yellow = Hex("#eab308"), Red = Hex("#ef4444");
        public static readonly Color Grey = Hex("#71717a"), Blue = Hex("#3b82f6"), Orange = Hex("#f97316");

        public static readonly string[] Appearances = { "system", "light", "dark" };
        public static readonly string[] Accents = { "blue", "violet", "rose", "amber", "green", "zinc" };
        public const string DefaultAccent = "blue";

        public static bool Dark;
        public static float Scale = 1f;
        public static Font Label, Value, Unit, Sub, Title, Body, BodyBold, Soft, Icons;

        static PrivateFontCollection geist;   // kept alive: fonts made from it stop working if it is collected

        // The Geist font files are built into the exe (see build.ps1). If they can't be loaded
        // everything falls back to Segoe UI.
        public static void Init()
        {
            LoadGeist();
            float scale;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            SetScale(scale);
        }

        // The size everything in the main window and its dialogs is drawn at: 1 at 100% screen
        // scaling. Controls take their sizes when they are built, so after a change the window
        // content has to be built again (DeckApp.Rescale).
        public static void SetScale(float scale)
        {
            Look look = Look.For(scale);
            Scale = look.Scale;
            Label = look.Label; Value = look.Value; Unit = look.Unit; Sub = look.Sub; Title = look.Title;
            Body = look.Body; Soft = look.Soft; BodyBold = look.BodyBold; Icons = look.Icons;
        }

        // Registers the fonts for this process only: once for GDI+ (to create Font objects and
        // draw text) and once for GDI (which draws inside the text boxes). The memory holding a
        // font has to stay allocated for as long as it is used, so it is never freed.
        static void LoadGeist()
        {
            try
            {
                PrivateFontCollection fonts = new PrivateFontCollection();
                foreach (string name in new string[] { "Geist-Regular.ttf", "Geist-Medium.ttf", "Geist-SemiBold.ttf" })
                {
                    using (Stream file = typeof(Theme).Assembly.GetManifestResourceStream("Deck.Fonts." + name))
                    {
                        if (file == null) return;
                        byte[] bytes = new byte[file.Length];
                        int read = 0;
                        while (read < bytes.Length) read += file.Read(bytes, read, bytes.Length - read);
                        IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length);
                        Marshal.Copy(bytes, 0, memory, bytes.Length);
                        fonts.AddMemoryFont(memory, bytes.Length);
                        uint count = 0;
                        Native.AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, ref count);
                    }
                }
                geist = fonts;
            }
            catch (Exception ex) { Log.Error("fonts", ex); }
        }

        // A font in points at 100% scaling, made in pixels so it comes out the same whatever
        // screen Windows thinks it is drawing for.
        internal static Font Make(string family, string fallback, float points, float scale)
        {
            float pixels = points * 96f / 72f * scale;
            if (geist != null)
            {
                foreach (FontFamily f in geist.Families)
                {
                    if (f.Name == family) return new Font(f, pixels, FontStyle.Regular, GraphicsUnit.Pixel);
                }
            }
            return new Font(fallback, pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        // Fonts at any size in pixels, for content that grows with its window (the large timers).
        // The few sizes in use are kept; the collection is emptied if resizing fills it up.
        static readonly System.Collections.Generic.Dictionary<int, Font> sized = new System.Collections.Generic.Dictionary<int, Font>();

        static Font SizedFont(int key, Func<Font> make)
        {
            Font f;
            if (sized.TryGetValue(key, out f)) return f;
            if (sized.Count > 200) sized.Clear();
            f = make();
            sized[key] = f;
            return f;
        }

        public static Font Sized(bool bold, int pixels)
        {
            pixels = Math.Max(6, Math.Min(600, pixels));
            return SizedFont(pixels * 4 + (bold ? 1 : 0), delegate
            {
                return Make(bold ? "Geist SemiBold" : "Geist Medium", bold ? "Segoe UI Semibold" : "Segoe UI", pixels * 72f / 96f, 1f);
            });
        }

        public static Font IconSized(int pixels)
        {
            pixels = Math.Max(6, Math.Min(200, pixels));
            return SizedFont(pixels * 4 + 2, delegate { return new Font("Segoe MDL2 Assets", pixels, FontStyle.Regular, GraphicsUnit.Pixel); });
        }

        // appearance: "system", "light" or "dark". accent: one of Accents.
        public static void Apply(string appearance, string accent)
        {
            Dark = appearance == "dark" || (appearance != "light" && WindowsUsesDark());
            if (Dark)
            {
                Bg = Hex("#111113"); Sidebar = Hex("#0c0c0e"); Muted = Hex("#2e2e33"); Border = Hex("#27272a");
                Grid = Hex("#1c1c1f"); Text = Hex("#fafafa"); TextDim = Hex("#84848d"); Faint = Hex("#3f3f46");
            }
            else
            {
                Bg = Hex("#ffffff"); Sidebar = Hex("#f7f7f8"); Muted = Hex("#ececee"); Border = Hex("#e4e4e7");
                Grid = Hex("#f4f4f5"); Text = Hex("#09090b"); TextDim = Hex("#71717a"); Faint = Hex("#d4d4d8");
            }
            Primary = AccentColor(accent, Dark);
            if (accent == "zinc") PrimaryText = Dark ? Hex("#18181b") : Hex("#fafafa");
            else PrimaryText = accent == "amber" || accent == "green" ? Hex("#111113") : Color.White;
        }

        public static Color AccentColor(string accent, bool dark)
        {
            switch (accent)
            {
                case "violet": return Hex("#8b5cf6");
                case "rose": return Hex("#f43f5e");
                case "amber": return Hex("#f59e0b");
                case "green": return Hex("#22c55e");
                case "zinc": return dark ? Hex("#fafafa") : Hex("#18181b");
                default: return Hex("#3b82f6");
            }
        }

        static bool WindowsUsesDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        static Color Hex(string html) { return ColorTranslator.FromHtml(html); }

        public static int Px(int v) { return (int)Math.Round(v * Scale); }

        // a moved towards b by t (0..1)
        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0 || d > r.Width || d > r.Height) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Color c, Rectangle r, int radius)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, Color c, Rectangle r, int radius)
        {
            using (GraphicsPath p = RoundRect(r, radius))
            using (Pen pen = new Pen(c)) g.DrawPath(pen, p);
        }

        // A bordered, rounded panel in the page colour.
        public static void DrawCard(Graphics g, Rectangle r)
        {
            FillRound(g, Bg, r, Px(8));
            StrokeRound(g, Border, r, Px(8));
        }
    }

    // The fonts and sizes for one screen scaling. The main window uses the one in Theme; small
    // windows that can sit on another screen (tray menu, toasts, the floating countdown) take
    // the one of the screen they are on.
    class Look
    {
        public readonly float Scale;
        public readonly Font Label, Value, Unit, Sub, Title, Body, BodyBold, Soft, Icons;

        static readonly System.Collections.Generic.Dictionary<int, Look> made = new System.Collections.Generic.Dictionary<int, Look>();

        public static Look For(float scale)
        {
            int dpi = Math.Max(72, Math.Min(480, (int)Math.Round(scale * 96)));
            Look look;
            if (!made.TryGetValue(dpi, out look))
            {
                look = new Look(dpi / 96f);
                made[dpi] = look;
            }
            return look;
        }

        // The look for the screen at a point.
        public static Look At(Point p)
        {
            float scale = Native.ScaleAt(p);
            return For(scale > 0 ? scale : Theme.Scale);
        }

        Look(float scale)
        {
            Scale = scale;
            Label = Theme.Make("Geist", "Segoe UI", 9f, scale);
            Value = Theme.Make("Geist SemiBold", "Segoe UI Semibold", 19f, scale);
            Unit = Theme.Make("Geist", "Segoe UI", 9.5f, scale);
            Sub = Theme.Make("Geist", "Segoe UI", 8.5f, scale);
            Title = Theme.Make("Geist SemiBold", "Segoe UI Semibold", 13.5f, scale);
            Body = Theme.Make("Geist Medium", "Segoe UI", 9.75f, scale);   // normal text: medium weight stays readable on low-resolution screens
            Soft = Theme.Make("Geist", "Segoe UI", 9.75f, scale);          // secondary text next to it (usernames, hints)
            BodyBold = Theme.Make("Geist SemiBold", "Segoe UI Semibold", 9.75f, scale);
            Icons = new Font("Segoe MDL2 Assets", 10.5f * 96f / 72f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public int Px(int v) { return (int)Math.Round(v * Scale); }
    }
}
