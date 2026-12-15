using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace AC
{
    /// <summary>Per-user install: no admin rights needed.</summary>
    static class Installer
    {
        public const string Version = AppInfo.Version;
        const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Autoclicker";

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Autoclicker"); }
        }
        public static string AppExe { get { return Path.Combine(Dir, "Autoclicker.exe"); } }
        public static string UninstExe { get { return Path.Combine(Dir, "Uninstall.exe"); } }
        static string StartMenuLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Autoclicker.lnk"); } }
        static string DesktopLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Autoclicker.lnk"); } }
        static string SettingsDir { get { return AppInfo.DataDir; } }

        public static bool IsInstalled { get { return File.Exists(AppExe); } }
        public static bool HasDesktopShortcut { get { return File.Exists(DesktopLnk); } }

        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static void CloseRunningApp()
        {
            // Ask a running Autoclicker (maybe hidden in the tray) to save and exit.
            try
            {
                System.Threading.EventWaitHandle h;
                if (System.Threading.EventWaitHandle.TryOpenExisting("Autoclicker.Exit.5b8e", out h))
                    using (h) h.Set();
            }
            catch { }
            // Give it time to save and close by itself. Forcing a program closed is something antivirus
            // behavior checks watch for, so that's only the last resort for a copy that's stuck.
            int me = Process.GetCurrentProcess().Id;
            var watch = Stopwatch.StartNew();
            int waited = 0, killed = 0;
            var deadline = DateTime.UtcNow.AddSeconds(10);
            foreach (var p in Process.GetProcessesByName("Autoclicker").Concat(Process.GetProcessesByName(AppInfo.InterimName)))
            {
                using (p)
                    try
                    {
                        if (p.Id == me) continue;
                        waited++;
                        int left = (int)Math.Max(500, (deadline - DateTime.UtcNow).TotalMilliseconds);
                        if (p.WaitForExit(left)) continue;
                        killed++;
                        p.Kill();
                        p.WaitForExit(2500);
                    }
                    catch { }
            }
            if (waited > 0)
                Log.Info("Setup: the app took " + Secs(watch) + " to close" + (killed > 0 ? " (didn't close by itself, forced " + killed + ")" : ""));
        }

        const string SampleSha256 = "bbd7e54165631e1d48b2a51c10f6214eeb65efafbd8e451e288cc534a5dae733";

        /// <summary>Set by Install: the app was hidden in the tray when it closed, so reopen it there.</summary>
        public static bool ReopenInTray;

        static string Secs(Stopwatch w) { return (w.ElapsedMilliseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"; }

        public static void Install(bool desktopShortcut)
        {
            var total = Stopwatch.StartNew();
            Directory.CreateDirectory(Dir);
            CloseRunningApp();
            ReopenInTray = false;
            try
            {
                string flag = AppInfo.ReopenInTrayFlag;
                if (File.Exists(flag))
                {
                    // only a fresh note counts: one left by an old crash shouldn't hide the app forever
                    ReopenInTray = DateTime.UtcNow - File.GetLastWriteTimeUtc(flag) < TimeSpan.FromMinutes(2);
                    File.Delete(flag);
                }
            }
            catch { }

            var step = Stopwatch.StartNew();
            string tmp = AppExe + ".new";
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Autoclicker.exe"))
            {
                if (s == null) throw new Exception("The installer is damaged (app missing). Please download it again.");
                using (var f = File.Create(tmp)) s.CopyTo(f);
            }
            Retry("replace the app", () =>
            {
                if (File.Exists(AppExe)) File.Delete(AppExe);
                File.Move(tmp, AppExe);
            });

            if (!SamePath(Self, UninstExe)) Retry("copy the uninstaller", () => File.Copy(Self, UninstExe, true));
            Log.Info("Setup: copied the files in " + Secs(step));
            step.Restart();

            // Older versions put a sample picture ("Tap button") in the Images folder, and put it back after
            // every update. New installs start empty. Remove the sample only if it's untouched (same bytes),
            // so a picture someone saved with that name is never deleted.
            try
            {
                string sample = Path.Combine(AppInfo.ImagesDir, "Tap button.png");
                if (File.Exists(sample) && new FileInfo(sample).Length < 1024 * 1024)
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var f = File.OpenRead(sample))
                        if (BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(SampleSha256, StringComparison.OrdinalIgnoreCase))
                        {
                            f.Close();
                            File.Delete(sample);
                        }
            }
            catch { }

            CreateShortcut(StartMenuLnk, AppExe);
            if (desktopShortcut) CreateShortcut(DesktopLnk, AppExe);
            Log.Info("Setup: shortcuts in " + Secs(step));

            // keep "Start with Windows" pointing at the installed copy
            try
            {
                using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (rk != null && rk.GetValue("Autoclicker") != null)
                        rk.SetValue("Autoclicker", "\"" + AppExe + "\" --background");
            }
            catch { }

            long bytes = new FileInfo(AppExe).Length + new FileInfo(UninstExe).Length;
            using (var k = Registry.CurrentUser.CreateSubKey(UninstKey))
            {
                k.SetValue("DisplayName", AppInfo.Name);
                k.SetValue("DisplayVersion", Version);
                Log.Info("Installed version " + Version);
                k.SetValue("Publisher", AppInfo.Author);
                k.SetValue("DisplayIcon", AppExe + ",0");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + UninstExe + "\" /uninstall");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            RemoveInterimInstall();
            Log.Info("Setup: install done in " + Secs(total));
        }

        /// <summary>
        /// Windows says "access denied" for a short while when a file is still held open: by antivirus scanning
        /// the new file, or by an app that was just closed and hasn't let go of its .exe yet. Try again for up to 10 s.
        /// </summary>
        static void Retry(string what, Action work)
        {
            var watch = Stopwatch.StartNew();
            for (int tries = 1; ; tries++)
            {
                try
                {
                    work();
                    if (tries > 1) Log.Info("Setup: could " + what + " after " + tries + " tries (" + Secs(watch) + "), the file was busy");
                    return;
                }
                catch (Exception ex)
                {
                    if (!(ex is UnauthorizedAccessException || ex is IOException) || watch.ElapsedMilliseconds > 10000) throw;
                    System.Threading.Thread.Sleep(250);
                }
            }
        }

        /// <summary>A test build was briefly installed as "MundoMacro". Remove its shortcuts, Apps entry and folder.</summary>
        static void RemoveInterimInstall()
        {
            string n = AppInfo.InterimName;
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), n + ".lnk"));
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), n + ".lnk"));
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + n, false); } catch { }
            try
            {
                using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (rk != null && rk.GetValue(n) != null)
                    {
                        rk.DeleteValue(n, false);
                        rk.SetValue("Autoclicker", "\"" + AppExe + "\" --background");   // keep "Start with Windows" on
                    }
            }
            catch { }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", n);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        public static void Launch(bool inTray = false)
        {
            Log.Info("Setup: opening the new version" + (inTray ? " in the tray" : ""));
            Process.Start(new ProcessStartInfo(AppExe, inTray ? "--background" : "") { UseShellExecute = true, WorkingDirectory = Dir });
        }

        /// <summary>
        /// The screen the app is on: its window if it's showing, else where it last saved its position.
        /// The installer opens there, not on whichever screen the mouse happens to be.
        /// </summary>
        public static System.Drawing.Rectangle? AppScreen()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("Autoclicker"))
                    using (p)
                    {
                        IntPtr h = p.MainWindowHandle;
                        if (h != IntPtr.Zero && Native.IsWindowVisible(h) && !Native.IsIconic(h))
                            return System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
                    }
            }
            catch { }
            try
            {
                string ini = Path.Combine(AppInfo.DataDir, "settings.ini");
                if (!File.Exists(ini)) return null;
                int x = int.MinValue, y = int.MinValue, n;
                foreach (var line in File.ReadAllLines(ini))
                {
                    if (line.StartsWith("winX=") && int.TryParse(line.Substring(5), out n)) x = n;
                    else if (line.StartsWith("winY=") && int.TryParse(line.Substring(5), out n)) y = n;
                }
                if (x == int.MinValue || y == int.MinValue) return null;
                return System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x + 40, y + 40)).WorkingArea;
            }
            catch { return null; }
        }

        /// <summary>Another setup is already open: bring it to the front.</summary>
        public static void FocusOtherSetup()
        {
            int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                    try
                    {
                        if (p.Id == me || p.MainWindowHandle == IntPtr.Zero) continue;
                        string t = p.MainWindowTitle ?? "";
                        if (t == AppInfo.Name + " Setup" || t == "Uninstall " + AppInfo.Name)
                        {
                            Native.ShowWindow(p.MainWindowHandle, 9);   // SW_RESTORE
                            Native.SetForegroundWindow(p.MainWindowHandle);
                            return;
                        }
                    }
                    catch { }
        }

        public static void Uninstall()
        {
            CloseRunningApp();
            TryDelete(StartMenuLnk);
            TryDelete(DesktopLnk);
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false); } catch { }
            try { using (var rk = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (rk != null) rk.DeleteValue("Autoclicker", false); } catch { }
            ShareLinks.Unregister();
            try { BgTask.Remove(); } catch { }
            try { if (Directory.Exists(SettingsDir)) Directory.Delete(SettingsDir, true); } catch { }
            TryDelete(AppExe);
            if (!IsInsideDir(Self))
            {
                try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
            }
        }

        static bool IsInsideDir(string file)
        {
            string d = Path.GetFullPath(Dir).TrimEnd('\\') + "\\";
            return Path.GetFullPath(file).StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The uninstaller can't delete itself while running, so a hidden helper removes the folder after we exit.</summary>
        public static void CleanupAfterExit()
        {
            if (!IsInsideDir(Self) || !Directory.Exists(Dir)) return;
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + Dir + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath()
                };
                Process.Start(psi);
            }
            catch { }
        }

        static void TryDelete(string f)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }

        static void CreateShortcut(string lnk, string target)
        {
            ShellLink.Create(lnk, target, Path.GetDirectoryName(target), AppInfo.Name, target, 0);
        }
    }
}
