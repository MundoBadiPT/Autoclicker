using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AC
{
    /// <summary>One point of a run: a copy of the point and where it is in the list.</summary>
    class SeqItem
    {
        public ClickPoint P;
        public int Index;
        public bool Inner;            // it's in a sequence another point plays (Index is that point's)
        public List<SeqBlock> Sub;    // Kind 6: the sequence it plays (its points all carry this point's Index)
        public int SubOrder, SubGap;  // ...that sequence's own order and pause between rounds
        // the run's own notes (each run works on fresh copies)
        public double LastAt = -1;    // own clock: when it played last (ms since the start)
        public long Plays;            // Kind 6: how often it was played
        public Template Look;         // its picture, when it looks for it
        public bool LookTried;
        public Point? Seen;           // where its picture was last, from its usual spot
        public SeqMore More;          // Kind 6: that sequence plays on the beat
        public bool Playing;          // Kind 6 on the beat grid: it's still at it
        public int PaceMiss;          // smart waits: how often in a row its button never showed up
    }

    /// <summary>
    /// A part of a round: a group (its points, played Repeat times) or one point on its own (Index -1).
    /// Groups keep their own order when the round is shuffled or turned around.
    /// </summary>
    class SeqBlock
    {
        public int Index = -1;        // the group's row, -1 for a point on its own
        public int Repeat = 1, Every = 1, EverySec, Chance = 100, AfterMs;
        public int When;              // 0 in its turn, 1 at the start, 2 at the end, 3 alongside
        public ClickPoint Group;      // the group's own settings: how it plays its points, the key it holds, its color (null: a point on its own)
        public double LastAt = -1;    // own clock: when it played last
        public long Turns;            // takes turns: how many it played
        public readonly List<SeqItem> Items = new List<SeqItem>();

        public int Play { get { return Group == null ? 0 : Group.Play; } }
        /// <summary>Plays again and again until its color shows (or changes).</summary>
        public bool Until { get { return Group != null && (Group.ColorMode == 1 || Group.ColorMode == 2); } }
    }

    /// <summary>What one row did in a run, for the report.</summary>
    class SeqStat
    {
        public long Plays, Skips;     // left out: not its round, its chance, its "only if"
        public long Misses;           // its color or its picture didn't show up in time
        public double WaitedMs;       // waiting for its color or its picture
        public double TimeMs;         // all of it: doing it, its waits, and waiting
        public long Found;            // its picture was found somewhere...
        public double MovedX, MovedY; // ...this far from its spot (the last time)
        public long Jumps;            // found somewhere else than the time before
        public double LongestMs;      // the longest it waited for them
        public double SavedMs;        // smart waits: how much of the wait before it wasn't needed
        public long Late;             // on the beat grid: steps left out because something before them took too long
        public SeqStat Clone() { return (SeqStat)MemberwiseClone(); }
    }

    static partial class ClickEngine
    {
        /// <summary>Round number being played (1 = the first), for the progress line.</summary>
        public static long SeqRound { get { return Interlocked.Read(ref rounds) + 1; } }

        static volatile int[] sideRows = new int[0];
        /// <summary>The rows that are playing alongside right now.</summary>
        public static int[] SideRows { get { return sideRows; } }

        static readonly object seqStatLock = new object();
        static Dictionary<int, SeqStat> seqStats = new Dictionary<int, SeqStat>();
        /// <summary>What each row did in the last sequence run (a copy).</summary>
        public static Dictionary<int, SeqStat> SeqStats { get { lock (seqStatLock) return seqStats.ToDictionary(k => k.Key, k => k.Value.Clone()); } }

        static void SeqLoop(ClickJob job)
        {
            lock (seqStatLock) seqStats = new Dictionary<int, SeqStat>();
            sideRows = new int[0];
            var p = new SeqPlayer(job);
            try { p.Run(); }
            finally { if (Mine) { sideRows = new int[0]; beatNow = null; beatSheet = null; comboNow = null; comboNext = null; } }
        }

        /// <summary>One line of play: the rounds, or a part that plays alongside them.</summary>
        sealed class SeqTrack
        {
            public bool Main;
            public double Next;                 // when it goes on (ms on the player's clock)
            public IEnumerator<double> Steps;
            public int Row = -1;                // the row it plays now
            public bool Did;                    // the part that just ended did something
            public bool LeaveRound;             // a color didn't show up: leave out the rest of this round
            public bool Owes;                   // smart waits: the wait after the last point is still to come (until Next)
            public bool OnGrid;                 // plays the beat grid: it keeps its beat, whatever holds it up
            public SeqTrack Combo;              // it's part of this combo
            public double Paused;               // time it stood still for a combo
        }

        /// <summary>
        /// Plays a sequence: rounds of points in the chosen order, with a part at the start, a part at the end, and
        /// parts that play alongside. Each part is a line of steps that says when it wants to go on; the player
        /// always takes the one that's due first. There's one mouse, so two lines never act at the very same moment,
        /// but one line's waits (and waiting for a color) never hold up another.
        /// Timing: each action gets its time slot (the Click tab's speed plus the point's wait), divided by the speed.
        /// </summary>
        sealed partial class SeqPlayer
        {
            readonly ClickJob job;
            readonly double interval, speed;
            int settle, hold, keyHold = 40;               // smaller on a fast beat grid
            readonly Stopwatch sw = Stopwatch.StartNew();
            double lag;                                   // time spent paused: waits go on where they were
            readonly List<SeqTrack> tracks = new List<SeqTrack>();
            readonly List<ClickPoint> held = new List<ClickPoint>();   // groups holding a key right now
            List<SeqBlock> starts, main, ends, sides;
            int from;                                     // the first round starts at this row (-1 = at the top)
            ImageFinder finder;

            public SeqPlayer(ClickJob j)
            {
                job = j;
                interval = Math.Max(1.0, j.IntervalMs);
                speed = j.SeqSpeed > 0.05 ? j.SeqSpeed : 1;
                settle = (int)Math.Min(50, interval * 0.3 / speed);
                hold = j.HoldClickMs > 0 ? j.HoldClickMs : (int)Math.Min(40, interval * 0.3);
                from = j.SeqStart;
            }

            /// <summary>The time, without pauses.</summary>
            double Now { get { return sw.Elapsed.TotalMilliseconds - lag; } }

            public void Run()
            {
                SeqModel.Parts(job.Seq, out starts, out main, out ends, out sides);
                if (starts.Count + main.Count + ends.Count == 0) return;
                var first = job.Seq.SelectMany(b => b.Items).FirstOrDefault(i => i.Index >= from);
                if (!job.Rehearse && first != null && (first.P.Kind == 1 || first.P.Kind == 5)) FocusForKeys(job);
                if (job.SeqMore.Beat && main.All(b => b.When != 0)) { sides.InsertRange(0, main); main.Clear(); }   // nothing has a place on the grid
                macroRelease = () =>
                {
                    LiftWhere(d => d.Mouse);   // you may move the mouse meanwhile: that press is over
                    foreach (var d in down) Lift(d);
                    for (int i = held.Count - 1; i >= 0; i--) HoldKey(held[i], true);
                };
                macroPress = () => { foreach (var g in held) HoldKey(g, false); foreach (var d in down) Push(d); };
                var t = Add(true, x => MainSteps(x));
                bool ending = false;
                try
                {
                    while (running && tracks.Contains(t))
                    {
                        if (comboNext != null) TakeCombo();
                        // whoever is due first (the rounds go first when it's a tie). While a combo plays, only the combo
                        var go = combo ?? t;
                        foreach (var x in tracks) if (x.Combo == combo && x.Next < go.Next) go = x;
                        if (!WaitTurn(go.Next + lag)) continue;   // a combo was asked for
                        double was = sw.Elapsed.TotalMilliseconds;
                        if (PauseGate()) { lag += sw.Elapsed.TotalMilliseconds - was; continue; }
                        if (!running) break;
                        if (TimeUp())
                        {
                            // the time is over: the end part still plays, once
                            if (!running || ending || ends.Count == 0 || job.SeqTest) break;
                            hasRunFor = hasStopAt = false;
                            UpdateDeadline();
                            closing = true;
                            foreach (var x in tracks.ToList()) Drop(x);
                            closing = false;
                            ending = true;
                            t = Add(true, x => EndSteps(x));
                            t.Next = Now;
                            continue;
                        }
                        if (go.Steps.MoveNext()) go.Next = go.Steps.Current;
                        else Drop(go);
                    }
                }
                finally
                {
                    closing = true;
                    foreach (var x in tracks.ToList()) Drop(x);   // this lets go of held keys
                    macroRelease = null;
                    macroPress = null;
                    if (finder != null) finder.Dispose();
                }
            }

            /// <summary>Waits for a moment on the stopwatch. False if a combo wants to start before it.</summary>
            bool WaitTurn(double due)
            {
                while (running && !TimeUp() && !Held())
                {
                    if (comboNext != null) return false;
                    double left = due - sw.Elapsed.TotalMilliseconds;
                    if (left <= 0) break;
                    Nap.Toward(left);
                }
                return true;
            }

            /// <summary>by: the line that starts it (what a combo starts is part of the combo).</summary>
            SeqTrack Add(bool isMain, Func<SeqTrack, IEnumerable<double>> steps, SeqTrack by = null)
            {
                var t = new SeqTrack { Main = isMain, Next = isMain ? 0 : Now, Combo = by == null ? null : by.Combo };
                t.Steps = steps(t).GetEnumerator();
                tracks.Add(t);
                return t;
            }

            void Drop(SeqTrack t)
            {
                if (!tracks.Remove(t)) return;
                t.Steps.Dispose();
                if (t == combo) ComboDone();
                ShowSides();
            }

            void ShowSides() { if (Mine) sideRows = tracks.Where(x => !x.Main && x.Row >= 0).Select(x => x.Row).ToArray(); }

            /// <summary>The time for this line: a combo that held it up doesn't count.</summary>
            double Own(SeqTrack t) { return Now - t.Paused; }

            /// <summary>After an action: books the next slot (a held or slow action starts counting when it ends).</summary>
            void Book(SeqTrack t, double ms, bool fromNow)
            {
                double now = Now, w = VaryExact(ms / speed);
                if (fromNow) t.Next = now + w; else t.Next += w;
                if (now > t.Next + 250) t.Next = now;   // fell behind: don't burst to catch up
            }

            SeqStat Stat(int row)
            {
                SeqStat s;
                if (!seqStats.TryGetValue(row, out s)) seqStats[row] = s = new SeqStat();
                return s;
            }

            void Note(SeqItem it, Action<SeqStat> change) { if (!it.Inner && Mine) lock (seqStatLock) change(Stat(it.Index)); }

            // ---- the lines of play ----

            IEnumerable<double> MainSteps(SeqTrack t)
            {
                bool startsHere = from >= 0 && starts.Any(b => Has(b, from)), endsHere = from >= 0 && ends.Any(b => Has(b, from));
                if (from >= 0 && sides.Any(b => Has(b, from))) from = -1;   // "play from here" on a part that plays alongside: play it all
                if (starts.Count > 0 && (from < 0 || startsHere))
                {
                    foreach (var d in Blocks(t, starts, 1)) yield return d;
                    from = -1;
                    t.LeaveRound = false;
                }
                if (main.Count > 0 && !endsHere)
                {
                    foreach (var b in sides) { var side = b; Add(false, x => SideSteps(x, side)); }
                    if (OnBeat)
                    {
                        from = -1;
                        foreach (var d in Settle(t)) yield return d;
                        foreach (var d in BeatSteps(t, main.SelectMany(b => b.Items).ToList(), job.SeqMore, true, 0)) yield return d;
                    }
                    else foreach (var d in Rounds(t)) yield return d;
                    foreach (var x in tracks.Where(x => !x.Main).ToList()) Drop(x);
                }
                if (main.Count == 0 || endsHere) End(EndReason.Limit);   // it did all there was
                foreach (var d in EndSteps(t)) yield return d;
            }

            bool OnBeat { get { return job.SeqMore.Beat && !job.SeqTest; } }

            /// <summary>Smart waits: a wait that's still to come passes now, as long as it was set.</summary>
            IEnumerable<double> Settle(SeqTrack t) { if (t.Owes) { t.Owes = false; yield return t.Next; } }

            static bool Has(SeqBlock b, int row) { return b.Index == row || b.Items.Any(i => i.Index == row); }

            IEnumerable<double> EndSteps(SeqTrack t)
            {
                if (ends.Count == 0 || job.SeqTest) yield break;
                t.LeaveRound = false;
                if (!ends.Any(b => Has(b, from))) from = -1;
                foreach (var d in Blocks(t, ends, 1)) yield return d;
            }

            IEnumerable<double> Rounds(SeqTrack t)
            {
                // only points on their own clock, and none of them is due: that isn't a round
                bool clocksOnly = main.Any(b => b.EverySec > 0 || b.Items.Any(i => i.P.EverySec > 0)) && !main.Any(b => b.Every > 1 || b.Items.Any(i => i.P.Every > 1));
                while (running)
                {
                    long round = Interlocked.Read(ref rounds) + 1;
                    t.LeaveRound = false;
                    foreach (var d in Blocks(t, Order(main, job.SeqOrder, round, from >= 0), round)) yield return d;
                    if (!running) yield break;
                    bool played = t.Did;
                    from = -1;
                    if (played || !clocksOnly) Interlocked.Increment(ref rounds);
                    if (job.MaxRounds > 0 && ClickEngine.Rounds >= job.MaxRounds) { End(EndReason.Limit); yield break; }
                    if (!played)
                    {
                        // nothing played this round (every N, chance, own clocks): don't spin
                        foreach (var d in Settle(t)) yield return d;
                        t.Next = Now + Math.Max(1, Math.Max(job.SeqGapMs, interval) / speed);
                        yield return t.Next;
                        t.Next = Now;
                        continue;
                    }
                    if (job.SeqGapMs > 0) { Book(t, job.SeqGapMs, false); yield return t.Next; }
                }
            }

            /// <summary>A part that plays alongside: over and over, on its own time.</summary>
            IEnumerable<double> SideSteps(SeqTrack t, SeqBlock b)
            {
                var one = new List<SeqBlock> { b };
                bool clock = b.EverySec > 0 || b.Items.All(i => i.P.EverySec > 0);
                for (long n = 1; running; n++)
                {
                    t.LeaveRound = false;
                    foreach (var d in Blocks(t, one, n)) yield return d;
                    if (t.Did) continue;
                    t.Next = Now + (clock ? 20 : Math.Max(20, interval / speed));
                    yield return t.Next;
                    t.Next = Now;
                }
            }

            /// <summary>"Every 60 s": is it due? The first time it always is.</summary>
            bool Due(int everySec, double lastAt) { return everySec <= 0 || lastAt < 0 || sw.Elapsed.TotalMilliseconds - lastAt >= everySec * 1000.0; }

            bool Lucky(int chance) { return chance >= 100 || rng.Next(100) < chance; }

            /// <summary>Does its color rule hold right now? A rehearsal doesn't look at the screen.</summary>
            bool Sees(ClickPoint p)
            {
                if (job.Rehearse) return true;
                var at = Follow(p.Eye.X, p.Eye.Y);
                int c = ReadPixel(at.X, at.Y);
                bool same = ColorNear(c, p.Color, p.ColorTol);
                return c >= 0 && (p.ColorMode == 1 || p.ColorMode == 3 ? same : !same);
            }

            /// <summary>Plays these blocks once, from the start row on when there is one. Did: false if every one was left out.</summary>
            IEnumerable<double> Blocks(SeqTrack t, List<SeqBlock> blocks, long round, bool inner = false)
            {
                bool skipping = from >= 0 && t.Main && !inner, played = false;
                foreach (var b in blocks)
                {
                    if (!running || t.LeaveRound) break;
                    if (!skipping && !job.SeqTest)
                    {
                        if (b.Every > 1 && round % b.Every != 0) continue;
                        if (!Due(b.EverySec, b.LastAt)) continue;
                        if (!Lucky(b.Chance)) continue;
                        if (b.Group != null && b.Group.ColorMode > 0) foreach (var d in Settle(t)) yield return d;   // the color counts after the wait
                        if (b.Group != null && b.Group.ColorMode > 2 && !Sees(b.Group)) continue;
                    }
                    bool groupPlayed = false, until = b.Until && !job.SeqTest && !job.Rehearse, over = false;
                    double began = sw.Elapsed.TotalMilliseconds, since = Own(t), looked = double.MinValue;
                    bool holds = b.Group != null && b.Group.Holds;
                    try
                    {
                        if (holds) { held.Add(b.Group); HoldKey(b.Group, false); }
                        for (int r = 0; (until || r < Math.Max(1, b.Repeat)) && running && !t.LeaveRound && !over; r++)
                        {
                            bool pass = false;
                            foreach (var it in PassItems(b, skipping))
                            {
                                if (!running || t.LeaveRound) break;
                                if (until && !skipping && Now - looked >= 40)   // reading the screen can take a whole frame
                                {
                                    foreach (var d in Settle(t)) yield return d;
                                    looked = Now;
                                    if (Sees(b.Group)) { over = true; break; }
                                    if (b.Group.ColorWait > 0 && Own(t) - since >= b.Group.ColorWait) { over = true; Missed(t, b.Group.ColorMiss, b.Index); break; }
                                }
                                if (skipping)
                                {
                                    if (it.Index < from && b.Index != from) continue;
                                    skipping = false;
                                    from = -1;
                                }
                                foreach (var d in PlayPoint(t, it, round)) yield return d;
                                if (t.Did) { played = pass = groupPlayed = true; }
                                if (holds && running && Touches(it.P, b.Group)) HoldKey(b.Group, false);   // it let go of the same key
                            }
                            if (skipping) break;   // the start point is in a later block
                            if (until && !pass && !over && running)
                            {
                                foreach (var d in Settle(t)) yield return d;
                                t.Next = Now + Math.Max(15, interval / speed);
                                yield return t.Next;
                                t.Next = Now;
                            }
                        }
                        if (holds) foreach (var d in Settle(t)) yield return d;   // it holds its key through the last wait too
                    }
                    finally
                    {
                        if (holds) { held.Remove(b.Group); HoldKey(b.Group, true); }
                    }
                    if (groupPlayed)
                    {
                        b.LastAt = began;
                        if (b.Index >= 0 && b.Group != null) lock (seqStatLock) { if (Mine && !b.Items[0].Inner) { var s = Stat(b.Index); s.Plays++; s.TimeMs += Own(t) - since; } }
                        if (b.Index >= 0 && b.AfterMs > 0 && running) { Book(t, b.AfterMs, false); yield return t.Next; }
                    }
                }
                t.Did = played;
            }

            /// <summary>The points of a group for one time through it: all, shuffled, one at random, or the next one.</summary>
            IEnumerable<SeqItem> PassItems(SeqBlock b, bool skipping)
            {
                if (b.Play == 0 || skipping || job.SeqTest || b.Items.Count < 2) return b.Items;
                if (b.Play == 1) return Shuffled(b.Items);
                int k = b.Play == 2 ? rng.Next(b.Items.Count) : (int)(b.Turns++ % b.Items.Count);
                return new[] { b.Items[k] };
            }

            static List<T> Shuffled<T>(List<T> l)
            {
                var list = l.ToList();
                for (int k = list.Count - 1; k > 0; k--)
                {
                    int r = rng.Next(k + 1);
                    var x = list[k]; list[k] = list[r]; list[r] = x;
                }
                return list;
            }

            /// <summary>This round's blocks, in the chosen order. The round a run starts in the middle plays in order.</summary>
            List<SeqBlock> Order(List<SeqBlock> blocks, int order, long round, bool fromStart)
            {
                if (fromStart || job.SeqTest) return blocks;
                if (order == 1) return Shuffled(blocks);
                var list = blocks.ToList();
                if (order == 3 || (order == 2 && round % 2 == 0)) list.Reverse();
                return list;
            }

            /// <summary>Its color didn't come in time: stop the run, or leave out the rest of the round.</summary>
            void Missed(SeqTrack t, int what, int row)
            {
                if (what == 2) { End(EndReason.ColorMiss); running = false; }
                else if (what == 3) t.LeaveRound = true;
                if (row >= 0 && Mine) lock (seqStatLock) Stat(row).Misses++;
            }

            // ---- held keys ----

            static bool Touches(ClickPoint p, ClickPoint g) { return p.Kind == 6 || (p.Kind == 1 && ((p.Mods & g.Mods) != 0 || (p.Vk == g.Vk && p.Vk > 0))); }

            void HoldKey(ClickPoint g, bool up)
            {
                if (job.Rehearse) return;
                if (up) { if (g.Vk > 0) Key(g.Vk, true); if (g.Mods != 0) ModKeys(g.Mods, true); }
                else { if (g.Mods != 0) ModKeys(g.Mods, false); if (g.Vk > 0) Key(g.Vk, false); }
            }

            // ---- one point ----

            /// <summary>Plays one point (all its times). Did: false if it was left out.</summary>
            IEnumerable<double> PlayPoint(SeqTrack t, SeqItem it, long round)
            {
                t.Did = false;
                var p = it.P;
                if (!job.SeqTest)
                {
                    if (!Due(p.EverySec, it.LastAt)) yield break;
                    if ((p.Every > 1 && round % p.Every != 0) || !Lucky(p.Chance)) { Note(it, s => s.Skips++); yield break; }
                    if (p.ColorMode > 2)
                    {
                        foreach (var d in Settle(t)) yield return d;
                        if (!Sees(p)) { Note(it, s => s.Skips++); yield break; }
                    }
                }
                if (t.Owes) foreach (var d in Pace(t, it)) yield return d;
                if (!running) yield break;
                t.Row = it.Index;
                if (t.Main) { if (Mine) current = it.Index; } else ShowSides();
                double began = Own(t);

                // wait for its color first
                if ((p.ColorMode == 1 || p.ColorMode == 2) && !job.Rehearse)
                {
                    bool ok;
                    while (!(ok = Sees(p)) && running && !(p.ColorWait > 0 && Own(t) - began >= p.ColorWait)) yield return Now + 15;
                    if (!running) yield break;
                    double waited = Own(t) - began;
                    if (waited > 5) t.Next = Now;
                    Note(it, s => { s.WaitedMs += waited; s.LongestMs = Math.Max(s.LongestMs, waited); });
                    if (!ok)
                    {
                        Missed(t, p.ColorMiss, it.Inner ? -1 : it.Index);
                        if (p.ColorMiss != 1) { Note(it, s => s.TimeMs += waited); yield break; }
                    }
                }

                // then find its picture
                Size off = Size.Empty;
                if (p.Finds && !job.Rehearse)
                {
                    double at0 = Own(t);
                    Point? got = null;
                    if (Look(it) != null)
                        while (running && (got = FindIt(it)) == null && Own(t) - at0 < p.FindWait) yield return Now + 60;
                    if (!running) yield break;
                    double waited = Own(t) - at0;
                    if (waited > 5) t.Next = Now;
                    Note(it, s => { s.WaitedMs += waited; s.LongestMs = Math.Max(s.LongestMs, waited); });
                    if (got.HasValue)
                    {
                        off = new Size(got.Value);
                        Note(it, s => { if (s.Found++ > 0 && Math.Abs(s.MovedX - got.Value.X) + Math.Abs(s.MovedY - got.Value.Y) > 4) s.Jumps++; s.MovedX = got.Value.X; s.MovedY = got.Value.Y; });
                    }
                    else
                    {
                        Note(it, s => s.Misses++);
                        if (p.FindMiss == 0) { Note(it, s => s.TimeMs += Own(t) - began); yield break; }
                    }
                }

                it.LastAt = sw.Elapsed.TotalMilliseconds;
                int times = Math.Max(1, p.Times);
                if (p.Kind == 6)
                {
                    foreach (var d in Nested(t, it, times)) yield return d;
                    Note(it, s => { if (t.Did) s.Plays++; s.TimeMs += Own(t) - began; });
                    yield break;
                }
                for (int k = 0; k < times && running; k++)
                {
                    bool slow = Act(p, off);
                    if (!job.Rehearse) Interlocked.Increment(ref clicks);
                    double extra = 0;
                    if (k == times - 1) extra = p.WaitMax > p.ExtraMs ? p.ExtraMs + rng.NextDouble() * (p.WaitMax - p.ExtraMs) : p.ExtraMs;
                    Book(t, Gap(job, interval) + extra, slow || job.HoldClickMs > 0);
                    if (k == times - 1 && job.SeqMore.Smart && !job.SeqTest && (t.Main || t.Combo != null)) t.Owes = true;   // the next point may not need all of it
                    else yield return t.Next;
                }
                Note(it, s => { s.Plays++; s.TimeMs += Own(t) - began; });
                t.Did = true;
            }

            /// <summary>Another sequence: its start part, its rounds, its end part. What plays alongside there does so until it's over.</summary>
            IEnumerable<double> Nested(SeqTrack t, SeqItem it, int times)
            {
                t.Did = false;
                if (it.Sub == null || it.Sub.Count == 0) yield break;
                List<SeqBlock> first, rounds, last, beside;
                SeqModel.Parts(it.Sub, out first, out rounds, out last, out beside);
                bool played = false;
                var mine = new List<SeqTrack>();
                try
                {
                    foreach (var d in Blocks(t, first, 1, true)) yield return d;
                    played |= t.Did;
                    if (rounds.Count > 0) foreach (var b in beside) { var side = b; mine.Add(Add(false, x => SideSteps(x, side), t)); }
                    if (it.More != null && it.More.Beat && rounds.Count > 0)
                    {
                        foreach (var d in Settle(t)) yield return d;
                        foreach (var d in BeatSteps(t, rounds.SelectMany(b => b.Items).ToList(), it.More, false, times)) yield return d;
                        played |= t.Did;
                        rounds.Clear();
                    }
                    for (int k = 0; k < times && running && rounds.Count > 0; k++)
                    {
                        if (k > 0 && it.SubGap > 0) { Book(t, it.SubGap, false); yield return t.Next; }
                        it.Plays++;
                        t.LeaveRound = false;
                        foreach (var d in Blocks(t, Order(rounds, it.SubOrder, it.Plays, false), it.Plays, true)) yield return d;
                        played |= t.Did;
                    }
                }
                finally { foreach (var x in mine) Drop(x); }
                t.LeaveRound = false;   // its round, not ours
                foreach (var d in Blocks(t, last, 1, true)) yield return d;
                played |= t.Did;
                t.LeaveRound = false;
                if (t.Main && Mine) current = it.Index;
                var p = it.P;
                double rest = p.WaitMax > p.ExtraMs ? p.ExtraMs + rng.NextDouble() * (p.WaitMax - p.ExtraMs) : p.ExtraMs;
                if (rest > 0 && running) { Book(t, rest, false); yield return t.Next; }
                t.Did = played || rest > 0;
            }

            // ---- its picture ----

            Template Look(SeqItem it)
            {
                if (!it.LookTried) { it.LookTried = true; it.Look = PointPics.LookFor(it.P.Pic); }
                return it.Look;
            }

            const int LookLevel = 2;   // loose: light and small moving things may differ

            /// <summary>Where its picture is now, from its usual spot. Null = not there.</summary>
            Point? FindIt(SeqItem it)
            {
                var got = FindOnce(it);
                if (got.HasValue || bgHwnd != IntPtr.Zero) { if (got.HasValue) it.Seen = got; return got; }
                // the mouse may be lighting it up: move it aside and look again
                Point m;
                var usual = Follow(it.P.X, it.P.Y);
                var last = it.Seen ?? Point.Empty;
                if (!GetCursorPos(out m) || Math.Abs(m.X - usual.X - last.X) > 40 || Math.Abs(m.Y - usual.Y - last.Y) > 40) return null;
                var v = System.Windows.Forms.SystemInformation.VirtualScreen;
                int dy = m.Y + 90 < v.Bottom ? 90 : -90;
                GlideTo(m.X, m.Y + dy);
                Thread.Sleep(40);
                got = FindOnce(it);
                if (got.HasValue) it.Seen = got;
                return got;
            }

            Point? FindOnce(SeqItem it)
            {
                var pic = it.Look;
                var usual = Follow(it.P.X, it.P.Y);
                if (finder == null) finder = new ImageFinder();
                var screen = System.Windows.Forms.SystemInformation.VirtualScreen;
                var last = it.Seen ?? Point.Empty;
                // where it was last time first (a small look is quick), then all around
                var r = new Rectangle(usual.X + last.X - pic.W / 2 - 6, usual.Y + last.Y - pic.H / 2 - 6, pic.W + 12, pic.H + 12);
                for (int k = 0; k < 2; k++)
                {
                    r.Intersect(screen);
                    if (r.Width >= pic.W && r.Height >= pic.H)
                    {
                        Point hit; Template which;
                        bool ok = false;
                        try { ok = finder.Find(new[] { pic }, r, LookLevel, Exclude, out hit, out which); }
                        catch { hit = Point.Empty; }   // the screen is locked
                        if (ok)
                        {
                            var all = finder.FindAllInLast(pic, r, LookLevel, Exclude, Rectangle.Empty);
                            if (all.Count == 0) all.Add(hit);
                            var near = all.OrderBy(q => { double x = q.X - usual.X, y = q.Y - usual.Y; return x * x + y * y; }).First();
                            return new Point(near.X - usual.X, near.Y - usual.Y);
                        }
                    }
                    if (it.P.Find < 0) r = screen;
                    else r = new Rectangle(usual.X - it.P.Find - pic.W / 2, usual.Y - it.P.Find - pic.H / 2, 2 * it.P.Find + pic.W, 2 * it.P.Find + pic.H);
                }
                return null;
            }

            // ---- doing it ----

            /// <summary>Does what the point does, once (off = how far its button moved). True if it took its own time (a hold, a drag, typing).</summary>
            bool Act(ClickPoint p, Size off)
            {
                if (job.Rehearse) return false;
                switch (p.Kind)
                {
                    case 5:   // types text
                        TypeText(p.Text ?? "");
                        return true;
                    case 1:   // a key
                        KeyCombo(p.Vk, p.Mods, p.Style == 2 ? Math.Max(10, Vary(p.HoldMs)) : Vary(keyHold));
                        if (p.Style == 1 && running) { Thread.Sleep(Math.Max(20, Vary(60))); KeyCombo(p.Vk, p.Mods, Vary(keyHold)); }
                        return p.Style == 2;
                    case 2:   // a drag
                    {
                        var a = SpreadSpot(p, p.X + off.Width, p.Y + off.Height);
                        var st = new MacroStep { Kind = StepKind.Drag, Button = p.Button, X = a.X, Y = a.Y, X2 = p.X2 + (a.X - p.X), Y2 = p.Y2 + (a.Y - p.Y), Ms = Math.Max(80, (int)(p.HoldMs / Math.Max(0.1, job.SeqSpeed))) };
                        var keep = job.MacroSpeed; job.MacroSpeed = 1;
                        try { Drag(st, job); } finally { job.MacroSpeed = keep; }
                        return true;
                    }
                    case 3:   // scroll at the spot
                    {
                        var at = Jitter(Follow(p.X, p.Y) + off);
                        GoTo(at);
                        int n = Math.Max(1, Math.Abs(p.Count));
                        for (int i = 0; i < n && running; i++)
                        {
                            PauseGate();
                            if (!running) break;
                            SendWheel(p.Count < 0 ? 120 : -120);
                            if (i < n - 1) SleepI(Math.Max(10, Vary(35)));
                        }
                        return n > 2;
                    }
                    default:  // a click
                    {
                        var at = SpreadSpot(p, p.X, p.Y);
                        GoTo(Jitter(Follow(at.X, at.Y) + off));
                        bool slow = p.Style == 2;
                        PressN(p.Button, p.Style == 1 || (p.Style == 0 && job.Double), Vary(slow ? Math.Max(10, p.HoldMs) : hold));
                        return slow;
                    }
                }
            }

            void GoTo(Point at)
            {
                if (CursorAt(at.X, at.Y)) return;
                EnsureActive(at);
                GlideTo(at.X, at.Y);
                if (settle > 0) Thread.Sleep(settle);
            }
        }

        /// <summary>A random spot within the point's spread (evenly over the circle).</summary>
        static Point SpreadSpot(ClickPoint p, int x, int y)
        {
            if (p.Spread <= 0 || rng == null) return new Point(x, y);
            double a = rng.NextDouble() * Math.PI * 2, r = Math.Sqrt(rng.NextDouble()) * p.Spread;
            return new Point(x + (int)Math.Round(Math.Cos(a) * r), y + (int)Math.Round(Math.Sin(a) * r));
        }
    }
}
