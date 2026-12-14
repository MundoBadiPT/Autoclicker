using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// A thin strip left of the step list with an arrow for every jump: Repeat goes back (solid),
    /// If, Counter and Find any go somewhere when something is true (dashed). Arrows that overlap get their own lanes.
    /// </summary>
    class FlowGutter : SkControl
    {
        public ScrollList List;
        public Func<IList<MacroStep>> Steps;
        public override bool Clickable { get { return false; } }

        struct Jump { public int From, To; public bool Loop; }

        List<Jump> Jumps()
        {
            var list = new List<Jump>();
            var st = Steps != null ? Steps() : null;
            if (st == null) return list;
            for (int i = 0; i < st.Count; i++)
            {
                var s = st[i];
                if (s.Off) continue;
                Action<int, bool> add = (t, loop) => { if (t >= 1 && t <= st.Count && t - 1 != i) list.Add(new Jump { From = i, To = t - 1, Loop = loop }); };
                switch (s.Kind)
                {
                    case StepKind.Repeat: if (i > 0) add(s.Target, true); break;
                    case StepKind.If: add(s.Target, false); break;
                    case StepKind.Counter: if (s.Button == 1) add(s.Target, false); break;
                    case StepKind.FindAny: foreach (var b in s.Branches()) add(b.Target, false); break;
                }
            }
            return list;
        }

        protected override void Draw(Graphics g)
        {
            if (List == null) return;
            var rows = List.Rows;
            var jumps = Jumps().Where(j => j.From < rows.Count && j.To < rows.Count).ToList();
            if (jumps.Count == 0) return;

            // lanes: shorter jumps on the inside (right), longer ones further out
            var lanes = new List<List<Jump>>();
            var lane = new Dictionary<int, int>();
            var order = Enumerable.Range(0, jumps.Count).OrderBy(k => Math.Abs(jumps[k].From - jumps[k].To)).ToList();
            foreach (int k in order)
            {
                int lo = Math.Min(jumps[k].From, jumps[k].To), hi = Math.Max(jumps[k].From, jumps[k].To);
                int l = 0;
                for (; l < lanes.Count; l++)
                    if (!lanes[l].Any(o => Math.Max(Math.Min(o.From, o.To), lo) <= Math.Min(Math.Max(o.From, o.To), hi))) break;
                if (l == lanes.Count) lanes.Add(new List<Jump>());
                lanes[l].Add(jumps[k]);
                lane[k] = l;
            }

            float step = Math.Max(Theme.SF(3), Math.Min(Theme.SF(5), (Width - Theme.SF(6)) / (float)Math.Max(1, lanes.Count)));
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int k = 0; k < jumps.Count; k++)
            {
                var j = jumps[k];
                float y1 = rows[j.From].Top + rows[j.From].Height / 2f, y2 = rows[j.To].Top + rows[j.To].Height / 2f;
                float x = Width - Theme.SF(4) - (lane[k] + 1) * step, xe = Width - 1;
                var c = Theme.Fade(StepRow.KindColor(StepKind.Repeat), 0.9f);
                using (var pen = new Pen(c, Theme.SF(1.5f)))
                {
                    if (!j.Loop) pen.DashStyle = DashStyle.Dash;
                    g.DrawLines(pen, new[] { new PointF(xe, y1), new PointF(x, y1), new PointF(x, y2), new PointF(xe - Theme.SF(1), y2) });
                }
                // arrowhead into the target row
                float a = Theme.SF(4);
                using (var b = new SolidBrush(c))
                    g.FillPolygon(b, new[] { new PointF(xe, y2), new PointF(xe - a, y2 - a), new PointF(xe - a, y2 + a) });
            }
            g.SmoothingMode = old;
        }
    }

    /// <summary>A rough idea of how long one round of a macro takes, without running it.</summary>
    static class MacroEstimate
    {
        /// <summary>
        /// Walks the steps once (Repeat loops included), adding waits, holds and the step gap.
        /// <paramref name="unsure"/> is set when a step can take any time (waits for a picture, a color or a window, checks, other macros).
        /// </summary>
        public static double RoundMs(IList<MacroStep> st, double gapMs, double speed, out bool unsure)
        {
            unsure = false;
            if (st == null || st.Count == 0) return 0;
            speed = speed <= 0 ? 1 : speed;
            double ms = 0;
            var loops = new Dictionary<int, int>();
            int pc = 0, guard = 0;
            while (pc < st.Count && guard++ < 200000)
            {
                var s = st[pc];
                if (s.Off) { pc++; continue; }
                switch (s.Kind)
                {
                    case StepKind.Wait: ms += (s.Ms + Math.Max(s.Ms, s.Ms2)) / 2.0 / speed; break;
                    case StepKind.Hold: ms += (s.Ms + Math.Max(s.Ms, s.Ms2)) / 2.0 / speed; break;
                    case StepKind.Click: case StepKind.Drag: ms += s.Ms / speed; break;
                    case StepKind.WaitImage: case StepKind.WaitColor: case StepKind.WaitWindow: case StepKind.FindAny:
                    case StepKind.If: case StepKind.RunMacro: case StepKind.Counter:
                        unsure = true; break;
                }
                ms += gapMs;
                if (s.Kind == StepKind.Repeat && pc > 0 && s.Target >= 1 && s.Target - 1 < pc)
                {
                    int done; loops.TryGetValue(pc, out done);
                    if (done < Math.Max(1, s.Count) - 1) { loops[pc] = done + 1; pc = s.Target - 1; continue; }
                    loops[pc] = 0;
                }
                pc++;
            }
            if (guard >= 200000) unsure = true;
            return ms;
        }

        /// <summary>"0.4 s", "6.2 s", "2 min 5 s".</summary>
        public static string Text(double ms)
        {
            var cc = CultureInfo.CurrentCulture;
            if (ms < 950) return (ms / 1000).ToString("0.0#", cc) + " s";
            if (ms < 60000) return (ms / 1000).ToString(ms < 10000 ? "0.0" : "0", cc) + " s";
            var t = TimeSpan.FromMilliseconds(ms);
            return (int)t.TotalMinutes + " min" + (t.Seconds > 0 ? " " + t.Seconds + " s" : "");
        }
    }
}
