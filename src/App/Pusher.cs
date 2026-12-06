// Deck - sends a message to a Discord channel through a webhook, so a reminder also reaches you
// away from the PC. A webhook is an address a Discord server gives out for one channel (Channel
// settings > Integrations > Webhooks): whoever has it can post there and nothing else.
//
// Apart from the update check this is the only place Deck sends anything over the internet, and
// only when a webhook address is filled in.
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace Deck
{
    static class Pusher
    {
        static Pusher() { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }   // TLS 1.2

        // What is wrong with a webhook address, or null when it looks like one of Discord's.
        public static string Check(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return L.T("L'adresse doit commencer par https://");
            string host = u.Host.ToLowerInvariant();
            bool discord = host == "discord.com" || host == "discordapp.com" || host.EndsWith(".discord.com", StringComparison.Ordinal);
            if (!discord || !u.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal)) return L.T("Ce n'est pas une adresse de webhook Discord (https://discord.com/api/webhooks/…).");
            return null;
        }

        // A Discord user ID is a long number (Settings > Advanced > Developer Mode, then right-click
        // your name > Copy User ID).
        public static bool IsUserId(string id)
        {
            if (id.Length < 15 || id.Length > 21) return false;
            foreach (char c in id) if (c < '0' || c > '9') return false;
            return true;
        }

        // Posts "title: text" to the webhook, mentioning userId when given. Returns at once;
        // done gets null on success or what went wrong, on a background thread (may be null).
        public static void Send(string url, string userId, string title, string text, Action<string> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string problem = null;
                try
                {
                    problem = Check(url);
                    if (problem == null) Post(url, userId, title, text);
                }
                catch (WebException ex)
                {
                    HttpWebResponse r = ex.Response as HttpWebResponse;
                    problem = r != null ? "Discord: " + (int)r.StatusCode + " " + r.StatusDescription : ex.Message;
                }
                catch (Exception ex) { problem = ex.Message; }
                if (problem != null) Log.Note("discord: " + problem);
                if (done != null) done(problem);
            });
        }

        static void Post(string url, string userId, string title, string text)
        {
            bool mention = IsUserId(userId);
            string content = (mention ? "<@" + userId + "> " : "") + "**" + title + "** " + text;
            // allowed_mentions: only that one user can be pinged, whatever a timer is called.
            string json = "{\"content\":" + Json(content) + ",\"allowed_mentions\":{\"parse\":[],\"users\":[" + (mention ? "\"" + userId + "\"" : "") + "]}}";
            byte[] body = Encoding.UTF8.GetBytes(json);
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = "application/json";
            request.UserAgent = "Deck/" + Info.Version;
            request.Timeout = 15000;
            request.ContentLength = body.Length;
            using (Stream s = request.GetRequestStream()) s.Write(body, 0, body.Length);
            using (request.GetResponse()) { }
        }

        static string Json(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }
    }
}
