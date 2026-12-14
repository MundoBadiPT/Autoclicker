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
    /// A map of your screens with the sequence points on it, joined in order.
    /// It zooms to the area that has points, so points far apart on a big or second screen don't pile up.
    /// Points that still land on top of each other become one group ("3-5"); click a group to zoom in.
    /// Small in the Sequence tab (click it to open the big map); big in MapForm (scroll to zoom, drag to move).
    /// </summary>
    class PointMap : SkControl
    {
        List<ClickPoint> pts = new List<ClickPoint>();
        int hi = -1;
        Group hov;
        RectangleF view;          // the desktop area to show; empty = fit the points
        bool panning, dragged;
        Point downAt;
        RectangleF downView;
        public bool Shuffle;
        /// <summary>The big map: names beside points, scroll to zoom, drag to move.</summary>
        public bool Big;
        /// <summary>A point, or several on the same spot, was clicked.</summary>
        public event Action<int[]> PointsClicked;
        /// <summary>The small map was clicked: open the big map showing this desktop area (empty = fit the points).</summary>
        public event Action<RectangleF> OpenBig;

        /// <summary>Pretend screens, for the render check on a machine with one screen.</summary>
        public static Rectangle[] TestScreens { get; set; }

        public void SetPoints(List<ClickPoint> p) { pts = p ?? new List<ClickPoint>(); hov = null; Invalidate(); }
        /// <summary>The point to light up (a hovered row, or the one being clicked now). -1 for none.</summary>
        public int Highlight { get { return hi; } set { if (hi != value) { hi = value; Invalidate(); } } }

        // ---- screens ----

        public static Rectangle[] Screens
        {
            get
            {
                if (TestScreens != null) return TestScreens;
                try { return Screen.AllScreens.Select(s => s.Bounds).ToArray(); }
                catch { return new[] { new Rectangle(0, 0, 1920, 1080) }; }
            }
        }

        /// <summary>The number Windows gives each screen (DISPLAY2 is "2"), in the same order as Screens.</summary>
        public static string[] ScreenNumbers
        {
            get
            {
                var r = Screens;
                var n = new string[r.Length];
                try
                {
                    if (TestScreens == null)
                    {
                        var all = Screen.AllScreens;
                        for (int i = 0; i < all.Length && i < n.Length; i++)
                        {
                            string d = all[i].DeviceName ?? "";
                            int k = d.Length;
                            while (k > 0 && char.IsDigit(d[k - 1])) k--;
                            if (k < d.Length && d.Substring(k) != "0") n[i] = d.Substring(k);
                        }
                    }
                }
                catch { }
                for (int i = 0; i < n.Length; i++) if (string.IsNullOrEmpty(n[i])) n[i] = (i + 1).ToString(CultureInfo.InvariantCulture);
                return n;
            }
        }

        static Rectangle Desk
        {
            get
            {
                var s = Screens;
                var d = s[0];
                foreach (var r in s) d = Rectangle.Union(d, r);
                return d;
            }
        }

        // ---- what to show ----

        /// <summary>The area around the points, with some room around them. A lone point gets a screen-sized area.</summary>
        public RectangleF PointsArea()
        {
            if (pts.Count == 0) return Desk;
            float x0 = pts.Min(p => p.X), y0 = pts.Min(p => p.Y), x1 = pts.Max(p => p.X), y1 = pts.Max(p => p.Y);
            var r = RectangleF.FromLTRB(x0, y0, x1, y1);
            float mw = 480, mh = 270;   // at least this much of the screen, so a few close points aren't blown up
            if (r.Width < mw) r.Inflate((mw - r.Width) / 2f, 0);
            if (r.Height < mh) r.Inflate(0, (mh - r.Height) / 2f);
            r.Inflate(r.Width * 0.08f + 24, r.Height * 0.08f + 24);
            return r;
        }

        public void ShowPoints() { view = RectangleF.Empty; Invalidate(); }
        public void ShowAllScreens() { view = Desk; Invalidate(); }
        public void ShowScreen(int i) { var s = Screens; if (i >= 0 && i < s.Length) { view = s[i]; Invalidate(); } }
        public void ShowArea(RectangleF r) { view = r; Invalidate(); }

        RectangleF View { get { return view.IsEmpty ? PointsArea() : view; } }

        // ---- desktop <-> map ----

        float sc = 1, ox, oy;
        float Pad { get { return Theme.SF(Big ? 16 : 6); } }

        void Fit()
        {
            var v = View;
            float pad = Pad;
            float w = Math.Max(1, Width - 2 * pad), h = Math.Max(1, Height - 2 * pad);
            sc = Math.Min(w / Math.Max(1f, v.Width), h / Math.Max(1f, v.Height));
            ox = pad + (w - v.Width * sc) / 2f - v.X * sc;
            oy = pad + (h - v.Height * sc) / 2f - v.Y * sc;
        }

        PointF Map(float x, float y) { return new PointF(ox + x * sc, oy + y * sc); }
        PointF Unmap(PointF p) { return new PointF((p.X - ox) / sc, (p.Y - oy) / sc); }

        /// <summary>The desktop area the whole map shows right now.</summary>
        RectangleF ShownArea()
        {
            Fit();
            float pad = Pad;
            var a = Unmap(new PointF(pad, pad)); var b = Unmap(new PointF(Width - pad, Height - pad));
            return RectangleF.FromLTRB(a.X, a.Y, b.X, b.Y);
        }

        // ---- groups of points that land on top of each other ----

        class Group
        {
            public PointF At;
            public RectangleF Box;
            public readonly List<int> Members = new List<int>();
            public RectangleF Area;   // the members' spots on the desktop
            public bool SameSpot { get { return Area.Width <= 4 && Area.Height <= 4; } }
        }

        float Mark { get { return Theme.SF(Big ? 20 : 15); } }

        List<Group> Groups()
        {
            Fit();
            var list = new List<Group>();
            float s = Mark;
            for (int i = 0; i < pts.Count; i++)
            {
                var q = Map(pts[i].X, pts[i].Y);
                Group g = null;
                foreach (var c in list)
                    if (Math.Abs(q.X - c.At.X) < s && Math.Abs(q.Y - c.At.Y) < s) { g = c; break; }
                if (g == null)
                {
                    g = new Group { At = q, Area = new RectangleF(pts[i].X, pts[i].Y, 0, 0) };
                    list.Add(g);
                }
                else g.Area = RectangleF.Union(g.Area, new RectangleF(pts[i].X, pts[i].Y, 0, 0));
                g.Members.Add(i);
            }
            var f = MarkFont();
            foreach (var g in list)
                {
                    float w = Math.Max(s, TextWidth(Label(g), f) + Theme.SF(8));
                    g.Box = new RectangleF(g.At.X - w / 2f, g.At.Y - s / 2f, w, s);
                }
            return list;
        }

        Font MarkFont() { return /* cached by Theme: don't dispose */ Theme.F(Big ? 10f : 8.5f, true); }

        static float TextWidth(string t, Font f) { return TextRenderer.MeasureText(t, f, Size.Empty, TextFormatFlags.NoPadding).Width; }

        /// <summary>"4", "3-5" (a run), "2, 7", or "2 +3".</summary>
        static string Label(Group g)
        {
            var m = g.Members;
            if (m.Count == 1) return (m[0] + 1).ToString(CultureInfo.CurrentCulture);
            bool run = true;
            for (int i = 1; i < m.Count; i++) if (m[i] != m[i - 1] + 1) { run = false; break; }
            if (run) return (m[0] + 1) + "-" + (m[m.Count - 1] + 1);
            if (m.Count == 2) return (m[0] + 1) + ", " + (m[1] + 1);
            return (m[0] + 1) + " +" + (m.Count - 1);
        }

        Group At(Point p)
        {
            var list = Groups();
            float grow = Theme.SF(Big ? 4 : 3);   // a little extra around each mark (Fitts: bigger target)
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var b = list[i].Box; b.Inflate(grow, grow);
                if (b.Contains(p)) return list[i];
            }
            return null;
        }

        // ---- mouse ----

        // the small map is one big target (it opens the big map); the big map's targets are its points
        protected override bool Hit(Point p) { return !Big || At(p) != null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (panning && Big)
            {
                if (Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) > 3) dragged = true;
                if (dragged)
                {
                    float k = downView.Width / Math.Max(1f, Width - 2 * Pad);
                    view = new RectangleF(downView.X - (e.X - downAt.X) * k, downView.Y - (e.Y - downAt.Y) * k, downView.Width, downView.Height);
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }
            }
            var g = At(e.Location);
            if (!SameGroup(g, hov)) { hov = g; Invalidate(); }
            base.OnMouseMove(e);
        }

        static bool SameGroup(Group a, Group b)
        {
            if (a == null || b == null) return a == b;
            return a.Members[0] == b.Members[0] && a.Members.Count == b.Members.Count;
        }

        protected override void OnMouseLeave(EventArgs e) { hov = null; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Big && e.Button == MouseButtons.Left) { panning = true; dragged = false; downAt = e.Location; downView = ShownArea(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            panning = false;
            if (dragged) { dragged = false; Cursor = Cursors.Default; base.OnMouseUp(new MouseEventArgs(MouseButtons.None, 0, e.X, e.Y, 0)); return; }
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Big) ZoomAt(e.Location, e.Delta > 0 ? 1 / 1.25f : 1.25f);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (Big && At(e.Location) == null) { var h = Reset; if (h != null) h(this, EventArgs.Empty); }
        }

        /// <summary>The big map was double-clicked on empty space (go back to the chosen view).</summary>
        public event EventHandler Reset;

        /// <summary>Zooms around a spot on the map (k below 1 zooms in).</summary>
        public void ZoomAt(Point at, float k)
        {
            var v = ShownArea();
            var c = Unmap(at);
            float w = v.Width * k, h = v.Height * k;
            if (w < 40 || w > Desk.Width * 4f) return;
            float fx = (c.X - v.X) / v.Width, fy = (c.Y - v.Y) / v.Height;
            view = new RectangleF(c.X - fx * w, c.Y - fy * h, w, h);
            hov = null;
            Invalidate();
        }

        public void Pan(float dx, float dy)
        {
            var v = ShownArea();
            view = new RectangleF(v.X + dx * v.Width, v.Y + dy * v.Height, v.Width, v.Height);
            Invalidate();
        }

        protected override void OnPress(Point p)
        {
            var g = At(p);
            if (!Big)
            {
                if (g != null && g.Members.Count == 1 || g != null && g.SameSpot) { Raise(g.Members); return; }
                var o = OpenBig;
                if (o != null) o(g != null ? Around(g) : RectangleF.Empty);
                return;
            }
            if (g == null) return;
            if (g.Members.Count == 1 || g.SameSpot) Raise(g.Members);
            else { view = Around(g); hov = null; Invalidate(); }
        }

        /// <summary>A view that pulls a group's points apart.</summary>
        static RectangleF Around(Group g)
        {
            var r = g.Area;
            float m = Math.Max(Math.Max(r.Width, r.Height) * 0.6f, 30);
            r.Inflate(m, m);
            return r;
        }

        void Raise(List<int> m) { var h = PointsClicked; if (h != null) h(m.ToArray()); }

        protected override void OnKeyActivate() { if (!Big) { var o = OpenBig; if (o != null) o(RectangleF.Empty); } }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Big && e.Modifiers == Keys.None)
            {
                var mid = new Point(Width / 2, Height / 2);
                switch (e.KeyCode)
                {
                    case Keys.Add: case Keys.Oemplus: ZoomAt(mid, 1 / 1.25f); e.Handled = true; return;
                    case Keys.Subtract: case Keys.OemMinus: ZoomAt(mid, 1.25f); e.Handled = true; return;
                    case Keys.Left: Pan(-0.15f, 0); e.Handled = true; return;
                    case Keys.Right: Pan(0.15f, 0); e.Handled = true; return;
                    case Keys.Up: Pan(0, -0.15f); e.Handled = true; return;
                    case Keys.Down: Pan(0, 0.15f); e.Handled = true; return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys k)
        {
            if (Big && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down)) return true;
            return base.IsInputKey(k);
        }

        // ---- drawing ----

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.85f))) g.FillRectangle(b, r);
            var groups = Groups();
            var clip = g.Clip;
            g.SetClip(new RectangleF(1, 1, Width - 2, Height - 2));

            // each screen: a soft area with its number, so you can tell them apart
            var scr = Screens; var num = ScreenNumbers;
            var nf = Theme.F(Big ? 11f : 8.5f, true);
            for (int i = 0; i < scr.Length; i++)
                {
                    var a = Map(scr[i].X, scr[i].Y); var z = Map(scr[i].Right, scr[i].Bottom);
                    var box = RectangleF.FromLTRB(a.X, a.Y, z.X, z.Y);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Muted, 0.07f))) g.FillRectangle(b, box);
                    using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.5f), 1f)) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    string label = Big ? "Screen " + num[i] + "  ·  " + scr[i].Width + "×" + scr[i].Height : num[i];
                    var vis = RectangleF.Intersect(box, new RectangleF(0, 0, Width, Height));
                    if (vis.Width > Theme.SF(Big ? 120 : 14) && vis.Height > Theme.SF(18))
                        Theme.DrawText(g, label, nf, Theme.Fade(Theme.Muted, 0.85f),
                            new RectangleF(vis.X + Theme.SF(5), vis.Y + Theme.SF(3), vis.Width - Theme.SF(10), Theme.SF(Big ? 18 : 12)),
                            StringAlignment.Near, StringAlignment.Near);
                }

            if (pts.Count == 0)
            {
                g.Clip = clip;
                Theme.DrawText(g, "Your points show up here", Theme.F(Big ? 13f : 10.5f), Theme.Faint, r);
                Frame(g, r);
                return;
            }

            // the path, in order (dotted when the order is shuffled)
            var on = new List<PointF>();
            for (int i = 0; i < pts.Count; i++) if (!pts[i].Off) on.Add(Map(pts[i].X, pts[i].Y));
            if (on.Count > 1)
                using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.75f), Theme.SF(Big ? 2f : 1.5f)))
                {
                    if (Shuffle) pen.DashStyle = DashStyle.Dot;
                    g.DrawLines(pen, on.ToArray());
                }

            // the exact spots, as small dots, so a group still shows where its points are
            if (Big)
                using (var b = new SolidBrush(Theme.Fade(Theme.Text, 0.6f)))
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var q = Map(pts[i].X, pts[i].Y);
                        float d = Theme.SF(3);
                        g.FillRectangle(b, q.X - d / 2f, q.Y - d / 2f, d, d);
                    }

            var f = MarkFont();
            var nameFont = Theme.F(10.5f);
            foreach (var grp in groups)
                {
                    var box = grp.Box;
                    bool lit = grp.Members.Contains(hi) || SameGroup(grp, hov);
                    bool allOff = grp.Members.All(i => pts[i].Off);
                    if (allOff) using (var b = new SolidBrush(Theme.SwitchOff)) g.FillRectangle(b, box);
                    else if (lit) using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, box);
                    else using (var b = Theme.Grad(box, false)) g.FillRectangle(b, box);
                    if (grp.Members.Count > 1)
                        using (var pen = new Pen(Theme.Fade(Color.White, 0.7f), 1f)) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    if (lit)
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.5f), Theme.SF(3)))
                        { var o = box; o.Inflate(Theme.SF(2), Theme.SF(2)); g.DrawRectangle(pen, o.X, o.Y, o.Width, o.Height); }
                    Theme.DrawText(g, Label(grp), f, lit ? Theme.Bg : Color.White, box);

                    // the big map writes each point's name beside it
                    if (Big && grp.Members.Count == 1)
                    {
                        string name = pts[grp.Members[0]].Name;
                        if (!string.IsNullOrEmpty(name))
                            Theme.DrawText(g, name, nameFont, Theme.Text, new RectangleF(box.Right + Theme.SF(5), box.Y - Theme.SF(2), Theme.SF(160), box.Height + Theme.SF(4)), StringAlignment.Near);
                    }
                }

            g.Clip = clip;
            Caption(g);
            Frame(g, r);
        }

        void Frame(Graphics g, RectangleF r)
        {
            using (var pen = new Pen(Backdrop.Active(this) ? Theme.Line : Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (!Big)
            {
                // "opens bigger" corners, top right
                float s = Theme.SF(9), m = Theme.SF(6), x = Width - m - s, y = m;
                using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.9f), Theme.SF(1.4f)))
                {
                    g.DrawLines(pen, new[] { new PointF(x + s * 0.45f, y), new PointF(x + s, y), new PointF(x + s, y + s * 0.55f) });
                    g.DrawLines(pen, new[] { new PointF(x, y + s * 0.45f), new PointF(x, y + s), new PointF(x + s * 0.55f, y + s) });
                }
            }
        }

        /// <summary>A line at the bottom about what's under the mouse.</summary>
        void Caption(Graphics g)
        {
            string t = null;
            if (hov != null)
            {
                var m = hov.Members;
                if (m.Count == 1)
                {
                    var p = pts[m[0]];
                    t = (m[0] + 1) + (string.IsNullOrEmpty(p.Name) ? "" : "  " + p.Name) + "  ·  " + p.X + ", " + p.Y + (p.Off ? "  ·  off" : "");
                }
                else
                {
                    string list = string.Join(", ", m.Take(6).Select(i => (i + 1).ToString(CultureInfo.CurrentCulture))) + (m.Count > 6 ? "…" : "");
                    t = "Points " + list + (hov.SameSpot ? "  ·  same spot" : Big ? "  ·  click to zoom in" : "  ·  click to see them");
                }
            }
            if (t == null) return;
            float h = Theme.SF(Big ? 24 : 17);
            // the small map puts it on top (its bottom often has points); the big one at the bottom
            var bar = Big ? new RectangleF(1, Height - 1 - h, Width - 2, h) : new RectangleF(1, 1, Width - 2, h);
            using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.82f))) g.FillRectangle(b, bar);
            bar.Inflate(-Theme.SF(6), 0);
            Theme.DrawText(g, t, Theme.F(Big ? 11.5f : 9.5f), hov != null ? Theme.Text : Theme.Muted, bar, StringAlignment.Near);
        }
    }

    /// <summary>The big map: pick a view (the points, all screens, or one screen), scroll to zoom and drag to move.</summary>
    class MapForm : Form
    {
        const int W = 960, H = 620;
        public readonly PointMap Map;
        readonly Segmented views;

        public MapForm(List<ClickPoint> points, bool shuffle, int highlight)
        {
            Text = "Point map";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Point map", Align = StringAlignment.Near }, 24, 16, 160, 40);

            // views: the points, every screen, then each screen on its own (full-height square segments)
            var names = new List<string> { "Points", "All screens" };
            var nums = PointMap.ScreenNumbers;
            if (nums.Length > 1) foreach (var n in nums.Take(6)) names.Add("Screen " + n);
            float vw = Math.Min(W - 24 - 160 - 96 - 24 - 12, names.Count * 112);
            views = Put(new Segmented(names.ToArray()), 184, 16, vw, 40);
            var close = Put(new PillButton { Text = "Close", FontPx = 13f }, W - 24 - 96, 16, 96, 40);
            close.Pressed += (s, e) => Close();

            Map = Put(new PointMap { Big = true, Shuffle = shuffle }, 24, 68, W - 48, H - 68 - 52);
            Map.SetPoints(points);
            Map.Highlight = highlight;
            Map.Reset += (s, e) => ApplyView();
            views.Changed += (s, e) => ApplyView();

            Put(new TextLabel
            {
                Text = "Scroll to zoom, drag to move, double-click to go back. Click a point to find it in the list.",
                TextFont = Theme.F(11.5f), Color = Theme.Muted, Align = StringAlignment.Near
            }, 24, H - 44, W - 48, 32);
        }

        /// <summary>Opens on the points, or on a given area (a group you clicked in the small map).</summary>
        public void Start(RectangleF area)
        {
            views.SelectedIndex = 0;
            if (!area.IsEmpty) Map.ShowArea(area);
        }

        void ApplyView()
        {
            int i = views.SelectedIndex;
            if (i <= 0) Map.ShowPoints();
            else if (i == 1) Map.ShowAllScreens();
            else Map.ShowScreen(i - 2);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            base.OnKeyDown(e);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Map.Focus(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
