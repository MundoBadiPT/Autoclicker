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
