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

        /// <summary>Finds a saved sequence by name, for points that play another one (set by the window; null = none).</summary>
        public static Func<string, SavedSeq> Library;
        public const int MaxNested = 4;          // a sequence in a sequence in a sequence...
        const int MaxItems = 20000;              // and no more points than this in all
        [ThreadStatic] static int itemsMade;

        /// <summary>A point as the run plays it. inside = the names of the sequences it's in, so one can't play itself.</summary>
        static SeqItem Item(ClickPoint p, int index, List<string> inside)
        {
            var it = new SeqItem { P = p.Clone(), Index = index };
            if (p.Kind != 6 || Library == null || string.IsNullOrEmpty(p.Text)) return it;
            if (inside.Count >= MaxNested || inside.Contains(p.Text) || itemsMade > MaxItems) return it;
            var q = Library(p.Text);
            if (q == null) return it;
            it.Sub = Blocks(q.Points, -1, new List<string>(inside) { p.Text });
            it.SubOrder = q.Order;
            it.SubGap = q.GapMs;
            it.More = q.More.Clone();
            foreach (var b in it.Sub)
            {
                if (b.Index >= 0) b.Index = index;   // the list shows the point that plays it
                foreach (var i in b.Items) { i.Index = index; i.Inner = true; }
            }
            return it;
        }

        /// <summary>A whole saved sequence as one point that plays it, for a combo.</summary>
        public static SeqItem Nested(SavedSeq q)
        {
            itemsMade = 0;
            var it = new SeqItem { P = new ClickPoint { Kind = 6, Text = q.Name }, Index = -1, Inner = true, SubOrder = q.Order, SubGap = q.GapMs, More = q.More.Clone() };
            it.Sub = Blocks(q.Points, -1, new List<string> { q.Name });
            foreach (var b in it.Sub)
            {
                if (b.Index >= 0) b.Index = -1;
                foreach (var i in b.Items) { i.Index = -1; i.Inner = true; }
            }
            return it;
        }

        /// <summary>Would a sequence with this name play itself in the end, if it had a point that plays "other"?</summary>
        public static bool Loops(string name, string other, int depth = 0)
        {
            if (other == name) return true;
            var q = Library == null || depth > 50 ? null : Library(other);
            return q != null && q.Points.Any(p => p.Kind == 6 && Loops(name, p.Text, depth + 1));
        }

        /// <summary>The run's sequence: groups and points on their own, off ones left out. 'only' = just that point or group (testing).</summary>
        public static List<SeqBlock> Blocks(List<ClickPoint> pts, int only = -1, List<string> inside = null)
        {
            if (inside == null) { inside = new List<string>(); itemsMade = 0; }
            itemsMade += pts.Count;
            var list = new List<SeqBlock>();
            if (only >= 0 && only < pts.Count)
            {
                var p = pts[only];
                var b = new SeqBlock();
                if (p.IsGroup)
                {
                    b.Index = only;
                    b.Group = p.Clone();
                    foreach (int k in Members(pts, only)) if (!pts[k].Off) b.Items.Add(Item(pts[k], k, inside));
                }
                else b.Items.Add(Item(p, only, inside));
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
                    grp = new SeqBlock { Index = i, Repeat = Math.Max(1, p.Times), Every = Math.Max(1, p.Every), EverySec = p.EverySec, Chance = p.Chance, AfterMs = p.ExtraMs, When = p.When, Group = p.Clone() };
                    grpOff = p.Off;
                    if (!grpOff) list.Add(grp);
                    continue;
                }
                if (!p.Grouped) grp = null;
                if (p.Off) continue;
                var it = Item(p, i, inside);
                if (grp != null) { if (!grpOff) grp.Items.Add(it); }
                else { var b = new SeqBlock { When = p.When }; b.Items.Add(it); list.Add(b); }
            }
            return list;
        }

        /// <summary>
        /// The parts of a sequence: what plays once at the start, every round, once at the end, and alongside the rounds.
        /// Nothing left for the rounds: the first part that plays alongside is the round.
        /// </summary>
        public static void Parts(List<SeqBlock> all, out List<SeqBlock> starts, out List<SeqBlock> main, out List<SeqBlock> ends, out List<SeqBlock> sides)
        {
            var l = all.Where(b => b.Items.Count > 0).ToList();
            starts = l.Where(b => b.When == 1).ToList();
            main = l.Where(b => b.When == 0).ToList();
            ends = l.Where(b => b.When == 2).ToList();
            sides = l.Where(b => b.When == 3).ToList();
            if (main.Count == 0 && sides.Count > 0) { main.Add(sides[0]); sides.RemoveAt(0); }
        }

        /// <summary>
        /// About how long one round takes, in ms (every N rounds and chance count as an average). Points on their own
        /// clock share their time between the rounds they skip, so it's worked out from the time without them.
        /// </summary>
        public static double RoundMs(List<ClickPoint> pts, double intervalMs, int gapMs, double speed, SeqMore more = null)
        {
            double s = Math.Max(0.05, speed);
            if (more != null && more.Beat && Beats.Lanes(pts).Any(i => Plays(pts, i))) return Beats.SongMs(more, speed) + gapMs / s;
            var clocks = new List<double[]>();   // ms each time it plays, how often it plays (ms)
            List<SeqBlock> starts, main, ends, sides;
            Parts(Blocks(pts), out starts, out main, out ends, out sides);
            if (main.Count == 0) return BlocksMs(starts, intervalMs, s, clocks) + BlocksMs(ends, intervalMs, s, clocks);   // it all plays once
            double always = BlocksMs(main, intervalMs, s, clocks) + gapMs / s;
            if (clocks.Count == 0) return always;
            // a round of t ms plays a clock point of c ms every e ms: t = always + sum(c * min(1, t / e))
            double t = always;
            for (int k = 0; k < 60; k++) t = always + clocks.Sum(c => c[0] * Math.Min(1, t / c[1]));
            return t > 0 ? t : clocks.Min(c => c[1]);   // only clock points: a round is one turn of the fastest
        }

        static double BlocksMs(List<SeqBlock> blocks, double intervalMs, double speed, List<double[]> clocks)
        {
            double total = 0;
            foreach (var b in blocks)
            {
                double inner = 0;
                var mine = b.EverySec > 0 ? new List<double[]>() : clocks;
                foreach (var it in b.Items)
                {
                    double one = ItemMs(it, intervalMs, speed, mine) * Share(it.P.Every, it.P.Chance);
                    if (it.P.EverySec > 0 && mine == clocks) clocks.Add(new[] { one * Math.Max(1, b.Repeat) / (b.Play > 1 ? b.Items.Count : 1) * Share(b.Every, b.Chance), it.P.EverySec * 1000.0 });
                    else inner += one;
                }
                if (b.Play > 1 && b.Items.Count > 0) inner /= b.Items.Count;   // one of its points each time
                double all = (inner * Math.Max(1, b.Repeat) + (b.Index >= 0 ? b.AfterMs / speed : 0)) * Share(b.Every, b.Chance);
                if (b.EverySec > 0) clocks.Add(new[] { all, b.EverySec * 1000.0 });
                else total += all;
            }
            return total;
        }

        static double Share(int every, int chance) { return 1.0 / Math.Max(1, every) * Math.Max(1, Math.Min(100, chance)) / 100.0; }

        /// <summary>How long a point takes when it plays: all its times, and the wait after it.</summary>
        public static double ItemMs(SeqItem it, double intervalMs, double speed, List<double[]> clocks = null)
        {
            var p = it.P;
            int n = Math.Max(1, p.Times);
            double wait = p.WaitMax > p.ExtraMs ? (p.ExtraMs + p.WaitMax) / 2.0 : p.ExtraMs;
            if (p.Kind == 6)
            {
                if (it.Sub == null || it.Sub.Count == 0) return 0;
                clocks = clocks ?? new List<double[]>();
                List<SeqBlock> starts, main, ends, sides;
                Parts(it.Sub, out starts, out main, out ends, out sides);
                double one = it.More != null && it.More.Beat ? Beats.SongMs(it.More, speed) : BlocksMs(main, intervalMs, speed, clocks), once = BlocksMs(starts, intervalMs, speed, clocks) + BlocksMs(ends, intervalMs, speed, clocks);
                return once + (main.Count == 0 ? 0 : one * n + it.SubGap / speed * (n - 1)) + wait / speed;
            }
            double ms = n * intervalMs + wait;
            if (p.Kind == 2 || (p.Kind < 2 && p.Style == 2)) ms += n * p.HoldMs;
            ms /= speed;
            if (p.Kind == 5) ms += n * 16.0 * (p.Text ?? "").Length;   // typing has its own pace
            return ms;
        }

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
                case 5: return "Type \"" + Short(p.Text, 14) + "\"";
                case 6: return "Play " + (string.IsNullOrEmpty(p.Text) ? "?" : Short(p.Text, 16));
            }
            if (p.Style == 1) return b + " double";
            if (p.Style == 2) return b + " hold " + (p.HoldMs / 1000.0).ToString("0.##", CultureInfo.CurrentCulture) + " s";
            return b + " click";
        }

        static string Hex(int c) { return "#" + c.ToString("X6", CultureInfo.InvariantCulture); }

        static string Short(string t, int max) { t = t ?? ""; return t.Length > max ? t.Substring(0, max - 1).TrimEnd() + "…" : t; }

        /// <summary>"5 s", "2 min", "1 h 30 min" for an own clock.</summary>
        public static string Clock(int sec) { return Duration(sec * 1000.0); }

        /// <summary>The extras in a few short words: "every 10 · 50% · ±8 px · color".</summary>
        public static string Extras(ClickPoint p)
        {
            var l = new List<string>();
            if (p.When > 0 && !p.Grouped) l.Add(new[] { "", "at the start", "at the end", "alongside" }[p.When]);
            if (p.IsGroup && p.Play > 0) l.Add(new[] { "", "shuffled", "one at random", "takes turns" }[p.Play]);
            if (p.Holds) l.Add("holds " + HoldText(p));
            if (p.WaitMax > p.ExtraMs) l.Add("wait " + p.ExtraMs + "-" + p.WaitMax);
            if (p.EverySec > 0) l.Add("every " + Clock(p.EverySec));
            if (p.Every > 1) l.Add("every " + p.Every);
            if (p.Chance < 100) l.Add(p.Chance + "%");
            if (p.Spread > 0) l.Add("±" + p.Spread + " px");
            if (p.Finds) l.Add("finds it");
            if (p.ColorMode > 0) l.Add(p.ColorMode > 2 ? (p.ColorMode == 3 ? "only if color" : "unless color") : p.IsGroup ? (p.ColorMode == 1 ? "until color" : "until it changes") : p.ColorMode == 1 ? "waits for color" : "waits for change");
            return string.Join(" · ", l);
        }

        /// <summary>The key a group holds: "Shift", "Ctrl + W".</summary>
        public static string HoldText(ClickPoint p)
        {
            string m = MacroStep.ModsText(p.Mods), k = p.Vk > 0 ? Settings.KeyName(p.Vk) : "";
            return m + (m.Length > 0 && k.Length > 0 ? " + " : "") + k;
        }

        /// <summary>The whole explanation, for a tooltip.</summary>
        public static string Explain(ClickPoint p)
        {
            var l = new List<string>();
            string spot = p.EyeOn ? p.EyeX + ", " + p.EyeY : "the spot";
            if (p.IsGroup)
            {
                l.Add("Group \"" + (string.IsNullOrEmpty(p.Name) ? "Group" : p.Name) + "\": its points play together, in their own order.");
                if (p.Play == 1) l.Add("Its points play in a new random order every time.");
                if (p.Play == 2) l.Add("One of its points plays each time, picked at random.");
                if (p.Play == 3) l.Add("Its points take turns: the next one plays each time.");
                if (p.Holds) l.Add("Holds " + HoldText(p) + " down while it plays.");
                if (p.ColorMode == 1 || p.ColorMode == 2)
                    l.Add("Plays again and again until " + p.EyeX + ", " + p.EyeY + (p.ColorMode == 1 ? " is " : " changes from ") + Hex(p.Color)
                        + (p.ColorWait > 0 ? " (up to " + Duration(p.ColorWait) + ")" : "") + ".");
                else if (p.Times > 1) l.Add("Plays " + p.Times + " times each round.");
                if (p.ExtraMs > 0) l.Add("Pauses " + p.ExtraMs + " ms after it.");
            }
            else
            {
                l.Add(ActionText(p) + (p.HasSpot && p.Kind != 1 ? " at " + p.X + ", " + p.Y : "") + (p.Kind == 2 ? " to " + p.X2 + ", " + p.Y2 : ""));
                if (p.WaitMax > p.ExtraMs) l.Add("Waits a random " + p.ExtraMs + " to " + p.WaitMax + " ms after it.");
                if (p.Spread > 0) l.Add("Clicks a random spot up to " + p.Spread + " px away.");
                if (p.Finds)
                    l.Add("Looks for its picture " + (p.Find < 0 ? "on the whole screen" : "up to " + p.Find + " px around") + (p.FindWait > 0 ? " for up to " + Duration(p.FindWait) : "")
                        + " and clicks it there. Not there: " + (p.FindMiss == 1 ? "clicks the old spot." : "skips it."));
                if (p.ColorMode == 1 || p.ColorMode == 2)
                    l.Add((p.ColorMode == 1 ? "Waits until " + spot + " is " : "Waits until " + spot + " changes from ") + Hex(p.Color)
                        + (p.ColorWait > 0 ? " (up to " + Duration(p.ColorWait) + ", then " + new[] { "skips it", "clicks anyway", "stops the run", "starts the next round" }[Math.Max(0, Math.Min(3, p.ColorMiss))] + ")" : ""));
            }
            if (p.Kind == 5) l.Add("Types: " + p.Text);
            if (p.Kind == 6) l.Add(Library != null && Library(p.Text) == null ? "There's no sequence called \"" + p.Text + "\" any more, so it does nothing." : "Plays one round of the sequence \"" + p.Text + "\".");
            if (p.When > 0 && !p.Grouped) l.Add(new[] { "", "Plays once, when the run starts.", "Plays once at the end, when the rounds or the time are up (not when you stop it).",
                                                "Plays alongside: over and over, at the same time as the rest." }[p.When]);
            if (p.ColorMode > 2) l.Add("Only plays if " + (p.IsGroup ? p.EyeX + ", " + p.EyeY : spot) + (p.ColorMode == 3 ? " is " : " isn't ") + Hex(p.Color) + " at that moment.");
            if (p.EverySec > 0) l.Add("On its own clock: plays at the start, then once every " + Clock(p.EverySec) + ".");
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

        static readonly Dictionary<string, Template> looks = new Dictionary<string, Template>();

        /// <summary>
        /// The part of a point's picture to look for: the middle, when there's enough to see in it, else all of it
        /// (what's around a button changes when it moves). Null if it's all one color: that's everywhere.
        /// </summary>
        public static Template LookFor(string id)
        {
            if (!GoodId(id)) return null;
            lock (looks)
            {
                Template t;
                if (looks.TryGetValue(id, out t)) return t;
                string f = Path.Combine(Dir, id + ".png");
                if (File.Exists(f))
                    foreach (int size in new[] { 32, 48, Size })
                    {
                        try
                        {
                            using (var bmp = new Bitmap(new MemoryStream(File.ReadAllBytes(f)))) t = Template.Middle(bmp, size);
                        }
                        catch { t = null; }
                        if (t != null && !t.IsColor && t.DetailIdx.Length >= size * size / 25) break;
                        t = null;
                    }
                return looks[id] = t;
            }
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
                Image old;
                if (cache.TryGetValue(id, out old) && old != null) old.Dispose();
                cache.Remove(id);
                lock (looks) looks.Remove(id);
            }
            catch { }
        }
    }

    /// <summary>A sequence as text to copy and paste: AUTOCLICKER-SEQUENCE-1: then gzip + base64 (points, settings and their pictures).</summary>
    static class SeqCode
    {
        const string Prefix = "AUTOCLICKER-SEQUENCE-1:";

        public static string Make(string name, List<ClickPoint> pts, int gapMs, int order, double speed, SeqMore more = null)
        {
            var sb = new StringBuilder();
            sb.Append("seqName=").Append((name ?? "").Replace("\n", " ")).Append('\n');
            sb.Append("points=").Append(Settings.PointsText(pts)).Append('\n');
            sb.Append("seqGap=").Append(gapMs.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("seqOrder=").Append(order.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("seqSpeed=").Append(speed.ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (more != null && !more.IsPlain) sb.Append("seqMore=").Append(more.Save()).Append('\n');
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
                seq = new SavedSeq { Name = tmp.SeqName, Points = tmp.Points.Take(500).ToList(), GapMs = tmp.SeqGapMs, Order = tmp.SeqOrder, Speed = tmp.SeqSpeed, More = tmp.SeqMore };
                seq.More.Key = 0;   // a key belongs to whoever set it
                SeqModel.Normalize(seq.Points);
                return seq.Points.Count > 0;
            }
            catch { return false; }
        }
    }

    /// <summary>Turns a sequence into macro steps that do the same, so logic can be added around it.</summary>
    static class SeqToMacro
    {
        public static List<MacroStep> Convert(List<ClickPoint> pts, int gapMs, double intervalMs, bool dbl, out List<string> notes, int depth = 0, SeqMore more = null, double speed = 1)
        {
            if (more != null && more.Beat)
            {
                // the start part as always, then the song: each hit, and the wait to the next one
                var first = pts.Select(p => { var c = p.Clone(); if (SeqInsight.When(pts, pts.IndexOf(p)) != 1) c.Off = true; return c; }).ToList();
                var l = Convert(first, 0, intervalMs, dbl, out notes, depth);
                l.AddRange(Song(pts, more, speed, gapMs, dbl, depth));
                notes = new List<string> { "The song is laid out as clicks and waits: a macro can come off the beat a little" };
                if (pts.Any(p => p.When == 2)) notes.Add("The end part isn't copied: a macro doesn't know which round is the last");
                if (pts.Any(p => p.When == 3)) notes.Add("What plays alongside isn't copied");
                return l;
            }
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
                    if (p.Off || p.When == 2 || mem.Count == 0) { i += SeqModel.Members(pts, i).Count; continue; }
                    var inner = new List<MacroStep>();
                    for (int m = 0; m < mem.Count; m++)
                    {
                        var one = pts[mem[m]];
                        one = one.Clone(); one.When = 0;   // the group says when
                        inner.AddRange(Conditions(one, PointSteps(one, nums[mem[m]], wait, dbl, depth), p.Play == 3 && mem.Count > 1 ? "round % " + mem.Count + " == " + (m + 1) % mem.Count : null));
                    }
                    if (p.Holds)
                    {
                        // the key it holds goes down first and up last
                        var down = new List<int>(); if ((p.Mods & 1) != 0) down.Add(0xA2); if ((p.Mods & 2) != 0) down.Add(0xA0); if ((p.Mods & 4) != 0) down.Add(0xA4); if ((p.Mods & 8) != 0) down.Add(0x5B);
                        if (p.Vk > 0) down.Add(p.Vk);
                        inner.InsertRange(0, down.Select(v => new MacroStep { Kind = StepKind.Down, Vk = v }));
                        down.Reverse();
                        inner.AddRange(down.Select(v => new MacroStep { Kind = StepKind.Up, Vk = v }));
                    }
                    if (p.ExtraMs > 0) inner.Add(new MacroStep { Kind = StepKind.Wait, Ms = p.ExtraMs });
                    var blk = p.Times > 1 ? Logic.NewBlock(BlockType.Loop) : Logic.NewGroup(string.IsNullOrEmpty(p.Name) ? "Group" : p.Name);
                    if (p.Times > 1) { blk[0].Count = p.Times; blk[0].Note = p.Name ?? ""; }
                    blk.InsertRange(1, inner);
                    steps.AddRange(Conditions(p, blk));
                    i += SeqModel.Members(pts, i).Count;
                    continue;
                }
                if (p.Off || p.When == 2) continue;
                steps.AddRange(Conditions(p, PointSteps(p, nums[i], wait, dbl, depth)));
            }
            if (gapMs > 0) steps.Add(new MacroStep { Kind = StepKind.Wait, Ms = gapMs });
            if (pts.Any(p => p.EverySec > 0)) notes.Add("Own clocks aren't copied: those points play every round");
            if (pts.Any(p => p.When == 3)) notes.Add("What plays alongside takes its turn in the macro");
            if (pts.Any(p => p.When == 2)) notes.Add("The end part isn't copied: a macro doesn't know which round is the last");
            if (pts.Any(p => p.Play == 1 || p.Play == 2)) notes.Add("Groups that shuffle or pick one play all their points in order");
            if (pts.Any(p => p.Finds)) notes.Add("Points don't follow their picture: use picture steps for that");
            if (pts.Any(p => p.ColorMode > 2 || (p.IsGroup && p.ColorMode > 0))) notes.Add("\"Only if\" and \"until\" color rules aren't copied");
            if (pts.Any(p => p.Spread > 0)) notes.Add("Spread isn't a macro setting: use Humanize in the Click tab");
            return steps;
        }

        /// <summary>The beat grid's song as steps, on time as well as a macro can.</summary>
        static List<MacroStep> Song(List<ClickPoint> pts, SeqMore more, double speed, int gapMs, bool dbl, int depth)
        {
            var nums = SeqModel.Numbers(pts);
            double s = Math.Max(0.05, speed), end = Beats.SongMs(more, speed) + gapMs / s;
            var at = new List<KeyValuePair<double, List<MacroStep>>>();   // when, and what
            var hits = Beats.Hits(pts, more);
            for (int k = 0; k < hits.Count && at.Count < 2000; k++)
            {
                double t = hits[k][1] / s, held = hits[k][2] / s;
                var p = pts[(int)hits[k][0]].Clone();
                p.Times = 1; p.ExtraMs = p.WaitMax = 0; p.When = 0;
                if (p.ColorMode > 0) p.ColorMode = 0;   // on the grid a color never makes it wait
                if (held > 0 && p.Kind == 1)
                {
                    at.Add(new KeyValuePair<double, List<MacroStep>>(t, new List<MacroStep> { new MacroStep { Kind = StepKind.Down, Vk = p.Vk, Note = string.IsNullOrEmpty(p.Name) ? "Point " + nums[(int)hits[k][0]] : p.Name } }));
                    at.Add(new KeyValuePair<double, List<MacroStep>>(t + held - 1, new List<MacroStep> { new MacroStep { Kind = StepKind.Up, Vk = p.Vk } }));
                    continue;
                }
                if (held > 0 && p.Kind == 0)
                {
                    // one thing after the other: it holds until the next hit at most
                    double next = k + 1 < hits.Count ? hits.Skip(k + 1).Select(h => h[1] / s).Where(x => x > t).DefaultIfEmpty(end).First() : end;
                    p.Style = 2; p.HoldMs = (int)Math.Max(10, Math.Min(held, next - t) - 10);
                }
                if (p.Kind == 2) p.HoldMs = (int)Math.Max(80, Math.Max(held, more.StepMs / s) * 0.8);
                at.Add(new KeyValuePair<double, List<MacroStep>>(t, Conditions(p, PointSteps(p, nums[(int)hits[k][0]], 0, dbl, depth))));
            }
            var l = new List<MacroStep>();
            double now = 0;
            foreach (var x in at.OrderBy(x => x.Key).Concat(new[] { new KeyValuePair<double, List<MacroStep>>(end, new List<MacroStep>()) }))
            {
                int w = (int)Math.Round(x.Key - now);
                if (w > 0) { l.Add(new MacroStep { Kind = StepKind.Wait, Ms = w }); now += w; }
                l.AddRange(x.Value);
                now += x.Value.Where(m => m.Kind == StepKind.Click || m.Kind == StepKind.Drag).Sum(m => (double)m.Ms);
            }
            return l;
        }

        /// <summary>Every N rounds and chance become an If around the steps.</summary>
        static List<MacroStep> Conditions(ClickPoint p, List<MacroStep> inner, string also = null)
        {
            var conds = new List<string>();
            if (also != null) conds.Add(also);
            if (p.When == 1) conds.Add("round == 1");
            if (p.Every > 1) conds.Add("round % " + p.Every + " == 0");
            if (p.Chance < 100) conds.Add("random < " + p.Chance);
            if (conds.Count == 0) return inner;
            var blk = Logic.NewBlock(BlockType.If).Where(s => s.Kind != StepKind.Branch).ToList();   // no empty Else
            blk[0].Text = string.Join(" and ", conds);
            blk.InsertRange(1, inner);
            return blk;
        }

        static List<MacroStep> PointSteps(ClickPoint p, int num, int interval, bool dbl, int depth)
        {
            var l = new List<MacroStep>();
            if (p.Kind == 6) return Nested(p, interval, dbl, depth);
            string note = string.IsNullOrEmpty(p.Name) ? "Point " + num : p.Name;
            if (p.ColorMode == 1 || p.ColorMode == 2)
                l.Add(new MacroStep { Kind = StepKind.WaitColor, X = p.Eye.X, Y = p.Eye.Y, At = true, Color = p.Color, Button = p.ColorMode == 1 ? 0 : 1, Ms = p.ColorWait });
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
                    case 5:
                        l.Add(new MacroStep { Kind = StepKind.Type, Text = p.Text ?? "" });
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

        /// <summary>A point that plays another sequence: that sequence's steps, in a loop or a named group.</summary>
        [ThreadStatic] static int nestedMade;   // steps so far, so sequences in sequences can't grow without end
        static List<MacroStep> Nested(ClickPoint p, int interval, bool dbl, int depth)
        {
            if (depth == 0) nestedMade = 0;
            if (nestedMade > 5000) return new List<MacroStep>();
            var q = SeqModel.Library == null || depth >= SeqModel.MaxNested ? null : SeqModel.Library(p.Text);
            if (q == null) return new List<MacroStep>();
            List<string> more;
            var inner = Convert(q.Points, 0, interval, dbl, out more, depth + 1, q.More, 1);
            nestedMade += inner.Count;
            if (inner.Count == 0) return inner;
            if (q.GapMs > 0 && p.Times > 1) inner.Add(new MacroStep { Kind = StepKind.Wait, Ms = q.GapMs });
            var blk = p.Times > 1 ? Logic.NewBlock(BlockType.Loop) : Logic.NewGroup(q.Name);
            if (p.Times > 1) { blk[0].Count = p.Times; blk[0].Note = q.Name; }
            blk.InsertRange(1, inner);
            if (p.ExtraMs > 0) blk.Add(new MacroStep { Kind = StepKind.Wait, Ms = p.ExtraMs, Ms2 = p.WaitMax > p.ExtraMs ? p.WaitMax : 0 });
            return blk;
        }
    }
}
