// Deck / Timers - reminders: "every hour", "36 minutes after I harvested". When one runs out
// Deck shows a notification and plays a sound, and can post to a Discord channel.
//
// A timer either starts again by itself (Repeat), or waits at "Ready" until it is restarted,
// which is what a game timer needs: the next hour only starts once you have collected.
//
// The time a timer next runs out is saved, so restarting Deck or the PC does not reset it. One
// that ran out while Deck was not running goes off once when Deck starts.
//
// Everything here is Deck's own: a clock, ordinary windows and shortcuts registered with
// Windows. Nothing looks at, or sends anything to, a game.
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
    //
    // Chemical lab (the "hard drugs" chain: reagents > reactor > freezer > crystals):
    // Chemical Reactor: its cycles are in the game's data. Tier I runs 4 cycles of 900 s (60 min
    // for a full run), tier II 6 of 530 s (53 min), tier III 8 of 337 s (45 min). The reactor's
    // own upgrades change the quality of what comes out, not the time.
    // Industrial Freezer: the game shows no timer; players measure about 30 minutes a load (its
    // tick is 360 s). The Improved Evaporator and the Quality Refrigerant freeze 11.7% and 13%
    // faster. A bigger freezer holds more, it is not faster.
    // A Laboratory building of the map next to the base makes reactor and freezer 20% faster:
    // the game's data gives the reactors 48, 42 and 36 minutes there, so that bonus comes off
    // the time.
    // How the freezer's own two bonuses work is not published, and the sites that give times
    // disagree: taken off the time, both together give 22 min 35 s; read as speed, 24 min 3 s.
    // With one of them alone the two readings round to the same minute. The longer reading is
    // used, and every time is rounded up, so that a reminder never comes before the freezer is
    // done. Checked again on several sites on 7 Dec 2026.
    static class RobRun
    {
        public const int TaxMinutes = 60;
        public const int GrowBaseMinutes = 60;
        public static readonly string[] GrowMods = { "Ventilateur", "Pompe à eau", "Lampe UV" };   // Fan, Water Pump, UV Lamp
        public static readonly int[] GrowPercent = { 12, 14, 24 };

        // The name of modification i (an index into GrowMods) in the interface language.
        public static string GrowModName(int i)
        {
            if (i == 0) return L.T("Ventilateur");
            if (i == 1) return L.T("Pompe à eau");
            return L.T("Lampe UV");
        }

        // ---------- the choices of each ready-made timer ----------
        // A timer's Mods is one bit per choice shown in its dialog, in the order of Options.

        static readonly int[] ReactorSeconds = { 4 * 900, 6 * 530, 8 * 337 };   // a full run, tier I to III
        const int FreezerBaseMinutes = 30;
        static readonly int[] FreezerPerMille = { 117, 130, 200 };              // evaporator, refrigerant, laboratory next door

        // The buttons for a kind of timer, or none.
        public static string[] Options(string kind)
        {
            if (kind == Reminder.Grow) return new string[] { GrowModName(0) + "  -12%", GrowModName(1) + "  -14%", GrowModName(2) + "  -24%" };
            if (kind == Reminder.Reactor) return new string[] { L.T("Réacteur I"), L.T("Réacteur II"), L.T("Réacteur III"), L.T("Laboratoire voisin") + "  -20%" };
            if (kind == Reminder.Freezer) return new string[] { L.T("Évaporateur") + "  -11,7%", L.T("Réfrigérant") + "  -13%", L.T("Laboratoire voisin") + "  -20%" };
            return new string[0];
        }

        // How many of the first buttons are an either-or choice (the reactor's tier).
        public static int EitherOr(string kind) { return kind == Reminder.Reactor ? 3 : 0; }

        // The choices a new timer of this kind starts with.
        public static int DefaultMods(string kind) { return kind == Reminder.Reactor ? 1 : 0; }

        // The length of a ready-made timer for the choices in mods.
        public static int Minutes(string kind, int mods)
        {
            if (kind == Reminder.Tax) return TaxMinutes;
            if (kind == Reminder.Grow) return GrowMinutes(mods);
            if (kind == Reminder.Reactor)
            {
                int tier = (mods & 4) != 0 ? 2 : (mods & 2) != 0 ? 1 : 0;
                double seconds = ReactorSeconds[tier] * ((mods & 8) != 0 ? 0.8 : 1.0);
                return (int)Math.Ceiling(seconds / 60.0 - 1e-9);
            }
            if (kind == Reminder.Freezer)
            {
                // Evaporator and refrigerant as speed (the longer of the two readings), the
                // neighbouring Laboratory off the time, as for the reactors.
                int faster = 0;
                for (int i = 0; i < 2; i++)
                {
                    if ((mods & (1 << i)) != 0) faster += FreezerPerMille[i];
                }
                double minutes = FreezerBaseMinutes * 1000.0 / (1000 + faster) * ((mods & 4) != 0 ? (1000 - FreezerPerMille[2]) / 1000.0 : 1.0);
                return (int)Math.Ceiling(minutes - 1e-9);
            }
            return 60;
        }

        public static string DefaultName(string kind)
        {
            if (kind == Reminder.Tax) return L.T("Minuteur taxe");
            if (kind == Reminder.Grow) return L.T("Minuteur drogue");
            if (kind == Reminder.Reactor) return L.T("Minuteur réacteur");
            if (kind == Reminder.Freezer) return L.T("Minuteur congélateur");
            return "";
        }

        // The heading above a kind's buttons.
        public static string OptionsCaption(string kind)
        {
            if (kind == Reminder.Grow) return L.T("Modifications de la table de culture");
            if (kind == Reminder.Reactor) return L.T("Réacteur chimique");
            return L.T("Améliorations du congélateur");
        }

        // The heading above the length, which follows the buttons.
        public static string LengthCaption(string kind)
        {
            if (kind == Reminder.Grow) return L.T("Temps de pousse, selon les modifications");
            if (kind == Reminder.Reactor) return L.T("Durée d'un cycle complet, selon les choix");
            if (kind == Reminder.Freezer) return L.T("Temps de congélation, selon les choix");
            if (kind == Reminder.Tax) return L.T("Durée fixée par le jeu");
            return L.T("Durée");
        }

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
        public const string Custom = "", Tax = "tax", Grow = "grow", Reactor = "reactor", Freezer = "freezer";

        public string Name = "";
        public string Kind = Custom;   // which ready-made timer it came from, if any
        public int Mods;               // the choices ticked for a ready-made timer, one bit each (see RobRun.Options)
        public int Minutes = 60;       // how long one round takes
        public bool Repeat = true;     // start again by itself, or wait at Ready
        public string Hotkey = "";     // key combination that restarts it ("Ctrl+Alt+T"), or "" for none
        public int Count = 1;          // how many of the same thing this one timer stands for (three grow tables: 3)
        public bool On;
        public bool Ready;             // ran out and is waiting to be restarted (only when Repeat is off)
        public DateTime Next;          // when the running round ends

        // What it is about, as a coloured symbol on its notification, its card and the countdown.
        public Badge Badge
        {
            get
            {
                return Kind == Tax ? Badge.Money : Kind == Grow ? Badge.Plant : Kind == Reactor ? Badge.Reactor : Kind == Freezer ? Badge.Freezer : Badge.Clock;
            }
        }

        // The name as it is shown: "Minuteur drogue ×3" when it stands for several.
        public string Label { get { return Count > 1 ? Name + " \u00d7" + Count : Name; } }

        // "45 min", "1 h", "1 h 30 min"
        public string Length() { return LengthText(Minutes); }

        public static string LengthText(int minutes)
        {
            int h = minutes / 60, m = minutes % 60;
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

    class TimersModule : IModule, INeedsAttention
    {
        public const int MaxMinutes = 7 * 24 * 60;
        public const int MaxCount = 99;

        const string KeyPrefix = "timers:";   // what every timer shortcut's id starts with
        static readonly string[] NoLabels = new string[0];
        static readonly Action[] NoActions = new Action[0];

        DeckApp app;
        readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
        int savedCount;
        TimerWidget widget;
        bool asking;   // a message about a setting is on screen (see Refuse)
        bool refused;  // a typed setting was just turned down (see TestDiscord)

        public readonly List<Reminder> Items = new List<Reminder>();

        // Raised when a timer was added, changed, removed or ran out, or the floating countdown
        // was switched on or off.
        public event Action Changed;

        // A dot next to "Minuteurs" in the sidebar while a timer waits to be started again.
        public bool NeedsAttention
        {
            get
            {
                foreach (Reminder r in Items) if (r.On && r.Ready) return true;
                return false;
            }
        }

        public TimersModule()
        {
            clock.Interval = 1000;
            clock.Tick += delegate { try { Check(); } catch (Exception ex) { Log.Error("timers", ex); } };
        }

        public string Id { get { return "timers"; } }
        public string Title { get { return L.T("Minuteurs"); } }
        public string Glyph { get { return "\uE823"; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Load();
            RegisterHotkeys();
            app.ThemeChanged += RecolourWidget;
            clock.Start();
            UpdateWidget();
        }

        public void Stop()
        {
            clock.Stop();
            app.ThemeChanged -= RecolourWidget;
            app.Hotkeys.ClearAll(KeyPrefix);
            if (widget != null)
            {
                widget.Close();
                widget.Dispose();
                widget = null;
            }
        }

        public Control CreatePage() { return new TimersPage(this, app); }

        // ---------- settings ("timers." keys) ----------

        public bool PlaySound { get { return app.Cfg.GetBool("timers.Sound", true); } set { app.Cfg.Set("timers.Sound", value); } }

        // Deck's own notification card with buttons, or the Windows tray notification.
        public bool UseToast { get { return app.Cfg.GetBool("timers.Toast", true); } set { app.Cfg.Set("timers.Toast", value); } }
        // How long Deck's notification stays before it goes away by itself.
        public int ToastSeconds { get { return app.Cfg.GetInt("timers.ToastSeconds", 10, 3, 120); } set { app.Cfg.Set("timers.ToastSeconds", value); } }

        // What the "+N min" button on the card adds.
        public int SnoozeMinutes { get { return app.Cfg.GetInt("timers.Snooze", 5, 1, 120); } set { app.Cfg.Set("timers.Snooze", value); } }

        // The Discord webhook reminders are also posted to ("" = none), and the Discord user to mention.
        public string Webhook { get { return app.Cfg.Get("timers.Webhook", ""); } set { app.Cfg.Set("timers.Webhook", value); } }
        public string DiscordId { get { return app.Cfg.Get("timers.DiscordId", ""); } set { app.Cfg.Set("timers.DiscordId", value); } }

        // The floating countdown. It only shows while a timer is on.
        // The Timers page as large cards instead of a list.
        public bool BigView { get { return app.Cfg.GetBool("timers.BigView", true); } set { app.Cfg.Set("timers.BigView", value); } }

        public bool WidgetOn
        {
            get { return app.Cfg.GetBool("timers.Widget", false); }
            set
            {
                app.Cfg.Set("timers.Widget", value);
                UpdateWidget();
                if (Changed != null) Changed();
            }
        }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle(L.T("Jouer un son quand un minuteur arrive à zéro"), PlaySound, delegate(bool on) { PlaySound = on; });
            settings.Toggle(L.T("Notification Deck avec boutons (sinon celle de Windows)"), UseToast, delegate(bool on) { UseToast = on; });
            settings.Number(L.T("La notification Deck reste affichée (secondes)"), ToastSeconds, 3, 120, delegate(int seconds) { ToastSeconds = seconds; });
            settings.Number(L.T("Bouton « plus tard » : report de (minutes)"), SnoozeMinutes, 1, 120, delegate(int minutes) { SnoozeMinutes = minutes; });
            settings.Toggle(L.T("Compte à rebours flottant, toujours visible"), WidgetOn, delegate(bool on) { WidgetOn = on; });
            settings.Note(L.T("Visible quand un minuteur tourne. Glisser : déplacer. Double-clic : relancer. Clic droit : masquer."));
            settings.Text(L.T("Webhook Discord (vide = désactivé)"), Webhook, Theme.Px(260), delegate(string typed)
            {
                string url = typed.Trim();
                if (url.Length == 0) { Webhook = ""; return ""; }
                string problem = Pusher.Check(url);
                if (problem != null) return Refuse(L.T("Webhook Discord"), problem, Webhook);
                Webhook = url;
                return url;
            });
            settings.Text(L.T("Ton identifiant Discord, pour être mentionné"), DiscordId, Theme.Px(190), delegate(string typed)
            {
                string id = typed.Trim();
                if (id.Length == 0) { DiscordId = ""; return ""; }
                if (!Pusher.IsUserId(id)) return Refuse(L.T("Identifiant Discord"), L.T("Un identifiant Discord est un long nombre. Dans Discord : Paramètres > Avancés > Mode développeur, puis clic droit sur ton nom > Copier l'identifiant."), DiscordId);
                DiscordId = id;
                return id;
            });
            settings.Button(L.T("Envoyer un message de test sur Discord"), L.T("Tester"), TestDiscord);
        }

        // Says why a typed setting was not accepted and returns the value to put back. The text
        // box loses the focus to the message, which asks for the same check again: that second
        // call only puts the old value back.
        string Refuse(string title, string problem, string keep)
        {
            refused = true;
            if (asking) return keep;
            asking = true;
            try { Dialogs.Info(app.Window, title, problem); }
            finally { asking = false; }
            return keep;
        }

        void TestDiscord()
        {
            // A text box applies what was typed when it loses the focus; the button doesn't take
            // it, so the focus is moved off the box first.
            refused = false;
            try { app.Window.ActiveControl = null; } catch { }
            if (refused) return;   // what was typed was just turned down: nothing to test yet
            string url = Webhook;
            if (url.Length == 0)
            {
                Dialogs.Info(app.Window, L.T("Test Discord"), L.T("Renseigne d'abord l'adresse du webhook."));
                return;
            }
            Pusher.Send(url, DiscordId, L.T("Test de Deck"), L.T("Si tu lis ceci, les rappels arriveront ici."), delegate(string problem)
            {
                // Called on a background thread.
                try
                {
                    app.Window.BeginInvoke((MethodInvoker)delegate
                    {
                        Dialogs.Info(app.Window, L.T("Test Discord"), problem == null ? L.T("Message envoyé. Regarde le salon Discord.") : L.T("L'envoi a échoué : ") + problem);
                    });
                }
                catch { }
            });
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
                string detail = r.Ready ? L.T("prêt, clic pour relancer") : L.T("reste ") + r.Left(now) + L.T(", clic pour relancer");
                menu.DotItem(r.Ready ? Theme.Yellow : Theme.Green, r.Label, detail, true, delegate { Restart(timer); });
            }
            if (any) menu.Item("\uE718", WidgetOn ? L.T("Masquer le compte à rebours flottant") : L.T("Afficher le compte à rebours flottant"), delegate { WidgetOn = !WidgetOn; });
        }

        // ---------- changing timers ----------

        // Adds a timer and starts it.
        public Reminder Add(string name, int minutes, string kind, int mods, bool repeat) { return Add(name, minutes, kind, mods, repeat, ""); }

        public Reminder Add(string name, int minutes, string kind, int mods, bool repeat, string hotkey) { return Add(name, minutes, kind, mods, repeat, hotkey, 1); }

        public Reminder Add(string name, int minutes, string kind, int mods, bool repeat, string hotkey, int count)
        {
            Reminder r = new Reminder();
            r.Name = name; r.Minutes = minutes; r.Kind = kind; r.Mods = mods; r.Repeat = repeat; r.Hotkey = hotkey ?? "";
            r.Count = Math.Max(1, Math.Min(MaxCount, count));
            Items.Add(r);
            r.On = true;
            r.Ready = false;
            r.Next = DateTime.Now.AddMinutes(r.Minutes);
            Commit(true);
            return r;
        }

        // A different length starts the round over.
        public void Update(Reminder r, string name, int minutes, int mods, bool repeat, string hotkey, int count)
        {
            r.Name = name; r.Mods = mods; r.Repeat = repeat; r.Hotkey = hotkey ?? "";
            r.Count = Math.Max(1, Math.Min(MaxCount, count));
            if (minutes != r.Minutes)
            {
                r.Minutes = minutes;
                if (r.On)
                {
                    r.Ready = false;
                    r.Next = DateTime.Now.AddMinutes(r.Minutes);
                }
            }
            Commit(true);
        }

        public void Remove(Reminder r)
        {
            Items.Remove(r);
            Commit(true);
        }

        public void SetOn(Reminder r, bool on)
        {
            if (on) { Restart(r); return; }
            r.On = false;
            r.Ready = false;
            Commit(false);
        }

        // Switches every timer off, as after a server wipe. Returns how many were running.
        public int StopAll()
        {
            if (app == null) return 0;
            int stopped = 0;
            foreach (Reminder r in Items)
            {
                if (r.On) stopped++;
                r.On = false;
                r.Ready = false;
            }
            if (stopped > 0) Commit(false);
            return stopped;
        }

        // Starts a full round from now (and switches the timer on).
        public void Restart(Reminder r)
        {
            r.On = true;
            r.Ready = false;
            r.Next = DateTime.Now.AddMinutes(r.Minutes);
            Commit(false);
        }

        // "Later": the timer comes back in a few minutes instead of waiting at Ready.
        public void Snooze(Reminder r, int minutes)
        {
            r.On = true;
            r.Ready = false;
            r.Next = DateTime.Now.AddMinutes(Math.Max(1, minutes));
            Commit(false);
        }

        // keys: the list or a shortcut changed, so the shortcuts are registered again.
        void Commit(bool keys)
        {
            Save();
            if (keys) RegisterHotkeys();
            UpdateWidget();
            if (app.Window != null) app.Window.AttentionChanged();
            if (Changed != null) Changed();
        }

        // ---------- shortcuts ----------

        // The id a timer's shortcut is registered under: its place in the list.
        public static string HotkeyId(int index) { return KeyPrefix + index; }

        void RegisterHotkeys()
        {
            app.Hotkeys.ClearAll(KeyPrefix);
            for (int i = 0; i < Items.Count; i++)
            {
                Reminder timer = Items[i];
                if (timer.Hotkey.Length == 0) continue;
                // Refused when another program took the combination since it was chosen.
                if (!app.Hotkeys.Set(HotkeyId(i), timer.Hotkey, delegate { RestartByKey(timer); })) Log.Note("timers: the shortcut " + timer.Hotkey + " is in use by another program");
            }
        }

        // The shortcut was pressed, probably with another window in front: restart and say so.
        void RestartByKey(Reminder timer)
        {
            if (!Items.Contains(timer)) return;
            Restart(timer);
            if (UseToast) app.ShowToast(timer.Badge, timer.Label, L.T("Relancé : ") + timer.Length() + ".", 3, NoLabels, NoActions, null);
        }

        // ---------- floating countdown ----------

        void UpdateWidget()
        {
            if (app == null) return;
            bool any = false;
            foreach (Reminder r in Items) if (r.On) any = true;
            if (!WidgetOn || !any)
            {
                if (widget != null) widget.Hide();
                return;
            }
            if (widget == null || widget.IsDisposed)
            {
                widget = new TimerWidget(this, app, null);
                widget.Place();
            }
            widget.Fit();
            if (!widget.Visible) widget.Show();
        }

        void RecolourWidget()
        {
            if (widget != null && !widget.IsDisposed) widget.Recolour();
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
                string push;
                if (r.Repeat)
                {
                    r.Next = now.AddMinutes(r.Minutes);   // counted from now, so a long sleep doesn't cause a burst
                    string text = L.T("C'est l'heure. Prochain rappel à ") + r.Next.ToString("HH:mm") + ".";
                    Action open = delegate { app.ShowWindow(Id); };
                    if (UseToast) app.ShowToast(r.Badge, r.Label, text, ToastSeconds, NoLabels, NoActions, open);
                    else app.Notify(r.Label, text, false, open);
                    push = L.T("C'est l'heure.");
                }
                else
                {
                    r.Ready = true;
                    if (UseToast)
                    {
                        int later = SnoozeMinutes;
                        // The timer may have been removed by the time a button is pressed.
                        app.ShowToast(r.Badge, r.Label, L.T("Prêt. Relance-le une fois que c'est fait (") + r.Length() + ").", ToastSeconds,
                            new string[] { L.T("Relancer"), "+" + later + " min" },
                            new Action[] { delegate { if (Items.Contains(timer)) Restart(timer); }, delegate { if (Items.Contains(timer)) Snooze(timer, later); } },
                            delegate { app.ShowWindow(Id); });
                    }
                    else app.Notify(r.Label, L.T("Prêt. Clique ici une fois que c'est fait pour relancer (") + r.Length() + ").", false, delegate { Restart(timer); });
                    push = L.T("Prêt.");
                }
                string url = Webhook;
                if (url.Length > 0) Pusher.Send(url, DiscordId, r.Label, push, null);
                fired = true;
            }
            if (!fired) return;
            if (PlaySound) Chime();
            Commit(false);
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
        // "timers.Count", per timer "timers.<n>" = minutes|on|next|kind|mods|repeat|ready|name,
        // and "timers.Key.<n>" = its shortcut when it has one.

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
                string key = app.Cfg.Get("timers.Key." + i, "");
                uint keyMods, keyCode;
                r.Hotkey = Hotkeys.Parse(key, out keyMods, out keyCode) ? key : "";
                r.Count = app.Cfg.GetInt("timers.N." + i, 1, 1, MaxCount);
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
                if (r.Hotkey.Length > 0) app.Cfg.Set("timers.Key." + i, r.Hotkey); else app.Cfg.Remove("timers.Key." + i);
                if (r.Count > 1) app.Cfg.Set("timers.N." + i, r.Count); else app.Cfg.Remove("timers.N." + i);
            }
            for (int i = Items.Count; i < savedCount; i++)
            {
                app.Cfg.Remove("timers." + i);
                app.Cfg.Remove("timers.Key." + i);
                app.Cfg.Remove("timers.N." + i);
            }
            savedCount = Items.Count;
            app.Cfg.Set("timers.Count", savedCount);
        }
    }
}
