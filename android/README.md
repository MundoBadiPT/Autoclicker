# Autoclicker for Android

A native Android app (Java, no libraries) in the same spirit as the Windows app.

- Taps and swipes go through an accessibility service (`ClickService`, `dispatchGesture`), the only way Android lets an app tap on other apps without root.
- The floating panel, spot picker and tap recorder are accessibility overlays, so no "draw over other apps" permission is needed.
- Click and Sequence mode get their taps from `Taps` (plain Java, checked by `tests/TapsCheck.java`): it decides what comes next on its own clock, and puts fast taps, and fingers that go down together, in one gesture. On the beat grid (`Beat`, the lines as text, and `BeatView`, `PadsView`) every step is counted from the start of the round, and a finger that goes down while another one is still held goes in the same gesture with its own start. Spots with a picture are looked for by `Engine.lookThenTap`; meanwhile the spots on their own clock go on.
- Picture mode (Android 11+) takes screenshots with `AccessibilityService.takeScreenshot` (`Looker`), finds the captured pictures with a sampled tolerance match in plain Java (`Finder`, searched at half size on big screens, pictures resized by the short side when the screen size differs) and taps the center. Pictures are boxed on a frozen screenshot (`CropView`) and saved as PNGs in `files/pictures`.
- Reactions (Android 11+): a macro can hold `Store.When` entries (picture, what to do, what happens after). While it runs, `Engine.watch` looks for their pictures with the same `Looker`; a hit pauses the macro between gestures (or inside a wait), runs the reaction, then the macro carries on or starts over. They stay on the phone: macro text and the Gallery don't carry them.
- Updates (`Updater`): reads the repo's releases from the GitHub API, picks the newest non-pre-release `android-vX.Y.Z` with an `Autoclicker-Android.apk` asset, downloads it to the cache and installs it with `PackageInstaller` (Android shows its confirm screen). Same signing key every release, so it installs over the old one. With the Gallery, the only internet use.
- Gallery (`Gallery`): reads `docs/macros/android.json` and `votes.json` from the repo; macros are `.acmacro` text files. **Share to Gallery** opens the `share-android-macro.yml` issue form with the macro filled in; `.github/workflows/gallery.yml` adds it. Macro text carries `# screen: WxH` so `Store.fit` can move spots to another screen size.
- Settings, spots, macros and the picture list are saved as JSON in SharedPreferences (`Store`).
- The UI is built in code (`Ui`) with the Windows app's 18 themes (`Pal`, generated from `src/Common/Theme.cs`).

- There are two versions (`productFlavors` in `app/build.gradle`): `github` is the APK on the Releases page, `play` is the one for Google Play ([GOOGLE_PLAY.md](../GOOGLE_PLAY.md)). `BuildConfig.PLAY` is what tells them apart: no updater, no Gallery, no internet permission, and `MainActivity.showConsent` before Accessibility.

## Build

```
cd android
./gradlew assembleGithubRelease
```

Needs JDK 17 and the Android SDK (platform 36). The APK is `app/build/outputs/apk/github/release/app-github-release.apk`, signed with the key in `keys/` (see `keys/README.md`).

CI (`.github/workflows/android.yml`) builds every push that touches `android/`. Branch builds go to the "Android test build" pre-release. On `main`, a new `versionName` in `version.properties` publishes an `android-vX.Y.Z` release (never marked latest, so the Windows updater isn't affected). The APK is also copied onto the latest Windows release (the updater ignores it), so `releases/latest/download/Autoclicker-Android.apk` always gives the newest Android build. Bump `versionCode` by 1 with every release.
