using System;
using System.Collections.Generic;
using System.Linq;

namespace AC
{
    // The ghost's side of ClickEngine.Places.cs. It can't see the screen, so it keeps a pretend place: it starts on the first
    // one and follows the ways. Places that are recognized by something it can work out (a variable) are worked out for real.
    partial class FlowSim
    {
        class Nav
        {
            public bool Back, Failed;
            public double StartMs, WayMs;
            public Places.Way Way;
            public readonly Dictionary<int, int> Fails = new Dictionary<int, int>();
            public int Ways, Losts, Goal = -1;
        }

        readonly Dictionary<MacroStep, Nav> navs = new Dictionary<MacroStep, Nav>();
        readonly Dictionary<MacroStep[], Places.Map> maps = new Dictionary<MacroStep[], Places.Map>();
        readonly Dictionary<Places.Way, Places.Stat> wayStats = new Dictionary<Places.Way, Places.Stat>();   // it learns which ways work, like the engine
        string simAt;      // the pretend place
        readonly Dictionary<MacroStep, double> placeLast = new Dictionary<MacroStep, double>();   // Play the map: when each place was visited
        readonly Dictionary<MacroStep, double> popNext = new Dictionary<MacroStep, double>();
        readonly Dictionary<MacroStep, int> popRuns = new Dictionary<MacroStep, int>();
        int atDepth;

        Places.Stat StatOf(Places.Map m, Places.Way w)
        {
            Places.Stat s;
            if (!wayStats.TryGetValue(w, out s)) wayStats[w] = s = (opt.WayStat == null ? null : opt.WayStat(m, w)) ?? new Places.Stat();
            return s;
        }

        /// <summary>The place the ghost is on ("" when it hasn't needed one).</summary>
        public string PlaceNow { get { return simAt ?? ""; } }

        Places.Map MapOf(MacroStep[] st)
        {
            Places.Map m;
            if (!maps.TryGetValue(st, out m)) maps[st] = m = Places.Read(st);
            return m;
        }

        /// <summary>Every place can be told without the screen.</summary>
        bool Sure(Places.Map m)
        {
            return m.Places.Count > 0 && m.Places.All(p => { var k = CondOf(p.Check); return k != null && !NeedsEyes(k); });
        }

        bool PlaceTrue(Places.Map m, int i)
        {
            var k = CondOf(m.Places[i].Check);
            if (k == null || atDepth > 4) return false;
            atDepth++;
            try { return Eval(k, 50); }
            finally { atDepth--; }
        }

        int Where(Places.Map m, int first, int second)
        {
            if (!Sure(m))
            {
                int at = simAt == null ? -1 : m.Find(simAt);
                if (at < 0) { at = 0; simAt = m.Places[0].Name; }
                return at;
            }
            if (first >= 0 && PlaceTrue(m, first)) return first;
            if (second >= 0 && second != first && PlaceTrue(m, second)) return second;
            for (int i = 0; i < m.Places.Count; i++) if (i != first && i != second && PlaceTrue(m, i)) return i;
            return -1;
        }

        /// <summary>at "Shop": the pretend place, or something else happened to bring it there.</summary>
        bool AtPlace(string name, int pct)
        {
            var m = MapOf(c.St);
            int i = m.Find(name);
            if (i < 0) return false;
            if (Sure(m)) return PlaceTrue(m, i);
            if (simAt != null && Places.Same(simAt, name)) return true;
            bool way = c.Blocks.Any(b => b.Nav != null && b.Nav.Way != null && b.Nav.Way.To == i);   // "again until it's there"
            if (!Roll(way ? 34 : simAt == null ? pct : Math.Min(pct, 3))) return false;
            simAt = m.Places[i].Name;
            return true;
        }

        Nav NavOf(MacroStep s)
        {
            Nav v;
            if (!navs.TryGetValue(s, out v) || !v.Back) navs[s] = v = new Nav { StartMs = Now };
            v.Back = false;
            return v;
        }

