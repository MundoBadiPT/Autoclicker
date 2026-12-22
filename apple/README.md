# Autoclicker for Mac, iPhone and iPad

Two native apps in Swift, without libraries, in the same spirit as the Windows and Android apps.

| Folder | What's in it |
| --- | --- |
| `Shared/` | What both apps use: what to tap next and when (`Plan`), the run itself (`Runner`, `RunClock`), saved settings (`Models`), themes (`Palette`, generated from the Android app's `Pal.java`) and controls (`Widgets`) |
| `Mac/` | The Mac app, macOS 13 or newer, Apple silicon and Intel |
| `iPhone/` | The iPhone and iPad app, iOS 16 or newer |
| `Tests/` | Checks of the logic |
| `MacDrive/`, `iPhoneUITests/`, `testpages/` | Tests that drive the real apps with real clicks and taps |

## How the Mac app works

- Clicks and keys are `CGEvent`s (`Hands`). macOS allows them once the person turns Autoclicker on in System Settings. `Permission` knows what that list is called in each macOS: Apple renamed it in 27.0 and in 27.3.
- Each run has its own thread (`Runner`), and `Player` turns the plan into events on an exact clock. Nothing stays pressed when a run ends.
- It never clicks on its own windows (`Frames`), except the practice pad.
- Hotkeys use Carbon's `RegisterEventHotKey`, which needs no permission. Recording (`Recorder`) uses a listen-only event tap, and `Tidy` makes steps out of what it heard.
- Updates: once a day it looks for a newer `mac-vX.Y.Z` release and links to it. It's the only time it goes online.

## How the iPhone app works, and what it can't do

iOS keeps apps apart: there's no way, with or without permission, for an app to tap in another one. So the app is a browser (`WKWebView`), and `Tapper` sends the page in it the events of a finger, also inside frames from other sites. Pages can see those events aren't trusted, so some games ignore them. For other apps, the guide in the app explains iOS's own Switch Control.

## Build

Open `Autoclicker.xcodeproj` in Xcode 26 or newer, or:

```
xcodebuild -project Autoclicker.xcodeproj -scheme "Autoclicker Mac" build
```

No Mac? `.github/workflows/apple.yml` builds and tests both on GitHub's Macs for every push that touches `apple/`. Branch builds go to the "Mac and iPhone test build" pre-release. On `main`, a new `MARKETING_VERSION` in `Version.xcconfig` publishes a `mac-vX.Y.Z` release with both apps, and copies them onto the latest Windows release, so `releases/latest/download/Autoclicker-Mac.dmg` always works.

The icons come from `tools/make_apple_icon.py`.

## Signing

The Mac app is signed "ad hoc" and the iPhone app isn't signed. With a paid Apple Developer account (99 USD a year) the Mac app could be notarized: no more **Open Anyway**, and no new permission after each update. The iPhone app could go to TestFlight or the App Store.
