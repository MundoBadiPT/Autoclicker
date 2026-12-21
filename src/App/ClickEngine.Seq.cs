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
        public List<SeqBlock> Sub;    // Kind 6: the sequence it plays (its points all carry this point's Index)
        public int SubOrder, SubGap;  // ...that sequence's own order and pause between rounds
        // the run's own notes (each run works on fresh copies)
        public double LastAt = -1;    // own clock: when it played last (ms since the start)
        public long Plays;            // Kind 6: how often it was played
    }

    /// <summary>
    /// A part of a round: a group (its points, played Repeat times) or one point on its own (Index -1).
    /// Groups keep their own order when the round is shuffled or turned around.
    /// </summary>
    class SeqBlock
    {
        public int Index = -1;        // the group's row, -1 for a point on its own
        public int Repeat = 1, Every = 1, EverySec, Chance = 100, AfterMs;
        public double LastAt = -1;    // own clock: when it played last
        public readonly List<SeqItem> Items = new List<SeqItem>();
    }

    static partial class ClickEngine
    {
        /// <summary>Round number being played (1 = the first), for the progress line.</summary>
        public static long SeqRound { get { return Interlocked.Read(ref rounds) + 1; } }

        /// <summary>
        /// The Sequence run: rounds of points (clicks, keys, drags, scrolls) in the chosen order, with every N
        /// rounds, chance, wait for color, spread, random waits and the speed. Timing works like the old loop:
        /// each action gets its time slot (the Click tab's speed plus the point's wait), divided by the speed.
        /// </summary>
        static void SeqLoop(ClickJob job)
        {
            double interval = Math.Max(1.0, job.IntervalMs);
            double speed = job.SeqSpeed > 0.05 ? job.SeqSpeed : 1;
            int settle = (int)Math.Min(50, interval * 0.3 / speed);
            int hold = job.HoldClickMs > 0 ? job.HoldClickMs : (int)Math.Min(40, interval * 0.3);
            var first = job.Seq.SelectMany(b => b.Items).FirstOrDefault(i => i.Index >= job.SeqStart);
            if (first != null && (first.P.Kind == 1 || first.P.Kind == 5)) FocusForKeys(job);
            var sw = Stopwatch.StartNew();
            double next = 0;
            int start = job.SeqStart;
            if (!job.Seq.Any(b => b.Items.Count > 0)) return;
            // only points on their own clock, and none of them is due: that isn't a round
            bool clocksOnly = job.Seq.Any(b => b.EverySec > 0 || b.Items.Any(i => i.P.EverySec > 0)) && !job.Seq.Any(b => b.Every > 1 || b.Items.Any(i => i.P.Every > 1));

            // waits until 'next', staying responsive to Stop, pause and timers
            Action waitNext = () => WaitUntil(sw, next);
            // after an action: book the next slot (a held or slow action starts counting when it ends)
            Action<double, bool> book = (ms, fromNow) =>
            {
                double now = sw.Elapsed.TotalMilliseconds;
                double w = VaryExact(ms / speed);
                if (fromNow) next = now + w; else next += w;
                if (now > next + 250) next = now;   // fell behind: don't burst to catch up
            };

            while (running && !TimeUp())
            {
                if (PauseGate()) { next = sw.Elapsed.TotalMilliseconds; if (!running) break; }
                long round = Interlocked.Read(ref rounds) + 1;
                nextRound = false;
                bool played = PlayBlocks(job, RoundOrder(job, job.Seq, job.SeqOrder, round, start >= 0), round, ref start, interval, hold, settle, sw, ref next, book, waitNext);
                if (!running || TimeUp()) break;
                start = -1;
                if (played || !clocksOnly) Interlocked.Increment(ref rounds);
                if (job.MaxRounds > 0 && Rounds >= job.MaxRounds) { End(EndReason.Limit); break; }
                if (!played)
                {
                    // nothing played this round (every N, chance, own clocks): don't spin
                    next = sw.Elapsed.TotalMilliseconds;
                    SleepI(Math.Max(1, (int)(Math.Max(job.SeqGapMs, interval) / speed)));
                    continue;
                }
                if (job.SeqGapMs > 0) { book(job.SeqGapMs, false); waitNext(); }
            }
        }

        [ThreadStatic] static bool nextRound;   // a color didn't show up: leave out the rest of this round

        /// <summary>"Every 60 s": is it due? The first time it always is.</summary>
        static bool Due(int everySec, double lastAt, double now) { return everySec <= 0 || lastAt < 0 || now - lastAt >= everySec * 1000.0; }

        /// <summary>Plays these blocks once, from the start point on when start is set. False if every one was left out.</summary>
        static bool PlayBlocks(ClickJob job, List<SeqBlock> blocks, long round, ref int start, double interval, int hold, int settle, Stopwatch sw, ref double next,
                               Action<double, bool> book, Action waitNext)
        {
            bool skipping = start >= 0, played = false;
            foreach (var b in blocks)
            {
                if (!running || nextRound || TimeUp()) break;
                if (!skipping && !job.SeqTest)
                {
                    if (b.Every > 1 && round % b.Every != 0) continue;
                    if (!Due(b.EverySec, b.LastAt, sw.Elapsed.TotalMilliseconds)) continue;
                    if (b.Chance < 100 && rng.Next(100) >= b.Chance) continue;
                }
                bool groupPlayed = false;
                double began = sw.Elapsed.TotalMilliseconds;
                for (int r = 0; r < Math.Max(1, b.Repeat) && running && !nextRound; r++)
                {
                    foreach (var it in b.Items)
                    {
                        if (!running || nextRound || TimeUp()) break;
                        if (skipping)
                        {
                            if (it.Index < start && b.Index != start) continue;
                            skipping = false;
                        }
                        if (PauseGate()) next = sw.Elapsed.TotalMilliseconds;
                        if (!running) break;
                        if (PlayPoint(job, it, round, interval, hold, settle, sw, ref next, book, waitNext)) { played = true; groupPlayed = true; }
                    }
                    if (skipping) break;   // the start point is in a later block
                }
                if (groupPlayed) b.LastAt = began;
                if (groupPlayed && b.Index >= 0 && b.AfterMs > 0 && running)
                {
                    book(b.AfterMs, false);
                    waitNext();
                }
            }
            return played;
        }

        /// <summary>This round's blocks, in the chosen order. The round a run starts in the middle plays in order.</summary>
        static List<SeqBlock> RoundOrder(ClickJob job, List<SeqBlock> blocks, int order, long round, bool fromStart)
        {
            var list = blocks.Where(b => b.Items.Count > 0).ToList();
            if (fromStart || job.SeqTest) return list;
            switch (order)
            {
                case 1:
                    for (int k = list.Count - 1; k > 0; k--)
                    {
                        int r = rng.Next(k + 1);
                        var t = list[k]; list[k] = list[r]; list[r] = t;
                    }
                    break;
                case 2: if (round % 2 == 0) list.Reverse(); break;
                case 3: list.Reverse(); break;
            }
            return list;
        }

        /// <summary>Plays one point (all its times). False if it was left out this round.</summary>
        static bool PlayPoint(ClickJob job, SeqItem it, long round, double interval, int hold, int settle, Stopwatch sw, ref double next,
                              Action<double, bool> book, Action waitNext)
        {
            var p = it.P;
            if (!job.SeqTest)
            {
                if (p.Every > 1 && round % p.Every != 0) return false;
                if (!Due(p.EverySec, it.LastAt, sw.Elapsed.TotalMilliseconds)) return false;
                if (p.Chance < 100 && rng.Next(100) >= p.Chance) return false;
            }
            current = it.Index;

            // wait for its color first
            if (p.ColorMode > 0)
            {
                var csw = Stopwatch.StartNew();
                bool ok = false;
                while (running && !TimeUp())
                {
                    if (PauseGate()) csw.Restart();
                    if (!running) break;
                    var fp = Follow(p.X, p.Y);
                    int c = ReadPixel(fp.X, fp.Y);
                    bool same = ColorNear(c, p.Color, p.ColorTol);
                    if (c >= 0 && (p.ColorMode == 1 ? same : !same)) { ok = true; break; }
                    if (p.ColorWait > 0 && csw.ElapsedMilliseconds >= p.ColorWait) break;
                    Thread.Sleep(15);
                }
                if (!running) return false;
                next = Math.Max(next, sw.Elapsed.TotalMilliseconds);
                if (!ok)
                {
                    if (p.ColorMiss == 2) { End(EndReason.ColorMiss); running = false; return false; }
                    if (p.ColorMiss == 0) return false;
                    if (p.ColorMiss == 3) { nextRound = true; return false; }
                }
            }

            it.LastAt = sw.Elapsed.TotalMilliseconds;
            bool subPlayed = false;
            int times = Math.Max(1, p.Times);
            for (int k = 0; k < times && running; k++)
            {
                if (k > 0) { waitNext(); if (PauseGate()) next = sw.Elapsed.TotalMilliseconds; if (!running || TimeUp()) break; }
                bool slow = false;
                switch (p.Kind)
                {
                    case 5:   // types text
                        TypeText(p.Text ?? "");
                        slow = true;
                        break;
                    case 6:   // another sequence, one round of it
                    {
                        if (it.Sub == null || it.Sub.Count == 0) return false;
                        if (k > 0 && it.SubGap > 0) { book(it.SubGap, false); waitNext(); }
                        it.Plays++;
                        int from = -1;
                        subPlayed |= PlayBlocks(job, RoundOrder(job, it.Sub, it.SubOrder, it.Plays, false), it.Plays, ref from, interval, hold, settle, sw, ref next, book, waitNext);
                        nextRound = false;   // its round, not ours
                        current = it.Index;
                        if (k < times - 1) continue;
                        double rest = p.WaitMax > p.ExtraMs ? p.ExtraMs + rng.NextDouble() * (p.WaitMax - p.ExtraMs) : p.ExtraMs;
                        if (rest > 0 && running) { book(rest, false); waitNext(); }
                        return subPlayed || rest > 0;
                    }
                    case 1:   // a key
                        slow = p.Style == 2;
                        KeyCombo(p.Vk, p.Mods, p.Style == 2 ? Math.Max(10, Vary(p.HoldMs)) : Vary(40));
                        if (p.Style == 1 && running) { Thread.Sleep(Math.Max(20, Vary(60))); KeyCombo(p.Vk, p.Mods, Vary(40)); }
                        break;
                    case 2:   // a drag
                    {
                        var a = SpreadSpot(p, p.X, p.Y);
                        var st = new MacroStep { Kind = StepKind.Drag, Button = p.Button, X = a.X, Y = a.Y, X2 = p.X2 + (a.X - p.X), Y2 = p.Y2 + (a.Y - p.Y), Ms = Math.Max(80, (int)(p.HoldMs / Math.Max(0.1, job.SeqSpeed))) };
                        var keep = job.MacroSpeed; job.MacroSpeed = 1;
                        try { Drag(st, job); } finally { job.MacroSpeed = keep; }
                        slow = true;
                        break;
                    }
                    case 3:   // scroll at the spot
                    {
                        var at = Jitter(Follow(p.X, p.Y));
                        if (!CursorAt(at.X, at.Y)) { EnsureActive(at); GlideTo(at.X, at.Y); if (settle > 0) Thread.Sleep(settle); }
                        int n = Math.Max(1, Math.Abs(p.Count));
                        for (int t = 0; t < n && running; t++)
                        {
                            PauseGate();
                            if (!running) break;
                            SendWheel(p.Count < 0 ? 120 : -120);
                            if (t < n - 1) SleepI(Math.Max(10, Vary(35)));
                        }
                        slow = n > 2;
                        break;
                    }
                    default:  // a click
                    {
                        var at = SpreadSpot(p, p.X, p.Y);
                        at = Jitter(Follow(at.X, at.Y));
                        if (!CursorAt(at.X, at.Y))
                        {
                            EnsureActive(at);
                            GlideTo(at.X, at.Y);
                            if (settle > 0) Thread.Sleep(settle);
                        }
                        slow = p.Style == 2;
                        PressN(p.Button, p.Style == 1 || (p.Style == 0 && job.Double), Vary(slow ? Math.Max(10, p.HoldMs) : hold));
                        break;
                    }
                }
                Interlocked.Increment(ref clicks);
                bool last = k == times - 1;
                double extra = 0;
                if (last)
                {
                    extra = p.ExtraMs;
                    if (p.WaitMax > p.ExtraMs) extra = p.ExtraMs + rng.NextDouble() * (p.WaitMax - p.ExtraMs);
                }
                book(Gap(job, interval) + extra, slow || job.HoldClickMs > 0);
                if (last) waitNext();
            }
            return true;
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
