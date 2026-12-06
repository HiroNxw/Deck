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

        static readonly string[] Owners = { "app.", "network.", "riot.", "timers.", "robrun.", "audio.", "launcher.", "stats." };

        // Whether a setting goes into an export and is accepted from one. Left out: anything
        // that names an account or is tied to this PC's saved passwords, the Discord address
        // (whoever has it can post there), and notes Deck keeps for itself.
        public static bool IsPortable(string key)
        {
            bool known = false;
            foreach (string owner in Owners) if (key.StartsWith(owner, StringComparison.OrdinalIgnoreCase)) known = true;
            if (!known) return false;
            foreach (string personal in new string[] { "riot.Meta.", "riot.Lock", "riot.Session", "riot.LastAccount", "timers.Webhook", "timers.DiscordId", "app.LastAutoStart", "app.TrayHintShown", "app.SeenVersion" })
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
            if (taken > 0) Freeze();
            return taken;
        }

        // ---------- backups ----------

        bool frozen;

        // After an import or a restore, until Deck restarts: nothing a module still writes on its
        // way out may undo what was just put in place.
        public void Freeze() { frozen = true; }

        // Copies the settings file into dir when it differs from the newest copy there, and keeps
        // the newest keep copies. Called once at each start, before anything changes.
        public void Backup(string dir, int keep)
        {
            try
            {
                if (!File.Exists(path)) return;
                Directory.CreateDirectory(dir);
                string[] copies = Directory.GetFiles(dir, "settings-*.ini");
                Array.Sort(copies, StringComparer.OrdinalIgnoreCase);
                string now = File.ReadAllText(path);
                if (copies.Length > 0 && File.ReadAllText(copies[copies.Length - 1]) == now) return;
                File.WriteAllText(Path.Combine(dir, "settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".ini"), now);
                for (int i = 0; i < copies.Length + 1 - keep; i++) File.Delete(copies[i]);
            }
            catch (Exception ex) { Log.Error("settings backup", ex); }
        }

        // Replaces every setting with the ones in file (a backup). Returns how many it holds.
        public int RestoreFrom(string file)
        {
            SortedDictionary<string, string> read = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(file))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) read[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            if (read.Count == 0) return 0;
            values.Clear();
            foreach (KeyValuePair<string, string> kv in read) values[kv.Key] = kv.Value;
            Save();
            return read.Count;
        }

        // Self check, in a temporary folder.
        public static string SelfCheck()
        {
            System.Text.StringBuilder report = new System.Text.StringBuilder();
            string dir = Path.Combine(Path.GetTempPath(), "deck-config-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "settings.ini"), backups = Path.Combine(dir, "backups");
                Config c = new Config(file);
                c.Set("app.Accent", "rose");
                c.Set("riot.Meta.0", "x|y|z");
                c.Backup(backups, 3);
                c.Backup(backups, 3);
                report.AppendLine("an unchanged file is backed up once: " + (Directory.GetFiles(backups).Length == 1 ? "ok" : "FAILED"));
                for (int i = 0; i < 5; i++)
                {
                    c.Set("app.Accent", "v" + i);
                    System.Threading.Thread.Sleep(1100);   // backup names are to the second
                    c.Backup(backups, 3);
                }
                string[] copies = Directory.GetFiles(backups);
                Array.Sort(copies, StringComparer.OrdinalIgnoreCase);
                report.AppendLine("only the newest 3 copies are kept: " + (copies.Length == 3 ? "ok" : "FAILED (" + copies.Length + ")"));
                c.Set("app.Accent", "changed-later");
                int restored = c.RestoreFrom(copies[0]);
                report.AppendLine("a restore brings every setting back: " + (restored == 2 && c.Get("app.Accent", "") == "v2" && c.Get("riot.Meta.0", "") == "x|y|z" ? "ok" : "FAILED"));
                c.Freeze();
                c.Set("app.Accent", "written-on-the-way-out");
                report.AppendLine("nothing is written after a restore until the restart: " + (new Config(file).Get("app.Accent", "") == "v2" ? "ok" : "FAILED"));
                string export = Path.Combine(dir, "export.ini");
                new Config(file).Export(export);
                string text = File.ReadAllText(export);
                report.AppendLine("an export leaves account details out: " + (text.Contains("app.Accent") && !text.Contains("riot.Meta") ? "ok" : "FAILED"));
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.Message); }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            return report.ToString();
        }

        // Written to a temporary file first, so a crash mid-write never leaves half a settings file.
        void Save()
        {
            if (frozen) return;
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
