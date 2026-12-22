## A bug and leak check

### Fixed

- **Stop always stops.** In the half second before the first tap, Volume Down and the panel's stop button did nothing. The app's own button shows Stop during the countdown now.
- **Pressing Start twice** could count down twice and start twice.
- **Recording:** quick touches one after another could be recorded twice, or as a wrong step.
- **The floating panel** goes back to its place after you turn the phone and back, and the small bubble no longer ends up off the screen.
- **Changing spots with the floating panel** while the app was open left old spots in the list. Deleting one could crash the app.
- **Taps Android refused** are sent again instead of being counted as done.
- Picking a spot while a run was counting down let the run tap on the picker.
- The spots of a run that ended at once stayed on the screen until the next run.
- The panel shows the right mode after you change tabs in the app.
- Starting from the panel with no area picked says so, instead of tapping the middle of the screen.

### Memory

- A screenshot that arrived after a run ended stayed in memory (as big as your screen). It's let go right away now, and so are the pictures it was looking for.
- Turning Autoclicker off in Accessibility now really ends everything it had planned.
