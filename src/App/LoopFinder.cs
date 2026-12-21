using System;
using System.Collections.Generic;
using System.Linq;

namespace AC
{
    /// <summary>A part of a macro that does the same thing several times in a row, and the loop that can take its place.</summary>
    class LoopFound
    {
        public int Laps;            // how many times it was done
        public int Actions;         // what one lap does (its waits not counted)
        public int Spread;          // how far apart the same click was between laps, at most (pixels)
        public bool Sure;           // clicks landed close together, and the repeat is most of the steps
        public bool CanForever;     // nothing comes after it except a lap that was cut short
        public List<MacroStep> Before, Lap, After;

        /// <summary>The whole macro with the repeat as a Loop block. Forever leaves out the lap that was cut short.</summary>
        public List<MacroStep> Build(bool forever)
        {
            forever = forever && CanForever;
            var block = Logic.NewBlock(BlockType.Loop);
            block[0].Count = forever ? 0 : Laps;
            var l = Before.Select(s => s.Clone()).ToList();
            l.Add(block[0]);
            l.AddRange(Lap.Select(s => s.Clone()));
            l.Add(block[1]);
            if (!forever) l.AddRange(After.Select(s => s.Clone()));
            return l;
        }
    }

    /// <summary>
    /// Finds the part of a macro that repeats ("click, press E, click" done 5 times) so it can become one lap in a Loop.
    /// People never do the same thing exactly the same way: waits may differ freely (the lap gets the middle one), clicks
    /// may land a little apart (the lap gets the real click closest to the middle), and holds may be a bit longer or shorter.
    /// Everything else has to be the same.
    /// </summary>
    static class LoopFinder
    {
        /// <summary>Clicks this close (pixels, at 100% scale) count as the same spot without a second thought.</summary>
        public const int Near = 16;
        /// <summary>Clicks up to this far apart are still offered, but only over 3 laps or more that don't move steadily one way.</summary>
        public const int Loose = 40;

        /// <summary>A step that does something, with the plain waits right before it.</summary>
        class Act
        {
            public MacroStep S;
            public int Row, Wait;   // its row, and the ms waited before it
            public int[] Spot;      // X, Y (and X2, Y2) when they may differ a little; null = they have to be the same
        }

        class Candidate { public int Start, Size, Laps, Spread; public int Saved { get { return (Laps - 1) * Size; } } }

        static bool PlainWait(MacroStep s)
        {
            return s.Kind == StepKind.Wait && !s.Off && string.IsNullOrEmpty(s.Note) && s.Ms2 <= s.Ms;
        }

        /// <summary>Steps that steer the macro never count as part of a repeat.</summary>
        static bool Steers(MacroStep s) { return Logic.IsLogic(s.Kind) || s.IsJump || s.Kind == StepKind.FindAny; }

        /// <summary>
        /// The best repeat in the steps, or null. <paramref name="recorded"/> says if a picture was saved by a recording: each
        /// recorded click has its own, so those don't have to be the same one. <paramref name="scale"/> is the screen scale (1 = 100%).
        /// </summary>
        public static LoopFound Find(IList<MacroStep> steps, Func<string, bool> recorded = null, float scale = 1f)
        {
            if (steps == null || steps.Count < 4) return null;
            int near = (int)Math.Round(Near * Math.Max(1f, scale)), loose = (int)Math.Round(Loose * Math.Max(1f, scale));
            int tailWait;
            var acts = Acts(steps, out tailWait);
            if (acts.Count < 3) return null;
            recorded = Remember(recorded);
            var a = Best(steps, acts, tailWait, recorded, near, near);
            var b = Best(steps, acts, tailWait, recorded, near, loose);
            // a looser match only wins when it explains much more
            return a == null || (b != null && (b.Laps - 1) * b.Actions * 2 >= (a.Laps - 1) * a.Actions * 3) ? b : a;
        }

        static Func<string, bool> Remember(Func<string, bool> f)
        {
            var known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            return name =>
            {
                if (string.IsNullOrEmpty(name)) return true;   // a click with no picture goes with one that has a recorded one
                bool r;
                if (!known.TryGetValue(name, out r)) known[name] = r = f != null && f(name);
                return r;
            };
        }

        static List<Act> Acts(IList<MacroStep> steps, out int wait)
        {
            var l = new List<Act>();
            wait = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                if (PlainWait(s)) { wait += s.Ms; continue; }
                var a = new Act { S = s, Row = i, Wait = wait };
                if (s.At && (s.Kind == StepKind.Click || s.Kind == StepKind.Move)) a.Spot = new[] { s.X, s.Y };
                else if (s.At && s.Kind == StepKind.Drag) a.Spot = new[] { s.X, s.Y, s.X2, s.Y2 };
                l.Add(a);
                wait = 0;
            }
            return l;
        }

