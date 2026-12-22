using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AC
{
    /// <summary>Something ready-made that asks for a few things on your screen, one after another (sequences and circuits).</summary>
    class Guide
    {
        /// <summary>What it asks for.</summary>
        public enum Want { Spot, Spots, Box, Color, Picture, Number, Key }

        public class Ask
        {
            public Want Kind;
            public string Text;
            public string First;          // something to do before it can be picked
            public string Name;           // a picture's name; what a number or key starts with
            public Ask(Want kind, string text, string first = null) { Kind = kind; Text = text; First = first; }
        }

        /// <summary>What was picked for an ask.</summary>
        public class Got
        {
            public Point At;
            public List<Point> Many = new List<Point>();
            public Rectangle Box;
            public int Color;
            public string Pic = "";                  // the picture around At, or the name of the picture you took
            public List<string> Pics = new List<string>();
            public Bitmap Crop;                      // a picture you took that isn't saved yet
            public string Text = "";                 // a number or a key
        }

        public string Name, What, Glyph;
        public bool Follows;                         // a point in it follows its picture, so it needs one
        public Ask[] Asks;
    }

    /// <summary>
    /// Ready-made sequences: each one asks for the few spots it needs, then makes the points with their waits and rules.
    /// No windows here, so they can be checked.
    /// </summary>
    class SeqRecipe : Guide
    {
        public Func<List<Got>, List<ClickPoint>> Make;
        public SeqMore More;                         // it plays on the beat grid, like this
        static ClickPoint On(ClickPoint p, string beat) { p.Beat = beat; return p; }
        static ClickPoint Tap(int vk, string name, string beat) { return new ClickPoint { Kind = 1, Vk = vk, Name = name, Beat = beat }; }

        static ClickPoint At(Got g, string name, int wait) { return new ClickPoint { X = g.At.X, Y = g.At.Y, Pic = g.Pic, Name = name, ExtraMs = wait }; }
        static ClickPoint Group(string name) { return new ClickPoint { Kind = 4, Name = name }; }
        static ClickPoint In(ClickPoint p) { p.Grouped = true; return p; }
        static ClickPoint Press(int vk, string name, int everySec) { return new ClickPoint { Kind = 1, Vk = vk, Name = name, EverySec = everySec, When = 3 }; }

        /// <summary>A zigzag over a field, with about one spot every 80 pixels (at most 100).</summary>
        static List<ClickPoint> Field(Rectangle r)
        {
            int cols = Math.Max(1, Math.Min(20, (int)Math.Round(r.Width / 80.0))), rows = Math.Max(1, Math.Min(20, (int)Math.Round(r.Height / 80.0)));
            while (cols * rows > 100) { if (cols >= rows) cols--; else rows--; }
            return SeqTools.Grid(r, cols, rows, 1).Select(p => In(new ClickPoint { X = p.X, Y = p.Y })).ToList();
        }

        public static readonly SeqRecipe[] All =
        {
            new SeqRecipe
            {
                Name = "Farm, then sell", Glyph = "map",
                What = "Clicks all over your field in a zigzag, sells every 5 rounds, and sells what's left when the run ends.",
                Asks = new[] { new Ask(Want.Box, "Drag a box around the field"), new Ask(Want.Spot, "Click the Sell button") },
                Make = g =>
                {
                    var l = new List<ClickPoint> { Group("Harvest") };
                    l.AddRange(Field(g[0].Box));
                    var sell = At(g[1], "Sell", 500); sell.Every = 5;
                    var last = At(g[1], "Sell the rest", 500); last.When = 2;
                    l.Add(sell); l.Add(last);
                    return l;
                }
            },
            new SeqRecipe
            {
                Name = "Clicker game", Glyph = "cursor",
                What = "Clicks the big target non-stop, and buys your upgrades once every 20 seconds at the same time.",
                Asks = new[] { new Ask(Want.Spot, "Click the big target"), new Ask(Want.Spots, "Click every upgrade button, the best one first") },
                Make = g =>
                {
                    var l = new List<ClickPoint> { At(g[0], "Big target", 0) };
                    var up = Group("Upgrades"); up.When = 3; up.EverySec = 20;
                    l.Add(up);
                    for (int i = 0; i < g[1].Many.Count; i++) l.Add(In(new ClickPoint { X = g[1].Many[i].X, Y = g[1].Many[i].Y, Pic = i < g[1].Pics.Count ? g[1].Pics[i] : "", Name = "Upgrade " + (i + 1), ExtraMs = 150 }));
                    return l;
                }
            },
            new SeqRecipe
            {
                Name = "Skills on cooldown", Glyph = "keyboard",
                What = "Keeps clicking your target while the keys 1, 2, 3 and 4 each go off on their own cooldown. Change the keys and seconds after.",
                Asks = new[] { new Ask(Want.Spot, "Click the target to attack") },
                Make = g => new List<ClickPoint> { At(g[0], "Attack", 100), Press(0x31, "Skill 1", 5), Press(0x32, "Skill 2", 8), Press(0x33, "Skill 3", 15), Press(0x34, "Skill 4", 30) }
            },
            new SeqRecipe
            {
                Name = "Click and confirm", Glyph = "check", Follows = true,
                What = "Clicks a button, waits until the confirm button shows up wherever it is close by, and clicks it. Good for popups.",
                Asks = new[] { new Ask(Want.Spot, "Click the button that opens the popup"), new Ask(Want.Spot, "Click the text on the confirm button", "Open the popup in your game now, so its confirm button shows.\n\nThen press OK here and click the button's text.") },
                Make = g =>
                {
                    var ok = At(g[1], "Confirm", 300); ok.Find = 300; ok.FindWait = 5000;
                    return new List<ClickPoint> { At(g[0], "Open it", 200), ok };
                }
            },
            new SeqRecipe
            {
                Name = "Fill the bar, collect", Glyph = "chart",
                What = "Clicks one spot until a bar is full, then collects. It watches the end of the bar, so it never clicks too much or too little.",
                Asks = new[] { new Ask(Want.Spot, "Click the spot that fills the bar"), new Ask(Want.Color, "Click the far end of the bar, while it's still empty there"), new Ask(Want.Spot, "Click the Collect button") },
                Make = g =>
                {
                    var fill = Group("Fill the bar");
                    fill.ColorMode = 2; fill.EyeX = g[1].At.X; fill.EyeY = g[1].At.Y; fill.Color = g[1].Color; fill.ColorWait = 60000;
                    return new List<ClickPoint> { fill, In(At(g[0], "Fill", 0)), At(g[2], "Collect", 800) };
                }
            },
            new SeqRecipe
            {
                Name = "Button that moves", Glyph = "target", Follows = true,
                What = "Looks for your button on the whole screen and clicks it wherever it is. Not there yet? It keeps looking.",
                Asks = new[] { new Ask(Want.Spot, "Click right on the button's text or icon") },
                Make = g => { var p = At(g[0], "The button", 300); p.Find = -1; p.FindWait = 10000; return new List<ClickPoint> { p }; }
            },
            new SeqRecipe
            {
                Name = "Random route", Glyph = "dice",
                What = "Visits your spots in a new random order every round, a few pixels off each time, with waits that are never the same.",
                Asks = new[] { new Ask(Want.Spots, "Click every spot to visit") },
                Make = g =>
                {
                    var r = Group("Route"); r.Play = 1; r.ExtraMs = 500;
                    var l = new List<ClickPoint> { r };
                    for (int i = 0; i < g[0].Many.Count; i++) l.Add(In(new ClickPoint { X = g[0].Many[i].X, Y = g[0].Many[i].Y, Pic = i < g[0].Pics.Count ? g[0].Pics[i] : "", Spread = 6, ExtraMs = 300, WaitMax = 900 }));
                    return l;
                }
            },
            new SeqRecipe
            {
                Name = "Stay online", Glyph = "clock",
                What = "Taps W, A, S or D at random every 40 to 80 seconds, so the game doesn't log you out. Needs no spots.",
                Asks = new Ask[0],
                Make = g =>
                {
                    var r = Group("Small moves"); r.Play = 2;
                    var l = new List<ClickPoint> { r };
                    foreach (int vk in new[] { 0x57, 0x41, 0x53, 0x44 }) l.Add(In(new ClickPoint { Kind = 1, Vk = vk, Style = 2, HoldMs = 200, ExtraMs = 40000, WaitMax = 80000 }));
                    return l;
                }
            },
            new SeqRecipe
            {
                Name = "Fight on the beat", Glyph = "play",
                What = "On the beat grid: hits your target twice a beat, uses skills 1 and 2 in between, and jumps at the end of the last bar.",
                Asks = new[] { new Ask(Want.Spot, "Click the target to attack") },
                More = new SeqMore { Beat = true, StepMs = 125, Steps = 16, Song = "AAAB" },
                Make = g => new List<ClickPoint> { On(At(g[0], "Attack", 0), "x.x.x.x.x.x.x.x/x.x.x.x.x.x"), Tap(0x31, "Skill 1", ".....x.......x/.....x"), Tap(0x32, "Skill 2", "/.........x"), Tap(0x20, "Jump", "/............x.x") }
            },
            new SeqRecipe
            {
                Name = "Two hands", Glyph = "loop",
                What = "On the beat grid: two spots that take turns in a steady rhythm, and a third one you hold down at the end of every bar.",
                Asks = new[] { new Ask(Want.Spot, "Click the first spot"), new Ask(Want.Spot, "Click the second spot"), new Ask(Want.Spot, "Click the spot to hold") },
                More = new SeqMore { Beat = true, StepMs = 150, Steps = 16, Song = "A" },
                Make = g => new List<ClickPoint> { On(At(g[0], "Left hand", 0), "x...x...x"), On(At(g[1], "Right hand", 0), "..x...x...x"), On(At(g[2], "Hold", 0), "............x---") }
            },
            new SeqRecipe
            {
                Name = "Rhythm game, 4 keys", Glyph = "keyboard",
                What = "On the beat grid: D, F, J and K with a pattern to start from. Tap in your song's speed, then play your own notes in. Needs no spots.",
                Asks = new Ask[0],
                More = new SeqMore { Beat = true, StepMs = 125, Steps = 16, Song = "AB" },
                Make = g => new List<ClickPoint> { Tap(0x44, "Lane 1", "x.......x/x---....x"), Tap(0x46, "Lane 2", "..x...x...x...x/......x.....x"), Tap(0x4A, "Lane 3", "....x.......x/....x-....x"), Tap(0x4B, "Lane 4", "......x---......x/............x---") }
            },
        };
    }

    /// <summary>What the numbers of a run mean, in plain words.</summary>
    class SeqInsight
    {
        public string Text;
        public int Row = -1;          // the row to go to
        public bool NewSpot;          // the row's button is somewhere else now: its spot can move there

        static string Name(List<ClickPoint> pts, int[] nums, int i)
        {
            var p = pts[i];
            if (p.IsGroup) return "Group \"" + (string.IsNullOrEmpty(p.Name) ? "Group" : p.Name) + "\"";
            return "Point " + nums[i] + (string.IsNullOrEmpty(p.Name) ? "" : " (" + p.Name + ")");
        }

        static string Times(long n) { return n == 1 ? "once" : n == 2 ? "twice" : n.ToString("#,##0", CultureInfo.CurrentCulture) + " times"; }

        /// <summary>The things worth knowing about a run, the most useful first.</summary>
        public static List<SeqInsight> Of(List<ClickPoint> pts, Dictionary<int, SeqStat> stats, long rounds, SeqMore more = null)
        {
            bool beat = more != null && more.Beat;
            var l = new List<SeqInsight>();
            var nums = SeqModel.Numbers(pts);
            var got = Enumerable.Range(0, pts.Count).Where(stats.ContainsKey).ToList();
            foreach (int i in got)
            {
                var s = stats[i]; var p = pts[i];
                if (s.Misses == 0) continue;
                bool pic = p.Finds;
                string what = p.IsGroup ? "gave up waiting for its color " : pic ? "didn't find its picture " : "waited in vain for its color ";
                long tries = s.Misses + (p.IsGroup || p.ColorMiss == 1 || (pic && p.FindMiss == 1) ? 0 : s.Plays);
                string fix = p.IsGroup ? "Give it more time, or pick the color again."
                           : pic ? (p.Find < 0 ? "Take a new picture of it, or let it look longer." : "Let it look further, or longer.")
                           : p.ColorWait > 0 && p.ColorWait < 10000 ? "Give it more than " + SeqModel.Duration(p.ColorWait) + ", or pick the color again." : "Pick the color again.";
                l.Add(new SeqInsight { Row = i, Text = Name(pts, nums, i) + " " + what + Times(s.Misses) + (tries > s.Misses ? " out of " + tries : "") + ". " + fix });
            }
            foreach (int i in got.Where(i => beat && stats[i].Late * 20 > stats[i].Plays + stats[i].Late))
                l.Add(new SeqInsight { Row = i, Text = Name(pts, nums, i) + " came too late " + Times(stats[i].Late) + " out of " + (stats[i].Plays + stats[i].Late) + ", so those steps were left out. A longer step, or fewer points on one step, gives it room." });
            foreach (int i in got)
            {
                var s = stats[i]; var p = pts[i];
                if (!p.Finds || s.Found == 0 || s.Jumps * 4 > s.Found /* it's somewhere else all the time: no spot is better */ || Math.Abs(s.MovedX) + Math.Abs(s.MovedY) < 4) continue;
                l.Add(new SeqInsight { Row = i, NewSpot = true, Text = Name(pts, nums, i) + " was last found " + (int)Math.Round(Math.Sqrt(s.MovedX * s.MovedX + s.MovedY * s.MovedY)) + " pixels from its spot. With its new spot it's found faster." });
            }
            foreach (int i in Enumerable.Range(0, rounds < 2 ? 0 : pts.Count))   // in a short run it just didn't get there yet
            {
                var p = pts[i];
                if (p.IsGroup || !SeqModel.Plays(pts, i) || (stats.ContainsKey(i) && (stats[i].Plays > 0 || stats[i].Misses > 0))) continue;
                int g = SeqModel.GroupOf(pts, i);
                var by = g >= 0 && pts[g].When > 0 ? pts[g] : p;
                string why = beat && by.When == 0 && !more.Song.Any(c => Beats.Any(p.Beat, c - 'A', more.Steps)) ? (Beats.Tidy(p.Beat).Length > 0 ? " The song doesn't use the pattern it's in." : " There's nothing on its line of the beat grid.")
                           : by.When == 2 ? " It plays at the end, and the run was stopped before that."
                           : p.Every > rounds && rounds > 0 ? " It plays every " + p.Every + " rounds, and there were only " + rounds + "."
                           : p.ColorMode > 2 ? " Its color rule never let it." : "";
                l.Add(new SeqInsight { Row = i, Text = Name(pts, nums, i) + " never played." + why });
            }
            // the time: only what plays in its turn (what's alongside doesn't make a round longer)
            var turn = got.Where(i => !pts[i].IsGroup && When(pts, i) == 0 && stats[i].TimeMs > 0).ToList();
            double all = turn.Sum(i => stats[i].TimeMs);
            if (turn.Count > 2 && all > 0 && !beat)
            {
                int top = turn.OrderByDescending(i => stats[i].TimeMs).First();
                double share = stats[top].TimeMs / all, wait = stats[top].WaitedMs;
                if (share > 0.4)
                    l.Add(new SeqInsight { Row = top, Text = Name(pts, nums, top) + " takes " + (int)Math.Round(share * 100) + "% of the time" + (wait > stats[top].TimeMs / 2 ? ", mostly waiting for " + (pts[top].Finds ? "its picture." : "its color.") : ". A shorter wait there helps the most.") });
            }
            foreach (int i in got)
            {
                var s = stats[i]; var p = pts[i];
                if (p.IsGroup || s.Misses > 0 || s.Plays < 3 || s.LongestMs < 1 || !(p.ColorMode == 1 || p.ColorMode == 2) || p.ColorWait <= 0 || s.LongestMs < p.ColorWait * 0.7) continue;
                l.Add(new SeqInsight { Row = i, Text = Name(pts, nums, i) + " once waited " + SeqModel.Duration(s.LongestMs) + " for its color, close to its limit of " + SeqModel.Duration(p.ColorWait) + ". A bit more time makes it safe." });
            }
            if (more != null && more.Smart && !beat)
            {
                double saved = stats.Values.Sum(s => s.SavedMs);
                if (saved >= 500) l.Add(new SeqInsight { Row = got.OrderByDescending(i => stats[i].SavedMs).First(), Text = "Going on as soon as the next button showed saved " + SeqModel.Duration(saved) + " of waiting in this run. " + Name(pts, nums, got.OrderByDescending(i => stats[i].SavedMs).First()) + " gained the most." });
                else if (rounds > 1) l.Add(new SeqInsight { Text = "The smart waits saved no time: the next button was already there after each click, or your waits are short already." });
            }
            return l;
        }

        /// <summary>When a row plays: its own setting, or its group's.</summary>
        public static int When(List<ClickPoint> pts, int i)
        {
            int g = SeqModel.GroupOf(pts, i);
            return g >= 0 ? pts[g].When : pts[i].When;
        }
    }
}
