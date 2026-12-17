# Beta graph (Windows 1.35+)

The **Beta** tab (Ctrl+8, the last tab) shows the macro you're editing as **blocks joined by wires**: Start, each step as a block, End, and wires for where the run goes next. Both the Macro tab and the Beta tab edit the same macro, and Undo works in both.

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
8. **Snap:** blocks snap to the grid and each other. Hold **Alt** to place freely.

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

## Layout and sharing

1. **Top to bottom** layout and **Compact blocks** in the View menu.
2. **Save as picture** or **Copy picture** of the whole graph.

> 🧪 It's called Beta because it's still growing. Found something odd? [Report it](https://github.com/MundoBadiPT/Autoclicker/issues/new/choose).
