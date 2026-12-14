using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AC
{
    /// <summary>
    /// Global low-level keyboard hook: sees every key press anywhere (even very short ones),
    /// without blocking the key for other apps.
    /// </summary>
    sealed class KeyHook : IDisposable
    {
        delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        readonly LowLevelKeyboardProc proc; // kept alive so the GC can't collect it
        IntPtr hook = IntPtr.Zero;
        readonly HashSet<int> down = new HashSet<int>();

        public event Action<int> KeyPressed;
        public event Action<int> KeyReleased;
        /// <summary>Marker put on keys Autoclicker sends itself, so a macro can't trigger hotkeys or get recorded.</summary>
        public static readonly IntPtr OwnMarker = (IntPtr)0x41435F4B;
        public bool Active { get { return hook != IntPtr.Zero; } }

        public KeyHook()
        {
            proc = Callback;
            try { hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, proc, GetModuleHandle(null), 0); }
            catch { hook = IntPtr.Zero; }
        }

        IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vk = Marshal.ReadInt32(lParam);
                int msg = wParam.ToInt32();
                IntPtr extra = Marshal.ReadIntPtr(lParam, 16);
                if (extra != OwnMarker)
                {
                    if (msg == 0x100 || msg == 0x104)        // key down (ignore auto-repeat)
                    {
                        if (down.Add(vk)) { var h = KeyPressed; if (h != null) h(vk); }
                    }
                    else if (msg == 0x101 || msg == 0x105)   // key up
                    {
                        if (down.Remove(vk)) { var h = KeyReleased; if (h != null) h(vk); }
                    }
                }
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) { try { UnhookWindowsHookEx(hook); } catch { } hook = IntPtr.Zero; }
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
