# Signing key

`autoclicker.jks` signs the Android APK (password `autoclicker`). Android only installs an update over the app when
it's signed with the same key, so every build uses this one.

This key is public (it's in this repo), so it proves nothing about who made an APK. Only install
Autoclicker APKs from this repo's Releases page.

To use a private key instead, add these repository secrets: `ANDROID_KEYSTORE_BASE64` (the .jks file in base64),
`ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS` and `ANDROID_KEY_PASSWORD`. The Android workflow then signs with it.
Phones that have an APK signed with the old key need to uninstall it once before installing one signed with the new key.
