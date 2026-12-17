using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace AC
{
    /// <summary>
    /// The community gallery: shared sessions (.acsession files) kept in docs/macros of Autoclicker's GitHub repository
    /// and listed in docs/macros/index.json, the same list the website's Shared macros page shows. Every macro is
    /// checked by hand before it's added there.
    /// Imported ones are remembered (gallery.txt) so they can update themselves when their author fixes them.
    /// </summary>
    static class Gallery
    {
        public const string Base = "https://raw.githubusercontent.com/MundoBadiPT/Autoclicker/main/docs/macros/";
        /// <summary>A macro's issue: where people vote on it (thumbs up / down).</summary>
        public const string IssueUrl = "https://github.com/MundoBadiPT/Autoclicker/issues/";
        public const string SubmitUrl = "https://github.com/MundoBadiPT/Autoclicker/issues/new?template=share-macro.yml";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>One macro (a shared session) in the gallery.</summary>
        public class Entry
        {
            public string Id = "", Name = "", Game = "", Window = "", Description = "", Author = "", File = "", Updated = "";
            public int Version = 1, Steps, Pictures;
            public string[] Tags = new string[0];
            public int Runs, Clean;   // "health": "18/20", how often it worked for its author (from Macro health)
            public int Issue;         // its issue on GitHub, where people vote
            public int Up, Down;      // votes (votes.json): worked for me / didn't
            public bool Verified;     // a thumbs up from someone the gallery's owner trusts (and no thumbs down from one)
            public string VerifiedBy = "";
        }

        /// <summary>A gallery macro you imported: which session it became, and what its macros were then.</summary>
        public class Link
        {
            public string Id = "", Session = "", Hash = "";
            public int Version;
        }

        // ---- the index ----

        static List<Entry> cached;
        static DateTime cachedAt;

        /// <summary>The gallery's macros (downloaded at most every 10 minutes, else the last list). Throws when offline.</summary>
        public static List<Entry> Load(bool fresh = false)
        {
            if (!fresh && cached != null && DateTime.UtcNow - cachedAt < TimeSpan.FromMinutes(10)) return cached;
            string json = Encoding.UTF8.GetString(Fetch(Base + "index.json", 1024 * 1024));
            var list = Parse(json);
            try { AddVotes(list, Encoding.UTF8.GetString(Fetch(Base + "votes.json", 1024 * 1024))); }
            catch (Exception ex) { Log.Info("Gallery votes: " + ex.Message); }   // no votes yet: the list still works
            cached = list;
            cachedAt = DateTime.UtcNow;
            return list;
        }

        /// <summary>The last list downloaded in this run of the app (null: none yet).</summary>
        public static List<Entry> Cached { get { return cached; } }

        internal static List<Entry> Parse(string json)
        {
            var list = new List<Entry>();
            // a list of macros (or { "macros": [...] })
            object root = new JavaScriptSerializer().DeserializeObject(json), arr = root;
            var obj = root as Dictionary<string, object>;
            if (obj != null) obj.TryGetValue("macros", out arr);
            if (!(arr is object[])) return list;
            foreach (var o in (object[])arr)
            {
                var d = o as Dictionary<string, object>;
                if (d == null) continue;
                var e = new Entry
                {
                    Id = Str(d, "id"), Name = Str(d, "name"), Game = Str(d, "game"), Window = Str(d, "window"),
                    Description = Str(d, "about"), Author = Str(d, "author"), File = Str(d, "file"), Updated = Str(d, "updated"),
                    Version = Math.Max(1, Int(d, "version")), Steps = Int(d, "steps"), Pictures = Int(d, "pictures")
                };
                if (e.Description.Length == 0) e.Description = Str(d, "description");
                if (e.Updated.Length == 0) e.Updated = Str(d, "added");
                e.Issue = Int(d, "issue");
                int[] h = HealthPair(Str(d, "health"));
                if (h != null) { e.Clean = h[0]; e.Runs = h[1]; }
                if (e.Id.Length == 0 && e.File.Length > 0) e.Id = System.IO.Path.GetFileNameWithoutExtension(e.File);   // the file name is its id
                object tags;
                if (d.TryGetValue("tags", out tags) && tags is object[]) e.Tags = ((object[])tags).Select(t => Convert.ToString(t, Inv)).ToArray();
                // only plain ids and file names: nothing from the list can point outside the gallery folder
                if (e.Id.Length == 0 || e.Name.Length == 0 || !SafeName(e.Id) || !SafeName(e.File) || !e.File.EndsWith(Settings.ExportExt, StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(e);
            }
            return list;
        }

        /// <summary>Adds votes.json (by macro id: up, down, verified, verifiedBy) to the list.</summary>
        internal static void AddVotes(List<Entry> list, string json)
        {
            var all = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (all == null) return;
            foreach (var e in list)
            {
                object o;
                var d = all.TryGetValue(e.Id, out o) ? o as Dictionary<string, object> : null;
                if (d == null) continue;
                e.Up = Math.Max(0, Int(d, "up"));
                e.Down = Math.Max(0, Int(d, "down"));
                object v;
                e.Verified = d.TryGetValue("verified", out v) && v is bool && (bool)v;
                if (d.TryGetValue("verifiedBy", out v) && v is object[]) e.VerifiedBy = string.Join(", ", ((object[])v).Select(x => Convert.ToString(x, Inv)).Where(SafeName));
                if (e.Issue <= 0) e.Issue = Int(d, "issue");
            }
        }

        /// <summary>"Verified · 12 up, 1 down", or "" with no votes.</summary>
        public static string VotesText(Entry e)
        {
            var parts = new List<string>();
            if (e.Verified) parts.Add("\u2713 Verified");
            if (e.Up + e.Down > 0) parts.Add(e.Up + " \u25B2  " + e.Down + " \u25BC");
            return string.Join("  \u00b7  ", parts);
        }

        // ---- reliability: how often a macro worked, from Macro health ----

        /// <summary>"18/20" as { 18, 20 }, or null.</summary>
        static int[] HealthPair(string s)
        {
            var ab = (s ?? "").Split('/');
            int c, r;
            if (ab.Length != 2 || !int.TryParse(ab[0].Trim(), NumberStyles.Integer, Inv, out c) || !int.TryParse(ab[1].Trim(), NumberStyles.Integer, Inv, out r)) return null;
            if (r <= 0 || c < 0 || c > r) return null;
            return new[] { c, r };
        }

        /// <summary>The line a shared file keeps a macro's score in: "# health:2=18/20" (macro 3: 18 of its last 20 runs went clean).</summary>
        public static string HealthLine(int slot, int clean, int runs) { return "# health:" + slot.ToString(Inv) + "=" + clean.ToString(Inv) + "/" + runs.ToString(Inv); }

        /// <summary>The scores a shared file carries, by macro number.</summary>
        public static Dictionary<int, int[]> HealthIn(string file)
        {
            var d = new Dictionary<int, int[]>();
            try
            {
                foreach (var l in System.IO.File.ReadLines(file, Encoding.UTF8))
                {
                    if (!l.StartsWith("# health:", StringComparison.Ordinal)) continue;
                    int eq = l.IndexOf('=');
                    int slot;
                    if (eq < 0 || !int.TryParse(l.Substring(9, eq - 9), NumberStyles.Integer, Inv, out slot)) continue;
                    var h = HealthPair(l.Substring(eq + 1));
                    if (h != null && slot >= 0 && slot < Settings.SlotCount) d[slot] = h;
                }
            }
            catch { }
            return d;
        }

        /// <summary>"worked in 18 of 20 runs (90%)".</summary>
        public static string Score(int clean, int runs)
        {
            return "worked in " + clean + " of " + runs + (runs == 1 ? " run" : " runs") + " (" + (clean * 100 / Math.Max(1, runs)) + "%)";
        }

        static bool SafeName(string s) { return s.Length > 0 && s.Length <= 80 && s.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.') && !s.Contains(".."); }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv).Trim() : "";
        }

        static int Int(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return 0;
            try { return Convert.ToInt32(v, Inv); } catch { return 0; }
        }

        /// <summary>Downloads a gallery macro's file to a temporary file named after it.</summary>
        public static string Download(Entry e)
        {
            var bytes = Fetch(Base + e.File, 8 * 1024 * 1024);
            string dir = Path.Combine(Path.GetTempPath(), AppInfo.Name + " gallery");
            Directory.CreateDirectory(dir);
            string clean = Settings.CleanName(e.Name);
            string file = Path.Combine(dir, (clean.Length > 0 ? clean : e.Id) + Settings.ExportExt);
            File.WriteAllBytes(file, bytes);
            return file;
        }

        static byte[] Fetch(string url, int max)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = AppInfo.Name + "/" + AppInfo.Version;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var mem = new MemoryStream())
            {
                if (resp.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new Exception("not a secure (https) address");
                var buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    mem.Write(buf, 0, n);
                    if (mem.Length > max) throw new Exception("the file is too big");
                }
                return mem.ToArray();
            }
        }

        // ---- what you imported ----

        static string LinksPath { get { return Path.Combine(Settings.Folder, "gallery.txt"); } }

        /// <summary>Update gallery macros by themselves (when you didn't change them).</summary>
        public static bool AutoUpdate;
        /// <summary>Games you said not to suggest gallery macros for (program names).</summary>
        public static readonly HashSet<string> NoSuggest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>When each game last got a suggestion (program name: day), so it's once a day at most.</summary>
        public static readonly Dictionary<string, string> Suggested = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static List<Link> links;

        /// <summary>The gallery macros you imported (read from gallery.txt once).</summary>
        public static List<Link> Links()
        {
            if (links != null) return links;
            var list = links = new List<Link>();
            AutoUpdate = false;
            NoSuggest.Clear();
            Suggested.Clear();
            try
            {
                if (!System.IO.File.Exists(LinksPath)) return list;
                foreach (var l in System.IO.File.ReadAllLines(LinksPath, Encoding.UTF8))
                {
                    if (l == "auto=1") { AutoUpdate = true; continue; }
                    if (l.StartsWith("nosuggest=")) { NoSuggest.Add(l.Substring(10)); continue; }
                    if (l.StartsWith("suggested="))
                    {
                        var kv = l.Substring(10).Split('\t');
                        if (kv.Length == 2) Suggested[kv[0]] = kv[1];
                        continue;
                    }
                    var f = l.Split('\t');
                    int v;
                    if (f.Length >= 4 && int.TryParse(f[1], NumberStyles.Integer, Inv, out v))
                        list.Add(new Link { Id = f[0], Version = v, Session = f[2], Hash = f[3] });
                }
            }
            catch (Exception ex) { Log.Error(ex, "gallery links"); }
            return list;
        }

        public static void SaveLinks()
        {
            if (links == null) Links();
            try
            {
                var lines = new List<string>();
                if (AutoUpdate) lines.Add("auto=1");
                lines.AddRange(NoSuggest.Select(n => "nosuggest=" + n));
                lines.AddRange(Suggested.Select(kv => "suggested=" + kv.Key + "\t" + kv.Value));
                lines.AddRange(links.Select(k => k.Id + "\t" + k.Version.ToString(Inv) + "\t" + k.Session + "\t" + k.Hash));
                Directory.CreateDirectory(Settings.Folder);
                Settings.SafeWrite(LinksPath, lines);
            }
            catch (Exception ex) { Log.Error(ex, "gallery links save"); }
        }

        /// <summary>A short fingerprint of a session's macros (its macro lines), to tell if you changed them.</summary>
        public static string MacroHash(string sessionPath)
        {
            try
            {
                if (!System.IO.File.Exists(sessionPath)) return "";
                var lines = System.IO.File.ReadAllLines(sessionPath, Encoding.UTF8).Where(l => l.StartsWith("macro", StringComparison.Ordinal) && !l.StartsWith("macroSlot=") && !l.StartsWith("macroGap=") && !l.StartsWith("macroSpeed="));
                using (var sha = System.Security.Cryptography.SHA1.Create())
                    return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "").Substring(0, 16);
            }
            catch { return ""; }
        }

        /// <summary>
        /// What an update changes in the session it updates: macros and steps added or removed, keys it now presses.
        /// <paramref name="risky"/>: it presses keys or types text the old version didn't, so it needs your OK.
        /// </summary>
        public static string Changes(string oldFile, string newFile, out bool risky)
        {
            var a = Settings.LoadFrom(oldFile);
            var b = Settings.LoadFrom(newFile);
            var lines = new List<string>();
            for (int i = 0; i < Settings.SlotCount; i++)
            {
                var da = Steps(a, i);
                var db = Steps(b, i);
                if (da.Count == 0 && db.Count == 0) continue;
                string name = b.SlotNames[i].Length > 0 ? b.SlotNames[i] : a.SlotNames[i];
                if (da.Count == 0) { lines.Add("New macro: " + name + ", " + Plural(db.Count, "step")); continue; }
                if (db.Count == 0) { lines.Add("Removed macro: " + a.SlotNames[i]); continue; }
                var added = Minus(db, da);
                var removed = Minus(da, db);
                if (added.Count == 0 && removed.Count == 0)
                {
                    if (!da.SequenceEqual(db)) lines.Add(name + ": same steps in a new order");
                    continue;
                }
                var parts = new List<string>();
                if (added.Count > 0) parts.Add(Plural(added.Count, "step") + " added");
                if (removed.Count > 0) parts.Add(Plural(removed.Count, "step") + " removed");
                lines.Add(name + ": " + string.Join(", ", parts));
                foreach (var st in added.Take(4)) lines.Add("  + " + st);
                if (added.Count > 4) lines.Add("  + ... and " + (added.Count - 4) + " more");
                foreach (var st in removed.Take(4)) lines.Add("  - " + st);
                if (removed.Count > 4) lines.Add("  - ... and " + (removed.Count - 4) + " more");
            }
            var ka = Presses(a);
            var kb = Presses(b);
            var fresh = kb.Except(ka, StringComparer.OrdinalIgnoreCase).ToList();
            var gone = ka.Except(kb, StringComparer.OrdinalIgnoreCase).ToList();
            risky = fresh.Count > 0;
            if (fresh.Count > 0) lines.Add("Now also presses: " + string.Join(", ", fresh.Take(12)));
            if (gone.Count > 0) lines.Add("No longer presses: " + string.Join(", ", gone.Take(12)));
            if (lines.Count == 0) lines.Add("The same steps and keys. Only settings or pictures changed.");
            return string.Join("\n", lines);
        }

        static List<string> Steps(Settings s, int slot)
        {
            return s.Slots[slot].Select(st => StepText.Describe(st, k => s.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))])).ToList();
        }

        /// <summary>The items of <paramref name="a"/> left after taking out one of each item in <paramref name="b"/>.</summary>
        static List<string> Minus(List<string> a, List<string> b)
        {
            var left = b.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var res = new List<string>();
            foreach (var x in a)
            {
                int n;
                if (left.TryGetValue(x, out n) && n > 0) left[x] = n - 1;
                else res.Add(x);
            }
            return res;
        }

        /// <summary>Every key a session's macros and pictures press, and every text they type.</summary>
        public static HashSet<string> Presses(Settings s)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Settings.SlotCount; i++)
                foreach (var st in s.Slots[i])
                {
                    if (st.NeedsKey) keys.Add(MacroStep.KeyText(st.Vk, st.Mods));
                    else if (st.Kind == StepKind.Type)
                    {
                        string t = (st.Text ?? "").Replace("\r", " ").Replace("\n", " ");
                        keys.Add("typing \"" + (t.Length > 30 ? t.Substring(0, 30) + "..." : t) + "\"");
                    }
                }
            foreach (var o in s.ImgOpts.Values)
                if (o.Action == 5 && o.Vk != 0) keys.Add(MacroStep.KeyText(o.Vk, 0));
            return keys;
        }

        static string Plural(int n, string one) { return n + " " + one + (n == 1 ? "" : "s"); }

        /// <summary>The folder a gallery macro's pictures go in (Images\Gallery\its id).</summary>
        public static string PictureGroup(Entry e) { return "Gallery\\" + e.Id; }
    }
}
