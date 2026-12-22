using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace AC
{
    /// <summary>An image (or single color) to look for on screen.</summary>
    class Template
    {
        public string Name, Path;
        public string Group = "";          // subfolder it lives in ("" = root). "Hidden" = archived.
        public int W, H;
        public int[] Px;          // ARGB, row-major
        public bool[] Opaque;
        public int OpaqueCount;
        public bool IsColor;      // 1x1 image = "find this color"
        /// <summary>Also look for it drawn smaller or bigger (its picture's "Any size" option).</summary>
        public bool AnySize;
        Template[] sizes;
        /// <summary>
        /// Sizes tried after the real one, closest first, from 80% to 125%. Bigger pictures need finer steps
        /// (a picture 3% off size drifts 1.5 pixels at its edges when it's 100 pixels wide).
        /// </summary>
        public static float[] SizeSteps(int w, int h)
        {
            float step = Math.Max(0.02f, Math.Min(0.05f, 3f / Math.Max(1, Math.Max(w, h))));
            var list = new List<float>();
            for (int i = 1; ; i++)
            {
                float lo = 1 - i * step, hi = 1 + i * step;
                bool any = false;
                if (lo >= 0.8f - 1e-4f) { list.Add(lo); any = true; }
                if (hi <= 1.25f + 1e-4f) { list.Add(hi); any = true; }
                if (!any) break;
            }
            if (!list.Any(k => Math.Abs(k - 0.8f) < step / 2)) list.Add(0.8f);
            if (!list.Any(k => Math.Abs(k - 1.25f) < step / 2)) list.Add(1.25f);
            return list.ToArray();
        }

        /// <summary>The picture resized to each of <see cref="SizeSteps"/> (made once, the first time it's needed).</summary>
        public Template[] Sizes()
        {
            var s = sizes;
            if (s != null) return s;
            var list = new List<Template>();
            foreach (float k in SizeSteps(W, H))
            {
                int w = (int)Math.Round(W * k), h = (int)Math.Round(H * k);
                if (w < 4 || h < 4 || (w == W && h == H)) continue;
                var t = ResizedTo(w, h);
                if (t != null) list.Add(t);
            }
            return sizes = list.ToArray();
        }

        /// <summary>How much this copy was resized for the run (1 = as captured): see <see cref="Scaled"/>.</summary>
        public float RunScale = 1f;

        /// <summary>
        /// A copy resized by <paramref name="k"/> for one run, when the game is drawn at another size than when the picture
        /// was captured (another screen, a bigger window). Null if it gets too small.
        /// </summary>
        public Template Scaled(float k)
        {
            if (IsColor || Math.Abs(k - 1) < 0.01f) return this;
            int w = (int)Math.Round(W * k), h = (int)Math.Round(H * k);
            if (w < 4 || h < 4) return null;
            var t = ResizedTo(w, h);
            if (t == null) return null;
            t.AnySize = AnySize; t.Group = Group; t.Thumb = Thumb; t.Big = Big; t.Stamp = Stamp; t.Len = Len;
            t.RunScale = RunScale * k;
            return t;
        }

        Template ResizedTo(int w, int h)
        {
            {
                var t = new Template { Name = Name, Path = Path, W = w, H = h, Px = new int[w * h] };
                // resized the way games and Windows scale things (smooth), so edges blend like on screen
                using (var src = new Bitmap(W, H, PixelFormat.Format32bppArgb))
                using (var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    var sd = src.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    for (int y = 0; y < H; y++) System.Runtime.InteropServices.Marshal.Copy(Px, y * W, sd.Scan0 + y * sd.Stride, W);
                    src.UnlockBits(sd);
                    using (var g = Graphics.FromImage(dst))
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);   // no faded edge
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, W, H, GraphicsUnit.Pixel, ia);
                    }
                    var dd = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(dd.Scan0 + y * dd.Stride, t.Px, y * w, w);
                    dst.UnlockBits(dd);
                }
                IgnoreEdges(t);
                t.Prepare();
                t.IsColor = false;
                return t.Anchors != null && t.Anchors.Length > 0 ? t : null;
            }
        }
        public int Color;
        public Bitmap Thumb;      // for lists and pickers
        public Bitmap Big;        // for the Image tab's picture grid (never larger than the picture itself)
        public DateTime Stamp;    // file time and size when loaded: unchanged files aren't loaded again
        public long Len;
        public struct Anchor { public int Dx, Dy, C; }
        public Anchor[] Anchors;
        public int[] DetailIdx, BgIdx;   // pixels that stand out from the background vs. background pixels

        public static string Folder
        {
            get { return AppInfo.ImagesDir; }
        }

        public const string HiddenGroup = "Hidden";

        /// <summary>Immediate subfolder names under the Images folder (Hidden last if present).</summary>
        public static List<string> Groups() { return SubFolders(""); }

        /// <summary>Folders can hold folders, like on your PC. This deep at most.</summary>
        public const int MaxDepth = 6;

        /// <summary>The Hidden folder, or a folder inside it.</summary>
        public static bool IsHidden(string group)
        {
            return group == HiddenGroup || (group ?? "").StartsWith(HiddenGroup + "\\", StringComparison.Ordinal);
        }

        /// <summary>A folder's full path on disk ("" = the Images folder itself).</summary>
        public static string DirOf(string group)
        {
            return string.IsNullOrEmpty(group) ? Folder : System.IO.Path.Combine(Folder, group.Replace('\\', System.IO.Path.DirectorySeparatorChar));
        }

        /// <summary>The folder a folder sits in ("" for top-level ones).</summary>
        public static string ParentOf(string group)
        {
            int i = (group ?? "").LastIndexOf('\\');
            return i < 0 ? "" : group.Substring(0, i);
        }

        /// <summary>A folder's own name (its last part).</summary>
        public static string NameOf(string group)
        {
            int i = (group ?? "").LastIndexOf('\\');
            return i < 0 ? group ?? "" : group.Substring(i + 1);
        }

        /// <summary>The same folder, or one inside it.</summary>
        public static bool IsInside(string group, string folder)
        {
            group = group ?? "";
            if (string.IsNullOrEmpty(folder)) return true;
            return string.Equals(group, folder, StringComparison.OrdinalIgnoreCase)
                || group.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The folders right inside a folder, by name, as paths like "Farm\\Trees" ("" = the top).</summary>
        public static List<string> SubFolders(string group)
        {
            var list = new List<string>();
            try
            {
                Directory.CreateDirectory(Folder);
                string dir = DirOf(group);
                if (!Directory.Exists(dir)) return list;
                foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    string n = System.IO.Path.GetFileName(d);
                    list.Add(string.IsNullOrEmpty(group) ? n : group + "\\" + n);
                }
            }
            catch { }
            return list;
        }

        /// <summary>Every folder (not Hidden), parents before the folders inside them.</summary>
        public static List<string> AllFolders()
        {
            var list = new List<string>();
            Action<string, int> walk = null;
            walk = (g, depth) =>
            {
                if (depth > MaxDepth) return;
                foreach (var s in SubFolders(g))
                {
                    if (IsHidden(s)) continue;
                    list.Add(s);
                    walk(s, depth + 1);
                }
            };
            walk("", 1);
            return list;
        }

        static readonly string[] Exts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

        /// <summary>All pictures. Ones in <paramref name="reuse"/> whose file didn't change are kept as they are (no reload).</summary>
        public static List<Template> LoadAll(IEnumerable<Template> reuse = null)
        {
            var list = new List<Template>();
            var known = new Dictionary<string, Template>(StringComparer.OrdinalIgnoreCase);
            if (reuse != null) foreach (var t in reuse) if (t.Path != null && !known.ContainsKey(t.Path)) known[t.Path] = t;
            try
            {
                Directory.CreateDirectory(Folder);
                var found = new List<KeyValuePair<string, string>>();   // file, folder
                ListTree(Folder, "", 0, found);
                // New or changed pictures are read on all CPU cores at once (startup with many pictures was slow);
                // the list keeps the folder order either way.
                var slots = new Template[found.Count];
                var todo = new List<int>();
                for (int i = 0; i < found.Count; i++)
                {
                    string f = found[i].Key;
                    var fi = new FileInfo(f);
                    Template t;
                    if (known.TryGetValue(f, out t) && t.Stamp == fi.LastWriteTimeUtc && t.Len == fi.Length && t.Thumb != null) slots[i] = t;
                    else todo.Add(i);
                }
                if (todo.Count > 3)
                    System.Threading.Tasks.Parallel.ForEach(todo, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount)) },
                        i => slots[i] = LoadStamped(found[i].Key));
                else foreach (int i in todo) slots[i] = LoadStamped(found[i].Key);
                for (int i = 0; i < found.Count; i++)
                    if (slots[i] != null) { slots[i].Group = found[i].Value; list.Add(slots[i]); }
            }
            catch { }
            return list;
        }

        static Template LoadStamped(string f)
        {
            try
            {
                var fi = new FileInfo(f);
                var t = Load(f);
                if (t != null) { t.Stamp = fi.LastWriteTimeUtc; t.Len = fi.Length; }
                return t;
            }
            catch { return null; }
        }

        /// <summary>A folder's pictures, then the folders inside it (Hidden keeps only its own pictures, as before).</summary>
        static void ListTree(string dir, string group, int depth, List<KeyValuePair<string, string>> found)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    if (Exts.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())) found.Add(new KeyValuePair<string, string>(f, group));
            }
            catch { }
            if (depth >= MaxDepth || group == HiddenGroup) return;
            try
            {
                foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue;   // no loops through links
                    string n = System.IO.Path.GetFileName(d);
                    ListTree(d, group.Length == 0 ? n : group + "\\" + n, depth + 1, found);
                }
            }
            catch { }
        }

        /// <summary>
        /// A resized picture matches a picture drawn at a slightly different size well inside flat areas, but not
        /// on the edges between them (they move by a pixel). So the edges are left out of the comparison.
        /// </summary>
        static void IgnoreEdges(Template t)
        {
            int w = t.W, h = t.H;
            var edge = new bool[w * h];
            int kept = 0, solid = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int c = t.Px[y * w + x];
                    if (((c >> 24) & 255) < 128) continue;
                    solid++;
                    bool e = false;
                    for (int dy = -1; dy <= 1 && !e; dy++)
                        for (int dx = -1; dx <= 1 && !e; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if ((dx == 0 && dy == 0) || xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            if (!ImageFinder.SameColor(c, t.Px[yy * w + xx], 24)) e = true;
                        }
                    edge[y * w + x] = e;
                    if (!e) kept++;
                }
            if (kept < Math.Max(16, solid / 4)) return;   // nearly all edges (text, noise): keep it as it is
            for (int i = 0; i < edge.Length; i++) if (edge[i]) t.Px[i] &= 0x00FFFFFF;
        }

        public static Template Load(string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path); // don't lock the file
                using (var src = new Bitmap(new MemoryStream(bytes)))
                using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
                {
                    // Draw pixel for pixel. DrawImageUnscaled would resize by the file's DPI tag (72, 144...),
                    // so a picture made on a PC with other display scaling would never match.
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                        g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
                    }
                    var t = new Template { Name = System.IO.Path.GetFileNameWithoutExtension(path), Path = path, W = bmp.Width, H = bmp.Height };
                    var data = bmp.LockBits(new Rectangle(0, 0, t.W, t.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    t.Px = new int[t.W * t.H];
                    for (int y = 0; y < t.H; y++)
                        System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, t.Px, y * t.W, t.W);
                    bmp.UnlockBits(data);
                    t.Prepare();
                    t.Thumb = MakeThumb(bmp, Theme.S(36), Theme.S(36));
                    if (!t.IsColor) t.Big = MakeThumb(bmp, Math.Min(bmp.Width, Theme.S(124)), Math.Min(bmp.Height, Theme.S(52)), true);
                    return t;
                }
            }
            catch { return null; }
        }

        /// <summary>The middle of a picture, size x size pixels, ready to look for.</summary>
        public static Template Middle(Bitmap src, int size)
        {
            int w = Math.Min(size, src.Width), h = Math.Min(size, src.Height);
            var t = new Template { Name = "", Path = "", W = w, H = h, Px = new int[w * h] };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) t.Px[y * w + x] = src.GetPixel((src.Width - w) / 2 + x, (src.Height - h) / 2 + y).ToArgb() | unchecked((int)0xFF000000);
            t.Prepare();
            return t;
        }

        void Prepare()
        {
            Opaque = new bool[Px.Length];
            for (int i = 0; i < Px.Length; i++) { Opaque[i] = ((Px[i] >> 24) & 255) >= 128; if (Opaque[i]) OpaqueCount++; }
            if (OpaqueCount == 0)
            {
                // fully transparent: nothing to look for (listed, but never matches)
                Anchors = new Anchor[0]; DetailIdx = new int[0]; BgIdx = new int[0];
                return;
            }
            // a tiny picture is a "find this color" only if all its pixels are (nearly) the same color
            int first = Px[Array.IndexOf(Opaque, true)];
            IsColor = W * H <= 4;
            for (int i = 0; i < Px.Length && IsColor; i++)
                if (Opaque[i] && !ImageFinder.SameColor(Px[i], first, 12)) IsColor = false;
            if (IsColor) { Color = first; return; }

            // Background = the most common color. "Detail" pixels differ from it clearly (e.g. the "7" on a button).
            // Both groups must match separately, so a plain area with one bright spot can't pass as the target.
            var hist = new Dictionary<int, int>();
            for (int i = 0; i < Px.Length; i++)
            {
                if (!Opaque[i]) continue;
                int q = ((Px[i] >> 20) & 0xF) << 8 | ((Px[i] >> 12) & 0xF) << 4 | ((Px[i] >> 4) & 0xF);
                int c; hist.TryGetValue(q, out c); hist[q] = c + 1;
            }
            int bin = hist.OrderByDescending(kv => kv.Value).First().Key;
            long sr = 0, sg = 0, sb = 0; int sn = 0;
            for (int i = 0; i < Px.Length; i++)
            {
                if (!Opaque[i]) continue;
                int q = ((Px[i] >> 20) & 0xF) << 8 | ((Px[i] >> 12) & 0xF) << 4 | ((Px[i] >> 4) & 0xF);
                if (q != bin) continue;
                sr += (Px[i] >> 16) & 255; sg += (Px[i] >> 8) & 255; sb += Px[i] & 255; sn++;
            }
            int dr = (int)(sr / sn), dg = (int)(sg / sn), db = (int)(sb / sn);
            var det = new List<int>(); var bg = new List<int>();
            int best = -1, bestD = -1;
            for (int i = 0; i < Px.Length; i++)
            {
                if (!Opaque[i]) continue;
                int d = Math.Max(Math.Abs(((Px[i] >> 16) & 255) - dr), Math.Max(Math.Abs(((Px[i] >> 8) & 255) - dg), Math.Abs((Px[i] & 255) - db)));
                if (d > 48) det.Add(i); else bg.Add(i);
                if (d > bestD) { bestD = d; best = i; }
            }
            DetailIdx = det.ToArray();
            BgIdx = bg.ToArray();

            var list = new List<Anchor>();
            var used = new HashSet<int>();
            Action<int> add = i => { if (i >= 0 && used.Add(i)) list.Add(new Anchor { Dx = i % W, Dy = i / W, C = Px[i] }); };
            add(best);                                                    // most distinctive pixel first
            for (int k = 0; k < 10 && det.Count > 0; k++) add(det[(int)((k + 0.5) * det.Count / 10)]);
            int grid = 4;
            for (int gy = 0; gy < grid; gy++)
                for (int gx = 0; gx < grid; gx++)
                {
                    int x = (int)((gx + 0.5) * W / grid), y = (int)((gy + 0.5) * H / grid);
                    int i = y * W + x;
                    if (i >= 0 && i < Px.Length && Opaque[i]) add(i);
                }
            Anchors = list.ToArray();
        }

        /// <summary>The picture scaled to fit w × h. fit: the bitmap is only as big as the scaled picture.</summary>
        static Bitmap MakeThumb(Bitmap src, int bw, int bh, bool fit = false)
        {
            if (fit)
            {
                float k = Math.Min(bw / (float)src.Width, bh / (float)src.Height);
                bw = Math.Max(1, (int)Math.Round(src.Width * k));
                bh = Math.Max(1, (int)Math.Round(src.Height * k));
            }
            int size = Math.Min(bw, bh);
            var b = new Bitmap(bw, bh, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = (src.Width < size && src.Height < size)
                    ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor
                    : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                float s = Math.Min(bw / (float)src.Width, bh / (float)src.Height);
                float w = src.Width * s, h = src.Height * s;
                g.DrawImage(src, (bw - w) / 2f, (bh - h) / 2f, w, h);
            }
            return b;
        }

        public string Describe()
        {
            if (OpaqueCount == 0) return "Empty picture (fully transparent), can't be found";
            if (IsColor) return "Color  #" + (Color & 0xFFFFFF).ToString("X6");
            return W + " × " + H + " px image";
        }
    }

    /// <summary>Screen capture + fast template search. One instance per thread.</summary>
    sealed class ImageFinder : IDisposable
    {
        Bitmap buf;
        bool[] seen;

        /// <summary>After a find: how many of the picture's pixels matched there, in percent.</summary>
        public int LastScore;
        /// <summary>After a find: the size it was found at (1 = as captured; "Any size" pictures can be 0.8 to 1.25).</summary>
        public float LastSize = 1f;
        /// <summary>After a find: the picture at the size it was found, and its top left corner in the last screen shot.</summary>
        Template lastSized;
        Point lastCorner;

        // tolerance per color channel, and how many pixels may differ
        public static readonly int[] Tol = { 12, 28, 46 };
        public static readonly double[] Miss = { 0.01, 0.04, 0.08 };

        public void Dispose() { if (buf != null) buf.Dispose(); }

        // ---- In the background: pictures and colors come from the game window itself, so it can be
        // covered by other windows (not minimized). Zero: from the screen, as usual. Set per run thread.
        [ThreadStatic] public static IntPtr BgWindow;
        [ThreadStatic] static Bitmap winBuf;

        /// <summary>From now on this thread sees the screen again, and lets go of the picture of the window (as big as the window).</summary>
        public static void LeaveWindow()
        {
            BgWindow = IntPtr.Zero;
            if (winBuf != null) { winBuf.Dispose(); winBuf = null; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out WinRect r);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        struct WinRect { public int L, T, R, B; }

        /// <summary>Draws a part of the screen into <paramref name="g"/> at 0,0: from the game window when
        /// clicking in the background, otherwise (or if the window can't be drawn) from the screen.</summary>
        public static void Grab(Graphics g, Rectangle area)
        {
            if (BgWindow != IntPtr.Zero && DrawWindow(BgWindow, area, g)) return;
            g.CopyFromScreen(area.X, area.Y, 0, 0, area.Size, CopyPixelOperation.SourceCopy);
        }

        /// <summary>The game window as it is now, even when it's covered (BgWindow). False: it can't be drawn.</summary>
        public static bool DrawGame(Graphics g, Rectangle area) { return BgWindow != IntPtr.Zero && DrawWindow(BgWindow, area, g); }

        /// <summary>Has the window draw itself (even when covered) and copies the part at <paramref name="area"/> (screen pixels).</summary>
        static bool DrawWindow(IntPtr hwnd, Rectangle area, Graphics g)
        {
            WinRect r;
            if (IsIconic(hwnd) || !GetWindowRect(hwnd, out r)) return false;
            int w = r.R - r.L, h = r.B - r.T;
            if (w <= 0 || h <= 0 || w > 16000 || h > 16000) return false;
            try
            {
                if (winBuf == null || winBuf.Width != w || winBuf.Height != h)
                {
                    if (winBuf != null) winBuf.Dispose();
                    winBuf = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                }
                using (var wg = Graphics.FromImage(winBuf))
                {
                    IntPtr dc = wg.GetHdc();
                    bool ok;
                    try { ok = PrintWindow(hwnd, dc, 2); }   // 2 = full content, works for most game windows on Windows 8.1+
                    finally { wg.ReleaseHdc(dc); }
                    if (!ok) return false;
                }
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.Clear(Color.Black);
                g.DrawImage(winBuf, new Rectangle(r.L - area.X, r.T - area.Y, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                return true;
            }
            catch { return false; }
        }

        /// <summary>For "Test": 0 the window can be seen in the background, 1 it is minimized, 2 it draws as black (it can't be seen).</summary>
        public static int CheckWindow(IntPtr hwnd)
        {
            WinRect r;
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out r)) return 2;
            if (IsIconic(hwnd)) return 1;
            var area = new Rectangle(r.L, r.T, Math.Max(1, Math.Min(r.R - r.L, 4000)), Math.Max(1, Math.Min(r.B - r.T, 4000)));
            using (var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
            using (var g = Graphics.FromImage(bmp))
            {
                if (!DrawWindow(hwnd, area, g)) return 2;
                int lit = 0, n = 0;
                for (int y = area.Height / 8; y < area.Height; y += Math.Max(1, area.Height / 8))
                    for (int x = area.Width / 8; x < area.Width; x += Math.Max(1, area.Width / 8))
                    {
                        n++;
                        if ((bmp.GetPixel(x, y).ToArgb() & 0xFFFFFF) != 0) lit++;
                    }
                return n > 0 && lit * 5 >= n ? 0 : 2;   // mostly black: the game draws itself in a way the background can't see
            }
        }

        /// <summary>Saves the last screen shot <see cref="Find"/> took as a PNG (for "what it saw" when a picture wasn't found).</summary>
        /// <summary>Where on screen the last screen shot was taken.</summary>
        public Rectangle LastArea;

        public bool SaveLast(string path)
        {
            if (buf == null) return false;
            try { buf.Save(path, ImageFormat.Png); return true; }
            catch { return false; }
        }

        /// <summary>Looks for each target in order inside <paramref name="area"/>. Returns the screen point to click.</summary>
        public unsafe bool Find(IList<Template> targets, Rectangle area, int level, Rectangle exclude, out Point center, out Template which,
                                Func<Template, int> levelOf = null, Func<Template, bool> skip = null, Func<Template, Rectangle> areaOf = null)
        {
            center = Point.Empty;
            which = null;
            if (area.Width <= 0 || area.Height <= 0) return false;
            if (buf == null || buf.Width != area.Width || buf.Height != area.Height)
            {
                if (buf != null) buf.Dispose();
                buf = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            }
            using (var g = Graphics.FromImage(buf))
                Grab(g, area);
            LastArea = area;

            var data = buf.LockBits(new Rectangle(0, 0, buf.Width, buf.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int* scr = (int*)data.Scan0;
                int stride = data.Stride / 4;
                int tol = Tol[Math.Max(0, Math.Min(2, level))];
                double miss = Miss[Math.Max(0, Math.Min(2, level))];
                var ex = exclude;
                ex.Offset(-area.X, -area.Y);
                foreach (var t in targets)
                {
                    if (skip != null && skip(t)) continue;
                    if (levelOf != null)
                    {
                        int lv = Math.Max(0, Math.Min(2, levelOf(t)));
                        tol = Tol[lv]; miss = Miss[lv];
                    }
                    // a picture with its own area: look only in that part of the screen shot
                    var sub = new Rectangle(0, 0, area.Width, area.Height);
                    if (areaOf != null)
                    {
                        var own = areaOf(t);
                        if (!own.IsEmpty)
                        {
                            own.Offset(-area.X, -area.Y);
                            sub = Rectangle.Intersect(sub, own);
                            if (sub.Width <= 0 || sub.Height <= 0) continue;   // its area is outside where we look
                        }
                    }
                    int* s0 = scr + sub.Y * stride + sub.X;
                    var ex2 = ex; ex2.Offset(-sub.X, -sub.Y);
                    Point p;
                    Point? near = null;
                    Point last;
                    if (t.IsColor && lastColorAt.TryGetValue(t, out last)) near = new Point(last.X - area.X - sub.X, last.Y - area.Y - sub.Y);
                    bool ok = t.IsColor
                        ? FindColor(s0, sub.Width, sub.Height, stride, t.Color, tol, ex2, near, out p)
                        : FindImage(s0, sub.Width, sub.Height, stride, t, tol, miss, ex2, out p);
                    Template sized = t;
                    if (!ok && t.AnySize && !t.IsColor)
                        foreach (var v in t.Sizes())
                            if (FindImage(s0, sub.Width, sub.Height, stride, v, Math.Max(tol, Tol[1]), Math.Max(miss, Miss[1]), ex2, out p)) { ok = true; sized = v; break; }
                    if (ok) p.Offset(sub.X, sub.Y);
                    if (t.IsColor)
                    {
                        if (ok) lastColorAt[t] = new Point(p.X + area.X, p.Y + area.Y);
                        else lastColorAt.Remove(t);
                    }
                    if (ok)
                    {
                        LastScore = t.IsColor ? 100 : Score(scr, stride, p.X - sized.W / 2, p.Y - sized.H / 2, sized, tol);
                        LastSize = sized == t ? 1f : sized.W / (float)t.W;
                        lastSized = t.IsColor ? null : sized;
                        lastCorner = new Point(p.X - sized.W / 2, p.Y - sized.H / 2);
                        center = new Point(p.X + area.X, p.Y + area.Y);
                        which = t;
                        return true;
                    }
                }
                return false;
            }
            finally { buf.UnlockBits(data); }
        }

        /// <summary>
        /// The picture found last, as it looks on screen right now: its see-through pixels stay see-through, the rest
        /// take the screen's colors. Call it right after a find (the next find takes a new screen shot). Null for a color.
        /// </summary>
        public unsafe Bitmap FreshLook()
        {
            var t = lastSized;
            if (t == null || buf == null || t.W <= 0 || t.H <= 0) return null;
            if (lastCorner.X < 0 || lastCorner.Y < 0 || lastCorner.X + t.W > buf.Width || lastCorner.Y + t.H > buf.Height) return null;
            var bmp = new Bitmap(t.W, t.H, PixelFormat.Format32bppArgb);
            var src = buf.LockBits(new Rectangle(lastCorner.X, lastCorner.Y, t.W, t.H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            var dst = bmp.LockBits(new Rectangle(0, 0, t.W, t.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < t.H; y++)
                {
                    int* s = (int*)((byte*)src.Scan0 + y * src.Stride);
                    int* d = (int*)((byte*)dst.Scan0 + y * dst.Stride);
                    for (int x = 0; x < t.W; x++) d[x] = t.Opaque[y * t.W + x] ? (s[x] | unchecked((int)0xFF000000)) : 0;
                }
            }
            finally { buf.UnlockBits(src); bmp.UnlockBits(dst); }
            return bmp;
        }

        public static bool SameColor(int a, int b, int tol) { return Near(a, b, tol); }

        static unsafe int Score(int* scr, int stride, int x, int y, Template t, int tol)
        {
            if (t.OpaqueCount == 0) return 0;
            int ok = 0;
            for (int i = 0; i < t.Px.Length; i++)
                if (t.Opaque[i] && Near(scr[(y + i / t.W) * stride + x + i % t.W], t.Px[i], tol)) ok++;
            return (int)Math.Round(100.0 * ok / t.OpaqueCount);
        }

        static bool Near(int a, int b, int tol)
        {
            int d = ((a >> 16) & 255) - ((b >> 16) & 255);
            if (d > tol || d < -tol) return false;
            d = ((a >> 8) & 255) - ((b >> 8) & 255);
            if (d > tol || d < -tol) return false;
            d = (a & 255) - (b & 255);
            return d <= tol && d >= -tol;
        }

        static unsafe bool FindImage(int* scr, int sw, int sh, int stride, Template t, int tol, double miss, Rectangle ex, out Point center, List<Point> all = null)
        {
            center = Point.Empty;
            if (t.W > sw || t.H > sh || t.Anchors == null || t.Anchors.Length == 0) return false;
            var a = t.Anchors;
            var a0 = a[0];
            int allowedAnchorMiss = miss >= 0.05 ? 1 : 0;
            int[] px = t.Px;

            int r0 = (a0.C >> 16) & 255, g0 = (a0.C >> 8) & 255, b0 = a0.C & 255;
            for (int y = 0; y <= sh - t.H; y++)
            {
                int* row = scr + (y + a0.Dy) * stride + a0.Dx;
                for (int x = 0; x <= sw - t.W; x++)
                {
                    // fast first check (inlined): most screen positions fail here
                    int px0 = row[x];
                    int d = ((px0 >> 16) & 255) - r0;
                    if (d > tol || d < -tol) continue;
                    d = ((px0 >> 8) & 255) - g0;
                    if (d > tol || d < -tol) continue;
                    d = (px0 & 255) - b0;
                    if (d > tol || d < -tol) continue;

                    int am = 0;
                    for (int k = 1; k < a.Length; k++)
                        if (!Near(scr[(y + a[k].Dy) * stride + x + a[k].Dx], a[k].C, tol) && ++am > allowedAnchorMiss) break;
                    if (am > allowedAnchorMiss) continue;

                    if (!Verify(scr, stride, x, y, t.W, px, t.DetailIdx, tol, miss, 1)) continue;
                    if (!Verify(scr, stride, x, y, t.W, px, t.BgIdx, tol, miss, t.BgIdx.Length > 3000 ? 2 : 1)) continue;

                    var c = new Point(x + t.W / 2, y + t.H / 2);
                    if (ex.Contains(c)) continue; // ignore matches inside Autoclicker's own window
                    if (all != null)
                    {
                        // every copy: one center per copy (overlapping hits of the same copy count once)
                        bool dup = false;
                        foreach (var q in all) if (Math.Abs(q.X - c.X) < Math.Max(4, t.W / 2) && Math.Abs(q.Y - c.Y) < Math.Max(4, t.H / 2)) { dup = true; break; }
                        if (!dup) { all.Add(c); if (all.Count >= MaxCopies) return true; }
                        continue;
                    }
                    center = c;
                    return true;
                }
            }
            if (all != null && all.Count > 0) { center = all[0]; return true; }
            return false;
        }

        /// <summary>At most this many copies of one picture are clicked per look.</summary>
        public const int MaxCopies = 50;

        /// <summary>
        /// Every copy of <paramref name="t"/> in the screen shot the last <see cref="Find"/> took of <paramref name="area"/>
        /// (it doesn't look again), as screen points, top to bottom and left to right. Colors give only their one spot.
        /// </summary>
        public unsafe List<Point> FindAllInLast(Template t, Rectangle area, int level, Rectangle exclude, Rectangle own)
        {
            var list = new List<Point>();
            if (buf == null || t == null || t.IsColor || buf.Width != area.Width || buf.Height != area.Height) return list;
            var data = buf.LockBits(new Rectangle(0, 0, buf.Width, buf.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                int* scr = (int*)data.Scan0;
                int stride = data.Stride / 4;
                int lv = Math.Max(0, Math.Min(2, level));
                var sub = new Rectangle(0, 0, area.Width, area.Height);
                if (!own.IsEmpty) { own.Offset(-area.X, -area.Y); sub = Rectangle.Intersect(sub, own); if (sub.Width <= 0 || sub.Height <= 0) return list; }
                var ex = exclude; ex.Offset(-area.X - sub.X, -area.Y - sub.Y);
                Point first;
                FindImage(scr + sub.Y * stride + sub.X, sub.Width, sub.Height, stride, t, Tol[lv], Miss[lv], ex, out first, list);
                for (int i = 0; i < list.Count; i++) list[i] = new Point(list[i].X + sub.X + area.X, list[i].Y + sub.Y + area.Y);
                int band = Math.Max(1, t.H);
                return list.OrderBy(q => q.Y / band).ThenBy(q => q.X).ToList();   // reading order: row by row, left to right
            }
            finally { buf.UnlockBits(data); }
        }

        static unsafe bool Verify(int* scr, int stride, int x, int y, int w, int[] px, int[] idx, int tol, double miss, int step)
        {
            if (idx.Length == 0) return true;
            int checkedCount = (idx.Length + step - 1) / step;
            int limit = (int)(checkedCount * miss);
            int misses = 0;
            for (int k = 0; k < idx.Length; k += step)
            {
                int i = idx[k];
                int tx = i % w, ty = i / w;
                if (!Near(scr[(y + ty) * stride + x + tx], px[i], tol) && ++misses > limit) return false;
            }
            return true;
        }

        // A color: the color area that matches best, not just the first one met from the top left.
        // With two screens the first one met was often on the wrong screen (a wallpaper, a chat app).
        int[] queue = new int[4096];
        readonly Dictionary<Template, Point> lastColorAt = new Dictionary<Template, Point>();   // screen point of the last find, per color

        unsafe bool FindColor(int* scr, int sw, int sh, int stride, int color, int tol, Rectangle ex, Point? near, out Point center)
        {
            center = Point.Empty;
            int n = sw * sh;
            if (seen == null || seen.Length < n) seen = new bool[n];
            else Array.Clear(seen, 0, n);

            bool any = false;
            int bestBucket = int.MaxValue, bestCount = 0;
            Point best = Point.Empty, nearPick = Point.Empty;
            int nearBucket = int.MaxValue;
            bool nearFound = false;
            int pull = Math.Max(24, tol);   // how close to the last find still counts as "the same thing"

            for (int y = 0; y < sh; y++)
            {
                int* row = scr + y * stride;
                for (int x = 0; x < sw; x++)
                {
                    int idx = y * sw + x;
                    if (seen[idx] || !Near(row[x], color, tol)) continue;

                    // grow the connected area of this color (each pixel is queued once)
                    int head = 0, tail = 0;
                    Push(idx, ref tail);
                    seen[idx] = true;
                    long sx = 0, sy = 0, diff = 0;
                    int minX = x, maxX = x, minY = y, maxY = y;
                    while (head < tail)
                    {
                        int i = queue[head++];
                        int cx = i % sw, cy = i / sw;
                        sx += cx; sy += cy;
                        diff += Diff(scr[cy * stride + cx], color);
                        if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;
                        if (cx > 0) TryPush(scr, stride, sw, cx - 1, cy, color, tol, ref tail);
                        if (cx < sw - 1) TryPush(scr, stride, sw, cx + 1, cy, color, tol, ref tail);
                        if (cy > 0) TryPush(scr, stride, sw, cx, cy - 1, color, tol, ref tail);
                        if (cy < sh - 1) TryPush(scr, stride, sw, cx, cy + 1, color, tol, ref tail);
                    }
                    int count = tail;
                    if (count < 6) continue; // ignore single stray pixels

                    // click a pixel that really has the color, as close as possible to the middle of the area
                    // (the middle of a ring or an L shape can be another color)
                    int mx = (int)(sx / count), my = (int)(sy / count);
                    int pick = queue[0]; long pd = long.MaxValue;
                    for (int k = 0; k < count; k++)
                    {
                        int i = queue[k];
                        long dx = i % sw - mx, dy = i / sw - my, d = dx * dx + dy * dy;
                        if (d < pd) { pd = d; pick = i; if (d == 0) break; }
                    }
                    var c = new Point(pick % sw, pick / sw);
                    if (ex.Contains(c)) continue;

                    // closer colors win; same closeness: the bigger area
                    int bucket = (int)(diff / count) / 4;
                    if (!any || bucket < bestBucket || (bucket == bestBucket && count > bestCount))
                    {
                        bestBucket = bucket; bestCount = count; best = c; any = true;
                    }
                    // the area that holds (or touches) where it was found last time keeps being followed
                    if (near.HasValue)
                    {
                        var p = near.Value;
                        if (p.X >= minX - pull && p.X <= maxX + pull && p.Y >= minY - pull && p.Y <= maxY + pull && bucket < nearBucket)
                        {
                            nearBucket = bucket; nearPick = c; nearFound = true;
                        }
                    }
                }
            }
            if (!any) return false;
            center = nearFound && nearBucket <= bestBucket + 1 ? nearPick : best;
            return true;
        }

        static int Diff(int a, int b)
        {
            int r = Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255));
            int g = Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255));
            int bl = Math.Abs((a & 255) - (b & 255));
            return Math.Max(r, Math.Max(g, bl));
        }

        void Push(int i, ref int tail)
        {
            if (tail == queue.Length) Array.Resize(ref queue, queue.Length * 2);
            queue[tail++] = i;
        }

        unsafe void TryPush(int* scr, int stride, int sw, int x, int y, int color, int tol, ref int tail)
        {
            int i = y * sw + x;
            if (seen[i]) return;
            if (!Near(scr[y * stride + x], color, tol)) return;
            seen[i] = true;
            Push(i, ref tail);
        }
    }
}
