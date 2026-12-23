using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Checks of the thinking parts of Click, Sequence and the Circuit tab, run on every pull request. No window opens and
    /// nothing is clicked. Give a number and a seed to compare that many random macros between the real engine and the
    /// ghost run, or "run" for real runs of Click and Sequence mode (they press F24, a key nothing uses), or "leaks" to look for leaks.
    /// </summary>
    static partial class Checks
    {
        static int bad, done;

        internal static void Ok(bool ok, string what)
        {
            done++;
            if (ok) return;
            bad++;
            Console.WriteLine("FAILED: " + what);
        }

        static void Same(object got, object want, string what) { Ok(Equals(got, want), what + ": got " + (got ?? "nothing") + ", expected " + (want ?? "nothing")); }

        static List<MacroStep> M(string text)
        {
            List<MacroStep> st; int line; string err;
            if (!MacroScript.TryParse(text.Replace("; ", "\n"), out st, out line, out err)) throw new Exception("line " + line + ": " + err + "\n" + text);
            return st;
        }

        static FlowSim.Options O(string vars = "", MacroStep[][] slots = null) { return new FlowSim.Options { Vars = Logic.ParseVars(vars), Slots = slots }; }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 1 && args[0] == "looks") { Application.EnableVisualStyles(); return InLoop(() => Looks(args.Length > 1 ? args[1] : "pages")); }
            if (args.Length >= 1 && args[0] == "leaks") { Native.UsePerMonitorDpi(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); return InLoop(() => Leaks(args.Length > 1 ? args[1] : null)); }
            if (args.Length == 2) return EngineAgainstGhost(int.Parse(args[0]), int.Parse(args[1]));
            if (args.Length == 1 && args[0].StartsWith("run")) return RealRuns(args[0]);
            if (args.Length == 1 && args[0] == "update") return RealUpdate();
            foreach (var t in new KeyValuePair<string, Action>[]
            {
                new KeyValuePair<string, Action>("updates and their backup copy", Updates), new KeyValuePair<string, Action>("Click mode's settings", ClickSettings), new KeyValuePair<string, Action>("works everywhere unless you say so", WorksEverywhere), new KeyValuePair<string, Action>("areas to click in", Areas),
                new KeyValuePair<string, Action>("rhythms", Rhythms), new KeyValuePair<string, Action>("points as they're saved", SavedPoints),
                new KeyValuePair<string, Action>("how long a sequence takes", SeqTimes), new KeyValuePair<string, Action>("shapes and tidying up", Shapes), new KeyValuePair<string, Action>("the beat grid", BeatGrids), new KeyValuePair<string, Action>("a sequence onto the grid", BeatFrom), new KeyValuePair<string, Action>("ready-made sequences and the report", ReadyMade), new KeyValuePair<string, Action>("pictures to follow", Looks),
                new KeyValuePair<string, Action>("blueprints and typing", Pieces), new KeyValuePair<string, Action>("the run's tape", Tape), new KeyValuePair<string, Action>("ready-made circuits", Ideas), new KeyValuePair<string, Action>("pictures and charts of a run", Films),
                new KeyValuePair<string, Action>("ways through the graph", Ways),
                new KeyValuePair<string, Action>("stress test", Stress), new KeyValuePair<string, Action>("tune-up", Tune),
                new KeyValuePair<string, Action>("forecast", Forecast), new KeyValuePair<string, Action>("goals", Goals), new KeyValuePair<string, Action>("compare", Compare), new KeyValuePair<string, Action>("GIFs", Gif),
                new KeyValuePair<string, Action>("places: the map and its ways", PlacesMap), new KeyValuePair<string, Action>("places: telling screens apart", PlacesLooks), new KeyValuePair<string, Action>("places: learning by watching", PlacesLearn), new KeyValuePair<string, Action>("places: the ghost", PlacesGhost), new KeyValuePair<string, Action>("places: playing the map, pop-ups, testing the ways", PlacesMore),
            })
            {
                int was = bad, n = done;
                try { t.Value(); } catch (Exception ex) { bad++; Console.WriteLine("FAILED: " + t.Key + " threw " + ex); }
                Console.WriteLine((bad == was ? "ok      " : "FAILED  ") + t.Key + " (" + (done - n) + " checks)");
            }
            Console.WriteLine(bad == 0 ? "All " + done + " checks passed" : bad + " of " + done + " checks failed");
            return bad;
        }

        /// <summary>What someone could have picked for a ready-made circuit.</summary>
        internal static List<Guide.Got> IdeaPicks(Guide r)
        {
            return r.Asks.Select((a, i) => new Guide.Got
            {
                At = new Point(100 + 40 * i, 200), Many = new List<Point> { new Point(10, 20), new Point(-30, 40), new Point(50, 60) }, Box = new Rectangle(5, 6, 120, 30), Color = 0x22CC44,
                Pic = a.Kind == Guide.Want.Picture ? a.Name + " \"2\"" : "", Text = a.Kind == Guide.Want.Key ? FlowIdea.KeyWord(a.Name) : a.Name ?? ""
            }).ToList();
        }

        static void Ideas()
        {
            foreach (var r in FlowIdea.All)
            {
                List<MacroStep> st; int line; string err;
                string text = r.Make(IdeaPicks(r));
                bool ok = MacroScript.TryParse(text, out st, out line, out err);
                Ok(ok, "circuit \"" + r.Name + "\", line " + line + ": " + err + "\n" + text);
                if (!ok) continue;
                foreach (var p in Logic.Build(st).Problems) Ok(false, "circuit \"" + r.Name + "\", step " + (p.Step + 1) + ": " + p.Text);
                Ok(st.All(s => !s.NeedsSpot || s.At), "circuit \"" + r.Name + "\" has a step without a spot");
                List<MacroStep> back;
                Ok(MacroScript.TryParse(MacroScript.ToText(st), out back, out line, out err) && Settings.StepsText(back) == Settings.StepsText(st), "circuit \"" + r.Name + "\" reads back the same");
                FlowGraph.Build(st, null);
                var f = FlowForecast.Run(st.ToArray(), O());
                Ok(f.Rounds > 0 || r.Name == "Boss hunter", "circuit \"" + r.Name + "\" gets through a round");
                Ok(r.Asks.All(a => a.Kind != Guide.Want.Picture || !string.IsNullOrEmpty(a.Name)), "circuit \"" + r.Name + "\": its pictures have names");
            }
            Ok(FlowIdea.KeyWord("h") != null && FlowIdea.KeyWord(" F5 ") != null && FlowIdea.KeyWord("space") != null && FlowIdea.KeyWord("nope") == null && FlowIdea.KeyWord("") == null, "keys as you type them");
        }

        static void Films()
        {
            var f = new FlowFilm(new Rectangle(-1920, 0, 3840, 1080), 2);
            Ok(f.Size == new Size(1200, 338), "a film of two screens: " + f.Size);
            Ok(f.IndexAt(5) == -1 && f.At(5) == null, "an empty film has no picture");
            f.Add(0, new byte[] { 1, 2 }); f.Add(400, new byte[] { 1, 2 }); f.Add(800, new byte[] { 1, 3 });
            Ok(f.Count == 2 && f.IndexAt(799) == 0 && f.IndexAt(800) == 1 && f.IndexAt(1e9) == 1 && f.IndexAt(-1) == 0, "the same picture isn't kept twice, and the last one by then shows");
            var r = new Random(4);
            for (int i = 0; i < 3000; i++) { var b = new byte[30000]; r.NextBytes(b); f.Add(1000 + i * 400, b); if (f.Bytes > FlowFilm.MaxBytes) break; }
            Ok(f.Bytes <= FlowFilm.MaxBytes && f.Count > 200, "a long film stays under its limit: " + f.Bytes + " bytes, " + f.Count + " pictures");
            Ok(f.IndexAt(1e9) == f.Count - 1 && f.IndexAt(1000) < 3, "a long film keeps its start and its end");

            var t = new FlowTape { StepCount = 3 };
            t.Set("gold", 5);
            t.Add(0, 0, 0); t.Set("gold", 7); t.Add(1, 100, 0); t.Set("Gold", 9); t.Set("hp", 1); t.Add(0, 200, 1); t.Add(2, 300, 1);
            var g = t.Series("gold");
            Ok(string.Join(" ", g.Select(k => k.Key + "=" + k.Value)) == "0=5 0=7 100=9", "a variable over the run: " + string.Join(" ", g.Select(k => k.Key + "=" + k.Value)));
            Ok(string.Join(",", t.Names()).ToLowerInvariant() == "gold,hp", "the variable that changes most comes first");
            Ok(t.LastOf(0) == 2 && t.LastOf(2) == 3 && t.LastOf(9) == -1, "the last time a step ran");
        }

        static void Pieces()
        {
            foreach (var b in FlowBlueprints.BuiltIn)
            {
                List<MacroStep> st; int line; string err;
                bool ok = MacroScript.TryParse(b.Text, out st, out line, out err);
                Ok(ok, "blueprint \"" + b.Name + "\": " + err);
                if (!ok) continue;
                Ok(!Logic.Build(st).Problems.Any(p => p.Error), "blueprint \"" + b.Name + "\" has broken blocks");
                FlowGraph.Build(st, null);
                FlowForecast.Run(st.ToArray(), O());
            }
            Ok(UpdateForm.SkipDownloadLine("## Autoclicker 1.5\n\n**Download `Autoclicker-Setup.exe` below and run it.**\n\n### New\n- a") == "### New\n- a", "the download line of older notes is left out");
            Ok(UpdateForm.SkipDownloadLine("## New look\n- a\n\n### More\n- b") == "## New look\n- a\n\n### More\n- b", "newer notes are shown whole");
            List<MacroStep> s; string e;
            foreach (var c in FlowTyping.Commands) Ok(FlowTyping.TryRead(c.Key, out s, out e), "command \"" + c.Key + "\": " + e);
            foreach (var t in new[] { "E|press", "ctrl+c|press", "500ms|wait", "300-600|wait", "50|wait", "5|press", "click 400 300|click", "F5|press", "loop 5; click left; 100ms|loop" })
            {
                var f = t.Split('|');
                Ok(FlowTyping.TryRead(f[0], out s, out e) && MacroScript.ToText(s).Trim().StartsWith(f[1]), "typing \"" + f[0] + "\"");
            }
            foreach (var t in new[] { "blah", "click at nowhere", "else", "" }) Ok(!FlowTyping.TryRead(t, out s, out e) && !string.IsNullOrEmpty(e), "typing \"" + t + "\" should say what's wrong");
        }

        /// <summary>How often a run took each wire: "step.wire" to times (steps from 1, 0 is Start).</summary>
        static Dictionary<string, int> Taken(FlowGraph g, FlowTape t)
        {
            var c = new Dictionary<string, int>();
            for (int i = 0; i < t.Moves.Count; i++)
                foreach (var w in g.PathTo(i == 0 ? -1 : t.Moves[i - 1].Step, t.Moves[i].Step))
                {
                    int was; string k = (w.Key.Step + 1) + "." + w.Value;
                    c.TryGetValue(k, out was);
                    c[k] = was + 1;
                }
            return c;
        }

        static void Ways()
        {
            // a loop's laps go out of "each lap" every time, and once out of "done"
            var st = M("loop 3; wait 10; while a < 2; set a++; end; set a = 0; end; wait 5; loop 2; press E; end").ToArray();
            var g = FlowGraph.Build(st, null);
            var sim = new FlowSim(st, O(), 1, true);
            while (sim.Rounds < 2 && sim.Next()) { }
            var c = Taken(g, sim.Tape);
            foreach (var want in new[] { "0.0=2", "1.0=6", "1.1=2", "2.0=6", "3.0=12", "3.1=6", "4.0=12", "6.0=6", "8.0=2", "9.0=4", "9.1=1", "10.0=4" })
            {
                var kv = want.Split('='); int got; c.TryGetValue(kv[0], out got);
                // the run stopped on the last block of round 2, or just before it goes round again
                Ok(Math.Abs(got - int.Parse(kv[1])) <= (kv[0] == "9.1" || kv[0] == "10.0" || kv[0] == "0.0" ? 1 : 0), "wire " + kv[0] + " was taken " + got + " times, expected " + kv[1]);
            }
            // what an Action's and a Whenever's wires say, and that their own rows don't count as run where they stand
            st = M("set n++; whenever n = 2; set hits++; end; call Foo; wait 5; if n > 3; stop; end; action Foo; press F; end; action Bar; press G; end").ToArray();
            g = FlowGraph.Build(st, null);
            sim = new FlowSim(st, O(), 1, true);
            for (int i = 0; i < 200 && sim.Next(); i++) { }
            c = Taken(g, sim.Tape);
            int runs = sim.Tape.Moves.Count(m => m.Step == 4);
            Ok(runs >= 4, "the macro with an Action and a Whenever ran " + runs + " rounds");
            foreach (string w in new[] { "5.0", "5.1", "10.0", "11.0" }) { int got; c.TryGetValue(w, out got); Same(got, runs, "wire " + w); }
            Ok(!sim.Tape.Moves.Any(m => m.Step == 9 || m.Step == 12), "an Action's own row isn't a step that ran");
            var stats = sim.Tape.Stats(); stats.FillOpeners(st);
            Same(stats.Runs[9], runs, "times the called Action ran");
            Same(stats.Runs[12], 0, "times the Action nobody calls ran");
            int fired; c.TryGetValue("2.0", out fired);
            Same(stats.Runs[1], fired, "times the Whenever ran");
            Ok(FlowForecast.Run(st, O(), 50).Never(st).Contains(12), "an Action nobody calls never runs");
            st = M("action Foo; press F; end").ToArray();
            sim = new FlowSim(st, O(), 1, true);
            for (int i = 0; i < 10; i++) sim.Next();
            Ok(sim.Tape.Moves.Count > 0, "a macro with only an Action still has rounds");

            // random macros: every move is one unbroken way from the block it left to the block it went to
            for (int seed = 0; seed < 300; seed++)
            {
                dice = new Random(seed);
                var m = M(RandomMacro()).ToArray();
                var graph = FlowGraph.Build(m, null);
                var run = new FlowSim(m, O(), seed, true);
                for (int i = 0; i < 400 && run.Rounds < 4 && run.Next(); i++) { }
                string why = null;
                for (int i = 1; i < run.Tape.Moves.Count && why == null; i++)
                {
                    int from = run.Tape.Moves[i - 1].Step, to = run.Tape.Moves[i].Step;
                    var way = graph.PathTo(from, to);
                    string move = "from step " + (from + 1) + " to " + (to + 1) + ": ";
                    if (way.Count == 0) { why = move + "no way"; break; }
                    if (way[0].Key != graph.Shown(from) && !(way[0].Key.Tag == "TRY" && way[0].Value == 1) && way[0].Key.Tag != "GO TO" && way[0].Key.Tag != "PLAY") why = move + "starts somewhere else";
                    for (int k = 0; k < way.Count && why == null; k++)
                    {
                        int t = way[k].Key.Ports[way[k].Value].Target;
                        if (t == FlowGraph.End) t = FlowGraph.Start;
                        if (t == FlowGraph.Return && k + 1 < way.Count && (way[k + 1].Key.Tag == "CALL" && way[k + 1].Value == 0 || way[k + 1].Key.Tag == "GO TO" || way[k + 1].Key.Tag == "PLAY")) continue;   // back to the call
                        if (t == FlowGraph.Return && k + 1 == way.Count && (graph.Shown(to).Tag == "GO TO" || graph.Shown(to).Tag == "PLAY")) continue;   // back to look where it is now
                        int next = k + 1 < way.Count ? way[k + 1].Key.Step : graph.Shown(to).Step;
                        if (t != next) why = move + "breaks off at block " + (way[k].Key.Step + 1);
                    }
                }
                Ok(why == null, "seed " + seed + ": " + why + "\n" + (why == null ? "" : string.Join("\n", MacroScript.ToText(m).Split('\n').Select((x, i) => (i + 1) + " " + x))));
            }
        }

        static void Tape()
        {
            // one long move with a variable that changes all the time stays small, and ends on the newest value
            var t = new FlowTape { StepCount = 2 };
            t.Add(0, 0, 0);
            for (int i = 0; i < 100000; i++) { t.Set("x", i); t.Note(0, "lap " + i); t.Note(1, "n" + i); }
            t.Add(1, 5, 0);
            t.Set("X", 7);
            Same(t.Changes.Count, 4, "changes kept in one long move");
            var p = new FlowPlayer(t);
            p.Seek(0);
            Same(p.VarsNow["x"], 99999.0, "value at the end of the first move");
            Same(p.Notes[0], "lap 99999", "words at the end of the first move");
            p.Seek(1);
            Same(p.VarsNow["x"], 7.0, "value at the second move");
            Same(p.Notes[1], "n99999", "words that show from the next move");
            p.Seek(0);
            Same(p.VarsNow["x"], 99999.0, "value after going back");
            // a very long run lets go of its oldest moves, and still knows what was true then
            t = new FlowTape { StepCount = 1 };
            for (int i = 0; i < FlowTape.Max + 10; i++) { t.Add(0, i, i); if (i == 3) t.Set("old", 42); t.Set("n", i); }
            Ok(t.Moves.Count <= FlowTape.Max && t.Dropped == FlowTape.Cut, "a long tape is cut");
            Ok(t.Changes.All(c => c.Move >= 0 && c.Move <= t.Moves.Count), "changes point at moves that are there");
            p = new FlowPlayer(t);
            p.ToEnd();
            Same(p.VarsNow["old"], 42.0, "a value from before the cut");
            Same(p.VarsNow["n"], (double)(FlowTape.Max + 9), "the newest value after a cut");
        }

        static FlowStress.Case At(FlowStress s, int step, bool yes) { return s.Cases.FirstOrDefault(c => c.Step == step - 1 && c.Yes == yes); }

        static void Stress()
        {
            var st = M("waitimage \"Sell\" appears+click; wait 500ms");
            var s = FlowStress.Run(st.ToArray(), O());
            var c = At(s, 1, false);
            Ok(c != null && c.Grade == FlowStress.Grade.Bad && c.StuckAt == 0 && c.CanLimit, "a wait with no limit gets stuck");
            st[0].Ms = 60000;
            s = FlowStress.Run(st.ToArray(), O());
            Ok(At(s, 1, false).Grade != FlowStress.Grade.Bad, "a limit gets it through");
            Same(s.Survived, s.Cases.Count, "everything survived");

            s = FlowStress.Run(M("press A; while image \"Boss\"; press E; wait 100ms; end; wait 200ms").ToArray(), O());
            c = At(s, 2, true);
            Ok(c.Grade == FlowStress.Grade.Bad && c.StuckAt == 1 && c.CanLimit, "While with no way out loops for good");
            Same(At(s, 2, false).Grade, FlowStress.Grade.Good, "While that never starts");

            // the same inside a macro that's one endless loop anyway
            s = FlowStress.Run(M("loop forever; press A; while image \"Boss\"; press E; wait 100ms; end; wait 200ms; end").ToArray(), O());
            c = At(s, 3, true);
            Ok(c.Grade == FlowStress.Grade.Bad && c.StuckAt == 2, "While inside an endless loop: " + c.Result);
            Same(At(s, 3, false).Grade, FlowStress.Grade.Good, "the endless loop itself is fine");
            s = FlowStress.Run(M("loop forever; press A; until image \"Boss\" limit 5s; press E; wait 100ms; end; wait 200ms; end").ToArray(), O());
            Ok(s.Cases.All(x => x.Grade == FlowStress.Grade.Good), "Until with a limit gets through");
            // a loop you leave with Break
            s = FlowStress.Run(M("loop forever; press A; wait 100ms; if image \"Done\"; break; end; end; press Z").ToArray(), O());
            c = At(s, 4, false);
            Ok(c.Grade == FlowStress.Grade.Bad && c.StuckAt == 0, "a loop that only a picture ends: " + c.Result);

            s = FlowStress.Run(M("try; waitimage \"A\" appears limit 2s; iffails; press R; end; wait 1s").ToArray(), O());
            Ok(At(s, 2, false).Result.StartsWith("Its Try catches it"), "Try catches it: " + At(s, 2, false).Result);
            s = FlowStress.Run(M("if image \"Kicked\"; stop; end; press A; wait 1s").ToArray(), O());
            Same(At(s, 1, true).Grade, FlowStress.Grade.Note, "a check that stops the macro");
            s = FlowStress.Run(M("press A; wait 1s; set x = 2").ToArray(), O());
            Same(s.Cases.Count, 0, "nothing can go wrong");
            s = FlowStress.Run(new MacroStep[0], O());
            Same(s.Cases.Count, 0, "an empty macro");
            // many checks: it stops looking in time
            var big = M(string.Join("\n", Enumerable.Range(0, 60).Select(k => "while image \"P" + k + "\"\npress A\nend")));
            s = FlowStress.Run(big.ToArray(), O());
            Ok(s.TookMs < 4000 && s.Skipped > 0, "a big macro takes " + s.TookMs + " ms");
        }

        static List<FlowTip> Tips(List<MacroStep> st, FlowSim.Options o = null)
        {
            o = o ?? O();
            return FlowTune.Find(st, FlowForecast.Run(st.ToArray(), o), o, Logic.Check(st, null), null, 1f, "Shared");
        }

        static string Txt(List<MacroStep> st) { return MacroScript.ToText(st).Replace("\r", "").Trim().Replace("\n", "; ").Replace("  ", ""); }

        static void Tune()
        {
            var st = M("wait 500ms; wait 300ms; press A");
            var t = Tips(st).First(x => x.Fix == "Merge");
            t.Apply(st);
            Same(Txt(st), Txt(M("wait 800ms; press A")), "merged waits");
            st = M("wait 100-200ms; wait 300ms; wait 50ms; press A");
            FlowTune.FixAll(st, l => FlowTune.Quick(l, Logic.Check(l, null)));
            Same(Txt(st), Txt(M("wait 450-550ms; press A")), "three waits, one random");
            Ok(!Tips(M("whenever hp < 3; press H; end; wait 500ms; wait 300ms")).Any(x => x.Fix == "Merge"), "no merging when a Whenever looks between steps");
            st = M("press A; wait 500ms; wait 300ms; press B; repeat 3 from 3");
            Ok(!Tips(st).Any(x => x.Fix == "Merge"), "no merging into a wait something jumps to");
            st = M("waitimage \"A\" appears+click; press B");
            t = Tips(st).First(x => x.Fix.StartsWith("Limit"));
            Ok(!t.Safe, "a limit isn't for Fix all");
            t.Apply(st);
            Same(st[0].Ms, 60000, "the limit it sets");
            Same(FlowLab.LimitFor(40000), 180000, "a limit after a slow real wait");
            st = M("press A; wait 100ms; click left at 10,10; press A; wait 100ms; click left at 10,10; press A; wait 100ms; click left at 10,10; press Z");
            t = Tips(st).First(x => x.Fix == "Loop it");
            t.Apply(st);
            Ok(st[0].Kind == StepKind.Block && Logic.BT(st[0]) == BlockType.Loop && st[0].Count == 3, "a repeat becomes a loop: " + Txt(st));
            // the same steps in two places become an Action, and the macro still does the same
            string piece = "click left at 10,10; wait 200ms; press E; wait 300ms; click left at 50,60; ";
            st = M(piece + "press Q; wait 1000ms; if image \"X\"; " + piece + "end; press R; wait 70ms");
            var was = st.Select(s => s.Clone()).ToArray();
            t = Tips(st).FirstOrDefault(x => x.Fix == "Make Action");
            Ok(t != null, "finds the same steps in two places");
            if (t != null)
            {
                t.Apply(st);
                Ok(!Logic.Build(st).Problems.Any(p => p.Error), "the Action's blocks are whole");
                Ok(st.Count < was.Length, "it got shorter: " + was.Length + " to " + st.Count);
                Same(Did(st.ToArray(), 100), Did(was, 100), "it still does the same (check true)");
                Same(Did(st.ToArray(), 0), Did(was, 0), "it still does the same (check false)");
            }
            st = M("wait 3000ms; waitimage \"A\" appears limit 5s; press B");
            Ok(Tips(st).Any(x => x.Fix == "Turn off" && x.Step == 0), "a wait before a wait for a picture");
            Ok(Tips(M("loop forever; set x++; end; type \"{x}\"")).Any(x => x.Safe && x.Fix == "Add a 100 ms wait"), "a loop with no wait");
            Same(Tips(M("press A; wait 100ms; press B; wait 90ms; press C; wait 80ms")).Count(x => x.Apply != null), 0, "nothing to fix in a fine macro");
        }

        /// <summary>What a macro does in two rounds, as text (the steps it runs that aren't blocks).</summary>
        static string Did(MacroStep[] st, int pct)
        {
            var o = O();
            for (int i = 0; i < st.Length; i++) if (FlowSim.ByChance(st[i])) o.Set[i] = pct;
            var sim = new FlowSim(st, o, 1, true);
            while (sim.Rounds < 2 && sim.Next()) { }
            return string.Join(",", sim.Tape.Moves.Where(m => m.Round < 2 && !Logic.IsLogic(st[m.Step].Kind)).Select(m => Settings.StepsText(new List<MacroStep> { st[m.Step] })));
        }

        static void Forecast()
        {
            // a macro that stops halfway in half of its rounds: a 2 second wait is still 2 seconds a round
            var st = M("wait 2000ms; if chance 50; stop; end; press A");
            var f = FlowForecast.Run(st.ToArray(), O());
            Ok(Math.Abs(f.Stats.Ms[0] / f.Stats.Rounds - 2000) < 5, "time a round when rounds end halfway: " + f.Stats.Ms[0] / f.Stats.Rounds);
            Ok(f.Stats.Runs[0] == f.Stats.Rounds, "runs a round when rounds end halfway");
            f = FlowForecast.Run(M("loop 3; press A; wait 100ms; end; wait 700ms").ToArray(), O());
            Ok(Math.Abs(f.AvgMs - 1120) < 40 && f.Stats.Runs[1] == 3 * f.Stats.Rounds, "a simple loop: " + f.AvgMs);
        }

        static void Goals()
        {
            string n, e; double v;
            foreach (var t in new[] { "gold 10000=gold 10000", "gold >= 10,000=gold 10000", "gold = 2.5k=gold 2500", "500 rounds=rounds 500", "Clicks 1.000=clicks 1000", "hp 0=hp 0", "ouro 1 000 000=ouro 1000000", "x 2,5=x 2.5" })
            {
                int cut = t.LastIndexOf('=');
                bool ok = FlowGoal.TryParse(t.Substring(0, cut), out n, out v, out e);
                Same(ok ? n + " " + v.ToString(System.Globalization.CultureInfo.InvariantCulture) : e, t.Substring(cut + 1), "goal \"" + t.Substring(0, cut) + "\"");
            }
            foreach (var t in new[] { "", "gold", "10000", "gold lots" }) Ok(!FlowGoal.TryParse(t, out n, out v, out e), "goal \"" + t + "\" should be refused");
            Func<string, string, double, FlowGoal> go = (m, name, to) => FlowGoal.Run(M(m).ToArray(), O(), name, to);
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) <= b * 0.06 + 50;
            var g = go("set gold += 10; wait 1000ms", "gold", 100);
            Ok(near(g.Ms, 9000), "100 gold at 10 a second: " + g.Ms);
            g = go("set gold += 10; wait 1000ms", "gold", 1e10);
            Ok(near(g.Ms, 1e12), "a goal far away is worked out from the speed: " + g.Ms);
            g = go("wait 2000ms", "rounds", 30);
            Ok(near(g.Ms, 60000), "30 rounds: " + g.Ms);
            g = go("click left; wait 960ms", "clicks", 1000);
            Ok(near(g.Ms, 1000000), "1000 clicks: " + g.Ms);
            g = go("set items++; if items >= 20; set items = 0; end; wait 100ms", "items", 50);
            Ok(g.Ms < 0 && g.Best == 20, "a number that starts over never gets there (best " + g.Best + ")");
            g = go("set gold += 1; wait 1000ms; if round >= 5; stop; end", "gold", 100);
            Ok(g.Ms < 0 && g.Never == "the macro ends first", "the macro ends first: " + g.Never);
            g = go("press A; wait 1s", "gold", 100);
            Ok(g.Ms < 0 && g.Never.StartsWith("it doesn't"), "nothing changes it: " + g.Never);
            g = FlowGoal.Run(M("set hp -= 1; wait 500ms").ToArray(), O("hp=100"), "hp", 0);
            Ok(near(g.Ms, 50000), "going down from 100 to 0: " + g.Ms);
            g = go("random; option 50; set gold += 10; option 50; wait 1ms; end; wait 1000ms", "gold", 1e6);
            Ok(g.Ms > 1.7e8 && g.Ms < 2.3e8, "half the time: " + g.Ms);
            g = FlowGoal.Run(new MacroStep[0], O(), "gold", 5);
            Ok(g.Ms < 0, "an empty macro");
            Same(FlowLab.Long(3600000 * 2.5), "2 h 30 min", "a time in hours");
            Same(FlowLab.Long(3600000.0 * 76), "3 days 4 h", "a time in days");
        }

        static string Marks(string a, string b)
        {
            var d = FlowDiff.Of(M(a), M(b));
            return string.Join(" ", d.Marks.OrderBy(k => k.Key).Select(k => k.Value.Kind.ToString().Substring(0, 1) + (k.Key + 1) + (k.Value.Was >= 0 ? "<" + (k.Value.Was + 1) : ""))) + "|" + string.Join(",", d.Gone.Select(i => i + 1));
        }

        static void Compare()
        {
            string a = "press A; wait 500ms; press B; wait 100ms; press C";
            Same(Marks(a, a), "|", "the same macro");
            Same(Marks(a, "press A; wait 700ms; press B; wait 100ms; press C"), "C2<2|", "one step edited");
            Same(Marks(a, "press A; wait 500ms; press X; press B; wait 100ms; press C"), "N3|", "one step added");
            Same(Marks(a, "press A; wait 500ms; press B; press C"), "|4", "one step gone");
            Same(Marks(a, "wait 500ms; press B; wait 100ms; press C; press A"), "M5<1|", "one step moved");
            Same(Marks("press A; press B; repeat 3 from 2", "press Z; press A; press B; repeat 3 from 3"), "N1|", "a jump that followed its step isn't a change");
            Same(Marks("press A; press B; repeat 3 from 2", "press A; press B; repeat 3 from 1"), "C3<3|", "a jump to another step is one");
            Same(Marks("press A; press B", "loop 5; press A; press B; end"), "N1|", "a block around them");
            Same(Marks("loop 5; press A; end; press B", "loop 9; press A; end; press B"), "C1<1|", "a block's setting");
            Same(Marks("press A", "press B; wait 5ms"), "C1<1 N2|", "edited and added");
            Ok(Marks("press A; press B; press C", "press C; press B; press A").EndsWith("|"), "turned around: nothing is new or gone");
            // random edits: every step is accounted for once
            var r = new Random(5);
            string[] bits = { "press A", "press B", "wait 100ms", "wait 200ms", "click left at 5,5", "set x++" };
            for (int k = 0; k < 300; k++)
            {
                Func<string> make = () => string.Join("; ", Enumerable.Range(0, r.Next(1, 14)).Select(x => bits[r.Next(bits.Length)]));
                var x1 = M(make()); var x2 = M(make());
                var d = FlowDiff.Of(x1, x2);
                Ok(d.Where.Count + d.Gone.Count == x1.Count && d.Where.Values.Distinct().Count() == d.Where.Count
                   && d.Where.Count + d.Marks.Count(m => m.Value.Kind == FlowDiff.Kind.New) == x2.Count, "random edit " + k);
            }
        }
    }
}