        static bool FreeLength(StepKind k) { return k == StepKind.Hold || k == StepKind.Click || k == StepKind.Drag; }

        static bool LengthOk(int min, int max) { return max - min <= 150 || max <= min * 1.5; }

        /// <summary>The same action, apart from what may differ a little (spot, length).</summary>
        static bool Alike(Act a, Act b, Func<string, bool> recorded)
        {
            MacroStep s = a.S, t = b.S;
            if (s.Kind != t.Kind || Steers(s)) return false;
            if (s.Vk != t.Vk || s.Mods != t.Mods || s.Button != t.Button || s.At != t.At || s.Count != t.Count
                || s.Color != t.Color || s.Ms2 != t.Ms2 || s.Off != t.Off || s.Target != t.Target) return false;
            if ((s.Note ?? "") != (t.Note ?? "")) return false;
            if (!FreeLength(s.Kind) && s.Ms != t.Ms) return false;
            if (a.Spot == null && (s.X != t.X || s.Y != t.Y || s.X2 != t.X2 || s.Y2 != t.Y2)) return false;
            if ((s.Text ?? "") == (t.Text ?? "")) return true;
            return s.Kind == StepKind.Click && s.At && recorded(s.Text) && recorded(t.Text);
        }

        static LoopFound Best(IList<MacroStep> steps, List<Act> acts, int tailWait, Func<string, bool> recorded, int near, int reach)
        {
            int n = acts.Count;
            Candidate best = null;
            LoopFound made = null;
            var run = new int[n + 1];
            for (int size = 1; size <= n / 2; size++)
            {
                // run[i]: how many actions from i on are like the ones 'size' further
                run[n - size] = 0;
                for (int i = n - size - 1; i >= 0; i--) run[i] = Alike(acts[i], acts[i + size], recorded) ? run[i + 1] + 1 : 0;
                for (int s = 0; s + 2 * size <= n; s++)
                {
                    int most = 1 + run[s] / size;
                    if (most < 2 || (best != null && (most - 1) * size <= best.Saved)) continue;   // can't beat the best so far
                    if (most < Fewest(size) || !Balanced(acts, s, size)) continue;
                    var c = Grow(acts, s, size, most, reach);
                    if (c == null || c.Laps < Fewest(size) || (best != null && c.Saved <= best.Saved)) continue;
                    if (c.Spread > near && (c.Laps < 3 || Drifts(acts, c, near))) continue;
                    if (c.Laps == 2)
                    {
                        // it went on for longer, but somewhere else each time: a list, not a repeat
                        int q = s;
                        while (q > 0 && run[q - 1] > 0) q--;
                        if (1 + run[q] / size > 2) continue;
                    }
                    var r = Make(steps, acts, tailWait, c, recorded, near);
                    if (r.Build(false).Count > steps.Count - 2) continue;   // a loop that saves nothing
                    best = c;
                    made = r;
                }
            }
            return made;
        }

        /// <summary>How many laps it takes to call it a repeat: a few letters or a double click aren't one.</summary>
        static int Fewest(int size) { return size == 1 ? 5 : size == 2 ? 3 : 2; }

        /// <summary>Every key a lap presses down is let go in the same lap, and it lets go of nothing it didn't press.</summary>
        static bool Balanced(List<Act> acts, int from, int size)
        {
            var down = new HashSet<int>();
            for (int i = from; i < from + size; i++)
            {
                var s = acts[i].S;
                if (s.Off) continue;
                if (s.Kind == StepKind.Down) down.Add(s.Vk);
                else if (s.Kind == StepKind.Up && !down.Remove(s.Vk)) return false;
            }
            return down.Count == 0;
        }

        /// <summary>Takes in laps for as long as every action stays close to all the laps before. Null when not even 2 fit.</summary>
        static Candidate Grow(List<Act> acts, int from, int size, int most, int reach)
        {
            var lo = new int[size][]; var hi = new int[size][];
            for (int j = 0; j < size; j++) { lo[j] = Measures(acts[from + j]); hi[j] = (int[])lo[j].Clone(); }
            int laps = 1, spread = 0;
            for (; laps < most; laps++)
            {
                var lo2 = lo.Select(x => (int[])x.Clone()).ToArray();
                var hi2 = hi.Select(x => (int[])x.Clone()).ToArray();
                int sp = spread;
                bool ok = true;
                for (int j = 0; j < size && ok; j++)
                {
                    var m = Measures(acts[from + laps * size + j]);
                    for (int f = 0; f < m.Length && ok; f++)
                    {
                        lo2[j][f] = Math.Min(lo2[j][f], m[f]);
                        hi2[j][f] = Math.Max(hi2[j][f], m[f]);
                        if (f == 0) ok = LengthOk(lo2[j][f], hi2[j][f]);
                        else { int d = hi2[j][f] - lo2[j][f]; ok = d <= reach; sp = Math.Max(sp, d); }
                    }
                }
                if (!ok) break;
                lo = lo2; hi = hi2; spread = sp;
            }
            return laps < 2 ? null : new Candidate { Start = from, Size = size, Laps = laps, Spread = spread };
        }

