// Deck / Riot - a saved sign-in session, for switching without a password.
//
// When "Stay signed in" is ticked, the Riot Client remembers who is signed in in a few files of
// its own. Keeping a copy of those files per account and putting the right copy back before the
// client starts signs it in to that account with nothing typed. This is the method of TcNo
// Account Switcher (github.com/TCNOco/TcNo-Acc-Switcher), which does it for many launchers and
// is the tool to use if you want this for more than Riot. None of its code is used here.
//
// A copy is as good as the password while the session lasts, so it is encrypted by Windows for
// the signed-in Windows user (the same protection Credential Manager gives), and with the code
// lock too when that is on. Only the Riot Client's own settings files are read and written,
// while the client is closed. Nothing here touches a game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Deck
{
    static class SavedSessions
    {
        const int MaxFile = 2 * 1024 * 1024, MaxTotal = 8 * 1024 * 1024;
        static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Deck Riot session");

        // What holds the remembered sign-in, inside the client's Data folder.
        static readonly string[] Files = { "RiotGamesPrivateSettings.yaml", "RiotClientPrivateSettings.yaml" };
        static readonly string[] Folders = { "Sessions", "Cookies" };

        public static string ClientData
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Riot Games\Riot Client\Data"); }
        }

        // Where the copy for an account is kept. The file name doesn't give the nickname away.
        public static string FileFor(string dataDir, string nickname)
        {
            using (SHA256 sha = SHA256.Create())
            {
                StringBuilder hex = new StringBuilder();
                foreach (byte b in sha.ComputeHash(Encoding.UTF8.GetBytes(nickname.ToLowerInvariant()))) hex.Append(b.ToString("x2"));
                return Path.Combine(dataDir, "riot-sessions", hex.ToString(0, 32) + ".bin");
            }
        }

        public static bool Exists(string file) { return File.Exists(file); }

        public static void Delete(string file)
        {
            try { File.Delete(file); } catch { }
        }

        public static void Move(string from, string to)
        {
            if (!File.Exists(from) || string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                File.Delete(to);
                File.Move(from, to);
            }
            catch (Exception ex) { Log.Error("session move", ex); }
        }

        // Whether the Riot Client currently remembers a sign-in ("Stay signed in" was ticked).
        public static bool ClientHasSession() { return HasSession(ClientData); }

        internal static bool HasSession(string data)
        {
            foreach (string name in Files)
            {
                try
                {
                    string path = Path.Combine(data, name);
                    if (File.Exists(path) && Remembers(File.ReadAllText(path))) return true;
                }
                catch { }
            }
            return false;
        }

        // The client writes "persist: null" when nobody is remembered, and a block under
        // "persist:" when someone is.
        internal static bool Remembers(string yaml)
        {
            return Regex.IsMatch(yaml, @"^[ \t]+persist:[ \t]*\r?\n[ \t]+\S", RegexOptions.Multiline)
                || Regex.IsMatch(yaml, @"^[ \t]+persist:[ \t]*(?!null\b|~)\S", RegexOptions.Multiline);
        }

        // Saves the client's remembered sign-in to file. seal: an extra layer of encryption
        // (the code lock), or null. Throws when nobody is remembered.
        public static void Capture(string file, Func<byte[], byte[]> seal)
        {
            if (!ClientHasSession()) throw new InvalidOperationException(L.T("Le Riot Client ne mémorise aucune connexion. Connecte-toi dans le Riot Client en cochant « Rester connecté », puis réessaie."));
            byte[] bundle = Pack(ClientData);
            try
            {
                byte[] inner = seal != null ? seal(bundle) : bundle;
                byte[] stored = ProtectedData.Protect(inner, Purpose, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string tmp = file + ".tmp";
                File.WriteAllBytes(tmp, stored);
                if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
            }
            finally { Array.Clear(bundle, 0, bundle.Length); }
        }

        // Puts a saved sign-in back in place of whatever the client remembers now. The client
        // must be closed. open: undoes seal, or null.
        public static void Restore(string file, Func<byte[], byte[]> open)
        {
            byte[] inner = ProtectedData.Unprotect(File.ReadAllBytes(file), Purpose, DataProtectionScope.CurrentUser);
            byte[] bundle = open != null ? open(inner) : inner;
            try { Unpack(bundle, ClientData); }
            finally { Array.Clear(bundle, 0, bundle.Length); }
        }

        // Changes the extra layer of encryption on a saved copy: what turning the code lock on
        // or off does to it. open undoes the layer it has now, seal adds the new one (either may
        // be null for none).
        public static void Reseal(string file, Func<byte[], byte[]> open, Func<byte[], byte[]> seal)
        {
            byte[] inner = ProtectedData.Unprotect(File.ReadAllBytes(file), Purpose, DataProtectionScope.CurrentUser);
            byte[] bundle = open != null ? open(inner) : inner;
            try
            {
                byte[] stored = ProtectedData.Protect(seal != null ? seal(bundle) : bundle, Purpose, DataProtectionScope.CurrentUser);
                string tmp = file + ".tmp";
                File.WriteAllBytes(tmp, stored);
                File.Replace(tmp, file, null);
            }
            finally { Array.Clear(bundle, 0, bundle.Length); }
        }

        // ---------- the bundle: a count, then name, length and content of each file ----------

        internal static byte[] Pack(string data)
        {
            List<string> names = new List<string>();
            foreach (string name in Files)
            {
                if (File.Exists(Path.Combine(data, name))) names.Add(name);
            }
            foreach (string folder in Folders)
            {
                string dir = Path.Combine(data, folder);
                if (!Directory.Exists(dir)) continue;
                foreach (string path in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) names.Add(path.Substring(data.Length).TrimStart('\\', '/'));
            }
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8))
            {
                List<KeyValuePair<string, byte[]>> entries = new List<KeyValuePair<string, byte[]>>();
                long total = 0;
                foreach (string name in names)
                {
                    byte[] content;
                    // The client may have the file open; reading it alongside is allowed.
                    using (FileStream fs = new FileStream(Path.Combine(data, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (fs.Length > MaxFile) continue;
                        content = new byte[fs.Length];
                        int read = 0;
                        while (read < content.Length)
                        {
                            int n = fs.Read(content, read, content.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                    }
                    total += content.Length;
                    if (total > MaxTotal) throw new InvalidOperationException(L.T("La connexion mémorisée par le Riot Client est trop volumineuse pour être enregistrée."));
                    entries.Add(new KeyValuePair<string, byte[]>(name, content));
                }
                w.Write(entries.Count);
                foreach (KeyValuePair<string, byte[]> e in entries)
                {
                    w.Write(e.Key);
                    w.Write(e.Value.Length);
                    w.Write(e.Value);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        internal static void Unpack(byte[] bundle, string data)
        {
            // Read everything first, so a damaged bundle changes nothing on disk.
            List<KeyValuePair<string, byte[]>> entries = new List<KeyValuePair<string, byte[]>>();
            using (BinaryReader r = new BinaryReader(new MemoryStream(bundle), Encoding.UTF8))
            {
                int count = r.ReadInt32();
                if (count < 1 || count > 5000) throw new InvalidDataException("session bundle");
                for (int i = 0; i < count; i++)
                {
                    string name = r.ReadString();
                    int length = r.ReadInt32();
                    if (!Allowed(name) || length < 0 || length > MaxFile) throw new InvalidDataException("session bundle");
                    byte[] content = r.ReadBytes(length);
                    if (content.Length != length) throw new InvalidDataException("session bundle");
                    entries.Add(new KeyValuePair<string, byte[]>(name, content));
                }
            }
            Directory.CreateDirectory(data);
            foreach (string name in Files)
            {
                try { File.Delete(Path.Combine(data, name)); } catch { }
            }
            foreach (string folder in Folders)
            {
                try { if (Directory.Exists(Path.Combine(data, folder))) Directory.Delete(Path.Combine(data, folder), true); } catch { }
            }
            foreach (KeyValuePair<string, byte[]> e in entries)
            {
                string path = Path.Combine(data, e.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, e.Value);
            }
        }

        // Only the files this class captures may be written back: a name from a bundle can never
        // point anywhere else.
        static bool Allowed(string name)
        {
            if (name.Length == 0 || name.Length > 240 || Path.IsPathRooted(name) || name.IndexOf(':') >= 0) return false;
            foreach (string part in name.Split('\\', '/'))
            {
                if (part.Length == 0 || part == "." || part == "..") return false;
            }
            if (Array.IndexOf(Files, name) >= 0) return true;
            foreach (string folder in Folders)
            {
                if (name.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Self check on made-up files in a temporary folder: never the real client's.
        public static string SelfCheck()
        {
            StringBuilder report = new StringBuilder();
            string root = Path.Combine(Path.GetTempPath(), "deck-session-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                string from = Path.Combine(root, "from"), to = Path.Combine(root, "to");
                Directory.CreateDirectory(Path.Combine(from, "Sessions"));
                Directory.CreateDirectory(Path.Combine(to, "Sessions"));
                File.WriteAllText(Path.Combine(from, Files[0]), "riot-login:\n    persist:\n        session: made-up\n");
                File.WriteAllText(Path.Combine(from, @"Sessions\one"), "made-up session file");
                File.WriteAllText(Path.Combine(from, "ShutdownData.yaml"), "not part of a session");
                File.WriteAllText(Path.Combine(to, Files[0]), "riot-login:\n    persist: null\n");
                File.WriteAllText(Path.Combine(to, @"Sessions\stale"), "left over");

                report.AppendLine("remembered sign-in detected: " + (HasSession(from) && !HasSession(to) ? "ok" : "FAILED"));
                byte[] stored = ProtectedData.Protect(Pack(from), Purpose, DataProtectionScope.CurrentUser);
                Unpack(ProtectedData.Unprotect(stored, Purpose, DataProtectionScope.CurrentUser), to);
                bool same = File.ReadAllText(Path.Combine(to, Files[0])) == File.ReadAllText(Path.Combine(from, Files[0]))
                    && File.ReadAllText(Path.Combine(to, @"Sessions\one")) == "made-up session file"
                    && !File.Exists(Path.Combine(to, @"Sessions\stale")) && !File.Exists(Path.Combine(to, "ShutdownData.yaml"));
                report.AppendLine("save and put back: " + (same ? "ok" : "FAILED"));
                report.AppendLine("names from a bundle stay inside the client folder: " + (!Allowed(@"..\x") && !Allowed(@"C:\x") && !Allowed("other.yaml") && !Allowed(@"Sessions\..\..\x") && Allowed(@"Sessions\a\b") ? "ok" : "FAILED"));
                bool rejected = false;
                try { Unpack(new byte[] { 1, 2, 3 }, to); } catch { rejected = true; }
                report.AppendLine("damaged copy rejected: " + (rejected ? "ok" : "FAILED"));
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.Message); }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
            return report.ToString();
        }
    }
}
