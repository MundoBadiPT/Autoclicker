using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AC
{
    /// <summary>A piece of one round on the timeline: a point's action, then its wait.</summary>
    class TimeSeg
    {
        public int Row = -1;          // the point (or the group, for its pause); -1 = the pause after the round
        public double At, Act, Wait;  // ms: when it starts, how long it works, how long it waits after
        public int Pass;              // which time through the group (0 = the first)
        public bool Sometimes;        // not in every round (every N rounds, a chance, its own clock)
        public int Part;              // 0 the round, 1 the part at the start, 2 the part at the end
        public double End { get { return At + Act + Wait; } }
    }

    /// <summary>Shapes made of points, tidying up a sequence, and its timeline. No windows here, so it can be checked.</summary>
    static class SeqTools
    {
        // ---------------- timeline ----------------

        /// <summary>One full round, every point included, in the list's order, with the start part before it and the end part after it. At most max pieces (more = true if there was more).</summary>
        public static List<TimeSeg> Timeline(List<ClickPoint> pts, double intervalMs, int gapMs, double speed, int max, out bool more)
        {
            var list = new List<TimeSeg>();
            more = false;
            double t = 0, s = Math.Max(0.05, speed);
            List<SeqBlock> starts, main, ends, sides;
            SeqModel.Parts(SeqModel.Blocks(pts), out starts, out main, out ends, out sides);
            if (!Lay(list, starts, 1, ref t, intervalMs, s, max) || !Lay(list, main, 0, ref t, intervalMs, s, max)) { more = true; return list; }
            if (gapMs > 0 && main.Count > 0) { list.Add(new TimeSeg { At = t, Wait = gapMs / s }); t += gapMs / s; }
            more = !Lay(list, ends, 2, ref t, intervalMs, s, max);
            return list;
        }

        /// <summary>Puts blocks on a line, one after the other, from t on. False if there was no room for all of them.</summary>
        static bool Lay(List<TimeSeg> list, List<SeqBlock> blocks, int part, ref double t, double intervalMs, double s, int max)
        {
            foreach (var b in blocks)
            {
                bool some = b.Every > 1 || b.EverySec > 0 || b.Chance < 100 || (b.Group != null && b.Group.ColorMode > 2);
                for (int r = 0; r < Math.Max(1, b.Repeat); r++)
                {
                    bool one = b.Play > 1 && b.Items.Count > 1;   // one of its points each time: the next one stands for it
                    foreach (var it in one ? new List<SeqItem> { b.Items[r % b.Items.Count] } : b.Items)
                    {
                        if (list.Count >= max) return false;
                        var p = it.P;
                        double wait = (p.WaitMax > p.ExtraMs ? (p.ExtraMs + p.WaitMax) / 2.0 : p.ExtraMs) / s;
                        double all = SeqModel.ItemMs(it, intervalMs, s);
                        var seg = new TimeSeg { Row = it.Index, At = t, Wait = Math.Min(all, wait), Pass = r, Part = part, Sometimes = some || one || p.Every > 1 || p.EverySec > 0 || p.Chance < 100 || p.ColorMode > 2 };
                        seg.Act = all - seg.Wait;
                        list.Add(seg);
                        t += all;
                    }
                }
                if (b.Index >= 0 && b.AfterMs > 0) { list.Add(new TimeSeg { Row = b.Index, At = t, Wait = b.AfterMs / s, Sometimes = some, Part = part }); t += b.AfterMs / s; }
            }
            return true;
        }

        /// <summary>What plays alongside the round, a line each, over and over from the round's start to its end.</summary>
        public static List<List<TimeSeg>> SideLanes(List<ClickPoint> pts, double intervalMs, double speed, double from, double to, int max)
        {
            var lanes = new List<List<TimeSeg>>();
            List<SeqBlock> starts, main, ends, sides;
            SeqModel.Parts(SeqModel.Blocks(pts), out starts, out main, out ends, out sides);
            double s = Math.Max(0.05, speed);
            foreach (var b in sides)
            {
                var lane = new List<TimeSeg>();
                double t = from, clock = Math.Max(b.EverySec, b.Items.Min(i => i.P.EverySec)) * 1000.0;
                while (t < to && lane.Count < max)
                {
                    double began = t;
                    if (!Lay(lane, new List<SeqBlock> { b }, 0, ref t, intervalMs, s, max)) break;
                    t = Math.Max(t, began + clock);
                    if (t <= began) break;
                }
                lanes.Add(lane);
            }
            return lanes;
        }

        // ---------------- shapes ----------------

        /// <summary>A grid over the box, corners included. order: 0 row by row, 1 zigzag, 2 column by column.</summary>
        public static List<Point> Grid(Rectangle r, int cols, int rows, int order)
        {
            var l = new List<Point>();
            Func<int, int, Point> at = (c, w) => new Point(Along(r.X, r.Width, c, cols), Along(r.Y, r.Height, w, rows));
            if (order == 2) { for (int c = 0; c < cols; c++) for (int w = 0; w < rows; w++) l.Add(at(c, w)); }
            else for (int w = 0; w < rows; w++) for (int c = 0; c < cols; c++) l.Add(at(order == 1 && w % 2 == 1 ? cols - 1 - c : c, w));
            return l;
        }

        static int Along(int from, int length, int i, int n) { return n <= 1 ? from + (length - 1) / 2 : from + (int)Math.Round(i * (length - 1) / (double)(n - 1)); }

        /// <summary>Points from one corner of the box to the other. rising: from the bottom left to the top right.</summary>
        public static List<Point> Line(Rectangle r, int n, bool rising)
        {
            return Enumerable.Range(0, n).Select(i => new Point(Along(r.X, r.Width, i, n), rising ? r.Bottom - 1 - (Along(0, r.Height, i, n)) : Along(r.Y, r.Height, i, n))).ToList();
        }

        /// <summary>Points around the box's oval, clockwise from the top.</summary>
        public static List<Point> Circle(Rectangle r, int n)
        {
            double cx = r.X + (r.Width - 1) / 2.0, cy = r.Y + (r.Height - 1) / 2.0;
            return Enumerable.Range(0, n).Select(i =>
            {
                double a = i * Math.PI * 2 / n - Math.PI / 2;
                return new Point((int)Math.Round(cx + Math.Cos(a) * (r.Width - 1) / 2.0), (int)Math.Round(cy + Math.Sin(a) * (r.Height - 1) / 2.0));
            }).ToList();
        }

        // ---------------- tidying up ----------------

        static IEnumerable<ClickPoint> Spots(List<ClickPoint> pts, IEnumerable<int> rows)
        {
            return rows.Where(i => i >= 0 && i < pts.Count && pts[i].HasSpot).Select(i => pts[i]);
        }

        /// <summary>The box around these points' spots (drag ends too).</summary>
        public static Rectangle Bounds(List<ClickPoint> pts, IEnumerable<int> rows)
        {
            var all = new List<Point>();
            foreach (var p in Spots(pts, rows)) { all.Add(new Point(p.X, p.Y)); if (p.Kind == 2) all.Add(new Point(p.X2, p.Y2)); }
            if (all.Count == 0) return Rectangle.Empty;
            int l = all.Min(a => a.X), t = all.Min(a => a.Y);
            return new Rectangle(l, t, all.Max(a => a.X) - l + 1, all.Max(a => a.Y) - t + 1);
        }

        /// <summary>Moves every spot of these rows (drag ends too). Gives how many points moved.</summary>
        public static int Map(List<ClickPoint> pts, IEnumerable<int> rows, Func<Point, Point> f)
        {
            int n = 0;
            foreach (var p in Spots(pts, rows))
            {
                var a = f(new Point(p.X, p.Y));
                p.X = a.X; p.Y = a.Y;
                if (p.Kind == 2) { var b = f(new Point(p.X2, p.Y2)); p.X2 = b.X; p.Y2 = b.Y; }
                if (p.EyeOn) { var b = f(new Point(p.EyeX, p.EyeY)); p.EyeX = b.X; p.EyeY = b.Y; }
                n++;
            }
            return n;
        }

        /// <summary>From one box to another: moves and stretches. Good after a game window moved or changed size.</summary>
        public static int Fit(List<ClickPoint> pts, IEnumerable<int> rows, Rectangle from, Rectangle to)
        {
            return Map(pts, rows, p => new Point(Scale(p.X, from.X, from.Width, to.X, to.Width), Scale(p.Y, from.Y, from.Height, to.Y, to.Height)));
        }

        static int Scale(int v, int from, int fromLen, int to, int toLen)
        {
            if (fromLen <= 1) return to + (toLen - 1) / 2;
            return to + (int)Math.Round((v - from) * (toLen - 1) / (double)(fromLen - 1));
        }

        /// <summary>Puts the points in a straight line with equal gaps, from the first one to the last one.</summary>
        public static int SpreadEvenly(List<ClickPoint> pts, IEnumerable<int> rows)
        {
            var l = Spots(pts, rows).ToList();
            if (l.Count < 3) return 0;
            var a = l[0]; var b = l[l.Count - 1];
            int ax = a.X, ay = a.Y, bx = b.X, by = b.Y;
            for (int i = 1; i < l.Count - 1; i++)
            {
                double f = i / (double)(l.Count - 1);
                int x = (int)Math.Round(ax + (bx - ax) * f), y = (int)Math.Round(ay + (by - ay) * f);
                if (l[i].Kind == 2) { l[i].X2 += x - l[i].X; l[i].Y2 += y - l[i].Y; }
                l[i].X = x; l[i].Y = y;
            }
            return l.Count - 2;
        }

        // ---------------- the shortest way ----------------

        /// <summary>Rows that move together: a point with the spotless points after it, or a group with its points.</summary>
        sealed class Stop
        {
            public readonly List<ClickPoint> Rows = new List<ClickPoint>();
            public Point In, Out;
            public bool HasSpot;
        }

        static double Far(Point a, Point b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }

        static double Way(List<Stop> l)
        {
            double d = 0;
            for (int i = 1; i < l.Count; i++) d += Far(l[i - 1].Out, l[i].In);
            return d;
        }

        /// <summary>
        /// Puts the points in the order with the least mouse travel. The first one stays first, groups stay whole, and a
        /// key or a text stays right after the point it follows. Gives the travel before and after, in pixels.
        /// </summary>
        public static bool ShortestWay(List<ClickPoint> pts, out double before, out double after)
        {
            var stops = new List<Stop>();
            for (int i = 0; i < pts.Count; i++)
            {
                var rows = new List<ClickPoint> { pts[i] };
                if (pts[i].IsGroup) { foreach (int m in SeqModel.Members(pts, i)) rows.Add(pts[m]); i += rows.Count - 1; }
                var spots = rows.Where(p => p.HasSpot).ToList();
                if (spots.Count == 0 && stops.Count > 0) { stops[stops.Count - 1].Rows.AddRange(rows); continue; }   // stays with the one before
                var s = new Stop { HasSpot = spots.Count > 0 };
                s.Rows.AddRange(rows);
                if (s.HasSpot)
                {
                    var last = spots[spots.Count - 1];
                    s.In = new Point(spots[0].X, spots[0].Y);
                    s.Out = last.Kind == 2 ? new Point(last.X2, last.Y2) : new Point(last.X, last.Y);
                }
                stops.Add(s);
            }
            // keys before the first spot stay in front
            int fixedN = 0;
            while (fixedN < stops.Count && !stops[fixedN].HasSpot) fixedN++;
            var front = stops.Take(fixedN).ToList();
            var list = stops.Skip(fixedN).ToList();
            before = after = Way(list);
            if (list.Count < 3) return false;

            // the nearest next one each time, then keep moving pieces of the way while that makes it shorter
            var left = list.Skip(1).ToList();
            var best = new List<Stop> { list[0] };
            while (left.Count > 0)
            {
                var at = best[best.Count - 1].Out;
                int pick = 0;
                double d0 = double.MaxValue;
                for (int k = 0; k < left.Count; k++) { double d = Far(at, left[k].In); if (d < d0) { d0 = d; pick = k; } }
                best.Add(left[pick]);
                left.RemoveAt(pick);
            }
            if (Way(best) > before) best = list.ToList();
            Improve(best);
            after = Way(best);
            if (after > before - 1) { after = before; return false; }
            pts.Clear();
            foreach (var s in front.Concat(best)) pts.AddRange(s.Rows);
            SeqModel.Normalize(pts);
            return true;
        }

        static void Improve(List<Stop> l)
        {
            int n = l.Count;
            for (int round = 0; round < 40; round++)
            {
                bool better = false;
                // turn a piece around (only gains when moving in and out is at the same spot, so measure the real way)
                for (int i = 1; i < n - 1; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        double now = Far(l[i - 1].Out, l[i].In) + (j + 1 < n ? Far(l[j].Out, l[j + 1].In) : 0);
                        double then = Far(l[i - 1].Out, l[j].In) + (j + 1 < n ? Far(l[i].Out, l[j + 1].In) : 0);
                        if (then >= now - 0.01) continue;
                        for (int k = i; k < j; k++) { now += Far(l[k].Out, l[k + 1].In); then += Far(l[k + 1].Out, l[k].In); }
                        if (then >= now - 0.01) continue;
                        l.Reverse(i, j - i + 1);
                        better = true;
                    }
                // move one stop to a better place
                for (int i = 1; i < n; i++)
                {
                    var s = l[i];
                    double gain = Far(l[i - 1].Out, s.In) + (i + 1 < n ? Far(s.Out, l[i + 1].In) - Far(l[i - 1].Out, l[i + 1].In) : 0);
                    int to = -1;
                    double most = 0.01;
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i || j == i - 1) continue;
                        double cost = Far(l[j].Out, s.In) + (j + 1 < n ? Far(s.Out, l[j + 1].In) - Far(l[j].Out, l[j + 1].In) : 0);
                        if (gain - cost > most) { most = gain - cost; to = j; }
                    }
                    if (to < 0) continue;
                    l.RemoveAt(i);
                    l.Insert(to < i ? to + 1 : to, s);
                    better = true;
                }
                if (!better) return;
            }
        }
    }
}
