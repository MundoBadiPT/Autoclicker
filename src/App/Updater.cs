using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;

namespace AC
{
    /// <summary>Checks GitHub releases for a newer version and downloads its installer.</summary>
    static class Updater
    {
        public class Release
        {
            public Version Ver;
            public string Tag, Name, Notes, Page, AssetUrl;
            public long AssetSize;
            /// <summary>The same file served by api.github.com, for when GitHub's download server can't be reached. Null without a SHA-256 to check it against.</summary>
            public string BackupUrl;
            /// <summary>The file's SHA-256 according to GitHub (lowercase hex), or null.</summary>
            public string Sha256;
        }

        /// <summary>A portable copy that updated itself leaves its old .exe behind as .old: remove it.</summary>
        public static void CleanOldExe()
        {
            try
            {
                string old = System.Windows.Forms.Application.ExecutablePath + ".old";
                if (File.Exists(old)) File.Delete(old);
            }
            catch { }
        }

        public static Version Current { get { return Parse(AppInfo.Version); } }

        public static Version Parse(string tag)
        {
            tag = (tag ?? "").Trim().TrimStart('v', 'V');
            int cut = tag.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut > 0) tag = tag.Substring(0, cut);
            Version v;
            if (!Version.TryParse(tag.Contains(".") ? tag : tag + ".0", out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        static void Prepare()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; } // TLS 1.2 / 1.3
            catch { try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } }
        }

