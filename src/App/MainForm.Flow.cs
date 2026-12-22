using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AC
{
    // Circuit tab: the current macro as a node graph (FlowGraph / FlowCanvas). It edits the same steps as the
    // Macro tab: the picked block's step row shows under the graph and works like it does there.
    partial class MainForm
    {
        FlowView flowTab;
        FlowForm flowBig;
        FlowGraph flowGraph;
        MacroStep flowPickStep;
        int flowPickKey = FlowGraph.None;
        bool flowDirty = true, flowRefitNext = true;
        /// <summary>Blocks you placed by hand, by step (left to right / top to bottom). Saved per macro (by step number).</summary>
        readonly Dictionary<MacroStep, PointF> flowPos = new Dictionary<MacroStep, PointF>(), flowPosV = new Dictionary<MacroStep, PointF>();
        /// <summary>Blocks folded into one in the graph (only in the graph: the Macro tab keeps its own folds).</summary>
        readonly HashSet<MacroStep> flowFold = new HashSet<MacroStep>();
        /// <summary>Frames drawn around blocks.</summary>
        readonly List<FlowFrameData> flowFrames = new List<FlowFrameData>();
        /// <summary>Your notes on the graph.</summary>
        readonly List<FlowNote> flowNotes = new List<FlowNote>();
        /// <summary>The blocks picked together (Ctrl+click, Shift+drag).</summary>
        readonly HashSet<MacroStep> flowSel = new HashSet<MacroStep>();
        List<MacroStep> flowPosList;     // the step list the places were loaded for
        List<MacroStep> flowLast;        // the steps at the last refresh (an undo swaps them for copies)
        int flowSlot = -1;
        int flowLiveSeen = -2, flowActiveSeen = -2, flowHopSeen = -1, flowHopSlot = -1;
        bool flowLockSeen;
        Dictionary<long, int> flowHops;
        ClickEngine.FlowHop[] flowTrail;

        class FlowFrameData { public string Title = ""; public int Color; public List<MacroStep> Steps = new List<MacroStep>(); }

        Dictionary<MacroStep, PointF> FlowPosNow { get { return cfg.FlowVertical ? flowPosV : flowPos; } }

        IEnumerable<FlowView> FlowViews()
        {
            if (flowTab != null) yield return flowTab;
            if (flowBig != null && !flowBig.IsDisposed) yield return flowBig.View;
        }

        bool FlowShowing { get { return (flowTab != null && pages[TabFlow].Visible) || (flowBig != null && !flowBig.IsDisposed); } }
        bool FlowLocked { get { return ClickEngine.IsRunning || recording; } }

        void BuildFlowPage(Control pg)
        {
            flowTab = At(pg, new FlowView(), 0, 0, 486, 408, Theme.Bg);
            HookFlowView(flowTab);
        }

        void HookFlowView(FlowView v)
        {
            v.Picker.Pressed += (s, e) => ShowSlotPicker(v.Picker);
            tips.SetToolTip(v.Picker, "Pick which macro to see and edit (the same one as in the Macro tab)");
            tips.SetToolTip(v.Find, "Find a block (Ctrl+F)");
            v.Undo.Pressed += (s, e) => UndoSteps();
            tips.SetToolTip(v.Undo, "Undo (Ctrl+Z)");
            v.Redo.Pressed += (s, e) => RedoSteps();
            tips.SetToolTip(v.Redo, "Redo (Ctrl+Y)");
            v.Add.Pressed += (s, e) => FlowAddStep(v);
            tips.SetToolTip(v.Add, "Adds a step after the picked block (or at the end)");
            var c = v.Canvas;
            c.Picked += k => FlowPick(k);
            c.SelectionChanged += keys => FlowSelChanged(keys);
            c.Placed += places => FlowPlaced(v, places);
            c.Dropped += FlowDropped;
            c.AddOnWire += (at, p) => FlowInsertMenu(v.Canvas, at, p);
            c.NodeMenu += (k, p) => FlowNodeMenu(v, k, p);
            c.CanvasMenu += (at, p) => FlowCanvasMenu(v, at, p);
            c.FrameMenu += (i, p) => FlowFrameMenu(v, i, p);
            c.FrameRename += i => FlowRenameFrame(i);
            c.NoteMenu += (i, p) => FlowNoteMenu(v, i, p);
            c.NoteEdit += i => FlowEditNote(i);
            c.NoteMoved += () => { SaveFlowPlaces(); foreach (var x in FlowViews()) x.Canvas.Invalidate(); };
            c.DeleteNodes += keys => { var ok = keys.Where(k => k >= 0 && k < cfg.Steps.Count).ToList(); if (ok.Count > 0) { flowSel.Clear(); DeleteSteps(ok); } };
            c.Toggle += k => FlowToggle(new List<int> { k });
            c.Fold += k => FlowFoldToggle(k);
            c.Paste += at => FlowPaste(v, at);
            c.Command += what =>
            {
                if (what == "copy") FlowCopy();
                else if (what == "dup") FlowDuplicate();
                else if (what == "map") { cfg.FlowMini = !cfg.FlowMini; cfg.Save(); FlowApplyView(); Flash(cfg.FlowMini ? "Mini map on (it shows when the graph is bigger than the view)" : "Mini map off. M brings it back."); }
            };
            c.ViewMenu += p => FlowViewMenu(v, p);
            c.Tidy += (s, e) => FlowTidy();
            c.FullScreen += (s, e) => { if (v.Canvas.Big) { if (flowBig != null) flowBig.Close(); } else OpenFlowBig(); };
            c.ShowMini = cfg.FlowMini;
            c.Snap = cfg.FlowSnap;
            HookFlowStudio(v);
        }

        // ---------------- keeping it up to date ----------------

        /// <summary>The steps changed (called from RebuildSteps): redraw now if it shows, or when it next shows.</summary>
        void FlowStepsChanged()
        {
            KeepFlowPlaces();
            flowDirty = true;
            if (!ClickEngine.IsRunning)
            {
                // the counts, the last run and the timeline were for the old steps
                flowHops = null; flowTrail = null;
                FlowForgetRun();
            }
            if (FlowShowing && IsHandleCreated) BeginInvoke(new Action(() => { if (flowDirty) RefreshFlow(); }));
        }

        /// <summary>You just opened the Circuit tab: its keys (G, K, arrows...) work right away, without clicking the graph first.</summary>
        void FlowTakeKeys()
        {
            if (flowTab != null && cfg.Tab == TabFlow && pages[TabFlow].Visible) flowTab.Canvas.Focus();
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
            flowSel.RemoveWhere(s => !steps.Contains(s));
            flowLast = steps.ToList();
            flowGraph = null;
            if (flowPickStep != null) flowPickKey = steps.IndexOf(flowPickStep);
            else if (flowPickKey >= 0) flowPickKey = FlowGraph.None;
            bool locked = FlowLocked;
            foreach (var v in FlowViews())
            {
                v.Canvas.ReadOnly = locked;
                v.Canvas.ShowMini = cfg.FlowMini;
                v.Canvas.Snap = cfg.FlowSnap;
                v.Canvas.Map = flowMapOn;
                var g = flowMapOn ? BuildFlowMap(v) : BuildFlowGraph(v);
                if (flowGraph == null) flowGraph = g;
                v.Canvas.Frames = flowMapOn ? null : FlowFramesNow();
                v.Canvas.Notes = flowMapOn ? null : flowNotes;
                v.Canvas.SetSelection(flowMapOn ? new int[0] : flowSel.Select(s => steps.IndexOf(s)));
                v.Canvas.SetHops(flowHopSlot == cfg.CurSlot && !flowMapOn ? flowHops : null, flowHopSlot == cfg.CurSlot && !flowMapOn ? flowTrail : null);
                v.Canvas.SetGraph(g, fit);
                v.Canvas.Pick = flowMapOn ? cfg.CurSlot : flowPickKey;
                v.Add.Locked = locked || flowMapOn;
                v.Undo.Locked = undoStack.Count == 0 || locked;
                v.Redo.Locked = redoStack.Count == 0 || locked;
                v.Picker.Set(cfg.CurSlot + 1, cfg.SlotNames[cfg.CurSlot], SlotSummary(cfg.CurSlot));
                v.Picker.Locked = recording;
                if (locked) v.CloseType();
            }
            FlowMarks();
            FlowAfterDraw();
            ShowFlowEditor();
        }

        /// <summary>The graphs were built again: the lens, the forecast and the timeline go back on them.</summary>
        void FlowAfterDraw()
        {
            if (flowMapOn) { foreach (var v in FlowViews()) { v.Canvas.SetLive(-1, null); v.Canvas.SetCard(0, null); } return; }
            FlowApplyLens(true);
            FlowRefreshCard(false);
            FlowShowPlayer(false);
        }

        /// <summary>Draws the blocks again in every view, keeping where you look (after a fold, a view change, a frame).</summary>
        void RedrawFlowGraphs(bool fit = false)
        {
            if (flowMapOn) { RefreshFlow(); return; }
            flowGraph = null;
            foreach (var v in FlowViews())
            {
                v.Canvas.ShowMini = cfg.FlowMini;
                v.Canvas.Snap = cfg.FlowSnap;
                var g = BuildFlowGraph(v);
                if (flowGraph == null) flowGraph = g;
                v.Canvas.Frames = FlowFramesNow();
                v.Canvas.SetGraph(g, fit);
            }
            FlowMarks();
            FlowAfterDraw();
        }

        /// <summary>The picked block's step row under the graph (each view gets its own row), or buttons for many picked blocks.</summary>
        void ShowFlowEditor()
        {
            int i = flowPickStep == null ? -1 : cfg.Steps.IndexOf(flowPickStep);
            bool tune = FlowCanTune;
            foreach (var v in FlowViews())
            {
                if (flowMapOn) { v.ShowHint("All your macros. A wire means one runs the other. Click one to open it, or press Back."); continue; }
                if (tune) { v.ShowRow(FlowTuneBar(i)); continue; }
                if (flowSel.Count > 1)
                {
                    var keys = FlowSelKeys();
                    bool anyOn = keys.Any(k => cfg.Steps[k].HasSwitch && !cfg.Steps[k].Off);
                    var acts = new List<KeyValuePair<string, Action>>
                    {
                        new KeyValuePair<string, Action>(anyOn ? "Turn off" : "Turn on", () => FlowToggle(FlowSelKeys())),
                        new KeyValuePair<string, Action>("Wrap", () => { var m = LMenu(); FlowShapeItems(m.Items, FlowSelKeys()); var e = v.Editor; ShowFlowMenu(m, e, e.PointToScreen(new Point(Theme.S(150), -m.PreferredSize.Height))); }),
                        new KeyValuePair<string, Action>("Duplicate", FlowDuplicate),
                        new KeyValuePair<string, Action>("Frame", () => FlowNewFrame(FlowSelKeys())),
                        new KeyValuePair<string, Action>("Delete", () => { var k2 = FlowSelKeys(); flowSel.Clear(); DeleteSteps(k2); }),
                    };
                    if (FlowLocked) v.ShowHint(flowSel.Count + " blocks picked. Stop the macro to change them.");
                    else v.ShowMany(flowSel.Count, acts);
                    continue;
                }
                if (i < 0)
                {
                    v.ShowHint(flowPickKey == FlowGraph.Start ? "Start: the macro begins here each round. Press Start (or your Start key) to play it."
                             : flowPickKey == FlowGraph.End ? "End: the round is over. The macro starts again from the top until you stop it (or a stop rule does)."
                             : cfg.Steps.Count == 0 ? "No steps yet. Press Ideas for a circuit that's ready to use, press Add step, or record one in the Macro tab."
                             : "Click a block to edit it here. Drag a wire off a block to add the next step, right-click for more, / types steps.");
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
                row.Locked = FlowLocked;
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
                FlowForgetRun();   // it ran with the old settings
                BeginInvoke(new Action(() =>
                {
                    if (!flowDirty || flowGraph == null) return;
                    // the row stays (you may be typing in it): only the blocks are drawn again
                    flowDirty = false;
                    RedrawFlowGraphs();
                }));
            }
        }

        /// <summary>The graph for a view: its line wraps to suit the view; hand moves are nudges from the automatic places.</summary>
        FlowGraph BuildFlowGraph(FlowView v)
        {
            var steps = cfg.Steps;
            float sc = Math.Max(0.1f, Theme.Scale);
            float wrap = cfg.FlowVertical ? Math.Max(420f, Math.Min(1400f, v.Canvas.Height / sc / 0.72f))
                                          : Math.Max(700f, Math.Min(1700f, v.Canvas.Width / sc / 0.72f));
            var opt = new FlowOptions { Compact = cfg.FlowCompact, Vertical = cfg.FlowVertical };
            foreach (var s in flowFold) { int k = steps.IndexOf(s); if (k >= 0) opt.Folded.Add(k); }
            var g = FlowGraph.Build(steps, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))], wrap, opt);
            if (cfg.FlowPics && !cfg.FlowCompact)
            {
                var scr = SystemInformation.VirtualScreen;
                foreach (var node in g.Nodes) if (node.IsStep && node.Step < steps.Count) FlowDress(node, steps[node.Step], scr);
            }
            // problems: the same words as the Macro tab shows on its rows
            if (stepList != null)
                foreach (var node in g.Nodes)
                    if (node.IsStep && node.Step < stepList.Rows.Count)
                    {
                        var r = stepList.Rows[node.Step] as StepRow;
                        if (r != null && !string.IsNullOrEmpty(r.Problem)) node.Problem = r.Problem;
                    }
            var pos = FlowPosNow;
            g.ApplyPlaces(node => { PointF p; return node.IsStep && node.Step < steps.Count && pos.TryGetValue(steps[node.Step], out p) ? p : (PointF?)null; });
            return g;
        }

        void FlowPick(int key)
        {
            flowPickKey = key;
            flowPickStep = key >= 0 && key < cfg.Steps.Count ? cfg.Steps[key] : null;
            foreach (var v in FlowViews()) v.Canvas.Pick = key;
            ShowFlowEditor();
        }

        void FlowSelChanged(List<int> keys)
        {
            flowSel.Clear();
            foreach (int k in keys) if (k >= 0 && k < cfg.Steps.Count) flowSel.Add(cfg.Steps[k]);
            foreach (var v in FlowViews()) v.Canvas.SetSelection(keys);
            if (flowSel.Count == 1) { flowPickStep = flowSel.First(); flowPickKey = cfg.Steps.IndexOf(flowPickStep); flowSel.Clear(); foreach (var v in FlowViews()) { v.Canvas.SetSelection(new int[0]); v.Canvas.Pick = flowPickKey; } }
            ShowFlowEditor();
        }

        /// <summary>The blocks picked together, or the picked block (step numbers, in order).</summary>
        List<int> FlowSelKeys()
        {
            var keys = flowSel.Select(s => cfg.Steps.IndexOf(s)).Where(k => k >= 0).OrderBy(k => k).ToList();
            if (keys.Count == 0 && flowPickStep != null) { int k = cfg.Steps.IndexOf(flowPickStep); if (k >= 0) keys.Add(k); }
            return keys;
        }

        // ---------------- placing and moving blocks ----------------

        void FlowPlaced(FlowView view, Dictionary<int, PointF> places)
        {
            var g = view.Canvas.Graph;
            if (g == null) return;
            var pos = FlowPosNow;
            foreach (var kv in places)
            {
                var node = g.Find(kv.Key);
                if (node == null || kv.Key < 0 || kv.Key >= cfg.Steps.Count) continue;
                pos[cfg.Steps[kv.Key]] = new PointF(kv.Value.X - node.Auto.X, kv.Value.Y - node.Auto.Y);   // kept as a nudge, so both views agree
            }
            SaveFlowPlaces();
            foreach (var v in FlowViews())
            {
                if (v.Canvas.Graph == null) continue;
                v.Canvas.Graph.ApplyPlaces(n => { PointF p; return n.IsStep && n.Step < cfg.Steps.Count && pos.TryGetValue(cfg.Steps[n.Step], out p) ? p : (PointF?)null; });
                v.Canvas.Invalidate();
            }
        }

        void FlowTidy()
        {
            FlowPosNow.Clear();
            SaveFlowPlaces();
            flowRefitNext = true;
            RefreshFlow();
            Flash("Blocks put back in their places");
        }

        /// <summary>Blocks were dropped on a wire: their steps (whole blocks) move to that place in the macro.</summary>
        void FlowDropped(List<int> keys, int insertAt)
        {
            if (FlowLocked || keys.Count == 0 || keys.Any(k => k < 0 || k >= cfg.Steps.Count)) { RefreshFlow(); return; }
            var list = cfg.Steps.ToList();
            var rows = ExpandBlockRows(keys).Where(k => k >= 0 && k < list.Count).Distinct().OrderBy(k => k).ToList();
            // dropped onto its own wires (inside what moves): stays
            if (rows.Contains(insertAt) || (insertAt > 0 && rows.Contains(insertAt - 1) && rows.Contains(Math.Min(list.Count - 1, insertAt)))
                || (rows.Count == rows.Last() - rows[0] + 1 && insertAt >= rows[0] && insertAt <= rows.Last() + 1)) { RefreshFlow(); return; }
            var blk = rows.Select(k => list[k]).ToList();
            int before = rows.Count(k => k < insertAt);
            var rest = list.Where((x, k) => !rows.Contains(k)).ToList();
            int at = Math.Max(0, Math.Min(rest.Count, insertAt - before));
            rest.InsertRange(at, blk);
            var pos = FlowPosNow;
            foreach (var s in blk) pos.Remove(s);   // the layout puts them in their new place
            flowPickStep = blk[0];
            stepList.ClearSelection();
            ApplyStepOrder(rest, new[] { blk[0] });
            BeginInvoke(new Action(() => { int k = cfg.Steps.IndexOf(blk[0]); foreach (var v in FlowViews()) v.Canvas.Reveal(k); }));
            int to = cfg.Steps.IndexOf(blk[0]) + 1;
            Flash(keys.Count > 1 ? "Moved " + keys.Count + " blocks (" + blk.Count + " rows) to step " + to : blk.Count > 1 ? "Moved the block (" + blk.Count + " rows) to step " + to : "Moved to step " + to);
        }

        // ---------------- on / off, folding ----------------

        void FlowToggle(List<int> keys)
        {
            if (FlowLocked) return;
            keys = keys.Where(k => k >= 0 && k < cfg.Steps.Count && cfg.Steps[k].HasSwitch).ToList();
            if (keys.Count == 0) return;
            bool off = keys.Any(k => !cfg.Steps[k].Off);   // any on: turn them all off
            SetStepsOff(keys, off);
        }

        void FlowFoldToggle(int key)
        {
            if (key < 0 || key >= cfg.Steps.Count) return;
            var s = cfg.Steps[key];
            bool fold = !flowFold.Contains(s);
            if (fold) flowFold.Add(s); else flowFold.Remove(s);
            SaveFlowPlaces();
            RedrawFlowGraphs();
            foreach (var v in FlowViews()) v.Canvas.Reveal(key);
        }

        void FlowFoldAll(bool fold)
        {
            flowFold.Clear();
            if (fold)
            {
                var sh = Logic.Build(cfg.Steps);
                for (int i = 0; i < cfg.Steps.Count; i++) if (sh.IsOpener(i) && Logic.Inside(cfg.Steps, sh, i) > 0) flowFold.Add(cfg.Steps[i]);
            }
            SaveFlowPlaces();
            RedrawFlowGraphs(true);
            Flash(fold ? "All blocks folded. Double-click one to open it." : "All blocks open");
        }

        // ---------------- copy, paste, duplicate ----------------

        void FlowCopy()
        {
            var keys = FlowSelKeys();
            if (keys.Count == 0) { Flash("Pick a block first"); return; }
            var rows = ExpandBlockRows(keys).Where(k => k >= 0 && k < cfg.Steps.Count).Distinct().OrderBy(k => k);
            CopySteps(rows.Select(k => cfg.Steps[k]).ToList());
        }

        void FlowDuplicate()
        {
            if (FlowLocked) return;
            var keys = FlowSelKeys();
            if (keys.Count == 0) { Flash("Pick a block first"); return; }
            var list = cfg.Steps.ToList();
            var rows = ExpandBlockRows(keys).Where(k => k >= 0 && k < list.Count).Distinct().OrderBy(k => k).ToList();
            if (list.Count + rows.Count > 500) { Flash("A macro can have up to 500 steps"); return; }
            var copies = rows.Select(k => list[k].Clone()).ToList();
            list.InsertRange(rows.Last() + 1, copies);
            // pick the copies of what was picked (the blocks, not every row inside them)
            var heads = keys.Select(k => copies[rows.IndexOf(k)]).ToList();
            flowSel.Clear();
            if (heads.Count > 1) foreach (var h in heads) flowSel.Add(h);
            flowPickStep = heads[0];
            stepList.ClearSelection();
            ApplyStepOrder(list, new[] { copies[0] });
            BeginInvoke(new Action(() => { int k = cfg.Steps.IndexOf(heads[0]); foreach (var v in FlowViews()) v.Canvas.Reveal(k); }));
            Flash(keys.Count == 1 ? "Duplicated (" + rows.Count + (rows.Count == 1 ? " step)" : " steps)") : keys.Count + " blocks duplicated");
        }

        /// <summary>Ctrl+V: pastes copied steps on the wire under the mouse, or after the picked block.</summary>
        void FlowPaste(FlowView v, int at)
        {
            if (FlowLocked) return;
            if (!HasCodeOnClipboard()) { Flash("Nothing to paste. Copy a block first (Ctrl+C)."); return; }
            if (at < 0) at = FlowAfterPicked(v);
            int before = cfg.Steps.Count;
            PasteSteps(at, false);
            if (cfg.Steps.Count == before || at >= cfg.Steps.Count) return;
            flowSel.Clear();
            flowPickStep = cfg.Steps[at];
            flowPickKey = at;
            RefreshFlow();
            foreach (var x in FlowViews()) x.Canvas.Reveal(at);
        }

        /// <summary>Where a new step goes: after the picked block (on its first wire: inside a block, its first path), or at the end.</summary>
        int FlowAfterPicked(FlowView v)
        {
            int i = flowPickStep == null ? -1 : cfg.Steps.IndexOf(flowPickStep);
            if (i < 0) return flowPickKey == FlowGraph.Start ? 0 : cfg.Steps.Count;
            var node = v.Canvas.Graph == null ? null : v.Canvas.Graph.Find(i);
            var port = node == null ? null : node.Ports.FirstOrDefault(p => p.InsertAt >= 0);
            return port != null ? port.InsertAt : i + 1;
        }

        // ---------------- adding steps ----------------

        void FlowAddStep(FlowView v)
        {
            if (FlowLocked) return;
            int at = FlowAfterPicked(v);
            var p0 = v.Add.PointToScreen(new Point(0, v.Add.Height + Theme.S(4)));
            FlowInsertMenu(v.Add, at, p0);
        }

        /// <summary>The step picker, then the new step goes to that place in the list and gets picked.</summary>
        void FlowInsertMenu(Control anchor, int at, Point screen)
        {
            if (FlowLocked) return;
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
            flowSel.Clear();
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

        // ---------------- menus ----------------

        void ShowFlowMenu(ContextMenuStrip m, Control anchor, Point screen)
        {
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            DressSubmenus(m.Items, m.Renderer);
            m.Show(anchor, anchor.PointToClient(screen));
        }

        /// <summary>Menus inside a menu look like it.</summary>
        static void DressSubmenus(ToolStripItemCollection items, ToolStripRenderer look)
        {
            foreach (var it in items.OfType<ToolStripMenuItem>().Where(i => i.HasDropDownItems))
            {
                it.DropDown.Renderer = look;
                var dd = it.DropDown as ToolStripDropDownMenu;
                if (dd != null) dd.ShowImageMargin = false;
                DressSubmenus(it.DropDownItems, look);
            }
        }

        static string Check(bool on, string text) { return (on ? "✓   " : "      ") + text; }

        /// <summary>Right-click (or Enter) on a block.</summary>
        void FlowNodeMenu(FlowView v, int key, Point at)
        {
            var m = LMenu();
            bool locked = FlowLocked;
            var st = cfg.Steps;
            var many = FlowSelKeys();
            if (flowSel.Count > 1 && many.Contains(key))
            {
                bool anyOn = many.Any(k => st[k].HasSwitch && !st[k].Off);
                m.Items.Add(LItem(many.Count + " blocks picked", null, false, true));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem(anyOn ? "Turn them off   (Space)" : "Turn them on   (Space)", () => FlowToggle(many), !locked));
                m.Items.Add(LItem("Copy   (Ctrl+C)", FlowCopy));
                m.Items.Add(LItem("Duplicate   (Ctrl+D)", FlowDuplicate, !locked && st.Count + many.Count <= 500));
                m.Items.Add(LItem("Put them in a frame...", () => FlowNewFrame(many)));
                if (flowFrames.Any(f => f.Steps.Any(s => many.Contains(st.IndexOf(s)))))
                    m.Items.Add(LItem("Take them out of their frame", () => FlowUnframe(many)));
                m.Items.Add(LItem("Play from step " + (many[0] + 1), () => PlayFromStep(many[0]), !locked));
                m.Items.Add(LItem("Pause points on / off   (B)", () => FlowPauseToggle(many)));
                m.Items.Add(new ToolStripSeparator());
                FlowShapeItems(m.Items, many);
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Delete " + many.Count + " blocks   (Delete)", () => { flowSel.Clear(); DeleteSteps(many); }, !locked));
                ShowFlowMenu(m, v.Canvas, at);
                return;
            }
            if (key == FlowGraph.Start || key == FlowGraph.End)
            {
                m.Items.Add(LItem(key == FlowGraph.Start ? "Add a step at the start..." : "Add a step at the end...", () => FlowInsertMenu(v.Canvas, key == FlowGraph.Start ? 0 : st.Count, at), !locked, true));
                m.Items.Add(LItem("Ghost run (nothing gets clicked)   (G)", () => FlowGhostRun(0), !locked && st.Count > 0));
                m.Items.Add(LItem("Play the macro", () => PlayFromStep(0), !locked && st.Count > 0));
                m.Items.Add(LItem("Step by step", () => StartDebug(0), !locked && st.Count > 0));
                ShowFlowMenu(m, v.Canvas, at);
                return;
            }
            if (key < 0 || key >= st.Count) return;
            var s0 = st[key];
            var sh = Logic.Build(st);
            bool opener = sh.IsOpener(key);
            var node = v.Canvas.Graph == null ? null : v.Canvas.Graph.Find(key);
            if (Logic.HasCond(s0) || (s0.Kind == StepKind.Branch && Logic.RT(s0) == BranchType.ElseIf))
                m.Items.Add(LItem("Change the check...", () => EditLogicCond(key), !locked, true));
            m.Items.Add(LItem("Play from here", () => PlayFromStep(key), !locked));
            m.Items.Add(LItem("Step by step from here", () => StartDebug(key), !locked));
            if (!Logic.IsLogic(s0.Kind)) m.Items.Add(LItem("Test this step once", () => TestStep(key), !locked));
            m.Items.Add(LItem("Ghost run from here", () => FlowGhostRun(key), !locked));
            m.Items.Add(LItem(flowPauses.Contains(s0) ? "Remove the pause point   (B)" : "Pause here when it runs   (B)", () => FlowPauseToggle(new List<int> { key })));
            if (FlowSim.ByChance(s0)) m.Items.Add(FlowGuessMenu(key));
            m.Items.Add(new ToolStripSeparator());
            if (s0.HasSwitch) m.Items.Add(LItem(s0.Off ? "Turn on   (Space)" : opener ? "Turn off (skip the whole block)   (Space)" : "Turn off (skip it)   (Space)", () => FlowToggle(new List<int> { key }), !locked));
            if (node != null && node.CanFold) m.Items.Add(LItem(node.Folded ? "Open the block (show its " + node.Inside + " steps)" : "Fold the block (hide its " + node.Inside + " steps)", () => FlowFoldToggle(key)));
            m.Items.Add(LItem(string.IsNullOrEmpty(s0.Note) ? "Add a note..." : "Edit note...", () => EditStepNote(key), !locked));
            var inFrame = flowFrames.FirstOrDefault(f => f.Steps.Contains(s0));
            if (inFrame != null) m.Items.Add(LItem("Take out of frame \"" + inFrame.Title + "\"", () => FlowUnframe(new List<int> { key })));
            else m.Items.Add(LItem("Put in a frame...", () => FlowNewFrame(new List<int> { key })));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem(opener ? "Copy the whole block   (Ctrl+C)" : "Copy   (Ctrl+C)", () => { FlowPick(key); FlowCopy(); }));
            m.Items.Add(LItem(opener ? "Duplicate the whole block   (Ctrl+D)" : "Duplicate   (Ctrl+D)", () => { FlowPick(key); FlowDuplicate(); }, !locked && st.Count < 500));
            if (HasCodeOnClipboard()) m.Items.Add(LItem("Paste after it   (Ctrl+V)", () => { FlowPick(key); FlowPaste(v, -1); }, !locked));
            if (opener)
            {
                var inside = BlockRows(key).Where(k => v.Canvas.Graph != null && v.Canvas.Graph.Find(k) != null).ToList();
                m.Items.Add(LItem("Pick the block and its steps", () => FlowSelChanged(inside)));
            }
            FlowShapeItems(m.Items, new List<int> { key });
            m.Items.Add(LItem("More options for this step...", () => { FlowPick(key); var row = v.Row as StepRow; if (row != null) FlowRowAct(row, "menu"); }, !locked));
            m.Items.Add(new ToolStripSeparator());
            int ins = opener ? Logic.Inside(st, sh, key) : 0;
            m.Items.Add(LItem(ins == 0 ? "Delete   (Delete)" : "Delete the block and its " + ins + (ins == 1 ? " step" : " steps"), () => { flowSel.Clear(); DeleteSteps(new List<int> { key }); }, !locked));
            ShowFlowMenu(m, v.Canvas, at);
        }

        /// <summary>Right-click on the empty canvas (on a wire: adding there).</summary>
        void FlowCanvasMenu(FlowView v, int insertAt, Point at)
        {
            var m = LMenu();
            bool locked = FlowLocked;
            int where = insertAt >= 0 ? insertAt : cfg.Steps.Count;
            m.Items.Add(LItem(insertAt >= 0 ? "Add a step on this wire..." : "Add a step at the end...", () => FlowInsertMenu(v.Canvas, where, at), !locked, true));
            if (HasCodeOnClipboard()) m.Items.Add(LItem(insertAt >= 0 ? "Paste on this wire   (Ctrl+V)" : "Paste at the end   (Ctrl+V)", () => FlowPaste(v, where), !locked));
            m.Items.Add(FlowBlueprintMenu(insertAt >= 0 ? "Blueprint on this wire" : "Blueprint at the end", FlowBlueprints.BuiltIn, where));
            var own = FlowBlueprints.Own();
            if (own.Count > 0) m.Items.Add(FlowBlueprintMenu(insertAt >= 0 ? "My blueprint on this wire" : "My blueprint at the end", own, where));
            m.Items.Add(new ToolStripSeparator());
            var spot = v.Canvas.GraphAt(at);
            m.Items.Add(LItem("Write a note here...", () => FlowNewNote(spot), flowNotes.Count < FlowNote.Max));
            if (flowLastRun != null) m.Items.Add(LItem("Rewind the last run", FlowRewind));
            if (flowPlay != null) m.Items.Add(LItem("Save this run as a GIF...", FlowSaveGif));
            m.Items.Add(LItem("Pick all blocks   (Ctrl+A)", () => FlowSelChanged(Enumerable.Range(0, cfg.Steps.Count).Where(k => v.Canvas.Graph != null && v.Canvas.Graph.Find(k) != null).ToList())));
            m.Items.Add(LItem("Fold all blocks", () => FlowFoldAll(true)));
            m.Items.Add(LItem("Open all blocks", () => FlowFoldAll(false), flowFold.Count > 0));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Fit the whole graph   (F)", () => v.Canvas.FitView(true)));
            m.Items.Add(LItem("Tidy (put blocks back in their places)", FlowTidy));
            if (v.Canvas.HasCounts) m.Items.Add(LItem("Clear the run counters", FlowClearCounts, !ClickEngine.IsRunning));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Save as picture...", () => FlowSavePicture(v)));
            m.Items.Add(LItem("Copy picture", () => FlowCopyPicture(v)));
            ShowFlowMenu(m, v.Canvas, at);
        }

        /// <summary>The View button: how blocks look and how the graph is laid out.</summary>
        void FlowViewMenu(FlowView v, Point at)
        {
            var m = LMenu();
            m.Items.Add(LItem(Check(!cfg.FlowCompact, "Detailed blocks"), () => FlowSetView(compact: false), true, !cfg.FlowCompact));
            m.Items.Add(LItem(Check(cfg.FlowCompact, "Compact blocks (see more at once)"), () => FlowSetView(compact: true), true, cfg.FlowCompact));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem(Check(!cfg.FlowVertical, "Left to right"), () => FlowSetView(vertical: false), true, !cfg.FlowVertical));
            m.Items.Add(LItem(Check(cfg.FlowVertical, "Top to bottom"), () => FlowSetView(vertical: true), true, cfg.FlowVertical));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem(Check(cfg.FlowMini, "Mini map   (M)"), () => { cfg.FlowMini = !cfg.FlowMini; cfg.Save(); FlowApplyView(); }));
            m.Items.Add(LItem(Check(cfg.FlowSnap, "Snap to grid and line up blocks (Alt: off)"), () => { cfg.FlowSnap = !cfg.FlowSnap; cfg.Save(); FlowApplyView(); }));
            m.Items.Add(LItem(Check(cfg.FlowPics, "Pictures, colors and spots on blocks"), () => { cfg.FlowPics = !cfg.FlowPics; cfg.Save(); RedrawFlowGraphs(); }));
            m.Items.Add(LItem(Check(v.Canvas.ScreenOn, "Screen view while something plays   (S)"), () => FlowSwitchScreen(v)));
            m.Items.Add(LItem(Check(cfg.FlowFilm, "Remember my screen during runs, to rewind it"), () =>
            {
                cfg.FlowFilm = !cfg.FlowFilm; cfg.Save();
                if (!cfg.FlowFilm && !ClickEngine.IsRunning) { if (flowLastRun != null) { FlowClosePlayer(); flowLastRun.Film = null; } ClickEngine.LastTape.Film = null; }
                Flash(cfg.FlowFilm ? "Your next runs can be rewound with your real screen. The pictures stay in memory and are gone when you close the app." : "No pictures of your screen are taken during runs", 5000);
            }));
            m.Items.Add(LItem(Check(cfg.FlowChart, "Chart of a variable on the timeline"), () => { cfg.FlowChart = !cfg.FlowChart; cfg.Save(); FlowShowPlayer(false); }));
            m.Items.Add(LItem(Check(cfg.FlowReplay, "Show the timeline after each run"), () => { cfg.FlowReplay = !cfg.FlowReplay; cfg.Save(); }));
            if (flowPauses.Count > 0) m.Items.Add(LItem("Remove all pause points (" + flowPauses.Count + ")", () => { flowPauses.Clear(); SaveFlowPlaces(); FlowMarks(); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Fold all blocks", () => FlowFoldAll(true)));
            m.Items.Add(LItem("Open all blocks", () => FlowFoldAll(false), flowFold.Count > 0));
            if (v.Canvas.HasCounts) m.Items.Add(LItem("Clear the run counters", FlowClearCounts, !ClickEngine.IsRunning));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Save as picture...", () => FlowSavePicture(v)));
            m.Items.Add(LItem("Copy picture", () => FlowCopyPicture(v)));
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            // opens upward from the button (it sits on the bottom edge)
            var local = v.Canvas.PointToClient(at);
            m.Show(v.Canvas, local, ToolStripDropDownDirection.AboveRight);
        }

        void FlowSetView(bool? compact = null, bool? vertical = null)
        {
            bool fit = false;
            if (compact != null && compact.Value != cfg.FlowCompact) { cfg.FlowCompact = compact.Value; fit = true; }
            if (vertical != null && vertical.Value != cfg.FlowVertical) { cfg.FlowVertical = vertical.Value; fit = true; }
            cfg.Save();
            RedrawFlowGraphs(fit);
        }

        /// <summary>Mini map / snap changed: every view follows.</summary>
        void FlowApplyView()
        {
            foreach (var v in FlowViews()) { v.Canvas.ShowMini = cfg.FlowMini; v.Canvas.Snap = cfg.FlowSnap; v.Canvas.Invalidate(); }
        }

        void FlowClearCounts()
        {
            if (ClickEngine.IsRunning) return;
            ClickEngine.ClearHops();
            flowHops = null; flowTrail = null;
            flowHopSeen = ClickEngine.HopVersion;
            foreach (var v in FlowViews()) v.Canvas.SetHops(null, null);
            Flash("Run counters cleared");
        }

        // ---------------- frames ----------------

        List<FlowFrame> FlowFramesNow()
        {
            var st = cfg.Steps;
            return flowFrames.Select(f => new FlowFrame { Title = f.Title, Color = f.Color, Keys = f.Steps.Select(s => st.IndexOf(s)).Where(k => k >= 0).ToList() })
                             .ToList();
        }

        void FlowNewFrame(List<int> keys)
        {
            keys = keys.Where(k => k >= 0 && k < cfg.Steps.Count).ToList();
            if (keys.Count == 0) return;
            string t = PromptForm.Ask(this, "New frame", "A name for the frame around " + (keys.Count == 1 ? "this block" : "these " + keys.Count + " blocks") + ", like Farm loop or Sell items.", "", false);
            if (t == null) return;
            t = t.Replace("\r", " ").Replace("\n", " ").Trim();
            if (t.Length > 40) t = t.Substring(0, 40);
            var steps = keys.Select(k => cfg.Steps[k]).ToList();
            foreach (var f in flowFrames) f.Steps.RemoveAll(steps.Contains);   // a block sits in one frame
            flowFrames.RemoveAll(f => f.Steps.Count == 0);
            int color = Enumerable.Range(0, 8).FirstOrDefault(c => !flowFrames.Any(f => f.Color == c));
            flowFrames.Add(new FlowFrameData { Title = t, Color = color, Steps = steps });
            SaveFlowPlaces();
            RedrawFlowGraphs();
            Flash("Frame \"" + t + "\" added. Drag its title to move it with its blocks.");
        }

        void FlowUnframe(List<int> keys)
        {
            var steps = keys.Where(k => k >= 0 && k < cfg.Steps.Count).Select(k => cfg.Steps[k]).ToList();
            foreach (var f in flowFrames) f.Steps.RemoveAll(steps.Contains);
            flowFrames.RemoveAll(f => f.Steps.Count == 0);
            SaveFlowPlaces();
            RedrawFlowGraphs();
        }

        void FlowRenameFrame(int i)
        {
            if (i < 0 || i >= flowFrames.Count) return;
            var f = flowFrames[i];
            string t = PromptForm.Ask(this, "Rename frame", "A new name for the frame.", f.Title, false);
            if (t == null) return;
            t = t.Replace("\r", " ").Replace("\n", " ").Trim();
            f.Title = t.Length > 40 ? t.Substring(0, 40) : t;
            SaveFlowPlaces();
            RedrawFlowGraphs();
        }

        void FlowFrameMenu(FlowView v, int i, Point at)
        {
            if (i < 0 || i >= flowFrames.Count) return;
            var f = flowFrames[i];
            var m = LMenu();
            m.Items.Add(LItem("Rename...", () => FlowRenameFrame(i), true, true));
            var colors = LItem("Color", null);
            for (int c = 0; c < FlowFrame.ColorNames.Length; c++)
            {
                int cc = c;
                colors.DropDownItems.Add(LItem(Check(f.Color == c, FlowFrame.ColorNames[c]), () => { f.Color = cc; SaveFlowPlaces(); RedrawFlowGraphs(); }, true, f.Color == c));
            }
            m.Items.Add(colors);
            var keys = f.Steps.Select(s => cfg.Steps.IndexOf(s)).Where(k => k >= 0).ToList();
            m.Items.Add(LItem("Pick its blocks", () => FlowSelChanged(keys)));
            m.Items.Add(LItem("Fold its blocks", () =>
            {
                var sh = Logic.Build(cfg.Steps);
                foreach (int k in keys) if (sh.IsOpener(k) && Logic.Inside(cfg.Steps, sh, k) > 0) flowFold.Add(cfg.Steps[k]);
                SaveFlowPlaces();
                RedrawFlowGraphs();
            }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Remove the frame (keeps the blocks)", () => { flowFrames.Remove(f); SaveFlowPlaces(); RedrawFlowGraphs(); }));
            ShowFlowMenu(m, v.Canvas, at);
        }

        // ---------------- notes ----------------

        static string FlowNoteText(string t)
        {
            t = (t ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return t.Length > FlowNote.MaxText ? t.Substring(0, FlowNote.MaxText) : t;
        }

        void FlowNewNote(PointF at)
        {
            if (flowNotes.Count >= FlowNote.Max) { Flash("A macro can have up to " + FlowNote.Max + " notes"); return; }
            string t = PromptForm.Ask(this, "New note", "Your own words on the graph. Drag the note anywhere, double-click it to change it.", "");
            if (t == null) return;
            flowNotes.Add(new FlowNote { Text = FlowNoteText(t), At = at, AtV = at });
            FlowNotesChanged();
        }

        void FlowEditNote(int i)
        {
            if (i < 0 || i >= flowNotes.Count) return;
            var n = flowNotes[i];
            string t = PromptForm.Ask(this, "Change the note", "Leave it empty to delete the note.", n.Text, true);
            if (t == null) return;
            t = FlowNoteText(t);
            if (t.Length == 0) flowNotes.Remove(n); else n.Text = t;
            FlowNotesChanged();
        }

        void FlowNoteMenu(FlowView v, int i, Point at)
        {
            if (i < 0 || i >= flowNotes.Count) return;
            var n = flowNotes[i];
            var m = LMenu();
            m.Items.Add(LItem("Change the words...", () => FlowEditNote(flowNotes.IndexOf(n)), true, true));
            var colors = LItem("Color", null);
            for (int c = 0; c < FlowFrame.ColorNames.Length; c++)
            {
                int cc = c;
                colors.DropDownItems.Add(LItem(Check(n.Color == c, FlowFrame.ColorNames[c]), () => { n.Color = cc; FlowNotesChanged(); }, true, n.Color == c));
            }
            m.Items.Add(colors);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Delete the note", () => { flowNotes.Remove(n); FlowNotesChanged(); }));
            ShowFlowMenu(m, v.Canvas, at);
        }

        void FlowNotesChanged()
        {
            SaveFlowPlaces();
            foreach (var v in FlowViews()) v.Canvas.Notes = flowMapOn ? null : flowNotes;
        }

        // ---------------- save as picture ----------------

        void FlowSavePicture(FlowView v)
        {
            using (var bmp = v.Canvas.Picture())
            {
                if (bmp == null) return;
                string name = new string(cfg.SlotNames[cfg.CurSlot].Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()).Trim();
                using (var d = new SaveFileDialog { Filter = "PNG picture (*.png)|*.png", FileName = (name.Length > 0 ? name : "macro") + " graph.png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { bmp.Save(d.FileName, ImageFormat.Png); Flash("Saved " + Path.GetFileName(d.FileName) + " (" + bmp.Width + "×" + bmp.Height + ")"); }
                    catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
                }
            }
        }

        void FlowCopyPicture(FlowView v)
        {
            using (var bmp = v.Canvas.Picture())
            {
                if (bmp == null) return;
                try { Clipboard.SetImage(bmp); Flash("Picture of the graph copied. Paste it anywhere."); }
                catch (Exception ex) { Flash("Couldn't copy the picture: " + ex.Message); }
            }
        }

        // ---------------- full screen ----------------

        void OpenFlowBig()
        {
            if (flowBig != null && !flowBig.IsDisposed) { flowBig.Activate(); return; }
            flowBig = new FlowForm(this) { UndoKey = () => { if (!FlowLocked) UndoSteps(); }, RedoKey = () => { if (!FlowLocked) RedoSteps(); } };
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
            if (flowPlay != null) FlowShowPlayer(true);
            flowBig.View.Canvas.FitView(true);
        }

        /// <summary>Ctrl+F in the Circuit tab.</summary>
        void OpenFlowFind() { if (flowTab != null) flowTab.OpenFind(); }

        // ---------------- while it plays ----------------

        void UpdateFlowLive(int activeStep, bool running)
        {
            if (flowTab == null) return;
            FlowWatchRun(running);
            if (!FlowShowing) return;
            if (flowPlay != null && !running) { FlowSeeLock(); return; }   // the timeline shows a run now
            // the wires the run takes: counted, and the newest ones glow
            int hv = ClickEngine.HopVersion;
            if (hv != flowHopSeen && runSlot == cfg.CurSlot && (running || flowHopSlot == cfg.CurSlot || flowHops == null))
            {
                flowHopSeen = hv;
                ClickEngine.Hops(out flowHops, out flowTrail);
                flowHopSlot = cfg.CurSlot;
                foreach (var fv in FlowViews()) fv.Canvas.SetHops(flowHops, flowTrail);
            }
            foreach (var fv in FlowViews()) fv.Canvas.Tick();
            if (flowMapOn) { FlowSeeLock(); return; }
            int v = running ? ClickEngine.LiveVersion : -2;
            bool locked = FlowLocked;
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

        /// <summary>A run or a recording started or ended: the buttons lock or work again.</summary>
        void FlowSeeLock()
        {
            if (FlowLocked == flowLockSeen) return;
            flowLockSeen = FlowLocked;
            RefreshFlow();
        }

        // ---------------- saving where blocks sit ----------------

        /// <summary>Loads the hand-placed blocks, folds and frames for the macro shown now, and keeps them by step number in the settings.</summary>
        void KeepFlowPlaces()
        {
            var steps = cfg.Steps;
            if (!ReferenceEquals(flowPosList, steps) || flowSlot != cfg.CurSlot)
            {
                flowPos.Clear(); flowPosV.Clear(); flowFold.Clear(); flowFrames.Clear(); flowNotes.Clear(); flowSel.Clear(); flowPauses.Clear(); flowGuess.Clear(); flowSeenPct.Clear(); flowSeenMs.Clear(); flowGoal = ""; flowBase = null;
                flowPosList = steps;
                LoadFlowPlaces(cfg.FlowPos[cfg.CurSlot], steps, flowPos);
                LoadFlowMeta(cfg.FlowMeta[cfg.CurSlot], steps);
                return;
            }
            SaveFlowPlaces();
        }

        /// <summary>Undo and Redo put other copies of the steps in the macro: places, folds, frames, pause points and guesses go along to the matching ones.</summary>
        void FlowCarryMarks(List<MacroStep> old, List<MacroStep> now)
        {
            if (!ReferenceEquals(flowPosList, old) || flowSlot != cfg.CurSlot) return;
            FlowCarry(old, now);
            flowPosList = now;
        }

        /// <summary>The macro's steps are about to be replaced by other copies (in the same list): what you marked goes along.</summary>
        void FlowStepsReplaced(List<MacroStep> now)
        {
            if (ReferenceEquals(flowPosList, cfg.Steps) && flowSlot == cfg.CurSlot) FlowCarry(cfg.Steps.ToList(), now);
        }

        void FlowCarry(List<MacroStep> old, List<MacroStep> now)
        {
            var to = MatchSteps(old, now);
            MacroStep n;
            foreach (var d in new[] { flowPos, flowPosV }) CarryMarks(d, to);
            CarryMarks(flowGuess, to); CarryMarks(flowSeenPct, to); CarryMarks(flowSeenMs, to);
            foreach (var set in new[] { flowFold, flowPauses })
            {
                var had = set.ToList();
                set.Clear();
                foreach (var s in had) if (to.TryGetValue(s, out n)) set.Add(n);
            }
            foreach (var f in flowFrames) f.Steps = f.Steps.Where(to.ContainsKey).Select(s => to[s]).ToList();
            flowFrames.RemoveAll(f => f.Steps.Count == 0);
            flowSel.Clear();
        }

        static void CarryMarks<T>(Dictionary<MacroStep, T> d, Dictionary<MacroStep, MacroStep> to)
        {
            var had = d.ToList();
            MacroStep n;
            d.Clear();
            foreach (var kv in had) if (to.TryGetValue(kv.Key, out n)) d[n] = kv.Value;
        }

        /// <summary>Which step of a macro is which in a changed copy of it: the same ones, then ones that moved, then ones that were edited.</summary>
        static Dictionary<MacroStep, MacroStep> MatchSteps(List<MacroStep> old, List<MacroStep> now)
        {
            Func<MacroStep, string> key = s => Settings.StepsText(new List<MacroStep> { s });
            return FlowDiff.Match(old.Select(key).ToArray(), now.Select(key).ToArray(), (i, j) => old[i].Kind == now[j].Kind).ToDictionary(kv => old[kv.Key], kv => now[kv.Value]);
        }

        static void LoadFlowPlaces(string text, List<MacroStep> steps, Dictionary<MacroStep, PointF> into)
        {
            // "count|index:x,y;index:x,y" (only used while the macro still has that many steps)
            if (string.IsNullOrEmpty(text)) return;
            var I = CultureInfo.InvariantCulture;
            int bar = text.IndexOf('|'), count;
            if (bar < 0 || !int.TryParse(text.Substring(0, bar), NumberStyles.Integer, I, out count) || count != steps.Count) return;
            ReadPlaces(text.Substring(bar + 1), steps, into);
        }

        static void ReadPlaces(string text, List<MacroStep> steps, Dictionary<MacroStep, PointF> into)
        {
            var I = CultureInfo.InvariantCulture;
            foreach (var part in text.Split(';'))
            {
                var f = part.Split(':', ',');
                int i; float x, y;
                if (f.Length != 3 || !int.TryParse(f[0], NumberStyles.Integer, I, out i) || i < 0 || i >= steps.Count) continue;
                if (!float.TryParse(f[1], NumberStyles.Float, I, out x) || !float.TryParse(f[2], NumberStyles.Float, I, out y)) continue;
                into[steps[i]] = new PointF(x, y);
            }
        }

        static string WritePlaces(List<MacroStep> steps, Dictionary<MacroStep, PointF> pos)
        {
            var I = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            for (int i = 0; i < steps.Count; i++)
            {
                PointF p;
                if (pos.TryGetValue(steps[i], out p)) parts.Add(i.ToString(I) + ":" + Math.Round(p.X).ToString(I) + "," + Math.Round(p.Y).ToString(I));
            }
            return string.Join(";", parts);
        }

        /// <summary>"count|f=1,5|v=3:10,20;4:0,5|b=2|w=4:80|g=title~color~1,2,3|g=..." (title in base64; b: pause points, w: how often ghost runs say yes, q: the goal in base64, t=x,y,x,y,color,text in base64: a note). Only used while the macro still has that many steps; notes always.</summary>
        void LoadFlowMeta(string text, List<MacroStep> steps)
        {
            if (string.IsNullOrEmpty(text)) return;
            var I = CultureInfo.InvariantCulture;
            var parts = text.Split('|');
            int count;
            foreach (var t in parts.Where(x => x.StartsWith("t=")).Take(FlowNote.Max))
            {
                var f = t.Substring(2).Split(',');
                float x, y, xv, yv; int color;
                if (f.Length != 6 || !float.TryParse(f[0], NumberStyles.Float, I, out x) || !float.TryParse(f[1], NumberStyles.Float, I, out y) || !float.TryParse(f[2], NumberStyles.Float, I, out xv) || !float.TryParse(f[3], NumberStyles.Float, I, out yv) || !int.TryParse(f[4], NumberStyles.Integer, I, out color)) continue;
                if (new[] { x, y, xv, yv }.Any(q => !(Math.Abs(q) < 200000))) continue;
                try { flowNotes.Add(new FlowNote { At = new PointF(x, y), AtV = new PointF(xv, yv), Color = Math.Max(0, Math.Min(7, color)), Text = FlowNoteText(Encoding.UTF8.GetString(Convert.FromBase64String(f[5]))) }); } catch (FormatException) { }
            }
            if (parts.Length < 1 || !int.TryParse(parts[0], NumberStyles.Integer, I, out count) || count != steps.Count) return;
            Func<string, List<MacroStep>> list = s =>
            {
                var r = new List<MacroStep>();
                foreach (var x in s.Split(','))
                {
                    int i;
                    if (int.TryParse(x, NumberStyles.Integer, I, out i) && i >= 0 && i < steps.Count && !r.Contains(steps[i])) r.Add(steps[i]);
                }
                return r;
            };
            for (int k = 1; k < parts.Length; k++)
            {
                var p = parts[k];
                if (p.StartsWith("f=")) foreach (var s in list(p.Substring(2))) flowFold.Add(s);
                else if (p.StartsWith("b=")) foreach (var s in list(p.Substring(2))) flowPauses.Add(s);
                else if (p.StartsWith("w="))
                    foreach (var x in p.Substring(2).Split(','))
                    {
                        var f = x.Split(':');
                        int i, pct;
                        if (f.Length == 2 && int.TryParse(f[0], NumberStyles.Integer, I, out i) && int.TryParse(f[1], NumberStyles.Integer, I, out pct) && i >= 0 && i < steps.Count) flowGuess[steps[i]] = pct;
                    }
                else if (p.StartsWith("q=")) { try { flowGoal = Encoding.UTF8.GetString(Convert.FromBase64String(p.Substring(2))); } catch { flowGoal = ""; } }
                else if (p.StartsWith("v=")) ReadPlaces(p.Substring(2), steps, flowPosV);
                else if (p.StartsWith("g="))
                {
                    var f = p.Substring(2).Split('~');
                    if (f.Length != 3) continue;
                    string title;
                    try { title = Encoding.UTF8.GetString(Convert.FromBase64String(f[0])); } catch { title = ""; }
                    int color;
                    int.TryParse(f[1], NumberStyles.Integer, I, out color);
                    var members = list(f[2]);
                    if (members.Count > 0) flowFrames.Add(new FlowFrameData { Title = title, Color = Math.Max(0, Math.Min(7, color)), Steps = members });
                }
            }
        }

        void SaveFlowPlaces()
        {
            var steps = cfg.Steps;
            var I = CultureInfo.InvariantCulture;
            string places = WritePlaces(steps, flowPos);
            string s = places.Length == 0 ? "" : steps.Count.ToString(I) + "|" + places;
            // folds, top-to-bottom places and frames
            foreach (var f in flowFrames) f.Steps.RemoveAll(x => !steps.Contains(x));
            flowFrames.RemoveAll(f => f.Steps.Count == 0);
            var meta = new List<string>();
            var folds = steps.Select((x, i) => flowFold.Contains(x) ? i.ToString(I) : null).Where(x => x != null).ToList();
            if (folds.Count > 0) meta.Add("f=" + string.Join(",", folds));
            var marks = steps.Select((x, i) => flowPauses.Contains(x) ? i.ToString(I) : null).Where(x => x != null).ToList();
            if (marks.Count > 0) meta.Add("b=" + string.Join(",", marks));
            var guess = steps.Select((x, i) => { int p; return flowGuess.TryGetValue(x, out p) ? i.ToString(I) + ":" + p.ToString(I) : null; }).Where(x => x != null).ToList();
            if (guess.Count > 0) meta.Add("w=" + string.Join(",", guess));
            foreach (var n in flowNotes)
                meta.Add("t=" + string.Join(",", new[] { n.At.X, n.At.Y, n.AtV.X, n.AtV.Y }.Select(q => Math.Round(q).ToString(I))) + "," + n.Color.ToString(I) + "," + Convert.ToBase64String(Encoding.UTF8.GetBytes(n.Text)));
            if (flowGoal.Length > 0) meta.Add("q=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(flowGoal)));
            string pv = WritePlaces(steps, flowPosV);
            if (pv.Length > 0) meta.Add("v=" + pv);
            foreach (var f in flowFrames)
                meta.Add("g=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(f.Title ?? "")) + "~" + f.Color.ToString(I) + "~"
                         + string.Join(",", f.Steps.Select(x => steps.IndexOf(x).ToString(I))));
            string m = meta.Count == 0 ? "" : steps.Count.ToString(I) + "|" + string.Join("|", meta);
            if (cfg.FlowPos[cfg.CurSlot] == s && cfg.FlowMeta[cfg.CurSlot] == m) return;
            cfg.FlowPos[cfg.CurSlot] = s;
            cfg.FlowMeta[cfg.CurSlot] = m;
            cfg.Save();
        }
    }
}
