using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace AC
{
    // ---------------- Places: a map of the game's screens, so a macro knows where it is and finds its own way ----------------
    //
    // A Place is a screen of the game (Menu, Shop, Fight): how it's recognized, and what to do while you're there.
    // A Way holds the steps that lead from one place to another. "Go to Shop" looks at the screen, works out the
    // fastest way from wherever it is, plays it, checks that it arrived, and finds another way when it didn't.
    //
    // They're kept as Action blocks with a mark (like a Group is a marked Loop), so everything that works on blocks works on
    // them, and versions without places read them as plain Actions that nothing calls:
    //   Place: Block / Action, Vk = PlaceMark, Text = its name, Goto = the check that recognizes it, Ms2 / Target = its spot on the
    //          map when you put it there (1 to 1001: 0 to 1000 thousandths, plus 1).
    //   Way:   Block / Action, Vk = WayMark, Text = "Menu > Shop", Ms = how long it may take to arrive after its steps (0 = 8 s).
    //          Ms = how often Play the map goes there (0 = every time it's its turn), Count 1 = only when a step sends it.
    //   Pop-up: Block / Action, Vk = PopMark, Text = its name, Goto = the check that recognizes it, inside: what closes it. It can
    //          show up over any place, so it's looked for all the time and isn't on the map's ways.
    //   Lost:  Block / Action, Vk = LostMark: what to do when no place is recognized, Ms = after how long (0 = 4 s).
    //   Go to: Call, X = GoCall, Text = the place, Ms = time limit (0 = none).
    //   Play the place I'm at: Call, X = HereCall, Ms = how long it looks for a place it knows (0 = no limit).
    //   Play the map: Call, X = MapCall: goes to the place whose turn it is and does its steps, Ms = time limit of the trip.
    static class Places
    {
        public const int PlaceMark = 8, WayMark = 9, LostMark = 10, PopMark = 11;
        public const int GoCall = 1, HereCall = 2, MapCall = 3, TestCall = 9;   // TestCall: only the map's "Test the ways", never in a macro
        public const int ArriveMs = 8000, LostMs = 4000, GoLimit = 60000, HereLimit = 30000, NameMax = 30;
        public const int LostMax = 10, WayTries = 3, WaysMax = 60, NoWayMs = 10000;   // when Go to gives up

        static bool Marked(MacroStep s, int mark) { return s != null && s.Kind == StepKind.Block && Logic.BT(s) == BlockType.Action && s.Vk == mark; }
        public static bool IsPlace(MacroStep s) { return Marked(s, PlaceMark); }
        public static bool IsWay(MacroStep s) { return Marked(s, WayMark); }
        public static bool IsLost(MacroStep s) { return Marked(s, LostMark); }
        public static bool IsPop(MacroStep s) { return Marked(s, PopMark); }
        /// <summary>It's recognized by a check in its Goto.</summary>
        public static bool HasLook(MacroStep s) { return IsPlace(s) || IsPop(s); }
        public static bool IsAny(MacroStep s) { return IsPlace(s) || IsWay(s) || IsLost(s) || IsPop(s); }
        public static bool IsGo(MacroStep s) { return s != null && s.Kind == StepKind.Call && s.X == GoCall; }
        public static bool IsHere(MacroStep s) { return s != null && s.Kind == StepKind.Call && s.X == HereCall; }
        public static bool IsMap(MacroStep s) { return s != null && s.Kind == StepKind.Call && s.X == MapCall; }
        public static bool IsTest(MacroStep s) { return s != null && s.Kind == StepKind.Call && s.X == TestCall; }
        /// <summary>A step that looks where it is and goes on from there.</summary>
        public static bool IsMove(MacroStep s) { return IsGo(s) || IsHere(s) || IsMap(s); }
        /// <summary>A Call that runs an Action by its name (not Go to, Play this place or Play the map).</summary>
        public static bool IsPlainCall(MacroStep s) { return s.Kind == StepKind.Call && !IsMove(s) && !IsTest(s); }

        public static bool Same(string a, string b) { return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase); }

        /// <summary>A name that can be used for a place: no ">" or quotes, not too long.</summary>
        public static string Clean(string name)
        {
            var t = new string((name ?? "").Select(c => c == '>' || c == '"' || c == '\\' || char.IsControl(c) ? ' ' : c).ToArray());
            t = string.Join(" ", t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            return t.Length > NameMax ? t.Substring(0, NameMax).Trim() : t;
        }

        public static string WayText(string from, string to) { return from + " > " + to; }

        public static bool Ends(MacroStep way, out string from, out string to)
        {
            string t = way.Text ?? "";
            int at = t.IndexOf('>');
            from = at < 0 ? "" : t.Substring(0, at).Trim();
            to = at < 0 ? "" : t.Substring(at + 1).Trim();
            return from.Length > 0 && to.Length > 0;
        }

        public static List<MacroStep> NewPlace(string name, string check)
        {
            var l = Logic.NewBlock(BlockType.Action);
            l[0].Vk = PlaceMark; l[0].Text = Clean(name); l[0].Goto = check ?? "";
            return l;
        }

        public static List<MacroStep> NewWay(string from, string to, IEnumerable<MacroStep> steps = null)
        {
            var l = Logic.NewBlock(BlockType.Action);
            l[0].Vk = WayMark; l[0].Text = WayText(from, to);
            if (steps != null) l.InsertRange(1, steps);
            return l;
        }

        public static List<MacroStep> NewLost()
        {
            var l = Logic.NewBlock(BlockType.Action);
            l[0].Vk = LostMark; l[0].Text = "Lost";
            return l;
        }

        public static List<MacroStep> NewPop(string name, string check, IEnumerable<MacroStep> steps)
        {
            var l = Logic.NewBlock(BlockType.Action);
            l[0].Vk = PopMark; l[0].Text = Clean(name); l[0].Goto = check ?? "";
            if (steps != null) l.InsertRange(1, steps);
            return l;
        }

        /// <summary>
        /// Adds the places, ways, pop-ups and Lost of one macro to another that doesn't have them yet. What's done on a place stays
        /// behind. Gives how many were added, or -1 when they don't fit.
        /// </summary>
        public static int CopyMap(IList<MacroStep> from, List<MacroStep> to, int max)
        {
            var sh = Logic.Build(from);
            var add = new List<MacroStep>();
            int n = 0;
            for (int i = 0; i < from.Count; i++)
            {
                var s = from[i];
                if (!IsAny(s) || s.Off) continue;
                string a, b, c, d;
                bool have = IsLost(s) ? to.Any(IsLost) : IsPlace(s) ? to.Any(x => IsPlace(x) && Same(x.Text, s.Text)) : IsPop(s) ? to.Any(x => IsPop(x) && x.Goto == s.Goto)
                          : !Ends(s, out a, out b) || to.Any(x => IsWay(x) && Ends(x, out c, out d) && Same(a, c) && Same(b, d));
                if (have) continue;
                int e = Math.Min(from.Count - 1, sh.End[i]);
                if (from[e].Kind != StepKind.End) continue;
                n++;
                add.Add(s.Clone());
                if (!IsPlace(s)) for (int k = i + 1; k < e; k++) add.Add(from[k].Clone());
                add.Add(from[e].Clone());
            }
            if (to.Count + add.Count > max) return -1;
            to.AddRange(add);
            return n;
        }

        // ---------------- the map ----------------

        public class Place
        {
            public int Row; public string Name = "", Check = "";
            public int Every;      // ms between visits of Play the map, 0 = whenever it's its turn
            public bool Auto;      // Play the map goes there: it has steps, and isn't only for when a step sends it
        }
        public class Way { public int Row, From, To; public double GuessMs; public bool ByItself; }

        public class Map
        {
            public List<Place> Places = new List<Place>();
            public List<Way> Ways = new List<Way>();   // From / To: positions in Places
            public List<Place> Pops = new List<Place>();   // pop-ups
            public int Lost = -1;                      // the Lost block's row, -1 = none
            public int Find(string name) { return Places.FindIndex(p => Same(p.Name, name)); }

            /// <summary>Changes when the places or ways do: what was learned about a way only counts for the same map.</summary>
            public string Key { get { return string.Join("|", Places.Select(p => p.Name + "=" + p.Check)); } }
        }

        /// <summary>The places and ways of a macro. Turned-off ones and ways to nowhere are left out.</summary>
        public static Map Read(IList<MacroStep> st, Shape sh = null)
        {
            var m = new Map();
            if (st == null) return m;
            for (int i = 0; i < st.Count; i++)
                if (IsPlace(st[i]) && !st[i].Off && !string.IsNullOrWhiteSpace(st[i].Text) && m.Find(st[i].Text) < 0)
                    m.Places.Add(new Place { Row = i, Name = st[i].Text.Trim(), Check = st[i].Goto ?? "" });
            if (sh == null) sh = Logic.Build(st);
            foreach (var p in m.Places)
            {
                p.Every = Math.Max(0, st[p.Row].Ms);
                p.Auto = st[p.Row].Count != 1 && Logic.Inside(st, sh, p.Row) > 0;
            }
            for (int i = 0; i < st.Count; i++)
            {
                if (st[i].Off) continue;
                if (IsLost(st[i]) && m.Lost < 0) m.Lost = i;
                if (IsPop(st[i]) && !string.IsNullOrWhiteSpace(st[i].Goto)) m.Pops.Add(new Place { Row = i, Name = (st[i].Text ?? "").Trim(), Check = st[i].Goto });
                string a, b;
                if (!IsWay(st[i]) || !Ends(st[i], out a, out b)) continue;
                int f = m.Find(a), t = m.Find(b);
                if (f < 0 || t < 0 || f == t || m.Ways.Any(w => w.From == f && w.To == t)) continue;
                double ms = 600;
                int inside = 0;
                for (int k = i + 1; k < Math.Min(st.Count, sh.End[i]); k++)
                {
                    if (st[k].Off) continue;
                    inside++;
                    ms += st[k].Kind == StepKind.Wait ? (st[k].Ms + Math.Max(st[k].Ms, st[k].Ms2)) / 2.0 : st[k].Kind == StepKind.Hold || st[k].Kind == StepKind.Drag ? st[k].Ms : 100;
                }
                // a way with no steps is a screen that changes by itself: only counted on when nothing else leads there
                m.Ways.Add(new Way { Row = i, From = f, To = t, GuessMs = inside == 0 ? 20000 : ms, ByItself = inside == 0 });
            }
            return m;
        }

        /// <summary>The cheapest ways from one place to another, in order. Null when there are none, empty when it's already there.</summary>
        public static List<Way> Route(Map m, int from, int to, Func<Way, double> cost = null)
        {
            int n = m.Places.Count;
            if (from < 0 || to < 0 || from >= n || to >= n) return null;
            var best = Enumerable.Repeat(double.MaxValue, n).ToArray();
            var came = new Way[n];
            var done = new bool[n];
            best[from] = 0;
            for (;;)
            {
                int at = -1;
                for (int i = 0; i < n; i++) if (!done[i] && best[i] < double.MaxValue && (at < 0 || best[i] < best[at])) at = i;
                if (at < 0) return null;
                if (at == to) break;
                done[at] = true;
                foreach (var w in m.Ways)
                {
                    if (w.From != at || done[w.To]) continue;
                    double c = best[at] + Math.Max(1, cost == null ? w.GuessMs : cost(w));
                    if (c < best[w.To]) { best[w.To] = c; came[w.To] = w; }
                }
            }
            var path = new List<Way>();
            for (int p = to; p != from; p = came[p].From) path.Insert(0, came[p]);
            return path;
        }

        /// <summary>How often Play the map goes to a place, in short.</summary>
        public static string Often(MacroStep place) { return place.Count == 1 ? "by hand" : place.Ms > 0 ? "every " + Logic.TimeText(place.Ms) : "in turn"; }

        /// <summary>
        /// Whose turn it is on Play the map: the timed place that's waiting the longest, else the place without a timer that
        /// was visited the longest ago. -1 when there's none, or none yet: <paramref name="wait"/> says how long (ms) until the next one.
        /// </summary>
        /// <param name="last">When a place was visited (ms), below 0 = never.</param>
        public static int NextUp(Map m, Func<Place, double> last, double now, out double wait)
        {
            int best = -1; double old = 0;
            wait = -1;
            for (int timed = 1; timed >= 0 && best < 0; timed--)
                for (int i = 0; i < m.Places.Count; i++)
                {
                    var p = m.Places[i];
                    if (!p.Auto || (p.Every > 0) != (timed == 1)) continue;
                    double t = last(p);
                    if (timed == 1 && t >= 0 && now - t < p.Every) { double w = p.Every - (now - t); if (wait < 0 || w < wait) wait = w; continue; }
                    if (best < 0 || t < old) { best = i; old = t; }
                }
            if (best >= 0) wait = 0;
            return best;
        }

        /// <summary>What a way showed so far: how often it arrived, how often it didn't, and how long it takes.</summary>
        public class Stat
        {
            public int Ok, Fail;
            public double Ms;
            public double Average { get { return Ok > 0 ? Ms / Ok : 0; } }
            public int Percent { get { return Ok + Fail == 0 ? 100 : (int)Math.Round(100.0 * Ok / (Ok + Fail)); } }
            public Stat Clone() { return (Stat)MemberwiseClone(); }
        }

        /// <summary>
        /// How long to wait for a place once its way's steps are done: the way's own limit, else 8 s, or less when it's known
        /// to be quick (so it doesn't stare at a pop-up).
        /// </summary>
        public static int Patience(Way w, int limit, Stat s)
        {
            if (w.ByItself) return Math.Max(limit, GoLimit);
            if (limit > 0) return limit;
            return s == null || s.Ok == 0 ? ArriveMs : (int)Math.Max(3000, Math.Min(ArriveMs, s.Average * 3));
        }

        /// <summary>What a way costs: its usual time, more when it often fails, much more when it just failed on this trip.</summary>
        public static double Cost(Way w, Stat s, int failedNow)
        {
            double ms = s != null && s.Ok > 0 ? s.Average : w.GuessMs;
            if (s != null) ms /= (s.Ok + 1.0) / (s.Ok + s.Fail + 1.0);
            return ms + failedNow * 15000.0;
        }

        // ---------------- renaming and deleting ----------------

        /// <summary>Gives a place another name everywhere: its ways, the steps that go there and the checks that look for it.</summary>
        public static int Rename(IList<MacroStep> st, string from, string to)
        {
            int n = 0;
            foreach (var s in st)
            {
                string a, b;
                if (HasLook(s)) s.Goto = RenameIn(s.Goto, from, to);
                if ((IsPlace(s) || IsGo(s)) && Same(s.Text, from)) { s.Text = to; n++; }
                else if (IsWay(s) && Ends(s, out a, out b) && (Same(a, from) || Same(b, from))) { s.Text = WayText(Same(a, from) ? to : a, Same(b, from) ? to : b); n++; }
                else if (Logic.HasCond(s)) { string t = RenameIn(s.Text, from, to); if (t != s.Text) { s.Text = t; n++; } }
            }
            return n;
        }

        static string RenameIn(string cond, string from, string to)
        {
            if ((cond ?? "").IndexOf("at", StringComparison.OrdinalIgnoreCase) < 0) return cond;
            return Logic.EditCond(cond, x => { if (x.What != Cond.K.At || !Same(x.Name, from)) return false; x.Name = to; return true; });
        }

        /// <summary>The rows of a place's block and of every way that starts or ends there.</summary>
        public static List<int> RowsOf(IList<MacroStep> st, string name)
        {
            var sh = Logic.Build(st);
            var rows = new List<int>();
            for (int i = 0; i < st.Count; i++)
            {
                string a, b;
                bool its = (IsPlace(st[i]) && Same(st[i].Text, name)) || (IsWay(st[i]) && Ends(st[i], out a, out b) && (Same(a, name) || Same(b, name)));
                if (its) for (int k = i; k <= Math.Min(st.Count - 1, sh.End[i]); k++) rows.Add(k);
            }
            return rows;
        }

        /// <summary>What's wrong with the places of a macro.</summary>
        public static void Check(IList<MacroStep> st, Shape sh, List<LogicProblem> list)
        {
            if (!st.Any(s => IsAny(s) || IsMove(s) || Logic.HasCond(s))) return;
            var m = Read(st, sh);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ways = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < st.Count; i++)
            {
                var s = st[i];
                if (s.Off) continue;
                string at = "Step " + (i + 1);
                if (IsPlace(s))
                {
                    Cond c; string err;
                    if (string.IsNullOrWhiteSpace(s.Text)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": give the Place a name" });
                    else if (!names.Add(s.Text.Trim())) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": there's already a place called \"" + s.Text.Trim() + "\"" });
                    if (string.IsNullOrWhiteSpace(s.Goto)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": nothing says how to recognize \"" + s.Text + "\"" });
                    else if (!Logic.TryParseCond(s.Goto, out c, out err)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + " (Place): " + err });
                }
                else if (IsPop(s))
                {
                    Cond c; string err;
                    if (string.IsNullOrWhiteSpace(s.Goto)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": nothing says how to recognize the pop-up \"" + s.Text + "\"" });
                    else if (!Logic.TryParseCond(s.Goto, out c, out err)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + " (Pop-up): " + err });
                    else if (Logic.Inside(st, sh, i) == 0) list.Add(new LogicProblem { Step = i, Text = at + ": put what closes the pop-up \"" + s.Text + "\" inside it" });
                }
                else if (IsWay(s))
                {
                    string a, b;
                    if (!Ends(s, out a, out b)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": a Way needs two places, like Menu > Shop" });
                    else
                    {
                        foreach (var x in new[] { a, b })
                            if (!st.Any(p => IsPlace(p) && Same(p.Text, x))) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": there's no place called \"" + x + "\"" });
                        if (Same(a, b)) list.Add(new LogicProblem { Step = i, Text = at + ": this Way ends where it starts, so it's never used" });
                        if (!ways.Add(WayText(a, b))) list.Add(new LogicProblem { Step = i, Text = at + ": there's another Way from " + a + " to " + b + ". Only the first one is used." });
                    }
                }
                else if (IsGo(s))
                {
                    int to = m.Find(s.Text);
                    if (to < 0) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": there's no place called \"" + (s.Text ?? "").Trim() + "\"" });
                    else if (m.Places.Count > 1)
                    {
                        var cut = m.Places.Where((p, k) => k != to && Route(m, k, to) == null).Select(p => p.Name).ToList();
                        if (cut.Count > 0)
                            list.Add(new LogicProblem { Step = i, Text = at + ": no way leads to \"" + m.Places[to].Name + "\" from " + string.Join(", ", cut.Take(3)) + (cut.Count > 3 ? " and " + (cut.Count - 3) + " more" : "") + ". Teach it on the map." });
                    }
                }
                else if ((IsHere(s) || IsMap(s)) && m.Places.Count == 0) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": there are no places yet. Add them on the map." });
                else if (IsMap(s))
                {
                    if (!m.Places.Any(p => p.Auto)) list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": no place has steps yet, so there's nothing to play. Put what to do there inside a place." });
                    else
                    {
                        var stops = Enumerable.Range(0, m.Places.Count).Where(k => m.Places[k].Auto).ToList();
                        int cut = stops.FindIndex(k => stops.Any(j => j != k && Route(m, j, k) == null));
                        if (cut >= 0) list.Add(new LogicProblem { Step = i, Text = at + ": \"" + m.Places[stops[cut]].Name + "\" can't be reached from every other place. Teach the way on the map." });
                    }
                }
                if (Logic.HasCond(s) || HasLook(s))
                    foreach (var x in Logic.CondPlaces(HasLook(s) ? s.Goto : s.Text).Where(x => !st.Any(p => IsPlace(p) && Same(p.Text, x))))
                        list.Add(new LogicProblem { Step = i, Error = true, Text = at + ": there's no place called \"" + x + "\"" });
            }
        }

        // ---------------- recognizing a screen by its colors ----------------

        /// <summary>What a part of the screen looked like.</summary>
        public class Shot
        {
            public Rectangle Area;      // where it was on the screen
            public int[] Px;            // 0xRRGGBB, row by row
            public int At(int x, int y) { return Px[y * Area.Width + x] & 0xFFFFFF; }
            /// <summary>The color at the same place (in part of the width and height) of this picture.</summary>
            public int Part(double fx, double fy) { return At(Math.Min(Area.Width - 1, (int)(fx * Area.Width)), Math.Min(Area.Height - 1, (int)(fy * Area.Height))); }

            public static Shot Take(Rectangle area)
            {
                if (area.Width < 1 || area.Height < 1) return null;
                using (var b = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(b)) ImageFinder.Grab(g, area);
                    return Of(b, area);
                }
            }

            public static Shot Of(Bitmap b, Rectangle area)
            {
                var s = new Shot { Area = new Rectangle(area.X, area.Y, b.Width, b.Height), Px = new int[b.Width * b.Height] };
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try { for (int y = 0; y < b.Height; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), s.Px, y * b.Width, b.Width); }
                finally { b.UnlockBits(d); }
                return s;
            }

            /// <summary>A part of it (screen spots). Null when it's not all inside.</summary>
            public Shot Crop(Rectangle r)
            {
                if (r.Width < 1 || r.Height < 1 || !Area.Contains(r)) return null;
                var s = new Shot { Area = r, Px = new int[r.Width * r.Height] };
                for (int y = 0; y < r.Height; y++) Array.Copy(Px, (r.Y - Area.Y + y) * Area.Width + r.X - Area.X, s.Px, y * r.Width, r.Width);
                return s;
            }

            public Bitmap ToBitmap()
            {
                var b = new Bitmap(Area.Width, Area.Height, PixelFormat.Format32bppRgb);
                var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try { for (int y = 0; y < b.Height; y++) Marshal.Copy(Px, y * b.Width, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), b.Width); }
                finally { b.UnlockBits(d); }
                return b;
            }
        }

        /// <summary>How many of a look's spots must have their color: all but one in six (something small may have changed).</summary>
        public static int Need(int spots) { return spots - spots / 6; }

        /// <summary>The color of a spot that is behind Autoclicker's own window.</summary>
        public const int Covered = -2;

        public const int LookSpots = 12, LookTol = 36;

        static int Apart(int a, int b)
        {
            return Math.Max(Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)), Math.Max(Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)), Math.Abs((a & 255) - (b & 255))));
        }

        /// <summary>
        /// Picks the spots that tell this screen from the others: spots that don't move (compared between a few pictures taken
        /// one after the other), don't sit on a thin line, are spread out, have different colors, and look different on
        /// the other places. Gives the check ("look 10,20 #FF8800 ..."), or null and why.
        /// </summary>
        /// <param name="shots">The screen now, a few times (the same area).</param>
        /// <param name="avoid">Spots to stay away from (the mouse: buttons light up under it).</param>
        /// <param name="others">What the other places looked like.</param>
        /// <param name="skip">A part of the screen to stay out of (Autoclicker's own strip).</param>
        /// <param name="same">The first of the others it can't be told from, or -1.</param>
        public static string FindLook(IList<Shot> shots, IList<Point> avoid, IList<Shot> others, out int same, out string problem, Rectangle skip = default(Rectangle))
        {
            same = -1; problem = null;
            var now = shots[0];
            int w = now.Area.Width, h = now.Area.Height;
            if (w < 60 || h < 60) { problem = "That window is too small"; return null; }
            const int Cols = 44, Rows = 28;
            var spots = new List<Point>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    // every other row is half a step to the side, so columns of the game's layout don't all fall between spots
                    int x = (int)((c + (r % 2 == 0 ? 0.3 : 0.8)) * w / Cols), y = (int)((r + 0.5) * h / Rows);
                    if (x < 4 || y < 4 || x >= w - 4 || y >= h - 4) continue;
                    if (avoid != null && avoid.Any(a => Math.Abs(a.X - now.Area.X - x) < w / 14 + 30 && Math.Abs(a.Y - now.Area.Y - y) < h / 14 + 30)) continue;
                    if (skip.Contains(now.Area.X + x, now.Area.Y + y)) continue;
                    int col = now.At(x, y);
                    if (shots.Any(s => s.Area.Size == now.Area.Size && Apart(s.At(x, y), col) > 10)) continue;
                    if (Apart(now.At(x - 2, y), col) > 20 || Apart(now.At(x + 2, y), col) > 20 || Apart(now.At(x, y - 2), col) > 20 || Apart(now.At(x, y + 2), col) > 20) continue;
                    spots.Add(new Point(x, y));
                }
            if (spots.Count < LookSpots) { problem = "Almost everything on this screen moves"; return null; }
            var differs = new int[others == null ? 0 : others.Count];
            var picked = new List<Point>();
            Func<int, Point, bool> differ = (o, p) => Apart(others[o].Part((p.X + 0.5) / w, (p.Y + 0.5) / h), now.At(p.X, p.Y)) > LookTol + 14;
            double diag = Math.Sqrt((double)w * w + (double)h * h);
            while (picked.Count < LookSpots)
            {
                Point best = Point.Empty; double top = -1;
                foreach (var p in spots)
                {
                    double far = 0.35, hue = 90;
                    foreach (var q in picked)
                    {
                        far = Math.Min(far, Math.Sqrt((double)(p.X - q.X) * (p.X - q.X) + (double)(p.Y - q.Y) * (p.Y - q.Y)) / diag);
                        hue = Math.Min(hue, Apart(now.At(p.X, p.Y), now.At(q.X, q.Y)));
                    }
                    if (far <= 0) continue;
                    double v = far / 0.35 + hue / 90;
                    for (int o = 0; o < differs.Length; o++) if (differs[o] < 5 && differ(o, p)) v += 2;
                    if (v > top) { top = v; best = p; }
                }
                if (top < 0) break;
                picked.Add(best);
                for (int o = 0; o < differs.Length; o++) if (differ(o, best)) differs[o]++;
            }
            if (picked.Count < LookSpots) { problem = "Almost everything on this screen moves"; return null; }
            for (int o = 0; o < differs.Length && same < 0; o++) if (picked.Count - differs[o] >= Need(picked.Count)) same = o;
            var cond = Cond.Check(Cond.K.Look);
            cond.Pts = picked.SelectMany(p => new[] { p.X + now.Area.X, p.Y + now.Area.Y, now.At(p.X, p.Y) }).ToArray();
            return Logic.CondText(cond);
        }

        /// <summary>A look's check against a picture of the screen (null: it's not only a look).</summary>
        public static bool? Matches(string check, Shot s)
        {
            Cond c; string err;
            if (s == null || !Logic.TryParseCond(check, out c, out err) || c.Kind != Cond.Op.Check || c.What != Cond.K.Look) return null;
            return LookTrue(c.Pts, (x, y) => s.Area.Contains(x, y) ? s.At(x - s.Area.X, y - s.Area.Y) : -1);
        }

        public static bool LookTrue(int[] pts, Func<int, int, int> pixel)
        {
            int n = pts == null ? 0 : pts.Length / 3, hits = 0, covered = 0;
            for (int i = 0; i < n; i++)
            {
                int c = pixel(pts[i * 3], pts[i * 3 + 1]);
                if (c == Covered) covered++;
                else if (c >= 0 && Logic.ColorNear(c, pts[i * 3 + 2], LookTol)) hits++;
                else if (i + 1 - hits - covered > n - Need(n)) return false;
            }
            // spots behind Autoclicker's own window don't count, as long as at least half of them can be seen
            int seen = n - covered;
            return n > 0 && seen * 2 >= n && hits >= Need(seen);
        }

        // ---------------- learning the ways by watching you play ----------------

        /// <summary>Which place was on the screen at a moment of the recording (null: none it knows).</summary>
        public struct Seen { public int T; public string Name; }

        public class Learned
        {
            public class Trip { public string From, To; public List<MacroStep> Steps = new List<MacroStep>(); public bool Again; }
            public List<Trip> Ways = new List<Trip>();
            /// <summary>What was done on a place before leaving it, by its name.</summary>
            public Dictionary<string, List<MacroStep>> Jobs = new Dictionary<string, List<MacroStep>>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>A screen that changes this long after the last thing you did changed by itself.</summary>
        public const int ByItselfMs = 5000;

        /// <summary>
        /// Splits a recording where the place changes. What you did last on a place and until the next one shows is the way
        /// between them; what you did there before that is what you do on that place.
        /// </summary>
        public static Learned Learn(List<MacroRecorder.Ev> evs, List<Seen> seen)
        {
            var res = new Learned();
            var visits = new List<int[]>();       // first seen, last seen, first look it was gone (or the last look)
            var names = new List<string>();
            for (int i = 0; i < seen.Count; i++)
            {
                if (seen[i].Name == null) continue;
                int gone = i + 1 < seen.Count ? seen[i + 1].T : int.MaxValue;
                if (names.Count > 0 && Same(names[names.Count - 1], seen[i].Name)) { var v = visits[visits.Count - 1]; v[1] = seen[i].T; v[2] = gone; }
                else { names.Add(seen[i].Name); visits.Add(new[] { seen[i].T, seen[i].T, gone }); }
            }
            Func<MacroRecorder.Ev, bool> starts = e => e.Down || e.Wheel != 0;
            var used = new bool[evs.Count];
            for (int v = 0; v < visits.Count; v++)
            {
                var a = visits[v];
                int from = a[0], leave;
                string onto = null;
                bool last = v == visits.Count - 1;
                if (last) leave = evs.Count;
                else
                {
                    int next = visits[v + 1][0];
                    // the input that left: one that came just as the place went away, else the last one before that
                    leave = evs.FindIndex(e => starts(e) && e.T > a[1] && e.T <= Math.Min(next, a[2]));
                    if (leave < 0)
                    {
                        leave = evs.FindLastIndex(e => starts(e) && e.T >= from && e.T <= a[1]);
                        // it came long before the place went away, so it isn't why (but what came after the place went is part of the way)
                        if (leave >= 0 && a[1] - evs[leave].T > ByItselfMs) leave = -1;
                        if (leave < 0) leave = evs.FindIndex(e => starts(e) && e.T > a[1] && e.T <= next);
                    }
                    var trip = new Learned.Trip { From = names[v], To = names[v + 1] };
                    if (leave >= 0)
                    {
                        // keys held together with the one that left (Ctrl, Shift) belong to it
                        for (int k = 0; k < leave; k++) if (evs[k].Down && !used[k] && !evs[k].Mouse && UpOf(evs, k) > leave) { leave = k; break; }
                        trip.Steps = MacroRecorder.Compile(Take(evs, used, leave, next));
                        // the same click or key a few times before it: it takes more than one, so the way is "again until it's there"
                        int gap, first = Repeats(evs, used, leave, from, out gap);
                        if (first < leave && trip.Steps.Count == 1 && (trip.Steps[0].Kind == StepKind.Click || trip.Steps[0].Kind == StepKind.Press))
                        {
                            int took = evs[leave].T - evs[first].T;
                            if (Enumerable.Range(first, leave - first + 1).Count(k => starts(evs[k])) >= 3) onto = trip.To;   // like a fight: getting there is what you do here
                            Take(evs, used, first, evs[leave].T);   // they belong to the way, not to what you do there
                            trip.Steps = UntilAt(trip.To, trip.Steps[0], gap, took);
                            trip.Again = true;
                            leave = first;
                        }
                    }
                    var was = res.Ways.FirstOrDefault(x => Same(x.From, trip.From) && Same(x.To, trip.To));
                    if (was == null) res.Ways.Add(trip);
                    else if (trip.Again ? !was.Again : trip.Steps.Count > 0 && !was.Again && (was.Steps.Count == 0 || trip.Steps.Count < was.Steps.Count))
                    {
                        was.Steps = trip.Steps;   // the shortest time you did it, but one that goes on until it's there always works
                        was.Again = trip.Again;
                    }
                    if (leave < 0) leave = evs.FindIndex(e => e.T > next);
                    if (leave < 0) leave = evs.Count;
                }
                var job = MacroRecorder.Compile(Take(evs, used, evs.FindIndex(e => e.T >= from), leave < evs.Count ? evs[leave].T - 1 : int.MaxValue));
                if (onto != null) job.Add(new MacroStep { Kind = StepKind.Call, X = GoCall, Text = onto, Ms = GoLimit });
                if (job.Count > 0) res.Jobs[names[v]] = job;
            }
            return res;
        }

        /// <summary>Where the same click or key as this one began, over and over with nothing else in between. gap: the usual time between them.</summary>
        static int Repeats(List<MacroRecorder.Ev> evs, bool[] used, int last, int from, out int gap)
        {
            var e = evs[last];
            int first = last;
            var gaps = new List<int>();
            for (int k = last - 1; k >= 0 && evs[k].T >= from; k--)
            {
                var o = evs[k];
                if (o.Wheel == 0 && !o.Down) continue;
                bool same = !used[k] && e.Wheel == 0 && o.Matches(e) && (!e.Mouse || Math.Abs(o.X - e.X) + Math.Abs(o.Y - e.Y) <= 24);
                if (!same || evs[first].T - o.T > 3000) break;
                gaps.Add(evs[first].T - o.T);
                first = k;
            }
            gaps.Sort();
            gap = gaps.Count == 0 ? 0 : gaps[gaps.Count / 2];
            return first;
        }

        const int AgainMs = 2000;   // a way that goes on until it's there has already looked

        /// <summary>One step again and again until a place is on the screen.</summary>
        static List<MacroStep> UntilAt(string place, MacroStep step, int gap, int took)
        {
            var l = Logic.NewBlock(BlockType.Until);
            l[0].Text = "at \"" + place + "\"";
            l[0].Ms = Math.Max(8000, Math.Min(600000, (took / 1000 + 1) * 3000));
            l.Insert(1, step);
            l.Insert(2, new MacroStep { Kind = StepKind.Wait, Ms = Math.Max(50, (gap + 5) / 10 * 10) });
            return l;
        }

        static int UpOf(List<MacroRecorder.Ev> evs, int down)
        {
            for (int k = down + 1; k < evs.Count; k++) if (!evs[k].Down && evs[k].Matches(evs[down])) return k;
            return -1;
        }

        /// <summary>The events that start from an index until a time, with the release of everything pressed in between.</summary>
        static List<MacroRecorder.Ev> Take(List<MacroRecorder.Ev> evs, bool[] used, int from, int until)
        {
            var l = new List<KeyValuePair<int, MacroRecorder.Ev>>();
            if (from < 0) return new List<MacroRecorder.Ev>();
            for (int k = from; k < evs.Count && evs[k].T <= until; k++)
            {
                if (used[k] || !(evs[k].Down || evs[k].Wheel != 0)) continue;
                used[k] = true;
                l.Add(new KeyValuePair<int, MacroRecorder.Ev>(k, evs[k]));
                int up = evs[k].Wheel != 0 ? -1 : UpOf(evs, k);
                if (up >= 0 && !used[up]) { used[up] = true; l.Add(new KeyValuePair<int, MacroRecorder.Ev>(up, evs[up])); }
            }
            return l.OrderBy(x => x.Key).Select(x => x.Value).ToList();
        }

        /// <summary>
        /// Puts what was learned in the macro: new ways at the end, known ones with the new steps, and what you did on a place in
        /// its block when that's still empty. An empty macro also gets "Play the map", so Start does it all. Gives a line about it.
        /// </summary>
        public static string Merge(List<MacroStep> st, Learned l, int max)
        {
            int added = 0, changed = 0, jobs = 0;
            bool full = false;
            foreach (var kv in l.Jobs)
            {
                var sh = Logic.Build(st);
                int at = st.FindIndex(s => IsPlace(s) && Same(s.Text, kv.Key));
                if (at < 0 || Logic.Inside(st, sh, at) > 0) continue;
                if (st.Count + kv.Value.Count > max) { full = true; continue; }
                st.InsertRange(at + 1, kv.Value);
                jobs++;
            }
            foreach (var w in l.Ways)
            {
                var sh = Logic.Build(st);
                string a, b;
                int at = st.FindIndex(s => IsWay(s) && Ends(s, out a, out b) && Same(a, w.From) && Same(b, w.To));
                if (at >= 0)
                {
                    if (w.Steps.Count == 0) continue;
                    int has = Math.Min(st.Count, sh.End[at]) - at - 1;
                    if (st.Count - has + w.Steps.Count > max) { full = true; continue; }
                    st.RemoveRange(at + 1, has);
                    st.InsertRange(at + 1, w.Steps);
                    if (w.Again) st[at].Ms = AgainMs;
                    changed++;
                    continue;
                }
                if (st.Count + w.Steps.Count + 2 > max) { full = true; continue; }
                st.AddRange(NewWay(w.From, w.To, w.Steps));
                if (w.Again) st[st.Count - w.Steps.Count - 2].Ms = AgainMs;
                added++;
            }
            if (st.Count > 0 && st.Count < max && st.Any(IsPlace) && Logic.Build(st).OnlyActions)
                st.Insert(0, Read(st).Places.Any(p => p.Auto) ? new MacroStep { Kind = StepKind.Call, X = MapCall, Ms = GoLimit } : new MacroStep { Kind = StepKind.Call, X = HereCall, Ms = HereLimit });
            var parts = new List<string>();
            if (added > 0) parts.Add(added + (added == 1 ? " new way" : " new ways"));
            if (changed > 0) parts.Add(changed + (changed == 1 ? " way updated" : " ways updated"));
            if (jobs > 0) parts.Add("what you did on " + jobs + (jobs == 1 ? " place" : " places"));
            return (parts.Count == 0 ? "" : string.Join(", ", parts)) + (full ? (parts.Count == 0 ? "" : ". ") + "Some of it didn't fit (" + max + " steps is the limit)" : "");
        }

        // ---------------- where the places are drawn ----------------

        /// <summary>
        /// Each place's spot on the map, 0 to 1 both ways. Ones you dragged stay where you put them; the others sit in columns by
        /// how many ways they are from the first place.
        /// </summary>
        public static PointF[] Layout(IList<MacroStep> st, Map m)
        {
            int n = m.Places.Count;
            var at = new PointF[n];
            if (n == 0) return at;
            var depth = Enumerable.Repeat(-1, n).ToArray();
            for (int root = 0; root < n; root++)
            {
                if (depth[root] >= 0) continue;
                depth[root] = root == 0 ? 0 : depth.Max() + (m.Ways.Any(w => w.From == root || w.To == root) ? 1 : 0);
                var q = new Queue<int>();
                q.Enqueue(root);
                while (q.Count > 0)
                {
                    int a = q.Dequeue();
                    foreach (var w in m.Ways.Where(x => x.From == a && depth[x.To] < 0)) { depth[w.To] = depth[a] + 1; q.Enqueue(w.To); }
                }
            }
            int cols = depth.Max() + 1;
            for (int c = 0; c < cols; c++)
            {
                var here = Enumerable.Range(0, n).Where(i => depth[i] == c).ToList();
                for (int k = 0; k < here.Count; k++)
                    at[here[k]] = new PointF(cols == 1 ? 0.5f : 0.02f + 0.96f * c / (cols - 1),
                                             here.Count > 2 ? k / (here.Count - 1f) : here.Count == 2 ? 0.2f + 0.6f * k : cols > 2 ? (c % 2 == 0 ? 0.36f : 0.64f) : 0.5f);
            }
            for (int i = 0; i < n; i++)
            {
                var s = st[m.Places[i].Row];
                if (s.Ms2 > 0 && s.Target > 0) at[i] = new PointF(Math.Min(1000, s.Ms2 - 1) / 1000f, Math.Min(1000, s.Target - 1) / 1000f);
            }
            return at;
        }
    }
}
