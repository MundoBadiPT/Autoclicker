using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace AC
{
    // Places: the map of a game's screens, how they're recognized, and finding a way.
    static partial class Checks
    {
        const string Game = "goto Shop limit 60s; playplace limit 30s; " +
            "place Menu when look 10,10 #FF0000 20,20 #00FF00; press A; end; place Shop when color 5,5 #FFFFFF; end; place Fight when image \"Boss\" and not at Menu; press F; end; place Island when hp > 1; end; " +
            "way Menu to Shop; click left at 10,10; end; way Menu to Fight limit 9s; click left at 20,20; end; way Fight to Menu; press Esc; wait 3s; end; way Fight to Shop; end; lost after 5s; press Esc; end";

        static void PlacesMap()
        {
            var st = M(Game);
            var m = Places.Read(st);
            Same(m.Places.Count + "/" + m.Ways.Count + "/" + (m.Lost >= 0), "4/4/True", "places, ways and Lost");
            Same(m.Ways.Count(w => w.ByItself), 1, "a way without steps happens by itself");
            Same(st[m.Ways[1].Row].Ms, 9000, "a way's time to arrive");
            Same(st[m.Lost].Ms, 5000, "Lost's time");

            // the text says the same thing when it's read again, and so does the settings file
            string t = MacroScript.ToText(st);
            Same(MacroScript.ToText(M(t)), t, "places as text");
            var again = Settings.ParseSteps(Settings.StepsText(st));
            Same(MacroScript.ToText(again), t, "places as they're saved");

            Func<string, string, string> route = (a, b) => { var r = Places.Route(m, m.Find(a), m.Find(b)); return r == null ? "none" : string.Join(",", r.Select(w => m.Places[w.To].Name)); };
            Same(route("Menu", "Shop"), "Shop", "one way");
            Same(route("Fight", "Shop"), "Menu,Shop", "around, rather than wait for a screen that changes by itself");
            Same(route("Shop", "Menu"), "none", "no way back");
            Same(route("Menu", "Menu"), "", "already there");
            var direct = m.Ways[0];
            Ok(Places.Cost(direct, new Places.Stat { Ok = 1, Fail = 9, Ms = 1000 }, 0) > Places.Cost(direct, new Places.Stat { Ok = 9, Fail = 1, Ms = 9000 }, 0), "a way that often fails costs more");
            Ok(Places.Cost(direct, null, 1) > Places.Cost(direct, null, 0) + 10000, "a way that just failed costs a lot more");

            Func<IList<MacroStep>, List<LogicProblem>> check = x => Logic.Check(x, new string[0]);
            var probs = check(st);
            Ok(!probs.Any(p => p.Error), "no broken steps: " + string.Join("; ", probs.Where(p => p.Error).Select(p => p.Text)));
            Ok(probs.Any(p => p.Text.Contains("no way leads to \"Shop\" from Island")), "it says which place is cut off");
            Ok(check(M("goto Nowhere; place A when at Gone; end; way A to B; end; place C; end; if at Home; stop; end")).Count(p => p.Error) >= 4, "it finds places that don't exist and ones nothing recognizes");
            Ok(check(M("call Heal; place Heal when yes; end")).Any(p => p.Error), "Call doesn't run a place");

            Same(Places.Rename(st, "menu", "Main menu"), 4, "renamed everywhere");
            m = Places.Read(st);
            Same(m.Find("Main menu") >= 0 && m.Find("Menu") < 0 && m.Ways.Count == 4, true, "the ways still fit after renaming");
            Ok(st.Any(s => Places.IsPlace(s) && s.Goto.Contains("at \"Main menu\"")), "a place's own check is renamed too");
            Same(Places.RowsOf(st, "Fight").Count, 3 + 3 + 4 + 2, "a place's rows and its ways");
            Same(Places.Clean("  My > \"big\"  shop "), "My big shop", "a name without > and quotes");

            // moving the spots
            Same(Logic.MoveSpots("look 10,10 #FF0000 20,20 #00FF00", (x, y) => new Point(x + 5, y * 2)), "look 15,20 #FF0000 25,40 #00FF00", "a look moves along");
            Same(Logic.MoveSpots("hp > 3", (x, y) => new Point(0, 0)), "hp > 3", "a check without spots stays");

            var at = Places.Layout(st, m);
            Ok(at.All(p => p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1) && at.Distinct().Count() == at.Length, "every place has its own spot on the map");
            st[m.Places[0].Row].Ms2 = 501; st[m.Places[0].Row].Target = 251;
            Same(Places.Layout(st, m)[0], new PointF(0.5f, 0.25f), "a place you dragged stays there");
            FlowGraph.Build(st, null);
        }

        static Places.Shot Screen(int w, int h, Action<Graphics> draw)
        {
            using (var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(b)) draw(g);
                return Places.Shot.Of(b, new Rectangle(100, 50, w, h));
            }
        }

        static void Fill(Graphics g, int rgb, int x, int y, int w, int h) { using (var b = new SolidBrush(Color.FromArgb(255, Color.FromArgb(rgb)))) g.FillRectangle(b, x, y, w, h); }

        static void PlacesLooks()
        {
            Func<int, int, Places.Shot> menu = (k, hp) => Screen(800, 600, g => { Fill(g, 0x203040, 0, 0, 800, 600); Fill(g, 0xFF8800, 250, 100, 300, 80); Fill(g, 0x30A050, 250, 250, 300, 80); Fill(g, 0xFFFFFF, 20, 20, hp, 20); Fill(g, 0xFF00FF, 600 + k * 40, 480, 60, 60); });
            Func<Places.Shot> shop = () => Screen(800, 600, g => { Fill(g, 0x203040, 0, 0, 800, 600); Fill(g, 0xFF8800, 250, 100, 300, 80); Fill(g, 0x5060C0, 60, 240, 680, 300); });
            int same; string why;
            var a = new[] { menu(0, 200), menu(1, 200), menu(2, 200) };
            string look = Places.FindLook(a, new[] { new Point(500, 350) }, new Places.Shot[0], out same, out why);
            Ok(look != null, "a look is found: " + why);
            Ok(same == -1, "nothing to mix it up with");
            Cond c; string err;
            Ok(Logic.TryParseCond(look, out c, out err) && c.Pts.Length == Places.LookSpots * 3, "it can be read: " + err);
            Same(Places.Matches(look, menu(3, 120)), true, "the same screen with something moving");
            Same(Places.Matches(look, Screen(800, 600, g => Fill(g, 0x203040, 0, 0, 800, 600))), false, "an empty screen");
            Ok(Enumerable.Range(0, 12).All(i => !(Math.Abs(c.Pts[i * 3] - 500) < 60 && Math.Abs(c.Pts[i * 3 + 1] - 350) < 60)), "it stays away from the mouse");
            string s1 = Places.FindLook(new[] { shop() }, null, new[] { a[0] }, out same, out why);
            Same(same, -1, "the shop can be told from the menu");
            Same(Places.Matches(s1, shop()) + " " + Places.Matches(s1, menu(1, 90)), "True False", "the shop's look");
            Places.FindLook(new[] { menu(0, 200) }, null, new[] { shop(), menu(0, 200) }, out same, out why);
            Same(same, 1, "it says which place it can't be told from");
            var rnd = new Random(1);
            Ok(Places.FindLook(new[] { Noise(rnd), Noise(rnd) }, null, null, out same, out why) == null && why != null, "a screen where everything moves has no look");
            // spots behind Autoclicker's own window
            Same(Places.LookTrue(c.Pts, (x, y) => x > 500 ? Places.Covered : a[0].At(x - 100, y - 50)), true, "a covered part doesn't matter");
            Same(Places.LookTrue(c.Pts, (x, y) => Places.Covered), false, "a covered screen isn't recognized");
        }

        static Places.Shot Noise(Random r)
        {
            var s = new Places.Shot { Area = new Rectangle(0, 0, 200, 200), Px = new int[40000] };
            for (int i = 0; i < s.Px.Length; i++) s.Px[i] = r.Next(0x1000000);
            return s;
        }

        static MacroRecorder.Ev Ev(int t, int vk, bool down) { return new MacroRecorder.Ev { T = t, Vk = vk, Down = down }; }
        static void Tap(List<MacroRecorder.Ev> l, int t, int vk) { l.Add(Ev(t, vk, true)); l.Add(Ev(t + 50, vk, false)); }

        static void PlacesLearn()
        {
            // on Menu: A, B, then C leads to the shop; there D, then E leads back; the menu then changes to a fight by itself
            var evs = new List<MacroRecorder.Ev>();
            Tap(evs, 300, 65); Tap(evs, 900, 66); Tap(evs, 1500, 67); Tap(evs, 3000, 68); Tap(evs, 4000, 69); Tap(evs, 4350, 70);
            var seen = new List<Places.Seen>();
            for (int t = 0; t <= 20000; t += 100)
                seen.Add(new Places.Seen { T = t, Name = t <= 1600 ? "Menu" : t < 2000 ? null : t <= 4100 ? "Shop" : t < 4600 ? null : t < 15000 ? "Menu" : "Fight" });
            var l = Places.Learn(evs, seen);
            Same(string.Join(" ", l.Ways.Select(w => w.From + ">" + w.To + ":" + string.Concat(w.Steps.Where(s => s.Kind == StepKind.Press).Select(s => (char)s.Vk)))), "Menu>Shop:C Shop>Menu:EF Menu>Fight:", "the ways it learned");
            Same(string.Join(" ", l.Jobs.Select(j => j.Key + ":" + string.Concat(j.Value.Where(s => s.Kind == StepKind.Press).Select(s => (char)s.Vk)))), "Menu:AB Shop:D", "what was done on each place");
            var st = new List<MacroStep>();
            foreach (var n in new[] { "Menu", "Shop", "Fight" }) st.AddRange(Places.NewPlace(n, "yes"));
            string said = Places.Merge(st, l, 500);
            var m = Places.Read(st);
            Same(m.Ways.Count + " " + Places.IsMap(st[0]) + " " + Logic.Inside(st, Logic.Build(st), m.Places[0].Row), "3 True 3", "put in the macro (" + said + ")");
            int was = st.Count;
            Places.Merge(st, l, 500);
            Same(st.Count, was, "learning the same again adds nothing");
            Ok(!Logic.Check(st, new string[0]).Any(p => p.Error), "the macro it makes is fine");
            var quick = new Places.Stat { Ok = 2, Ms = 1400 };
            Same(Places.Patience(m.Ways[0], 0, null) + " " + Places.Patience(m.Ways[0], 0, quick) + " " + Places.Patience(m.Ways[0], 20000, quick), "8000 3000 20000", "how long it waits for a place");
            // the last hit wins the fight: the way is "again until it's there", and what came before it on the place stays there
            evs.Clear(); seen.Clear();
            Tap(evs, 300, 65);
            for (int k = 0; k < 5; k++) Tap(evs, 1000 + k * 300, 66);
            for (int t = 0; t <= 5000; t += 100) seen.Add(new Places.Seen { T = t, Name = t <= 2300 ? "Fight" : t < 2700 ? null : "Win" });
            l = Places.Learn(evs, seen);
            Same(MacroScript.ToText(l.Ways[0].Steps).Replace("\r\n", "; "), "until at \"Win\" limit 8000ms; press B; wait 300ms; end; ".Replace("; press", ";     press").Replace("; wait", ";     wait"), "a way that takes a few tries");
            Same(l.Jobs.Count + " " + l.Jobs["Fight"].Count(s => s.Kind == StepKind.Press) + " " + l.Jobs["Fight"].Last().Text, "1 1 Win", "the tries aren't what you do on the place, getting to the next one is");
            var tight = st.Take(1).ToList();
            foreach (var n in new[] { "Menu", "Shop" }) tight.AddRange(Places.NewPlace(n, "yes"));
            Ok(Places.Merge(tight, l, 6).Contains("didn't fit"), "it says when the macro is full");
        }

        static void PlacesGhost()
        {
            var st = M(Game).ToArray();
            var f = FlowForecast.Run(st, O());
            Ok(f.Rounds > 100 && f.StuckAt < 0, "a macro with places plays in the ghost (" + f.Rounds + " rounds)");
            Ok(f.Stats.Runs[Places.Read(st).Ways[0].Row + 1] > 0, "it takes the ways");
            // the real thing, told by a variable: a broken shortcut, then around
            st = M("set p = 0; goto C; place A when p = 0; end; place B when p = 1; end; place C when p = 2; end; way A to C limit 20ms; set tried++; end; way A to B; set p = 1; end; way B to C; set p = 2; set done = 1; end").ToArray();
            ClickEngine.ForgetWays();
            ClickEngine.Start(new ClickJob { Mode = 4, Steps = st, SlotSteps = new MacroStep[Settings.SlotCount][], MacroSpeed = 1, MaxRounds = 2, StartDelayMs = 0 });
            int t0 = Environment.TickCount;
            while (ClickEngine.IsRunning && Environment.TickCount - t0 < 5000) System.Threading.Thread.Sleep(5);
            ClickEngine.Stop();
            double v;
            ClickEngine.VarsNow.TryGetValue("done", out v); Same(v, 1.0, "it got there another way");
            ClickEngine.VarsNow.TryGetValue("tried", out v); Same(v, 1.0, "it tries a broken way once, then remembers");
            var m = Places.Read(st);
            Same(ClickEngine.WayStat(m, m.Ways[0]).Percent + " " + ClickEngine.WayStat(m, m.Ways[1]).Ok, "0 2", "how the ways did");
            // kept in a file
            string file = System.IO.Path.GetTempFileName();
            ClickEngine.SaveWays(file);
            ClickEngine.ForgetWays();
            ClickEngine.LoadWays(file);
            System.IO.File.Delete(file);
            Same(ClickEngine.WayStat(m, m.Ways[0]).Percent + " " + ClickEngine.WayStat(m, m.Ways[1]).Ok, "0 2", "what it learned is kept in a file");
            ClickEngine.ForgetWays(m);
            Ok(ClickEngine.WayStat(m, m.Ways[1]) == null, "and can be forgotten");
        }

        static Dictionary<string, double> Played(MacroStep[] st, int rounds, int longest = 5000)
        {
            ClickEngine.Start(new ClickJob { Mode = 4, Steps = st, SlotSteps = new MacroStep[Settings.SlotCount][], MacroSpeed = 1, MaxRounds = rounds, StartDelayMs = 0 });
            int t0 = Environment.TickCount;
            while (ClickEngine.IsRunning && Environment.TickCount - t0 < longest) System.Threading.Thread.Sleep(5);
            ClickEngine.Stop();
            while (ClickEngine.IsRunning) System.Threading.Thread.Sleep(5);
            return new Dictionary<string, double>(ClickEngine.VarsNow, StringComparer.OrdinalIgnoreCase);
        }

        static void PlacesMore()
        {
            // the words
            const string map = "playmap limit 60s; place Shop every 5m when p = 1; set shop++; end; place Fight when p = 2; set fight++; end; place Menu when p = 0; end; place Bank never when p = 3; set bank++; end; " +
                "way Menu to Shop; set p = 1; end; way Shop to Menu; set p = 0; end; way Menu to Fight; set p = 2; end; way Fight to Menu; set p = 0; end; popup \"Daily gift\" when gift = 1; set gift = 0; set closed++; end; lost; set p = 0; end";
            var st = M(map);
            string t = MacroScript.ToText(st);
            Same(MacroScript.ToText(M(t)), t, "the map's steps as text");
            Same(MacroScript.ToText(Settings.ParseSteps(Settings.StepsText(st))), t, "and as they're saved");
            var m = Places.Read(st);
            Same(string.Join(" ", m.Places.Select(p => p.Name + ":" + (p.Auto ? p.Every / 1000 : -1))) + " " + m.Pops.Count, "Shop:300 Fight:0 Menu:-1 Bank:-1 1", "how often each place gets its turn");
            Ok(!Logic.Check(st, new string[0]).Any(p => p.Error), "no broken steps: " + string.Join("; ", Logic.Check(st, new string[0]).Select(p => p.Text)));
            Ok(Logic.Check(M("playmap; place A when p = 1; end"), new string[0]).Any(p => p.Error), "Play the map needs a place with steps");
            Ok(Logic.Check(M("popup A; end"), new string[0]).Any(p => p.Error), "a pop-up needs a check");
            FlowGraph.Build(st, null);

            // whose turn
            var last = new Dictionary<string, double>();
            double now = 0, wait, d;
            var turns = new List<string>();
            for (int k = 0; k < 8; k++)
            {
                int i = Places.NextUp(m, p => last.TryGetValue(p.Name, out d) ? d : -1, now, out wait);
                turns.Add(m.Places[i].Name[0].ToString()); last[m.Places[i].Name] = now; now += 100000;
            }
            Same(string.Concat(turns), "SFFSFFSF", "a timed place comes when it's due, the others fill the time");
            st[m.Places[1].Row].Count = 1;
            m = Places.Read(st);
            Same(Places.NextUp(m, p => now, now + 60000, out wait) + " " + wait, "-1 240000", "nothing to do until the timer is done");
            st[m.Places[1].Row].Count = 0;

            // for real
            ClickEngine.ForgetWays();
            var v = Played(M(map).ToArray(), 6);
            Same(v["shop"] + " " + v["fight"] + " " + v.ContainsKey("bank"), "1 5 False", "Play the map plays the right places");
            Same(ClickEngine.VisitsOf("Fight").Count, 5, "it counts the visits");
            v = Played(M("set gift = 1; set a++; wait 800ms; set b++; popup Gift when gift = 1; set gift = 0; set closed++; end").ToArray(), 1);
            Same(v["closed"] + " " + v["a"] + " " + v["b"], "1 1 1", "a pop-up is closed between two steps, then it goes on");
            v = Played(M("set p = 9; goto A limit 3s; set done = 1; place A when p = 1; end; popup Gift when p = 9; set p = 0; set closed++; end; place B when p = 0; end; way B to A; set p = 1; end").ToArray(), 1);
            Same(v["closed"] + " " + v["done"] + " " + v["p"], "1 1 1", "a pop-up in the way of Go to");
            int t0 = Environment.TickCount;
            v = Played(M("loop 20; set a++; wait 100ms; end; popup Stuck when yes; set tries++; end").ToArray(), 1);
            Ok(v["a"] == 20 && v["tries"] >= 2 && v["tries"] <= 4, "a pop-up that doesn't close can't hold it up (" + v["tries"] + " tries)");
            v = Played(M("try; goto A limit 3s; iffails; set bad = 1; end; place A when p = 1; end; place B when p = 0; end; way B to A; set p = 1; end; popup Gift when g = 0; set g = 1; waituntil no limit 1ms; end; set never = 1; end").ToArray(), 1);
            Ok(!v.ContainsKey("bad") && v["p"] == 1, "a pop-up that can't be closed isn't the macro's fault");

            // testing the ways: one works, one doesn't, one leads to a place that has no other way in
            int met = 0;
            ClickEngine.MetScreen = () => met++;
            var ways = M("place A when p = 0; end; place B when p = 1; end; place C when p = 2; end; way A to B; set p = 1; end; way B to A; set p = 0; end; way A to C limit 20ms; set x++; end; way C to A; set p = 0; end");
            ways.InsertRange(0, new[] { new MacroStep { Kind = StepKind.Call, X = Places.TestCall }, new MacroStep { Kind = StepKind.Jump, Button = (int)JumpType.Stop } });
            ClickEngine.TestSaid = "";
            v = Played(ways.ToArray(), 1);
            Same(ClickEngine.TestSaid, "2 of 4 ways work. Didn't arrive: A \u2192 C. 1 not tried: nothing leads to C", "testing the ways");
            Same(v["x"], 2.0, "a way that doesn't arrive is tried twice");
            Same(met, 0, "it knew every screen");
            Played(M("set p = 9; goto A limit 400ms; place A when p = 1; end; lost after 100ms; set l++; end").ToArray(), 1);
            Ok(met >= 1, "a screen it doesn't know is shown to the app");
            ClickEngine.MetScreen = null;

            // copying the map
            var to = M("press A; place Shop when p = 7; end");
            Same(Places.CopyMap(M(map), to, 500), 9, "copied to another macro");
            m = Places.Read(to);
            Same(m.Places.Count + " " + m.Ways.Count + " " + m.Pops.Count + " " + (m.Lost > 0) + " " + m.Places.Any(p => p.Auto) + " " + m.Places[0].Check, "4 4 1 True False p = 7", "without what's done there, and what it had stays");
            Same(Places.CopyMap(M(map), to, 500), 0, "only once");
            Same(Places.CopyMap(M(map), M("press A"), 10), -1, "it says when it doesn't fit");

            // the ghost plays it too
            var f = FlowForecast.Run(M(map).ToArray(), O());
            Ok(f.Rounds > 100 && f.StuckAt < 0, "the ghost plays the map (" + f.Rounds + " rounds)");
            var part = Screen(400, 300, g => { Fill(g, 0x203040, 0, 0, 400, 300); Fill(g, 0xFF8800, 50, 50, 100, 80); });
            Same(part.Crop(new Rectangle(150, 100, 60, 60)).At(0, 0) + " " + (part.Crop(new Rectangle(90, 100, 60, 60)) == null), 0xFF8800 + " True", "a part of a picture");
        }
    }
}
