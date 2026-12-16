using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Portable mode: settings, sessions and pictures in an "Autoclicker Data" folder next to the .exe (for a USB stick).
    partial class MainForm
    {
        InfoLabel portableInfo;
        PillButton btnPortable;

        void BuildPortableCard(Control pg, float y)
        {
            var card = At(pg, new Card { Title = "PORTABLE" }, 0, y, 472, 86, Theme.Bg);
            bool on = AppInfo.PortableDir != null;
            portableInfo = card.Add(new InfoLabel
            {
                Title = on ? "Portable mode is on" : "Make a portable copy",
                Sub = on ? "Your data is in \"" + AppInfo.PortableFolder + "\" next to the app." : "Runs from a USB stick, with its own settings."
            }, 16, 34, 300, 40);
            btnPortable = card.Add(new PillButton { Text = on ? "Open folder" : "Make copy", Icon = on ? "folder" : "down" }, 326, 40, 130, 30);
            btnPortable.FontPx = 12f;
            btnPortable.Pressed += (s, e) =>
            {
                if (AppInfo.PortableDir != null) { try { System.Diagnostics.Process.Start(AppInfo.PortableDir); } catch { } }
                else MakePortableCopy();
            };
            tips.SetToolTip(btnPortable, on ? "Settings, sessions, pictures and logs live here. Copy the whole folder to move it."
                : "Copies " + AppInfo.Name + " and your data into a folder you pick. Nothing there touches this PC's settings.");
        }

        /// <summary>Copies the app and all its data into a folder (a USB stick), ready to run from there.</summary>
        void MakePortableCopy()
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first"); return; }
            string dest;
            using (var d = new FolderBrowserDialog { Description = "Pick where the portable " + AppInfo.Name + " goes (a USB stick, or any folder)", ShowNewFolderButton = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                dest = Path.Combine(d.SelectedPath, AppInfo.Name);
            }
            try
            {
                string exe = Path.Combine(dest, AppInfo.Name + ".exe");
                string data = Path.Combine(dest, AppInfo.PortableFolder);
                if (File.Exists(exe) || Directory.Exists(data))
                {
                    var ok = MessageBox.Show(this, "There's already a portable " + AppInfo.Name + " in\n" + dest + "\n\nReplace it with this one and your current data?",
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (ok != DialogResult.Yes) return;
                }
                CollectSettings();
                cfg.Save();
                Directory.CreateDirectory(data);
                File.Copy(Application.ExecutablePath, exe, true);
                int files = CopyTree(Settings.Folder, data, rel => !rel.StartsWith("Logs", StringComparison.OrdinalIgnoreCase)
                    && !rel.StartsWith("Backups", StringComparison.OrdinalIgnoreCase) && !rel.StartsWith("Cache", StringComparison.OrdinalIgnoreCase) && !rel.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    && !rel.Equals("import-request.txt", StringComparison.OrdinalIgnoreCase));
                files += CopyTree(AppInfo.ImagesDir, Path.Combine(data, "Images"), rel => true);
                Log.Info("Portable copy made (" + files + " files)");
                Flash("Portable copy made. Run " + AppInfo.Name + ".exe from there.");
                try { System.Diagnostics.Process.Start(dest); } catch { }
            }
            catch (Exception ex) { Log.Error(ex, "portable copy"); Flash("Couldn't make the copy: " + ex.Message); }
        }

        /// <summary>Copies the files of a folder (and its folders) that <paramref name="want"/> accepts by their relative path.</summary>
        static int CopyTree(string from, string to, Func<string, bool> want)
        {
            if (!Directory.Exists(from)) return 0;
            int n = 0;
            string root = Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).ToList())
            {
                string rel = Path.GetFullPath(f).Substring(root.Length);
                if (!want(rel)) continue;
                string target = Path.Combine(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(f, target, true);
                n++;
            }
            return n;
        }
    }
}
