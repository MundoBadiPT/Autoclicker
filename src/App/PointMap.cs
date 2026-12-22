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
        int[] nums = new int[0];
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

        public void SetPoints(List<ClickPoint> p) { pts = p ?? new List<ClickPoint>(); nums = SeqModel.Numbers(pts); hov = null; if (sel >= pts.Count) sel = -1; Invalidate(); }

        /// <summary>The big map in the editor: drag a point to move it, arrow keys nudge the picked one.</summary>
        public bool Editable;
        int sel = -1, dragPt = -1;
        Point dragFrom;
        bool movedPt;
        /// <summary>The picked point (arrow keys nudge it), -1 for none.</summary>
        public int Picked { get { return sel; } set { if (sel != value) { sel = value; Invalidate(); } } }
        /// <summary>A point was dragged or nudged to a new spot (its row). Already changed in the list.</summary>
        public event Action<int> PointMoved;
        /// <summary>A drag of a point is going on (don't rebuild the map).</summary>
        public bool Dragging { get { return dragPt >= 0; } }
        /// <summary>How far the run is (0 to 1) as a bar at the bottom, -1 for none.</summary>
        public float Progress = -1;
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
            var sp = pts.Where(p => p.HasSpot).ToList();
            if (sp.Count == 0) return Desk;
            float x0 = sp.Min(p => p.X), y0 = sp.Min(p => p.Y), x1 = sp.Max(p => p.X), y1 = sp.Max(p => p.Y);
            foreach (var p in sp.Where(p => p.Kind == 2)) { x0 = Math.Min(x0, p.X2); y0 = Math.Min(y0, p.Y2); x1 = Math.Max(x1, p.X2); y1 = Math.Max(y1, p.Y2); }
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
                if (!pts[i].HasSpot) continue;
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
        string Label(Group g)
        {
            var m = g.Members.Select(i => nums.Length > i ? nums[i] - 1 : i).ToList();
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
            if (dragPt >= 0 && dragPt < pts.Count)
            {
                if (!movedPt && Math.Abs(e.X - dragFrom.X) + Math.Abs(e.Y - dragFrom.Y) > 3) movedPt = true;
                if (movedPt)
                {
                    Fit();
                    var d = Unmap(e.Location);
                    pts[dragPt].X = (int)Math.Round(d.X);
                    pts[dragPt].Y = (int)Math.Round(d.Y);
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }
            }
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
            if (Big && Editable && e.Button == MouseButtons.Left)
            {
                var g = At(e.Location);
                if (g != null && (g.Members.Count == 1 || g.SameSpot))
                {
                    dragPt = g.Members[0]; dragFrom = e.Location; movedPt = false; sel = dragPt; Invalidate();
                    base.OnMouseDown(e);
                    return;
                }
            }
            if (Big && e.Button == MouseButtons.Left) { panning = true; dragged = false; downAt = e.Location; downView = ShownArea(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            panning = false;
            if (dragPt >= 0)
            {
                int k = dragPt;
                dragPt = -1;
                if (movedPt)
                {
                    movedPt = false;
                    Cursor = Cursors.Default;
                    base.OnMouseUp(new MouseEventArgs(MouseButtons.None, 0, e.X, e.Y, 0));
                    var h = PointMoved; if (h != null) h(k);
                    return;
                }
            }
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
            if (Big && Editable && sel >= 0 && sel < pts.Count && pts[sel].HasSpot && (e.Modifiers == Keys.None || e.Modifiers == Keys.Shift))
            {
                int step = e.Shift ? 10 : 1, dx = 0, dy = 0;
                switch (e.KeyCode)
                {
                    case Keys.Left: dx = -step; break;
                    case Keys.Right: dx = step; break;
                    case Keys.Up: dy = -step; break;
                    case Keys.Down: dy = step; break;
                }
                if (dx != 0 || dy != 0)
                {
                    pts[sel].X += dx; pts[sel].Y += dy;
                    Invalidate();
                    var h = PointMoved; if (h != null) h(sel);
                    e.Handled = true;
                    return;
                }
                if (e.KeyCode == Keys.Escape) { sel = -1; Invalidate(); e.Handled = true; return; }
            }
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
            if (Big && ((k & Keys.KeyCode) == Keys.Left || (k & Keys.KeyCode) == Keys.Right || (k & Keys.KeyCode) == Keys.Up || (k & Keys.KeyCode) == Keys.Down)) return true;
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

            if (!pts.Any(p => p.HasSpot))
            {
                g.Clip = clip;
                Theme.DrawText(g, "Your points show up here", Theme.F(Big ? 13f : 10.5f), Theme.Faint, r);
                Frame(g, r);
                return;
            }

            // the path, in order (dotted when the order is shuffled)
            var on = new List<PointF>();
            for (int i = 0; i < pts.Count; i++) if (pts[i].HasSpot && SeqModel.Plays(pts, i)) on.Add(Map(pts[i].X, pts[i].Y));
            if (on.Count > 1)
                using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.75f), Theme.SF(Big ? 2f : 1.5f)))
                {
                    if (Shuffle) pen.DashStyle = DashStyle.Dot;
                    g.DrawLines(pen, on.ToArray());
                }

            // drags: an arrow to where they end
            using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.85f), Theme.SF(Big ? 2f : 1.4f)))
            {
                pen.CustomEndCap = new AdjustableArrowCap(Big ? 4 : 3, Big ? 5 : 4);
                pen.DashStyle = DashStyle.Dash;
                for (int i = 0; i < pts.Count; i++)
                    if (pts[i].Kind == 2) g.DrawLine(pen, Map(pts[i].X, pts[i].Y), Map(pts[i].X2, pts[i].Y2));
            }
            // spread: the circle a point clicks inside
            if (Big)
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.16f)))
                using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.6f), 1f))
                    for (int i = 0; i < pts.Count; i++)
                    {
                        if (!pts[i].HasSpot || pts[i].Spread <= 0) continue;
                        var q = Map(pts[i].X, pts[i].Y);
                        float rr = pts[i].Spread * sc;
                        if (rr < 2) continue;
                        g.FillEllipse(b, q.X - rr, q.Y - rr, rr * 2, rr * 2);
                        g.DrawEllipse(pen, q.X - rr, q.Y - rr, rr * 2, rr * 2);
                    }

            // the exact spots, as small dots, so a group still shows where its points are
            if (Big)
                using (var b = new SolidBrush(Theme.Fade(Theme.Text, 0.6f)))
                    for (int i = 0; i < pts.Count; i++)
                    {
                        if (!pts[i].HasSpot) continue;
                        var q = Map(pts[i].X, pts[i].Y);
                        float d = Theme.SF(3);
                        g.FillRectangle(b, q.X - d / 2f, q.Y - d / 2f, d, d);
                    }

            var f = MarkFont();
            var nameFont = Theme.F(10.5f);
            foreach (var grp in groups)
                {
                    var box = grp.Box;
                    bool lit = grp.Members.Contains(hi) || SameGroup(grp, hov) || grp.Members.Contains(sel);
                    bool allOff = grp.Members.All(i => !SeqModel.Plays(pts, i));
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
                        if (string.IsNullOrEmpty(name) && pts[grp.Members[0]].Kind != 0) name = SeqModel.ActionText(pts[grp.Members[0]]);
                        if (!string.IsNullOrEmpty(name))
                            Theme.DrawText(g, name, nameFont, Theme.Text, new RectangleF(box.Right + Theme.SF(5), box.Y - Theme.SF(2), Theme.SF(160), box.Height + Theme.SF(4)), StringAlignment.Near);
                    }
                }

            g.Clip = clip;
            Caption(g);
            if (Progress >= 0)
            {
                float bh = Theme.SF(Big ? 4 : 3);
                var bar = new RectangleF(1, Height - 1 - bh, (Width - 2) * Math.Min(1f, Progress), bh);
                using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.9f))) g.FillRectangle(b, 1, Height - 1 - bh, Width - 2, bh);
                if (bar.Width > 0.5f) using (var b = Theme.Grad(bar, false)) g.FillRectangle(b, bar);
            }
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

        int Num(int row) { return row >= 0 && row < nums.Length ? nums[row] : row + 1; }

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
                    t = Num(m[0]) + (string.IsNullOrEmpty(p.Name) ? "" : "  " + p.Name) + "  ·  " + SeqModel.ActionText(p) + "  ·  " + p.X + ", " + p.Y + (p.Off ? "  ·  off" : "")
                        + (Big && Editable ? "  ·  drag to move it" : "");
                }
                else
                {
                    string list = string.Join(", ", m.Take(6).Select(i => Num(i).ToString(CultureInfo.CurrentCulture))) + (m.Count > 6 ? "…" : "");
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

    /// <summary>
    /// The big sequence editor: a window for your big screen with the map and the points side by side.
    /// Drag points on the map to move them (arrow keys nudge the picked one), edit rows like in the tab,
    /// pick a view (the points, all screens, one screen). Resize it like any window, or maximize it.
    /// </summary>
    class SeqEditorForm : Form
    {
        public readonly PointMap Map;
        public readonly ScrollList List;
        public readonly PillButton BtnUndo, BtnRedo, BtnAdd, BtnRecord, BtnShow, BtnMore, BtnMax, BtnClose, BtnRehearse, BtnReport, BtnRecipes;
        public readonly SeqTimeline Timeline;
        public readonly BeatPanel Beat;
        /// <summary>One after the other, or on the beat.</summary>
        public readonly Segmented Mode;
        /// <summary>A key while you play points in (true: it was one).</summary>
        public Func<Keys, bool, bool> PlayKey;
        public readonly TextLabel Status, NameLabel;
        readonly Segmented views;
        readonly TextLabel title, hint;
        readonly List<TextLabel> caps = new List<TextLabel>();

        public SeqEditorForm(List<ClickPoint> points, bool shuffle, int highlight)
        {
            Text = "Sequence editor";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = true;
            MinimumSize = new Size(Theme.S(980), Theme.S(560));

            title = Add(new TextLabel { TextFont = Theme.F(15f, true), Text = "Sequence editor", Align = StringAlignment.Near });
            NameLabel = Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near });
            BtnUndo = Add(new PillButton { Icon = "undo", FontPx = 12f });
            BtnRedo = Add(new PillButton { Icon = "redo", FontPx = 12f });
            BtnShow = Add(new PillButton { Text = "On screen", Icon = "crosshair", FontPx = 12.5f });
            BtnRecord = Add(new PillButton { Text = "Record clicks", Icon = "record", FontPx = 12.5f });
            BtnAdd = Add(new PillButton { Text = "Add points", Icon = "plus", Primary = true, FontPx = 12.5f });
            BtnMore = Add(new PillButton { Text = "More", Icon = "more", FontPx = 12.5f });
            BtnMax = Add(new PillButton { Icon = "expand", FontPx = 12f });
            BtnClose = Add(new PillButton { Text = "Close", FontPx = 12.5f });
            tips.SetToolTip(BtnUndo, "Undo (Ctrl+Z)");
            tips.SetToolTip(BtnRedo, "Redo (Ctrl+Y)");
            tips.SetToolTip(BtnShow, "Edit right on your screen: see every point where it clicks, drag them, add new ones, change the waits, and play it without clicking");
            tips.SetToolTip(BtnRecord, "Click in your game like normal. Each click becomes a point. Esc or your Start key stops.");
            tips.SetToolTip(BtnAdd, "Click spots on screen one after another");
            tips.SetToolTip(BtnMore, "Add a grid, line or circle, arrange the points, find the shortest way, sequence codes, groups...");
            tips.SetToolTip(BtnMax, "Fill the screen (double-click the title does it too)");
            BtnClose.Pressed += (s, e) => Close();
            BtnMax.Pressed += (s, e) => ToggleMax();

            var names = new List<string> { "Points", "All screens" };
            var nums = PointMap.ScreenNumbers;
            if (nums.Length > 1) foreach (var n in nums.Take(6)) names.Add("Screen " + n);
            views = Add(new Segmented(names.ToArray()) { FontPx = 12f });
            Status = Add(new TextLabel { TextFont = Theme.F(12f, true), Color = Theme.Accent2, Align = StringAlignment.Far });

            Map = Add(new PointMap { Big = true, Editable = true, Shuffle = shuffle });
            Map.SetPoints(points);
            Map.Highlight = highlight;
            Map.Reset += (s, e) => ApplyView();
            views.Changed += (s, e) => ApplyView();

            foreach (var c in new[] { "#", "NAME", "DOES", "TIMES", "WAIT (MS)", "ON" })
                caps.Add(Add(new TextLabel { Text = c, TextFont = Theme.F(10.5f, true), Color = Theme.Faint, Align = c == "NAME" || c == "DOES" ? StringAlignment.Near : StringAlignment.Center }));
            List = Add(new ScrollList
            {
                RowH = Theme.S(56),
                Gap = Theme.S(5),
                EmptyText = "No points yet.\nAdd points, Record clicks, or press Ready-made below.",
                Reorderable = true
            });
            Timeline = Add(new SeqTimeline());
            Beat = Add(new BeatPanel { Visible = false });
            Mode = Add(new Segmented("One by one", "Beat grid") { FontPx = 12f });
            Mode.Tooltips = new[] { "Plays one point after the other, with your waits", "Plays on a grid, like a drum machine: every point has a line, and you pick the steps it plays on" };
            BtnRecipes = Add(new PillButton { Text = "Ready-made", Icon = "star", FontPx = 12f });
            BtnRehearse = Add(new PillButton { Text = "Rehearse", Icon = "eye", FontPx = 12f });
            BtnReport = Add(new PillButton { Text = "Report", Icon = "chart", FontPx = 12f });
            tips.SetToolTip(BtnRecipes, "Start from a ready-made sequence: farm and sell, clicker game, skills on cooldown and more. It asks for the spots it needs.");
            tips.SetToolTip(BtnRehearse, "Plays it here in real time without clicking or pressing anything, so you can check the order and the waits");
            tips.SetToolTip(BtnReport, "What every point did in the last run: how often it played, what it waited for, what takes the most time");
            hint = Add(new TextLabel
            {
                Text = MapHint,
                TextFont = Theme.F(11.5f), Color = Theme.Muted, Align = StringAlignment.Near
            });

            // open on the biggest screen, almost filling it
            var big = Screen.AllScreens.OrderByDescending(sc => (long)sc.WorkingArea.Width * sc.WorkingArea.Height).First().WorkingArea;
            int w = Math.Min(big.Width - 80, Theme.S(1500)), h = Math.Min(big.Height - 80, Theme.S(900));
            Bounds = new Rectangle(big.X + (big.Width - w) / 2, big.Y + (big.Height - h) / 2, Math.Max(w, MinimumSize.Width), Math.Max(h, MinimumSize.Height));
            LayoutAll();
        }

        readonly ToolTip tips = new ToolTip();
        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }

        T Add<T>(T c) where T : Control
        {
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        static int S(float v) { return Theme.S(v); }

        void LayoutAll()
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            if (W <= 0 || H <= 0 || List == null || hint == null) return;   // still being built
            int m = S(20), top = S(16), bh = S(44);
            int x = W - m;
            Func<int, Control, int> right = (w, c) => { x -= w; c.SetBounds(x, top, w, bh); x -= S(8); return x; };
            bool tight = W < S(1100);   // on a small screen the buttons leave room for the title
            right(S(tight ? 84 : 100), BtnClose);
            right(S(48), BtnMax);
            right(S(tight ? 132 : 150), BtnAdd);
            right(S(tight ? 138 : 156), BtnRecord);
            right(S(tight ? 84 : 96), BtnMore);
            right(S(tight ? 104 : 120), BtnShow);
            right(S(48), BtnRedo);
            right(S(48), BtnUndo);
            title.SetBounds(m, top, Math.Min(S(190), x - m), S(24));
            NameLabel.SetBounds(m, top + S(24), Math.Min(S(260), x - m), S(20));

            int listW = Math.Max(S(540), (int)(W * 0.40));
            int mapW = W - 2 * m - S(16) - listW;
            int y2 = top + bh + S(14);
            views.SetBounds(m, y2, Math.Min(mapW, S(Math.Min(6, views.Items.Length) * 118)), S(38));
            Status.SetBounds(m + mapW + S(16), y2, listW, S(38));
            int bodyY = y2 + S(50), tlH = onBeat ? Beat.WantH((int)((H - bodyY - S(60)) * 0.52f)) : S((H > S(640) ? 104 : 84) + Timeline.LaneCount * SeqTimeline.LaneH), bodyH = H - bodyY - S(48) - tlH - S(12);
            Timeline.SetBounds(m, bodyY + bodyH + S(12), W - 2 * m, tlH);
            Beat.SetBounds(m, bodyY + bodyH + S(12), W - 2 * m, tlH);
            Map.SetBounds(m, bodyY, mapW, bodyH);
            int lx = m + mapW + S(16);
            List.SetBounds(lx, bodyY + S(22), listW, bodyH - S(22));
            // captions line up with the row columns (placed from the right, like the rows, which make room for a scroll bar)
            var row = List.Rows.Cast<Control>().FirstOrDefault();
            int rw = row != null && row.Width > S(300) ? row.Width : listW - S(14);
            int[] cx = { S(8), S(44), rw - S(296) + S(4), rw - S(192), rw - S(148), rw - S(64) };
            int[] cw = { S(24), S(120), S(96), S(42), S(82), S(36) };
            for (int i = 0; i < caps.Count; i++) caps[i].SetBounds(lx + cx[i], bodyY, cw[i], S(18));
            caps[3].Visible = !onBeat;
            if (onBeat) caps[4].SetBounds(lx + cx[3], bodyY, S(126), S(18));   // the point's steps take both columns
            int bx = W - m;
            foreach (var b in new[] { BtnReport, BtnRehearse, BtnRecipes }) { int w = S(b == BtnReport ? 100 : 122); bx -= w; b.SetBounds(bx, H - S(43), w, S(34)); bx -= S(8); }
            Mode.SetBounds(m, H - S(43), S(196), S(34));
            hint.SetBounds(m + S(208), H - S(42), Math.Max(0, bx - m - S(208)), S(32));
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutAll(); }

        bool onBeat;
        /// <summary>Shows the beat grid instead of the timeline (or back).</summary>
        public void ShowBeat(bool on)
        {
            Mode.SelectedIndex = on ? 1 : 0;
            if (on == onBeat && Beat.Visible == on) return;
            onBeat = on;
            Beat.Visible = on; Timeline.Visible = !on;
            caps[3].Text = on ? "" : "TIMES"; caps[4].Text = on ? "ON THE BEAT" : "WAIT (MS)";
            hint.Text = on ? "Click a box to play there, drag right to hold it. Right-drag wipes, Shift + drag paints." : MapHint;
            LayoutAll();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            var h = PlayKey;
            if (h != null && h(e.KeyCode, false)) e.Handled = true;
            base.OnKeyUp(e);
        }

        const string MapHint = "Map: drag a point to move it, arrow keys nudge the picked one (Shift = 10 px), scroll to zoom, double-click to go back. Ctrl+Z undoes.";
        int lanesShown;
        /// <summary>The timeline has more or fewer lanes: it gets the room it needs.</summary>
        public void FitTimeline() { int n = onBeat ? 100 + Beat.Grid.LaneCount : Timeline.LaneCount; if (n == lanesShown) return; lanesShown = n; LayoutAll(); }

        protected override void OnMove(EventArgs e) { base.OnMove(e); if (IsHandleCreated && WindowState != FormWindowState.Maximized) MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; }

        void ToggleMax()
        {
            if (WindowState == FormWindowState.Maximized) { WindowState = FormWindowState.Normal; return; }
            MaximizedBounds = Screen.FromHandle(Handle).WorkingArea;
            WindowState = FormWindowState.Maximized;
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

        /// <summary>Undo and redo keys (the main window does the work).</summary>
        public event Action<Keys> KeyCommand;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (PlayKey != null && PlayKey(keyData & Keys.KeyCode, true)) return true;
            if (keyData == Keys.Escape && Map.Picked < 0 && !(ActiveControl is TextBoxBase)) { Close(); return true; }
            if (keyData == (Keys.Control | Keys.Z) || keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)
                || keyData == (Keys.Control | Keys.A) || keyData == Keys.Delete)
            {
                if (ActiveControl is TextBoxBase && keyData != (Keys.Control | Keys.Z) && keyData != (Keys.Control | Keys.Y)) return base.ProcessCmdKey(ref msg, keyData);
                if (ActiveControl is TextBoxBase) return base.ProcessCmdKey(ref msg, keyData);
                var h = KeyCommand; if (h != null) h(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        const int WM_NCHITTEST = 0x84;
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != WM_NCHITTEST || WindowState == FormWindowState.Maximized) return;
            var p = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
            int g = S(8);
            bool l = p.X < g, r = p.X >= ClientSize.Width - g, t = p.Y < g, b = p.Y >= ClientSize.Height - g;
            if (t && l) m.Result = (IntPtr)13; else if (t && r) m.Result = (IntPtr)14;
            else if (b && l) m.Result = (IntPtr)16; else if (b && r) m.Result = (IntPtr)17;
            else if (l) m.Result = (IntPtr)10; else if (r) m.Result = (IntPtr)11;
            else if (t) m.Result = (IntPtr)12; else if (b) m.Result = (IntPtr)15;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Map.Focus(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && e.Clicks == 1) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (e.Y < S(70)) ToggleMax(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
