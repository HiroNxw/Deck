// Deck - error log (data\error.log) and launch log (data\deck.log).
using System;
using System.IO;

namespace Deck
{
    static class Log
    {
        static readonly object Gate = new object();
        static int errors;
        public static string Dir = ".";

        public static void Error(string where, Exception ex)
        {
            if (errors++ > 200) return;
            Append("error.log", where + ": " + (ex == null ? "unknown error" : ex.ToString()));
        }

        public static void Note(string text) { Append("deck.log", text); }

        static void Append(string file, string text)
        {
            try
            {
                lock (Gate) File.AppendAllText(Path.Combine(Dir, file), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
            }
            catch { }
        }
    }
}