        /// <summary>Latest published release, or null if none. Throws on network problems. Runs on a background thread.</summary>
        public static Release Latest()
        {
            Prepare();
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest");
            req.UserAgent = AppInfo.Name + "-Updater/" + AppInfo.Version;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream()))
                    return FromJson(sr.ReadToEnd());
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null;   // no releases yet
                throw;
            }
        }

        /// <summary>Reads GitHub's release JSON. Only accepts an installer hosted in this repo's releases.</summary>
        public static Release FromJson(string json)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var d = js.DeserializeObject(json) as Dictionary<string, object>;
            if (d == null) return null;
            if (Bool(d, "draft") || Bool(d, "prerelease")) return null;
            var rel = new Release
            {
                Tag = Str(d, "tag_name"),
                Name = Str(d, "name"),
                Notes = Str(d, "body"),
                Page = Str(d, "html_url")
            };
            rel.Ver = Parse(rel.Tag);
            if (rel.Ver == null) return null;
            if (!rel.Page.StartsWith(AppInfo.RepoUrl + "/", StringComparison.OrdinalIgnoreCase)) rel.Page = AppInfo.RepoUrl + "/releases";
            string prefix = AppInfo.RepoUrl + "/releases/download/";
            var assets = d.ContainsKey("assets") ? d["assets"] as IEnumerable : null;
            if (assets != null)
                foreach (var o in assets)
                {
                    var a = o as Dictionary<string, object>;
                    if (a == null) continue;
                    string name = Str(a, "name"), url = Str(a, "browser_download_url");
                    // a portable copy updates itself from the portable .exe, an installed one from the installer
                    string want = AppInfo.PortableDir != null ? "portable" : "setup";
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    rel.AssetUrl = url;
                    object sz;
                    if (a.TryGetValue("size", out sz)) try { rel.AssetSize = Convert.ToInt64(sz); } catch { }
                    string digest = Str(a, "digest");
                    if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 7 + 64)
                    {
                        rel.Sha256 = digest.Substring(7).ToLowerInvariant();
                        rel.BackupUrl = "https://api.github.com/repos/" + AppInfo.Repo + "/contents/" + Uri.EscapeDataString(name) + "?ref=" + BackupBranch;
                    }
                    break;
                }
            return rel;
        }

        static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static bool Bool(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }

        public static bool IsNewer(Release r) { return r != null && r.Ver != null && r.Ver > Current; }

        /// <summary>The branch where every release leaves a copy of its files (tools/mirror.sh).</summary>
        const string BackupBranch = "downloads";

        /// <summary>
        /// Downloads the installer to a temp folder and checks it. Returns its path. GitHub sends release downloads to another
        /// server (release-assets.githubusercontent.com) that some networks can't find or block. The update check just worked, so
        /// then the same file comes from the server that answered it.
        /// </summary>
        public static string Download(Release r, Action<int> progress, Func<bool> cancelled)
        {
            if (string.IsNullOrEmpty(r.AssetUrl)) throw new Exception(AppInfo.PortableDir != null ? "This release has no portable version attached." : "This release has no installer attached.");
            Prepare();
            string dir = Path.Combine(Path.GetTempPath(), AppInfo.Name + " Update");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, AppInfo.Name + (AppInfo.PortableDir != null ? " Portable " : " Setup ") + r.Ver + ".exe");
            string part = path + ".part";
            Log.Info("Update: downloading " + r.Tag + (r.AssetSize > 0 ? " (" + (r.AssetSize / 1024) + " KB)" : ""));
            try { Fetch(r.AssetUrl, part, r, progress, cancelled); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                if (cancelled()) throw new OperationCanceledException();
                Log.Info("Update: the download failed: " + ex.Message);
                if (r.BackupUrl == null) throw;
                Log.Info("Update: trying the backup copy");
                try { Fetch(r.BackupUrl, part, r, progress, cancelled); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex2)
                {
                    Log.Info("Update: the backup copy failed too: " + ex2.Message);
                    throw new Exception(Why(ex), ex);
                }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(part, path);
            return path;
        }

        /// <summary>What went wrong, in words that help. Windows' own message is in its language and names a server nobody knows.</summary>
        static string Why(Exception ex)
        {
            var w = ex as WebException;
            if (w == null) return ex.Message;
            if (w.Status == WebExceptionStatus.NameResolutionFailure || w.Status == WebExceptionStatus.ConnectFailure || w.Status == WebExceptionStatus.Timeout)
                return "your network can't reach GitHub's download server. Try again, or on another network.";
            return ex.Message;
        }

        /// <summary>Downloads one address into the file and checks what came.</summary>
        static void Fetch(string url, string part, Release r, Action<int> progress, Func<bool> cancelled)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = AppInfo.Name + "-Updater/" + AppInfo.Version;
            if (url == r.BackupUrl) req.Accept = "application/vnd.github.raw";   // the file itself, not JSON about it
            req.Timeout = 20000;
            req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            var watch = Stopwatch.StartNew();
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(part))
            {
                long total = r.AssetSize > 0 ? r.AssetSize : resp.ContentLength;
                var buf = new byte[65536];
                long got = 0;
                int n, last = -1;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    dst.Write(buf, 0, n);
                    got += n;
                    if (got > 200L * 1024 * 1024) throw new Exception("The download is too big.");
                    int pct = total > 0 ? (int)(got * 100 / total) : 0;
                    if (pct != last) { last = pct; progress(Math.Min(100, pct)); }
                }
                if (r.AssetSize > 0 && got != r.AssetSize) throw new Exception("The download was incomplete. Please try again.");
            }
            Log.Info("Update: downloaded in " + Secs(watch));
            watch.Restart();
            Check(part, r);
            Log.Info("Update: checked the file in " + Secs(watch));
        }

        /// <summary>Elapsed time for the update log, like "2.4 s".</summary>
        public static string Secs(Stopwatch w) { return (w.ElapsedMilliseconds / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s"; }

        /// <summary>The file must be a Windows program that says it's our installer for that version.</summary>
        static void Check(string file, Release r)
        {
            using (var f = File.OpenRead(file))
                if (f.Length < 4096 || f.ReadByte() != 'M' || f.ReadByte() != 'Z') throw new Exception("The download isn't a valid installer.");
            if (r.Sha256 != null)
                using (var f = File.OpenRead(file))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    if (BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant() != r.Sha256)
                        throw new Exception("The download doesn't match the release. Please try again.");
            var vi = FileVersionInfo.GetVersionInfo(file);
            bool setup = (vi.FileDescription ?? "").IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0;
            if (setup == (AppInfo.PortableDir != null)) throw new Exception("The download isn't the right kind of " + AppInfo.Name + " file.");
            if (!string.Equals(vi.ProductName, "Autoclicker", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(vi.ProductName, AppInfo.Name, StringComparison.OrdinalIgnoreCase))
                throw new Exception("The download isn't the " + AppInfo.Name + " installer.");
            var pv = Parse(vi.ProductVersion);
            if (pv == null || pv < r.Ver) throw new Exception("The installer's version doesn't match the release.");
        }

        /// <summary>
        /// Starts the installer in update mode. It closes this app, updates and reopens it.
        /// A portable copy swaps its own .exe instead (Windows lets a running program be renamed) and starts the new one.
        /// </summary>
        public static void RunInstaller(string path, bool reopen = true)
        {
            if (AppInfo.PortableDir != null)
            {
                string me = System.Windows.Forms.Application.ExecutablePath, old = me + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(me, old);
                try { File.Copy(path, me); }
                catch { File.Move(old, me); throw; }   // couldn't put the new one there: keep the old one
                try { File.Delete(path); } catch { }
                if (reopen) Process.Start(new ProcessStartInfo(me, "--restart") { UseShellExecute = false });
                return;
            }
            var w = Stopwatch.StartNew();
            Process.Start(new ProcessStartInfo(path, reopen ? "/update" : "/update /nolaunch") { UseShellExecute = true });
            Log.Info("Update: installer started in " + Secs(w) + (reopen ? "" : " (quiet, no reopen)"));
        }
    }
}
