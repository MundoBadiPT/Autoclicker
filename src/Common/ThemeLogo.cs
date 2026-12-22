using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace AC
{
    /// <summary>
    /// The app icon, drawn in code so it can take any colors: by default it follows the theme's accent,
    /// or you pick a preset or your own two colors. Same art as tools/make_icon.py (which makes the exe's icon).
    /// </summary>
    static partial class Theme
    {
        /// <summary>Your own icon colors (top, bottom), or null to follow the accent.</summary>
        public static Color[] IconColors = null;

        // the Purple accent draws the icon in these: the well-known one from before 2.0
        static readonly Color Logo1 = Color.FromArgb(124, 92, 255), Logo2 = Color.FromArgb(34, 193, 238);

        /// <summary>The two colors the icon is drawn in right now.</summary>
        public static void LogoColors(out Color top, out Color bottom)
        {
            if (IconColors != null && IconColors.Length == 2) { top = IconColors[0]; bottom = IconColors[1]; }
            else { top = Accent1; bottom = Accent2; }
            if (Same(top, Accents[0].A) && Same(bottom, Accents[0].B)) { top = Logo1; bottom = Logo2; }
        }

        /// <summary>True when the icon looks like the one in the exe (so shortcuts can keep the exe's own icon).</summary>
        // res/app.ico is the icon in Royal's gold (tools/make_icon.py)
        public static bool LogoIsShipped
        {
            get { Color a, b; LogoColors(out a, out b); var s = Accents[Get(SavedLook.Standard).Accent]; return Same(a, s.A) && Same(b, s.B); }
        }

        static bool Same(Color a, Color b) { return a.R == b.R && a.G == b.G && a.B == b.B; }

        /// <summary>The window and taskbar icon, in the current icon colors.</summary>
        public static Icon AppIcon()
        {
            try { return new Icon(new MemoryStream(IconFile(false))); }
            catch { return ShippedIcon(); }
        }

        /// <summary>The icon as a picture, in the current icon colors.</summary>
        public static Bitmap AppBitmap(int size)
        {
            Color a, b;
            LogoColors(out a, out b);
            return Logo(size, a, b);
        }

        static readonly Dictionary<int, byte[]> icoCache = new Dictionary<int, byte[]>();

        /// <summary>
        /// An .ico file in the current icon colors: every size (16 to 256 pixels, for shortcuts), or only the ones a
        /// window shows, which take a tenth of the time to draw.
        /// </summary>
        public static byte[] IconFile(bool all = true)
        {
            Color a, b;
            LogoColors(out a, out b);
            int key = (a.ToArgb() & 0xFFFFFF) ^ ((b.ToArgb() & 0xFFFFFF) * 31) ^ (all ? 1 << 30 : 0);
            byte[] ico;
            lock (icoCache) if (icoCache.TryGetValue(key, out ico)) return ico;
            ico = MakeIco(a, b, all ? IcoSizes : IcoSizes.Where(s => s <= (Dpi > 1.25f ? 64 : 48)).ToArray());
            lock (icoCache)
            {
                if (icoCache.Count > 20) icoCache.Clear();
                icoCache[key] = ico;
            }
            return ico;
        }

        /// <summary>A short name for the current icon colors, like "7c5cff-22c1ee" (used in file names).</summary>
        public static string LogoKey
        {
            get
            {
                Color a, b;
                LogoColors(out a, out b);
                return Hex(a) + "-" + Hex(b);
            }
        }

        static string Hex(Color c) { return (c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2")); }

        /// <summary>Draws the icon (rounded square in a top-left to bottom-right gradient, white cursor and click ripples, dark ones on light colors).</summary>
        public static Bitmap Logo(int size, Color top, Color bottom)
        {
            size = Math.Max(1, size);
            // draw big, then shrink: small icons come out as crisp as the ones made by make_icon.py
            int big = Math.Min(1024, Math.Max(64, size * 4));
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var master = DrawLogo(big, top, bottom))
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);   // no dark fringe at the edges
                    g.DrawImage(master, new Rectangle(0, 0, size, size), 0, 0, big, big, GraphicsUnit.Pixel, ia);
                }
            }
            return bmp;
        }

        // the art is laid out on a 1024 grid, like make_icon.py
        static readonly PointF[] ArrowGrid = { new PointF(0, 0), new PointF(0, 17), new PointF(4, 13), new PointF(7.2f, 20), new PointF(9.6f, 19), new PointF(6.6f, 12.2f), new PointF(12, 12.2f) };
        const float TipX = 378, TipY = 262, ArrowK = 27;

        static PointF[] Arrow(float dx, float dy)
        {
            var pts = new PointF[ArrowGrid.Length];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(TipX + ArrowGrid[i].X * ArrowK + dx, TipY + ArrowGrid[i].Y * ArrowK + dy);
            return pts;
        }

        static Bitmap DrawLogo(int n, Color top, Color bottom)
        {
            var bmp = new Bitmap(n, n, PixelFormat.Format32bppArgb);
            float k = n / 1024f;
            Color ink = InkOn(top, bottom) == Color.White ? Color.White : Color.FromArgb(46, 18, 78);   // deep violet on gold
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.ScaleTransform(k, k);

                // rounded square with the diagonal gradient (t = 0.55x + 0.45y, 0 at the top left corner of the grid)
                using (var p = new GraphicsPath())
                {
                    float x0 = 40, x1 = 984, d = 460;
                    p.AddArc(x0, x0, d, d, 180, 90);
                    p.AddArc(x1 - d, x0, d, d, 270, 90);
                    p.AddArc(x1 - d, x1 - d, d, d, 0, 90);
                    p.AddArc(x0, x1 - d, d, d, 90, 90);
                    p.CloseFigure();
                    using (var lg = new LinearGradientBrush(new PointF(0, 0), new PointF(0.55f * 2027.7f, 0.45f * 2027.7f), Opaque(top), Opaque(bottom)))
                    {
                        lg.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(lg, p);
                    }

                    // soft shadow under the cursor: drawn small and stretched, which blurs it
                    const int sn = 48;
                    using (var sh = new Bitmap(sn, sn, PixelFormat.Format32bppArgb))
                    {
                        using (var sg = Graphics.FromImage(sh))
                        {
                            sg.SmoothingMode = SmoothingMode.AntiAlias;
                            sg.ScaleTransform(sn / 1024f, sn / 1024f);
                            using (var b = new SolidBrush(ink == Color.White ? Color.FromArgb(110, Shade(bottom)) : Color.FromArgb(90, 255, 255, 255)))
                                sg.FillPolygon(b, Arrow(18, 26));
                        }
                        var clip = g.Clip;
                        g.SetClip(p);   // the shadow stays inside the square
                        using (var ia = new ImageAttributes())
                        {
                            ia.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(sh, new Rectangle(0, 0, 1024, 1024), 0, 0, sn, sn, GraphicsUnit.Pixel, ia);
                        }
                        g.Clip = clip;
                    }
                }

                // click ripples around the tip (PIL draws arc strokes inside their box, so the pen runs 15 in)
                foreach (var ring in new[] { new[] { 120f, 235f }, new[] { 196f, 150f } })
                {
                    float r = ring[0] - 15;
                    using (var pen = new Pen(Color.FromArgb((int)ring[1], ink), 30f) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
                        g.DrawArc(pen, TipX - r, TipY - r, r * 2, r * 2, 185, 80);
                }
                using (var b = new SolidBrush(ink)) g.FillPolygon(b, Arrow(0, 0));
            }
            return bmp;
        }

        static Color Opaque(Color c) { return Color.FromArgb(255, c.R, c.G, c.B); }

        /// <summary>A deep shade of the icon color for its shadow (the exe's icon uses a deep indigo).</summary>
        static Color Shade(Color c)
        {
            return Color.FromArgb(Math.Min(255, 8 + c.R / 8), Math.Min(255, 6 + c.G / 10), Math.Min(255, 24 + c.B / 5));
        }

        static readonly int[] IcoSizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

        /// <summary>Writes an .ico like make_icon.py: 32-bit frames, and the 256 one as PNG.</summary>
        static byte[] MakeIco(Color top, Color bottom, int[] sizes)
        {
            var frames = new List<byte[]>();
            foreach (int s in sizes)
                using (var im = Logo(s, top, bottom))
                {
                    if (s == 256)
                        using (var ms = new MemoryStream()) { im.Save(ms, ImageFormat.Png); frames.Add(ms.ToArray()); }
                    else frames.Add(BmpFrame(im));
                }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)frames.Count);
                int offset = 6 + 16 * frames.Count;
                for (int i = 0; i < frames.Count; i++)
                {
                    int s = sizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s)); w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(frames[i].Length); w.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var f in frames) w.Write(f);
                w.Flush();
                return ms.ToArray();
            }
        }

        static byte[] BmpFrame(Bitmap im)
        {
            int w = im.Width, h = im.Height;
            var data = im.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[w * 4 * h];
            try
            {
                for (int y = 0; y < h; y++)
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), px, y * w * 4, w * 4);
            }
            finally { im.UnlockBits(data); }
            int maskStride = ((w + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
                bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                for (int y = h - 1; y >= 0; y--) bw.Write(px, y * w * 4, w * 4);   // bottom-up rows, BGRA
                bw.Write(new byte[maskStride * h]);
                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
