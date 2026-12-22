using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace AC
{
    // The beat grid, combos and smart waits: the grid's text, how a sequence is laid onto it, and (on Windows) real runs.
    static partial class Checks
    {
        static void BeatGrids()
        {
            // one lane
            Same(Beats.Tidy("x...x---..../"), "x...x---", "no rests at the end");
            Same(Beats.Tidy("--x-.-x/?x"), "..x-..x/.x", "a hold with nothing to hold is a rest, and so is anything odd");
            Same(Beats.Tidy("x/x/x/x/x"), "x/x/x/x", "four patterns at most");
            Same(Beats.Tidy(new string('x', 50)).Length, 32, "32 steps at most");
            Same(Beats.Tidy(null) + Beats.Tidy("") + Beats.Tidy("...///"), "", "nothing on it");
            string b = Beats.Put("", 0, 16, 4, 1);
            Same(b, "....x", "a hit");
            b = Beats.Put(b, 0, 16, 2, 4);
            Same(b, "..x---", "a long one over it");
            Same(Beats.Put(b, 0, 16, 4, 1), "..x-x", "a hit in it cuts it");
            Same(Beats.Put(b, 0, 16, 14, 9), "..x---........x-", "it ends with the pattern");
            Same(Beats.Put("", 2, 16, 1, 1), "//.x", "in pattern C");
            Same(Beats.Put(b, 0, 16, 16, 1), b, "outside the pattern");
            Same(Beats.Erase(b, 0, 4), "", "the middle of a long one takes all of it");
            Same(Beats.Erase("x.x-", 0, 1), "x.x-", "nothing there");
            Same(Beats.Length("..x---", 0, 16, 2) + " " + Beats.Length("..x---", 0, 4, 2) + " " + Beats.Length("..x---", 0, 16, 3), "4 2 0", "how long it is");
            Same(Beats.StartOf("..x---", 0, 5) + " " + Beats.StartOf("..x---", 0, 1), "2 -1", "where it starts");
            Same(Beats.Shift("x..x", 0, 8, 1), ".x..x", "one to the right");
            Same(Beats.Shift(".......x", 0, 8, 1), "x", "around the end");
            Same(Beats.Shift("x..x-", 0, 8, -1), "..x-...x", "one to the left");
            Same(Beats.EveryNth("", 0, 8, 2), "x.x.x.x", "every second step");
            Same(Beats.Spread("", 0, 8, 3), "x.x..x", "three over eight");
            for (int k = 0; k <= 16; k++) Same(Beats.Hits(Beats.Spread("", 0, 16, k), 0, 16), k, k + " spread out");
            Same(Beats.Copy("x..x", 0, 1), "x..x/x..x", "a copy");
            Same(Beats.Clear("x/x", 0), "/x", "cleared");
            var dice = new Random(5);
            for (int k = 0; k < 500; k++)
            {
                // whatever is done to it, it stays a lane that reads back the same
                string l = "";
                for (int j = 0; j < 12; j++)
                {
                    int p = dice.Next(4), steps = SeqMore.StepCounts[dice.Next(3)], s = dice.Next(-1, 33);
                    switch (dice.Next(5)) { case 0: l = Beats.Erase(l, p, s); break; case 1: l = Beats.Shift(l, p, steps, dice.Next(-9, 9)); break; case 2: l = Beats.Copy(l, p, dice.Next(4)); break; default: l = Beats.Put(l, p, steps, s, dice.Next(1, 12)); break; }
                }
                if (Beats.Tidy(l) != l || l.Split('/').Length > 4) { Ok(false, "a lane that isn't tidy: " + l); break; }
            }

            // how it's saved
            var m = new SeqMore { Beat = true, StepMs = 133.333, Steps = 32, Song = "AABC", Key = 0x70, Smart = true };
            Same(SeqMore.Parse(m.Save()).Save(), m.Save(), "how it plays comes back the same");
            Ok(new SeqMore().IsPlain && SeqMore.Parse(new SeqMore().Save()).IsPlain, "nothing set");
            foreach (var bad in new[] { null, "", ",,,,,", "1,NaN,7,XYZ,-9,2", "1,1e99,16,ABCDABCDABCDABCDABCD,99999,1", "x" })
            {
                var o = SeqMore.Parse(bad);
                Ok(o.StepMs >= Beats.MinStep && o.StepMs <= Beats.MaxStep && SeqMore.StepCounts.Contains(o.Steps) && o.Song.Length >= 1 && o.Song.Length <= SeqMore.MaxSong && o.Key >= 0 && o.Key < 256, "\"" + bad + "\" stays in range");
            }
            var pt = new ClickPoint { X = 7, Y = 8, ExtraMs = 90, Beat = "x.x-/..x" };
            var back = Settings.ParsePoints(Settings.PointsText(new List<ClickPoint> { pt, new ClickPoint { X = 1, Y = 2 } }));
            Same(back.Count + " " + back[0].Beat + " " + back[0].ExtraMs + " " + back[0].Off + " " + back[1].Beat, "2 x.x-/..x 90 False ", "a point with a lane");
            Ok(!new ClickPoint { X = 1, Y = 2 }.Save().Contains(",0,0,0,0,"), "a point without one is saved as before");
            var q = new SavedSeq { Name = "Combo", Points = new List<ClickPoint> { pt }, More = m };
            var q2 = SavedSeq.Parse(q.Save());
            Same(q2.More.Save() + q2.Points[0].Beat, m.Save() + pt.Beat, "a saved sequence keeps its grid");
            Same(new SavedSeq { Name = "a" }.Save().Split('~').Length, 5, "a plain one is saved as before");
            SavedSeq code;
            Ok(SeqCode.TryRead(SeqCode.Make("Song", q.Points, 0, 0, 1, m), out code) && code.More.Beat && code.More.Song == "AABC" && code.More.Key == 0 && code.Points[0].Beat == pt.Beat, "a sequence code carries the grid, not the key");
            var set = new Settings { SeqMore = m };
            Same(Settings.FromLines(set.SessionLines()).SeqMore.Save(), m.Save(), "a session keeps it");

            // time
            Same(Beats.SongMs(new SeqMore { StepMs = 100, Steps = 16, Song = "AAB" }, 2), 2400.0, "a song at double speed");
            Same(Math.Round(Beats.Bpm(125)), 120.0, "125 ms a step is 120 beats a minute");
            Same(Beats.StepOfTaps(new[] { 0, 500, 1010, 1500, 2000 }), 125.0, "tapping twice a second");
            Same(Math.Round(Beats.StepOfTaps(new[] { 0, 500, 1000, 3000, 3500 })), 125.0, "a pause between the taps doesn't count");
            Same(Beats.StepOfTaps(new[] { 0, 500 }), 0.0, "two taps say too little");
            var song = new SeqMore { Beat = true, StepMs = 100, Steps = 8, Song = "AB" };
            var pts = new List<ClickPoint> { new ClickPoint { Beat = "x...x---/x" }, new ClickPoint { Beat = "..x", Off = true }, new ClickPoint { Beat = "/.x", When = 3 }, new ClickPoint { Kind = 1, Vk = 65, Beat = "..x-" } };
            Same(string.Join(" ", Beats.Hits(pts, song).Select(h => h[0] + "@" + h[1] + "+" + h[2])), "0@0+0 3@200+200 0@400+400 0@800+0", "the song's hits");
            Same(SeqModel.RoundMs(pts, 100, 50, 1, song), 1650.0, "a round is the whole song, and the gap");
            List<string> notes;
            var mac = SeqToMacro.Convert(pts, 0, 100, false, out notes, 0, song, 1);
            Same(Logic.Check(mac, null).Count, 0, "it makes a macro that works");
            Same(mac.Where(s => s.Kind == StepKind.Wait).Sum(s => s.Ms) + mac.Where(s => s.Kind == StepKind.Click).Sum(s => s.Ms), 1600, "...as long as the song");
            Ok(mac.Count(s => s.Kind == StepKind.Click) == 3 && mac.Count(s => s.Kind == StepKind.Down) == 1 && mac.Count(s => s.Kind == StepKind.Up) == 1, "...with its clicks and its held key");
            var said = SeqInsight.Of(new List<ClickPoint> { new ClickPoint(), new ClickPoint { Beat = "/x" }, new ClickPoint { Beat = "x" } }, new Dictionary<int, SeqStat> { { 2, new SeqStat { Plays = 10, Late = 5 } } }, 5, new SeqMore { Beat = true });
            Ok(said.Any(x => x.Row == 0 && x.Text.Contains("nothing on its line")) && said.Any(x => x.Row == 1 && x.Text.Contains("doesn't use the pattern")) && said.Any(x => x.Row == 2 && x.Text.Contains("5 times out of 15")), "the report on a grid");
        }

        /// <summary>The way a sequence plays now, laid onto the grid: as long as before, and every click close to its time.</summary>
        static void BeatFrom()
        {
            var pts = new List<ClickPoint> { P(0, 0, 400), P(1, 1, 400), P(2, 2, 900) };
            var m = Beats.FromTiming(pts, 100, 0, 1, new SeqMore { Key = 5 });
            Same(m.Steps + " " + m.StepMs + " " + m.Song + " " + m.Key, "8 250 A 5", "0, 500 and 1000 of 2000 ms");
            Same(string.Join(" ", pts.Select(p => p.Beat)), "x ..x ....x", "...on steps 1, 3 and 5");
            var many = new List<ClickPoint> { P(0, 0), P(1, 1) };
            many[0].Times = 30;
            m = Beats.FromTiming(many, 100, 0, 1, null);
            Ok(Beats.Hits(many, m).Count == 31, "31 clicks stay 31: " + Beats.Hits(many, m).Count);
            var hold = new List<ClickPoint> { new ClickPoint { Style = 2, HoldMs = 900 }, P(1, 1, 900) };
            m = Beats.FromTiming(hold, 100, 0, 1, null);
            Ok(Beats.Hits(hold, m).Any(h => h[0] == 0 && h[2] >= 700), "a held click stays held: " + hold[0].Beat);
            Ok(Beats.FromTiming(new List<ClickPoint>(), 100, 0, 1, null).Beat, "an empty sequence");
            var dice = new Random(9);
            int off = 0, all = 0;
            for (int k = 0; k < 300; k++)
            {
                var l = Enumerable.Range(0, dice.Next(1, 12)).Select(i => P(i, i, dice.Next(0, 40) * 50)).ToList();
                foreach (var p in l) if (dice.Next(4) == 0) p.Times = dice.Next(1, 5);
                double was = SeqModel.RoundMs(l, 100, 0, 1);
                m = Beats.FromTiming(l, 100, 0, 1, null);
                double now = SeqModel.RoundMs(l, 100, 0, 1, m);
                was *= Math.Max(1, Math.Ceiling(160 / was));   // a very short round goes on it a few times
                if (Math.Abs(now - was) > was * 0.001 + 1) { Ok(false, "a round of " + was + " ms became " + now); break; }
                bool more;
                var want = SeqTools.Timeline(l, 100, 0, 1, 2000, out more);
                foreach (var h in Beats.Hits(l, m)) { all++; if (h[1] < SeqModel.RoundMs(l, 100, 0, 1) - m.StepMs * 1.01 && !want.Any(w => w.Row == (int)h[0] && h[1] >= w.At - m.StepMs * 0.51 && h[1] <= w.At + w.Act + m.StepMs * 0.51)) off++; }
                Ok(l.All(p => !p.Beat.Split('/').Skip(m.Song.Distinct().Count()).Any()), "only patterns the song plays");
            }
            Ok(off == 0 && all > 500, off + " of " + all + " clicks aren't on the step closest to their time (the last step takes what's after it too)");
        }

        static ClickPoint Lane(string beat) { return new ClickPoint { Kind = 1, Vk = F24, Beat = beat }; }
        static ClickJob BeatJob(double step, int steps, string song, params ClickPoint[] pts)
        {
            var j = SeqJob(pts);
            j.SeqMore = new SeqMore { Beat = true, StepMs = step, Steps = steps, Song = song };
            return j;
        }

        static void BeatRuns()
        {
            // on time: 4 songs of 16 steps of 50 ms are 3.2 seconds, with several points on a step
            var job = BeatJob(50, 16, "A", Lane("x...x...x...x"), Lane("..x...x...x...x"), Lane("x.......x"));
            job.MaxRounds = 4;
            var seen = new HashSet<int>();
            int t0 = Environment.TickCount;
            long n = RunFor(job, 9000, () => { var b = ClickEngine.Beat; if (b != null) seen.Add(b.Step); });
            int took = Environment.TickCount - t0;
            var st = ClickEngine.SeqStats;
            long late = st.Values.Sum(x => x.Late);
            Same(n + late, 40L, "4 songs of 10 hits");
            Ok(late <= 4, "...with hardly any left out: " + late);
            Ok(took > 3150 && took < 3500, "...take 3.2 seconds: " + took);
            Ok(seen.Count >= 12 && ClickEngine.Beat == null, "...and it says which step plays: " + seen.Count);

            // the song's patterns, and what isn't on the grid
            var side = Key(80); side.When = 3;
            var s0 = Key(); s0.When = 1; var e0 = Key(); e0.When = 2;
            job = BeatJob(60, 8, "AAB", Lane("x/"), Lane("/x.x.x"), side, s0, e0);
            job.MaxRounds = 2;
            RunFor(job, 9000);
            st = ClickEngine.SeqStats;
            Same(st[0].Plays + st[0].Late + " " + (st[1].Plays + st[1].Late) + " " + st[3].Plays + " " + st[4].Plays, "4 6 1 1", "A A B twice, with a start and an end");
            Ok(st[2].Plays > 15, "...and something alongside: " + st[2].Plays);

            // a slow one doesn't push the beat back
            var slow = Lane("x"); slow.Style = 2; slow.HoldMs = 100;
            job = BeatJob(40, 8, "A", new ClickPoint { Kind = 5, Text = new string(' ', 6), Beat = "x" }, Lane("....x.x"));
            job.MaxRounds = 6;
            t0 = Environment.TickCount;
            RunFor(job, 9000);
            took = Environment.TickCount - t0;
            Ok(took > 1880 && took < 2250, "6 songs of 320 ms, whatever is in them: " + took);

            // faster, only-if, every second round
            var ev = Lane("x"); ev.Every = 2;
            var no = Lane("x"); no.ColorMode = 4; no.Color = Math.Max(0, ClickEngine.ReadPixel(3, 3)); no.X = no.Y = 3; no.ColorTol = 255;
            job = BeatJob(100, 8, "A", Lane("x...x"), ev, no);
            job.SeqSpeed = 2; job.MaxRounds = 4;
            t0 = Environment.TickCount;
            RunFor(job, 9000);
            took = Environment.TickCount - t0;
            st = ClickEngine.SeqStats;
            Ok(st[0].Plays == 8 && st[1].Plays == 2 && st[2].Plays == 0 && st[2].Skips == 4, "every point's own rules: " + st[0].Plays + " " + st[1].Plays + " " + st[2].Skips);
            Ok(took > 1550 && took < 1850, "...at double speed: " + took);

            // changed while it plays
            var live = new List<ClickPoint> { Lane("x"), Lane("") };
            job = BeatJob(50, 8, "A", live.ToArray());
            job.RunForMs = 2400;
            bool changed = false;
            t0 = Environment.TickCount;
            RunFor(job, 5000, () => { if (changed || Environment.TickCount - t0 < 1000) return; changed = true; live[1].Beat = "..x...x"; ClickEngine.ChangeBeat(job.SeqMore, live); });
            st = ClickEngine.SeqStats;
            Ok(st.ContainsKey(1) && st[1].Plays >= 4 && st[1].Plays <= 8, "a point put on the grid while it plays: " + (st.ContainsKey(1) ? st[1].Plays : 0));

            // a sequence on the beat inside another one, and one a step starts
            var inner = new SavedSeq { Name = "In", Points = new List<ClickPoint> { Lane("x.x.x.x") }, More = new SeqMore { Beat = true, StepMs = 50, Steps = 8 } };
            SeqModel.Library = x => x == "In" ? inner : null;
            job = SeqJob(Key(50), new ClickPoint { Kind = 6, Text = "In", Times = 2 });
            job.MaxRounds = 2;
            t0 = Environment.TickCount;
            n = RunFor(job, 6000);
            took = Environment.TickCount - t0;
            Ok(n >= 17 && n <= 18 && took > 1650 && took < 2100, "a song inside a sequence: " + n + " in " + took);
            job = BeatJob(100, 8, "A", new ClickPoint { Kind = 6, Text = "In", Beat = "x" }, Lane("x.x.x.x"));
            job.MaxRounds = 2;
            n = RunFor(job, 6000);
            Ok(n >= 14 && n <= 16, "a step that starts a sequence: " + n);
            SeqModel.Library = null;

            // a combo on top: the sequence stands still, then goes on, and the grid keeps its beat
            var combo = new SavedSeq { Name = "Burst", Points = new List<ClickPoint> { Key(80), Key(80), Key(80), Key(80), Key(80) } };
            job = SeqJob(Key(80));
            job.MaxRounds = 20;
            bool asked = false, again = false; string name = null;
            t0 = Environment.TickCount;
            n = RunFor(job, 6000, () =>
            {
                name = name ?? ClickEngine.ComboName;
                if (asked && !again && ClickEngine.ComboName != null) again = ClickEngine.PlayCombo(combo);
                if (!asked && Environment.TickCount - t0 > 600) asked = ClickEngine.PlayCombo(combo);
            });
            took = Environment.TickCount - t0;
            Ok(n == 25 && ClickEngine.SeqStats[0].Plays == 20, "20 rounds and a combo of 5: " + n + " and " + ClickEngine.SeqStats[0].Plays);
            Ok(name == "Burst" && !again && ClickEngine.ComboName == null, "...one at a time: " + name);
            Ok(took > 2350 && took < 2900, "...that takes its own time: " + took);
            job = BeatJob(50, 8, "A", Lane("x.x.x.x"));
            job.MaxRounds = 6;
            asked = false;
            t0 = Environment.TickCount;
            RunFor(job, 6000, () => { if (!asked && Environment.TickCount - t0 > 700) asked = ClickEngine.PlayCombo(combo); });
            took = Environment.TickCount - t0;
            st = ClickEngine.SeqStats;
            Ok(took > 2350 && took < 2750 && st[0].Late >= 3 && st[0].Late <= 7, "the grid keeps its beat under a combo: " + took + " ms, " + st[0].Late + " left out");
            Ok(!ClickEngine.PlayCombo(combo), "nothing runs: no combo on top");

            // smart waits with nothing to see: the waits stay as they are
            job = SeqJob(Key(200), Key(200));
            job.SeqMore = new SeqMore { Smart = true };
            job.MaxRounds = 3;
            t0 = Environment.TickCount;
            n = RunFor(job, 6000);
            took = Environment.TickCount - t0;
            Ok(n == 6 && took > 1050 && took < 1500 && ClickEngine.SavedMs == 0, "smart waits for keys are normal waits: " + n + " in " + took);
        }
    }
}
