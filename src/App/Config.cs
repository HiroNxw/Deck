// Deck - all settings in one text file (data\settings.ini): "key=value" lines.
// Keys are prefixed by their owner: "app." and one prefix per module ("network.", "riot.", "timers.").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Deck
{
    class Config
    {
        readonly string path;
        readonly SortedDictionary<string, string> values = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Config(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception ex) { Log.Error("settings load", ex); }
        }

        public string Get(string key, string fallback)
        {
            string v;
            return values.TryGetValue(key, out v) && v.Length > 0 ? v : fallback;
        }

        public int GetInt(string key, int fallback, int min, int max)
        {
            int v;
            if (!int.TryParse(Get(key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }

        public bool GetBool(string key, bool fallback)
        {
            string v = Get(key, "");
            return v.Length == 0 ? fallback : v == "1";
        }

        public void Set(string key, string value)
        {
            value = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            string old;
            if (values.TryGetValue(key, out old) && old == value) return;
            values[key] = value;
            Save();
        }

        public void Remove(string key)
        {
            if (values.Remove(key)) Save();
        }

        public void Set(string key, int value) { Set(key, value.ToString(CultureInfo.InvariantCulture)); }
        public void Set(string key, bool value) { Set(key, value ? "1" : "0"); }

        // ---------- export and import ----------

        static readonly string[] Owners = { "app.", "network.", "riot.", "timers.", "audio.", "launcher.", "stats." };

        // Whether a setting goes into an export and is accepted from one. Left out: anything
        // that names an account or is tied to this PC's saved passwords, the Discord address
        // (whoever has it can post there), and notes Deck keeps for itself.
        public static bool IsPortable(string key)
        {
            bool known = false;
            foreach (string owner in Owners) if (key.StartsWith(owner, StringComparison.OrdinalIgnoreCase)) known = true;
            if (!known) return false;
            foreach (string personal in new string[] { "riot.Meta.", "riot.Lock", "riot.Session", "riot.LastAccount", "timers.Webhook", "timers.DiscordId", "app.LastAutoStart", "app.TrayHintShown" })
            {
                if (key.StartsWith(personal, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        // Writes the portable settings to file. Returns how many.
        public int Export(string file)
        {
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> kv in values)
            {
                if (IsPortable(kv.Key)) lines.Add(kv.Key + "=" + kv.Value);
            }
            File.WriteAllLines(file, lines);
            return lines.Count;
        }

        // Takes the portable settings from file over the current ones. Returns how many.
        public int Import(string file)
        {
            int taken = 0;
            foreach (string line in File.ReadAllLines(file))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                if (!IsPortable(key)) continue;
                values[key] = line.Substring(eq + 1).Trim();
                taken++;
            }
            if (taken > 0) Save();
            return taken;
        }

        // Written to a temporary file first, so a crash mid-write never leaves half a settings file.
        void Save()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> kv in values) lines.Add(kv.Key + "=" + kv.Value);
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines);
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch (Exception ex) { Log.Error("settings save", ex); }
        }
    }
}
