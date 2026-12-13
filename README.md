# Autoclicker

A small, good-looking autoclicker and keyboard macro tool for Windows, made with games like Roblox in mind.

## Download

Get **Autoclicker-Setup.exe** from the [latest release](../../releases/latest) and run it.

- Installs just for you. No admin rights needed.
- Updates itself: when a new version is published here, the app asks if you want to update.
- Uninstall from Windows Settings > Apps > Autoclicker.

## Features

- **Click modes:** follow the mouse, a fixed spot, a sequence of points, or find an image on screen and click its center.
- **Keyboard macros:** record your keys with their real timing, or build steps by hand (press, hold, key down/up, type text, wait, click).
- **Speed:** clicks per second or a delay in ms, with hold-to-click and double click.
- **Timer:** start delay, run for X minutes, or stop at a time of day.
- **Humanize:** small random changes to timing and position.
- **Sessions:** save setups, export/import them, and auto-load one when a game comes to the front.
- **Runs in the background** from the tray, with global hotkeys (F6 start/stop by default).

## Build from source

Builds on Linux with Mono and MinGW (the result runs on the .NET Framework 4.8 that ships with Windows 10/11):

```bash
sudo apt install mono-mcs mono-devel binutils-mingw-w64-x86-64
(cd res && for r in app setup; do x86_64-w64-mingw32-windres --preprocessor=../tools/nopp.sh -i $r.rc -O res -o $r.res; done)
./build.sh
```

Output: `out/Autoclicker.exe` and `out/Autoclicker Setup.exe`.

## Publishing an update

1. Raise the version in `src/Common/AppInfo.cs`, `res/app.rc` and `res/setup.rc`.
2. Optionally write the notes in `release-notes/vX.Y.Z.md`.
3. Commit and run `tools/release.sh`. It pushes a `vX.Y.Z` tag, and GitHub Actions builds the installer and publishes the release.

Installed copies check the latest release every few hours and offer the update.
