// Deck - the version and where releases come from. The version here is the one place to change
// for a new release: it ends up in the exe's properties and must match the release tag ("v1.1.0").
using System.Reflection;

[assembly: AssemblyTitle("Deck")]
[assembly: AssemblyProduct("Deck")]
[assembly: AssemblyVersion(Deck.Info.Version + ".0")]
[assembly: AssemblyFileVersion(Deck.Info.Version + ".0")]
[assembly: AssemblyInformationalVersion(Deck.Info.Version)]

namespace Deck
{
    static class Info
    {
        public const string Version = "1.1.0";

        // The GitHub repository whose releases the app installs updates from.
        public const string Repo = "HiroNxw/Deck";
    }
}
