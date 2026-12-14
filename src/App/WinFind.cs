using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AC
{
    /// <summary>Finds an open window by (part of) its title or its program name, and brings it to the front.</summary>
    static class WinFind
    {
        delegate bool EnumProc(IntPtr h, IntPtr lp);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr lp);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        public class Win { public IntPtr Handle; public string Title, App; }

        static readonly uint myPid = (uint)Process.GetCurrentProcess().Id;

        /// <summary>Visible top-level windows that have a title (not Autoclicker's own), front to back.</summary>
        public static List<Win> List()
        {
            var list = new List<Win>();
            var names = new Dictionary<uint, string>();
            EnumWindows((h, lp) =>
            {
                try
                {
                    if (!IsWindowVisible(h) || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
                    int len = GetWindowTextLength(h);
                    if (len <= 0) return true;
                    var sb = new StringBuilder(len + 1);
                    GetWindowText(h, sb, sb.Capacity);
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == myPid) return true;
                    string app;
                    if (!names.TryGetValue(pid, out app))
                    {
                        try { using (var p = Process.GetProcessById((int)pid)) app = p.ProcessName; } catch { app = ""; }
                        names[pid] = app;
                    }
                    string title = sb.ToString();
                    if (title == "Program Manager") return true;
                    list.Add(new Win { Handle = h, Title = title, App = app });
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>
        /// The window for a name: a title that is exactly it, then a program name that is it ("RobloxPlayerBeta" or
        /// "RobloxPlayerBeta.exe"), then a title that contains it. Case doesn't matter. Zero if none is open.
        /// </summary>
        public static IntPtr Find(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return IntPtr.Zero;
            string app = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 4) : name;
            var all = List();
            foreach (var w in all) if (string.Equals(w.Title, name, StringComparison.OrdinalIgnoreCase)) return w.Handle;
            foreach (var w in all) if (string.Equals(w.App, app, StringComparison.OrdinalIgnoreCase)) return w.Handle;
            foreach (var w in all) if (w.Title.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) return w.Handle;
            return IntPtr.Zero;
        }

        /// <summary>Restores the window if it's minimized (the caller then brings it to the front).</summary>
        public static void Restore(IntPtr h)
        {
            try { if (IsIconic(h)) { ShowWindow(h, 9 /* SW_RESTORE */); System.Threading.Thread.Sleep(150); } } catch { }
        }
    }
}
