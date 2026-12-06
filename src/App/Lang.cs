// Deck - the interface language. The interface is written in French in the code; L.T
// returns the English text instead when the language is English. A text without a translation
// stays in French.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Deck
{
    static partial class L
    {
        public static readonly string[] Codes = { "fr", "en" };
        public static readonly string[] Names = { "Français", "English" };

        public static string Code = "fr";

        public static string T(string french)
        {
            if (Code == "fr") return french;
            string english;
            return English.TryGetValue(french, out english) ? english : french;
        }

        // The language of Windows itself, for the first start: French, otherwise English.
        public static string OfWindows()
        {
            return CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "fr" ? "fr" : "en";
        }

        // Dates and decimal commas follow the language.
        public static CultureInfo Culture() { return new CultureInfo(Code == "fr" ? "fr-FR" : "en-GB"); }
    }
}
