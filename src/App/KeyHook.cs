using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AC
{
    /// <summary>
    /// Global low-level keyboard hook: sees every key press anywhere (even very short ones),
    /// without blocking the key for other apps. The mouse side buttons (Mouse 4 / Mouse 5) are
    /// reported as keys too (0x05 / 0x06), so they work as hotkeys.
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
        readonly LowLevelKeyboardProc mproc;
        volatile IntPtr hook = IntPtr.Zero;
        volatile IntPtr mhook = IntPtr.Zero;   // mouse side buttons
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
            mproc = MouseCallback;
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
                if (hook != IntPtr.Zero)
                {
                    try { mhook = SetWindowsHookEx(14 /* WH_MOUSE_LL */, mproc, GetModuleHandle(null), 0); }
                    catch { mhook = IntPtr.Zero; }
                }
                lastEvent = Environment.TickCount;
                ready.Set();
                if (hook == IntPtr.Zero) return;
                while (GetMessage(msg, IntPtr.Zero, 0, 0) > 0) { }   // the hook is called from this loop
            }
            catch { }
            finally
            {
                if (mhook != IntPtr.Zero) { try { UnhookWindowsHookEx(mhook); } catch { } mhook = IntPtr.Zero; }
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
                    int flags = Marshal.ReadInt32(lParam, 8);
                    int now = Environment.TickCount;
                    lastEvent = now;
                    if (extra != OwnMarker && (flags & 0x10) == 0) ClickEngine.UserInput();   // 0x10 = sent by a program, not typed by you
                    if (extra != OwnMarker)
                    {
                        if (msg == 0x100 || msg == 0x104) KeyEvent(vk, true, now);        // key down
                        else if (msg == 0x101 || msg == 0x105) KeyEvent(vk, false, now);  // key up
                    }
                }
                catch { }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void KeyEvent(int vk, bool isDown, int now)
        {
            if (isDown)   // ignore auto-repeat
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
            else
            {
                lastSeen.Remove(vk);
                if (down.Remove(vk)) { var h = KeyReleased; if (h != null) h(vk); }
            }
        }

        /// <summary>Mouse side buttons only: Mouse 4 (XBUTTON1) and Mouse 5 (XBUTTON2) become keys 0x05 / 0x06.</summary>
        IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if (msg == 0x20B || msg == 0x20C)   // WM_XBUTTONDOWN / WM_XBUTTONUP
                    {
                        int data = Marshal.ReadInt32(lParam, 8);
                        IntPtr extra = Marshal.ReadIntPtr(lParam, IntPtr.Size == 8 ? 24 : 20);
                        int xb = (data >> 16) & 0xFFFF;
                        if (extra != OwnMarker && (xb == 1 || xb == 2))
                        {
                            int now = Environment.TickCount;
                            lastEvent = now;
                            KeyEvent(xb == 1 ? 0x05 : 0x06, msg == 0x20B, now);
                        }
                    }
                }
                catch { }
            }
            return CallNextHookEx(mhook, nCode, wParam, lParam);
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
                        if (m == 0x20B || m == 0x20C) { }   // side buttons are hotkeys, not "using the mouse"
                        else if (m == 0x200)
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


namespace AC
{
    /// <summary>
    /// "Pause when I use the mouse": a mouse hook on its own thread. Windows waits for a mouse hook on every
    /// click, ours too, so on the main window a very fast run could stall all mouse input while the window
    /// is busy drawing. Here it answers at once, however busy the window is.
    /// </summary>
    sealed class TouchWatch : IDisposable
    {
        [DllImport("user32.dll")] static extern int GetMessage(IntPtr msg, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        readonly Thread thread;
        volatile uint threadId;
        volatile bool active;
        public bool Active { get { return active; } }

        public TouchWatch(Action touched)
        {
            using (var ready = new ManualResetEvent(false))
            {
                thread = new Thread(() => Run(touched, ready)) { IsBackground = true, Name = "Touch hook", Priority = ThreadPriority.AboveNormal };
                thread.Start();
                ready.WaitOne(3000);
            }
        }

        void Run(Action touched, ManualResetEvent ready)
        {
            IntPtr msg = Marshal.AllocHGlobal(64);
            MouseHook hook = null;
            try
            {
                threadId = GetCurrentThreadId();
                hook = new MouseHook();
                hook.Touched += touched;
                active = hook.Active;
                ready.Set();
                if (!active) return;
                while (GetMessage(msg, IntPtr.Zero, 0, 0) > 0) { }   // the hook is called from this loop
            }
            catch { }
            finally
            {
                active = false;
                if (hook != null) hook.Dispose();
                Marshal.FreeHGlobal(msg);
                try { ready.Set(); } catch { }
            }
        }

        public void Dispose()
        {
            if (threadId != 0) PostThreadMessage(threadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
        }
    }
}
