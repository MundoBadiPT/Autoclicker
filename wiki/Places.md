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

## Use it in a macro

| Step | What it does |
| --- | --- |
| **Go to place** | Finds the way to that place from any screen it knows |
| **Play this place** | Looks which place is on the screen and does that place's steps |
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

**A macro that plays the whole map:** put steps inside each place, pick **After its steps, go to** on the map, and start the macro with **Play this place**.

## What Go to does

1. It looks at the screen to see where it is.
2. It picks the fastest way. Ways that often fail cost more, so it prefers the ones that work.
3. It plays that way's steps and checks that it arrived.
4. If it didn't, it tries again or takes another way. After 3 failed tries of the same way it gives up, and a **Try** around it runs **If it fails**.

**When it's lost:** press **When it's lost** on the map. Those steps run when no place is recognized for 4 seconds, like pressing Esc to close a pop-up.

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
goto "Shop" limit 60s
playplace limit 30s
```

A way with no steps means the screen changes by itself, like a fight that ends.

## Tips

1. Link your game's window (**Click > Game window**) so its places follow it when it moves.
2. The **ghost run** in the [[Beta graph|Beta-Graph]] tries your map without clicking.
3. The pictures on the map stay on your PC. A macro you share has only the colors of those spots.
