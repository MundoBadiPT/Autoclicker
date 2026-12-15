using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    static class SetupProgram
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            SavedLook.ApplySaved();   // the app's theme and accent; the base theme on a first install

            bool uninstall = args.Any(a => a.Trim('/', '-').Equals("uninstall", StringComparison.OrdinalIgnoreCase));
            bool update = !uninstall && args.Any(a => a.Trim('/', '-').Equals("update", StringComparison.OrdinalIgnoreCase));
            bool noLaunch = update && args.Any(a => a.Trim('/', '-').Equals("nolaunch", StringComparison.OrdinalIgnoreCase));
            if (update) Log.Info("Setup " + AppInfo.Version + " started for an update" + (noLaunch ? " (quiet)" : ""));
            bool first;
            using (var one = new System.Threading.Mutex(true, "Autoclicker.Setup.5b8e", out first))
            {
                if (!first)
                {
                    // already running (for example "Update now" pressed twice): that one does the job.
                    // A second one would close the app the first just reopened and install it all over again.
                    Installer.FocusOtherSetup();
                    return;
                }
                try
                {
                    if (noLaunch && Installer.IsInstalled)
                    {
                        // "Update when I close it": the app closed on purpose, so update quietly with no window
                        Installer.Install(Installer.HasDesktopShortcut);
                        return;
                    }
                    Application.Run(new SetupForm(uninstall, update, noLaunch));
                }
                catch (Exception ex)
                {
                    Log.Error(ex, update ? "update install" : "setup");
                    MessageBox.Show("Setup ran into a problem:\n\n" + ex.Message, AppInfo.Name + " Setup",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
