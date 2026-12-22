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
            Same(m.Ways.Count + " " + Places.IsHere(st[0]) + " " + Logic.Inside(st, Logic.Build(st), m.Places[0].Row), "3 True 3", "put in the macro (" + said + ")");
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
            Same(l.Jobs.Count + " " + l.Jobs["Fight"].Count(s => s.Kind == StepKind.Press), "1 1", "the tries aren't what you do on the place");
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
        }
    }
}
