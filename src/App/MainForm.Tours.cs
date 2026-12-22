using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Guided tours: hands-on walkthroughs of the Macro and Image tabs, over the real window.
    // The Help hub (HelpForm) starts them; so does a one-time invite the first time you open either tab.
    partial class MainForm
    {
        public const int TourMacro = 0, TourImage = 1;
        // cfg.Tours bits: 1 Macro invite shown, 2 Image invite shown, 4 Macro tour finished, 8 Image tour finished
        int invitePending = -1;
        int newSlotCount, testAllCount;

        /// <summary>Starts a tour (TourMacro or TourImage).</summary>
        void StartTour(int which)
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then start the tour"); return; }
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            if (capturing != null) { capturing.Capturing = false; capturing = null; }
            CancelStepCapture();
            invitePending = -1;
            if (which != TourLogic) cfg.Tours |= which == TourMacro ? 1 : 2;
            var tour = which == TourLogic ? new Tour(this, "Logic tour", LogicTour())
                     : which == TourMacro ? new Tour(this, "Macro tour", MacroTour()) : new Tour(this, "Image tour", ImageTour());
            tour.Ended += reached =>
            {
                if (reached) cfg.Tours |= which == TourLogic ? 16 : which == TourMacro ? 4 : 8;
                cfg.Save();
            };
            tour.Start();
        }

        /// <summary>The first visit to the Macro or Image tab offers its tour, once.</summary>
        void MaybeInvite(int tab)
        {
            if (tab == TabKeys && (cfg.Tours & 1) == 0) invitePending = TourMacro;
            else if (tab == TabImage && (cfg.Tours & 2) == 0) invitePending = TourImage;
            else invitePending = -1;
        }

        /// <summary>From the UI timer: shows a waiting invite once the window is free.</summary>
        void ShowInviteIfDue(bool running)
        {
            if (invitePending < 0 || running || recording || updateOpen || tutorialPending || Tour.Current != null) return;
            if (!Visible || WindowState == FormWindowState.Minimized || Form.ActiveForm != this) return;
            int which = invitePending;
            if (!pages[which == TourMacro ? TabKeys : TabImage].Visible) { invitePending = -1; return; }
            invitePending = -1;
            cfg.Tours |= which == TourMacro ? 1 : 2;
            cfg.Save();
            var s = new TourStep
            {
                Title = which == TourMacro ? "New to macros?" : "New to Find image?",
                Body = which == TourMacro
                    ? "Take the Macro tour: you build a small practice macro, one step at a time, right here. About 3 minutes."
                    : "Take the Image tour: you capture a picture and set it up, right here. About 3 minutes.",
                Points = new[] { "Any time later: the ? button at the bottom left, or F1." },
                Area = () => Spot(pages[which == TourMacro ? TabKeys : TabImage]),
                Choices = new[] { "Start the tour", "Not now" },
            };
            s.Chosen = k => { if (k == 0) BeginInvoke(new Action(() => StartTour(which))); };
            new Tour(this, which == TourMacro ? "Macro tab" : "Image tab", new List<TourStep> { s }).Start();
        }

        /// <summary>Where controls are, in this window's client coordinates: only the parts a scroll area shows.</summary>
        Rectangle Spot(params Control[] cs)
        {
            var r = Rectangle.Empty;
            foreach (var c in cs)
            {
                if (c == null || !c.Visible) continue;
                var cr = RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                for (var p = c.Parent; p != null && p != this; p = p.Parent)
                    if (p is ScrollPanel || p is ScrollList)
                        cr = Rectangle.Intersect(cr, RectangleToClient(p.RectangleToScreen(p.ClientRectangle)));
                if (cr.Width <= 0 || cr.Height <= 0) continue;
                r = r.IsEmpty ? cr : Rectangle.Union(r, cr);
            }
            return r;
        }

        /// <summary>A control and its label to the left of it: the whole row of its card.</summary>
        Rectangle Row(Control c)
        {
            var r = Spot(c);
            var card = Spot(c.Parent);
            if (r.IsEmpty || card.IsEmpty) return r;
            int left = card.Left + Theme.S(10);
            return new Rectangle(left, r.Top, r.Right - left, r.Height);
        }

        // ================= Macro tour =================

        List<TourStep> MacroTour()
        {
            SelectTab(TabKeys);
            int startSlot = cfg.CurSlot;
            var emptyAtStart = Enumerable.Range(0, Settings.SlotCount).Where(k => cfg.Slots[k].Count == 0).ToList();
            bool canNew = emptyAtStart.Count > 0;
            var namesAtStart = cfg.SlotNames.ToArray();
            int practice = canNew ? -1 : startSlot;
            var snapshot = canNew ? null : cfg.Steps.Select(x => x.Clone()).ToList();
            string snapText = snapshot == null ? null : Settings.StepsText(snapshot);
            int newBase = newSlotCount;
            var count = new int[1];   // baselines for "add one more" tasks, set when a stop opens
            bool playFolded = cardPlay.Folded;
            Func<StepKind, int> kinds = k => cfg.Steps.Count(s => s.Kind == k);
            Func<Rectangle> page = () => Spot(pages[TabKeys]);
            Action top = () =>
            {
                if (!pages[TabKeys].Visible) SelectTab(TabKeys);
                keysScroll.ScrollToTop(slotPicker.Parent, 0);
            };
            Action makePractice = () =>
            {
                if (practice >= 0) return;
                var others = emptyAtStart.Where(j => j != startSlot && cfg.Slots[j].Count == 0).ToList();
                int k = others.Count > 0 ? others[0] : emptyAtStart[0];
                cfg.SlotNames[k] = "Practice";
                if (k != cfg.CurSlot) SelectSlot(k);
                practice = k;
                cfg.Save();
                UpdateHotkeyLabels();
                UpdateSlotBar();
            };
            string key = Settings.KeyName(cfg.HkStart);
            var L = new List<TourStep>();

            L.Add(new TourStep
            {
                Title = "Let's build a macro",
                Body = "A macro is a list of steps your PC plays for you: press E, wait half a second, click, and do it all again. In this tour you build a small one, step by step, in the real window.",
                Points = new[] { canNew
                    ? "Safe to try: it all happens in an empty slot. At the end you choose to keep it or remove it."
                    : "Safe to try: all your slots have steps, so we practice in this one. At the end, one click puts it back exactly as it was." },
                Area = page,
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Your macros",
                Body = "You have " + Settings.SlotCount + " macro slots, like save files. This box shows the one you're editing, and the one Start plays. Click it to switch.",
                Area = () => Spot(slotPicker),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Start a practice macro",
                Body = "New opens the next empty slot and asks for a short name, like Farm or Sell.",
                Try = "Click New, then OK. Any name works.",
                DoneText = "Your practice macro is ready, and empty.",
                Done = () => { if (newSlotCount > newBase) { practice = cfg.CurSlot; return true; } return false; },
                AutoNext = true,
                Area = () => Spot(btnNewSlot),
                Enter = top,
                Forward = makePractice,
                SkipAlways = !canNew,
            });
            L.Add(new TourStep
            {
                Title = "Ready-made starters",
                Body = "An empty macro shows starters: common macros you can load, then change. We'll build ours by hand, so leave these for another day.",
                Area = () => Spot(starters),
                Enter = top,
                Skip = () => !starters.Visible,
            });
            L.Add(new TourStep
            {
                Title = "Add your first step",
                Body = "Add step opens the step picker. Steps come in groups: KEYS, MOUSE, WAIT, JUMPS and NUMBERS, with BLOCKS (if / else, loops) below. A new step goes under the step you picked, or at the end.",
                Try = "Click Add step, pick Press, then tap a key, like E.",
                DoneText = "That's a working macro already: it presses your key.",
                Done = () => cfg.Steps.Count(s => s.Kind == StepKind.Press && s.Vk != 0) > count[0],
                AutoNext = true,
                Area = () => Spot(keysInfo, btnAddStep, stepList, starters),
                Enter = () => { top(); count[0] = cfg.Steps.Count(s => s.Kind == StepKind.Press && s.Vk != 0); },
            });
            L.Add(new TourStep
            {
                Title = "Anatomy of a step",
                Body = "Every step is one row. From left to right:",
                Points = new[]
                {
                    "Number: drag it up or down to move the step.",
                    "Kind: click it to turn the step into another kind.",
                    "Value: the key, time, text or spot. Click to change it.",
                    "Switch: turns the step off without deleting it.",
                    "··· menu: copy, test this step, add a note, play from here.",
                    "Bottom edge: click it to insert a step below.",
                },
                Area = () => stepList.Rows.Count > 0 ? Spot(stepList.Rows[0]) : Spot(stepList),
                Enter = () => { top(); stepList.ScrollTo(0); },
                Skip = () => cfg.Steps.Count == 0,
            });
            L.Add(new TourStep
            {
                Title = "Give the game time",
                Body = "Games miss keys that come too fast. A Wait step pauses between actions. Give it a range, like 400 to 600 ms, and every round waits a little differently, like a person.",
                Try = "Add a Wait step, then set it to 500 ms.",
                DoneText = "Wait added. Click the time on its row to change it.",
                Done = () => kinds(StepKind.Wait) > count[0],
                Area = () => Spot(keysInfo, btnAddStep, stepList),
                Enter = () => { top(); count[0] = kinds(StepKind.Wait); },
            });
            L.Add(new TourStep
            {
                Title = "Loop a part",
                Body = "Start already plays the whole macro again and again until you stop it. A Repeat step loops just a part: it jumps back to a step a set number of times.",
                Points = new[] { "The arrows: on the left, every jump gets one. Solid for Repeat, dashed for If, Counter and Find any." },
                Try = "Add a Repeat step at the end.",
                DoneText = "See the arrow on the left? That's your loop.",
                Done = () => kinds(StepKind.Repeat) > count[0],
                Area = () => Spot(keysInfo, btnAddStep, flowGutter, stepList),
                Enter = () => { top(); count[0] = kinds(StepKind.Repeat); },
            });
            L.Add(new TourStep
            {
                Title = "Pick steps to work on them",
                Body = "Click a step to pick it. Ctrl or Shift click picks several. Ctrl+C, Ctrl+D and Delete work on what you picked.",
                Try = "Click any step.",
                DoneText = "Picked. A bar just opened under the list.",
                Done = () => stepList.SelectedCount > 0,
                AutoNext = true,
                Area = () => Spot(stepList),
                Enter = top,
                Skip = () => cfg.Steps.Count == 0,
            });
            L.Add(new TourStep
            {
                Title = "The picked-step bar",
                Points = new[]
                {
                    "Play from here: tries the macro from this step, without starting over.",
                    "Step by step: plays one step at a time and shows what each did.",
                    "Insert, Duplicate, Delete: change the list around it.",
                    "Several picked: turn them off, wrap them in a Repeat, or change all their waits at once.",
                },
                Area = () => Spot(stepBar),
                Skip = () => !stepBar.Visible,
            });
            L.Add(new TourStep
            {
                Title = "Or just record it",
                Body = "Record copies what you do, with the real timing. Press Record, play in your game, then press Esc or " + key + " to stop. Afterwards it offers to tidy up: merge waits, round the times, and turn something you did a few times into a loop.",
                Points = new[] { "Clicks too: turn on Record mouse too, in Playback below." },
                Try = "Press Record, type a few letters, then press Esc.",
                Area = () => Spot(keysInfo, btnRecord, flowGutter, stepList, recPanel),
                Enter = () => { top(); stepList.ClearSelection(); },
            });
            L.Add(new TourStep
            {
                Title = "How long a round takes",
                Body = "This line adds it up for you: how many steps, about how long one round takes, and what stops it.",
                Area = () => Spot(keysInfo),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Tools for bigger macros",
                Points = new[]
                {
                    "Undo and Redo: Ctrl+Z and Ctrl+Y.",
                    "Find: steps by key, note, picture or kind (Ctrl+F).",
                    "Text: the macro as text, one step per line (Ctrl+T).",
                    "Debug: one step at a time, with your variables.",
                    "Health: how often runs go clean, steps that fail, shorter waits and step timing.",
                    "Share: copy it as a code, or paste a friend's.",
                },
                Area = () => Spot(btnUndo, btnRedo, btnFind, btnTextView, btnDebug, btnTiming, btnShare),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Name, hotkey and history",
                Body = "The ··· button has the rest:",
                Points = new[]
                {
                    "Rename: a short name you'll recognize.",
                    "Hotkey: one key that plays this macro from anywhere, even in your game.",
                    "Copy steps to: another slot.",
                    "Version history: go back to an older version.",
                    "Clear: empties it. Undo brings it back.",
                },
                Area = () => Spot(btnSlotMenu),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Playback",
                Body = "How the macro plays:",
                Points = new[]
                {
                    "Step gap: an extra pause after every step.",
                    "Speed: 2 plays twice as fast, 0.5 at half speed.",
                    "Record mouse too: Record also catches clicks.",
                    "Play with Start: Start plays this macro.",
                    "Pause when another app is in front: turn it on to only play in your game.",
                },
                Area = () => Spot(cardPlay),
                Enter = () =>
                {
                    if (!pages[TabKeys].Visible) SelectTab(TabKeys);
                    if (cardPlay.Folded) cardPlay.Folded = false;
                    keysScroll.ScrollIntoView(cardPlay);
                },
                Leave = () => { if (playFolded && !cardPlay.Folded) cardPlay.Folded = true; top(); },
            });
            L.Add(new TourStep
            {
                Title = "Play it",
                Body = "Play with Start must be on (it turns on when you open the Macro tab). Then press Start or " + key + ". It counts down, then plays round after round until you press " + key + " again.",
                Points = cfg.Failsafe ? new[] { "Emergency stop: push the mouse into the top-left corner of your screen." } : null,
                Area = () => Spot(startBtn),
                Enter = top,
            });
            var fin = new TourStep { Title = "That's the Macro tab", Area = page };
            fin.Enter = () =>
            {
                top();
                bool newSlot = canNew && practice >= 0;
                bool changed = newSlot ? cfg.Slots[practice].Count > 0 || cfg.SlotNames[practice] != namesAtStart[practice]
                             : snapshot != null && Settings.StepsText(cfg.Slots[startSlot]) != snapText;
                fin.Body = "Press, Wait and Repeat are the heart of most macros. The step picker has many more: Type, Click, Drag, If, Counter, Wait for image, Run macro and others.";
                fin.Points = new[] { "Again later: the ? button at the bottom left, or F1." };
                if (!changed) fin.Choices = new[] { "Finish" };
                else if (newSlot) fin.Choices = new[] { "Keep \"" + cfg.SlotNames[practice] + "\"", "Remove it" };
                else fin.Choices = new[] { "Keep my changes", "Put it back as it was" };
                fin.Chosen = k =>
                {
                    if (k != 1 || !changed) { if (changed && newSlot) Flash("\"" + cfg.SlotNames[practice] + "\" is yours. The ··· button renames it."); return; }
                    if (ClickEngine.IsRunning || recording) { Flash("Stop the run first. Your practice steps are still there."); return; }
                    if (newSlot)
                    {
                        if (cfg.CurSlot == practice && startSlot != practice) SelectSlot(startSlot);
                        cfg.Slots[practice].Clear();
                        cfg.SlotNames[practice] = namesAtStart[practice];
                        if (cfg.CurSlot == practice) RebuildSteps();
                        cfg.Save();
                        UpdateHotkeyLabels();
                        UpdateSlotBar();
                        Flash("Practice macro removed");
                    }
                    else
                    {
                        if (cfg.CurSlot != startSlot) SelectSlot(startSlot);
                        CancelStepCapture();
                        cfg.Steps.Clear();
                        cfg.Steps.AddRange(snapshot.Select(x => x.Clone()));
                        RebuildSteps();
                        cfg.Save();
                        StepsCommitted();
                        Flash("Your macro is back the way it was");
                    }
                };
            };
            L.Add(fin);
            return L;
        }

        // ================= Image tour =================

        List<TourStep> ImageTour()
        {
            SelectTab(TabImage);
            if (detScroll.Visible) ClosePictureDetails();
            var picsAtStart = new HashSet<string>(targets.Select(t => t.Path ?? ""), StringComparer.OrdinalIgnoreCase);
            int modeAtStart = segMode.SelectedIndex;
            bool moreFolded = cardImgMore.Folded;
            var count = new int[1];
            var onAtStart = new Dictionary<string, bool>();
            var sawFlip = new bool[1];
            Func<Rectangle> page = () => Spot(pages[TabImage]);
            Action top = () =>
            {
                if (!pages[TabImage].Visible) SelectTab(TabImage);
                if (detScroll.Visible) ClosePictureDetails();
                imgScroll.ScrollToTop(tileGrid.Parent, 0);
            };
            Func<bool> none = () => tileGrid.Items.Count == 0;
            Func<List<Template>> added = () => targets.Where(t => !picsAtStart.Contains(t.Path ?? "")).ToList();
            string key = Settings.KeyName(cfg.HkStart);
            var L = new List<TourStep>();

            L.Add(new TourStep
            {
                Title = "Find pictures on your screen",
                Body = "Find image watches your screen for pictures you choose and clicks them the moment they show up: a Claim button, a fish biting, a pop-up to close.",
                Points = new[] { "Safe to try: pictures you add in this tour can be deleted at the end with one click." },
                Area = page,
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Capture a picture",
                Body = "Capture hides this window so you can drag a box around anything on your screen. One click, without dragging, picks a single color instead.",
                Points = new[] { "Small is better: capture something unique, like the icon on a button, not the whole button with its background. Small pictures are found faster and more often." },
                Try = "Click Capture, then drag a box around something on your screen.",
                DoneText = "Saved, and it's on, so Find image will look for it.",
                Done = () => added().Count > 0,
                AutoNext = true,
                Area = () => Spot(btnCapture),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "More ways to add one",
                Points = new[]
                {
                    "Paste: cut out part of the screen with Win+Shift+S, then Paste here (or Ctrl+V).",
                    "Import: picture files from your PC.",
                    "Capture key: one key grabs the area around your mouse, even inside your game. It's in More options.",
                },
                Area = () => Spot(btnPaste, btnImportPic),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Your pictures",
                Body = "Each tile is one picture. Only pictures that are on get searched.",
                Points = new[]
                {
                    "Click a tile: turns it on or off.",
                    "Drag a tile: changes the order. When several are on screen, the first one found wins. The number on a tile is its place.",
                    "Right-click, or its ··· corner: the picture's menu.",
                },
                Try = "Click a tile to turn it off, then click it again to turn it back on.",
                DoneText = "Off pictures are skipped, never deleted.",
                Done = () =>
                {
                    foreach (var t in tileGrid.Items)
                    {
                        bool was;
                        if (!onAtStart.TryGetValue(t.Name, out was)) continue;
                        if (cfg.IsImgOn(t.Name) != was) { sawFlip[0] = true; return false; }
                    }
                    return sawFlip[0];
                },
                AutoNext = true,
                Area = () => Spot(tileGrid),
                Enter = () =>
                {
                    top();
                    sawFlip[0] = false;
                    onAtStart.Clear();
                    foreach (var t in tileGrid.Items) onAtStart[t.Name] = cfg.IsImgOn(t.Name);
                },
                Skip = none,
            });
            L.Add(new TourStep
            {
                Title = "Each picture has its own settings",
                Body = "Where on the picture to click, what to do when it's found, and more. They live on the picture's own page.",
                Try = "Right-click a picture, then pick Details.",
                DoneText = "This is the picture's own page.",
                Done = () => detScroll.Visible,
                AutoNext = true,
                Area = () => Spot(tileGrid),
                Enter = top,
                Skip = none,
            });
            L.Add(new TourStep
            {
                Title = "The picture's page",
                Points = new[]
                {
                    "Click spot: click on the picture to set exactly where it clicks.",
                    "Trim and Erase: cut away background that changes, so it's found more often.",
                    "When it's found: left, right or double click, just move there, or press a key.",
                    "Below that: its own match, a wait before clicking it again, and how long it must stay on screen.",
                    "All pictures: back to the grid (Esc too).",
                },
                Area = () => Spot(detScroll),
                Skip = () => !detScroll.Visible,
                Leave = () => { if (detScroll.Visible) ClosePictureDetails(); },
            });
            L.Add(new TourStep
            {
                Title = "Folders",
                Body = "Folders work like on your PC. Click one to open it, Back (or Backspace) to go up. Capture puts new pictures in the folder you're in.",
                Points = new[]
                {
                    "Drag a picture onto a folder: moves it there.",
                    "The trash button, or a folder's ··· menu: delete the folder.",
                    "All: every picture from every folder at once.",
                    "Hidden: keeps a picture's file but never searches for it.",
                },
                Area = () => Spot(folderBar, tileGrid),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Test before you run",
                Body = "Test all looks at your screen right now and labels every tile:",
                Points = new[]
                {
                    "Found: with how close it matched, in %.",
                    "Only with Loose: it's there, but only with the loosest match.",
                    "Not on screen: not there right now.",
                },
                Try = "Click Test all, then look at the tiles.",
                DoneText = "Each tile now says what it found.",
                Done = () => testAllCount > count[0],
                Area = () => Spot(btnTestAll, tileGrid),
                Enter = () => { top(); count[0] = testAllCount; },
                Skip = none,
            });
            L.Add(new TourStep
            {
                Title = "Where to look",
                Body = "The less of the screen it searches, the faster it is, and it can't find look-alikes on your other screen.",
                Points = new[]
                {
                    "Screens: all of them, or one. You can also click a screen on the map further down.",
                    "Window: only the window in front, your game, wherever it is.",
                    "Box: only inside a box you draw.",
                },
                Area = () => Row(btnArea),
                Enter = () => { if (!pages[TabImage].Visible) SelectTab(TabImage); imgScroll.ScrollToTop(segLook.Parent, Theme.S(8)); },
            });
            L.Add(new TourStep
            {
                Title = "Put mouse back",
                Points = new[]
                {
                    "On: the mouse jumps to the picture, clicks, and comes straight back.",
                    "Off: the mouse stays where it clicked.",
                },
                Area = () => Row(tglReturn),
                Enter = () => { if (!pages[TabImage].Visible) SelectTab(TabImage); imgScroll.ScrollToTop(segLook.Parent, Theme.S(8)); },
            });
            L.Add(new TourStep
            {
                Title = "How exact",
                Points = new[]
                {
                    "Exact: the same pixels. Fast, but a small color change breaks it.",
                    "Close: small color changes are fine. The best place to start.",
                    "Loose: for glowing or moving things. It can find the wrong thing, so test first.",
                },
                Area = () => Row(segLevel),
                Enter = () => { if (!pages[TabImage].Visible) SelectTab(TabImage); imgScroll.ScrollToTop(segLevel.Parent, Theme.S(8)); },
            });
            L.Add(new TourStep
            {
                Title = "When it's found",
                Points = new[]
                {
                    "Click once: one click each time it shows up.",
                    "Keep clicking: clicks at your Click tab speed while it's on screen.",
                },
                Area = () => Row(segOnce),
                Enter = () => { if (!pages[TabImage].Visible) SelectTab(TabImage); imgScroll.ScrollToTop(segLevel.Parent, Theme.S(8)); },
            });
            L.Add(new TourStep
            {
                Title = "More options",
                Points = new[]
                {
                    "Look at the screen: Fast, Normal, or Light (easy on your PC).",
                    "Wait after a click: rest before looking again.",
                    "Capture key: press it in your game to capture the area around your mouse.",
                    "Box around the mouse: how big that capture is.",
                },
                Area = () => Spot(cardImgMore),
                Enter = () =>
                {
                    if (!pages[TabImage].Visible) SelectTab(TabImage);
                    if (cardImgMore.Folded) cardImgMore.Folded = false;
                    LayoutImagePage();
                    imgScroll.ScrollIntoView(cardImgMore);
                },
                Leave = () => { if (moreFolded && !cardImgMore.Folded) cardImgMore.Folded = true; LayoutImagePage(); },
            });
            L.Add(new TourStep
            {
                Title = "Run it",
                Body = "This line says what Start will look for. Opening the Image tab makes Start use pictures (or click this line when it offers to). Then press Start or " + key + ". It keeps looking and clicking until you press " + key + " again.",
                Points = new[] { "In a macro: Wait for image and Find any steps react to pictures in the middle of a macro." },
                Area = () => Spot(imgInfo),
                Enter = top,
            });
            var fin = new TourStep { Title = "That's Find image", Area = page };
            fin.Enter = () =>
            {
                top();
                var mine = added();
                fin.Body = "Capture small, check with Test all, and look only where you need to. That's most of it.";
                fin.Points = new[] { "Again later: the ? button at the bottom left, or F1." };
                fin.Choices = mine.Count == 0 ? new[] { "Finish" }
                    : mine.Count == 1 ? new[] { "Keep the picture", "Delete it" }
                    : new[] { "Keep the " + mine.Count + " pictures", "Delete them" };
                fin.Chosen = k =>
                {
                    if (k != 1 || mine.Count == 0) return;
                    if (ClickEngine.IsRunning) { Flash("Stop the run first. The pictures are still there."); return; }
                    foreach (var t in mine) DeletePicture(t);
                    if (segMode.SelectedIndex != modeAtStart) segMode.SelectedIndex = modeAtStart;   // Capture switched to Find image
                    Flash(mine.Count == 1 ? "Practice picture moved to the Recycle Bin" : mine.Count + " practice pictures moved to the Recycle Bin");
                };
            };
            L.Add(fin);
            return L;
        }
    }
}