        void NavBack(Block f, bool stepFailed)
        {
            if (f.Nav == null) return;
            f.Nav.Back = true;
            f.Nav.Failed = stepFailed;
            // a way that ran to its end leads where it says; one that broke off got there half the time
            if (f.Nav.Way != null && (!stepFailed || Roll(50))) Arrive(f.Nav.Way);
        }

        void Arrive(Places.Way w)
        {
            var m = MapOf(c.St);
            if (w.To < m.Places.Count && !Sure(m)) { simAt = m.Places[w.To].Name; Now += 400; }
        }

        int NavFail(int i) { Note(i, "failed"); failed = true; return i + 1; }

        /// <summary>No place is recognized: the Lost steps' first row, or -1 when it can only wait until it gives up.</summary>
        int LostStep(int i, Places.Map m, Nav v)
        {
            if (m.Lost < 0 || v.Losts >= Places.LostMax || c.Blocks.Count(f => f.Return >= 0) >= 30) return -1;
            Now += c.St[m.Lost].Ms > 0 ? c.St[m.Lost].Ms : Places.LostMs;
            v.Losts++;
            c.Blocks.Add(new Block { Op = m.Lost, Type = BlockType.Action, Return = i, Nav = v });
            Note(m.Lost, "ran " + v.Losts + "\u00D7");
            return m.Lost + 1;
        }

        int Go(int i)
        {
            var s = c.St[i];
            int goal = MapOf(c.St).Find(s.Text);
            if (goal < 0) { failed = true; return i + 1; }
            bool there;
            return Trip(i, NavOf(s), goal, out there);
        }

        int Trip(int i, Nav v, int goal, out bool there)
        {
            var s = c.St[i];
            var m = MapOf(c.St);
            there = false;
            double stop = s.Ms > 0 ? v.StartMs + s.Ms : double.MaxValue;
            for (;;)
            {
                int here = Where(m, v.Way != null ? v.Way.To : goal, goal);
                int pop = PopDue(i, v, here < 0);
                if (pop >= 0) return pop;
                if (here != goal && Now >= stop) return NavFail(i);
                if (v.Way != null)
                {
                    var w = v.Way;
                    v.Way = null;
                    if (here == w.To) { var st = StatOf(m, w); st.Ok++; st.Ms += Now - v.WayMs; Note(w.Row, "arrived"); }
                    else
                    {
                        double wait = here >= 0 && here != w.From ? 400 : Places.Patience(w, c.St[w.Row].Ms, StatOf(m, w));
                        if (v.Failed) wait = Math.Min(wait, 1500);
                        Now = Math.Min(stop, Now + wait);
                        if (here != goal && Now >= stop) return NavFail(i);
                        Note(w.Row, "didn't arrive");
                        StatOf(m, w).Fail++;
                        int f;
                        v.Fails.TryGetValue(w.Row, out f);
                        v.Fails[w.Row] = f + 1;
                    }
                }
                if (here == goal) { Now += 40; Note(i, "arrived"); there = true; return i + 1; }
                if (here < 0)
                {
                    int l = LostStep(i, m, v);
                    if (l >= 0) return l;
                    Now = s.Ms > 0 ? stop : Now + Places.GoLimit;
                    return NavFail(i);
                }
                var path = Places.Route(m, here, goal, w => { int f; v.Fails.TryGetValue(w.Row, out f); return Places.Cost(w, StatOf(m, w), f); });
                if (path == null) { Now = Math.Min(stop, Now + Places.NoWayMs); return NavFail(i); }
                var go = path[0];
                int bad;
                if (v.Fails.TryGetValue(go.Row, out bad) && bad >= Places.WayTries) return NavFail(i);
                if (v.Ways >= Places.WaysMax || c.Blocks.Count(f => f.Return >= 0) >= 30) return NavFail(i);
                v.Way = go; v.WayMs = Now; v.Failed = false; v.Ways++;
                Note(i, m.Places[here].Name + " \u2192 " + m.Places[go.To].Name);
                Note(go.Row, "on it");
                if (go.ByItself) { if (!Sure(m)) { Now += 3000; Arrive(go); } continue; }
                c.Blocks.Add(new Block { Op = go.Row, Type = BlockType.Action, Return = i, Nav = v });
                return go.Row + 1;
            }
        }

