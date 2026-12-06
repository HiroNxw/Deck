// Deck / Timers - reminders: "every hour", "36 minutes after I harvested". When one runs out
// Deck shows a Windows notification and plays a sound.
//
// A timer either starts again by itself (Repeat), or waits at "Ready" until it is restarted,
// which is what a game timer needs: the next hour only starts once you have collected.
//
// The time a timer next runs out is saved, so restarting Deck or the PC does not reset it. One
// that ran out while Deck was not running goes off once when Deck starts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Media;
using System.Windows.Forms;

namespace Deck
{
    // Production times of the game ROB RUN, for the ready-made timers.
    //
    // Settlement tax: about 60 minutes between batches. The game shows no timer; this is what
    // players measured (59 minutes in one guide).
    // Grow table: 60 minutes with no modifications (a 36 s tick, 100 ticks to mature). The Fan,
    // Water Pump and UV Lamp add 12%, 14% and 24% speed, and the bonuses add up:
    // time = 60 min x (1 - sum). Two fan sites report checking that in game; one guide instead
    // gives about 40 minutes with all three. The minutes stay editable on every timer.
    // Looked up 6 Dec 2026.
    static class RobRun
    {
        public const int TaxMinutes = 60;
        public const int GrowBaseMinutes = 60;
        public static readonly string[] GrowMods = { "Ventilateur", "Pompe à eau", "Lampe UV" };   // Fan, Water Pump, UV Lamp
        public static readonly int[] GrowPercent = { 12, 14, 24 };

        // Grow time for the modifications in mods (bit 0 = Fan, 1 = Water Pump, 2 = UV Lamp),
        // rounded up to a whole minute so the reminder never comes early.
        public static int GrowMinutes(int mods)
        {
            int percent = 0;
            for (int i = 0; i < GrowPercent.Length; i++)
            {
                if ((mods & (1 << i)) != 0) percent += GrowPercent[i];
            }
            return (int)Math.Ceiling(GrowBaseMinutes * (100 - percent) / 100.0);
        }
    }

    class Reminder
    {
        public const string Custom = "", Tax = "tax", Grow = "grow";

        public string Name = "";
        public string Kind = Custom;   // which ready-made timer it came from, if any
        public int Mods;               // Grow only: the table modifications ticked (see RobRun.GrowMinutes)
        public int Minutes = 60;       // how long one round takes
        public bool Repeat = true;     // start again by itself, or wait at Ready
        public bool On;
        public bool Ready;             // ran out and is waiting to be restarted (only when Repeat is off)
        public DateTime Next;          // when the running round ends

        // "45 min", "1 h", "1 h 30 min"
        public string Length()
        {
            int h = Minutes / 60, m = Minutes % 60;
            return (h > 0 ? h + " h" : "") + (h > 0 && m > 0 ? " " : "") + (m > 0 ? m + " min" : "");
        }

        // Time left as "42:10" or "1:05:20".
        public string Left(DateTime now)
        {
            TimeSpan t = Next > now ? Next - now : TimeSpan.Zero;
            int total = (int)Math.Ceiling(t.TotalSeconds);
            int h = total / 3600, m = total % 3600 / 60, s = total % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
        }
    }

    class TimersModule : IModule
    {
        public const int MaxMinutes = 7 * 24 * 60;

        DeckApp app;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        int savedCount;

        public readonly List<Reminder> Items = new List<Reminder>();

        // Raised when a timer was added, changed, removed or ran out.
        public event Action Changed;

        public TimersModule()
        {
            clock.Interval = 1000;
            clock.Tick += delegate { try { Check(); } catch (Exception ex) { Log.Error("timers", ex); } };
        }

        public string Id { get { return "timers"; } }
        public string Title { get { return "Minuteurs"; } }
        public string Glyph { get { return ""; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Load();
            clock.Start();
        }

        public void Stop() { clock.Stop(); }

        public Control CreatePage() { return new TimersPage(this, app); }

        public bool PlaySound { get { return app.Cfg.GetBool("timers.Sound", true); } set { app.Cfg.Set("timers.Sound", value); } }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle("Jouer un son quand un minuteur arrive à zéro", PlaySound, delegate(bool on) { PlaySound = on; });
        }

        // The timers that are running or ready. Clicking one starts it over.
        public void AddTrayItems(TrayMenu menu)
        {
            DateTime now = DateTime.Now;
            bool any = false;
            foreach (Reminder r in Items)
            {
                if (!r.On) continue;
                if (!any) menu.Label(Title);
                any = true;
                Reminder timer = r;
                menu.DotItem(r.Ready ? Theme.Yellow : Theme.Green, r.Name, (r.Ready ? "prêt" : "reste " + r.Left(now)) + ", clic pour relancer", true, delegate { Restart(timer); });
            }
        }

