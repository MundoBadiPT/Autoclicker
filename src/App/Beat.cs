using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>How a whole sequence plays, beyond its points: on the beat, how it waits, and the key that plays it as a combo.</summary>
    class SeqMore
    {
        public bool Beat;              // plays on the beat grid instead of one point after the other
        public double StepMs = 200;    // how long one step of the grid takes
        public int Steps = 16;         // steps in a pattern: 8, 16 or 32
        public string Song = "A";      // the patterns, one after the other: "AAAB"
        public int Key;                // this key plays it once, also on top of what's running (0 = none)
        public bool Smart;             // goes on as soon as the next button shows up

        public const int MaxSong = 16;
        public static readonly int[] StepCounts = { 8, 16, 32 };

        public SeqMore Clone() { return (SeqMore)MemberwiseClone(); }
        public bool IsPlain { get { return !Beat && Key == 0 && !Smart && Steps == 16 && Song == "A" && Math.Abs(StepMs - 200) < 0.001; } }

        public string Save()
        {
            return (Beat ? 1 : 0) + "," + StepMs.ToString("0.###", CultureInfo.InvariantCulture) + "," + Steps + "," + Song + "," + Key + "," + (Smart ? 1 : 0);
        }

        /// <summary>Reads what Save made. Anything odd becomes the standard.</summary>
        public static SeqMore Parse(string v)
        {
            var m = new SeqMore();
            var f = (v ?? "").Split(',');
            double d; int n;
            m.Beat = f[0] == "1";
            if (f.Length > 1 && double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out d)) m.StepMs = Beats.FitStep(d);
            if (f.Length > 2 && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && StepCounts.Contains(n)) m.Steps = n;
            if (f.Length > 3) m.Song = Beats.FitSong(f[3]);
            if (f.Length > 4 && int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) m.Key = Math.Max(0, Math.Min(255, n));
            m.Smart = f.Length > 5 && f[5] == "1";
            return m;
        }
    }

    /// <summary>
    /// The beat grid. Every point has a lane with up to four patterns (A to D) of up to 32 steps, kept as text:
    /// "x" plays on that step, "-" right after it keeps it held, "." is a rest, "/" goes to the next pattern.
    /// "x...x---" is a hit, a rest of three, and one that's held for four steps.
    /// No windows and no clicks here, so it can be checked.
    /// </summary>
    static class Beats
    {
        public const int Patterns = 4, MaxSteps = 32;
        public const double MinStep = 20, MaxStep = 5000;

        public static double FitStep(double ms) { return double.IsNaN(ms) ? 200 : Math.Max(MinStep, Math.Min(MaxStep, ms)); }

        public static string FitSong(string s)
        {
            var t = new string((s ?? "").ToUpperInvariant().Where(c => c >= 'A' && c < 'A' + Patterns).Take(SeqMore.MaxSong).ToArray());
            return t.Length == 0 ? "A" : t;
        }

        // ---------------- one lane ----------------

        /// <summary>One pattern of a lane as 32 characters.</summary>
        static char[] Row(string beat, int pattern)
        {
            var row = new char[MaxSteps];
            for (int i = 0; i < MaxSteps; i++) row[i] = '.';
            var parts = (beat ?? "").Split('/');
            if (pattern < 0 || pattern >= parts.Length || pattern >= Patterns) return row;
            char last = '.';
            for (int i = 0; i < Math.Min(MaxSteps, parts[pattern].Length); i++)
            {
                char c = parts[pattern][i];
                if (c != 'x' && !(c == '-' && last != '.')) c = '.';   // a "-" with nothing to hold is a rest
                row[i] = last = c;
            }
            return row;
        }

        static string With(string beat, int pattern, char[] row)
        {
            var parts = Enumerable.Range(0, Patterns).Select(p => new string(p == pattern ? row : Row(beat, p)).TrimEnd('.')).ToList();
            while (parts.Count > 0 && parts[parts.Count - 1].Length == 0) parts.RemoveAt(parts.Count - 1);
            return string.Join("/", parts);
        }

        /// <summary>The same lane in its shortest form (what's saved).</summary>
        public static string Tidy(string beat) { return With(beat, 0, Row(beat, 0)); }

        /// <summary>'x' starts here, '-' is still held here, '.' is a rest.</summary>
        public static char At(string beat, int pattern, int step) { return step < 0 || step >= MaxSteps ? '.' : Row(beat, pattern)[step]; }

        /// <summary>How many steps the hit that starts here takes (0 = none starts here). It ends with the pattern.</summary>
        public static int Length(string beat, int pattern, int steps, int step)
        {
            if (step < 0 || step >= steps) return 0;
            var row = Row(beat, pattern);
            if (row[step] != 'x') return 0;
            int n = 1;
            while (step + n < steps && row[step + n] == '-') n++;
            return n;
        }

        /// <summary>Where the hit that covers this step starts (-1 = a rest).</summary>
        public static int StartOf(string beat, int pattern, int step)
        {
            var row = Row(beat, pattern);
            if (step < 0 || step >= MaxSteps || row[step] == '.') return -1;
            while (step > 0 && row[step] == '-') step--;
            return step;
        }

        /// <summary>Puts a hit on a step, len steps long. What it covers goes, and one it cuts into gets shorter.</summary>
        public static string Put(string beat, int pattern, int steps, int step, int len)
        {
            if (step < 0 || step >= steps) return Tidy(beat);
            var row = Row(beat, pattern);
            len = Math.Max(1, Math.Min(len, steps - step));
            for (int i = 0; i < len; i++) row[step + i] = i == 0 ? 'x' : '-';
            for (int i = step + len; i < MaxSteps && row[i] == '-'; i++) row[i] = '.';   // the rest of one it covered
            return With(beat, pattern, row);
        }

        /// <summary>Takes away the hit that covers this step.</summary>
        public static string Erase(string beat, int pattern, int step)
        {
            int at = StartOf(beat, pattern, step);
            if (at < 0) return Tidy(beat);
            var row = Row(beat, pattern);
            row[at] = '.';
            for (int i = at + 1; i < MaxSteps && row[i] == '-'; i++) row[i] = '.';
            return With(beat, pattern, row);
        }

        public static string Clear(string beat, int pattern) { return With(beat, pattern, Row("", 0)); }
        public static string Copy(string beat, int from, int to) { return With(beat, to, Row(beat, from)); }

        /// <summary>Is there anything in this pattern (in the steps that play)?</summary>
        public static bool Any(string beat, int pattern, int steps = MaxSteps) { return Row(beat, pattern).Take(steps).Contains('x'); }

        /// <summary>Turns the pattern around by one step: what falls off at one end comes back at the other.</summary>
        public static string Shift(string beat, int pattern, int steps, int by)
        {
            var hits = Enumerable.Range(0, steps).Select(s => new { At = s, Len = Length(beat, pattern, steps, s) }).Where(h => h.Len > 0).ToList();
            var row = Row(beat, pattern);
            for (int i = 0; i < steps; i++) row[i] = '.';
            string b = With(beat, pattern, row);
            foreach (var h in hits) b = Put(b, pattern, steps, ((h.At + by) % steps + steps) % steps, h.Len);
            return b;
        }

        /// <summary>A hit on every Nth step, from the first one on.</summary>
        public static string EveryNth(string beat, int pattern, int steps, int n)
        {
            var row = Row(beat, pattern);
            for (int i = 0; i < steps; i++) row[i] = n > 0 && i % n == 0 ? 'x' : '.';
            return With(beat, pattern, row);
        }

        /// <summary>So many hits, spread as evenly as the steps allow (5 in 16 is a groove by itself).</summary>
        public static string Spread(string beat, int pattern, int steps, int hits)
        {
            hits = Math.Max(0, Math.Min(steps, hits));
            var row = Row(beat, pattern);
            for (int i = 0; i < steps; i++) row[i] = '.';
            for (int k = 0; k < hits; k++) row[k * steps / hits] = 'x';
            return With(beat, pattern, row);
        }

        public static int Hits(string beat, int pattern, int steps) { return Row(beat, pattern).Take(steps).Count(c => c == 'x'); }

        // ---------------- the whole sequence ----------------

        /// <summary>The rows that have a lane: points that play in the rounds (not at the start, at the end or alongside).</summary>
        public static List<int> Lanes(List<ClickPoint> pts)
        {
            return Enumerable.Range(0, pts.Count).Where(i => !pts[i].IsGroup && SeqInsight.When(pts, i) == 0).ToList();
        }

        /// <summary>Holding makes sense for it: a click or a key stays down, a drag takes that long.</summary>
        public static bool CanHold(ClickPoint p) { return p.Kind <= 2; }

        /// <summary>The step of the song a moment is closest to, while it plays (the last half of a step belongs to the next one).</summary>
        public static void Nearest(SeqMore m, BeatNow now, int tick, out int bar, out int step)
        {
            int k = (int)Math.Floor((tick - now.At) / Math.Max(1, now.StepMs) + 0.5), all = m.Song.Length * m.Steps;
            int at = ((now.Bar * m.Steps + now.Step + k) % all + all) % all;
            bar = at / m.Steps; step = at % m.Steps;
        }

        public static double SongMs(SeqMore m, double speed) { return m.Song.Length * m.Steps * m.StepMs / Math.Max(0.05, speed); }

        /// <summary>Beats a minute, with four steps to a beat.</summary>
        public static double Bpm(double stepMs) { return 60000 / (stepMs * 4); }
        public static double StepOfBpm(double bpm) { return FitStep(60000 / (Math.Max(1, bpm) * 4)); }

        /// <summary>The step a tapped rhythm asks for: the middle of the times between the taps (0 = not enough taps). One tap is one beat of four steps.</summary>
        public static double StepOfTaps(IList<int> at)
        {
            if (at.Count < 3) return 0;
            var gaps = Enumerable.Range(1, at.Count - 1).Select(i => (double)(at[i] - at[i - 1])).Where(g => g > 0).OrderBy(g => g).ToList();
            if (gaps.Count == 0) return 0;
            double mid = gaps[gaps.Count / 2];
            var close = gaps.Where(g => Math.Abs(g - mid) < mid * 0.35).ToList();
            return FitStep(close.Average() / 4);
        }

        /// <summary>
        /// Puts the sequence on the grid the way it plays now: each click goes to the step nearest to its time, and the
        /// step is as long as it takes to keep a round as long as it was. Gives the settings; the lanes go into pts.
        /// Takes the smallest grid that fits well (8, 16 or 32 steps, then more patterns).
        /// </summary>
        public static SeqMore FromTiming(List<ClickPoint> pts, double intervalMs, int gapMs, double speed, SeqMore was)
        {
            var m = (was ?? new SeqMore()).Clone();
            m.Beat = true;
            var lanes = Lanes(pts);
            foreach (int i in lanes) pts[i].Beat = "";
            bool more;
            // at normal speed: the speed counts for the grid too
            var segs = SeqTools.Timeline(pts, intervalMs, gapMs, 1, 2000, out more).Where(s => s.Part == 0).ToList();
            if (segs.Count == 0) { m.Song = "A"; return m; }
            double from = segs[0].At, total = segs[segs.Count - 1].End - from;
            var hits = new List<double[]>();   // row, when, how long it's held
            foreach (var s in segs)
            {
                if (s.Row < 0 || s.Row >= pts.Count || pts[s.Row].IsGroup || s.Act <= 0) continue;
                var p = pts[s.Row];
                int n = p.Kind == 6 ? 1 : Math.Max(1, p.Times);
                double held = p.Kind == 2 || p.Style == 2 ? p.HoldMs : 0;
                for (int k = 0; k < n; k++) hits.Add(new[] { s.Row, s.At - from + k * s.Act / n, held });
            }
            if (hits.Count == 0 || total <= 0) { m.Song = "A"; return m; }
            // too short for the smallest grid: a few rounds go on it
            int turns = (int)Math.Ceiling(SeqMore.StepCounts[0] * MinStep / total);
            if (turns > 1) { hits = Enumerable.Range(0, turns).SelectMany(k => hits.Select(h => new[] { h[0], h[1] + k * total, h[2] })).ToList(); total *= turns; }
            int best = 0; double bestCost = double.MaxValue;
            foreach (int count in new[] { 8, 16, 32, 64, 96, 128 })
            {
                double step = total / count;
                if (step < MinStep && best > 0) break;
                if (step > MaxStep) continue;
                var used = new HashSet<string>();
                double off = 0; int lost = 0;
                foreach (var h in hits)
                {
                    int at = (int)Math.Min(count - 1, Math.Round(h[1] / step));
                    off = Math.Max(off, Math.Abs(h[1] - at * step) / step);
                    if (!used.Add(h[0] + ":" + at)) lost++;
                }
                double cost = off + 3.0 * lost + Math.Log(count, 2) * 0.05;   // a small grid is easier to read
                if (cost < bestCost - 1e-9) { bestCost = cost; best = count; }
                if (lost == 0 && off <= 0.12) { best = count; break; }
            }
            if (best == 0) best = 128;   // a round longer than the slowest grid
            m.Steps = Math.Min(MaxSteps, best);
            int bars = best / m.Steps;
            m.StepMs = FitStep(total / best);
            m.Song = new string(Enumerable.Range(0, bars).Select(k => (char)('A' + k)).ToArray());
            foreach (var h in hits.OrderBy(h => h[1]))
            {
                int at = (int)Math.Min(best - 1, Math.Round(h[1] / (total / best)));
                var p = pts[(int)h[0]];
                int len = h[2] > 0 && CanHold(p) ? Math.Max(1, (int)Math.Round(h[2] / m.StepMs)) : 1;
                if (StartOf(p.Beat, at / m.Steps, at % m.Steps) < 0) p.Beat = Put(p.Beat, at / m.Steps, m.Steps, at % m.Steps, len);
            }
            return m;
        }

        /// <summary>
        /// The song turned into one round of a normal list: every hit in its order, with the wait to the next one.
        /// Each entry: the row, when it starts (ms) and how long it's held (0 = a normal hit).
        /// </summary>
        public static List<double[]> Hits(List<ClickPoint> pts, SeqMore m)
        {
            var l = new List<double[]>();
            var lanes = Lanes(pts).Where(i => SeqModel.Plays(pts, i)).ToList();
            for (int bar = 0; bar < m.Song.Length; bar++)
                for (int s = 0; s < m.Steps; s++)
                    foreach (int i in lanes)
                    {
                        int len = Length(pts[i].Beat, m.Song[bar] - 'A', m.Steps, s);
                        if (len > 0) l.Add(new[] { i, (bar * m.Steps + s) * m.StepMs, len > 1 && CanHold(pts[i]) ? len * m.StepMs : 0 });
                    }
            return l;
        }

        /// <summary>"16 steps of 200 ms · A A B" for the summary line.</summary>
        public static string Text(SeqMore m)
        {
            return m.Steps + " steps, " + m.StepMs.ToString("0.#", CultureInfo.CurrentCulture) + " ms each" + (m.Song.Length > 1 ? ", " + m.Song : "");
        }
    }
}
