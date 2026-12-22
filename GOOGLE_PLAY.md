# Google Play

The Android app has a version for Google Play. It's the same app, built from the same code, with what Google's rules ask for.

## How the Google Play version differs

| | APK from GitHub | Google Play |
|---|---|---|
| App id | `com.mundobadipt.autoclicker` | `com.mundobadi.autoclicker` |
| Updates | Updates itself from GitHub | Google Play updates it ([an app there may not update itself](https://support.google.com/googleplay/android-developer/answer/16559646)) |
| Gallery | Yes | No. Macros can still be copied and pasted as text |
| Internet permission | Yes | None, so nothing can leave the phone |
| Accessibility | A card explains it | A screen of its own asks for a yes first ([required](https://support.google.com/googleplay/android-developer/answer/10964491)) |
| Signed with | The key in `android/keys` | Google's key. The bundle is uploaded with a private upload key that is **not** in this repo |

- **The app id is for good.** Once the first bundle is uploaded it can't change. It's a different one on purpose: Google signs
  with another key, so with the same id a phone that has the GitHub APK couldn't install the one from Google Play.
- A phone can have both. They don't share settings: **Copy as text** and **Paste macro** move macros across.
- The consent text (`MainActivity.showConsent`) and [PRIVACY.md](PRIVACY.md) have to stay true. When the app starts using
  Accessibility for something new, change both, record the video again and fill in the declaration again.

## The files

**Actions > Google Play** runs on every branch that changes the Android app. It builds the bundle, checks that the updater,
the Gallery and the internet permission aren't in it, tries it on an Android 16 emulator, films the video Google asks for and
takes the store pictures. It puts them in `google-play-files.zip` on the
[Android test build](https://github.com/MundoBadiPT/Autoclicker/releases/tag/android-test-build) pre-release.

The bundle in there isn't signed yet. Sign it with the upload key:

```
jarsigner -keystore upload-key.jks -sigalg SHA256withRSA -digestalg SHA-256 \
  -signedjar Autoclicker-Google-Play.aab Autoclicker-Google-Play-unsigned.aab upload
```

If the upload key is ever lost, ask for a new one in Play Console > **Test and release > App integrity**. Nobody loses the app over it.

## Every update

1. Raise `versionCode` (and `versionName`) in `android/version.properties`. Google refuses a `versionCode` it has seen before.
2. Get the bundle from the newest **Google Play** run, and sign it.
3. Play Console > **Autoclicker > Production > Create new release**, upload it, write what's new, and send it for review.
