# Deck

One small tray app for your own tools. It has a sidebar window, a tray icon and a shared look, and each tool is a module.

| Module | What it does |
| --- | --- |
| **Network** | Pings your router, the internet and optionally a game server every second, logs it, lists lag spikes and says whether they come from your own network or from beyond it. (The former Lag Monitor.) |
| **Riot accounts** | Saves your Riot accounts and signs the Riot Client in to one with a click, a tray entry or a keyboard shortcut. With a password, or without one from a saved session. Optional code that encrypts what is saved. |
| **Timers** | Reminders with a notification card (restart or snooze buttons), a sound, an optional Discord mention, a keyboard shortcut to restart and an optional always-on-top countdown. Ready-made timers for the game ROB RUN. |
| **ROB RUN** | For the game ROB RUN, from what you type in (nothing is read from the game): calculators for what your plants, your laboratory and your settlements bring in per hour and until the server wipe, a chart of what a settlement purchase costs against what it brings in, and a countdown to the wipe that stops the timers when it comes. The game's figures are in `src\Modules\RobRun\RobRunCalc.cs`, with where they come from. |
| **Audio** | Lists playback and recording devices and makes one the Windows default with a click or a shortcut. |
| **Games** | A short list of shortcuts to start games and programs. |
| **System** | Processor, memory and graphics card load and the graphics card temperature, while its page is open. |

Each module can be switched off in Settings > Modules. A module that is off does nothing in the background and is hidden from the sidebar and the tray menu.

The interface is in French or English (Settings > Langue). Code and comments are in English.

## Projects that do these things better

Deck is a personal all-in-one. Several of its modules are small versions of what established open-source projects do more completely. If one module is all you need, use the real thing:

