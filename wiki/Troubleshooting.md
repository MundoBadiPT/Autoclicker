# Troubleshooting

## Windows

### Windows blocks the installer

1. Click **More info**, then **Run anyway**.
2. If your antivirus removes it, check the file's SHA-256 against the release page, then allow it. (New apps without a paid certificate can trigger false alarms.)

### Hotkeys don't work in my game

1. Make sure Autoclicker is running (look for its icon in the tray).
2. Another app may use the same key. Pick a different hotkey in **Settings**.
3. If the game runs **as administrator**, Windows blocks hotkeys and clicks from normal apps. Run Autoclicker as administrator too, or run the game normally.
4. To stop anyway, push the mouse into the **top-left corner** of your main screen.

### Clicks land in the wrong place

1. Link the **Game window** on the Click tab, so spots follow the window.
2. Use **Dry run** to see where clicks would land.
3. For recorded macros, use [[Record by meaning|Record-By-Meaning]] so clicks find their button.

### A picture isn't found

1. Open **Macro health** to see which step fails. See [[Macro health|Macro-Health]].
2. Capture the picture again, smaller, around the part that never changes.
3. If the game changed its look, check the picture's menu for **"use its new look"**.
4. If the game window is minimized, it can't be seen. Keep it open (it can be behind other windows with background clicks).

### Background clicks do nothing

Some games, including Roblox and many full screen games, ignore them. Press **Test**. If it says **No change**, keep the switch off for that game. See [[Background clicks|Background-Clicks]].

### The macro is too slow or too fast

1. Open **Macro health**: smart waits may suggest shorter waits.
2. Turn off Humanize breaks while testing.
3. Use **Wait for a picture** instead of fixed waits, so the macro waits exactly as long as needed.

### The Gallery is empty

The Gallery loads from GitHub. Check your internet connection, then reopen it.

### "Couldn't download the update"

Your PC found the update, but your network couldn't reach the server where GitHub keeps the file. From version **2.1.1**, Autoclicker then gets it another way by itself. On an older version:

1. Press **Try again**. It's often over in a minute.
2. Download [the same installer from here](https://raw.githubusercontent.com/MundoBadiPT/Autoclicker/downloads/Autoclicker-Setup.exe) and run it over your current copy. Your sessions are kept.
3. Still nothing? Restart your router, or try another network, like your phone's hotspot.

### The update didn't install

Download the newest [Autoclicker-Setup.exe](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Setup.exe) and run it over your current copy. Your sessions are kept.

## Android

### The app closes right after opening

Versions 1.2.0 and 1.3.0 had this bug. Install **1.3.1 or newer** by hand once: open the [APK link](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Android.apk) on your phone and install it over the old app. Your spots, macros and pictures are kept, and from then on it updates itself.

### "Restricted setting" when turning on Accessibility

Open **App info**, tap **⋮**, then **Allow restricted settings**. Then turn Autoclicker on in Accessibility. See [Getting started on Android](Getting-Started-Android#restricted-setting-android-13-and-newer).

### "Android refused the taps"

Turn Autoclicker **off and on again** in **Settings > Accessibility**.

### "Stopped by Android"

Android turned the accessibility service off (this can happen after an update or to save battery).

1. Turn it on again in **Settings > Accessibility**.
2. If it keeps happening, set Autoclicker's battery use to **Unrestricted** in **Settings > Apps > Autoclicker > Battery**.

### Taps don't register in my game

1. Raise the **Press time** to 30 ms or more. Some games ignore very short taps.
2. Try **Hold** or **Double tap** in Tap type.

### I can't install the APK

1. Allow your browser or Files app to **install unknown apps** when asked.
2. Make sure you're on **Android 7.0 or newer**.

## Still stuck?

Press **Report a bug** in Settings (Windows) or [open an issue](https://github.com/MundoBadiPT/Autoclicker/issues/new/choose). Say what you tried and what happened.
