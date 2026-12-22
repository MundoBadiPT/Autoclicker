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
            public int Goal = -1;         // Play the map: whose turn it is
            public bool Met;              // the screen it doesn't know was shown to the app
            public Dictionary<int, bool> Tests;   // Test the ways: way (its row) -> it arrived
        }

        /// <summary>A place's visits of this run, for the map.</summary>
        public class Visits { public int Count; public int LastTick; }
        static readonly Dictionary<string, Visits> visits = new Dictionary<string, Visits>(StringComparer.OrdinalIgnoreCase);
        public static Visits VisitsOf(string place) { lock (liveLock) { Visits v; return visits.TryGetValue(place, out v) ? new Visits { Count = v.Count, LastTick = v.LastTick } : null; } }

        /// <summary>Called on the run's thread when it's on a screen it doesn't know, before it does anything about it.</summary>
        public static Action MetScreen;
        /// <summary>What Test the ways found out, once it's done ("" before that).</summary>
        public static volatile string TestSaid = "";

        [ThreadStatic] static Dictionary<MacroStep, long> placeLast;   // Play the map: when each place was visited
        [ThreadStatic] static Dictionary<MacroStep, long> popNext;     // pop-ups: when to look for each one again
        [ThreadStatic] static Dictionary<MacroStep, int> popRuns;      // how often in a row it was closed and still there
        const int PopEvery = 700;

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
            // another look or picture: another place. Short, because it's also saved
            ulong h = 14695981039346656037;
            foreach (char c in a.Name.ToLowerInvariant() + "=" + LookKey(a.Check) + ">" + b.Name.ToLowerInvariant() + "=" + LookKey(b.Check)) { h ^= c; h *= 1099511628211; }
            return h.ToString("x16");
        }

        /// <summary>A look without its spots: they move along with the game's window.</summary>
        static string LookKey(string check)
        {
            if (check == null || !check.StartsWith("look ", StringComparison.Ordinal)) return check ?? "";
            return string.Join(" ", check.Split(' ').Where(x => x.StartsWith("#", StringComparison.Ordinal)));
        }

        static bool waysChanged;

        /// <summary>What earlier runs learned about the ways.</summary>
        public static void LoadWays(string file)
        {
            try
            {
                if (!System.IO.File.Exists(file)) return;
                lock (liveLock)
                    foreach (var l in System.IO.File.ReadAllLines(file))
                    {
                        var f = l.Split(' ');
                        int ok, fail; double ms;
                        var inv = System.Globalization.CultureInfo.InvariantCulture;
                        if (f.Length < 4 || !int.TryParse(f[1], out ok) || !int.TryParse(f[2], out fail) || !double.TryParse(f[3], System.Globalization.NumberStyles.Float, inv, out ms)) continue;
                        if (ok < 0 || fail < 0 || !(ms >= 0) || ms > 1e12) continue;
                        wayStats[f[0]] = new Places.Stat { Ok = ok, Fail = fail, Ms = ms };
                    }
            }
            catch (Exception ex) { Log.Error(ex, "reading the ways"); }
        }

        /// <summary>Saves them when a run changed something. The newest 1000 are kept.</summary>
        public static void SaveWays(string file)
        {
            List<string> lines;
            lock (liveLock)
            {
                if (!waysChanged) return;
                waysChanged = false;
                lines = wayStats.Skip(Math.Max(0, wayStats.Count - 1000)).Select(kv => kv.Key + " " + kv.Value.Ok + " " + kv.Value.Fail + " " + kv.Value.Ms.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).ToList();
            }
            try { System.IO.File.WriteAllLines(file, lines); } catch (Exception ex) { Log.Error(ex, "saving the ways"); }
        }

        /// <summary>Forgets what was learned about the ways of one map.</summary>
        public static void ForgetWays(Places.Map m)
        {
            lock (liveLock) { foreach (var w in m.Ways) wayStats.Remove(StatKey(m, w)); waysChanged = true; }
            Interlocked.Increment(ref placeVersion);
        }

        /// <summary>How often a way arrived lately, or null when it was never used.</summary>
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
                if (s.Ok + s.Fail >= 40) { s.Ms /= 2; double was = s.Ok; s.Ok = (s.Ok + 1) / 2; if (was > 0) s.Ms *= s.Ok * 2 / was; s.Fail /= 2; }   // what happened lately counts more
                waysChanged = true;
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
            placeLast = null; popNext = null; popRuns = null;
            lock (liveLock) { placeNow = new PlaceState(); visits.Clear(); }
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

        static bool PlaceTrue(Places.Map m, int i) { return LookTrue(m.Places[i].Check); }

        static bool LookTrue(string check)
        {
            var c = CondOf(check);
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

        // ---- pop-ups

        /// <summary>
        /// A pop-up that's on the screen now: starts the steps that close it (gives the first one), or -1. One that stays there
        /// is tried again less and less often, so it can't hold up the run.
        /// </summary>
        static int PopDue(MacroStep[] steps, List<BFrame> bs, int back, ClickJob job, Nav v, bool now)
        {
            var m = MapOf(steps);
            if (m.Pops.Count == 0 || bs.Any(f => Places.IsPop(steps[f.Op])) || bs.Count(f => f.Return >= 0) >= 30) return -1;
            if (popNext == null) { popNext = new Dictionary<MacroStep, long>(); popRuns = new Dictionary<MacroStep, int>(); }
            long t = runSw.ElapsedMilliseconds, next;
            int runs;
            var due = m.Pops.Where(p => !popNext.TryGetValue(steps[p.Row], out next) || t >= next || (now && t >= next - PopEvery + 150 && popRuns.TryGetValue(steps[p.Row], out runs) && runs == 0)).ToList();
            if (due.Count == 0) return -1;
            if (env == null || env.Job != job) env = new Env { Job = job };
            var old = snap;
            snap = SnapFor(new Places.Map { Places = due });
            try
            {
                foreach (var p in due)
                {
                    var s = steps[p.Row];
                    popRuns.TryGetValue(s, out runs);
                    bool there = LookTrue(p.Check);
                    popRuns[s] = runs = there ? runs + 1 : 0;
                    popNext[s] = t + (runs < 2 ? PopEvery : Math.Min(30000, PopEvery << Math.Min(6, runs - 1)));
                    if (!there) continue;
                    bs.Add(new BFrame { Op = p.Row, Type = BlockType.Action, Return = back, Nav = v });
                    Decide(p.Row, "Pop-up " + p.Name + (runs > 1 ? ": it's still there, tried again" : ": closing it"));
                    CountChip(p.Row);
                    if (v != null) { v.Way = null; v.UnknownMs = -1; v.Met = false; }   // it looks where it is afterwards
                    return p.Row + 1;
                }
                return -1;
            }
            finally { snap = old; }
        }

        /// <summary>"ran 3 times" on a block, counting on from what it says.</summary>
        static void CountChip(int row)
        {
            string old;
            int times = 0;
            lock (liveLock) liveChips.TryGetValue(row, out old);
            if (old != null && old.StartsWith("ran ", StringComparison.Ordinal)) int.TryParse(old.Substring(4).TrimEnd('\u00D7', ' '), out times);
            Chip(row, "ran " + (times + 1) + "\u00D7");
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
            bool lost = gone >= (m.Lost >= 0 && steps[m.Lost].Ms > 0 ? steps[m.Lost].Ms : Places.LostMs);
            if (lost && !v.Met)
            {
                v.Met = true;
                var met = MetScreen;
                if (met != null && Mine) try { met(); } catch (Exception ex) { Log.Error(ex, "a screen it doesn't know"); }
            }
            if (help && lost)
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

        /// <summary>It's on a way: true while it may still arrive, false once that's settled (then v.Way is empty again).</summary>
        static bool OnTheWay(MacroStep[] steps, int i, Places.Map m, Nav v, int here, long now, Action rel, Action press)
        {
            var w = v.Way;
            string to = m.Places[w.To].Name;
            if (here == w.To)
            {
                WayDone(m, w, true, now - v.WayMs);
                if (v.Tests != null) v.Tests[w.Row] = true;
                Chip(w.Row, "arrived");
                v.Way = null;
                return false;
            }
            if (here >= 0 && here != w.From)
            {
                // another place: look a few times, a screen in between may flash by
                if (v.Other != here) { v.Other = here; v.OtherSeen = 0; }
                if (++v.OtherSeen < 3 || now - v.LookMs < 400) { SleepI(60, rel, press); return true; }
                Decide(w.Row, "Way to " + to + ": it led to " + m.Places[here].Name + " instead");
            }
            else
            {
                v.Other = -1;
                int wait = Places.Patience(w, steps[w.Row].Ms, WayStat(m, w));
                if (v.Failed) wait = Math.Min(wait, 1500);
                if (now - v.LookMs < wait)
                {
                    Chip(i, w.ByItself ? "waiting for " + to : "arriving at " + to);
                    stepNote = "waiting for " + to;
                    SleepI(60, rel, press);
                    return true;
                }
                Decide(w.Row, "Way to " + to + ": it didn't arrive");
            }
            WayDone(m, w, false, 0);
            Chip(w.Row, "didn't arrive");
            int f;
            v.Fails.TryGetValue(w.Row, out f);
            v.Fails[w.Row] = f + 1;
            if (v.Tests != null && f + 1 >= 2) v.Tests[w.Row] = false;
            v.Way = null;
            return false;
        }

        /// <summary>Starts a way: gives its first step, or -1 when it's one that happens by itself.</summary>
        static int TakeWay(MacroStep[] steps, int i, List<BFrame> bs, Places.Map m, Nav v, int here, Places.Way go, long now)
        {
            v.Way = go; v.WayMs = now; v.LookMs = now; v.Failed = false; v.Other = -1; v.Ways++;
            Chip(i, m.Places[here].Name + " \u2192 " + m.Places[go.To].Name);
            Chip(go.Row, "on it");
            if (go.ByItself) return -1;
            bs.Add(new BFrame { Op = go.Row, Type = BlockType.Action, Return = i, Nav = v });
            return go.Row + 1;
        }

        static int RunGo(MacroStep[] steps, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            int goal = MapOf(steps).Find(s.Text);
            if (goal < 0) { stepNote = "there's no place called \"" + (s.Text ?? "").Trim() + "\""; stepFailed = true; return i + 1; }
            bool there;
            return Trip(steps, i, bs, job, rel, press, NavOf(s), goal, "Go to " + MapOf(steps).Places[goal].Name, out there);
        }

        /// <summary>One look and what follows from it, again and again until it's at the goal, a way or Lost has steps to do, or it gives up.</summary>
        static int Trip(MacroStep[] steps, int i, List<BFrame> bs, ClickJob job, Action rel, Action press, Nav v, int goal, string title, out bool there)
        {
            var s = steps[i];
            var m = MapOf(steps);
            string name = m.Places[goal].Name;
            there = false;
            while (running && !TimeUp() && !IdleCut())
            {
                PauseGate(rel, press);
                if (!running) break;
                int here = Where(m, job, v.Way != null ? v.Way.To : goal, goal);
                long now = runSw.ElapsedMilliseconds;
                int pop = PopDue(steps, bs, i, job, v, here < 0);
                if (pop >= 0) return pop;
                if (here != goal && s.Ms > 0 && now - v.StartMs >= s.Ms) return NavFail(i, title, "the time limit passed");
                if (v.Way != null && OnTheWay(steps, i, m, v, here, now, rel, press)) continue;
                if (here == goal)
                {
                    Decide(i, title + ": " + (v.Ways == 0 ? "already there" : "arrived in " + Logic.TimeText((int)(now - v.StartMs)) + ", " + v.Ways + (v.Ways == 1 ? " way" : " ways")));
                    Chip(i, "arrived");
                    ShowPlace(name, "", "", null);
                    there = true;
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
                v.UnknownMs = -1; v.Met = false;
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
                ShowPlace(m.Places[here].Name, name, WayName(m, go), path.Select(w => WayName(m, w)));
                Decide(i, title + ": from " + m.Places[here].Name + (go.To == goal ? "" : " by " + m.Places[go.To].Name));
                int first = TakeWay(steps, i, bs, m, v, here, go, now);
                if (first >= 0) return first;
            }
            return i;   // stopped, or you came back and the When idle around it starts over
        }

        /// <summary>A place had its turn now (each one a little later than the last, however fast they go).</summary>
        static void HadTurn(MacroStep place)
        {
            if (placeLast == null) placeLast = new Dictionary<MacroStep, long>();
            long now = runSw.ElapsedMilliseconds;
            if (placeLast.Count > 0) now = Math.Max(now, placeLast.Values.Max() + 1);
            placeLast[place] = now;
        }

        /// <summary>Notes that a place's steps start now.</summary>
        static void Visited(MacroStep[] steps, Places.Place p)
        {
            HadTurn(steps[p.Row]);
            lock (liveLock)
            {
                Visits v;
                if (!visits.TryGetValue(p.Name, out v)) visits[p.Name] = v = new Visits();
                v.Count++; v.LastTick = Environment.TickCount;
            }
            Interlocked.Increment(ref placeVersion);
        }

        /// <summary>Play the map: goes to the place whose turn it is and does its steps. When every timer still runs, it waits for the first one.</summary>
        static int RunMap(MacroStep[] steps, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var s = steps[i];
            var m = MapOf(steps);
            if (!m.Places.Any(p => p.Auto)) { stepNote = "no place has steps yet"; stepFailed = true; return i + 1; }
            var v = NavOf(s);
            while (v.Goal < 0)
            {
                if (!running || TimeUp() || IdleCut()) return i;
                PauseGate(rel, press);
                double wait;
                long t;
                v.Goal = Places.NextUp(m, p => placeLast != null && placeLast.TryGetValue(steps[p.Row], out t) ? t : -1, runSw.ElapsedMilliseconds, out wait);
                v.StartMs = v.LookMs = runSw.ElapsedMilliseconds;
                if (v.Goal >= 0) break;
                int pop = PopDue(steps, bs, i, job, v, false);
                if (pop >= 0) return pop;
                Chip(i, "next in " + Logic.TimeText((int)Math.Ceiling(wait / 1000) * 1000));
                stepNote = "every place was visited, the next one is due in " + Logic.TimeText((int)Math.Ceiling(wait / 1000) * 1000);
                SleepI((int)Math.Max(1, Math.Min(200, wait)), rel, press);
            }
            var to = m.Places[v.Goal];
            bool there;
            int next = Trip(steps, i, bs, job, rel, press, v, v.Goal, "Play the map, " + to.Name, out there);
            if (there)
            {
                Visited(steps, to);
                Chip(i, to.Name);
                if (bs.Count(f => f.Return >= 0) >= 30) return i + 1;
                bs.Add(new BFrame { Op = to.Row, Type = BlockType.Action, Return = i + 1 });
                return to.Row + 1;
            }
            if (stepFailed) HadTurn(steps[to.Row]);   // the others get their turn before it's tried again
            return next;
        }

        /// <summary>The map's "Test the ways": takes every way that has steps once (twice when it doesn't arrive), from wherever it is.</summary>
        static int RunTest(MacroStep[] steps, int i, List<BFrame> bs, ClickJob job, Action rel, Action press)
        {
            var m = MapOf(steps);
            var v = NavOf(steps[i]);
            if (v.Tests == null) { v.Tests = new Dictionary<int, bool>(); ForgetWays(m); TestSaid = ""; }
            var all = m.Ways.Where(w => !w.ByItself).ToList();
            string why = "";
            while (running && !TimeUp())
            {
                PauseGate(rel, press);
                if (!running) break;
                int here = Where(m, job, v.Way != null ? v.Way.To : -1);
                long now = runSw.ElapsedMilliseconds;
                int pop = PopDue(steps, bs, i, job, v, here < 0);
                if (pop >= 0) return pop;
                if (v.Way != null && OnTheWay(steps, i, m, v, here, now, rel, press)) continue;
                if (here < 0)
                {
                    ShowPlace("", "", "", null);
                    int l = LostStep(steps, i, bs, m, v, 0, "Test the ways");
                    if (l >= 0) return l;
                    if (l == -2 || (v.Losts >= Places.LostMax)) { why = "it ended on a screen it doesn't know"; break; }
                    SleepI(80, rel, press);
                    continue;
                }
                v.UnknownMs = -1; v.Met = false;
                var left = all.Where(w => !v.Tests.ContainsKey(w.Row)).ToList();
                if (left.Count == 0) break;
                // one from here, else the nearest place that still has one, by ways that work
                Func<Places.Way, double> cost = w => { bool ok; int f; v.Fails.TryGetValue(w.Row, out f); return v.Tests.TryGetValue(w.Row, out ok) && !ok ? 1e9 : Places.Cost(w, null, f); };
                Places.Way go = null; double best = 1e9;
                foreach (var w in left)
                {
                    var path = Places.Route(m, here, w.From, cost);
                    if (path == null) continue;
                    double c = path.Sum(cost) + (path.Count == 0 ? cost(w) / 1000 : cost(w));
                    if (c < best) { best = c; go = path.Count == 0 ? w : path[0]; }
                }
                if (go == null || v.Ways >= 200) { why = "nothing leads to " + string.Join(", ", left.Select(w => m.Places[w.From].Name).Distinct().Take(3)); break; }
                ShowPlace(m.Places[here].Name, m.Places[go.To].Name, WayName(m, go), new[] { WayName(m, go) });
                Decide(i, "Test the ways: " + WayName(m, go));
                int first = TakeWay(steps, i, bs, m, v, here, go, now);
                if (first >= 0) return first;
            }
            if (!running) return i;
            int good = v.Tests.Count(kv => kv.Value), tried = v.Tests.Count;
            var broken = all.Where(w => v.Tests.ContainsKey(w.Row) && !v.Tests[w.Row]).Select(w => m.Places[w.From].Name + " \u2192 " + m.Places[w.To].Name).ToList();
            TestSaid = (good == all.Count ? "All " + good + (good == 1 ? " way works" : " ways work") : good + " of " + all.Count + " ways work")
                     + (broken.Count > 0 ? ". Didn't arrive: " + string.Join(", ", broken.Take(3)) + (broken.Count > 3 ? " and " + (broken.Count - 3) + " more" : "") : "")
                     + (tried < all.Count ? ". " + (all.Count - tried) + " not tried" + (why.Length > 0 ? ": " + why : "") : "");
            Decide(i, TestSaid);
            ShowPlace(PlaceNow.Here, "", "", null);
            return i + 1;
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
                int pop = PopDue(steps, bs, i, job, v, here < 0);
                if (pop >= 0) return pop;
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
                    Visited(steps, p);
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
