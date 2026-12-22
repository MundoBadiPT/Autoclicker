# For maintainers

Notes for the people who run this repository.

## Publish a Windows update

1. Raise the version in `src/Common/AppInfo.cs`, `res/app.rc` and `res/setup.rc`.
2. Write the notes in `release-notes/vX.Y.Z.md`.
3. Push to `main`. GitHub Actions builds `Autoclicker-Setup.exe` and `Autoclicker-Portable.exe` and publishes the release (only if that version has no release yet).
4. Installed copies see it at their next check and offer the update.

## Publish a Lite update

1. Raise the version in `src/Lite/LiteInfo.cs` and `res/lite.rc`. Lite has its own version.
2. It goes out with the next Windows release. (If the latest release has no `Autoclicker-Lite.exe` yet, a push to `main` adds it.)

## Publish a Mac and iPhone update

1. Raise `MARKETING_VERSION`, and add 1 to `CURRENT_PROJECT_VERSION`, in `apple/Version.xcconfig`.
2. Push to `main`. CI publishes one `mac-vX.Y.Z` release with both apps, and copies them onto the latest Windows release.

No Mac needed: GitHub's Macs build and test it. See [apple/README.md](https://github.com/MundoBadiPT/Autoclicker/blob/main/apple/README.md).

## Publish an Android update

1. Raise `versionName` and add 1 to `versionCode` in `android/version.properties`.
2. Push to `main`. CI publishes an `android-vX.Y.Z` release and copies the APK onto the latest Windows release, so [releases/latest/download/Autoclicker-Android.apk](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Android.apk) always gives the newest build.

## Approve a shared macro

Shared macros arrive as **"Share a macro"** issues. The **Add shared macros to the Gallery** workflow does the rest.

1. **Your own:** added as soon as you open the issue. Edit the issue to update it.
2. **Someone else's:** download the `.acsession` file, open it in Autoclicker and read every step. Then add the label **`gallery: approved`**.
3. **A new version later:** check it again, then remove and add the label again. The author's own edits are never published by themselves.
4. If something is wrong (no file, not a session file, a session that does nothing), the workflow says so on the issue and changes nothing.

## Choose who can verify

1. Edit [`.github/gallery-verifiers.txt`](https://github.com/MundoBadiPT/Autoclicker/blob/main/.github/gallery-verifiers.txt): one GitHub login per line.
2. A macro is **✓ Verified** when one of them gives it a 👍 and none of them gives it a 👎.
3. **Count Gallery votes** runs every hour and writes the totals to `docs/macros/votes.json`.

## Game pages

Add tips and a rules note for a game in [`docs/macros/games.json`](https://github.com/MundoBadiPT/Autoclicker/blob/main/docs/macros/games.json), keyed by the game's name in lower case with dashes (`Any Roblox game` is `any-roblox-game`).

## More detail

1. [docs/macros/README.md](https://github.com/MundoBadiPT/Autoclicker/blob/main/docs/macros/README.md): every Gallery field (`version`, `window`, `health`...)
2. [android/README.md](https://github.com/MundoBadiPT/Autoclicker/blob/main/android/README.md): building the Android app
3. [SIGNING.md](https://github.com/MundoBadiPT/Autoclicker/blob/main/SIGNING.md): code signing for the GitHub download (the warning fades as reputation builds)
4. [STORE.md](https://github.com/MundoBadiPT/Autoclicker/blob/main/STORE.md): Microsoft Store release, the way to have no SmartScreen warning at all
5. [README.md](https://github.com/MundoBadiPT/Autoclicker#build-from-source): building the Windows app from source
