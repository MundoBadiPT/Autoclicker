using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The strip under the graph that plays a run back: play / pause, one step back or on, a track colored by the
    /// blocks it went through (drag it to rewind), a variable over the run, the speed, and what the variables were at that moment.
    /// </summary>
    class FlowTimeline : SkControl
    {
        const float H = 54, ChartH = 40;
        /// <summary>How high it wants to be: with a chart it's higher.</summary>
        public float Need { get { return chartVar == null ? H : H + ChartH; } }
        FlowPlayer player;
        string words = "";
        Func<int, Color> colorOf;
        bool dragging;
        public Func<int, Color> Colors { get { return colorOf; } }
        int hov = -1;
        const int BPlay = 0, BBack = 1, BNext = 2, BSpeed = 3, BClose = 4, BGif = 5, BVar = 6;

        public event Action<int> Button;       // 0 play / pause, 1 a step back, 2 a step on, 3 speed, 4 close, 5 save as a GIF, 6 which variable the chart shows
        public event Action<double> Seek;      // the track: go to this time (ms)

        public FlowTimeline() { AccessibleName = "Run timeline"; }

        /// <summary>What to show. Call it again whenever the head moved.</summary>
        public void Set(FlowPlayer p, string text, string chart, Func<int, Color> color)
        {
            player = p; words = text ?? ""; colorOf = color;
            bool taller = (chart == null) != (chartVar == null);
            if (chart != chartVar || p == null) line = null;
            chartVar = p == null ? null : chart;
            if (taller && Parent != null) Parent.PerformLayout();
            Invalidate();
        }

        // ---------------- the chart: one variable over the run ----------------

        string chartVar;
        List<KeyValuePair<double, double>> line;
        FlowTape lineOf; int lineSeen = -1;
        double low, high;
        int hovX = -1;

        /// <summary>The variable the chart shows (null: there's no chart).</summary>
        public string ChartVar { get { return chartVar; } }
        /// <summary>Where the menu of the chart's name opens.</summary>
        public Point ChartNameAt { get { var r = Btn(BVar); return new Point((int)r.X, (int)r.Y); } }

        RectangleF Chart { get { var t = Track; return chartVar == null ? RectangleF.Empty : new RectangleF(t.X, Theme.SF(33), t.Width, Theme.SF(ChartH - 6)); } }

        void ReadLine()
        {
            var tape = player.Tape;
            if (line != null && lineOf == tape && lineSeen == tape.Changes.Count) return;
            line = tape.Series(chartVar);
            lineOf = tape; lineSeen = tape.Changes.Count;
            low = high = line.Count == 0 ? 0 : line[0].Value;
            foreach (var kv in line) { low = Math.Min(low, kv.Value); high = Math.Max(high, kv.Value); }
        }

        /// <summary>The variable's value at a time (null: it wasn't set yet).</summary>
        double? ValueAt(double ms)
        {
            int lo = 0, hi = line.Count - 1;
            if (hi < 0 || line[0].Key > ms) return null;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (line[mid].Key <= ms) lo = mid; else hi = mid - 1; }
            return line[lo].Value;
        }

        void DrawChart(Graphics g, float hx)
        {
            ReadLine();
            var c = Chart;
            using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.6f))) g.FillRectangle(b, c);
            double span = Span, start = player.Tape.Start, range = high - low;
            float pad = Theme.SF(4);
            Func<double, float> y = v => range <= 0 ? c.Y + c.Height / 2f : c.Bottom - pad - (float)((v - low) / range) * (c.Height - 2 * pad);
            // it holds its value until the next change, so it's a line of steps. Many changes in one pixel: from the lowest to the highest.
            int px = Math.Max(1, (int)c.Width), at = 0;
            var pts = new List<PointF>();
            double now = 0; bool any = false;
            for (int x = 0; x < px; x++)
            {
                double until = start + span * (x + 1) / px, lo = now, hi = now, was = now;
                bool here = false, had = any;
                while (at < line.Count && line[at].Key <= until)
                {
                    now = line[at++].Value;
                    if (!here && !had) lo = hi = now;
                    lo = Math.Min(lo, now); hi = Math.Max(hi, now);
                    here = any = true;
                }
                if (!any) continue;
                float gx = c.X + x + 0.5f;
                if (here && had) { pts.Add(new PointF(gx, y(was))); if (lo < Math.Min(was, now)) pts.Add(new PointF(gx, y(lo))); if (hi > Math.Max(was, now)) pts.Add(new PointF(gx, y(hi))); }
                if (here || pts.Count == 0 || x == px - 1) pts.Add(new PointF(gx, y(now)));
            }
            if (pts.Count > 1)
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pen, pts.ToArray());
            // what hasn't been played yet is faded, like on the track
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.55f))) if (hx < c.Right) g.FillRectangle(b, hx, c.Y, c.Right - hx, c.Height);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, c.X, c.Y, c.Width, c.Height);
            // its name (a button), its value where the head or the mouse is, and its range
            var nr = Btn(BVar);
            using (var b = new SolidBrush(hov == BVar ? Theme.TrackHover : Theme.Fade(Theme.Card, 0.7f))) g.FillRectangle(b, nr);
            Theme.DrawText(g, chartVar, Theme.F(11f, true), Theme.Text, new RectangleF(nr.X + Theme.SF(6), nr.Y, nr.Width - Theme.SF(20), nr.Height), StringAlignment.Near);
            Glyphs.Draw(g, "chevdown", nr.Right - Theme.SF(9), nr.Y + nr.Height / 2f, Theme.SF(9), Theme.Muted);
            bool peek = hovX >= 0 && !dragging;
            var val = ValueAt(peek ? start + span * Math.Max(0, Math.Min(1, (hovX - c.X) / c.Width)) : player.Now);
            float tx = c.Right + Theme.SF(8), tw = Width - Theme.SF(4) - tx;
            Theme.DrawText(g, val == null ? "not set yet" : Vars.Show(val.Value), Theme.F(12.5f, true), Theme.Text, new RectangleF(tx, c.Y, tw, c.Height * 0.52f), StringAlignment.Near);
            Theme.DrawText(g, range <= 0 ? "never changes" : Vars.Show(low) + " to " + Vars.Show(high), Theme.F(10f), Theme.Muted, new RectangleF(tx, c.Y + c.Height * 0.5f, tw, c.Height * 0.5f), StringAlignment.Near);
            if (peek) using (var pen = new Pen(Theme.Fade(Theme.Text, 0.6f), 1f)) g.DrawLine(pen, hovX, c.Y, hovX, c.Bottom);
        }

        RectangleF Btn(int k)
        {
            float h = Theme.SF(26), y = Theme.SF(4);
            switch (k)
            {
                case BPlay: return new RectangleF(Theme.SF(4), y, Theme.SF(34), h);
                case BBack: return new RectangleF(Theme.SF(42), y, Theme.SF(26), h);
                case BNext: return new RectangleF(Theme.SF(70), y, Theme.SF(26), h);
                case BSpeed: return new RectangleF(Width - Theme.SF(30 + 50), y, Theme.SF(46), h);
                case BVar: return chartVar == null ? RectangleF.Empty : new RectangleF(Theme.SF(4), Theme.SF(33), Theme.SF(92), Theme.SF(ChartH - 6));
                case BGif: return new RectangleF(Width - Theme.SF(30 + 50 + 42), y, Theme.SF(38), h);
                default: return new RectangleF(Width - Theme.SF(30), y, Theme.SF(26), h);
            }
        }

        RectangleF Track { get { float x = Theme.SF(106); return new RectangleF(x, Theme.SF(7), Math.Max(20, Width - Theme.SF(122 + 10) - x), Theme.SF(20)); } }

        int BtnAt(Point p) { for (int k = 0; k <= BVar; k++) if (Btn(k).Contains(p)) return k; return -1; }

        double Span { get { return player == null ? 0 : Math.Max(1, player.Tape.Length - player.Tape.Start); } }

        void SeekTo(int x)
        {
            var t = Track;
            if (player == null || Seek == null) return;
            Seek(player.Tape.Start + Span * Math.Max(0, Math.Min(1, (x - t.X) / t.Width)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (RectangleF.Inflate(Track, 2, Theme.SF(5)).Contains(e.Location) || Chart.Contains(e.Location)) { dragging = true; SeekTo(e.X); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { SeekTo(e.X); return; }
            int h = BtnAt(e.Location), x = Chart.Contains(e.Location) ? e.X : -1;
            if (h != hov || x != hovX) { hov = h; hovX = x; Invalidate(); }
            Cursor = h >= 0 || x >= 0 || Track.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; return; }
            if (e.Button != MouseButtons.Left) return;
            int k = BtnAt(e.Location);
            if (k >= 0 && Button != null) Button(k);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hov >= 0 || hovX >= 0) { hov = hovX = -1; Invalidate(); } }

        /// <summary>"0:07.4", "12:05", "1:02:05".</summary>
        public static string Clock(double ms)
        {
            var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
            if (t.TotalMinutes < 1) return "0:" + t.Seconds.ToString("00") + "." + (t.Milliseconds / 100);
            if (t.TotalHours < 1) return t.Minutes + ":" + t.Seconds.ToString("00");
            return (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        protected override void Draw(Graphics g)
        {
            bool glass = Backdrop.Active(this);
            using (var b = new SolidBrush(glass ? Color.FromArgb(Theme.Light ? 26 : 64, 0, 0, 0) : Theme.Track)) g.FillRectangle(b, ClientRectangle);
            using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (player == null) return;
            var tape = player.Tape;
            for (int k = 0; k <= BGif; k++)
            {
                var r = Btn(k);
                bool hot = hov == k;
                if (k == BPlay) using (var b = Theme.Grad(r, false)) g.FillRectangle(b, r);
                else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Fade(Theme.Card, 0.7f))) g.FillRectangle(b, r);
                if (hot && k == BPlay) using (var b = new SolidBrush(Color.FromArgb(36, 255, 255, 255))) g.FillRectangle(b, r);
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                if (k == BPlay && player.Playing)
                {
                    float w = Theme.SF(3.5f), h = Theme.SF(12);
                    using (var b = new SolidBrush(Theme.OnAccent)) { g.FillRectangle(b, cx - w * 1.6f, cy - h / 2, w, h); g.FillRectangle(b, cx + w * 0.6f, cy - h / 2, w, h); }
                }
                else if (k == BGif) Theme.DrawText(g, "GIF", Theme.F(11f, true), Theme.Text, r);
                else if (k == BSpeed) Theme.DrawText(g, player.SpeedText, Theme.F(11f, true), Theme.Text, r);
                else Glyphs.Draw(g, k == BPlay ? "play" : k == BBack ? "left" : k == BNext ? "right" : "x", cx, cy, Theme.SF(k == BPlay ? 13 : 11), k == BPlay ? Theme.OnAccent : Theme.Text);
            }
            // the track: every pixel has the color of the block the run was in then
            var t = Track;
            using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.9f))) g.FillRectangle(b, t);
            double span = Span, start = tape.Start;
            if (tape.Moves.Count > 0)
            {
                int px = Math.Max(1, (int)t.Width);
                int from = 0; Color last = Color.Empty;
                for (int x = 0; x <= px; x++)
                {
                    Color c = Color.Empty;
                    if (x < px)
                    {
                        int m = tape.MoveAt(start + span * (x + 0.5) / px);
                        c = colorOf == null || m < 0 ? Theme.Accent1 : colorOf(tape.Moves[m].Step);
                    }
                    if (x > 0 && c != last) { using (var b = new SolidBrush(Theme.Fade(last, 0.75f))) g.FillRectangle(b, t.X + from, t.Y, x - from, t.Height); from = x; }
                    last = c;
                }
                // where each round began (when there's room to see them)
                int rounds = tape.Moves[tape.Moves.Count - 1].Round - tape.Moves[0].Round;
                if (rounds > 0 && rounds < t.Width / Theme.SF(8))
                    using (var pen = new Pen(Theme.Fade(Color.White, 0.8f), 1f))
                        for (int i = 1; i < tape.Moves.Count; i++)
                            if (tape.Moves[i].Round != tape.Moves[i - 1].Round) { float x = t.X + (float)((tape.Moves[i].At - start) / span) * t.Width; g.DrawLine(pen, x, t.Y, x, t.Bottom); }
            }
            float hx = t.X + (float)Math.Max(0, Math.Min(1, (player.Now - start) / span)) * t.Width;
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.55f))) g.FillRectangle(b, hx, t.Y, t.Right - hx, t.Height);
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, hx - Theme.SF(1.5f), t.Y - Theme.SF(3), Theme.SF(3), t.Height + Theme.SF(6));
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, t.X, t.Y, t.Width, t.Height);
            if (chartVar != null) DrawChart(g, hx);
            Theme.DrawText(g, words, Theme.F(11f, true), Theme.Text, new RectangleF(Theme.SF(6), Height - Theme.SF(H - 31), Width - Theme.SF(12), Theme.SF(20)), StringAlignment.Near);
        }
    }
}
