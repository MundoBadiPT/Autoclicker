using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AC
{
    // Runs logic blocks (see Logic.cs): If / Else if / Else, loops, Break and friends, Wait until, Random, Choose, Try,
    // Actions with Call, and Watchers (Whenever). Also the run's live view: what each block decided, for the list and the
    // Variables window.
    static partial class ClickEngine
    {
        /// <summary>A block the run is inside: a loop with its lap, a Try, or an Action / Watcher with where to go back to.</summary>
        class BFrame
        {
            public int Op;              // the block's opener
            public BlockType Type;
            public int Lap = 1, Total;  // loops (Total 0 = forever)
            public double Var, To, Step = 1;   // Loop counting with a variable
            public string VarName;
            public long StartMs;        // While / Until time limit
            public int Return = -1;     // Action / Whenever: where the run carries on after it
            public Nav Nav;             // Action: a way or the Lost steps of this trip (see ClickEngine.Places.cs)
            public int Mark;            // When idle: ClickEngine.userInputs when its steps started
        }

        [ThreadStatic] static List<BFrame> curBlocks;          // the blocks of the macro playing now (for "lap")
        [ThreadStatic] static Dictionary<string, Cond> condCache;
        [ThreadStatic] static bool stepFailed;                 // the last step gave up (a time limit passed): Try catches it
        [ThreadStatic] static Point foundAt;                  // where the last picture was found (found_x, found_y)
        [ThreadStatic] static Dictionary<int, long> watchTick; // Whenever: when each one last checked
        [ThreadStatic] static Dictionary<MacroStep, int> idleDone; // When idle: when each one last finished its steps (TickCount)

        // ---- live view (main macro only)
        static readonly object liveLock = new object();
        static Dictionary<int, string> liveChips = new Dictionary<int, string>();   // block opener / branch -> "TRUE", "lap 3 of 5"
        static Dictionary<int, int> liveTaken = new Dictionary<int, int>();         // block opener -> the marker it went into (-1 none)
        static readonly List<string> decisions = new List<string>();                // newest first
        static int liveVersion;

        /// <summary>Changes every time a block decides something (the UI repaints its rows then).</summary>
        public static int LiveVersion { get { return Volatile.Read(ref liveVersion); } }

        /// <summary>What each block decided this run: chips by step index, and which branch it took.</summary>
        public static void LiveState(out Dictionary<int, string> chips, out Dictionary<int, int> taken)
        {
            lock (liveLock) { chips = new Dictionary<int, string>(liveChips); taken = new Dictionary<int, int>(liveTaken); }
        }

        /// <summary>The last decisions the blocks made, newest first ("Step 3, If: hp is below 30, true").</summary>
        public static string[] Decisions { get { lock (liveLock) return decisions.ToArray(); } }

        /// <summary>Every variable of the run with its value (empty when none was set yet).</summary>
        public static Dictionary<string, double> VarsNow
        {
            get
            {
                lock (liveLock) return new Dictionary<string, double>(varsShared, StringComparer.OrdinalIgnoreCase);
            }
        }
        static Dictionary<string, double> varsShared = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        static void ResetLive()
        {
            lock (liveLock) { liveChips.Clear(); liveTaken.Clear(); decisions.Clear(); varsShared.Clear(); hopCounts.Clear(); hopTrail.Clear(); hopPrev = -1; tape = new FlowTape(); }
            Interlocked.Increment(ref liveVersion);
            Interlocked.Increment(ref hopVersion);
        }

        // ---- Circuit tab: which way the run went (graph wire counters and the glowing trail)

        /// <summary>One move of the run from a step to the next one it played (From -1: the run started).</summary>
        public struct FlowHop { public int From, To, At; }
        static readonly Dictionary<long, int> hopCounts = new Dictionary<long, int>();   // (from << 32 | to) -> times
        static readonly List<FlowHop> hopTrail = new List<FlowHop>();                     // the newest last
        static int hopPrev = -1, hopVersion;

        /// <summary>Changes every time the run moves on to another step.</summary>
        public static int HopVersion { get { return Volatile.Read(ref hopVersion); } }

        public static long HopKey(int from, int to) { return ((long)from << 32) | (uint)to; }

        /// <summary>How often the run went from each step to each next one, and its last moves (oldest first).</summary>
        public static void Hops(out Dictionary<long, int> counts, out FlowHop[] trail)
        {
            lock (liveLock) { counts = new Dictionary<long, int>(hopCounts); trail = hopTrail.ToArray(); }
        }

        /// <summary>Forgets the counts (the graph's "Clear counters").</summary>
        public static void ClearHops()
        {
            lock (liveLock) { hopCounts.Clear(); hopTrail.Clear(); }
            Interlocked.Increment(ref hopVersion);
        }

        /// <summary>The run written down move by move, for the Circuit tab's timeline. A new run gets a new one.</summary>
        static FlowTape tape = new FlowTape();
        /// <summary>The last run's tape. Only read it once the run is over (the run writes in it).</summary>
        public static FlowTape LastTape { get { return tape; } }

        /// <summary>Takes small pictures of the screen next to the run (its own thread: the run never waits for them).</summary>
        static void StartFilm()
        {
            int id = myRun;
            IntPtr game = bgHwnd;
            var film = new FlowFilm(System.Windows.Forms.SystemInformation.VirtualScreen, System.Windows.Forms.Screen.AllScreens.Length);
            tape.Film = film;
            var t = new Thread(delegate ()
            {
                try { film.Record(() => running && Volatile.Read(ref liveRun) == id, () => paused || awayNow, () => runSw.Elapsed.TotalMilliseconds, game); }
                catch (Exception ex) { Log.Error(ex, "pictures of the run"); }
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Name = "film";
            t.Start();
        }

        /// <summary>Pause points: steps of the macro you started where the run goes step by step. Null: none.</summary>
        static volatile HashSet<int> pausePoints;
        /// <summary>Sets the pause points (a new set each time: the run may be reading the old one).</summary>
        public static void SetPausePoints(IEnumerable<int> steps)
        {
            var set = steps == null ? null : new HashSet<int>(steps);
            pausePoints = set != null && set.Count > 0 ? set : null;
        }

        /// <summary>The macro you started moved on to step i (its own steps only, not ones played by Run macro).</summary>
        static void Hop(int i, MacroStep[] steps, Shape sh)
        {
            if (!Mine || Logic.Passes(steps, sh, i)) return;
            lock (liveLock)
            {
                long k = HopKey(hopPrev, i);
                int c;
                hopCounts.TryGetValue(k, out c);
                hopCounts[k] = c + 1;
                hopTrail.Add(new FlowHop { From = hopPrev, To = i, At = Environment.TickCount });
                if (hopTrail.Count > 32) hopTrail.RemoveAt(0);
                hopPrev = i;
                tape.Add(i, runSw.Elapsed.TotalMilliseconds, (int)Math.Min(int.MaxValue, Rounds));
            }
            Interlocked.Increment(ref hopVersion);
        }

        [ThreadStatic] static bool liveTop;   // the step running belongs to the macro you started (not one played by Run macro)

        static void Chip(int i, string text, int taken = -2)
        {
            if (!liveTop || !Mine) return;
            lock (liveLock)
            {
                if (text != null) liveChips[i] = text; else liveChips.Remove(i);
                tape.Note(i, text);
                if (taken != -2) liveTaken[i] = taken;
            }
            Interlocked.Increment(ref liveVersion);
        }

        static void Decide(int i, string what)
        {
            stepNote = what;
            if (!liveTop || !Mine) return;
            lock (liveLock)
            {
                decisions.Insert(0, "Round " + (Rounds + 1) + ", step " + (i + 1) + ": " + what);
                if (decisions.Count > 40) decisions.RemoveAt(decisions.Count - 1);
            }
            Interlocked.Increment(ref liveVersion);
        }

        static void ShareVars()
        {
            if (!Mine || vars == null) return;
            lock (liveLock) varsShared = new Dictionary<string, double>(vars, StringComparer.OrdinalIgnoreCase);
        }

        // ---- built-in values
        static double BuiltIn(string name, out bool known)
        {
            known = true;
            switch (name.ToLowerInvariant())
            {
                case "lap":
                    if (curBlocks != null)
                        for (int k = curBlocks.Count - 1; k >= 0; k--)
                            if (Logic.IsLoop(curBlocks[k].Type)) return curBlocks[k].Lap;
                    return 0;
                case "seconds": return Math.Floor(runSw.ElapsedMilliseconds / 1000.0);
                case "minutes": return Math.Floor(runSw.ElapsedMilliseconds / 60000.0);
                case "hour": return DateTime.Now.Hour;
                case "minute": return DateTime.Now.Minute;
                case "mouse_x": { Point p; return GetCursorPos(out p) ? p.X : 0; }
                case "mouse_y": { Point p; return GetCursorPos(out p) ? p.Y : 0; }
                case "found_x": return foundAt.X;
                case "found_y": return foundAt.Y;
                case "random": return (wrng ?? new Random()).Next(100);
                case "yes": case "true": return 1;
                case "no": case "false": return 0;
            }
            known = false;
            return 0;
        }

        // ---- conditions
        class Env : ICondEnv
        {
            public ClickJob Job;
            public bool Image(string name, out Point at)
            {
                at = Point.Empty;
                Template t;
                if (stepFinder == null || Job.StepImages == null || !Job.StepImages.TryGetValue(name ?? "", out t)) return false;
                Template which;
                bool ok;
                try { ok = stepFinder.Find(new[] { t }, Job.StepArea, Job.MatchLevel, Exclude, out at, out which); }
                catch { ok = false; }
                if (ok) foundAt = at;
                return ok;
            }
            public int Pixel(int x, int y) { return SpotColor(x, y); }
            public bool AtPlace(string name) { return ClickEngine.AtPlace(name); }
            public string ReadText(Rectangle area) { return Ocr.ReadScreen(FollowArea(area)); }
            public bool WindowOpen(string name) { return !string.IsNullOrWhiteSpace(name) && WinFind.Find(name.Trim()) != IntPtr.Zero; }
            public bool WindowFront(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) return false;
                IntPtr h = WinFind.Find(name.Trim());
                if (h == IntPtr.Zero) return false;
                IntPtr fg = GetForegroundWindow();
                return fg != IntPtr.Zero && GetAncestor(fg, 2) == GetAncestor(h, 2);
            }
            public double Var(string name) { return GetVar(name); }
            public long Round { get { return Rounds + 1; } }
            public Random Rng { get { return wrng ?? (wrng = new Random()); } }
        }

        [ThreadStatic] static Env env;

        /// <summary>Checks a condition once, right now, on this thread (the condition editor's Test button).
        /// Variables start at the given values. Returns null and a reason when it can't be read.</summary>
        public static bool? TestNow(string text, Dictionary<string, Template> images, int level, IDictionary<string, double> start, out string error, MacroStep[] steps = null)
        {
            Cond c;
            if (!Logic.TryParseCond(text, out c, out error)) return null;
            var oldVars = vars; var oldFinder = stepFinder; var oldEnv = env; var oldSteps = placeSteps; var oldMaps = maps;
            placeSteps = steps; maps = null;
            vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (start != null) foreach (var kv in start) vars[kv.Key] = kv.Value;
            bool pics = Logic.Pictures(c).Any() || (steps != null && steps.Any(s => Places.IsPlace(s) && s.UsesPictures) && Logic.CondPlaces(text).Any());
            try
            {
                if (pics) stepFinder = new ImageFinder();
                var e = new Env { Job = new ClickJob { StepImages = images, StepArea = System.Windows.Forms.SystemInformation.VirtualScreen, MatchLevel = level } };
                env = e;
                return Logic.Eval(c, e);
            }
            catch (Exception ex) { error = ex.Message; return null; }
            finally
            {
                if (pics && stepFinder != null) stepFinder.Dispose();
                stepFinder = oldFinder; vars = oldVars; env = oldEnv; placeSteps = oldSteps; maps = oldMaps;
            }
        }

        static Cond CondOf(string text)
        {
            if (condCache == null) condCache = new Dictionary<string, Cond>();
            Cond c;
            if (condCache.TryGetValue(text ?? "", out c)) return c;
            string err;
            if (!Logic.TryParseCond(text, out c, out err)) c = null;
            condCache[text ?? ""] = c;
            return c;
        }

        static bool Test(string text, ClickJob job)
        {
            var c = CondOf(text);
            if (c == null) return false;
            if (env == null || env.Job != job) env = new Env { Job = job };
            return Logic.Eval(c, env);
        }

        static string Short(string s) { return s.Length > 60 ? s.Substring(0, 57) + "..." : s; }

        // ---- shapes, cached per macro
        [ThreadStatic] static Dictionary<MacroStep[], Shape> shapes;
        static Shape ShapeOf(MacroStep[] steps)
        {
            if (shapes == null) shapes = new Dictionary<MacroStep[], Shape>();
            Shape sh;
            if (!shapes.TryGetValue(steps, out sh)) shapes[steps] = sh = Logic.Build(steps);
            return sh;
        }

        static int FindFrame(List<BFrame> bs, int op)
        {
            for (int k = bs.Count - 1; k >= 0; k--) if (bs[k].Op == op) return k;
            return -1;
        }

        static void CutFrom(List<BFrame> bs, int k) { if (k >= 0 && k < bs.Count) bs.RemoveRange(k, bs.Count - k); }

        /// <summary>The run moved to <paramref name="to"/> by an old jump: leave the blocks it isn't inside any more.</summary>
        static void Prune(List<BFrame> bs, Shape sh, int to)
        {
            while (bs.Count > 0)
            {
                var f = bs[bs.Count - 1];
                int e = f.Op < sh.N ? sh.End[f.Op] : -1;
                if (to > f.Op && to <= e) break;
                bs.RemoveAt(bs.Count - 1);
            }
        }

        const int LogicStop = -2, LogicRestart = -3;

        /// <summary>Runs one logic step. Gives the next step, or LogicStop / LogicRestart.</summary>
        static int RunLogic(MacroStep[] steps, Shape sh, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            int n = steps.Length;
            switch (s.Kind)
            {
                case StepKind.Block: return RunOpener(steps, sh, i, bs, job, rel, press);
                case StepKind.Branch:
                {
                    // the section before it is done: leave the block
                    int o = sh.Open[i];
                    if (o < 0) return i + 1;
                    int k = FindFrame(bs, o);
                    if (k >= 0) CutFrom(bs, k);
                    return Math.Min(n, sh.End[o] + 1);
                }
                case StepKind.End: return RunEnd(steps, sh, i, bs, job);
                case StepKind.Jump:
                {
                    var jt = Logic.JT(s);
                    if (jt == JumpType.Stop) { Decide(i, "Stop: the macro ends here"); return LogicStop; }
                    if (jt == JumpType.Restart) { Decide(i, "Restart: back to the top"); bs.Clear(); return LogicRestart; }
                    for (int k = bs.Count - 1; k >= 0; k--)
                    {
                        var f = bs[k];
                        if ((jt == JumpType.Break || jt == JumpType.Next) && Logic.IsLoop(f.Type))
                        {
                            if (jt == JumpType.Break)
                            {
                                CutFrom(bs, k);
                                Decide(i, "Break: left the loop at step " + (f.Op + 1) + " on lap " + f.Lap);
                                Chip(f.Op, "left on lap " + f.Lap);
                                return Math.Min(n, sh.End[f.Op] + 1);
                            }
                            CutFrom(bs, k + 1);
                            stepNote = "next lap of the loop at step " + (f.Op + 1);
                            return Math.Min(n, sh.End[f.Op]);   // its End starts the next lap
                        }
                        if (jt == JumpType.Return && (f.Type == BlockType.Action || f.Type == BlockType.Whenever))
                        {
                            CutFrom(bs, k);
                            NavBack(f, false);
                            stepNote = "back to step " + (f.Return + 1);
                            return f.Return;
                        }
                    }
                    stepNote = Logic.Title(s) + " isn't inside a " + (jt == JumpType.Return ? "Action" : "loop") + ", carried on";
                    return i + 1;
                }
                case StepKind.Call:
                {
                    if (Places.IsGo(s)) return RunGo(steps, i, bs, job, rel, press);
                    if (Places.IsHere(s)) return RunHere(steps, sh, i, bs, job, rel, press);
                    if (Places.IsMap(s)) return RunMap(steps, i, bs, job, rel, press);
                    if (Places.IsTest(s)) return RunTest(steps, i, bs, job, rel, press);
                    string name = (s.Text ?? "").Trim();
                    int at = -1;
                    for (int k = 0; k < n && at < 0; k++)
                        if (sh.IsOpener(k) && Logic.BT(steps[k]) == BlockType.Action && !Places.IsAny(steps[k]) && string.Equals((steps[k].Text ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase)) at = k;
                    if (at < 0) { stepNote = "there's no Action called \"" + name + "\""; return i + 1; }
                    if (bs.Count(f => f.Return >= 0) >= 30) { stepNote = "too many Calls inside each other, skipped"; return i + 1; }
                    bs.Add(new BFrame { Op = at, Type = BlockType.Action, Return = i + 1 });
                    stepNote = "running the Action \"" + name + "\"";
                    return at + 1;
                }
            }
            return i + 1;
        }

        static int RunOpener(MacroStep[] steps, Shape sh, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            int n = steps.Length, e = sh.End[i];
            int after = Math.Min(n, e + 1);
            var brs = sh.Br[i];
            var t = Logic.BT(s);
            switch (t)
            {
                case BlockType.If:
                {
                    if (!s.Off && Test(s.Text, job)) { Decide(i, "If " + Short(Logic.RowText(s)) + ": true"); Chip(i, "TRUE", i); return i + 1; }
                    foreach (int b in brs)
                    {
                        var m = steps[b];
                        if (m.Off) continue;
                        if (Logic.RT(m) == BranchType.Else) { Decide(i, "If: nothing was true, ran Else"); Chip(i, "FALSE", b); return b + 1; }
                        if (Logic.RT(m) == BranchType.ElseIf && Test(m.Text, job)) { Decide(b, "Else if " + Short(Logic.RowText(m)) + ": true"); Chip(i, "FALSE", b); return b + 1; }
                    }
                    Decide(i, "If " + Short(Logic.RowText(s)) + ": false, skipped");
                    Chip(i, "FALSE", -1);
                    return after;
                }
                case BlockType.Loop:
                {
                    var f = new BFrame { Op = i, Type = t };
                    if (s.X == 2)
                    {
                        f.VarName = Vars.IsName(s.Text ?? "") ? s.Text : "i";
                        f.Var = s.Y; f.To = s.X2; f.Step = s.X2 >= s.Y ? 1 : -1;
                        f.Total = (int)Math.Abs(s.X2 - s.Y) + 1;
                        SetVarValue(f.VarName, f.Var);
                        ShareVars();
                    }
                    else f.Total = Math.Max(0, s.Count);
                    int k = FindFrame(bs, i);
                    if (k >= 0) CutFrom(bs, k);   // came back in from the top (an old jump): start over
                    bs.Add(f);
                    Chip(i, LapText(f));
                    stepNote = "lap 1" + (f.Total > 0 ? " of " + f.Total : "");
                    return i + 1;
                }
                case BlockType.While:
                case BlockType.Until:
                {
                    bool c = Test(s.Text, job);
                    bool go = t == BlockType.While ? c : !c;
                    int k = FindFrame(bs, i);
                    if (k >= 0) CutFrom(bs, k);
                    if (!go) { Decide(i, Logic.BlockNames[(int)t] + " " + Short(Logic.RowText(s)) + ": " + (c ? "already true" : "false") + ", skipped"); Chip(i, "skipped"); return after; }
                    var f = new BFrame { Op = i, Type = t, StartMs = runSw.ElapsedMilliseconds };
                    bs.Add(f);
                    Chip(i, "lap 1");
                    stepNote = "lap 1";
                    return i + 1;
                }
                case BlockType.WaitUntil:
                {
                    var sw = Stopwatch.StartNew();
                    int timedOut = brs.FirstOrDefault(b => Logic.RT(steps[b]) == BranchType.TimedOut && !steps[b].Off);
                    Chip(i, "waiting");
                    while (running && !TimeUp() && !IdleCut())
                    {
                        if (PauseGate(rel, press)) sw.Restart();
                        if (!running) break;
                        if (Test(s.Text, job))
                        {
                            Decide(i, "Wait until " + Short(Logic.RowText(s)) + ": happened after " + Logic.TimeText((int)sw.ElapsedMilliseconds));
                            Chip(i, "done", i);
                            return i + 1;
                        }
                        if (s.Ms > 0 && sw.ElapsedMilliseconds >= s.Ms) break;
                        SleepI(50, rel, press);
                    }
                    if (!running) return after;
                    if (IdleCut()) return i;   // you came back: the When idle around it starts over
                    Decide(i, "Wait until " + Short(Logic.RowText(s)) + ": timed out");
                    Chip(i, "timed out", timedOut > 0 ? timedOut : -1);
                    if (timedOut > 0) return timedOut + 1;
                    stepFailed = true;
                    return after;
                }
                case BlockType.Random:
                {
                    var opts = brs.Where(b => Logic.RT(steps[b]) == BranchType.Option && !steps[b].Off).ToList();
                    int total = opts.Sum(b => Math.Max(0, steps[b].Count));
                    if (opts.Count == 0 || total <= 0) { stepNote = "no options to pick from"; return after; }
                    int r = (wrng ?? (wrng = new Random())).Next(total), pick = opts[opts.Count - 1];
                    foreach (int b in opts) { r -= Math.Max(0, steps[b].Count); if (r < 0) { pick = b; break; } }
                    Decide(i, "Random: picked option " + (opts.IndexOf(pick) + 1) + " of " + opts.Count);
                    Chip(i, "option " + (opts.IndexOf(pick) + 1), pick);
                    return pick + 1;
                }
                case BlockType.Choose: return RunChoose(steps, sh, i, job, rel, press);
                case BlockType.Try:
                {
                    int k = FindFrame(bs, i);
                    if (k >= 0) CutFrom(bs, k);
                    bs.Add(new BFrame { Op = i, Type = t });
                    Chip(i, "trying");
                    return i + 1;
                }
                case BlockType.Action:
                case BlockType.Whenever:
                    return after;   // runs only when called (Action) or when its check is true (Whenever)
                case BlockType.Idle: return RunIdle(steps, sh, i, bs, rel, press);
            }
            return i + 1;
        }

        /// <summary>
        /// When idle: waits until you've left the mouse and keyboard alone for its time, then runs the steps inside.
        /// The wait counts from your last touch, or from when its steps last finished (so it doesn't run back to back).
        /// If you touch them while the steps run, MacroLoop brings the run back here (IdleRestart).
        /// </summary>
        static int RunIdle(MacroStep[] steps, Shape sh, int i, List<BFrame> bs, Action rel, Action press)
        {
            var s = steps[i];
            int need = Logic.IdleMs(s);
            int k = FindFrame(bs, i);
            if (k >= 0) CutFrom(bs, k);
            if (idleDone == null) idleDone = new Dictionary<MacroStep, int>();
            if (debugOn)
            {
                // step by step: you're at the PC pressing Next, so it runs its steps right away
                bs.Add(new BFrame { Op = i, Type = BlockType.Idle, Mark = Volatile.Read(ref userInputs) });
                Decide(i, "When idle: step by step doesn't wait for you to be away, ran its steps");
                Chip(i, "running");
                return i + 1;
            }
            int shown = -1;
            while (running && !TimeUp())
            {
                PauseGate(rel, press);
                if (!running) break;
                if (IdleCut()) return i;   // inside another When idle, and you came back: that one starts over
                int now = Environment.TickCount, done;
                int away = AwayMs;
                if (idleDone.TryGetValue(s, out done) && now - done < away) away = now - done;
                if (away >= need)
                {
                    int mark = Volatile.Read(ref userInputs);
                    bs.Add(new BFrame { Op = i, Type = BlockType.Idle, Mark = mark, StartMs = runSw.ElapsedMilliseconds });
                    if (!idleOn) { idleOn = true; idleMark = mark; }
                    Decide(i, "When idle: no mouse or keyboard for " + Logic.TimeText(away) + ", running its steps");
                    Chip(i, "running");
                    return i + 1;
                }
                int left = (need - away + 999) / 1000;
                if (left != shown)
                {
                    shown = left;
                    Chip(i, "runs in " + Logic.TimeText(left * 1000));
                    stepNote = "waiting until you're away for " + Logic.TimeText(need);
                }
                Thread.Sleep(50);
            }
            return Math.Min(steps.Length, sh.End[i] + 1);
        }

        static int RunChoose(MacroStep[] steps, Shape sh, int i, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            int n = steps.Length, after = Math.Min(n, sh.End[i] + 1);
            var cases = sh.Br[i].Where(b => !steps[b].Off).ToList();
            int other = cases.FirstOrDefault(b => Logic.RT(steps[b]) == BranchType.Else);
            if (s.X == 1)
            {
                // the first of the cases' pictures to show up
                var names = cases.Where(b => Logic.RT(steps[b]) == BranchType.Case && !string.IsNullOrEmpty(steps[b].Text)).ToList();
                var list = new List<Template>();
                Template tp;
                foreach (int b in names)
                    if (job.StepImages != null && job.StepImages.TryGetValue(steps[b].Text, out tp) && !list.Contains(tp)) list.Add(tp);
                var sw = Stopwatch.StartNew();
                Chip(i, "looking");
                while (running && !TimeUp() && !IdleCut() && list.Count > 0 && stepFinder != null)
                {
                    if (PauseGate(rel, press)) sw.Restart();
                    if (!running) break;
                    Point c; Template which = null; bool found;
                    try { found = stepFinder.Find(list, job.StepArea, job.MatchLevel, Exclude, out c, out which); }
                    catch { found = false; c = Point.Empty; }
                    if (found && which != null)
                    {
                        foundAt = c;
                        int hit = names.First(b => steps[b].Text == which.Name);
                        if (s.Vk == 1)
                        {
                            var p = Jitter(c);
                            EnsureActive(p);
                            GlideTo(p.X, p.Y);
                            Thread.Sleep(70);
                            PressN(0, job.Double, Math.Max(50, Vary(50)));
                            Thread.Sleep(40);
                        }
                        Interlocked.Increment(ref finds);
                        Decide(i, "Choose: saw \"" + which.Name + "\"" + (s.Vk == 1 ? ", clicked it" : ""));
                        Chip(i, which.Name, hit);
                        return hit + 1;
                    }
                    if (s.Ms > 0 && sw.ElapsedMilliseconds >= s.Ms) break;
                    SleepI(40, rel, press);
                }
                if (!running) return after;
                if (IdleCut()) return i;
                Decide(i, "Choose: none of its pictures showed up");
                Chip(i, "none", other > 0 ? other : -1);
                if (other > 0) return other + 1;
                stepFailed = true;
                return after;
            }
            // by value: the first Case whose value matches
            double v = 0;
            Func<Func<string, double>, double> f; string nm, err;
            if (Vars.TryParseSet("__choose = " + (s.Text ?? "0"), out nm, out f, out err)) v = f(GetVar);
            foreach (int b in cases)
            {
                var m = steps[b];
                if (Logic.RT(m) != BranchType.Case) continue;
                double cv = 0;
                if (!Vars.TryParseSet("__case = " + (m.Text ?? "0"), out nm, out f, out err)) continue;
                cv = f(GetVar);
                if (Math.Abs(cv - v) < 1e-9)
                {
                    Decide(i, "Choose: " + (s.Text ?? "").Trim() + " is " + Vars.Show(v) + ", case " + Vars.Show(cv));
                    Chip(i, Vars.Show(v), b);
                    return b + 1;
                }
            }
            Decide(i, "Choose: " + (s.Text ?? "").Trim() + " is " + Vars.Show(v) + ", no case matched" + (other > 0 ? ", ran Else" : ""));
            Chip(i, Vars.Show(v), other > 0 ? other : -1);
            return other > 0 ? other + 1 : after;
        }

        static string LapText(BFrame f) { return "lap " + f.Lap + (f.Total > 0 ? " of " + f.Total : ""); }

        static int RunEnd(MacroStep[] steps, Shape sh, int i, List<BFrame> bs, ClickJob job)
        {
            int o = sh.Open[i], n = steps.Length;
            if (o < 0) return i + 1;
            var t = Logic.BT(steps[o]);
            int k = FindFrame(bs, o);
            switch (t)
            {
                case BlockType.Loop:
                {
                    if (k < 0) return i + 1;
                    var f = bs[k];
                    CutFrom(bs, k + 1);
                    if (steps[o].X == 2)
                    {
                        f.Var = GetVar(f.VarName) + f.Step;   // the steps may have changed it
                        bool more = f.Step > 0 ? f.Var <= f.To : f.Var >= f.To;
                        if (more && running)
                        {
                            f.Lap++;
                            SetVarValue(f.VarName, f.Var);
                            ShareVars();
                            Chip(o, LapText(f));
                            stepNote = f.VarName + " is now " + Vars.Show(f.Var);
                            return o + 1;
                        }
                    }
                    else if (((f.Total = Math.Max(0, steps[o].Count)) <= 0 || f.Lap < f.Total) && running)   // read again: you can change it while it runs
                    {
                        f.Lap++;
                        Chip(o, LapText(f));
                        stepNote = LapText(f);
                        return o + 1;
                    }
                    CutFrom(bs, k);
                    if (Logic.IsGroup(steps[o])) { Decide(o, "Group " + Logic.GroupName(steps[o]) + ": done"); Chip(o, "done"); return i + 1; }
                    Decide(o, "Loop " + Logic.LoopText(steps[o]) + ": done after " + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    Chip(o, "done, " + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    return i + 1;
                }
                case BlockType.While:
                case BlockType.Until:
                {
                    if (k < 0) return i + 1;
                    var f = bs[k];
                    CutFrom(bs, k + 1);
                    var s = steps[o];
                    bool c = Test(s.Text, job);
                    bool again = t == BlockType.While ? c : !c;
                    if (again && s.Ms > 0 && runSw.ElapsedMilliseconds - f.StartMs >= s.Ms)
                    {
                        CutFrom(bs, k);
                        Decide(o, Logic.BlockNames[(int)t] + " " + Short(Logic.RowText(s)) + ": the time limit passed after " + f.Lap + " laps");
                        Chip(o, "time up, " + f.Lap + " laps");
                        return i + 1;
                    }
                    if (again && running)
                    {
                        f.Lap++;
                        Chip(o, "lap " + f.Lap);
                        stepNote = "lap " + f.Lap;
                        return o + 1;
                    }
                    CutFrom(bs, k);
                    Decide(o, Logic.BlockNames[(int)t] + " " + Short(Logic.RowText(s)) + ": done after " + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    Chip(o, "done, " + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    return i + 1;
                }
                case BlockType.Idle:
                {
                    if (k >= 0) CutFrom(bs, k);
                    if (idleDone == null) idleDone = new Dictionary<MacroStep, int>();
                    idleDone[steps[o]] = Environment.TickCount;
                    if (k >= 0) { Decide(o, "When idle: its steps finished"); Chip(o, "done"); }
                    return i + 1;
                }
                case BlockType.Action:
                case BlockType.Whenever:
                {
                    if (k < 0) return i + 1;
                    int back = bs[k].Return;
                    NavBack(bs[k], false);
                    CutFrom(bs, k);
                    stepNote = "back to step " + (back + 1);
                    return back >= 0 ? back : i + 1;
                }
                default:
                    if (k >= 0) CutFrom(bs, k);
                    if (t == BlockType.Try && k >= 0) Chip(o, "no failures");
                    return i + 1;
            }
        }

        /// <summary>A step failed: the nearest Try goes to its "If it fails" part. -1 when no Try is around it.</summary>
        static int TryFail(MacroStep[] steps, Shape sh, List<BFrame> bs, int at)
        {
            for (int k = bs.Count - 1; k >= 0; k--)
            {
                var f = bs[k];
                if (Places.IsPop(steps[f.Op]))   // closing a pop-up failed: that's not the fault of what it interrupted
                {
                    CutFrom(bs, k);
                    NavBack(f, false);
                    return f.Return;
                }
                if (f.Nav != null)
                {
                    // a step of a way failed: the rest of it makes no sense, the Go to looks where it is now
                    CutFrom(bs, k);
                    NavBack(f, true);
                    return f.Return;
                }
                if (f.Type != BlockType.Try) continue;
                CutFrom(bs, k);
                int fails = sh.Br[f.Op].FirstOrDefault(b => Logic.RT(steps[b]) == BranchType.IfFails && !steps[b].Off);
                Decide(f.Op, "Try: step " + (at + 1) + " failed" + (fails > 0 ? ", ran If it fails" : ", skipped the rest"));
                Chip(f.Op, "failed at step " + (at + 1), fails > 0 ? fails : -1);
                return fails > 0 ? fails + 1 : Math.Min(steps.Length, sh.End[f.Op] + 1);
            }
            return -1;
        }

        /// <summary>Whenever blocks: the first one that's due and true (gives its first step), or -1.</summary>
        static int WatcherDue(MacroStep[] steps, Shape sh, List<BFrame> bs, int idx, ClickJob job)
        {
            if (bs.Any(f => f.Type == BlockType.Whenever || Places.IsPop(steps[f.Op]))) return -1;   // one at a time
            if (watchTick == null) watchTick = new Dictionary<int, long>();
            long now = runSw.ElapsedMilliseconds;
            for (int w = 0; w < sh.N; w++)
            {
                if (!sh.IsOpener(w) || steps[w].Off || Logic.BT(steps[w]) != BlockType.Whenever) continue;
                if (idx > w && idx <= sh.End[w]) continue;   // already inside it
                long last;
                int every = Math.Max(50, steps[w].Ms <= 0 ? 250 : steps[w].Ms);
                if (watchTick.TryGetValue(w, out last) && now - last < every) continue;
                watchTick[w] = now;
                if (!Test(steps[w].Text, job)) continue;
                bs.Add(new BFrame { Op = w, Type = BlockType.Whenever, Return = idx });
                Decide(w, "Whenever " + Short(Logic.RowText(steps[w])) + ": true, ran it");
                CountChip(w);
                return w + 1;
            }
            return PopDue(steps, bs, idx, job, null, false);
        }
    }
}
