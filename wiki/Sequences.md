# Sequences (Windows)

The **Sequence** tab (Ctrl+2) holds a list of points played in order. Add a point where the mouse is with **F8**.

## What a point can do

Pick it in the **DOES** column:

1. **Click** at its spot
2. **Press a key** (with Ctrl, Shift or Alt; once, twice or held)
3. **Drag** from one spot to another
4. **Scroll** up or down
5. **Type a text**
6. **Play another sequence** (one round of it), so small sequences become building blocks

## The beat grid

Set **Order** to **Beat** and your sequence becomes a grid, like a drum machine. Good for combos, rhythm games and anything where the timing has to be the same every time.

1. **Every point has a line, every box is a moment.** Click a box: the point plays there. Drag to the right: it's held that long. Several points can share a moment.
2. **It starts from what you have.** Your waits are laid out on the grid by themselves. Ctrl+Z undoes it.
3. **Tap** a few times in your song's speed, or type the length of a step in ms.
4. **Play it in:** press it and tap along with keys **1 to 9**. Your taps land on the nearest box, and a key you hold becomes a held box.
5. **4 patterns (A to D) and a song:** for example `A A A B`, up to 16 patterns long.
6. **Fill:** every 2nd step, so many hits spread out evenly, one step later, copy a pattern, or surprise me.
7. **Change it while it plays.** The run follows right away.

The first click of every step is planned from the start of the run, so it never drifts, no matter how long it plays.

## Edit on the screen

**On screen** puts your points right on top of a picture of your game.

1. **Drag** a point to move it. Shift-drag draws a box around several, then move them together.
2. **Click** an empty place to add a point, after the one you picked.
3. **Wheel** over a point: a longer or shorter wait (Shift for 10 ms).
4. **Right-click** a point: what it does, its options, its name, delete.
5. **Space** plays it there with its real timing. Nothing is clicked.
6. Arrow keys nudge 1 px (Shift 10), Tab goes to the next point, F5 takes a new picture, Ctrl+Z undoes, Esc closes.

## Smart waits

Speed menu > **Smart waits**. The sequence looks at the small picture of the next point and goes on **as soon as its button shows up**. When your game is slow it waits longer (up to your wait again, or 2 seconds, whichever is more). A point without a picture waits as long as you set.

## A key for each sequence (combos)

In the picker at the top: **Give it a key**. The key plays that sequence **once**, by itself or **on top of the sequence that's running**: that one stands still for a moment, and goes on right where it was. So one key heals, another does your big combo, and your farm doesn't have to start over.

## When a point plays

Open **⋯ > When it plays** (points and groups have it):

1. **In its turn:** one after the other, like always.
2. **Once at the start:** before round 1. Good for opening a menu.
3. **Once at the end:** after the last round, or when the time is up. Good for selling what's left. It doesn't play when you press Stop.
4. **Alongside:** at the same time as the round, in its own rhythm. Waiting for one thing never holds up another. With "Every ... seconds" it's a cooldown.

The PC has one mouse, so two clicks never happen at the very same moment: the one that's due first goes first.

## Point options

Open **⋯ > Options** (or double-click a point's name):

1. **Follow its picture:** the point remembers what its button looks like and finds it again when it moved: close by, further away or on the whole screen. Choose how long it looks, and if it's skipped or clicked at its old spot when it isn't there.
2. **Color rule:** wait until a spot turns a color, or changes away from it. Or play **only if** the color is there, or **only if it's not**. It can look at the point's own spot or at any other spot.
3. **Random wait:** like `200-500` ms.
4. **Every N rounds** or a **chance** (like 30%).
5. **Spread:** click a random spot up to N px around the point.
6. **Own clock:** at most once every so many seconds.

## Groups

Pick points and press **Ctrl+G**. Groups fold, turn on and off together, and can repeat. Double-click a group's name for:

1. **How it plays:** all in order, shuffled, one of them at random, or taking turns (a different one each time).
2. **Until a color:** the group goes on until a spot turns a color, or changes away from it. Good for bars that fill up.
3. **Hold a key:** Shift, Ctrl or any other key stays down while the group plays.

## Organize

1. **Ready-made:** 11 sequences that ask for a few spots and do the rest: farm then sell, clicker game, skills on cooldown, click and confirm, fill the bar, a button that moves, a random route, stay online, a fight on the beat, two hands, and a rhythm game with 4 keys.
2. **Order:** In order, Shuffle, Ping-pong, Reverse or **Beat** (the grid).
3. **Speed:** play the whole sequence at 0.5x to 4x.
4. **Change many at once:** Ctrl-click or Shift-click rows, then ⋯.
5. **Undo and redo** with Ctrl+Z and Ctrl+Y.
6. **Sequence library:** keep many named sequences in the dropdown at the top.

## Handy tools

1. **Play from here** and **Test this point** (right-click a point).
2. **Big editor:** a large map and the full list side by side. Drag points on the map, arrow keys nudge 1 px (Shift for 10 px).
   Under it, the **timeline** shows one round as a picture: drag the end of a wait to change it, scroll to zoom, and watch it move while the sequence plays. What plays alongside has its own line.
3. **Rehearse** (in the Big editor): plays the sequence with its real timing and shows each point, but clicks nothing.
4. **Report** (in the Big editor): how the last run went. How often each point played, missed or waited, where the time went, and what to change.
5. **Turn into a macro:** ⋯ > "Turn into a macro" builds a macro with the same clicks, waits and rules.
6. **Grid, line or circle:** ⋯ > adds many points at once inside a box you draw.
7. **Arrange:** ⋯ > move points together, fit them into a new box, flip them, spread them evenly, or find the shortest way for the mouse.
8. **Share code:** ⋯ > "Copy share code" puts the whole sequence in one line of text. Paste it on any PC with Ctrl+V.
