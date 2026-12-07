// Deck / Audio - choose which speakers, headset or microphone Windows uses, from the page, the
// tray menu, or a keyboard shortcut that goes to the next output.
//
// This is the core of what SoundSwitch does (github.com/Belphemur/SoundSwitch), through the same
// Windows interface. SoundSwitch is the fuller tool: profiles, rules per application, a shortcut
// per device. Nothing here was copied from it.
//
// Changing the default device is an ordinary Windows setting, the one in Settings > Sound. The
// module reads no other program and does nothing while its page is closed.
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Deck
{
    class AudioModule : IModule
    {
        const string HotkeyId = "audio:cycle";
        const int MaxSkipped = 64;

        DeckApp app;
        internal DeckApp App { get { return app; } }
        readonly HashSet<string> skipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // outputs left out of the shortcut's cycle
        int savedSkipped;
        string lastProblem = "";

        // What the page shows under the lists after a change that failed.
        public string Status = "";

        // Raised after the default device or the cycle changed.
        public event Action Changed;

        public string Id { get { return "audio"; } }
        public string Title { get { return L.T("Audio"); } }
        public string Glyph { get { return "\uE767"; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            LoadSkipped();
            RegisterHotkey();
        }

        public void Stop() { app.Hotkeys.Clear(HotkeyId); }

        public Control CreatePage() { return new AudioPage(this); }

        // ---------- settings ("audio." keys) ----------

        // Also make the chosen device the one used for calls.
        public bool Communications { get { return app.Cfg.GetBool("audio.Communications", true); } set { app.Cfg.Set("audio.Communications", value); } }

        // The shortcut that goes to the next output, "" for none.
        public string Hotkey { get { return app.Cfg.Get("audio.Key", ""); } set { app.Cfg.Set("audio.Key", value); } }

        public void AddSettings(SettingsBuilder settings)
        {
            settings.Section(Title);
            settings.Toggle(L.T("Changer aussi le périphérique de communication (appels vocaux)"), Communications, delegate(bool on) { Communications = on; });
            settings.Hotkey(L.T("Raccourci pour passer à la sortie suivante"), Hotkey, delegate(string combo)
            {
                if (combo.Length > 0 && !app.Hotkeys.IsFree(combo, HotkeyId))
                {
                    Dialogs.Info(app.Window, L.T("Raccourci indisponible"), L.T("Cette combinaison est déjà utilisée par Deck ou par un autre programme."));
                    return Hotkey;
                }
                Hotkey = combo;
                RegisterHotkey();
                return combo;
            });
            settings.Note(L.T("Le raccourci fait défiler les sorties dont l'interrupteur est activé sur la page Audio."));
        }

        void RegisterHotkey()
        {
            if (!app.Hotkeys.Set(HotkeyId, Hotkey, Next)) Log.Note("audio: the shortcut " + Hotkey + " is taken by another program");
        }

        // The outputs: clicking one makes it the default. The green dot is the current default.
        public void AddTrayItems(TrayMenu menu)
        {
            string problem;
            List<AudioDevice> outputs = Devices(AudioApi.Render, out problem);
            if (outputs.Count == 0) return;
            menu.Label(Title);
            foreach (AudioDevice d in outputs)
            {
                AudioDevice device = d;
                menu.DotItem(d.Default ? Theme.Green : Theme.Faint, d.Name, "", true, delegate { MakeDefault(device); });
            }
        }

        // ---------- devices ----------

        // The active devices of one kind (AudioApi.Render or Capture). Never throws: when Windows
        // can't be asked, the list is empty and problem says why (otherwise it is null).
        public List<AudioDevice> Devices(int flow, out string problem)
        {
            problem = null;
            try
            {
                List<AudioDevice> list = AudioApi.List(flow);
                lastProblem = "";
                return list;
            }
            catch (Exception ex)
            {
                problem = ex.Message;
                if (problem != lastProblem) Log.Error("audio list", ex);   // once, not at every refresh
                lastProblem = problem;
                return new List<AudioDevice>();
            }
        }

        // Makes a device the default. False when Windows refused (the reason is in Status).
        public bool MakeDefault(AudioDevice device)
        {
            bool ok = false;
            try
            {
                int result = AudioApi.SetDefault(device.Id, Communications);
                ok = result == 0;
                // 0x80070490: Windows no longer knows the device (unplugged since the list was read).
                if (ok) Status = "";
                else if (result == unchecked((int)0x80070490)) Status = L.T("Ce périphérique n'est plus disponible.");
                else Status = L.T("Windows a refusé le changement (erreur ") + "0x" + result.ToString("X8") + ").";
            }
            catch (Exception ex)
            {
                Log.Error("audio set default", ex);
                Status = L.T("Windows a refusé le changement (erreur ") + ex.Message + ").";
            }
            if (Changed != null) Changed();
            return ok;
        }

        // ---------- the shortcut's cycle ----------

        public bool InCycle(string id) { return !skipped.Contains(id); }

        public void SetInCycle(string id, bool on)
        {
            bool changed = on ? skipped.Remove(id) : (skipped.Count < MaxSkipped && skipped.Add(id));
            if (!changed) return;
            SaveSkipped();
            if (Changed != null) Changed();
        }

        // The shortcut: the output after the current one, among those in the cycle.
        void Next()
        {
            string problem;
            List<AudioDevice> cycle = new List<AudioDevice>();
            int current = -1;
            foreach (AudioDevice d in Devices(AudioApi.Render, out problem))
            {
                if (!InCycle(d.Id)) continue;
                if (d.Default) current = cycle.Count;
                cycle.Add(d);
            }
            if (cycle.Count == 0)
            {
                Tell(problem != null ? L.T("Impossible de lire les périphériques audio\u00a0: ") + problem : L.T("Aucun périphérique dans le cycle. Active l'interrupteur d'au moins une sortie sur la page Audio."));
                return;
            }
            if (cycle.Count == 1 && current == 0)
            {
                Tell(L.T("Une seule sortie dans le cycle\u00a0: ") + cycle[0].Name);
                return;
            }
            // When the current default is not in the cycle, start at the first one.
            AudioDevice next = cycle[(current + 1) % cycle.Count];
            Tell(MakeDefault(next) ? next.Name : Status);
        }

        void Tell(string text)
        {
            app.ShowToast(Badge.Sound, L.T("Sortie audio"), text, 3, new string[0], new Action[0], null);
        }

        // "audio.Skip.Count" and "audio.Skip.<n>": the ids of the outputs left out of the cycle.
        void LoadSkipped()
        {
            skipped.Clear();
            savedSkipped = app.Cfg.GetInt("audio.Skip.Count", 0, 0, MaxSkipped);
            for (int i = 0; i < savedSkipped; i++)
            {
                string id = app.Cfg.Get("audio.Skip." + i, "");
                if (id.Length > 0) skipped.Add(id);
            }
        }

        void SaveSkipped()
        {
            int n = 0;
            foreach (string id in skipped) app.Cfg.Set("audio.Skip." + n++, id);
            for (int i = n; i < savedSkipped; i++) app.Cfg.Remove("audio.Skip." + i);
            savedSkipped = n;
            app.Cfg.Set("audio.Skip.Count", n);
        }

        // For the self check (Deck.exe --snapshot): see AudioApi.SelfCheck.
        public static string SelfCheck() { return AudioApi.SelfCheck(); }
    }
}
