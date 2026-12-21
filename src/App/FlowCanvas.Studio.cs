using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>What the blocks' colors mean: their kind, or what a run did with them.</summary>
    enum FlowLens { Off = 0, Time = 1, Traffic = 2, Reach = 3 }

    /// <summary>One line on the forecast card: words, and the block it's about (a click shows it).</summary>
    class FlowCardLine
    {
        public string Text = "";
        public int Tone;            // 0 plain, 1 good, 2 bad, 3 quiet, 4 heading
        public int Step = FlowGraph.None;
        public float Bar = -1;      // 0-1: a bar behind the words
    }

    // The Beta tab's tools on the graph: the strip in the top left corner, lenses, pause points, dragging a wire
    // out of a block, pictures on blocks, the forecast card, typing steps, and the map of all macros.
    partial class FlowCanvas
    {
        // ---- what you can do (the main window does it) ----
        public event Action<string, Point> Tool;                // a tool: ghost, forecast, lens, build, map (where on screen)
        public event Action<int> PausePoint;                    // turn a block's pause point on or off
        public event Action<int, int, Point> LinkDropped;       // a wire was dragged off a block: (list place, block it was dropped on or None, where on screen)
        public event Action<int> OpenMacro;                     // the map: a macro was clicked
        public event EventHandler CardClosed;

        // ---------------- the tools strip ----------------

        const int TGhost = 100, TForecast = 101, TLens = 102, TBuild = 103, TMap = 104, TCardClose = 110;
        static readonly string[] ToolKeys = { "ghost", "forecast", "lens", "build", "map" };
        static readonly string[] ToolIcon = { "play", "chart", "eye", "plus", "map" };
        static readonly string[] LensNames = { "Lens", "Time", "Traffic", "Reach" };

        /// <summary>The ghost run is on (its button stops it).</summary>
        public bool Ghosting;
        /// <summary>A box to type in covers the strip.</summary>
        public bool HideTools;

        string ToolText(int k)
        {
            switch (k)
            {
                case 0: return Ghosting ? "Stop" : "Ghost run";
                case 1: return "Forecast";
                case 2: return LensNames[(int)lens];
                case 3: return "Build";
                default: return map ? "Back" : "All macros";
            }
        }

        static readonly float[] ToolW = { 88, 82, 66, 62, 92 };

        RectangleF ToolRect(int k)
        {
            if (HideTools || exporting || graph == null || findQ.Length > 0) return RectangleF.Empty;
            if (map && k != 4) return RectangleF.Empty;
            float x = Theme.SF(8 + 46 + 6);
            if (!map) for (int j = 0; j < k; j++) x += Theme.SF(ToolW[j] + 4);
            var r = new RectangleF(x, Theme.SF(6), Theme.SF(ToolW[k]), Theme.SF(24));
            return r.Right > Width - 2 ? RectangleF.Empty : r;
        }

        int ToolAt(Point p)
        {
            for (int k = 0; k < ToolKeys.Length; k++) if (ToolRect(k).Contains(p)) return TGhost + k;
            if (CardCloseRect().Contains(p)) return TCardClose;
            return -1;
        }

        void PressTool(int id)
        {
            if (id == TCardClose) { SetCard(null, null); if (CardClosed != null) CardClosed(this, EventArgs.Empty); return; }
            var r = ToolRect(id - TGhost);
            if (Tool != null) Tool(ToolKeys[id - TGhost], PointToScreen(new Point((int)r.Left, (int)r.Bottom + 2)));
        }

        /// <summary>Where a tool's menu opens when you used its key instead of the mouse.</summary>
        void ToolKey(int k)
        {
            var r = ToolRect(k);
            if (Tool != null) Tool(ToolKeys[k], PointToScreen(r.IsEmpty ? new Point(Theme.S(60), Theme.S(32)) : new Point((int)r.Left, (int)r.Bottom + 2)));
        }

        void DrawTools(Graphics g, bool glass)
        {
            for (int k = 0; k < ToolKeys.Length; k++)
            {
                var r = ToolRect(k);
                if (r.IsEmpty) continue;
                bool hot = hovBtn == TGhost + k, on = (k == 0 && Ghosting) || (k == 2 && lens != FlowLens.Off) || (k == 4 && map) || (k == 1 && card != null);
                bool dead = ReadOnly && k != 2 && k != 4;
                using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.92f))) g.FillRectangle(b, r);
                if (on) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.4f))) g.FillRectangle(b, r);
                if (hot && !dead) using (var b = new SolidBrush(Color.FromArgb(26, 255, 255, 255))) g.FillRectangle(b, r);
                using (var pen = new Pen(on || (hot && !dead) ? Theme.Fade(Theme.Accent1, 0.8f) : glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                var ink = Theme.Fade(Theme.Text, dead ? 0.4f : 1f);
                Glyphs.Draw(g, k == 0 && Ghosting ? "stop" : k == 4 && map ? "left" : ToolIcon[k], r.X + Theme.SF(13), r.Y + r.Height / 2f, Theme.SF(12), ink);
                Theme.DrawText(g, ToolText(k), Theme.F(11f, true), ink, new RectangleF(r.X + Theme.SF(23), r.Y, r.Width - Theme.SF(23), r.Height), StringAlignment.Near);
            }
        }

        // ---------------- lenses ----------------

        FlowLens lens;
        FlowStats lensData;
        string lensFrom = "";
        double lensMaxMs, lensMaxRuns;
        readonly Dictionary<int, double> lensMs = new Dictionary<int, double>();   // by block: folded blocks add up what's inside
        readonly Dictionary<int, int> lensRuns = new Dictionary<int, int>(), lensHits = new Dictionary<int, int>();

        public FlowLens Lens { get { return lens; } }

        public void SetLens(FlowLens l, FlowStats data, string from)
        {
            lens = data == null ? FlowLens.Off : l;
            lensData = data;
            lensFrom = from ?? "";
            MapLens();
            Invalidate();
        }

        void MapLens()
        {
            lensMs.Clear(); lensRuns.Clear(); lensHits.Clear();
            lensMaxMs = lensMaxRuns = 0;
            if (lens == FlowLens.Off || lensData == null || graph == null || map) return;
            for (int i = 0; i < lensData.Runs.Length; i++)
            {
                var n = graph.Shown(i);
                if (n == null || !n.IsStep) continue;
                double ms; int r, h;
                lensMs.TryGetValue(n.Step, out ms); lensRuns.TryGetValue(n.Step, out r); lensHits.TryGetValue(n.Step, out h);
                lensMs[n.Step] = ms + lensData.Ms[i];
                lensRuns[n.Step] = Math.Max(r, lensData.Runs[i]);
                lensHits[n.Step] = Math.Max(h, lensData.RoundHits[i]);
            }
            if (lensMs.Count > 0) lensMaxMs = lensMs.Values.Max();
            if (lensRuns.Count > 0) lensMaxRuns = lensRuns.Values.Max();
        }

        static readonly Color Cold = Color.FromArgb(72, 104, 196), Warm = Color.FromArgb(247, 184, 66), Hot = Color.FromArgb(255, 77, 109);
        static Color Heat(double t)
        {
            float f = (float)Math.Max(0, Math.Min(1, t));
            return f < 0.5f ? Theme.Mix(Cold, Warm, f * 2) : Theme.Mix(Warm, Hot, f * 2 - 1);
        }

        /// <summary>A block's color and words under the lens (null: the lens says nothing about it).</summary>
        string LensOf(FlowNode n, out Color c)
        {
            c = n.Color;
            double ms; int runs, hits;
            if (lens == FlowLens.Off || map || !n.IsStep || lensData == null || !lensMs.TryGetValue(n.Step, out ms)) return null;
            lensRuns.TryGetValue(n.Step, out runs); lensHits.TryGetValue(n.Step, out hits);
            int rounds = Math.Max(1, lensData.Rounds);
            switch (lens)
            {
                case FlowLens.Time:
                {
                    double share = lensData.Total > 0 ? ms / lensData.Total : 0;
                    c = Heat(lensMaxMs > 0 ? Math.Sqrt(ms / lensMaxMs) : 0);
                    if (runs == 0) { c = Theme.Mix(Theme.Track, Theme.Faint, 0.45f); return "not run"; }
                    if (ms / rounds < 5) return "no time";
                    return Share(share) + "  ·  " + MacroEstimate.Text(ms / rounds) + " a round";
                }
                case FlowLens.Traffic:
                {
                    if (runs == 0) { c = Theme.Mix(Theme.Track, Theme.Faint, 0.45f); return "0×"; }
                    c = Heat(lensMaxRuns > 0 ? Math.Sqrt(runs / lensMaxRuns) : 0);
                    double per = runs / (double)rounds;
                    return per >= 10 ? Math.Round(per).ToString("N0") + "× a round" : per.ToString("0.##") + "× a round";
                }
                default:
                {
                    if (n.Off) { c = Theme.Mix(Theme.Track, Theme.Faint, 0.45f); return "off"; }
                    if (runs == 0) { c = Theme.Danger1; return "never reached"; }
                    double p = Math.Min(1, hits / (double)rounds);
                    c = Theme.Mix(Warm, Theme.Good, (float)p);
                    return p >= 0.995 ? "every round" : Share(p) + " of rounds";
                }
            }
        }

        static string Share(double p) { return p <= 0 ? "0%" : p < 0.01 ? "<1%" : Math.Round(p * 100) + "%"; }

        /// <summary>What the colors mean, above the buttons strip on the right.</summary>
        void DrawLegend(Graphics g)
        {
            if (lens == FlowLens.Off || map || lensData == null) return;
            string what = lens == FlowLens.Time ? "Where the time goes" : lens == FlowLens.Traffic ? "How often each block runs" : "Which blocks ever run";
            string t = what + "  ·  " + lensFrom;
            var f = Theme.F(10.5f, true);
            var a = Area();
            float w = Math.Min(a.Width - Theme.SF(16), TextW(t, f) + Theme.SF(86)), h = Theme.SF(20);
            var r = new RectangleF(a.Right - w - Theme.SF(8), a.Bottom - h - Theme.SF(8), w, h);
            if (!MiniRect().IsEmpty && r.Left < MiniRect().Right) { r.X = MiniRect().Right + Theme.SF(6); r.Width = a.Right - Theme.SF(8) - r.X; }
            using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.94f))) g.FillRectangle(b, r);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            float bw = Theme.SF(60);
            for (int k = 0; k < 20; k++)
            {
                Color c = lens == FlowLens.Reach ? (k < 5 ? Theme.Danger1 : Theme.Mix(Warm, Theme.Good, (k - 5) / 14f)) : Heat(k / 19.0);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, r.X + Theme.SF(8) + bw * k / 20f, r.Y + Theme.SF(6), bw / 20f + 0.6f, h - Theme.SF(12));
            }
            Theme.DrawText(g, t, f, Theme.Text, new RectangleF(r.X + bw + Theme.SF(16), r.Y, r.Width - bw - Theme.SF(18), h), StringAlignment.Near);
        }

        /// <summary>The words under a block: the lens, or how often you set its check to be true in ghost runs.</summary>
        void DrawUnder(Graphics g, FlowNode n, RectangleF r, string words, Color c, float a)
        {
            if (string.IsNullOrEmpty(words) || K < 0.4f) return;
            var f = Fz(10f, K, true);
            float w = Math.Min(r.Width + 20 * K, g.MeasureString(words, f).Width + 8 * K), h = 15 * K;
            // top to bottom: the wires leave from the bottom, so the words go above
            var cr = Vert ? new RectangleF(r.X, r.Y - h - 2 * K, w, h) : new RectangleF(r.X, r.Bottom + 2 * K, w, h);
            using (var b = new SolidBrush(Theme.Fade(Theme.Mix(Theme.Card, c, 0.55f), 0.95f * a))) g.FillRectangle(b, cr);
            Theme.DrawText(g, words, f, Theme.Fade(Ink(Theme.Mix(Theme.Card, c, 0.55f)), a), cr);
        }

        // ---------------- pause points, and what ghost runs guess ----------------

        /// <summary>Steps where a run stops and goes step by step.</summary>
        public HashSet<int> Pauses = new HashSet<int>();
        /// <summary>By step: how often you set its check to be true in ghost runs.</summary>
        public Dictionary<int, string> Guesses = new Dictionary<int, string>();

        void DrawPause(Graphics g, FlowNode n, RectangleF r)
        {
            if (!n.IsStep || map || !Pauses.Contains(n.Step)) return;
            float d = Math.Max(9f, 15 * K);
            var pr = new RectangleF(r.X - d * 0.45f, r.Y + graph.HeadH * K / 2f - d / 2f, d, d);
            using (var b = new SolidBrush(Theme.Danger1)) g.FillEllipse(b, pr);
            using (var pen = new Pen(Color.White, Math.Max(1f, 1.4f * K))) g.DrawEllipse(pen, pr);
            float w = d * 0.14f, h = d * 0.42f;
            using (var b = new SolidBrush(Color.White))
            {
                g.FillRectangle(b, pr.X + d * 0.5f - w * 1.6f, pr.Y + (d - h) / 2f, w, h);
                g.FillRectangle(b, pr.X + d * 0.5f + w * 0.6f, pr.Y + (d - h) / 2f, w, h);
            }
        }

        // ---------------- pictures on blocks ----------------

        /// <summary>Room the picture takes on the right of a block's words (graph units; 0: it has none).</summary>
        float PicW(FlowNode n) { return graph.Compact || n.Folded ? 0 : n.Pic != null || n.Swatch != null ? 34 : n.Spots != null ? 40 : 0; }

        void DrawPic(Graphics g, FlowNode n, RectangleF r, float a)
        {
            float w = PicW(n);
            if (w <= 0 || K < 0.45f) return;
            float hh = graph.HeadH;
            float bodyH = Math.Min(n.Box.Height, graph.NodeH) - hh;
            float h = n.Spots != null ? 26 : bodyH - 8;
            var pr = new RectangleF(r.Right - (w + 8) * K, r.Y + (hh + (bodyH - h) / 2f) * K, w * K, h * K);
            if (n.Pic != null)
            {
                using (var b = new SolidBrush(Theme.Fade(Color.Black, 0.35f * a))) g.FillRectangle(b, pr);
                float s = Math.Min(pr.Width / n.Pic.Width, pr.Height / n.Pic.Height);
                s = Math.Min(s, 2.5f * K);
                var ir = new RectangleF(pr.X + (pr.Width - n.Pic.Width * s) / 2f, pr.Y + (pr.Height - n.Pic.Height * s) / 2f, n.Pic.Width * s, n.Pic.Height * s);
                g.DrawImage(n.Pic, ir);
                if (a < 1f) using (var b = new SolidBrush(Theme.Fade(Theme.Card, 1 - a))) g.FillRectangle(b, pr);
            }
            else if (n.Swatch != null) using (var b = new SolidBrush(Theme.Fade(n.Swatch.Value, a))) g.FillRectangle(b, pr);
            else
            {
                // a tiny screen with the spot on it (a line for a drag, a box for an area)
                using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.9f * a))) g.FillRectangle(b, pr);
                Func<PointF, PointF> at = p => new PointF(pr.X + Math.Max(0.04f, Math.Min(0.96f, p.X)) * pr.Width, pr.Y + Math.Max(0.06f, Math.Min(0.94f, p.Y)) * pr.Height);
                var c = Theme.Fade(Theme.Accent2, a);
                var p0 = at(n.Spots[0]);
                if (n.Spots.Length > 1)
                {
                    var p1 = at(n.Spots[1]);
                    using (var pen = new Pen(c, Math.Max(1f, 1.5f * K)))
                        if (n.SpotArea) g.DrawRectangle(pen, Math.Min(p0.X, p1.X), Math.Min(p0.Y, p1.Y), Math.Max(2, Math.Abs(p1.X - p0.X)), Math.Max(2, Math.Abs(p1.Y - p0.Y)));
                        else { pen.EndCap = LineCap.ArrowAnchor; g.DrawLine(pen, p0, p1); }
                }
                if (n.Spots.Length == 1 || !n.SpotArea)
                {
                    float d = Math.Max(3f, 5 * K);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, p0.X - d / 2, p0.Y - d / 2, d, d);
                }
            }
            using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.5f * a), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);
        }

        // ---------------- dragging a wire out of a block ----------------

        FlowNode linkFrom, linkTo;
        int linkPort = -1;

        /// <summary>The wire end under the mouse that new steps can go on.</summary>
        bool PortAt(Point p, out FlowNode node, out int port)
        {
            node = null; port = -1;
            if (graph == null || map || ReadOnly || K < 0.4f || !Area().Contains(p) || MiniRect().Contains(p) || CardRect().Contains(p)) return false;
            float reach = Math.Max(Theme.SF(6), 8 * K);
            foreach (var n in graph.Nodes)
                for (int k = 0; k < n.Ports.Count; k++)
                {
                    if (n.Ports[k].InsertAt < 0) continue;
                    var o = ToScreen(n.Out(k));
                    if (Math.Abs(p.X - o.X) <= reach && Math.Abs(p.Y - o.Y) <= reach) { node = n; port = k; return true; }
                }
            return false;
        }

        bool StartLink(Point p)
        {
            if (!PortAt(p, out linkFrom, out linkPort)) return false;
            drag = Drag.Link;
            linkTo = null;
            return true;
        }

        void LinkMove(Point p)
        {
            var n = NodeAt(p);
            linkTo = n != null && n != linkFrom && CanMove(n) ? n : null;
            Cursor = Cursors.Hand;
        }

        void EndLink(Point p)
        {
            var from = linkFrom; int port = linkPort; var to = linkTo;
            linkFrom = linkTo = null; linkPort = -1;
            Invalidate();
            if (from == null || !moved || port < 0 || port >= from.Ports.Count || LinkDropped == null) return;
            if (to == null && (NodeAt(p) != null || !Area().Contains(p))) return;   // dropped back on its own block, or outside
            LinkDropped(from.Ports[port].InsertAt, to == null ? FlowGraph.None : to.Step, PointToScreen(p));
        }

        void DrawLink(Graphics g)
        {
            if (drag != Drag.Link || linkFrom == null || !moved) return;
            var a = ToScreen(linkFrom.Out(linkPort));
            var b = linkTo != null ? ToScreen(linkTo.In) : (PointF)lastMouse;
            float c = Math.Max(30 * K, (Vert ? Math.Abs(b.Y - a.Y) : Math.Abs(b.X - a.X)) * 0.45f);
            using (var pen = new Pen(Theme.Accent2, Math.Max(2f, 3f * K)) { DashStyle = DashStyle.Dash })
            {
                if (Vert) g.DrawBezier(pen, a, new PointF(a.X, a.Y + c), new PointF(b.X, b.Y - c), b);
                else g.DrawBezier(pen, a, new PointF(a.X + c, a.Y), new PointF(b.X - c, b.Y), b);
            }
            if (linkTo != null)
            {
                var r = RectangleF.Inflate(ToScreen(linkTo.Box), 4, 4);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2.5f))) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            }
            string t = linkTo != null ? "Run #" + (linkTo.Step + 1) + " " + linkTo.Tag + " next" : "Let go to add a step here";
            var f = Theme.F(11f, true);
            var tr = new RectangleF(lastMouse.X + Theme.SF(14), lastMouse.Y + Theme.SF(12), TextW(t, f) + Theme.SF(12), Theme.SF(22));
            if (tr.Right > Width - 4) tr.X = lastMouse.X - tr.Width - Theme.SF(8);
            using (var br = new SolidBrush(Theme.Card)) g.FillRectangle(br, tr);
            using (var pen = new Pen(Theme.Accent2, 1f)) g.DrawRectangle(pen, tr.X, tr.Y, tr.Width, tr.Height);
            Theme.DrawText(g, t, f, Theme.Text, tr);
        }

        // ---------------- the forecast card ----------------

        string cardTitle;
        List<FlowCardLine> card;
        int hovLine = -1;
        const float CardLineH = 20, CardW = 236;

        public void SetCard(string title, List<FlowCardLine> lines)
        {
            bool open = (card == null) != (lines == null), fits = open && graph != null && graph.Nodes.Count > 1 && Area().Contains(Rectangle.Round(ToScreen(AllBounds())));
            cardTitle = title; card = lines;
            hovLine = -1;
            if (fits && Big) FitView(true);   // it all showed: keep it that way next to the card
            Invalidate();
        }

        public bool HasCard { get { return card != null; } }

        float CardLine(FlowCardLine l) { return l.Tone == 4 ? CardLineH + 4 : CardLineH; }

        RectangleF CardRect()
        {
            if (card == null || graph == null || exporting || map) return RectangleF.Empty;
            var a = Area();
            float h = Theme.SF(34 + card.Sum(CardLine) + 8);
            float top = Theme.SF(36);
            return new RectangleF(a.Right - Theme.SF(CardW + 8), top, Theme.SF(CardW), Math.Min(h, a.Bottom - top - Theme.SF(6)));
        }

        RectangleF CardCloseRect()
        {
            var r = CardRect();
            return r.IsEmpty ? r : new RectangleF(r.Right - Theme.SF(28), r.Y + Theme.SF(4), Theme.SF(24), Theme.SF(24));
        }

        int CardLineAt(Point p)
        {
            var r = CardRect();
            if (r.IsEmpty || !r.Contains(p)) return -1;
            float y = r.Y + Theme.SF(32);
            for (int i = 0; i < card.Count; i++)
            {
                float h = Theme.SF(CardLine(card[i]));
                if (p.Y >= y && p.Y < y + h) return card[i].Step >= 0 ? i : -1;
                y += h;
            }
            return -1;
        }

        void DrawCard(Graphics g)
        {
            var r = CardRect();
            if (r.IsEmpty) return;
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, r.X + 3, r.Y + 4, r.Width, r.Height);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            using (var b = Theme.Grad(new RectangleF(r.X, r.Y, r.Width, Theme.SF(3)), false)) g.FillRectangle(b, r.X, r.Y, r.Width, Theme.SF(3));
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            Theme.DrawText(g, cardTitle, Theme.F(12f, true), Theme.Text, new RectangleF(r.X + Theme.SF(10), r.Y + Theme.SF(5), r.Width - Theme.SF(40), Theme.SF(24)), StringAlignment.Near);
            var x = CardCloseRect();
            Glyphs.Draw(g, "x", x.X + x.Width / 2f, x.Y + x.Height / 2f, Theme.SF(11), hovBtn == TCardClose ? Theme.Text : Theme.Muted);
            float y = r.Y + Theme.SF(32);
            for (int i = 0; i < card.Count; i++)
            {
                var l = card[i];
                float h = Theme.SF(CardLine(l));
                if (y + h > r.Bottom) break;
                var lr = new RectangleF(r.X + Theme.SF(10), y, r.Width - Theme.SF(20), h);
                if (l.Bar >= 0) using (var b = new SolidBrush(Theme.Fade(Heat(Math.Sqrt(l.Bar)), 0.35f))) g.FillRectangle(b, lr.X - Theme.SF(4), y + 1, (lr.Width + Theme.SF(8)) * Math.Min(1, l.Bar), h - 2);
                if (i == hovLine) using (var b = new SolidBrush(Color.FromArgb(24, 255, 255, 255))) g.FillRectangle(b, lr.X - Theme.SF(4), y, lr.Width + Theme.SF(8), h);
                Color c = l.Tone == 1 ? Theme.Good : l.Tone == 2 ? Theme.Mix(Theme.Danger1, Theme.Text, 0.35f) : l.Tone == 3 || l.Tone == 4 ? Theme.Muted : Theme.Text;
                if (l.Tone == 4) { lr.Y += Theme.SF(4); lr.Height -= Theme.SF(4); }
                Theme.DrawText(g, l.Text, Theme.F(l.Tone == 4 ? 10f : 11.5f, l.Tone == 4 || l.Tone == 0), c, lr, StringAlignment.Near);
                y += h;
            }
        }

        // ---------------- typing steps ----------------

        string typeHint;
        bool typeBad;
        List<KeyValuePair<string, string>> typeList;
        int typePick;
        /// <summary>Where the typing box sits (the hint and the examples go under it).</summary>
        public Rectangle TypeBoxAt;

        /// <summary>What the typed words would add (or what's wrong), and commands that fit. Null: not typing.</summary>
        public void SetTyping(string hint, bool bad, List<KeyValuePair<string, string>> list, int pick)
        {
            typeHint = hint; typeBad = bad; typeList = list; typePick = pick;
            Invalidate();
        }

        void DrawTyping(Graphics g)
        {
            if (typeHint == null) return;
            float x = TypeBoxAt.X, y = TypeBoxAt.Bottom + Theme.SF(4), w = TypeBoxAt.Width, lh = Theme.SF(22);
            int n = typeList == null ? 0 : typeList.Count;
            var r = new RectangleF(x, y, w, lh + n * lh + Theme.SF(6));
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, r.X + 3, r.Y + 4, r.Width, r.Height);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            using (var pen = new Pen(typeBad ? Theme.Fade(Theme.Danger1, 0.7f) : Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            Theme.DrawText(g, typeHint, Theme.F(11.5f, true), typeBad ? Theme.Mix(Theme.Danger1, Theme.Text, 0.35f) : Theme.Good, new RectangleF(x + Theme.SF(10), y + Theme.SF(2), w - Theme.SF(16), lh), StringAlignment.Near);
            for (int i = 0; i < n; i++)
            {
                var lr = new RectangleF(x, y + Theme.SF(3) + lh * (i + 1), w, lh);
                if (i == typePick) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.25f))) g.FillRectangle(b, lr);
                Theme.DrawText(g, typeList[i].Key, Theme.F(11.5f, true), Theme.Text, new RectangleF(lr.X + Theme.SF(10), lr.Y, lr.Width * 0.56f, lh), StringAlignment.Near);
                Theme.DrawText(g, typeList[i].Value, Theme.F(11f), Theme.Muted, new RectangleF(lr.X + lr.Width * 0.58f, lr.Y, lr.Width * 0.4f, lh), StringAlignment.Near);
            }
        }

        // ---------------- the map of all macros ----------------

        bool map;
        /// <summary>Shows every macro as a block, with wires for the ones that run each other (nothing can be edited here).</summary>
        public bool Map { get { return map; } set { map = value; } }

        void OpenPicked(FlowNode n) { if (n != null && n.IsStep && OpenMacro != null) OpenMacro(n.Step); }

        /// <summary>The keys the tools use. True: it was one of them.</summary>
        bool StudioKey(Keys k)
        {
            if (map)
            {
                if (k == Keys.Enter || k == Keys.Space) { OpenPicked(graph == null ? null : graph.Find(picked)); return true; }
                if (k == Keys.Escape || k == Keys.A) { ToolKey(4); return true; }
                return false;
            }
            switch (k)
            {
                case Keys.G: ToolKey(0); return true;
                case Keys.P: ToolKey(1); return true;
                case Keys.L: if (Tool != null) Tool("lensnext", Point.Empty); return true;
                case Keys.A: ToolKey(4); return true;
                case Keys.B: if (picked >= 0 && PausePoint != null) PausePoint(picked); return true;
                case Keys.T: case Keys.OemQuestion: case Keys.Divide: if (!ReadOnly && Tool != null) Tool("type", Point.Empty); return true;
            }
            return false;
        }
    }
}
