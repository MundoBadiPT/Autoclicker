using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace AC
{
    static partial class Checks
    {
        static string ReleaseJson(string digest)
        {
            return "{\"tag_name\":\"v99.1\",\"html_url\":\"" + AppInfo.RepoUrl + "/releases/tag/v99.1\",\"assets\":[{\"name\":\"Autoclicker-Setup.exe\",\"size\":5000,"
                + (digest == null ? "" : "\"digest\":\"" + digest + "\",") + "\"browser_download_url\":\"" + AppInfo.RepoUrl + "/releases/download/v99.1/Autoclicker-Setup.exe\"}]}";
        }

        static void Updates()
        {
            string sha = new string('A', 64);
            var r = Updater.FromJson(ReleaseJson("sha256:" + sha));
            Same(r.Sha256, sha.ToLowerInvariant(), "the release's SHA-256");
            Same(r.BackupUrl, "https://api.github.com/repos/" + AppInfo.Repo + "/contents/Autoclicker-Setup.exe?ref=downloads", "where the backup copy is");
            foreach (var none in new[] { null, "", "sha256:12", "md5:" + sha })
                Same(Updater.FromJson(ReleaseJson(none)).BackupUrl, null, "no backup copy without a SHA-256 to check it (" + none + ")");

            // a small server on this PC plays GitHub
            byte[] good = new byte[9000];
            good[0] = (byte)'M'; good[1] = (byte)'Z';
            string hash;
            using (var h = SHA256.Create()) hash = BitConverter.ToString(h.ComputeHash(good)).Replace("-", "").ToLowerInvariant();
            byte[] other = (byte[])good.Clone();
            other[5000] = 1;
            int asked = 0;
            string accept = null;
            using (var web = new HttpListener())
            {
                string at = "http://localhost:" + (20000 + new Random().Next(20000)) + "/";
                web.Prefixes.Add(at);
                web.Start();
                new Thread(() =>
                {
                    try
                    {
                        while (true)
                        {
                            var c = web.GetContext();
                            asked++;
                            accept = c.Request.Headers["Accept"];
                            var b = c.Request.Url.AbsolutePath == "/other" ? other : good;
                            c.Response.ContentLength64 = b.Length;
                            c.Response.OutputStream.Write(b, 0, b.Length);
                            c.Response.Close();
                        }
                    }
                    catch { }   // closed: the checks are over
                }) { IsBackground = true }.Start();

                Func<string, string, string> get = (first, backup) =>
                {
                    asked = 0;
                    try
                    {
                        Updater.Download(new Updater.Release { Ver = new Version(99, 1, 0), Tag = "v99.1", AssetUrl = first, BackupUrl = backup, AssetSize = good.Length, Sha256 = hash }, p => { }, () => false);
                        return "";
                    }
                    catch (Exception ex) { return ex.Message; }
                };
                string gone = "http://no-such-server.invalid/x";
                // the bytes are right but this is no Autoclicker installer: getting as far as that check means the file came through
                Ok(get(at + "good", null).Contains("right kind"), "the normal way");
                get(gone, at + "good");
                Ok(asked == 1 && accept == "application/vnd.github.raw", "the server can't be found: the backup copy is asked for, as a file (" + asked + ", " + accept + ")");
                Ok(get(at + "other", null).Contains("doesn't match the release"), "a changed file is refused");
                Ok(get(gone, gone).Contains("can't reach GitHub's download server"), "both ways fail: words that help");
                asked = 0;
                bool stopped = false;
                try { Updater.Download(new Updater.Release { Ver = new Version(99, 1, 0), Tag = "v99.1", AssetUrl = at + "good", BackupUrl = at + "good", AssetSize = good.Length, Sha256 = hash }, p => { }, () => true); }
                catch (OperationCanceledException) { stopped = true; }
                Ok(stopped && asked == 1, "Cancel doesn't start the backup copy");
            }
        }

        /// <summary>The newest release for real, with GitHub's download server out of reach as on some networks.</summary>
        static int RealUpdate()
        {
            Updater.Release r;
            try { r = Updater.Latest(); }
            catch (WebException ex) { Console.WriteLine("Skipped, GitHub's API doesn't answer: " + ex.Message); return 0; }   // it allows few anonymous questions per hour
            if (r.BackupUrl == null) { Console.WriteLine("FAILED: the release has no SHA-256"); return 1; }
            r.AssetUrl = "https://release-assets.invalid/Autoclicker-Setup.exe";
            int pct = 0;
            string file = Updater.Download(r, p => pct = p, () => false);
            Console.WriteLine("ok      " + r.Tag + " from the backup copy: " + new FileInfo(file).Length + " bytes, " + pct + "%, SHA-256 " + r.Sha256);
            File.Delete(file);
            return 0;
        }
    }
}
