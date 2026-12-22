using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Full-screen "pick a spot" mode: freezes a dimmed screenshot, shows crosshair lines
    /// and a magnifier so the user can click the exact pixel.
    /// </summary>
    class PickOverlay : Form
    {
        readonly Bitmap shot, dark;
        readonly Rectangle vs;
        Point mouse = new Point(-1000, -1000);
        Point? result;
        readonly List<Point> markers = new List<Point>();   // screen coords, shown as numbered dots
        readonly List<Point> added = new List<Point>();
        int highlight = -1;
        bool multi;
        string hint = "Click the spot you want to auto-click.     Esc to cancel";

        /// <summary>Pick one spot. Existing sequence points (if any) are shown for reference.</summary>
        public static Point? Pick(string hint = null, IList<Point> show = null, int highlight = -1)
        {
            using (var f = new PickOverlay())
            {
                if (hint != null) f.hint = hint;
                if (show != null) f.markers.AddRange(show);
                f.highlight = highlight;
                f.ShowDialog();
                return f.result;
            }
        }

        // ---- region mode (capture an image / choose a search area)
        bool region, allowPoint;
        Point? dragStart;
        Rectangle sel = Rectangle.Empty;      // client coords
        Rectangle? regionResult;              // client coords

        /// <summary>Drag a box (or click once if allowed). Returns the box in screen coords; crop = that part of the screen.</summary>
        public static Rectangle? PickRegion(string hint, bool allowPoint, out Bitmap crop)
        {
            crop = null;
            using (var f = new PickOverlay())
            {
                f.region = true;
                f.allowPoint = allowPoint;
                f.hint = hint;
                f.ShowDialog();
                if (!f.regionResult.HasValue) return null;
                var r = f.regionResult.Value;
                crop = f.shot.Clone(r, PixelFormat.Format32bppArgb);
                r.Offset(f.vs.Left, f.vs.Top);
                return r;
            }
        }

        Rectangle Norm(Point a, Point b)
        {
            var r = Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
            r.Intersect(new Rectangle(0, 0, shot.Width, shot.Height));
            return r;
        }

        void InvalidateSel(Rectangle r)
        {
            if (r.IsEmpty) return;
            var big = r;
            big.Inflate(Theme.S(4), Theme.S(4));
            Invalidate(big);
            Invalidate(new Rectangle(r.X, r.Y - Theme.S(34), Theme.S(150), Theme.S(34)));
        }

        /// <summary>Click several spots in a row; returns them in order. Right-click, Enter or Esc finishes.</summary>
        public static List<Point> PickMany(IList<Point> existing, string hint = null)
        {
            using (var f = new PickOverlay())
            {
                f.multi = true;
                if (existing != null) f.markers.AddRange(existing);
                f.hint = hint ?? "Click each spot in order.     Right-click or Esc when done";
                f.ShowDialog();
                return f.added;
            }
        }

        /// <summary>
        /// Like <see cref="PickRegion"/>, but on a saved screen shot instead of the live screen: it's shown where it was
        /// (<paramref name="origin"/> = its top left corner on screen), the rest stays dark.
        /// </summary>
        public static Rectangle? PickRegionOn(Bitmap img, Point origin, string hint, out Bitmap crop)
        {
            crop = null;
            using (var f = new PickOverlay(img, origin))
            {
                f.region = true;
                f.allowPoint = true;
                f.hint = hint;
                f.ShowDialog();
                if (!f.regionResult.HasValue) return null;
                var r = f.regionResult.Value;
                crop = f.shot.Clone(r, PixelFormat.Format32bppArgb);
                r.Offset(f.vs.Left, f.vs.Top);
                return r;
            }
        }

        PickOverlay() : this(null, Point.Empty) { }

        PickOverlay(Bitmap from, Point origin)
        {
            vs = SystemInformation.VirtualScreen;
            shot = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(shot))
            {
                if (from == null) g.CopyFromScreen(vs.Left, vs.Top, 0, 0, vs.Size, CopyPixelOperation.SourceCopy);
                else
                {
                    g.Clear(Color.FromArgb(14, 15, 22));
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.DrawImage(from, new Rectangle(origin.X - vs.Left, origin.Y - vs.Top, from.Width, from.Height), 0, 0, from.Width, from.Height, GraphicsUnit.Pixel);
                }
            }
            dark = new Bitmap(shot);
            using (var g = Graphics.FromImage(dark))
            using (var b = new SolidBrush(Color.FromArgb(150, 8, 9, 14)))
                g.FillRectangle(b, 0, 0, vs.Width, vs.Height);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.Black;
            Cursor = Cursors.Cross;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = vs;
            Text = "Pick a spot";
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = vs;
            Activate();
            mouse = PointToClient(Cursor.Position);
            Invalidate();
        }

        int D { get { return Theme.S(140); } }

        Rectangle LoupeRect(Point m)
        {
            int d = D, gap = Theme.S(26), tag = Theme.S(34);
            int x = m.X + gap, y = m.Y + gap;
            if (x + d > Width - Theme.S(8)) x = m.X - gap - d;
            if (y + d + tag > Height - Theme.S(8)) y = m.Y - gap - d - tag;
            return new Rectangle(x, y, d, d + tag);
        }

        Rectangle HintRect()
        {
            var pb = Screen.PrimaryScreen.Bounds;
            int w = Theme.S(520), h = Theme.S(46);
            return new Rectangle(pb.X - vs.X + (pb.Width - w) / 2, pb.Y - vs.Y + Theme.S(28), w, h);
        }

        void InvalidateAround(Point m)
        {
            var lr = LoupeRect(m);
            lr.Inflate(Theme.S(6), Theme.S(6));
            Invalidate(lr);
            Invalidate(new Rectangle(0, m.Y - 1, Width, 3));
            Invalidate(new Rectangle(m.X - 1, 0, 3, Height));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            InvalidateAround(mouse);
            mouse = e.Location;
            InvalidateAround(mouse);
            if (region && dragStart.HasValue)
            {
                InvalidateSel(sel);
                sel = Norm(dragStart.Value, e.Location);
                InvalidateSel(sel);
            }
            base.OnMouseMove(e);
        }

        bool downHere;

        // Finish on mouse UP so the whole click is swallowed and never reaches the window underneath.
        protected override void OnMouseDown(MouseEventArgs e)
        {
            downHere = true;
            if (region && e.Button == MouseButtons.Left) { dragStart = e.Location; sel = Rectangle.Empty; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!downHere) return;
            downHere = false;
            if (region)
            {
                if (e.Button != MouseButtons.Left) { Close(); return; }
                var r = dragStart.HasValue ? Norm(dragStart.Value, e.Location) : Rectangle.Empty;
                dragStart = null;
                if (r.Width < 4 && r.Height < 4)
                {
                    if (!allowPoint) { InvalidateSel(sel); sel = Rectangle.Empty; return; }
                    r = new Rectangle(e.X, e.Y, 1, 1);
                }
                regionResult = r;
                Close();
                return;
            }
            var pt = new Point(e.X + vs.Left, e.Y + vs.Top);
            if (multi)
            {
                if (e.Button == MouseButtons.Left)
                {
                    added.Add(pt);
                    markers.Add(pt);
                    Invalidate(MarkerRect(markers.Count - 1));
                    Invalidate(HintRect());
                }
                else Close();
                return;
            }
            if (e.Button == MouseButtons.Left) result = pt;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) Close();
            base.OnKeyDown(e);
        }

        Rectangle MarkerRect(int i)
        {
            var p = markers[i];
            int r = Theme.S(20);
            return new Rectangle(p.X - vs.Left - r, p.Y - vs.Top - r, r * 2, r * 2);
        }

        void DrawMarkers(Graphics g, Rectangle clip)
        {
            float r = Theme.SF(11);
            for (int i = 0; i < markers.Count; i++)
            {
                var mr = MarkerRect(i);
                if (!mr.IntersectsWith(clip)) continue;
                float cx = markers[i].X - vs.Left, cy = markers[i].Y - vs.Top;
                var body = new RectangleF(cx - r, cy - r, r * 2, r * 2);
                if (i == highlight)
                    using (var pen = new Pen(Color.White, Theme.SF(2.5f))) g.DrawEllipse(pen, cx - r - Theme.SF(5), cy - r - Theme.SF(5), (r + Theme.SF(5)) * 2, (r + Theme.SF(5)) * 2);
                using (var b = Theme.Grad(body, false)) g.FillEllipse(b, body);
                using (var pen = new Pen(Color.White, Theme.SF(1.5f))) g.DrawEllipse(pen, body);
                Theme.DrawText(g, (i + 1).ToString(), Theme.F(11f, true), Color.White, body);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var clip = e.ClipRectangle;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(dark, clip, clip, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;

            // crosshair lines
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
            {
                g.DrawLine(pen, 0, mouse.Y, Width, mouse.Y);
                g.DrawLine(pen, mouse.X, 0, mouse.X, Height);
            }

            Theme.Hi(g);

            // hint pill
            var hr = HintRect();
            if (hr.IntersectsWith(clip))
            {
                using (var p = Theme.Round(hr, hr.Height / 2f))
                using (var b = new SolidBrush(Color.FromArgb(240, Theme.Card)))
                using (var pen = new Pen(Theme.CardBorder, 1f))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                string h = hint;
                if (multi && added.Count > 0) h = added.Count + (added.Count == 1 ? " point added" : " points added") + ".     Right-click or Esc when done";
                Theme.DrawText(g, h, Theme.F(14f, true), Theme.Text, hr);
            }

            DrawMarkers(g, clip);

            // selection box: show the real (undimmed) screen inside it
            if (region && !sel.IsEmpty)
            {
                var c2 = Rectangle.Intersect(sel, clip);
                if (!c2.IsEmpty)
                {
                    var st = g.Save();
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(shot, c2, c2, GraphicsUnit.Pixel);
                    g.Restore(st);
                }
                Theme.Hi(g);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2))) g.DrawRectangle(pen, sel.X - 1, sel.Y - 1, sel.Width + 1, sel.Height + 1);
                var tag = new RectangleF(sel.X, sel.Y - Theme.SF(30), Theme.SF(110), Theme.SF(24));
                using (var p = Theme.Round(tag, tag.Height / 2f)) using (var b = new SolidBrush(Color.FromArgb(240, Theme.Card))) g.FillPath(b, p);
                Theme.DrawText(g, sel.Width + " × " + sel.Height, Theme.F(12f, true), Theme.Text, tag);
            }

            // magnifier
            var lr = LoupeRect(mouse);
            if (lr.IntersectsWith(clip) && !(region && dragStart.HasValue))
            {
                int d = D;
                var circle = new Rectangle(lr.X, lr.Y, d, d);
                const int px = 13; // source pixels shown across
                var src = new Rectangle(mouse.X - px / 2, mouse.Y - px / 2, px, px);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(circle);
                    var state = g.Save();
                    g.SetClip(path);
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (var b = new SolidBrush(Color.Black)) g.FillRectangle(b, circle);
                    g.DrawImage(shot, circle, src, GraphicsUnit.Pixel);
                    float cell = d / (float)px;
                    float c0 = circle.X + (px / 2) * cell, c1 = circle.Y + (px / 2) * cell;
                    using (var pen = new Pen(Color.FromArgb(220, 255, 255, 255), Theme.SF(1.5f)))
                        g.DrawRectangle(pen, c0, c1, cell, cell);
                    g.Restore(state);
                }
                Theme.Hi(g);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(3)))
                    g.DrawEllipse(pen, circle);

                var tag = new RectangleF(lr.X + d / 2f - Theme.SF(52), lr.Y + d + Theme.SF(8), Theme.SF(104), Theme.SF(24));
                using (var p = Theme.Round(tag, tag.Height / 2f))
                using (var b = new SolidBrush(Color.FromArgb(240, Theme.Card)))
                    g.FillPath(b, p);
                Theme.DrawText(g, (mouse.X + vs.Left) + ", " + (mouse.Y + vs.Top), Theme.F(12f, true), Theme.Text, tag);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { shot.Dispose(); dark.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>A click-through ripple that briefly marks a spot on screen.</summary>
    class Marker : Form
    {
        readonly Point center;
        readonly int size;
        int start;
        readonly Timer t = new Timer { Interval = 16 };

        readonly string label;

        public static void Ping(Point p, string label = null)
        {
            try { new Marker(p, label).Show(); } catch { }
        }

        Marker(Point p, string label)
        {
            center = p;
            this.label = label;
            size = Theme.S(96);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = new Rectangle(p.X - size / 2, p.Y - size / 2, size, size);
            t.Tick += (s, e) => Frame();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; // layered, transparent, toolwindow, noactivate, topmost
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            start = Environment.TickCount;
            t.Start();
            Frame();
        }

        void Frame()
        {
            float el = (Environment.TickCount - start) / 1000f;
            if (el > 1.25f) { t.Stop(); t.Dispose(); Close(); return; }
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float c = size / 2f;
                    for (int i = 0; i < 3; i++)
                    {
                        float ph = (el - i * 0.22f) / 0.75f;
                        if (ph < 0 || ph > 1) continue;
                        float r = Theme.SF(8) + ph * (c - Theme.SF(10));
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, 1 - ph), Theme.SF(3)))
                            g.DrawEllipse(pen, c - r, c - r, r * 2, r * 2);
                    }
                    float fade = el > 0.95f ? Math.Max(0, 1 - (el - 0.95f) / 0.3f) : 1f;
                    float dr = Theme.SF(label == null ? 6 : 11);
                    using (var b = new SolidBrush(Theme.Fade(Color.White, fade))) g.FillEllipse(b, c - dr - 2, c - dr - 2, dr * 2 + 4, dr * 2 + 4);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, fade))) g.FillEllipse(b, c - dr, c - dr, dr * 2, dr * 2);
                    if (label != null)
                    {
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        Theme.DrawText(g, label, Theme.F(11f, true), Theme.Fade(Color.White, fade), new RectangleF(c - dr, c - dr, dr * 2, dr * 2));
                    }
                }
                Native.SetLayeredBitmap(Handle, bmp, center.X - size / 2, center.Y - size / 2);
            }
        }
    }
}
