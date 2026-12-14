using System;
using System.IO;
using System.Linq;

[assembly: System.Reflection.AssemblyVersion("1.11.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.11.0.0")]

namespace AC
{
    static class AppInfo
    {
        public const string Name = "Autoclicker";
        public const string Author = "MundoBadi";
        public const string Title = Name + " by " + Author;
        public const string Version = "1.11.0";
        public const string Repo = "MundoBadiPT/Autoclicker";
        public const string RepoUrl = "https://github.com/" + Repo;

        /// <summary>A test build was briefly named this. Anything it moved gets brought back.</summary>
        public const string InterimName = "MundoMacro";

        /// <summary>%APPDATA%\Autoclicker (settings, sessions, logs).</summary>
        public static string DataDir
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Restore(Path.Combine(root, Name), Path.Combine(root, InterimName), d => File.Exists(Path.Combine(d, "settings.ini")));
            }
        }

        /// <summary>Documents\Autoclicker Images (Find-image pictures).</summary>
        public static string ImagesDir
        {
            get
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                return Restore(Path.Combine(docs, Name + " Images"), Path.Combine(docs, InterimName + " Images"),
                    d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Any(f => !f.EndsWith("Tap button.png", StringComparison.OrdinalIgnoreCase)));
            }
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