        // ---------- changing timers ----------

        // Adds a timer and starts it.
        public Reminder Add(string name, int minutes, string kind, int mods, bool repeat)
        {
            Reminder r = new Reminder();
            r.Name = name; r.Minutes = minutes; r.Kind = kind; r.Mods = mods; r.Repeat = repeat;
            Items.Add(r);
            Restart(r);
            return r;
        }

        // A different length starts the round over.
        public void Update(Reminder r, string name, int minutes, int mods, bool repeat)
        {
            r.Name = name; r.Mods = mods; r.Repeat = repeat;
            if (minutes != r.Minutes)
            {
                r.Minutes = minutes;
                if (r.On) { Restart(r); return; }
            }
            Commit();
        }

        public void Remove(Reminder r)
        {
            Items.Remove(r);
            Commit();
        }

        public void SetOn(Reminder r, bool on)
        {
            if (on) { Restart(r); return; }
            r.On = false;
            r.Ready = false;
            Commit();
        }

        // Starts a full round from now (and switches the timer on).
        public void Restart(Reminder r)
        {
            r.On = true;
            r.Ready = false;
            r.Next = DateTime.Now.AddMinutes(r.Minutes);
            Commit();
        }

        void Commit()
        {
            Save();
            if (Changed != null) Changed();
        }

        // ---------- running ----------

        void Check()
        {
            DateTime now = DateTime.Now;
            bool fired = false;
            foreach (Reminder r in Items)
            {
                if (!r.On || r.Ready || now < r.Next) continue;
                Reminder timer = r;
                if (r.Repeat)
                {
                    r.Next = now.AddMinutes(r.Minutes);   // counted from now, so a long sleep doesn't cause a burst
                    app.Notify(r.Name, "C'est l'heure. Prochain rappel à " + r.Next.ToString("HH:mm") + ".", false, delegate { app.ShowWindow(Id); });
                }
                else
                {
                    r.Ready = true;
                    app.Notify(r.Name, "Prêt. Clique ici une fois que c'est fait pour relancer (" + r.Length() + ").", false, delegate { Restart(timer); });
                }
                fired = true;
            }
            if (!fired) return;
            if (PlaySound) Chime();
            Commit();
        }

        // Windows' own calendar chime. Played by Deck itself, because Windows mutes notifications
        // (and their sound) while a full-screen game is running.
        static void Chime()
        {
            try
            {
                string wav = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Windows Notify Calendar.wav");
                if (System.IO.File.Exists(wav))
                {
                    using (SoundPlayer player = new SoundPlayer(wav)) player.Play();
                }
                else SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        // ---------- storage ----------
        // "timers.Count", and per timer "timers.<n>" = minutes|on|next|kind|mods|repeat|ready|name

        void Load()
        {
            Items.Clear();
            savedCount = app.Cfg.GetInt("timers.Count", 0, 0, 100);
            for (int i = 0; i < savedCount; i++)
            {
                string[] p = app.Cfg.Get("timers." + i, "").Split(new char[] { '|' }, 8);
                int minutes, mods;
                long next;
                if (p.Length < 8 || !int.TryParse(p[0], out minutes) || !long.TryParse(p[2], out next) || !int.TryParse(p[4], out mods)) continue;
                Reminder r = new Reminder();
                r.Minutes = Math.Max(1, Math.Min(MaxMinutes, minutes));
                r.On = p[1] == "1";
                try { r.Next = new DateTime(next); } catch { r.Next = DateTime.Now; }
                r.Kind = p[3];
                r.Mods = mods;
                r.Repeat = p[5] == "1";
                r.Ready = p[6] == "1";
                r.Name = p[7];
                Items.Add(r);
            }
        }

        void Save()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            for (int i = 0; i < Items.Count; i++)
            {
                Reminder r = Items[i];
                app.Cfg.Set("timers." + i, string.Join("|", new string[] {
                    r.Minutes.ToString(inv), r.On ? "1" : "0", r.Next.Ticks.ToString(inv), r.Kind, r.Mods.ToString(inv),
                    r.Repeat ? "1" : "0", r.Ready ? "1" : "0", r.Name }));
            }
            for (int i = Items.Count; i < savedCount; i++) app.Cfg.Remove("timers." + i);
            savedCount = Items.Count;
            app.Cfg.Set("timers.Count", savedCount);
        }
    }
}
