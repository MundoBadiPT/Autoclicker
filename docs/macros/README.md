# Shared macros

The files here feed two places: the **Shared macros** page on the website (`macros.html`) and the **Gallery** in the
app (Sessions > Gallery, 1.41 and up), which reads `index.json` straight from GitHub.

## Add a macro
1. Check the `.acsession` file from the "Share a macro" issue (open it in Autoclicker, read every step).
2. Put it here with a short name made of letters, numbers and dashes, like `sell-loop.acsession`.
3. Add an entry to `index.json`:

| Field | What it is |
| --- | --- |
| `name` | Shown in the list |
| `game` | The game, or "Any clicker game" |
| `author` | Who made it |
| `file` | The file name. It's also the macro's id in the app, so don't rename it later |
| `about` | One or two sentences on what it does |
| `tags` | Words people may search for |
| `added` | The day it was added (YYYY-MM-DD) |
| `version` | Starts at 1. **Raise it when you fix the file**: the app then offers the update (or updates by itself). An update that presses new keys or types new text never updates by itself: people see what changes and OK it in the Gallery |
| `updated` | Optional: the day of the last fix |
| `window` | Optional: the game's program name (like `RobloxPlayerBeta`). When it's open and someone has no macro for it, the app suggests this one |
| `health` | Optional: how often it worked for its author, like `"18/20"` (clean runs of the last runs). Copy it from the file's `# health:` line (use the main macro's). The app shows it as the Works column |
