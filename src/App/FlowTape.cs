using System;
using System.Collections.Generic;
using System.Linq;

namespace AC
{
    /// <summary>One move of a run: it reached a step (a block in the graph) at a time.</summary>
    struct FlowMove
    {
        public int Step, From, Round;   // From -1: the run started here.  Round 0 = the first
        public double At;               // ms since the run started (pauses don't count)
    }

    /// <summary>
    /// A run written down move by move, so the Circuit tab can play it back: which step, when, what each block said
    /// (TRUE, lap 2 of 5...) and every variable change. Written by a real run (ClickEngine) or a ghost run (FlowSim).
    /// </summary>
    class FlowTape
    {
        public const int Max = 20000, Cut = 5000;

        /// <summary>Something that changed at a move: a variable (Name) or a block's words (Name null, Step).</summary>
        public struct Change { public int Move, Step; public string Name, Text; public double Value; }

        public readonly List<FlowMove> Moves = new List<FlowMove>();
        public readonly List<Change> Changes = new List<Change>();
        /// <summary>What was already true before the first move kept (long runs drop their oldest moves).</summary>
        public readonly Dictionary<string, double> BaseVars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<int, string> BaseNotes = new Dictionary<int, string>();
        public double Length;       // ms: when the last move was over
        public bool Ghost;          // a ghost run: nothing was clicked
        public int Slot = -1, StepCount;
        /// <summary>What the screen looked like (null: no pictures were taken).</summary>
        public FlowFilm Film;
        public int Dropped;         // the oldest moves were let go
        // where the last change of each block and variable is, so one long move (Run macro of a macro that loops for
        // hours) keeps only the newest one instead of growing for good
        readonly Dictionary<int, int> lastNote = new Dictionary<int, int>();
        readonly Dictionary<string, int> lastSet = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public void Add(int step, double at, int round)
        {
            if (Moves.Count >= Max && !Ghost) Trim();
            Moves.Add(new FlowMove { Step = step, From = Moves.Count == 0 ? (Dropped > 0 ? 0 : -1) : Moves[Moves.Count - 1].Step, At = at, Round = round });
            if (at > Length) Length = at;
        }

        /// <summary>A block said something. Words about another block than the one it's on (a loop's next lap) show from the next move.</summary>
        public void Note(int step, string text)
        {
            int m = Moves.Count - 1;
            if (m < 0) { BaseNotes[step] = text ?? ""; return; }
            var c = new Change { Move = Moves[m].Step == step ? m : m + 1, Step = step, Text = text ?? "" };
            int at;
            if (lastNote.TryGetValue(step, out at) && Changes[at].Move == c.Move) { Changes[at] = c; return; }
            lastNote[step] = Changes.Count;
            Changes.Add(c);
        }

        public void Set(string name, double value)
        {
            if (Moves.Count == 0) { BaseVars[name] = value; return; }
            var c = new Change { Move = Moves.Count - 1, Name = name, Value = value };
            int at;
            if (lastSet.TryGetValue(name, out at) && Changes[at].Move == c.Move) { Changes[at] = c; return; }
            lastSet[name] = Changes.Count;
            Changes.Add(c);
        }

        void Trim()
        {
            Moves.RemoveRange(0, Cut);
            Dropped += Cut;
            lastNote.Clear(); lastSet.Clear();   // their places move
            int k = 0;
            for (; k < Changes.Count && Changes[k].Move < Cut; k++)
            {
                var c = Changes[k];
                if (c.Name != null) BaseVars[c.Name] = c.Value; else BaseNotes[c.Step] = c.Text;
            }
            Changes.RemoveRange(0, k);
            for (int i = 0; i < Changes.Count; i++) { var c = Changes[i]; c.Move -= Cut; Changes[i] = c; }
        }

        public double Start { get { return Moves.Count == 0 ? 0 : Moves[0].At; } }
        public double EndOf(int i) { return i + 1 < Moves.Count ? Moves[i + 1].At : Math.Max(Length, Moves[i].At); }
        public double Dur(int i) { return i < 0 || i >= Moves.Count ? 0 : Math.Max(0, EndOf(i) - Moves[i].At); }

        /// <summary>The move going on at a time (the last one that started by then).</summary>
        public int MoveAt(double ms)
        {
            int lo = 0, hi = Moves.Count - 1;
            if (hi < 0) return -1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Moves[mid].At <= ms) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        Dictionary<int, int> lastOf;
        /// <summary>The last move that was on a step (-1: it never got there). For a tape that's over.</summary>
        public int LastOf(int step)
        {
            if (lastOf == null) { lastOf = new Dictionary<int, int>(); for (int i = 0; i < Moves.Count; i++) lastOf[Moves[i].Step] = i; }
            int at;
            return lastOf.TryGetValue(step, out at) ? at : -1;
        }

