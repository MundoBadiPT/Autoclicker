using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Macro tab editing: the step picker (Add step, change a step's kind, insert between rows),
    // the bar for picked steps, and Find.
    partial class MainForm
    {
        ActionBar stepBar;
        InputBox findBox;
        PillButton btnFind;
        int[] stepBarActs = new int[0];

        const int ListTop = 124, ListH = 276;

        // ---- the step picker ----

        /// <summary>Add step: pick a kind; the step goes below the picked step (or at the end).</summary>
        void AddStep()
        {
            if (ClickEngine.IsRunning || recording) return;
            if (cfg.Steps.Count >= 500) { Flash("That's the limit (500 steps)"); return; }
            int at = stepList.SelectedCount > 0 ? stepList.Selected.Max() + 1 : cfg.Steps.Count;
            var p = new StepPalette(at < cfg.Steps.Count ? "ADD A STEP BELOW STEP " + at : "ADD A STEP AT THE END", -1);
            p.Picked += k => BeginInvoke(new Action(() => InsertStepAt(at, k)));
            p.PickedBlock += c => BeginInvoke(new Action(() => InsertLogicAt(at, c)));
            StepPalette.ShowAt(btnAddStep, PaletteSpot(btnAddStep, p), p);
        }

        /// <summary>Where a palette fits: under the control, right-aligned to it, kept on screen.</summary>
        Point PaletteSpot(Control anchor, StepPalette p)
        {
            var wa = Screen.FromControl(this).WorkingArea;
            var sc = anchor.PointToScreen(Point.Empty);
            int x = anchor.Width - p.Width;
            if (sc.X + x < wa.Left) x = wa.Left - sc.X;
            int y = anchor.Height + Theme.S(4);
            if (sc.Y + y + p.Height > wa.Bottom) y = -p.Height - Theme.S(4);
            return new Point(x, y);
        }

        /// <summary>Inserts a new step of a kind, keeping every jump pointing at the same step.</summary>
        void InsertStepAt(int at, StepKind kind)
        {
            if (ClickEngine.IsRunning || recording || cfg.Steps.Count >= 500) return;
            at = Math.Max(0, Math.Min(cfg.Steps.Count, at));
            var st = new MacroStep { Kind = StepKind.Press };
            var order = cfg.Steps.ToList();
            order.Insert(at, st);
            ApplyStepOrder(order);           // shifts the step numbers that jumps go to
            stepList.ClearSelection();
            stepList.ScrollTo(at);
            if (kind == StepKind.Press)
            {
                BeginStepCapture(at);
                Flash("Press the key for step " + (at + 1) + ". Click Press to change the action.");
                return;
            }
            int undo = undoStack.Count;
            SetStepKind(at, kind);
            if (undoStack.Count > undo) undoStack.RemoveAt(undoStack.Count - 1);   // one Undo takes the whole insert back
            UpdateUndoButton();
            if (kind == StepKind.SetVar) BuildSetStep(at, true);
        }

        /// <summary>The step's kind was clicked: the same picker, to change it.</summary>
        void ShowKindPalette(StepRow row)
        {
            int i = row.Index;
            var p = new StepPalette("CHANGE STEP " + (i + 1) + " TO", (int)row.S.Kind);
            p.Picked += k => BeginInvoke(new Action(() => SetStepKind(i, k)));
            var sc = row.PointToScreen(Point.Empty);
            var wa = Screen.FromControl(this).WorkingArea;
            int y = row.Height;
            if (sc.Y + y + p.Height > wa.Bottom) y = -p.Height;
            StepPalette.ShowAt(row, new Point(Math.Max(wa.Left - sc.X, Theme.S(38) - Theme.S(10)), y), p);
        }

        /// <summary>The bottom edge of a row was clicked: insert below it.</summary>
        void ShowInsertPalette(StepRow row)
        {
            if (cfg.Steps.Count >= 500) { Flash("That's the limit (500 steps)"); return; }
            int at = row.Index + 1;
            var p = new StepPalette("INSERT A STEP BELOW STEP " + (row.Index + 1), -1);
            p.Picked += k => BeginInvoke(new Action(() => InsertStepAt(at, k)));
            p.PickedBlock += c => BeginInvoke(new Action(() => InsertLogicAt(at, c)));
            var sc = row.PointToScreen(Point.Empty);
            var wa = Screen.FromControl(this).WorkingArea;
            int y = row.Height;
            if (sc.Y + y + p.Height > wa.Bottom) y = -p.Height;
            StepPalette.ShowAt(row, new Point(Math.Max(wa.Left - sc.X, 0), y), p);
        }

        // ---- the bar for picked steps ----

        void BuildStepBar(Card card)
        {
            stepBar = card.Add(new ActionBar(), 32, ListTop + ListH - 38, 424, 38);
            stepBar.Visible = false;
            stepBar.Chosen += k => { if (k >= 0 && k < stepBarActs.Length) BeginInvoke(new Action(() => StepBarAct(stepBarActs[k]))); };
            stepList.SelectionChanged += (s, e) => UpdateStepBar();
        }

        // what the bar's buttons do
        const int ActPlay = 0, ActDebug = 1, ActInsert = 2, ActDup = 3, ActDelete = 4, ActOff = 5, ActWrap = 6, ActWaits = 7;

        void UpdateStepBar()
        {
            if (stepBar == null) return;
            var pick = stepList.Selected.OrderBy(x => x).ToList();
            bool show = pick.Count > 0 && !ClickEngine.IsRunning && !recording && pick.All(i => i < cfg.Steps.Count);
            if (show)
            {
                if (pick.Count == 1)
                {
                    stepBar.Label = "Step " + (pick[0] + 1);
                    stepBar.Items = new[] { "\u25b6 Play from here", "Step by step", "Insert", "Duplicate", "Delete" };
                    stepBarActs = new[] { ActPlay, ActDebug, ActInsert, ActDup, ActDelete };
                }
                else
                {
                    bool allOff = pick.Where(i => cfg.Steps[i].HasSwitch).All(i => cfg.Steps[i].Off);
                    stepBar.Label = pick.Count + " picked";
                    stepBar.Items = new[] { allOff ? "Turn on" : "Turn off", "Duplicate", "Put in block", "Waits ×", "Delete" };
                    stepBarActs = new[] { ActOff, ActDup, ActWrap, ActWaits, ActDelete };
                }
                stepBar.Danger = stepBarActs.Select(a => a == ActDelete).ToArray();
                stepBar.Invalidate();
            }
            if (stepBar.Visible != show)
            {
                stepBar.Visible = show;
                // the list makes room for the bar, so its last row isn't hidden
                int h = Theme.S(show ? ListH - 42 : ListH);
                stepList.Height = h;
                flowGutter.Height = h;
                if (show) stepBar.BringToFront();
            }
        }

        void StepBarAct(int act)
        {
            if (ClickEngine.IsRunning || recording) return;
            var pick = stepList.Selected.OrderBy(x => x).Where(i => i < cfg.Steps.Count).ToList();
            if (pick.Count == 0) return;
            switch (act)
            {
                case ActPlay: PlayFromStep(pick[0]); break;
                case ActDebug: StartDebug(pick[0]); break;
                case ActInsert: if (pick[0] < stepList.Rows.Count) ShowInsertPalette((StepRow)stepList.Rows[pick[0]]); break;
                case ActDup: if (pick.Count == 1) DuplicateStep(pick[0]); else DuplicateSelected(); break;
                case ActDelete: DeleteSteps(pick); break;
                case ActOff: SetStepsOff(pick, !pick.All(i => cfg.Steps[i].Off)); break;
                case ActWrap: ShowWrapMenu(stepBar, new Point(stepBar.Width / 2 - Theme.S(60), -Theme.S(8) - Theme.S(8 * 34)), pick); break;
                case ActWaits: ShowWaitsMenu(pick); break;
            }
        }

        /// <summary>Adds a Repeat after the picked steps that goes back to the first of them (2 times in total).</summary>
        void WrapInRepeat(List<int> pick)
        {
            if (cfg.Steps.Count >= 500) { Flash("That's the limit (500 steps)"); return; }
            int first = pick.Min(), last = pick.Max();
            var order = cfg.Steps.ToList();
            var from = order[first];
            var rep = new MacroStep { Kind = StepKind.Repeat, Count = 2 };
            order.Insert(last + 1, rep);
            ApplyStepOrder(order);
            rep.Target = cfg.Steps.IndexOf(from) + 1;
            RebuildSteps();
            cfg.Save();
            int at = cfg.Steps.IndexOf(rep);
            stepList.ScrollTo(at);
            Flash("Steps " + (first + 1) + " to " + (last + 1) + " now play 2 times. Change the number on step " + (at + 1) + ".");
        }

        /// <summary>Makes the picked steps' waits and holds longer or shorter.</summary>
        void ShowWaitsMenu(List<int> pick)
        {
            var timed = pick.Where(i => cfg.Steps[i].Kind == StepKind.Wait || cfg.Steps[i].Kind == StepKind.Hold).ToList();
            if (timed.Count == 0) { Flash("None of the picked steps is a Wait or a Hold"); return; }
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            foreach (var f in new[] { 0.5, 0.75, 1.25, 1.5, 2.0 })
            {
                double ff = f;
                var it = new ToolStripMenuItem("× " + f.ToString("0.##", CultureInfo.CurrentCulture) + (f < 1 ? "  (shorter)" : "  (longer)"))
                { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(new Action(() =>
                {
                    foreach (int i in timed)
                    {
                        var st = cfg.Steps[i];
                        st.Ms = Math.Max(st.Kind == StepKind.Hold ? 50 : 0, (int)Math.Round(st.Ms * ff));
                        if (st.Ms2 > 0) st.Ms2 = Math.Max(st.Ms, (int)Math.Round(st.Ms2 * ff));
                    }
                    RebuildSteps();
                    cfg.Save();
                    StepsCommitted();
                    Flash(timed.Count + (timed.Count == 1 ? " wait" : " waits and holds") + " × " + ff.ToString("0.##", CultureInfo.CurrentCulture));
                }));
                m.Items.Add(it);
            }
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(stepBar, new Point(stepBar.Width - Theme.S(160), -Theme.S(8) - m.PreferredSize.Height));
        }

        // ---- find ----

        void BuildFind(Card card)
        {
            findBox = card.Add(new InputBox { Placeholder = "Find: a key, note, picture or kind" }, 16, 82, 206, 34);
            findBox.Box.Font = Theme.F(12f);
            findBox.Visible = false;
            findBox.Box.TextChanged += (s, e) => FindSteps(findBox.Box.Text);
            findBox.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { CloseFind(); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter) { FindSteps(findBox.Box.Text, true); e.Handled = e.SuppressKeyPress = true; }
            };
            findBox.Box.Leave += (s, e) => { if (findBox.Box.Text.Trim().Length == 0) CloseFind(); };
        }

        void OpenFind()
        {
            if (findBox == null) return;
            keysInfo.Visible = false;
            findBox.Visible = true;
            findBox.Box.Focus();
            findBox.Box.SelectAll();
        }

        void CloseFind()
        {
            if (findBox == null || !findBox.Visible) return;
            findBox.Visible = false;
            keysInfo.Visible = true;
            findBox.Box.Text = "";
        }

        int findNext;

        /// <summary>Picks every step that matches and shows the first one (Enter: the next one).</summary>
        void FindSteps(string q, bool next = false)
        {
            q = (q ?? "").Trim();
            if (q.Length == 0) { stepList.ClearSelection(); return; }
            var hits = new List<int>();
            for (int i = 0; i < cfg.Steps.Count; i++) if (StepMatches(cfg.Steps[i], q)) hits.Add(i);
            if (hits.Count == 0) { stepList.ClearSelection(); Flash("No step matches \"" + q + "\""); return; }
            stepList.SetSelection(hits);
            findNext = next ? (findNext + 1) % hits.Count : 0;
            stepList.ScrollTo(hits[findNext]);
        }

        bool StepMatches(MacroStep s, string q)
        {
            Func<string, bool> has = t => !string.IsNullOrEmpty(t) && t.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            if (has(StepRow.KindNames[(int)s.Kind]) || has(s.Note) || has(s.Text) || has(s.Goto)) return true;
            if (s.NeedsKey && s.Vk > 0 && string.Equals(MacroStep.KeyText(s.Vk, s.Mods), q, StringComparison.OrdinalIgnoreCase)) return true;
            if (s.NeedsKey && s.Vk > 0 && q.Length > 1 && has(MacroStep.KeyText(s.Vk, s.Mods))) return true;
            if (s.Kind == StepKind.RunMacro && s.Count >= 0 && s.Count < Settings.SlotCount && has(cfg.SlotNames[s.Count])) return true;
            if (s.Kind == StepKind.FindAny && s.Branches().Any(b => has(b.Name))) return true;
            return false;
        }
    }
}
