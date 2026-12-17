# Record by meaning (Windows 1.40+)

**In short:** a recorded click remembers *what* you clicked, not just *where*. When the macro plays, it looks for that button and clicks it where it is now.

## How it works

1. While you record, each click also saves a small picture of what was under the mouse (in **Images > Recorded**).
2. When the macro plays, the click looks for that picture **near its spot**.
3. Found within 0.3 s? It clicks the button where it is now.
4. Not found? It clicks the spot, like before.

So recorded macros keep working when a window or a menu moves a little.

**Only where it helps:** clicks on plain background (nothing to recognize) and drags stay plain spot clicks.

## Check the saved buttons ("See them", 1.45+)

1. After recording, the **"Tidy up the recording?"** panel shows **"Clicks find their button"**.
2. Press **See them** to see each saved button picture with its step number.
3. Click a bad one to drop it (for example a timer, a number, or plain background). That click goes back to its spot only.
4. Press **Tidy** or **Done** to apply. **Ctrl+Z** undoes it.

## Turn it off

Turn off **"Clicks find their button"** in that panel and press **Done**. Only spot clicks are kept and the pictures are deleted.

## How to spot it

1. A click that finds its button shows the picture's name in its row, like `on "Play" (near 400, 300)`.
2. In Text view it reads `click left at 400,300 button "Play"`.
3. Pick a new spot for the step and it goes back to a plain spot click.

Works with [pictures that fix themselves](Macro-Health#pictures-that-fix-themselves): a recorded button that slowly changes gets its new look offered.
