using System;
using System.IO;
using System.Linq;

namespace AC
{
    /// <summary>Small text log in %APPDATA%\Autoclicker\Logs (one file per day, the last 14 days are kept).</summary>
    static class Log
    {
        static readonly object gate = new object();
        static bool trimmed;

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Autoclicker", "Logs"); }
        }

        public static string TodayFile { get { return Path.Combine(Dir, "autoclicker-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log"); } }

        public static void Info(string text) { Write("INFO ", text); }

        public static void Error(Exception ex, string where)
        {
            Write("ERROR", (where ?? "") + ": " + (ex == null ? "unknown error" : ex.ToString()));
        }

        static void Write(string level, string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Dir);
                    if (!trimmed) { trimmed = true; Trim(); }
                    var f = TodayFile;
                    if (File.Exists(f) && new FileInfo(f).Length > 2 * 1024 * 1024) return;   // runaway protection
                    File.AppendAllText(f, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + level + "  " + text + Environment.NewLine);
                }
            }
            catch { }
        }

        static void Trim()
        {
            try
            {
                foreach (var old in new DirectoryInfo(Dir).GetFiles("autoclicker-*.log").OrderByDescending(x => x.Name).Skip(14))
                    old.Delete();
            }
            catch { }
        }

        /// <summary>One line describing this PC, written at startup (helps when reading a log later).</summary>
        public static void Startup(string what)
        {
            string screens = "";
            try { screens = string.Join(" + ", System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds.Width + "x" + s.Bounds.Height)); } catch { }
            Info(what + " " + AppInfo.Version + "  |  " + Environment.OSVersion + (Environment.Is64BitProcess ? " x64" : " x86")
                 + "  |  .NET " + Environment.Version + "  |  screens " + screens + "  |  scale " + Theme.Scale.ToString("0.##"));
        }

        public static void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + Dir + "\"");
            }
            catch { }
        }
    }
}
