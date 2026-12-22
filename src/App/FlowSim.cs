using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AC
{
    /// <summary>
    /// A ghost run: goes through a macro the way ClickEngine does (loops, If, Random, Try, Actions, Whenever,
    /// variables, other macros), with its own clock and without touching the mouse, the keyboard or the screen.
    /// What only the screen can tell (is the picture there?) is decided by chance: what you set for that block,
    /// what your last real run saw, or a sensible guess. Keep it in step with ClickEngine.MacroLoop and RunLogic.
    /// </summary>
    partial class FlowSim
    {
        public class Options
        {
            /// <summary>Every macro's steps, for Run macro steps.</summary>
            public MacroStep[][] Slots;
            public double GapMs, Speed = 1;
            public IDictionary<string, double> Vars;
            /// <summary>By step: how often its check is true, 0-100 (you set it). For Read number: the number it reads.</summary>
            public Dictionary<int, int> Set = new Dictionary<int, int>();
            /// <summary>By step, from the last real run: how often its check was true, and how long the step took.</summary>
            public Dictionary<int, int> SeenPct = new Dictionary<int, int>();
            public Dictionary<int, double> SeenMs = new Dictionary<int, double>();
            public int StartStep;
            /// <summary>What the last runs learned about a way between two places (null: nothing).</summary>
            public Func<Places.Map, Places.Way, Places.Stat> WayStat;
        }

        class Block { public int Op; public BlockType Type; public int Lap = 1, Total; public double Var, To, Step; public string VarName; public double StartMs; public int Return = -1; public Nav Nav; }
        class Ctx
        {
            public MacroStep[] St; public Shape Sh; public int Idx; public int[] Repeats, Counters;
            public List<Block> Blocks = new List<Block>();
        }

        readonly Options opt;
        readonly Random rng;
        readonly Stack<Ctx> up = new Stack<Ctx>();
        Ctx c;
        int mainAt, instant, subSteps;
        double subStart;
        const int SubMax = 200000;   // steps in another macro before it's taken as one that never comes back
        bool failed;
        double roundStart;
        readonly Dictionary<string, double> vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, Cond> conds = new Dictionary<string, Cond>();
        readonly Dictionary<string, KeyValuePair<string, Func<Func<string, double>, double>>> sets = new Dictionary<string, KeyValuePair<string, Func<Func<string, double>, double>>>();
        readonly Dictionary<int, double> watched = new Dictionary<int, double>();

        /// <summary>The run's own clock (ms).</summary>
        public double Now;
        /// <summary>Rounds finished.</summary>
        public int Rounds;
        /// <summary>It ended (a Stop step, a counter, or it would wait forever), and why.</summary>
        public bool Over;
        public string EndText = "";
        /// <summary>The step that would wait forever (no time limit, and it never happens), or -1.</summary>
        public int StuckAt = -1;
        /// <summary>StuckAt is a Run macro step, and the macro it runs loops for good.</summary>
        public bool NoReturn;
        /// <summary>It's in the middle of a round now (or ended there).</summary>
        public bool MidRound { get { return Over || up.Count > 0 || c.Idx > 0; } }
        /// <summary>Clicks and key presses it would have made.</summary>
        public long Actions;
        public FlowTape Tape;
        public readonly FlowStats Stats;
        public readonly List<double> RoundMs = new List<double>();
        public Dictionary<string, double> VarsNow { get { return vars; } }

        public FlowSim(IEnumerable<MacroStep> steps, Options options, int seed, bool tape)
        {
            opt = options ?? new Options();
            rng = new Random(seed);
            c = NewCtx(steps.ToArray());
            c.Idx = Math.Max(0, Math.Min(Math.Max(0, c.St.Length - 1), opt.StartStep));
            Stats = new FlowStats(c.St.Length);
            if (tape) Tape = new FlowTape { Ghost = true, StepCount = c.St.Length };
            if (opt.Vars != null) foreach (var kv in opt.Vars) SetVar(kv.Key, kv.Value);
            if (c.St.Length == 0) End("The macro has no steps");
        }

        static Ctx NewCtx(MacroStep[] st) { return new Ctx { St = st, Sh = Logic.Build(st), Repeats = new int[st.Length], Counters = new int[st.Length] }; }

        /// <summary>The outermost loop it's in (in the macro you started), or -1.</summary>
        public int LoopAt
        {
            get
            {
                var m = up.Count == 0 ? c : up.Last();
                var b = m.Blocks.FirstOrDefault(x => Logic.IsLoop(x.Type));
                return b == null ? -1 : b.Op;
            }
        }

        void End(string why) { Over = true; EndText = why; if (Tape != null) Tape.Length = Now; }

        void SetVar(string name, double v)
        {
            if (string.IsNullOrEmpty(name) || double.IsNaN(v) || double.IsInfinity(v)) return;
            vars[name] = v;
            if (Tape != null) Tape.Set(name, v);
        }

        void Note(int i, string text) { if (Tape != null && up.Count == 0) Tape.Note(i, text); }

        double Get(string name)
        {
            double v;
            string n = (name ?? "").ToLowerInvariant();
            if (n == "round") return Rounds + 1;
            if (vars.TryGetValue(name ?? "", out v)) return v;
            switch (n)
            {
                case "lap":
                    for (int k = c.Blocks.Count - 1; k >= 0; k--) if (Logic.IsLoop(c.Blocks[k].Type)) return c.Blocks[k].Lap;
                    return 0;
                case "seconds": return Math.Floor(Now / 1000);
                case "minutes": return Math.Floor(Now / 60000);
                case "hour": return DateTime.Now.AddMilliseconds(Math.Min(Now, 1e11)).Hour;
                case "minute": return DateTime.Now.AddMilliseconds(Math.Min(Now, 1e11)).Minute;
                case "random": return rng.Next(100);
                case "yes": case "true": return 1;
            }
            return 0;
        }

        // ---------------- checks ----------------

        Cond CondOf(string text)
        {
            Cond k; string err;
            if (conds.TryGetValue(text ?? "", out k)) return k;
            if (!Logic.TryParseCond(text, out k, out err)) k = null;
            conds[text ?? ""] = k;
            return k;
        }

        /// <summary>Only the screen, the mouse or the keyboard can tell.</summary>
        static bool NeedsEyes(Cond k)
        {
            if (k.Kind != Cond.Op.Check) return k.Kids.Any(NeedsEyes);
            switch (k.What)
            {
                case Cond.K.Image: case Cond.K.Color: case Cond.K.Number: case Cond.K.Window: case Cond.K.Front: case Cond.K.Key: case Cond.K.Mouse: case Cond.K.At: case Cond.K.Look: return true;
            }
            return false;
        }

        /// <summary>The check changes by itself as time passes (seconds, minutes, the clock).</summary>
        static bool NeedsTime(Cond k)
        {
            if (k.Kind != Cond.Op.Check) return k.Kids.Any(NeedsTime);
            if (k.What == Cond.K.Clock) return true;
            return k.What == Cond.K.Math && new[] { "seconds", "minutes", "hour", "minute" }.Any(w => (k.MathText ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>A block's check is decided by chance, not worked out (so setting how often it's true makes sense).</summary>
        public static bool ByChance(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.WaitColor: case StepKind.WaitImage: case StepKind.WaitWindow: case StepKind.FindAny: case StepKind.ReadNumber: return true;
                case StepKind.If: return !s.IsMathIf;
                case StepKind.Block:
                    if (Logic.BT(s) == BlockType.Choose) return s.X == 1;
                    break;
            }
            if (!Logic.HasCond(s)) return false;
            Cond k; string err;
            return Logic.TryParseCond(s.Text, out k, out err) && NeedsEyes(k);
        }

        bool Top { get { return up.Count == 0; } }

        /// <summary>How often a step's check is true: set by you, seen in the last run, or the guess.</summary>
        int Pct(int i, int guess)
        {
            int p;
            if (Top && opt.Set.TryGetValue(i, out p)) return p;
            if (Top && opt.SeenPct.TryGetValue(i, out p)) return p;
            return guess;
        }

        bool Roll(int pct) { return pct >= 100 || (pct > 0 && rng.Next(100) < pct); }

        bool Eval(Cond k, int pct)
        {
            switch (k.Kind)
            {
                case Cond.Op.And: return k.Kids.All(x => Eval(x, pct));
                case Cond.Op.Or: return k.Kids.Any(x => Eval(x, pct));
                case Cond.Op.Not: return k.Kids.Count == 0 || !Eval(k.Kids[0], pct);
            }
            switch (k.What)
            {
                case Cond.K.Chance: return rng.Next(100) < k.A;
                case Cond.K.Every: return k.A <= 1 || (Rounds + 1) % k.A == 0;
                case Cond.K.Clock:
                {
                    var t = DateTime.Now.AddMilliseconds(Math.Min(Now, 1e11));
                    int m = t.Hour * 60 + t.Minute;
                    return k.A <= k.B ? m >= k.A && m < k.B : m >= k.A || m < k.B;
                }
                case Cond.K.At: return AtPlace(k.Name, pct);
                case Cond.K.Yes: return true;
                case Cond.K.No: return false;
                case Cond.K.Math:
                    if (k.MathFn == null) { string e; if (!Vars.TryParseCondition(k.MathText, out k.MathFn, out e)) return false; }
                    return k.MathFn(Get);
            }
            return Roll(pct);
        }

        /// <summary>A step's check. A number you set for the block wins over everything.</summary>
        bool Test(int i, int guess)
        {
            int p;
            if (Top && opt.Set.TryGetValue(i, out p)) return Roll(p);
            var k = CondOf(c.St[i].Text);
            if (k == null) return false;
            if (NeedsEyes(k) && Top && opt.SeenPct.TryGetValue(i, out p)) return Roll(p);
            return Eval(k, guess);
        }

        // ---------------- time ----------------

        double Scaled(double ms) { return ms / (opt.Speed > 0.05 ? opt.Speed : 1); }

        double Took(int i, double guess)
        {
            double ms;
            return Top && opt.SeenMs.TryGetValue(i, out ms) ? ms : guess;
        }

        /// <summary>
        /// Waiting for something on the screen, with a time limit (0 = none). True: it happened.
        /// It would never happen and there's no limit: the run ends here (StuckAt).
        /// </summary>
        bool Await(int i, int limit)
        {
            int pct = Pct(i, limit > 0 ? 90 : 100);
            if (Roll(pct) || (limit <= 0 && pct > 0))
            {
                Now += Took(i, limit > 0 ? Math.Min(800, limit / 2.0) : 800);
                return true;
            }
            if (limit <= 0) { Stuck(i); return false; }
            Now += limit;
            failed = true;
            return false;
        }

        void Stuck(int i)
        {
            StuckAt = Top ? i : mainAt;
            End("It would wait forever at step " + (StuckAt + 1) + " (no time limit)");
        }

        // ---------------- running ----------------

        /// <summary>Runs one step. False when the run is over.</summary>
        public bool Next()
        {
            if (Over) return false;
            if (Tape != null && Tape.Moves.Count >= FlowTape.Max) { End("The ghost run stops after " + FlowTape.Max.ToString("N0") + " steps"); return false; }
            if (c.Sh.Any) { int w = Watcher(); if (w >= 0) c.Idx = w; }
            int i = c.Idx, n = c.St.Length;
            var st = c.St[i];
            if (!Top && ++subSteps > SubMax) { NeverBack(); return false; }
            if (Top)
            {
                subSteps = 0; subStart = Now;
                mainAt = i;
                if (!Logic.Passes(c.St, c.Sh, i))
                {
                    if (Tape != null) Tape.Add(i, Now, Rounds);
                    Stats.Hit(i, Rounds);
                }
            }
            failed = false;
            double t0 = Now;
            int at = mainAt, jump = -1, next = -1;
            bool quiet = Logic.IsLogic(st.Kind);
            if (st.Off) { if (st.Kind == StepKind.Block && c.Sh.IsOpener(i)) next = Math.Min(n, c.Sh.End[i] + 1); }
            else if (st.Kind == StepKind.RunMacro)
            {
                var sub = opt.Slots != null && st.Count >= 0 && st.Count < opt.Slots.Length ? opt.Slots[st.Count] : null;
                if (sub != null && sub.Length > 0 && up.Count < 8)
                {
                    c.Idx = i + 1;   // where it carries on afterwards
                    up.Push(c);
                    c = NewCtx(sub);
                    Instant();
                    Charge(at, t0);
                    return true;
                }
            }
            else if (quiet)
            {
                next = RunLogic(i);
                if (Over) { Charge(at, t0); return false; }
                if (next != i + 1) Instant(); else instant = 0;
            }
            else jump = RunStep(i, st);
            if (Over) { Charge(at, t0); return false; }

            if (failed && c.Sh.Any)
            {
                int f = TryFail(i);
                if (f >= 0) { jump = -1; next = f; }
            }
            if (next == Restart) { c.Blocks.Clear(); c.Idx = n - 1; next = -1; }
            bool gap = !quiet;
            if (next >= 0 && next != i + 1)
            {
                if (next >= n) c.Idx = n - 1;
                else { c.Idx = next; if (gap) Now += Scaled(opt.GapMs); Charge(at, t0); return true; }
            }
            if (jump >= 0)
            {
                Prune(jump);
                c.Idx = jump;
                Instant();
                Now += Scaled(opt.GapMs);
                Charge(at, t0);
                return true;
            }
            if (gap) Now += Scaled(opt.GapMs);
            c.Idx++;
            while (c.Idx >= c.St.Length && up.Count > 0) c = up.Pop();
            if (c.Idx >= c.St.Length)
            {
                if (Now - roundStart < 10) Now = roundStart + 10;
                RoundMs.Add(Now - roundStart);
                roundStart = Now;
                Rounds++;
                c.Idx = 0;
                c.Blocks.Clear();
            }
            Charge(at, t0);
            return true;
        }

        /// <summary>The macro it's in was run by another one and goes round for good: the run ends.</summary>
        void NeverBack()
        {
            StuckAt = mainAt; NoReturn = true;
            Stats.Ms[mainAt] -= Now - subStart;
            Now = subStart + 1000;   // the hours it went round in there say nothing
            Charge(mainAt, subStart);
            End("Step " + (mainAt + 1) + " never comes back: the macro it runs loops forever");
        }

        /// <summary>For when there's no more time to play it: thousands of steps inside another macro count as never coming back.</summary>
        public void GiveUp() { if (!Over && !Top && subSteps > 5000) NeverBack(); }

        void Charge(int step, double t0)
        {
            Stats.Ms[step] += Now - t0;
            Stats.Total = Now;
            Stats.Rounds = Rounds;
            if (Tape != null) Tape.Length = Now;
        }

        /// <summary>The engine rests a moment after many jumps in a row, so a loop of nothing still takes time.</summary>
        void Instant() { if (++instant >= 50) { instant = 0; Now += 5; } }

        double Between(MacroStep s) { return s.Ms2 > s.Ms ? rng.Next(s.Ms, s.Ms2 + 1) : s.Ms; }

        /// <summary>A step that isn't a block. Gives the step to jump to, or -1.</summary>
        int RunStep(int i, MacroStep s)
        {
            int n = c.St.Length;
            switch (s.Kind)
            {
                case StepKind.Repeat:
                    if (i > 0 && c.Repeats[i] < Math.Max(1, s.Count) - 1)
                    {
                        c.Repeats[i]++;
                        Note(i, "again " + c.Repeats[i]);
                        return Math.Max(1, Math.Min(s.Target, i)) - 1;
                    }
                    c.Repeats[i] = 0;
                    Note(i, "done");
                    return -1;
                case StepKind.If:
                {
                    bool yes;
                    int p;
                    if (s.IsMathIf && !(Top && opt.Set.TryGetValue(i, out p)))
                    {
                        Func<Func<string, double>, bool> f; string err;
                        yes = Vars.TryParseCondition(s.Text, out f, out err) && f(Get);
                    }
                    else yes = Roll(Pct(i, 50));
                    Note(i, yes ? "TRUE" : "FALSE");
                    Now += Took(i, s.IsMathIf ? 0 : 30);
                    return yes ? Math.Max(1, Math.Min(s.Target, n)) - 1 : -1;
                }
                case StepKind.Counter:
                {
                    int goal = Math.Max(1, s.Count);
                    c.Counters[i]++;
                    Note(i, c.Counters[i] + " of " + goal);
                    if (c.Counters[i] < goal) return -1;
                    c.Counters[i] = 0;
                    if (s.Button == 0) { End("The counter at step " + (mainAt + 1) + " reached " + goal); return -1; }
                    return Math.Max(1, Math.Min(s.Target, n)) - 1;
                }
            }
            instant = 0;
            if ((s.NeedsKey && s.Vk <= 0) || (s.NeedsSpot && !s.At) || (s.NeedsImage && string.IsNullOrEmpty(s.Text))) return -1;   // not set up yet: skipped
            switch (s.Kind)
            {
                case StepKind.Press: Actions++; Now += 40; break;
                case StepKind.Hold: Actions++; Now += Math.Max(1, Scaled(Between(s))); break;
                case StepKind.Down: Actions++; Now += 5; break;
                case StepKind.Type: Actions += (s.Text ?? "").Length; Now += Took(i, 12.0 * (s.Text ?? "").Length); break;
                case StepKind.Wait: Now += Scaled(Between(s)); break;
                case StepKind.Click: Actions++; Now += Took(i, (s.At ? 110 : 50) + s.Ms); break;
                case StepKind.Move: Now += Took(i, 40); break;
                case StepKind.Scroll: Now += Took(i, 30 * Math.Max(1, s.Count)); break;
                case StepKind.Drag: Actions++; Now += Took(i, 120 + s.Ms); break;
                case StepKind.Screenshot: Now += Took(i, 100); break;
                case StepKind.WaitColor: case StepKind.WaitWindow:
                    if (s.Kind == StepKind.WaitWindow && s.Button == 2) { Now += Took(i, 60); break; }
                    if (Await(i, s.Ms)) Note(i, "seen"); else if (!Over) Note(i, "gave up");
                    break;
                case StepKind.WaitImage:
                    if (Await(i, s.Ms)) { Note(i, s.Button == 1 ? "gone" : "found"); if (s.Count == 1 && s.Button != 1) Actions++; }
                    else if (!Over) Note(i, "gave up");
                    break;
                case StepKind.FindAny:
                {
                    var bs = s.Branches();
                    if (bs.Count == 0) break;
                    if (!Await(i, s.Ms)) { if (!Over) Note(i, "gave up"); break; }
                    var b = bs[rng.Next(bs.Count)];
                    if (s.Count == 1) Actions++;
                    Note(i, b.Name);
                    if (b.Target > 0) return Math.Max(1, Math.Min(b.Target, n)) - 1;
                    break;
                }
                case StepKind.ReadNumber:
                {
                    int set;
                    double v = Top && opt.Set.TryGetValue(i, out set) ? set : rng.Next(101);
                    if (!string.IsNullOrEmpty(s.Text)) SetVar(s.Text, v);
                    Now += Took(i, 150);
                    Note(i, "read " + Vars.Show(v));
                    break;
                }
                case StepKind.SetVar:
                {
                    KeyValuePair<string, Func<Func<string, double>, double>> f;
                    string t = s.Text ?? "";
                    if (!sets.TryGetValue(t, out f))
                    {
                        string name, err; Func<Func<string, double>, double> fn;
                        f = Vars.TryParseSet(t, out name, out fn, out err) ? new KeyValuePair<string, Func<Func<string, double>, double>>(name, fn) : default(KeyValuePair<string, Func<Func<string, double>, double>>);
                        sets[t] = f;
                    }
                    if (f.Value != null) { SetVar(f.Key, f.Value(Get)); Note(i, f.Key + " = " + Vars.Show(Get(f.Key))); }
                    break;
                }
            }
            return -1;
        }

        const int Restart = -3;

        int FindBlock(int op) { for (int k = c.Blocks.Count - 1; k >= 0; k--) if (c.Blocks[k].Op == op) return k; return -1; }
        void CutFrom(int k) { if (k >= 0 && k < c.Blocks.Count) c.Blocks.RemoveRange(k, c.Blocks.Count - k); }

        void Prune(int to)
        {
            while (c.Blocks.Count > 0)
            {
                var f = c.Blocks[c.Blocks.Count - 1];
                if (to > f.Op && to <= c.Sh.End[f.Op]) break;
                c.Blocks.RemoveAt(c.Blocks.Count - 1);
            }
        }

        int RunLogic(int i)
        {
            var s = c.St[i];
            var sh = c.Sh;
            int n = c.St.Length;
            switch (s.Kind)
            {
                case StepKind.Block: return sh.IsOpener(i) ? Opener(i) : i + 1;
                case StepKind.Branch:
                {
                    int o = sh.Open[i];
                    if (o < 0) return i + 1;
                    CutFrom(FindBlock(o));
                    return Math.Min(n, sh.End[o] + 1);
                }
                case StepKind.End: return EndRow(i);
                case StepKind.Jump:
                {
                    var jt = Logic.JT(s);
                    if (jt == JumpType.Stop) { End("The Stop step ends the macro"); return -1; }
                    if (jt == JumpType.Restart) { c.Blocks.Clear(); return Restart; }
                    for (int k = c.Blocks.Count - 1; k >= 0; k--)
                    {
                        var f = c.Blocks[k];
                        if ((jt == JumpType.Break || jt == JumpType.Next) && Logic.IsLoop(f.Type))
                        {
                            if (jt == JumpType.Break) { CutFrom(k); Note(f.Op, "left on lap " + f.Lap); return Math.Min(n, sh.End[f.Op] + 1); }
                            CutFrom(k + 1);
                            return Math.Min(n, sh.End[f.Op]);
                        }
                        if (jt == JumpType.Return && (f.Type == BlockType.Action || f.Type == BlockType.Whenever)) { CutFrom(k); NavBack(f, false); return f.Return; }
                    }
                    return i + 1;
                }
                case StepKind.Call:
                {
                    if (Places.IsGo(s)) return Go(i);
                    if (Places.IsHere(s)) return Here(i);
                    if (Places.IsMap(s)) return PlayMap(i);
                    string name = (s.Text ?? "").Trim();
                    for (int k = 0; k < n; k++)
                        if (sh.IsOpener(k) && Logic.BT(c.St[k]) == BlockType.Action && !Places.IsAny(c.St[k]) && string.Equals((c.St[k].Text ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))
                        {
                            if (c.Blocks.Count(f => f.Return >= 0) >= 30) return i + 1;
                            c.Blocks.Add(new Block { Op = k, Type = BlockType.Action, Return = i + 1 });
                            return k + 1;
                        }
                    return i + 1;
                }
            }
            return i + 1;
        }

        static string LapText(Block f) { return "lap " + f.Lap + (f.Total > 0 ? " of " + f.Total : ""); }

        int Opener(int i)
        {
            var s = c.St[i];
            var sh = c.Sh;
            int after = Math.Min(c.St.Length, sh.End[i] + 1);
            var brs = sh.Br[i];
            var t = Logic.BT(s);
            switch (t)
            {
                case BlockType.If:
                {
                    if (Test(i, 50)) { Note(i, "TRUE"); return i + 1; }
                    Note(i, "FALSE");
                    foreach (int b in brs)
                    {
                        if (Logic.RT(c.St[b]) == BranchType.Else) return b + 1;
                        if (Logic.RT(c.St[b]) == BranchType.ElseIf && Test(b, 50)) return b + 1;
                    }
                    return after;
                }
                case BlockType.Loop:
                {
                    var f = new Block { Op = i, Type = t };
                    if (s.X == 2)
                    {
                        f.VarName = Vars.IsName(s.Text ?? "") ? s.Text : "i";
                        f.Var = s.Y; f.To = s.X2; f.Step = s.X2 >= s.Y ? 1 : -1;
                        f.Total = (int)Math.Abs((double)s.X2 - s.Y) + 1;
                        SetVar(f.VarName, f.Var);
                    }
                    else f.Total = Math.Max(0, s.Count);
                    CutFrom(FindBlock(i));
                    c.Blocks.Add(f);
                    Note(i, LapText(f));
                    return i + 1;
                }
                case BlockType.While:
                case BlockType.Until:
                {
                    bool v = Test(i, t == BlockType.While ? 80 : 20);
                    CutFrom(FindBlock(i));
                    if ((t == BlockType.While) != v) { Note(i, "skipped"); return after; }
                    c.Blocks.Add(new Block { Op = i, Type = t, StartMs = Now });
                    Note(i, "lap 1");
                    return i + 1;
                }
                case BlockType.WaitUntil:
                {
                    bool ok;
                    int p;
                    var k = CondOf(s.Text);
                    if (k != null && !NeedsEyes(k) && !(Top && opt.Set.TryGetValue(i, out p)))
                    {
                        // nothing on the screen matters: work it out, letting time pass
                        ok = Eval(k, 0);
                        double t0 = Now, stop = s.Ms > 0 ? s.Ms : 86400000.0;
                        if (!ok && NeedsTime(k))
                            for (double dt = 250; !ok && Now - t0 < stop; dt = Math.Min(60000, dt * 1.05)) { Now = Math.Min(t0 + stop, Now + dt); ok = Eval(k, 0); }
                        if (!ok && s.Ms <= 0) { Stuck(i); return -1; }
                        if (!ok) { Now = t0 + stop; failed = true; }
                    }
                    else ok = Await(i, s.Ms);
                    if (Over) return -1;
                    if (ok && k != null && k.Kind == Cond.Op.Check && k.What == Cond.K.At && MapOf(c.St).Find(k.Name) >= 0) simAt = k.Name;
                    Note(i, ok ? "done" : "timed out");
                    if (ok) return i + 1;
                    int b = brs.FirstOrDefault(x => Logic.RT(c.St[x]) == BranchType.TimedOut);
                    if (b > 0) { failed = false; return b + 1; }
                    return after;
                }
                case BlockType.Random:
                {
                    var opts = brs.Where(b => Logic.RT(c.St[b]) == BranchType.Option).ToList();
                    int total = opts.Sum(b => Math.Max(0, c.St[b].Count));
                    if (opts.Count == 0 || total <= 0) return after;
                    int r = rng.Next(total), pick = opts[opts.Count - 1];
                    foreach (int b in opts) { r -= Math.Max(0, c.St[b].Count); if (r < 0) { pick = b; break; } }
                    Note(i, "option " + (opts.IndexOf(pick) + 1));
                    return pick + 1;
                }
                case BlockType.Choose:
                {
                    int other = brs.FirstOrDefault(b => Logic.RT(c.St[b]) == BranchType.Else);
                    var cases = brs.Where(b => Logic.RT(c.St[b]) == BranchType.Case).ToList();
                    if (s.X == 1)
                    {
                        var pics = cases.Where(b => !string.IsNullOrEmpty(c.St[b].Text)).ToList();
                        if (pics.Count > 0 && Await(i, s.Ms))
                        {
                            int hit = pics[rng.Next(pics.Count)];
                            if (s.Vk == 1) Actions++;
                            Note(i, c.St[hit].Text);
                            return hit + 1;
                        }
                        if (Over) return -1;
                        Note(i, "none");
                        failed = other <= 0;
                        return other > 0 ? other + 1 : after;
                    }
                    double v = Number(s.Text);
                    Note(i, Vars.Show(v));
                    foreach (int b in cases) if (Math.Abs(Number(c.St[b].Text) - v) < 1e-9) return b + 1;
                    return other > 0 ? other + 1 : after;
                }
                case BlockType.Try:
                    CutFrom(FindBlock(i));
                    c.Blocks.Add(new Block { Op = i, Type = t });
                    Note(i, "trying");
                    return i + 1;
                case BlockType.Action:
                case BlockType.Whenever:
                    return after;
                case BlockType.Idle:
                    CutFrom(FindBlock(i));
                    Now += Logic.IdleMs(s);   // as if you stay away
                    c.Blocks.Add(new Block { Op = i, Type = t });
                    Note(i, "running");
                    return i + 1;
            }
            return i + 1;
        }

        double Number(string text)
        {
            Func<Func<string, double>, double> f; string nm, err;
            return Vars.TryParseSet("__v = " + (string.IsNullOrWhiteSpace(text) ? "0" : text), out nm, out f, out err) ? f(Get) : 0;
        }

        int EndRow(int i)
        {
            int o = c.Sh.Open[i];
            if (o < 0) return i + 1;
            var s = c.St[o];
            var t = Logic.BT(s);
            int k = FindBlock(o);
            if (k < 0) return i + 1;
            var f = c.Blocks[k];
            switch (t)
            {
                case BlockType.Loop:
                    CutFrom(k + 1);
                    if (s.X == 2)
                    {
                        f.Var = Get(f.VarName) + f.Step;
                        if (f.Step > 0 ? f.Var <= f.To : f.Var >= f.To) { f.Lap++; SetVar(f.VarName, f.Var); Note(o, LapText(f)); return o + 1; }
                    }
                    else if (f.Total <= 0 || f.Lap < f.Total) { f.Lap++; Note(o, LapText(f)); return o + 1; }
                    CutFrom(k);
                    Note(o, Logic.IsGroup(s) ? "done" : "done, " + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    return i + 1;
                case BlockType.While:
                case BlockType.Until:
                {
                    CutFrom(k + 1);
                    bool again = (t == BlockType.While) == Test(o, t == BlockType.While ? 80 : 20);
                    if (again && (s.Ms <= 0 || Now - f.StartMs < s.Ms)) { f.Lap++; Note(o, "lap " + f.Lap); return o + 1; }
                    CutFrom(k);
                    Note(o, (again ? "time up, " : "done, ") + f.Lap + (f.Lap == 1 ? " lap" : " laps"));
                    return i + 1;
                }
                case BlockType.Action:
                case BlockType.Whenever:
                    CutFrom(k);
                    NavBack(f, false);
                    return f.Return >= 0 ? f.Return : i + 1;
                default:
                    CutFrom(k);
                    if (t == BlockType.Try) Note(o, "no failures"); else if (t == BlockType.Idle) Note(o, "done");
                    return i + 1;
            }
        }

        int TryFail(int at)
        {
            for (int k = c.Blocks.Count - 1; k >= 0; k--)
            {
                var f = c.Blocks[k];
                if (Places.IsPop(c.St[f.Op])) { CutFrom(k); NavBack(f, false); return f.Return; }   // closing a pop-up failed: on with what it interrupted
                if (f.Nav != null) { CutFrom(k); NavBack(f, true); return f.Return; }   // a step of a way failed: look again
                if (f.Type != BlockType.Try) continue;
                CutFrom(k);
                Note(f.Op, "failed at step " + (at + 1));
                int b = c.Sh.Br[f.Op].FirstOrDefault(x => Logic.RT(c.St[x]) == BranchType.IfFails);
                return b > 0 ? b + 1 : Math.Min(c.St.Length, c.Sh.End[f.Op] + 1);
            }
            return -1;
        }

        int Watcher()
        {
            if (c.Blocks.Any(f => f.Type == BlockType.Whenever || Places.IsPop(c.St[f.Op]))) return -1;
            for (int w = 0; w < c.St.Length; w++)
            {
                if (!c.Sh.IsOpener(w) || c.St[w].Off || Logic.BT(c.St[w]) != BlockType.Whenever) continue;
                if (c.Idx > w && c.Idx <= c.Sh.End[w]) continue;
                double last;
                int key = up.Count * 1000 + w, every = Math.Max(50, c.St[w].Ms <= 0 ? 250 : c.St[w].Ms);
                if (watched.TryGetValue(key, out last) && Now - last < every) continue;
                watched[key] = Now;
                if (!Test(w, 3)) continue;
                c.Blocks.Add(new Block { Op = w, Type = BlockType.Whenever, Return = c.Idx });
                Note(w, "ran it");
                return w + 1;
            }
            return PopDue(c.Idx, null, false);
        }
    }

    /// <summary>What a macro will do, from a few hundred ghost rounds.</summary>
    class FlowForecast
    {
        public FlowStats Stats;
        public int Rounds, Runs;          // rounds and whole runs played
        public double AvgMs, MinMs, MaxMs, ActionsPerHour;
        public bool NeverEnds;            // no round ever finishes (a loop with no way out)
        public int LoopAt = -1;
        public int StuckAt = -1;
        public bool NoReturn;             // it's a Run macro step whose macro loops for good
        public double StuckShare;         // how many of its runs ended waiting forever
        public string EndsBy = "";        // it stops by itself, and why
        public double EndsAfterMs;
        public List<KeyValuePair<string, double>> VarsPerRound = new List<KeyValuePair<string, double>>();

        public double RoundsPerHour { get { return AvgMs > 0 ? 3600000 / AvgMs : 0; } }

        public static FlowForecast Run(MacroStep[] steps, FlowSim.Options opt, int rounds = 300, int budgetMs = 300, int seed = 7)
        {
            var f = new FlowForecast { Stats = new FlowStats(steps.Length) };
            if (steps.Length == 0) return f;
            var sw = Stopwatch.StartNew();
            var all = new List<double>();
            var gain = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var stuck = new Dictionary<int, int>();
            double time = 0, ended = 0; long acts = 0; int loops = 0, endCount = 0, gained = 0, partly = 0;
            for (int run = 0; run < 60 && f.Rounds < rounds && (run == 0 || sw.ElapsedMilliseconds < budgetMs); run++)
            {
                var sim = new FlowSim(steps, opt, seed + run * 7919, false);
                Dictionary<string, double> first = null;   // after the first round: what a round sets up isn't something it earns
                int moves = 0;
                while (f.Rounds + sim.Rounds < rounds && moves++ < 200000 && ((moves & 255) != 0 || sw.ElapsedMilliseconds < budgetMs))
                {
                    if (!sim.Next()) break;
                    if (first == null && sim.Rounds > 0) first = new Dictionary<string, double>(sim.VarsNow, StringComparer.OrdinalIgnoreCase);
                }
                if (sim.Rounds == 0) sim.GiveUp();
                f.Runs++;
                if (sim.MidRound) partly++;
                f.Rounds += sim.Rounds;
                time += sim.Now; acts += sim.Actions;
                all.AddRange(sim.RoundMs);
                for (int i = 0; i < steps.Length; i++)
                {
                    f.Stats.Runs[i] += sim.Stats.Runs[i];
                    f.Stats.Ms[i] += sim.Stats.Ms[i];
                    f.Stats.RoundHits[i] += sim.Stats.RoundHits[i];
                }
                if (sim.Rounds > 1) gained += sim.Rounds - 1;
                if (sim.Rounds > 1) foreach (var kv in sim.VarsNow) { double a, g; first.TryGetValue(kv.Key, out a); gain.TryGetValue(kv.Key, out g); gain[kv.Key] = g + kv.Value - a; }
                if (!sim.Over)
                {
                    if (sim.Rounds == 0) { loops++; f.LoopAt = sim.LoopAt; }
                    break;   // it would go on like this
                }
                if (sim.StuckAt >= 0) { int k; stuck.TryGetValue(sim.StuckAt, out k); stuck[sim.StuckAt] = k + 1; f.NoReturn |= sim.NoReturn; }
                else { endCount++; ended += sim.Now; f.EndsBy = sim.EndText; }
            }
            f.Stats.Total = time;
            f.Stats.Rounds = Math.Max(1, f.Rounds + partly);   // rounds that ended halfway (a Stop) count for how often a block runs a round
            f.Stats.FillOpeners(steps);
            f.NeverEnds = loops > 0 && f.Rounds == 0;
            if (all.Count > 0) { f.AvgMs = all.Average(); f.MinMs = all.Min(); f.MaxMs = all.Max(); }
            if (time > 0) f.ActionsPerHour = acts * 3600000.0 / time;
            if (endCount > 0) f.EndsAfterMs = ended / endCount;
            if (stuck.Count > 0)
            {
                var worst = stuck.OrderByDescending(kv => kv.Value).First();
                f.StuckAt = worst.Key;
                f.StuckShare = stuck.Values.Sum() / (double)f.Runs;
            }
            if (gained > 0)
                f.VarsPerRound = gain.Select(kv => new KeyValuePair<string, double>(kv.Key, kv.Value / gained)).Where(kv => Math.Abs(kv.Value) >= 0.005)
                                     .OrderByDescending(kv => Math.Abs(kv.Value)).Take(3).ToList();
            return f;
        }

        /// <summary>Steps that never ran (blocks that are off, and what's inside them, don't count).</summary>
        public List<int> Never(IList<MacroStep> st)
        {
            var sh = Logic.Build(st);
            var list = new List<int>();
            for (int i = 0; i < st.Count && i < Stats.Runs.Length; i++)
            {
                if (st[i].Kind == StepKind.End || st[i].Kind == StepKind.Branch || Stats.Runs[i] > 0 || st[i].Off) continue;
                bool off = false;
                for (int p = sh.Parent[i]; p >= 0 && !off; p = sh.Parent[p]) off = st[p].Off;
                if (!off) list.Add(i);
            }
            return list;
        }
    }
}
