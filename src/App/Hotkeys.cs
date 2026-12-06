// Deck - global keyboard shortcuts: a key combination that works whatever window is in front.
// They are registered with Windows itself (RegisterHotKey), the same way media keys work. Deck
// never watches the keyboard or sends keys to another program, so nothing here touches a game.
//
// A combination is written "Ctrl+Alt+T": Ctrl, Alt and Shift in that order, then one key named
// as in System.Windows.Forms.Keys ("T", "D1", "F5", "NumPad3").
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Deck
{
    class Hotkeys : NativeWindow
    {
        class Entry
        {
            public string Id, Combo;
            public int Number;
            public Action Run;
        }

        readonly List<Entry> entries = new List<Entry>();
        int nextNumber = 1;

        // False in the self check, which must not take shortcuts away from the running Deck.
        public bool Active = true;

        public Hotkeys() { CreateHandle(new CreateParams()); }

        // Gives id the combination combo ("" for none). False when Windows refuses it, which
        // means another program already uses it.
        public bool Set(string id, string combo, Action run)
        {
            Clear(id);
            uint mods, key;
            if (!Active || combo.Length == 0) return true;
            if (!Parse(combo, out mods, out key)) return false;
            Entry e = new Entry();
            e.Id = id; e.Combo = combo; e.Run = run; e.Number = nextNumber++;
            if (!Native.RegisterHotKey(Handle, e.Number, mods | Native.MOD_NOREPEAT, key)) return false;
            entries.Add(e);
            return true;
        }

        public void Clear(string id)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i].Id != id) continue;
                Native.UnregisterHotKey(Handle, entries[i].Number);
                entries.RemoveAt(i);
            }
        }

        // Clears every shortcut whose id starts with prefix (one module's shortcuts).
        public void ClearAll(string prefix)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (!entries[i].Id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                Native.UnregisterHotKey(Handle, entries[i].Number);
                entries.RemoveAt(i);
            }
        }

        // Whether combo can be given to id: nothing else in Deck has it and Windows accepts it.
        public bool IsFree(string combo, string id)
        {
            uint mods, key;
            if (combo.Length == 0) return true;
            if (!Parse(combo, out mods, out key)) return false;
            foreach (Entry e in entries)
            {
                if (string.Equals(e.Combo, combo, StringComparison.OrdinalIgnoreCase)) return e.Id == id;
            }
            if (!Active) return true;
            if (!Native.RegisterHotKey(Handle, 0x7000, mods, key)) return false;
            Native.UnregisterHotKey(Handle, 0x7000);
            return true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int number = m.WParam.ToInt32();
                foreach (Entry e in entries)
                {
                    if (e.Number != number) continue;
                    try { e.Run(); } catch (Exception ex) { Log.Error("hotkey " + e.Id, ex); }
                    break;
                }
                return;
            }
            base.WndProc(ref m);
        }

        public static bool Parse(string combo, out uint mods, out uint key)
        {
            mods = 0; key = 0;
            string[] parts = combo.Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (parts[i] == "Ctrl") mods |= Native.MOD_CONTROL;
                else if (parts[i] == "Alt") mods |= Native.MOD_ALT;
                else if (parts[i] == "Shift") mods |= Native.MOD_SHIFT;
                else return false;
            }
            Keys k;
            if (!Enum.TryParse(parts[parts.Length - 1], out k) || !Enum.IsDefined(typeof(Keys), k)) return false;
            if (k == Keys.None || (k & Keys.Modifiers) != 0) return false;
            key = (uint)k;
            return true;
        }

        // The combination for a key press, or "" when it can't be a shortcut: it needs Ctrl or
        // Alt (or to be a function key), so that ordinary typing never triggers one.
        public static string From(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.None || key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin) return "";
            bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
            bool function = key >= Keys.F1 && key <= Keys.F24;
            if (!ctrl && !alt && !function) return "";
            return (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + key;
        }

        // How a combination is shown: "Ctrl+Alt+1" for "Ctrl+Alt+D1".
        public static string Display(string combo)
        {
            int plus = combo.LastIndexOf('+');
            string key = combo.Substring(plus + 1);
            if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) key = key.Substring(1);
            else if (key.StartsWith("NumPad", StringComparison.Ordinal)) key = "Num " + key.Substring(6);
            return combo.Substring(0, plus + 1) + key;
        }
    }
}
