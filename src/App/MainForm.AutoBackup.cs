using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // Daily backups by themselves: a zip of settings, sessions and pictures in the Backups folder once a day,
    // keeping the newest few. Restore lists them first, so going back to yesterday is two clicks.
    partial class MainForm
    {
        const int AutoBackupKeep = 7;
        const string AutoBackupPrefix = "Auto ";
        readonly System.Windows.Forms.Timer autoBackupTimer = new System.Windows.Forms.Timer { Interval = 2 * 60 * 1000 };
        int autoBackupBusy;

        static string BackupsDir { get { return Path.Combine(Settings.Folder, "Backups"); } }

        void StartAutoBackups()
        {
            // the first check waits a couple of minutes, so it never slows down starting the app
            autoBackupTimer.Tick += (s, e) => { autoBackupTimer.Interval = 30 * 60 * 1000; AutoBackupIfDue(); };
            autoBackupTimer.Start();
        }

        /// <summary>Makes today's backup if the last one is a day old (not during a run, to stay out of its way).</summary>
        void AutoBackupIfDue()
        {
            if (!cfg.AutoBackup || Settings.Frozen || restoring || ClickEngine.IsRunning || recording) return;
            DateTime last;
            if (DateTime.TryParse(cfg.LastAutoBackup, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out last)
                && (DateTime.UtcNow - last).TotalHours < 23.5) return;
            if (Interlocked.Exchange(ref autoBackupBusy, 1) == 1) return;
            CollectSettings();
            cfg.Save();
            string path = Path.Combine(BackupsDir, AutoBackupPrefix + DateTime.Now.ToString(BackupStamp, CultureInfo.InvariantCulture) + ".zip");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false;
                try
                {
                    Directory.CreateDirectory(BackupsDir);
                    WriteBackup(path);
                    PruneAutoBackups();
                    ok = true;
                    Log.Info("Daily backup saved: " + Path.GetFileName(path));
                }
                catch (Exception ex) { Log.Error(ex, "daily backup"); }
                finally { Interlocked.Exchange(ref autoBackupBusy, 0); }
                if (ok)
                    try { BeginInvoke(new Action(() => { cfg.LastAutoBackup = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); cfg.Save(); UpdateBackupInfo(); })); } catch { }
            });
        }

        /// <summary>The daily backups, newest first.</summary>
        static List<FileInfo> AutoBackups()
        {
            try
            {
                if (!Directory.Exists(BackupsDir)) return new List<FileInfo>();
                return new DirectoryInfo(BackupsDir).GetFiles(AutoBackupPrefix + "*.zip").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            }
            catch { return new List<FileInfo>(); }
        }

        static void PruneAutoBackups()
        {
            foreach (var f in AutoBackups().Skip(AutoBackupKeep))
                try { f.Delete(); } catch { }
        }

        void UpdateBackupInfo()
        {
            if (autoBackupInfo == null) return;
            var list = AutoBackups();
            autoBackupInfo.Sub = list.Count == 0 ? "Once a day, keeps the last " + AutoBackupKeep + ". Restore lists them."
                : "Last one " + When(list[0].LastWriteTime) + ". Keeps the last " + AutoBackupKeep + ".";
            autoBackupInfo.Invalidate();
        }

        static string When(DateTime t)
        {
            var d = DateTime.Today - t.Date;
            string time = t.ToString("HH:mm", CultureInfo.CurrentCulture);
            return d.TotalDays < 1 ? "today " + time : d.TotalDays < 2 ? "yesterday " + time : t.ToString("d MMM", CultureInfo.CurrentCulture);
        }

        /// <summary>Restore: the daily backups first (newest at the top), then any backup file.</summary>
        void ShowRestoreMenu()
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then restore"); return; }
            var list = AutoBackups();
            if (list.Count == 0) { RestoreAll(); return; }
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            var head = new ToolStripMenuItem("DAILY BACKUPS") { Enabled = false, Font = Theme.F(10.5f, true) };
            m.Items.Add(head);
            foreach (var f in list)
            {
                var file = f.FullName;
                var it = new ToolStripMenuItem(When(f.LastWriteTime).Substring(0, 1).ToUpperInvariant() + When(f.LastWriteTime).Substring(1)
                    + "   (" + Math.Max(1, f.Length / 1024) + " KB)") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
                it.Click += (s, e) => BeginInvoke(new Action(() => RestoreAll(file)));
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            var other = new ToolStripMenuItem("Choose a backup file...") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            other.Click += (s, e) => BeginInvoke(new Action(() => RestoreAll()));
            m.Items.Add(other);
            var open = new ToolStripMenuItem("Open the Backups folder") { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            open.Click += (s, e) => { try { Directory.CreateDirectory(BackupsDir); System.Diagnostics.Process.Start(BackupsDir); } catch { } };
            m.Items.Add(open);
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(btnRestore, new System.Drawing.Point(0, btnRestore.Height));
        }
    }
}
