# Deck

One small tray app for your own tools. It has a sidebar window, a tray icon and a shared look, and each tool is a module.

| Module | What it does |
| --- | --- |
| **Network** | Pings your router and the internet every second, logs it, shows the ping in the tray icon and lists lag spikes. (The former Lag Monitor.) |
| **Riot accounts** | Saves your Riot accounts and signs the Riot Client in to one with a click. Can open a game afterwards. |
| **Timers** | Reminders with a Windows notification and a sound. Ready-made timers for the game ROB RUN: settlement tax (1 hour) and grow table (time worked out from the table's modifications). |

Each module can be switched off in Settings > Modules. A module that is off does nothing in the background and is hidden from the sidebar and the tray menu.

The interface is in French. Code and comments are in English.

## Install

Download `Deck.exe` from the [latest release](https://github.com/HiroNxw/Deck/releases/latest) and run it. It installs itself for your Windows account (no administrator rights), adds a Start menu entry and shows up in Windows' list of installed apps, where it can be uninstalled.

Windows SmartScreen warns the first time because the exe isn't signed: More info > Run anyway.

## Updates

Deck looks for a new release when it starts and once a day, and tells you when there is one. Nothing is installed until you click: Paramètres > À propos > Installer. The download comes only from this repository's releases and is checked against the SHA-256 published with it. Settings and saved accounts are not touched.

## Build

```
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This compiles `src\` into `Deck.exe` with the C# compiler that ships with Windows. Nothing to install, no packages, no downloads. The compiler is C# 5, so the code avoids newer syntax (`?.`, `$"..."`, `=>` members). The fonts are built into the exe, so `Deck.exe` is the whole program.

A copy that sits in its source folder (next to `build.ps1`) runs in place with its settings in `data\`, and is updated by building, not from GitHub. Exit Deck from its tray icon before rebuilding.

## Releasing a new version

1. Set the version in `src\App\Info.cs`, commit and push.
2. Make the tag with the same number, either way:
   - on github.com: Releases > Draft a new release, type the tag (`v1.2.0`), Publish release;
   - or `git tag v1.2.0` and `git push origin v1.2.0`.

GitHub then builds `Deck.exe` from the source and attaches it to the release (`.github\workflows\release.yml`), which takes about a minute. Installed copies offer the update after that.

## Where things are

```
src\App\                 entry point, app, settings file, install, updates, startup, logging, Windows API calls
src\Ui\                  theme, controls, main window, settings page, dialogs
src\Modules\Network\     the lag monitor
src\Modules\Riot\        the account switcher
src\Modules\Timers\      reminders
assets\fonts\            the Geist font files, built into the exe

Installed copy:
  %LocalAppData%\Programs\Deck\Deck.exe   the program
  %LocalAppData%\Deck\                     its data
Copy in the source folder: data\ next to Deck.exe

Data:
  settings.ini           every setting ("app.", "network.", "riot.", "timers." keys)
  logs\netlog_*.csv      one ping log per day
  error.log              unexpected errors, if any
  deck.log               one line per launch (by Windows or by hand)
```

## Adding a module

1. Create `src\Modules\<Name>\<Name>Module.cs` with a class that implements `IModule` (`src\App\IModule.cs`): an id, a title, an icon, `Start`/`Stop`, a page, and optionally settings rows and tray menu entries.
2. Add it to `CreateModules` in `src\App\DeckApp.cs`.

Build pages from the controls in `src\Ui\Controls.cs` (`Btn`, `Switch`, `TextInput`, `Txt`) and take every colour from `Theme`, so the page follows light/dark and the accent colour.

## Start with Windows

Windows keeps two records per startup app: the command (registry `Run` key) and an on/off record (`StartupApproved`, what Task Manager's Startup apps page edits). Lag Monitor only wrote the first, and on this PC Windows never launched it. Deck writes both, repairs them at every launch, and Settings shows when Windows last started it. `data\deck.log` has the history.

## Riot accounts: how it works and what it touches

- **Passwords** are stored only in Windows Credential Manager (entries named `Deck:<nickname>`), encrypted by Windows for your Windows account on this PC. They are never written to `settings.ini` or any log.
- **Signing in** uses Windows UI Automation to set the username and password on the Riot Client's own sign-in form and press its button. No keystrokes are simulated. It refuses a password box that isn't masked, and does nothing while a Riot game is running.
- **Closing programs**: only the Riot Client from the folder Riot's install records name, and Riot games from Riot's game folders or by their known exe names.
- **Network**: this module makes no connections. Deck as a whole sends the pings and asks GitHub for the latest release, nothing else.
- **Limit worth knowing**: anything running under your Windows account can read Credential Manager. That is the trade-off for one-click switching.
- **Remembered sign-in**: before starting the client, Deck removes the saved-login block (`psl`) from the client's own `RiotGamesPrivateSettings.yaml`. Otherwise a client with "Stay signed in" would go straight back to the old account. The rest of that file, including the entry that marks this PC as a known device, is left as it was.
- If Riot asks for a captcha or a code after the password, you complete it yourself. "Stay signed in" is always left unticked.
- Settings > Riot accounts > **Run check** tells you whether Deck can see the sign-in screen, without touching any password.

To remove everything: uninstall Deck from Windows' installed apps and switch on "Supprimer aussi mes réglages, journaux et comptes Riot". Saved accounts can also be removed by hand in Credential Manager > Windows Credentials (entries named `Deck:`).

## Credits

The interface is set in [Geist](https://vercel.com/font) (Vercel, SIL Open Font License, see `assets\fonts\Geist-OFL.txt`). The three font files are built into the exe and loaded for Deck only; nothing is installed in Windows.

The Riot module follows the method of [AccountSwitcher](https://github.com/ahizechi/AccountSwitcher) by ahizechi (MIT, see `LICENSE-AccountSwitcher.txt`), rewritten in C# without its updater and installer. Deck is not made or endorsed by Riot Games.
