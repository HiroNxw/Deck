// Deck / Riot - saved accounts and where they are kept.
//
// Accounts live in Windows Credential Manager and nowhere else: one generic credential per
// account, named "<prefix><nickname>", with the Riot username as its user name and the password
// as its secret. Windows encrypts them for the signed-in Windows user and keeps them on this PC.
// You can see and remove them in Credential Manager > Windows Credentials.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Deck
{
    class Account
    {
        public string Nickname = "", Username = "";
    }

    static class AccountRules
    {
        public const int MaxNickname = 40;
        public const int MaxUsername = 256;   // Credential Manager allows 513 characters
        public const int MaxPassword = 512;   // Credential Manager allows 2,560 bytes of secret

        // Checks the add/edit form. Returns what is wrong, or null when it can be saved.
        // passwordLength is -1 when editing with the password box left empty (keep the saved one).
        // editing is the nickname being edited (it may keep its own name), or null when adding.
        public static string Check(string nickname, string username, int passwordLength, List<Account> existing, string editing)
        {
            nickname = nickname.Trim();
            username = username.Trim();
            if (nickname.Length == 0) return "Donne un surnom à ce compte.";
            if (nickname.Length > MaxNickname) return "Le surnom ne doit pas dépasser " + MaxNickname + " caractères.";
            foreach (char c in nickname + username)
            {
                if (char.IsControl(c)) return "Les surnoms et noms d'utilisateur ne peuvent pas contenir de tabulation ni de saut de ligne.";
            }
            foreach (Account other in existing)
            {
                bool same = string.Equals(other.Nickname, nickname, StringComparison.CurrentCultureIgnoreCase);
                bool self = editing != null && string.Equals(other.Nickname, editing, StringComparison.CurrentCultureIgnoreCase);
                if (same && !self) return "Un autre compte enregistré porte déjà ce surnom.";
            }
            if (username.Length == 0) return "Saisis le nom d'utilisateur Riot.";
            if (username.Length > MaxUsername) return "Ce nom d'utilisateur est trop long.";
            if (passwordLength == 0 || (passwordLength < 0 && editing == null)) return "Saisis le mot de passe.";
            if (passwordLength > MaxPassword) return "Ce mot de passe est trop long.";
            return null;
        }
    }

    class AccountStore
    {
        readonly string prefix;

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

        // Creates or replaces the account named nickname.
        public void Save(string nickname, string username, string password)
        {
            byte[] secret = Encoding.Unicode.GetBytes(password);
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
                if (!Native.CredWriteW(ref c, 0)) throw new InvalidOperationException("Windows n'a pas pu enregistrer le compte (erreur " + Marshal.GetLastWin32Error() + ").");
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

        // Changes an account. password null keeps the saved one. The new name is saved before the
        // old one is removed, so a failure never loses the account.
        public void Update(string oldNickname, string nickname, string username, string password)
        {
            if (password == null) password = Password(oldNickname);
            if (password == null) throw new InvalidOperationException("Le mot de passe enregistré de ce compte n'a pas pu être lu.");
            bool renamed = oldNickname != nickname;
            // Credential Manager ignores case when it looks a name up, so a rename that only changes
            // the case must remove the old entry first or the delete below would remove the new one.
            if (renamed && string.Equals(oldNickname, nickname, StringComparison.OrdinalIgnoreCase)) Delete(oldNickname);
            Save(nickname, username, password);
            if (renamed && !string.Equals(oldNickname, nickname, StringComparison.OrdinalIgnoreCase)) Delete(oldNickname);
        }

        // Reads one credential and hands it to use; its password is wiped before Windows frees it.
        string Read(string nickname, Func<Native.CREDENTIAL, string> use)
        {
            IntPtr p;
            if (!Native.CredReadW(Target(nickname), Native.CRED_TYPE_GENERIC, 0, out p)) return null;
            try
            {
                Native.CREDENTIAL c = At(p);
                string result = use(c);
                Wipe(c);
                return result;
            }
            finally { Native.CredFree(p); }
        }

        // The account's password, or null when it isn't saved.
        public string Password(string nickname)
        {
            return Read(nickname, delegate(Native.CREDENTIAL c)
            {
                return c.CredentialBlob == IntPtr.Zero ? "" : Marshal.PtrToStringUni(c.CredentialBlob, (int)c.CredentialBlobSize / 2);
            });
        }

        // The account's Riot username, or null when it isn't saved.
        public string Username(string nickname)
        {
            return Read(nickname, delegate(Native.CREDENTIAL c) { return Marshal.PtrToStringUni(c.UserName) ?? ""; });
        }

        public void Delete(string nickname)
        {
            if (Native.CredDeleteW(Target(nickname), Native.CRED_TYPE_GENERIC, 0)) return;
            int error = Marshal.GetLastWin32Error();
            if (error != Native.ERROR_NOT_FOUND) throw new InvalidOperationException("Windows n'a pas pu supprimer le compte (erreur " + error + ").");
        }
    }
}
