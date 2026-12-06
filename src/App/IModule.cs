// Deck - what a module is. To add a tool to Deck: write a class that implements this in
// src\Modules\<Name>\ and add it to the list in DeckApp.CreateModules.
using System.Windows.Forms;

namespace Deck
{
    interface IModule
    {
        string Id { get; }      // short lower-case name: page id and settings prefix ("network")
        string Title { get; }   // shown in the sidebar
        string Glyph { get; }   // sidebar icon, a character from the "Segoe MDL2 Assets" font

        void Start(DeckApp app);   // once, when Deck starts
        void Stop();               // once, when Deck exits

        Control CreatePage();                              // the module's page; built again after a theme change
        void AddSettings(SettingsBuilder settings);        // its rows on the Settings page (may add none)
        void AddTrayItems(TrayMenu menu);                  // its entries in the tray menu (may add none)
    }

    // A module can ask for a dot next to its name in the sidebar (a timer is ready, say).
    interface INeedsAttention
    {
        bool NeedsAttention { get; }
    }
}
