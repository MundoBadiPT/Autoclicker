# Macros (Windows)

The **Macro** tab (Ctrl+4) records and plays keyboard and mouse macros. Each session holds up to **30 macros**, each with its own name, hotkey, note, tag and star.

## Record a macro

1. Open the **Macro** tab and press **Record**.
2. Play normally. It records keys, clicks, drags and scrolls with their real timing.
3. Stop recording. The **"Tidy up the recording?"** panel opens.
4. Choose what to clean up (for example, long pauses), then press **Done**.

> ✨ Recorded clicks also **find their button** when the macro plays, so a window that moved a little doesn't break the macro. See [[Record by meaning|Record-By-Meaning]].

### Show it a few times, get a loop

Do the same thing a few times in a row while recording, and the **loop finder** (Windows 1.51) spots the repeat:

1. While you record, **"Repeat spotted: 3 actions, 4 times"** tells you it has seen enough. Stop when you like.
2. In the tidy panel, **Turn the repeat into a loop** makes it one lap in a Loop block. Waits get your middle time.
3. Click **"4 times (or forever)"** to choose how long it loops.

The switch starts off when your clicks landed far apart or the repeat is only a small part of the recording. For a macro you already have, open its **···** menu and pick **Find a repeat and loop it**.

## Build steps by hand

Add steps with **Add step**:

1. **Keys:** press, hold, type text
2. **Mouse:** click, move, scroll, drag
3. **Waits:** wait, random wait, wait for a color, wait for a picture
4. **Logic:** if / else if / else, repeat (loops), counter, variables, try (with "if it fails"), random
5. **Screen:** check a picture, check a pixel color, read a number on screen
6. **Reuse:** Actions (named groups of steps) and **Call** to run them
7. **Places:** a map of your game, so a macro can say "Go to Shop" and find its own way. See [[Places|Places]]
8. **Whenever:** steps that run on their own when something happens, like when you're idle

Conditions can check: a picture on screen, a pixel color, a number on screen, a variable, a window being open or in front, a key held down, the mouse in an area, every Nth round, a chance, the clock, or which [[place|Places]] of your map is on the screen.

## Edit faster

1. **Drag** steps to reorder them. Pick several with **Ctrl** or **Shift**.
2. **Fold** steps into named groups.
3. **Ctrl+F** finds a step. **Ctrl+T** opens the **Text view**, where the whole macro is plain text you can read, copy or edit.
4. **Ctrl+Z / Ctrl+Y** undo and redo.
5. Prefer pictures? The [[Beta graph|Beta-Graph]] (Ctrl+8) edits the same macro as blocks and wires.

## Play it

1. Set the mode on the Click tab to **Macro**, then press **F6**. Or give the macro its **own hotkey**.
2. Each macro can have its own limits: how many times, for how long.
3. Use **Dry run** to see where clicks would land without clicking.

## Keep it working

1. [[Macro health|Macro-Health]] shows how often it ran clean and which steps fail.
2. **Version history** keeps older versions so you can go back.
