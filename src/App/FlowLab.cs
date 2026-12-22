using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AC
{
    // The Circuit tab's lab: works things out about a macro with ghost runs, without playing it.
    //   FlowStress: what happens when a picture never shows, a check is always true, and so on.
    //   FlowTune:   what could be safer, faster or shorter, with a fix.
    //   FlowGoal:   how long until a number gets somewhere.
    //   FlowDiff:   what changed since another version of the macro.

    static class FlowLab
    {
        static CultureInfo CC { get { return CultureInfo.CurrentCulture; } }

        /// <summary>"12 s", "4 min 10 s", "2 h 10 min", "3 days 4 h".</summary>
        public static string Long(double ms)
        {
            if (ms < 3600000) return MacroEstimate.Text(ms);
            double min = Math.Round(ms / 60000);
            if (min < 48 * 60) { int h = (int)(min / 60), m = (int)(min % 60); return h + " h" + (m > 0 ? " " + m + " min" : ""); }
            double hours = Math.Round(ms / 3600000);
            if (hours < 24 * 60) { int d = (int)(hours / 24), h = (int)(hours % 24); return d + " days" + (h > 0 ? " " + h + " h" : ""); }
            double days = hours / 24;
            return days < 36500 ? Math.Round(days).ToString("N0", CC) + " days" : "over 100 years";
        }

        public static string Num(double v)
        {
            return Math.Abs(v) >= 100 ? Math.Round(v).ToString("N0", CC) : v.ToString("0.##", CC);
        }

        /// <summary>A step that waits for something, and would wait forever when it doesn't come.</summary>
        public static bool NoLimit(MacroStep s)
        {
            if (s.Off || s.Ms > 0) return false;
            switch (s.Kind)
            {
                case StepKind.WaitColor: case StepKind.WaitImage: case StepKind.FindAny: return true;
                case StepKind.WaitWindow: return s.Button != 2;
                case StepKind.Block: return Logic.BT(s) == BlockType.WaitUntil || (Logic.BT(s) == BlockType.Choose && s.X == 1);
            }
            return false;
        }

        /// <summary>The time limit offered: a minute, or well over what it took in your real runs.</summary>
        public static int LimitFor(double seenMs)
        {
            double ms = Math.Max(60000, seenMs * 4);
            return (int)Math.Min(3600000, Math.Ceiling(ms / 60000) * 60000);
        }

        static string Short(string s, int max = 16) { s = (s ?? "").Trim(); return s.Length > max ? s.Substring(0, max - 1).TrimEnd() + "…" : s; }

        /// <summary>What goes wrong with a step in a stress test, in a few words.</summary>
        public static string Trouble(MacroStep s, bool yes)
        {
            switch (s.Kind)
            {
                case StepKind.WaitColor: return s.Button == 1 ? "the color never changes" : "the color never shows";
                case StepKind.WaitImage: return "\"" + Short(s.Text) + "\" never " + (s.Button == 1 ? "goes away" : "shows");
                case StepKind.WaitWindow: return "\"" + Short(s.Text) + "\" never opens";
                case StepKind.FindAny: return "none of its pictures show";
                case StepKind.ReadNumber: return "it reads 0";
                case StepKind.Block:
                    if (Logic.BT(s) == BlockType.WaitUntil) return "it never happens";
                    if (Logic.BT(s) == BlockType.Choose) return "none of its pictures show";
                    if (Logic.BT(s) == BlockType.Whenever) return yes ? "it's true all the time" : "it's never true";
                    break;
            }
            // a check for just one picture: say it with the picture
            var pics = s.Kind == StepKind.If && s.Button < 2 ? new List<string> { s.Text } : Logic.HasCond(s) ? Logic.CondPictures(s.Text).ToList() : new List<string>();
            if (pics.Count == 1 && (s.Kind == StepKind.If ? s.Button == 0 : (s.Text ?? "").Trim() == "image \"" + pics[0] + "\"")) return "\"" + Short(pics[0]) + "\" " + (yes ? "is always there" : "never shows");
            return yes ? "it's always true" : "it's never true";
        }
    }

    /// <summary>
    /// Plays ghost runs where one thing goes wrong at a time (a picture that never shows, a check that's always true), and says
    /// which ones the macro gets through and which ones leave it stuck.
    /// </summary>
    class FlowStress
    {
        public enum Grade { Good = 0, Note = 1, Bad = 2 }

        public class Case
        {
            public int Step = -1;         // where it goes wrong (-1: everywhere at once)
            public bool Yes;              // its check is always true (else: never)
            public string What = "", Result = "";
            public Grade Grade;
            /// <summary>The step that would wait (or loop) for good, or -1.</summary>
            public int StuckAt = -1;
            /// <summary>A time limit on StuckAt would solve it.</summary>
            public bool CanLimit;
        }

        public readonly List<Case> Cases = new List<Case>();
        public int Survived { get { return Cases.Count(c => c.Grade != Grade.Bad); } }
        /// <summary>More things could go wrong than were tried.</summary>
        public int Skipped;
        const int MaxCases = 40, LongestMs = 1500;
        /// <summary>How long it took to work out (ms).</summary>
        public long TookMs;

        public static FlowStress Run(MacroStep[] st, FlowSim.Options opt)
        {
            var res = new FlowStress();
            if (st.Length == 0) return res;
            var sh = Logic.Build(st);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var normal = FlowForecast.Run(st, opt, 60, 200);
            // slow computers and long macros get more time before a loop counts as one that never ends
            int budget = (int)Math.Max(40, Math.Min(400, 6 * sw.ElapsedMilliseconds / (double)Math.Max(1, normal.Rounds)));
            var tries = new List<Case>();
            for (int i = 0; i < st.Length; i++)
            {
                if (st[i].Off || !FlowSim.ByChance(st[i]) || normal.Stats.Runs[i] == 0 || (st[i].Kind == StepKind.WaitWindow && st[i].Button == 2)) continue;
                bool check = st[i].Kind == StepKind.If || (Logic.HasCond(st[i]) && !(st[i].Kind == StepKind.Block && Logic.BT(st[i]) == BlockType.WaitUntil));
                tries.Add(new Case { Step = i, Yes = false, What = FlowLab.Trouble(st[i], false) });
                if (check) tries.Add(new Case { Step = i, Yes = true, What = FlowLab.Trouble(st[i], true) });
            }
            if (tries.Count > MaxCases) { res.Skipped = tries.Count - MaxCases; tries.RemoveRange(MaxCases, res.Skipped); }
            if (tries.Select(t => t.Step).Distinct().Count() > 1) tries.Add(new Case { What = "nothing ever shows up" });
            foreach (var t in tries)
            {
                if (sw.ElapsedMilliseconds > LongestMs) { res.Skipped++; continue; }
                var o = Copy(opt);
                if (t.Step >= 0) o.Set[t.Step] = t.Yes ? 100 : 0;
                else foreach (int k in tries.Where(x => x.Step >= 0).Select(x => x.Step).Distinct()) o.Set[k] = 0;
                Judge(t, st, sh, normal, FlowForecast.Run(st, o, 30, budget));
                res.Cases.Add(t);
            }
            res.TookMs = sw.ElapsedMilliseconds;
            return res;
        }

        static FlowSim.Options Copy(FlowSim.Options o)
        {
            return new FlowSim.Options { Slots = o.Slots, GapMs = o.GapMs, Speed = o.Speed, Vars = o.Vars, StartStep = o.StartStep, SeenPct = o.SeenPct, SeenMs = o.SeenMs, WayStat = o.WayStat, Set = new Dictionary<int, int>(o.Set) };
        }

        static void Judge(Case t, MacroStep[] st, Shape sh, FlowForecast normal, FlowForecast f)
        {
            if (f.StuckAt >= 0)
            {
                t.Grade = Grade.Bad;
                t.StuckAt = f.StuckAt;
                t.CanLimit = !f.NoReturn && FlowLab.NoLimit(st[f.StuckAt]);
                t.Result = f.NoReturn ? "Its macro never comes back" : t.Step == f.StuckAt ? "It waits there forever" : "It waits forever at #" + (f.StuckAt + 1);
                return;
            }
            int loop = EndlessLoop(t, st, sh, normal, f);
            if (loop >= 0)
            {
                t.Grade = Grade.Bad;
                t.StuckAt = loop;
                bool own = st[loop].Kind == StepKind.Block && (Logic.BT(st[loop]) == BlockType.While || Logic.BT(st[loop]) == BlockType.Until) && st[loop].Ms <= 0;
                t.CanLimit = own;
                t.Result = loop == t.Step ? "It goes round and round here" : "It stays in the loop at #" + (loop + 1);
                return;
            }
            if (f.EndsBy.Length > 0 && (normal.EndsBy.Length == 0 || f.EndsAfterMs < normal.EndsAfterMs * 0.6)) { t.Grade = Grade.Note; t.Result = "The macro stops"; return; }
            double more = f.AvgMs - normal.AvgMs;
            if (f.Rounds > 0 && normal.Rounds > 0 && more > 3000 && f.AvgMs > normal.AvgMs * 3)
            {
                t.Grade = Grade.Note;
                t.Result = "It goes on, " + (f.AvgMs / Math.Max(1, normal.AvgMs)).ToString("0") + "× slower";
                return;
            }
            bool caught = t.Step >= 0 && !t.Yes && Waits(st[t.Step]) && InTry(st, sh, t.Step);
            string slower = f.Rounds > 0 && normal.Rounds > 0 && more > 500 ? ", +" + MacroEstimate.Text(more) + " a round" : "";
            t.Result = caught ? "Its Try catches it" + slower : t.Step >= 0 && !t.Yes && Waits(st[t.Step]) && st[t.Step].Ms > 0 ? "It gives up and goes on" + slower : "It goes on" + slower;
        }

        static bool Waits(MacroStep s) { return s.Kind == StepKind.WaitColor || s.Kind == StepKind.WaitImage || s.Kind == StepKind.WaitWindow || s.Kind == StepKind.FindAny; }

        static bool InTry(MacroStep[] st, Shape sh, int i)
        {
            for (int p = sh.Parent[i], from = i; p >= 0; from = p, p = sh.Parent[p])
                if (Logic.BT(st[p]) == BlockType.Try && (sh.Br[p].Count == 0 || from < sh.Br[p][0])) return true;
            return false;
        }

        /// <summary>The loop it never gets out of when this goes wrong, or -1. (A macro that's one endless loop anyway is fine.)</summary>
        static int EndlessLoop(Case t, MacroStep[] st, Shape sh, FlowForecast normal, FlowForecast f)
        {
            if (f.NeverEnds && !normal.NeverEnds)
            {
                // the innermost loop that keeps going: the one with the most laps
                int best = -1;
                for (int i = 0; i < st.Length; i++)
                    if (sh.IsOpener(i) && Logic.IsLoop(Logic.BT(st[i])) && f.Stats.Runs[i] > 0 && Laps(f, sh, i) > (best < 0 ? 0 : Laps(f, sh, best) * 1.5)) best = i;
                return best >= 0 ? best : t.Step >= 0 ? t.Step : Math.Max(0, f.LoopAt);
            }
            if (!normal.NeverEnds || t.Step < 0) return -1;
            // it loops for good anyway: look for a loop inside that never lets the rest run again
            for (int i = 0; i < st.Length; i++)
            {
                if (!sh.IsOpener(i) || (Logic.BT(st[i]) != BlockType.While && Logic.BT(st[i]) != BlockType.Until)) continue;
                bool holds = i == t.Step || (t.Step > i && t.Step < sh.End[i]);
                if (!holds) continue;
                int was = 0, now = 0;
                for (int k = 0; k < st.Length; k++)
                {
                    if (k >= i && k <= sh.End[i]) continue;
                    if (st[k].Kind == StepKind.End || st[k].Kind == StepKind.Branch) continue;
                    if (sh.IsOpener(k) && k < i && sh.End[k] > i) continue;   // the loop around it
                    was = Math.Max(was, normal.Stats.Runs[k]);
                    now = Math.Max(now, f.Stats.Runs[k]);
                }
                if (was >= 6 && now <= 1 && Laps(f, sh, i) > 50) return i;
            }
            return -1;
        }

        static int Laps(FlowForecast f, Shape sh, int o)
        {
            int m = 0;
            for (int k = o + 1; k < Math.Min(f.Stats.Runs.Length, sh.End[o]); k++) if (sh.Parent[k] == o) m = Math.Max(m, f.Stats.Runs[k]);
            return m;
        }
    }

    /// <summary>One thing that could be better in a macro, and what a click does about it.</summary>
    class FlowTip
    {
        public int Step = -1;
        public string Text = "", Why = "", Fix = "";
        /// <summary>Changes the list (and steps in it). Null: nothing to click, just good to know.</summary>
        public Action<List<MacroStep>> Apply;
        /// <summary>The macro does the same afterwards: "Fix all" may do it.</summary>
        public bool Safe;
        public bool Bad;        // a real problem, not just an idea
    }

    static class FlowTune
    {
        /// <param name="checks">What Check for problems found.</param>
        /// <param name="recorded">A picture saved by a recording (for the loop finder).</param>
        /// <param name="actionName">A free name for a new Action.</param>
        public static List<FlowTip> Find(List<MacroStep> st, FlowForecast f, FlowSim.Options opt, IEnumerable<LogicProblem> checks, Func<string, bool> recorded, float scale, string actionName)
        {
            var tips = new List<FlowTip>();
            if (st.Count == 0) return tips;
            var sh = Logic.Build(st);
            tips.AddRange(Known(checks));
            if (sh.Problems.Any(p => p.Error)) return tips;   // blocks are broken: fix that first
            bool jumps = st.Any(s => (s.IsJump && s.Target > 0) || (s.Kind == StepKind.FindAny && s.Branches().Any(b => b.Target > 0)));

            // waits that can last forever
            for (int i = 0; i < st.Count; i++)
            {
                if (!FlowLab.NoLimit(st[i]) || InOff(st, sh, i)) continue;
                double seen;
                opt.SeenMs.TryGetValue(i, out seen);
                int k = i, ms = FlowLab.LimitFor(seen);
                tips.Add(new FlowTip { Step = i, Text = "It can wait forever", Why = "With a limit it goes on", Fix = "Limit " + Minutes(ms), Apply = l => l[k].Ms = ms });
            }

            tips.AddRange(Pauses(st));

            // a repeat that could be a loop, or the same steps in two places
            LoopFound loop = jumps ? null : LoopFinder.Find(st, recorded, scale);
            if (loop != null)
            {
                var found = loop;
                int now = found.Before.Count + found.Lap.Count + found.After.Count + 2;
                if (now < st.Count)
                    tips.Add(new FlowTip
                    {
                        Step = Math.Min(st.Count - 1, loop.Before.Count), Text = "The same thing " + loop.Laps + " times in a row", Why = st.Count + " steps would become " + now, Fix = "Loop it",
                        Apply = l => { var t = found.Build(false); l.Clear(); l.AddRange(t); }
                    });
            }
            else if (!jumps && !string.IsNullOrEmpty(actionName))
            {
                var twice = SameTwice(st, sh);
                if (twice != null)
                {
                    int len = twice.Item1; var at = twice.Item2;
                    int now = st.Count - at.Count * len + at.Count + len + 2;
                    if (now < st.Count)
                        tips.Add(new FlowTip
                        {
                            Step = at[1], Text = "The same " + len + " steps as at #" + (at[0] + 1), Why = "As an Action you'd change them in one place", Fix = "Make Action",
                            Apply = l => MakeAction(l, len, at, actionName)
                        });
                }
            }

            // time that could be saved
            if (f != null && f.Rounds > 0 && f.Stats.Total > 0)
            {
                int slow = -1; double most = 0;
                for (int i = 0; i < st.Count; i++)
                {
                    if (st[i].Kind != StepKind.Wait || st[i].Off || f.Stats.Runs[i] == 0) continue;
                    double share = f.Stats.Ms[i] / f.Stats.Total;
                    int nx = i + 1;
                    if (st[i].Ms >= 300 && share >= 0.03 && nx < st.Count && !st[nx].Off && Looks(st[nx]))
                    {
                        int k = i;
                        tips.Add(new FlowTip
                        {
                            Step = i, Text = "This wait may not be needed", Why = "#" + (nx + 1) + " waits by itself: -" + MacroEstimate.Text(f.Stats.Ms[i] / f.Stats.Rounds) + " a round", Fix = "Turn off",
                            Apply = l => l[k].Off = true
                        });
                    }
                    else if (share > most) { most = share; slow = i; }
                }
                if (most >= 0.25 && f.AvgMs > 500)
                {
                    double per = f.Stats.Ms[slow] / f.Stats.Rounds, faster = f.AvgMs - per * 0.2;
                    tips.Add(new FlowTip { Step = slow, Text = "This wait is " + Math.Round(most * 100) + "% of a round", Why = "20% shorter: +" + FlowLab.Num(Math.Round(3600000 / faster - f.RoundsPerHour, 1)) + " rounds an hour" });
                }
                double gaps = 0, sp = opt.Speed > 0.05 ? opt.Speed : 1;
                for (int i = 0; i < st.Count; i++) if (!Logic.IsLogic(st[i].Kind) && !st[i].Off) gaps += f.Stats.Runs[i] * opt.GapMs / sp;
                if (gaps / f.Stats.Total >= 0.2) tips.Add(new FlowTip { Text = "Pauses between steps: " + Math.Round(100 * gaps / f.Stats.Total) + "% of the time", Why = "Macro tab > Playback makes them shorter" });
            }
            return tips.OrderByDescending(t => t.Bad).ThenByDescending(t => t.Apply != null).ToList();
        }

        /// <summary>Only what "do the safe ones" may do (no ghost runs, so it's quick enough to look again after each fix).</summary>
        public static List<FlowTip> Quick(List<MacroStep> st, IEnumerable<LogicProblem> checks)
        {
            var tips = Known(checks);
            if (!Logic.Build(st).Problems.Any(p => p.Error)) tips.AddRange(Pauses(st));
            return tips.Where(t => t.Safe).ToList();
        }

        /// <summary>What Check for problems found, as tips.</summary>
        static List<FlowTip> Known(IEnumerable<LogicProblem> checks)
        {
            var tips = new List<FlowTip>();
            foreach (var p in checks ?? new LogicProblem[0])
            {
                string t = p.Text;
                string pre = "Step " + (p.Step + 1) + ": ";
                if (p.Step >= 0 && t.StartsWith(pre)) t = t.Substring(pre.Length);
                if (t.Length > 0) t = char.ToUpperInvariant(t[0]) + t.Substring(1);
                tips.Add(new FlowTip { Step = p.Step, Text = t, Fix = p.Apply == null ? "" : p.Fix, Apply = p.Apply, Safe = p.Apply != null && !p.Error, Bad = p.Error });
            }
            return tips;
        }

        static List<FlowTip> Pauses(List<MacroStep> st)
        {
            var tips = new List<FlowTip>();
            // two pauses in a row
            if (!st.Any(s => s.Kind == StepKind.Block && Logic.BT(s) == BlockType.Whenever))   // those look between steps: fewer steps, fewer looks
                for (int i = 0; i + 1 < st.Count; i++)
                {
                    if (!CanMerge(st, i)) continue;
                    int k = i;
                    tips.Add(new FlowTip { Step = i, Text = "Two waits in a row", Why = "One wait does the same", Fix = "Merge", Safe = true, Apply = l => Merge(l, k) });
                    i++;
                }
            return tips;
        }

        static string Minutes(int ms) { return ms < 3600000 ? ms / 60000 + " min" : "1 h"; }

        static bool InOff(IList<MacroStep> st, Shape sh, int i)
        {
            for (int p = sh.Parent[i]; p >= 0; p = sh.Parent[p]) if (st[p].Off) return true;
            return false;
        }

        /// <summary>It waits for something on the screen by itself.</summary>
        static bool Looks(MacroStep s)
        {
            return (s.Kind == StepKind.WaitImage || s.Kind == StepKind.WaitColor || s.Kind == StepKind.WaitWindow) ? s.Button == 0 || (s.Kind == StepKind.WaitWindow && s.Button == 1) : s.Kind == StepKind.FindAny;
        }

        const int LongestWait = 3600000;

        static bool CanMerge(IList<MacroStep> st, int i)
        {
            MacroStep a = st[i], b = st[i + 1];
            if (a.Kind != StepKind.Wait || b.Kind != StepKind.Wait || a.Off || b.Off || !string.IsNullOrEmpty(b.Note)) return false;
            if ((long)Math.Max(a.Ms, a.Ms2) + Math.Max(b.Ms, b.Ms2) > LongestWait) return false;
            int no = i + 2;   // the second one's number
            return !st.Any(s => (s.IsJump && s.Target == no) || (s.Kind == StepKind.FindAny && s.Branches().Any(x => x.Target == no)));
        }

        static void Merge(List<MacroStep> l, int i)
        {
            MacroStep a = l[i], b = l[i + 1];
            bool random = a.Ms2 > a.Ms || b.Ms2 > b.Ms;
            int most = Math.Max(a.Ms, a.Ms2) + Math.Max(b.Ms, b.Ms2);
            a.Ms += b.Ms;
            a.Ms2 = random ? most : a.Ms2 > 0 ? a.Ms : 0;
            l.RemoveAt(i + 1);
        }

        /// <summary>Does every safe fix, one after the other (each one is looked for again, because the steps move).</summary>
        public static int FixAll(List<MacroStep> l, Func<List<MacroStep>, IEnumerable<FlowTip>> find)
        {
            int n = 0;
            for (; n < 200; n++)
            {
                var t = find(l).FirstOrDefault(x => x.Safe && x.Apply != null);
                if (t == null) break;
                string was = Settings.StepsText(l);
                t.Apply(l);
                if (Settings.StepsText(l) == was) break;   // it can't be fixed this way
            }
            return n;
        }

        // ---- the same steps in two places

        /// <summary>The longest run of steps that's in the macro at least twice (not one right after the other), and where.</summary>
        static Tuple<int, List<int>> SameTwice(List<MacroStep> st, Shape sh)
        {
            int n = st.Count;
            if (n < 8) return null;
            var key = st.Select(s => Settings.StepsText(new List<MacroStep> { s })).ToArray();
            var same = new int[n + 1, n + 1];
            Tuple<int, List<int>> best = null; int bestSaved = 0;
            var tried = new HashSet<string>();
            for (int i = n - 1; i >= 0; i--)
                for (int j = n - 1; j > i; j--) same[i, j] = key[i] == key[j] ? same[i + 1, j + 1] + 1 : 0;
            for (int i = 0; i < n; i++)
                for (int j = i + 3; j < n; j++)
                {
                    int len = Whole(st, sh, i, Math.Min(same[i, j], j - i));
                    if (len < 3 || Whole(st, sh, j, len) != len) continue;
                    if (st.Skip(i).Take(len).Count(s => s.Kind != StepKind.Wait && s.Kind != StepKind.End && s.Kind != StepKind.Branch) < 2) continue;
                    if (!tried.Add(i + ":" + len)) continue;
                    var at = new List<int> { i };
                    for (int k = i + len; k + len <= n; k++) if (same[i, k] >= len && Whole(st, sh, k, len) == len) { at.Add(k); k += len - 1; }
                    if (at.Count < 2 || Enumerable.Range(1, at.Count - 1).All(k => at[k] == at[k - 1] + len)) continue;   // one after the other is a loop
                    int saved = at.Count * len - at.Count - len - 2;
                    if (saved > bestSaved) { bestSaved = saved; best = Tuple.Create(len, at); }
                }
            return best;
        }

        /// <summary>How many of the len steps from i can move into an Action: whole blocks, and nothing that belongs to a loop outside.</summary>
        static int Whole(List<MacroStep> st, Shape sh, int i, int len)
        {
            int ok = 0;
            for (int k = i; k < i + len; k++)
            {
                var s = st[k];
                if (sh.IsOpener(k))
                {
                    if (Logic.BT(s) == BlockType.Action || Logic.BT(s) == BlockType.Whenever || sh.End[k] >= i + len) break;
                }
                else if ((s.Kind == StepKind.End || s.Kind == StepKind.Branch) && sh.Open[k] < i) break;
                if (s.Kind == StepKind.Jump)
                {
                    var jt = Logic.JT(s);
                    bool inside = false;
                    for (int p = sh.Parent[k]; p >= i && !inside; p = sh.Parent[p]) inside = Logic.IsLoop(Logic.BT(st[p]));
                    if (jt == JumpType.Return || ((jt == JumpType.Break || jt == JumpType.Next) && !inside)) break;
                }
                if (sh.Parent[k] == sh.Parent[i] && s.Kind != StepKind.Branch && !(sh.IsOpener(k))) ok = k - i + 1;   // a whole block ends at its End
            }
            return ok;
        }

        static void MakeAction(List<MacroStep> l, int len, List<int> at, string name)
        {
            var body = l.GetRange(at[0], len);
            foreach (int k in at.OrderByDescending(x => x))
            {
                l.RemoveRange(k, len);
                l.Insert(k, new MacroStep { Kind = StepKind.Call, Text = name });
            }
            var blk = Logic.NewBlock(BlockType.Action);
            blk[0].Text = name;
            l.Add(blk[0]);
            l.AddRange(body);
            l.Add(blk[blk.Count - 1]);
        }
    }

    /// <summary>How long until a variable, the rounds or the clicks get to a number.</summary>
    class FlowGoal
    {
        public string Name = "";      // a variable, or "rounds" / "clicks"
        public double Target;
        public double Ms = -1;        // about how long it takes (-1: it never gets there)
        public string Never = "";     // why not
        public double Best;           // the closest it got

        /// <summary>Reads "gold 10000", "gold >= 10,000", "500 rounds".</summary>
        public static bool TryParse(string text, out string name, out double target, out string error)
        {
            name = ""; target = 0; error = null;
            var m = System.Text.RegularExpressions.Regex.Match((text ?? "").Trim(), @"^([\p{L}_][\p{L}\p{N}_]*)\s*(?:[<>]?=|[<>:]|\s)\s*(-?[\d., ]*\d)\s*([kKmM]?)$");
            string num = null, mul = "";
            if (m.Success) { name = m.Groups[1].Value; num = m.Groups[2].Value; mul = m.Groups[3].Value; }
            else
            {
                m = System.Text.RegularExpressions.Regex.Match((text ?? "").Trim(), @"^(-?[\d., ]*\d)\s*([kKmM]?)\s+([\p{L}_][\p{L}\p{N}_]*)$");
                if (m.Success) { num = m.Groups[1].Value; mul = m.Groups[2].Value; name = m.Groups[3].Value; }
            }
            if (num == null || !Number(num, out target)) { error = "Type a name and a number, like gold 10000 or rounds 500"; return false; }
            if (mul.ToLowerInvariant() == "k") target *= 1000; else if (mul.ToLowerInvariant() == "m") target *= 1000000;
            string n = name.ToLowerInvariant();
            if (n == "round" || n == "rounds") name = "rounds";
            else if (n == "click" || n == "clicks") name = "clicks";
            return true;
        }

        /// <summary>"10,000", "10.000", "10 000", "2.5", "2,5": three digits after the last mark mean thousands.</summary>
        static bool Number(string s, out double v)
        {
            s = s.Replace(" ", "");
            int last = Math.Max(s.LastIndexOf('.'), s.LastIndexOf(','));
            string cents = "";
            if (last >= 0 && (s.Length - last - 1 != 3 || s.TrimStart('-').StartsWith("0"))) { cents = "." + s.Substring(last + 1); s = s.Substring(0, last); }
            return double.TryParse(s.Replace(",", "").Replace(".", "") + cents, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        public string Text { get { return Name + " " + FlowLab.Num(Target); } }

        public static FlowGoal Run(MacroStep[] st, FlowSim.Options opt, string name, double target, int budgetMs = 250)
        {
            var g = new FlowGoal { Name = name, Target = target };
            if (st.Length == 0) { g.Never = "the macro has no steps"; return g; }
            Func<FlowSim, double> now = s =>
            {
                if (name == "rounds") return s.Rounds;
                if (name == "clicks") return s.Actions;
                double v;
                return s.VarsNow.TryGetValue(name, out v) ? v : 0;
            };
            double start;
            if (name == "rounds" || name == "clicks" || opt.Vars == null || !opt.Vars.TryGetValue(name, out start)) start = 0;
            bool up = target >= start;
            var times = new List<double>();
            string never = null; double best = start;
            const int Runs = 5;
            for (int run = 0; run < Runs; run++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var sim = new FlowSim(st, opt, 11 + run * 7919, false);
                double top = start;                                  // the closest to the goal so far
                var marks = new List<KeyValuePair<double, double>>();   // time -> top, thinned out as it grows
                int every = 1, k = 0;
                bool there = now(sim) == target;
                while (!there && k++ < 3000000 && ((k & 127) != 0 || sw.ElapsedMilliseconds < budgetMs / Runs))
                {
                    if (!sim.Next()) break;
                    double v = now(sim);
                    if (up ? v > top : v < top) top = v;
                    if (up ? top >= target : top <= target) { there = true; break; }
                    if (k % every == 0)
                    {
                        marks.Add(new KeyValuePair<double, double>(sim.Now, top));
                        if (marks.Count >= 512) { marks = marks.Where((x, i) => i % 2 == 1).ToList(); every *= 2; }
                    }
                }
                if (up ? top > best : top < best) best = top;
                if (there) { times.Add(sim.Now); continue; }
                if (sim.Over) { never = sim.StuckAt >= 0 ? "the macro gets stuck first" : "the macro ends first"; continue; }
                // not yet: it goes on as fast as in the second half
                var half = marks.Count == 0 ? default(KeyValuePair<double, double>) : marks[marks.Count / 2];
                double gain = top - half.Value, time = sim.Now - half.Key;
                if (marks.Count < 4 || time <= 0 || Math.Abs(gain) < 1e-9) { never = best == start ? "it doesn't " + (up ? "go up" : "go down") : "it stops " + (up ? "going up" : "going down"); continue; }
                times.Add(sim.Now + (target - top) / gain * time);
            }
            g.Best = best;
            if (times.Count * 2 > Runs) { times.Sort(); g.Ms = times[times.Count / 2]; }
            else g.Never = never ?? "";
            return g;
        }
    }

    /// <summary>What's different in a macro since another version of it.</summary>
    class FlowDiff
    {
        public enum Kind { New = 0, Changed = 1, Moved = 2 }
        public struct Mark { public Kind Kind; public int Was; }

        /// <summary>By step of the macro now: new, changed (Was: its old number), or moved.</summary>
        public readonly Dictionary<int, Mark> Marks = new Dictionary<int, Mark>();
        /// <summary>Steps of the old version that are gone.</summary>
        public readonly List<int> Gone = new List<int>();
        /// <summary>Old step -> step now.</summary>
        public readonly Dictionary<int, int> Where = new Dictionary<int, int>();

        static bool Row(MacroStep s) { return s.Kind == StepKind.End || (s.Kind == StepKind.Branch && Logic.RT(s) != BranchType.ElseIf); }

        /// <summary>A step in one line of text, without the step numbers it jumps to (those move by themselves).</summary>
        static string Key(MacroStep s)
        {
            if (s.Kind == StepKind.FindAny)
            {
                s = s.Clone();
                s.SetBranches(s.Branches().Select(b => new Branch { Name = b.Name, Target = b.Target > 0 ? 1 : 0, Goto = "" }));
            }
            else if (s.IsJump) { s = s.Clone(); s.Target = 0; }
            return Settings.StepsText(new List<MacroStep> { s });
        }

        static IEnumerable<int> Targets(MacroStep s)
        {
            if (s.IsJump) return new[] { s.Target - 1 };
            return s.Kind == StepKind.FindAny ? s.Branches().Where(b => b.Target > 0).Select(b => b.Target - 1) : new int[0];
        }

        public static FlowDiff Of(List<MacroStep> old, List<MacroStep> now)
        {
            var d = new FlowDiff();
            string[] a = old.Select(Key).ToArray(), b = now.Select(Key).ToArray();
            var pairs = Match(a, b, (i, j) => old[i].Kind == now[j].Kind && old[i].Button == now[j].Button || (old[i].Kind == now[j].Kind && !Logic.IsLogic(old[i].Kind)));
            foreach (var p in pairs) d.Where[p.Key] = p.Value;
            // the ones still in the same order, among those that didn't change
            var stay = Rising(pairs.OrderBy(p => p.Key).Select(p => p.Value).ToList());
            var back = pairs.ToDictionary(p => p.Value, p => p.Key);
            for (int j = 0; j < now.Count; j++)
            {
                if (Row(now[j])) continue;
                int i;
                if (!back.TryGetValue(j, out i)) { d.Marks[j] = new Mark { Kind = Kind.New, Was = -1 }; continue; }
                bool jump = !Targets(old[i]).Select(t => { int w; return d.Where.TryGetValue(t, out w) ? w : -1; }).SequenceEqual(Targets(now[j]));
                if (a[i] != b[j] || jump) d.Marks[j] = new Mark { Kind = Kind.Changed, Was = i };
                else if (!stay.Contains(j)) d.Marks[j] = new Mark { Kind = Kind.Moved, Was = i };
            }
            for (int i = 0; i < old.Count; i++) if (!d.Where.ContainsKey(i) && !Row(old[i])) d.Gone.Add(i);
            return d;
        }

        /// <summary>
        /// Which line of a is which in b: the same ones in the same order, then ones that moved, then (between two that
        /// stayed, so close by) ones that were edited.
        /// </summary>
        public static Dictionary<int, int> Match(string[] a, string[] b, Func<int, int, bool> edited)
        {
            var map = new Dictionary<int, int>();
            var len = new int[a.Length + 1, b.Length + 1];
            for (int i = a.Length - 1; i >= 0; i--)
                for (int j = b.Length - 1; j >= 0; j--)
                    len[i, j] = a[i] == b[j] ? len[i + 1, j + 1] + 1 : Math.Max(len[i + 1, j], len[i, j + 1]);
            var freeA = new List<int>(); var freeB = new List<int>();
            int x = 0, y = 0;
            while (x < a.Length || y < b.Length)
            {
                if (x < a.Length && y < b.Length && a[x] == b[y]) map[x++] = y++;
                else if (y >= b.Length || (x < a.Length && len[x + 1, y] >= len[x, y + 1])) freeA.Add(x++);
                else freeB.Add(y++);
            }
            // edited in place: both free, between the same two neighbours
            Func<int, int> gapA = i => { for (int k = i - 1; k >= 0; k--) { int w; if (map.TryGetValue(k, out w)) return w; } return -1; };
            Func<int, int> gapB = j => { for (int k = j - 1; k >= 0; k--) if (!freeB.Contains(k)) return k; return -1; };
            var spotB = freeB.ToDictionary(j => j, gapB);
            var late = new List<KeyValuePair<int, int>>();
            foreach (int i in freeA.ToList())
            {
                int g = gapA(i), j = freeB.FindIndex(k => b[k] == a[i]);
                if (j < 0) j = freeB.FindIndex(k => spotB[k] == g && edited(i, k));
                if (j < 0) continue;
                late.Add(new KeyValuePair<int, int>(i, freeB[j]));
                freeA.Remove(i); freeB.RemoveAt(j);
                spotB = spotB.Where(kv => freeB.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            }
            foreach (var kv in late) map[kv.Key] = kv.Value;
            return map;
        }

        /// <summary>The longest part of a list that only goes up (its values).</summary>
        static HashSet<int> Rising(List<int> v)
        {
            int n = v.Count;
            var best = new int[n]; var prev = new int[n];
            int end = -1;
            for (int i = 0; i < n; i++)
            {
                best[i] = 1; prev[i] = -1;
                for (int k = 0; k < i; k++) if (v[k] < v[i] && best[k] + 1 > best[i]) { best[i] = best[k] + 1; prev[i] = k; }
                if (end < 0 || best[i] > best[end]) end = i;
            }
            var set = new HashSet<int>();
            for (; end >= 0; end = prev[end]) set.Add(v[end]);
            return set;
        }
    }
}
