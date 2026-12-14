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

namespace AC
{
    /// <summary>
    /// Every kind of step as a tile, in 5 groups (keys, mouse, waits, logic, numbers).
    /// Add step and the step's kind both open it. Arrow keys and Enter work too.
    /// </summary>
    class StepPalette : Control
    {
        public static readonly string[] Groups = { "KEYS", "MOUSE", "WAIT", "LOGIC", "NUMBERS" };
        static readonly int[][] Kinds =
        {
            new[] { 0, 1, 4, 2, 3 },
            new[] { 6, 7, 8, 9 },
            new[] { 5, 12, 11, 19 },
            new[] { 10, 13, 14, 15, 16 },
            new[] { 17, 18 }
        };
        static readonly string[] Titles = { "Press", "Hold", "Key down", "Key up", "Type", "Wait", "Click", "Move", "Scroll", "Drag", "Repeat", "Wait for color", "Wait for image", "If", "Counter", "Find any", "Run macro", "Set", "Read number", "Window" };
        static readonly string[] Subs = { "a key or a combo", "a key for some time", "keep a key held", "let go of a key", "write some text", "pause for some time", "here or at a spot", "to a spot", "turn the wheel", "from a spot to another",
                                          "go back and repeat", "until a pixel changes", "until a picture shows", "check, then jump", "stop after N times", "one of a few pictures", "play another macro", "math with variables", "from the screen", "wait, or bring it front" };
        static readonly StepKind[] GroupKind = { StepKind.Press, StepKind.Click, StepKind.Wait, StepKind.Repeat, StepKind.ReadNumber };

        readonly string title;
        readonly int current;
        int hov = -1, key = -1;
        public event Action<StepKind> Picked;

        const float TileW = 112, TileH = 40, Pad = 10, Head = 30, GroupHead = 20, Gap = 3;

        public StepPalette(string title, int current)
        {
            this.title = title;
            this.current = current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            int rows = Kinds.Max(k => k.Length);
            Size = new Size(Theme.S(Pad * 2 + TileW * 5 + Gap * 4), Theme.S(Head + GroupHead + rows * (TileH + Gap) - Gap + Pad));
            key = current >= 0 ? Array.FindIndex(All(), t => t == current) : 0;
        }

        static int[] All() { return Kinds.SelectMany(k => k).ToArray(); }

        RectangleF Tile(int g, int r)
        {
            return new RectangleF(Theme.SF(Pad + g * (TileW + Gap)), Theme.SF(Head + GroupHead + r * (TileH + Gap)), Theme.SF(TileW), Theme.SF(TileH));
        }

        int At(Point p)
        {
            int n = 0;
            for (int g = 0; g < Kinds.Length; g++)
                for (int r = 0; r < Kinds[g].Length; r++, n++)
                    if (Tile(g, r).Contains(p)) return n;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hov) { hov = i; if (i >= 0) key = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = At(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) Pick(i);
        }

