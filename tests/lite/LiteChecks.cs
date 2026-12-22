using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AC.Lite
{
    /// <summary>
    /// Opens the real Autoclicker-Lite.exe on a real desktop, uses it with the mouse and keyboard, and counts the clicks
    /// that arrive in another window. Usage: litechecks.exe Autoclicker-Lite.exe [folder for screenshots]
    /// </summary>
    static class LiteChecks
    {
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e);
        [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, int f, IntPtr e);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, int f);
        delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Each f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, StringBuilder s);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        struct RECT { public int L, T, R, B; }

        sealed class Target : Form
        {
            public readonly List<double> At = new List<double>();
            public readonly int[] By = new int[3];
            public Point Last;
            readonly Stopwatch sw = Stopwatch.StartNew();
            public Target()
            {
                Text = "Click target"; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(520, 60, 420, 420);
                FormBorderStyle = FormBorderStyle.None; BackColor = Color.SteelBlue;
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                lock (At) { At.Add(sw.Elapsed.TotalMilliseconds); By[e.Button == MouseButtons.Left ? 0 : e.Button == MouseButtons.Right ? 1 : 2]++; Last = MousePosition; }
            }
            public void Reset() { lock (At) { At.Clear(); Array.Clear(By, 0, 3); } }
            public int Count { get { lock (At) return At.Count; } }
        }

        static Target target;
        static Process app;
        static string exe, shots;
        static int bad;
        static readonly string Ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autoclicker Lite", "settings.ini");

        static void Check(bool ok, string what) { beat = Environment.TickCount; if (!ok) bad++; Console.WriteLine((ok ? "ok   " : "FAIL ") + what); }
        static void Click(int x, int y) { SetCursorPos(x, y); Thread.Sleep(80); mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(40); mouse_event(4, 0, 0, 0, IntPtr.Zero); Thread.Sleep(200); }
        static void Key(int k) { keybd_event((byte)k, 0, 0, IntPtr.Zero); Thread.Sleep(50); keybd_event((byte)k, 0, 2, IntPtr.Zero); Thread.Sleep(150); }

        static string TextOf(IntPtr h) { var s = new StringBuilder(300); GetWindowText(h, s, 300); return s.ToString(); }
        static IntPtr Find(Predicate<string> want)
        {
            IntPtr f = IntPtr.Zero;
            EnumChildWindows(app.MainWindowHandle, (h, l) => { if (f == IntPtr.Zero && IsWindowVisible(h) && want(TextOf(h))) f = h; return true; }, IntPtr.Zero);
            return f;
        }
        static bool Shows(string start) { return Find(t => t.StartsWith(start)) != IntPtr.Zero; }
        static bool Has(string text) { return Find(t => t == text) != IntPtr.Zero; }
        static Point Mid(IntPtr h) { RECT r; GetWindowRect(h, out r); return new Point((r.L + r.R) / 2, (r.T + r.B) / 2); }
        static void Press(string text)
        {
            var h = Find(t => t == text);
            if (h == IntPtr.Zero) h = Find(t => t.StartsWith(text));
            if (h == IntPtr.Zero) { Check(false, "there is no \"" + text + "\""); return; }
            var p = Mid(h); Click(p.X, p.Y);
        }
        /// <summary>Types a number in the box that is dx pixels from the middle of the control with this text.</summary>
        static void Type(string anchor, string number, bool left)
        {
            var h = Find(t => t.StartsWith(anchor));
            RECT r; GetWindowRect(h, out r);
            float s = Scale();
            Click(left ? r.L - (int)(72 * s) : r.R + (int)(72 * s), (r.T + r.B) / 2);
            keybd_event(0x11, 0, 0, IntPtr.Zero); Key(0x41); keybd_event(0x11, 0, 2, IntPtr.Zero);
            foreach (char c in number) Key(c);
        }
        static float Scale() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
        static void OnTarget() { SetCursorPos(700, 250); }

        static void Shot(string name, Rectangle? area = null)
        {
            if (shots == null) return;
            RECT r; GetWindowRect(app.MainWindowHandle, out r);
            var a = area ?? Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
            using (var b = new Bitmap(a.Width, a.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(a.Location, Point.Empty, a.Size);
                b.Save(Path.Combine(shots, name + ".png"), ImageFormat.Png);
            }
        }

        /// <summary>Opens a program and waits until its window is there and answers.</summary>
        static void Open(string file, out Process p)
        {
            var w = Stopwatch.StartNew();
            p = Process.Start(new ProcessStartInfo(file) { UseShellExecute = false });
            while (w.ElapsedMilliseconds < 30000) { p.Refresh(); if (p.HasExited || p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle)) break; Thread.Sleep(2); }
            try { p.WaitForInputIdle(10000); } catch (InvalidOperationException) { }   // it closed already
        }
        static void Start(params string[] settings)
        {
            if (app != null && !app.HasExited) { app.Kill(); app.WaitForExit(); }
            Directory.CreateDirectory(Path.GetDirectoryName(Ini));
            File.WriteAllLines(Ini, settings);
            Open(exe, out app);
            SetWindowPos(app.MainWindowHandle, IntPtr.Zero, 60, 60, 0, 0, 5);
            Thread.Sleep(500);
        }

        static void Rate(double perSecond, int ms)
        {
            target.Reset(); OnTarget();
            var cpu = app.TotalProcessorTime; var w = Stopwatch.StartNew();
            Key(0x75); Thread.Sleep(ms); Key(0x75);
            app.Refresh();
            double load = (app.TotalProcessorTime - cpu).TotalMilliseconds / w.ElapsedMilliseconds * 100;
            Thread.Sleep(200);
            int n = target.Count; double got = 0;
            lock (target.At) if (n > 1) got = (n - 1) * 1000 / (target.At[n - 1] - target.At[0]);
            Check(Math.Abs(got - perSecond) <= perSecond * 0.03, perSecond + " a second: got " + got.ToString("0.0") + ", " + load.ToString("0.0") + "% of one processor core");
            Thread.Sleep(300);
            Check(target.Count == n, "the key stops it at once");
        }

        [STAThread]
        static int Main(string[] a)
        {
            exe = Path.GetFullPath(a[0]);
            if (a.Length > 1) Directory.CreateDirectory(shots = Path.GetFullPath(a[1]));
            var main = Thread.CurrentThread;
            new Thread(() => Watchdog(main)) { IsBackground = true }.Start();
            try { Look_(a); }
            catch (Exception ex) { Check(false, "threw " + ex); }
            var th = new Thread(() => { target = new Target(); Application.Run(target); }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start();
            Thread.Sleep(1000);
            try { Run(); }
            catch (Exception ex) { Check(false, "threw " + ex); }
            try { app.Kill(); } catch { }
            Console.WriteLine(bad == 0 ? "ALL GOOD" : bad + " FAILED");
            Environment.Exit(bad == 0 ? 0 : 1);
            return 0;
        }

        static volatile int beat = Environment.TickCount;
        /// <summary>Nothing checked for 40 seconds: say where it hangs, and stop.</summary>
        static void Watchdog(Thread main)
        {
            while (Environment.TickCount - beat < 40000) Thread.Sleep(500);
#pragma warning disable 618
            main.Suspend();
            string at;
            try { at = new StackTrace(main, false).ToString(); } finally { try { main.Resume(); } catch { } }
#pragma warning restore 618
            Console.WriteLine("FAIL it hangs:\n" + at);
            try { app.Kill(); } catch { }
            Environment.Exit(2);
        }

        static void Run()
        {
            Start();
            Shot("ready");
            app.Refresh();
            Console.WriteLine("ok   opens: " + app.WorkingSet64 / 1024 / 1024 + " MB, " + new FileInfo(exe).Length / 1024 + " KB file");
            var idle = app.TotalProcessorTime; Thread.Sleep(3000); app.Refresh();
            Check((app.TotalProcessorTime - idle).TotalMilliseconds < 50, "it does nothing while it waits: " + (app.TotalProcessorTime - idle).TotalMilliseconds + " ms of work in 3 s");

            // Start with the mouse: it must not click its own Stop button, only what you go to
            target.Reset(); Press("Start"); Thread.Sleep(700);
            Check(Has("Stop") && Shows("Move your mouse"), "after Start it waits for the mouse to leave");
            Shot("waiting");
            OnTarget(); Thread.Sleep(1050); Shot("running");
            Check(target.Count >= 9 && target.Count <= 13, "then it clicks where the mouse is: " + target.Count + " in a second");
            Press("Stop"); Thread.Sleep(300);
            Check(Has("Start") && Shows("Stopped after"), "Stop can be pressed with the mouse");

            Rate(10, 3000);
            Type("second", "100", true);
            Check(Shows("100 clicks every second"), "typing a speed");
            Rate(100, 3000);
            Type("second", "999", true); Click(80, 75);
            Check(Shows("100 clicks every second"), "never faster than 100 a second");
            Type("second", "", true); Key(0x2E);
            Check(Shows("100 clicks every second"), "an empty box keeps the last number");
            Press("minute"); Type("second", "120", true);
            Check(Shows("120 clicks every minute"), "clicks a minute");
            Rate(2, 3000);

            Press("second"); Type("second", "20", true);
            foreach (var b in new[] { "Right", "Middle", "Left" })
            {
                Press(b); target.Reset(); OnTarget(); Key(0x75); Thread.Sleep(500); Key(0x75);
                int i = b == "Left" ? 0 : b == "Right" ? 1 : 2;
                Check(target.By[i] >= 8 && target.By[i] == target.Count, b + " button: " + target.By[i]);
            }

            // a number of clicks, then it stops by itself
            Press("After clicks"); Type("After clicks", "7", false);
            target.Reset(); OnTarget(); Key(0x75); Thread.Sleep(1500);
            Check(target.Count == 7 && Shows("Done: 7 clicks"), "stops by itself after 7: " + target.Count);
            Press("Double"); target.Reset(); OnTarget(); Key(0x75); Thread.Sleep(1500);
            Check(target.Count == 14, "7 double clicks are 14 presses: " + target.Count);
            Press("Left"); Press("Never");

            // one spot
            Press("On one spot"); Thread.Sleep(600); Shot("picker", Screen.PrimaryScreen.Bounds);
            target.Reset(); Click(812, 333); Thread.Sleep(400);
            Check(target.Count == 0 && Shows("812, 333"), "picks a spot without clicking what's there");
            Shot("spot");
            SetCursorPos(600, 700); Key(0x75); Thread.Sleep(600); Key(0x75);
            Check(target.Count >= 8 && target.Last == new Point(812, 333), "clicks the spot: " + target.Count + " at " + target.Last);
            Press("On one spot"); Thread.Sleep(500); Key(0x1B); Thread.Sleep(400);
            Check(Shows("812, 333"), "picking again and Esc keeps the spot");
            SetWindowPos(app.MainWindowHandle, IntPtr.Zero, 650, 150, 0, 0, 5); target.Reset(); Thread.Sleep(200); Key(0x75); Thread.Sleep(500);
            Check(target.Count == 0 && Shows("This window covers"), "with its own window over the spot it waits");
            Key(0x75); SetWindowPos(app.MainWindowHandle, IntPtr.Zero, 60, 60, 0, 0, 5);
            Press("At my mouse");

            // another key
            Press("Key: F6"); Shot("key"); Key(0x45); Check(Shows("You need that key"), "E isn't taken as the key");
            Key(0x77); Check(Shows("Key: F8"), "F8 is");
            target.Reset(); OnTarget(); Key(0x75); Thread.Sleep(300); Check(target.Count == 0, "F6 does nothing now");
            keybd_event(0x10, 0, 0, IntPtr.Zero); Key(0x77); Thread.Sleep(300); int n = target.Count; Key(0x77); keybd_event(0x10, 0, 2, IntPtr.Zero);
            Check(n > 2 && Has("Start"), "F8 works with Shift held: " + n);

            // opening it again shows this one; closing remembers everything
            Process second; Open(exe, out second); Check(second.WaitForExit(5000) && !app.HasExited, "a second one doesn't open");
            app.CloseMainWindow(); Check(app.WaitForExit(5000), "it closes");
            var saved = File.ReadAllText(Ini);
            Open(exe, out app); Thread.Sleep(500);
            Check(Shows("Key: F8") && Shows("20 clicks every second"), "it remembers: " + saved.Replace("\r\n", " "));
            RECT r; GetWindowRect(app.MainWindowHandle, out r); Check(r.L == 60 && r.T == 60, "and where it was: " + r.L + ", " + r.T);

            // closing while it clicks: the button must not stay down
            OnTarget(); Key(0x77); Thread.Sleep(300); app.CloseMainWindow(); app.WaitForExit(5000); Thread.Sleep(200);
            Check(app.HasExited && Control.MouseButtons == MouseButtons.None, "closing while it clicks lets go of the mouse");

            // another app has the key: it still works
            target.Invoke(new Action(() => RegisterHotKey(target.Handle, 1, 0, 0x75)));
            Start(); Check(Shows("Another app uses F6"), "says that another app uses the key");
            target.Reset(); OnTarget(); Key(0x75); Thread.Sleep(500); Key(0x75); n = target.Count; Thread.Sleep(300);
            Check(n > 3 && target.Count == n, "and the key still starts and stops it: " + n);
            target.Invoke(new Action(() => UnregisterHotKey(target.Handle, 1)));
            Start("count=abc", "per=9", "button=-4", "key=65", "x=99999", "rubbish");
            Check(Shows("10 clicks every hour") && Shows("Key: F6"), "broken settings don't stop it");
        }

        /// <summary>Every text must fit, at every Windows scale, light and dark.</summary>
        static void Look_(string[] a)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);   // a mistake fails the check, not a dialog nobody sees
            Application.EnableVisualStyles();
            var form = new LiteForm();
            form.Show(); Application.DoEvents();
            var arrange = typeof(LiteForm).GetMethod("Arrange", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (float s in new[] { 1f, 1f, 1.25f, 1.5f, 2f })   // the same size twice: that's Windows going light or dark
            {
                arrange.Invoke(form, new object[] { s });
                Application.DoEvents();
                var tight = new List<string>();
                Fit(form, tight);
                Check(tight.Count == 0, "texts fit at " + s * 100 + "%" + (tight.Count > 0 ? ": " + string.Join(", ", tight.ToArray()) : ""));
                if (shots == null) continue;
                using (var b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); b.Save(Path.Combine(shots, "scale" + s * 100 + ".png"), ImageFormat.Png); }
            }
            form.Close();
            try { File.Delete(Ini); } catch { }
        }
        static void Fit(Control c, List<string> tight)
        {
            foreach (Control k in c.Controls)
            {
                Fit(k, tight);
                if (k is TextBox || k.Text.Length == 0) continue;
                int need = TextRenderer.MeasureText(k.Text, k.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + (k is Switch ? Look.S(42) : 0);
                if (need > k.Width) tight.Add("\"" + k.Text + "\" needs " + need + " of " + k.Width);
            }
        }
    }
}
