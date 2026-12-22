using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC.Lite
{
    /// <summary>
    /// One run: clicks on its own thread until Stop, or until it did its number of clicks.
    /// Same timing as the full app (Nap), and the same real mouse input, so games see it.
    /// It never clicks on Lite's own window: with your mouse there it waits, so you can always press Stop.
    /// </summary>
    sealed class LiteRun
    {
        public const int Left = 0, Right = 1, Middle = 2, Double = 3;

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public MOUSEINPUT mi; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();

        static readonly uint[] DownFlag = { 0x0002, 0x0008, 0x0020 }, UpFlag = { 0x0004, 0x0010, 0x0040 };

        readonly int button;
        readonly Point? spot;
        readonly double interval;
        readonly long max;
        readonly Action<LiteRun> ended;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly INPUT[] one = new INPUT[1];
        readonly uint me = GetCurrentProcessId();
        readonly Thread thread;
        long clicks;
        volatile bool stopping, waiting;

        public long Clicks { get { return Interlocked.Read(ref clicks); } }
        /// <summary>It would click on Lite itself now, so it waits.</summary>
        public bool Waiting { get { return waiting; } }
        /// <summary>Stopped by itself after its number of clicks.</summary>
        public bool ReachedMax { get { return max > 0 && Clicks >= max; } }
        public Exception Error { get; private set; }

        /// <summary>spot = null: wherever the mouse is. max = 0: until Stop. ended is called on the run's thread.</summary>
        public LiteRun(int button, Point? spot, double interval, long max, Action<LiteRun> ended)
        {
            this.button = button; this.spot = spot; this.interval = Math.Max(1, interval); this.max = max; this.ended = ended;
            thread = new Thread(Go) { IsBackground = true, Name = "Clicks", Priority = ThreadPriority.AboveNormal };
        }

        public void Start() { thread.Start(); }

        /// <summary>Stops now. Waits a moment, so the mouse button is up again when it returns.</summary>
        public void Stop()
        {
            stopping = true;
            stop.Set();
            if (thread.Join(500)) stop.Dispose();   // one for each run
        }

        void Go()
        {
            timeBeginPeriod(1);
            Nap.Open();
            Nap.FullSpeed(true);
            try { Loop(); }
            catch (Exception ex) { Error = ex; }
            finally
            {
                Nap.FullSpeed(false);
                Nap.Close();
                timeEndPeriod(1);
                ended(this);
            }
        }

        void Loop()
        {
            // hold the button for a moment and let the game see the mouse arrive; both fit inside the time of a click
            double hold = Math.Min(40, interval * 0.3), settle = Math.Min(50, interval * 0.3);
            var sw = Stopwatch.StartNew();
            double next = 0;
            while (!stopping)
            {
                Point at;
                if (spot.HasValue) at = spot.Value; else GetCursorPos(out at);
                if (IsMine(at))
                {
                    waiting = true;
                    stop.WaitOne(30);
                    next = sw.Elapsed.TotalMilliseconds;
                    continue;
                }
                waiting = false;
                if (spot.HasValue)
                {
                    Point now;
                    if (!GetCursorPos(out now) || now != at)
                    {
                        MoveTo(at);
                        Wait(sw, sw.Elapsed.TotalMilliseconds + settle);
                        if (stopping) return;
                    }
                }
                Press(sw, hold);
                if (button == Double && !stopping)
                {
                    Wait(sw, sw.Elapsed.TotalMilliseconds + hold);
                    if (!stopping) Press(sw, hold);
                }
                if (Interlocked.Increment(ref clicks) >= max && max > 0) return;

                next += interval;
                double t = sw.Elapsed.TotalMilliseconds;
                if (t > next + 250) next = t;   // fell behind: don't burst to catch up
                Wait(sw, next);
            }
        }

        void Press(Stopwatch sw, double hold)
        {
            int b = button == Double ? 0 : button;
            Send(DownFlag[b], 0, 0);
            try { Wait(sw, sw.Elapsed.TotalMilliseconds + hold); }
            finally { Send(UpFlag[b], 0, 0); }
        }

        /// <summary>Waits until the clock shows due (ms), or until Stop.</summary>
        void Wait(Stopwatch sw, double due)
        {
            while (!stopping)
            {
                double left = due - sw.Elapsed.TotalMilliseconds;
                if (left <= 0) return;
                if (left > 100) stop.WaitOne((int)Math.Min(60000, left - 50));   // long waits: asleep, but Stop wakes it
                else Nap.Toward(left);
            }
        }

        bool IsMine(Point p)
        {
            uint pid;
            IntPtr w = WindowFromPoint(p);
            return w != IntPtr.Zero && GetWindowThreadProcessId(w, out pid) != 0 && pid == me;
        }

        /// <summary>Moves with real input (games like Roblox ignore SetCursorPos alone), then to the exact pixel.</summary>
        void MoveTo(Point p)
        {
            const uint Move = 0x0001, Absolute = 0x8000, AllScreens = 0x4000;
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77);
            int vw = Math.Max(2, GetSystemMetrics(78)), vh = Math.Max(2, GetSystemMetrics(79));
            Send(Move | Absolute | AllScreens, (int)Math.Round((p.X - vx) * 65535.0 / (vw - 1)), (int)Math.Round((p.Y - vy) * 65535.0 / (vh - 1)));
            Send(Move, 1, 0);
            Send(Move, -1, 0);
            SetCursorPos(p.X, p.Y);
        }

        void Send(uint flags, int dx, int dy)
        {
            one[0].type = 0;
            one[0].mi.flags = flags;
            one[0].mi.dx = dx;
            one[0].mi.dy = dy;
            one[0].mi.extra = (IntPtr)0x41435F4B;   // the full app's own marker, so it doesn't take these for yours
            SendInput(1, one, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
