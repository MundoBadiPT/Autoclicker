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
            };
            string text = Settings.PointsText(all);
            var back = Settings.ParsePoints(text);
            Same(back.Count, all.Count, "every point comes back");
            for (int i = 0; i < Math.Min(back.Count, all.Count); i++)
            {
                var a = all[i]; var b = back[i];
                Same(b.Kind + "," + b.Text + "," + b.EverySec + "," + b.Off + "," + b.Times + "," + b.ColorMiss + "," + b.Grouped + "," + b.Vk,
                     a.Kind + "," + a.Text + "," + a.EverySec + "," + a.Off + "," + a.Times + "," + a.ColorMiss + "," + a.Grouped + "," + a.Vk, "point " + (i + 1));
            }
            Same(Settings.PointsText(back), text, "saving them again gives the same text");
            // what an older version reads: the kinds it doesn't know are switched off
            foreach (int i in new[] { 1, 2 }) Same(text.Split(';')[i].Split(',')[7], "1", "point " + (i + 1) + " is off in older versions");
            Ok(!P(1, 2).Save().Contains(",0,0,,"), "a plain point stays short");
            foreach (var junk in new[] { "", ";;;", "1", "a,b", "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33" }) Settings.ParsePoints(junk);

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

        static int RealRuns()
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
            Console.WriteLine(bad == 0 ? "All " + done + " real runs passed" : bad + " of " + done + " real runs failed");
            return bad;
        }
    }
}
