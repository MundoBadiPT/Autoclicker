# Shared macros

The files here feed two places: the **Shared macros** page on the website (`macros.html`) and the **Gallery** in the
app (Sessions > Gallery, 1.41 and up), which reads `index.json` straight from GitHub.

## Shared from the app (automatic)
Macros shared with the app's "Share yours" button arrive as "Share a macro" issues. The **Add shared macros to the
Gallery** workflow (`.github/workflows/gallery.yml`) adds them here for you: the file, its `index.json` entry (with
`health`, `window` and the issue number filled in), then it comments and closes the issue.
- **Yours** (the repository owner's): added as soon as you open the issue. Edit the issue to update it.
- **Someone else's:** check the file first (open it in Autoclicker, read every step), then add the
  **gallery: approved** label. To take a new version later, check it again, then remove and add the label again.
  The author's own edits are never published by themselves.
- If something is wrong (no file, not a session file), the workflow says so on the issue and changes nothing.

## Votes and Verified
Each macro has an issue (its share request, or a "Votes: <name>" issue the votes workflow makes for macros added by
hand). People vote with a 👍 or 👎 reaction on it; the app's **Vote** button and the website's **Vote** link open it.
Every hour, **Count Gallery votes** (`.github/workflows/gallery-votes.yml`) writes the totals to `votes.json`.
- **Verified:** a 👍 from someone listed in `.github/gallery-verifiers.txt` (one GitHub login per line), and no 👎
  from any of them. Edit that file to choose who can verify.
- The macro's author's own vote doesn't count in the totals.

## Game pages
`game.html` lists every game that has macros, and `game.html?g=<game>` shows one game: its macros (verified and best
voted first), setup tips, a rules note and a "Share a macro for this game" button. `<game>` is the game's name in
lower case with dashes (`Any Roblox game` is `any-roblox-game`). Add tips and a rules note for a game in
`games.json`, under that same name:

```json
"any-roblox-game": { "about": "One line about the game.", "tips": ["A setup tip."], "rules": "What its rules say about macros." }
```

## Add a macro by hand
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

## Android macros

Macros shared from Autoclicker for Android are listed in `android.json` (kept apart from `index.json`, so the Windows app never sees them). Each file is `android-<name>.acmacro`: the Android app's macro text (`tap x y ms`, `swipe x1 y1 x2 y2 ms`, `wait ms`, `back`... with `# screen: WxH` saying which screen size the spots were made on). Entries have `name`, `game`, `author`, `about`, `file`, `added`, `version`, `screen` and `issue`.

They arrive from the **Share an Android macro** form (the app's **Share to Gallery** fills it in) and the same workflow adds them, with the same rules: the owner's own go in right away, anyone else's need the `gallery: approved` label. Votes work the same way.
