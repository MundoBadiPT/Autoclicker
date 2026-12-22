using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// A small dashboard chart drawn with GDI+: lines, bars (with an optional dashed trend line) or
    /// 100% stacked bars. New data animates in; hovering a column shows its exact values.
    /// </summary>
    class ChartView : Control
    {
        public enum Kinds { Line, Bars, Stacked }

        public class Series
        {
            public string Name;
            public Color Color;
            public double[] Values = new double[0];
        }

        public string Title = "";
        public Kinds Kind = Kinds.Bars;
        public bool Trend;                         // dashed best-fit line over the bars
        public Func<double, string> Format = v => v.ToString("0");
        public string EmptyText = "No runs in this range yet.";
        string[] cats = new string[0];
        readonly List<Series> series = new List<Series>();
        double[][] shown = new double[0][];        // what's drawn (animates toward the data)
        double[][] from = new double[0][];
        readonly Timer anim = new Timer { Interval = 16 };
        int animStart, hover = -1;
        const int AnimMs = 320;

        public ChartView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.Chart;
            anim.Tick += (s, e) =>
            {
                float t = Math.Min(1f, (Environment.TickCount - animStart) / (float)AnimMs);
                float k = 1 - (1 - t) * (1 - t) * (1 - t);   // ease out
                for (int i = 0; i < series.Count; i++)
                    for (int j = 0; j < cats.Length; j++)
                        shown[i][j] = from[i][j] + (series[i].Values[j] - from[i][j]) * k;
                if (t >= 1) anim.Stop();
                Invalidate();
            };
        }

        /// <summary>New data: categories along the bottom, one value per category in each series.</summary>
        public void SetData(string[] categories, IList<Series> data)
        {
            bool sameShape = categories.Length == cats.Length && data.Count == series.Count;
            var old = shown;
            cats = categories;
            series.Clear();
            series.AddRange(data);
            from = new double[series.Count][];
            shown = new double[series.Count][];
            for (int i = 0; i < series.Count; i++)
            {
                from[i] = new double[cats.Length];
                shown[i] = new double[cats.Length];
                for (int j = 0; j < cats.Length; j++)
                    from[i][j] = sameShape && i < old.Length && j < old[i].Length ? old[i][j] : 0;
            }
            hover = -1;
            AccessibleName = Title;
            AccessibleDescription = Describe();
            if (IsHandleCreated && Visible) { animStart = Environment.TickCount; anim.Start(); }
            else { for (int i = 0; i < series.Count; i++) Array.Copy(series[i].Values, shown[i], cats.Length); }
            Invalidate();
        }

        string Describe()
        {
            if (cats.Length == 0 || series.Count == 0) return EmptyText;
            return string.Join("; ", series.Select(s => s.Name + " total " + Format(s.Values.Sum())));
        }

        bool Empty { get { return cats.Length == 0 || series.All(s => s.Values.All(v => v <= 0)); } }

        RectangleF Plot()
        {
            float left = Theme.SF(Kind == Kinds.Stacked ? 40 : 44), top = Theme.SF(52), right = Theme.SF(12), bottom = Theme.SF(Kind == Kinds.Stacked ? 46 : 26);
            return new RectangleF(left, top, Math.Max(10, Width - left - right), Math.Max(10, Height - top - bottom));
        }

        static double NiceMax(double v)
        {
            if (v <= 0) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (double m in new[] { 1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 }) if (v <= m * p) return m * p;
            return 10 * p;
        }

        // round steps for the 4 grid lines, so labels read 1, 2, 3, 4 or 15m, 30m, 45m, 1h
        static readonly double[] Steps = { 0.25, 0.5, 1, 2, 5, 10, 15, 20, 25, 30, 50, 60, 90, 100, 120, 180, 200, 240, 250, 300, 360, 480, 500, 600, 720, 1000, 1200, 1500, 2000, 2400, 2500, 3000, 5000, 6000, 10000 };

        double Max()
        {
            if (Kind == Kinds.Stacked) return 1;
            double m = 0;
            foreach (var s in series) foreach (var v in s.Values) m = Math.Max(m, v);
            if (m <= 0) return 1;
            foreach (double st in Steps) if (st * 4 >= m * 1.02) return st * 4;
            return NiceMax(m * 1.05);
        }

        float ColX(RectangleF p, int j) { return p.X + p.Width * (j + 0.5f) / Math.Max(1, cats.Length); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = Plot();
            int h = -1;
            if (cats.Length > 0 && e.X >= p.X && e.X <= p.Right && e.Y >= p.Y - Theme.SF(10) && e.Y <= p.Bottom + Theme.SF(20))
                h = Math.Max(0, Math.Min(cats.Length - 1, (int)((e.X - p.X) / (p.Width / cats.Length))));
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            if (!Backdrop.Paint(g, this)) g.Clear(BackColor);
            Theme.Hi(g);

            // frame like a dashboard tile
            var tile = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(tile, Theme.SF(12)))
            {
                using (var b = new SolidBrush(Theme.Raised)) g.FillPath(b, path);
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }
            Theme.DrawText(g, Title, Theme.F(13f, true), Theme.Text, new RectangleF(0, Theme.SF(8), Width, Theme.SF(22)));

            // legend (centered under the title)
            if (series.Count > 1 || Kind == Kinds.Stacked)
            {
                var lf = Theme.F(10.5f);
                float total = 0;
                var widths = series.Select(s => g.MeasureString(s.Name, lf).Width + Theme.SF(18)).ToList();
                total = widths.Sum() + Theme.SF(10) * (series.Count - 1);
                float x = (Width - total) / 2f, y = Theme.SF(31);
                for (int i = 0; i < series.Count; i++)
                {
                    using (var b = new SolidBrush(series[i].Color)) g.FillEllipse(b, x, y + Theme.SF(3), Theme.SF(9), Theme.SF(9));
                    Theme.DrawText(g, series[i].Name, lf, Theme.Muted, new RectangleF(x + Theme.SF(13), y, widths[i], Theme.SF(15)), StringAlignment.Near);
                    x += widths[i] + Theme.SF(10);
                }
            }

            var p = Plot();
            if (Empty)
            {
                Theme.DrawText(g, EmptyText, Theme.F(12f), Theme.Muted, p, StringAlignment.Center, StringAlignment.Center, true);
                return;
            }
            double max = Max();

            // grid + y labels
            var tf = Theme.F(9.5f);
            using (var grid = new Pen(Theme.Fade(Theme.CardBorder, 0.8f), 1f))
                for (int i = 0; i <= 4; i++)
                {
                    float y = p.Bottom - p.Height * i / 4f;
                    g.DrawLine(grid, p.X, y, p.Right, y);
                    double v = max * i / 4.0;
                    string t = Kind == Kinds.Stacked ? (int)Math.Round(v * 100) + "%" : Format(v);
                    Theme.DrawText(g, t, tf, Theme.Faint, new RectangleF(0, y - Theme.SF(8), p.X - Theme.SF(5), Theme.SF(16)), StringAlignment.Far);
                }

            // x labels: skip some when they'd crowd
            float slot = p.Width / cats.Length;
            int every = Math.Max(1, (int)Math.Ceiling(Theme.SF(Kind == Kinds.Stacked ? 10 : 30) / slot));
            for (int j = 0; j < cats.Length; j++)
            {
                if (j % every != 0 && j != hover) continue;
                var r = new RectangleF(ColX(p, j) - slot * every / 2f - Theme.SF(10), p.Bottom + Theme.SF(4), slot * every + Theme.SF(20), Theme.SF(14));
                if (Kind == Kinds.Stacked)
                {
                    // long names: angled like a spreadsheet chart
                    var st = g.Save();
                    g.TranslateTransform(ColX(p, j) + Theme.SF(4), p.Bottom + Theme.SF(6));
                    g.RotateTransform(-35);
                    string name = cats[j].Length > 12 ? cats[j].Substring(0, 11) + "…" : cats[j];
                    var w = g.MeasureString(name, tf).Width;
                    Theme.DrawText(g, name, tf, j == hover ? Theme.Text : Theme.Faint, new RectangleF(-w, -Theme.SF(7), w + Theme.SF(2), Theme.SF(14)), StringAlignment.Far);
                    g.Restore(st);
                }
                else Theme.DrawText(g, cats[j], tf, j == hover ? Theme.Text : Theme.Faint, r);
            }

            if (hover >= 0)
                using (var b = new SolidBrush(Theme.Fade(Theme.Text, 0.05f))) g.FillRectangle(b, p.X + slot * hover, p.Y, slot, p.Height);

            switch (Kind)
            {
                case Kinds.Bars: DrawBars(g, p, max, slot); break;
                case Kinds.Line: DrawLines(g, p, max); break;
                case Kinds.Stacked: DrawStacked(g, p, slot); break;
            }
            if (hover >= 0) DrawTip(g, p);
        }

        void DrawBars(Graphics g, RectangleF p, double max, float slot)
        {
            var s = series[0];
            float bw = Math.Max(Theme.SF(2), Math.Min(Theme.SF(26), slot * 0.62f));
            for (int j = 0; j < cats.Length; j++)
            {
                float h = (float)(p.Height * Math.Max(0, shown[0][j]) / max);
                if (h < 0.5f) continue;
                var r = new RectangleF(ColX(p, j) - bw / 2f, p.Bottom - h, bw, h);
                using (var path = Theme.Round(r, Math.Min(Theme.SF(4), bw / 2f)))
                using (var b = new LinearGradientBrush(new RectangleF(r.X, p.Y - 1, r.Width, p.Height + 2), Theme.Mix(s.Color, Color.White, 0.18f), Theme.Mix(s.Color, Color.Black, 0.12f), 90f))
                    g.FillPath(b, path);
            }
            if (Trend && cats.Length >= 3)
            {
                // least-squares line through the real values (not the animating ones)
                double n = cats.Length, sx = 0, sy = 0, sxy = 0, sxx = 0;
                for (int j = 0; j < cats.Length; j++) { sx += j; sy += s.Values[j]; sxy += j * s.Values[j]; sxx += j * j; }
                double den = n * sxx - sx * sx;
                if (Math.Abs(den) > 1e-9)
                {
                    double slope = (n * sxy - sx * sy) / den, icpt = (sy - slope * sx) / n;
                    Func<int, float> Y = j => (float)(p.Bottom - p.Height * Math.Max(0, Math.Min(max, icpt + slope * j)) / max);
                    using (var pen = new Pen(Theme.Mix(s.Color, Color.White, 0.25f), Theme.SF(1.6f)) { DashStyle = DashStyle.Dash })
                        g.DrawLine(pen, ColX(p, 0), Y(0), ColX(p, cats.Length - 1), Y(cats.Length - 1));
                }
            }
        }

        void DrawLines(Graphics g, RectangleF p, double max)
        {
            for (int i = series.Count - 1; i >= 0; i--)
            {
                var pts = new PointF[cats.Length];
                for (int j = 0; j < cats.Length; j++) pts[j] = new PointF(ColX(p, j), (float)(p.Bottom - p.Height * Math.Max(0, shown[i][j]) / max));
                if (pts.Length > 1)
                {
                    // soft fill under the first series
                    if (i == 0)
                        using (var gp = new GraphicsPath())
                        {
                            gp.AddLines(pts);
                            gp.AddLine(pts[pts.Length - 1], new PointF(pts[pts.Length - 1].X, p.Bottom));
                            gp.AddLine(new PointF(pts[0].X, p.Bottom), pts[0]);
                            using (var b = new LinearGradientBrush(p, Theme.Fade(series[i].Color, 0.28f), Theme.Fade(series[i].Color, 0f), 90f)) g.FillPath(b, gp);
                        }
                    using (var pen = new Pen(series[i].Color, Theme.SF(2.2f)) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
                }
                float d = Theme.SF(pts.Length > 40 ? 3 : 5);
                using (var b = new SolidBrush(series[i].Color))
                    foreach (var pt in pts) g.FillEllipse(b, pt.X - d / 2f, pt.Y - d / 2f, d, d);
            }
        }

        void DrawStacked(Graphics g, RectangleF p, float slot)
        {
            float bw = Math.Max(Theme.SF(6), Math.Min(Theme.SF(34), slot * 0.6f));
            var lf = Theme.F(9.5f, true);
            for (int j = 0; j < cats.Length; j++)
            {
                double total = 0;
                for (int i = 0; i < series.Count; i++) total += Math.Max(0, series[i].Values[j]);
                if (total <= 0) continue;
                float y = p.Bottom;
                for (int i = 0; i < series.Count; i++)
                {
                    float h = (float)(p.Height * Math.Max(0, shown[i][j]) / total);
                    if (h < 0.5f) continue;
                    var r = new RectangleF(ColX(p, j) - bw / 2f, y - h, bw, h);
                    using (var b = new SolidBrush(series[i].Color)) g.FillRectangle(b, r);
                    if (h > Theme.SF(14) && bw > Theme.SF(14))
                        Theme.DrawText(g, ((int)Math.Round(series[i].Values[j])).ToString(), lf, Color.FromArgb(40, 30, 10), r);
                    y -= h;
                }
            }
        }

        void DrawTip(Graphics g, RectangleF p)
        {
            var lines = new List<string> { cats[hover] };
            double total = series.Sum(s => Math.Max(0, s.Values[hover]));
            foreach (var s in series)
            {
                double v = s.Values[hover];
                string t = s.Name + ": " + Format(v);
                if (Kind == Kinds.Stacked && total > 0) t += " (" + (int)Math.Round(v * 100 / total) + "%)";
                lines.Add(t);
            }
            var f = Theme.F(10.5f);
            float w = lines.Max(l => g.MeasureString(l, f).Width) + Theme.SF(14), lh = Theme.SF(15);
            float h = lh * lines.Count + Theme.SF(8);
            float x = ColX(p, hover) + Theme.SF(10);
            if (x + w > Width - Theme.SF(4)) x = ColX(p, hover) - Theme.SF(10) - w;
            var r = new RectangleF(Math.Max(Theme.SF(4), x), p.Y, w, h);
            using (var path = Theme.Round(r, Theme.SF(6)))
            {
                using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.94f))) g.FillPath(b, path);
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }
            for (int i = 0; i < lines.Count; i++)
                Theme.DrawText(g, lines[i], i == 0 ? Theme.F(10.5f, true) : f, i == 0 ? Theme.Text : Theme.Muted,
                    new RectangleF(r.X + Theme.SF(7), r.Y + Theme.SF(4) + i * lh, r.Width - Theme.SF(10), lh), StringAlignment.Near);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { anim.Stop(); anim.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Slicer buttons: pick one or more (or "All"). Wraps onto more lines when needed.</summary>
    class ChipBar : Control
    {
        string[] items = new string[0];
        readonly HashSet<string> picked = new HashSet<string>();
        readonly List<RectangleF> boxes = new List<RectangleF>();
        int hover = -1;
        public const string AllLabel = "All";
        public event EventHandler Changed;
        public event EventHandler HeightChanged;

        public ChipBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.List;
        }

        /// <summary>Empty = everything.</summary>
        public ICollection<string> Picked { get { return picked; } }

        public void SetItems(IEnumerable<string> names)
        {
            items = names.ToArray();
            picked.IntersectWith(items);
            Measure();
            Invalidate();
        }

        public int Needed { get; private set; }

        void Measure()
        {
            boxes.Clear();
            using (var g = CreateGraphics())
            {
                var f = Theme.F(11.5f, true);
                float x = 0, y = 0, h = Theme.SF(26), gap = Theme.SF(6);
                for (int i = 0; i <= items.Length; i++)
                {
                    string t = i == 0 ? AllLabel : items[i - 1];
                    float w = Math.Min(Width, g.MeasureString(t, f).Width + Theme.SF(22));
                    if (x > 0 && x + w > Width) { x = 0; y += h + gap; }
                    boxes.Add(new RectangleF(x, y, w, h));
                    x += w + gap;
                }
                int need = (int)(y + h + 1);
                if (need != Needed) { Needed = need; var e = HeightChanged; if (e != null) e(this, EventArgs.Empty); }
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) Measure(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Measure(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = boxes.FindIndex(b => b.Contains(e.Location));
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = boxes.FindIndex(b => b.Contains(e.Location));
            if (i < 0) return;
            if (i == 0) picked.Clear();
            else
            {
                string t = items[i - 1];
                if (!picked.Remove(t)) picked.Add(t);
                if (picked.Count == items.Length) picked.Clear();   // all picked = All
            }
            Invalidate();
            var h = Changed; if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            if (!Backdrop.Paint(g, this)) g.Clear(BackColor);
            Theme.Hi(g);
            if (boxes.Count != items.Length + 1) Measure();
            for (int i = 0; i < boxes.Count; i++)
            {
                bool on = i == 0 ? picked.Count == 0 : picked.Contains(items[i - 1]);
                var r = boxes[i];
                r.Inflate(-0.5f, -0.5f);
                using (var path = Theme.Round(r, Theme.SF(8)))
                {
                    if (on) using (var b = Theme.Grad(r, false)) g.FillPath(b, path);
                    else using (var b = new SolidBrush(i == hover ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                    if (!on) using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
                }
                Theme.DrawText(g, i == 0 ? AllLabel : items[i - 1], Theme.F(11.5f, true), on ? Theme.OnAccent : Theme.Muted, r);
            }
        }
    }
}
