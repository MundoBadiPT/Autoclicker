using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
    /// <summary>
    /// What your screen looked like while a macro played, for the Circuit tab's rewind: small pictures, a few a second.
    /// They stay in memory (never in a file, never sent anywhere) and never take more than <see cref="MaxBytes"/>:
    /// a long run keeps fewer pictures of what's long ago.
    /// </summary>
    class FlowFilm
    {
        public const int EveryMs = 400, WideOne = 640, WideMost = 1200, MaxBytes = 16 * 1024 * 1024;

        class Frame { public double At; public byte[] Jpg; }

        readonly List<Frame> frames = new List<Frame>();
        long bytes;
        /// <summary>The part of the desktop in the pictures (all screens together).</summary>
        public readonly Rectangle Area;
        public readonly Size Size;

        public FlowFilm(Rectangle area, int screens)
        {
            Area = area;
            int w = Math.Min(Math.Max(1, area.Width), Math.Min(WideMost, WideOne * Math.Max(1, screens)));
            Size = new Size(w, Math.Max(1, (int)Math.Round(w * (double)area.Height / Math.Max(1, area.Width))));
        }

        public int Count { get { lock (frames) return frames.Count; } }
        public long Bytes { get { lock (frames) return bytes; } }

        /// <summary>Adds a picture. The same picture as the last one isn't kept twice.</summary>
        public void Add(double at, byte[] jpg)
        {
            lock (frames)
            {
                var last = frames.Count == 0 ? null : frames[frames.Count - 1];
                if (last != null && (at < last.At || (last.Jpg.Length == jpg.Length && last.Jpg.SequenceEqual(jpg)))) return;
                frames.Add(new Frame { At = at, Jpg = jpg });
                bytes += jpg.Length;
                if (bytes > MaxBytes) Thin();
            }
        }

        /// <summary>Full: every second picture of the older half goes (so the newest part keeps every moment).</summary>
        void Thin()
        {
            int half = Math.Max(2, frames.Count / 2);
            var keep = new List<Frame>(frames.Count);
            for (int i = 0; i < frames.Count; i++) if (i >= half || i % 2 == 0) keep.Add(frames[i]);
            frames.Clear();
            frames.AddRange(keep);
            bytes = frames.Sum(f => (long)f.Jpg.Length);
        }

        /// <summary>Which picture shows a moment: the last one taken by then (-1: there's none yet).</summary>
        public int IndexAt(double ms)
        {
            lock (frames)
            {
                int lo = 0, hi = frames.Count - 1;
                if (hi < 0) return -1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (frames[mid].At <= ms) lo = mid; else hi = mid - 1;
                }
                return lo;
            }
        }

        // the one picture that shows now, ready to draw
        Bitmap shown; int shownAt = -1;

        /// <summary>The picture at a moment (null: none). It belongs to the film: don't dispose it.</summary>
        public Bitmap At(double ms)
        {
            int i = IndexAt(ms);
            if (i < 0) return null;
            if (i == shownAt && shown != null) return shown;
            byte[] jpg;
            lock (frames) { if (i >= frames.Count) return null; jpg = frames[i].Jpg; }
            Bitmap b;
            try { using (var ms1 = new MemoryStream(jpg)) using (var im = Image.FromStream(ms1)) b = new Bitmap(im); }
            catch (Exception ex) { Log.Error(ex, "a picture of the run"); return null; }
            LetGo();
            shown = b; shownAt = i;
            return shown;
        }

        /// <summary>Lets go of the picture that's ready to draw (the film itself can still be played).</summary>
        public void LetGo()
        {
            if (shown != null) shown.Dispose();
            shown = null; shownAt = -1;
        }

        // ---------------- taking the pictures ----------------

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int x1, int y1, int w1, int h1, int rop);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
        const int Halftone = 4, SrcCopy = 0x00CC0020;

        /// <summary>
        /// Takes pictures until <paramref name="going"/> says the run is over. clock: the run's own time (ms). game: a run in the
        /// background works in this window, which may be covered (zero: the screen).
        /// </summary>
        public void Record(Func<bool> going, Func<bool> paused, Func<double> clock, IntPtr game)
        {
            ImageFinder.BgWindow = game;
            var jpeg = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (jpeg == null) return;
            int failed = 0;
            try
            {
                using (var bmp = new Bitmap(Size.Width, Size.Height, PixelFormat.Format24bppRgb))
                using (var opt = new EncoderParameters(1))
                using (opt.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 55L))
                    while (going() && failed < 10)   // a locked screen can't be seen: after a few tries there's no point
                    {
                        if (!paused())
                        {
                            double at = clock();
                            if (Shoot(bmp, game))
                            {
                                failed = 0;
                                using (var ms = new MemoryStream(48 * 1024)) { bmp.Save(ms, jpeg, opt); Add(at, ms.ToArray()); }
                            }
                            else failed++;
                        }
                        for (int t = 0; t < EveryMs && going(); t += 50) Thread.Sleep(50);
                    }
            }
            finally { ImageFinder.LeaveWindow(); }
        }

        bool Shoot(Bitmap bmp, IntPtr game)
        {
            using (var g = Graphics.FromImage(bmp))
            {
                if (game != IntPtr.Zero)
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.ScaleTransform(bmp.Width / (float)Area.Width, bmp.Height / (float)Area.Height);
                    return ImageFinder.DrawGame(g, Area);
                }
                IntPtr from = GetDC(IntPtr.Zero);
                if (from == IntPtr.Zero) return false;
                try
                {
                    IntPtr to = g.GetHdc();
                    try
                    {
                        SetStretchBltMode(to, Halftone);
                        SetBrushOrgEx(to, 0, 0, IntPtr.Zero);
                        return StretchBlt(to, 0, 0, bmp.Width, bmp.Height, from, Area.X, Area.Y, Area.Width, Area.Height, SrcCopy);
                    }
                    finally { g.ReleaseHdc(to); }
                }
                finally { ReleaseDC(IntPtr.Zero, from); }
            }
        }
    }
}
