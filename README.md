# Autoclicker by MundoBadi

A small, good-looking autoclicker and keyboard macro tool for Windows, Android and Mac, made with games like Roblox in mind.

**Website:** https://mundobadipt.github.io/Autoclicker/ · **Guide:** [the Wiki](../../wiki)

## Download

**Windows, from the Microsoft Store:** **[Get Autoclicker](https://apps.microsoft.com/detail/9P63SNMG126L)**. No "Windows protected your PC" warning, and the Store updates it. New versions can arrive there a bit later.

**Windows, direct download:** get **Autoclicker-Setup.exe** from the [latest release](../../releases/latest) and run it.

- Installs just for you. No admin rights needed.
- Updates itself: when a new version is published here, the app asks if you want to update.
- Uninstall from Windows Settings > Apps > Autoclicker.
- New here? Press the **?** button at the bottom of the menu for a quick tutorial.

### Lite

**[Download Autoclicker-Lite.exe](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Lite.exe)** if you only need clicks: one tiny file, one simple window, no install. It never goes online. [How to use it](../../wiki/Lite).

### Android

**[Download Autoclicker-Android.apk](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Android.apk)** on your phone and open it. Android 7.0 or newer. (Every release also has it under **Assets**; Android versions have their own `android-v` releases too.)

- Turn it on in **Settings > Accessibility**: Android only lets apps tap for you that way. On Android 13+, if it says "Restricted setting", open **App info**, tap **⋮** and **Allow restricted settings** first.
- Click, Sequence and Macro modes (with tap recording), a floating panel over your games, and Volume Down to stop.
- **Sequences on a beat** (from 1.7): a grid with a line for every spot, up to 10 fingers at once, and pads to tap your moves in.
- **Sequences** (from 1.6) with two fingers at once, slides, spots on their own clock, spots that find a picture, and ready-made ones to start from.
- **Android Gallery** (from 1.3): get macros shared from phones, fitted to your screen, and share yours.
- **Updates itself** (from 1.2): checks GitHub for a new version and installs it after you confirm.
- **Picture mode** (Android 11+): capture a button once, and it taps it wherever it shows up on screen. Screenshots are checked on the phone and never saved or sent.
- **Reactions** (from 1.4, Android 11+): while a macro runs, it watches for a picture and reacts: tap it, play another macro, or stop.
- Source and build notes: [android/](android).

### Mac

**[Download Autoclicker-Mac.dmg](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Mac.dmg)** for any iMac or MacBook with macOS 13 or newer, Apple silicon or Intel.

- Click, Sequence and Macro modes (with recording), hotkeys over your game, and an emergency stop.
- The first time, macOS needs two OKs from you: **Open Anyway**, and the switch that lets it click. [Step by step](../../wiki/Getting-Started-Mac)

### iPhone and iPad

**[Autoclicker-iPhone.ipa](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-iPhone.ipa)** taps on **web games**, in its own browser. Apple doesn't let any app tap inside other apps, so it can't do more than that. It isn't in the App Store: a computer has to put it on your phone. [Step by step, and what to use for other apps](../../wiki/iPhone-Guide)

Source and build notes for both: [apple/](apple).

## Features

(On Windows. Mac, iPhone and Android have the parts listed above.)

- **Click modes:** follow the mouse, a fixed spot, all over an area, a sequence of points, or find an image on screen and click its center.
- **Keyboard & mouse macros:** record keys, clicks, drags and scrolls with their real timing, or build steps by hand (press, hold, type, wait, click, move, scroll, drag, repeat, if, counter, wait for a color or picture).
- **Smart clicking:** bursts, warm up and waves, press a key instead of clicking, click only when a color shows up, or only while you hold the key.
- **Sequences with a timeline:** see one round as a picture and drag the waits, add grids and circles of points, type texts, and play sequences inside sequences.
- **Sequences that think:** points that follow their button when it moves, things that play alongside in their own rhythm, a start and an end, groups that go on until a color shows, a rehearsal without clicks, and a report after every run.
- **Sequences on a beat:** a grid like a drum machine, up to 4 patterns and a song. Tap along and your taps land on it. Edit right on your game's screen, give a sequence its own key, and let smart waits follow your game's speed.
- **Loop finder:** do something a few times while recording, and it turns the repeat into a loop.
- **Places:** show it your game once and get a map of its screens. It then plays the whole map by itself, with a timer for each place, finds its own way from any screen, closes pop-ups and takes another way when one fails.
- **Circuit:** see your macro as blocks and wires, or start from 8 ready-made ones. Try it with a ghost run that clicks nothing, rewind a real run with what your screen looked like, change numbers while it runs, stress test it before you leave it alone, and share a run as a GIF.
- **30 macros per session,** each with its own name, hotkey, note, tag and star. Type to search them. Drag steps to reorder them, pick several with Ctrl or Shift, and fold steps into named groups.
- **Logic blocks:** if / else, loops, waits, variables, reading numbers on screen, and steps that run when you're away (when idle).
- **Quick search:** press **Ctrl+K** and type to jump to any setting, macro, session, theme or action. The whole app works with the keyboard alone.
- **Dry run and Spots:** see where clicks would land, without clicking.
- **Pause / Resume** with F9, and a **mini mode** that stays on top of your game.
- **Speed:** clicks per second or a delay in ms, with hold-to-click and double click.
- **Timer and stops:** start delay, run for X minutes, stop at a time of day, stop when a picture appears, or stop when the game closes (off unless you turn it on). Each macro can have its own limits too.
- **Humanize:** natural curved mouse moves (Jump, Quick, Natural, Slow), small random changes to timing and position, and short breaks.
- **Spots that stay put:** spots follow the game window during a run, and move to fit when your screen size changes.
- **Keeps the PC awake** while a macro runs.
- **Sessions:** save setups, export/import them, and auto-load one when a game comes to the front.
- **Runs in the background** from the tray, with global hotkeys (F6 start/stop by default).
- **Updates itself** from this repo's releases (every 30 min, hour, day or never), and never interrupts a running macro: choose "After this run".
- **Backup and restore** of all sessions, pictures and settings in one .zip, plus a **daily automatic backup** (the last 7 are kept, restore with one click).
- **Image folders:** organize pictures, hide ones you don't need right now, and each session remembers its own set. Click one copy or every copy on screen.

## Stay safe

- **Emergency stop:** push the mouse into the top-left corner of your main screen and everything stops, even if the hotkey isn't working.
- **Speed cap:** 200 clicks per second at most, with a warning above 20.
- **Recommended speeds** are built in (the Recommended button on the Speed card). For Roblox, stay at **20 clicks per second or less**. Faster than that is outside what a human can do and is what games flag.
- **Play fair.** Many online games don't allow autoclickers or macros, and some ban for it. Check each game's rules before you use it. You are responsible for how you use this tool.

## Privacy

Autoclicker only goes online to check this repository for updates (you can change how often, or turn it off, in Settings) and when you press Report a bug, which opens a GitHub issue you can read before posting. It never sends your keys, clicks or screen anywhere. See [SECURITY.md](SECURITY.md) for how to check that your download is genuine.

## Build from source

Builds on Linux with Mono and MinGW (the result runs on the .NET Framework 4.8 that ships with Windows 10/11):

```bash
sudo apt install mono-mcs mono-devel binutils-mingw-w64-x86-64
(cd res && for r in app setup lite; do x86_64-w64-mingw32-windres --preprocessor=../tools/nopp.sh -i $r.rc -O res -o $r.res; done)
./build.sh
```

Output: `out/Autoclicker.exe`, `out/Autoclicker Setup.exe` and `out/Autoclicker-Lite.exe`.

## Editing the Wiki

The Wiki's pages live in [wiki/](wiki). Change them there and push to `main`: the **Publish the Wiki** workflow copies them to the [Wiki](../../wiki).

## Publishing an update

1. Raise the version in `src/Common/AppInfo.cs`, `res/app.rc` and `res/setup.rc`.
2. Write the notes in `release-notes/vX.Y.Z.md` (optional).
3. Push to `main`. GitHub Actions builds the installer and, if that version has no release yet, publishes it with `Autoclicker-Setup.exe` attached.

Installed copies check the latest release every few hours and offer the update.

## License

[MIT](LICENSE). Copyright (c) 2026 MundoBadi. Provided "as is", without warranty of any kind: the author is not responsible for bans, lost progress or anything else that happens while using it.
