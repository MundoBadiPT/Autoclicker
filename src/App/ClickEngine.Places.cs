using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AC
{
    // Runs "Go to" and "Play the place I'm at" (see Places.cs): looks which place is on the screen, picks the fastest way,
    // plays its steps and looks again. FlowSim plays the same rules for the ghost run: change both together.
    static partial class ClickEngine
    {
        /// <summary>A trip of one Go to (or Play this place) step, kept while the steps of a way or of Lost run.</summary>
        class Nav
        {
            public bool Back;             // the steps it started are done: carry on with the trip
            public long StartMs, WayMs;   // the trip's start, and the start of the way it's on
            public long LookMs;           // the way's steps ended: it should arrive soon
            public Places.Way Way;        // the way it's on (null: none)
            public bool Failed;           // one of the way's steps failed
            public readonly Dictionary<int, int> Fails = new Dictionary<int, int>();   // way (its row) -> times it didn't arrive on this trip
            public int Ways, Losts;
            public long UnknownMs = -1;   // since when no place is recognized
            public long NoWayMs = -1; public int NoWayAt;
            public int Other = -1, OtherSeen;
        }

        [ThreadStatic] static Dictionary<MacroStep, Nav> navs;
        [ThreadStatic] static Dictionary<MacroStep[], Places.Map> maps;
        [ThreadStatic] static MacroStep[] placeSteps;   // the macro playing now (for at "Shop")
        [ThreadStatic] static Places.Shot snap;         // the screen while it works out where it is (reading pixels one by one is slow)
        [ThreadStatic] static int atDepth;

        /// <summary>What a run knows about where it is, for the map.</summary>
        public class PlaceState
        {
            public string Here = "", Goal = "";                    // the place on the screen ("" unknown), where it's going ("" nowhere)
            public string Way = "";                               // the way it's on ("Menu > Shop")
            public List<string> Route = new List<string>();       // the ways it plans to take
        }
        static PlaceState placeNow = new PlaceState();
        static readonly Dictionary<string, Places.Stat> wayStats = new Dictionary<string, Places.Stat>(StringComparer.OrdinalIgnoreCase);
        static int placeVersion;
        /// <summary>Changes when the run is on another place or a way has a new result.</summary>
        public static int PlaceVersion { get { return Volatile.Read(ref placeVersion); } }
        /// <summary>Where the run is now. Don't change it.</summary>
        public static PlaceState PlaceNow { get { lock (liveLock) return placeNow; } }

        static string StatKey(Places.Map m, Places.Way w)
        {
            var a = m.Places[w.From]; var b = m.Places[w.To];
            return a.Name + "=" + a.Check + ">" + b.Name + "=" + b.Check;   // another look or picture: another place
        }

        /// <summary>How often a way arrived since Autoclicker was opened, or null when it was never used.</summary>
        public static Places.Stat WayStat(Places.Map m, Places.Way w)
        {
            lock (liveLock) { Places.Stat s; return wayStats.TryGetValue(StatKey(m, w), out s) ? s.Clone() : null; }
        }

        public static void ForgetWays() { lock (liveLock) wayStats.Clear(); Interlocked.Increment(ref placeVersion); }

        static void WayDone(Places.Map m, Places.Way w, bool ok, double ms)
        {
            lock (liveLock)
            {
                Places.Stat s;
                string k = StatKey(m, w);
                if (!wayStats.TryGetValue(k, out s)) wayStats[k] = s = new Places.Stat();
                if (ok) { s.Ok++; s.Ms += ms; } else s.Fail++;
            }
            Interlocked.Increment(ref placeVersion);
        }

        static void ShowPlace(string here, string goal, string way, IEnumerable<string> route)
        {
            if (!liveTop || !Mine) return;
            var p = new PlaceState { Here = here ?? "", Goal = goal ?? "", Way = way ?? "", Route = route == null ? new List<string>() : route.ToList() };
            lock (liveLock)
            {
                var o = placeNow;
                if (o.Here == p.Here && o.Goal == p.Goal && o.Way == p.Way && o.Route.SequenceEqual(p.Route)) return;
                placeNow = p;
            }
            Interlocked.Increment(ref placeVersion);
        }

        static void ResetPlaces()
        {
            navs = null; maps = null; snap = null; atDepth = 0;
            lock (liveLock) placeNow = new PlaceState();
            Interlocked.Increment(ref placeVersion);
        }

        static Places.Map MapOf(MacroStep[] steps)
        {
            if (maps == null) maps = new Dictionary<MacroStep[], Places.Map>();
            Places.Map m;
            if (!maps.TryGetValue(steps, out m)) maps[steps] = m = Places.Read(steps, ShapeOf(steps));
            return m;
        }

        // ---- where am I?

        /// <summary>Takes one picture of all the spots the places are recognized by.</summary>
        static Places.Shot SnapFor(Places.Map m)
        {
            int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue, n = 0;
            Action<int, int> add = (x, y) => { var p = Follow(x, y); l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y); n++; };
            Action<Cond> walk = null;
            walk = c =>
            {
                foreach (var k in c.Kids) walk(k);
                if (c.Kind != Cond.Op.Check) return;
                if (c.What == Cond.K.Color) add(c.X, c.Y);
                if (c.What == Cond.K.Look) for (int k = 0; k + 2 < c.Pts.Length; k += 3) add(c.Pts[k], c.Pts[k + 1]);
            };
            foreach (var p in m.Places) { var c = CondOf(p.Check); if (c != null) walk(c); }
            if (n < 3) return null;
            var area = Rectangle.Intersect(Rectangle.FromLTRB(l, t, r + 1, b + 1), System.Windows.Forms.SystemInformation.VirtualScreen);
            if (area.Width < 1 || area.Height < 1 || (long)area.Width * area.Height > 40000000) return null;
            try { return Places.Shot.Take(area); }
            catch { return null; }   // it reads the spots one by one then
        }

        /// <summary>
        /// The place that's on the screen now, or -1. The one it's looking for is tried first: two places can look alike.
        /// </summary>
        static int Where(Places.Map m, ClickJob job, int first, int second = -1)
        {
            if (env == null || env.Job != job) env = new Env { Job = job };
            var old = snap;
            snap = SnapFor(m);
            try
            {
                if (first >= 0 && PlaceTrue(m, first)) return first;
                if (second >= 0 && second != first && PlaceTrue(m, second)) return second;
                for (int i = 0; i < m.Places.Count; i++) if (i != first && i != second && PlaceTrue(m, i)) return i;
                return -1;
            }
            finally { snap = old; }
        }

        static bool PlaceTrue(Places.Map m, int i)
        {
            var c = CondOf(m.Places[i].Check);
            if (c == null || atDepth > 4) return false;   // places that look for each other
            atDepth++;
            try { return Logic.Eval(c, env); }
            finally { atDepth--; }
        }

        static bool AtPlace(string name)
        {
            if (placeSteps == null) return false;
            var m = MapOf(placeSteps);
            int i = m.Find(name);
            if (i < 0) return false;
            var old = snap;
            if (snap == null) snap = SnapFor(new Places.Map { Places = { m.Places[i] } });
            try { return PlaceTrue(m, i); }
            finally { snap = old; }
        }

        static readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        /// <summary>One of Autoclicker's windows is over this spot (the main window, the map).</summary>
        static bool OwnAt(Point p)
        {
            uint pid;
            IntPtr h = WindowFromPoint(p);
            return h != IntPtr.Zero && GetWindowThreadProcessId(h, out pid) != 0 && pid == ownPid;
        }

        /// <summary>A screen spot's color: -1 when it can't be read, Places.Covered when Autoclicker's own window is over it.</summary>
        static int SpotColor(int x, int y)
        {
            var p = Follow(x, y);
            if (bgHwnd == IntPtr.Zero && OwnAt(p)) return Places.Covered;
            var s = snap;
            if (s != null && s.Area.Contains(p)) return s.At(p.X - s.Area.X, p.Y - s.Area.Y);
            return ReadPixel(p.X, p.Y);
        }

        /// <summary>Which place of these steps is on the screen right now, on this thread (the map, while nothing runs). "" when none.</summary>
        public static string WhereNow(MacroStep[] steps, Dictionary<string, Template> images, int level)
        {
            var oldVars = vars; var oldFinder = stepFinder; var oldEnv = env; var oldSteps = placeSteps; var oldMaps = maps; var oldShapes = shapes;
            vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            maps = null; shapes = null; placeSteps = steps;
            var m = MapOf(steps);
            bool pics = m.Places.Any(p => Logic.CondPictures(p.Check).Any());
            try
            {
                if (pics) stepFinder = new ImageFinder();
                var job = new ClickJob { StepImages = images, StepArea = System.Windows.Forms.SystemInformation.VirtualScreen, MatchLevel = level };
                int at = Where(m, job, -1);
                return at < 0 ? "" : m.Places[at].Name;
            }
            catch { return ""; }
            finally
            {
                if (pics && stepFinder != null) stepFinder.Dispose();
                stepFinder = oldFinder; vars = oldVars; env = oldEnv; placeSteps = oldSteps; maps = oldMaps; shapes = oldShapes;
            }
        }

        // ---- the trip

        static Nav NavOf(MacroStep s)
        {
            if (navs == null) navs = new Dictionary<MacroStep, Nav>();
            Nav v;
            if (!navs.TryGetValue(s, out v) || !v.Back) navs[s] = v = new Nav { StartMs = runSw.ElapsedMilliseconds, LookMs = runSw.ElapsedMilliseconds };
            v.Back = false;
            return v;
        }

        /// <summary>The steps of a way or of Lost ended: the Go to that started them carries on.</summary>
        static void NavBack(BFrame f, bool failed)
        {
            if (f.Nav == null) return;
            f.Nav.Back = true;
            f.Nav.Failed = failed;
            f.Nav.LookMs = runSw.ElapsedMilliseconds;
        }

        static int NavFail(int i, string title, string why)
        {
            Decide(i, title + ": " + why);
            Chip(i, "failed");
            ShowPlace(PlaceNow.Here, "", "", null);
            stepFailed = true;
            return i + 1;
        }

        /// <summary>No place is recognized: waits, or starts the Lost steps (gives their first row), or -2 when nothing helps.</summary>
        static int LostStep(MacroStep[] steps, int i, List<BFrame> bs, Places.Map m, Nav v, int limit, string title)
        {
            long now = runSw.ElapsedMilliseconds;
            if (v.UnknownMs < 0) v.UnknownMs = now;
            long gone = now - v.UnknownMs;
            Chip(i, "looking");
            stepNote = "it doesn't know this screen";
            bool help = m.Lost >= 0 && v.Losts < Places.LostMax && bs.Count(f => f.Return >= 0) < 30;
            if (help && gone >= (steps[m.Lost].Ms > 0 ? steps[m.Lost].Ms : Places.LostMs))
            {
                v.Losts++;
                v.UnknownMs = -1;
                bs.Add(new BFrame { Op = m.Lost, Type = BlockType.Action, Return = i, Nav = v });
                Decide(i, title + ": it doesn't know this screen, ran Lost");
                Chip(m.Lost, "ran " + v.Losts + "\u00D7");
                return m.Lost + 1;
            }
            return !help && limit <= 0 && gone >= Places.GoLimit ? -2 : -1;
        }

        static int RunGo(MacroStep[] steps, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            var m = MapOf(steps);
            int goal = m.Find(s.Text);
            if (goal < 0) { stepNote = "there's no place called \"" + (s.Text ?? "").Trim() + "\""; stepFailed = true; return i + 1; }
            string name = m.Places[goal].Name, title = "Go to " + name;
            var v = NavOf(s);
            while (running && !TimeUp() && !IdleCut())
            {
                PauseGate(rel, press);
                if (!running) break;
                int here = Where(m, job, v.Way != null ? v.Way.To : goal, goal);
                long now = runSw.ElapsedMilliseconds;
                if (here != goal && s.Ms > 0 && now - v.StartMs >= s.Ms) return NavFail(i, title, "the time limit passed");
                if (v.Way != null)
                {
                    var w = v.Way;
                    string to = m.Places[w.To].Name;
                    if (here == w.To) { WayDone(m, w, true, now - v.WayMs); Chip(w.Row, "arrived"); v.Way = null; }
                    else
                    {
                        if (here >= 0 && here != w.From)
                        {
                            // another place: look a few times, a screen in between may flash by
                            if (v.Other != here) { v.Other = here; v.OtherSeen = 0; }
                            if (++v.OtherSeen < 3 || now - v.LookMs < 400) { SleepI(60, rel, press); continue; }
                            Decide(w.Row, "Way to " + to + ": it led to " + m.Places[here].Name + " instead");
                        }
                        else
                        {
                            v.Other = -1;
                            int wait = w.ByItself ? Math.Max(steps[w.Row].Ms, Places.GoLimit) : steps[w.Row].Ms > 0 ? steps[w.Row].Ms : Places.ArriveMs;
                            if (v.Failed) wait = Math.Min(wait, 1500);
                            if (now - v.LookMs < wait)
                            {
                                Chip(i, w.ByItself ? "waiting for " + to : "arriving at " + to);
                                stepNote = "waiting for " + to;
                                SleepI(60, rel, press);
                                continue;
                            }
                            Decide(w.Row, "Way to " + to + ": it didn't arrive");
                        }
                        WayDone(m, w, false, 0);
                        Chip(w.Row, "didn't arrive");
                        int f;
                        v.Fails.TryGetValue(w.Row, out f);
                        v.Fails[w.Row] = f + 1;
                        v.Way = null;
                    }
                }
                if (here == goal)
                {
                    Decide(i, title + ": " + (v.Ways == 0 ? "already there" : "arrived in " + Logic.TimeText((int)(now - v.StartMs)) + ", " + v.Ways + (v.Ways == 1 ? " way" : " ways")));
                    Chip(i, "arrived");
                    ShowPlace(name, "", "", null);
                    return i + 1;
                }
                if (here < 0)
                {
                    ShowPlace("", name, "", null);
                    int l = LostStep(steps, i, bs, m, v, s.Ms, title);
                    if (l >= 0) return l;
                    if (l == -2) return NavFail(i, title, "it doesn't know this screen");
                    SleepI(80, rel, press);
                    continue;
                }
                v.UnknownMs = -1;
                var path = Places.Route(m, here, goal, w => { int f; v.Fails.TryGetValue(w.Row, out f); return Places.Cost(w, WayStat(m, w), f); });
                if (path == null)
                {
                    // it may be a screen that goes away by itself
                    if (v.NoWayMs < 0 || v.NoWayAt != here) { v.NoWayMs = now; v.NoWayAt = here; }
                    if (now - v.NoWayMs >= Places.NoWayMs) return NavFail(i, title, "no way leads there from " + m.Places[here].Name);
                    ShowPlace(m.Places[here].Name, name, "", null);
                    Chip(i, "no way from " + m.Places[here].Name);
                    SleepI(80, rel, press);
                    continue;
                }
                v.NoWayMs = -1;
                var go = path[0];
                int bad;
                if (v.Fails.TryGetValue(go.Row, out bad) && bad >= Places.WayTries) return NavFail(i, title, "the way from " + m.Places[here].Name + " to " + m.Places[go.To].Name + " doesn't work");
                if (v.Ways >= Places.WaysMax || bs.Count(f => f.Return >= 0) >= 30) return NavFail(i, title, "it kept going round");
                v.Way = go; v.WayMs = now; v.LookMs = now; v.Failed = false; v.Other = -1; v.Ways++;
                ShowPlace(m.Places[here].Name, name, WayName(m, go), path.Select(w => WayName(m, w)));
                Decide(i, title + ": from " + m.Places[here].Name + (go.To == goal ? "" : " by " + m.Places[go.To].Name));
                Chip(i, m.Places[here].Name + " \u2192 " + m.Places[go.To].Name);
                Chip(go.Row, "on it");
                if (go.ByItself) continue;
                bs.Add(new BFrame { Op = go.Row, Type = BlockType.Action, Return = i, Nav = v });
                return go.Row + 1;
            }
            return i;   // stopped, or you came back and the When idle around it starts over
        }

        static string WayName(Places.Map m, Places.Way w) { return Places.WayText(m.Places[w.From].Name, m.Places[w.To].Name); }

        static int RunHere(MacroStep[] steps, Shape sh, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            var m = MapOf(steps);
            if (m.Places.Count == 0) { stepNote = "there are no places yet"; stepFailed = true; return i + 1; }
            var v = NavOf(s);
            while (running && !TimeUp() && !IdleCut())
            {
                PauseGate(rel, press);
                if (!running) break;
                int here = Where(m, job, -1);
                if (here >= 0)
                {
                    var p = m.Places[here];
                    ShowPlace(p.Name, "", "", null);
                    Chip(i, p.Name);
                    if (Logic.Inside(steps, sh, p.Row) == 0 || bs.Count(f => f.Return >= 0) >= 30)
                    {
                        stepNote = "at " + p.Name + ", nothing to do there";
                        SleepI(100, rel, press);
                        return i + 1;
                    }
                    Decide(i, "Play this place: it's at " + p.Name);
                    bs.Add(new BFrame { Op = p.Row, Type = BlockType.Action, Return = i + 1 });
                    return p.Row + 1;
                }
                ShowPlace("", "", "", null);
                if (s.Ms > 0 && runSw.ElapsedMilliseconds - v.StartMs >= s.Ms) return NavFail(i, "Play this place", "it doesn't know this screen");
                int l = LostStep(steps, i, bs, m, v, 1, "Play this place");
                if (l >= 0) return l;
                SleepI(80, rel, press);
            }
            return i;
        }
    }
}
