// Deck - updates. Asks GitHub for the latest release of Info.Repo and, when the user says so,
// installs it: downloads Deck.exe from that release, checks it against the SHA-256 published
// next to it, puts it in place of the running exe and starts it.
//
// Nothing is ever installed without a click, and only files from that one repository's release
// downloads are accepted. This is the only place Deck talks to a server besides the pings.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Deck
{
    class Release
    {
        public string Version = "";   // "1.2.0"
        public string ExeUrl = "";    // Deck.exe in that release
        public string HashUrl = "";   // Deck.exe.sha256 in that release
    }

    static class Updater
    {
        static Updater()
        {
            // GitHub needs TLS 1.2, which this .NET version doesn't switch on by itself.
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        }

        static HttpWebRequest Request(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Deck/" + Info.Version;
            request.Accept = "application/vnd.github+json, */*";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            return request;
        }

        static string Text(string url)
        {
            using (WebResponse response = Request(url).GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        // progress gets how much has arrived, from 0 to 1 (may be null).
        static void Download(string url, string file, Action<float> progress)
        {
            using (WebResponse response = Request(url).GetResponse())
            using (Stream from = response.GetResponseStream())
            using (FileStream to = File.Create(file))
            {
                long total = response.ContentLength, done = 0;
                byte[] buffer = new byte[32 * 1024];
                int n;
                while ((n = from.Read(buffer, 0, buffer.Length)) > 0)
                {
                    to.Write(buffer, 0, n);
                    done += n;
                    if (progress != null && total > 0) progress(Math.Min(1f, (float)done / total));
                }
            }
        }

        // The latest release on GitHub. Throws when GitHub can't be reached or there is none.
        public static Release Latest()
        {
            string json = Text("https://api.github.com/repos/" + Info.Repo + "/releases/latest");
            Match tag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9]+(\\.[0-9]+)*)\"");
            if (!tag.Success) throw new InvalidOperationException(L.T("Réponse inattendue de GitHub."));
            Release release = new Release();
            release.Version = tag.Groups[1].Value;
            string ours = "https://github.com/" + Info.Repo + "/releases/download/";
            foreach (Match m in Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
            {
                string url = m.Groups[1].Value;
                if (!url.StartsWith(ours, StringComparison.Ordinal)) continue;
                if (url.EndsWith("/Deck.exe", StringComparison.Ordinal)) release.ExeUrl = url;
                else if (url.EndsWith("/Deck.exe.sha256", StringComparison.Ordinal)) release.HashUrl = url;
            }
            return release;
        }

        // "1.2.0" is newer than "1.1.5": compared number by number.
        public static bool IsNewer(string candidate, string current)
        {
            string[] a = candidate.Split('.'), b = current.Split('.');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = 0, y = 0;
                if (i < a.Length) int.TryParse(a[i], out x);
                if (i < b.Length) int.TryParse(b[i], out y);
                if (x != y) return x > y;
            }
            return false;
        }

        // Installs release over exe (the running program) and starts the new one. The caller
        // exits right after. workDir is where the download is kept meanwhile.
        public static void Install(Release release, string exe, string workDir, Action<float> progress)
        {
            if (release.ExeUrl.Length == 0 || release.HashUrl.Length == 0) throw new InvalidOperationException(L.T("Cette version n'a pas de fichier à installer."));
            Directory.CreateDirectory(workDir);
            string fresh = Path.Combine(workDir, "Deck.exe.download");
            Download(release.ExeUrl, fresh, progress);

            string expected = Text(release.HashUrl).Trim().ToLowerInvariant();
            if (expected.Length < 64 || Sha256(fresh) != expected.Substring(0, 64))
            {
                File.Delete(fresh);
                throw new InvalidOperationException(L.T("Le téléchargement est incomplet ou a été modifié. Réessaie."));
            }

            // Windows lets a running exe be renamed, so the new one can take its name.
            string old = exe + ".old";
            try { File.Delete(old); } catch { }
            File.Move(exe, old);
            try { File.Move(fresh, exe); }
            catch
            {
                File.Move(old, exe);
                throw;
            }
            Process.Start(exe, Program.UpdatedArgument);
        }

        // Self check: asks GitHub for the latest release, downloads its exe to a temporary file
        // and compares it with the published SHA-256. Installs nothing.
        public static string SelfCheck()
        {
            StringBuilder report = new StringBuilder();
            string file = Path.Combine(Path.GetTempPath(), "deck-update-check-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                Release latest = Latest();
                report.AppendLine("latest release: " + latest.Version + " (this build is " + Info.Version + ", newer: " + IsNewer(latest.Version, Info.Version) + ")");
                int calls = 0;
                float last = 0;
                bool ordered = true;
                Download(latest.ExeUrl, file, delegate(float f) { calls++; if (f < last) ordered = false; last = f; });
                string expected = Text(latest.HashUrl).Trim().ToLowerInvariant();
                report.AppendLine("download: " + new FileInfo(file).Length + " bytes, progress reported " + calls + " times, ended at " + Math.Round(last * 100) + "%, always increasing: " + ordered);
                report.AppendLine("matches the published SHA-256: " + (expected.Length >= 64 && Sha256(file) == expected.Substring(0, 64) ? "ok" : "FAILED"));
            }
            catch (Exception ex) { report.AppendLine("FAILED: " + ex.Message); }
            finally
            {
                try { File.Delete(file); } catch { }
            }
            return report.ToString();
        }

        // After an update: removes the previous exe left next to the new one.
        public static void CleanUp(string exe)
        {
            try { File.Delete(exe + ".old"); } catch { }
        }

        static string Sha256(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
            {
                StringBuilder hex = new StringBuilder();
                foreach (byte b in sha.ComputeHash(stream)) hex.Append(b.ToString("x2"));
                return hex.ToString();
            }
        }
    }
}
