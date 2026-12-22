using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Circuit tab, the workshop part: ghost runs, rewinding the last run, the forecast, lenses, pause points,
    // building by typing, by blueprint or by dragging a wire, and the map of all macros.
    partial class MainForm
    {
        FlowPlayer flowPlay;                 // what the timeline plays (null: nothing)
        readonly System.Windows.Forms.Timer flowPlayTimer = new System.Windows.Forms.Timer { Interval = 33 };
        int flowPlayTick;
        /// <summary>The last real run of the macro shown, while its steps are still the ones that ran.</summary>
        FlowTape flowLastRun;
        bool flowMapOn, flowRunSeen;
        FlowLens flowLens;
        /// <summary>Pause points, and how often you set a check to be true in ghost runs (-: not set). Saved per macro.</summary>
        readonly HashSet<MacroStep> flowPauses = new HashSet<MacroStep>();
        readonly Dictionary<MacroStep, int> flowGuess = new Dictionary<MacroStep, int>();
        /// <summary>From real runs: how often a check was true, and how long a step took.</summary>
        readonly Dictionary<MacroStep, int> flowSeenPct = new Dictionary<MacroStep, int>();
        readonly Dictionary<MacroStep, double> flowSeenMs = new Dictionary<MacroStep, double>();

        void HookFlowStudio(FlowView v)
        {
            var c = v.Canvas;
            c.Tool += (what, at) => FlowTool(v, what, at);
            c.PausePoint += k => FlowPauseToggle(new List<int> { k });
            c.LinkDropped += (at, k, p) =>
            {
                if (FlowLocked) return;
                if (k == FlowGraph.None) { FlowInsertMenu(v.Canvas, at, p); return; }
                FlowDropped(new List<int> { k }, at);
            };
            c.OpenMacro += FlowOpenMacro;
            c.CardClosed += (s, e) => FlowCloseCard();
            c.CardTabPicked += FlowShowCard;
            c.ScreenOn = cfg.FlowScreen;
            c.ScreenSwitched += on =>
            {
                cfg.FlowScreen = on; cfg.Save();
                Flash(!on ? "Screen view off. S brings it back." : flowPlay == null ? "Screen view on: a rewind shows your screen, a ghost run (G) where it clicks" : "Screen view on");
                if (flowPlay != null) FlowShowPlayer(false);
            };
            v.Timeline.Button += FlowTimelineButton;
            v.Timeline.Seek += ms => { if (flowPlay == null) return; flowPlay.Playing = false; flowPlay.SeekMs(ms); FlowShowPlayer(true); };
            var box = v.TypeBox.Box;
            int pick = 0;
            Action show = () =>
            {
                var fits = FlowTyping.Fits(box.Text, 6);
                pick = Math.Max(0, Math.Min(fits.Count - 1, pick));
                List<MacroStep> st; string err;
                string where = FlowPlaceText(v);
                if (box.Text.Trim().Length == 0) c.SetTyping("Type a step. Enter adds it " + where + ", Tab fills in, ; splits steps", false, fits, pick);
                else if (FlowTyping.TryRead(box.Text, out st, out err)) c.SetTyping("Enter adds " + (st.Count == 1 ? FlowSay(st[0]) : st.Count + " steps") + " " + where, false, fits, pick);
                else c.SetTyping(err, true, fits, pick);
            };
            box.TextChanged += (s, e) => { pick = 0; if (v.TypeBox.Visible) show(); };
            v.TypeBox.VisibleChanged += (s, e) => { if (v.TypeBox.Visible) { pick = 0; show(); } };
            box.PreviewKeyDown += (s, e) => { if (e.KeyCode == Keys.Tab) e.IsInputKey = true; };
            box.KeyDown += (s, e) =>
            {
                var fits = FlowTyping.Fits(box.Text, 6);
                if (e.KeyCode == Keys.Escape) { v.CloseType(); c.Focus(); }
                else if (e.KeyCode == Keys.Down) { pick = Math.Min(fits.Count - 1, pick + 1); show(); }
                else if (e.KeyCode == Keys.Up) { pick = Math.Max(0, pick - 1); show(); }
                else if (e.KeyCode == Keys.Tab) { if (fits.Count > 0) { box.Text = FlowTyping.Complete(box.Text, fits[Math.Max(0, Math.Min(fits.Count - 1, pick))].Key); box.SelectionStart = box.Text.Length; } }
                else if (e.KeyCode == Keys.Enter)
                {
                    List<MacroStep> st; string err;
                    // words that aren't a step yet: Enter fills in the command that's marked, like Tab
                    if (box.Text.Trim().Length > 0 && fits.Count > 0 && !FlowTyping.TryRead(box.Text, out st, out err)) { box.Text = FlowTyping.Complete(box.Text, fits[Math.Max(0, Math.Min(fits.Count - 1, pick))].Key); box.SelectionStart = box.Text.Length; }
                    else if (FlowTypeAdd(v)) show();
                }
                else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            c.Pauses = new HashSet<int>();
        }

        void FlowTool(FlowView v, string what, Point at)
        {
            switch (what)
            {
                case "ghost": if (flowPlay != null && flowPlay.Sim != null) FlowClosePlayer(); else FlowGhostRun(0); break;
                case "forecast": if (v.Canvas.HasCard) FlowCloseCard(); else FlowShowCard(flowCardLast); break;
                case "predict": FlowCardKeyed(CardForecast); break;
                case "stress": FlowCardKeyed(CardStress); break;
                case "tune": FlowCardKeyed(CardTune); break;
                case "compare": FlowCardKeyed(CardCompare); break;
                case "lens": FlowLensMenu(v, at); break;
                case "lensnext": FlowSetLens((FlowLens)(((int)flowLens + 1) % 4)); break;
                case "build": if (!FlowLocked) FlowBuildMenu(v, at); break;
                case "ideas": if (!FlowLocked) ShowIdeas(); break;
                case "map": FlowSetMap(!flowMapOn); break;
                case "type": if (!FlowLocked) v.OpenType(); break;
            }
        }

        // ---------------- ghost runs and the timeline ----------------

        /// <summary>What a ghost run needs to know: the other macros, the speed, the variables, and what checks usually say.</summary>
        FlowSim.Options FlowSimOptions(int start = 0)
        {
            var opt = new FlowSim.Options
            {
                Slots = cfg.Slots.Select(ResolvedCopy).ToArray(), GapMs = cfg.MacroGapMs, Speed = cfg.MacroSpeed,
                Vars = Logic.ParseVars(cfg.SlotVars[cfg.CurSlot]), StartStep = start, WayStat = ClickEngine.WayStat
            };
            for (int i = 0; i < cfg.Steps.Count; i++)
            {
                int p; double ms;
                if (flowGuess.TryGetValue(cfg.Steps[i], out p)) opt.Set[i] = p;
                if (flowSeenPct.TryGetValue(cfg.Steps[i], out p)) opt.SeenPct[i] = p;
                if (flowSeenMs.TryGetValue(cfg.Steps[i], out ms)) opt.SeenMs[i] = ms;
            }
            return opt;
        }

        void FlowGhostRun(int from)
        {
            if (FlowLocked) { Flash("Stop the macro first"); return; }
            if (cfg.Steps.Count == 0) { Flash("This macro has no steps yet"); return; }
            FlowSetMap(false);
            var steps = ResolvedCopy(cfg.Steps);
            var sim = new FlowSim(steps, FlowSimOptions(Math.Max(0, from)), Environment.TickCount, true);
            sim.Tape.Slot = cfg.CurSlot;
            FlowOpenPlayer(new FlowPlayer(sim.Tape, sim) { Playing = true });
            Flash("Ghost run: nothing gets clicked. Right-click a check to choose how it goes.");
        }

        /// <summary>The last run's steps changed: it can't be played on this graph anymore, so its pictures don't have to stay in memory.</summary>
        void FlowForgetRun()
        {
            FlowClosePlayer();
            if (flowLastRun != null) flowLastRun.Film = null;
            flowLastRun = null;
        }

        void FlowRewind()
        {
            if (flowLastRun == null || flowLastRun.Moves.Count == 0) { Flash("Play the macro once first, then you can rewind it here"); return; }
            FlowSetMap(false);
            var p = new FlowPlayer(flowLastRun);
            p.ToEnd();
            FlowOpenPlayer(p);
        }

        void FlowOpenPlayer(FlowPlayer p)
        {
            flowPlay = p;
            List<int> rows = null; int rowsAt = 0;
            p.StopAt = k =>
            {
                if (flowPauses.Count == 0) return false;
                if (rows == null || unchecked(Environment.TickCount - rowsAt) > 50) { rows = FlowPauseRows(); rowsAt = Environment.TickCount; }
                return rows.Contains(k);
            };
            flowPlayTick = Environment.TickCount;
            if (flowPlayTimer.Tag == null) { flowPlayTimer.Tag = this; flowPlayTimer.Tick += (s, e) => FlowPlayTick(); }
            flowPlayTimer.Start();
            foreach (var v in FlowViews()) { v.ShowTimeline(true); v.Canvas.Ghosting = p.Sim != null; }
            FlowShowPlayer(true);
        }

        void FlowClosePlayer()
        {
            if (flowPlay == null) return;
            if (flowPlay.Tape.Film != null) flowPlay.Tape.Film.LetGo();
            if (flowLastRun != null && flowLastRun.Film != null) flowLastRun.Film.LetGo();
            flowPlay = null;
            flowPlayTimer.Stop();
            foreach (var v in FlowViews())
            {
                v.ShowTimeline(false);
                v.Timeline.Set(null, "", null, null);
                v.Canvas.Ghosting = false;
                v.Canvas.SetScreen(null);
                v.Canvas.SetLive(-1, null);
                v.Canvas.SetHops(flowHopSlot == cfg.CurSlot ? flowHops : null, null);
            }
            flowActiveSeen = flowLiveSeen = -3;   // a real run draws itself again
        }

        void FlowPlayTick()
        {
            if (flowPlay == null) { flowPlayTimer.Stop(); return; }
            int now = Environment.TickCount;
            double dt = Math.Min(250, Math.Max(0, unchecked(now - flowPlayTick)));
            flowPlayTick = now;
            if (!FlowShowing || !flowPlay.Playing) return;
            if (!flowPlay.Advance(dt)) return;
            FlowShowPlayer(true);
            if (flowPlay.HitStop) Flash("Stopped at a pause point (step " + (flowPlay.Tape.Moves[flowPlay.At].Step + 1) + "). Press play to go on.");
        }

        /// <summary>Puts what the timeline's head is on in every view.</summary>
        void FlowShowPlayer(bool follow)
        {
            var p = flowPlay;
            if (p == null) return;
            int step = p.At >= 0 && p.At < p.Tape.Moves.Count ? p.Tape.Moves[p.At].Step : -1;
            var words = FlowPlayerText(p);
            foreach (var v in FlowViews())
            {
                var g = v.Canvas.Graph;
                v.Canvas.Ghosting = p.Sim != null;
                v.Canvas.SetHops(p.Counts, p.Trail(p.Playing));
                v.Canvas.SetScreen(v.Canvas.ScreenOn ? FlowScreenOf(p) : null);
                v.Canvas.SetLive(step, p.Notes);
                if (follow && step >= 0 && !v.Canvas.Map) v.Canvas.Reveal(step);
                v.Timeline.Set(p, words, cfg.FlowChart ? FlowChartVar(p.Tape) : null, k => { var n = g == null ? null : g.Shown(k); return n == null ? Theme.Faint : n.Color; });
                v.ShowTimeline(true);
            }
        }

        /// <summary>The variable you picked for the chart ("": the one that changes most).</summary>
        string flowChartVar = "";

        string FlowChartVar(FlowTape t)
        {
            var names = t.Names();
            return names.FirstOrDefault(n => string.Equals(n, flowChartVar, StringComparison.OrdinalIgnoreCase)) ?? names.FirstOrDefault();
        }

        /// <summary>The chart's name was clicked: which variable it shows.</summary>
        void FlowPickChart()
        {
            if (flowPlay == null) return;
            var t = flowPlay.Tape;
            string now = FlowChartVar(t);
            var m = LMenu();
            foreach (var n in t.Names().Take(20))
            {
                string name = n;
                m.Items.Add(LItem(Check(name == now, name), () => { flowChartVar = name; FlowShowPlayer(false); }, true, name == now));
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Hide the chart", () => { cfg.FlowChart = false; cfg.Save(); FlowShowPlayer(false); Flash("Chart hidden. View brings it back."); }));
            var at = FlowFront.Timeline;
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(at, at.ChartNameAt, ToolStripDropDownDirection.AboveRight);
        }

        string FlowPlayerText(FlowPlayer p)
        {
            var parts = new List<string> { p.Sim != null ? "GHOST" : "LAST RUN" };
            parts.Add(FlowTimeline.Clock(p.Now - p.Tape.Start) + (p.Sim == null || p.Sim.Over ? " of " + FlowTimeline.Clock(p.Tape.Length - p.Tape.Start) : ""));
            if (p.At >= 0 && p.At < p.Tape.Moves.Count)
            {
                var m = p.Tape.Moves[p.At];
                parts.Add("round " + (m.Round + 1));
                parts.Add("step " + (m.Step + 1));
            }
            if (p.Sim != null && p.AtEnd) parts.Add(p.Sim.EndText);
            else foreach (var kv in p.VarsNow.Take(6)) parts.Add(kv.Key + " " + Vars.Show(kv.Value));
            return string.Join("   ·   ", parts);
        }

        void FlowTimelineButton(int k)
        {
            var p = flowPlay;
            if (p == null) return;
            switch (k)
            {
                case 0:
                    if (!p.Playing && p.AtEnd) { if (p.Sim != null) { FlowGhostRun(0); return; } p.Seek(0); }
                    p.Playing = !p.Playing;
                    flowPlayTick = Environment.TickCount;
                    break;
                case 1: p.Playing = false; p.Seek(p.At - 1); break;
                case 2: p.Playing = false; if (p.At < 0) p.Seek(0); else p.Seek(p.At + 1); break;
                case 3: p.Speed = FlowPlayer.Speeds[(Math.Max(0, Array.IndexOf(FlowPlayer.Speeds, p.Speed)) + 1) % FlowPlayer.Speeds.Length]; break;
                case 4: FlowClosePlayer(); return;
                case 5: FlowSaveGif(); return;
                case 6: FlowPickChart(); return;
            }
            FlowShowPlayer(true);
        }

        /// <summary>Called on every tick from UpdateFlowLive: a real run closes the timeline when it starts and fills it when it ends.</summary>
        void FlowWatchRun(bool running)
        {
            if (running == flowRunSeen) return;
            flowRunSeen = running;
            if (running)
            {
                FlowClosePlayer();
                flowLastRun = null;   // the engine started a new tape already
                return;
            }
            FlowTuneOver();
            var tape = ClickEngine.LastTape;
            if (runIsTest || !runMacro || runSlot != cfg.CurSlot || tape.Moves.Count == 0 || tape.StepCount != cfg.Steps.Count) { tape.Film = null; return; }
            tape.Slot = runSlot;
            flowLastRun = tape;
            FlowLearn(tape);
            if (flowLens != FlowLens.Off) FlowApplyLens();
            if (cfg.FlowReplay && FlowShowing && !flowMapOn) FlowRewind();
        }

        /// <summary>Ghost runs get better with real ones: how often each If was true, and how long each wait really took.</summary>
        void FlowLearn(FlowTape tape)
        {
            flowLearned++;
            var yes = new Dictionary<int, int>(); var all = new Dictionary<int, int>();
            foreach (var c in tape.Changes)
            {
                if (c.Name != null || c.Move >= tape.Moves.Count || tape.Moves[c.Move].Step != c.Step || (c.Text != "TRUE" && c.Text != "FALSE")) continue;
                int n;
                all.TryGetValue(c.Step, out n); all[c.Step] = n + 1;
                yes.TryGetValue(c.Step, out n); yes[c.Step] = n + (c.Text == "TRUE" ? 1 : 0);
            }
            foreach (var kv in all) if (kv.Key < cfg.Steps.Count && kv.Value >= 3) flowSeenPct[cfg.Steps[kv.Key]] = (int)Math.Round(100.0 * yes[kv.Key] / kv.Value);
            var st = tape.Stats();
            double gap = cfg.MacroSpeed > 0.05 ? cfg.MacroGapMs / cfg.MacroSpeed : cfg.MacroGapMs;
            for (int i = 0; i < cfg.Steps.Count; i++)
            {
                var k = cfg.Steps[i].Kind;
                if (st.Runs[i] > 0 && !Logic.IsLogic(k) && k != StepKind.Wait && k != StepKind.Hold && k != StepKind.RunMacro)
                    flowSeenMs[cfg.Steps[i]] = Math.Max(0, st.Ms[i] / st.Runs[i] - gap);
            }
        }

        /// <summary>A step in a few words, for a line of text.</summary>
        string FlowSay(MacroStep s)
        {
            string t;
            if (s.Kind == StepKind.Jump) return Logic.Title(s);
            if (Logic.IsLogic(s.Kind)) { t = Logic.RowText(s); return Logic.Title(s) + (t.Length > 0 ? " " + t : ""); }
            try { t = StepText.Describe(s, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]); return t.Length > 0 ? char.ToUpper(t[0]) + t.Substring(1) : t; } catch { return StepRow.KindNames[(int)s.Kind]; }
        }

        // ---------------- lenses ----------------

        void FlowLensMenu(FlowView v, Point at)
        {
            var m = LMenu();
            Action<FlowLens, string> add = (l, t) => m.Items.Add(LItem(Check(flowLens == l, t), () => FlowSetLens(l), true, flowLens == l));
            add(FlowLens.Off, "Off (colors by kind)");
            add(FlowLens.Time, "Time: which blocks take the longest");
            add(FlowLens.Traffic, "Traffic: which blocks run the most");
            add(FlowLens.Reach, "Reach: which blocks never run");
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem(flowLastRun != null ? "It shows your last run" : "It shows a forecast. Play the macro to see a real run.", null, false));
            ShowFlowMenu(m, v.Canvas, at);
        }

        void FlowSetLens(FlowLens l)
        {
            if (l != FlowLens.Off && cfg.Steps.Count == 0) { Flash("This macro has no steps yet"); return; }
            flowLens = l;
            FlowSetMap(false);
            FlowApplyLens();
        }

        /// <summary>Colors the blocks again: from your last run, or from ghost rounds when there's none for these steps.</summary>
        void FlowApplyLens(bool quick = false)
        {
            FlowStats data = null; string from = "";
            if (flowLens != FlowLens.Off && cfg.Steps.Count > 0)
            {
                if (flowLastRun != null && flowLastRun.StepCount == cfg.Steps.Count)
                {
                    data = flowLastRun.Stats();
                    data.FillOpeners(cfg.Steps);
                    from = "your last run (" + data.Rounds + (data.Rounds == 1 ? " round)" : " rounds)");
                }
                else
                {
                    var f = FlowForecast.Run(ResolvedCopy(cfg.Steps), FlowSimOptions(), 300, quick ? 60 : 250);
                    data = f.Stats;
                    from = "forecast";
                }
            }
            foreach (var v in FlowViews()) v.Canvas.SetLens(flowLens, data, from);
        }

        // ---------------- pause points and guesses ----------------

        void FlowPauseToggle(List<int> keys)
        {
            keys = keys.Where(k => k >= 0 && k < cfg.Steps.Count).ToList();
            if (keys.Count == 0) return;
            bool on = keys.Any(k => !flowPauses.Contains(cfg.Steps[k]));
            foreach (int k in keys) if (on) flowPauses.Add(cfg.Steps[k]); else flowPauses.Remove(cfg.Steps[k]);
            SaveFlowPlaces();
            FlowMarks();
            Flash(on ? "Pause point set: runs you start with this tab open stop here and go step by step" : "Pause point removed");
        }

        /// <summary>Pause points and guesses, on the graphs and in a run that's going.</summary>
        void FlowMarks()
        {
            var st = cfg.Steps;
            var p = flowPauses.Select(s => st.IndexOf(s)).Where(k => k >= 0).ToList();
            var g = new Dictionary<int, string>();
            foreach (var kv in flowGuess)
            {
                int k = st.IndexOf(kv.Key);
                if (k >= 0) g[k] = "ghost: " + (kv.Key.Kind == StepKind.ReadNumber ? "reads " + kv.Value : kv.Value >= 100 ? "always" : kv.Value <= 0 ? "never" : kv.Value + "%");
            }
            foreach (var v in FlowViews()) { v.Canvas.Pauses = new HashSet<int>(p); v.Canvas.Guesses = g; v.Canvas.Invalidate(); }
            if (ClickEngine.IsRunning && runSlot == cfg.CurSlot && !runIsTest && !runAlone) ClickEngine.SetPausePoints(FlowPauseRows());
        }

        /// <summary>
        /// The pause points of a run that starts now. Only with the Circuit tab open: a run started by a schedule or a
        /// playlist while you're away must not stop and wait for you.
        /// </summary>
        List<int> FlowPausesFor(int slot)
        {
            if (slot != cfg.CurSlot || !FlowShowing || !Visible) return new List<int>();
            return FlowPauseRows();
        }

        /// <summary>
        /// The rows the run stops at. Steps that are off don't count, and one on an Action or a Whenever stops at the first
        /// step inside: the run passes their own row all the time without running them.
        /// </summary>
        List<int> FlowPauseRows()
        {
            var st = cfg.Steps; var sh = Logic.Build(st);
            var rows = new List<int>();
            foreach (var s in flowPauses)
            {
                int k = st.IndexOf(s);
                if (k < 0 || s.Off) continue;
                if (sh.IsOpener(k) && (Logic.BT(s) == BlockType.Action || Logic.BT(s) == BlockType.Whenever))
                {
                    int end = sh.End[k];
                    for (k++; k < end && (st[k].Off || Logic.Passes(st, sh, k)); k++) if (st[k].Off && sh.IsOpener(k)) k = Math.Min(end, sh.End[k]);
                    if (k >= end) continue;
                }
                rows.Add(k);
            }
            return rows;
        }

        /// <summary>"In ghost runs it's...": for checks only the screen can answer.</summary>
        ToolStripMenuItem FlowGuessMenu(int key)
        {
            var s = cfg.Steps[key];
            int now;
            bool set = flowGuess.TryGetValue(s, out now);
            Action<int?> to = v => { if (v == null) flowGuess.Remove(s); else flowGuess[s] = v.Value; SaveFlowPlaces(); FlowMarks(); FlowGuessChanged(); };
            if (s.Kind == StepKind.ReadNumber)
            {
                var r = LItem("In ghost runs it reads...", null);
                r.DropDownItems.Add(LItem(Check(!set, "Any number from 0 to 100"), () => to(null)));
                r.DropDownItems.Add(LItem(Check(set, set ? "Always " + now + " (change)..." : "Always the same number..."), () =>
                {
                    string t = PromptForm.Ask(this, "Ghost runs", "The number this step reads in ghost runs", set ? now.ToString() : "50");
                    int n;
                    if (t != null && int.TryParse(t.Trim(), out n)) to(n);
                }));
                return r;
            }
            bool wait = s.Kind == StepKind.WaitColor || s.Kind == StepKind.WaitImage || s.Kind == StepKind.WaitWindow || s.Kind == StepKind.FindAny || (s.Kind == StepKind.Block && (Logic.BT(s) == BlockType.WaitUntil || Logic.BT(s) == BlockType.Choose));
            var m = LItem(wait ? "In ghost runs it happens..." : "In ghost runs it's true...", null);
            int seen;
            m.DropDownItems.Add(LItem(Check(!set, flowSeenPct.TryGetValue(s, out seen) ? "As in your real runs (" + seen + "%)" : "Automatic"), () => to(null)));
            foreach (var o in new[] { new { P = 100, T = "Always" }, new { P = 80, T = "Usually (80%)" }, new { P = 50, T = "Half the time" }, new { P = 20, T = "Rarely (20%)" }, new { P = 0, T = "Never" } })
            {
                int p = o.P;
                m.DropDownItems.Add(LItem(Check(set && now == p, o.T), () => to(p)));
            }
            return m;
        }

        void FlowGuessChanged()
        {
            if (flowCard >= 0) FlowRefreshCard(true);
            if (flowLens != FlowLens.Off) FlowApplyLens();
            if (flowPlay != null && flowPlay.Sim != null) FlowGhostRun(0);
        }

        // ---------------- building: typing, blueprints, wrapping, Actions ----------------

        string FlowPlaceText(FlowView v)
        {
            int at = FlowAfterPicked(v);
            return at >= cfg.Steps.Count ? "at the end" : at == 0 ? "at the start" : "after step " + at;
        }

        /// <summary>Puts new steps in the macro and picks the first (or the last, so the next ones go after it).</summary>
        bool FlowInsertSteps(int at, List<MacroStep> add, bool pickLast = false)
        {
            if (FlowLocked || add.Count == 0) return false;
            if (cfg.Steps.Count + add.Count > 500) { Flash("A macro can have up to 500 steps"); return false; }
            at = Math.Max(0, Math.Min(cfg.Steps.Count, at));
            foreach (var s in add)   // their jumps count from where they land
            {
                if (s.IsJump && s.Target > 0) s.Target += at;
                if (s.Kind == StepKind.FindAny) { var bs = s.Branches(); foreach (var b in bs) if (b.Target > 0) b.Target += at; s.SetBranches(bs); }
            }
            var order = cfg.Steps.ToList();
            order.InsertRange(at, add);
            stepList.ClearSelection();
            flowSel.Clear();
            flowPickStep = add[0];
            if (pickLast)
            {
                // after a whole block: pick its first row (the next step goes inside); after plain steps: the last one
                var sh = Logic.Build(add);
                int k = add.Count - 1;
                if (add[k].Kind == StepKind.End && sh.Open[k] >= 0) k = sh.Open[k];
                flowPickStep = add[k];
            }
            ApplyStepOrder(order);
            flowPickKey = cfg.Steps.IndexOf(flowPickStep);
            RefreshTargets();
            RefreshFlow();
            foreach (var x in FlowViews()) x.Canvas.Reveal(flowPickKey);
            return true;
        }

        bool FlowTypeAdd(FlowView v)
        {
            List<MacroStep> st; string err;
            if (v.TypeBox.Box.Text.Trim().Length == 0) { v.CloseType(); v.Canvas.Focus(); return false; }
            if (!FlowTyping.TryRead(v.TypeBox.Box.Text, out st, out err)) return false;
            if (!FlowInsertSteps(FlowAfterPicked(v), st, true)) return false;
            v.TypeBox.Box.Text = "";
            v.TypeBox.Box.Focus();
            return true;
        }

        void FlowBuildMenu(FlowView v, Point at)
        {
            var m = LMenu();
            int where = FlowAfterPicked(v);
            var keys = FlowSelKeys();
            m.Items.Add(LItem("Type steps...   ( / )", v.OpenType, true, true));
            m.Items.Add(LItem("Pick a step...", () => FlowInsertMenu(v.Canvas, where, at)));
            m.Items.Add(FlowBlueprintMenu("Blueprints (" + FlowPlaceText(v) + ")", FlowBlueprints.BuiltIn, where));
            var own = FlowBlueprints.Own();
            if (own.Count > 0) m.Items.Add(FlowBlueprintMenu("My blueprints", own, where));
            m.Items.Add(new ToolStripSeparator());
            FlowShapeItems(m.Items, keys);
            ShowFlowMenu(m, v.Canvas, at);
        }

        ToolStripMenuItem FlowBlueprintMenu(string title, List<FlowBlueprints.Item> items, int at)
        {
            var m = LItem(title, null);
            foreach (var it in items)
            {
                var b = it;
                m.DropDownItems.Add(LItem(b.Name, () => FlowAddBlueprint(b, at)));
            }
            if (items.Count > 0 && items[0].Mine)
            {
                m.DropDownItems.Add(new ToolStripSeparator());
                var del = LItem("Delete one", null);
                foreach (var it in items) { string n = it.Name; del.DropDownItems.Add(LItem(n, () =>
                {
                    if (MessageBox.Show(this, "Delete the blueprint \"" + n + "\"? Macros that already use its steps keep them.", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    FlowBlueprints.Delete(n);
                    Flash("Blueprint \"" + n + "\" deleted");
                })); }
                m.DropDownItems.Add(del);
            }
            return m;
        }

        void FlowAddBlueprint(FlowBlueprints.Item b, int at)
        {
            List<MacroStep> st; int line; string err;
            if (!MacroScript.TryParse(b.Text, out st, out line, out err)) { Flash("That blueprint has a mistake on line " + line + ": " + err); return; }
            if (FlowInsertSteps(at, st)) Flash("\"" + b.Name + "\" added (" + st.Count + " steps). Ctrl+Z takes it back.");
        }

        /// <summary>What you can turn the picked blocks into: a block around them, an Action, a blueprint.</summary>
        void FlowShapeItems(ToolStripItemCollection items, List<int> keys)
        {
            bool ok = keys.Count > 0 && !FlowLocked;
            var wrap = LItem("Put in a block", null, ok);
            Action<string, Action> add = (t, a) => wrap.DropDownItems.Add(LItem(t, () => { flowSel.Clear(); a(); }));
            add("Loop  (repeat them)", () => WrapInBlock(keys, BlockType.Loop));
            add("If  (only when something is true)", () => WrapInBlock(keys, BlockType.If));
            add("While  (repeat while true)", () => WrapInBlock(keys, BlockType.While));
            add("Until  (repeat until true)", () => WrapInBlock(keys, BlockType.Until));
            add("Try  (catch a step that fails)", () => WrapInBlock(keys, BlockType.Try));
            add("When idle  (run when you're away)", () => WrapInBlock(keys, BlockType.Idle));
            add("Group  (name them)", () => WrapInGroup(keys));
            items.Add(wrap);
            items.Add(LItem("Make it an Action (use it in many places)...", () => FlowMakeAction(keys), ok));
            items.Add(LItem("Save as blueprint...", () => FlowSaveBlueprint(keys), ok));
        }

        void FlowSaveBlueprint(List<int> keys)
        {
            var steps = ExpandBlockRows(keys).Where(k => k >= 0 && k < cfg.Steps.Count).Distinct().OrderBy(k => k).Select(k => cfg.Steps[k].Clone()).ToList();
            if (steps.Count == 0) return;
            string name = PromptForm.Ask(this, "Save as blueprint", "A name, so you can add these " + steps.Count + (steps.Count == 1 ? " step" : " steps") + " to any macro", "");
            if (string.IsNullOrWhiteSpace(name)) return;
            if (FlowBlueprints.Has(name) && MessageBox.Show(this, "You already have a blueprint called \"" + name.Trim() + "\". Replace it?", AppInfo.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            string err;
            Flash(FlowBlueprints.Save(name, steps, out err) ? "Saved. It's in Build > My blueprints." : "Couldn't save it: " + err);
        }

        /// <summary>
        /// Moves blocks into an Action at the end of the macro and leaves a Call where they were, so the same steps can
        /// be used from many places.
        /// </summary>
        void FlowMakeAction(List<int> keys)
        {
            if (FlowLocked || keys.Count == 0) return;
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            var rows = ExpandBlockRows(keys).Where(k => k >= 0 && k < st.Count).Distinct().OrderBy(k => k).ToList();
            if (rows.Count != rows.Last() - rows[0] + 1) { Flash("Pick blocks that run one after the other"); return; }
            int a = rows[0], b = rows.Last();
            if (rows.Any(k => sh.IsOpener(k) && (Logic.BT(st[k]) == BlockType.Action || Logic.BT(st[k]) == BlockType.Whenever))) { Flash("Action and Whenever blocks can't go inside an Action"); return; }
            if (rows.Any(k => st[k].Kind == StepKind.Branch && (sh.Open[k] < a))) { Flash("Pick whole blocks, or steps side by side in one path"); return; }
            foreach (int k in rows)
            {
                if (st[k].Kind != StepKind.Jump) continue;
                var jt = Logic.JT(st[k]);
                bool inside = false;
                for (int p = sh.Parent[k]; p >= a && !inside; p = sh.Parent[p]) inside = Logic.IsLoop(Logic.BT(st[p]));
                if ((jt == JumpType.Break || jt == JumpType.Next) && !inside) { Flash("Step " + (k + 1) + " (" + Logic.Title(st[k]) + ") belongs to a loop outside. Pick the whole loop."); return; }
                if (jt == JumpType.Return) { Flash("Step " + (k + 1) + " (Return) can't move into another Action"); return; }
            }
            // old "go to step" jumps across the edge of what moves would end up somewhere else
            Func<int, IEnumerable<int>> goes = k => st[k].Kind == StepKind.FindAny ? st[k].Branches().Where(x => x.Target > 0).Select(x => x.Target - 1)
                                                  : st[k].IsJump && st[k].Target > 0 ? new[] { st[k].Target - 1 } : new int[0];
            for (int k = 0; k < st.Count; k++)
                if (goes(k).Any(t => t < st.Count && (t >= a && t <= b) != (k >= a && k <= b)))
                { Flash("Step " + (k + 1) + " jumps " + (k >= a && k <= b ? "out of" : "into") + " these steps. Turn the jump into blocks first (Check for problems)."); return; }
            if (st.Count + 3 > 500) { Flash("That's the limit (500 steps)"); return; }
            string name = PromptForm.Ask(this, "Make it an Action", "A short name, like Heal or Sell. Call runs it from anywhere.", NewActionName());
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();
            if (name.Length > 40) name = name.Substring(0, 40);
            if (ActionNames().Contains(name, StringComparer.OrdinalIgnoreCase)) { Flash("There's already an Action called \"" + name + "\""); return; }
            var moved = rows.Select(k => st[k]).ToList();
            var order = st.Where((x, k) => k < a || k > b).ToList();
            var call = new MacroStep { Kind = StepKind.Call, Text = name };
            order.Insert(a, call);
            var blk = Logic.NewBlock(BlockType.Action);
            blk[0].Text = name;
            order.Add(blk[0]);
            order.AddRange(moved);
            order.Add(blk[blk.Count - 1]);
            flowSel.Clear();
            flowPickStep = call;
            ApplyStepOrder(order);
            Flash("\"" + name + "\" is an Action now. Add Call steps to run it from other places too.");
        }

        // ---------------- the map of all macros ----------------

        void FlowSetMap(bool on)
        {
            if (flowMapOn == on) return;
            flowMapOn = on;
            if (on) { FlowClosePlayer(); FlowCloseCard(); }
            flowRefitNext = true;
            RefreshFlow();
            if (on) foreach (var v in FlowViews()) v.Canvas.FitView(true);
        }

        void FlowOpenMacro(int slot)
        {
            if (ClickEngine.IsRunning && slot != cfg.CurSlot) { Flash("Stop the run first, then switch macros"); return; }
            flowMapOn = false;
            flowRefitNext = true;
            if (slot == cfg.CurSlot) RefreshFlow(); else SelectSlot(slot);
        }

        FlowGraph BuildFlowMap(FlowView v)
        {
            float wrap = Math.Max(500f, v.Canvas.Width / Math.Max(0.1f, Theme.Scale) / 0.72f);
            return FlowGraph.BuildMap(cfg.Slots, k => cfg.SlotNames[k], SlotSummary, cfg.CurSlot, wrap);
        }

        // ---------------- pictures on blocks ----------------

        /// <summary>Gives a block its picture, its color, or its spot on a tiny screen.</summary>
        void FlowDress(FlowNode node, MacroStep s, Rectangle scr)
        {
            Func<int, int, PointF> at = (x, y) => new PointF((x - scr.X) / (float)Math.Max(1, scr.Width), (y - scr.Y) / (float)Math.Max(1, scr.Height));
            string pic = s.Pictures().FirstOrDefault(p => !string.IsNullOrEmpty(p));
            if (s.Kind == StepKind.Block && Logic.BT(s) == BlockType.Choose && s.X == 1)
            {
                var sh = Logic.Build(cfg.Steps);
                pic = sh.Br[node.Step].SelectMany(b => cfg.Steps[b].Pictures()).FirstOrDefault(p => !string.IsNullOrEmpty(p));
            }
            if (pic != null)
            {
                var t = targets.FirstOrDefault(x => x.Name == pic);
                if (t != null && t.Thumb != null) { node.Pic = t.Thumb; return; }
            }
            if (s.Kind == StepKind.WaitColor || (s.Kind == StepKind.If && (s.Button == 2 || s.Button == 3)))
            {
                if (s.At) node.Swatch = Color.FromArgb(255, (s.Color >> 16) & 255, (s.Color >> 8) & 255, s.Color & 255);
                return;
            }
            if (!s.At) return;
            switch (s.Kind)
            {
                case StepKind.Click: case StepKind.Move: node.Spots = new[] { at(s.X, s.Y) }; break;
                case StepKind.Drag: node.Spots = new[] { at(s.X, s.Y), at(s.X2, s.Y2) }; break;
                case StepKind.ReadNumber: node.Spots = new[] { at(s.X, s.Y), at(s.X2, s.Y2) }; node.SpotArea = true; break;
            }
        }
    }
}