        /// <summary>A variable over the run: (time, value) each time it was set.</summary>
        public List<KeyValuePair<double, double>> Series(string name)
        {
            var l = new List<KeyValuePair<double, double>>();
            double v;
            if (BaseVars.TryGetValue(name, out v)) l.Add(new KeyValuePair<double, double>(Start, v));
            foreach (var c in Changes)
                if (c.Name != null && c.Move < Moves.Count && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) l.Add(new KeyValuePair<double, double>(Moves[c.Move].At, c.Value));
            return l;
        }

        /// <summary>The variables that changed, the ones that changed most first.</summary>
        public List<string> Names() { return Changes.Where(c => c.Name != null).GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList(); }

        public FlowStats Stats()
        {
            var s = new FlowStats(StepCount) { Real = !Ghost };
            for (int i = 0; i < Moves.Count; i++)
            {
                int k = Moves[i].Step;
                if (k < 0 || k >= StepCount) continue;
                s.Hit(k, Moves[i].Round);
                s.Ms[k] += Dur(i);
            }
            s.Total = Math.Max(0, Length - Start);
            s.Rounds = Moves.Count == 0 ? 0 : Moves[Moves.Count - 1].Round - Moves[0].Round + 1;
            return s;
        }
    }

    /// <summary>What a run did, step by step: for the lenses (time, traffic, reach).</summary>
    class FlowStats
    {
        public readonly double[] Ms;
        public readonly int[] Runs, RoundHits;
        readonly int[] lastRound;
        public double Total;
        public int Rounds;
        public bool Real;

        public FlowStats(int n) { Ms = new double[n]; Runs = new int[n]; RoundHits = new int[n]; lastRound = Enumerable.Repeat(-1, n).ToArray(); }

        public void Hit(int step, int round)
        {
            Runs[step]++;
            if (lastRound[step] == round) return;
            lastRound[step] = round;
            RoundHits[step]++;
        }

        /// <summary>
        /// Rows the run passes without playing them: an Action or a Whenever ran as often as its first step did, and an
        /// Else if was checked as often as nothing above it was true.
        /// </summary>
        public void FillOpeners(IList<MacroStep> st)
        {
            var sh = Logic.Build(st);
            int n = Math.Min(st.Count, Runs.Length);
            Func<int, int> first = row =>   // the first step in the part under a row (-1: nothing in it)
            {
                int o = sh.Open[row];
                int k = row + 1;
                return o < 0 || k >= Math.Min(n, sh.End[o]) || sh.Open[k] == o ? -1 : k;
            };
            for (int i = 0; i < n; i++)
            {
                if (sh.IsOpener(i) && Logic.BT(st[i]) == BlockType.If)
                {
                    // an Else if is checked each time nothing above it was true
                    int left = Runs[i], at = i;
                    foreach (int b in sh.Br[i])
                    {
                        int f = first(at);
                        if (f >= 0) left = Math.Max(0, left - Runs[f]);
                        if (b >= n || Logic.RT(st[b]) != BranchType.ElseIf) break;
                        Runs[b] = left; RoundHits[b] = Math.Min(left, RoundHits[i]);
                        at = b;
                    }
                }
                if (!sh.IsOpener(i) || (Logic.BT(st[i]) != BlockType.Action && Logic.BT(st[i]) != BlockType.Whenever)) continue;
                int k = first(i);
                if (k >= 0) { Runs[i] = Runs[k]; RoundHits[i] = RoundHits[k]; }   // its first step runs each time it does
            }
        }
    }

    /// <summary>
    /// Plays a tape: a finished one (rewind), or one a ghost run is still writing. Keeps what the graph shows at the
    /// play head: the step, the words on the blocks, the variables and how often each wire was taken.
    /// </summary>
    class FlowPlayer
    {
        public readonly FlowTape Tape;
        public readonly FlowSim Sim;      // null: just the tape
        public bool Playing;
        /// <summary>0 = auto (every step is shown long enough to see, and long waits are cut short), or times real time.</summary>
        public double Speed;
        /// <summary>The move at the play head (-1: before the first), and how long it has been showing.</summary>
        public int At = -1;
        double shown;
        int applied;                      // how many of the tape's changes are in Notes / VarsNow
        public readonly Dictionary<int, string> Notes = new Dictionary<int, string>();
        public readonly Dictionary<string, double> VarsNow = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<long, int> Counts = new Dictionary<long, int>();
        /// <summary>Steps it stops at.</summary>
        public Func<int, bool> StopAt;
        public bool HitStop;

        public static readonly double[] Speeds = { 0, 1, 2, 5, 20, 100 };
        public string SpeedText { get { return Speed <= 0 ? "Auto" : Speed.ToString("0") + "×"; } }

        public FlowPlayer(FlowTape tape, FlowSim sim = null)
        {
            Tape = tape; Sim = sim;
            Reset();
        }

        void Reset()
        {
            At = -1; shown = 0; applied = 0;
            Notes.Clear(); VarsNow.Clear(); Counts.Clear();
            foreach (var kv in Tape.BaseNotes) Notes[kv.Key] = kv.Value;
            foreach (var kv in Tape.BaseVars) VarsNow[kv.Key] = kv.Value;
        }

