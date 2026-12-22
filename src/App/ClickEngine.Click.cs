using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
    /// <summary>
    /// What Click mode can do besides clicking one spot at one speed: an area to click in, a rhythm, a key instead
    /// of a click, a color to watch, and running only while the Start key is held. Saved with the session.
    /// </summary>
    class ClickExtras
    {
        // ---- the area (instead of one spot)
        public bool AreaOn;
        public Rectangle Area;
        public int AreaPath;                 // 0 random spots, 1 row by row, 2 zigzag, 3 spiral from the middle
        public int AreaStep = 40;            // pixels between the spots of a path
        // ---- the rhythm
        public int Rhythm;                   // 0 steady, 1 bursts, 2 warm up, 3 waves
        public int BurstClicks = 10;
        public double BurstRest = 1;         // seconds between bursts
        public double WarmFrom = 1, WarmSec = 10;    // starts at this many clicks a second and takes this long to reach the full speed
        public double WaveLow = 2, WaveSec = 20;     // swings between this many clicks a second and the full speed, once every so many seconds
        // ---- a key instead of a click
        public bool KeyOn;
        public int KeyVk, KeyMods;
        // ---- only when a color shows
        public int Watch;                    // 0 always, 1 while it's there, 2 once each time it appears, 3 while it's gone
        public int WatchX, WatchY, WatchColor, WatchTol = 30;
        // ---- the Start key: false = press to start and to stop, true = runs while you hold it
        public bool HoldKey;

        public const int MinStep = 5, MaxStep = 1000;

        public ClickExtras Clone() { return (ClickExtras)MemberwiseClone(); }

        /// <summary>It clicks somewhere in a box, and the box is drawn.</summary>
        public bool HasArea { get { return AreaOn && Area.Width > 0 && Area.Height > 0; } }
        /// <summary>It presses a key, and the key is chosen.</summary>
        public bool HasKey { get { return KeyOn && KeyVk > 0; } }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>The settings lines. Older versions skip them and click the area's middle.</summary>
        public IEnumerable<string> Lines()
        {
            yield return "clickArea=" + (AreaOn ? 1 : 0) + "," + Area.X.ToString(Inv) + "," + Area.Y.ToString(Inv) + "," + Area.Width.ToString(Inv) + "," + Area.Height.ToString(Inv) + "," + AreaPath + "," + AreaStep;
            yield return "clickRhythm=" + Rhythm + "," + BurstClicks.ToString(Inv) + "," + BurstRest.ToString(Inv) + "," + WarmFrom.ToString(Inv) + "," + WarmSec.ToString(Inv) + "," + WaveLow.ToString(Inv) + "," + WaveSec.ToString(Inv);
            yield return "clickKey=" + (KeyOn ? 1 : 0) + "," + KeyVk.ToString(Inv) + "," + KeyMods.ToString(Inv);
            yield return "clickWatch=" + Watch + "," + WatchX.ToString(Inv) + "," + WatchY.ToString(Inv) + "," + WatchColor.ToString(Inv) + "," + WatchTol.ToString(Inv);
            yield return "holdKey=" + (HoldKey ? 1 : 0);
        }

        /// <summary>Reads one settings line. False if it isn't one of these.</summary>
        public bool Read(string key, string value)
        {
            if (key == "holdKey") { HoldKey = value == "1"; return true; }
            if (key != "clickArea" && key != "clickRhythm" && key != "clickKey" && key != "clickWatch") return false;
            var f = value.Split(',');
            Func<int, double, double, double, double> num = (i, dflt, min, max) =>
            {
                double d;
                if (i >= f.Length || !double.TryParse(f[i], NumberStyles.Float, Inv, out d) || double.IsNaN(d)) return dflt;
                return Math.Max(min, Math.Min(max, d));
            };
            const double Far = 1000000;
            switch (key)
            {
                case "clickArea":
                    AreaOn = f[0] == "1";
                    Area = new Rectangle((int)num(1, 0, -Far, Far), (int)num(2, 0, -Far, Far), (int)num(3, 0, 0, Far), (int)num(4, 0, 0, Far));
                    AreaPath = (int)num(5, 0, 0, 3);
                    AreaStep = (int)num(6, 40, MinStep, MaxStep);
                    break;
                case "clickRhythm":
                    Rhythm = (int)num(0, 0, 0, 3);
                    BurstClicks = (int)num(1, 10, 1, 10000);
                    BurstRest = num(2, 1, 0.1, 3600);
                    WarmFrom = num(3, 1, 0.1, 200);
                    WarmSec = num(4, 10, 1, 3600);
                    WaveLow = num(5, 2, 0.1, 200);
                    WaveSec = num(6, 20, 2, 3600);
                    break;
                case "clickKey":
                    KeyOn = f[0] == "1";
                    KeyVk = (int)num(1, 0, 0, 255);
                    KeyMods = (int)num(2, 0, 0, 15);
                    break;
                case "clickWatch":
                    Watch = (int)num(0, 0, 0, 3);
                    WatchX = (int)num(1, 0, -Far, Far);
                    WatchY = (int)num(2, 0, -Far, Far);
                    WatchColor = (int)num(3, 0, 0, 0xFFFFFF);
                    WatchTol = (int)num(4, 30, 0, 255);
                    break;
            }
            return true;
        }
    }

    /// <summary>The spots of an area in the order they're clicked. The same for the run, the preview and the pins.</summary>
    sealed class AreaPath
    {
        readonly int path, cols, rows;
        readonly int[] spiral;      // the spiral's cells, from the middle out
        const int MaxSpots = 40000;

        public AreaPath(Size size, int path, int step)
        {
            this.path = path;
            step = Math.Max(ClickExtras.MinStep, step);
            int w = Math.Max(1, size.Width), h = Math.Max(1, size.Height);
            do { cols = (w - 1) / step + 1; rows = (h - 1) / step + 1; step += Math.Max(1, step / 4); } while ((long)cols * rows > MaxSpots);
            if (path == 3) spiral = Spiral(cols, rows);
        }

        /// <summary>How many spots one pass over the area has (random spots never end: 0).</summary>
        public int Count { get { return path == 0 ? 0 : cols * rows; } }

        /// <summary>Click number k (0 is the first) in this box. The box may have moved or grown since the start.</summary>
        public Point Spot(Rectangle r, long k, Random rng)
        {
            int w = Math.Max(1, r.Width), h = Math.Max(1, r.Height);
            if (path == 0) return new Point(r.X + rng.Next(w), r.Y + rng.Next(h));
            int i = (int)(k % (cols * rows));
            if (path == 3) i = spiral[i];
            int row = i / cols, col = i % cols;
            if (path == 2 && row % 2 == 1) col = cols - 1 - col;
            return new Point(r.X + Place(col, cols, w), r.Y + Place(row, rows, h));
        }

        /// <summary>Spread evenly from edge to edge; a single one sits in the middle.</summary>
        static int Place(int i, int n, int length) { return n <= 1 ? (length - 1) / 2 : (int)Math.Round(i * (length - 1) / (double)(n - 1)); }

        /// <summary>Walks the grid's rim inwards, ring by ring, then turns the list around.</summary>
        static int[] Spiral(int cols, int rows)
        {
            var list = new List<int>(cols * rows);
            int l = 0, t = 0, r = cols - 1, b = rows - 1;
            while (l <= r && t <= b)
            {
                for (int x = l; x <= r; x++) list.Add(t * cols + x);
                for (int y = t + 1; y <= b; y++) list.Add(y * cols + r);
                if (b > t) for (int x = r - 1; x >= l; x--) list.Add(b * cols + x);
                if (r > l) for (int y = b - 1; y > t; y--) list.Add(y * cols + l);
                l++; t++; r--; b--;
            }
            list.Reverse();
            return list.ToArray();
        }
    }

    /// <summary>
    /// The time from one click to the next, for each rhythm. It counts its own time (the clicks it planned), so a
    /// pause doesn't jump ahead in a warm up or a wave.
    /// </summary>
    sealed class ClickRhythm
    {
        readonly ClickExtras x;
        double at;       // ms planned so far
        long n;          // clicks planned so far

        public ClickRhythm(ClickExtras extras) { x = extras; }

        /// <summary>The next gap in ms. normal = the gap at the set speed (it may be a random one).</summary>
        public double Next(double normal)
        {
            n++;
            double gap = normal;
            switch (x.Rhythm)
            {
                case 1: if (n % Math.Max(1, x.BurstClicks) == 0) gap = Math.Max(normal, x.BurstRest * 1000); break;
                case 2: case 3: gap = Until(normal); break;
            }
            at += gap;
            return gap;
        }

        /// <summary>Clicks a second at a moment of the run.</summary>
        public double Rate(double ms, double normal)
        {
            double full = 1000.0 / Math.Max(1, normal);
            if (x.Rhythm == 2)
            {
                double from = Math.Min(full, x.WarmFrom);
                return from + (full - from) * Math.Min(1, ms / Math.Max(1, x.WarmSec * 1000));
            }
            if (x.Rhythm == 3)
            {
                double low = Math.Min(full, x.WaveLow);
                return low + (full - low) * (0.5 - 0.5 * Math.Cos(ms / Math.Max(1, x.WaveSec * 1000) * Math.PI * 2));
            }
            return full;
        }

        /// <summary>The time until the changing speed adds up to one more click.</summary>
        double Until(double normal)
        {
            const double Step = 5;
            double sum = 0;
            for (double t = 0; t < 60000; t += Step)
            {
                double add = Rate(at + t + Step / 2, normal) * Step / 1000.0;
                if (sum + add >= 1) return Math.Max(normal, t + Step * (1 - sum) / add);
                sum += add;
            }
            return 60000;
        }

        /// <summary>The average clicks a second over a whole burst or wave (for the hints).</summary>
        public static double Average(ClickExtras x, double normal)
        {
            double full = 1000.0 / Math.Max(1, normal);
            if (x.Rhythm == 1)
            {
                int k = Math.Max(1, x.BurstClicks);
                return k * 1000.0 / ((k - 1) * normal + Math.Max(normal, x.BurstRest * 1000));
            }
            if (x.Rhythm == 3) return (full + Math.Min(full, x.WaveLow)) / 2;
            return full;
        }
    }

    /// <summary>
    /// Exact short waits that don't keep a processor core busy. Windows 10 (1803) and later have a fine timer;
    /// without it, it sleeps and spins the last bit, like before.
    /// </summary>
    static class Nap
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr security, string name, uint flags, uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr done, IntPtr arg, bool resume);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        const uint HighResolution = 2, AllAccess = 0x1F0003;

        [ThreadStatic] static IntPtr timer;

        /// <summary>Gets this thread's timer. Pair it with Close.</summary>
        public static void Open()
        {
            if (timer != IntPtr.Zero) return;
            try { timer = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess); } catch { timer = IntPtr.Zero; }
        }

        public static void Close()
        {
            if (timer == IntPtr.Zero) return;
            try { CloseHandle(timer); } catch { }
            timer = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)] struct PowerThrottling { public uint Version, ControlMask, StateMask; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref PowerThrottling info, int size);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

        /// <summary>
        /// Windows 11 slows down programs you can't see: their short waits grow to 16 ms, so 100 clicks a second became
        /// about 60 with the window hidden. While a run goes on, ask for full speed; after it, let Windows save power again.
        /// </summary>
        public static void FullSpeed(bool on)
        {
            const uint ExecutionSpeed = 1, IgnoreTimer = 4;
            try
            {
                var p = new PowerThrottling { Version = 1, ControlMask = on ? ExecutionSpeed | IgnoreTimer : 0 };
                if (!SetProcessInformation(GetCurrentProcess(), 4, ref p, 12) && on)
                {
                    p.ControlMask = ExecutionSpeed;   // Windows 10 doesn't know the second one
                    SetProcessInformation(GetCurrentProcess(), 4, ref p, 12);
                }
            }
            catch { }
        }

        /// <summary>Waits about this long, or a bit less: call it in a loop that checks the clock. At most 50 ms at once.</summary>
        public static void Toward(double ms)
        {
            if (timer != IntPtr.Zero)
            {
                if (ms <= 0.6) { Thread.SpinWait(40); return; }
                long due = -(long)(Math.Min(50, ms - 0.4) * 10000);   // in 100 ns, below 0 = from now
                if (SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) { WaitForSingleObject(timer, 200); return; }
            }
            if (ms > 2) Thread.Sleep(Math.Min((int)(ms - 1), 50));
            else Thread.SpinWait(50);
        }
    }

    static partial class ClickEngine
    {
        /// <summary>Waits until the clock shows due (ms), and stays responsive to Stop, pauses and timers.</summary>
        static void WaitUntil(Stopwatch sw, double due)
        {
            while (running && !TimeUp() && !Held())
            {
                double left = due - sw.Elapsed.TotalMilliseconds;
                if (left <= 0) return;
                Nap.Toward(left);
            }
        }

        /// <summary>Click mode: your mouse, one spot or an area, at the set speed and rhythm.</summary>
        static void ClickLoop(ClickJob job)
        {
            var x = job.Extras ?? new ClickExtras();
            bool atSpot = job.Mode == 1, area = atSpot && x.HasArea, key = x.HasKey;
            double interval = Math.Max(1.0, job.IntervalMs);
            // Game-friendly timing that fits inside each click's time slot:
            // after moving, wait a moment so the game sees the cursor arrive; hold the button briefly.
            int settle = (int)Math.Min(50, interval * 0.3);
            int hold = job.HoldClickMs > 0 ? job.HoldClickMs : (int)Math.Min(40, interval * 0.3);
            var path = area ? new AreaPath(x.Area.Size, x.AreaPath, x.AreaStep) : null;
            var rhythm = new ClickRhythm(x);
            var eye = x.Watch > 0 ? new ColorEye(x) : null;
            if (key) FocusForKeys(job);
            var sw = Stopwatch.StartNew();
            double next = 0;
            long k = 0;
            try
            {
                while (running && !TimeUp())
                {
                    if (PauseGate()) { next = sw.Elapsed.TotalMilliseconds; if (!running) break; }
                    if (eye != null)
                    {
                        bool waited;
                        bool go = eye.WaitForTurn(out waited);
                        if (waited) next = sw.Elapsed.TotalMilliseconds;
                        if (!go) continue;   // paused or stopped while it waited
                    }
                    if (atSpot)
                    {
                        var to = area ? path.Spot(FollowArea(x.Area), k, rng) : Follow(job.X, job.Y);
                        to = Jitter(to);
                        if (!CursorAt(to.X, to.Y))
                        {
                            EnsureActive(to);
                            GlideTo(to.X, to.Y);
                            if (settle > 0) Thread.Sleep(settle);
                        }
                    }
                    k++;
                    if (key)
                    {
                        KeyCombo(x.KeyVk, x.KeyMods, Vary(hold));
                        if (job.Double && running) { Thread.Sleep(Math.Max(1, Math.Min(60, hold))); KeyCombo(x.KeyVk, x.KeyMods, Vary(hold)); }
                    }
                    else PressN(job.Button, job.Double, Vary(hold));

                    long c = Interlocked.Increment(ref clicks);
                    if (path != null && path.Count > 0 && k % path.Count == 0) Interlocked.Increment(ref rounds);   // the whole area once more
                    if (job.MaxClicks > 0 && c >= job.MaxClicks) { End(EndReason.Limit); break; }
                    if (TimeUp()) break;

                    double now = sw.Elapsed.TotalMilliseconds;
                    double gap = VaryExact(rhythm.Next(Gap(job, interval)));
                    if (job.HoldClickMs > 0) next = now + gap;   // hold mode: wait after each release
                    else next += gap;
                    if (now > next + 250) next = now;            // fell behind: don't burst to catch up
                    WaitUntil(sw, next);
                }
            }
            finally { if (eye != null) eye.Dispose(); }
        }

        /// <summary>Humanize, without rounding to whole milliseconds (150 clicks a second are 6.67 ms apart, not 7).</summary>
        static double VaryExact(double ms)
        {
            var j = cur;
            if (j == null || j.JitterPct <= 0 || ms <= 0 || rng == null) return ms;
            return Math.Max(0, ms * (1 + (rng.NextDouble() * 2 - 1) * j.JitterPct / 100.0));
        }

        static volatile bool colorWaiting;
        /// <summary>Click mode is waiting for its color.</summary>
        public static bool ColorWaiting { get { return running && colorWaiting; } }

        /// <summary>
        /// Watches one pixel on a thread of its own: reading the screen can take a whole frame, which would slow
        /// down fast clicking. The click loop only looks at what it saw last.
        /// </summary>
        sealed class ColorEye : IDisposable
        {
            readonly ClickExtras x;
            volatile bool quit, seen, ready;
            int shown;              // how many times the color appeared
            int used;               // ...and how many of those were clicked

            public ColorEye(ClickExtras extras)
            {
                x = extras;
                int run = myRun;
                IntPtr follow = followHwnd, back = bgHwnd;
                var from = followFrom;
                var t = new Thread(() =>
                {
                    myRun = run;
                    followHwnd = follow; followFrom = from; followNow = from; followTick = 0; ImageFinder.BgWindow = bgHwnd = back;   // each thread keeps its own
                    try { Watch(); } finally { ImageFinder.LeaveWindow(); }
                }) { IsBackground = true, Name = "Color watch" };
                t.Start();
            }

            void Watch()
            {
                while (!quit && running)
                {
                    try
                    {
                        var at = Follow(x.WatchX, x.WatchY);
                        int c = ReadPixel(at.X, at.Y);
                        if (c >= 0)
                        {
                            bool there = ColorNear(c, x.WatchColor, x.WatchTol);
                            if (there && !seen) Interlocked.Increment(ref shown);
                            seen = there;
                            ready = true;
                        }
                    }
                    catch { }
                    Thread.Sleep(bgHwnd != IntPtr.Zero ? 40 : 10);   // having a window draw itself takes a while
                }
            }

            bool Turn()
            {
                if (!ready) return false;
                switch (x.Watch)
                {
                    case 1: return seen;
                    case 3: return !seen;
                    default:
                        int n = Volatile.Read(ref shown);
                        if (n == used) return false;
                        used = n;
                        return true;
                }
            }

            /// <summary>Waits until it may click. False when the run was paused or stopped meanwhile.</summary>
            public bool WaitForTurn(out bool waited)
            {
                waited = false;
                try
                {
                    while (!Turn())
                    {
                        waited = true;
                        colorWaiting = true;
                        if (!running || TimeUp() || Held()) return false;
                        Thread.Sleep(5);
                    }
                    return true;
                }
                finally { colorWaiting = false; }
            }

            public void Dispose() { quit = true; }
        }
    }
}
