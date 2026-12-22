using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AC
{
    // Click mode and Sequence mode: what they save, the spots and speeds they work out, and (on Windows) real runs.
    static partial class Checks
    {
        static ClickPoint P(int x, int y, int wait = 0) { return new ClickPoint { X = x, Y = y, ExtraMs = wait }; }

        static void ClickSettings()
        {
            var a = new ClickExtras { AreaOn = true, Area = new Rectangle(-120, 40, 300, 200), AreaPath = 3, AreaStep = 25, Rhythm = 2, BurstClicks = 7, BurstRest = 1.5, WarmFrom = 0.5, WarmSec = 30,
                                      WaveLow = 3.5, WaveSec = 12, KeyOn = true, KeyVk = 69, KeyMods = 3, Watch = 2, WatchX = -5, WatchY = 9, WatchColor = 0xABCDEF, WatchTol = 12, HoldKey = true };
            var b = new ClickExtras();
            foreach (var l in a.Lines()) { int i = l.IndexOf('='); Ok(b.Read(l.Substring(0, i), l.Substring(i + 1)), "reads " + l); }
            Same(string.Join("|", b.Lines()), string.Join("|", a.Lines()), "click settings come back the same");
            Ok(!b.Read("speed", "10"), "other settings aren't its own");
            foreach (var bad in new[] { "", ",,,,,,", "1,x,y,z", "9,1e99,NaN,-5,-1,99,-3", "1,99999999999,0,99999999999,1,7,0" })
                foreach (var k in new[] { "clickArea", "clickRhythm", "clickKey", "clickWatch", "holdKey" })
                {
                    var c = new ClickExtras();
                    c.Read(k, bad);
                    Ok(c.AreaPath >= 0 && c.AreaPath <= 3 && c.AreaStep >= ClickExtras.MinStep && c.Rhythm >= 0 && c.Rhythm <= 3 && c.BurstClicks > 0 && c.WaveSec >= 2 && c.KeyVk >= 0 && c.KeyVk < 256
                       && c.Watch >= 0 && c.Watch <= 3 && c.Area.Width >= 0 && c.WatchTol <= 255, k + "=" + bad + " stays in range");
                }
            Ok(!new ClickExtras { AreaOn = true }.HasArea && !new ClickExtras { KeyOn = true }.HasKey, "nothing chosen yet: it doesn't count");
        }

        /// <summary>Pausing away from the game and stopping when it closes are only on when you turn them on (since 1.55.1).</summary>
        static void WorksEverywhere()
        {
            Func<string[], string> read = l => { var s = Settings.FromLines(l); return s.PauseAway + " " + s.StopGameClosed; };
            Same(read(new string[0]), "False False", "a new install");
            Same(read(new[] { "pauseAway=1", "stopGameClosed=1" }), "False False", "settings from before 1.55.1, where both were on for everybody");
            Same(read(new[] { "onlyInFront=1", "stopWithWindow=1" }), "True True", "turned on");
            Same(read(new[] { "pauseAway=1", "stopGameClosed=1", "onlyInFront=0", "stopWithWindow=0" }), "False False", "turned off");
        }

        static void Areas()
        {
            var r = new Rectangle(-50, 100, 201, 101);
            var dice = new Random(1);
            foreach (int path in new[] { 1, 2, 3 })
                foreach (int step in new[] { 5, 20, 100, 1000 })
                {
                    var p = new AreaPath(r.Size, path, step);
                    var spots = Enumerable.Range(0, p.Count).Select(k => p.Spot(r, k, dice)).ToList();
                    Ok(spots.All(r.Contains), "path " + path + " step " + step + " stays inside");
                    Same(spots.Distinct().Count(), p.Count, "path " + path + " step " + step + " clicks every spot once");
                    Same(p.Spot(r, p.Count, dice), spots[0], "path " + path + " starts over");
                    if (p.Count > 1 && step < 100) Ok(spots.Any(s => s.X == r.Left) && spots.Any(s => s.X == r.Right - 1) && spots.Any(s => s.Y == r.Bottom - 1), "path " + path + " reaches the edges");
                    if (path > 1 && step == 20) for (int k = 1; k < spots.Count; k++) if (Math.Abs(spots[k].X - spots[k - 1].X) + Math.Abs(spots[k].Y - spots[k - 1].Y) > 22) { Ok(false, "path " + path + " jumps at " + k); break; }
                }
            var any = new AreaPath(r.Size, 0, 20);
            Ok(Enumerable.Range(0, 500).All(k => r.Contains(any.Spot(r, k, dice))), "random spots stay inside");
            Same(new AreaPath(new Size(1, 1), 3, 5).Spot(new Rectangle(7, 8, 1, 1), 4, dice), new Point(7, 8), "one pixel");
            Ok(new AreaPath(new Size(100000, 100000), 3, 5).Count <= 40000, "a huge area doesn't make millions of spots");
        }

        static void Rhythms()
        {
            Func<ClickExtras, double, double, int> clicks = (x, normal, ms) => { var y = new ClickRhythm(x); double t = 0; int n = 0; while (t < ms) { t += y.Next(normal); n++; } return n; };
            Same(clicks(new ClickExtras(), 100, 10000), 100, "steady: 10 a second for 10 s");
            var b = new ClickExtras { Rhythm = 1, BurstClicks = 10, BurstRest = 1 };
            Same(clicks(b, 100, 19000), 100, "bursts of 10 with 1 s rest take 1.9 s each");
            Ok(Math.Abs(ClickRhythm.Average(b, 100) - 10 / 1.9) < 0.001, "bursts: the average");
            var w = new ClickExtras { Rhythm = 2, WarmFrom = 2, WarmSec = 10 };
            Ok(Math.Abs(clicks(w, 50, 10000) - 110) <= 2, "warm up from 2 to 20 a second in 10 s is 110 clicks, got " + clicks(w, 50, 10000));
            var y2 = new ClickRhythm(w); double first = y2.Next(50), last = first; for (int k = 0; k < 400; k++) last = y2.Next(50);
            Ok(first > 300 && Math.Abs(last - 50) < 0.01, "warm up starts slow and ends at the set speed");
            var v = new ClickExtras { Rhythm = 3, WaveLow = 2, WaveSec = 10 };
            Ok(Math.Abs(clicks(v, 50, 100000) - 1100) < 25, "waves between 2 and 20 a second average 11, got " + clicks(v, 50, 100000) / 100.0);
            Ok(Math.Abs(ClickRhythm.Average(v, 50) - 11) < 0.01, "waves: the average");
            var slow = new ClickRhythm(new ClickExtras { Rhythm = 2, WarmFrom = 50, WarmSec = 5 });
            Same(slow.Next(1000), 1000.0, "a warm up never goes faster than the set speed");
        }

        static void SavedPoints()
        {
            var all = new List<ClickPoint>
            {
                P(1, 2, 30), new ClickPoint { Kind = 5, Text = "hello, w;o|r~l=d é 😀", Times = 2, EverySec = 60 },
                new ClickPoint { Kind = 6, Text = "Sell loop", Off = true, ColorMode = 1, ColorMiss = 3, X = 5, Y = 6 },
                new ClickPoint { Kind = 4, Name = "Group", Times = 3, EverySec = 300 }, new ClickPoint { X = 9, Y = 9, Grouped = true, EverySec = 5 },
                new ClickPoint { Kind = 1, Vk = 69, Mods = 1, Off = true },
                new ClickPoint { Kind = 4, Name = "Buffs", When = 3, Play = 2, Vk = 87, Mods = 2, ColorMode = 1, Color = 0x123456, EyeX = -7, EyeY = 8, ColorWait = 9000, ColorMiss = 2 },
                new ClickPoint { X = 3, Y = 4, Find = -1, FindWait = 700, FindMiss = 1, Pic = "abc", ColorMode = 4, EyeOn = true, EyeX = 50, EyeY = 60 },
                new ClickPoint { X = 3, Y = 4, When = 2, Off = true }, new ClickPoint { X = 3, Y = 4, When = 1 },
            };
            string text = Settings.PointsText(all);
            var back = Settings.ParsePoints(text);
            Same(back.Count, all.Count, "every point comes back");
            for (int i = 0; i < Math.Min(back.Count, all.Count); i++)
            {
                var a = all[i]; var b = back[i];
                foreach (var fd in typeof(ClickPoint).GetFields()) Same(fd.GetValue(b), fd.GetValue(a), "point " + (i + 1) + ", " + fd.Name);
            }
            Same(Settings.PointsText(back), text, "saving them again gives the same text");
            // what an older version reads: the kinds it doesn't know are switched off
            foreach (int i in new[] { 1, 2 }) Same(text.Split(';')[i].Split(',')[7], "1", "point " + (i + 1) + " is off in older versions");
            Ok(!P(1, 2).Save().Contains(",0,0,,"), "a plain point stays short");
            foreach (var p in all.Where(q => q.When > 0))
            {
                // 1.53 reads the first 32 parts, 1.38 the first 28, 1.17 the first 9
                var f = p.Save().Split(',');
                Ok(f[7] == "1" && f[24] == "1" && f[31] == "1", "a part older versions would play at the wrong time is off for them");
            }
            Same(all[7].Save().Split(',')[19], "0", "older versions don't wait for a color they'd look for at the wrong spot");
            foreach (var junk in new[] { "", ";;;", "1", "a,b", "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33", "1,2,3,4,5,6,7,8,,4,300,99,1,2,3,4,5,6,7,8,9,10,11,12,13,14,,16,17,,18,19,99,99,-99,-5,9,9,x,y,77,1" }) Settings.ParsePoints(junk);

            var wild = Settings.ParsePoints("1,2,3,4,5,6,7,8,,4,300,99,1,2,3,4,5,6,7,8,9,10,11,12,13,14,,16,17,,4,0,99,99,-99,-5,9,9,x,y,77,1")[0];
            Ok(wild.When == 3 && wild.Play == 3 && wild.Find == -1 && wild.FindWait == 0 && wild.FindMiss == 1 && wild.ColorMode == 4 && wild.Off, "numbers out of range are brought back in");

            var s = new Settings();
            s.Points = all; s.Click.Rhythm = 3; s.Click.KeyOn = true; s.Click.KeyVk = 70;
            var s2 = new Settings();
            s2.CopySessionFrom(s);
            Same(Settings.PointsText(s2.Points) + s2.Click.Rhythm + s2.Click.KeyVk, text + "370", "a session takes them along");
            s2.Click.Rhythm = 0;
            Same(s.Click.Rhythm, 3, "...as a copy");
        }

        static void SeqTimes()
        {
            var lib = new Dictionary<string, SavedSeq>();
            SeqModel.Library = n => { SavedSeq q; return lib.TryGetValue(n, out q) ? q : null; };
            try
            {
                Action<string, ClickPoint[]> add = (n, p) => lib[n] = new SavedSeq { Name = n, Points = p.ToList(), GapMs = 50 };
                Func<string, ClickPoint> play = n => new ClickPoint { Kind = 6, Text = n };
                add("A", new[] { P(1, 1, 100), P(2, 2, 100) });
                add("B", new[] { play("A"), P(3, 3) });
                add("C", new[] { play("B"), play("C") });
                add("D", new[] { play("Gone") });

                var pts = new List<ClickPoint> { P(0, 0, 300), play("A") };
                pts[1].Times = 2; pts[1].ExtraMs = 40;
                Same(SeqModel.RoundMs(pts, 100, 0, 1), 400 + 2 * 400 + 50 + 40.0, "a sequence in a sequence takes its time");
                Same(SeqModel.RoundMs(pts, 100, 0, 2), (400 + 2 * 400 + 50 + 40) / 2.0, "...and half of it at 2x");
                Ok(SeqModel.Loops("A", "C") && SeqModel.Loops("C", "C") && !SeqModel.Loops("C", "A") && !SeqModel.Loops("X", "B"), "finds loops of sequences");
                var c = SeqModel.Blocks(lib["C"].Points);     // it plays itself: it has to end
                Ok(c.Count == 2 && c.All(b => b.Items.Count == 1), "a sequence that plays itself ends");
                Same(SeqModel.RoundMs(lib["D"].Points, 100, 0, 1), 0.0, "a missing sequence takes no time");
                var many = Enumerable.Range(0, 500).Select(k => play("E")).ToArray();
                add("E", Enumerable.Range(0, 500).Select(k => play("F")).ToArray());
                add("F", Enumerable.Range(0, 500).Select(k => play("A")).ToArray());
                int t0 = Environment.TickCount;
                SeqModel.Blocks(many.ToList());
                List<string> notes;
                SeqToMacro.Convert(many.ToList(), 0, 100, false, out notes);
                Ok(Environment.TickCount - t0 < 3000, "millions of nested points don't hang it");

                // own clocks share their time between the rounds they skip
                var clock = new List<ClickPoint> { P(0, 0, 900), P(1, 1, 400) };
                clock[1].EverySec = 60;
                double r = SeqModel.RoundMs(clock, 100, 0, 1);
                Ok(r > 1000 && r < 1010, "a point every 60 s adds about 8 ms to a round of 1 s, got " + r);
                clock[0].EverySec = 30;
                Same(SeqModel.RoundMs(clock, 100, 0, 1) > 0, true, "only clock points still have a time");

                // start, end and alongside parts, and groups that play one of their points
                var parts = new List<ClickPoint> { P(0, 0, 100), P(1, 1, 900), P(2, 2, 400), P(3, 3), new ClickPoint { Kind = 4, Play = 3, Times = 2 }, P(4, 4), P(5, 5, 200) };
                parts[1].When = 1; parts[2].When = 2; parts[3].When = 3; parts[5].Grouped = parts[6].Grouped = true;
                List<SeqBlock> ps, pm, pe, pa;
                SeqModel.Parts(SeqModel.Blocks(parts), out ps, out pm, out pe, out pa);
                Same(ps.Count + " " + pm.Count + " " + pe.Count + " " + pa.Count, "1 2 1 1", "the parts of a sequence");
                Same(SeqModel.RoundMs(parts, 100, 0, 1), 200 + 2 * 200.0, "a round is only what plays every round, and one point of a group that takes turns");
                SeqModel.Parts(SeqModel.Blocks(new List<ClickPoint> { parts[3], parts[1] }), out ps, out pm, out pe, out pa);
                Same(ps.Count + " " + pm.Count + " " + pe.Count + " " + pa.Count, "1 1 0 0", "only an alongside part: it is the round");
                add("P", parts.ToArray());
                Same(SeqModel.RoundMs(new List<ClickPoint> { play("P") }, 100, 0, 1), 1000 + 600 + 500.0, "a sequence inside plays its start and its end too");
                Same(SeqModel.RoundMs(new List<ClickPoint> { parts[1], parts[2] }, 100, 0, 1), 1500.0, "only a start and an end");
                Ok(!SeqModel.Blocks(new List<ClickPoint> { new ClickPoint { Kind = 4 }, new ClickPoint { Grouped = true, When = 2 } }).Any(b => b.When > 0), "in a group, the group says when");
                foreach (var p in parts) { SeqModel.Explain(p); SeqModel.Extras(p); }

                // the timeline
                bool more;
                var g = new List<ClickPoint> { P(0, 0, 100), new ClickPoint { Kind = 4, Times = 3, ExtraMs = 70 }, P(1, 1, 50), P(2, 2) };
                g[2].Grouped = g[3].Grouped = true; g[3].Chance = 50;
                var tl = SeqTools.Timeline(g, 100, 30, 1, 1000, out more);
                Same(string.Join(" ", tl.Select(t => t.Row)), "0 2 3 2 3 2 3 1 -1", "the timeline's pieces");
                Same(tl[tl.Count - 1].End, 200 + 3 * 250 + 70 + 30.0, "the timeline's length");
                Ok(tl.Zip(tl.Skip(1), (a, b) => Math.Abs(a.End - b.At) < 0.001).All(x => x) && !more, "no holes in the timeline");
                Same(string.Join(" ", tl.Select(t => t.Sometimes ? 1 : 0)), "0 0 1 0 1 0 1 0 0", "which pieces only play sometimes");
                Same(SeqTools.Timeline(g, 100, 30, 1, 4, out more).Count + " " + more, "4 True", "a long timeline is cut");
            }
            finally { SeqModel.Library = null; }
        }

        static void Shapes()
        {
            var r = new Rectangle(10, 20, 101, 51);
            Same(string.Join(" ", SeqTools.Grid(r, 3, 2, 0).Select(p => p.X + "," + p.Y)), "10,20 60,20 110,20 10,70 60,70 110,70", "grid by rows");
            Same(string.Join(" ", SeqTools.Grid(r, 3, 2, 1).Select(p => p.X + "," + p.Y)), "10,20 60,20 110,20 110,70 60,70 10,70", "grid in a zigzag");
            Same(string.Join(" ", SeqTools.Grid(r, 2, 2, 2).Select(p => p.X + "," + p.Y)), "10,20 10,70 110,20 110,70", "grid by columns");
            Same(SeqTools.Grid(r, 1, 1, 0)[0], new Point(60, 45), "a grid of one sits in the middle");
            Same(string.Join(" ", SeqTools.Line(r, 3, true).Select(p => p.X + "," + p.Y)), "10,70 60,45 110,20", "a rising line");
            var c = SeqTools.Circle(r, 4);
            Same(string.Join(" ", c.Select(p => p.X + "," + p.Y)), "60,20 110,45 60,70 10,45", "a circle");

            var pts = new List<ClickPoint> { P(0, 0), P(100, 50), new ClickPoint { Kind = 2, X = 50, Y = 50, X2 = 100, Y2 = 0 }, new ClickPoint { Kind = 1, Vk = 65 } };
            var rows = Enumerable.Range(0, 4).ToList();
            Same(SeqTools.Bounds(pts, rows), new Rectangle(0, 0, 101, 51), "the box around the points");
            Same(SeqTools.Fit(pts, rows, new Rectangle(0, 0, 101, 51), new Rectangle(1000, 1000, 201, 101)), 3, "fit moves the points with a spot");
            Same(pts[1].X + "," + pts[1].Y + " " + pts[2].X + "," + pts[2].Y + " " + pts[2].X2 + "," + pts[2].Y2, "1200,1100 1100,1100 1200,1000", "fit stretches them, drags too");
            var l = new List<ClickPoint> { P(0, 0), P(90, 5), P(95, 9), P(300, 30) };
            Same(SeqTools.SpreadEvenly(l, Enumerable.Range(0, 4)), 2, "spread moves the ones between");
            Same(l[1].X + "," + l[1].Y + " " + l[2].X + "," + l[2].Y, "100,10 200,20", "equal gaps");

            // the shortest way: never longer, nothing lost, the first point and the groups stay
            for (int seed = 0; seed < 60; seed++)
            {
                var d = new Random(seed);
                var s = new List<ClickPoint>();
                int n = d.Next(3, 40);
                for (int k = 0; k < n; k++)
                {
                    int what = d.Next(12);
                    if (what == 0) { s.Add(new ClickPoint { Kind = 4, Name = "G" + k }); for (int m = d.Next(1, 4); m > 0; m--) { var q = P(d.Next(2000), d.Next(1000)); q.Grouped = true; q.Name = "g" + k; s.Add(q); } }
                    else if (what == 1) s.Add(new ClickPoint { Kind = 1, Vk = 65 + k });
                    else if (what == 2) s.Add(new ClickPoint { Kind = 2, X = d.Next(2000), Y = d.Next(1000), X2 = d.Next(2000), Y2 = d.Next(1000) });
                    else s.Add(P(d.Next(2000), d.Next(1000)));
                }
                SeqModel.Normalize(s);
                var was = s.ToList();
                double a, b;
                bool did = SeqTools.ShortestWay(s, out a, out b);
                Ok(s.Count == was.Count && was.All(s.Contains), "seed " + seed + ": no point is lost");
                Ok(b <= a, "seed " + seed + ": it isn't longer");
                Ok(ReferenceEquals(s.FirstOrDefault(p => p.HasSpot), was.FirstOrDefault(p => p.HasSpot)), "seed " + seed + ": the first spot stays first");
                foreach (var gr in was.Where(p => p.IsGroup))
                    Ok(SeqModel.Members(was, was.IndexOf(gr)).Select(i => was[i]).SequenceEqual(SeqModel.Members(s, s.IndexOf(gr)).Select(i => s[i])), "seed " + seed + ": group " + gr.Name + " stays whole");
                foreach (var key in was.Where(p => p.Kind == 1 && !p.Grouped))
                {
                    int i = was.IndexOf(key);
                    if (i > 0 && !was[i - 1].Grouped && !was[i - 1].IsGroup) Ok(ReferenceEquals(s[s.IndexOf(key) - 1], was[i - 1]), "seed " + seed + ": a key stays after its point");
                }
                if (!did) Ok(s.SequenceEqual(was), "seed " + seed + ": left alone");
            }
        }

        /// <summary>Points that follow their picture: what's looked for.</summary>
        static void Looks()
        {
            Func<Action<Graphics>, Template> look = paint =>
            {
                using (var bmp = new Bitmap(64, 64)) { using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.SteelBlue); paint(g); } string id = PointPics.Store(bmp); return id.Length == 0 ? null : PointPics.LookFor(id); }
            };
            Ok(look(g => { }) == null, "one plain color is everywhere: it can't be followed");
            var t = look(g => g.FillEllipse(Brushes.White, 24, 24, 16, 16));
            Ok(t != null && t.W == 32, "something in the middle: only the middle counts");
            t = look(g => { g.FillRectangle(Brushes.White, 0, 0, 64, 7); g.FillRectangle(Brushes.White, 0, 57, 64, 7); });
            Ok(t != null && t.W == 64, "something at the edges: all of it");
            Ok(PointPics.LookFor("nothere") == null && PointPics.LookFor("../x") == null && PointPics.LookFor(null) == null, "no picture");
        }

        // ---------------- real runs (checks.exe run): they press F24, a key nothing uses ----------------

        const int F24 = 0x87;

        static long RunFor(ClickJob job, int ms, Action each = null)
        {
            ClickEngine.Start(job);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (ClickEngine.IsRunning && sw.ElapsedMilliseconds < ms) { if (each != null) each(); Thread.Sleep(1); }
            ClickEngine.Stop();
            Thread.Sleep(80);
            return ClickEngine.Clicks;
        }

        static ClickPoint Key(int wait = 0) { return new ClickPoint { Kind = 1, Vk = F24, ExtraMs = wait }; }

        static ClickJob SeqJob(params ClickPoint[] pts) { return new ClickJob { Mode = 2, IntervalMs = 20, Seq = SeqModel.Blocks(pts.ToList()), SeqSpeed = 1, SeqStart = -1 }; }

        /// <summary>Ready-made sequences, the timeline's extra parts, the report and turning it all into a macro.</summary>
        static void ReadyMade()
        {
            foreach (var r in SeqRecipe.All)
            {
                Ok(!string.IsNullOrEmpty(r.Name) && !string.IsNullOrEmpty(r.What) && r.What.Length < 160 && !string.IsNullOrEmpty(r.Glyph), "a ready-made sequence says what it does: " + r.Name);
                foreach (int many in new[] { 1, 2, 40 })
                {
                    var got = r.Asks.Select((a, i) => new SeqRecipe.Got
                    {
                        At = new Point(100 + i * 50, 200), Pic = "p" + i, Color = 0x00FF00, Box = new Rectangle(10, 20, many * 60, many * 30),
                        Many = Enumerable.Range(0, a.Kind == SeqRecipe.Want.Spots ? many : 0).Select(k => new Point(k * 10, 5)).ToList(), Pics = many == 2 ? new List<string> { "x" } : new List<string>()
                    }).ToList();
                    var pts = r.Make(got);
                    Ok(pts.Count > 0 && pts.Count <= 103 && Enumerable.Range(0, pts.Count).Any(i => !pts[i].IsGroup && SeqModel.Plays(pts, i)), r.Name + " can play");
                    Ok(!pts.Any(p => p.When > 0 && p.Grouped), r.Name + ": in a group, the group says when");
                    Ok(pts.All(p => !p.Finds || p.Pic.Length > 0), r.Name + ": what follows a picture has one");
                    Ok(!pts.Any(p => p.Finds) || r.Follows, r.Name + " says it needs a picture");
                    var text = string.Join(";", pts.Select(p => p.Save()));
                    Same(string.Join(";", Settings.ParsePoints(text).Select(p => p.Save())), text, r.Name + " is saved whole");
                    bool more; List<string> notes;
                    var line = SeqTools.Timeline(pts, 100, 0, 1, 500, out more);
                    var lanes = SeqTools.SideLanes(pts, 100, 1, 0, 60000, 500);
                    Ok(!more && (line.Count > 0 || lanes.Count > 0) && !double.IsNaN(SeqModel.RoundMs(pts, 100, 0, 1)), r.Name + " has a timeline");
                    var steps = SeqToMacro.Convert(pts, 0, 100, false, out notes);
                    Ok(steps.Count > 0 && Logic.Check(steps, null).Count == 0, r.Name + " becomes a macro");
                    if (r.More == null) { Ok(pts.All(p => p.Beat.Length == 0), r.Name + " has no steps nobody plays"); continue; }
                    var on = Beats.Hits(pts, r.More);
                    Ok(r.More.Beat && on.Count > 3 && Enumerable.Range(0, pts.Count).All(i => on.Any(h => (int)h[0] == i)), r.Name + ": every point is on the grid");
                    Ok(pts.All(p => p.Beat == Beats.Tidy(p.Beat)), r.Name + ": its steps are written tidy");
                    steps = SeqToMacro.Convert(pts, 0, 100, false, out notes, 0, r.More);
                    Ok(steps.Count > on.Count && Logic.Check(steps, null).Count == 0, r.Name + " becomes a macro, on the beat");
                }
            }
            Same(SeqRecipe.All.Select(r => r.Name).Distinct().Count(), SeqRecipe.All.Length, "every ready-made sequence has its own name");

            // the timeline: start, round, end, and lanes for what plays alongside
            var l = new List<ClickPoint> { P(0, 0, 100), P(1, 1, 900), P(2, 2, 400), new ClickPoint { Kind = 4, When = 3, EverySec = 1 }, P(3, 3, 100), P(4, 4, 100) };
            l[1].When = 1; l[2].When = 2; l[4].Grouped = l[5].Grouped = true;
            bool m;
            var t = SeqTools.Timeline(l, 100, 50, 1, 100, out m);
            Same(string.Join(" ", t.Select(x => x.Part + ":" + x.Row)), "1:1 0:0 0:-1 2:2", "the start, the round, its pause, the end");
            Ok(t.Zip(t.Skip(1), (a, b) => Math.Abs(a.End - b.At)).All(d => d < 0.01), "...one right after the other");
            var side = SeqTools.SideLanes(l, 100, 1, 1000, 4000, 100);
            Same(side.Count + " / " + string.Join(" ", side[0].Where(x => x.Row == 4).Select(x => (int)x.At)), "1 / 1000 2000 3000", "a lane of its own, on its own clock");
            Same(SeqTools.SideLanes(l, 100, 1, 0, 1e9, 30)[0].Count, 30, "a lane doesn't grow without end");
            Same(SeqTools.Timeline(new List<ClickPoint>(), 100, 50, 1, 100, out m).Count, 0, "nothing in it: nothing to show");

            // as a macro
            List<string> say;
            var mac = SeqToMacro.Convert(l, 0, 100, false, out say);
            Ok(mac.Any(x => x.Text == "round == 1") && !mac.Any(x => x.Kind == StepKind.Click && x.X == 2) && say.Count == 3, "a start is an If, the end stays out, and it says so: " + say.Count);
            var hold = new List<ClickPoint> { new ClickPoint { Kind = 4, Vk = 87, Mods = 2, Play = 3 }, P(3, 3, 100), P(4, 4, 100) };
            hold[1].Grouped = hold[2].Grouped = true;
            mac = SeqToMacro.Convert(hold, 0, 100, false, out say);
            Same(string.Join(" ", mac.Where(x => x.Kind == StepKind.Down || x.Kind == StepKind.Up).Select(x => x.Kind + "" + x.Vk)), "Down160 Down87 Up87 Up160", "held keys go down first and up last");
            Same(string.Join("; ", mac.Where(x => (x.Text ?? "").StartsWith("round")).Select(x => x.Text)), "round % 2 == 1; round % 2 == 0", "taking turns");
            Same(Logic.Check(mac, null).Count, 0, "...in a macro that works");

            // the report
            var pic = new ClickPoint { X = 5, Y = 5, Find = 40, Pic = "a", Name = "Shop" };
            var col = new ClickPoint { ColorMode = 1, ColorWait = 1000 };
            var fin = new ClickPoint { When = 2 };
            var run = new List<ClickPoint> { P(0, 0), pic, col, fin, P(9, 9) };
            var st = new Dictionary<int, SeqStat>
            {
                { 0, new SeqStat { Plays = 10, TimeMs = 1000 } }, { 1, new SeqStat { Plays = 8, Misses = 2, Found = 8, MovedX = 30, MovedY = 40, TimeMs = 500 } },
                { 2, new SeqStat { Plays = 10, TimeMs = 9000, WaitedMs = 8500, LongestMs = 900 } }, { 4, new SeqStat { Plays = 10, TimeMs = 100 } }
            };
            var said = SeqInsight.Of(run, st, 10);
            Ok(said.Any(x => x.Row == 1 && !x.NewSpot && x.Text.Contains("(Shop)") && x.Text.Contains("twice out of 10")), "a picture it missed");
            Ok(said.Any(x => x.Row == 1 && x.NewSpot && x.Text.Contains("50 pixels")), "a button that moved");
            st[1].Jumps = 5;
            Ok(!SeqInsight.Of(run, st, 10).Any(x => x.NewSpot), "a button that moves all the time has no better spot");
            Ok(said.Any(x => x.Row == 3 && x.Text.Contains("stopped before")), "an end that never played");
            Ok(said.Any(x => x.Row == 2 && x.Text.Contains("85%") && x.Text.Contains("mostly waiting for its color")), "where the time goes");
            Ok(said.Any(x => x.Row == 2 && x.Text.Contains("close to its limit")), "a wait that's nearly too short");
            Same(SeqInsight.Of(run, new Dictionary<int, SeqStat>(), 0).Count, 0, "nothing played: nothing to say");
        }

        /// <summary>which: "run" all of them, "runclick", "runseq" or "runbeat" one part (they can run at the same time).</summary>
        static int RealRuns(string which)
        {
            if (which == "run" || which == "runclick") ClickRuns();
            if (which == "run" || which == "runseq") SeqRuns();
            if (which == "run" || which == "runbeat") BeatRuns();
            Console.WriteLine(bad == 0 ? "All " + done + " real runs passed" : bad + " of " + done + " real runs failed");
            return bad;
        }

        static void ClickRuns()
        {
            // the speeds: within 4% of what was asked (busy test computers get a second and a third try)
            foreach (int rate in new[] { 10, 50, 100, 150, 200 })
            {
                double got = 0;
                for (int k = 0; k < 3 && Math.Abs(got - rate) > rate * 0.04; k++)
                    got = RunFor(new ClickJob { Mode = 0, IntervalMs = 1000.0 / rate, Extras = new ClickExtras { KeyOn = true, KeyVk = F24 } }, 3000) / 3.0;
                Console.WriteLine("  asked " + rate + " a second, got " + got.ToString("0.0"));
                Ok(Math.Abs(got - rate) <= rate * 0.04 + 0.4, "real speed at " + rate + " a second: " + got.ToString("0.0"));
            }
            long n = RunFor(new ClickJob { Mode = 0, IntervalMs = 20, Extras = new ClickExtras { KeyOn = true, KeyVk = F24, Rhythm = 1, BurstClicks = 5, BurstRest = 0.42 } }, 2900);
            Ok(n >= 25 && n <= 33, "bursts of 5 every half second for 2.9 s: " + n);
            Same(RunFor(new ClickJob { Mode = 0, IntervalMs = 5, MaxClicks = 37, Extras = new ClickExtras { KeyOn = true, KeyVk = F24 } }, 3000), 37L, "stops after 37");

        }

        static void SeqRuns()
        {
            long n;
            // a sequence plays its points in order, a nested one inside its place
            var lib = new SavedSeq { Name = "In", Points = new List<ClickPoint> { Key(20), Key(20) } };
            SeqModel.Library = x => x == "In" ? lib : null;
            var a = new ClickPoint { Kind = 6, Text = "In", Times = 2 };
            var seen = new List<int>();
            var job = SeqJob(Key(30), a, Key(30));
            job.MaxRounds = 2;
            n = RunFor(job, 5000, () => { int c = ClickEngine.CurrentPoint; if (c >= 0 && (seen.Count == 0 || seen[seen.Count - 1] != c)) seen.Add(c); });
            Same(n, 12L, "2 rounds of 6 presses with a sequence inside");
            Same(string.Join(" ", seen), "0 1 2 0 1 2", "the order of the points");
            SeqModel.Library = null;

            // an own clock: at the start, then once a second
            var slow = Key(); slow.EverySec = 1;
            job = SeqJob(Key(80), slow);
            n = RunFor(job, 3500);
            Ok(n >= 34 && n <= 42, "a point every second between others: " + n + " presses in 3.5 s");
            long rounds = 0;
            job = SeqJob(slow);
            job.MaxRounds = 3;
            int t0 = Environment.TickCount;
            n = RunFor(job, 6000, () => rounds = ClickEngine.Rounds);
            int took = Environment.TickCount - t0;
            Same(n, 3L, "3 rounds of only an own clock");
            Ok(took > 1900 && took < 3200, "...take 2 seconds, not none: " + took + " ms");

            // a color that never shows starts the next round
            var c2 = Key(); c2.ColorMode = 2; c2.Color = Math.Max(0, ClickEngine.ReadPixel(3, 3)); c2.X = 3; c2.Y = 3; c2.ColorTol = 255; c2.ColorWait = 50; c2.ColorMiss = 3;
            job = SeqJob(Key(), c2, Key());
            job.MaxRounds = 3;
            Same(RunFor(job, 4000), 3L, "a color that doesn't show leaves out the rest of the round");
            // a part at the start and one at the end, once each
            var s0 = Key(); s0.When = 1; var e0 = Key(); e0.When = 2;
            seen.Clear();
            job = SeqJob(Key(30), e0, s0, Key(30));
            job.MaxRounds = 3;
            n = RunFor(job, 5000, () => { int c = ClickEngine.CurrentPoint; if (c >= 0 && (seen.Count == 0 || seen[seen.Count - 1] != c)) seen.Add(c); });
            Same(n + " / " + string.Join(" ", seen), "8 / 2 0 3 0 3 0 3 1", "start, 3 rounds, end");
            job = SeqJob(Key(30), e0, s0);
            job.RunForMs = 600;
            n = RunFor(job, 4000);
            var st = ClickEngine.SeqStats;
            Ok(st[1].Plays == 1 && st[2].Plays == 1 && st[0].Plays >= 8 && ClickEngine.LastEnd == EndReason.Timer, "the end part plays when the time is up");
            job = SeqJob(Key(30), e0);
            RunFor(job, 300);
            Ok(!ClickEngine.SeqStats.ContainsKey(1), "the end part doesn't play when you stop it");
            job = SeqJob(s0, e0);
            Same(RunFor(job, 3000), 2L, "only a start and an end: they play once");

            // alongside: a long wait in one doesn't hold up the other
            var g0 = new ClickPoint { Kind = 4, When = 3, ExtraMs = 100 };
            var g1 = Key(80); var g2 = Key(80); g1.Grouped = g2.Grouped = true;
            job = SeqJob(Key(1000), g0, g1, g2);
            RunFor(job, 3300);
            st = ClickEngine.SeqStats;
            Ok(st[0].Plays >= 3 && st[0].Plays <= 4, "a point every second: " + st[0].Plays);
            Ok(st[2].Plays >= 9 && st[2].Plays <= 12 && Math.Abs(st[2].Plays - st[3].Plays) <= 1, "...while a group of 300 ms plays alongside: " + st[2].Plays + " and " + st[3].Plays);
            var wait = Key(); wait.ColorMode = 2; wait.Color = c2.Color; wait.X = 3; wait.Y = 3; wait.ColorTol = 255; wait.ColorWait = 0;
            job = SeqJob(wait, g0, g1, g2);
            RunFor(job, 1600);
            st = ClickEngine.SeqStats;
            Ok(st[2].Plays >= 4 && !st.ContainsKey(0), "waiting for a color doesn't stop what plays alongside: " + st[2].Plays);

            // groups that play one of their points
            var tg = new ClickPoint { Kind = 4, Play = 3 };
            job = SeqJob(tg, g1, g2);
            job.MaxRounds = 6;
            RunFor(job, 5000);
            st = ClickEngine.SeqStats;
            Same(st[1].Plays + " " + st[2].Plays, "3 3", "taking turns");
            tg.Play = 2; tg.Times = 20;
            job = SeqJob(tg, new ClickPoint { Kind = 1, Vk = F24, Grouped = true }, new ClickPoint { Kind = 1, Vk = F24, Grouped = true });
            job.MaxRounds = 2;
            RunFor(job, 5000);
            st = ClickEngine.SeqStats;
            Ok(st[1].Plays + st[2].Plays == 40 && st[1].Plays > 5 && st[2].Plays > 5, "one at random: " + st[1].Plays + " and " + st[2].Plays);

            // color rules: "only if" and "until"
            var yes = Key(); yes.ColorMode = 3; yes.EyeOn = true; yes.EyeX = 3; yes.EyeY = 3; yes.Color = c2.Color; yes.ColorTol = 255;
            var no = yes.Clone(); no.ColorMode = 4;
            job = SeqJob(yes, no);
            job.MaxRounds = 4;
            RunFor(job, 4000);
            st = ClickEngine.SeqStats;
            Same(st[0].Plays + " " + st[1].Plays + " " + st[1].Skips, "4 0 4", "only if, and unless");
            var ug = new ClickPoint { Kind = 4, ColorMode = 1, EyeX = 3, EyeY = 3, Color = c2.Color, ColorTol = 255 };
            job = SeqJob(ug, g1, Key());
            job.MaxRounds = 3;
            Same(RunFor(job, 4000), 3L, "until a color that's already there: the group doesn't play");
            ug.ColorMode = 2; ug.ColorWait = 500;
            job = SeqJob(ug, g1, Key());
            job.MaxRounds = 1;
            RunFor(job, 4000);
            st = ClickEngine.SeqStats;
            Ok(st[1].Plays >= 4 && st[1].Plays <= 6 && st[0].Misses == 1 && st[2].Plays == 1, "until a color that never comes, for half a second: " + st[1].Plays);

            // a picture that isn't there
            var lost = new ClickPoint { X = 5, Y = 5, Find = 40, FindWait = 300, Pic = "nothere" };
            job = SeqJob(lost, Key());
            job.MaxRounds = 2;
            Same(RunFor(job, 4000), 2L, "a point that can't find its picture is left out");
            Same(ClickEngine.SeqStats[0].Misses, 2L, "...and it's counted");

            // a rehearsal takes its time and touches nothing
            job = SeqJob(Key(100), P(1, 1, 100), wait);
            job.MaxRounds = 3; job.Rehearse = true;
            t0 = Environment.TickCount;
            Same(RunFor(job, 5000), 0L, "a rehearsal clicks nothing");
            took = Environment.TickCount - t0;
            Ok(took > 700 && took < 1300 && ClickEngine.SeqStats[2].Plays == 3, "...and takes as long as the real thing: " + took + " ms");

            // the start, the end and what plays alongside in a sequence that another one plays
            var inner = new SavedSeq { Name = "In", Points = new List<ClickPoint> { Key(200), s0, e0, g0, g1 } };
            SeqModel.Library = x => x == "In" ? inner : null;
            job = SeqJob(new ClickPoint { Kind = 6, Text = "In", Times = 3 }, Key(200));
            job.MaxRounds = 2;
            n = RunFor(job, 6000);
            SeqModel.Library = null;
            Ok(n >= 2 * (3 + 2 + 1) + 6 && n <= 2 * (3 + 2 + 1) + 12, "a sequence inside, with all its parts: " + n);
        }
    }
}
