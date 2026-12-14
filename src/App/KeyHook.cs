using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
    /// <summary>
    /// Global low-level keyboard hook: sees every key press anywhere (even very short ones),
    /// without blocking the key for other apps.
    /// It runs on its own thread, so a busy main window can never make Windows drop it.
    /// </summary>
    sealed class KeyHook : IDisposable
    {
        delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern int GetMessage(IntPtr msg, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        readonly LowLevelKeyboardProc proc; // kept alive so the GC can't collect it
        volatile IntPtr hook = IntPtr.Zero;
        volatile uint threadId;
        Thread thread;
        readonly object gate = new object();
        readonly HashSet<int> down = new HashSet<int>();
        readonly Dictionary<int, int> lastSeen = new Dictionary<int, int>();
        volatile int lastEvent = Environment.TickCount;

        public event Action<int> KeyPressed;
        public event Action<int> KeyReleased;
        /// <summary>Marker put on keys Autoclicker sends itself, so a macro can't trigger hotkeys or get recorded.</summary>
        public static readonly IntPtr OwnMarker = (IntPtr)0x41435F4B;
        public bool Active { get { return hook != IntPtr.Zero; } }
        /// <summary>Environment.TickCount of the last key event the hook saw (any key, ours or not).</summary>
        public int LastEventTick { get { return lastEvent; } }

        public KeyHook()
        {
            proc = Callback;
            Install();
        }

        void Install()
        {
            lock (gate)
            {
                using (var ready = new ManualResetEvent(false))
                {
                    thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Hotkey hook", Priority = ThreadPriority.AboveNormal };
                    thread.Start();
                    ready.WaitOne(3000);
                }
            }
        }

        void Run(ManualResetEvent ready)
        {
            IntPtr msg = Marshal.AllocHGlobal(64);
            try
            {
                threadId = GetCurrentThreadId();
                try { hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, proc, GetModuleHandle(null), 0); }
                catch { hook = IntPtr.Zero; }
                lastEvent = Environment.TickCount;
                ready.Set();
                if (hook == IntPtr.Zero) return;
                while (GetMessage(msg, IntPtr.Zero, 0, 0) > 0) { }   // the hook is called from this loop
            }
            catch { }
            finally
            {
                if (hook != IntPtr.Zero) { try { UnhookWindowsHookEx(hook); } catch { } hook = IntPtr.Zero; }
                Marshal.FreeHGlobal(msg);
                try { ready.Set(); } catch { }
            }
        }

        /// <summary>Removes the hook and installs a fresh one (Windows can drop a hook without telling us).</summary>
        public void Reinstall()
        {
            Stop();
            lock (gate) { down.Clear(); lastSeen.Clear(); }
            Install();
        }

        void Stop()
        {
            lock (gate)
            {
                var t = thread;
                if (t == null) return;
                if (threadId != 0) PostThreadMessage(threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
                t.Join(1000);
                thread = null;
                threadId = 0;
            }
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int vk = Marshal.ReadInt32(lParam);
                    int msg = wParam.ToInt32();
                    IntPtr extra = Marshal.ReadIntPtr(lParam, 16);
                    int now = Environment.TickCount;
                    lastEvent = now;
                    if (extra != OwnMarker)
                    {
                        if (msg == 0x100 || msg == 0x104)        // key down (ignore auto-repeat)
                        {
                            int seen;
                            bool fresh = down.Add(vk);
                            // Auto-repeat sends a new "down" every ~30 ms while a key is held. A key we think is
                            // still down but haven't heard from for a second lost its "up" (lock screen, UAC,
                            // another app's hook): count this as a new press instead of ignoring it.
                            if (!fresh && lastSeen.TryGetValue(vk, out seen) && now - seen > 1000) fresh = true;
                            lastSeen[vk] = now;
                            if (fresh) { var h = KeyPressed; if (h != null) h(vk); }
                        }
                        else if (msg == 0x101 || msg == 0x105)   // key up
                        {
                            lastSeen.Remove(vk);
                            if (down.Remove(vk)) { var h = KeyReleased; if (h != null) h(vk); }
                        }
                    }
                }
                catch { }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}


namespace AC
{
    /// <summary>Global low-level mouse hook, used only while recording a macro.</summary>
    sealed class MouseHook : IDisposable
    {
        delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        readonly LowLevelMouseProc proc;
        IntPtr hook = IntPtr.Zero;

        /// <summary>button (0 left, 1 right, 2 middle), down?, x, y</summary>
        public event Action<int, bool, int, int> Button;
        /// <summary>wheel delta (+ up, - down), x, y</summary>
        public event Action<int, int, int> Wheel;
        /// <summary>You moved or used the mouse yourself (not a program sending input).</summary>
        public event Action Touched;
        int lastX = int.MinValue, lastY;

        public MouseHook()
        {
            proc = Callback;
            try { hook = SetWindowsHookEx(14 /* WH_MOUSE_LL */, proc, GetModuleHandle(null), 0); }
            catch { hook = IntPtr.Zero; }
        }

        public bool Active { get { return hook != IntPtr.Zero; } }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int x = Marshal.ReadInt32(lParam), y = Marshal.ReadInt32(lParam, 4);
                    int data = Marshal.ReadInt32(lParam, 8);
                    IntPtr extra = Marshal.ReadIntPtr(lParam, IntPtr.Size == 8 ? 24 : 20);
                    int flags = Marshal.ReadInt32(lParam, 12);
                    var th = Touched;
                    if (th != null && extra != KeyHook.OwnMarker && (flags & 1) == 0)   // 1 = injected by a program
                    {
                        int m = wParam.ToInt32();
                        if (m == 0x200)
                        {
                            // ignore tiny sensor jitter: count it as you using the mouse after a few pixels
                            if (lastX == int.MinValue) { lastX = x; lastY = y; }
                            else if (Math.Abs(x - lastX) + Math.Abs(y - lastY) > 6) { lastX = x; lastY = y; th(); }
                        }
                        else th();
                    }
                    if (extra != KeyHook.OwnMarker)
                    {
                        switch (wParam.ToInt32())
                        {
                            case 0x201: RaiseBtn(0, true, x, y); break;
                            case 0x202: RaiseBtn(0, false, x, y); break;
                            case 0x204: RaiseBtn(1, true, x, y); break;
                            case 0x205: RaiseBtn(1, false, x, y); break;
                            case 0x207: RaiseBtn(2, true, x, y); break;
                            case 0x208: RaiseBtn(2, false, x, y); break;
                            case 0x20A: { var h = Wheel; if (h != null) h((short)((data >> 16) & 0xFFFF), x, y); break; }
                        }
                    }
                }
                catch { }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void RaiseBtn(int b, bool down, int x, int y) { var h = Button; if (h != null) h(b, down, x, y); }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) { try { UnhookWindowsHookEx(hook); } catch { } hook = IntPtr.Zero; }
        }
    }
}
