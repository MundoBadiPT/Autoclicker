using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// One round of the sequence on a time line (in the big editor): a block for what each point does, then its wait.
    /// Drag the end of a wait to change it, click a block to pick its row, scroll to zoom, drag to move along.
    /// While the sequence runs, the piece that's playing lights up and a line moves with it.
    /// What plays alongside has thinner lanes under the round, and the parts at the start and the end sit before and after it.
    /// </summary>
    class SeqTimeline : SkControl
    {
        List<TimeSeg> segs = new List<TimeSeg>();
        List<ClickPoint> pts = new List<ClickPoint>();
        int[] nums = new int[0];
        double total, from, span;      // ms: the whole round, and the part you see
        bool more;
        int hov = -1;                  // the piece under the mouse
        bool hovEnd;                   // ... at the end of its wait
        int drag = -1;                 // the piece whose wait is being dragged
        double dragWait, dragScale;    // its wait now, and ms per pixel when the drag began
        bool pan, moved;
        int downX;
        double downFrom;
        int liveRow = -1, liveSeg = -1, liveAt;
        double speed = 1;
        List<List<TimeSeg>> lanes = new List<List<TimeSeg>>();   // what plays alongside
        int laneHov = -1;                                        // the lane under the mouse
        int[] liveSides = new int[0];
        double roundFrom, roundTo;                               // the round, between the start and the end part
        const int MaxLanes = 4;

        /// <summary>How many lanes it shows under the round.</summary>
        public int LaneCount { get { return Math.Min(MaxLanes, lanes.Count); } }

        /// <summary>A piece was clicked: its row in the list.</summary>
        public event Action<int> RowClicked;
        /// <summary>A wait was dragged: the row (-1 = the pause after a round) and its new wait in ms.</summary>
        public event Action<int, int> WaitChanged;

        public const int MaxPieces = 1500;

        public SeqTimeline() { AccessibleName = "Timeline of one round"; }

        public bool Dragging { get { return drag >= 0; } }

        public void Set(List<ClickPoint> points, double intervalMs, int gapMs, double speed)
        {
            pts = points;
            this.speed = Math.Max(0.05, speed);
            nums = SeqModel.Numbers(points);
            segs = SeqTools.Timeline(points, intervalMs, gapMs, speed, MaxPieces, out more);
            double was = total;
            total = segs.Count == 0 ? 0 : segs[segs.Count - 1].End;
            roundFrom = 0; roundTo = total;
            foreach (var g in segs) { if (g.Part == 1) roundFrom = g.End; if (g.Part == 2) { roundTo = g.At; break; } }
            lanes = SeqTools.SideLanes(points, intervalMs, speed, roundFrom, roundTo, MaxPieces);
            laneHov = -1;
            if (span <= 0 || span >= was - 0.5 || span > total) { from = 0; span = total; }   // it showed everything: it still does
            from = Math.Max(0, Math.Min(from, total - span));
            hov = -1; drag = -1;
            Invalidate();
        }

        /// <summary>The row that's playing now (-1 = nothing runs), and the ones playing alongside.</summary>
        public void Live(int row, int[] sides = null)
        {
            liveSides = row < 0 || sides == null ? new int[0] : sides;
            if (row < 0)
            {
                if (liveRow >= 0) { liveRow = -1; liveSeg = -1; Invalidate(); }
                return;
            }
            if (row != liveRow)
            {
                liveRow = row;
                liveAt = Environment.TickCount;
                // the next piece of this row after the last one that played, else its first one
                int n = -1;
                for (int k = 0; k < segs.Count; k++)
                {
                    int i = (liveSeg + 1 + k) % segs.Count;
                    if (segs[i].Row == row && segs[i].Act > 0) { n = i; break; }
                }
                liveSeg = n;
            }
            Invalidate();
        }

        // ---- where things are ----

        public static readonly int LaneH = 20;
        RectangleF Lane { get { return new RectangleF(Theme.SF(10), Theme.SF(26), Width - Theme.SF(20), Height - Theme.SF(26) - Theme.SF(22) - LaneCount * Theme.SF(LaneH)); } }
        RectangleF SideLane(int k) { var l = Lane; return new RectangleF(l.X, l.Bottom + Theme.SF(4) + k * Theme.SF(LaneH), l.Width, Theme.SF(LaneH - 4)); }
        float X(double ms) { var l = Lane; return (float)(l.X + (ms - from) / Math.Max(1, span) * l.Width); }
        double Ms(float x) { var l = Lane; return from + (x - l.X) / Math.Max(1, l.Width) * span; }

        /// <summary>The first piece that ends after this time.</summary>
        int First(double ms)
        {
            int a = 0, b = segs.Count;
            while (a < b) { int m = (a + b) / 2; if (segs[m].End < ms) a = m + 1; else b = m; }
            return a;
        }

        bool CanDrag(TimeSeg s) { return !Locked && (s.Row < 0 || s.Row < pts.Count); }

        void Find(Point p)
        {
            int was = hov, wasLane = laneHov; bool wasEnd = hovEnd;
            hov = -1; hovEnd = false; laneHov = -1;
            for (int k = 0; k < LaneCount; k++) if (SideLane(k).Contains(p)) laneHov = k;
            var l = Lane;
            if (segs.Count > 0 && p.Y >= l.Y - Theme.SF(4) && p.Y <= l.Bottom + Theme.SF(4))
            {
                double t = Ms(p.X), near = Theme.SF(5) / Math.Max(1, l.Width) * span;
                int i = First(t - near);
                if (i < segs.Count && segs[i].At <= t + near)
                {
                    // the end of a wait is the handle; a tiny piece right after it loses to it
                    if (Math.Abs(segs[i].End - t) <= near && CanDrag(segs[i])) { hov = i; hovEnd = true; }
                    else if (segs[i].At <= t && t <= segs[i].End) hov = i;
                    else if (i + 1 < segs.Count && segs[i + 1].At <= t) hov = i + 1;
                }
            }
            if (was != hov || wasEnd != hovEnd || wasLane != laneHov) Invalidate();
        }

        /// <summary>The row to pick for a lane: its group, or its point.</summary>
        int LaneRow(int k)
        {
            if (k < 0 || k >= lanes.Count || lanes[k].Count == 0) return -1;
            int row = lanes[k][0].Row, g = SeqModel.GroupOf(pts, row);
            return g >= 0 ? g : row;
        }

        // ---- the mouse ----

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag >= 0)
            {
                var s = segs[drag];
                double w = Math.Max(0, (s.Wait + (e.X - downX) * dragScale) * speed);
                double snap = (ModifierKeys & Keys.Shift) != 0 ? 1 : w < 1000 ? 10 : w < 10000 ? 50 : 500;
                double now = Math.Min(3600000, Math.Round(w / snap) * snap);
                if (now != dragWait) { dragWait = now; moved = true; Invalidate(); }
                Cursor = Cursors.SizeWE;
                return;
            }
            if (pan)
            {
                if (Math.Abs(e.X - downX) > 3) moved = true;
                if (moved) { from = Math.Max(0, Math.Min(total - span, downFrom - (e.X - downX) / Math.Max(1.0, Lane.Width) * span)); Invalidate(); }
                return;
            }
            base.OnMouseMove(e);
            Find(e.Location);
            Cursor = hovEnd ? Cursors.SizeWE : laneHov >= 0 || (hov >= 0 && segs[hov].Row >= 0) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e) { if (drag < 0) { hov = -1; hovEnd = false; laneHov = -1; } base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Find(e.Location);
            downX = e.X; moved = false;
            if (hovEnd) { drag = hov; dragWait = segs[hov].Wait * speed; dragScale = span / Math.Max(1.0, Lane.Width); }
            else { pan = true; downFrom = from; }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int d = drag; bool was = moved, click = pan && !moved;
            drag = -1; pan = false; moved = false;
            base.OnMouseUp(e);
            if (d >= 0)
            {
                var h = WaitChanged;
                if (was && h != null) h(segs[d].Row, (int)dragWait);
                Invalidate();
            }
            else if (click && laneHov >= 0) { var h = RowClicked; if (h != null && LaneRow(laneHov) >= 0) h(LaneRow(laneHov)); }
            else if (click && hov >= 0 && segs[hov].Row >= 0) { var h = RowClicked; if (h != null) h(segs[hov].Row); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (total > 0) Zoom(Ms(e.X), e.Delta > 0 ? 1 / 1.3 : 1.3);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (hov < 0) { from = 0; span = total; Invalidate(); } }

        void Zoom(double at, double k)
        {
            double s = Math.Max(Math.Min(20, total), Math.Min(total, span * k));
            double f = (at - from) / Math.Max(1, span);
            from = Math.Max(0, Math.Min(total - s, at - f * s));
            span = s;
            hov = -1;
            Invalidate();
        }

        protected override bool IsInputKey(Keys k) { var c = k & Keys.KeyCode; return c == Keys.Left || c == Keys.Right || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (total > 0 && e.Modifiers == Keys.None)
                switch (e.KeyCode)
                {
                    case Keys.Left: from = Math.Max(0, from - span * 0.15); Invalidate(); e.Handled = true; return;
                    case Keys.Right: from = Math.Max(0, Math.Min(total - span, from + span * 0.15)); Invalidate(); e.Handled = true; return;
                    case Keys.Add: case Keys.Oemplus: Zoom(from + span / 2, 1 / 1.3); e.Handled = true; return;
                    case Keys.Subtract: case Keys.OemMinus: Zoom(from + span / 2, 1.3); e.Handled = true; return;
                }
            base.OnKeyDown(e);
        }

        // ---- drawing ----

        static readonly double[] Ticks = { 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 15000, 30000, 60000, 120000, 300000, 600000, 1800000, 3600000, 7200000, 21600000 };

        static string TickText(double ms, double step)
        {
            if (step < 1000) return ms < 1000 && step < 100 ? ms.ToString("0", CultureInfo.CurrentCulture) + " ms" : (ms / 1000).ToString("0.###", CultureInfo.CurrentCulture) + " s";
            if (step < 60000 && ms < 60000) return (ms / 1000).ToString("0", CultureInfo.CurrentCulture) + " s";
            var t = TimeSpan.FromMilliseconds(ms);
            return (t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") : t.Minutes.ToString()) + ":" + t.Seconds.ToString("00");
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.85f))) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (segs.Count == 0 || total <= 0)
            {
                Theme.DrawText(g, "One round shows up here, point by point", Theme.F(12f), Theme.Faint, r);
                return;
            }
            var l = Lane;

            // the time along the top
            double want = span / Math.Max(1, l.Width) * Theme.SF(70), step = Ticks[Ticks.Length - 1];
            foreach (var t in Ticks) if (t >= want) { step = t; break; }
            using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.25f), 1f))
                for (double t = Math.Ceiling(from / step) * step; t <= from + span + 0.01; t += step)
                {
                    float x = X(t);
                    g.DrawLine(pen, x, Theme.SF(20), x, l.Bottom);
                    if (x < l.Right - Theme.SF(34)) Theme.DrawText(g, TickText(t, step), Theme.F(10f), Theme.Faint, new RectangleF(x + Theme.SF(3), Theme.SF(5), Theme.SF(70), Theme.SF(16)), StringAlignment.Near);
                }

            var clip = g.Save();
            g.SetClip(new RectangleF(l.X, 0, l.Width, Height), CombineMode.Intersect);
            // the parts at the start and at the end, on a darker ground
            for (int k = 0; k < 2; k++)
            {
                float a = k == 0 ? l.X : Math.Max(l.X, X(roundTo)), z = k == 0 ? Math.Min(l.Right, X(roundFrom)) : l.Right;
                if (z - a < 1 || (k == 0 ? roundFrom <= 0 : roundTo >= total)) continue;
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.10f))) g.FillRectangle(b, a, Theme.SF(20), z - a, l.Bottom - Theme.SF(20));
                using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.7f), Theme.SF(1.5f)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, k == 0 ? z : a, Theme.SF(4), k == 0 ? z : a, Lane.Bottom);
                if (z - a > Theme.SF(44))
                {
                    var tag = new RectangleF(z - Theme.SF(k == 0 ? 43 : 34), Theme.SF(4), Theme.SF(k == 0 ? 42 : 33), Theme.SF(15));
                    using (var b = new SolidBrush(Theme.Track)) g.FillRectangle(b, tag);
                    Theme.DrawText(g, k == 0 ? "START" : "END", Theme.F(9.5f, true), Theme.Accent2, tag);
                }
            }
            for (int k = 0; k < LaneCount; k++) DrawLane(g, k);
            var nf = Theme.F(11f, true);
            double shift = drag >= 0 ? dragWait / speed - segs[drag].Wait : 0;   // what comes after a dragged wait moves along
            float lastX = float.MinValue;
            for (int i = First(from); i < segs.Count; i++)
            {
                var s = segs[i];
                double off = drag >= 0 && i > drag ? shift : 0;
                float x0 = X(s.At + off);
                if (x0 > l.Right) break;
                float x1 = X(s.At + s.Act + off), x2 = X(s.End + off + (i == drag ? shift : 0));
                if (x2 - lastX < 0.7f && i != hov && i != liveSeg) continue;       // thinner than a pixel, on top of the last one
                lastX = x2;
                bool on = i == liveSeg, hot = i == hov || i == drag, some = s.Sometimes;
                var c = s.Row < 0 ? Theme.Muted : pts[Math.Min(s.Row, pts.Count - 1)].IsGroup ? Theme.Accent2 : Color(s.Row);
                if (s.Act > 0)
                {
                    var a = new RectangleF(x0, l.Y, Math.Max(Theme.SF(2), x1 - x0 - 1), l.Height);
                    using (var b = new SolidBrush(Theme.Fade(c, on ? 1f : some ? 0.4f : hot ? 0.95f : 0.75f))) g.FillRectangle(b, a);
                    if (some) using (var pen = new Pen(c, 1f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, a.X, a.Y, a.Width, a.Height - 1);
                }
                if (s.Wait > 0 || i == drag)
                {
                    var w = new RectangleF(x1, l.Y + l.Height * 0.32f, Math.Max(1, x2 - x1 - 1), l.Height * 0.36f);
                    using (var b = new SolidBrush(Theme.Fade(c, hot ? 0.42f : 0.22f))) g.FillRectangle(b, w);
                }
                if ((hovEnd && i == hov) || i == drag)
                    using (var pen = new Pen(Theme.Text, Theme.SF(2))) g.DrawLine(pen, x2, l.Y, x2, l.Bottom);
                string n = s.Row >= 0 && s.Row < nums.Length && nums[s.Row] > 0 ? nums[s.Row].ToString(CultureInfo.CurrentCulture) : "";
                float room = x2 - x0;
                if (n.Length > 0 && s.Act > 0 && room > Theme.SF(9 + 7 * n.Length))
                    Theme.DrawText(g, n, nf, x1 - x0 > Theme.SF(6 + 7 * n.Length) ? System.Drawing.Color.White : Theme.Text, new RectangleF(x1 - x0 > Theme.SF(6 + 7 * n.Length) ? x0 : x1 + Theme.SF(3), l.Y, Math.Max(x1 - x0, Theme.SF(8 + 8 * n.Length)), l.Height), x1 - x0 > Theme.SF(6 + 7 * n.Length) ? StringAlignment.Center : StringAlignment.Near);
                if (on)
                {
                    float px = Math.Min(x2 - 1, x0 + (float)((Environment.TickCount - liveAt) / Math.Max(1, span) * l.Width));
                    using (var pen = new Pen(Theme.Accent2, Theme.SF(2))) g.DrawLine(pen, px, l.Y - Theme.SF(5), px, l.Bottom + Theme.SF(4));
                }
            }
            g.Restore(clip);

            // what's under the mouse, along the bottom
            Theme.DrawText(g, Caption(), Theme.F(11f), hov >= 0 || drag >= 0 ? Theme.Text : Theme.Muted, new RectangleF(l.X, Height - Theme.SF(21), l.Width, Theme.SF(19)), StringAlignment.Near);
        }

        /// <summary>A part that plays alongside: its points small, over and over under the round.</summary>
        void DrawLane(Graphics g, int k)
        {
            var r = SideLane(k);
            int head = LaneRow(k);
            bool hot = k == laneHov, on = false;
            foreach (var s in lanes[k]) if (Array.IndexOf(liveSides, s.Row) >= 0) { on = true; break; }
            using (var b = new SolidBrush(Theme.Fade(Theme.Text, hot ? 0.10f : 0.05f))) g.FillRectangle(b, r);
            float last = float.MinValue;
            foreach (var s in lanes[k])
            {
                float x0 = X(s.At), x1 = X(s.At + s.Act), x2 = X(s.End);
                if (x2 < r.X) continue;
                if (x0 > r.Right) break;
                if (x2 - last < 0.7f) continue;
                last = x2;
                var c = pts[Math.Min(s.Row, pts.Count - 1)].IsGroup ? Theme.Accent2 : Color(s.Row);
                if (s.Act > 0) using (var b = new SolidBrush(Theme.Fade(c, on ? 0.95f : s.Sometimes ? 0.4f : 0.65f))) g.FillRectangle(b, x0, r.Y, Math.Max(Theme.SF(2), x1 - x0 - 1), r.Height);
                if (s.Wait > 0) using (var b = new SolidBrush(Theme.Fade(c, 0.18f))) g.FillRectangle(b, x1, r.Y + r.Height * 0.36f, Math.Max(1, x2 - x1 - 1), r.Height * 0.28f);
            }
            if (on) using (var pen = new Pen(Theme.Accent2, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            // its name, on the left where the round starts
            string n = head < 0 ? "" : RowName(head);
            var f = Theme.F(9.5f, true);
            float w = g.MeasureString(n, f).Width + Theme.SF(8);
            float x = X(roundFrom);
            var tag = new RectangleF(x - w >= r.X ? x - w : Math.Max(r.X, x), r.Y, Math.Min(w, r.Width), r.Height);
            using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.82f))) g.FillRectangle(b, tag);
            Theme.DrawText(g, n, f, on ? Theme.Accent2 : Theme.Text, tag);
        }

        string RowName(int row)
        {
            var p = pts[row];
            return p.IsGroup ? (string.IsNullOrEmpty(p.Name) ? "Group" : p.Name) : nums[row] + "  " + (string.IsNullOrEmpty(p.Name) ? SeqModel.ActionText(p) : p.Name);
        }

        static Color Color(int row) { return Theme.Kinds[row % Math.Min(4, Theme.Kinds.Length)]; }

        string Caption()
        {
            int i = drag >= 0 ? drag : hov;
            if (drag < 0 && laneHov >= 0 && LaneRow(laneHov) >= 0)
            {
                string x = SeqModel.Extras(pts[LaneRow(laneHov)]);
                return RowName(LaneRow(laneHov)) + "   ·   plays at the same time as the rest" + (x.Length > 0 ? "   ·   " + x : "") + (lanes.Count > MaxLanes ? "   ·   " + (lanes.Count - MaxLanes) + " more not shown" : "");
            }
            if (i < 0 || i >= segs.Count)
                return "One round: " + SeqModel.Duration(roundTo - roundFrom) + (more ? " and more" : "") + "   ·   drag the end of a wait to change it, scroll to zoom";
            var s = segs[i];
            if (s.Row < 0) return "Pause after the round: " + Wait(drag >= 0 ? dragWait : s.Wait * speed);
            var p = pts[s.Row];
            string name = p.IsGroup ? "After " + (string.IsNullOrEmpty(p.Name) ? "the group" : p.Name) : nums[s.Row] + "  " + (string.IsNullOrEmpty(p.Name) ? SeqModel.ActionText(p) : p.Name);
            string t = name + "   ·   at " + SeqModel.Duration(s.At) + "   ·   waits " + Wait(drag >= 0 ? dragWait : s.Wait * speed);
            string ex = SeqModel.Extras(p);
            if (drag < 0 && ex.Length > 0) t += "   ·   " + ex;
            return t;
        }

        static string Wait(double ms) { return ms.ToString("#,##0", CultureInfo.CurrentCulture) + " ms"; }
    }
}
