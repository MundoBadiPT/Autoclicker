# Macro health, smart waits and self-fixing pictures (Windows 1.39+)

Macros break when a game gets slower, faster or changes its look. These features catch that for you.

## Macro health

**What it shows:** how many of the macro's last 20 runs went clean, like **"18 of 20, 90%"**, and the steps that fail most, with what to try for each.

1. Open the **Macro** tab.
2. Press the **chart button** at the top (or **Ctrl+K > Macro health**).
3. Click a failing step to jump to it.
4. **Step timing** is one click away at the bottom.

Health counts runs from 1.39 on. Your Health score also goes along when you [[share a macro|Sharing-Macros]], so the Gallery can show how often it worked.

## Smart waits

**What it does:** finds waits that are longer than needed, and offers to shorten them.

1. When a **Wait of 0.6 s or longer** comes right before a step that waits for or checks a picture, Autoclicker peeks for that picture during the wait.
2. It learns how soon the picture is really ready.
3. After 3 runs, Health suggests a shorter wait, like **"Click to wait 1.2 s instead"** of 3 s.
4. One click changes it. **Ctrl+Z** undoes it.

**Safe by design:** a wait where the picture was ever late is never shortened.

## Pictures that fix themselves

**What it does:** notices when a game changes a button's look a little, and keeps your picture up to date.

1. When a picture is found only just (or only at another size) **3 times in a row**, Autoclicker saves how it looks now and tells you.
2. On the **Image** tab, the picture's menu offers **"use its new look"** (its settings and macro steps are kept) or **"keep its old look"**.
3. Changed your mind? **"Back to its old look"** is in the same menu.

See-through parts of a picture stay see-through.

## Pictures that fit any screen

**New in 1.49.** Autoclicker remembers how big the game was drawn when each picture was captured (the linked game window's height, or the screen's).

1. When a run starts and the game is drawn bigger or smaller (another screen, a resized window, a Gallery macro made at 1920×1080), the pictures are resized to match for that run.
2. It tells you when it does.
3. A picture you capture again counts as made at today's size.

Spots already followed the game window and your screens. Now pictures do too, so [[Gallery|Gallery]] macros work on more PCs without recapturing anything.
