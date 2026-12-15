using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;

namespace AC
{
    /// <summary>
    /// The background update check: a per-user Windows scheduled task (no admin rights) that starts
    /// "Autoclicker.exe --check-update" every hour and 2 minutes after you sign in. The app keeps it in step
    /// with Settings > Updates; the uninstaller removes it.
    /// </summary>
    static class BgTask
    {
        public const string Name = "Autoclicker update check";
        public const string Arg = "--check-update";

        /// <summary>Creates or replaces the task. Returns false (and logs why) if Windows refused.</summary>
        public static bool Set(string exe)
        {
            string err;
            if (Create(exe, true, out err)) return true;
            // some PCs don't let a normal user add a sign-in trigger: the hourly one is enough
            if (Create(exe, false, out err)) return true;
            Log.Info("Couldn't add the background update check: " + err);
            return false;
        }

        public static void Remove()
        {
            string err;
            if (Exists()) Run("/Delete /F /TN \"" + Name + "\"", out err);
        }

        public static bool Exists()
        {
            string err;
            return Run("/Query /TN \"" + Name + "\"", out err) == 0;
        }

        static bool Create(string exe, bool atLogon, out string err)
        {
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            string start = DateTime.Now.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ss");
            var x = new StringBuilder();
            x.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
            x.Append("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n");
            x.Append("  <RegistrationInfo><Author>" + AppInfo.Name + "</Author><Description>Checks GitHub for a new " + AppInfo.Name
                + " version while the app is closed, and shows a notification. Turn it off in " + AppInfo.Name + ": Settings, Updates.</Description></RegistrationInfo>\r\n");
            x.Append("  <Triggers>\r\n");
            x.Append("    <TimeTrigger><Repetition><Interval>PT1H</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><StartBoundary>" + start + "</StartBoundary><Enabled>true</Enabled></TimeTrigger>\r\n");
            if (atLogon) x.Append("    <LogonTrigger><Enabled>true</Enabled><Delay>PT2M</Delay><UserId>" + SecurityElement.Escape(user) + "</UserId></LogonTrigger>\r\n");
            x.Append("  </Triggers>\r\n");
            x.Append("  <Principals><Principal id=\"Author\"><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n");
            x.Append("  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><RunOnlyIfNetworkAvailable>true</RunOnlyIfNetworkAvailable>"
                + "<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand>"
                + "<Enabled>true</Enabled><Hidden>false</Hidden><ExecutionTimeLimit>PT5M</ExecutionTimeLimit><Priority>7</Priority></Settings>\r\n");
            x.Append("  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>" + Arg
                + "</Arguments><WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(exe)) + "</WorkingDirectory></Exec></Actions>\r\n");
            x.Append("</Task>\r\n");
            string tmp = Path.Combine(Path.GetTempPath(), "autoclicker-update-task.xml");
            try
            {
                File.WriteAllText(tmp, x.ToString(), Encoding.Unicode);
                return Run("/Create /F /TN \"" + Name + "\" /XML \"" + tmp + "\"", out err) == 0;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        static int Run(string args, out string output)
        {
            output = "";
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    var errTask = p.StandardError.ReadToEndAsync();
                    string o = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } output = "schtasks timed out"; return -1; }
                    output = (o + " " + errTask.Result).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception ex) { output = ex.Message; return -1; }
        }
    }
}
