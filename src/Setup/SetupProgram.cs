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

            bool uninstall = args.Any(a => a.Trim('/', '-').Equals("uninstall", StringComparison.OrdinalIgnoreCase));
            bool update = !uninstall && args.Any(a => a.Trim('/', '-').Equals("update", StringComparison.OrdinalIgnoreCase));
            bool noLaunch = update && args.Any(a => a.Trim('/', '-').Equals("nolaunch", StringComparison.OrdinalIgnoreCase));
            try
            {
                Application.Run(new SetupForm(uninstall, update, noLaunch));
            }
            catch (Exception ex)
            {
                MessageBox.Show("Setup ran into a problem:\n\n" + ex.Message, AppInfo.Name + " Setup",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