        void Pick(int i) { var h = Picked; if (h != null) h((StepKind)All()[i]); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // where the key focus is: group and row
            int g = 0, r = 0, n = 0, k = Math.Max(0, key);
            for (int gi = 0; gi < Kinds.Length; gi++) { if (k < n + Kinds[gi].Length) { g = gi; r = k - n; break; } n += Kinds[gi].Length; }
            switch (e.KeyCode)
            {
                case Keys.Up: r = Math.Max(0, r - 1); break;
                case Keys.Down: r = Math.Min(Kinds[g].Length - 1, r + 1); break;
                case Keys.Left: g = Math.Max(0, g - 1); r = Math.Min(r, Kinds[g].Length - 1); break;
                case Keys.Right: g = Math.Min(Kinds.Length - 1, g + 1); r = Math.Min(r, Kinds[g].Length - 1); break;
                case Keys.Enter: case Keys.Space: Pick(k); e.Handled = true; return;
                default: base.OnKeyDown(e); return;
            }
            key = Kinds.Take(g).Sum(x => x.Length) + r;
            e.Handled = true;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.Clear(Theme.Card);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            Theme.DrawText(g, title, Theme.F(11f, true), Theme.Muted, new RectangleF(Theme.SF(Pad), 0, Width - Theme.SF(Pad * 2), Theme.SF(Head)), StringAlignment.Near);
            int n = 0;
            for (int gi = 0; gi < Kinds.Length; gi++)
            {
                var c = StepRow.KindColor(GroupKind[gi]);
                var t0 = Tile(gi, 0);
                Theme.DrawText(g, Groups[gi], Theme.F(10f, true), c, new RectangleF(t0.X, Theme.SF(Head), t0.Width, Theme.SF(GroupHead - 4)), StringAlignment.Near, StringAlignment.Near);
                for (int r = 0; r < Kinds[gi].Length; r++, n++)
                {
                    int kind = Kinds[gi][r];
                    var rc = Tile(gi, r);
                    bool hot = n == hov || (hov < 0 && n == key && Focused), cur = kind == current;
                    using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Fade(Theme.Track, 0.9f))) g.FillRectangle(b, rc);
                    using (var b = new SolidBrush(c)) g.FillRectangle(b, rc.X, rc.Y, Theme.SF(3), rc.Height);
                    if (cur) using (var pen = new Pen(c, Theme.SF(1.5f))) g.DrawRectangle(pen, rc.X + 0.75f, rc.Y + 0.75f, rc.Width - 1.5f, rc.Height - 1.5f);
                    var tr = new RectangleF(rc.X + Theme.SF(9), rc.Y + Theme.SF(4), rc.Width - Theme.SF(12), Theme.SF(17));
                    Theme.DrawText(g, Titles[kind], Theme.F(11.5f, true), Theme.Text, tr, StringAlignment.Near);
                    tr.Offset(0, Theme.SF(15));
                    Theme.DrawText(g, Subs[kind], Theme.F(9.5f), Theme.Faint, tr, StringAlignment.Near);
                }
            }
        }

        /// <summary>Shows it under (or over, if there's no room) a control. It closes itself when a kind is picked.</summary>
        public static ToolStripDropDown ShowAt(Control anchor, Point at, StepPalette p)
        {
            var dd = new ToolStripDropDown { Renderer = new Tray.DarkRenderer(), DropShadowEnabled = true, AutoSize = true };
            var host = new ToolStripControlHost(p) { AutoSize = false, Size = p.Size, Margin = Padding.Empty, Padding = Padding.Empty };
            dd.Items.Add(host);
            p.Picked += k => dd.Close();
            dd.Closed += (s, e) => anchor.BeginInvoke(new Action(dd.Dispose));
            dd.Show(anchor, at);
            p.Focus();
            return dd;
        }
    }

    /// <summary>
    /// A row of square, full-height actions with a label on the left (for picked steps).
    /// </summary>
    class ActionBar : SkControl
    {
        public string Label = "";
        public string[] Items = new string[0];
        public bool[] Danger;
        int hov = -1;
        public event Action<int> Chosen;

        float LabelW { get { return string.IsNullOrEmpty(Label) ? 0 : TextRenderer.MeasureText(Label, Theme.F(12f, true), Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(20); } }

        /// <summary>Each action gets room for its words, and the spare room is shared out evenly.</summary>
        RectangleF Cell(int i)
        {
            var f = Theme.F(11.5f, true);
            var ws = Items.Select(t => (float)TextRenderer.MeasureText(t, f, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.SF(12)).ToArray();
            float x0 = LabelW, spare = Math.Max(0, Width - x0 - ws.Sum()) / Math.Max(1, Items.Length);
            float x = x0;
            for (int k = 0; k < i; k++) x += ws[k] + spare;
            return new RectangleF(x, 0, ws[i] + spare, Height);
        }

        int At(Point p) { for (int i = 0; i < Items.Length; i++) if (Cell(i).Contains(p)) return i; return -1; }
        protected override bool Hit(Point p) { return At(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i != hov) { hov = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnPress(Point p) { int i = At(p); if (i >= 0) { var h = Chosen; if (h != null) h(i); } }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0, 0, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(Theme.Mix(Theme.Card, Theme.Accent1, 0.22f))) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.7f), 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (LabelW > 0) Theme.DrawText(g, Label, Theme.F(12f, true), Theme.Text, new RectangleF(Theme.SF(10), 0, LabelW - Theme.SF(10), Height), StringAlignment.Near);
            for (int i = 0; i < Items.Length; i++)
            {
                var c = Cell(i);
                bool hot = i == hov && !Locked;
                if (hot) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.3f))) g.FillRectangle(b, c);
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.14f), 1f)) g.DrawLine(pen, c.X, Theme.SF(6), c.X, Height - Theme.SF(6));
                bool danger = Danger != null && i < Danger.Length && Danger[i];
                Theme.DrawText(g, Items[i], Theme.F(11.5f, true), Theme.Fade(danger ? Theme.Danger1 : Theme.Text, Alpha), c);
            }
        }
    }
}
