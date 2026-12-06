// Deck / Riot - where the Riot Client and the Riot games are installed, read from Riot's own
// records in %ProgramData%\Riot Games, and which processes belong to them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Deck
{
    // An installed Riot game.
    class RiotGame
    {
        public string Id = "";       // "<product>.<patchline>" as Riot names it, e.g. "valorant.live"
        public string Name = "";     // "VALORANT"
        public string Folder = "";   // every one of its processes runs from here
    }

    static class RiotInstall
    {
        // Executable names of the Riot Client (current UI plus the older UI's names).
        public static readonly string[] ClientExes = { "RiotClientServices.exe", "Riot Client.exe", "RiotClientUx.exe", "RiotClientUxRender.exe" };

        // The UI process that owns the sign-in window.
        public static readonly string[] ClientUiExes = { "Riot Client.exe", "RiotClientUx.exe" };

        // Game executables recognised even when Riot's records don't list the game's folder: exe, game.
        public static readonly string[,] KnownGameExes = {
            { "VALORANT-Win64-Shipping.exe", "VALORANT" },
            { "VALORANT.exe", "VALORANT" },
            { "LeagueClient.exe", "League of Legends" },
            { "LeagueClientUx.exe", "League of Legends" },
            { "LeagueClientUxRender.exe", "League of Legends" },
            { "League of Legends.exe", "League of Legends" },
            { "LoR.exe", "Legends of Runeterra" },
        };

        static string DataFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Riot Games"); }
        }

        // RiotClientServices.exe, from RiotClientInstalls.json ("rc_default", else "rc_live").
        // Null when the file is missing or names a file that doesn't exist.
        public static string ClientPath()
        {
            try
            {
                string json = File.ReadAllText(Path.Combine(DataFolder, "RiotClientInstalls.json"));
                foreach (string key in new string[] { "rc_default", "rc_live" })
                {
                    string path = JsonValue(json, key);
                    if (string.IsNullOrEmpty(path)) continue;
                    path = path.Replace('/', '\\');
                    return File.Exists(path) ? path : null;
                }
            }
            catch { }
            return null;
        }

        // Every installed Riot game, from Riot's product records: one folder per product and
        // patchline under Metadata ("valorant.live"), each with a *.product_settings.yaml naming
        // the install folder and the shortcut. The Riot Client itself is not a game.
        public static List<RiotGame> InstalledGames()
        {
            List<RiotGame> games = new List<RiotGame>();
            try
            {
                List<string> guarded = GuardedFolders();
                foreach (string product in Directory.GetDirectories(Path.Combine(DataFolder, "Metadata")))
                {
                    string id = Path.GetFileName(product);
                    foreach (string file in Directory.GetFiles(product, "*.product_settings.yaml"))
                    {
                        RiotGame game = ParseProductSettings(File.ReadAllText(file), id);
                        if (game == null || !IsGameFolder(game.Folder, guarded)) continue;
                        // A game folder must never contain the Riot Client, or closing the game would close the client too.
                        if (File.Exists(Path.Combine(game.Folder, "RiotClientServices.exe"))) continue;
                        bool known = false;
                        foreach (RiotGame g in games) if (string.Equals(g.Folder, game.Folder, StringComparison.OrdinalIgnoreCase)) known = true;
                        if (!known) games.Add(game);
                    }
                }
            }
            catch { }
            return games;
        }

        // The Riot Client arguments that open game id once someone is signed in, as the game's own
        // desktop shortcut passes them. Null for an id that isn't "<product>.<patchline>" in plain
        // lower-case letters, digits, '_' and '-'.
        public static string LaunchArguments(string id)
        {
            int dot = (id ?? "").LastIndexOf('.');
            if (dot <= 0) return null;
            string product = id.Substring(0, dot), patchline = id.Substring(dot + 1);
            if (!IsPlain(product) || !IsPlain(patchline)) return null;
            return "--launch-product=" + product + " --launch-patchline=" + patchline;
        }

        static bool IsPlain(string s)
        {
            if (s.Length == 0) return false;
            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-')) return false;
            }
            return true;
        }

        // Folders that must never count as a game folder, because everything inside a game folder
        // is closed when switching.
        static List<string> GuardedFolders()
        {
            List<string> list = new List<string>();
            foreach (string name in new string[] { "SystemRoot", "ProgramFiles", "ProgramFiles(x86)", "ProgramData", "USERPROFILE", "LOCALAPPDATA", "APPDATA" })
            {
                string value = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrEmpty(value)) list.Add(value);
            }
            return list;
        }

        // A game folder must be specific: at least two folders below a drive ("C:\Riot Games\VALORANT"),
        // and never one that is or contains Windows, Program Files or the user's profile.
        public static bool IsGameFolder(string folder, List<string> guarded)
        {
            string root = Path.GetPathRoot(folder) ?? "";
            int depth = folder.Substring(root.Length).Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Length;
            if (depth < 2) return false;
            string f = folder.TrimEnd('\\').ToLowerInvariant();
            foreach (string g in guarded)
            {
                string p = g.TrimEnd('\\').ToLowerInvariant();
                if (p == f || p.StartsWith(f + "\\")) return false;
            }
            return true;
        }

        // Reads "product_install_full_path" and "shortcut_name" from a product_settings.yaml.
        // The game's name is the shortcut name without ".lnk", or else the install folder's name
        // (skipping a patchline folder such as "live"); a PBE install says so.
        public static RiotGame ParseProductSettings(string yaml, string id)
        {
            string path = YamlValue(yaml, "product_install_full_path");
            if (path == null) return null;
            RiotGame game = new RiotGame();
            game.Id = id;
            game.Folder = path.Replace('/', '\\').TrimEnd('\\');

            string name = YamlValue(yaml, "shortcut_name");
            if (name != null && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            if (string.IsNullOrEmpty(name)) name = FolderName(game.Folder);
            if (string.IsNullOrEmpty(name)) return null;
            if (id.EndsWith(".pbe", StringComparison.OrdinalIgnoreCase) && name.IndexOf("PBE", StringComparison.Ordinal) < 0) name += " PBE";
            game.Name = name;
            return game;
        }

        static string FolderName(string folder)
        {
            string[] parts = folder.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                string lower = parts[i].ToLowerInvariant();
                if (lower != "live" && lower != "pbe" && !parts[i].EndsWith(":")) return parts[i];
            }
            return null;
        }

        // The value of "key: value" in a YAML file, with or without quotes. Null when absent or empty.
        static string YamlValue(string yaml, string key)
        {
            foreach (string raw in yaml.Split('\n'))
            {
                string line = raw.TrimStart();
                if (!line.StartsWith(key, StringComparison.Ordinal)) continue;
                string rest = line.Substring(key.Length).TrimStart();
                if (!rest.StartsWith(":")) continue;
                rest = rest.Substring(1).Trim();
                string value = rest.StartsWith("\"") ? JsonString(rest, 0) : rest;
                if (!string.IsNullOrEmpty(value)) return value;
            }
            return null;
        }

        // The string value of "key" in a JSON document. Null when absent.
        public static string JsonValue(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"");
            return m.Success ? JsonString(json, m.Index + m.Length - 1) : null;
        }

        // The JSON string that starts with the quote at text[start], unescaped. Null when malformed.
        static string JsonString(string text, int start)
        {
            if (start >= text.Length || text[start] != '"') return null;
            StringBuilder sb = new StringBuilder();
            for (int i = start + 1; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (++i >= text.Length) return null;
                switch (text[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        ushort code;
                        if (i + 4 >= text.Length || !ushort.TryParse(text.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) return null;
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: sb.Append(text[i]); break;   // \" \\ \/
                }
            }
            return null;
        }
    }
}
