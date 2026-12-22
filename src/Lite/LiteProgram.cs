using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AC.Lite
{
    static class LiteProgram
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "AutoclickerLite.SingleInstance.5b8e", out first))
            {
                if (!first)
                {
                    IntPtr w = FindWindow(null, LiteInfo.Name);   // it's open already: show that one
                    if (w != IntPtr.Zero) { ShowWindow(w, 9 /* restore */); SetForegroundWindow(w); }
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new LiteForm());
            }
        }
    }
}
