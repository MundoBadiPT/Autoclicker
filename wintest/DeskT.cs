using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
namespace AC {
static class DeskT {
  delegate bool Each(IntPtr h, IntPtr l); delegate IntPtr Hook(int n, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Hook h, IntPtr m, uint t);
  [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr k, int n, IntPtr w, IntPtr l);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  static int clicks, bad; static Hook keep; static string me; const int X = 950, Y = 560;
  static void Key(byte k) { keybd_event(k, 0, 0, IntPtr.Zero); Thread.Sleep(60); keybd_event(k, 0, 2, IntPtr.Zero); }
  static string Front() { var h = GetForegroundWindow(); var c = new StringBuilder(99); var t = new StringBuilder(99); GetClassName(h, c, 99); GetWindowText(h, t, 99); return "'" + t + "' [" + c.ToString().Split('.')[0] + "]"; }
  static Process Open(string t) { var p = Process.Start(new ProcessStartInfo(me, "win " + t) { UseShellExecute = false, CreateNoWindow = true }); Thread.Sleep(500); p.Refresh(); for (int i = 0; i < 50 && p.MainWindowHandle == IntPtr.Zero; i++) { Thread.Sleep(50); p.Refresh(); } Show(p); return p; }
  static void Show(Process p) { keybd_event(0x12, 0, 0, IntPtr.Zero); ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); keybd_event(0x12, 0, 2, IntPtr.Zero); SetCursorPos(X, Y); Thread.Sleep(900); }
  static void Desktop() { var t = Type.GetTypeFromProgID("Shell.Application"); t.InvokeMember("MinimizeAll", BindingFlags.InvokeMethod, null, Activator.CreateInstance(t), null); SetCursorPos(X, Y); Thread.Sleep(1800); }
  [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each f, IntPtr l);
  static string Title(Process p) { p.Refresh(); var r = new List<string>(); EnumChildWindows(p.MainWindowHandle, (h, l) => { var t = new StringBuilder(200); GetWindowText(h, t, 200); var x = t.ToString(); if (x.Contains("aused") || x.Contains("tart") || x.Contains("top")) r.Add(x); return true; }, IntPtr.Zero); return p.MainWindowTitle + ": " + string.Join(" / ", r.Take(8)); }
  static void Shot() { using (var b = new Bitmap(Screen.PrimaryScreen.Bounds.Width, Screen.PrimaryScreen.Bounds.Height)) using (var g = Graphics.FromImage(b)) using (var m = new MemoryStream()) { g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(m, System.Drawing.Imaging.ImageFormat.Jpeg); Console.WriteLine("SHOT " + Convert.ToBase64String(m.ToArray())); } }
  static int Count(string what, int want) { Thread.Sleep(300); clicks = 0; Thread.Sleep(2500); int n = clicks; bool ok = want < 0 || (want == 0 ? n == 0 : n >= 5);
    if (!ok) bad++; Console.WriteLine((want < 0 ? "SEEN " : ok ? "ok   " : "FAIL ") + what.PadRight(34) + n + " clicks in 2.5 s, in front: " + Front()); return n; }
  static void Run(string exe, int mode, string kind) {
    var first = Process.Start(exe); Thread.Sleep(6000); first.Refresh(); first.CloseMainWindow(); Thread.Sleep(1500); if (!first.HasExited) first.Kill(); Thread.Sleep(400);
    var s = Settings.Load(); s.Mode = mode; s.Tours = 255; s.LimitOn = false; s.X = X; s.Y = Y; s.CurSlot = 0; s.WinX = 0; s.WinY = 0;
    s.Slots[0].Clear(); s.Slots[0].Add(new MacroStep { Kind = StepKind.Click, At = true, X = X, Y = Y }); s.Slots[0].Add(new MacroStep { Kind = StepKind.Wait, Ms = 100 });
    s.Points.Clear(); s.Points.Add(new ClickPoint { X = X, Y = Y, ExtraMs = 60 }); s.Save();
    var ini = Path.Combine(AppInfo.DataDir, "settings.ini"); var drop = new[] { "tutorialSeen=", "inviteSeen=", "tours=", "startDelay=", "pauseAway=", "stopGameClosed=", "onlyInFront=", "stopWithWindow=" };
    var l = File.ReadAllLines(ini).Where(x => !drop.Any(d => x.TrimStart('\uFEFF').StartsWith(d))).ToList(); l.AddRange(new[] { "startDelay=0", "tutorialSeen=1", "inviteSeen=1", "tours=255", "pauseAway=1", "stopGameClosed=1" });   // what 1.55.0 saved for everybody
    if (kind == "optin" || kind == "desk") l.AddRange(new[] { "onlyInFront=1", "stopWithWindow=1" });
    File.WriteAllLines(ini, l, new UTF8Encoding(true));
    var app = Process.Start(exe); Thread.Sleep(5000);
    int on = kind == "old" ? -1 : 1, away = kind == "old" ? -1 : kind == "optin" ? 0 : 1;
    if (kind == "desk") { Desktop(); Key(0x75); for (int i = 0; i < 5; i++) { Thread.Sleep(700); Console.WriteLine("SEEN state " + Title(app)); } Count("a first run on the desktop", -1); Shot(); var q = Open("GameQ"); Count("then a window", -1); q.Kill(); Desktop(); Count("desktop again", -1); Key(0x75); app.Kill(); goto logs; }
    var a = Open("GameA"); Key(0x75); Thread.Sleep(3500);
    Count("the first window", on == -1 ? 1 : on);
    Desktop(); Count("the desktop", away);
    var b = Open("OtherB"); Count("another window", away);
    Show(a); Count("the first window again", on);
    Show(b); Thread.Sleep(200); a.Kill(); a.WaitForExit(); Thread.Sleep(900); int n = Count("the first window was closed", away);
    if (n > 0) Key(0x75); Thread.Sleep(800); Count("after pressing Stop", 0);
    b.Kill(); Desktop(); Key(0x75); Thread.Sleep(3500); Count("started on the desktop", kind == "optin" ? -1 : on); if (kind != "new") { Shot(); Console.WriteLine("SEEN state " + Title(app)); }
    b = Open("OtherC"); Count("then a window opens", away); b.Kill(); Thread.Sleep(900); Count("and closes", kind == "optin" ? -1 : away);
    if (app.HasExited) { bad++; Console.WriteLine("FAIL the app closed itself"); } else app.Kill();
    logs:
    foreach (var f in Directory.GetFiles(Path.Combine(AppInfo.DataDir, "Logs"))) foreach (var x in File.ReadAllLines(f)) if (kind != "new" || x.Contains("ERROR") || x.Contains("Run ended") || x.Contains("Stopped")) Console.WriteLine("log  " + x);
  }
  [STAThread] static int Main(string[] a) {
    SetProcessDPIAware(); me = Assembly.GetExecutingAssembly().Location;
    if (a[0] == "win") { Application.Run(new Form { Text = a[1], StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(600, 250, 660, 500) }); return 0; }
    keep = (n, w, p) => { if (n >= 0 && (int)w == 0x201) Interlocked.Increment(ref clicks); return CallNextHookEx(IntPtr.Zero, n, w, p); };
    SetWindowsHookEx(14, keep, GetModuleHandle(null), 0);
    var t = new Thread(() => { try { Run(Path.GetFullPath(a[1]), int.Parse(a[2]), a[0]); } catch (Exception ex) { bad++; Console.WriteLine("FAIL " + ex); } Console.WriteLine(bad == 0 ? "ALL GOOD" : "FAILED " + bad); Environment.Exit(bad); });
    t.SetApartmentState(ApartmentState.STA); t.Start(); Application.Run(); return 0;
  }
}}
