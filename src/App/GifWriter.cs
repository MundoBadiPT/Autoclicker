using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace AC
{
    /// <summary>
    /// Writes an animated GIF that plays over and over. Made for drawings: one palette for all frames, and each frame only
    /// holds the part that changed, so a graph where one block lights up at a time stays small.
    /// </summary>
    class GifWriter : IDisposable
    {
        const byte Clear = 255;               // the palette's last place means "as it was"
        readonly Stream to;
        readonly int w, h;
        readonly int[] palette = new int[255];
        readonly int colors;
        readonly Dictionary<int, byte> near = new Dictionary<int, byte>();
        byte[] last;                          // the picture as it is now
        byte[] wait;                          // a frame not written yet (it may stay longer)
        int waitCs;
        /// <summary>Frames in the file.</summary>
        public int Frames { get; private set; }

        /// <param name="samples">A few pictures with the colors to expect (all of this size).</param>
        public GifWriter(Stream stream, int width, int height, IEnumerable<Bitmap> samples)
        {
            to = stream; w = width; h = height;
            var seen = new Dictionary<int, int>();
            foreach (var s in samples) foreach (int c in Pixels(s)) { int n; seen.TryGetValue(c, out n); seen[c] = n + 1; }
            colors = MakePalette(seen);
            Put("GIF89a");
            Put16(w); Put16(h);
            to.WriteByte(0xF7); to.WriteByte(0); to.WriteByte(0);   // 256 colors for all frames
            for (int i = 0; i < 256; i++) { int c = i < colors ? palette[i] : 0; to.WriteByte((byte)(c >> 16)); to.WriteByte((byte)(c >> 8)); to.WriteByte((byte)c); }
            to.WriteByte(0x21); to.WriteByte(0xFF); to.WriteByte(11); Put("NETSCAPE2.0"); to.WriteByte(3); to.WriteByte(1); Put16(0); to.WriteByte(0);   // for ever
        }

        void Put(string s) { foreach (char c in s) to.WriteByte((byte)c); }
        void Put16(int v) { to.WriteByte((byte)v); to.WriteByte((byte)(v >> 8)); }

        int[] Pixels(Bitmap b)
        {
            if (b.Width != w || b.Height != h) throw new ArgumentException("every frame has to be " + w + "x" + h);
            var px = new int[w * h];
            var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < h; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * w, w); }
            finally { b.UnlockBits(d); }
            for (int i = 0; i < px.Length; i++) px[i] &= 0xFFFFFF;
            return px;
        }

        /// <summary>The colors used most as they are, and for the rest the middle of groups of colors that look alike.</summary>
        int MakePalette(Dictionary<int, int> seen)
        {
            var order = seen.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
            int n = 0;
            int exact = order.Count <= 255 ? order.Count : 96;
            foreach (var kv in order.Take(exact)) palette[n++] = kv.Key;
            var rest = order.Skip(exact).ToArray();
            if (rest.Length == 0) return n;
            // cut the group with the widest spread in two until there are enough
            var groups = new List<KeyValuePair<int, int>[]> { rest };
            Func<KeyValuePair<int, int>[], int, int> spread = (g, s) => g.Max(c => (c.Key >> s) & 255) - g.Min(c => (c.Key >> s) & 255);
            Func<KeyValuePair<int, int>[], double> worth = g => g.Length < 2 ? 0 : Math.Max(spread(g, 16), Math.Max(spread(g, 8), spread(g, 0))) * Math.Sqrt(g.Sum(c => (double)c.Value));
            var value = new List<double> { worth(rest) };
            while (n + groups.Count < 255)
            {
                int k = value.IndexOf(value.Max());
                if (value[k] <= 0) break;
                var g = groups[k];
                int s = new[] { 16, 8, 0 }.OrderByDescending(x => spread(g, x)).First();
                g = g.OrderBy(c => (c.Key >> s) & 255).ToArray();
                long half = g.Sum(c => (long)c.Value) / 2, sum = 0;
                int cut = 0;
                while (cut < g.Length - 1 && (cut == 0 || sum + g[cut].Value <= half)) sum += g[cut++].Value;
                var a = g.Take(cut).ToArray(); var b = g.Skip(cut).ToArray();
                groups[k] = a; value[k] = worth(a);
                groups.Add(b); value.Add(worth(b));
            }
            foreach (var g in groups)
            {
                double all = g.Sum(c => (double)c.Value);
                Func<int, int> mid = s => (int)Math.Round(g.Sum(c => ((c.Key >> s) & 255) * (double)c.Value) / all);
                palette[n++] = mid(16) << 16 | mid(8) << 8 | mid(0);
            }
            return n;
        }

        byte Near(int c)
        {
            byte r;
            if (near.TryGetValue(c, out r)) return r;
            int best = int.MaxValue;
            for (int i = 0; i < colors; i++)
            {
                int p = palette[i], dr = ((p >> 16) & 255) - ((c >> 16) & 255), dg = ((p >> 8) & 255) - ((c >> 8) & 255), db = (p & 255) - (c & 255);
                int d = dr * dr * 3 + dg * dg * 6 + db * db;
                if (d < best) { best = d; r = (byte)i; }
            }
            return near[c] = r;
        }

        /// <summary>Adds a picture that shows for ms. The same picture again only makes it stay longer.</summary>
        public void Add(Bitmap frame, int ms)
        {
            var px = Pixels(frame);
            var ix = new byte[px.Length];
            int lastC = -1; byte lastI = 0;
            for (int i = 0; i < px.Length; i++) { if (px[i] != lastC) { lastC = px[i]; lastI = Near(lastC); } ix[i] = lastI; }
            int cs = Math.Max(2, (int)Math.Round(ms / 10.0));
            if (wait != null && Same(wait, ix) && waitCs + cs < 60000) { waitCs += cs; return; }
            Flush();
            wait = ix; waitCs = cs;
        }

        static bool Same(byte[] a, byte[] b) { for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        void Flush()
        {
            if (wait == null) return;
            int x0 = 0, y0 = 0, x1 = w - 1, y1 = h - 1;
            if (last != null)
            {
                x0 = w; y0 = h; x1 = y1 = -1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (last[y * w + x] != wait[y * w + x]) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 < 0) x0 = y0 = x1 = y1 = 0;   // nothing changed: a dot, for the time
            }
            to.WriteByte(0x21); to.WriteByte(0xF9); to.WriteByte(4);
            to.WriteByte((byte)(1 << 2 | (last != null ? 1 : 0)));   // leave it there; the last color is see-through
            Put16(waitCs); to.WriteByte(Clear); to.WriteByte(0);
            to.WriteByte(0x2C); Put16(x0); Put16(y0); Put16(x1 - x0 + 1); Put16(y1 - y0 + 1); to.WriteByte(0);
            var part = new byte[(x1 - x0 + 1) * (y1 - y0 + 1)];
            int k = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) { int i = y * w + x; part[k++] = last != null && last[i] == wait[i] ? Clear : wait[i]; }
            Squeeze(part);
            last = wait; wait = null;
            Frames++;
        }

        // LZW, the way GIF packs a picture: codes of 9 to 12 bits, in chunks of up to 255 bytes
        void Squeeze(byte[] px)
        {
            const int Reset = 256, End = 257;
            to.WriteByte(8);
            var chunk = new byte[255]; int chunkN = 0;
            int bits = 0, bitN = 0, size = 9, next = 258;
            var table = new Dictionary<int, int>(8192);
            Action<int> code = c =>
            {
                bits |= c << bitN; bitN += size;
                while (bitN >= 8)
                {
                    chunk[chunkN++] = (byte)bits; bits >>= 8; bitN -= 8;
                    if (chunkN == 255) { to.WriteByte(255); to.Write(chunk, 0, 255); chunkN = 0; }
                }
            };
            code(Reset);
            int at = px[0];
            for (int i = 1; i < px.Length; i++)
            {
                int key = at << 8 | px[i], c;
                if (table.TryGetValue(key, out c)) { at = c; continue; }
                code(at);
                if (next < 4096)
                {
                    table[key] = next++;
                    if (next > 1 << size && size < 12) size++;
                }
                else { code(Reset); table.Clear(); size = 9; next = 258; }
                at = px[i];
            }
            code(at);
            // the reader's table is one behind: it may already need the wider code
            if (next < 4096 && next + 1 > 1 << size && size < 12) size++;
            code(End);
            if (bitN > 0) chunk[chunkN++] = (byte)bits;
            if (chunkN > 0) { to.WriteByte((byte)chunkN); to.Write(chunk, 0, chunkN); }
            to.WriteByte(0);
        }

        /// <summary>Writes what's left and the end of the file (the stream stays open).</summary>
        public void Dispose() { Flush(); to.WriteByte(0x3B); to.Flush(); }
    }
}
