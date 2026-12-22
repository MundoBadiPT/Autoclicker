using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The map of a macro's places: every screen of the game with its picture, the ways between them, where you are right now,
    /// and the way a Go to is taking while it runs. Drag a place to move it, drag its dot onto another place to make a way.
    /// </summary>
    class PlacesCanvas : Control
    {
        public Places.Map Map = new Places.Map();
        public PointF[] At = new PointF[0];
        public Dictionary<string, Bitmap> Pictures = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        /// <summary>By place: how many steps it does there.</summary>
        public int[] Jobs = new int[0];
        public ClickEngine.PlaceState Now = new ClickEngine.PlaceState();
        public bool Running;
        public string EmptyTitle = "", EmptyText = "";

        /// <summary>A place was clicked (its number, where to open a menu).</summary>
        public event Action<int, Point> PlaceClicked;
        public event Action<int, Point> WayClicked;
        /// <summary>A place was dragged to another spot (0 to 1).</summary>
        public event Action<int, PointF> PlaceMoved;
        /// <summary>A place's dot was dropped on another place.</summary>
        public event Action<int, int> WayDrawn;

        int hovPlace = -1, hovWay = -1, downPlace = -1, downWay = -1;
        bool downDot, dragging;
        Point down, mouse;
        PointF grab;
        float dash;

        public PlacesCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        // ---------------- where things are ----------------

        /// <summary>Places get smaller when many of them sit in one column or next to each other.</summary>
        float Fit
        {
            get
            {
                if (At.Length < 5) return 1f;
                int col = At.GroupBy(p => (int)Math.Round(p.X * 40)).Max(g => g.Count()), cols = At.Select(p => (int)Math.Round(p.X * 40)).Distinct().Count();
                return Math.Max(0.42f, Math.Min(1f, Math.Min(4.1f / col, At.Length > 12 ? 4.9f / Math.Min(cols, 11) : 1f)));
            }
        }
        SizeF NodeSize { get { return new SizeF(Theme.SF(148 * Fit), Theme.SF(104 * Fit)); } }

        RectangleF Node(int i)
        {
            var s = NodeSize;
            float m = Theme.SF(14);
            var p = i < At.Length ? At[i] : new PointF(0.5f, 0.5f);
            return new RectangleF(m + p.X * Math.Max(1, Width - s.Width - 2 * m), m + p.Y * Math.Max(1, Height - s.Height - 2 * m), s.Width, s.Height);
        }

        PointF Dot(int i) { var r = Node(i); return new PointF(r.Right, r.Y + r.Height / 2); }

        static PointF Middle(RectangleF r) { return new PointF(r.X + r.Width / 2, r.Y + r.Height / 2); }

        /// <summary>Where the line from the middle of a box towards a point leaves the box.</summary>
        static PointF Edge(RectangleF r, PointF to)
        {
            var c = Middle(r);
            float dx = to.X - c.X, dy = to.Y - c.Y;
            if (Math.Abs(dx) < 0.01f && Math.Abs(dy) < 0.01f) return c;
            float k = Math.Min(Math.Abs(dx) < 0.01f ? float.MaxValue : r.Width / 2 / Math.Abs(dx), Math.Abs(dy) < 0.01f ? float.MaxValue : r.Height / 2 / Math.Abs(dy));
            return new PointF(c.X + dx * k, c.Y + dy * k);
        }

        /// <summary>The curve of a way: it bends to its right, so the way back runs beside it.</summary>
        PointF[] Curve(Places.Way w)
        {
            RectangleF a = Node(w.From), b = Node(w.To);
            PointF ca = Middle(a), cb = Middle(b);
            float dx = cb.X - ca.X, dy = cb.Y - ca.Y, d = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
            float bend = Math.Min(Theme.SF(46), d * 0.16f);
            a.Inflate(Theme.SF(3), Theme.SF(3)); b.Inflate(Theme.SF(5), Theme.SF(5));
            PointF[] first = null;
            // around the places in between
            foreach (float k in new[] { 1f, 3f, -3f, 5f, -5f, 8f, -8f })
            {
                var mid = new PointF((ca.X + cb.X) / 2 - dy / d * bend * k, (ca.Y + cb.Y) / 2 + dx / d * bend * k);
                var c = new[] { Edge(a, mid), mid, Edge(b, mid) };
                if (first == null) first = c;
                bool clear = true;
                for (int t = 1; t < 12 && clear; t++)
                {
                    var q = On(c, t / 12f);
                    clear = q.X > 4 && q.Y > 4 && q.X < Width - 4 && q.Y < Height - 4;
                    for (int i = 0; i < Map.Places.Count && clear; i++) clear = i == w.From || i == w.To || !Node(i).Contains(q);
                }
                if (clear) return c;
            }
            return first;
        }

        static PointF On(PointF[] c, float t)
        {
            float u = 1 - t;
            return new PointF(u * u * c[0].X + 2 * u * t * c[1].X + t * t * c[2].X, u * u * c[0].Y + 2 * u * t * c[1].Y + t * t * c[2].Y);
        }

        int PlaceAt(Point p) { for (int i = Map.Places.Count - 1; i >= 0; i--) if (Node(i).Contains(p)) return i; return -1; }
        bool OnDot(int i, Point p) { var d = Dot(i); float r = Theme.SF(11); return Math.Abs(p.X - d.X) <= r && Math.Abs(p.Y - d.Y) <= r; }
        int DotAt(Point p) { for (int i = Map.Places.Count - 1; i >= 0; i--) if (OnDot(i, p)) return i; return -1; }

        int WayAt(Point p)
        {
            int best = -1; float near = Theme.SF(9);
            for (int i = 0; i < Map.Ways.Count; i++)
            {
                var c = Curve(Map.Ways[i]);
                for (int k = 0; k <= 24; k++)
                {
                    var q = On(c, k / 24f);
                    float d = (float)Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
                    if (k == 12) d *= 0.45f;   // its label is a bigger target
                    if (d < near) { near = d; best = i; }
                }
            }
            return best;
        }

        // ---------------- the mouse ----------------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            down = e.Location; dragging = false;
            int dot = e.Button == MouseButtons.Left ? DotAt(e.Location) : -1;
            downDot = dot >= 0;
            downPlace = downDot ? dot : PlaceAt(e.Location);
            downWay = downPlace < 0 ? WayAt(e.Location) : -1;
            if (downPlace >= 0) { var r = Node(downPlace); grab = new PointF(e.X - r.X, e.Y - r.Y); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (downPlace >= 0 && e.Button == MouseButtons.Left && !Running)
            {
                if (!dragging && Math.Abs(e.X - down.X) + Math.Abs(e.Y - down.Y) > Theme.S(5)) dragging = true;
                if (dragging)
                {
                    if (!downDot)
                    {
                        var s = NodeSize; float m = Theme.SF(14);
                        At[downPlace] = new PointF(Clamp((e.X - grab.X - m) / Math.Max(1, Width - s.Width - 2 * m)), Clamp((e.Y - grab.Y - m) / Math.Max(1, Height - s.Height - 2 * m)));
                    }
                    Invalidate();
                    return;
                }
            }
            int dot = DotAt(e.Location);
            int hp = dot >= 0 ? dot : PlaceAt(e.Location), hw = hp < 0 ? WayAt(e.Location) : -1;
            Cursor = dot >= 0 && !Running ? Cursors.Cross : hp >= 0 || hw >= 0 ? Cursors.Hand : Cursors.Default;
            if (hp != hovPlace || hw != hovWay) { hovPlace = hp; hovWay = hw; Invalidate(); }
        }

        static float Clamp(float v) { return Math.Max(0, Math.Min(1, v)); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int p = downPlace, w = downWay;
            bool drag = dragging, dot = downDot;
            downPlace = downWay = -1; dragging = downDot = false;
            Invalidate();
            if (drag && p >= 0 && p < Map.Places.Count)
            {
                if (dot)
                {
                    int to = PlaceAt(e.Location);
                    if (to >= 0 && to != p && WayDrawn != null) WayDrawn(p, to);
                }
                else if (PlaceMoved != null) PlaceMoved(p, At[p]);
                return;
            }
            if (p >= 0 && p < Map.Places.Count) { if (PlaceClicked != null) PlaceClicked(p, e.Location); }
            else if (w >= 0 && w < Map.Ways.Count && WayClicked != null) WayClicked(w, e.Location);
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hovPlace >= 0 || hovWay >= 0) { hovPlace = hovWay = -1; Invalidate(); } }

        /// <summary>Moves the dots along the way it's on.</summary>
        public void Step() { if (Now.Way.Length > 0) { dash = (dash + 0.02f) % 1f; Invalidate(); } }

        // ---------------- drawing ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            var all = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.Round(all, Theme.SF(14)))
            {
                using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }
            using (var b = new SolidBrush(Theme.Fade(Theme.Faint, 0.22f)))
                for (float y = Theme.SF(20); y < Height - 4; y += Theme.SF(24))
                    for (float x = Theme.SF(20); x < Width - 4; x += Theme.SF(24)) g.FillRectangle(b, x, y, Theme.SF(1.4f), Theme.SF(1.4f));
            if (Map.Places.Count == 0) { DrawEmpty(g); return; }
            for (int i = 0; i < Map.Ways.Count; i++) if (i != hovWay) DrawWay(g, i);
            if (hovWay >= 0 && hovWay < Map.Ways.Count) DrawWay(g, hovWay);
            if (dragging && downDot)
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2.4f)) { DashStyle = DashStyle.Dash, EndCap = LineCap.ArrowAnchor }) g.DrawLine(pen, Dot(downPlace), mouse);
            for (int i = 0; i < Map.Places.Count; i++) if (i != downPlace) DrawPlace(g, i);
            if (downPlace >= 0 && downPlace < Map.Places.Count) DrawPlace(g, downPlace);
        }

        void DrawEmpty(Graphics g)
        {
            float cx = Width / 2f, y = Height / 2f - Theme.SF(118);
            // a little picture of the idea: three screens and the ways between them
            var r = new[] { new RectangleF(cx - Theme.SF(170), y + Theme.SF(20), Theme.SF(84), Theme.SF(54)), new RectangleF(cx - Theme.SF(42), y - Theme.SF(14), Theme.SF(84), Theme.SF(54)), new RectangleF(cx + Theme.SF(86), y + Theme.SF(20), Theme.SF(84), Theme.SF(54)) };
            using (var pen = new Pen(Theme.Accent2, Theme.SF(2)) { CustomEndCap = new AdjustableArrowCap(4, 4) })
                for (int i = 0; i < 2; i++) g.DrawLine(pen, new PointF(r[i].Right + Theme.SF(5), Middle(r[i]).Y), new PointF(r[i + 1].X - Theme.SF(6), Middle(r[i + 1]).Y));
            for (int i = 0; i < 3; i++)
            {
                using (var p = Theme.Round(r[i], Theme.SF(9)))
                {
                    using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Theme.Kinds[(i + 1) % Theme.Kinds.Length], Theme.SF(1.6f))) g.DrawPath(pen, p);
                }
                Glyphs.Draw(g, new[] { "list", "star", "target" }[i], Middle(r[i]).X, Middle(r[i]).Y, Theme.SF(20), Theme.Kinds[(i + 1) % Theme.Kinds.Length]);
            }
            Theme.DrawText(g, EmptyTitle, Theme.F(16f, true), Theme.Text, new RectangleF(20, y + Theme.SF(96), Width - 40, Theme.SF(28)));
            Theme.DrawText(g, EmptyText, Theme.F(12.5f), Theme.Muted, new RectangleF(Width / 2f - Theme.SF(270), y + Theme.SF(128), Theme.SF(540), Theme.SF(110)), StringAlignment.Center, StringAlignment.Near, true);
        }

        void DrawWay(Graphics g, int i)
        {
            var w = Map.Ways[i];
            string name = Places.WayText(Map.Places[w.From].Name, Map.Places[w.To].Name);
            bool on = Places.Same(Now.Way, name), planned = Now.Route.Any(x => Places.Same(x, name));
            var c = Curve(w);
            var st = ClickEngine.WayStat(Map, w);
            bool shaky = st != null && st.Ok + st.Fail >= 2 && st.Percent < 70;
            var col = on || planned ? Theme.Accent2 : shaky ? Theme.Danger2 : i == hovWay ? Theme.Text : Theme.Mix(Theme.Faint, Theme.Bg, 0.25f);
            using (var pen = new Pen(col, Theme.SF(on ? 3.4f : planned || i == hovWay ? 2.6f : 1.8f)))
            {
                if (w.ByItself) pen.DashStyle = DashStyle.Dash;
                var b1 = new PointF(c[0].X + (c[1].X - c[0].X) * 2 / 3, c[0].Y + (c[1].Y - c[0].Y) * 2 / 3);
                var b2 = new PointF(c[2].X + (c[1].X - c[2].X) * 2 / 3, c[2].Y + (c[1].Y - c[2].Y) * 2 / 3);
                g.DrawBezier(pen, c[0], b1, b2, c[2]);
            }
            Arrow(g, col, On(c, 0.94f), c[2], Theme.SF(on || planned ? 6.5f : 5.5f));
            if (on)
                using (var b = new SolidBrush(Theme.Text))
                    for (int k = 0; k < 3; k++) { var p = On(c, (dash + k / 3f) % 1f); float r = Theme.SF(3.4f); Theme.FillDot(g, b, p.X - r, p.Y - r, r * 2, r * 2); }
            string t = w.ByItself ? "by itself" : st != null && st.Ok > 0 ? Secs(st.Average) + (st.Percent < 100 ? "  " + st.Percent + "%" : "") : st != null && st.Fail > 0 ? "didn't work" : "";
            if (t.Length == 0 && i != hovWay && Fit < 1) return;
            if (t.Length == 0) t = "~" + Secs(w.GuessMs);
            var f = Theme.F(10.5f, true);
            var sz = g.MeasureString(t, f);
            var q = On(c, 0.5f);
            var box = new RectangleF(q.X - sz.Width / 2 - Theme.SF(5), q.Y - Theme.SF(9), sz.Width + Theme.SF(10), Theme.SF(18));
            using (var path = Theme.Round(box, Theme.SF(9)))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                using (var pen = new Pen(col, 1f)) g.DrawPath(pen, path);
            }
            Theme.DrawText(g, t, f, shaky ? Theme.Danger2 : on || planned || i == hovWay ? Theme.Text : Theme.Muted, box);
        }

        static void Arrow(Graphics g, Color c, PointF from, PointF tip, float s)
        {
            float dx = tip.X - from.X, dy = tip.Y - from.Y, d = Math.Max(0.1f, (float)Math.Sqrt(dx * dx + dy * dy));
            dx /= d; dy /= d;
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(tip.X + dx * s * 0.5f, tip.Y + dy * s * 0.5f), new PointF(tip.X - dx * s * 1.3f - dy * s, tip.Y - dy * s * 1.3f + dx * s), new PointF(tip.X - dx * s * 1.3f + dy * s, tip.Y - dy * s * 1.3f - dx * s) });
        }

        static string Secs(double ms) { return (ms / 1000).ToString(ms < 9950 ? "0.0" : "0", System.Globalization.CultureInfo.CurrentCulture) + " s"; }

        void DrawPlace(Graphics g, int i)
        {
            var p = Map.Places[i];
            var r = Node(i);
            bool here = Places.Same(Now.Here, p.Name) && Now.Here.Length > 0, goal = Places.Same(Now.Goal, p.Name) && Now.Goal.Length > 0;
            bool target = dragging && downDot && i != downPlace && r.Contains(mouse);
            float bar = Theme.SF(26 * Math.Max(0.8f, Fit)), rad = Theme.SF(11);
            if (here)
                for (int k = 3; k >= 1; k--)
                    using (var path = Theme.Round(RectangleF.Inflate(r, Theme.SF(3f * k), Theme.SF(3f * k)), rad + Theme.SF(3f * k)))
                    using (var b = new SolidBrush(Theme.Fade(Theme.Good, 0.12f))) g.FillPath(b, path);
            using (var path = Theme.Round(r, rad))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, path);
                Bitmap pic;
                var top = new RectangleF(r.X, r.Y, r.Width, r.Height - bar);
                var old = g.Save();
                g.SetClip(path);
                if (Pictures.TryGetValue(p.Name, out pic) && pic != null)
                {
                    float k = Math.Max(top.Width / pic.Width, top.Height / pic.Height);
                    g.SetClip(top, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(pic, top.X + (top.Width - pic.Width * k) / 2, top.Y + (top.Height - pic.Height * k) / 2, pic.Width * k, pic.Height * k);
                }
                else
                {
                    using (var b = new SolidBrush(Theme.Fade(Theme.Kinds[i % Theme.Kinds.Length], 0.16f))) g.FillRectangle(b, top);
                    Glyphs.Draw(g, string.IsNullOrWhiteSpace(p.Check) ? "warn" : "map", top.X + top.Width / 2, top.Y + top.Height / 2, Theme.SF(26 * Fit), Theme.Kinds[i % Theme.Kinds.Length]);
                }
                g.Restore(old);
                var edge = here ? Theme.Good : goal || target ? Theme.Accent2 : i == hovPlace ? Theme.Accent1 : Theme.CardBorder;
                using (var pen = new Pen(edge, Theme.SF(here || goal || target ? 2.2f : 1.3f))) g.DrawPath(pen, path);
            }
            Theme.DrawText(g, p.Name, Theme.F(12f * Math.Max(0.85f, Fit), true), Theme.Text, new RectangleF(r.X + Theme.SF(6), r.Bottom - bar, r.Width - Theme.SF(12), bar));
            int jobs = i < Jobs.Length ? Jobs[i] : 0;
            if (jobs > 0 && !here && !goal) Badge(g, r, jobs + (jobs == 1 ? " step" : " steps"), Theme.Mix(Theme.Card, Theme.Text, 0.15f), Theme.Text);
            if (here) Badge(g, r, "You're here", Theme.Good, Color.FromArgb(10, 30, 20));
            else if (goal) Badge(g, r, "Going here", Theme.Accent2, Color.FromArgb(8, 24, 34));
            if ((i == hovPlace || (dragging && downDot && i == downPlace)) && !Running)
            {
                var d = Dot(i); float q = Theme.SF(8);
                using (var b = new SolidBrush(Theme.Accent2)) Theme.FillDot(g, b, d.X - q, d.Y - q, q * 2, q * 2);
                Glyphs.Draw(g, "right", d.X, d.Y, Theme.SF(9), Color.FromArgb(8, 24, 34));
            }
        }

        static void Badge(Graphics g, RectangleF r, string text, Color back, Color fore)
        {
            var f = Theme.F(9.5f, true);
            float w = g.MeasureString(text, f).Width + Theme.SF(10);
            var b = new RectangleF(r.X + Theme.SF(6), r.Y + Theme.SF(6), Math.Min(w, r.Width - Theme.SF(12)), Theme.SF(17));
            using (var path = Theme.Round(b, Theme.SF(8.5f)))
            using (var br = new SolidBrush(Theme.Fade(back, 0.94f))) g.FillPath(br, path);
            Theme.DrawText(g, text, f, fore, b);
        }
    }

    /// <summary>The Places window: the map, what it knows right now, and the buttons to teach it. Stays open next to the app.</summary>
    class PlacesForm : Form
    {
        public readonly PlacesCanvas Canvas;
        public readonly PillButton BtnTeach, BtnAdd, BtnLost, BtnPlay;
        public Action Teach, AddScreen, Lost, Play;
        /// <summary>Called every half second while the window is open.</summary>
        public Action Look;
        readonly TextLabel title, state;
        readonly Timer look = new Timer { Interval = 500 }, move = new Timer { Interval = 40 };
        public const int W = 860, H = 600;

        public PlacesForm()
        {
            Text = "Places";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            var wa = Screen.PrimaryScreen.WorkingArea;
            float k = Math.Min(1f, Math.Min((wa.Width - 20f) / Theme.S(W), (wa.Height - 20f) / Theme.S(H)));   // a small screen gets a smaller map
            int w = (int)(W * k), h = (int)(H * k);
            ClientSize = new Size(Theme.S(w), Theme.S(h));

            title = Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Places", Align = StringAlignment.Near }, 20, 14, w - 90, 26);
            state = Put(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near }, 20, 40, w - 90, 22);
            var close = Put(new PillButton { Icon = "x" }, w - 20 - 40, 14, 40, 32);
            close.Pressed += (s, e) => Hide();
            Canvas = Put(new PlacesCanvas(), 20, 70, w - 40, h - 70 - 66);
            Canvas.EmptyTitle = "Show it your game once";
            Canvas.EmptyText = "A place is a screen of your game: the menu, the shop, the fight. Press Teach, play for a minute, and press one key on each new screen. "
                + "Autoclicker learns how each screen looks and which clicks lead from one to the next.\n\n"
                + "After that a macro can say \"Go to Shop\" and finds its own way there, from any screen.";
            BtnTeach = Put(new PillButton { Text = "Teach by playing", Icon = "record", Primary = true, FontPx = 13f }, 20, h - 54, 176, 38);
            BtnAdd = Put(new PillButton { Text = "Add this screen", Icon = "plus", FontPx = 13f }, 204, h - 54, 158, 38);
            BtnLost = Put(new PillButton { Text = "When it's lost", Icon = "search", FontPx = 13f }, 370, h - 54, 150, 38);
            BtnPlay = Put(new PillButton { Text = "Play", Icon = "play", FontPx = 13f }, w - 20 - 100, h - 54, 100, 38);
            BtnTeach.Pressed += (s, e) => Call(Teach);
            BtnAdd.Pressed += (s, e) => Call(AddScreen);
            BtnLost.Pressed += (s, e) => Call(Lost);
            BtnPlay.Pressed += (s, e) => Call(Play);
            var tips = new ToolTip();
            tips.SetToolTip(BtnTeach, "Play your game while it watches. Press one key on each new screen; screens it knows are recognized by themselves.");
            tips.SetToolTip(BtnAdd, "Adds the screen your game shows now as a place");
            tips.SetToolTip(BtnLost, "The steps to do when it doesn't know the screen, like pressing Esc to close a pop-up");
            tips.SetToolTip(BtnPlay, "Plays the macro");
            look.Tick += (s, e) => Call(Look);
            move.Tick += (s, e) => Canvas.Step();
        }

        static void Call(Action a) { if (a != null) a(); }

        T Put<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        public void Say(string head, string text, Color c)
        {
            if (title.Text != head) { title.Text = head; title.Invalidate(); }
            if (state.Text != text || state.Color != c) { state.Text = text; state.Color = c; state.Invalidate(); }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            look.Enabled = move.Enabled = Visible;
        }

        protected override void Dispose(bool disposing) { if (disposing) { look.Dispose(); move.Dispose(); } base.Dispose(disposing); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>The strip at the top of the screen while you teach it your game. It never takes the focus from the game.</summary>
    class TeachBar : Form
    {
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);

        readonly TextLabel line, sub;
        public Action NewScreen, Finish;
        const int W = 640, H = 58;

        public TeachBar(string key)
        {
            Text = "Teaching";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            line = Put(new TextLabel { TextFont = Theme.F(13.5f, true), Align = StringAlignment.Near }, 34, 8, 330, 24);
            sub = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Align = StringAlignment.Near }, 34, 30, 330, 20);
            var add = Put(new PillButton { Text = "New screen (" + key + ")", Primary = true, FontPx = 12.5f }, W - 266, 11, 160, 36);
            var done = Put(new PillButton { Text = "Finish", FontPx = 12.5f }, W - 98, 11, 86, 36);
            add.Pressed += (s, e) => { if (NewScreen != null) NewScreen(); };
            done.Pressed += (s, e) => { if (Finish != null) Finish(); };
        }

        T Put<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        public void Say(string text, string small, Color c)
        {
            if (line.Text != text || line.Color != c) { line.Text = text; line.Color = c; line.Invalidate(); }
            if (sub.Text != small) { sub.Text = small; sub.Invalidate(); }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RoundCorners(Handle);
            try { SetWindowDisplayAffinity(Handle, 0x11); } catch { }   // it stays out of the pictures (Windows 10 2004 and later)
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.Danger1)) Theme.FillDot(e.Graphics, b, Theme.SF(14), Theme.SF(15), Theme.SF(10), Theme.SF(10));
        }
    }
}