        /// <summary>A ghost run writes ahead until move i is there and over (or the run ended).</summary>
        bool Ensure(int i)
        {
            if (Sim != null)
                for (int guard = 0; Tape.Moves.Count <= i + 1 && guard < 20000; guard++) if (!Sim.Next()) break;
            return i < Tape.Moves.Count;
        }

        bool Finished { get { return Sim == null || Sim.Over; } }

        /// <summary>The run is over and the head is at its end.</summary>
        public bool AtEnd { get { return At >= Tape.Moves.Count - 1 && Finished && shown >= ShowMs(At) - 0.001; } }

        double ShowMs(int i)
        {
            double d = Tape.Dur(i);
            return Speed <= 0 ? Math.Max(260, Math.Min(1200, d)) : d / Speed;
        }

        /// <summary>How far the step at the head is (0-1).</summary>
        public double Part { get { double s = ShowMs(At); return At < 0 ? 0 : s <= 0 ? 1 : Math.Min(1, shown / s); } }

        /// <summary>Where the head is, in the run's own time.</summary>
        public double Now
        {
            get
            {
                if (At < 0 || At >= Tape.Moves.Count) return Tape.Start;
                double s = ShowMs(At);
                return Tape.Moves[At].At + Tape.Dur(At) * (s <= 0 ? 1 : Math.Min(1, shown / s));
            }
        }

        void Enter(int i)
        {
            At = i;
            var m = Tape.Moves[i];
            long k = ClickEngine.HopKey(m.From, m.Step);
            int c;
            Counts.TryGetValue(k, out c);
            Counts[k] = c + 1;
            Apply();
        }

        void Apply()
        {
            // a ghost run still busy in another macro may have changed the newest ones since
            while (applied > 0 && Sim != null && Tape.Changes[applied - 1].Move >= At - 1) applied--;
            for (; applied < Tape.Changes.Count && Tape.Changes[applied].Move <= At; applied++)
            {
                var c = Tape.Changes[applied];
                if (c.Name != null) VarsNow[c.Name] = c.Value; else Notes[c.Step] = c.Text;
            }
        }

        /// <summary>Moves on by some real time. True when something changed.</summary>
        public bool Advance(double ms)
        {
            if (!Playing) return false;
            HitStop = false;
            if (At < 0)
            {
                if (!Ensure(0)) { Playing = !Finished; return true; }
                Enter(0);
                if (Stops(0)) return true;
            }
            for (int guard = 0; guard < 4000; guard++)
            {
                Ensure(At);
                double left = ShowMs(At) - shown;
                if (ms < left) { shown += ms; return true; }
                ms -= Math.Max(0, left);
                if (!Ensure(At + 1)) { shown = ShowMs(At); Playing = !Finished; return true; }   // still busy in another macro: go on next time
                shown = 0;
                Enter(At + 1);
                if (Stops(At)) return true;
            }
            return true;
        }

        bool Stops(int i)
        {
            if (StopAt == null || !StopAt(Tape.Moves[i].Step)) return false;
            Playing = false;
            HitStop = true;
            return true;
        }

        /// <summary>Goes to a move (backwards too: everything is played again up to there, without waiting).</summary>
        public void Seek(int i)
        {
            HitStop = false;
            Ensure(Math.Max(0, i));
            i = Math.Max(0, Math.Min(Tape.Moves.Count - 1, i));
            if (Tape.Moves.Count == 0) return;
            if (i < At) Reset();
            while (At < i) Enter(At + 1);
            shown = Finished && At == Tape.Moves.Count - 1 ? ShowMs(At) : 0;   // on the last step: the end
        }

        public void SeekMs(double ms)
        {
            int i = Tape.MoveAt(ms);
            if (i < 0) return;
            Seek(i);
            double d = Tape.Dur(i);
            shown = d <= 0 ? 0 : ShowMs(i) * Math.Max(0, Math.Min(1, (ms - Tape.Moves[i].At) / d));
        }

        /// <summary>To the very end of what's there.</summary>
        public void ToEnd()
        {
            if (Tape.Moves.Count == 0) return;
            Seek(Tape.Moves.Count - 1);
            shown = ShowMs(At);
        }

        /// <summary>The last moves up to the head, for the glowing trail (the newest last).</summary>
        public ClickEngine.FlowHop[] Trail(bool glow)
        {
            var list = new List<ClickEngine.FlowHop>();
            int now = Environment.TickCount;
            double ago = shown;
            for (int i = At; i >= 0 && list.Count < 6; i--)
            {
                int age = (int)Math.Min(100000, glow ? ago : (At - i) * 250);
                list.Insert(0, new ClickEngine.FlowHop { From = Tape.Moves[i].From, To = Tape.Moves[i].Step, At = unchecked(now - age) });
                if (i > 0) ago += ShowMs(i - 1);
            }
            return list.ToArray();
        }
    }
}
