using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Beta tab: draws the macro's node graph (FlowGraph). Drag the background to move around, scroll to zoom,
    /// click a block to pick it, drag a block to place it, drop it on a wire to move the step there,
    /// and click the + on a wire to add a step there. The zoom, Fit, Tidy and Full screen buttons sit in the
    /// bottom right corner.
    /// </summary>
    class FlowCanvas : SkControl, IWheelTarget, IRescale
    {
        FlowGraph graph;
        float z = 1f;               // graph units -> unscaled pixels
        float panX, panY;           // screen pixels
        bool fitted;
        int picked = FlowGraph.None, active = FlowGraph.None;
        Dictionary<int, string> chips = new Dictionary<int, string>();
        /// <summary>Editing is off (while a run plays or you record).</summary>
        public bool ReadOnly;
        /// <summary>Shown in the full screen window (Full screen turns into Exit).</summary>
        public bool Big;

        // ---- what you can do (the main window does it) ----
        public event Action<int> Picked;                    // a block was clicked (its key, or None for the background)
        public event Action<int, PointF> Placed;            // a block was dragged somewhere (graph units)
        public event Action<int, int> Dropped;              // a step was dropped on a wire: (step, put it here in the list)
        public event Action<int, Point> AddOnWire;          // the + on a wire: (list place, where on screen)
        public event Action<int> NodeMenu;                  // right-click on a block
        public event Action<int> DeleteNode;                // Delete key
        public event EventHandler Tidy, FullScreen;

        public FlowCanvas() { AccessibleName = "Macro graph"; }

        // ---------------- data ----------------

        public FlowGraph Graph { get { return graph; } }

        public void SetGraph(FlowGraph g, bool fit)
        {
            graph = g;
            hovWire = null; dropWire = null;
            if (fit || !fitted) FitView();
            Invalidate();
        }

        public int Pick { get { return picked; } set { if (picked != value) { picked = value; Invalidate(); } } }

        /// <summary>While a run plays: the step it's on, and the words on its blocks (TRUE, lap 2...).</summary>
        public void SetLive(int step, Dictionary<int, string> c)
        {
            c = c ?? new Dictionary<int, string>();
            if (step < 0) step = FlowGraph.None;
            bool same = step == active && c.Count == chips.Count && c.All(kv => chips.ContainsKey(kv.Key) && chips[kv.Key] == kv.Value);
            if (same) return;
            active = step;
            chips = new Dictionary<int, string>(c);
            Invalidate();
        }

        /// <summary>Scrolls so a block is in view (the step running now, or one you picked).</summary>
        public void Reveal(int key)
        {
            var node = graph == null ? null : graph.Find(key);
            if (node == null) return;
            var r = ToScreen(node.Box);
            var area = Area();
            if (area.Contains(Rectangle.Round(r))) return;
            panX += area.Left + area.Width / 2f - (r.Left + r.Width / 2f);
            panY += area.Top + area.Height / 2f - (r.Top + r.Height / 2f);
            Invalidate();
        }

        // ---------------- view ----------------

        float K { get { return z * Theme.Scale; } }
        PointF ToScreen(PointF p) { return new PointF(panX + p.X * K, panY + p.Y * K); }
        RectangleF ToScreen(RectangleF r) { return new RectangleF(panX + r.X * K, panY + r.Y * K, r.Width * K, r.Height * K); }
        PointF ToGraph(PointF p) { return new PointF((p.X - panX) / K, (p.Y - panY) / K); }

        /// <summary>The part where blocks show (the buttons strip sits at the bottom).</summary>
        Rectangle Area() { return new Rectangle(0, 0, Width, Math.Max(10, Height - Theme.S(BarH))); }

        /// <summary>Shows the whole graph. all = false (when it opens): never smaller than you can read, so a big macro opens on its start.</summary>
        public void FitView() { FitView(false); }

        public void FitView(bool all)
        {
            if (graph == null || Width < 20 || Height < 20) return;
            fitted = true;
            var b = graph.Bounds;
            b.Width += 64;   // room for the wire labels on the right
            var a = Area();
            float pad = Theme.SF(26);
            float k = Math.Min((a.Width - 2 * pad) / Math.Max(1f, b.Width), (a.Height - 2 * pad) / Math.Max(1f, b.Height));
            z = Math.Max(MinZ, Math.Min(1.1f, k / Theme.Scale));
            float readable = 0.62f;
            if (!all && z < readable) { z = readable; panX = a.Left + Theme.SF(34) - b.X * K; panY = a.Top + Theme.SF(40) - b.Y * K; Invalidate(); return; }
            panX = a.Left + (a.Width - b.Width * K) / 2f - b.X * K;
            panY = a.Top + (a.Height - b.Height * K) / 2f - b.Y * K;
            Invalidate();
        }

        const float MinZ = 0.3f, MaxZ = 2.2f, BarH = 40;

        void ZoomAt(float factor, PointF at)
        {
            float nz = Math.Max(MinZ, Math.Min(MaxZ, z * factor));
            if (Math.Abs(nz - z) < 0.0001f) return;
            var g = ToGraph(at);
            z = nz;
            panX = at.X - g.X * K;
            panY = at.Y - g.Y * K;
            Invalidate();
        }

        public void Wheel(int delta)
        {
            var at = PointToClient(Cursor.Position);
            if (!ClientRectangle.Contains(at)) at = new Point(Width / 2, Height / 2);
            ZoomAt(delta > 0 ? 1.15f : 1 / 1.15f, at);
        }

        public void Rescale(float from, float to)
        {
            panX = panX * to / from;
            panY = panY * to / from;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (!fitted) FitView(); Invalidate(); }

        // ---------------- the buttons strip ----------------

        static readonly string[] BarText = { "−", "", "+", "Fit", "Tidy", "Full screen" };
        static readonly float[] BarW = { 36, 58, 36, 52, 56, 108 };

        RectangleF Btn(int k)
        {
            float h = Theme.SF(BarH - 8), y = Height - Theme.SF(BarH) + Theme.SF(4);
            float x = Width;
            for (int j = BarW.Length - 1; j >= k; j--) x -= Theme.SF(BarW[j]) + (j < BarW.Length - 1 ? 0 : 0);
            return new RectangleF(x, y, Theme.SF(BarW[k]), h);
        }

        int BtnAt(Point p)
        {
            for (int k = 0; k < BarW.Length; k++) if (k != 1 && Btn(k).Contains(p)) return k;
            return -1;
        }

        void PressBtn(int k)
        {
            var mid = new PointF(Area().Width / 2f, Area().Height / 2f);
            switch (k)
            {
                case 0: ZoomAt(1 / 1.25f, mid); break;
                case 2: ZoomAt(1.25f, mid); break;
                case 3: FitView(true); break;
                case 4: if (Tidy != null) Tidy(this, EventArgs.Empty); break;
                case 5: if (FullScreen != null) FullScreen(this, EventArgs.Empty); break;
            }
        }

        // ---------------- wires ----------------

        sealed class Wire
        {
            public FlowNode From; public int Port;
            public PointF A, B, C1, C2;
            public bool Stub;      // goes nowhere you can see (back to the caller, ends the macro)
            /// <summary>Square route through the gaps (to the next line, or down to an Action), instead of a curve.</summary>
            public PointF[] Route;
        }

        IEnumerable<Wire> Wires()
        {
            if (graph == null) yield break;
            foreach (var node in graph.Nodes)
                for (int k = 0; k < node.Ports.Count; k++)
                {
                    var p = node.Ports[k];
                    var a = ToScreen(node.Out(k));
                    var to = graph.Find(p.Target);
                    var w = new Wire { From = node, Port = k, A = a };
                    if (to == null)
                    {
                        w.Stub = true;
                        w.B = new PointF(a.X + 34 * K, a.Y);
                        w.C1 = new PointF(a.X + 12 * K, a.Y); w.C2 = new PointF(w.B.X - 12 * K, w.B.Y);
                    }
                    else
                    {
                        var b = ToScreen(to.In);
                        w.B = b;
                        float dx = b.X - a.X;
                        if (dx >= 24 * K)
                        {
                            float c = Math.Max(30 * K, dx * 0.45f);
                            w.C1 = new PointF(a.X + c, a.Y); w.C2 = new PointF(b.X - c, b.Y);
                        }
                        else if (b.Y > a.Y + (node.Box.Height * 0.5f + 20) * K)
                        {
                            // on to a block further down and to the left (the next line, an Action): right, down the gap
                            // between columns, left along the gap above its line, and in from the left
                            float gap = ToScreen(new PointF(0, to.Box.Top - FlowGraph.GapY * 0.75f)).Y;
                            float x1 = a.X + 22 * K, x2 = b.X - 24 * K;
                            w.Route = new[] { a, new PointF(x1, a.Y), new PointF(x1, gap), new PointF(x2, gap), new PointF(x2, b.Y), b };
                            w.C1 = a; w.C2 = b;
                        }
                        else
                        {
                            // back to an earlier block (the next lap, a jump back): dip under both
                            float low = Math.Max(a.Y, b.Y) + (to.Box.Height * 0.5f + 46) * K;
                            float reach = 110 * K;
                            w.C1 = new PointF(a.X + reach, low); w.C2 = new PointF(b.X - reach, low);
                        }
                    }
                    yield return w;
                }
        }

        static PointF Bez(Wire w, float t)
        {
            if (w.Route != null) return Along(w.Route, t);
            float u = 1 - t;
            float x = u * u * u * w.A.X + 3 * u * u * t * w.C1.X + 3 * u * t * t * w.C2.X + t * t * t * w.B.X;
            float y = u * u * u * w.A.Y + 3 * u * u * t * w.C1.Y + 3 * u * t * t * w.C2.Y + t * t * t * w.B.Y;
            return new PointF(x, y);
        }

        /// <summary>The point a share t of the way along a polyline.</summary>
        static PointF Along(PointF[] pts, float t)
        {
            float total = 0;
            for (int i = 1; i < pts.Length; i++) total += Len(pts[i - 1], pts[i]);
            float want = total * Math.Max(0, Math.Min(1, t));
            for (int i = 1; i < pts.Length; i++)
            {
                float l = Len(pts[i - 1], pts[i]);
                if (want <= l && l > 0) { float k = want / l; return new PointF(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * k, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * k); }
                want -= l;
            }
            return pts[pts.Length - 1];
        }

        static float Len(PointF a, PointF b) { float x = b.X - a.X, y = b.Y - a.Y; return (float)Math.Sqrt(x * x + y * y); }

        /// <summary>A polyline with its corners rounded off.</summary>
        static GraphicsPath RoundRoute(PointF[] pts, float r)
        {
            var path = new GraphicsPath();
            var cur = pts[0];
            for (int i = 1; i < pts.Length - 1; i++)
            {
                var p = pts[i];
                float l1 = Len(pts[i - 1], p), l2 = Len(p, pts[i + 1]);
                float rr = Math.Min(r, Math.Min(l1, l2) / 2f);
                if (l1 <= 0.01f || l2 <= 0.01f || rr <= 0.5f) { path.AddLine(cur, p); cur = p; continue; }
                var q1 = new PointF(p.X - (p.X - pts[i - 1].X) / l1 * rr, p.Y - (p.Y - pts[i - 1].Y) / l1 * rr);
                var q2 = new PointF(p.X + (pts[i + 1].X - p.X) / l2 * rr, p.Y + (pts[i + 1].Y - p.Y) / l2 * rr);
                path.AddLine(cur, q1);
                path.AddBezier(q1, p, p, q2);
                cur = q2;
            }
            path.AddLine(cur, pts[pts.Length - 1]);
            return path;
        }

        static float Dist(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy;
            float t = l <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l));
            float x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
            return (float)Math.Sqrt(x * x + y * y);
        }

        Wire WireAt(Point p, FlowNode skip = null)
        {
            Wire best = null;
            float bd = Theme.SF(9);
            foreach (var w in Wires())
            {
                if (w.Stub || w.From.Ports[w.Port].Dashed) continue;
                if (skip != null && (w.From == skip || graph.Find(w.From.Ports[w.Port].Target) == skip)) continue;
                var prev = w.A;
                if (w.Route != null)
                {
                    for (int i = 1; i < w.Route.Length; i++) { float d = Dist(p, w.Route[i - 1], w.Route[i]); if (d < bd) { bd = d; best = w; } }
                    continue;
                }
                for (int i = 1; i <= 24; i++)
                {
                    var q = Bez(w, i / 24f);
                    float d = Dist(p, prev, q);
                    if (d < bd) { bd = d; best = w; }
                    prev = q;
                }
            }
            return best;
        }

        RectangleF PlusRect(Wire w)
        {
            var m = Bez(w, 0.5f);
            float s = Theme.SF(24);
            return new RectangleF(m.X - s / 2, m.Y - s / 2, s, s);
        }

        Color ToneColor(FlowNode from, FlowPort p)
        {
            if (p.Tone == 1) return Theme.Good;
            if (p.Tone == 2) return Theme.Danger1;
            return from.Color;
        }

        // ---------------- mouse ----------------

        enum Drag { None, Pan, Node }
        Drag drag;
        bool moved;
        Point downAt;
        float downPanX, downPanY;
        FlowNode dragNode;
        PointF dragOffset;
        Wire hovWire, dropWire;
        int hovBtn = -1;
        FlowNode hovNode;

        FlowNode NodeAt(Point p)
        {
            if (graph == null || !Area().Contains(p)) return null;
            for (int i = graph.Nodes.Count - 1; i >= 0; i--)
                if (ToScreen(graph.Nodes[i].Box).Contains(p)) return graph.Nodes[i];
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            downAt = e.Location;
            moved = false;
            if (e.Button == MouseButtons.Right)
            {
                var hit = NodeAt(e.Location);
                if (hit != null && hit.IsStep) { Pick = hit.Step; if (Picked != null) Picked(hit.Step); if (NodeMenu != null) NodeMenu(hit.Step); }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (BtnAt(e.Location) >= 0) return;
            if (hovWire != null && !ReadOnly && hovWire.From.Ports[hovWire.Port].InsertAt >= 0 && PlusRect(hovWire).Contains(e.Location)) return;
            var node = NodeAt(e.Location);
            if (node != null)
            {
                drag = Drag.Node;
                dragNode = node;
                var gp = ToGraph(e.Location);
                dragOffset = new PointF(gp.X - node.Box.X, gp.Y - node.Box.Y);
            }
            else
            {
                drag = Drag.Pan;
                downPanX = panX; downPanY = panY;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.Location;
            if (drag != Drag.None)
            {
                if (!moved && Math.Abs(p.X - downAt.X) + Math.Abs(p.Y - downAt.Y) > Theme.S(4)) moved = true;
                if (!moved) return;
                if (drag == Drag.Pan)
                {
                    panX = downPanX + p.X - downAt.X;
                    panY = downPanY + p.Y - downAt.Y;
                    Cursor = Cursors.SizeAll;
                }
                else
                {
                    var gp = ToGraph(p);
                    dragNode.Box = new RectangleF(gp.X - dragOffset.X, gp.Y - dragOffset.Y, dragNode.Box.Width, dragNode.Box.Height);
                    dropWire = !ReadOnly && CanMove(dragNode) && Area().Contains(p) ? WireAt(p, dragNode) : null;
                    if (dropWire != null && dropWire.From.Ports[dropWire.Port].InsertAt < 0) dropWire = null;
                    Cursor = Cursors.SizeAll;
                }
                Invalidate();
                return;
            }
            int hb = BtnAt(p);
            var hn = hb >= 0 ? null : NodeAt(p);
            var hw = hb >= 0 || hn != null || !Area().Contains(p) ? null : WireAt(p);
            if (hw == null && hovWire != null && PlusRect(hovWire).Contains(p)) hw = hovWire;   // stay on the + you're reaching for
            if (hb != hovBtn || hn != hovNode || !SameWire(hw, hovWire)) { hovBtn = hb; hovNode = hn; hovWire = hw; Invalidate(); }
            bool plus = hovWire != null && !ReadOnly && hovWire.From.Ports[hovWire.Port].InsertAt >= 0 && PlusRect(hovWire).Contains(p);
            Cursor = hb >= 0 || plus || hn != null ? Cursors.Hand : Cursors.Default;
        }

        static bool SameWire(Wire a, Wire b) { return a == b || (a != null && b != null && a.From == b.From && a.Port == b.Port); }

        /// <summary>Steps (and whole blocks) can be moved; Start, End and Else if (part of its If) can't.</summary>
        static bool CanMove(FlowNode n) { return n.IsStep && n.Tag != "ELSE IF"; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var d = drag;
            drag = Drag.None;
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (d == Drag.Node && moved)
            {
                var node = dragNode; var wire = dropWire;
                dragNode = null; dropWire = null;
                if (wire != null && Dropped != null) { Dropped(node.Step, wire.From.Ports[wire.Port].InsertAt); return; }
                if (Placed != null) Placed(node.Step, node.Box.Location);
                Invalidate();
                return;
            }
            if (d == Drag.Pan && moved) { Cursor = Cursors.Default; return; }
            int b = BtnAt(e.Location);
            if (b >= 0 && b == BtnAt(downAt)) { PressBtn(b); return; }
            if (hovWire != null && !ReadOnly)
            {
                var port = hovWire.From.Ports[hovWire.Port];
                if (port.InsertAt >= 0 && PlusRect(hovWire).Contains(e.Location))
                {
                    var r = PlusRect(hovWire);
                    if (AddOnWire != null) AddOnWire(port.InsertAt, PointToScreen(new Point((int)r.Left, (int)r.Bottom)));
                    return;
                }
            }
            var hit = NodeAt(e.Location);
            int key = hit == null ? FlowGraph.None : hit.Step;
            Pick = key;
            if (Picked != null) Picked(key);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (drag == Drag.None && (hovWire != null || hovBtn >= 0 || hovNode != null)) { hovWire = null; hovBtn = -1; hovNode = null; Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && NodeAt(e.Location) == null && BtnAt(e.Location) < 0 && Area().Contains(e.Location)) FitView(true);
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Delete || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete && picked >= 0 && !ReadOnly) { if (DeleteNode != null) DeleteNode(picked); e.Handled = true; return; }
            if (e.KeyCode == Keys.F && e.Modifiers == Keys.None) { FitView(true); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyActivate() { }
        public override bool Clickable { get { return true; } }

        // ---------------- drawing ----------------

        static Font Fz(float px, float k, bool bold = false)
        {
            float v = (float)Math.Round(px * k / Theme.Scale * 2f) / 2f;   // half-pixel steps, so only a few fonts get made
            return Theme.F(Math.Max(4f, v), bold);
        }

        static Color Ink(Color back)
        {
            float l = (0.299f * back.R + 0.587f * back.G + 0.114f * back.B) / 255f;
            return l > 0.6f ? Color.FromArgb(24, 22, 38) : Color.White;
        }

        protected override void Draw(Graphics g)
        {
            bool glass = Backdrop.Active(this);
            var area = Area();
            // the canvas: a darker sheet with a dot grid
            using (var b = new SolidBrush(glass ? Color.FromArgb(Theme.Light ? 26 : 64, 0, 0, 0) : Theme.Track)) g.FillRectangle(b, area);
            float step = 28 * K;
            if (step >= 9)
            {
                float ox = ((panX % step) + step) % step, oy = ((panY % step) + step) % step;
                float d = Math.Max(1.2f, Theme.SF(1.6f));
                using (var b = new SolidBrush(Theme.Fade(Theme.Faint, 0.35f)))
                    for (float x = ox; x < area.Right; x += step)
                        for (float y = oy; y < area.Bottom; y += step)
                            g.FillRectangle(b, x - d / 2, y - d / 2, d, d);
            }
            using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, area.Width - 1, area.Height - 1);

            var clip = g.Clip;
            g.SetClip(new Rectangle(1, 1, area.Width - 2, area.Height - 2));
            if (graph != null)
            {
                var wires = Wires().ToList();
                foreach (var w in wires) DrawWire(g, w);
                foreach (var node in graph.Nodes) DrawNode(g, node);
                foreach (var w in wires) DrawPortLabel(g, w);
                var pw = dropWire ?? hovWire;
                if (pw != null && !ReadOnly && pw.From.Ports[pw.Port].InsertAt >= 0 && drag != Drag.Pan) DrawPlus(g, pw, dropWire != null);
            }
            // the BETA tag, top left
            var tag = new RectangleF(Theme.SF(8), Theme.SF(8), Theme.SF(46), Theme.SF(20));
            using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.9f))) g.FillRectangle(b, tag);
            Theme.DrawText(g, "BETA", Theme.F(10.5f, true), Color.White, tag);
            g.Clip = clip;

            DrawBar(g, glass);
        }

        void DrawWire(Graphics g, Wire w)
        {
            var p = w.From.Ports[w.Port];
            var c = ToneColor(w.From, p);
            bool lit = SameWire(w, hovWire) || SameWire(w, dropWire) || (picked != FlowGraph.None && (w.From.Step == picked || p.Target == picked));
            float alpha = w.From.Off ? 0.35f : lit ? 1f : 0.75f;
            using (var pen = new Pen(Theme.Fade(c, alpha), Math.Max(1.2f, (lit ? 3f : 2f) * Math.Min(1.4f, K))))
            {
                if (p.Dashed) pen.DashStyle = DashStyle.Dot;
                pen.StartCap = LineCap.Round;
                if (w.Route != null) using (var path = RoundRoute(w.Route, 12 * K)) g.DrawPath(pen, path);
                else g.DrawBezier(pen, w.A, w.C1, w.C2, w.B);
            }
            if (w.Stub)
            {
                string t = p.Target == FlowGraph.Stop ? "stops" : p.Target == FlowGraph.Return ? "back" : "";
                if (t.Length > 0)
                    Theme.DrawText(g, t, Fz(10f, K, true), Theme.Fade(c, 0.9f), new RectangleF(w.B.X + 4 * K, w.B.Y - 9 * K, 60 * K, 18 * K), StringAlignment.Near);
                return;
            }
            // an arrow head into the block
            float s = Math.Max(4f, 6f * K);
            using (var b = new SolidBrush(Theme.Fade(c, alpha)))
                g.FillPolygon(b, new[] { new PointF(w.B.X, w.B.Y), new PointF(w.B.X - s * 1.4f, w.B.Y - s), new PointF(w.B.X - s * 1.4f, w.B.Y + s) });
        }

        void DrawPortLabel(Graphics g, Wire w)
        {
            var p = w.From.Ports[w.Port];
            if (string.IsNullOrEmpty(p.Label) || K < 0.42f) return;
            var c = ToneColor(w.From, p);
            var f = Fz(10f, K, true);
            var r = new RectangleF(w.A.X + 6 * K, w.A.Y - 17 * K, FlowGraph.GapX * K + 40 * K, 15 * K);
            Theme.DrawText(g, p.Label, f, Theme.Fade(Theme.Mix(c, Theme.Text, 0.35f), w.From.Off ? 0.5f : 1f), r, StringAlignment.Near);
        }

        void DrawPlus(Graphics g, Wire w, bool drop)
        {
            var r = PlusRect(w);
            if (drop)
            {
                // where a dragged step would go
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2f))) g.DrawRectangle(pen, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
            }
            using (var b = Theme.Grad(r, false)) g.FillRectangle(b, r);
            using (var pen = new Pen(Color.White, Theme.SF(2f)))
            {
                float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, a = r.Width * 0.26f;
                g.DrawLine(pen, cx - a, cy, cx + a, cy);
                g.DrawLine(pen, cx, cy - a, cx, cy + a);
            }
        }

        void DrawNode(Graphics g, FlowNode node)
        {
            var r = ToScreen(node.Box);
            var area = Area();
            if (r.Right < 0 || r.Bottom < 0 || r.Left > area.Right || r.Top > area.Bottom) return;
            bool glass = Backdrop.Active(this);
            float a = node.Off ? 0.45f : 1f;
            bool isPicked = node.Step == picked, isActive = node.Step == active, hot = node == hovNode && drag == Drag.None;

            if (isActive)
            {
                var gr = RectangleF.Inflate(r, 5 * K, 5 * K);
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.25f))) g.FillRectangle(b, gr);
            }
            using (var b = new SolidBrush(glass ? Theme.Fade(Theme.Card, 0.88f * a + 0.05f) : Theme.Mix(Theme.Track, Theme.Card, a)))
                g.FillRectangle(b, r);
            if (hot) using (var b = new SolidBrush(Color.FromArgb(Theme.Light ? 14 : 18, 255, 255, 255))) g.FillRectangle(b, r);
            float hh = FlowGraph.HeadH * K;
            var head = new RectangleF(r.X, r.Y, r.Width, hh);
            using (var b = new SolidBrush(Theme.Fade(node.Color, 0.92f * a))) g.FillRectangle(b, head);
            Color border = isActive ? Theme.Accent2 : isPicked ? Theme.Accent1 : node == dragNode ? Theme.Accent2 : glass ? Theme.Line : Theme.CardBorder;
            using (var pen = new Pen(border, isActive || isPicked ? Math.Max(2f, 2.2f * K) : 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);

            if (K >= 0.34f)
            {
                var ink = Ink(node.Color);
                string num = node.IsStep ? "#" + (node.Step + 1) : "";
                if (node.Off) num = "OFF  " + num;
                var nf = Fz(10f, K, true);
                float nw = num.Length > 0 ? g.MeasureString(num, nf).Width : 0;
                string tag = node.Tag + (node.Note.Length > 0 ? "  ·  " + node.Note : "");
                Theme.DrawText(g, tag, Fz(10.5f, K, true), Theme.Fade(ink, a), new RectangleF(r.X + 7 * K, r.Y, r.Width - 12 * K - nw, hh), StringAlignment.Near);
                if (num.Length > 0) Theme.DrawText(g, num, nf, Theme.Fade(ink, 0.8f * a), new RectangleF(r.Right - nw - 5 * K, r.Y, nw + 2, hh), StringAlignment.Far);
                if (K >= 0.45f)
                {
                    var body = new RectangleF(r.X + 8 * K, r.Y + hh + 3 * K, r.Width - 16 * K, Math.Min(r.Height - hh - 6 * K, 36 * K));
                    Theme.DrawText(g, node.Text, Fz(11.5f, K), Theme.Fade(Theme.Text, a), body, StringAlignment.Near, StringAlignment.Center, true);
                }
            }
            // ports: in on the left, outs on the right
            float d = Math.Max(5f, 8f * K);
            if (node.Step != FlowGraph.Start)
            {
                var pi = ToScreen(node.In);
                using (var b = new SolidBrush(Theme.Fade(Theme.Muted, a))) g.FillRectangle(b, pi.X - d / 2, pi.Y - d / 2, d, d);
            }
            for (int k = 0; k < node.Ports.Count; k++)
            {
                var po = ToScreen(node.Out(k));
                using (var b = new SolidBrush(Theme.Fade(ToneColor(node, node.Ports[k]), a))) g.FillRectangle(b, po.X - d / 2, po.Y - d / 2, d, d);
            }
            // what it's doing right now (TRUE, lap 2 of 5...)
            string chip;
            if (node.IsStep && chips.TryGetValue(node.Step, out chip) && !string.IsNullOrEmpty(chip))
            {
                var f = Fz(10.5f, K, true);
                float w = g.MeasureString(chip, f).Width + 10 * K;
                var cr = new RectangleF(r.Right - w, r.Y - 18 * K, w, 16 * K);
                Color cc = chip == "TRUE" ? Theme.Good : chip == "FALSE" ? Theme.Faint : Theme.Accent2;
                using (var b = new SolidBrush(cc)) g.FillRectangle(b, cr);
                Theme.DrawText(g, chip, f, Ink(cc), cr);
            }
        }

        void DrawBar(Graphics g, bool glass)
        {
            // hint on the left, buttons on the right (near the corner, where the mouse goes)
            float x0 = Btn(0).Left;
            var hint = new RectangleF(Theme.SF(2), Height - Theme.SF(BarH), Math.Max(0, x0 - Theme.SF(8)), Theme.SF(BarH));
            string h = ReadOnly ? "Playing: the lit block is the step running now" : "Drag a block onto a wire to move it there. Scroll to zoom.";
            if (hint.Width < g.MeasureString(h, Theme.F(11f)).Width) h = ReadOnly ? "Playing" : "Scroll to zoom";
            if (hint.Width >= Theme.SF(60)) Theme.DrawText(g, h, Theme.F(11f), Theme.Muted, hint, StringAlignment.Near);
            for (int k = 0; k < BarW.Length; k++)
            {
                var r = Btn(k);
                if (k == 1)
                {
                    Theme.DrawText(g, (int)Math.Round(z * 100) + "%", Theme.F(11.5f, true), Theme.Muted, r);
                    continue;
                }
                bool hot = hovBtn == k;
                using (var path = Theme.Round(r, 0))
                {
                    if (glass) Theme.FillGlassHover(g, path, hot);
                    else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, path);
                    using (var pen = new Pen(hot ? Theme.Fade(Theme.Accent1, 0.55f) : glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawPath(pen, path);
                }
                string t = k == 5 && Big ? "Exit full screen" : BarText[k];
                Theme.DrawText(g, t, Theme.F(k == 0 || k == 2 ? 15f : 11.5f, true), Theme.Text, r);
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // on the window's edge: let the window take it, so the edge can be dragged to resize
            if (m.Msg == 0x84 && m.Result == (IntPtr)1)
            {
                var mf = FindForm() as MainForm;
                long lp = m.LParam.ToInt64();
                if (mf != null && mf.OnResizeEdge(new Point((short)(lp & 0xffff), (short)((lp >> 16) & 0xffff)))) m.Result = (IntPtr)(-1);
            }
        }
    }

    /// <summary>The Beta tab's content: the macro picker and tools on top, the graph, and the picked step under it.</summary>
    class FlowView : Panel, IRescale
    {
        public readonly MacroPicker Picker = new MacroPicker();
        public readonly PillButton Undo = new PillButton { Icon = "undo", FontPx = 11f };
        public readonly PillButton Redo = new PillButton { Icon = "redo", FontPx = 11f };
        public readonly PillButton Add = new PillButton { Text = "Add step", Icon = "plus", Primary = true };
        public readonly FlowCanvas Canvas = new FlowCanvas();
        /// <summary>Holds the picked step's row (the same row as in the Macro tab), or the hint.</summary>
        public readonly Panel Editor = new GlassPanel();
        readonly TextLabel hint = new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, Align = StringAlignment.Near };
        /// <summary>Room kept free on the right (the other tabs leave it for their scroll bar).</summary>
        public float RightGap = 14;

        public FlowView()
        {
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            foreach (Control c in new Control[] { Picker, Undo, Redo, Add, Canvas, Editor }) { c.BackColor = Theme.Bg; Controls.Add(c); }
            Editor.Controls.Add(hint);
            hint.BackColor = Theme.Bg;
            ShowHint("Click a block to edit its step here. Click the + on a wire to add a step there.");
        }

        public void ShowHint(string text)
        {
            foreach (Control c in Editor.Controls.Cast<Control>().ToList()) if (c != hint) { Editor.Controls.Remove(c); c.Dispose(); }
            hint.Text = text;
            hint.Visible = true;
            LayoutEditor();
        }

        /// <summary>Shows a step row under the graph (replacing the last one).</summary>
        public void ShowRow(Control row)
        {
            foreach (Control c in Editor.Controls.Cast<Control>().ToList()) if (c != hint && c != row) { Editor.Controls.Remove(c); c.Dispose(); }
            hint.Visible = false;
            if (row.Parent != Editor) Editor.Controls.Add(row);
            LayoutEditor();
        }

        public Control Row { get { return Editor.Controls.Cast<Control>().FirstOrDefault(c => c != hint); } }

        void LayoutEditor()
        {
            hint.Bounds = new Rectangle(Theme.S(4), 0, Math.Max(10, Editor.Width - Theme.S(8)), Editor.Height);
            var row = Row;
            if (row != null) row.Bounds = new Rectangle(0, 0, Editor.Width, Theme.S(42));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int w = Width - Theme.S(RightGap), h = Height;
            int top = Theme.S(40);
            Add.Bounds = new Rectangle(w - Theme.S(132), 0, Theme.S(132), top);
            Redo.Bounds = new Rectangle(Add.Left - Theme.S(8) - Theme.S(36), 0, Theme.S(36), top);
            Undo.Bounds = new Rectangle(Redo.Left - Theme.S(36), 0, Theme.S(36), top);
            Picker.Bounds = new Rectangle(0, 0, Math.Max(Theme.S(120), Undo.Left - Theme.S(8)), top);
            int edH = Theme.S(46);
            Editor.Bounds = new Rectangle(0, h - edH, w, edH);
            Canvas.Bounds = new Rectangle(0, top + Theme.S(8), w, Math.Max(Theme.S(60), Editor.Top - Theme.S(6) - top - Theme.S(8)));
            LayoutEditor();
        }

        public void Rescale(float from, float to) { PerformLayout(); }

        protected override void OnPaintBackground(PaintEventArgs e) { if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && m.Result == (IntPtr)1)
            {
                var mf = FindForm() as MainForm;
                long lp = m.LParam.ToInt64();
                if (mf != null && mf.OnResizeEdge(new Point((short)(lp & 0xffff), (short)((lp >> 16) & 0xffff)))) m.Result = (IntPtr)(-1);
            }
        }
    }

    /// <summary>A plain panel that shows the window's glass behind it.</summary>
    class GlassPanel : Panel
    {
        public GlassPanel() { DoubleBuffered = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e); }
    }

    /// <summary>Full screen: the graph on the whole screen the app is on. Esc or Exit full screen goes back.</summary>
    class FlowForm : Form
    {
        public readonly FlowView View = new FlowView { RightGap = 0 };
        readonly TextLabel title = new TextLabel { TextFont = Theme.F(15f, true), Text = "Macro graph", Align = StringAlignment.Near };
        readonly PillButton close = new PillButton { Text = "Close", FontPx = 13f };

        public FlowForm(Form owner)
        {
            Text = "Macro graph (Beta)";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            Owner = owner;
            Bounds = Screen.FromControl(owner).WorkingArea;
            View.Canvas.Big = true;
            foreach (Control c in new Control[] { title, close, View }) { c.BackColor = Theme.Bg; Controls.Add(c); }
            close.Pressed += (s, e) => Close();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int m = Theme.S(20);
            title.Bounds = new Rectangle(m, Theme.S(12), Theme.S(300), Theme.S(36));
            close.Bounds = new Rectangle(ClientSize.Width - m - Theme.S(100), Theme.S(12), Theme.S(100), Theme.S(36));
            View.Bounds = new Rectangle(m, Theme.S(58), ClientSize.Width - 2 * m, ClientSize.Height - Theme.S(58) - Theme.S(14));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        /// <summary>Ctrl+Z / Ctrl+Y here too (the main window handles them while it's in front).</summary>
        public Action UndoKey, RedoKey;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!(ActiveControl is TextBoxBase))
            {
                if (keyData == (Keys.Control | Keys.Z) && UndoKey != null) { UndoKey(); return true; }
                if ((keyData == (Keys.Control | Keys.Y) || keyData == (Keys.Control | Keys.Shift | Keys.Z)) && RedoKey != null) { RedoKey(); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); View.Canvas.FitView(true); View.Canvas.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