        /// <summary>What may differ a little: the length first, then the spot.</summary>
        static int[] Measures(Act a)
        {
            int ms = FreeLength(a.S.Kind) ? a.S.Ms : 0;
            return a.Spot == null ? new[] { ms } : new[] { ms }.Concat(a.Spot).ToArray();
        }

        /// <summary>A click that moves the same way every lap (down a list, along a row) isn't the same click.</summary>
        static bool Drifts(List<Act> acts, Candidate c, int near)
        {
            for (int j = 0; j < c.Size; j++)
            {
                if (acts[c.Start + j].Spot == null) continue;
                for (int f = 0; f < acts[c.Start + j].Spot.Length; f++)
                {
                    var v = Enumerable.Range(0, c.Laps).Select(k => acts[c.Start + k * c.Size + j].Spot[f]).ToArray();
                    if (v.Max() - v.Min() <= near) continue;
                    bool up = true, down = true;
                    for (int k = 1; k < v.Length; k++) { if (v[k] <= v[k - 1]) up = false; if (v[k] >= v[k - 1]) down = false; }
                    if (up || down) return true;
                }
            }
            return false;
        }

        /// <summary>The middle value (the longer of the two middle ones, so a lap never gets less time than half of yours had).</summary>
        static int Middle(IEnumerable<int> values)
        {
            var v = values.OrderBy(x => x).ToArray();
            return v[v.Length / 2];
        }

        static LoopFound Make(IList<MacroStep> steps, List<Act> acts, int tailWait, Candidate c, Func<string, bool> recorded, int near)
        {
            int end = c.Start + c.Laps * c.Size;   // the first action after the repeat
            var r = new LoopFound { Laps = c.Laps, Actions = c.Size, Spread = c.Spread, Lap = new List<MacroStep>() };
            r.Before = steps.Take(acts[c.Start].Row).ToList();

            for (int j = 0; j < c.Size; j++)
            {
                var same = Enumerable.Range(0, c.Laps).Select(k => acts[c.Start + k * c.Size + j]).ToList();
                if (j > 0) AddWait(r.Lap, Middle(same.Select(a => a.Wait)));
                r.Lap.Add(Typical(same));
            }
            // the pause between two laps goes at the end of the lap
            int gap = Middle(Enumerable.Range(1, c.Laps - 1).Select(k => acts[c.Start + k * c.Size].Wait));
            AddWait(r.Lap, gap);

            // what comes after it: the last lap already waited 'gap' of its pause
            r.After = new List<MacroStep>();
            int pause = end < acts.Count ? acts[end].Wait : tailWait;
            if (pause - gap > 60) AddWait(r.After, pause - gap);
            if (end < acts.Count) r.After.AddRange(steps.Skip(acts[end].Row));

            int left = acts.Count - end;
            r.CanForever = left < c.Size && Enumerable.Range(0, left).All(j => AlikeAndNear(acts[c.Start + j], acts[end + j], recorded, Math.Max(near, c.Spread)))
                && Logic.Build(steps).Parent[acts[c.Start].Row] < 0;
            r.Sure = c.Spread <= near && c.Laps * c.Size * 10 >= acts.Count * 6;
            return r;
        }

        static bool AlikeAndNear(Act a, Act b, Func<string, bool> recorded, int reach)
        {
            if (!Alike(a, b, recorded)) return false;
            return a.Spot == null || !a.Spot.Where((v, f) => Math.Abs(v - b.Spot[f]) > reach).Any();
        }

        static void AddWait(List<MacroStep> l, int ms) { if (ms > 0) l.Add(new MacroStep { Kind = StepKind.Wait, Ms = ms }); }

        /// <summary>The one that stands for all of them: the real one closest to the middle spot, with the middle length.</summary>
        static MacroStep Typical(List<Act> same)
        {
            var pool = same;
            if (same[0].S.Kind == StepKind.Click)
            {
                // go with what most of them have: a picture of their button, or none
                var pics = same.Where(a => a.S.ClicksPicture).ToList();
                pool = pics.Count * 2 >= same.Count ? pics : same.Where(a => !a.S.ClicksPicture).ToList();
            }
            var pick = pool[0];
            if (pick.Spot != null)
            {
                var mid = Enumerable.Range(0, pick.Spot.Length).Select(f => Middle(same.Select(a => a.Spot[f]))).ToArray();
                pick = pool.OrderBy(a => a.Spot.Select((v, f) => (long)(v - mid[f]) * (v - mid[f])).Sum()).First();
            }
            var s = pick.S.Clone();
            if (FreeLength(s.Kind)) s.Ms = Middle(same.Select(a => a.S.Ms));
            return s;
        }
    }
}
