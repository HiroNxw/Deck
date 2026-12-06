// Deck / Riot - saved accounts and where they are kept.
//
// Accounts live in Windows Credential Manager: one generic credential per account, named
// "<prefix><nickname>", with the Riot username as its user name and the password as its secret.
// Windows encrypts them for the signed-in Windows user and keeps them on this PC. You can see
// and remove them in Credential Manager > Windows Credentials.
//
// The secret is the password as UTF-16 text, or, when the code lock is on, the password sealed
// by the Vault (see Vault.cs). An account that only uses a saved session has an empty secret.
// What Deck adds around an account (note, shortcut, place in the list) is kept in settings.ini
// by RiotModule, never here.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Deck
{
    class Account
    {
        public string Nickname = "", Username = "";
        // Filled in by RiotModule.Accounts(), not kept in Credential Manager.
        public string Note = "", Hotkey = "";
        public bool HasSession;   // a saved sign-in session exists: it can switch without a password
    }

    static class AccountRules
    {
        public const int MaxNickname = 40;
        public const int MaxUsername = 256;   // Credential Manager allows 513 characters
        public const int MaxPassword = 512;   // Credential Manager allows 2,560 bytes of secret
        public const int MaxNote = 60;

        // Checks the add/edit form. Returns what is wrong, or null when it can be saved.
        // passwordLength is -1 when editing with the password box left empty and a password is
        // saved (keep it), 0 when there is none. editing is the nickname being edited (it may
        // keep its own name), or null when adding. passwordless: the account signs in with a
        // saved session, so it needs neither a username nor a password.
        public static string Check(string nickname, string username, int passwordLength, List<Account> existing, string editing, bool passwordless)
        {
            nickname = nickname.Trim();
            username = username.Trim();
            if (nickname.Length == 0) return L.T("Donne un surnom à ce compte.");
            if (nickname.Length > MaxNickname) return L.T("Le surnom ne doit pas dépasser ") + MaxNickname + L.T(" caractères.");
            foreach (char c in nickname + username)
            {
                if (char.IsControl(c)) return L.T("Les surnoms et noms d'utilisateur ne peuvent pas contenir de tabulation ni de saut de ligne.");
            }
            foreach (Account other in existing)
            {
                bool same = string.Equals(other.Nickname, nickname, StringComparison.CurrentCultureIgnoreCase);
                bool self = editing != null && string.Equals(other.Nickname, editing, StringComparison.CurrentCultureIgnoreCase);
                if (same && !self) return L.T("Un autre compte enregistré porte déjà ce surnom.");
            }
            bool noPassword = passwordLength == 0 || (passwordLength < 0 && editing == null);
            if (username.Length == 0 && !(passwordless && noPassword)) return L.T("Saisis le nom d'utilisateur Riot.");
            if (username.Length > MaxUsername) return L.T("Ce nom d'utilisateur est trop long.");
            if (noPassword && !passwordless) return L.T("Saisis le mot de passe.");
            if (passwordLength > MaxPassword) return L.T("Ce mot de passe est trop long.");
            return null;
        }
    }

    class AccountStore
    {
        readonly string prefix;

        // The code lock. Null where only names are needed (uninstalling): listing and deleting
        // work without it, reading a sealed password does not.
        public Vault Vault;

        public AccountStore(string prefix) { this.prefix = prefix; }

        string Target(string nickname) { return prefix + nickname; }

        // Overwrites a credential's password bytes in the buffer Windows handed out.
        static void Wipe(Native.CREDENTIAL c)
        {
            if (c.CredentialBlob == IntPtr.Zero) return;
            for (int i = 0; i < c.CredentialBlobSize; i++) Marshal.WriteByte(c.CredentialBlob, i, 0);
        }

        static Native.CREDENTIAL At(IntPtr p) { return (Native.CREDENTIAL)Marshal.PtrToStructure(p, typeof(Native.CREDENTIAL)); }

        // Saved accounts, sorted by nickname. Windows returns every password along with the names;
        // they are wiped straight away and never copied.
        public List<Account> List()
        {
            List<Account> list = new List<Account>();
            uint count;
            IntPtr items;
            if (!Native.CredEnumerateW(prefix + "*", 0, out count, out items)) return list;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Native.CREDENTIAL c = At(Marshal.ReadIntPtr(items, i * IntPtr.Size));
                    Wipe(c);
                    string target = Marshal.PtrToStringUni(c.TargetName) ?? "";
                    if (c.Type != Native.CRED_TYPE_GENERIC || !target.StartsWith(prefix, StringComparison.Ordinal) || target.Length == prefix.Length) continue;
                    Account a = new Account();
                    a.Nickname = target.Substring(prefix.Length);
                    a.Username = Marshal.PtrToStringUni(c.UserName) ?? "";
                    list.Add(a);
                }
            }
            finally { Native.CredFree(items); }
            list.Sort(delegate(Account a, Account b) { return string.Compare(a.Nickname, b.Nickname, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        // Writes the credential with secret as its stored bytes. secret is wiped afterwards.
        void Write(string nickname, string username, byte[] secret)
        {
            Native.CREDENTIAL c = new Native.CREDENTIAL();
            c.Type = Native.CRED_TYPE_GENERIC;
            c.Persist = Native.CRED_PERSIST_LOCAL_MACHINE;
            c.TargetName = Marshal.StringToCoTaskMemUni(Target(nickname));
            c.UserName = Marshal.StringToCoTaskMemUni(username);
            c.CredentialBlobSize = (uint)secret.Length;
            c.CredentialBlob = Marshal.AllocCoTaskMem(Math.Max(1, secret.Length));
            try
            {
                Marshal.Copy(secret, 0, c.CredentialBlob, secret.Length);
                if (!Native.CredWriteW(ref c, 0)) throw new InvalidOperationException(L.T("Windows n'a pas pu enregistrer le compte (erreur ") + Marshal.GetLastWin32Error() + ").");
            }
            finally
            {
                Wipe(c);
                Array.Clear(secret, 0, secret.Length);
                Marshal.FreeCoTaskMem(c.CredentialBlob);
                Marshal.FreeCoTaskMem(c.TargetName);
                Marshal.FreeCoTaskMem(c.UserName);
            }
        }

        // The bytes to store for a password: nothing for an empty one, sealed when asked, else
        // plain UTF-16 text.
        byte[] Secret(string password, bool seal)
        {
            if (password.Length == 0) return new byte[0];
            if (!seal) return Encoding.Unicode.GetBytes(password);
            if (Vault == null) throw new InvalidOperationException(L.T("Les mots de passe sont verrouillés par un code. Déverrouille d'abord."));
            return Vault.SealPassword(password);
        }

        bool LockOn { get { return Vault != null && Vault.Enabled; } }

        // Creates or replaces the account named nickname. With the code lock on the password is
        // sealed, which needs the lock open.
        public void Save(string nickname, string username, string password)
        {
            Write(nickname, username, Secret(password, LockOn));
        }

        // Changes an account. password null keeps the saved one exactly as it is stored, so this
        // needs no code. The new name is saved before the old one is removed, so a failure never
        // loses the account.
        public void Update(string oldNickname, string nickname, string username, string password)
        {
            byte[] secret = password != null ? Secret(password, LockOn) : Blob(oldNickname);
            if (secret == null) throw new InvalidOperationException(L.T("Le mot de passe enregistré de ce compte n'a pas pu être lu."));
            bool renamed = oldNickname != nickname;
            // Credential Manager ignores case when it looks a name up, so a rename that only changes
            // the case must remove the old entry first or the delete below would remove the new one.
            if (renamed && string.Equals(oldNickname, nickname, StringComparison.OrdinalIgnoreCase)) Delete(oldNickname);
            Write(nickname, username, secret);
            if (renamed && !string.Equals(oldNickname, nickname, StringComparison.OrdinalIgnoreCase)) Delete(oldNickname);
        }

        // Stores the account's password again, sealed or plain: what turning the code lock on or
        // off does to each account. Needs the lock open when the password is sealed now or is to
        // be sealed.
        public void Convert(string nickname, bool seal)
        {
            string username = Username(nickname), password = Password(nickname);
            if (username == null || password == null) throw new InvalidOperationException(L.T("Le mot de passe enregistré de ce compte n'a pas pu être lu."));
            Write(nickname, username, Secret(password, seal));
        }

        // Reads one credential and hands it to use; its password is wiped before Windows frees it.
        T Read<T>(string nickname, Func<Native.CREDENTIAL, T> use, T missing)
        {
            IntPtr p;
            if (!Native.CredReadW(Target(nickname), Native.CRED_TYPE_GENERIC, 0, out p)) return missing;
            try
            {
                Native.CREDENTIAL c = At(p);
                T result = use(c);
                Wipe(c);
                return result;
            }
            finally { Native.CredFree(p); }
        }

        // A copy of the account's stored secret, or null when the account isn't saved.
        byte[] Blob(string nickname)
        {
            return Read<byte[]>(nickname, delegate(Native.CREDENTIAL c)
            {
                byte[] bytes = new byte[c.CredentialBlob == IntPtr.Zero ? 0 : (int)c.CredentialBlobSize];
                if (bytes.Length > 0) Marshal.Copy(c.CredentialBlob, bytes, 0, bytes.Length);
                return bytes;
            }, null);
        }

        // The account's password ("" when it has none), or null when the account isn't saved.
        // A sealed password needs the code lock open: otherwise this throws, with a message for
        // the user.
        public string Password(string nickname)
        {
            byte[] blob = Blob(nickname);
            if (blob == null) return null;
            try
            {
                if (!Vault.IsSealedPassword(blob)) return Encoding.Unicode.GetString(blob, 0, blob.Length - blob.Length % 2);
                if (Vault == null) throw new InvalidOperationException(L.T("Les mots de passe sont verrouillés par un code. Déverrouille d'abord."));
                try { return Vault.OpenPassword(blob); }
                catch (System.Security.Cryptography.CryptographicException) { throw new InvalidOperationException(L.T("Le mot de passe enregistré de ce compte n'a pas pu être lu.")); }
            }
            finally { Array.Clear(blob, 0, blob.Length); }
        }

        // Whether the account has a password at all (one that only uses a saved session has
        // none). Needs no code.
        public bool HasPassword(string nickname)
        {
            return Read<bool>(nickname, delegate(Native.CREDENTIAL c) { return c.CredentialBlob != IntPtr.Zero && c.CredentialBlobSize > 0; }, false);
        }

        // Whether the account's password is sealed by the code lock. Needs no code.
        public bool IsSealed(string nickname)
        {
            byte[] blob = Blob(nickname);
            if (blob == null) return false;
            try { return Vault.IsSealedPassword(blob); }
            finally { Array.Clear(blob, 0, blob.Length); }
        }

        // The account's Riot username, or null when it isn't saved.
        public string Username(string nickname)
        {
            return Read<string>(nickname, delegate(Native.CREDENTIAL c) { return Marshal.PtrToStringUni(c.UserName) ?? ""; }, null);
        }

        public void Delete(string nickname)
        {
            if (Native.CredDeleteW(Target(nickname), Native.CRED_TYPE_GENERIC, 0)) return;
            int error = Marshal.GetLastWin32Error();
            if (error != Native.ERROR_NOT_FOUND) throw new InvalidOperationException(L.T("Windows n'a pas pu supprimer le compte (erreur ") + error + ").");
        }
    }
}
