using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Logic tour: blocks (If / Else, loops), the check picker, fold, wrap, variables, problem check and the live view.
    partial class MainForm
    {
        public const int TourLogic = 2;   // cfg.Tours bit 16: finished

        List<TourStep> LogicTour()
        {
            SelectTab(TabKeys);
            var snapshot = cfg.Steps.Select(x => x.Clone()).ToList();
            string snapText = Settings.StepsText(snapshot);
            int slotAtStart = cfg.CurSlot;
            Func<Rectangle> page = () => Spot(pages[TabKeys]);
            Action top = () =>
            {
                if (!pages[TabKeys].Visible) SelectTab(TabKeys);
                keysScroll.ScrollToTop(slotPicker.Parent, 0);
            };
            Func<int> firstIf = () => cfg.Steps.FindIndex(s => s.Kind == StepKind.Block && Logic.BT(s) == BlockType.If);
            Func<int, Rectangle> rowSpot = i => i >= 0 && i < stepList.Rows.Count && stepList.Rows[i].Visible ? Spot(stepList.Rows[i]) : Spot(stepList);
            var L = new List<TourStep>();

            L.Add(new TourStep
            {
                Title = "Macros that decide",
                Body = "Blocks hold steps inside them and choose what runs: If the boss shows, use skills; else keep farming. Loop 10 times. Wait until the loot shows up.",
                Points = new[]
                {
                    "Everything reads like a sentence. No step numbers to jump to.",
                    "Safe to try: at the end, one click puts this macro back as it was.",
                },
                Area = page,
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Add an If block",
                Body = "Add step has a BLOCKS row at the bottom: If / Else, Loop, While, Until, Wait until, Random, Choose, Try, Whenever, When idle and Actions.",
                Try = "Click Add step, then If / Else. Pick any check (Always is fine) and press OK.",
                DoneText = "That's an If block: IF, its steps, ELSE, END.",
                Done = () => firstIf() >= 0,
                AutoNext = true,
                Area = () => Spot(btnAddStep, stepList),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "It reads like a sentence",
                Body = "The colored tag says what the block is. Next to it, its check in plain words. Click the words to change the check: no typing, just pick.",
                Points = new[]
                {
                    "The check picker: picture on screen, pixel color, number on screen, variable, window, key held, mouse area, every Nth round, chance, clock.",
                    "NOT flips a check. ALL / ANY joins them. \"Reads as\" shows the sentence. Test now checks it on your screen.",
                    "The number on the right counts the steps inside. Click it to fold the block.",
                },
                Area = () => rowSpot(firstIf()),
                Enter = () => { top(); int i = firstIf(); if (i >= 0) stepList.ScrollTo(i); },
                Skip = () => firstIf() < 0,
            });
            L.Add(new TourStep
            {
                Title = "Else if, Else, End",
                Body = "Steps between IF and ELSE run when the check is true. Steps under ELSE run when it isn't. END closes the block.",
                Points = new[]
                {
                    "END has buttons to add more: + Else if (another check), + Else.",
                    "Drag a step's number into a block, or out of it. Moving IF moves the whole block.",
                    "The colored lines on the left show which block a step is in.",
                },
                Area = () =>
                {
                    int i = firstIf();
                    var sh = Logic.Build(cfg.Steps);
                    int e = i >= 0 && i < sh.N ? Math.Min(sh.N - 1, sh.End[i]) : -1;
                    return e >= 0 ? rowSpot(e) : Spot(stepList);
                },
                Enter = () =>
                {
                    top();
                    int i = firstIf();
                    var sh = Logic.Build(cfg.Steps);
                    if (i >= 0 && i < sh.N) stepList.ScrollTo(Math.Min(sh.N - 1, sh.End[i]));
                },
                Skip = () => firstIf() < 0,
            });
            L.Add(new TourStep
            {
                Title = "Put steps in a block",
                Body = "Already have steps? Pick them (click, Shift-click), then Put in block on the bar below. Or right-click a step: Put it in a block.",
                Points = new[] { "Loop repeats them, If runs them only when true, Try catches a step that fails, Action gives them a name to Call." },
                Area = () => Spot(stepList),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Variables",
                Body = "Vars opens your variables: start values, what they are right now while it plays, and which steps use them.",
                Points = new[]
                {
                    "Built-in values are always there: round, lap, seconds, hour, mouse_x, random and more.",
                    "Set steps change them with dropdowns: add 10 to gold, take 1 away from lives.",
                },
                Area = () => Spot(btnVars),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Check for problems",
                Body = "The ⋯ menu has Check for problems: a block with no End, a loop with no wait, a Break outside a loop. Many have a Fix button.",
                Points = new[] { "Old macros with \"go to step\" jumps: Turn old jumps into blocks, in the same menu." },
                Area = () => Spot(btnSlotMenu),
                Enter = top,
            });
            L.Add(new TourStep
            {
                Title = "Watch it think",
                Body = "While it plays, block headers show what they decided: TRUE, FALSE, lap 3, the option Random picked. Branches it skipped fade out.",
                Points = new[] { "Vars shows the last decisions too, newest first." },
                Area = () => Spot(stepList),
                Enter = top,
            });
            var fin = new TourStep { Title = "That's logic", Area = page };
            fin.Enter = () =>
            {
                top();
                bool changed = cfg.CurSlot == slotAtStart && Settings.StepsText(cfg.Steps) != snapText;
                fin.Body = "Starters has a Logic tab with ready-made ones: heal when low, boss or farm, farm until full. Empty a macro to see them.";
                fin.Points = new[] { "Text view (Ctrl+T) shows blocks too, indented: if, elseif, else, loop, end." };
                fin.Choices = changed ? new[] { "Keep my changes", "Put it back as it was" } : new[] { "Finish" };
                fin.Chosen = k =>
                {
                    if (k != 1 || !changed) return;
                    if (ClickEngine.IsRunning || recording) { Flash("Stop the run first. Your steps are still there."); return; }
                    if (cfg.CurSlot != slotAtStart) SelectSlot(slotAtStart);
                    CancelStepCapture();
                    cfg.Steps.Clear();
                    cfg.Steps.AddRange(snapshot.Select(x => x.Clone()));
                    RebuildSteps();
                    cfg.Save();
                    StepsCommitted();
                    Flash("Your macro is back the way it was");
                };
            };
            L.Add(fin);
            return L;
        }
    }
}
