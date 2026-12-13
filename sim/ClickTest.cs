using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A strict "game-like" click target, stricter than Roblox:
//  - it only learns where the mouse is from REAL input events (raw input). SetCursorPos alone is invisible to it.
//  - it handles at most one press/release per frame (60 fps).
//  - presses that arrive while this window is not the active window are ignored.
//  - a click counts only if both the press and the release happen while its own idea of the mouse is over the button.
namespace ClickTest
{
    class SimForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint hdr);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        readonly Rectangle btn = new Rectangle(190, 110, 140, 140);
        Point gameMouse = new Point(-1, -1);
        bool armed;
        int clicks, presses, releases, moves, ignoredInactive, missedOff;
        readonly Queue<int> events = new Queue<int>();
        readonly Timer frame = new Timer { Interval = 16 };
        readonly Font big = new Font("Segoe UI Semibold", 30f, GraphicsUnit.Pixel);
        readonly Font mid = new Font("Segoe UI Semibold", 15f, GraphicsUnit.Pixel);
        readonly Font small = new Font("Segoe UI", 13f, GraphicsUnit.Pixel);

        public SimForm()
        {
            Text = "Roblox Click Test";
            ClientSize = new Size(520, 420);
            BackColor = Color.FromArgb(24, 26, 34);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(120, 120);
            AutoScaleMode = AutoScaleMode.None;
            frame.Tick += (s, e) => Frame();
            frame.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var d = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = 0x100 /* INPUTSINK */, Target = Handle } };
            RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x00FF) OnRaw(m.LParam);
            base.WndProc(ref m);
        }

        void OnRaw(IntPtr h)
        {
            int hs = IntPtr.Size == 8 ? 24 : 16;
            uint size = 0;
            GetRawInputData(h, 0x10000003, IntPtr.Zero, ref size, (uint)hs);
            if (size == 0) return;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(h, 0x10000003, buf, ref size, (uint)hs) != size) return;
                if (Marshal.ReadInt32(buf, 0) != 0) return; // not a mouse
                int flags = (ushort)Marshal.ReadInt16(buf, hs);
                int btnFlags = (ushort)Marshal.ReadInt16(buf, hs + 4);
                int dx = Marshal.ReadInt32(buf, hs + 12), dy = Marshal.ReadInt32(buf, hs + 16);
                if ((flags & 1) != 0 || dx != 0 || dy != 0)
                {
                    Point p;
                    if (GetCursorPos(out p)) gameMouse = p;
                    moves++;
                }
                bool active = GetForegroundWindow() == Handle;
                if ((btnFlags & 1) != 0) { if (active) events.Enqueue(1); else ignoredInactive++; }
                if ((btnFlags & 2) != 0) { if (active) events.Enqueue(2); }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        bool Over()
        {
            var c = PointToClient(gameMouse);
            float dx = c.X - (btn.X + btn.Width / 2f), dy = c.Y - (btn.Y + btn.Height / 2f);
            return dx * dx + dy * dy <= (btn.Width / 2f) * (btn.Width / 2f);
        }

        void Frame()
        {
            while (events.Count > 0)
            {
                int e = events.Dequeue();
                if (e == 1) { presses++; armed = Over(); }
                else { releases++; if (armed && Over()) clicks++; else if (armed) missedOff++; armed = false; }
            }
            Invalidate(new Rectangle(0, 270, ClientSize.Width, 150));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Strict game test: needs real mouse movement", small, Brushes.Gray, new RectangleF(0, 20, ClientSize.Width, 24), sf);
            g.DrawString("and the window to be active", small, Brushes.Gray, new RectangleF(0, 42, ClientSize.Width, 24), sf);
            using (var b = new SolidBrush(Color.FromArgb(160, 90, 245))) g.FillEllipse(b, btn);
            g.DrawString("TAP", mid, Brushes.White, btn, sf);
            g.DrawString("Button clicks: " + clicks, big, clicks > 0 ? Brushes.LightGreen : Brushes.White, new RectangleF(0, 280, ClientSize.Width, 44), sf);
            g.DrawString("presses " + presses + "   releases " + releases + "   real moves " + moves, small, Brushes.Gray, new RectangleF(0, 330, ClientSize.Width, 22), sf);
            g.DrawString("ignored (window inactive): " + ignoredInactive + "   released off button: " + missedOff, small, Brushes.Gray, new RectangleF(0, 354, ClientSize.Width, 22), sf);
            g.DrawString("game thinks mouse is " + (gameMouse.X < 0 ? "unknown" : Over() ? "ON the button" : "off the button"), small,
                Brushes.Gray, new RectangleF(0, 378, ClientSize.Width, 22), sf);
        }

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.Run(new SimForm());
        }
    }
}
