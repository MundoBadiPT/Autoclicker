using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>
    /// The sequence as a list: points, and groups (a group row with the points right under it that have Grouped set).
    /// Numbers count points only, so "Point 3" stays point 3 when a group is added above it.
    /// </summary>
    static class SeqModel
    {
        /// <summary>A point marked Grouped with no group above it isn't in a group: clear the mark.</summary>
        public static void Normalize(List<ClickPoint> pts)
        {
            bool inGroup = false;
            foreach (var p in pts)
            {
                if (p.IsGroup) { inGroup = true; p.Grouped = false; continue; }
                if (!p.Grouped) inGroup = false;
                else if (!inGroup) p.Grouped = false;
            }
        }

        /// <summary>The group row a point is in (-1 if none). A group row is its own group.</summary>
        public static int GroupOf(List<ClickPoint> pts, int i)
        {
            if (i < 0 || i >= pts.Count) return -1;
            if (pts[i].IsGroup) return i;
            if (!pts[i].Grouped) return -1;
            for (int k = i - 1; k >= 0; k--)
            {
                if (pts[k].IsGroup) return k;
                if (!pts[k].Grouped) return -1;
            }
            return -1;
        }

        /// <summary>The rows of a group's points (right under its row).</summary>
        public static List<int> Members(List<ClickPoint> pts, int g)
        {
            var l = new List<int>();
            for (int k = g + 1; k < pts.Count && !pts[k].IsGroup && pts[k].Grouped; k++) l.Add(k);
            return l;
        }

        /// <summary>Each row's point number (1, 2, 3... counting points only). Group rows get 0.</summary>
        public static int[] Numbers(List<ClickPoint> pts)
        {
            var n = new int[pts.Count];
            int c = 0;
            for (int i = 0; i < pts.Count; i++) n[i] = pts[i].IsGroup ? 0 : ++c;
            return n;
        }

        public static int PointCount(List<ClickPoint> pts) { return pts.Count(p => !p.IsGroup); }

        /// <summary>Is it played (on, and its group is on)?</summary>
        public static bool Plays(List<ClickPoint> pts, int i)
        {
            if (i < 0 || i >= pts.Count || pts[i].Off) return false;
            int g = GroupOf(pts, i);
            return g < 0 || !pts[g].Off;
        }

        /// <summary>The run's sequence: groups and points on their own, off ones left out. 'only' = just that point or group (testing).</summary>
        public static List<SeqBlock> Blocks(List<ClickPoint> pts, int only = -1)
        {
            var list = new List<SeqBlock>();
            if (only >= 0 && only < pts.Count)
            {
                var p = pts[only];
                var b = new SeqBlock();
                if (p.IsGroup)
                {
                    b.Index = only;
                    foreach (int k in Members(pts, only)) if (!pts[k].Off) b.Items.Add(new SeqItem { P = pts[k].Clone(), Index = k });
                }
                else b.Items.Add(new SeqItem { P = p.Clone(), Index = only });
                list.Add(b);
                return list;
            }
            SeqBlock grp = null;
            bool grpOff = false;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.IsGroup)
                {
                    grp = new SeqBlock { Index = i, Repeat = Math.Max(1, p.Times), Every = Math.Max(1, p.Every), Chance = p.Chance, AfterMs = p.ExtraMs };
                    grpOff = p.Off;
                    if (!grpOff) list.Add(grp);
                    continue;
                }
                if (!p.Grouped) grp = null;
                if (p.Off) continue;
                var it = new SeqItem { P = p.Clone(), Index = i };
                if (grp != null) { if (!grpOff) grp.Items.Add(it); }
                else { var b = new SeqBlock(); b.Items.Add(it); list.Add(b); }
            }
            return list;
        }

        /// <summary>About how long one round takes, in ms (every N rounds and chance count as an average).</summary>
        public static double RoundMs(List<ClickPoint> pts, double intervalMs, int gapMs, double speed)
        {
            double total = 0;
            foreach (var b in Blocks(pts))
            {
                double inner = 0;
                foreach (var it in b.Items)
                {
                    var p = it.P;
                    double one = Math.Max(1, p.Times) * intervalMs + (p.WaitMax > p.ExtraMs ? (p.ExtraMs + p.WaitMax) / 2.0 : p.ExtraMs);
                    if (p.Kind == 2) one += Math.Max(1, p.Times) * p.HoldMs;
                    if (p.Kind != 3 && p.Style == 2) one += Math.Max(1, p.Times) * p.HoldMs;
                    inner += one * Share(p.Every, p.Chance);
                }
                total += (inner * Math.Max(1, b.Repeat) + (b.Index >= 0 ? b.AfterMs : 0)) * Share(b.Every, b.Chance);
            }
            return (total + gapMs) / Math.Max(0.05, speed);
        }

        static double Share(int every, int chance) { return 1.0 / Math.Max(1, every) * Math.Max(1, Math.Min(100, chance)) / 100.0; }

        /// <summary>"3.2 s", "1 min 20 s", "2 h 5 min".</summary>
        public static string Duration(double ms)
        {
            if (ms < 0 || double.IsNaN(ms) || double.IsInfinity(ms)) return "?";
            if (ms < 10000) return (ms / 1000.0).ToString(ms < 1000 ? "0.##" : "0.#", CultureInfo.CurrentCulture) + " s";
            long s = (long)Math.Round(ms / 1000.0);
            if (s < 3600) return s / 60 > 0 ? s / 60 + " min" + (s % 60 > 0 ? " " + s % 60 + " s" : "") : s + " s";
            return s / 3600 + " h" + (s % 3600 / 60 > 0 ? " " + s % 3600 / 60 + " min" : "");
        }

        static readonly string[] BtnNames = { "Left", "Right", "Middle" };

        /// <summary>What it does, short: "Left click", "Right double", "Key E", "Drag left", "Scroll down 3", "Group".</summary>
        public static string ActionText(ClickPoint p)
        {
            string b = BtnNames[Math.Max(0, Math.Min(2, p.Button))];
            switch (p.Kind)
            {
                case 1:
                {
                    string m = MacroStep.ModsText(p.Mods);
                    string k = (m.Length > 0 ? m + " + " : "") + (p.Vk > 0 ? Settings.KeyName(p.Vk) : "?");
                    if (p.Style == 2) return "Hold " + k;
                    if (p.Style == 1) return k + " twice";
                    return "Key " + k;
                }
                case 2: return b + " drag";
                case 3: return "Scroll " + (p.Count < 0 ? "up " : "down ") + Math.Abs(p.Count);
                case 4: return "Group";
            }
            if (p.Style == 1) return b + " double";
            if (p.Style == 2) return b + " hold " + (p.HoldMs / 1000.0).ToString("0.##", CultureInfo.CurrentCulture) + " s";
            return b + " click";
        }

        /// <summary>The extras in a few short words: "every 10 · 50% · ±8 px · color".</summary>
        public static string Extras(ClickPoint p)
        {
            var l = new List<string>();
            if (p.WaitMax > p.ExtraMs) l.Add("wait " + p.ExtraMs + "-" + p.WaitMax);
            if (p.Every > 1) l.Add("every " + p.Every);
            if (p.Chance < 100) l.Add(p.Chance + "%");
            if (p.Spread > 0) l.Add("±" + p.Spread + " px");
            if (p.ColorMode > 0) l.Add(p.ColorMode == 1 ? "waits for color" : "waits for change");
            return string.Join(" · ", l);
        }

        /// <summary>The whole explanation, for a tooltip.</summary>
        public static string Explain(ClickPoint p)
        {
            var l = new List<string>();
            if (p.IsGroup)
            {
                l.Add("Group \"" + (string.IsNullOrEmpty(p.Name) ? "Group" : p.Name) + "\": its points play together, in their own order.");
                if (p.Times > 1) l.Add("Plays " + p.Times + " times each round.");
                if (p.ExtraMs > 0) l.Add("Pauses " + p.ExtraMs + " ms after it.");
            }
            else
            {
                l.Add(ActionText(p) + (p.HasSpot && p.Kind != 1 ? " at " + p.X + ", " + p.Y : "") + (p.Kind == 2 ? " to " + p.X2 + ", " + p.Y2 : ""));
                if (p.WaitMax > p.ExtraMs) l.Add("Waits a random " + p.ExtraMs + " to " + p.WaitMax + " ms after it.");
                if (p.Spread > 0) l.Add("Clicks a random spot up to " + p.Spread + " px away.");
                if (p.ColorMode > 0)
                    l.Add((p.ColorMode == 1 ? "Waits until the spot is " : "Waits until the spot changes from ") + "#" + p.Color.ToString("X6", CultureInfo.InvariantCulture)
                        + (p.ColorWait > 0 ? " (up to " + Duration(p.ColorWait) + ", then " + new[] { "skips it", "clicks anyway", "stops the run" }[Math.Max(0, Math.Min(2, p.ColorMiss))] + ")" : ""));
            }
            if (p.Every > 1) l.Add("Only every " + p.Every + " rounds (rounds " + p.Every + ", " + p.Every * 2 + ", " + p.Every * 3 + "...).");
            if (p.Chance < 100) l.Add("Only " + p.Chance + "% of the time.");
            return string.Join("\n", l);
        }
    }

    /// <summary>
    /// Small pictures of each point's spot (64 x 64 around it), so you can see what a point clicks.
    /// Saved once in Data\Point pictures\{id}.png and shared by copies; old ones are never in the way.
    /// </summary>
    static class PointPics
    {
        public const int Size = 64;
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();
        public static string Dir { get { return Path.Combine(AppInfo.DataDir, "Point pictures"); } }

        static bool GoodId(string id) { return !string.IsNullOrEmpty(id) && id.Length <= 40 && id.All(c => char.IsLetterOrDigit(c)); }

        /// <summary>The picture (cached), or null.</summary>
        public static Image Get(string id)
        {
            if (!GoodId(id)) return null;
            Image img;
            if (cache.TryGetValue(id, out img)) return img;
            img = null;
            try
            {
                string f = Path.Combine(Dir, id + ".png");
                if (File.Exists(f))
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var raw = Image.FromStream(fs)) img = new Bitmap(raw);
            }
            catch { img = null; }
            cache[id] = img;
            return img;
        }

        /// <summary>Takes a picture of the screen around a spot. Returns its id, or "" if it can't.</summary>
        public static string Capture(Point at)
        {
            try
            {
                using (var bmp = new Bitmap(Size, Size, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(at.X - Size / 2, at.Y - Size / 2, 0, 0, new Size(Size, Size));
                    return Store(bmp);
                }
            }
            catch { return ""; }
        }

        /// <summary>Saves a picture under a new id.</summary>
        public static string Store(Image img)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string id = Guid.NewGuid().ToString("N").Substring(0, 12);
                img.Save(Path.Combine(Dir, id + ".png"), ImageFormat.Png);
                cache[id] = new Bitmap(img);
                return id;
            }
            catch { return ""; }
        }

        /// <summary>The picture file as base64 (for a sequence code), or null.</summary>
        public static string Base64(string id)
        {
            if (!GoodId(id)) return null;
            try { string f = Path.Combine(Dir, id + ".png"); return File.Exists(f) ? Convert.ToBase64String(File.ReadAllBytes(f)) : null; }
            catch { return null; }
        }

        /// <summary>Saves a picture from a sequence code under its id (if it's a real picture and not there yet).</summary>
        public static void Import(string id, string b64)
        {
            if (!GoodId(id) || string.IsNullOrEmpty(b64) || b64.Length > 200000) return;
            try
            {
                string f = Path.Combine(Dir, id + ".png");
                if (File.Exists(f)) return;
                var bytes = Convert.FromBase64String(b64);
                using (var ms = new MemoryStream(bytes))
                using (var img = Image.FromStream(ms))
                {
                    if (img.Width > 256 || img.Height > 256) return;
                    Directory.CreateDirectory(Dir);
                    using (var copy = new Bitmap(img)) copy.Save(f, ImageFormat.Png);
                }
                cache.Remove(id);
            }
            catch { }
        }
    }

    /// <summary>A sequence as text to copy and paste: AUTOCLICKER-SEQUENCE-1: then gzip + base64 (points, settings and their pictures).</summary>
    static class SeqCode
    {
        const string Prefix = "AUTOCLICKER-SEQUENCE-1:";

        public static string Make(string name, List<ClickPoint> pts, int gapMs, int order, double speed)
        {
            var sb = new StringBuilder();
            sb.Append("seqName=").Append((name ?? "").Replace("\n", " ")).Append('\n');
            sb.Append("points=").Append(Settings.PointsText(pts)).Append('\n');
            sb.Append("seqGap=").Append(gapMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("seqOrder=").Append(order.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("seqSpeed=").Append(speed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var id in pts.Select(p => p.Pic).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(200))
            {
                string b = PointPics.Base64(id);
                if (b != null) sb.Append("pic=").Append(id).Append(':').Append(b).Append('\n');
            }
            using (var ms = new MemoryStream())
            {
                using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress, true))
                {
                    var bytes = Encoding.UTF8.GetBytes(sb.ToString());
                    z.Write(bytes, 0, bytes.Length);
                }
                return Prefix + Convert.ToBase64String(ms.ToArray());
            }
        }

        public static bool Has(string text) { return text != null && text.Contains(Prefix); }

        /// <summary>Reads a sequence code (and saves its pictures). False if the text isn't one.</summary>
        public static bool TryRead(string text, out SavedSeq seq)
        {
            seq = null;
            if (text == null) return false;
            int at = text.IndexOf(Prefix, StringComparison.Ordinal);
            if (at < 0) return false;
            string b64 = new string(text.Substring(at + Prefix.Length).TakeWhile(c => char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=').ToArray());
            if (b64.Length == 0 || b64.Length > 8000000) return false;
            try
            {
                string body;
                using (var ms = new MemoryStream(Convert.FromBase64String(b64)))
                using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
                using (var outp = new MemoryStream())
                {
                    var buf = new byte[8192];
                    int n;
                    while ((n = z.Read(buf, 0, buf.Length)) > 0)
                    {
                        outp.Write(buf, 0, n);
                        if (outp.Length > 16 * 1024 * 1024) return false;
                    }
                    body = Encoding.UTF8.GetString(outp.ToArray());
                }
                var lines = body.Split('\n');
                var tmp = Settings.FromLines(lines.Where(l => !l.StartsWith("pic=", StringComparison.Ordinal)));
                foreach (var l in lines.Where(l => l.StartsWith("pic=", StringComparison.Ordinal)))
                {
                    int c = l.IndexOf(':');
                    if (c > 4) PointPics.Import(l.Substring(4, c - 4), l.Substring(c + 1).Trim());
                }
                seq = new SavedSeq { Name = tmp.SeqName, Points = tmp.Points.Take(500).ToList(), GapMs = tmp.SeqGapMs, Order = tmp.SeqOrder, Speed = tmp.SeqSpeed };
                SeqModel.Normalize(seq.Points);
                return seq.Points.Count > 0;
            }
            catch { return false; }
        }
    }

    /// <summary>Turns a sequence into macro steps that do the same, so logic can be added around it.</summary>
    static class SeqToMacro
    {
        public static List<MacroStep> Convert(List<ClickPoint> pts, int gapMs, double intervalMs, bool dbl, out List<string> notes)
        {
            notes = new List<string>();
            var steps = new List<MacroStep>();
            var nums = SeqModel.Numbers(pts);
            int wait = (int)Math.Round(intervalMs);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.IsGroup)
                {
                    var mem = SeqModel.Members(pts, i).Where(k => !pts[k].Off).ToList();
                    if (p.Off || mem.Count == 0) { i += SeqModel.Members(pts, i).Count; continue; }
                    var inner = new List<MacroStep>();
                    foreach (int k in mem) inner.AddRange(Conditions(pts[k], PointSteps(pts[k], nums[k], wait, dbl)));
                    if (p.ExtraMs > 0) inner.Add(new MacroStep { Kind = StepKind.Wait, Ms = p.ExtraMs });
                    var blk = p.Times > 1 ? Logic.NewBlock(BlockType.Loop) : Logic.NewGroup(string.IsNullOrEmpty(p.Name) ? "Group" : p.Name);
                    if (p.Times > 1) { blk[0].Count = p.Times; blk[0].Note = p.Name ?? ""; }
                    blk.InsertRange(1, inner);
                    steps.AddRange(Conditions(p, blk));
                    i += SeqModel.Members(pts, i).Count;
                    continue;
                }
                if (p.Off) continue;
                steps.AddRange(Conditions(p, PointSteps(p, nums[i], wait, dbl)));
            }
            if (gapMs > 0) steps.Add(new MacroStep { Kind = StepKind.Wait, Ms = gapMs });
            if (pts.Any(p => p.Spread > 0)) notes.Add("Spread isn't a macro setting: use Humanize in the Click tab");
            return steps;
        }

        /// <summary>Every N rounds and chance become an If around the steps.</summary>
        static List<MacroStep> Conditions(ClickPoint p, List<MacroStep> inner)
        {
            var conds = new List<string>();
            if (p.Every > 1) conds.Add("round % " + p.Every + " == 0");
            if (p.Chance < 100) conds.Add("random < " + p.Chance);
            if (conds.Count == 0) return inner;
            var blk = Logic.NewBlock(BlockType.If).Where(s => s.Kind != StepKind.Branch).ToList();   // no empty Else
            blk[0].Text = string.Join(" and ", conds);
            blk.InsertRange(1, inner);
            return blk;
        }

        static List<MacroStep> PointSteps(ClickPoint p, int num, int interval, bool dbl)
        {
            var l = new List<MacroStep>();
            string note = string.IsNullOrEmpty(p.Name) ? "Point " + num : p.Name;
            if (p.ColorMode > 0)
                l.Add(new MacroStep { Kind = StepKind.WaitColor, X = p.X, Y = p.Y, At = true, Color = p.Color, Button = p.ColorMode == 1 ? 0 : 1, Ms = p.ColorWait });
            for (int t = 0; t < Math.Max(1, p.Times); t++)
            {
                MacroStep s;
                switch (p.Kind)
                {
                    case 1:
                        s = p.Style == 2 ? new MacroStep { Kind = StepKind.Hold, Vk = p.Vk, Mods = p.Mods, Ms = p.HoldMs }
                                         : new MacroStep { Kind = StepKind.Press, Vk = p.Vk, Mods = p.Mods };
                        l.Add(s);
                        if (p.Style == 1) l.Add(new MacroStep { Kind = StepKind.Press, Vk = p.Vk, Mods = p.Mods });
                        break;
                    case 2:
                        l.Add(new MacroStep { Kind = StepKind.Drag, Button = p.Button, X = p.X, Y = p.Y, X2 = p.X2, Y2 = p.Y2, At = true, Ms = p.HoldMs });
                        break;
                    case 3:
                        l.Add(new MacroStep { Kind = StepKind.Move, X = p.X, Y = p.Y, At = true });
                        l.Add(new MacroStep { Kind = StepKind.Scroll, Count = Math.Abs(p.Count), Button = p.Count < 0 ? 1 : 0 });
                        break;
                    default:
                        l.Add(new MacroStep { Kind = StepKind.Click, Button = p.Button, X = p.X, Y = p.Y, At = true, Ms = p.Style == 2 ? p.HoldMs : 0 });
                        if (p.Style == 1 && !dbl) l.Add(new MacroStep { Kind = StepKind.Click, Button = p.Button, X = p.X, Y = p.Y, At = true });
                        break;
                }
                int w = interval + (t == p.Times - 1 ? p.ExtraMs : 0);
                if (w > 0)
                {
                    var ws = new MacroStep { Kind = StepKind.Wait, Ms = w };
                    if (t == p.Times - 1 && p.WaitMax > p.ExtraMs) ws.Ms2 = interval + p.WaitMax;
                    l.Add(ws);
                }
            }
            if (l.Count > 0) l[0].Note = note;
            return l;
        }
    }
}
