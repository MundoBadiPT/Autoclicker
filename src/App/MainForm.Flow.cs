using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Beta tab: the current macro as a node graph (FlowGraph / FlowCanvas). It edits the same steps as the
    // Macro tab: the picked block's step row shows under the graph and works like it does there.
    partial class MainForm
    {
        FlowView flowTab;
        FlowForm flowBig;
        FlowGraph flowGraph;
        MacroStep flowPickStep;
        int flowPickKey = FlowGraph.None;
        bool flowDirty = true, flowRefitNext = true;
        /// <summary>Blocks you placed by hand, by step. Saved per macro in cfg.FlowPos (by step number).</summary>
        readonly Dictionary<MacroStep, PointF> flowPos = new Dictionary<MacroStep, PointF>();
        List<MacroStep> flowPosList;     // the step list flowPos was loaded for
        List<MacroStep> flowLast;        // the steps at the last refresh (an undo swaps them for copies)
        int flowSlot = -1;
        int flowLiveSeen = -2, flowActiveSeen = -2;
        bool flowLockSeen;

        IEnumerable<FlowView> FlowViews()
        {
            if (flowTab != null) yield return flowTab;
            if (flowBig != null && !flowBig.IsDisposed) yield return flowBig.View;
        }

        bool FlowShowing { get { return (flowTab != null && pages[TabFlow].Visible) || (flowBig != null && !flowBig.IsDisposed); } }

        void BuildFlowPage(Control pg)
        {
            flowTab = At(pg, new FlowView(), 0, 0, 486, 408, Theme.Bg);
            HookFlowView(flowTab);
        }

        void HookFlowView(FlowView v)
        {
            v.Picker.Pressed += (s, e) => ShowSlotPicker(v.Picker);
            tips.SetToolTip(v.Picker, "Pick which macro to see and edit (the same one as in the Macro tab)");
            v.Undo.Pressed += (s, e) => UndoSteps();
            tips.SetToolTip(v.Undo, "Undo (Ctrl+Z)");
            v.Redo.Pressed += (s, e) => RedoSteps();
            tips.SetToolTip(v.Redo, "Redo (Ctrl+Y)");
            v.Add.Pressed += (s, e) => FlowAddStep(v);
            tips.SetToolTip(v.Add, "Adds a step after the picked block (or at the end)");
            var c = v.Canvas;
            c.Picked += k => FlowPick(k);
            c.Placed += (k, at) => FlowPlaced(v, k, at);
            c.Dropped += FlowDropped;
            c.AddOnWire += (at, p) => FlowInsertMenu(v.Canvas, at, p);
            c.NodeMenu += k => { var row = v.Row as StepRow; if (row != null) FlowRowAct(row, "menu"); };
            c.DeleteNode += k => { if (k >= 0 && k < cfg.Steps.Count) DeleteSteps(new List<int> { k }); };
            c.Tidy += (s, e) => FlowTidy();
            c.FullScreen += (s, e) => { if (v.Canvas.Big) { if (flowBig != null) flowBig.Close(); } else OpenFlowBig(); };
        }

        // ---------------- keeping it up to date ----------------

        /// <summary>The steps changed (called from RebuildSteps): redraw now if it shows, or when it next shows.</summary>
        void FlowStepsChanged()
        {
            KeepFlowPlaces();
            flowDirty = true;
            if (FlowShowing && IsHandleCreated) BeginInvoke(new Action(() => { if (flowDirty) RefreshFlow(); }));
        }

        void RefreshFlow()
        {
            if (flowTab == null) return;
            flowDirty = false;
            KeepFlowPlaces();
            var steps = cfg.Steps;
            bool fit = flowRefitNext || flowSlot != cfg.CurSlot;
            flowRefitNext = false;
            flowSlot = cfg.CurSlot;
            // an undo swaps the steps for copies: keep the pick on the same place
            if (flowPickStep != null && !steps.Contains(flowPickStep))
            {
                int was = flowLast == null ? -1 : flowLast.IndexOf(flowPickStep);
                flowPickStep = was >= 0 && was < steps.Count && steps[was].Kind == flowPickStep.Kind ? steps[was] : null;
            }
            flowLast = steps.ToList();
            flowGraph = null;
            if (flowPickStep != null) flowPickKey = steps.IndexOf(flowPickStep);
            else if (flowPickKey >= 0) flowPickKey = FlowGraph.None;
            bool locked = ClickEngine.IsRunning || recording;
            foreach (var v in FlowViews())
            {
                v.Canvas.ReadOnly = locked;
                var g = BuildFlowGraph(v);
                if (flowGraph == null) flowGraph = g;
                v.Canvas.SetGraph(g, fit);
                v.Canvas.Pick = flowPickKey;
                v.Add.Locked = locked;
                v.Undo.Locked = undoStack.Count == 0 || locked;
                v.Redo.Locked = redoStack.Count == 0 || locked;
                v.Picker.Set(cfg.CurSlot + 1, cfg.SlotNames[cfg.CurSlot], SlotSummary(cfg.CurSlot));
                v.Picker.Locked = recording;
            }
            ShowFlowEditor();
        }

        /// <summary>The picked block's step row under the graph (each view gets its own row).</summary>
        void ShowFlowEditor()
        {
            int i = flowPickStep == null ? -1 : cfg.Steps.IndexOf(flowPickStep);
            foreach (var v in FlowViews())
            {
                if (i < 0)
                {
                    v.ShowHint(flowPickKey == FlowGraph.Start ? "Start: the macro begins here each round. Press Start (or your Start key) to play it."
                             : flowPickKey == FlowGraph.End ? "End: the round is over. The macro starts again from the top until you stop it (or a stop rule does)."
                             : cfg.Steps.Count == 0 ? "No steps yet. Press Add step, or record one in the Macro tab."
                             : "Click a block to edit its step here. Click the + on a wire to add a step there.");
                    continue;
                }
                var row = new StepRow(i, cfg.Steps[i], cfg.Steps.Count) { BackColor = Theme.Bg };
                // the same look as in the Macro tab (block colors, End buttons, problems), without the indent
                var src = stepList != null && i < stepList.Rows.Count ? stepList.Rows[i] as StepRow : null;
                if (src != null)
                {
                    row.LogicColor = src.LogicColor;
                    row.InsideCount = src.InsideCount;
                    row.Sentence = src.Sentence;
                    row.Problem = src.Problem;
                    row.AddBranches.AddRange(src.AddBranches);
                }
                row.Act += FlowRowAct;
                row.Locked = ClickEngine.IsRunning || recording;
                v.ShowRow(row);
            }
        }

        /// <summary>A click on the row under the graph: the Macro tab's handler does it, then the graph catches up.</summary>
        void FlowRowAct(StepRow row, string what)
        {
            OnStepAction(row, what);
            if (what == "changed" || what == "toggle" || what == "key")
            {
                flowDirty = true;
                BeginInvoke(new Action(() =>
                {
                    if (!flowDirty || flowGraph == null) return;
                    // the row stays (you may be typing in it): only the blocks are drawn again
                    flowDirty = false;
                    flowGraph = null;
                    foreach (var v in FlowViews())
                    {
                        var g = BuildFlowGraph(v);
                        if (flowGraph == null) flowGraph = g;
                        v.Canvas.SetGraph(g, false);
                    }
                }));
            }
        }

        /// <summary>The graph for a view: its line wraps to suit the view's width; hand moves are nudges from the automatic places.</summary>
        FlowGraph BuildFlowGraph(FlowView v)
        {
            var steps = cfg.Steps;
            float wrap = Math.Max(700f, Math.Min(1700f, v.Canvas.Width / Math.Max(0.1f, Theme.Scale) / 0.72f));
            var g = FlowGraph.Build(steps, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))], wrap);
            g.ApplyPlaces(node => { PointF p; return node.IsStep && node.Step < steps.Count && flowPos.TryGetValue(steps[node.Step], out p) ? p : (PointF?)null; });
            return g;
        }

        void FlowPick(int key)
        {
            flowPickKey = key;
            flowPickStep = key >= 0 && key < cfg.Steps.Count ? cfg.Steps[key] : null;
            foreach (var v in FlowViews()) v.Canvas.Pick = key;
            ShowFlowEditor();
        }

        // ---------------- placing and moving blocks ----------------

        void FlowPlaced(FlowView view, int key, PointF at)
        {
            var node = view.Canvas.Graph == null ? null : view.Canvas.Graph.Find(key);
            if (node == null || key < 0 || key >= cfg.Steps.Count) return;
            flowPos[cfg.Steps[key]] = new PointF(at.X - node.Auto.X, at.Y - node.Auto.Y);   // kept as a nudge, so both views agree
            SaveFlowPlaces();
            foreach (var v in FlowViews())
            {
                if (v.Canvas.Graph == null) continue;
                v.Canvas.Graph.ApplyPlaces(n => { PointF p; return n.IsStep && n.Step < cfg.Steps.Count && flowPos.TryGetValue(cfg.Steps[n.Step], out p) ? p : (PointF?)null; });
                v.Canvas.Invalidate();
            }
        }

        void FlowTidy()
        {
            flowPos.Clear();
            SaveFlowPlaces();
            flowRefitNext = true;
            RefreshFlow();
            Flash("Blocks put back in their places");
        }

        /// <summary>A block was dropped on a wire: its step (or whole block) moves to that place in the macro.</summary>
        void FlowDropped(int key, int insertAt)
        {
            if (ClickEngine.IsRunning || recording || key < 0 || key >= cfg.Steps.Count) { RefreshFlow(); return; }
            var list = cfg.Steps.ToList();
            var sh = Logic.Build(list);
            int last = sh.IsOpener(key) ? Math.Min(sh.N - 1, sh.End[key]) : key;
            if (insertAt >= key && insertAt <= last + 1) { RefreshFlow(); return; }   // onto its own wires: stays
            var blk = list.GetRange(key, last - key + 1);
            list.RemoveRange(key, blk.Count);
            int at = insertAt > last ? insertAt - blk.Count : insertAt;
            list.InsertRange(Math.Max(0, Math.Min(list.Count, at)), blk);
            foreach (var s in blk) flowPos.Remove(s);   // the layout puts it in its new place
            flowPickStep = blk[0];
            stepList.ClearSelection();
            ApplyStepOrder(list, new[] { blk[0] });
            BeginInvoke(new Action(() => { int k = cfg.Steps.IndexOf(blk[0]); foreach (var v in FlowViews()) v.Canvas.Reveal(k); }));
            Flash(blk.Count > 1 ? "Moved the block (" + blk.Count + " rows) to step " + (cfg.Steps.IndexOf(blk[0]) + 1) : "Moved to step " + (cfg.Steps.IndexOf(blk[0]) + 1));
        }

        // ---------------- adding steps ----------------

        void FlowAddStep(FlowView v)
        {
            if (ClickEngine.IsRunning || recording) return;
            int i = flowPickStep == null ? -1 : cfg.Steps.IndexOf(flowPickStep);
            int at;
            if (i < 0) at = flowPickKey == FlowGraph.Start ? 0 : cfg.Steps.Count;
            else
            {
                // after the picked block: on its first wire (inside a block: its first path)
                var node = v.Canvas.Graph == null ? null : v.Canvas.Graph.Find(i);
                var port = node == null ? null : node.Ports.FirstOrDefault(p => p.InsertAt >= 0);
                at = port != null ? port.InsertAt : i + 1;
            }
            var p0 = v.Add.PointToScreen(new Point(0, v.Add.Height + Theme.S(4)));
            FlowInsertMenu(v.Add, at, p0);
        }

        /// <summary>The step picker, then the new step goes to that place in the list and gets picked.</summary>
        void FlowInsertMenu(Control anchor, int at, Point screen)
        {
            if (ClickEngine.IsRunning || recording) return;
            if (cfg.Steps.Count >= 500) { Flash("That's the limit (500 steps)"); return; }
            at = Math.Max(0, Math.Min(cfg.Steps.Count, at));
            var p = new StepPalette(at < cfg.Steps.Count ? "ADD A STEP HERE (STEP " + (at + 1) + ")" : "ADD A STEP AT THE END", -1);
            p.Picked += k => BeginInvoke(new Action(() => FlowInsert(at, () => InsertStepAt(at, k), k == StepKind.Press)));
            p.PickedBlock += c => BeginInvoke(new Action(() => FlowInsert(at, () => InsertLogicAt(at, c), false)));
            var wa = Screen.FromControl(anchor).WorkingArea;
            var local = anchor.PointToClient(screen);
            var sc = anchor.PointToScreen(Point.Empty);
            int x = Math.Max(wa.Left - sc.X, Math.Min(wa.Right - sc.X - p.Width, local.X - p.Width / 2));
            int y = local.Y;
            if (sc.Y + y + p.Height > wa.Bottom) y = local.Y - p.Height - Theme.S(30);
            StepPalette.ShowAt(anchor, new Point(x, y), p);
        }

        void FlowInsert(int at, Action insert, bool waitForKey)
        {
            int before = cfg.Steps.Count;
            insert();
            if (cfg.Steps.Count == before || at >= cfg.Steps.Count) return;
            flowPickStep = cfg.Steps[at];
            flowPickKey = at;
            RefreshFlow();
            foreach (var v in FlowViews()) v.Canvas.Reveal(at);
            if (!waitForKey) return;
            // the new Press step waits for its key in the row under the graph
            var view = flowBig != null && !flowBig.IsDisposed ? flowBig.View : flowTab;
            var row = view.Row as StepRow;
            if (row != null && row.Kc != null)
            {
                CancelStepCapture();
                row.Kc.Capturing = true;
                stepCap = row;
                capMods = 0;
            }
        }

        // ---------------- full screen ----------------

        void OpenFlowBig()
        {
            if (flowBig != null && !flowBig.IsDisposed) { flowBig.Activate(); return; }
            flowBig = new FlowForm(this) { UndoKey = () => { if (!ClickEngine.IsRunning && !recording) UndoSteps(); }, RedoKey = () => { if (!ClickEngine.IsRunning && !recording) RedoSteps(); } };
            HookFlowView(flowBig.View);
            flowBig.FormClosed += (s, e) =>
            {
                var f = flowBig;
                flowBig = null;
                if (stepCap != null && f != null && f.View.Contains(stepCap)) CancelStepCapture();
                if (f != null) BeginInvoke(new Action(f.Dispose));
                if (flowTab != null) ShowFlowEditor();
            };
            flowBig.Show();
            RefreshFlow();
            flowBig.View.Canvas.FitView(true);
        }

        // ---------------- while it plays ----------------

        void UpdateFlowLive(int activeStep, bool running)
        {
            if (flowTab == null || !FlowShowing) return;
            int v = running ? ClickEngine.LiveVersion : -2;
            bool locked = ClickEngine.IsRunning || recording;
            if (activeStep == flowActiveSeen && v == flowLiveSeen && locked == flowLockSeen) return;
            bool lockChanged = locked != flowLockSeen;
            flowActiveSeen = activeStep;
            flowLiveSeen = v;
            flowLockSeen = locked;
            Dictionary<int, string> chips = null; Dictionary<int, int> taken;
            if (running && runSlot == cfg.CurSlot) ClickEngine.LiveState(out chips, out taken);
            foreach (var fv in FlowViews())
            {
                fv.Canvas.SetLive(activeStep, chips);
                if (activeStep >= 0) fv.Canvas.Reveal(activeStep);
            }
            if (lockChanged) RefreshFlow();
        }

        // ---------------- saving where blocks sit ----------------

        /// <summary>Loads the hand-placed blocks for the macro shown now, and keeps them by step number in the settings.</summary>
        void KeepFlowPlaces()
        {
            var steps = cfg.Steps;
            if (!ReferenceEquals(flowPosList, steps) || flowSlot != cfg.CurSlot)
            {
                flowPos.Clear();
                flowPosList = steps;
                LoadFlowPlaces(cfg.FlowPos[cfg.CurSlot], steps);
                return;
            }
            SaveFlowPlaces();
        }

        void LoadFlowPlaces(string text, List<MacroStep> steps)
        {
            // "count|index:x,y;index:x,y" (only used while the macro still has that many steps)
            if (string.IsNullOrEmpty(text)) return;
            var I = CultureInfo.InvariantCulture;
            int bar = text.IndexOf('|'), count;
            if (bar < 0 || !int.TryParse(text.Substring(0, bar), NumberStyles.Integer, I, out count) || count != steps.Count) return;
            foreach (var part in text.Substring(bar + 1).Split(';'))
            {
                var f = part.Split(':', ',');
                int i; float x, y;
                if (f.Length != 3 || !int.TryParse(f[0], NumberStyles.Integer, I, out i) || i < 0 || i >= steps.Count) continue;
                if (!float.TryParse(f[1], NumberStyles.Float, I, out x) || !float.TryParse(f[2], NumberStyles.Float, I, out y)) continue;
                flowPos[steps[i]] = new PointF(x, y);
            }
        }

        void SaveFlowPlaces()
        {
            var steps = cfg.Steps;
            var I = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            for (int i = 0; i < steps.Count; i++)
            {
                PointF p;
                if (flowPos.TryGetValue(steps[i], out p)) parts.Add(i.ToString(I) + ":" + Math.Round(p.X).ToString(I) + "," + Math.Round(p.Y).ToString(I));
            }
            string s = parts.Count == 0 ? "" : steps.Count.ToString(I) + "|" + string.Join(";", parts);
            if (cfg.FlowPos[cfg.CurSlot] == s) return;
            cfg.FlowPos[cfg.CurSlot] = s;
            cfg.Save();
        }
    }
}
