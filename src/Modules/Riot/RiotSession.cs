// Deck / Riot - the Riot Client's remembered sign-in ("Stay signed in").
//
// The client keeps it in its own settings file, in a top-level block called "psl" that holds the
// saved login tokens. While that block is there, a freshly started client signs straight back in
// to the old account and never shows the sign-in form, so a switch could not happen. Removing the
// block is what "Sign out" does as far as the next start is concerned.
//
// Everything else in the file is left byte for byte as it was, including the "tdid" entry that
// marks this PC as a device Riot already knows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Deck
{
    static class RiotSession
    {
        const string SavedLoginBlock = "psl:";

        static string SettingsFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Riot Games\Riot Client\Data\RiotGamesPrivateSettings.yaml"); }
        }

        // Removes the remembered sign-in, so the client shows its sign-in screen at its next start.
        // Only call this while the client is closed. True when there was one to remove.
        public static bool Forget()
        {
            try
            {
                string file = SettingsFile;
                if (!File.Exists(file)) return false;
                string kept = WithoutBlock(File.ReadAllText(file), SavedLoginBlock);
                if (kept == null) return false;
                string tmp = file + ".deck-tmp";
                File.WriteAllText(tmp, kept, new UTF8Encoding(false));
                File.Replace(tmp, file, null);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("riot session", ex);
                return false;
            }
        }

        // yaml without the top-level block that starts with the line key ("psl:"), or null when
        // there is no such block. A block runs until the next line that starts a new top-level key.
        public static string WithoutBlock(string yaml, string key)
        {
            string[] lines = yaml.Split('\n');   // a "\r" before it stays on its line, so line endings survive
            List<string> kept = new List<string>();
            bool inside = false, removed = false;
            foreach (string line in lines)
            {
                bool startsKey = line.Length > 0 && !char.IsWhiteSpace(line[0]) && line[0] != '-' && line[0] != '#';
                if (startsKey) inside = line.TrimEnd() == key;
                if (inside) removed = true; else kept.Add(line);
            }
            if (!removed) return null;
            string result = string.Join("\n", kept.ToArray());
            if (yaml.EndsWith("\n") && result.Length > 0 && !result.EndsWith("\n")) result += "\n";   // the block was last: keep the file's final line break
            return result;
        }
    }
}
