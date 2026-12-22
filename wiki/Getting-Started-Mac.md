# Getting started on a Mac

**Time needed:** about 3 minutes. **Needs:** macOS 13 or newer, on any iMac, MacBook, Mac mini or Mac Studio (Apple silicon or Intel).

## 1. Install it

1. Download **[Autoclicker-Mac.dmg](https://github.com/MundoBadiPT/Autoclicker/releases/latest/download/Autoclicker-Mac.dmg)** and open it.
2. Drag **Autoclicker** onto **Applications**.
3. Open Autoclicker from Applications. macOS says it can't check the app. Press **Done** (not Move to Trash).
4. Open **System Settings > Privacy & Security**, scroll down, and press **Open Anyway** next to Autoclicker. Confirm, and it opens. You only do this once per version.

> ℹ️ macOS asks because the app isn't notarized: that needs a paid Apple Developer account. The code is open, and the release page has a SHA-256 to [check your download](https://github.com/MundoBadiPT/Autoclicker/blob/main/SECURITY.md).

## 2. Allow it to click

macOS only lets an app click for you after you allow it. A yellow box in the app opens the right page. Apple changed the name of this list, so it depends on your macOS:

| macOS | In System Settings > Privacy & Security |
| --- | --- |
| 13 to 26 | **Accessibility**: turn on Autoclicker |
| 27.0 to 27.2 | **Device Control and Data Access**: turn on Autoclicker |
| 27.3 and newer | **System & App Protection Override**: press **+**, choose Autoclicker under **Recently Requested**, then **Override System Protections** |

On 27.3 the warnings are long and red. They're the same for every app that clicks for you. Autoclicker uses it for clicks, keys and recording, and sends nothing anywhere.

## 3. First clicks

1. Press **Practice pad** and put your mouse over it.
2. Press **F6** (**fn + F6** on most MacBooks). It clicks. Press it again to stop.
3. Now do the same in your game.

**Stop it at any time:** the start key again, or push the mouse into the **top left corner** of the main screen.

## The three modes

| Tab | What it does |
| --- | --- |
| **Click** | Follow the mouse, a fixed spot, or all over an area. Set the speed, the button, breaks, and when to stop |
| **Sequence** | Spots in an order you choose. Point at a place and press **F8** to add it. Press a spot to change its wait, times, chance, slide or own clock |
| **Macro** | Press **Record**, play, press **F6**. Your clicks, drags, scrolls and keys become steps you can change |

## Keys

| Key | What it does |
| --- | --- |
| **F6** | Start or stop (also ends a recording) |
| **F9** | Pause or resume |
| **F7** | Set the fixed spot where the mouse is |
| **F8** | Add a spot, or a click step on the Macro tab |

Change them in **Settings > Keys**. Without fn: pick something like **⌃⌥S**, or turn on **Use F1, F2, etc. keys as standard function keys** in macOS's keyboard settings.

## Something wrong?

1. **It says it's allowed, but nothing is clicked.** After an update macOS can hold on to the old version. Remove Autoclicker from the list (**−**), then add it again.
2. **A key does nothing.** Another app may have it: Settings shows that. Pick another key.
3. **Clicks are left out.** It never clicks on its own window. Move the window away from your spot.

**Updates:** once a day it asks GitHub for a new version and shows a card. Press **Get it**, and drag the new one over the old one. Your settings are kept.
