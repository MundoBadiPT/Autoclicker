using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Circuit tab, the lab: the card with Forecast (and your goal), Stress, Tune-up and Compare, the screen view that
    // shows where a ghost run clicks, and saving a run as a GIF. The thinking is in FlowLab.cs.
    partial class MainForm
    {
        const int CardForecast = 0, CardStress = 1, CardTune = 2, CardCompare = 3;
        int flowCard = -1, flowCardLast;      // the card's tab (-1: closed), and the one it opens on
        /// <summary>What you want to reach, like "gold 10000" (saved per macro).</summary>
        string flowGoal = "";
        /// <summary>The version Compare looks at (null: the newest one that's different).</summary>
        MacroHistory.Version flowBase;
        int flowLearned;                      // goes up when a real run taught the ghost something

        class FlowCardData { public string Key = ""; public List<FlowCardLine> Lines; public Dictionary<int, FlowMark> Marks = new Dictionary<int, FlowMark>(); public long TookMs; }
        /// <summary>The last result of each tab, so nothing is worked out twice for the same steps.</summary>
        readonly Dictionary<int, FlowCardData> flowCards = new Dictionary<int, FlowCardData>();

        void FlowShowCard(int tab)
        {
            if (cfg.Steps.Count == 0) { Flash("This macro has no steps yet"); return; }
            if (flowCard == tab) return;
            FlowSetMap(false);
            flowCard = flowCardLast = tab;
            FlowRefreshCard(true);
        }

        /// <summary>A tab's key: opens it, or closes the card when it's the one that shows.</summary>
        void FlowCardKeyed(int tab) { if (flowCard == tab) FlowCloseCard(); else FlowShowCard(tab); }

        void FlowCloseCard()
        {
            flowCard = -1;
            FlowPutCard(null);
        }

        void FlowPutCard(FlowCardData d)
        {
            foreach (var v in FlowViews())
            {
                v.Canvas.Marks = d == null ? new Dictionary<int, FlowMark>() : d.Marks;
                v.Canvas.SetCard(Math.Max(0, flowCard), d == null ? null : d.Lines);
            }
        }

        /// <summary>Everything a tab's result depends on: the same key means the same result.</summary>
        string FlowCardKey(int tab)
        {
            var I = System.Globalization.CultureInfo.InvariantCulture;
            string s = cfg.CurSlot + "|" + Settings.StepsText(cfg.Steps) + "|" + cfg.MacroGapMs.ToString(I) + "|" + cfg.MacroSpeed.ToString(I) + "|" + cfg.SlotVars[cfg.CurSlot] + "|" + flowLearned
                     + "|" + string.Join(",", flowGuess.Select(kv => cfg.Steps.IndexOf(kv.Key) + ":" + kv.Value));
            if (tab == CardForecast) s += "|" + flowGoal;
            if (tab == CardCompare) s += "|" + currentSession + "|" + (flowBase == null ? "" : flowBase.Raw);
            foreach (var st in cfg.Steps) if (st.Kind == StepKind.RunMacro && st.Count >= 0 && st.Count < cfg.Slots.Length) s += "|" + Settings.StepsText(cfg.Slots[st.Count]);
            return s;
        }

        /// <summary>Works the card's tab out again when something changed. asked: you want it now, however long it takes.</summary>
        void FlowRefreshCard(bool asked)
        {
            if (flowCard < 0 || cfg.Steps.Count == 0) { flowCard = -1; FlowPutCard(null); return; }
            FlowCardData d;
            flowCards.TryGetValue(flowCard, out d);
            string key = FlowCardKey(flowCard);
            if (d == null || d.Key != key)
            {
                if (d != null && !asked && (d.TookMs > 300 || ClickEngine.IsRunning))
                {
                    // a big macro: not after every little change
                    var l = new List<FlowCardLine> { new FlowCardLine { Text = "The macro changed", Button = "Work it out again", Do = () => FlowRefreshCard(true) } };
                    FlowPutCard(new FlowCardData { Lines = l });
                    return;
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                d = new FlowCardData { Key = key };
                Cursor.Current = Cursors.WaitCursor;
                try
                {
                    switch (flowCard)
                    {
                        case CardStress: d.Lines = FlowStressLines(); break;
                        case CardTune: d.Lines = FlowTuneLines(); break;
                        case CardCompare: d.Lines = FlowCompareLines(d.Marks); break;
                        default: d.Lines = FlowForecastLines(FlowForecast.Run(ResolvedCopy(cfg.Steps), FlowSimOptions(), 300, asked ? 300 : 80)); break;
                    }
                }
                finally { Cursor.Current = Cursors.Default; }
                d.TookMs = sw.ElapsedMilliseconds;
                flowCards[flowCard] = d;
            }
            FlowPutCard(d);
        }

        /// <summary>A change made by a button on the card. Ctrl+Z takes it back.</summary>
        void FlowApply(Action<List<MacroStep>> change, string done, int pick = -1)
        {
            if (FlowLocked) { Flash("Stop the macro first"); return; }
            var l = cfg.Steps.ToList();
            change(l);
            if (l.Count > 500) { Flash("That would go over 500 steps"); return; }
            if (!l.Any(cfg.Steps.Contains)) FlowStepsReplaced(l);   // all new copies
            stepList.ClearSelection();
            flowSel.Clear();
            if (pick >= 0 && pick < l.Count) flowPickStep = l[pick];
            ApplyStepOrder(l);
            RefreshFlow();
            Flash(done + ". Ctrl+Z takes it back.");
        }

        // ---------------- forecast, and your goal ----------------

        List<FlowCardLine> FlowForecastLines(FlowForecast f)
        {
            var l = new List<FlowCardLine>();
            Action<string, int> add = (t, tone) => l.Add(new FlowCardLine { Text = t, Tone = tone });
            Func<double, string> num = FlowLab.Num;
            if (f.Rounds > 0)
            {
                add("One round: " + MacroEstimate.Text(f.AvgMs), 0);
                if (f.MaxMs - f.MinMs > Math.Max(50, f.AvgMs * 0.05)) add(MacroEstimate.Text(f.MinMs) + " to " + MacroEstimate.Text(f.MaxMs), 3);
                if (f.EndsBy.Length == 0) add(num(f.RoundsPerHour) + " rounds an hour", 0);
            }
            else if (f.NeverEnds)
            {
                add("A round never ends", 0);
                l.Add(new FlowCardLine { Text = f.LoopAt >= 0 ? "It stays in the loop at #" + (f.LoopAt + 1) : "It keeps going round", Tone = 3, Step = f.LoopAt });
            }
            else if (f.StuckAt >= 0) add("A round never finishes", 2);
            if (f.EndsBy.Length > 0 && f.EndsAfterMs > 0) add("Ends by itself after about " + MacroEstimate.Text(f.EndsAfterMs), 1);
            if (f.ActionsPerHour > 0 && (f.Rounds > 0 || f.StuckAt < 0)) add(num(f.ActionsPerHour) + " clicks and keys an hour", 0);
            if (f.EndsBy.Length == 0)
                foreach (var kv in f.VarsPerRound) add(kv.Key + ": " + (kv.Value > 0 ? "+" : "") + num(kv.Value) + " a round, " + (kv.Value > 0 ? "+" : "") + num(kv.Value * f.RoundsPerHour) + " an hour", 1);

            FlowGoalLines(l);

            // where the time goes
            var top = f.Stats.Ms.Select((ms, i) => new { ms, i }).Where(x => x.ms > 0).OrderByDescending(x => x.ms).Take(3).Where((x, k) => k == 0 || x.ms >= f.Stats.Total * 0.01).ToList();
            if (top.Count > 0 && f.Stats.Total > 0)
            {
                add("WHERE THE TIME GOES", 4);
                foreach (var x in top)
                {
                    double share = x.ms / f.Stats.Total;
                    l.Add(new FlowCardLine { Text = Math.Round(share * 100) + "%   #" + (x.i + 1) + " " + FlowSay(cfg.Steps[x.i]), Step = x.i, Bar = (float)share });
                }
            }
            var never = f.Never(cfg.Steps);
            if (f.StuckAt >= 0 || never.Count > 0) add("WATCH OUT", 4);
            if (f.StuckAt >= 0) l.Add(new FlowCardLine { Text = "#" + (f.StuckAt + 1) + (f.NoReturn ? " never comes back (its macro loops)" : " can wait forever: give it a limit"), Tone = 2, Step = f.StuckAt });
            foreach (int i in never.Take(3)) l.Add(new FlowCardLine { Text = "#" + (i + 1) + " was never reached", Tone = 2, Step = i });
            if (never.Count > 3) add("and " + (never.Count - 3) + " more (see the Reach lens)", 2);
            add((f.Rounds > 0 ? "From " + f.Rounds + " ghost rounds" : "From a ghost run") + (flowSeenMs.Count > 0 ? " and your real runs" : ""), 3);
            return l;
        }

        void FlowGoalLines(List<FlowCardLine> l)
        {
            string name, err; double to;
            if (flowGoal.Length == 0 || !FlowGoal.TryParse(flowGoal, out name, out to, out err))
            {
                l.Add(new FlowCardLine { Text = "How long until...?", Tone = 3, Button = "Set a goal", Do = FlowAskGoal });
                return;
            }
            var g = FlowGoal.Run(ResolvedCopy(cfg.Steps), FlowSimOptions(), name, to);
            l.Add(new FlowCardLine { Text = "Goal: " + g.Text, Button = "Change", Do = FlowAskGoal });
            if (g.Ms < 0) { l.Add(new FlowCardLine { Text = "Never: " + g.Never + (g.Best != 0 ? " (best " + FlowLab.Num(g.Best) + ")" : ""), Tone = 2 }); return; }
            if (g.Ms < 1) { l.Add(new FlowCardLine { Text = "It's there from the start", Tone = 1 }); return; }
            string at = "";
            if (g.Ms < 6 * 86400000.0)
            {
                var t = DateTime.Now.AddMilliseconds(g.Ms);
                at = g.Ms > 60000 ? "  (" + (t.Date == DateTime.Today ? "at " : t.ToString("ddd ")) + t.ToString("t") + ")" : "";
            }
            l.Add(new FlowCardLine { Text = "In about " + FlowLab.Long(g.Ms) + at, Tone = 1 });
        }

        void FlowAskGoal()
        {
            if (cfg.Steps.Count == 0) { Flash("This macro has no steps yet"); return; }
            string now = flowGoal;
            if (now.Length == 0)
            {
                var set = cfg.Steps.FirstOrDefault(s => s.Kind == StepKind.SetVar && !s.Off);
                string name, err; Func<Func<string, double>, double> f;
                now = set != null && Vars.TryParseSet(set.Text, out name, out f, out err) ? name + " 1000" : "rounds 100";
            }
            string t = PromptForm.Ask(this, "How long until... (like gold 10000)", "Empty: no goal", now, true);
            if (t == null) return;
            string n, error; double to;
            t = t.Trim();
            if (t.Length > 0 && !FlowGoal.TryParse(t, out n, out to, out error)) { Flash(error); return; }
            flowGoal = t;
            SaveFlowPlaces();
            if (flowCard == CardForecast) FlowRefreshCard(true); else FlowShowCard(CardForecast);   // the answer is there
        }

        // ---------------- stress test ----------------

        List<FlowCardLine> FlowStressLines()
        {
            var steps = ResolvedCopy(cfg.Steps);
            var opt = FlowSimOptions();
            var s = FlowStress.Run(steps, opt);
            var l = new List<FlowCardLine>();
            if (s.Cases.Count == 0)
            {
                l.Add(new FlowCardLine { Text = "Nothing to test here", Tone = 1 });
                l.Add(new FlowCardLine { Text = "No step looks at the screen, so nothing", Tone = 3 });
                l.Add(new FlowCardLine { Text = "can go missing.", Tone = 3 });
                return l;
            }
            Action<int> limit = k =>
            {
                double seen;
                opt.SeenMs.TryGetValue(k, out seen);
                cfg.Steps[k].Ms = FlowLab.LimitFor(seen);
            };
            var bad = s.Cases.Where(c => c.Grade == FlowStress.Grade.Bad).ToList();
            var can = bad.Where(c => c.CanLimit).Select(c => c.StuckAt).Distinct().ToList();
            var top = new FlowCardLine { Text = "Survived " + s.Survived + " of " + s.Cases.Count, Tone = bad.Count == 0 ? 1 : 2, Bar = -1 };
            if (can.Count > 1) { top.Button = "Limit all " + can.Count; top.Do = () => FlowApply(x => { foreach (int k in can) limit(k); }, can.Count + " steps have a time limit now"); }
            l.Add(top);
            l.Add(new FlowCardLine { Text = bad.Count == 0 ? "Nothing leaves it stuck. Good macro!" : "One thing goes wrong at a time:", Tone = 3 });
            Action<FlowStress.Case> add = c =>
            {
                l.Add(new FlowCardLine { Text = c.Step >= 0 ? "#" + (c.Step + 1) + "  " + c.What : "Everywhere: " + c.What, Step = c.Step });
                var r = new FlowCardLine { Text = c.Result, Tone = c.Grade == FlowStress.Grade.Bad ? 2 : c.Grade == FlowStress.Grade.Good ? 1 : 3, Step = c.StuckAt >= 0 ? c.StuckAt : c.Step };
                if (c.CanLimit)
                {
                    int k = c.StuckAt;
                    r.Button = "Add limit";
                    r.Do = () => FlowApply(x => limit(k), "Step " + (k + 1) + " gives up after " + MacroEstimate.Text(FlowLab.LimitFor(opt.SeenMs.ContainsKey(k) ? opt.SeenMs[k] : 0)) + " now", k);
                }
                l.Add(r);
            };
            foreach (var c in bad) add(c);
            var note = s.Cases.Where(c => c.Grade == FlowStress.Grade.Note).ToList();
            if (note.Count > 0) l.Add(new FlowCardLine { Text = "GOOD TO KNOW", Tone = 4 });
            foreach (var c in note) add(c);
            var good = s.Cases.Where(c => c.Grade == FlowStress.Grade.Good).ToList();
            if (good.Count > 0) l.Add(new FlowCardLine { Text = "NO PROBLEM", Tone = 4 });
            foreach (var c in good) add(c);
            if (s.Skipped > 0) l.Add(new FlowCardLine { Text = s.Skipped + " more weren't tried", Tone = 3 });
            return l;
        }

        // ---------------- tune-up ----------------

        List<FlowCardLine> FlowTuneLines()
        {
            var opt = FlowSimOptions();
            var f = FlowForecast.Run(ResolvedCopy(cfg.Steps), opt, 200, 200);
            var tips = FlowTune.Find(cfg.Steps, f, opt, FindProblems(), IsRecordedButton, Theme.Dpi, FlowFreeAction());
            var l = new List<FlowCardLine>();
            if (tips.Count == 0)
            {
                l.Add(new FlowCardLine { Text = "Nothing to improve. Nice macro!", Tone = 1 });
                return l;
            }
            int safe = tips.Count(t => t.Safe);
            var top = new FlowCardLine { Text = tips.Count == 1 ? "1 idea" : tips.Count + " ideas" };
            if (safe > 1)
            {
                top.Button = "Do the " + safe + " safe ones";
                top.Do = () =>
                {
                    int n = 0;
                    FlowApply(x => n = FlowTune.FixAll(x, y => FlowTune.Quick(y, Logic.Check(y, Logic.ParseVars(cfg.Vars0).Keys.ToList()))), "Done");
                    if (n > 0) Flash(n + (n == 1 ? " fix" : " fixes") + " done. Ctrl+Z takes them back.");
                };
            }
            l.Add(top);
            foreach (var tip in tips.Take(30))
            {
                var t = tip;
                string first = t.Text, why = t.Why;
                int dot = first.IndexOf(". ", StringComparison.Ordinal);
                if (why.Length == 0 && dot > 0) { why = first.Substring(dot + 2); first = first.Substring(0, dot); }
                l.Add(new FlowCardLine { Text = (t.Step >= 0 ? "#" + (t.Step + 1) + "  " : "") + first.TrimEnd('.'), Step = t.Step >= 0 ? t.Step : FlowGraph.None, Tone = t.Bad ? 2 : 0 });
                if (why.Length == 0 && t.Apply == null) continue;
                var r = new FlowCardLine { Text = why, Tone = 3, Step = t.Step >= 0 ? t.Step : FlowGraph.None };
                if (t.Apply != null) { r.Button = t.Fix; r.Do = () => FlowApply(t.Apply, t.Fix.StartsWith("Limit") ? "Step " + (t.Step + 1) + " has a time limit now" : "Done", t.Step); }
                l.Add(r);
            }
            return l;
        }

        string FlowFreeAction()
        {
            var have = ActionNames();
            for (int k = 1; ; k++) if (!have.Contains("Part " + k, StringComparer.OrdinalIgnoreCase)) return "Part " + k;
        }

        // ---------------- compare ----------------

        List<FlowCardLine> FlowCompareLines(Dictionary<int, FlowMark> marks)
        {
            var l = new List<FlowCardLine>();
            string now = Settings.StepsText(cfg.Steps);
            var all = MacroHistory.Load(currentSession, cfg.CurSlot).Where(v => v.Raw != now && v.Count > 0).ToList();
            var with = flowBase != null && flowBase.Raw != now ? flowBase : all.FirstOrDefault();
            if (with == null)
            {
                KeepVersions(cfg.CurSlot);
                l.Add(new FlowCardLine { Text = "Kept the macro as it is now", Tone = 1 });
                l.Add(new FlowCardLine { Text = "Change something, and see here what's", Tone = 3 });
                l.Add(new FlowCardLine { Text = "different and if it got faster.", Tone = 3 });
                return l;
            }
            l.Add(new FlowCardLine { Text = "Since " + MacroHistory.WhenText(with.When), Button = "Change", Do = () => FlowPickBase(all) });
            var old = with.Steps;
            var d = FlowDiff.Of(old, cfg.Steps);

            // the speed, then and now
            var opt = FlowSimOptions();
            var was = new FlowSim.Options { Slots = opt.Slots, GapMs = opt.GapMs, Speed = opt.Speed, Vars = opt.Vars, WayStat = opt.WayStat };
            foreach (var kv in d.Where)
            {
                int p; double ms;
                if (opt.Set.TryGetValue(kv.Value, out p)) was.Set[kv.Key] = p;
                if (opt.SeenPct.TryGetValue(kv.Value, out p)) was.SeenPct[kv.Key] = p;
                if (opt.SeenMs.TryGetValue(kv.Value, out ms)) was.SeenMs[kv.Key] = ms;
            }
            var a = FlowForecast.Run(ResolvedCopy(old), was, 300, 150);
            var b = FlowForecast.Run(ResolvedCopy(cfg.Steps), opt, 300, 150);
            if (a.Rounds > 0 && b.Rounds > 0)
            {
                l.Add(new FlowCardLine { Text = "One round: " + MacroEstimate.Text(a.AvgMs) + " → " + MacroEstimate.Text(b.AvgMs) });
                double faster = a.AvgMs / Math.Max(1, b.AvgMs) - 1;
                string much = faster >= 9 || faster <= -0.9 ? FlowLab.Num(faster > 0 ? faster + 1 : 1 / (faster + 1)) + "× " : Math.Round(Math.Abs(faster) * 100) + "% ";
                if (Math.Abs(faster) < 0.02) l.Add(new FlowCardLine { Text = "As fast as before", Tone = 3 });
                else l.Add(new FlowCardLine { Text = faster > 0 ? much + (much.EndsWith("× ") ? "as fast" : "faster") : (much.EndsWith("× ") ? much : Math.Round((1 / (faster + 1) - 1) * 100) + "% ") + "slower", Tone = faster > 0 ? 1 : 2 });
                foreach (var kv in b.VarsPerRound)
                {
                    double then = a.VarsPerRound.Where(x => string.Equals(x.Key, kv.Key, StringComparison.OrdinalIgnoreCase)).Select(x => x.Value).FirstOrDefault() * a.RoundsPerHour, today = kv.Value * b.RoundsPerHour;
                    if (Math.Abs(then - today) > Math.Abs(then) * 0.02) l.Add(new FlowCardLine { Text = kv.Key + " an hour: " + FlowLab.Num(then) + " → " + FlowLab.Num(today), Tone = 3 });
                }
            }
            else if (a.StuckAt >= 0 != b.StuckAt >= 0) l.Add(new FlowCardLine { Text = b.StuckAt >= 0 ? "Now it can get stuck at #" + (b.StuckAt + 1) : "It doesn't get stuck anymore", Tone = b.StuckAt >= 0 ? 2 : 1, Step = b.StuckAt >= 0 ? b.StuckAt : FlowGraph.None });

            int fresh = d.Marks.Count(m => m.Value.Kind == FlowDiff.Kind.New), changed = d.Marks.Count(m => m.Value.Kind == FlowDiff.Kind.Changed), moved = d.Marks.Count(m => m.Value.Kind == FlowDiff.Kind.Moved);
            if (d.Marks.Count + d.Gone.Count == 0) { l.Add(new FlowCardLine { Text = "The steps do the same", Tone = 3 }); return l; }
            l.Add(new FlowCardLine { Text = string.Join(", ", new[] { fresh > 0 ? fresh + " NEW" : null, changed > 0 ? changed + " CHANGED" : null, moved > 0 ? moved + " MOVED" : null, d.Gone.Count > 0 ? d.Gone.Count + " GONE" : null }.Where(x => x != null)), Tone = 4 });
            foreach (var kv in d.Marks.OrderBy(k => k.Key))
            {
                var k = kv.Value.Kind;
                string then = kv.Value.Was >= 0 ? FlowSay(old[kv.Value.Was]) : "", today = FlowSay(cfg.Steps[kv.Key]);
                marks[kv.Key] = new FlowMark
                {
                    Words = k == FlowDiff.Kind.New ? "new" : k == FlowDiff.Kind.Moved ? "was #" + (kv.Value.Was + 1) : then == today ? "changed" : "was: " + then,
                    Color = k == FlowDiff.Kind.New ? Theme.Good : k == FlowDiff.Kind.Changed ? Color.FromArgb(247, 184, 66) : Theme.Accent1
                };
                l.Add(new FlowCardLine { Text = "#" + (kv.Key + 1) + "  " + today, Step = kv.Key, Tone = k == FlowDiff.Kind.New ? 1 : 0 });
                if (k != FlowDiff.Kind.New) l.Add(new FlowCardLine { Text = k == FlowDiff.Kind.Moved ? "moved, it was #" + (kv.Value.Was + 1) : then == today ? "its settings changed" : "was: " + then, Step = kv.Key, Tone = 3 });
            }
            foreach (int i in d.Gone) l.Add(new FlowCardLine { Text = "gone: " + FlowSay(old[i]), Tone = 2 });
            l.Add(new FlowCardLine { Text = "", Button = "Go back to that version", Do = () => { if (FlowLocked) { Flash("Stop the macro first"); return; } RestoreVersion(cfg.CurSlot, with); } });
            return l;
        }

        void FlowPickBase(List<MacroHistory.Version> all)
        {
            var m = LMenu();
            m.Items.Add(LItem(Check(flowBase == null, "The newest one that's different"), () => { flowBase = null; FlowRefreshCard(true); }, true, flowBase == null));
            foreach (var v in all)
            {
                var it = v;
                bool on = flowBase != null && flowBase.When == v.When;
                m.Items.Add(LItem(Check(on, MacroHistory.WhenText(v.When) + "   ·   " + v.Count + (v.Count == 1 ? " step" : " steps")), () => { flowBase = it; FlowRefreshCard(true); }, true, on));
            }
            Control at = FlowFront.Canvas;
            ShowFlowMenu(m, at, Cursor.Position);
        }

        /// <summary>The view you're using: full screen when it's open.</summary>
        FlowView FlowFront { get { return flowBig != null && !flowBig.IsDisposed ? flowBig.View : flowTab; } }

        // ---------------- the screen view ----------------

        void FlowSwitchScreen(FlowView v) { v.Canvas.SwitchScreen(); }

        /// <summary>What a step does on the screen. pos: where the mouse is (a click with no spot of its own goes there).</summary>
        FlowSpot FlowSpotOf(MacroStep s, Func<int, int, PointF> at, ref PointF? pos)
        {
            var r = new FlowSpot { Words = FlowSay(s) };
            string pic = s.Pictures().FirstOrDefault(p => !string.IsNullOrEmpty(p));
            switch (s.Kind)
            {
                case StepKind.Click: if (s.At) pos = at(s.X, s.Y); r.What = FlowSpot.Does.Click; r.A = pos; break;
                case StepKind.Move: if (!s.At) break; pos = at(s.X, s.Y); r.What = FlowSpot.Does.Move; r.A = pos; break;
                case StepKind.Drag: if (!s.At) break; r.What = FlowSpot.Does.Drag; r.A = at(s.X, s.Y); r.B = pos = at(s.X2, s.Y2); break;
                case StepKind.Scroll: r.What = FlowSpot.Does.Move; r.A = pos; break;
                case StepKind.Press: case StepKind.Hold: case StepKind.Down: case StepKind.Up: case StepKind.Type: r.What = FlowSpot.Does.Keys; break;
                case StepKind.WaitColor: r.What = FlowSpot.Does.Look; if (s.At) r.A = at(s.X, s.Y); r.Color = Color.FromArgb(255, (s.Color >> 16) & 255, (s.Color >> 8) & 255, s.Color & 255); break;
                case StepKind.ReadNumber: r.What = FlowSpot.Does.Look; if (s.At) { r.A = at(s.X, s.Y); r.B = at(s.X2, s.Y2); r.Area = true; } break;
                default: if (pic != null) r.What = FlowSpot.Does.Look; break;
            }
            if (pic != null && r.A == null)
            {
                var t = targets.FirstOrDefault(x => x.Name == pic);
                if (t != null) r.Pic = t.Thumb;
            }
            return r;
        }

        FlowScreenNow FlowScreenOf(FlowPlayer p)
        {
            var vs = SystemInformation.VirtualScreen;
            float w = Math.Max(1, vs.Width), h = Math.Max(1, vs.Height);
            Func<int, int, PointF> at = (x, y) => new PointF((x - vs.X) / w, (y - vs.Y) / h);
            var r = new FlowScreenNow
            {
                Aspect = w / h, Part = (float)p.Part,
                Screens = Screen.AllScreens.Select(s => new RectangleF((s.Bounds.X - vs.X) / w, (s.Bounds.Y - vs.Y) / h, s.Bounds.Width / w, s.Bounds.Height / h)).ToArray()
            };
            if (p.At >= 0)
            {
                // a rewind: the screen at that moment. A ghost run: the screen when the last real run was at the same step.
                if (p.Sim == null) { if (p.Tape.Film != null) r.Photo = p.Tape.Film.At(p.Now); }
                else if (flowLastRun != null && flowLastRun.Film != null && flowLastRun.StepCount == cfg.Steps.Count)
                {
                    int same = flowLastRun.LastOf(p.Tape.Moves[Math.Min(p.At, p.Tape.Moves.Count - 1)].Step);
                    if (same >= 0) r.Photo = flowLastRun.Film.At(flowLastRun.Moves[same].At + flowLastRun.Dur(same) * p.Part);
                }
            }
            PointF? pos = null;
            for (int i = Math.Max(0, p.At - 80); i <= p.At && i < p.Tape.Moves.Count; i++)
            {
                int k = p.Tape.Moves[i].Step;
                if (k < 0 || k >= cfg.Steps.Count || cfg.Steps[k].Off) continue;
                var s = FlowSpotOf(cfg.Steps[k], at, ref pos);
                if (i == p.At) r.Now = s;
                if (s.A != null) { r.Trail.Add(s); if (r.Trail.Count > 7) r.Trail.RemoveAt(0); }
            }
            var visits = new Dictionary<PointF, int>();
            foreach (var kv in p.Counts)
            {
                int k = (int)(kv.Key & 0xffffffffL), n;
                if (k >= cfg.Steps.Count) continue;
                var s = cfg.Steps[k];
                if (s.Off || !s.At || (s.Kind != StepKind.Click && s.Kind != StepKind.Drag)) continue;
                var q = at(s.X, s.Y);
                visits.TryGetValue(q, out n);
                visits[q] = n + kv.Value;
            }
            r.Visits = visits.ToList();
            return r;
        }

        // ---------------- a run as a GIF ----------------

        bool flowGifOn;

        /// <summary>Saves the round at the timeline's head as a GIF that plays over and over, and copies it so it can be pasted in a chat.</summary>
        void FlowSaveGif()
        {
            var play = flowPlay;
            if (flowGifOn) return;
            if (play == null)
            {
                // from the quick search, with nothing on the timeline yet
                if (flowLastRun != null) FlowRewind(); else FlowGhostRun(0);
                if (flowPlay != null) Flash("Press GIF on the timeline to save what it plays");
                return;
            }
            play.Playing = false;
            FlowShowPlayer(false);
            string name = new string(cfg.SlotNames[cfg.CurSlot].Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch).ToArray()).Trim(), path;
            using (var d = new SaveFileDialog { Filter = "Animated GIF (*.gif)|*.gif", FileName = (name.Length > 0 ? name : "macro") + ".gif", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                path = d.FileName;
            }
            if (flowPlay != play) return;
            FlowMakeGif(play, FlowFront, path);
        }

        void FlowMakeGif(FlowPlayer play, FlowView view, string path)
        {
            const int StepMs = 100, Shortest = 4000, Longest = 20000;
            var tape = play.Tape;
            var graph = view.Canvas.Graph;
            if (graph == null) return;
            // from the start of the round at the head, to its end (4 to 20 seconds)
            int from = Math.Max(0, Math.Min(play.At, tape.Moves.Count - 1));
            if (play.Sim != null && tape.Moves.Count == 0) play.Seek(0);
            if (tape.Moves.Count == 0) { Flash("There's nothing to save yet"); return; }
            while (from > 0 && tape.Moves[from - 1].Round == tape.Moves[from].Round) from--;
            var p = new FlowPlayer(tape, play.Sim) { Playing = true };
            p.Seek(from);
            int round = tape.Moves[from].Round;
            // the picture: the whole graph when its words stay readable, else the camera follows the run
            var all = view.Canvas.Whole;
            const int MaxW = 960, MaxH = 620, Foot = 26, Pad = 28;
            float k = Math.Min(1f, Math.Min((MaxW - 2 * Pad) / Math.Max(1f, all.Width), (MaxH - Foot - 2 * Pad) / Math.Max(1f, all.Height)));
            bool follow = k < 0.5f;
            if (follow) k = 0.62f;
            var size = follow ? new Size(MaxW, MaxH) : new Size(Math.Max(420, (int)(all.Width * k) + 2 * Pad), (int)(all.Height * k) + 2 * Pad + Foot);
            var cam = new PointF(all.X + all.Width / 2f, all.Y + all.Height / 2f);
            Func<int, PointF> mid = s => { var n = graph.Shown(s); return n == null ? cam : new PointF(n.Box.X + n.Box.Width / 2f, n.Box.Y + n.Box.Height / 2f); };
            if (follow) cam = mid(tape.Moves[from].Step);
            Func<FlowPlayer, Bitmap> shot = q => view.Canvas.Shot(size, k, cam, q.At >= 0 ? tape.Moves[q.At].Step : FlowGraph.None, q.Notes, q.Counts, q.Trail(true), FlowPlayerText(q));

            string tmp = path + ".part";
            FileStream file = null; GifWriter gif = null;
            var timer = new System.Windows.Forms.Timer { Interval = 10 };
            double done = 0;
            Action<string> end = say =>
            {
                timer.Stop(); timer.Dispose();
                flowGifOn = false;
                try { if (file != null) file.Dispose(); } catch { }
                if (say != null) { try { File.Delete(tmp); } catch { } Flash(say); }
                if (flowPlay != null) FlowShowPlayer(false);
            };
            try
            {
                // a few moments first, for the colors
                var looks = new List<Bitmap>();
                var q = new FlowPlayer(tape, null);
                for (int i = 0; i < 5; i++)
                {
                    int m = Math.Min(tape.Moves.Count - 1, from + i * 3);
                    q.Seek(m);
                    if (follow) cam = mid(tape.Moves[m].Step);
                    looks.Add(shot(q));
                }
                if (follow) cam = mid(tape.Moves[from].Step);
                file = File.Create(tmp);
                gif = new GifWriter(file, size.Width, size.Height, looks);
                foreach (var b in looks) b.Dispose();
            }
            catch (Exception ex) { Log.Error(ex, "gif"); end("Couldn't save the GIF: " + ex.Message); return; }
            flowGifOn = true;
            timer.Tick += (s, e) =>
            {
                if (flowPlay != play || view.IsDisposed || view.Canvas.Graph != graph) { end("The GIF wasn't saved: the macro changed"); return; }
                try
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    bool over = false;
                    while (!over && sw.ElapsedMilliseconds < 60)
                    {
                        if (follow)
                        {
                            // the camera only moves when the run gets near the edge of the picture
                            var to = mid(p.At >= 0 ? tape.Moves[p.At].Step : 0);
                            float dx = (to.X - cam.X) * k, dy = (to.Y - cam.Y) * k;
                            if (Math.Abs(dx) > size.Width * 0.28f || Math.Abs(dy) > (size.Height - Foot) * 0.28f) cam = new PointF(cam.X + (to.X - cam.X) * 0.45f, cam.Y + (to.Y - cam.Y) * 0.45f);
                        }
                        using (var b = shot(p)) gif.Add(b, StepMs);
                        done += StepMs;
                        p.Advance(StepMs);
                        bool next = p.At >= 0 && tape.Moves[p.At].Round != round;
                        if (next) round = tape.Moves[p.At].Round;
                        over = done >= Longest || p.AtEnd || (next && done >= Shortest);
                    }
                    foreach (var v in FlowViews()) v.Timeline.Set(play, "Making the GIF: " + (done / 1000).ToString("0") + " seconds so far (20 at most)", v.Timeline.ChartVar, v.Timeline.Colors);
                    if (!over) return;
                    using (gif) { }
                    file.Dispose(); file = null;
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    long kb = new FileInfo(path).Length / 1024;
                    end(null);
                    bool copied = false;
                    try { Clipboard.SetFileDropList(new StringCollection { path }); copied = true; } catch { }
                    Flash("Saved " + Path.GetFileName(path) + " (" + (kb >= 1024 ? (kb / 1024.0).ToString("0.0") + " MB" : kb + " KB") + ")" + (copied ? ". It's copied too: paste it in a chat." : ""), 6000);
                }
                catch (Exception ex) { Log.Error(ex, "gif"); end("Couldn't save the GIF: " + ex.Message); }
            };
            timer.Start();
        }
    }
}
