using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // One-click import: .acsession files opened from Explorer and "Open in Autoclicker" links from the sharing page.
    partial class MainForm
    {
        /// <summary>Imports the files and links that started Autoclicker (or were handed over by a second launch).</summary>
        public void ProcessImports()
        {
            var reqs = ShareLinks.Take();
            if (reqs.Length == 0) return;
            if (ClickEngine.IsRunning)
            {
                // finish the run first; Tick picks them up again when it ends
                foreach (var r in reqs) ShareLinks.Leave(r);
                importAfterRun = true;
                Flash("The shared session is imported when this run ends");
                return;
            }
            foreach (var r in reqs)
            {
                if (r.StartsWith(ShareLinks.Scheme + ":", StringComparison.OrdinalIgnoreCase)) ImportLink(r);
                else ImportSharedFile(r, null, false);
            }
        }

        bool importAfterRun;

        void ImportLink(string link)
        {
            Uri url; string name;
            if (!ShareLinks.TryParseLink(link, out url, out name))
            {
                Flash("That link isn't an " + AppInfo.Name + " session link");
                return;
            }
            ShowFromTray();
            string shown = string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(url.AbsolutePath) : name;
            var ok = MessageBox.Show(this,
                "Import the shared session \"" + shown + "\" from " + url.Host + "?\n\n"
                + "Only import macros from people you trust. Nothing runs until you load it and press Start.",
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;
            Flash("Downloading \"" + shown + "\"...");
            var t = new Thread(() =>
            {
                string file = null, error = null;
                try { file = Download(url, shown); }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (error != null) { Flash("Couldn't download it: " + error); return; }
                        ImportSharedFile(file, shown, true);
                    }));
                }
                catch { }
            }) { IsBackground = true, Name = "Session download" };
            t.Start();
        }

        /// <summary>Downloads a shared session (https only, 8 MB at most) to a temporary file named after it.</summary>
        static string Download(Uri url, string name)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = AppInfo.Name + "/" + AppInfo.Version;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new Exception("not a secure (https) address");
                using (var s = resp.GetResponseStream())
                using (var mem = new MemoryStream())
                {
                    var buf = new byte[16384];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        mem.Write(buf, 0, n);
                        if (mem.Length > 8 * 1024 * 1024) throw new Exception("the file is too big for a session");
                    }
                    string dir = Path.Combine(Path.GetTempPath(), AppInfo.Name + " import");
                    Directory.CreateDirectory(dir);
                    string clean = Settings.CleanName(name);
                    string file = Path.Combine(dir, (clean.Length > 0 ? clean : "Shared session") + Settings.ExportExt);
                    File.WriteAllBytes(file, mem.ToArray());
                    return file;
                }
            }
        }

        /// <summary>Adds a shared session (and its pictures), shows it in Sessions and offers to load it.</summary>
        void ImportSharedFile(string file, string shownName, bool deleteAfter)
        {
            try
            {
                int imgs;
                string name = Settings.Import(file, Template.Folder, out imgs);
                ShowFromTray();
                SelectTab(TabSessions);
                RefreshSessions();
                RefreshTargets();
                Log.Info("Imported a shared session: " + name);
                var info = Settings.ListSessions().FirstOrDefault(x => x.Name == name);
                var r = MessageBox.Show(this, "Imported \"" + name + "\"" + (imgs > 0 ? " with " + imgs + (imgs == 1 ? " picture" : " pictures") : "") + ".\n\nLoad it now?",
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r == DialogResult.Yes && info != null && !ClickEngine.IsRunning) LoadSession(info);
                else Flash("Imported \"" + name + "\". It's in your sessions.");
            }
            catch (Exception ex) { Flash("Couldn't import " + (shownName ?? Path.GetFileName(file)) + ": " + ex.Message); }
            finally { if (deleteAfter) try { File.Delete(file); } catch { } }
        }
    }
}
