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
            {
                // blocks: walk them (loops count their laps, If its first branch)
                double sp = speed;
                bool u;
                var blk = Logic.EstimateMs(st, s => StepMs(s, gapMs, sp), out u);
                if (blk.HasValue) { unsure = u || st.Any(s => !s.Off && (s.Kind == StepKind.Repeat || s.Kind == StepKind.If || s.Kind == StepKind.Counter || s.Kind == StepKind.FindAny)); return blk.Value; }
            }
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

        /// <summary>One step's time for the estimate (the gap included).</summary>
        static double StepMs(MacroStep s, double gapMs, double speed)
        {
            if (s.Off) return 0;
            switch (s.Kind)
            {
                case StepKind.Wait: case StepKind.Hold: return (s.Ms + Math.Max(s.Ms, s.Ms2)) / 2.0 / speed + gapMs;
                case StepKind.Click: case StepKind.Drag: return s.Ms / speed + gapMs;
            }
            return gapMs;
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
        public static readonly string[] Groups = { "KEYS", "MOUSE", "WAIT", "JUMPS", "NUMBERS" };
        static readonly int[][] Kinds =
        {
            new[] { 0, 1, 4, 2, 3 },
            new[] { 6, 7, 8, 9 },
            new[] { 5, 12, 11, 19 },
            new[] { 10, 13, 14, 15, 16 },
            new[] { 17, 18, 25 }
        };
        static readonly string[] Titles = { "Press", "Hold", "Key down", "Key up", "Type", "Wait", "Click", "Move", "Scroll", "Drag", "Repeat", "Wait for color", "Wait for image", "If", "Counter", "Find any", "Run macro", "Set", "Read number", "Window",
                                            "", "", "", "", "", "Screenshot" };
        static readonly string[] Subs = { "a key or a combo", "a key for some time", "keep a key held", "let go of a key", "write some text", "pause for some time", "here or at a spot", "to a spot", "turn the wheel", "from a spot to another",
                                          "go back and repeat", "until a pixel changes", "until a picture shows", "check, then jump", "stop after N times", "one of a few pictures", "play another macro", "math with variables", "from the screen", "wait, or bring it front",
                                          "", "", "", "", "", "save the screen" };
        static readonly StepKind[] GroupKind = { StepKind.Press, StepKind.Click, StepKind.Wait, StepKind.Repeat, StepKind.ReadNumber };

        readonly string title;
        readonly int current;
        int hov = -1, key = -1;
        public event Action<StepKind> Picked;
        /// <summary>A block was picked: 0-9 a BlockType, 100 Call, 200+ a JumpType.</summary>
        public event Action<int> PickedBlock;

        const float TileW = 112, TileH = 40, Pad = 10, Head = 30, GroupHead = 20, Gap = 3, BlockHead = 26;

        // the BLOCKS band under the step kinds (only when adding a step)
        public const int PlaceCode = 110, GoCode = 111, HereCode = 112, MapCode = 113, PopCode = 114;   // see Places.cs
        public const int GroupCode = 150;   // a Group (a named Loop 1 time, see Logic.IsGroup)
        public static readonly int[] BlockCodes = { 0, 1, 2, 3, 4, 5, 6, 7, 9, 10, 8, 100, GroupCode, 200, 201, 202, 203, PlaceCode, GoCode, MapCode, HereCode, PopCode };
        static readonly string[] BlockTitles = { "If / Else", "Loop", "While", "Until", "Wait until", "Random", "Choose", "Try", "Whenever", "When idle", "Action", "Call action", "Group", "Break", "Next lap", "Stop", "Restart", "Place", "Go to place", "Play the map", "Play this place", "Pop-up" };
        static readonly string[] BlockSubs = { "do one thing or another", "repeat steps N times", "repeat while it's true", "repeat until it's true", "pause until it happens", "pick one by chance", "by value or by picture", "catch a step that fails", "watch in the background", "when you're away", "a named set of steps", "run an action", "name and fold steps", "leave the loop", "skip to the next lap", "end the macro", "back to the top", "a screen of your game", "finds its own way", "visits every place", "what to do where I am", "closes it anywhere" };
        readonly bool blocks;
        static int BlockRows { get { return (BlockCodes.Length + 4) / 5; } }
        float BlocksTop { get { return Head + GroupHead + Kinds.Max(k => k.Length) * (TileH + Gap) - Gap + Pad; } }

        static Color BlockTint(int code)
        {
            if (code < 100) return Logic.BlockColor((BlockType)code);
            if (code == 100) return Logic.BlockColor(BlockType.Action);
            if (code == PlaceCode) return Logic.BlockColor(BlockType.If);
            if (code == GoCode || code == HereCode || code == MapCode) return Logic.BlockColor(BlockType.Action);
            if (code == PopCode) return Logic.BlockColor(BlockType.Try);
            return code == 202 ? Theme.Kinds[Math.Min(4, Theme.Kinds.Length - 1)] : Logic.BlockColor(BlockType.Loop);
        }

        RectangleF BlockTile(int i)
        {
            return new RectangleF(Theme.SF(Pad + (i % 5) * (TileW + Gap)), Theme.SF(BlocksTop + BlockHead + (i / 5) * (TileH + Gap)), Theme.SF(TileW), Theme.SF(TileH));
        }

        public StepPalette(string title, int current)
        {
            this.title = title;
            this.current = current;
            blocks = current < 0;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            int rows = Kinds.Max(k => k.Length);
            Size = new Size(Theme.S(Pad * 2 + TileW * 5 + Gap * 4), Theme.S(Head + GroupHead + rows * (TileH + Gap) - Gap + Pad + (current < 0 ? BlockHead + BlockRows * (TileH + Gap) - Gap + Pad : 0)));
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
            if (blocks) for (int i = 0; i < BlockCodes.Length; i++) if (BlockTile(i).Contains(p)) return 1000 + i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hov) { hov = i; if (i >= 0 && i < 1000) key = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int i = At(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) Pick(i);
        }

        void Pick(int i)
        {
            if (i >= 1000) { var hb = PickedBlock; if (hb != null) hb(BlockCodes[i - 1000]); return; }
            var h = Picked; if (h != null) h((StepKind)All()[i]);
        }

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
            if (!blocks) return;
            float by = Theme.SF(BlocksTop);
            using (var pen = new Pen(Theme.Fade(Theme.Line, 0.8f), 1f)) g.DrawLine(pen, Theme.SF(Pad), by - Theme.SF(Pad / 2f), Width - Theme.SF(Pad), by - Theme.SF(Pad / 2f));
            Theme.DrawText(g, "BLOCKS  ·  hold steps inside them: if / else, loops, waits", Theme.F(10f, true), Theme.Accent2,
                new RectangleF(Theme.SF(Pad), by, Width - Theme.SF(Pad * 2), Theme.SF(BlockHead - 6)), StringAlignment.Near);
            for (int i = 0; i < BlockCodes.Length; i++)
            {
                var rc = BlockTile(i);
                var c = BlockTint(BlockCodes[i]);
                bool hot = hov == 1000 + i;
                using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Fade(Theme.Track, 0.9f))) g.FillRectangle(b, rc);
                using (var b = new SolidBrush(Theme.Fade(c, hot ? 0.22f : 0.12f))) g.FillRectangle(b, rc);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, rc.X, rc.Y, Theme.SF(3), rc.Height);
                var tr = new RectangleF(rc.X + Theme.SF(9), rc.Y + Theme.SF(4), rc.Width - Theme.SF(12), Theme.SF(17));
                Theme.DrawText(g, BlockTitles[i], Theme.F(11.5f, true), Theme.Text, tr, StringAlignment.Near);
                tr.Offset(0, Theme.SF(15));
                Theme.DrawText(g, BlockSubs[i], Theme.F(9.5f), Theme.Faint, tr, StringAlignment.Near);
            }
        }

        /// <summary>Shows it under (or over, if there's no room) a control. It closes itself when a kind is picked.</summary>
        public static ToolStripDropDown ShowAt(Control anchor, Point at, StepPalette p)
        {
            var dd = new ToolStripDropDown { Renderer = new Tray.DarkRenderer(), DropShadowEnabled = true, AutoSize = true };
            var host = new ToolStripControlHost(p) { AutoSize = false, Size = p.Size, Margin = Padding.Empty, Padding = Padding.Empty };
            dd.Items.Add(host);
            p.Picked += k => dd.Close();
            p.PickedBlock += k => dd.Close();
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

namespace AC
{
    /// <summary>Cleans up a recording: merges and rounds waits, turns key down + up into a press or a hold, drops tiny waits.</summary>
    static class MacroTidy
    {
        public static List<MacroStep> Tidy(IList<MacroStep> input, bool merge, bool round, bool keys, bool tiny)
        {
            var l = input.Select(s => s.Clone()).ToList();
            Func<MacroStep, bool> plain = s => string.IsNullOrEmpty(s.Note) && !s.Off;
            if (keys)
            {
                for (int i = 0; i < l.Count; i++)
                {
                    var d = l[i];
                    if (d.Kind != StepKind.Down || !plain(d)) continue;
                    // down, (one wait,) up of the same key
                    int j = i + 1;
                    int ms = 0;
                    if (j < l.Count && l[j].Kind == StepKind.Wait && plain(l[j]) && l[j].Ms2 <= l[j].Ms) { ms = l[j].Ms; j++; }
                    if (j < l.Count && l[j].Kind == StepKind.Up && l[j].Vk == d.Vk && l[j].Mods == d.Mods && plain(l[j]))
                    {
                        var n = new MacroStep { Kind = ms >= 150 ? StepKind.Hold : StepKind.Press, Vk = d.Vk, Mods = d.Mods, Ms = ms >= 150 ? ms : 0 };
                        l.RemoveRange(i, j - i + 1);
                        l.Insert(i, n);
                        // a short press's wait was part of the press: nothing to keep
                    }
                }
            }
            if (merge)
                for (int i = l.Count - 1; i > 0; i--)
                    if (l[i].Kind == StepKind.Wait && l[i - 1].Kind == StepKind.Wait && plain(l[i]) && plain(l[i - 1]))
                    {
                        var a = l[i - 1]; var b = l[i];
                        int amax = Math.Max(a.Ms, a.Ms2), bmax = Math.Max(b.Ms, b.Ms2);
                        a.Ms += b.Ms;
                        a.Ms2 = amax + bmax > a.Ms ? amax + bmax : 0;
                        l.RemoveAt(i);
                    }
            if (tiny) l.RemoveAll(s => s.Kind == StepKind.Wait && plain(s) && Math.Max(s.Ms, s.Ms2) < 30);
            if (round)
                foreach (var s in l)
                {
                    if (s.Kind != StepKind.Wait && s.Kind != StepKind.Hold) continue;
                    s.Ms = (int)(Math.Round(s.Ms / 10.0) * 10);
                    if (s.Ms2 > 0) s.Ms2 = (int)(Math.Round(s.Ms2 / 10.0) * 10);
                    if (s.Kind == StepKind.Hold) s.Ms = Math.Max(50, s.Ms);
                }
            return l;
        }

        /// <summary>True when tidying with every option would change something.</summary>
        public static bool Worth(IList<MacroStep> l)
        {
            var t = Tidy(l, true, true, true, true);
            if (t.Count != l.Count) return true;
            for (int i = 0; i < l.Count; i++) if (t[i].Kind != l[i].Kind || t[i].Ms != l[i].Ms || t[i].Ms2 != l[i].Ms2) return true;
            return false;
        }
    }

    /// <summary>While recording: the time, how many steps so far, the last few, and a big Stop.</summary>
    class RecordPanel : SkControl
    {
        public int ElapsedMs, Count;
        public string[] Lines = new string[0];
        public string Loop = "";   // the repeat it sees so far
        RectangleF StopRect { get { return new RectangleF(Theme.SF(12), Height - Theme.SF(56), Width - Theme.SF(24), Theme.SF(44)); } }
        protected override bool Hit(Point p) { return StopRect.Contains(p); }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = new System.Drawing.Drawing2D.GraphicsPath()) { p.AddRectangle(r); Theme.FillGlassHover(g, p, false); }
            using (var pen = new Pen(Theme.Fade(Theme.Danger1, 0.6f), 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            float x = Theme.SF(16), y = Theme.SF(14);
            float d = Theme.SF(12);
            bool blink = (Environment.TickCount / 500) % 2 == 0;
            bool sq = Theme.Square; Theme.Square = false;
            using (var b = new SolidBrush(Theme.Fade(Theme.Danger1, blink ? 1f : 0.45f))) Theme.FillDot(g, b, x, y + Theme.SF(9), d, d);
            Theme.Square = sq;
            var t = TimeSpan.FromMilliseconds(ElapsedMs);
            Theme.DrawText(g, (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"), Theme.F(26f, true), Theme.Text, new RectangleF(x + d + Theme.SF(10), y - Theme.SF(2), Theme.SF(90), Theme.SF(34)), StringAlignment.Near);
            Theme.DrawText(g, Count == 0 ? "Recording. Play in your game." : Count + (Count == 1 ? " step so far" : " steps so far"), Theme.F(12.5f), Theme.Muted,
                new RectangleF(x + d + Theme.SF(100), y, Width - x - d - Theme.SF(110), Theme.SF(30)), StringAlignment.Near);
            float ly = y + Theme.SF(44);
            for (int i = 0; i < Lines.Length; i++)
            {
                bool last = i == Lines.Length - 1;
                Theme.DrawText(g, Lines[i], Theme.F(12f, last), last ? Theme.Text : Theme.Muted, new RectangleF(x, ly, Width - 2 * x, Theme.SF(20)), StringAlignment.Near);
                ly += Theme.SF(22);
            }
            if (Loop.Length > 0) Theme.DrawText(g, Loop, Theme.F(12f, true), Theme.Accent2, new RectangleF(x, y + Theme.SF(160), Width - 2 * x, Theme.SF(34)), StringAlignment.Near);
            var sr = StopRect;
            using (var b = new SolidBrush(Theme.Fade(Theme.Danger1, hover ? 1f : 0.85f))) g.FillRectangle(b, sr);
            Theme.DrawText(g, "Stop recording  (Esc)", Theme.F(13f, true), Color.White, sr);
        }
    }

    /// <summary>A ready-made macro: its name, a short line about it, the macro as text, and what to set up after loading.</summary>
    class MacroStarter
    {
        public string Name, Sub, Script, After;
        public MacroStarter(string name, string sub, string after, params string[] lines) { Name = name; Sub = sub; After = after; Script = string.Join("\n", lines); }
        public int Steps { get { int n = 0; foreach (var l in Script.Split('\n')) if (l.Trim().Length > 0 && !l.Trim().StartsWith("//")) n++; return n; } }
    }

    /// <summary>An empty macro: ready-made starters in three levels (Simple, Advanced, Pro) to load and change.</summary>
    class StarterPanel : SkControl
    {
        public static readonly string[] Groups = { "Simple", "Advanced", "Pro", "Logic" };
        public static readonly MacroStarter[][] Sets =
        {
            new[]
            {
                new MacroStarter("Anti-AFK", "Jumps every 5 to 10 minutes", null,
                    "[Anti-AFK] press Space", "wait 300000-600000ms"),
                new MacroStarter("Hold to farm", "Holds E, lets go, again", null,
                    "[Farm] hold E 3000ms", "wait 500ms"),
                new MacroStarter("Sell when it shows", "Waits for a Sell picture, clicks it",
                    "Now capture a picture named Sell in the Image tab.",
                    "waitimage \"Sell\" appears+click limit 10000ms", "wait 1000ms"),
                new MacroStarter("Click and wait loop", "Clicks, waits 1 s, 10 times", null,
                    "[Loop] click left", "wait 1000ms", "repeat 10 from 1"),
            },
            new[]
            {
                new MacroStarter("Fishing", "Casts, waits for a bite, reels in",
                    "Now capture a picture named Bite (the bite sign) in the Image tab.",
                    "[Cast] click left", "wait 1500-2000ms", "[Bite?] waitimage \"Bite\" appears limit 30000ms", "[Reel] click left", "wait 2500-3000ms"),
                new MacroStarter("Farm, then rebirth", "100 clicks, then clicks Rebirth",
                    "Now capture a picture named Rebirth in the Image tab.",
                    "[Farm] click left", "wait 80-120ms", "repeat 100 from \"Farm\"", "[Rebirth] waitimage \"Rebirth\" appears+click limit 3000ms", "wait 1000ms"),
                new MacroStarter("Walk a square", "W, D, S, A, then a short rest", null,
                    "[Patrol] hold W 1200-1800ms", "hold D 1200-1800ms", "hold S 1200-1800ms", "hold A 1200-1800ms", "[Rest] wait 2000-5000ms"),
                new MacroStarter("Click, clear pop-ups", "Clicks, closes Claim / Close / OK",
                    "Capture Claim, Close and OK pictures, or remove the ones you lack.",
                    "[Work] click left", "wait 150-250ms", "repeat 30 from \"Work\"", "[Pop-ups] findany click limit 1500ms: \"Claim\" -> next, \"Close\" -> next, \"OK\" -> next"),
                new MacroStarter("Skill when ready", "Presses Q when its icon lights up",
                    "Pick step 1's spot while the skill is ready. Change Q to your key.",
                    "[Ready?] waitcolor ? #FFFFFF becomes", "[Skill] press Q", "wait 500-800ms"),
                new MacroStarter("Rejoin when kicked", "Anti-AFK that clicks Reconnect",
                    "Now capture a picture named Reconnect in the Image tab.",
                    "[Kicked?] if no image \"Reconnect\" goto \"Jump\"", "waitimage \"Reconnect\" appears+click limit 5000ms",
                    "window \"Roblox\" wait+front limit 60000ms", "wait 20000ms", "[Jump] press Space", "wait 60000-120000ms"),
            },
            new[]
            {
                new MacroStarter("Auto-heal", "Reads health, heals below 40%",
                    "Pick a box over your health number on step 1. Set your heal key.",
                    "[Check] read hp from ? percent", "if hp >= 40 goto \"Fight\"", "[Heal] press 1", "wait 1500ms",
                    "[Fight] click left", "wait 150-250ms", "repeat 10 from \"Fight\""),
                new MacroStarter("Mine and sell", "50 swings, then clicks Sell",
                    "Capture a picture named Sell. Set swings per bag on step 4.",
                    "[Mine] click left", "wait 250-350ms", "set bag++", "if bag < 50 goto \"Mine\"",
                    "[Sell] set bag = 0", "waitimage \"Sell\" appears+click limit 5000ms", "wait 1000-1500ms"),
                new MacroStarter("Farm to a goal", "Stops when your gold reads 1M",
                    "Pick a box over your gold number on step 4. Set your goal on step 5.",
                    "[Farm] click left", "wait 100-150ms", "repeat 50 from \"Farm\"", "[Read] read gold from ?",
                    "if gold < 1000000 goto \"Farm\"", "[Goal] counter 1 stop"),
                new MacroStarter("Skill combo", "1, 2, click, and R every 5th",
                    "Change the keys to your game's skills, then press Start.",
                    "[Combo] press 1", "wait 300-450ms", "press 2", "wait 300-450ms", "click left", "wait 300-450ms",
                    "set combo++", "if combo < 5 goto \"Combo\"", "[Ultimate] press R", "set combo = 0", "wait 800-1200ms"),
                new MacroStarter("Open 200 eggs", "Opens, skips the animation, stops",
                    "Stand at the egg, click your game, then press Start.",
                    "[Open] press E", "wait 3000-3500ms", "[Skip] click left", "wait 400-600ms", "counter 200 stop"),
                new MacroStarter("Clicker with breaks", "Human-like clicks, short rests",
                    "Put your mouse on the spot, then press Start.",
                    "[Click] click left", "wait 80-160ms", "set n++", "if n < random(60, 140) goto \"Click\"", "[Rest] set n = 0", "wait 4000-12000ms"),
            },
            new[]
            {
                new MacroStarter("Heal when low", "If HP is low heal, else fight",
                    "Pick a box over your health on step 1. Set your heal key.",
                    "[Check] read hp from ? percent", "if hp < 40", "  press 1", "  wait 1500ms", "else", "  click left", "  wait 150-250ms", "end"),
                new MacroStarter("Boss, chest or farm", "If / Else if / Else on pictures",
                    "Capture pictures named Boss and Chest in the Image tab.",
                    "if image \"Boss\"", "  press Q", "  wait 400-600ms", "  press E", "elseif image \"Chest\"", "  waitimage \"Chest\" appears+click limit 2000ms",
                    "else", "  click left", "  wait 100-150ms", "end"),
                new MacroStarter("Farm until full", "Clicks until the bag is full, sells",
                    "Capture a picture named Sell. Change 50 to your bag size.",
                    "set bag = 0", "until bag >= 50 limit 10m", "  click left", "  wait 250-350ms", "  set bag++", "end",
                    "waitimage \"Sell\" appears+click limit 5000ms", "wait 1000ms"),
                new MacroStarter("Wait for loot", "Waits up to 10 s, then moves on",
                    "Capture a picture named Loot in the Image tab.",
                    "click left", "waituntil image \"Loot\" limit 10s", "  click left", "  wait 300ms", "timedout", "  press Space", "end", "wait 500-800ms"),
                new MacroStarter("Walk like a person", "Random weighted moves and rests",
                    "Click your game, then press Start. Change the weights to taste.",
                    "random", "option 40", "  hold W 800-1500ms", "option 30", "  hold A 400-900ms", "option 30", "  hold D 400-900ms", "end", "wait 1000-3000ms"),
                new MacroStarter("Watch and react", "Fights; a watcher heals when hurt",
                    "Pick a box over your health on step 9. Set your heal key on step 2.",
                    "action Heal", "  press 1", "  wait 1500ms", "end",
                    "whenever hp < 30 every 500ms", "  call Heal", "end",
                    "loop 20 times", "  read hp from ? percent", "  click left", "  wait 150-250ms", "end"),
            },
        };

        int group;
        int hov = -1;            // 0..5 a starter, 100 + g a level tab
        /// <summary>The starter that was clicked.</summary>
        public event Action<MacroStarter> Picked;

        MacroStarter[] Cur { get { return Sets[group]; } }

        RectangleF Tab(int g)
        {
            float x0 = Theme.SF(12), w = (Width - Theme.SF(24)) / Groups.Length;
            return new RectangleF(x0 + g * w, Theme.SF(30), w, Theme.SF(30));
        }

        RectangleF Tile(int i)
        {
            float top = Theme.SF(68), gap = Theme.SF(6), w = (Width - Theme.SF(24) - gap) / 2f, h = Theme.SF(54);
            return new RectangleF(Theme.SF(12) + (i % 2) * (w + gap), top + (i / 2) * (h + gap), w, h);
        }

        int At(Point p)
        {
            for (int g = 0; g < Groups.Length; g++) if (Tab(g).Contains(p)) return 100 + g;
            for (int i = 0; i < Cur.Length; i++) if (Tile(i).Contains(p)) return i;
            return -1;
        }
        protected override bool Hit(Point p) { return At(p) >= 0; }
        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.Location); if (i != hov) { hov = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnPress(Point p)
        {
            int i = At(p);
            if (i >= 100) { if (group != i - 100) { group = i - 100; hov = At(p); Invalidate(); } return; }
            if (i >= 0) { var h = Picked; if (h != null) h(Cur[i]); }
        }

        protected override void Draw(Graphics g)
        {
            Theme.DrawText(g, "EMPTY MACRO: START FROM A STARTER", Theme.F(10.5f, true), Theme.Muted, new RectangleF(Theme.SF(12), Theme.SF(6), Width - Theme.SF(24), Theme.SF(20)), StringAlignment.Near);
            // level tabs: square, full width (big targets right above the starters)
            for (int k = 0; k < Groups.Length; k++)
            {
                var t = Tab(k);
                bool on = k == group, hot = hov == 100 + k && !Locked && !on;
                if (on) using (var b = Theme.Grad(t, false, 0.9f)) g.FillRectangle(b, t);
                else using (var p = new System.Drawing.Drawing2D.GraphicsPath()) { p.AddRectangle(t); Theme.FillGlassHover(g, p, hot); }
                Theme.DrawText(g, Groups[k] + "  " + Sets[k].Length, Theme.F(12f, true), on ? Theme.OnAccent : Theme.Text, t);
            }
            var cur = Cur;
            for (int i = 0; i < cur.Length; i++)
            {
                var t = Tile(i);
                bool hot = i == hov && !Locked;
                using (var p = new System.Drawing.Drawing2D.GraphicsPath()) { p.AddRectangle(t); Theme.FillGlassHover(g, p, hot); }
                using (var b = Theme.Grad(new RectangleF(t.X, t.Y, Theme.SF(3), t.Height), false)) g.FillRectangle(b, t.X, t.Y, Theme.SF(3), t.Height);
                string steps = cur[i].Steps + (cur[i].Steps == 1 ? " step" : " steps");
                float sw = Theme.SF(52);
                Theme.DrawText(g, cur[i].Name, Theme.F(13f, true), Theme.Text, new RectangleF(t.X + Theme.SF(14), t.Y + Theme.SF(8), t.Width - Theme.SF(20) - sw, Theme.SF(20)), StringAlignment.Near);
                Theme.DrawText(g, steps, Theme.F(10.5f), Theme.Faint, new RectangleF(t.Right - sw - Theme.SF(8), t.Y + Theme.SF(8), sw, Theme.SF(20)), StringAlignment.Far);
                Theme.DrawText(g, cur[i].Sub, Theme.F(11f), Theme.Muted, new RectangleF(t.X + Theme.SF(14), t.Y + Theme.SF(29), t.Width - Theme.SF(20), Theme.SF(18)), StringAlignment.Near);
            }
            Theme.DrawText(g, "Or press Record and play in your game, or Add step.", Theme.F(11.5f), Theme.Faint,
                new RectangleF(Theme.SF(12), Tile(5).Bottom + Theme.SF(6), Width - Theme.SF(24), Theme.SF(22)), StringAlignment.Near);
        }
    }
}
