# Circuit (Windows 2.0)

The **Circuit** tab (**Ctrl+5**, next to Macro) shows the macro you're editing as **blocks joined by wires**: Start, each step as a block, End, and wires for where the run goes next. The Macro tab and the Circuit tab edit the same macro, and Undo works in both.

> Before 2.0 this was the **Beta** tab. Your macros, frames and block places are all still there.

## Start with a ready-made circuit (2.0+)

Press **Ideas** (**I**), pick one, and show it what it asks for: a few spots, a picture, a key or a price. You get a whole macro you can change.

1. **Farm, sell when full:** collects at your spots, and sells when your bag shows it's full.
2. **Boss hunter:** waits for the boss, attacks until it's gone, counts it.
3. **Fight and heal:** clicks your target and presses your heal key when your health bar drops.
4. **Fishing:** casts, waits for the bite, pulls in, and casts again when nothing bites.
5. **Buy when you can pay:** reads your money and buys once you have enough.
6. **Open until you're lucky:** stops and saves a screenshot when the rare one shows.
7. **Never give up:** tries again, up to 3 times, when a confirm button doesn't come.
8. **Come back after a kick:** presses Reconnect and starts over.

## Reading the graph

1. **If / Else if** have **true** and **false** wires.
2. **Loops** have **each lap** and **done**, and a wire back for the next lap.
3. **Wait until** has **timed out**. **Try** has **if it fails**. **Random** shows each option's chance.
4. **Actions** and **Whenever** blocks sit on their own line at the bottom. **Call** has a dotted wire to its Action.
5. **Hover** a block to see everything about it, including where each wire goes.

## Editing

1. **Click** a block: its step opens under the graph.
2. **Add on a wire:** point at a wire and click its **+**.
3. **Move:** drag a block onto a wire. Drop it elsewhere to just place it. **Tidy** puts everything back in neat rows.
4. **Pick many** with Ctrl+click or Shift+drag. Then move, turn off, copy, duplicate, frame or delete them together.
5. **Ctrl+C, Ctrl+V, Ctrl+D** copy, paste (on the wire under the mouse) and duplicate. **Delete** removes.
6. **On/off switch** on every block. **Fold** a block (the arrow in its header, or double-click).
7. **Frames:** a named, colored frame around blocks. Drag its title to move it with its blocks.
8. **Notes** (2.0+): right-click the empty graph > **Write a note here**. Drag it anywhere, double-click to change it.
9. **Snap:** blocks snap to the grid and each other. Hold **Alt** to place freely.

## Building faster (1.52+)

1. **Type steps** (**/** or Build > Type steps). Split steps with `;`. Blocks you leave open are closed for you. Tab or Enter fills in a suggestion.
   - `loop 5; click left; 200ms`
   - `if hp < 30; press H; else; wait 1s`
   - `ctrl+c` or `E` presses it, `500ms` waits, `click 400 300` clicks there
2. **Drag a wire** out of the square on a block's right side. Drop it on empty space to pick a new step, or on a block to run that one next.
3. **Blueprints** (Build menu, or right-click a wire): 12 ready pieces, plus your own from **Save as blueprint**.
4. **Put in a block** wraps the picked blocks in a Loop, If, Try and more. **Make it an Action** moves them to an Action and leaves a Call in their place.

## Trying it without playing it (1.52+)

1. **Ghost run** (**G**) plays the macro on the graph only. No clicks, no keys. The strip under the graph has play, step back, step on, speed and a timeline you can drag.
2. **What it guesses:** only the screen can answer some checks (a picture, a color, a window). A ghost run uses what your real runs saw, or a guess. Right-click the block > **In ghost runs...** to choose.
3. **Screen view:** a small screen in the corner shows where the mouse goes, clicks and drags, and which pictures it looks for. After a real run it shows your real screen at that step. Click it to make it big, **S** hides it.
4. **Lenses** (**L**): **Time** shows the slow blocks, **Traffic** the busy ones, **Reach** the ones that never run. They use your last run if there is one, or a forecast.

## The lab (1.52+)

Press **Lab** above the graph. The card has four tabs. Click a line to see its block. **Ctrl+Z** takes back anything a button changed.

1. **Forecast** (**P**) plays up to 300 ghost rounds and sums them up: time per round, rounds and clicks an hour, what variables gain, the slowest blocks and the ones that were never reached.
   - **Set a goal**, like `gold 5000`, `rounds 200` or `clicks 10k`, and it says about how long that takes (or why it never gets there).
2. **Stress** (**K**) makes one thing go wrong at a time: a picture that never shows, a check that stays true, a window that isn't there. It tells you which ones leave the macro stuck. **Add limit** fixes a step that can wait forever.
3. **Tune-up** (**U**) lists ideas: waits you can merge, waits that aren't needed because the next step waits by itself, steps that repeat and could be one Action, variables nobody uses. One button does each.
4. **Compare** (**C**) puts an older version next to this one: what's new, changed or gone (marked on the blocks too), and if a round got faster or slower. **Change** picks another version.

A forecast is an estimate. It gets closer after a real run, because it learns how long your waits take and how often each If was true.

## Finding out what went wrong (1.52+)

1. **Rewind:** when a run ends, the timeline opens at its end. Drag it back to see each step, TRUE / FALSE and variable at that moment. Turn it off in View > **Show the timeline after each run**.
2. **Your real screen** (2.0+): while you rewind, the corner shows what your screen looked like at that moment. Click it to make it big.
   - The pictures are small, taken about twice a second, and never use more than 16 MB. They stay in memory: they're never saved or sent, and they're gone with the next run or when you close the app.
   - Turn it off in View > **Remember my screen during runs**.
3. **Chart** (2.0+): when a variable changes during a run, the timeline draws it. Click its name to pick another one, point at the line to read a value, click it to go there.
4. **Pause points** (**B**): the run stops at that block and goes step by step. They only work in runs you start with the Circuit tab open, so schedules and playlists never get stuck.

## All your macros (1.52+)

**All macros** (**A**) shows each macro as a block, with a wire when one runs another. Click one to open it.

## Getting around

1. **Scroll** to zoom, **drag the background** to move. **Fit** shows it all.
2. **Mini map** in the bottom left (press **M** to hide it).
3. **Ctrl+F** finds a block. **Enter** goes to the next match.
4. **Arrow keys** walk the wires. **Home** and **End** jump to Start and End. **Space** turns a block on or off.
5. **Full screen** opens the graph on your whole screen (**Esc** closes it).

## While it runs

1. The current step **lights up**, and blocks show TRUE / FALSE and lap numbers.
2. **Live trail:** the wires the run just took glow, with a dot running along the newest one.
3. **Wire counters** show how often each path was taken. Busier paths are thicker.
4. **Problem badges** mark blocks that need fixing, with a button that jumps to each one.
5. **Change it live** (2.0+): click a wait, a hold or a loop and change its number under the graph, or the speed of the whole macro. The run follows right away and your macro keeps it. **Ctrl+Z** after the run takes it all back.

## Layout and sharing

1. **Top to bottom** layout and **Compact blocks** in the View menu.
2. **Save as picture** or **Copy picture** of the whole graph.
3. **Save a run as a GIF** (1.52+): press **GIF** on the timeline. You get an animation of the run on the graph, ready to share.

> Found something odd? [Report it](https://github.com/MundoBadiPT/Autoclicker/issues/new/choose).
