using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace AC
{
    /// <summary>
    /// Reads and writes .lnk shortcuts through Windows' own shortcut API (IShellLink), the way normal installers do.
    /// It used to go through the "WScript.Shell" script host, which antivirus behavior checks treat as suspicious.
    /// </summary>
    static class ShellLink
    {
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        static readonly Guid ClsidShellLink = new Guid("00021401-0000-0000-C000-000000000046");
        const int STGM_READ = 0;
        const uint SLGP_RAWPATH = 4;

        static IShellLinkW New()
        {
            return (IShellLinkW)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidShellLink));
        }

        static void Release(object o)
        {
            try { if (o != null) Marshal.ReleaseComObject(o); } catch { }
        }

        /// <summary>Writes a shortcut to <paramref name="target"/> (replacing one that's there).</summary>
        public static void Create(string lnk, string target, string workDir, string description, string iconPath, int iconIndex)
        {
            var sl = New();
            try
            {
                sl.SetPath(target);
                sl.SetWorkingDirectory(workDir);
                sl.SetDescription(description);
                sl.SetIconLocation(iconPath, iconIndex);
                ((IPersistFile)sl).Save(lnk, true);
            }
            finally { Release(sl); }
        }

        /// <summary>Reads where a shortcut points and its icon ("path,index", or "" when it has none).</summary>
        public static bool Read(string lnk, out string target, out string icon)
        {
            target = icon = "";
            var sl = New();
            try
            {
                ((IPersistFile)sl).Load(lnk, STGM_READ);
                var sb = new StringBuilder(1024);
                sl.GetPath(sb, sb.Capacity, IntPtr.Zero, SLGP_RAWPATH);
                target = Environment.ExpandEnvironmentVariables(sb.ToString());
                var ib = new StringBuilder(1024);
                int idx;
                sl.GetIconLocation(ib, ib.Capacity, out idx);
                icon = ib.Length == 0 ? "" : ib + "," + idx;
                return true;
            }
            catch { return false; }
            finally { Release(sl); }
        }

        /// <summary>Changes only the icon of an existing shortcut.</summary>
        public static void SetIcon(string lnk, string iconPath, int iconIndex)
        {
            var sl = New();
            try
            {
                var pf = (IPersistFile)sl;
                pf.Load(lnk, 2 /* STGM_READWRITE */);
                sl.SetIconLocation(iconPath, iconIndex);
                pf.Save(lnk, true);
            }
            finally { Release(sl); }
        }
    }
}
