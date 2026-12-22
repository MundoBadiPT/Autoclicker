using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A labeled, colored frame drawn around some blocks (Keys: their steps). Saved per macro.</summary>
    class FlowFrame
    {
        public string Title = "";
        public int Color;
        public List<int> Keys = new List<int>();

        public static readonly string[] ColorNames = { "Accent", "Second accent", "Purple", "Blue", "Yellow", "Green", "Pink", "Red" };
        public static Color Tint(int i)
        {
            switch (((i % 8) + 8) % 8)
            {
                case 0: return Theme.Accent1;
                case 1: return Theme.Accent2;
                case 7: return Theme.Danger1;
                default: return Theme.Kinds[Math.Min(Theme.Kinds.Length - 1, (i % 8) - 2)];
            }
        }
    }

    /// <summary>
    /// Circuit tab: draws the macro's node graph (FlowGraph). Drag the background to move around, scroll to zoom,
    /// click a block to pick it (Ctrl+click or Shift+drag picks many), drag blocks to place them, drop one on a
    /// wire to move its step there, and click the + on a wire to add a step there. Arrow keys walk the wires.
    /// The View menu, zoom, Fit, Tidy and Full screen buttons sit in the bottom right corner, the mini map in
    /// the bottom left one.
    /// </summary>
    partial class FlowCanvas : SkControl, IWheelTarget, IRescale
    {
        FlowGraph graph;
        float z = 1f;               // graph units -> unscaled pixels
        float panX, panY;           // screen pixels
        bool fitted;
        int picked = FlowGraph.None, active = FlowGraph.None;
        Dictionary<int, string> chips = new Dictionary<int, string>();
        readonly HashSet<int> sel = new HashSet<int>();
        List<FlowFrame> frames = new List<FlowFrame>();
        /// <summary>Editing is off (while a run plays or you record).</summary>
        public bool ReadOnly;
        /// <summary>Shown in the full screen window (Full screen turns into Exit).</summary>
        public bool Big;
        /// <summary>The mini map in the bottom left corner (when the graph is bigger than the view).</summary>
        public bool ShowMini = true;
        /// <summary>Dragged blocks snap to the grid and line up with other blocks (hold Alt to place freely).</summary>
        public bool Snap = true;
        /// <summary>Where the find box ends (the "2 of 5" goes after it).</summary>
        public int FindRight;

        // ---- what you can do (the main window does it) ----
        public event Action<int> Picked;                        // a block was clicked (its key, or None for the background)
        public event Action<List<int>> SelectionChanged;        // the blocks picked together changed (steps)
        public event Action<Dictionary<int, PointF>> Placed;    // blocks were dragged somewhere (graph units)
        public event Action<List<int>, int> Dropped;            // steps were dropped on a wire: (steps, put them here in the list)
        public event Action<int, Point> AddOnWire;              // the + on a wire: (list place, where on screen)
        public event Action<int, Point> NodeMenu;               // right-click / Enter on a block (where on screen)
        public event Action<int, Point> CanvasMenu;             // right-click on the empty canvas: (list place of the wire under it or -1, where)
        public event Action<int, Point> FrameMenu;              // right-click on a frame's title
        public event Action<int> FrameRename;                   // double-click on a frame's title
        public event Action<List<int>> DeleteNodes;             // Delete key
        public event Action<int> Toggle;                        // a block's on / off switch
        public event Action<int> Fold;                          // a block's fold arrow
        public event Action<int> Paste;                         // Ctrl+V (list place, -1: after the picked block)
        public event Action<string> Command;                    // copy, dup, map
        public event Action<Point> ViewMenu;                    // the View button
        public event EventHandler Tidy, FullScreen;

        public FlowCanvas()
        {
            AccessibleName = "Circuit";
            scrollTimer.Tick += (s, e) => AutoScroll();
            tipTimer.Tick += (s, e) => { tipTimer.Stop(); if (hovNode != null && drag == Drag.None) { tipNode = hovNode; Invalidate(); } };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { scrollTimer.Stop(); scrollTimer.Dispose(); tipTimer.Stop(); tipTimer.Dispose(); }
            base.Dispose(disposing);
        }

        // ---------------- data ----------------

        public FlowGraph Graph { get { return graph; } }

        public void SetGraph(FlowGraph g, bool fit)
        {
            graph = g;
            hovWire = null; dropWire = null; hovNode = null; tipNode = null; hovFrame = -1;
            sel.RemoveWhere(k => g == null || g.Find(k) == null);
            if (findQ.Length > 0) FindMatches();
            MapHops();
            MapLens();
            if (fit || !fitted) FitView();
            Invalidate();
        }

        public int Pick { get { return picked; } set { if (picked != value) { picked = value; Invalidate(); } } }

        /// <summary>The steps picked together (Ctrl+click, Shift+drag).</summary>
        public List<int> Selection { get { return sel.OrderBy(k => k).ToList(); } }

        public void SetSelection(IEnumerable<int> keys)
        {
            sel.Clear();
            foreach (int k in keys) if (k >= 0 && (graph == null || graph.Find(k) != null)) sel.Add(k);
            Invalidate();
        }

        void SelChanged() { Invalidate(); if (SelectionChanged != null) SelectionChanged(Selection); }

        public List<FlowFrame> Frames { get { return frames; } set { frames = value ?? new List<FlowFrame>(); Invalidate(); } }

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

        // ---------------- which way the run went ----------------

        Dictionary<long, int> hopCounts = new Dictionary<long, int>();
        ClickEngine.FlowHop[] hopTrail = new ClickEngine.FlowHop[0];
        /// <summary>How often the run took each wire: by block, then by its wire.</summary>
        readonly Dictionary<FlowNode, int[]> wireCount = new Dictionary<FlowNode, int[]>();
        int maxCount;

        /// <summary>The run's moves: counted on the wires, and its last moves glow for a moment.</summary>
        public void SetHops(Dictionary<long, int> counts, ClickEngine.FlowHop[] trail)
        {
            hopCounts = counts ?? new Dictionary<long, int>();
            hopTrail = trail ?? new ClickEngine.FlowHop[0];
            MapHops();
            Invalidate();
        }

        public bool HasCounts { get { return maxCount > 0; } }

        void MapHops()
        {
            wireCount.Clear();
            maxCount = 0;
            if (graph == null) return;
            foreach (var kv in hopCounts)
            {
                int from = (int)(kv.Key >> 32), to = (int)(kv.Key & 0xffffffffL);
                foreach (var w in graph.PathTo(from, to))
                {
                    int[] c;
                    if (!wireCount.TryGetValue(w.Key, out c)) wireCount[w.Key] = c = new int[w.Key.Ports.Count];
                    c[w.Value] += kv.Value;
                    maxCount = Math.Max(maxCount, c[w.Value]);
                }
            }
        }

        int CountOf(FlowNode n, int port)
        {
            int[] c;
            return wireCount.TryGetValue(n, out c) && port < c.Length ? c[port] : 0;
        }

        const int TrailMs = 1500, DotMs = 420;

        /// <summary>Called by the window's clock: keeps the trail fading while it glows.</summary>
        public void Tick()
        {
            if (hopTrail.Length == 0) return;
            if (unchecked(Environment.TickCount - hopTrail[hopTrail.Length - 1].At) < TrailMs + 100) Invalidate();
        }

        /// <summary>Scrolls so a block is in view (the step running now, or one you picked).</summary>
        public void Reveal(int key)
        {
            var node = graph == null ? null : graph.Shown(key);
            if (node == null) return;
            var r = ToScreen(node.Box);
            var area = Free();
            if (area.Contains(Rectangle.Round(r)) && !MiniRect().IntersectsWith(r) && !ScreenRect().IntersectsWith(r)) return;
            panX += area.Left + area.Width / 2f - (r.Left + r.Width / 2f);
            panY += area.Top + area.Height / 2f - (r.Top + r.Height / 2f);
            Invalidate();
        }

        // ---------------- view ----------------

        float K { get { return z * Theme.Scale; } }
        PointF ToScreen(PointF p) { return new PointF(panX + p.X * K, panY + p.Y * K); }
        RectangleF ToScreen(RectangleF r) { return new RectangleF(panX + r.X * K, panY + r.Y * K, r.Width * K, r.Height * K); }
        PointF ToGraph(PointF p) { return new PointF((p.X - panX) / K, (p.Y - panY) / K); }
        bool Vert { get { return graph != null && graph.Vertical; } }

        /// <summary>The part where blocks show (the buttons strip sits at the bottom).</summary>
        Rectangle Area() { return exporting ? exportArea : new Rectangle(0, 0, Width, Math.Max(10, Height - Theme.S(BarH))); }

        /// <summary>The part of it that isn't under the tools strip or the forecast card.</summary>
        Rectangle Free()
        {
            var a = Area();
            if (exporting) return a;
            var card = CardRect();
            return Rectangle.FromLTRB(a.Left, Math.Min(a.Bottom - 10, a.Top + Theme.S(24)), card.IsEmpty || card.Left < a.Width / 2f ? a.Right : (int)card.Left, a.Bottom);
        }

        /// <summary>Everything, frames included (graph units).</summary>
        RectangleF AllBounds()
        {
            var b = graph.Bounds;
            foreach (var f in frames) { var fb = FrameBox(f); if (!fb.IsEmpty) b = RectangleF.Union(b, fb); }
            if (!map) foreach (var n in notes) b = RectangleF.Union(b, NoteBox(n));
            return b;
        }

        /// <summary>Shows the whole graph. all = false (when it opens): never smaller than you can read, so a big macro opens on its start.</summary>
        public void FitView() { FitView(false); }

        public void FitView(bool all)
        {
            if (graph == null || Width < 20 || Height < 20) return;
            fitted = true;
            var b = AllBounds();
            if (Vert) b.Height += 30; else b.Width += 64;   // room for the wire labels
            var a = Free();
            float pad = Theme.SF(26);
            float k = Math.Min((a.Width - 2 * pad) / Math.Max(1f, b.Width), (a.Height - 2 * pad) / Math.Max(1f, b.Height));
            z = Math.Max(MinZ, Math.Min(1.1f, k / Theme.Scale));
            float readable = 0.62f;
            if (!all && z < readable) { z = readable; panX = a.Left + Theme.SF(34) - b.X * K; panY = a.Top + Theme.SF(16) - b.Y * K; Invalidate(); return; }
            panX = a.Left + (a.Width - b.Width * K) / 2f - b.X * K;
            panY = a.Top + (a.Height - b.Height * K) / 2f - b.Y * K;
            Invalidate();
        }

        const float MinZ = 0.2f, MaxZ = 2.2f, BarH = 40;

        void ZoomAt(float factor, PointF at)
        {
            float nz = Math.Max(MinZ, Math.Min(MaxZ, z * factor));
            if (Math.Abs(nz - z) < 0.0001f) return;
            var g = ToGraph(at);
            z = nz;
            panX = at.X - g.X * K;
            panY = at.Y - g.Y * K;
            tipNode = null;
            Invalidate();
        }

        public void Wheel(int delta)
        {
            var at = PointToClient(Cursor.Position);
            if (!ClientRectangle.Contains(at)) at = new Point(Width / 2, Height / 2);
            if (CardRect().Contains(at)) { ScrollCard(delta); return; }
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

        static readonly string[] BarText = { "View", "−", "", "+", "Fit", "Tidy", "Full screen" };
        static readonly float[] BarW = { 66, 36, 58, 36, 52, 56, 108 };
        const int BView = 0, BOut = 1, BZoom = 2, BIn = 3, BFit = 4, BTidy = 5, BFull = 6, BProblems = 20;

        RectangleF Btn(int k)
        {
            float h = Theme.SF(BarH - 8), y = Height - Theme.SF(BarH) + Theme.SF(4);
            float x = Width;
            for (int j = BarW.Length - 1; j >= k; j--) x -= Theme.SF(BarW[j]) + (j == BView ? Theme.SF(6) : 0);
            return new RectangleF(x, y, Theme.SF(BarW[k]), h);
        }

        int problemCount;
        string ProblemText { get { return problemCount == 1 ? "1 problem" : problemCount + " problems"; } }

        /// <summary>The problems button on the left of the strip (only when some block has one).</summary>
        RectangleF ProbRect()
        {
            if (problemCount == 0) return RectangleF.Empty;
            float w = Theme.SF(34) + TextW(ProblemText, Theme.F(11.5f, true));
            return new RectangleF(Theme.SF(2), Height - Theme.SF(BarH) + Theme.SF(4), w, Theme.SF(BarH - 8));
        }

        static float TextW(string s, Font f) { return TextRenderer.MeasureText(s, f).Width; }

        int BtnAt(Point p)
        {
            for (int k = 0; k < BarW.Length; k++) if (k != BZoom && Btn(k).Contains(p) && !(map && (k == BTidy || k == BView))) return k;
            int tool = ToolAt(p);
            if (tool >= 0) return tool;
            if (ProbRect().Contains(p)) return BProblems;
            return -1;
        }

        void PressBtn(int k)
        {
            if (k >= TGhost) { PressTool(k); return; }
            var mid = new PointF(Area().Width / 2f, Area().Height / 2f);
            switch (k)
            {
                case BView: if (ViewMenu != null) { var r = Btn(BView); ViewMenu(PointToScreen(new Point((int)r.Left, (int)r.Top))); } break;
                case BOut: ZoomAt(1 / 1.25f, mid); break;
                case BIn: ZoomAt(1.25f, mid); break;
                case BFit: FitView(true); break;
                case BTidy: if (Tidy != null) Tidy(this, EventArgs.Empty); break;
                case BFull: if (FullScreen != null) FullScreen(this, EventArgs.Empty); break;
                case BProblems: NextProblem(); break;
            }
        }

        /// <summary>Picks the next block with a problem and shows it.</summary>
        void NextProblem()
        {
            if (graph == null) return;
            var list = graph.Nodes.Where(n => n.IsStep && n.Problem.Length > 0).OrderBy(n => n.Step).ToList();
            if (list.Count == 0) return;
            var next = list.FirstOrDefault(n => n.Step > picked) ?? list[0];
            PickNode(next, true);
        }

        void PickNode(FlowNode n, bool reveal)
        {
            if (n == null) return;
            if (sel.Count > 0) { sel.Clear(); SelChanged(); }
            Pick = n.Step;
            if (reveal) Reveal(n.Step);
            if (Picked != null && !map) Picked(n.Step);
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
            bool v = Vert;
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
                        w.B = v ? new PointF(a.X, a.Y + 30 * K) : new PointF(a.X + 34 * K, a.Y);
                        w.C1 = v ? new PointF(a.X, a.Y + 10 * K) : new PointF(a.X + 12 * K, a.Y);
                        w.C2 = v ? new PointF(w.B.X, w.B.Y - 10 * K) : new PointF(w.B.X - 12 * K, w.B.Y);
                    }
                    else if (v) VertWire(w, node, to);
                    else
                    {
                        var b = ToScreen(to.In);
                        w.B = b;
                        float dx = b.X - a.X;
                        if (dx >= 24 * K && Around(w, node, node.Out(k), to, false)) { }
                        else if (dx >= 24 * K)
                        {
                            float c = Math.Max(30 * K, dx * 0.45f);
                            w.C1 = new PointF(a.X + c, a.Y); w.C2 = new PointF(b.X - c, b.Y);
                        }
                        else if (b.Y > a.Y + (node.Box.Height * 0.5f + 20) * K)
                        {
                            // on to a block further down and to the left (the next line, an Action): right, down the gap
                            // between columns, left along the gap above its line, and in from the left
                            float gap = ToScreen(new PointF(0, to.Box.Top - graph.GapY * 0.75f)).Y;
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

        /// <summary>
        /// A wire forward that would run behind the blocks in between (an If's "false", a loop's "done") goes around them
        /// instead, so it never looks as if it came out of one of them. False: nothing is in the way.
        /// </summary>
        bool Around(Wire w, FlowNode node, PointF from, FlowNode to, bool vert)
        {
            var into = to.In;
            float gap = vert ? into.Y - from.Y : into.X - from.X;
            if (gap <= (vert ? graph.NodeH : graph.NodeW)) return false;
            var way = vert
                ? RectangleF.FromLTRB(Math.Min(from.X, into.X) - 2, from.Y + 1, Math.Max(from.X, into.X) + 2, into.Y - 1)
                : RectangleF.FromLTRB(from.X + 1, Math.Min(from.Y, into.Y) - 2, into.X - 1, Math.Max(from.Y, into.Y) + 2);
            float edge = float.MinValue;
            foreach (var n in graph.Nodes)
                if (n != node && n != to && n.Box.IntersectsWith(way)) edge = Math.Max(edge, vert ? n.Box.Right : n.Box.Bottom);
            if (edge == float.MinValue) return false;
            edge = Math.Max(edge, vert ? node.Box.Right : node.Box.Bottom);
            if (vert)
            {
                float x = edge + graph.GapX * 0.3f, y1 = from.Y + graph.GapY * 0.3f, y2 = into.Y - graph.GapY * 0.35f;
                w.Route = new[] { w.A, ToScreen(new PointF(from.X, y1)), ToScreen(new PointF(x, y1)), ToScreen(new PointF(x, y2)), ToScreen(new PointF(into.X, y2)), w.B };
            }
            else
            {
                float y = edge + graph.GapY * 0.3f, x1 = from.X + graph.GapX * 0.2f, x2 = into.X - graph.GapX * 0.35f;
                w.Route = new[] { w.A, ToScreen(new PointF(x1, from.Y)), ToScreen(new PointF(x1, y)), ToScreen(new PointF(x2, y)), ToScreen(new PointF(x2, into.Y)), w.B };
            }
            w.C1 = w.A; w.C2 = w.B;
            return true;
        }

        /// <summary>Top to bottom: out of a block's bottom and into the next one's top.</summary>
        void VertWire(Wire w, FlowNode node, FlowNode to)
        {
            var a = w.A;
            var b = ToScreen(to.In);
            w.B = b;
            float dy = b.Y - a.Y;
            if (dy >= 24 * K && Around(w, node, node.Out(w.Port), to, true)) { }
            else if (dy >= 24 * K)
            {
                float c = Math.Max(30 * K, dy * 0.45f);
                w.C1 = new PointF(a.X, a.Y + c); w.C2 = new PointF(b.X, b.Y - c);
            }
            else if (b.X > a.X + (node.Box.Width * 0.5f + 20) * K)
            {
                // on to the next column (the line wrapped, an Action): down, right along the gap, and in from the top
                float gap = ToScreen(new PointF(to.Box.Left - graph.GapX * 0.75f, 0)).X;
                float y1 = a.Y + 20 * K, y2 = b.Y - 22 * K;
                w.Route = new[] { a, new PointF(a.X, y1), new PointF(gap, y1), new PointF(gap, y2), new PointF(b.X, y2), b };
                w.C1 = a; w.C2 = b;
            }
            else
            {
                // back up to an earlier block (the next lap): swing out to the right of both
                float right = Math.Max(a.X, b.X) + (to.Box.Width * 0.5f + 46) * K;
                float reach = 90 * K;
                w.C1 = new PointF(right, a.Y + reach); w.C2 = new PointF(right, b.Y - reach);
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

        Wire WireAt(Point p, ICollection<FlowNode> skip = null)
        {
            Wire best = null;
            float bd = Theme.SF(9);
            foreach (var w in Wires())
            {
                if (w.Stub || w.From.Ports[w.Port].Dashed) continue;
                if (skip != null && (skip.Contains(w.From) || skip.Contains(graph.Find(w.From.Ports[w.Port].Target)))) continue;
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
            float s = Theme.SF(26);
            return new RectangleF(m.X - s / 2, m.Y - s / 2, s, s);
        }

        Color ToneColor(FlowNode from, FlowPort p)
        {
            if (p.Tone == 1) return Theme.Good;
            if (p.Tone == 2) return Theme.Danger1;
            return from.Color;
        }

        // ---------------- frames ----------------

        float FrameHead { get { return 24; } }

        /// <summary>A frame's box around its blocks, title bar included (graph units; empty when none of them shows).</summary>
        RectangleF FrameBox(FlowFrame f)
        {
            if (graph == null) return RectangleF.Empty;
            var b = RectangleF.Empty;
            foreach (int k in f.Keys)
            {
                var n = graph.Shown(k);
                if (n == null) continue;
                b = b.IsEmpty ? n.Box : RectangleF.Union(b, n.Box);
            }
            if (b.IsEmpty) return b;
            float pad = 16;
            return RectangleF.FromLTRB(b.Left - pad, b.Top - pad - FrameHead, b.Right + pad + (Vert ? 0 : 30), b.Bottom + pad + (Vert ? 18 : 0));
        }

        RectangleF FrameHeadRect(FlowFrame f)
        {
            var b = FrameBox(f);
            return b.IsEmpty ? b : new RectangleF(b.X, b.Y, b.Width, FrameHead);
        }

        int FrameAt(Point p)
        {
            for (int i = frames.Count - 1; i >= 0; i--)
            {
                var h = FrameHeadRect(frames[i]);
                if (!h.IsEmpty && ToScreen(h).Contains(p)) return i;
            }
            return -1;
        }

        // ---------------- finding blocks ----------------

        string findQ = "";
        List<int> findHits = new List<int>();
        int findAt = -1;

        public int FindCount { get { return findHits.Count; } }

        /// <summary>Lights up the blocks that match (empty: stops finding). Shows the first one.</summary>
        public void SetFind(string q)
        {
            findQ = (q ?? "").Trim();
            FindMatches();
            findAt = findHits.Count > 0 ? 0 : -1;
            if (findAt >= 0) Reveal(findHits[0]);
            Invalidate();
        }

        void FindMatches()
        {
            findHits = new List<int>();
            if (graph == null || findQ.Length == 0) return;
            Func<string, bool> has = t => !string.IsNullOrEmpty(t) && t.IndexOf(findQ, StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var n in graph.Nodes)
            {
                if (has(n.Tag) || has(n.Text) || has(n.Note) || has(n.Problem) || (n.IsStep && ("#" + (n.Step + 1)) == findQ) || (n.IsStep && (n.Step + 1).ToString() == findQ))
                    findHits.Add(n.Step);
            }
            findHits = findHits.OrderBy(k => k == FlowGraph.Start ? -10 : k == FlowGraph.End ? int.MaxValue : k).ToList();
            if (findAt >= findHits.Count) findAt = findHits.Count - 1;
        }

        /// <summary>Enter in the find box: picks the next (or previous) match.</summary>
        public void FindNext(bool back)
        {
            if (findHits.Count == 0) return;
            findAt = findAt < 0 ? 0 : (findAt + (back ? -1 : 1) + findHits.Count) % findHits.Count;
            PickNode(graph.Find(findHits[findAt]), true);
        }

        // ---------------- mouse ----------------

        enum Drag { None, Pan, Node, Box, Frame, Map, Link, Note }
        Drag drag;
        bool moved;
        Point downAt, lastMouse;
        float downPanX, downPanY;
        FlowNode dragNode;
        PointF dragOffset;
        /// <summary>The blocks being dragged, with where each one started.</summary>
        readonly Dictionary<FlowNode, PointF> dragStart = new Dictionary<FlowNode, PointF>();
        Wire hovWire, dropWire;
        int hovBtn = -1, hovFrame = -1, dragFrame = -1;
        FlowNode hovNode, tipNode;
        int downSwitch = FlowGraph.None, downFold = FlowGraph.None, hovPart;
        bool ctrlDown;
        RectangleF boxSel;
        readonly List<RectangleF> guides = new List<RectangleF>();   // line-up guides while dragging (graph units; a line is a thin box)
        readonly Timer scrollTimer = new Timer { Interval = 30 };
        readonly Timer tipTimer = new Timer { Interval = 480 };

        FlowNode NodeAt(Point p)
        {
            if (graph == null || !Area().Contains(p) || MiniRect().Contains(p) || OnPanel(p)) return null;
            for (int i = graph.Nodes.Count - 1; i >= 0; i--)
                if (ToScreen(graph.Nodes[i].Box).Contains(p)) return graph.Nodes[i];
            return null;
        }

        /// <summary>The on / off switch in a block's header (screen).</summary>
        RectangleF SwitchRect(FlowNode n)
        {
            if (!n.HasSwitch || K < 0.5f) return RectangleF.Empty;
            var r = ToScreen(n.Box);
            float hh = graph.HeadH * K, w = 26 * K, h = Math.Min(hh - 6 * K, 13 * K);
            return new RectangleF(r.Right - w - 5 * K, r.Y + (hh - h) / 2f, w, h);
        }

        /// <summary>The fold arrow in a block's header (screen).</summary>
        RectangleF FoldRect(FlowNode n)
        {
            if (!n.CanFold || K < 0.5f) return RectangleF.Empty;
            var r = ToScreen(n.Box);
            float hh = graph.HeadH * K, s = hh;
            float right = n.HasSwitch ? SwitchRect(n).Left - 3 * K : r.Right - 3 * K;
            return new RectangleF(right - s, r.Y, s, hh);
        }

        static RectangleF Grow(RectangleF r, float d) { return r.IsEmpty ? r : RectangleF.Inflate(r, d, d); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            downAt = lastMouse = e.Location;
            moved = false;
            tipNode = null; tipTimer.Stop();
            ctrlDown = (ModifierKeys & Keys.Control) != 0;
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            downSwitch = downFold = FlowGraph.None;
            if (e.Button == MouseButtons.Right)
            {
                if (map || OnPanel(e.Location)) return;
                var hit = NodeAt(e.Location);
                var at = PointToScreen(e.Location);
                if (hit != null)
                {
                    if (hit.IsStep && !sel.Contains(hit.Step)) { if (sel.Count > 0) { sel.Clear(); SelChanged(); } Pick = hit.Step; if (Picked != null) Picked(hit.Step); }
                    if (NodeMenu != null) NodeMenu(hit.Step, at);
                    return;
                }
                int fr = FrameAt(e.Location);
                if (fr >= 0) { if (FrameMenu != null) FrameMenu(fr, at); return; }
                int nt = NoteAt(e.Location);
                if (nt >= 0) { if (NoteMenu != null) NoteMenu(nt, at); return; }
                if (Area().Contains(e.Location) && !MiniRect().Contains(e.Location) && CanvasMenu != null)
                {
                    var w = WireAt(e.Location);
                    CanvasMenu(w != null ? w.From.Ports[w.Port].InsertAt : -1, at);
                }
                return;
            }
            if (e.Button == MouseButtons.Middle) { drag = Drag.Pan; downPanX = panX; downPanY = panY; return; }
            if (e.Button != MouseButtons.Left) return;
            if (BtnAt(e.Location) >= 0 || OnPanel(e.Location)) return;
            if (MiniRect().Contains(e.Location)) { drag = Drag.Map; MapJump(e.Location); return; }
            if (hovWire != null && !ReadOnly && hovWire.From.Ports[hovWire.Port].InsertAt >= 0 && PlusRect(hovWire).Contains(e.Location)) return;
            if (!shift && !ctrlDown && StartLink(e.Location)) return;
            var node = NodeAt(e.Location);
            if (node != null && !map)
            {
                if (!ReadOnly && Grow(SwitchRect(node), 4 * K).Contains(e.Location)) { downSwitch = node.Step; return; }
                if (Grow(FoldRect(node), 2 * K).Contains(e.Location)) { downFold = node.Step; return; }
                drag = Drag.Node;
                dragNode = node;
                var gp = ToGraph(e.Location);
                dragOffset = new PointF(gp.X - node.Box.X, gp.Y - node.Box.Y);
                dragStart.Clear();
                bool group = node.IsStep && sel.Contains(node.Step) && sel.Count > 1;
                if (group) foreach (int k in sel) { var n = graph.Find(k); if (n != null) dragStart[n] = n.Box.Location; }
                dragStart[node] = node.Box.Location;
                return;
            }
            int f = FrameAt(e.Location);
            if (f >= 0)
            {
                drag = Drag.Frame;
                dragFrame = f;
                dragStart.Clear();
                foreach (int k in frames[f].Keys) { var n = graph.Shown(k); if (n != null && !dragStart.ContainsKey(n)) dragStart[n] = n.Box.Location; }
                return;
            }
            int note = NoteAt(e.Location);
            if (note >= 0) { drag = Drag.Note; dragNote = note; noteFrom = Vert ? notes[note].AtV : notes[note].At; return; }
            if ((shift || ctrlDown) && !map && Area().Contains(e.Location)) { drag = Drag.Box; boxSel = RectangleF.Empty; return; }
            drag = Drag.Pan;
            downPanX = panX; downPanY = panY;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.Location;
            lastMouse = p;
            if (drag != Drag.None)
            {
                if (!moved && Math.Abs(p.X - downAt.X) + Math.Abs(p.Y - downAt.Y) > Theme.S(4)) moved = true;
                if (drag == Drag.Map) { MapJump(p); return; }
                if (!moved) return;
                DragTo(p);
                if ((drag == Drag.Node || drag == Drag.Box || drag == Drag.Frame || drag == Drag.Link) && !scrollTimer.Enabled) scrollTimer.Start();
                return;
            }
            int hb = BtnAt(p);
            int hl = CardLineAt(p);
            if (hl != hovLine) { hovLine = hl; Invalidate(); }
            FlowNode pn; int pk;
            bool port = hb < 0 && PortAt(p, out pn, out pk);
            var hn = hb >= 0 ? null : NodeAt(p);
            int hf = hb >= 0 || hn != null ? -1 : FrameAt(p);
            int ho = hb >= 0 || hn != null || hf >= 0 ? -1 : NoteAt(p);
            if (ho != hovNote) { hovNote = ho; Invalidate(); }
            var hw = hb >= 0 || hn != null || hf >= 0 || ho >= 0 || port || OnPanel(p) || !Area().Contains(p) || MiniRect().Contains(p) ? null : WireAt(p);
            if (hw == null && hovWire != null && PlusRect(hovWire).Contains(p)) hw = hovWire;   // stay on the + you're reaching for
            if (hn != hovNode)
            {
                tipNode = null;
                tipTimer.Stop();
                if (hn != null) tipTimer.Start();
            }
            if (hb != hovBtn || hn != hovNode || hf != hovFrame || !SameWire(hw, hovWire)) { hovBtn = hb; hovNode = hn; hovFrame = hf; hovWire = hw; Invalidate(); }
            else if (hn != null)
            {
                // the switch / fold arrow under the mouse lights up
                int part = Grow(SwitchRect(hn), 4 * K).Contains(p) ? 1 : Grow(FoldRect(hn), 2 * K).Contains(p) ? 2 : 0;
                if (part != hovPart) { hovPart = part; Invalidate(); }
            }
            bool plus = hovWire != null && !ReadOnly && hovWire.From.Ports[hovWire.Port].InsertAt >= 0 && PlusRect(hovWire).Contains(p);
            Cursor = hb >= 0 || plus || port || hl >= 0 || hn != null || MiniRect().Contains(p) ? Cursors.Hand : hf >= 0 || ho >= 0 ? Cursors.SizeAll : Cursors.Default;
        }

        /// <summary>Follows the mouse while dragging (also called while the view slides at the edges).</summary>
        void DragTo(Point p)
        {
            switch (drag)
            {
                case Drag.Pan:
                    panX = downPanX + p.X - downAt.X;
                    panY = downPanY + p.Y - downAt.Y;
                    Cursor = Cursors.SizeAll;
                    break;
                case Drag.Box:
                {
                    var a = ToGraph(downAt); var b = ToGraph(p);
                    // downAt is in screen pixels from when the drag began: keep its graph point while the view slides
                    if (boxAnchor == null) boxAnchor = a;
                    a = boxAnchor.Value;
                    boxSel = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
                    break;
                }
                case Drag.Link: LinkMove(p); break;
                case Drag.Note: DragNote(p); Cursor = Cursors.SizeAll; break;
                case Drag.Node:
                case Drag.Frame:
                {
                    var gp = ToGraph(p);
                    if (dragAnchor == null) dragAnchor = ToGraph(downAt);
                    float dx = gp.X - dragAnchor.Value.X, dy = gp.Y - dragAnchor.Value.Y;
                    guides.Clear();
                    var lead = drag == Drag.Node ? dragNode : dragStart.Keys.FirstOrDefault();
                    if (lead != null && Snap && (ModifierKeys & Keys.Alt) == 0)
                    {
                        var at = new PointF(dragStart[lead].X + dx, dragStart[lead].Y + dy);
                        var snapped = SnapPlace(lead, at);
                        dx += snapped.X - at.X; dy += snapped.Y - at.Y;
                    }
                    foreach (var kv in dragStart) kv.Key.Box = new RectangleF(kv.Value.X + dx, kv.Value.Y + dy, kv.Key.Box.Width, kv.Key.Box.Height);
                    if (drag == Drag.Node)
                    {
                        dropWire = !ReadOnly && dragStart.Keys.All(CanMove) && Area().Contains(p) ? WireAt(p, dragStart.Keys) : null;
                        if (dropWire != null && dropWire.From.Ports[dropWire.Port].InsertAt < 0) dropWire = null;
                    }
                    Cursor = Cursors.SizeAll;
                    break;
                }
            }
            Invalidate();
        }

        PointF? boxAnchor, dragAnchor;

        /// <summary>Snaps a dragged block: lines it up with a block near it, or else puts it on the grid.</summary>
        PointF SnapPlace(FlowNode lead, PointF at)
        {
            const float grid = 14;
            float th = 7f / K;
            float w = lead.Box.Width, h = lead.Box.Height;
            float bestX = th, bestY = th;
            float? sx = null, sy = null;
            RectangleF gx = RectangleF.Empty, gy = RectangleF.Empty;
            foreach (var n in graph.Nodes)
            {
                if (dragStart.ContainsKey(n)) continue;
                var b = n.Box;
                // left, middle, right edges
                float[] mine = { at.X, at.X + w / 2, at.X + w }, theirs = { b.Left, b.Left + b.Width / 2, b.Right };
                for (int i = 0; i < 3; i++)
                {
                    float d = Math.Abs(mine[i] - theirs[i]);
                    if (d < bestX) { bestX = d; sx = at.X + theirs[i] - mine[i]; float lx = theirs[i]; gx = RectangleF.FromLTRB(lx, Math.Min(b.Top, at.Y), lx, Math.Max(b.Bottom, at.Y + h)); }
                }
                float[] mineY = { at.Y, at.Y + h / 2, at.Y + h }, theirsY = { b.Top, b.Top + b.Height / 2, b.Bottom };
                for (int i = 0; i < 3; i++)
                {
                    float d = Math.Abs(mineY[i] - theirsY[i]);
                    if (d < bestY) { bestY = d; sy = at.Y + theirsY[i] - mineY[i]; float ly = theirsY[i]; gy = RectangleF.FromLTRB(Math.Min(b.Left, at.X), ly, Math.Max(b.Right, at.X + w), ly); }
                }
            }
            if (sx != null) guides.Add(gx);
            if (sy != null) guides.Add(gy);
            float x = sx ?? (float)Math.Round(at.X / grid) * grid;
            float y = sy ?? (float)Math.Round(at.Y / grid) * grid;
            return new PointF(x, y);
        }

        /// <summary>Dragging near an edge slides the view that way.</summary>
        void AutoScroll()
        {
            if (drag != Drag.Node && drag != Drag.Box && drag != Drag.Frame && drag != Drag.Link) { scrollTimer.Stop(); return; }
            if (!moved) return;
            var a = Area();
            float edge = Theme.SF(34), vx = 0, vy = 0, max = Theme.SF(18);
            var p = lastMouse;
            if (p.X < a.Left + edge) vx = Math.Min(max, (a.Left + edge - p.X) / edge * max);
            else if (p.X > a.Right - edge) vx = -Math.Min(max, (p.X - (a.Right - edge)) / edge * max);
            if (p.Y < a.Top + edge) vy = Math.Min(max, (a.Top + edge - p.Y) / edge * max);
            else if (p.Y > a.Bottom - edge) vy = -Math.Min(max, (p.Y - (a.Bottom - edge)) / edge * max);
            if (vx == 0 && vy == 0) return;
            panX += vx; panY += vy;
            downPanX += vx; downPanY += vy;
            DragTo(p);
        }

        static bool SameWire(Wire a, Wire b) { return a == b || (a != null && b != null && a.From == b.From && a.Port == b.Port); }

        /// <summary>Steps (and whole blocks) can be moved; Start, End and Else if (part of its If) can't.</summary>
        static bool CanMove(FlowNode n) { return n.IsStep && n.Tag != "ELSE IF"; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            var d = drag;
            drag = Drag.None;
            scrollTimer.Stop();
            boxAnchor = null; dragAnchor = null;
            guides.Clear();
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Middle) { Cursor = Cursors.Default; return; }
            if (e.Button != MouseButtons.Left) return;
            if (d == Drag.Map) return;
            if (d == Drag.Note) { dragNote = -1; Cursor = Cursors.Default; if (moved && NoteMoved != null) NoteMoved(); Invalidate(); return; }
            if (d == Drag.Link) { EndLink(e.Location); Cursor = Cursors.Default; if (moved) return; }
            if ((d == Drag.Node || d == Drag.Frame) && moved)
            {
                var wire = dropWire;
                var moving = dragStart.Keys.ToList();
                dragNode = null; dropWire = null;
                dragStart.Clear();
                if (d == Drag.Node && wire != null && Dropped != null)
                {
                    Dropped(moving.Where(n => n.IsStep).Select(n => n.Step).OrderBy(k => k).ToList(), wire.From.Ports[wire.Port].InsertAt);
                    return;
                }
                if (Placed != null) Placed(moving.Where(n => n.IsStep).ToDictionary(n => n.Step, n => n.Box.Location));
                Invalidate();
                return;
            }
            dragNode = null;
            dragStart.Clear();
            if (d == Drag.Box)
            {
                if (!moved) { Invalidate(); return; }
                if (!ctrlDown) sel.Clear();
                foreach (var n in graph.Nodes) if (n.IsStep && n.Box.IntersectsWith(boxSel)) sel.Add(n.Step);
                boxSel = RectangleF.Empty;
                SelChanged();
                return;
            }
            if (d == Drag.Pan && moved) { Cursor = Cursors.Default; return; }
            if (d == Drag.Frame) return;   // a click on a frame's title
            if (downSwitch != FlowGraph.None)
            {
                var n = NodeAt(e.Location);
                if (n != null && n.Step == downSwitch && Toggle != null) Toggle(n.Step);
                downSwitch = FlowGraph.None;
                return;
            }
            if (downFold != FlowGraph.None)
            {
                var n = NodeAt(e.Location);
                if (n != null && n.Step == downFold && Fold != null) Fold(n.Step);
                downFold = FlowGraph.None;
                return;
            }
            int b = BtnAt(e.Location);
            if (b >= 0 && b == BtnAt(downAt)) { PressBtn(b); return; }
            int cl = CardLineAt(e.Location);
            if (cl >= 0) { if (card[cl].Click != null) card[cl].Click(); else PickNode(graph.Shown(card[cl].Step), true); return; }
            if (OnPanel(e.Location)) return;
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
            if (map) { Pick = hit == null ? FlowGraph.None : hit.Step; OpenPicked(hit); return; }
            if (ctrlDown && hit != null && hit.IsStep)
            {
                // Ctrl+click: add it to (or take it out of) the blocks picked together
                if (sel.Count == 0 && picked >= 0 && picked != hit.Step) sel.Add(picked);
                if (!sel.Remove(hit.Step)) sel.Add(hit.Step);
                SelChanged();
                return;
            }
            if (sel.Count > 0) { sel.Clear(); SelChanged(); }
            int key = hit == null ? FlowGraph.None : hit.Step;
            Pick = key;
            if (Picked != null) Picked(key);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            tipTimer.Stop();
            if (hovLine >= 0) { hovLine = -1; Invalidate(); }
            if (drag == Drag.None && hovNote >= 0) { hovNote = -1; Invalidate(); }
            if (drag == Drag.None && (hovWire != null || hovBtn >= 0 || hovNode != null || tipNode != null || hovFrame >= 0)) { hovWire = null; hovBtn = -1; hovNode = null; tipNode = null; hovFrame = -1; Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || map || OnPanel(e.Location) || BtnAt(e.Location) >= 0 || !Area().Contains(e.Location) || MiniRect().Contains(e.Location)) return;
            var n = NodeAt(e.Location);
            if (n != null)
            {
                // a block with steps inside folds / opens (not on its switch)
                if (n.CanFold && Fold != null && !Grow(SwitchRect(n), 4 * K).Contains(e.Location) && !Grow(FoldRect(n), 2 * K).Contains(e.Location)) Fold(n.Step);
                return;
            }
            int f = FrameAt(e.Location);
            if (f >= 0) { if (FrameRename != null) FrameRename(f); return; }
            int note = NoteAt(e.Location);
            if (note >= 0) { if (NoteEdit != null) NoteEdit(note); return; }
            FitView(true);
        }

        // ---------------- keys ----------------

        protected override bool IsInputKey(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            return c == Keys.Delete || c == Keys.Left || c == Keys.Right || c == Keys.Up || c == Keys.Down || c == Keys.Enter || c == Keys.Space
                || c == Keys.Escape || c == Keys.Home || c == Keys.End || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            var k = e.KeyCode;
            bool ctrl = e.Modifiers == Keys.Control, none = e.Modifiers == Keys.None;
            tipNode = null;
            if (none && StudioKey(k)) { e.Handled = e.SuppressKeyPress = true; return; }
            if (map && (ctrl || k == Keys.Delete)) { e.Handled = true; return; }
            if (k == Keys.Delete && !ReadOnly)
            {
                var which = sel.Count > 0 ? Selection : picked >= 0 ? new List<int> { picked } : new List<int>();
                if (which.Count > 0 && DeleteNodes != null) DeleteNodes(which);
                e.Handled = true; return;
            }
            if (ctrl && k == Keys.A) { sel.Clear(); foreach (var n in graph.Nodes) if (n.IsStep) sel.Add(n.Step); SelChanged(); e.Handled = true; return; }
            if (ctrl && k == Keys.C) { if (Command != null) Command("copy"); e.Handled = true; return; }
            if (ctrl && k == Keys.D && !ReadOnly) { if (Command != null) Command("dup"); e.Handled = true; return; }
            if (ctrl && k == Keys.V && !ReadOnly)
            {
                // on the wire under the mouse, or after the picked block
                var at = PointToClient(Cursor.Position);
                var w = ClientRectangle.Contains(at) && NodeAt(at) == null ? WireAt(at) : null;
                if (Paste != null) Paste(w != null ? w.From.Ports[w.Port].InsertAt : -1);
                e.Handled = true; return;
            }
            if (k == Keys.Escape && none) { if (sel.Count > 0) { sel.Clear(); SelChanged(); } else if (picked != FlowGraph.None) { Pick = FlowGraph.None; if (Picked != null) Picked(FlowGraph.None); } e.Handled = true; return; }
            if (k == Keys.F && none) { FitView(true); e.Handled = true; return; }
            if (k == Keys.M && none) { if (Command != null) Command("map"); e.Handled = true; return; }
            if (k == Keys.Home && none) { PickNode(graph == null ? null : graph.Find(FlowGraph.Start), true); e.Handled = true; return; }
            if (k == Keys.End && none) { PickNode(graph == null ? null : graph.Find(FlowGraph.End), true); e.Handled = true; return; }
            if ((k == Keys.Add || k == Keys.Oemplus) && none) { PressBtn(BIn); e.Handled = true; return; }
            if ((k == Keys.Subtract || k == Keys.OemMinus) && none) { PressBtn(BOut); e.Handled = true; return; }
            if (graph != null && none && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down)) { Walk(k); e.Handled = true; return; }
            var cur = graph == null ? null : graph.Find(picked);
            if (k == Keys.Enter && none && cur != null)
            {
                var r = ToScreen(cur.Box);
                if (NodeMenu != null) NodeMenu(cur.Step, PointToScreen(new Point((int)r.Left, (int)r.Bottom)));
                e.Handled = true; return;
            }
            if (k == Keys.Space && none && cur != null && cur.HasSwitch && !ReadOnly) { if (Toggle != null) Toggle(cur.Step); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        /// <summary>
        /// Arrow keys: Right follows the block's first wire (forward along the run), Left goes back to the block that
        /// leads here, Up and Down step to the block above / below (between the true and false paths).
        /// </summary>
        void Walk(Keys k)
        {
            var cur = graph.Find(picked);
            if (cur == null) { PickNode(graph.Find(FlowGraph.Start), true); return; }
            bool v = graph.Vertical;
            Keys fwd = v ? Keys.Down : Keys.Right, back = v ? Keys.Up : Keys.Left;
            FlowNode next = null;
            if (k == fwd)
            {
                foreach (var p in cur.Ports) { if (p.Dashed) continue; next = graph.Find(p.Target); if (next != null) break; }
            }
            else if (k == back)
            {
                // the block whose wire comes here: the one just before it in the list first
                next = graph.Nodes.Where(n => n != cur && n.Ports.Any(p => !p.Dashed && p.Target == cur.Step))
                                  .OrderBy(n => n.IsStep && cur.IsStep && n.Step < cur.Step ? cur.Step - n.Step : 100000 + Math.Abs(n.Step - cur.Step))
                                  .FirstOrDefault();
            }
            else
            {
                // the nearest block the other way across (the next path)
                int dir = k == Keys.Down || k == Keys.Right ? 1 : -1;
                var c = new PointF(cur.Box.X + cur.Box.Width / 2, cur.Box.Y + cur.Box.Height / 2);
                float best = float.MaxValue;
                foreach (var n in graph.Nodes)
                {
                    if (n == cur) continue;
                    var m = new PointF(n.Box.X + n.Box.Width / 2, n.Box.Y + n.Box.Height / 2);
                    float across = v ? m.X - c.X : m.Y - c.Y, along = v ? m.Y - c.Y : m.X - c.X;
                    if (across * dir <= 4) continue;
                    float score = Math.Abs(across) + Math.Abs(along) * 2.5f;
                    if (score < best) { best = score; next = n; }
                }
            }
            if (next != null) PickNode(next, true);
        }

        protected override void OnKeyActivate() { }
        public override bool Clickable { get { return true; } }

        // ---------------- the mini map ----------------

        RectangleF MiniRect()
        {
            if (!ShowMini || graph == null || exporting || (card != null && !Big)) return RectangleF.Empty;   // no room for both in the small window
            var a = Area();
            float w = Theme.SF(Big ? 240 : 168), h = Theme.SF(Big ? 150 : 104);
            if (a.Width < w * 2.2f || a.Height < h * 2.3f) return RectangleF.Empty;   // too small to be of use
            // only when the graph doesn't fit the view
            var b = ToScreen(AllBounds());
            if (a.Contains(Rectangle.Round(b))) return RectangleF.Empty;
            return new RectangleF(a.Left + Theme.SF(10), a.Bottom - h - Theme.SF(10), w, h);
        }

        /// <summary>The mini map's scale and corner: graph units -> map pixels.</summary>
        void MiniScale(RectangleF m, out float s, out float ox, out float oy)
        {
            var b = AllBounds();
            float pad = Theme.SF(8), top = Theme.SF(16);   // the MAP label sits above the drawing
            s = Math.Min((m.Width - 2 * pad) / Math.Max(1f, b.Width), (m.Height - top - pad) / Math.Max(1f, b.Height));
            ox = m.Left + (m.Width - b.Width * s) / 2f - b.X * s;
            oy = m.Top + top + (m.Height - top - pad - b.Height * s) / 2f - b.Y * s;
        }

        /// <summary>A click (or drag) on the mini map: that spot goes to the middle of the view.</summary>
        void MapJump(Point p)
        {
            var m = MiniRect();
            if (m.IsEmpty) return;
            float s, ox, oy;
            MiniScale(m, out s, out ox, out oy);
            float gx = (p.X - ox) / s, gy = (p.Y - oy) / s;
            var a = Area();
            panX = a.Left + a.Width / 2f - gx * K;
            panY = a.Top + a.Height / 2f - gy * K;
            Invalidate();
        }

        void DrawMini(Graphics g)
        {
            var m = MiniRect();
            if (m.IsEmpty) return;
            using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.94f))) g.FillRectangle(b, m);
            using (var pen = new Pen(Theme.Fade(Theme.Text, 0.25f), 1f)) g.DrawRectangle(pen, m.X, m.Y, m.Width, m.Height);
            float s, ox, oy;
            MiniScale(m, out s, out ox, out oy);
            var clip = g.Clip;
            g.SetClip(m);
            foreach (var f in frames)
            {
                var fb = FrameBox(f);
                if (fb.IsEmpty) continue;
                using (var b = new SolidBrush(Theme.Fade(FlowFrame.Tint(f.Color), 0.22f))) g.FillRectangle(b, ox + fb.X * s, oy + fb.Y * s, fb.Width * s, fb.Height * s);
            }
            foreach (var n in graph.Nodes)
            {
                var r = new RectangleF(ox + n.Box.X * s, oy + n.Box.Y * s, Math.Max(2f, n.Box.Width * s), Math.Max(2f, n.Box.Height * s));
                Color c = n.Step == active ? Theme.Accent2 : n.Step == picked || sel.Contains(n.Step) ? Theme.Accent1 : n.Problem.Length > 0 ? Theme.Danger1 : n.Color;
                using (var b = new SolidBrush(Theme.Fade(c, n.Off ? 0.35f : 0.85f))) g.FillRectangle(b, r);
            }
            // the part you see now
            var a = Area();
            var tl = ToGraph(new PointF(a.Left, a.Top)); var br = ToGraph(new PointF(a.Right, a.Bottom));
            var vr = RectangleF.FromLTRB(ox + tl.X * s, oy + tl.Y * s, ox + br.X * s, oy + br.Y * s);
            using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.12f))) g.FillRectangle(b, vr);
            using (var pen = new Pen(Theme.Accent1, Math.Max(1.2f, Theme.SF(1.5f)))) g.DrawRectangle(pen, vr.X, vr.Y, vr.Width, vr.Height);
            g.Clip = clip;
            Theme.DrawText(g, "MAP · M hides", Theme.F(9.5f, true), Theme.Muted, new RectangleF(m.X + Theme.SF(6), m.Y + Theme.SF(2), m.Width, Theme.SF(14)), StringAlignment.Near, StringAlignment.Near);
        }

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

        bool exporting;
        Rectangle exportArea;

        protected override void Draw(Graphics g)
        {
            bool glass = Backdrop.Active(this);
            var area = Area();
            problemCount = graph == null ? 0 : graph.Nodes.Count(n => n.IsStep && n.Problem.Length > 0);
            Scene(g, area, glass);
            var clip = g.Clip;
            g.SetClip(new Rectangle(1, 1, area.Width - 2, area.Height - 2));
            if (graph != null)
            {
                var pw = dropWire ?? hovWire;
                if (pw != null && !ReadOnly && pw.From.Ports[pw.Port].InsertAt >= 0 && drag != Drag.Pan && drag != Drag.Box) DrawPlus(g, pw, dropWire != null);
                if (drag == Drag.Box && !boxSel.IsEmpty)
                {
                    var r = ToScreen(boxSel);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.12f))) g.FillRectangle(b, r);
                    using (var pen = new Pen(Theme.Accent1, Theme.SF(1.5f)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
                foreach (var gl in guides)
                {
                    var r = ToScreen(gl);
                    using (var pen = new Pen(Theme.Accent2, Theme.SF(1.2f)) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, r.Left, r.Top, r.Right, r.Bottom);
                }
                DrawLink(g);
                DrawMini(g);
                DrawScreen(g);
                DrawLegend(g);
                if (tipNode != null && drag == Drag.None) DrawTip(g, tipNode);
            }
            if (findQ.Length > 0 && FindRight > 0)
            {
                string t = findHits.Count == 0 ? "no match" : (findAt + 1) + " of " + findHits.Count + "   Enter: next";
                Theme.DrawText(g, t, Theme.F(11f, true), findHits.Count == 0 ? Theme.Danger1 : Theme.Text, new RectangleF(FindRight + Theme.SF(8), Theme.SF(8), Theme.SF(200), Theme.SF(26)), StringAlignment.Near);
            }
            if (graph != null) { DrawTools(g, glass); DrawCard(g); DrawTyping(g); }
            g.Clip = clip;

            DrawBar(g, glass);
        }

        /// <summary>The graph itself: the sheet, frames, wires, blocks and wire labels (also used for Save as picture).</summary>
        void Scene(Graphics g, Rectangle area, bool glass)
        {
            // the canvas: a darker sheet with a dot grid
            using (var b = new SolidBrush(exporting ? Theme.Mix(Theme.Bg, Theme.Track, 0.5f) : glass ? Color.FromArgb(Theme.Light ? 26 : 64, 0, 0, 0) : Theme.Track)) g.FillRectangle(b, area);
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
            if (!exporting) using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, area.Width - 1, area.Height - 1);

            var clip = g.Clip;
            if (!exporting) g.SetClip(new Rectangle(1, 1, area.Width - 2, area.Height - 2));
            if (graph != null)
            {
                for (int i = 0; i < frames.Count; i++) DrawFrame(g, frames[i], i);
                if (!map) for (int i = 0; i < notes.Count; i++) DrawNote(g, notes[i], i);
                var wires = Wires().ToList();
                foreach (var w in wires) DrawWire(g, w);
                if (!exporting || exportTrail) DrawTrail(g, wires);
                foreach (var node in graph.Nodes) DrawNode(g, node);
                foreach (var w in wires) DrawPortLabel(g, w);
            }
            g.Clip = clip;
        }

        void DrawFrame(Graphics g, FlowFrame f, int i)
        {
            var fb = FrameBox(f);
            if (fb.IsEmpty) return;
            var r = ToScreen(fb);
            var c = FlowFrame.Tint(f.Color);
            bool hot = i == hovFrame || (drag == Drag.Frame && i == dragFrame);
            using (var b = new SolidBrush(Theme.Fade(c, hot ? 0.16f : 0.1f))) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.Fade(c, hot ? 0.9f : 0.55f), Math.Max(1f, Theme.SF(1.5f)))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            var h = new RectangleF(r.X, r.Y, r.Width, FrameHead * K);
            using (var b = new SolidBrush(Theme.Fade(c, 0.85f))) g.FillRectangle(b, h);
            if (K >= 0.3f)
            {
                string t = (f.Title.Length > 0 ? f.Title : "Frame") + "   ·   " + f.Keys.Count + (f.Keys.Count == 1 ? " block" : " blocks");
                Theme.DrawText(g, t, Fz(11f, K, true), Ink(c), new RectangleF(h.X + 8 * K, h.Y, h.Width - 12 * K, h.Height), StringAlignment.Near);
            }
        }

        void DrawWire(Graphics g, Wire w)
        {
            var p = w.From.Ports[w.Port];
            var c = ToneColor(w.From, p);
            bool lit = SameWire(w, hovWire) || SameWire(w, dropWire) || (picked != FlowGraph.None && (w.From.Step == picked || p.Target == picked));
            float alpha = w.From.Off ? 0.35f : lit ? 1f : 0.75f;
            if (findQ.Length > 0 && !lit) alpha *= 0.4f;
            int cnt = CountOf(w.From, w.Port);
            float extra = maxCount > 0 && cnt > 0 ? 2.2f * cnt / maxCount : 0;   // the paths the run takes most are thicker
            using (var pen = new Pen(Theme.Fade(c, alpha), Math.Max(1.2f, ((lit ? 3f : 2f) + extra) * Math.Min(1.4f, K))))
            {
                if (p.Dashed) pen.DashStyle = DashStyle.Dot;
                pen.StartCap = LineCap.Round;
                if (w.Route != null) using (var path = RoundRoute(w.Route, 12 * K)) g.DrawPath(pen, path);
                else g.DrawBezier(pen, w.A, w.C1, w.C2, w.B);
            }
            bool v = Vert;
            if (w.Stub)
            {
                if (!string.IsNullOrEmpty(p.Label)) return;   // its label already says where it goes
                string t = p.Target == FlowGraph.Stop ? "stops" : p.Target == FlowGraph.Return ? "back" : "";
                if (t.Length > 0)
                {
                    var tr = v ? new RectangleF(w.B.X - 30 * K, w.B.Y + 2 * K, 60 * K, 16 * K) : new RectangleF(w.B.X + 4 * K, w.B.Y - 9 * K, 60 * K, 18 * K);
                    Theme.DrawText(g, t, Fz(10f, K, true), Theme.Fade(c, 0.9f), tr, v ? StringAlignment.Center : StringAlignment.Near);
                }
                return;
            }
            // an arrow head into the block
            float s = Math.Max(4f, 6f * K);
            using (var b = new SolidBrush(Theme.Fade(c, alpha)))
            {
                if (v) g.FillPolygon(b, new[] { new PointF(w.B.X, w.B.Y), new PointF(w.B.X - s, w.B.Y - s * 1.4f), new PointF(w.B.X + s, w.B.Y - s * 1.4f) });
                else g.FillPolygon(b, new[] { new PointF(w.B.X, w.B.Y), new PointF(w.B.X - s * 1.4f, w.B.Y - s), new PointF(w.B.X - s * 1.4f, w.B.Y + s) });
            }
        }

        /// <summary>The wires the run just took glow and fade; a dot runs along the newest one.</summary>
        void DrawTrail(Graphics g, List<Wire> wires)
        {
            if (hopTrail.Length == 0) return;
            int now = Environment.TickCount;
            for (int i = 0; i < hopTrail.Length; i++)
            {
                var h = hopTrail[i];
                int age = unchecked(now - h.At);
                if (age < 0 || age > TrailMs) continue;
                float a = 1f - age / (float)TrailMs;
                var way = graph.PathTo(h.From, h.To);
                float dot = age / (float)DotMs * way.Count;   // the dot takes them one after the other
                for (int leg = 0; leg < way.Count; leg++)
                {
                    var kv = way[leg];
                    var w = wires.FirstOrDefault(x => x.From == kv.Key && x.Port == kv.Value);
                    if (w == null) continue;
                    using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.75f * a), Math.Max(3f, 7f * Math.Min(1.4f, K))))
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        if (w.Route != null) using (var path = RoundRoute(w.Route, 12 * K)) g.DrawPath(pen, path);
                        else g.DrawBezier(pen, w.A, w.C1, w.C2, w.B);
                    }
                    if (i == hopTrail.Length - 1 && (int)dot == leg)
                    {
                        var q = Bez(w, dot - leg);
                        float d = Math.Max(6f, 11f * K);
                        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, q.X - d / 2, q.Y - d / 2, d, d);
                        using (var pen = new Pen(Theme.Accent2, Math.Max(1.5f, 2.5f * K))) g.DrawEllipse(pen, q.X - d / 2, q.Y - d / 2, d, d);
                    }
                }
            }
        }

        void DrawPortLabel(Graphics g, Wire w)
        {
            var p = w.From.Ports[w.Port];
            int cnt = CountOf(w.From, w.Port);
            string label = p.Label ?? "";
            if (cnt > 0) label = label.Length > 0 ? label + "  ·  " + cnt + "×" : cnt + "×";
            if (string.IsNullOrEmpty(label) || K < 0.42f) return;
            var c = ToneColor(w.From, p);
            var f = Fz(10f, K, true);
            RectangleF r;
            if (Vert)
            {
                float pw = w.From.Box.Width / Math.Max(1, w.From.Ports.Count) * K;
                r = new RectangleF(w.A.X + 5 * K, w.A.Y + 2 * K, Math.Max(40 * K, pw - 6 * K), 15 * K);
            }
            else
            {
                r = new RectangleF(w.A.X + 6 * K, w.A.Y - 17 * K, graph.GapX * K + 40 * K, 15 * K);
                // it has the gap between two blocks: a long one gets shorter, then smaller, before it runs into the next block
                float room = (graph.GapX - 8) * K, wide = g.MeasureString(label, f).Width;
                if (wide > room)
                {
                    if (label.StartsWith("option ", StringComparison.Ordinal)) label = label.Substring(7);
                    label = label.Replace("  ·  ", " · ");
                    wide = g.MeasureString(label, f).Width;
                    if (wide > room) f = Fz(10f * Math.Max(0.78f, room / wide), K, true);
                }
            }
            float alpha = w.From.Off ? 0.5f : 1f;
            if (findQ.Length > 0) alpha *= 0.5f;
            if (cnt > 0)
            {
                // a chip behind the label, so the count reads over the wires
                float tw = Math.Min(r.Width, g.MeasureString(label, f).Width + 4 * K);
                using (var b = new SolidBrush(Theme.Fade(Theme.Bg, 0.7f))) g.FillRectangle(b, r.X - 2 * K, r.Y, tw, r.Height);
            }
            Theme.DrawText(g, label, f, Theme.Fade(Theme.Mix(c, Theme.Text, 0.35f), alpha), r, StringAlignment.Near);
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
            bool glass = !exporting && Backdrop.Active(this);
            bool dim = findQ.Length > 0 && !findHits.Contains(node.Step);
            float a = node.Off ? 0.45f : 1f;
            if (dim) a *= 0.35f;
            bool isPicked = node.Step == picked, isActive = node.Step == active, hot = node == hovNode && drag == Drag.None && !exporting;
            bool isSel = node.IsStep && sel.Contains(node.Step);
            bool isHit = findQ.Length > 0 && !dim;
            bool isFound = isHit && findAt >= 0 && findAt < findHits.Count && findHits[findAt] == node.Step;
            bool problem = node.Problem.Length > 0;
            Color main;                            // its kind's color, or what the lens says
            string under = LensOf(node, out main);
            FlowMark mark;
            bool marked = Marks.TryGetValue(node.Step, out mark) && node.IsStep && !map && !exporting;
            if (marked) under = mark.Words;

            if (isActive)
            {
                var gr = RectangleF.Inflate(r, 5 * K, 5 * K);
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.25f))) g.FillRectangle(b, gr);
            }
            if (node.Folded)
            {
                // a folded block looks like a little stack of blocks
                for (int k = 2; k >= 1; k--)
                {
                    var sr = new RectangleF(r.X + 5 * K * k, r.Y + 5 * K * k, r.Width, r.Height);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Mix(Theme.Card, main, 0.18f), 0.85f * a))) g.FillRectangle(b, sr);
                    using (var pen = new Pen(Theme.Fade(main, 0.5f * a), 1f)) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
                }
            }
            using (var b = new SolidBrush(glass ? Theme.Fade(Theme.Card, 0.88f * a + 0.05f) : Theme.Mix(Theme.Track, Theme.Card, a)))
                g.FillRectangle(b, r);
            if (hot || isSel) using (var b = new SolidBrush(isSel ? Theme.Fade(Theme.Accent1, 0.16f) : Color.FromArgb(Theme.Light ? 14 : 18, 255, 255, 255))) g.FillRectangle(b, r);
            float hh = graph.HeadH * K;
            var head = new RectangleF(r.X, r.Y, r.Width, hh);
            using (var b = new SolidBrush(Theme.Fade(main, 0.92f * a))) g.FillRectangle(b, head);
            Color border = isActive ? Theme.Accent2 : isPicked || isSel ? Theme.Accent1 : node == dragNode ? Theme.Accent2 : isFound ? Theme.Accent2 : isHit ? Theme.Fade(Theme.Accent2, 0.7f)
                         : problem ? Theme.Danger1 : glass ? Theme.Line : Theme.CardBorder;
            bool thick = isActive || isPicked || isSel || isFound || problem;
            using (var pen = new Pen(border, thick ? Math.Max(2f, (isFound ? 3f : 2.2f) * K) : 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);

            if (K >= 0.34f)
            {
                var ink = Ink(main);
                // header: icon, tag (and note), number, fold arrow, switch
                float x = r.X + 5 * K;
                if (!string.IsNullOrEmpty(node.Icon) && K >= 0.45f)
                {
                    float isz = Math.Min(hh - 6 * K, 13 * K);
                    Glyphs.Draw(g, node.Icon, x + isz / 2f + 1 * K, r.Y + hh / 2f, isz, Theme.Fade(ink, 0.9f * a));
                    x += isz + 5 * K;
                }
                float right = r.Right - 5 * K;
                var sw = SwitchRect(node);
                if (!sw.IsEmpty) { DrawSwitch(g, sw, !node.Off, a, node == hovNode && Grow(sw, 4 * K).Contains(lastMouse)); right = sw.Left - 3 * K; }
                var fr = FoldRect(node);
                if (!fr.IsEmpty)
                {
                    bool fh = node == hovNode && Grow(fr, 2 * K).Contains(lastMouse);
                    if (fh) using (var b = new SolidBrush(Color.FromArgb(50, ink))) g.FillRectangle(b, fr);
                    Glyphs.Draw(g, node.Folded ? "right" : "chevdown", fr.X + fr.Width / 2f, fr.Y + fr.Height / 2f, fr.Height * 0.55f, Theme.Fade(ink, a));
                    right = fr.Left - 2 * K;
                }
                string num = node.IsStep ? "#" + (node.Step + 1) : "";
                if (node.Off) num = "OFF " + num;
                var nf = Fz(graph.Compact ? 9.5f : 10f, K, true);
                float nw = num.Length > 0 ? g.MeasureString(num, nf).Width : 0;
                var tf = Fz(graph.Compact ? 10f : 10.5f, K, true);
                // no room for both: the block's name wins (the number shows when you hover it)
                if (num.Length > 0 && x + g.MeasureString(node.Tag, tf).Width > right - nw - 6 * K) { num = node.Off ? "OFF" : ""; nw = num.Length > 0 ? g.MeasureString(num, nf).Width : 0; if (x + g.MeasureString(node.Tag, tf).Width > right - nw - 6 * K) { num = ""; nw = 0; } }
                if (num.Length > 0) { right -= 3 * K; Theme.DrawText(g, num, nf, Theme.Fade(ink, 0.8f * a), new RectangleF(right - nw, r.Y, nw + 2, hh), StringAlignment.Far); }
                string tag = node.Tag + (node.Note.Length > 0 ? "  ·  " + node.Note : "");
                Theme.DrawText(g, tag, tf, Theme.Fade(ink, a), new RectangleF(x, r.Y, Math.Max(4, right - nw - 3 * K - x), hh), StringAlignment.Near);
                if (K >= 0.45f)
                {
                    float bodyH = r.Height - hh;
                    if (!graph.Vertical) bodyH = Math.Min(bodyH, (graph.NodeH - graph.HeadH) * K);
                    var body = new RectangleF(r.X + 8 * K, r.Y + hh + 2 * K, r.Width - (PicW(node) > 0 ? PicW(node) + 20 : 16) * K, bodyH - 4 * K);
                    string text = node.Text;
                    if (node.Folded) text = (text.Length > 0 ? text + "\n" : "") + "▸ " + node.Inside + (node.Inside == 1 ? " step" : " steps") + " inside";
                    bool wrap = !graph.Compact || node.Folded;
                    Theme.DrawText(g, text, Fz(graph.Compact ? 10.5f : 11.5f, K), Theme.Fade(Theme.Text, a), body, StringAlignment.Near, StringAlignment.Center, wrap);
                    DrawPic(g, node, r, a);
                }
            }
            // ports: in on the left (top), outs on the right (bottom)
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
            string guess;
            if (marked)
            {
                using (var pen = new Pen(mark.Color, Math.Max(2f, 3f * K))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                DrawUnder(g, node, r, under, mark.Color, dim ? a : 1f);
            }
            else if (under != null) DrawUnder(g, node, r, under, main, dim ? a : 1f);
            else if (node.IsStep && !map && !exporting && Guesses.TryGetValue(node.Step, out guess)) DrawUnder(g, node, r, guess, Theme.Faint, a);
            DrawPause(g, node, r);
            // a problem: a red badge on the corner
            if (problem && K >= 0.3f)
            {
                float s = Math.Max(12f, 17 * K);
                var pr = new RectangleF(r.X - s * 0.4f, r.Y - s * 0.55f, s, s);
                using (var b = new SolidBrush(Theme.Danger1)) g.FillRectangle(b, pr);
                Theme.DrawText(g, "!", Fz(12f, Math.Max(K, 0.7f), true), Color.White, pr);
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

        /// <summary>The on / off switch (switches keep their pill and round knob).</summary>
        static void DrawSwitch(Graphics g, RectangleF r, bool on, float a, bool hot)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = new GraphicsPath())
            {
                path.AddArc(r.X, r.Y, r.Height, r.Height, 90, 180);
                path.AddArc(r.Right - r.Height, r.Y, r.Height, r.Height, 270, 180);
                path.CloseFigure();
                if (on) using (var b = Theme.Grad(r, false, a)) g.FillPath(b, path);
                else using (var b = new SolidBrush(Theme.Fade(hot ? Theme.Mix(Theme.SwitchOff, Color.White, 0.12f) : Theme.SwitchOff, Math.Max(0.6f, a)))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(hot ? 160 : 70, 255, 255, 255), 1f)) g.DrawPath(pen, path);
                float m = Math.Max(1.5f, r.Height * 0.16f), d = r.Height - 2 * m;
                float x = on ? r.Right - m - d : r.X + m;
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x, r.Y + m, d, d);
            }
            g.SmoothingMode = old;
        }

        /// <summary>Resting the mouse on a block: everything about it, in a card next to it.</summary>
        void DrawTip(Graphics g, FlowNode n)
        {
            var lines = new List<KeyValuePair<string, Color>>();
            Action<string, Color> add = (t, c) => lines.Add(new KeyValuePair<string, Color>(t, c));
            string title = map ? n.Tag + "   ·   macro " + (n.Step + 1) : n.Tag + (n.IsStep ? "   ·   step " + (n.Step + 1) : "") + (n.Off ? "   ·   OFF" : "");
            if (n.Text.Length > 0) add(n.Text, Theme.Text);
            if (n.Note.Length > 0) add("Note: " + n.Note, Theme.Muted);
            if (n.Folded) add("Folded: " + n.Inside + (n.Inside == 1 ? " step" : " steps") + " inside. Double-click to open it.", Theme.Muted);
            if (n.Problem.Length > 0) add("Problem: " + n.Problem, Theme.Danger1);
            for (int k = 0; k < n.Ports.Count; k++)
            {
                var p = n.Ports[k];
                string to = p.Target == FlowGraph.End ? "End (the round is done)" : p.Target == FlowGraph.Return ? "back to where it was called" : p.Target == FlowGraph.Stop ? "stops the macro"
                          : p.Target == FlowGraph.Start ? "back to Start" : graph.Find(p.Target) != null ? "#" + (p.Target + 1) + " " + graph.Find(p.Target).Tag : "-";
                int cnt = CountOf(n, k);
                add("→ " + (p.Label.Length > 0 ? p.Label + ": " : "") + to + (cnt > 0 ? "   (" + cnt + "×)" : ""), Theme.Mix(ToneColor(n, p), Theme.Text, 0.4f));
            }
            string chip;
            if (n.IsStep && chips.TryGetValue(n.Step, out chip) && !string.IsNullOrEmpty(chip)) add("Now: " + chip, Theme.Accent2);
            Color lc;
            string lw = LensOf(n, out lc);
            if (lw != null) add(LensNames[(int)lens] + ": " + lw, Theme.Text);
            if (map) add("Click to open it", Theme.Faint);
            else if (n.IsStep) add(ReadOnly ? "Playing: editing waits until it stops" : "Click: edit below  ·  Right-click: more" + (n.HasSwitch ? "  ·  Space: on/off" : ""), Theme.Faint);

            var tf = Theme.F(11.5f, true);
            var bf = Theme.F(11f);
            float w = Theme.SF(270), pad = Theme.SF(10);
            float h = pad + Theme.SF(20);
            var sizes = new List<float>();
            foreach (var l in lines)
            {
                float lh = g.MeasureString(l.Key, bf, (int)(w - 2 * pad)).Height + Theme.SF(2);
                sizes.Add(lh);
                h += lh;
            }
            h += pad;
            var a = Area();
            var r = ToScreen(n.Box);
            float x = r.Right + Theme.SF(12), y = r.Top;
            if (x + w > a.Right - 4) x = r.Left - w - Theme.SF(12);
            if (x < a.Left + 4) { x = Math.Max(a.Left + 4, Math.Min(a.Right - w - 4, r.Left)); y = r.Bottom + Theme.SF(10); }
            if (y + h > a.Bottom - 4) y = Math.Max(a.Top + 4, a.Bottom - h - 4);
            var box = new RectangleF(x, y, w, h);
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, box.X + 3, box.Y + 4, box.Width, box.Height);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, box);
            using (var b = new SolidBrush(n.Color)) g.FillRectangle(b, box.X, box.Y, Theme.SF(4), box.Height);
            using (var pen = new Pen(Theme.Fade(n.Color, 0.8f), 1f)) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
            Theme.DrawText(g, title, tf, Theme.Text, new RectangleF(x + pad, y + pad, w - 2 * pad, Theme.SF(18)), StringAlignment.Near);
            float yy = y + pad + Theme.SF(20);
            for (int i = 0; i < lines.Count; i++)
            {
                Theme.DrawText(g, lines[i].Key, bf, lines[i].Value, new RectangleF(x + pad, yy, w - 2 * pad, sizes[i]), StringAlignment.Near, StringAlignment.Near, true);
                yy += sizes[i];
            }
        }

        void DrawBar(Graphics g, bool glass)
        {
            // the problems button (or a hint) on the left, buttons on the right (near the corner, where the mouse goes)
            float x0 = Btn(0).Left;
            var pr = ProbRect();
            if (!pr.IsEmpty)
            {
                bool hot = hovBtn == BProblems;
                using (var b = new SolidBrush(Theme.Fade(Theme.Danger1, hot ? 0.3f : 0.18f))) g.FillRectangle(b, pr);
                using (var pen = new Pen(Theme.Fade(Theme.Danger1, hot ? 0.9f : 0.6f), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);
                Glyphs.Draw(g, "warn", pr.X + Theme.SF(15), pr.Y + pr.Height / 2f, Theme.SF(14), Theme.Danger1);
                Theme.DrawText(g, ProblemText, Theme.F(11.5f, true), Theme.Text, new RectangleF(pr.X + Theme.SF(28), pr.Y, pr.Width - Theme.SF(28), pr.Height), StringAlignment.Near);
            }
            float hx = pr.IsEmpty ? Theme.SF(2) : pr.Right + Theme.SF(10);
            var hint = new RectangleF(hx, Height - Theme.SF(BarH), Math.Max(0, x0 - Theme.SF(8) - hx), Theme.SF(BarH));
            string h = map ? "All your macros. A wire means one runs the other. Click one to open it." : ReadOnly ? "Playing: the lit block is the step running now"
                     : sel.Count > 1 ? sel.Count + " blocks picked. Drag one to move them all, right-click for more."
                     : "Drag a block onto a wire to move it there. Scroll to zoom. Hover a block for details.";
            if (hint.Width < TextW(h, Theme.F(11f))) h = map ? "Click a macro to open it" : ReadOnly ? "Playing" : sel.Count > 1 ? sel.Count + " picked" : "Scroll to zoom";
            if (hint.Width >= Theme.SF(60)) Theme.DrawText(g, h, Theme.F(11f), Theme.Muted, hint, StringAlignment.Near);
            for (int k = 0; k < BarW.Length; k++)
            {
                if (map && (k == BTidy || k == BView)) continue;
                var r = Btn(k);
                if (k == BZoom)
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
                string t = k == BFull && Big ? "Exit full screen" : BarText[k];
                if (k == BView)
                {
                    Theme.DrawText(g, t, Theme.F(11.5f, true), Theme.Text, new RectangleF(r.X + Theme.SF(8), r.Y, r.Width - Theme.SF(24), r.Height), StringAlignment.Near);
                    Glyphs.Draw(g, "chevdown", r.Right - Theme.SF(13), r.Y + r.Height / 2f, Theme.SF(11), Theme.Muted);
                    continue;
                }
                Theme.DrawText(g, t, Theme.F(k == BOut || k == BIn ? 15f : 11.5f, true), Theme.Text, r);
            }
        }

        // ---------------- save as picture ----------------

        /// <summary>The whole graph as a picture (wires, blocks, frames and counts; no buttons or map).</summary>
        public Bitmap Picture(float scale = 1.5f)
        {
            if (graph == null) return null;
            var b = AllBounds();
            if (Vert) b.Height += 30; else b.Width += 70;
            float pad = 40;
            float k = scale;
            // a very big macro: keep the picture to a size Windows can hold
            float maxSide = 9000;
            k = Math.Min(k, Math.Min(maxSide / (b.Width + 2 * pad), maxSide / (b.Height + 2 * pad)));
            k = Math.Max(0.4f, k);
            int w = (int)Math.Ceiling((b.Width + 2 * pad) * k), h = (int)Math.Ceiling((b.Height + 2 * pad + 30) * k);
            // the picture shows the macro, not what's picked
            return Render(w, h, k, (pad - b.X) * k, (pad + 30 - b.Y) * k, FlowGraph.None, g =>
                Theme.DrawText(g, "Autoclicker  ·  macro graph", Fz(12f, k, true), Theme.Muted, new RectangleF(pad * k * 0.5f, 6 * k, w, 22 * k), StringAlignment.Near));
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

    /// <summary>The Circuit tab's content: the macro picker and tools on top, the graph, and the picked step under it.</summary>
    class FlowView : Panel, IRescale
    {
        public readonly MacroPicker Picker = new MacroPicker();
        public readonly PillButton Find = new PillButton { Icon = "search", FontPx = 11f };
        public readonly PillButton Undo = new PillButton { Icon = "undo", FontPx = 11f };
        public readonly PillButton Redo = new PillButton { Icon = "redo", FontPx = 11f };
        public readonly PillButton Add = new PillButton { Text = "Add step", Icon = "plus", Primary = true };
        public readonly FlowCanvas Canvas = new FlowCanvas();
        /// <summary>Find blocks: shows over the graph's top left corner (Ctrl+F).</summary>
        public readonly InputBox FindBox = new InputBox { Placeholder = "Find a block: words, note, #number" };
        /// <summary>Holds the picked step's row (the same row as in the Macro tab), or the hint.</summary>
        public readonly Panel Editor = new GlassPanel();
        /// <summary>Type steps as words: shows over the graph's top left corner ( / ).</summary>
        public readonly InputBox TypeBox = new InputBox { Placeholder = "wait 500ms   ·   press E   ·   loop 5" };
        /// <summary>Plays a ghost run or the last run back (hidden when there's nothing to play).</summary>
        public readonly FlowTimeline Timeline = new FlowTimeline();
        readonly TextLabel hint = new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, Align = StringAlignment.Near };
        /// <summary>Room kept free on the right (the other tabs leave it for their scroll bar).</summary>
        public float RightGap = 14;

        public FlowView()
        {
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            foreach (Control c in new Control[] { Picker, Find, Undo, Redo, Add, FindBox, TypeBox, Canvas, Timeline, Editor }) { c.BackColor = Theme.Bg; Controls.Add(c); }
            FindBox.Visible = TypeBox.Visible = Timeline.Visible = false;
            FindBox.Box.Font = TypeBox.Box.Font = Theme.F(12f);
            TypeBox.Box.MaxLength = 400;
            TypeBox.BringToFront();
            FindBox.BringToFront();
            Editor.Controls.Add(hint);
            hint.BackColor = Theme.Bg;
            ShowHint("Click a block to edit its step here. Click the + on a wire to add a step there.");
            Find.Pressed += (s, e) => { if (FindBox.Visible) CloseFind(); else OpenFind(); };
            FindBox.Box.TextChanged += (s, e) => Canvas.SetFind(FindBox.Box.Text);
            FindBox.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { CloseFind(); Canvas.Focus(); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { Canvas.FindNext(e.Shift); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { Canvas.FindNext(true); e.Handled = e.SuppressKeyPress = true; }
            };
            FindBox.Box.Leave += (s, e) => { if (FindBox.Box.Text.Trim().Length == 0) CloseFind(); };
        }

        public void OpenFind()
        {
            CloseType();
            FindBox.Visible = true;
            Canvas.HideTools = true;
            FindBox.BringToFront();
            PerformLayout();
            FindBox.Box.Focus();
            FindBox.Box.SelectAll();
            if (FindBox.Box.Text.Length > 0) Canvas.SetFind(FindBox.Box.Text);
        }

        public void CloseFind()
        {
            if (!FindBox.Visible) return;
            FindBox.Visible = false;
            FindBox.Box.Text = "";
            Canvas.SetFind("");
            Canvas.FindRight = 0;
            Canvas.HideTools = TypeBox.Visible;
        }

        public void OpenType()
        {
            CloseFind();
            TypeBox.Visible = true;
            Canvas.HideTools = true;
            TypeBox.BringToFront();
            PerformLayout();
            TypeBox.Box.Focus();
        }

        public void CloseType()
        {
            if (!TypeBox.Visible) return;
            TypeBox.Visible = false;
            TypeBox.Box.Text = "";
            Canvas.HideTools = FindBox.Visible;
            Canvas.SetTyping(null, false, null, 0);
        }

        public void ShowTimeline(bool on)
        {
            if (Timeline.Visible == on) return;
            Timeline.Visible = on;
            PerformLayout();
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

        /// <summary>Several blocks picked: what you can do with all of them, as buttons under the graph.</summary>
        public void ShowMany(int count, IEnumerable<KeyValuePair<string, Action>> acts)
        {
            foreach (Control c in Editor.Controls.Cast<Control>().ToList()) if (c != hint) { Editor.Controls.Remove(c); c.Dispose(); }
            hint.Visible = false;
            var bar = new GlassPanel { BackColor = Theme.Bg };
            var lbl = new TextLabel { Text = count + " blocks picked", TextFont = Theme.F(12f, true), Color = Theme.Text, BackColor = Theme.Bg };
            bar.Controls.Add(lbl);
            var btns = new List<PillButton>();
            foreach (var kv in acts)
            {
                var b = new PillButton { Text = kv.Key, FontPx = 11.5f, BackColor = Theme.Bg, Danger = kv.Key.StartsWith("Delete") };
                var act = kv.Value;
                b.Pressed += (s, e) => act();
                bar.Controls.Add(b);
                btns.Add(b);
            }
            bar.Layout += (s, e) =>
            {
                int x = 0, h = bar.Height;
                lbl.Bounds = new Rectangle(Theme.S(4), 0, Theme.S(130), h);
                x = bar.Width;
                for (int i = btns.Count - 1; i >= 0; i--)
                {
                    int w = Theme.S(btns[i].Text.Length * 7.4f + 26);
                    x -= w;
                    btns[i].Bounds = new Rectangle(x, Theme.S(2), w, h - Theme.S(4));
                    x -= Theme.S(6);
                }
                lbl.Width = Math.Max(Theme.S(40), Math.Min(Theme.S(150), x - Theme.S(8)));
            };
            Editor.Controls.Add(bar);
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
            Find.Bounds = new Rectangle(Undo.Left - Theme.S(8) - Theme.S(40), 0, Theme.S(40), top);
            Picker.Bounds = new Rectangle(0, 0, Math.Max(Theme.S(120), Find.Left - Theme.S(8)), top);
            int edH = Theme.S(46);
            Editor.Bounds = new Rectangle(0, h - edH, w, edH);
            int floor = Editor.Top - Theme.S(6);
            if (Timeline.Visible)
            {
                Timeline.Bounds = new Rectangle(0, floor - Theme.S(Timeline.Need), w, Theme.S(Timeline.Need));
                floor = Timeline.Top - Theme.S(6);
            }
            Canvas.Bounds = new Rectangle(0, top + Theme.S(8), w, Math.Max(Theme.S(60), floor - top - Theme.S(8)));
            TypeBox.Bounds = new Rectangle(Canvas.Left + Theme.S(8), Canvas.Top + Theme.S(5), Math.Min(Theme.S(460), Math.Max(Theme.S(120), Canvas.Width - Theme.S(16))), Theme.S(30));
            Canvas.TypeBoxAt = new Rectangle(TypeBox.Left - Canvas.Left, TypeBox.Top - Canvas.Top, TypeBox.Width, TypeBox.Height);
            int fw = Math.Min(Theme.S(250), Math.Max(Theme.S(120), Canvas.Width - Theme.S(200)));
            FindBox.Bounds = new Rectangle(Canvas.Left + Theme.S(8), Canvas.Top + Theme.S(5), fw, Theme.S(30));
            Canvas.FindRight = FindBox.Visible ? FindBox.Right - Canvas.Left : 0;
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
        readonly TextLabel title = new TextLabel { TextFont = Theme.F(15f, true), Text = "Circuit", Align = StringAlignment.Near };
        readonly PillButton close = new PillButton { Text = "Close", FontPx = 13f };
        readonly TextLabel say = new TextLabel { TextFont = Theme.F(13f, true), Color = Theme.Accent2, Align = StringAlignment.Near };
        readonly Timer sayTimer = new Timer();

        /// <summary>A short message next to the title (the app's own window is behind this one).</summary>
        public void Say(string text, int ms)
        {
            say.Text = text ?? "";
            say.Invalidate();
            sayTimer.Stop();
            sayTimer.Interval = Math.Max(500, ms);
            sayTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { sayTimer.Stop(); sayTimer.Dispose(); }
            base.Dispose(disposing);
        }

        public FlowForm(Form owner)
        {
            Text = "Circuit";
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
            sayTimer.Tick += (s, e) => { sayTimer.Stop(); say.Text = ""; say.Invalidate(); };
            foreach (Control c in new Control[] { title, say, close, View }) { c.BackColor = Theme.Bg; Controls.Add(c); }
            close.Pressed += (s, e) => Close();
        }

        // "Stay on top" puts the app's window over everything, this one too: come along while you use it, and make
        // room when you go to another app (your game must not end up behind the graph)
        bool front;

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (Owner != null && Owner.TopMost && !front) { front = true; Native.SetFront(Handle, true); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (front && IsHandleCreated) BeginInvoke(new Action(() => { if (!IsDisposed && ActiveForm == null) { front = false; Native.SetFront(Handle, false); } }));
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int m = Theme.S(20);
            title.Bounds = new Rectangle(m, Theme.S(12), Theme.S(130), Theme.S(36));
            say.Bounds = new Rectangle(title.Right + Theme.S(10), Theme.S(12), Math.Max(10, ClientSize.Width - m - Theme.S(110) - title.Right - Theme.S(10)), Theme.S(36));
            close.Bounds = new Rectangle(ClientSize.Width - m - Theme.S(100), Theme.S(12), Theme.S(100), Theme.S(36));
            View.Bounds = new Rectangle(m, Theme.S(58), ClientSize.Width - 2 * m, ClientSize.Height - Theme.S(58) - Theme.S(14));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Esc: closes the find box first, then the window (the graph's own Esc clears what's picked)
            if (e.KeyCode == Keys.Escape && !View.FindBox.Visible && !View.TypeBox.Visible && !View.Canvas.Focused) { Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        /// <summary>Ctrl+Z / Ctrl+Y here too (the main window handles them while it's in front).</summary>
        public Action UndoKey, RedoKey;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.F)) { View.OpenFind(); return true; }
            if (keyData == Keys.Escape && View.Canvas.Focused && !View.Canvas.Map && View.Canvas.Pick == FlowGraph.None && View.Canvas.Selection.Count == 0) { Close(); return true; }
            if (!(ActiveControl is TextBoxBase) && !(ActiveControl is InputBox))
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
