using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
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

        /// <summary>
        /// Adds the task if it's missing or points at another copy. Returns false (and logs why) if Windows refused.
        /// An existing, correct task is left alone, so starting the app doesn't rewrite it every time.
        /// </summary>
        public static bool Set(string exe)
        {
            if (Points(exe)) return true;
            string err;
            if (Create(exe, true, out err)) return true;
            // some PCs don't let a normal user add a sign-in trigger: the hourly one is enough
            if (Create(exe, false, out err)) return true;
            Log.Info("Couldn't add the background update check: " + err);
            return false;
        }

        public static void Remove()
        {
            object folder = null;
            try
            {
                folder = Folder();
                Call(folder, "DeleteTask", Name, 0);
            }
            catch { }   // not there
            finally { Release(folder); }
        }

        public static bool Exists()
        {
            return TaskXml() != null;
        }

        /// <summary>The task is there and starts this exe.</summary>
        static bool Points(string exe)
        {
            string xml = TaskXml();
            return xml != null && xml.IndexOf("<Command>" + SecurityElement.Escape(exe) + "</Command>", StringComparison.OrdinalIgnoreCase) >= 0
                && xml.IndexOf(Arg, StringComparison.Ordinal) >= 0;
        }

        static string TaskXml()
        {
            object folder = null, task = null;
            try
            {
                folder = Folder();
                task = Call(folder, "GetTask", Name);
                return task.GetType().InvokeMember("Xml", BindingFlags.GetProperty, null, task, null) as string;
            }
            catch { return null; }
            finally { Release(task); Release(folder); }
        }

        // The task is made through Windows' Task Scheduler API (the same one Windows' own tools use), not by
        // starting schtasks.exe with a file from the temp folder: antivirus behavior checks flag that pattern.

        static object Folder()
        {
            Type t = Type.GetTypeFromProgID("Schedule.Service");
            if (t == null) throw new InvalidOperationException("Task Scheduler isn't available");
            object svc = Activator.CreateInstance(t);
            Call(svc, "Connect");
            return Call(svc, "GetFolder", "\\");
        }

        static object Call(object o, string method, params object[] args)
        {
            try { return o.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, o, args); }
            catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
        }

        static void Release(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { }
        }

        static bool Create(string exe, bool atLogon, out string err)
        {
            err = "";
            string user = Environment.UserDomainName + "\\" + Environment.UserName;
            string start = DateTime.Now.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ss");
            var x = new StringBuilder();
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
            object folder = null, task = null;
            try
            {
                folder = Folder();
                // 6 = create or update, 3 = run as the signed-in user, only while signed in (no password stored)
                task = Call(folder, "RegisterTask", Name, x.ToString(), 6, null, null, 3);
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
            finally { Release(task); Release(folder); }
        }
    }
}