        /// <summary>A pop-up that's there: the first step that closes it, or -1.</summary>
        int PopDue(int back, Nav v, bool now)
        {
            var m = MapOf(c.St);
            if (m.Pops.Count == 0 || c.Blocks.Any(f => Places.IsPop(c.St[f.Op])) || c.Blocks.Count(f => f.Return >= 0) >= 30) return -1;
            foreach (var p in m.Pops)
            {
                var s = c.St[p.Row];
                double next; int runs;
                popRuns.TryGetValue(s, out runs);
                if (popNext.TryGetValue(s, out next) && Now < next && !(now && runs == 0 && Now >= next - 550)) continue;
                var k = CondOf(p.Check);
                bool there = k != null && Eval(k, 2);
                popRuns[s] = runs = there ? runs + 1 : 0;
                popNext[s] = Now + (runs < 2 ? 700 : Math.Min(30000, 700 << Math.Min(6, runs - 1)));
                if (!there) continue;
                c.Blocks.Add(new Block { Op = p.Row, Type = BlockType.Action, Return = back, Nav = v });
                Note(p.Row, "ran it");
                if (v != null) v.Way = null;
                return p.Row + 1;
            }
            return -1;
        }

        void HadTurn(MacroStep place) { placeLast[place] = placeLast.Count == 0 ? Now : Math.Max(Now, placeLast.Values.Max() + 1); }

        int PlayMap(int i)
        {
            var s = c.St[i];
            var m = MapOf(c.St);
            if (!m.Places.Any(p => p.Auto)) { failed = true; return i + 1; }
            var v = NavOf(s);
            while (v.Goal < 0)
            {
                double wait, t;
                v.Goal = Places.NextUp(m, p => placeLast.TryGetValue(c.St[p.Row], out t) ? t : -1, Now, out wait);
                if (v.Goal < 0) Now += Math.Max(1, wait);
                v.StartMs = Now;
            }
            var to = m.Places[v.Goal];
            bool there;
            int next = Trip(i, v, v.Goal, out there);
            if (there || failed) HadTurn(c.St[to.Row]);
            if (!there) return next;
            Note(i, to.Name);
            if (c.Blocks.Count(f => f.Return >= 0) >= 30) return i + 1;
            c.Blocks.Add(new Block { Op = to.Row, Type = BlockType.Action, Return = i + 1 });
            return to.Row + 1;
        }

        int Here(int i)
        {
            var s = c.St[i];
            var m = MapOf(c.St);
            if (m.Places.Count == 0) { failed = true; return i + 1; }
            var v = NavOf(s);
            bool sure = Sure(m);
            // what its steps did may have led somewhere else, or the game moved on
            if (!sure && simAt != null && m.Places.Count > 1 && rng.Next(100) < 30) simAt = m.Places[rng.Next(m.Places.Count)].Name;
            int here = Where(m, -1, -1);
            int pop = PopDue(i, v, here < 0);
            if (pop >= 0) return pop;
            if (here < 0)
            {
                if (s.Ms > 0 && Now - v.StartMs >= s.Ms) return NavFail(i);
                int l = LostStep(i, m, v);
                if (l >= 0) return l;
                if (s.Ms <= 0) { Stuck(i); return -1; }
                Now = v.StartMs + s.Ms;
                return NavFail(i);
            }
            var p = m.Places[here];
            Note(i, p.Name);
            if (Logic.Inside(c.St, c.Sh, p.Row) == 0 || c.Blocks.Count(f => f.Return >= 0) >= 30) { Now += 100; return i + 1; }
            Now += 40;
            HadTurn(c.St[p.Row]);
            c.Blocks.Add(new Block { Op = p.Row, Type = BlockType.Action, Return = i + 1 });
            return p.Row + 1;
        }
    }
}
