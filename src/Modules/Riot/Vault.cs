// Deck / Riot - the optional code lock.
//
// Without it, a saved password is protected by Windows for your Windows account: enough against
// other users of the PC, but any program running as you can read it. With a code, each password
// is also encrypted with a key made from that code, which is kept nowhere. Deck asks for the
// code once per session and holds the key in memory until it exits or is locked.
//
// How strong this is depends on the code. The key comes out of PBKDF2 (HMAC-SHA256, 200,000
// rounds), so every guess costs an attacker real time, but a 4-digit PIN has only 10,000
// possibilities: it stops someone at the keyboard, not a program that copies the encrypted
// password and guesses offline. A longer phrase does stop that.
//
// Settings ("riot." keys): Lock = 1, LockSalt (random, for the key), LockCheck (a value made
// with the key, to tell a right code from a wrong one without touching a password).
//
// A sealed value is: "DECKENC", a version byte, a random IV, the AES-256-CBC ciphertext, then an
// HMAC-SHA256 over all of that. The HMAC is checked before anything is decrypted.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Deck
{
    class Vault
    {
        const int Rounds = 200000;
        const byte Version = 1;
        const int HeaderLength = 8, IvLength = 16, MacLength = 32;
        public const int MinCodeLength = 4;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("DECKENC");
        static readonly byte[] CheckText = Encoding.ASCII.GetBytes("Deck lock check");

        readonly Config cfg;
        readonly object gate = new object();
        byte[] encKey, macKey;   // null while locked

        public Vault(Config cfg) { this.cfg = cfg; }

        public bool Enabled { get { return cfg.GetBool("riot.Lock", false); } }

        public bool Unlocked { get { lock (gate) return encKey != null; } }

        // ---------- the code ----------

        static void Derive(string code, byte[] salt, out byte[] enc, out byte[] mac)
        {
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(code, salt, Rounds, HashAlgorithmName.SHA256))
            {
                enc = kdf.GetBytes(32);
                mac = kdf.GetBytes(32);
            }
        }

        static byte[] CheckValue(byte[] mac)
        {
            using (HMACSHA256 h = new HMACSHA256(mac)) return h.ComputeHash(CheckText);
        }

        // Compares without stopping at the first difference, so timing says nothing about where it is.
        static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        static void Wipe(byte[] bytes)
        {
            if (bytes != null) Array.Clear(bytes, 0, bytes.Length);
        }

        // Switches the lock on with a new code and leaves it unlocked. Passwords saved from now
        // on are sealed; the ones already saved are converted by the caller.
        public void Enable(string code)
        {
            byte[] salt = new byte[16], enc, mac;
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
            Derive(code, salt, out enc, out mac);
            cfg.Set("riot.LockSalt", Convert.ToBase64String(salt));
            cfg.Set("riot.LockCheck", Convert.ToBase64String(CheckValue(mac)));
            cfg.Set("riot.Lock", true);
            lock (gate) { encKey = enc; macKey = mac; }
        }

        // True when code is the right one; the lock is then open until Lock() or Deck exits.
        public bool Unlock(string code)
        {
            byte[] salt, expected, enc, mac;
            try
            {
                salt = Convert.FromBase64String(cfg.Get("riot.LockSalt", ""));
                expected = Convert.FromBase64String(cfg.Get("riot.LockCheck", ""));
            }
            catch (FormatException) { return false; }
            if (salt.Length == 0) return false;
            Derive(code, salt, out enc, out mac);
            if (!Same(CheckValue(mac), expected))
            {
                Wipe(enc); Wipe(mac);
                return false;
            }
            lock (gate) { encKey = enc; macKey = mac; }
            return true;
        }

        // Forgets the key. The code is needed again for the next password.
        public void Lock()
        {
            lock (gate)
            {
                Wipe(encKey); Wipe(macKey);
                encKey = null; macKey = null;
            }
        }

        // Switches the lock off. The caller has converted the saved passwords back first.
        public void Disable()
        {
            Lock();
            cfg.Remove("riot.Lock");
            cfg.Remove("riot.LockSalt");
            cfg.Remove("riot.LockCheck");
        }

        // Copies of the keys for one operation, so locking meanwhile can't pull them away.
        void Keys(out byte[] enc, out byte[] mac)
        {
            lock (gate)
            {
                if (encKey == null) throw new InvalidOperationException(L.T("Les mots de passe sont verrouillés par un code. Déverrouille d'abord."));
                enc = (byte[])encKey.Clone();
                mac = (byte[])macKey.Clone();
            }
        }

        // ---------- sealing ----------

        static bool HasHeader(byte[] blob)
        {
            if (blob == null || blob.Length < HeaderLength + IvLength + 16 + MacLength) return false;
            for (int i = 0; i < Magic.Length; i++) if (blob[i] != Magic[i]) return false;
            return blob[Magic.Length] == Version;
        }

        internal static byte[] SealWith(byte[] enc, byte[] mac, byte[] plain)
        {
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = enc;
                aes.GenerateIV();
                byte[] cipher;
                using (ICryptoTransform t = aes.CreateEncryptor()) cipher = t.TransformFinalBlock(plain, 0, plain.Length);
                byte[] blob = new byte[HeaderLength + IvLength + cipher.Length + MacLength];
                Buffer.BlockCopy(Magic, 0, blob, 0, Magic.Length);
                blob[Magic.Length] = Version;
                Buffer.BlockCopy(aes.IV, 0, blob, HeaderLength, IvLength);
                Buffer.BlockCopy(cipher, 0, blob, HeaderLength + IvLength, cipher.Length);
                using (HMACSHA256 h = new HMACSHA256(mac))
                {
                    byte[] tag = h.ComputeHash(blob, 0, blob.Length - MacLength);
                    Buffer.BlockCopy(tag, 0, blob, blob.Length - MacLength, MacLength);
                }
                return blob;
            }
        }

        // length: how many bytes of blob are the sealed value (a password blob has one more).
        internal static byte[] OpenWith(byte[] enc, byte[] mac, byte[] blob, int length)
        {
            if (!HasHeader(blob) || length > blob.Length || length < HeaderLength + IvLength + 16 + MacLength || (length - HeaderLength - IvLength - MacLength) % 16 != 0)
                throw new CryptographicException("not a sealed value");
            byte[] tag = new byte[MacLength], expected;
            Buffer.BlockCopy(blob, length - MacLength, tag, 0, MacLength);
            using (HMACSHA256 h = new HMACSHA256(mac)) expected = h.ComputeHash(blob, 0, length - MacLength);
            if (!Same(tag, expected)) throw new CryptographicException("sealed value changed or wrong key");
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = enc;
                byte[] iv = new byte[IvLength];
                Buffer.BlockCopy(blob, HeaderLength, iv, 0, IvLength);
                aes.IV = iv;
                using (ICryptoTransform t = aes.CreateDecryptor())
                    return t.TransformFinalBlock(blob, HeaderLength + IvLength, length - HeaderLength - IvLength - MacLength);
            }
        }

        // Seals any bytes (a saved session). Needs the lock open.
        public byte[] Seal(byte[] plain)
        {
            byte[] enc, mac;
            Keys(out enc, out mac);
            try { return SealWith(enc, mac, plain); }
            finally { Wipe(enc); Wipe(mac); }
        }

        public byte[] Open(byte[] blob)
        {
            byte[] enc, mac;
            Keys(out enc, out mac);
            try { return OpenWith(enc, mac, blob, blob.Length); }
            finally { Wipe(enc); Wipe(mac); }
        }

        // Opens bytes that were sealed, and hands back anything else as it is (a session saved
        // while the lock was off).
        public byte[] OpenIfSealed(byte[] blob) { return HasHeader(blob) ? Open(blob) : blob; }

        // A password as it is stored in Credential Manager when the lock is on. One 0 byte is
        // added so the length is odd: a password stored without the lock is UTF-16 text, always
        // an even number of bytes, so the two can never be mixed up.
        public byte[] SealPassword(string password)
        {
            byte[] plain = Encoding.UTF8.GetBytes(password);
            try
            {
                byte[] body = Seal(plain);
                byte[] blob = new byte[body.Length + 1];
                Buffer.BlockCopy(body, 0, blob, 0, body.Length);
                return blob;
            }
            finally { Wipe(plain); }
        }

        public string OpenPassword(byte[] blob)
        {
            if (!IsSealedPassword(blob)) throw new CryptographicException("not a sealed password");
            byte[] enc, mac, plain = null;
            Keys(out enc, out mac);
            try
            {
                plain = OpenWith(enc, mac, blob, blob.Length - 1);
                return Encoding.UTF8.GetString(plain);
            }
            finally { Wipe(enc); Wipe(mac); Wipe(plain); }
        }

        // Whether a Credential Manager blob is a sealed password. Needs no key.
        public static bool IsSealedPassword(byte[] blob)
        {
            return blob != null && blob.Length % 2 == 1 && blob[blob.Length - 1] == 0 && HasHeader(blob);
        }

        // ---------- self check: the sealing itself, with made-up codes and nothing saved ----------

        public static string SelfCheck()
        {
            StringBuilder report = new StringBuilder();
            try
            {
                byte[] salt = new byte[16], enc, mac, enc2, mac2;
                using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                Derive("code de test", salt, out enc, out mac);
                report.AppendLine("making the key from a code took " + watch.ElapsedMilliseconds + " ms");
                Derive("autre code", salt, out enc2, out mac2);

                string[] samples = { "not-a-real-password", "pässwörd été ñ 密码 🔑", new string('x', 511) + "é", "" };
                bool round = true, odd = true, fits = true, fresh = true;
                foreach (string sample in samples)
                {
                    byte[] plain = Encoding.UTF8.GetBytes(sample);
                    byte[] body = SealWith(enc, mac, plain), again = SealWith(enc, mac, plain);
                    byte[] blob = new byte[body.Length + 1];
                    Buffer.BlockCopy(body, 0, blob, 0, body.Length);
                    if (Encoding.UTF8.GetString(OpenWith(enc, mac, blob, blob.Length - 1)) != sample) round = false;
                    if (!IsSealedPassword(blob)) odd = false;
                    if (blob.Length >= 2560) fits = false;
                    if (Same(body, again)) fresh = false;
                }
                report.AppendLine("seal and open give the same password (accents, 512 characters, empty): " + (round ? "ok" : "FAILED"));
                report.AppendLine("a sealed password has an odd length and is recognised: " + (odd ? "ok" : "FAILED"));
                report.AppendLine("a sealed 512-character password fits Credential Manager (2560 bytes): " + (fits ? "ok" : "FAILED"));
                report.AppendLine("sealing the same password twice gives different bytes: " + (fresh ? "ok" : "FAILED"));

                byte[] sealedOne = SealWith(enc, mac, Encoding.UTF8.GetBytes("not-a-real-password"));
                bool wrongKey = false, changed = true;
                try { OpenWith(enc2, mac2, sealedOne, sealedOne.Length); } catch (CryptographicException) { wrongKey = true; }
                for (int i = 0; i < sealedOne.Length; i++)
                {
                    byte[] copy = (byte[])sealedOne.Clone();
                    copy[i] ^= 0x01;
                    try { OpenWith(enc, mac, copy, copy.Length); changed = false; } catch (CryptographicException) { }
                }
                report.AppendLine("a wrong code can't open it: " + (wrongKey && !Same(CheckValue(mac), CheckValue(mac2)) ? "ok" : "FAILED"));
                report.AppendLine("a sealed password with any one byte changed is rejected: " + (changed ? "ok" : "FAILED"));
                report.AppendLine("a password stored without the lock is not taken for a sealed one: " + (!IsSealedPassword(Encoding.Unicode.GetBytes("DECKENC\u0001 looks like it")) && !IsSealedPassword(new byte[0]) ? "ok" : "FAILED"));
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.Message); }
            return report.ToString();
        }
    }
}
