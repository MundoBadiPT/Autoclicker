using System;
using System.IO;
using System.Linq;

[assembly: System.Reflection.AssemblyVersion(AC.AppInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(AC.AppInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyCompany(AC.AppInfo.Author)]
[assembly: System.Reflection.AssemblyProduct(AC.AppInfo.Name)]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 " + AC.AppInfo.Author + ", MIT License")]

namespace AC
{
    static class AppInfo
    {
        public const string Name = "Autoclicker";
        public const string Author = "MundoBadi";
        public const string Title = Name + " by " + Author;
        public const string Version = "1.35.0";
        public const string Repo = "MundoBadiPT/Autoclicker";
        public const string RepoUrl = "https://github.com/" + Repo;

        /// <summary>A test build was briefly named this. Anything it moved gets brought back.</summary>
        public const string InterimName = "MundoMacro";

        /// <summary>Portable mode: the "Autoclicker Data" folder next to the app, or null (data lives in AppData).</summary>
        public static string PortableDir;

        /// <summary>Name of the folder next to the .exe that turns on portable mode.</summary>
        public const string PortableFolder = Name + " Data";

        /// <summary>%APPDATA%\Autoclicker (settings, sessions, logs), or the portable folder next to the .exe.</summary>
        public static string DataDir
        {
            get
            {
                if (PortableDir != null) return PortableDir;
                string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Restore(Path.Combine(root, Name), Path.Combine(root, InterimName), d => File.Exists(Path.Combine(d, "settings.ini")));
            }
        }

        /// <summary>Left by an app that was hidden in the tray when an update closed it: the installer reopens it there.</summary>
        public static string ReopenInTrayFlag { get { return Path.Combine(DataDir, "reopen-in-tray"); } }

        /// <summary>Documents\Autoclicker Images (Find-image pictures).</summary>
        public static string ImagesDir
        {
            get
            {
                if (PortableDir != null) return Path.Combine(PortableDir, "Images");
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Restore(Path.Combine(docs, Name + " Images"), Path.Combine(docs, InterimName + " Images"),
                    d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any(f => !f.EndsWith("Tap button.png", StringComparison.OrdinalIgnoreCase)));
            }
        }

        /// <summary>
        /// Portable when an "Autoclicker Data" folder sits next to the .exe, or the .exe's name has "portable" in it
        /// (then the folder is made). Only the app calls this, never the installer.
        /// </summary>
        public static void DetectPortable(string exePath)
        {
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(exePath));
                string data = Path.Combine(dir, PortableFolder);
                bool named = Path.GetFileName(exePath).IndexOf("portable", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!Directory.Exists(data) && named) Directory.CreateDirectory(data);
                if (Directory.Exists(data)) PortableDir = data;
            }
            catch { PortableDir = null; }   // read-only folder: fall back to AppData
        }

        static bool restoring;

        /// <summary>
        /// If the test build moved a folder, put it back. Never deletes anything: moves it back when possible,
        /// otherwise copies files that aren't there yet, then renames the leftover so this runs only once.
        /// </summary>
        static string Restore(string want, string interim, Func<string, bool> hasData)
        {
            if (restoring) return want;
            restoring = true;
            try
            {
                if (Directory.Exists(interim))
                {
                    if (!Directory.Exists(want)) Directory.Move(interim, want);
                    else if (!hasData(want))
                    {
                        foreach (var f in Directory.EnumerateFiles(interim, "*", SearchOption.AllDirectories))
                        {
                            string dest = Path.Combine(want, f.Substring(interim.Length).TrimStart('\\', '/'));
                            if (File.Exists(dest)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            File.Copy(f, dest);
                        }
                        string done = interim + " (restored)";
                        if (!Directory.Exists(done)) Directory.Move(interim, done);
                    }
                }
            }
            catch { }
            finally { restoring = false; }
            return want;
        }
    }
}
