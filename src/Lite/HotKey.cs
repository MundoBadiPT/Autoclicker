using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AC.Lite
{
    /// <summary>
    /// The Start / Stop key, from any window. It asks Windows for just this one key (RegisterHotKey), so it doesn't
    /// have to look at everything you type like the full app's hook does.
    /// </summary>
    sealed class HotKey : IDisposable
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        public const int Message = 0x0312;   // WM_HOTKEY

        readonly IntPtr window;
        readonly Action pressed;
        Timer poll;          // only when another app already has the key
        bool wasDown;

        /// <summary>Another app has this key too: it still works here, but does something there as well.</summary>
        public bool Shared { get { return poll != null; } }

        public HotKey(IntPtr window, int vk, Action pressed)
        {
            this.window = window;
            this.pressed = pressed;
            // also with Shift, Ctrl or Alt held, as they often are in a game (Alt+F4 stays what it is)
            for (int mods = 1; mods < 8; mods++)
                if (vk != 0x73 || (mods & 1) == 0) RegisterHotKey(window, mods + 1, (uint)mods | 0x4000 /* no repeat */, (uint)vk);
            if (RegisterHotKey(window, 1, 0x4000, (uint)vk)) return;
            wasDown = true;   // it may be down right now, from picking it
            poll = new Timer { Interval = 20 };
            poll.Tick += (s, e) =>
            {
                bool down = (GetAsyncKeyState(vk) & 0x8000) != 0;
                if (down && !wasDown) { wasDown = true; pressed(); }
                wasDown = down;
            };
            poll.Start();
        }

        /// <summary>From the window's WndProc. When polling, the timer already saw the key.</summary>
        public void OnMessage() { if (poll == null) pressed(); }

        public void Dispose()
        {
            for (int id = 1; id <= 8; id++) UnregisterHotKey(window, id);
            if (poll != null) { poll.Dispose(); poll = null; }
        }

        /// <summary>While Lite runs, the key does nothing else. So only keys you don't type with.</summary>
        public static bool Allowed(int vk)
        {
            return (vk >= 0x70 && vk <= 0x87 && vk != 0x7B)     // F1 to F24, but Windows keeps F12 for itself
                || (vk >= 0x60 && vk <= 0x6F && vk != 0x6C)                 // number pad
                || (vk >= 0x21 && vk <= 0x24) || vk == 0x2D     // Page Up, Page Down, End, Home, Insert
                || vk == 0x13 || vk == 0x91;                    // Pause, Scroll Lock
        }

        public static string Name(int vk)
        {
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            switch (vk)
            {
                case 0x6A: return "Num *"; case 0x6B: return "Num +";
                case 0x6D: return "Num -"; case 0x6E: return "Num ."; case 0x6F: return "Num /";
                case 0x21: return "Page Up"; case 0x22: return "Page Down"; case 0x23: return "End"; case 0x24: return "Home";
                case 0x2D: return "Insert"; case 0x13: return "Pause"; case 0x91: return "Scroll Lock";
                default: return ((Keys)vk).ToString();
            }
        }
    }
}
