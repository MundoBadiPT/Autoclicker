using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The update check that runs while the app is closed ("Autoclicker.exe --check-update", started by the
    /// scheduled task in BgTask). It checks GitHub on the same schedule as the app, and if there's a new version
    /// it shows a Windows notification. Clicking it opens the app with the update prompt.
    /// </summary>
    static class BgCheck
    {
        public const string ShowArg = "--show-update";

        static string InstalledExe
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Autoclicker", "Autoclicker.exe"); }
        }

        /// <summary>Only the installed copy owns the task (a portable or test copy leaves it alone).</summary>
        static bool IsInstalledCopy
        {
            get
            {
                if (AppInfo.PortableDir != null) return false;
                try { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            }
        }

        /// <summary>Adds or removes the scheduled task to match the settings. Runs in the background.</summary>
        public static void Sync(bool on)
        {
            if (!IsInstalledCopy) return;
            string exe = Application.ExecutablePath;
            var t = new Thread(() =>
            {
                try
                {
                    if (on) { if (BgTask.Set(exe)) Log.Info("Background update check is on"); }
                    else { BgTask.Remove(); }
                }
                catch (Exception ex) { Log.Error(ex, "background update check task"); }
            }) { IsBackground = true };
            t.Start();
        }

        static readonly TimeSpan[] Every = { TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromDays(1) };

        /// <summary>Time for an automatic check? (every 30 min / hour / day, or never). Shared with the app.</summary>
        public static bool Due(int every, string lastCheck)
        {
            if (every < 0 || every >= Every.Length) return false;
            DateTime last;
            if (!DateTime.TryParse(lastCheck, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out last)) return true;
            var since = DateTime.UtcNow - last;
            return since < TimeSpan.Zero || since >= Every[every];
        }

        /// <summary>The "--check-update" run: quiet unless there's something new.</summary>
        public static void Run()
        {
            // the app is open: it checks by itself
            Mutex open;
            if (Mutex.TryOpenExisting(Program.InstanceName, out open)) { open.Dispose(); return; }

            var st = Settings.Load();
            if (!st.BgCheck || !Due(st.UpdateEvery, st.LastUpdateCheck)) return;
            st.LastUpdateCheck = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            st.Save();

            Updater.Release r;
            try { r = Updater.Latest(); }
            catch (Exception ex) { Log.Info("Background update check: couldn't reach GitHub (" + ex.Message + ")"); return; }
            if (!Updater.IsNewer(r)) return;
            if (string.Equals(st.SkipVersion, r.Tag, StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(st.BgNotified, r.Tag, StringComparison.OrdinalIgnoreCase)) return;   // one notification per version; the app asks when you open it

            st = Settings.Load();   // fresh, in case the app saved meanwhile
            st.BgNotified = r.Tag;
            st.Save();
            Log.Info("Background update check: " + r.Ver + " is out, showing a notification");
            Notify(r);
        }

        static void Notify(Updater.Release r)
        {
            Application.EnableVisualStyles();
            SavedLook.ApplySaved();   // the icon in your colors
            using (var ni = new NotifyIcon { Icon = Theme.AppIcon(), Text = AppInfo.Name + " " + r.Ver + " is out", Visible = true })
            using (var quit = new System.Windows.Forms.Timer { Interval = 60000 })
            {
                Action open = () =>
                {
                    try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, ShowArg) { UseShellExecute = false }); } catch { }
                    Application.ExitThread();
                };
                ni.BalloonTipClicked += (s, e) => open();
                ni.MouseClick += (s, e) => open();
                ni.BalloonTipClosed += (s, e) => Application.ExitThread();
                quit.Tick += (s, e) => Application.ExitThread();
                ni.ShowBalloonTip(15000, AppInfo.Name + " " + r.Ver + " is out", "Click here to see what's new and update.", ToolTipIcon.None);   // no big blue "i"
                quit.Start();
                Application.Run();
                ni.Visible = false;
            }
        }
    }
}
