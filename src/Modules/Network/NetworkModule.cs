// Deck / Network - the lag monitor: pings the router and the internet every second, logs the
// results, shows the current ping in the tray icon and lag spikes on its page.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace Deck
{
    class NetworkModule : IModule
    {
        DeckApp app;
        public NetworkSettings Cfg;
        public Engine Engine;

        IntPtr numberHandle = IntPtr.Zero;
        string iconKey = "";
        DateTime lastNotice = DateTime.MinValue;

        public string Id { get { return "network"; } }
        public string Title { get { return "Réseau"; } }
        public string Glyph { get { return ""; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Cfg = new NetworkSettings(app.Cfg);
            string logs = Path.Combine(app.DataDir, "logs");
            Directory.CreateDirectory(logs);
            Engine = new Engine(Cfg, logs);
            Engine.SampleAdded += UpdateTray;
            Engine.SpikeStarted += OnSpike;
            app.ThemeChanged += RedrawTray;
            Microsoft.Win32.SystemEvents.SessionEnding += OnSessionEnding;
            Engine.Start();
        }

        public void Stop()
        {
            Microsoft.Win32.SystemEvents.SessionEnding -= OnSessionEnding;
            app.ThemeChanged -= RedrawTray;
            if (Engine != null) Engine.Stop();
            ShowDeckIcon();
            app.SetTrayText("Deck");
        }

        void OnSessionEnding(object sender, Microsoft.Win32.SessionEndingEventArgs e) { Engine.Flush(); }

        public Control CreatePage() { return new NetworkPage(this); }

        public void OpenLogFolder()
        {
            try { Process.Start("explorer.exe", "\"" + Engine.Dir + "\""); } catch { }
        }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle("Afficher le ping dans la zone de notification (au lieu de l'icône Deck)", Cfg.TrayNumber, delegate(bool on) { Cfg.TrayNumber = on; RedrawTray(); });
            settings.Toggle("Me prévenir quand un pic de lag commence", Cfg.NotifySpikes, delegate(bool on) { Cfg.NotifySpikes = on; });
            settings.Text("Serveur Internet à pinger", Cfg.Target, Theme.Px(150), delegate(string typed)
            {
                string target = typed.Trim();
                if (target.Length == 0) target = "1.1.1.1";
                Cfg.Target = target;
                return target;
            });
            settings.Number("Pic de lag au-dessus de (ms)", Cfg.SpikeMs, 20, 2000, delegate(int ms) { Cfg.SpikeMs = ms; Engine.Data.Rebuild(ms); RedrawTray(); });
            settings.Number("Avertissement au-dessus de (ms)", Cfg.WarnMs, 5, 1000, delegate(int ms) { Cfg.WarnMs = ms; RedrawTray(); });
            settings.Number("Conserver les journaux (jours)", Cfg.KeepDays, 1, 365, delegate(int days) { Cfg.KeepDays = days; });
            settings.Button("Journaux (un fichier CSV par jour)", "Ouvrir le dossier", OpenLogFolder);
        }

        public void AddTrayItems(TrayMenu menu)
        {
            menu.Label(Title);
            menu.Item("\uE8B7", "Ouvrir le dossier des journaux", OpenLogFolder);
        }

        void OnSpike(SpikeEvent ev)
        {
            if (!Cfg.NotifySpikes || (DateTime.Now - lastNotice).TotalSeconds < 60) return;
            lastNotice = DateTime.Now;
            app.Notify("Pic de lag", "Internet " + PingLook.Ms(Engine.LastI) + "  ·  Routeur " + PingLook.Ms(Engine.LastR), true, delegate { app.ShowWindow(Id); });
        }

        // ---------- tray icon: Deck's own icon, or the current ping as a number ----------

        void RedrawTray()
        {
            iconKey = "";
            UpdateTray();
        }

        void UpdateTray()
        {
            bool number = Cfg.TrayNumber && Engine.HasSample;
            Color colour = PingLook.Of(Engine.LastI, Cfg);
            string key = number ? "n" + Engine.LastI + ":" + colour.ToArgb() : "deck";
            if (key != iconKey)
            {
                iconKey = key;
                if (number) SetNumberIcon(Engine.LastI, colour); else ShowDeckIcon();
            }

            string tip = "Deck";
            if (Engine.HasSample)
            {
                RangeStats st = Engine.Data.Stats(DateTime.Now.Ticks - 600 * TimeSpan.TicksPerSecond);
                tip = "Internet " + PingLook.Ms(Engine.LastI) + "  Routeur " + PingLook.Ms(Engine.LastR) + "\n" + st.Events + (st.Events > 1 ? " pics" : " pic") + " sur les 10 dernières min";
            }
            app.SetTrayText(tip);
        }

        void ShowDeckIcon()
        {
            app.SetTrayIcon(null);
            if (numberHandle != IntPtr.Zero) Native.DestroyIcon(numberHandle);
            numberHandle = IntPtr.Zero;
            iconKey = "deck";
        }

        static Bitmap RenderNumber(int ms, Color c, int n)
        {
            string t = ms < 0 ? "X" : (ms > 999 ? "1k" : ms.ToString());
            float px = t.Length >= 3 ? n * 0.56f : n * 0.80f;
            Bitmap b = new Bitmap(n, n);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush br = new SolidBrush(c))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(t, f, br, new RectangleF(-n, 0, 3 * n, n), sf);
            }
            return b;
        }

        void SetNumberIcon(int ms, Color c)
        {
            using (Bitmap b = RenderNumber(ms, c, SystemInformation.SmallIconSize.Width))
            {
                IntPtr h = b.GetHicon();
                app.SetTrayIcon(Icon.FromHandle(h));
                if (numberHandle != IntPtr.Zero) Native.DestroyIcon(numberHandle);
                numberHandle = h;
            }
        }
    }
}
