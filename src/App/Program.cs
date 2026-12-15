using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    static class Program
    {
        // Named events: a second launch asks the running app to show itself;
        // the installer asks it to exit before updating/uninstalling.
        public const string ShowEventName = "Autoclicker.Show.5b8e";
        public const string ExitEventName = "Autoclicker.Exit.5b8e";
        public const string InstanceName = "Autoclicker.SingleInstance.5b8e";

        [STAThread]
        static void Main(string[] args)
        {
            Native.UsePerMonitorDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => ShowError(e.Exception, "window", false);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowError(e.ExceptionObject as Exception, "background", e.IsTerminating);

            AppInfo.DetectPortable(Application.ExecutablePath);
            bool background = args.Any(a => a.Trim('-', '/').Equals("background", StringComparison.OrdinalIgnoreCase));
            bool restart = args.Any(a => a.Trim('-', '/').Equals("restart", StringComparison.OrdinalIgnoreCase));
            bool showUpdate = args.Any(a => a.Trim('-', '/').Equals("show-update", StringComparison.OrdinalIgnoreCase));

            // started by the background update check task: check quietly, notify if there's something new, exit
            if (args.Any(a => a.Trim('-', '/').Equals("check-update", StringComparison.OrdinalIgnoreCase)))
            {
                try { BgCheck.Run(); } catch (Exception ex) { Log.Error(ex, "background update check"); }
                return;
            }

            // a shared session or link to import: left in a file for whichever window picks it up
            string import = ShareLinks.FromArgs(args);
            if (import != null) ShareLinks.Leave(import);

            bool first;
            using (var mtx = new Mutex(true, InstanceName, out first))
            {
                if (!first && restart)
                {
                    // started by "restart": wait for the old window to finish closing
                    try { first = mtx.WaitOne(15000); } catch (AbandonedMutexException) { first = true; }
                }
                if (!first)
                {
                    EventWaitHandle h;
                    if (EventWaitHandle.TryOpenExisting(ShowEventName, out h)) using (h) h.Set();
                    return;
                }

                Updater.CleanOldExe();
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
                Log.Startup(AppInfo.Name + " started:");
                try
                {
                    var st = Settings.Load();
                    Theme.Scale *= Settings.UiScales[Math.Max(0, Math.Min(2, st.UiScale))];
                    Theme.UseTheme(st.EffectiveTheme());
                    Theme.UseAccent(st.Accent);
                    Theme.IconColors = st.IconColors();
                }
                catch { }
                Application.AddMessageFilter(new WheelRedirect());

                using (var showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                using (var exitEvt = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName))
                {
                    var form = new MainForm(background && !showUpdate) { OpenUpdateOnStart = showUpdate };
                    var listener = new Thread(() =>
                    {
                        while (true)
                        {
                            int i = WaitHandle.WaitAny(new WaitHandle[] { showEvt, exitEvt });
                            try
                            {
                                if (!form.IsHandleCreated || form.IsDisposed) continue;
                                if (i == 0) form.BeginInvoke(new Action(() => { form.ShowFromTray(); form.ProcessImports(); }));
                                else { form.BeginInvoke(new Action(form.ExitForUpdate)); return; }
                            }
                            catch { return; }
                        }
                    }) { IsBackground = true };
                    listener.Start();
                    Application.Run(form);
                }
            }
        }

        static int lastErrorBox;

        static void ShowError(Exception ex, string where, bool closing)
        {
            Log.Error(ex, where + (closing ? " (app closing)" : ""));
            if (!closing && Environment.TickCount - lastErrorBox < 10000) return;   // don't stack message boxes
            lastErrorBox = Environment.TickCount;
            var r = MessageBox.Show("Something went wrong" + (closing ? " and Autoclicker has to close" : "") + ":\n\n"
                + (ex == null ? "Unknown error" : ex.Message)
                + "\n\nThe details were saved in a log file. Open the logs folder?\n(You can send that file to get it fixed.)",
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Error);
            if (r == DialogResult.Yes) Log.OpenFolder();
        }
    }
}
