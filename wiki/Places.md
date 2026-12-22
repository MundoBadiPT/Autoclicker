# Places (Windows)

A **place** is a screen of your game: the menu, the shop, the fight. Once a macro knows your game's places, it always knows where it is and finds its own way (Windows 1.55).

Think of it like a map app: you say where you want to be, and it works out the route from where you are.

## Teach it by playing

1. Open the **Macro** tab, press **Map**, then **Teach by playing**.
2. A small strip shows at the top of your screen. Go to your game.
3. On your first screen, press **F8** (your "add point" key). Do the same on each new screen.
4. Play through the ways you want it to know, like menu to shop and back. Screens it knows are recognized by themselves: the strip says **You're at ...**
5. Press **Finish**. The map shows every screen and the ways between them.
6. Click a place and pick **Rename**, so "Screen 1" becomes "Menu".

**Clicked the same thing a few times to get there?** Like hitting an enemy until you win. It learns "keep clicking until you're there", so it also works when it takes more or fewer hits.

Teach again any time. New ways are added, and ones you do in a better way are updated.

## Play the map

After teaching, just press **Start**. The macro begins with **Play the map**: it goes to each place and does there what you did when you taught it.

**Give a place a timer.** Click it on the map and pick **Play the map comes here**:

1. **In turn:** one place after another.
2. **Every 5 minutes** (or your own time): when it's due, it goes there first.
3. **Only when a step sends it.**

**Example:** Shop every 5 minutes, Fight in turn. It fights, and every 5 minutes it goes shopping. The map shows how often it was at each place and when it's next.

## Use it in a macro

| Step | What it does |
| --- | --- |
| **Play the map** | Goes to the place whose turn it is and does its steps |
| **Go to place** | Finds the way to that place from any screen it knows |
| **Play this place** | Looks which place is on the screen and does that place's steps |
| **Pop-up** | Closes a pop-up whenever it shows up, in the middle of anything |
| **I'm at a place** | A check for If, Wait until, While, Whenever and the others |

They're in **Add step**, at the bottom.

**Example.** Sell when the bag is full, whatever screen you're on:

```
if bag >= 10
    goto "Shop"
    click left at 700,190
    set bag = 0
end
```

## What Go to does

1. It looks at the screen to see where it is.
2. It picks the fastest way. Ways that often fail cost more, so it prefers the ones that work.
3. It plays that way's steps and checks that it arrived.
4. If it didn't, it tries again or takes another way. After 3 failed tries of the same way it gives up, and a **Try** around it runs **If it fails**.

## Pop-ups and screens it doesn't know

**A pop-up you know about.** Open it in your game, then on the map press **···** and pick **Add a pop-up that's on the screen now**:

1. Drag a box around the pop-up.
2. Click what closes it, right on the picture. Or press **Esc closes it**.

From then on it's closed whenever it shows up, and the macro goes on where it was. Click its name under the map to rename or change it.

**Screens it met.** When a run meets a screen it doesn't know, it keeps a picture until you close the app. Under the map you see **"2 screens it didn't know"**. Click it and say what each one is: a new place, a pop-up, or nothing.

**When it's lost.** Press **When it's lost** on the map. Those steps run when no place is recognized for 4 seconds, like pressing Esc.

## Test the ways

Press **Test ways** on the map. It takes every way once in your game and tells you, for example, *"5 of 6 ways work. Didn't arrive: Menu → Shop"*. The map shows how long each way takes. It really clicks, so do it when that's fine.

What it learns is kept after you close the app. **··· > Forget how the ways did** starts over.

## The same map in other macros

**··· > Copy this map to** puts the places, ways and pop-ups in another macro. What you do on each place stays where it is.

## How a screen is recognized

It remembers 12 spots that don't move on that screen, with their colors, and picks them so that they're different on your other screens. 10 of the 12 must match.

If a screen changes too much for that, click the place and pick **How it's recognized**:

1. **Take its look again**
2. **By a picture on it**, like the shop's sign
3. **Something else**, any check you like

## As text

```
place "Menu" when image "Play button"
end
way "Menu" to "Shop" limit 8s
    click left at 480,165
end
lost after 4s
    press Esc
end
popup "Daily gift" when image "Claim"
    press Esc
end
place "Shop" every 5m when image "Shop sign"
    click left at 700,190
end
goto "Shop" limit 60s
playplace limit 30s
playmap limit 60s
```

A way with no steps means the screen changes by itself, like a fight that ends.

## Tips

1. Link your game's window (**Click > Game window**) so its places follow it when it moves.
2. The **ghost run** in the [[Beta graph|Beta-Graph]] tries your map without clicking.
3. The pictures on the map stay on your PC. A macro you share has only the colors of those spots.