| Deck module | Project | What it adds |
| --- | --- | --- |
| Audio | [SoundSwitch](https://github.com/Belphemur/SoundSwitch) | Profiles, per-app rules, banners, recording device hotkeys |
| Games | [Playnite](https://playnite.link) | A full game library: store imports, covers, play time, emulators |
| Riot accounts (saved sessions) | [TcNo Account Switcher](https://github.com/TCNOco/TcNo-Acc-Switcher) | The same password-free method for Steam, Epic, Battle.net and many more |
| Riot accounts (passwords) | [AccountSwitcher](https://github.com/ahizechi/AccountSwitcher) | The app the password method follows |
| System | Windows Task Manager | The same numbers, always available |

No code from these projects is used. Deck calls the same Windows functions with its own code.

## Games with anti-cheat

Deck is built to stay out of every game's way:

- It never reads or writes a game's memory, never injects anything into another program and never draws inside one. The notification card and the countdown are ordinary windows.
- It never sends keys or clicks to a game. Shortcuts are registered with Windows (`RegisterHotKey`), the way media keys are; Deck does not watch the keyboard.
- It opens no process except the Riot Client's and Riot games', by name, and only to close them when you switch account. Every other program, including other games and their anti-cheat, is never opened.
- It installs no driver and never asks for administrator rights. That is why there is no processor temperature: the tools that show it load a kernel driver (WinRing0) that Microsoft Defender flags as vulnerable and that anti-cheat software can refuse.
- The game shortcuts only ask Windows to start what you listed, like a double-click, and read the file's icon like Explorer does.

No program can promise how a given anti-cheat judges it. What can be said is that Deck does none of the things anti-cheat looks for.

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

1. Set the version in `src\App\Info.cs`, add a section for it at the top of `src\App\WhatsNew.cs` (shown once to everyone after they update), commit and push.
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
src\Modules\RobRun\      calculators and server wipe countdown for ROB RUN
src\Modules\Audio\       the audio device switcher
src\Modules\Launcher\    the game shortcuts
src\Modules\Stats\       system load
assets\fonts\            the Geist font files, built into the exe

Installed copy:
  %LocalAppData%\Programs\Deck\Deck.exe   the program
  %LocalAppData%\Deck\                     its data
Copy in the source folder: data\ next to Deck.exe

Data:
  settings.ini           every setting (keys start with "app." or a module's id)
  riot-sessions\         saved Riot sign-in sessions, encrypted (only if you use them)
  backups\               the last 10 copies of settings.ini, one per start (Settings > Restaurer)
  logs\netlog_*.csv      one ping log per day
  error.log              unexpected errors, if any
  deck.log               one line per launch (by Windows or by hand)
```

## Adding a module

1. Create `src\Modules\<Name>\<Name>Module.cs` with a class that implements `IModule` (`src\App\IModule.cs`): an id, a title, an icon, `Start`/`Stop`, a page, and optionally settings rows and tray menu entries.
2. Add it to `CreateModules` in `src\App\DeckApp.cs`.

Build pages from the controls in `src\Ui\Controls.cs` (`Btn`, `Switch`, `TextInput`, `Txt`) and take every colour from `Theme`, so the page follows light/dark and the accent colour.

## Screens and languages

Deck is drawn for the scaling of the screen it is on (100%, 175%...), so it stays sharp when moved between screens; the tray menu, the notification card and the countdown each take the scaling of their own screen. Every interface text is written in French in the code inside `L.T("…")`, and `src\App\LangEnglish.cs` holds the English for each one.

## Self check

`Deck.exe --snapshot <folder>` saves a picture of every page and dialog and a few text reports into `<folder>` and exits, without touching your settings or accounts. Add `--scale 1.75` for a 175% screen, `--lang en` for English, `--screens` to move the real window across your screens.

## Start with Windows

Windows keeps two records per startup app: the command (registry `Run` key) and an on/off record (`StartupApproved`, what Task Manager's Startup apps page edits). Lag Monitor only wrote the first, and on this PC Windows never launched it. Deck writes both, repairs them at every launch, and Settings shows when Windows last started it. `data\deck.log` has the history.

## Riot accounts: how it works and what it touches

- **Passwords** are stored only in Windows Credential Manager (entries named `Deck:<nickname>`), encrypted by Windows for your Windows account on this PC. They are never written to `settings.ini` or any log.
- **Signing in** uses Windows UI Automation to set the username and password on the Riot Client's own sign-in form and press its button. No keystrokes are simulated. It refuses a password box that isn't masked, and does nothing while a Riot game is running.
- **Closing programs**: only the Riot Client from the folder Riot's install records name, and Riot games from Riot's game folders or by their known exe names.
- **Network**: this module makes no connections. Deck as a whole sends the pings, asks GitHub for the latest release and, only if you fill in a Discord webhook, posts timer reminders to it. Nothing else.
- **Limit worth knowing**: anything running under your Windows account can read Credential Manager. That is the trade-off for one-click switching.
- **Remembered sign-in**: before starting the client, Deck removes the saved-login block (`psl`) from the client's own `RiotGamesPrivateSettings.yaml`. Otherwise a client with "Stay signed in" would go straight back to the old account. The rest of that file, including the entry that marks this PC as a known device, is left as it was.
- **Without a password**: an account can instead keep a copy of the files in which the Riot Client remembers a sign-in ("Stay signed in"), and put that copy back to switch. Nothing is typed and no password is stored. The copy is as good as the password while the session lasts, so it is encrypted by Windows for your account (and by the code lock when it is on) in `riot-sessions\`. Deck refreshes the copy when you switch away, on the assumption that the client is still signed in to the account Deck put there; if you sign in to another account by hand in between, save that account's session again.
- **Code lock** (Settings > Riot accounts): saved passwords and sessions are also encrypted with a key made from a code you choose (PBKDF2-HMAC-SHA256, 200,000 rounds, then AES-256 with an HMAC). The code is stored nowhere and is asked once per Deck session. A long phrase protects against a program that copies the saved data; a short PIN only against someone at your keyboard. A forgotten code cannot be recovered: the locked accounts have to be added again.
- If Riot asks for a captcha or a code after the password, you complete it yourself. "Stay signed in" is always left unticked.
- Settings > Riot accounts > **Vérifier** tells you whether Deck can see the sign-in screen, without touching any password.

To remove everything: uninstall Deck from Windows' installed apps and switch on "Supprimer aussi mes réglages, journaux et comptes Riot". Saved accounts can also be removed by hand in Credential Manager > Windows Credentials (entries named `Deck:`).

## Licence

Deck is released under the MIT licence (see `LICENSE`). The Geist font files keep their own licence, the SIL Open Font License (`assets\fonts\Geist-OFL.txt`).

## Code signing policy

Deck's releases are not signed yet, which is why Windows SmartScreen warns the first time. The project intends to apply to the SignPath Foundation programme for open-source projects. If it is accepted, releases will use free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org), and SignPath Foundation will appear as the publisher.

- **How releases are built**: only by GitHub Actions (`.github\workflows\release.yml`), from the tagged source in this repository, with the compiler that ships with Windows. Nothing is built or uploaded by hand.
- **Team roles**: committer, reviewer and approver of every release: [HiroNxw](https://github.com/HiroNxw), the owner of this repository. Changes from anyone else come in as pull requests and are reviewed before they are merged.
- **Checking a download**: each release carries `Deck.exe.sha256`, and the in-app updater refuses a download that doesn't match it.

## Privacy

Deck has no account, no analytics and no telemetry. It connects to the internet only for these, and nothing else:

- **Pings** to your router and to the addresses set in Settings (by default `1.1.1.1`), for the lag monitor.
- **Update check**: it asks GitHub's public API for the latest release of this repository at startup and once a day, and downloads the new version from GitHub when you choose to install it. No information about you or your PC is sent beyond what any web request carries (your IP address, and "Deck" with its version number). Settings > À propos turns the automatic check off.
- **Discord**: only if you fill in a webhook address, the name of a timer that ran out is posted to it.

Saved passwords, sessions and settings stay on your PC.

## Credits

The interface is set in [Geist](https://vercel.com/font) (Vercel, SIL Open Font License, see `assets\fonts\Geist-OFL.txt`). The three font files are built into the exe and loaded for Deck only; nothing is installed in Windows.

The Riot module's password method follows [AccountSwitcher](https://github.com/ahizechi/AccountSwitcher) by ahizechi (MIT, see `LICENSE-AccountSwitcher.txt`), rewritten in C# without its updater and installer. The other projects Deck's modules are modelled on are listed under "Projects that do these things better". Deck is not made or endorsed by Riot Games.
