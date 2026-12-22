using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A window that draws the Aurora Glass backdrop: soft color glows behind see-through cards.</summary>
    public interface IGlassHost { }

    /// <summary>A glass window with its own panels and lines, drawn into the backdrop so they show behind everything on it.</summary>
    public interface IGlassScene : IGlassHost { void PaintScene(Graphics g, Size s); }

    /// <summary>
    /// WinForms controls can't be truly see-through, so every control in a glass window paints its own piece
    /// of one shared background picture (the theme color plus its glows), then the frosted fill of any card
    /// it sits on. The pieces line up, so the window looks like one layer of glass over light.
    /// </summary>
    public static class Backdrop
    {
        class Cache { public Bitmap Bmp; public Size Size; public int Key; }
        static readonly ConditionalWeakTable<Form, Cache> caches = new ConditionalWeakTable<Form, Cache>();

        static int Key()
        {
            unchecked
            {
                int k = Theme.Bg.ToArgb();
                k = k * 31 + Theme.Glow1.ToArgb();
                k = k * 31 + Theme.Glow2.ToArgb();
                k = k * 31 + Theme.Glow3.ToArgb();
                k = k * 31 + Theme.Accent1.ToArgb();
                k = k * 31 + Theme.Accent2.ToArgb();
                k = k * 31 + Theme.Scale.GetHashCode();
                return k;
            }
        }

        /// <summary>True when this control is in a glass window (and its back is the page or a card).</summary>
        public static bool Active(Control c)
        {
            if (c == null || c.IsDisposed) return false;
            if (c.BackColor != Theme.Bg && c.BackColor != Theme.Card) return false;
            return Host(c) != null;
        }

        static Form Host(Control c)
        {
            var f = c as Form ?? c.FindForm();
            return f is IGlassHost && f.ClientSize.Width > 0 && f.ClientSize.Height > 0 ? f : null;
        }

        static Bitmap For(Form f)
        {
            Cache cache;
            if (!caches.TryGetValue(f, out cache))
            {
                caches.Add(f, cache = new Cache());
                var made = cache;
                f.Disposed += (s, e) => { if (made.Bmp != null) made.Bmp.Dispose(); made.Bmp = null; };   // as big as the window: don't wait for .NET to find it
            }
            int key = Key();
            if (cache.Bmp == null || cache.Size != f.ClientSize || cache.Key != key)
            {
                if (cache.Bmp != null) cache.Bmp.Dispose();
                cache.Bmp = Render(f.ClientSize);
                var scene = f as IGlassScene;
                if (scene != null)
                    using (var g = Graphics.FromImage(cache.Bmp)) { Theme.Hi(g); scene.PaintScene(g, f.ClientSize); }
                cache.Size = f.ClientSize;
                cache.Key = key;
            }
            return cache.Bmp;
        }

        /// <summary>The theme color with three soft glows, sized for a window.</summary>
        public static Bitmap Render(Size s)
        {
            // this kind of bitmap is drawn many times faster, and every control's background comes from it
            var bmp = new Bitmap(Math.Max(1, s.Width), Math.Max(1, s.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Theme.Bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float w = s.Width, h = s.Height, u = Math.Max(w, h) / 760f;
                // placed like the design: top-left, right side, bottom middle
                Glow(g, w * 0.12f, h * 0.12f, 270 * u, Theme.Glow1);
                Glow(g, w * 0.92f, h * 0.66f, 300 * u, Theme.Glow2);
                Glow(g, w * 0.46f, h * 1.06f, 250 * u, Theme.Glow3);
            }
            return bmp;
        }

        /// <summary>A small preview of a theme's backdrop (for the theme picker), filling a rounded box.</summary>
        internal static void Preview(Graphics g, GraphicsPath shape, RectangleF r, Theme.ThemeSet t)
        {
            var st = g.Save();
            g.SetClip(shape, CombineMode.Intersect);
            using (var b = new SolidBrush(t.Bg)) g.FillRectangle(b, r);
            float u = Math.Max(r.Width, r.Height) / 760f * 2.2f;
            Glow(g, r.X + r.Width * 0.12f, r.Y + r.Height * 0.12f, 270 * u, t.Glow1);
            Glow(g, r.X + r.Width * 0.92f, r.Y + r.Height * 0.66f, 300 * u, t.Glow2);
            Glow(g, r.X + r.Width * 0.46f, r.Y + r.Height * 1.06f, 250 * u, t.Glow3);
            g.Restore(st);
        }

        static void Glow(Graphics g, float cx, float cy, float r, Color c)
        {
            if (c.A == 0 || r < 1) return;
            using (var p = new GraphicsPath())
            {
                p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                using (var b = new PathGradientBrush(p))
                {
                    b.CenterPoint = new PointF(cx, cy);
                    b.CenterColor = c;
                    b.SurroundColors = new[] { Color.FromArgb(0, c.R, c.G, c.B) };
                    // like a CSS radial gradient that fades out by 65%: soft, with no visible edge
                    b.Blend = new Blend
                    {
                        Positions = new[] { 0f, 0.35f, 0.6f, 0.8f, 1f },
                        Factors = new[] { 0f, 0.18f, 0.5f, 0.82f, 1f }
                    };
                    g.FillPath(b, p);
                }
            }
        }

        /// <summary>
        /// Paints the backdrop behind a control: its piece of the window's glows, then the frosted
        /// fill of every card it sits in. Returns false when the control isn't in a glass window
        /// (the caller then clears with its BackColor, as before).
        /// </summary>
        public static bool Paint(Graphics g, Control c)
        {
            if (!Active(c)) return false;
            var f = Host(c);
            Point o;
            try { o = f == c ? Point.Empty : f.PointToClient(c.PointToScreen(Point.Empty)); }
            catch { return false; }
            var bmp = For(f);

            var im = g.InterpolationMode;
            var pm = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            // Windows GDI+ squeezes the picture when the source rectangle runs past the bitmap
            // (a card half below the window, a scrolled page), so draw only the part inside it.
            var src = Rectangle.Intersect(new Rectangle(o.X, o.Y, c.Width, c.Height), new Rectangle(Point.Empty, bmp.Size));
            if (src.Width < c.Width || src.Height < c.Height)
                using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, 0, 0, c.Width, c.Height);
            if (src.Width > 0 && src.Height > 0)
                g.DrawImage(bmp, new Rectangle(src.X - o.X, src.Y - o.Y, src.Width, src.Height), src, GraphicsUnit.Pixel);
            g.InterpolationMode = im;
            g.PixelOffsetMode = pm;

            // the frosted fill of each card around it (outermost first)
            var cards = new System.Collections.Generic.List<Card>();
            for (Control p = c; p != null && p != f; p = p.Parent)
            {
                var card = p as Card;
                if (card != null) cards.Insert(0, card);
            }
            foreach (var card in cards)
            {
                Point co = card == c ? Point.Empty : c.PointToClient(card.PointToScreen(Point.Empty));
                var st = g.Save();
                g.TranslateTransform(co.X, co.Y);
                card.PaintGlass(g);
                g.Restore(st);
            }
            return true;
        }

        /// <summary>
        /// Windows copies a moved child window's old pixels to its new spot, so a moved card or
        /// page would keep showing the glows from where it was. Repaint whatever moves, and
        /// everything on it, instead. Call once with the glass window.
        /// </summary>
        public static void Track(Control root)
        {
            root.ControlAdded -= OnAdded;
            root.ControlAdded += OnAdded;
            foreach (Control c in root.Controls) Hook(c);
        }

        static void Hook(Control c)
        {
            c.Move -= OnMoved;
            c.Move += OnMoved;
            Track(c);
        }

        static void OnAdded(object s, ControlEventArgs e) { Hook(e.Control); }

        static void OnMoved(object s, EventArgs e)
        {
            var c = (Control)s;
            if (!c.IsDisposed && c.IsHandleCreated && Host(c) != null) c.Invalidate(true);
        }
    }
}
