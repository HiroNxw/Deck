// Deck / Launcher - a short list of game shortcuts: click one and Windows starts it, exactly as
// if you had double-clicked it in Explorer. The list is also in the tray menu.
//
// It is deliberately only that: names and targets you add yourself. For a real game library,
// with covers, play time and imports from Steam, Epic, GOG and the others, use Playnite
// (https://playnite.link), the open-source project that does this properly.
//
// The module never starts anything by itself, and it never watches, opens or changes a game:
// once Windows has been asked to start a shortcut, Deck is done with it. The only thing it reads
// from a target file is its icon, the way Explorer does to show the file in a folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace Deck
{
    class Shortcut
    {
        public string Name = "";
        public string Target = "";   // a file (.exe, .lnk, .url) or an address such as steam://rungameid/730
        public string Args = "";     // passed to the program; usually empty
    }

    // What a shortcut may be. No window or setting involved, so SelfCheck can test it.
    static class LaunchRules
    {
        public const int MaxName = 60;
        public const int MaxTarget = 1000;
        public const int MaxArgs = 500;

        // True for an address handled by an installed program ("steam://rungameid/730",
        // "com.epicgames.launcher://apps/…"): a scheme of two or more characters, then "://" and
        // something after it. One letter before the colon is a drive, as in "C://Games".
        public static bool IsAddress(string target)
        {
            int at = target.IndexOf("://", StringComparison.Ordinal);
            if (at < 2 || at + 3 >= target.Length) return false;
            for (int i = 0; i < at; i++)
            {
                char c = target[i];
                bool letter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                bool other = (c >= '0' && c <= '9') || c == '+' || c == '.' || c == '-';
                if (!letter && (i == 0 || !other)) return false;
            }
            return true;
        }

        // What was typed or pasted, without the spaces and quotes around it ("Copy as path" in
        // Explorer puts a path between quotes).
        public static string Clean(string target)
        {
            target = target.Trim();
            if (target.Length >= 2 && target[0] == '"' && target[target.Length - 1] == '"') target = target.Substring(1, target.Length - 2).Trim();
            return target;
        }

        // The name a shortcut to a file gets by default: the file name without its extension.
        // "" for an address or a path Windows can't parse.
        public static string NameFor(string target)
        {
            if (IsAddress(target)) return "";
            try
            {
                string name = Path.GetFileNameWithoutExtension(target).Trim();
                return name.Length > MaxName ? name.Substring(0, MaxName).Trim() : name;
            }
            catch { return ""; }
        }

        static bool FileExists(string path)
        {
            try { return File.Exists(path); } catch { return false; }
        }

        // True when the target can be started: an address, or a file that is there.
        public static bool CanStart(string target) { return IsAddress(target) || FileExists(target); }

        // Checks the add/edit form. Returns what is wrong, or null when it can be saved.
        public static string Check(string name, string target)
        {
            if (name.Trim().Length == 0) return L.T("Donne un nom au raccourci.");
            target = Clean(target);
            if (target.Length == 0) return L.T("Indique la cible : un programme, un raccourci ou une adresse comme steam://rungameid/730.");
            if (!CanStart(target)) return L.T("La cible doit être un fichier existant ou une adresse comme steam://rungameid/730.");
            return null;
        }

        // Moves the item at index from so that it ends up at index to.
        public static void Move<T>(List<T> list, int from, int to)
        {
            if (from < 0 || from >= list.Count) return;
            T item = list[from];
            list.RemoveAt(from);
            list.Insert(Math.Max(0, Math.Min(list.Count, to)), item);
        }
    }

    class LauncherModule : IModule
    {
        public const int MaxShortcuts = 100;
        const int MaxInTray = 10;

        DeckApp app;
        int savedCount;

        public readonly List<Shortcut> Items = new List<Shortcut>();

        // What the page shows under the list: why the last launch or drop failed, or "".
        public string Status = "";
        public bool StatusIsError;

        // Raised when the list or the status line changed.
        public event Action Changed;

        public string Id { get { return "launcher"; } }
        public string Title { get { return L.T("Jeux"); } }
        public string Glyph { get { return "\uE7FC"; } }

        public void Start(DeckApp app)
        {
            this.app = app;
            Load();
        }

        public void Stop() { }

        public Control CreatePage() { return new LauncherPage(this, app); }

        public void AddSettings(SettingsBuilder settings) { }

        // The first shortcuts of the list (its order is yours: drag rows on the page).
        public void AddTrayItems(TrayMenu menu)
        {
            if (Items.Count == 0) return;
            menu.Label(Title);
            for (int i = 0; i < Items.Count && i < MaxInTray; i++)
            {
                Shortcut shortcut = Items[i];
                menu.Item("\uE768", shortcut.Name, delegate { Launch(shortcut); });
            }
        }

        // ---------- starting ----------

        // Asks Windows to open the shortcut's target, the way Explorer does on a double-click.
        // A failure shows in Status and as a notification; nothing is thrown.
        public void Launch(Shortcut s)
        {
            try
            {
                if (!LaunchRules.CanStart(s.Target))
                {
                    Fail(s, L.T("Fichier introuvable : ") + s.Target);
                    return;
                }
                ProcessStartInfo info = new ProcessStartInfo(s.Target);
                info.UseShellExecute = true;
                if (s.Args.Length > 0) info.Arguments = s.Args;
                if (!LaunchRules.IsAddress(s.Target))
                {
                    string folder = Path.GetDirectoryName(s.Target);
                    if (!string.IsNullOrEmpty(folder)) info.WorkingDirectory = folder;
                }
                // Windows hands back a reference to what it started; it is let go at once, so
                // Deck keeps no link to the game.
                using (Process started = Process.Start(info)) { }
                SetStatus("", false);
            }
            catch (Exception ex)
            {
                Log.Error("launch", ex);
                Fail(s, ex.Message);
            }
        }

        void Fail(Shortcut s, string reason)
        {
            string message = L.T("Impossible de lancer ") + s.Name + ". " + reason;
            SetStatus(message, true);
            app.Notify(L.T("Lancement impossible"), message, true, delegate { app.ShowWindow(Id); });
        }

        void SetStatus(string text, bool error)
        {
            if (text == Status && error == StatusIsError) return;
            Status = text;
            StatusIsError = error;
            if (Changed != null) Changed();
        }

        // ---------- changing the list ----------

        static string Cut(string text, int max)
        {
            text = text.Trim();
            return text.Length > max ? text.Substring(0, max).Trim() : text;
        }

        public void Add(string name, string target, string args)
        {
            if (Items.Count >= MaxShortcuts) return;
            Shortcut s = new Shortcut();
            Items.Add(s);
            Update(s, name, target, args);
        }

        public void Update(Shortcut s, string name, string target, string args)
        {
            s.Name = Cut(name, LaunchRules.MaxName);
            s.Target = Cut(LaunchRules.Clean(target), LaunchRules.MaxTarget);
            s.Args = Cut(args, LaunchRules.MaxArgs);
            Commit();
        }

        public void Remove(Shortcut s)
        {
            Items.Remove(s);
            Commit();
        }

        // Moves the shortcut at index from so that it ends up at index to.
        public void Move(int from, int to)
        {
            LaunchRules.Move(Items, from, to);
            Commit();
        }

        // Adds the files dropped on the page, each named after its file. Folders are skipped.
        public void AddFiles(string[] files)
        {
            int added = 0, refused = 0;
            foreach (string file in files)
            {
                bool usable;
                try { usable = File.Exists(file) && LaunchRules.NameFor(file).Length > 0; } catch { usable = false; }
                if (!usable || Items.Count >= MaxShortcuts) { refused++; continue; }
                Shortcut s = new Shortcut();
                s.Name = LaunchRules.NameFor(file);
                s.Target = file;
                Items.Add(s);
                added++;
            }
            Status = "";
            StatusIsError = false;
            if (refused > 0)
            {
                Status = Items.Count >= MaxShortcuts ? L.T("La liste est pleine.") : L.T("Seuls des fichiers peuvent être ajoutés, pas des dossiers.");
                StatusIsError = true;
            }
            if (added > 0) Commit(false);
            else if (Changed != null) Changed();
        }

        void Commit() { Commit(true); }

        void Commit(bool clearStatus)
        {
            if (clearStatus)
            {
                Status = "";
                StatusIsError = false;
            }
            Save();
            if (Changed != null) Changed();
        }

        // ---------- storage ----------
        // "launcher.Count", and per shortcut "launcher.<n>.Name", ".Path" and ".Args".

        void Load()
        {
            Items.Clear();
            savedCount = app.Cfg.GetInt("launcher.Count", 0, 0, MaxShortcuts);
            for (int i = 0; i < savedCount; i++)
            {
                string key = "launcher." + i;
                Shortcut s = new Shortcut();
                s.Target = LaunchRules.Clean(app.Cfg.Get(key + ".Path", ""));
                if (s.Target.Length == 0) continue;
                s.Name = Cut(app.Cfg.Get(key + ".Name", ""), LaunchRules.MaxName);
                if (s.Name.Length == 0) s.Name = LaunchRules.NameFor(s.Target);
                if (s.Name.Length == 0) s.Name = s.Target;
                s.Args = app.Cfg.Get(key + ".Args", "");
                Items.Add(s);
            }
        }

        void Save()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                string key = "launcher." + i;
                app.Cfg.Set(key + ".Name", Items[i].Name);
                app.Cfg.Set(key + ".Path", Items[i].Target);
                app.Cfg.Set(key + ".Args", Items[i].Args);
            }
            for (int i = Items.Count; i < savedCount; i++)
            {
                string key = "launcher." + i;
                app.Cfg.Remove(key + ".Name");
                app.Cfg.Remove(key + ".Path");
                app.Cfg.Remove(key + ".Args");
            }
            savedCount = Items.Count;
            app.Cfg.Set("launcher.Count", savedCount);
        }

        // ---------- self check ----------

        // Tests the rules above. One line per test: "ok: …" or "FAILED: …".
        public static string SelfCheck()
        {
            List<string> lines = new List<string>();
            string here = Application.ExecutablePath;
            string gone = Path.Combine(Path.GetTempPath(), "deck-no-such-file-" + Guid.NewGuid().ToString("N") + ".exe");

            Expect(lines, "a file that exists is accepted", LaunchRules.Check("Game", here) == null);
            Expect(lines, "the same file between quotes is accepted", LaunchRules.Check("Game", "  \"" + here + "\" ") == null);
            Expect(lines, "a file that is not there is refused", LaunchRules.Check("Game", gone) != null);
            Expect(lines, "steam://rungameid/730 is accepted", LaunchRules.Check("CS2", "steam://rungameid/730") == null);
            Expect(lines, "com.epicgames.launcher://apps/x is accepted", LaunchRules.Check("Epic", "com.epicgames.launcher://apps/x?action=launch") == null);
            Expect(lines, "an empty target is refused", LaunchRules.Check("Game", "   ") != null);
            Expect(lines, "a plain word is refused", LaunchRules.Check("Game", "notepad") != null);
            Expect(lines, "an empty name is refused", LaunchRules.Check("  ", "steam://rungameid/730") != null);
            Expect(lines, "C://Games/x.exe is a path, not an address", !LaunchRules.IsAddress("C://Games/x.exe"));
            Expect(lines, "steam:// alone is not an address", !LaunchRules.IsAddress("steam://"));
            Expect(lines, "://x is not an address", !LaunchRules.IsAddress("://x"));
            Expect(lines, "a scheme with a space is not an address", !LaunchRules.IsAddress("my game://x"));
            Expect(lines, "the default name is the file name without extension", LaunchRules.NameFor(@"D:\Jeux été\Mon Jeu.exe") == "Mon Jeu");
            Expect(lines, "an address has no default name", LaunchRules.NameFor("steam://rungameid/730") == "");

            List<string> order = new List<string>(new string[] { "a", "b", "c", "d" });
            LaunchRules.Move(order, 0, 2);
            Expect(lines, "moving the first row down two places", string.Join("", order.ToArray()) == "bcad");
            LaunchRules.Move(order, 3, 0);
            Expect(lines, "moving the last row to the top", string.Join("", order.ToArray()) == "dbca");
            LaunchRules.Move(order, 1, 1);
            Expect(lines, "moving a row onto itself changes nothing", string.Join("", order.ToArray()) == "dbca");
            return string.Join("\r\n", lines.ToArray()) + "\r\n";
        }

        static void Expect(List<string> lines, string what, bool passed) { lines.Add((passed ? "ok: " : "FAILED: ") + what); }
    }
}
