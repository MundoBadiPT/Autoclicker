using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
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
}
