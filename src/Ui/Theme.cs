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
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
            LoadGeist();
            Label = Make("Geist", "Segoe UI", 9f);
            Value = Make("Geist SemiBold", "Segoe UI Semibold", 19f);
            Unit = Make("Geist", "Segoe UI", 9.5f);
            Sub = Make("Geist", "Segoe UI", 8.5f);
            Title = Make("Geist SemiBold", "Segoe UI Semibold", 13.5f);
            Body = Make("Geist Medium", "Segoe UI", 9.75f);   // normal text: medium weight stays readable on low-resolution screens
            Soft = Make("Geist", "Segoe UI", 9.75f);          // secondary text next to it (usernames, hints)
            BodyBold = Make("Geist SemiBold", "Segoe UI Semibold", 9.75f);
            Icons = new Font("Segoe MDL2 Assets", 10.5f);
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

        static Font Make(string family, string fallback, float size)
        {
            if (geist != null)
            {
                foreach (FontFamily f in geist.Families)
                {
                    if (f.Name == family) return new Font(f, size);
                }
            }
            return new Font(fallback, size);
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
}
