using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AC
{
    /// <summary>
    /// The Microsoft Store copy runs inside an MSIX package. Microsoft signs it, so Windows never shows
    /// "Windows protected your PC" for it. Inside a package the Store does the updates, and the package
    /// declares file links and Start with Windows itself, so the app skips its own versions of those.
    /// </summary>
    static class StoreApp
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetCurrentPackageFamilyName(ref uint length, StringBuilder name);

        static bool? isStore;
        static string family;

        /// <summary>True when running from the Microsoft Store (MSIX) package.</summary>
        public static bool IsStore { get { if (isStore == null) Detect(); return isStore.Value; } }

        /// <summary>The package family name, or null outside the Store copy.</summary>
        public static string FamilyName { get { if (isStore == null) Detect(); return family; } }

        static void Detect()
        {
            try
            {
                uint len = 0;
                int r = GetCurrentPackageFamilyName(ref len, null);   // 15700 = not packaged, 122 = buffer too small
                if (r == 122 && len > 0)
                {
                    var sb = new StringBuilder((int)len);
                    if (GetCurrentPackageFamilyName(ref len, sb) == 0) family = sb.ToString();
                }
            }
            catch { family = null; }   // Windows 7: no packages at all
            isStore = family != null;
        }

        /// <summary>
        /// The Store copy's startup task can't pass --background, so a Store copy started with no arguments
        /// within 2 minutes of the desktop (explorer.exe) starting is taken as Start with Windows: it opens in the tray.
        /// </summary>
        public static bool StartedBySignIn(string[] args)
        {
            if (!IsStore || args.Length > 0) return false;
            try
            {
                DateTime me = Process.GetCurrentProcess().StartTime;
                foreach (var p in Process.GetProcessesByName("explorer"))
                {
                    try { if ((me - p.StartTime).TotalMinutes < 2) return true; }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return false;
        }

        /// <summary>Opens the Store's Downloads and updates page.</summary>
        public static void OpenUpdates()
        {
            try { Process.Start("ms-windows-store://downloadsandupdates"); } catch { }
        }

        /// <summary>Opens Settings > Apps > Startup, where the Store copy is turned on or off.</summary>
        public static void OpenStartupSettings()
        {
            try { Process.Start("ms-settings:startupapps"); } catch { }
        }
    }
}
