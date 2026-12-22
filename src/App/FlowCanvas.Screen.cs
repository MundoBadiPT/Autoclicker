using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace AC
{
    /// <summary>What a step does on the screen, for the screen view (places in 0-1 of all your screens together).</summary>
    class FlowSpot
    {
        public enum Does { Nothing = 0, Click = 1, Move = 2, Drag = 3, Look = 4, Keys = 5 }
        public Does What;
        public PointF? A, B;        // where (B: a drag's end, or an area's other corner)
        public bool Area;
        public string Words = "";   // "Click left", "E"
        public Bitmap Pic;
        public Color Color;
    }

    /// <summary>What the screen view shows at one moment of a ghost run or a rewind.</summary>
    class FlowScreenNow
    {
        public RectangleF[] Screens = new RectangleF[0];   // 0-1
        public float Aspect = 16f / 9;                     // all screens together: width / height
        /// <summary>The last steps that did something, the newest last.</summary>
        public List<FlowSpot> Trail = new List<FlowSpot>();
        /// <summary>The step going on now (null: it does nothing on the screen), and how far it is (0-1).</summary>
        public FlowSpot Now;
        public float Part;
        /// <summary>Every spot it clicked so far, and how often.</summary>
        public List<KeyValuePair<PointF, int>> Visits = new List<KeyValuePair<PointF, int>>();
        /// <summary>What the screen really looked like then (null: no picture; it belongs to the run's film).</summary>
        public Bitmap Photo;
    }

    // The screen view: a small screen in the corner of the graph with where the ghost would click right now.
    partial class FlowCanvas
    {
        FlowScreenNow screen;
        /// <summary>The screen view shows while something plays (S turns it on and off).</summary>
        public bool ScreenOn;
        public event Action<bool> ScreenSwitched;

        bool screenAsked, screenLarge;

        public void SwitchScreen() { SetScreenOn(screen == null ? !ScreenOn : ScreenRect().IsEmpty); }

        /// <summary>The app's window is small: there the view only comes up by itself when it has the real screen to show.</summary>
        bool ScreenWanted { get { return ScreenOn && screen != null && (Big || screenAsked || screen.Photo != null); } }

        void SetScreenOn(bool on)
        {
            ScreenOn = screenAsked = on;
            if (!on) screenLarge = false;
            Invalidate();
            if (ScreenSwitched != null) ScreenSwitched(on);
        }

        /// <summary>It's on the graph right now.</summary>
        public bool ScreenShows { get { return !ScreenRect().IsEmpty; } }
        /// <summary>As big as the graph, or small again (a click on it). The small tab has no room for that: it opens full screen.</summary>
        public void EnlargeScreen()
        {
            if (!Big && FullScreen != null) { FullScreen(this, EventArgs.Empty); return; }
            screenLarge = !screenLarge;
            Invalidate();
        }

        /// <summary>What it shows (null: nothing is playing).</summary>
        public void SetScreen(FlowScreenNow s) { if (s == null && screen == null) return; screen = s; Invalidate(); }

        RectangleF ScreenRect()
        {
            if (!ScreenWanted || exporting || map || graph == null || (card != null && !Big)) return RectangleF.Empty;
            var a = Area();
            bool photo = screen.Photo != null;
            float w = Theme.SF(Big ? (photo ? 420 : 300) : (photo ? 200 : 176)), cap = Theme.SF(20);
            float h = w / Math.Max(0.8f, Math.Min(4f, screen.Aspect));
            float most = Theme.SF(Big ? (photo ? 280 : 200) : (photo ? 124 : 110));
            if (screenLarge)
            {
                // as big as there's room for (under the tools)
                w = a.Width - Theme.SF(16);
                h = w / Math.Max(0.8f, Math.Min(4f, screen.Aspect));
                most = a.Height - Theme.SF(36 + 8) - cap - (lens != FlowLens.Off ? Theme.SF(26) : 0);
            }
            // the small window has little room next to the timeline: a smaller picture is better than none
            if (!Big && photo && !screenLarge) most = Math.Max(Theme.SF(72), Math.Min(most, a.Height - Theme.SF(36 + 8) - cap - (lens != FlowLens.Off ? Theme.SF(26) : 0)));
            if (h > most) { w *= most / h; h = most; }
            float bottom = a.Bottom - Theme.SF(8) - (lens != FlowLens.Off ? Theme.SF(26) : 0);
            var side = CardRect();
            var r = new RectangleF(a.Right - Theme.SF(8) - w, bottom - h - cap, w, h + cap);
            if (screenLarge) return r;
            if (!side.IsEmpty && side.IntersectsWith(r)) r.X = side.Left - Theme.SF(8) - w;
            return r.X < a.Left + Theme.SF(8) || r.Y < a.Top + Theme.SF(36) || r.IntersectsWith(MiniRect()) ? RectangleF.Empty : r;
        }

        RectangleF ScreenCloseRect()
        {
            var r = ScreenRect();
            return r.IsEmpty ? r : new RectangleF(r.Right - Theme.SF(20), r.Y + Theme.SF(1), Theme.SF(18), Theme.SF(18));
        }

        void DrawScreen(Graphics g)
        {
            var r = ScreenRect();
            if (r.IsEmpty) return;
            using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, r.X + 3, r.Y + 4, r.Width, r.Height);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
            float cap = Theme.SF(20);
            var head = new RectangleF(r.X + Theme.SF(8), r.Y, r.Width - Theme.SF(30), cap);
            var now = screen.Now;
            Theme.DrawText(g, now != null && now.Words.Length > 0 ? now.Words : screen.Photo != null ? "Your screen then" : "Your screen", Theme.F(10.5f, true), now != null ? Theme.Text : Theme.Muted, head, StringAlignment.Near);
            var x = ScreenCloseRect();
            Glyphs.Draw(g, "x", x.X + x.Width / 2f, x.Y + x.Height / 2f, Theme.SF(9), hovBtn == TScreenClose ? Theme.Text : Theme.Muted);
            var s = new RectangleF(r.X + Theme.SF(4), r.Y + cap, r.Width - Theme.SF(8), r.Height - cap - Theme.SF(4));
            using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.9f))) g.FillRectangle(b, s);
            var clip = g.Clip;
            g.SetClip(s, CombineMode.Intersect);
            if (screen.Photo != null)
            {
                var im = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(screen.Photo, s);
                g.InterpolationMode = im;
            }
            else foreach (var m in screen.Screens)
            {
                var mr = new RectangleF(s.X + m.X * s.Width, s.Y + m.Y * s.Height, m.Width * s.Width, m.Height * s.Height);
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.07f))) g.FillRectangle(b, mr);
                using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.6f), 1f)) g.DrawRectangle(pen, mr.X, mr.Y, mr.Width - 1, mr.Height - 1);
            }
            Func<PointF, PointF> at = p => new PointF(s.X + Math.Max(0.004f, Math.Min(0.996f, p.X)) * s.Width, s.Y + Math.Max(0.006f, Math.Min(0.994f, p.Y)) * s.Height);
            // everywhere it clicked so far: the more, the bigger and warmer
            int top = screen.Visits.Count == 0 ? 1 : Math.Max(1, screen.Visits.Max(v => v.Value));
            foreach (var v in screen.Visits)
            {
                double t = Math.Sqrt(v.Value / (double)top);
                float d = Theme.SF(5 + 6 * (float)t);
                var p = at(v.Key);
                using (var b = new SolidBrush(Theme.Fade(Heat(t), screen.Photo != null ? 0.3f : 0.55f))) g.FillEllipse(b, p.X - d / 2, p.Y - d / 2, d, d);
            }
            // the way the mouse went: the last few places, fading
            var way = new List<PointF>();
            foreach (var t in screen.Trail.Where(t => t.A != null && t.What != FlowSpot.Does.Look))
            {
                way.Add(at(t.A.Value));
                if (t.What == FlowSpot.Does.Drag && t.B != null) way.Add(at(t.B.Value));
            }
            for (int i = 1; i < way.Count; i++)
                using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.15f + 0.5f * i / way.Count), Theme.SF(1.5f))) g.DrawLine(pen, way[i - 1], way[i]);
            if (now != null) DrawSpot(g, now, s, at);
            // the mouse: where it is now, on its way there at the start of the step
            if (way.Count > 0)
            {
                var p = way[way.Count - 1];
                if (now != null && now.A != null && now.What != FlowSpot.Does.Look && way.Count > 1)
                {
                    float t = Math.Min(1f, screen.Part * (now.What == FlowSpot.Does.Drag ? 1f : 3f));
                    var q = way[way.Count - 2];
                    p = new PointF(q.X + (p.X - q.X) * t, q.Y + (p.Y - q.Y) * t);
                }
                float k = Theme.SF(1);
                var shape = new[] { new PointF(0, 0), new PointF(0, 11), new PointF(2.6f, 8.6f), new PointF(4.4f, 12.6f), new PointF(6.2f, 11.8f), new PointF(4.5f, 8), new PointF(8, 8) }.Select(q => new PointF(p.X + q.X * k, p.Y + q.Y * k)).ToArray();
                using (var b = new SolidBrush(Color.White)) g.FillPolygon(b, shape);
                using (var pen = new Pen(Color.Black, 1f)) g.DrawPolygon(pen, shape);
            }
            g.Clip = clip;
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
        }

        void DrawSpot(Graphics g, FlowSpot n, RectangleF s, Func<PointF, PointF> at)
        {
            if (n.A != null)
            {
                var p = at(n.A.Value);
                if (n.B != null)
                {
                    var q = at(n.B.Value);
                    using (var pen = new Pen(Theme.Accent2, Theme.SF(1.6f)))
                        if (n.Area) g.DrawRectangle(pen, Math.Min(p.X, q.X), Math.Min(p.Y, q.Y), Math.Max(3, Math.Abs(q.X - p.X)), Math.Max(3, Math.Abs(q.Y - p.Y)));
                        else { pen.EndCap = LineCap.ArrowAnchor; g.DrawLine(pen, p, q); }
                }
                else
                {
                    // a ring that grows out of the spot
                    float t = screen.Part, d = Theme.SF(n.What == FlowSpot.Does.Click ? 8 + 22 * t : 12);
                    using (var pen = new Pen(Theme.Fade(n.What == FlowSpot.Does.Look ? Theme.Good : Theme.Accent2, n.What == FlowSpot.Does.Click ? 1f - 0.8f * t : 0.9f), Theme.SF(2))) g.DrawEllipse(pen, p.X - d / 2, p.Y - d / 2, d, d);
                    if (n.What == FlowSpot.Does.Look && n.Color != Color.Empty) using (var b = new SolidBrush(n.Color)) g.FillEllipse(b, p.X - Theme.SF(4), p.Y - Theme.SF(4), Theme.SF(8), Theme.SF(8));
                }
                return;
            }
            if (n.Pic != null)
            {
                // it looks for a picture: nobody knows where it is, so it sits in the middle (in a corner when there's a real screen to see)
                float k = Math.Min(1.5f * Theme.Scale, Math.Min(s.Width * (screen.Photo != null ? 0.25f : 0.6f) / n.Pic.Width, s.Height * (screen.Photo != null ? 0.25f : 0.6f) / n.Pic.Height));
                var pr = new RectangleF(s.X + (s.Width - n.Pic.Width * k) / 2f, s.Y + (s.Height - n.Pic.Height * k) / 2f, n.Pic.Width * k, n.Pic.Height * k);
                if (screen.Photo != null) pr.Location = new PointF(s.X + Theme.SF(6), s.Bottom - pr.Height - Theme.SF(6));
                g.DrawImage(n.Pic, pr);
                using (var pen = new Pen(Theme.Good, Theme.SF(1.5f)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, pr.X - 2, pr.Y - 2, pr.Width + 4, pr.Height + 4);
                return;
            }
            if (n.What == FlowSpot.Does.Keys)
            {
                // a key cap
                var f = Theme.F(Big ? 16f : 12f, true);
                string t = n.Words.Length > 24 ? n.Words.Substring(0, 23) + "…" : n.Words;
                float w = Math.Min(s.Width - Theme.SF(8), TextW(t, f) + Theme.SF(20)), h = Theme.SF(Big ? 34 : 24);
                var kr = new RectangleF(s.X + (s.Width - w) / 2f, screen.Photo != null ? s.Bottom - h - Theme.SF(6) : s.Y + (s.Height - h) / 2f, w, h);
                using (var b = new SolidBrush(Theme.Fade(Theme.Card, 0.96f))) g.FillRectangle(b, kr);
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.5f))) g.FillRectangle(b, kr.X, kr.Bottom - Theme.SF(3), kr.Width, Theme.SF(3));
                using (var pen = new Pen(Theme.Accent1, Theme.SF(1.4f))) g.DrawRectangle(pen, kr.X, kr.Y, kr.Width, kr.Height);
                Theme.DrawText(g, t, f, Theme.Text, kr);
            }
        }

        // ---------------- a moment of a run as a picture (for a GIF) ----------------

        /// <summary>
        /// The graph at one moment of a run, in a picture of this size: the block it's on, the words on the blocks, the wires it
        /// took. cam: the graph spot in the middle; k: the zoom (1 = 100%). words go in a line at the bottom.
        /// </summary>
        public Bitmap Shot(Size size, float k, PointF cam, int step, Dictionary<int, string> notes, Dictionary<long, int> counts, ClickEngine.FlowHop[] trail, string words)
        {
            int foot = 26;
            var oLens = lens; var oChips = chips; var oCounts = hopCounts; var oTrail = hopTrail;
            try
            {
                lens = FlowLens.Off;
                chips = notes ?? new Dictionary<int, string>();
                hopCounts = counts ?? new Dictionary<long, int>();
                hopTrail = trail ?? new ClickEngine.FlowHop[0];
                MapHops();
                return Render(size.Width, size.Height, k, size.Width / 2f - cam.X * k, (size.Height - foot) / 2f - cam.Y * k, step, g =>
                {
                    var fr = new Rectangle(0, size.Height - foot, size.Width, foot);
                    using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, fr);
                    float z0 = 1f / Theme.Scale;   // the same size on every computer
                    Theme.DrawText(g, words, Theme.F(12f * z0, true), Theme.Text, new RectangleF(10, fr.Y, size.Width - 130, foot), StringAlignment.Near);
                    Theme.DrawText(g, "Autoclicker", Theme.F(12f * z0, true), Theme.Muted, new RectangleF(size.Width - 110, fr.Y, 100, foot), StringAlignment.Far);
                });
            }
            finally { lens = oLens; chips = oChips; hopCounts = oCounts; hopTrail = oTrail; MapHops(); }
        }

        /// <summary>The whole graph, frames and wire labels included (graph units).</summary>
        public RectangleF Whole { get { var b = AllBounds(); if (Vert) b.Height += 30; else b.Width += 70; return b; } }

        /// <summary>Draws the graph into a new picture, without what's picked, hovered or found.</summary>
        Bitmap Render(int w, int h, float k, float px, float py, int step, Action<Graphics> over)
        {
            var oz = z; var opx = panX; var opy = panY; var oTip = tipNode; var oHov = hovNode; var oWire = hovWire; var oFind = findQ;
            int oPick = picked, oActive = active;
            var oSel = sel.ToList();
            var bmp = new Bitmap(Math.Max(10, w), Math.Max(10, h));
            try
            {
                exporting = true;
                exportTrail = step != FlowGraph.None;
                exportArea = new Rectangle(0, 0, bmp.Width, bmp.Height);
                tipNode = null; hovNode = null; hovWire = null; findQ = "";
                picked = FlowGraph.None; active = step; sel.Clear();
                z = k / Theme.Scale;
                panX = px; panY = py;
                using (var g = Graphics.FromImage(bmp))
                {
                    Theme.Hi(g);
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    Scene(g, exportArea, false);
                    over(g);
                }
            }
            finally
            {
                exporting = exportTrail = false;
                z = oz; panX = opx; panY = opy; tipNode = oTip; hovNode = oHov; hovWire = oWire; findQ = oFind;
                picked = oPick; active = oActive;
                foreach (int x in oSel) sel.Add(x);
            }
            return bmp;
        }
        bool exportTrail;
    }
}
