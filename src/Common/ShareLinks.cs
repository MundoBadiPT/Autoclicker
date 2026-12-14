using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AC
{
    /// <summary>
    /// One-click import: double-clicking a .acsession file, or an "Open in Autoclicker" link on the
    /// sharing page (autoclicker://import?url=https://...), starts Autoclicker with it.
    /// Registered for the current user only (no admin), by the app at start and removed by the uninstaller.
    /// </summary>
    static class ShareLinks
    {
        public const string Scheme = "autoclicker";
        const string ProgId = "Autoclicker.Session";
        const string Classes = @"Software\Classes\";

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, int flags, IntPtr a, IntPtr b);

        /// <summary>Points .acsession files and autoclicker:// links at this exe. Only writes what changed.</summary>
        public static void Register(string exe)
        {
            try
            {
                string cmd = "\"" + exe + "\" \"%1\"";
                string icon = "\"" + exe + "\",0";
                bool changed = false;
                changed |= Set(Classes + ".acsession", null, ProgId);
                changed |= Set(Classes + ProgId, null, AppInfo.Name + " session");
                changed |= Set(Classes + ProgId + @"\DefaultIcon", null, icon);
                changed |= Set(Classes + ProgId + @"\shell\open\command", null, cmd);
                changed |= Set(Classes + Scheme, null, "URL:" + AppInfo.Name);
                changed |= Set(Classes + Scheme, "URL Protocol", "");
                changed |= Set(Classes + Scheme + @"\DefaultIcon", null, icon);
                changed |= Set(Classes + Scheme + @"\shell\open\command", null, cmd);
                if (changed) SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        public static void Unregister()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Classes + ".acsession", true))
                    if (k != null && (k.GetValue(null) as string) == ProgId) k.DeleteValue("", false);
                Registry.CurrentUser.DeleteSubKeyTree(Classes + ProgId, false);
                Registry.CurrentUser.DeleteSubKeyTree(Classes + Scheme, false);
                SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        static bool Set(string key, string name, string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                if (k == null) return false;
                if ((k.GetValue(name) as string) == value) return false;
                k.SetValue(name ?? "", value);
                return true;
            }
        }

        /// <summary>The file or link Autoclicker was started with, or null.</summary>
        public static string FromArgs(string[] args)
        {
            foreach (var a in args)
            {
                string t = (a ?? "").Trim().Trim('"');
                if (t.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) return t;
                if (t.EndsWith(".acsession", StringComparison.OrdinalIgnoreCase) && File.Exists(t)) return Path.GetFullPath(t);
            }
            return null;
        }

        /// <summary>Where a second launch leaves its file or link for the running app to pick up.</summary>
        public static string RequestFile { get { return Path.Combine(AppInfo.DataDir, "import-request.txt"); } }

        public static void Leave(string request)
        {
            try
            {
                Directory.CreateDirectory(AppInfo.DataDir);
                File.AppendAllText(RequestFile, request.Replace("\r", "").Replace("\n", "") + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>Takes the waiting requests (and clears them).</summary>
        public static string[] Take()
        {
            try
            {
                if (!File.Exists(RequestFile)) return new string[0];
                var lines = File.ReadAllLines(RequestFile);
                File.Delete(RequestFile);
                return Array.FindAll(lines, l => l.Trim().Length > 0);
            }
            catch { return new string[0]; }
        }

        /// <summary>
        /// autoclicker://import?url=https%3A%2F%2F...&amp;name=Farm  ->  the https address (and a name, if given).
        /// Only https addresses are accepted.
        /// </summary>
        public static bool TryParseLink(string link, out Uri url, out string name)
        {
            url = null; name = null;
            if (string.IsNullOrEmpty(link)) return false;
            int q = link.IndexOf('?');
            if (q < 0) return false;
            string head = link.Substring(0, q).TrimEnd('/');
            if (!head.EndsWith("import", StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var part in link.Substring(q + 1).Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq), v = Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
                if (k == "url") { Uri u; if (Uri.TryCreate(v, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps) url = u; }
                else if (k == "name") name = v.Length > 60 ? v.Substring(0, 60) : v;
            }
            return url != null;
        }
    }
}
