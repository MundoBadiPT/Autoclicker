using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace AC
{
    // Writes GIFs and reads them back with a small reader of its own, pixel by pixel.
    static partial class Checks
    {
        class GifRead { public int W, H; public List<int[]> Frames = new List<int[]>(); public List<int> Cs = new List<int>(); }

        static GifRead ReadGif(byte[] d)
        {
            int p = 6;
            Func<int> u16 = () => { int v = d[p] | d[p + 1] << 8; p += 2; return v; };
            var g = new GifRead { W = u16(), H = u16() };
            p += 3;
            var pal = new int[256];
            for (int i = 0; i < 256; i++, p += 3) pal[i] = d[p] << 16 | d[p + 1] << 8 | d[p + 2];
            var now = new int[g.W * g.H];
            int clear = -1;
            while (d[p] != 0x3B)
            {
                if (d[p] == 0x21)
                {
                    bool gce = d[p + 1] == 0xF9;
                    if (gce) { clear = (d[p + 3] & 1) == 1 ? d[p + 6] : -1; g.Cs.Add(d[p + 4] | d[p + 5] << 8); }
                    p += 2;
                    while (d[p] != 0) p += d[p] + 1;
                    p++;
                    continue;
                }
                if (d[p++] != 0x2C) throw new Exception("not a GIF block at " + (p - 1));
                int x0 = u16(), y0 = u16(), w = u16(), h = u16();
                p++;
                int min = d[p++];
                var data = new List<byte>();
                while (d[p] != 0) { data.AddRange(d.Skip(p + 1).Take(d[p])); p += d[p] + 1; }
                p++;
                var px = Unpack(data.ToArray(), min, w * h);
                if (px.Count != w * h) throw new Exception("frame " + g.Frames.Count + " has " + px.Count + " of " + w * h + " pixels");
                for (int i = 0; i < px.Count; i++) if (px[i] != clear) now[(y0 + i / w) * g.W + x0 + i % w] = pal[px[i]];
                g.Frames.Add((int[])now.Clone());
            }
            Ok(p == d.Length - 1, "the file ends after its last frame");
            return g;
        }

        static List<byte> Unpack(byte[] d, int min, int want)
        {
            var res = new List<byte>();
            int reset = 1 << min, size = min + 1, bit = 0;
            var table = new List<byte[]>();
            Action clean = () => { table.Clear(); for (int i = 0; i < reset + 2; i++) table.Add(new[] { (byte)i }); size = min + 1; };
            clean();
            byte[] prev = null;
            while (bit + size <= d.Length * 8)
            {
                int c = 0;
                for (int i = 0; i < size; i++, bit++) c |= (d[bit >> 3] >> (bit & 7) & 1) << i;
                if (c == reset) { clean(); prev = null; continue; }
                if (c == reset + 1) return res;
                byte[] now = c < table.Count ? table[c] : prev.Concat(new[] { prev[0] }).ToArray();
                if (c > table.Count) throw new Exception("a code from nowhere");
                res.AddRange(now);
                if (prev != null && table.Count < 4096) table.Add(prev.Concat(new[] { now[0] }).ToArray());
                if (table.Count == 1 << size && size < 12) size++;
                prev = now;
            }
            throw new Exception("no end code");
        }

        static int[] Px(Bitmap b) { var r = new int[b.Width * b.Height]; for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) r[y * b.Width + x] = b.GetPixel(x, y).ToArgb() & 0xFFFFFF; return r; }

        static void Gif()
        {
            var r = new Random(3);
            foreach (var size in new[] { new Size(1, 1), new Size(7, 5), new Size(120, 90), new Size(333, 101) })
                foreach (int kind in new[] { 0, 1, 2 })
                {
                    // 0: a few flat colors, 1: many colors, 2: noise (packs badly, so the code table fills up)
                    var frames = new List<Bitmap>();
                    for (int f = 0; f < 5; f++)
                    {
                        var b = new Bitmap(f == 0 ? new Bitmap(size.Width, size.Height) : frames[f - 1]);
                        using (var g = Graphics.FromImage(b))
                        {
                            if (f == 0) g.Clear(Color.FromArgb(20, 22, 30));
                            if (f != 3) using (var br = new SolidBrush(Color.FromArgb(r.Next(256), r.Next(256), r.Next(256)))) g.FillRectangle(br, r.Next(size.Width), r.Next(size.Height), 1 + r.Next(size.Width), 1 + r.Next(size.Height));
                        }
                        if (kind == 1 && f == 0) for (int x = 0; x < b.Width; x++) for (int y = 0; y < b.Height; y++) b.SetPixel(x, y, Color.FromArgb(x * 255 / b.Width, y * 255 / b.Height, 90));
                        if (kind == 2 && f != 3) for (int x = 0; x < b.Width; x++) for (int y = 0; y < b.Height; y++) b.SetPixel(x, y, Color.FromArgb(r.Next(4) * 85, r.Next(4) * 85, r.Next(4) * 85));
                        frames.Add(b);
                    }
                    string what = size.Width + "x" + size.Height + " kind " + kind;
                    var ms = new MemoryStream();
                    int wrote;
                    var gif = new GifWriter(ms, size.Width, size.Height, frames);
                    using (gif) foreach (var f in frames) gif.Add(f, 100);
                    wrote = gif.Frames;
                    var back = ReadGif(ms.ToArray());
                    Same(back.Frames.Count, wrote, "frames in " + what);
                    Same(back.Cs.Sum(), 50, "how long it plays, " + what);
                    var shown = new List<int[]>();
                    for (int i = 0; i < back.Frames.Count; i++) for (int k = 0; k < back.Cs[i]; k += 10) shown.Add(back.Frames[i]);
                    int worst = 0;
                    for (int f = 0; f < 5 && shown.Count == 5; f++)
                    {
                        var a = Px(frames[f]);
                        for (int i = 0; i < a.Length; i++) for (int s = 0; s < 24; s += 8) worst = Math.Max(worst, Math.Abs((a[i] >> s & 255) - (shown[f][i] >> s & 255)));
                    }
                    Ok(worst <= (kind == 1 ? 40 : 0), "colors in " + what + " are off by " + worst);
                }
        }
    }
}
