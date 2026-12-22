using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AC
{
    // ---------------- Circuit tab: the macro as a node graph ----------------
    //
    // The macro stays a flat list of steps (so every other feature keeps working). This file works out,
    // from that list, the blocks to draw (one per step, plus Start and End), the wires between them
    // (where the run goes next: true / false, body / done, a jump back to a loop), and where each
    // block sits. Branch markers (Else, Timed out...) and End rows aren't blocks: they become the
    // wires of the block they belong to. Else if is a block of its own, on its If's "false" wire.

    /// <summary>One way out of a block: a wire to the block the run goes to next.</summary>
    class FlowPort
    {
        public string Label = "";
        /// <summary>The block it goes to: a step's index, or FlowGraph.Start / End / Return / Stop / None.</summary>
        public int Target = FlowGraph.None;
        /// <summary>A new step put on this wire goes in the list here (-1: this wire can't take one).</summary>
        public int InsertAt = -1;
        /// <summary>The wire's kind: 0 plain, 1 yes (true), 2 no (false, timed out, failed).</summary>
        public int Tone;
        /// <summary>Dotted: not where the run goes, just what it uses (Call to its Action).</summary>
        public bool Dashed;
    }

    /// <summary>A block in the graph: a step (Step = its index), or Start / End.</summary>
    class FlowNode
    {
        public int Step;
        public string Tag = "", Text = "", Note = "";
        public Color Color;
        public bool Off;
        public readonly List<FlowPort> Ports = new List<FlowPort>();
        /// <summary>Where it sits, in graph units (unscaled pixels at 100%).</summary>
        public RectangleF Box;
        /// <summary>Moved by hand (not where the automatic layout put it).</summary>
        public bool Placed;
        /// <summary>Where the automatic layout put it (hand moves are kept as a nudge from here).</summary>
        public PointF Auto;
        /// <summary>The small picture in its header (a Glyphs name).</summary>
        public string Icon = "";
        /// <summary>What's wrong with it (the same words as in the Macro tab), or empty.</summary>
        public string Problem = "";
        /// <summary>A block with steps inside: it can fold into one block (Folded: it is now).</summary>
        public bool CanFold, Folded;
        /// <summary>How many steps are inside a block.</summary>
        public int Inside;
        /// <summary>It has an on / off switch (Else and End rows go with their block).</summary>
        public bool HasSwitch;
        /// <summary>What it looks for or where it acts, drawn on the block: a picture, a color, or spots on a tiny screen (0-1).</summary>
        public Bitmap Pic;
        public Color? Swatch;
        public PointF[] Spots;
        public bool SpotArea;
        public FlowGraph Graph;
        public bool IsStep { get { return Step >= 0; } }

        /// <summary>Where wires come in: the left side (top when the graph goes down).</summary>
        public PointF In
        {
            get
            {
                if (Graph != null && Graph.Vertical) return new PointF(Box.Left + Box.Width / 2f, Box.Top);
                float hh = Graph == null ? 22 : Graph.HeadH;
                return new PointF(Box.Left, Box.Top + hh + (Box.Height - hh) / 2f);
            }
        }

        /// <summary>Where wire k leaves: down the right side (along the bottom when the graph goes down).</summary>
        public PointF Out(int k)
        {
            int n = Math.Max(1, Ports.Count);
            if (Graph != null && Graph.Vertical) return new PointF(Box.Left + Box.Width * (k + 0.5f) / n, Box.Bottom);
            float hh = Graph == null ? 22 : Graph.HeadH;
            float body = Box.Height - hh;
            return new PointF(Box.Right, Box.Top + hh + body * (k + 0.5f) / n);
        }
    }

    /// <summary>How the graph is drawn: small blocks, top to bottom, and which blocks are folded (by step).</summary>
    class FlowOptions
    {
        public bool Compact, Vertical;
        public HashSet<int> Folded = new HashSet<int>();
    }

    class FlowGraph
    {
        Places.Map map;
        public const int Start = -1, End = -2, Return = -3, Stop = -4, None = int.MinValue;
        /// <summary>Block sizes and the gaps between them (graph units). Compact blocks are smaller.</summary>
        public float NodeW = 176, NodeH = 58, HeadH = 22, PortH = 20, GapX = 70, GapY = 30, PortW = 76;
        /// <summary>Top to bottom (wires leave from the bottom) instead of left to right.</summary>
        public bool Vertical;
        public bool Compact;
        /// <summary>The main line wraps when it gets longer than this (graph units).</summary>
        float wrapW = 1240;
        HashSet<int> folded = new HashSet<int>();
        int[] foldTop;

        public readonly List<FlowNode> Nodes = new List<FlowNode>();
        readonly Dictionary<int, FlowNode> byKey = new Dictionary<int, FlowNode>();
        public FlowNode Find(int key) { FlowNode n; return byKey.TryGetValue(key, out n) ? n : null; }
        /// <summary>Everything, in graph units.</summary>
        public RectangleF Bounds;

        IList<MacroStep> st;
        Shape sh;
        int n;

        // ---------------- building ----------------

        public static FlowGraph Build(IList<MacroStep> steps, Func<int, string> slotName, float wrap = 1240, FlowOptions opt = null)
        {
            opt = opt ?? new FlowOptions();
            var g = new FlowGraph { Vertical = opt.Vertical, Compact = opt.Compact, folded = opt.Folded ?? new HashSet<int>() };
            if (opt.Compact) { g.NodeW = 142; g.NodeH = 42; g.HeadH = 19; g.PortH = 16; g.GapX = 54; g.GapY = 22; g.PortW = 62; }
            if (opt.Vertical) { g.GapX = opt.Compact ? 28 : 38; g.GapY = opt.Compact ? 46 : 58; }
            g.wrapW = Math.Max(g.LA * 2 + g.GA, wrap);
            g.Make(steps ?? new List<MacroStep>(), slotName);
            return g;
        }

        /// <summary>
        /// Every macro you use as a block, with a wire to each macro it runs. Macros that nothing runs start a row;
        /// the ones they run sit to their right. Macros with no wires at all go in rows under that.
        /// </summary>
        public static FlowGraph BuildMap(IList<MacroStep>[] slots, Func<int, string> name, Func<int, string> about, int current, float wrap = 1240)
        {
            var g = new FlowGraph { st = new List<MacroStep>(), GapX = 96, GapY = 34 };
            g.sh = Logic.Build(g.st);
            g.foldTop = new int[0];
            int n = slots.Length;
            var runs = new List<KeyValuePair<int, int>>[n];   // macro -> (macro it runs, how many steps do)
            var called = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                runs[i] = slots[i].Where(s => s.Kind == StepKind.RunMacro && !s.Off && s.Count >= 0 && s.Count < n).GroupBy(s => s.Count)
                                  .Select(x => new KeyValuePair<int, int>(x.Key, x.Count())).ToList();
                foreach (var r in runs[i]) called.Add(r.Key);
            }
            // a macro that ends up running itself
            Func<int, bool> circles = from =>
            {
                var seen = new HashSet<int>(); var todo = new Stack<int>(runs[from].Select(r => r.Key));
                while (todo.Count > 0) { int k = todo.Pop(); if (k == from) return true; if (seen.Add(k)) foreach (var r in runs[k]) todo.Push(r.Key); }
                return false;
            };
            for (int i = 0; i < n; i++)
            {
                if (slots[i].Count == 0 && !called.Contains(i) && i != current) continue;
                var node = g.Add(i, name(i), about(i), Theme.Kinds[i % Theme.Kinds.Length], runs[i].Count > 0 ? "branch" : "keyboard");
                foreach (var r in runs[i]) node.Ports.Add(new FlowPort { Label = r.Value > 1 ? "runs it " + r.Value + "×" : "runs it", Target = r.Key });
                if (slots[i].Count == 0 && called.Contains(i)) node.Problem = "Another macro runs this one, but it's empty";
                else if (circles(i)) node.Problem = "It ends up running itself";
            }
            var done = new HashSet<int>();
            float y = 0;
            Func<FlowNode, float, float, float> place = null;
            place = (node, x, top) =>
            {
                done.Add(node.Step);
                node.Box = new RectangleF(x, top, g.NodeW, g.BoxH(node));
                float yy = top;
                bool any = false;
                foreach (var p in node.Ports)
                {
                    var to = g.Find(p.Target);
                    if (to == null || done.Contains(p.Target)) continue;
                    yy = place(to, x + g.NodeW + g.GapX, yy) + g.GapY;
                    any = true;
                }
                return Math.Max(node.Box.Bottom, any ? yy - g.GapY : top);
            };
            // the ones nothing else runs first, then whatever is left in circles
            foreach (var node in g.Nodes.Where(x => x.Ports.Count > 0 && !called.Contains(x.Step)).Concat(g.Nodes.Where(x => x.Ports.Count > 0)).ToList())
                if (!done.Contains(node.Step)) y = place(node, 0, y) + g.GapY * 1.4f;
            float cx = 0;
            foreach (var node in g.Nodes)
            {
                if (done.Contains(node.Step)) continue;
                if (cx > 0 && cx + g.NodeW > Math.Max(400, wrap)) { cx = 0; y += g.NodeH + g.GapY; }
                node.Box = new RectangleF(cx, y, g.NodeW, g.BoxH(node));
                cx += g.NodeW + 40;
            }
            foreach (var node in g.Nodes) { node.Auto = node.Box.Location; g.Bounds = g.Bounds.IsEmpty ? node.Box : RectangleF.Union(g.Bounds, node.Box); }
            return g;
        }

        void Make(IList<MacroStep> steps, Func<int, string> slotName)
        {
            st = steps;
            n = steps.Count;
            sh = Logic.Build(steps);
            FindFolds();

            var start = Add(Start, "START", "Press Start to play", Theme.Accent2, "play");
            start.Ports.Add(new FlowPort { Label = "", Target = FallTo(0), InsertAt = 0 });
            for (int i = 0; i < n; i++)
            {
                var s = st[i];
                if (s.Kind == StepKind.End) continue;
                if (s.Kind == StepKind.Branch && !(Logic.RT(s) == BranchType.ElseIf && sh.Open[i] >= 0)) continue;
                if (foldTop[i] >= 0) continue;   // inside a folded block
                var node = Add(i, Tag(s), Text(s, slotName), NodeColor(i), IconOf(s));
                node.Off = s.Off;
                node.Note = s.Note ?? "";
                node.HasSwitch = s.HasSwitch;
                if (sh.IsOpener(i))
                {
                    node.Inside = Logic.Inside(st, sh, i);
                    node.CanFold = node.Inside > 0;
                    node.Folded = node.CanFold && folded.Contains(i);
                }
                if (node.Folded) FoldedPorts(node, i); else AddPorts(node, i);
            }
            Add(End, "END", "Round done, starts again", Theme.Accent1, "check");
            // a wire into a folded block's inside goes to the folded block
            foreach (var node in Nodes)
                foreach (var p in node.Ports)
                    if (p.Target >= 0 && p.Target < n && foldTop[p.Target] >= 0) p.Target = foldTop[p.Target];
            Layout();
        }

        FlowNode Add(int key, string tag, string text, Color c, string icon)
        {
            var node = new FlowNode { Step = key, Tag = tag, Text = text, Color = c, Icon = icon, Graph = this };
            Nodes.Add(node);
            byKey[key] = node;
            return node;
        }

        /// <summary>For each row: the outermost folded block it's hidden in (-1: it shows).</summary>
        void FindFolds()
        {
            foldTop = new int[n];
            for (int i = 0; i < n; i++)
            {
                int o = sh.Open[i];
                int p = o >= 0 && o != i ? o : sh.Parent[i];   // Else / End rows: their block
                int top = -1;
                for (int guard = 0; p >= 0 && guard < n; guard++, p = sh.Parent[p])
                    if (folded.Contains(p) && sh.IsOpener(p) && Logic.Inside(st, sh, p) > 0) top = p;
                foldTop[i] = top;
            }
        }

        /// <summary>The block a row shows in: itself, the folded block it's inside, or null when it isn't a block.</summary>
        public FlowNode Shown(int key)
        {
            if (key >= 0 && key < n && foldTop != null && foldTop[key] >= 0) key = foldTop[key];
            return Find(key);
        }

        /// <summary>A folded block: one wire out, past its End (Actions and Whenever go back where they were called).</summary>
        void FoldedPorts(FlowNode node, int o)
        {
            if (IsSide(o)) { node.Ports.Add(P("back", Return, -1)); return; }
            node.Ports.Add(P(Logic.IsLoop(Logic.BT(st[o])) ? "done" : "then", After(o), AfterAt(o)));
        }

        static string IconOf(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.Click: case StepKind.Move: case StepKind.Scroll: case StepKind.Drag: return "cursor";
                case StepKind.Press: case StepKind.Hold: case StepKind.Down: case StepKind.Up: case StepKind.Type: return "keyboard";
                case StepKind.Wait: return "clock";
                case StepKind.WaitColor: return "eye";
                case StepKind.WaitImage: return "image";
                case StepKind.WaitWindow: return "window";
                case StepKind.Repeat: return "loop";
                case StepKind.If: return "branch";
                case StepKind.Counter: return "hash";
                case StepKind.FindAny: return "search";
                case StepKind.RunMacro: return "play";
                case StepKind.SetVar: return "pencil";
                case StepKind.ReadNumber: return "hash";
                case StepKind.Screenshot: return "image";
                case StepKind.Jump: return "right";
                case StepKind.Call: return Places.IsGo(s) ? "route" : Places.IsHere(s) ? "target" : Places.IsMap(s) ? "map" : "play";
                case StepKind.Branch: return "branch";
                case StepKind.Block:
                    switch (Logic.BT(s))
                    {
                        case BlockType.If: return "branch";
                        case BlockType.Loop: case BlockType.While: case BlockType.Until: return "loop";
                        case BlockType.WaitUntil: return "clock";
                        case BlockType.Random: return "dice";
                        case BlockType.Choose: return "list";
                        case BlockType.Try: return "check";
                        case BlockType.Action: return Places.IsPlace(s) ? "map" : Places.IsWay(s) ? "route" : Places.IsLost(s) ? "search" : Places.IsPop(s) ? "window" : "bookmark";
                        case BlockType.Whenever: return "eye";
                        case BlockType.Idle: return "clock";
                    }
                    break;
            }
            return "more";
        }

        /// <summary>Which of a block's wires a move of the run from it to step <paramref name="to"/> went along (-1: none).</summary>
        public int PortTo(FlowNode from, int to)
        {
            if (from == null) return -1;
            var b = to == Start ? Find(Start) : Shown(to);
            if (b == from && from.IsStep && b.Step != to) return -1;   // inside the same folded block
            int bk = b == null ? None : b.Step;
            for (int k = 0; k < from.Ports.Count; k++) if (from.Ports[k].Target == bk) return k;
            // the round ended, or it went back to where an Action was called
            for (int k = 0; k < from.Ports.Count; k++)
            {
                int t = from.Ports[k].Target;
                if (t == End || t == Return || t == Stop || t == Start) return k;
            }
            return from.Ports.Count == 1 ? 0 : -1;
        }

        /// <summary>
        /// All the wires a move of the run went along, in order. Mostly one. What the run only passes isn't a move of its
        /// own: a loop's next lap and its end, the way back from an Action, a new round. So those moves go back into the
        /// loop's block and out of "each lap" or "done", through the Else ifs, out of the Call's "then", and along Start's.
        /// </summary>
        public List<KeyValuePair<FlowNode, int>> PathTo(int from, int to)
        {
            var none = new List<KeyValuePair<FlowNode, int>>();
            var a = from < 0 ? Find(Start) : Shown(from);
            var goal = Shown(to);
            if (a == null || goal == null || (goal == a && a.IsStep && a.Step != to)) return none;   // inside one folded block
            bool main = foldTop == null || from < 0 || foldTop[from] < 0;

            // it passes a Whenever's own row without running it: the wires go around it
            if (main && from >= 0 && IsWatch(from))
            {
                int f = FallTo(sh.End[from] + 1);
                var start = Find(Start);
                if (f != End || start == null || start.Ports.Count == 0) return none;
                return new List<KeyValuePair<FlowNode, int>> { new KeyValuePair<FlowNode, int>(start, 0) };
            }
            int want = goal.Step;
            if (to >= 0 && IsWatch(to)) want = FallTo(sh.End[to] + 1);

            var path = Way(a, -1, want);
            if (path != null) return path;

            // a Whenever came true: its steps run first, then the run goes on where it was
            for (int p = to >= 0 ? sh.Parent[to] : -1; p >= 0; p = sh.Parent[p])
                if (IsWatch(p) && !(from > p && from < sh.End[p]))
                {
                    path = Way(Shown(p), -1, want) ?? none;
                    if (a.Ports.Count == 1 && a.Step != p) path.Insert(0, new KeyValuePair<FlowNode, int>(a, 0));
                    return path;
                }
            // a step failed: out of the Try's "if it fails"
            for (int p = from >= 0 ? sh.Parent[from] : -1; p >= 0; p = sh.Parent[p])
                if (Logic.BT(st[p]) == BlockType.Try && Find(p) != null && Find(p).Ports.Count > 1)
                {
                    path = Way(Find(p), 1, want);
                    if (path != null) return path;
                }
            // a step of a way failed: back to the Go to that took it
            for (int p = from >= 0 ? sh.Parent[from] : -1; p >= 0; p = sh.Parent[p])
                if (Places.IsWay(st[p]) || Places.IsLost(st[p]) || Places.IsPop(st[p]))
                    foreach (var go in Nodes.Where(x => x.Ports.Any(q => q.Dashed && q.Target == p)))
                    {
                        path = Way(go, -1, want);
                        if (path != null) return path;
                    }
            // it failed in an Action the Try called
            foreach (var x in Nodes)
                if (x.IsStep && x.Ports.Count > 1 && st[x.Step].Kind == StepKind.Block && Logic.BT(st[x.Step]) == BlockType.Try && x.Ports[1].Target == want)
                    return new List<KeyValuePair<FlowNode, int>> { new KeyValuePair<FlowNode, int>(x, 1) };
            // it failed in an Action or a place, and the Try it came from has nothing in "if it fails"
            bool watched = false;
            for (int p = from; p >= 0; p = sh.Parent[p]) watched |= IsWatch(p);
            foreach (var x in Nodes)
                if (!watched && x.IsStep && x.Ports.Count > 1 && st[x.Step].Kind == StepKind.Block && Logic.BT(st[x.Step]) == BlockType.Try)
                {
                    path = Way(x, 1, want);
                    if (path != null) return path;
                }
            // back to where a Whenever came in between
            path = Way(a, -1, Return);
            if (path != null) return path;
            // a jump no wire shows
            int k = PortTo(a, to);
            if (k >= 0) none.Add(new KeyValuePair<FlowNode, int>(a, k));
            return none;
        }

        /// <summary>The wires from a block (only out of one of them, or -1) to a block, End or Return, through what the run passes.</summary>
        List<KeyValuePair<FlowNode, int>> Way(FlowNode a, int only, int goal)
        {
            if (a == null) return null;
            var came = new Dictionary<FlowNode, KeyValuePair<FlowNode, int>>();
            var open = new Queue<KeyValuePair<FlowNode, int>>();
            open.Enqueue(new KeyValuePair<FlowNode, int>(a, only));
            var last = new KeyValuePair<FlowNode, int>();
            while (open.Count > 0 && last.Key == null)
            {
                var o = open.Dequeue();
                var x = o.Key;
                for (int k = 0; k < x.Ports.Count && last.Key == null; k++)
                {
                    if (o.Value >= 0 && k != o.Value) continue;
                    var wire = new KeyValuePair<FlowNode, int>(x, k);
                    int t = x.Ports[k].Target;
                    if (t == Return && goal != Return)
                    {
                        // on with what comes after the Call of the Action it's in
                        int act = x.Step >= 0 ? sh.Parent[x.Step] : -1;
                        while (act >= 0 && Logic.BT(st[act]) != BlockType.Action) act = sh.Parent[act];
                        if (act < 0 && x.Step >= 0 && IsSide(x.Step)) act = x.Step;   // folded
                        foreach (var call in Nodes)
                            if (call != a && !came.ContainsKey(call) && call.Ports.Any(p => p.Dashed && p.Target == act))
                            {
                                came[call] = wire;
                                // Go to looks where it is and may take another way, and so does what ran Lost
                                bool again = call.IsStep && act >= 0 && (Places.IsWay(st[act]) || Places.IsLost(st[act]) || Places.IsPop(st[act]));
                                open.Enqueue(new KeyValuePair<FlowNode, int>(call, again ? -1 : 0));
                            }
                        continue;
                    }
                    if (t == goal && (t < 0 || !Holds(t, x.Step))) { last = wire; continue; }
                    if (t == End) t = Start;
                    var y = t == Start || t >= 0 ? Find(t) : null;
                    // the run doesn't stop at the loop it's in, at an Else if, at the top, or at the Action it calls
                    if (y == null || y == a || came.ContainsKey(y) || !(t == Start || st[t].Kind == StepKind.Branch || Holds(t, x.Step) || x.Ports[k].Dashed)) continue;
                    came[y] = wire;
                    open.Enqueue(new KeyValuePair<FlowNode, int>(y, -1));
                }
            }
            if (last.Key == null) return null;
            var path = new List<KeyValuePair<FlowNode, int>> { last };
            while (path[0].Key != a) path.Insert(0, came[path[0].Key]);
            return path;
        }

        bool IsWatch(int i) { return sh.IsOpener(i) && (Logic.BT(st[i]) == BlockType.Whenever || Places.IsPop(st[i])); }

        /// <summary>Step i is inside the loop that starts at step o.</summary>
        bool Holds(int o, int i)
        {
            return o >= 0 && o < n && i > o && i < sh.End[o] && st[o].Kind == StepKind.Block && Logic.IsLoop(Logic.BT(st[o]));
        }

        static string Tag(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.Block: return Logic.Tag(s);
                case StepKind.Branch: return Logic.BranchTags[(int)Logic.RT(s)];
                case StepKind.Jump: return Logic.JumpTags[(int)Logic.JT(s)];
                case StepKind.Call: return Logic.Tag(s);
            }
            return StepRow.KindNames[(int)s.Kind].ToUpperInvariant();
        }

        static string Text(MacroStep s, Func<int, string> slotName)
        {
            string t;
            if (Logic.IsLogic(s.Kind)) t = Logic.RowText(s);
            else
            {
                try { t = StepText.Describe(s, slotName ?? (k => "Macro " + (k + 1))); }
                catch { t = ""; }
            }
            if (string.IsNullOrEmpty(t)) t = s.Kind == StepKind.Block && Logic.HasCond(s) ? "pick what it checks" : "";
            return t.Length > 0 ? char.ToUpper(t[0], CultureInfo.CurrentCulture) + t.Substring(1) : t;
        }

        Color NodeColor(int i)
        {
            var s = st[i];
            return Logic.IsLogic(s.Kind) ? Logic.RowColor(st, sh, i) : StepRow.KindColor(s.Kind);
        }

        // ---------------- where the run goes ----------------

        /// <summary>The block the run reaches when it carries on into row i (markers and Ends lead elsewhere).</summary>
        int FallTo(int i)
        {
            for (int guard = 0; guard < n + 4; guard++)
            {
                if (i >= n) return End;
                var s = st[i];
                if (s.Kind == StepKind.Branch)
                {
                    // the end of a section: skip the other sections to the block's End
                    int o = sh.Open[i];
                    if (o < 0) { i++; continue; }
                    i = Math.Min(n, sh.End[o]);
                    continue;
                }
                if (s.Kind == StepKind.End)
                {
                    int o = sh.Open[i];
                    if (o < 0) { i++; continue; }
                    var t = Logic.BT(st[o]);
                    if (Logic.IsLoop(t)) return o;                                  // the next lap
                    if (t == BlockType.Action || t == BlockType.Whenever) return Return;
                    i++;
                    continue;
                }
                if (sh.IsOpener(i) && IsSide(i)) { i = Math.Min(n, sh.End[i]) + 1; continue; }   // runs only when called
                return i;
            }
            return End;
        }

        /// <summary>Actions and Whenever blocks don't run where they are: they sit on their own line below.</summary>
        bool IsSide(int o)
        {
            var t = Logic.BT(st[o]);
            return t == BlockType.Action || t == BlockType.Whenever;
        }

        int After(int o) { int e = sh.End[o]; return e >= n ? End : FallTo(e + 1); }
        int AfterAt(int o) { int e = sh.End[o]; return e >= n ? -1 : e + 1; }

        int Loop(int i)
        {
            for (int p = sh.Parent[i]; p >= 0; p = sh.Parent[p])
                if (Logic.IsLoop(Logic.BT(st[p]))) return p;
            return -1;
        }

        static FlowPort P(string label, int target, int insertAt, int tone = 0)
        {
            return new FlowPort { Label = label, Target = target, InsertAt = insertAt, Tone = tone };
        }

        void AddPorts(FlowNode node, int i)
        {
            var s = st[i];
            var ports = node.Ports;
            switch (s.Kind)
            {
                case StepKind.Block:
                {
                    if (!sh.IsOpener(i)) break;
                    var brs = sh.Br[i];
                    switch (Logic.BT(s))
                    {
                        case BlockType.If:
                            ports.Add(P("true", FallTo(i + 1), i + 1, 1));
                            ports.Add(NoPort(i, brs, -1));
                            return;
                        case BlockType.Loop: case BlockType.While: case BlockType.Until:
                            ports.Add(P(Logic.BT(s) == BlockType.Loop ? "each lap" : "while it goes", FallTo(i + 1), i + 1));
                            ports.Add(P("done", After(i), AfterAt(i)));
                            return;
                        case BlockType.WaitUntil:
                        {
                            ports.Add(P("it happened", FallTo(i + 1), i + 1, 1));
                            int b = brs.FirstOrDefault(x => Logic.RT(st[x]) == BranchType.TimedOut);
                            ports.Add(b > 0 ? P("timed out", FallTo(b + 1), b + 1, 2) : P("timed out", After(i), -1, 2));
                            return;
                        }
                        case BlockType.Try:
                        {
                            ports.Add(P("try", FallTo(i + 1), i + 1));
                            int b = brs.FirstOrDefault(x => Logic.RT(st[x]) == BranchType.IfFails);
                            ports.Add(b > 0 ? P("if it fails", FallTo(b + 1), b + 1, 2) : P("if it fails", Stop, -1, 2));
                            return;
                        }
                        case BlockType.Random:
                        {
                            var opts = brs.Where(x => Logic.RT(st[x]) == BranchType.Option).ToList();
                            int sum = opts.Sum(x => Math.Max(0, st[x].Count));
                            for (int k = 0; k < opts.Count; k++)
                            {
                                int b = opts[k];
                                int pct = sum > 0 ? (int)Math.Round(100.0 * Math.Max(0, st[b].Count) / sum) : 0;
                                ports.Add(P("option " + (k + 1) + " · " + pct + "%", FallTo(b + 1), b + 1));
                            }
                            if (ports.Count == 0) ports.Add(P("out", After(i), AfterAt(i)));
                            return;
                        }
                        case BlockType.Choose:
                        {
                            foreach (int b in brs)
                            {
                                var m = st[b];
                                string lbl = Logic.RT(m) == BranchType.Else ? "else" : Logic.RowText(m);
                                ports.Add(P(lbl, FallTo(b + 1), b + 1, Logic.RT(m) == BranchType.Else ? 2 : 0));
                            }
                            if (!brs.Any(b => Logic.RT(st[b]) == BranchType.Else)) ports.Add(P("none", After(i), -1, 2));
                            return;
                        }
                        case BlockType.Action:
                            ports.Add(P(Places.IsPlace(s) ? "what to do here" : Places.IsWay(s) ? "how to get there" : Places.IsPop(s) ? "when it shows up" : "runs", FallTo(i + 1), i + 1));
                            return;
                        case BlockType.Whenever:
                            ports.Add(P("when true", FallTo(i + 1), i + 1, 1));
                            return;
                        case BlockType.Idle:
                            ports.Add(P("you're away", FallTo(i + 1), i + 1));
                            return;
                    }
                    break;
                }
                case StepKind.Branch:   // Else if
                {
                    int o = sh.Open[i];
                    ports.Add(P("true", FallTo(i + 1), i + 1, 1));
                    ports.Add(NoPort(o, sh.Br[o], i));
                    return;
                }
                case StepKind.Jump:
                {
                    var jt = Logic.JT(s);
                    int lp = Loop(i);
                    switch (jt)
                    {
                        case JumpType.Break: ports.Add(P("leave loop", lp >= 0 ? After(lp) : FallTo(i + 1), -1)); return;
                        case JumpType.Next: ports.Add(P("next lap", lp >= 0 ? lp : FallTo(i + 1), -1)); return;
                        case JumpType.Stop: ports.Add(P("ends", Stop, -1, 2)); return;
                        case JumpType.Restart: ports.Add(P("to the top", Start, -1)); return;
                        case JumpType.Return: ports.Add(P("back", Return, -1)); return;
                    }
                    return;
                }
                case StepKind.Call:
                {
                    ports.Add(P("then", FallTo(i + 1), i + 1));
                    if (!Places.IsPlainCall(s))
                    {
                        // which of them it plays depends on where it is
                        if (map == null) map = Places.Read(st, sh);
                        int goal = Places.IsGo(s) ? map.Find(s.Text) : -1;
                        if (Places.IsMap(s))
                        {
                            foreach (var p in map.Places.Where(p => p.Auto).Take(6)) ports.Add(new FlowPort { Label = "at " + p.Name, Target = p.Row, Dashed = true });
                            foreach (var w in map.Ways.Where(w => !w.ByItself).Take(6)) ports.Add(new FlowPort { Label = "by " + map.Places[w.To].Name, Target = w.Row, Dashed = true });
                            if (map.Lost >= 0) ports.Add(new FlowPort { Label = "lost", Target = map.Lost, Dashed = true });
                            return;
                        }
                        var to = Places.IsHere(s) ? map.Places.Where(p => Logic.Inside(st, sh, p.Row) > 0).Select(p => new KeyValuePair<int, string>(p.Row, "at " + p.Name))
                               : map.Ways.Where(w => goal >= 0 && w.From != goal && !w.ByItself && Places.Route(map, w.To, goal) != null).OrderBy(w => w.To == goal ? 0 : 1)
                                         .Select(w => new KeyValuePair<int, string>(w.Row, "from " + map.Places[w.From].Name));
                        foreach (var kv in to.Take(6)) ports.Add(new FlowPort { Label = kv.Value, Target = kv.Key, Dashed = true });
                        if (map.Lost >= 0 && (goal >= 0 || Places.IsHere(s))) ports.Add(new FlowPort { Label = "lost", Target = map.Lost, Dashed = true });
                        return;
                    }
                    string name = (s.Text ?? "").Trim();
                    for (int k = 0; k < n; k++)
                        if (sh.IsOpener(k) && Logic.BT(st[k]) == BlockType.Action && string.Equals((st[k].Text ?? "").Trim(), name, StringComparison.OrdinalIgnoreCase))
                        {
                            ports.Add(new FlowPort { Label = "runs it", Target = k, Dashed = true });
                            break;
                        }
                    return;
                }
                case StepKind.If:
                    ports.Add(P("true", Jump(s.Target), -1, 1));
                    ports.Add(P("false", FallTo(i + 1), i + 1, 2));
                    return;
                case StepKind.Repeat:
                    ports.Add(P("again (" + Math.Max(2, s.Count) + "×)", Jump(s.Target), -1));
                    ports.Add(P("then", FallTo(i + 1), i + 1));
                    return;
                case StepKind.Counter:
                    ports.Add(P("not yet", FallTo(i + 1), i + 1));
                    ports.Add(P("at " + s.Count, s.Button == 0 ? Stop : Jump(s.Target), -1, 2));
                    return;
                case StepKind.FindAny:
                {
                    foreach (var b in s.Branches())
                        ports.Add(P(b.Name, b.Target > 0 ? Jump(b.Target) : FallTo(i + 1), -1));
                    if (ports.Count == 0) ports.Add(P("then", FallTo(i + 1), i + 1));
                    else ports[ports.Count - 1].InsertAt = -1;
                    return;
                }
            }
            ports.Add(P("", FallTo(i + 1), i + 1));
        }

        /// <summary>Old jumps name a step by number (1 = first).</summary>
        int Jump(int target) { return target >= 1 && target <= n ? FallTo(target - 1) : FallTo(n); }

        /// <summary>An If (or Else if)'s "false" wire: the next Else if, the Else's steps, or past the End.</summary>
        FlowPort NoPort(int o, List<int> brs, int after)
        {
            foreach (int b in brs)
            {
                if (b <= after) continue;
                var t = Logic.RT(st[b]);
                if (t == BranchType.ElseIf) return P("false", b, -1, 2);
                if (t == BranchType.Else) return P("false", FallTo(b + 1), b + 1, 2);
            }
            return P("false", After(o), -1, 2);
        }

        // ---------------- layout ----------------
        //
        // Left to right, like reading: a block's paths sit on rows to its right (true on top, false under it),
        // and the steps after the block carry on to the right of its widest path. The main line wraps into
        // new lines when it gets long. Actions and Whenever blocks get their own lines at the bottom.

        abstract class Item { public float W, H; }   // W: length along the line, H: room across it
        sealed class One : Item { public FlowNode Node; }
        sealed class Arm { public FlowNode Head; public List<Item> Seq; }
        sealed class Blk : Item { public FlowNode Node; public List<Arm> Arms = new List<Arm>(); }

        /// <summary>A block's real size.</summary>
        float BoxW(FlowNode node) { return Vertical ? Math.Max(NodeW, node.Ports.Count * PortW) : NodeW; }
        float BoxH(FlowNode node) { return Vertical ? NodeH : Math.Max(NodeH, HeadH + 8 + node.Ports.Count * PortH); }
        /// <summary>Along the line (the same for every block), and across it.</summary>
        float LA { get { return Vertical ? NodeH : NodeW; } }
        float CA(FlowNode node) { return Vertical ? BoxW(node) : BoxH(node); }
        float MinC { get { return Vertical ? NodeW : NodeH; } }
        /// <summary>The gap between blocks along the line, and between lines / paths.</summary>
        float GA { get { return Vertical ? GapY : GapX; } }
        float GC { get { return Vertical ? GapX : GapY; } }

        List<Item> Seq(int from, int to, List<Item> side)
        {
            var list = new List<Item>();
            int i = from;
            while (i < to && i < n)
            {
                var s = st[i];
                if (sh.IsOpener(i))
                {
                    var node = Find(i);
                    Item b = node != null && node.Folded ? (Item)new One { Node = node } : MakeBlock(i, side);
                    if (IsSide(i)) side.Add(b); else list.Add(b);
                    i = Math.Min(n, sh.End[i]) + 1;
                    continue;
                }
                if (s.Kind != StepKind.Branch && s.Kind != StepKind.End)
                {
                    var node = Find(i);
                    if (node != null) list.Add(new One { Node = node });
                }
                i++;
            }
            return list;
        }

        Blk MakeBlock(int o, List<Item> side)
        {
            var b = new Blk { Node = Find(o) };
            int e = Math.Min(n, sh.End[o]);
            var marks = sh.Br[o];
            int first = marks.Count > 0 ? marks[0] : e;
            // the opener's own section (Random and Choose never run it, but show what's there)
            var own = Seq(o + 1, first, side);
            if (own.Count > 0 || (Logic.BT(st[o]) != BlockType.Random && Logic.BT(st[o]) != BlockType.Choose))
                b.Arms.Add(new Arm { Seq = own });
            for (int k = 0; k < marks.Count; k++)
            {
                int m = marks[k], stop = k + 1 < marks.Count ? marks[k + 1] : e;
                bool head = Logic.RT(st[m]) == BranchType.ElseIf;
                b.Arms.Add(new Arm { Head = head ? Find(m) : null, Seq = Seq(m + 1, stop, side) });
            }
            return b;
        }

        void Layout()
        {
            var side = new List<Item>();
            var main = Seq(0, n, side);
            main.Insert(0, new One { Node = Find(Start) });
            main.Add(new One { Node = Find(End) });

            // the main line, wrapped
            float x = 0, y = 0, lineH = 0;
            foreach (var it in main)
            {
                Measure(it);
                if (x > 0 && x + it.W > wrapW) { x = 0; y += lineH + GC * 2; lineH = 0; }
                Place(it, x, y);
                x += it.W + GA;
                lineH = Math.Max(lineH, it.H);
            }
            y += lineH + GC * 2.5f;
            // Actions and Whenever blocks, each on its own line
            foreach (var b in side)
            {
                Measure(b);
                Place(b, 0, y);
                y += b.H + GC * 2;
            }
            Bounds = RectangleF.Empty;
            foreach (var node in Nodes) { node.Auto = node.Box.Location; Bounds = Bounds.IsEmpty ? node.Box : RectangleF.Union(Bounds, node.Box); }
        }

        /// <summary>Else if blocks sit in a column after their If; then every path's steps start one column further.</summary>
        float ArmX(Blk b) { return LA + GA + (b.Arms.Any(a => a.Head != null) ? LA + GA : 0); }

        void Measure(Item it)
        {
            var one = it as One;
            if (one != null) { it.W = LA; it.H = CA(one.Node); return; }
            var b = (Blk)it;
            float w = 0, h = 0;
            foreach (var a in b.Arms)
            {
                float sw = 0, shh = 0;
                foreach (var x in a.Seq) { Measure(x); sw += x.W + GA; shh = Math.Max(shh, x.H); }
                if (a.Seq.Count > 0) sw -= GA;
                float rowH = Math.Max(shh, a.Head != null ? CA(a.Head) : 0);
                if (h == 0) rowH = Math.Max(rowH, b.Node != null ? CA(b.Node) : MinC);
                rowH = Math.Max(rowH, MinC);
                h += (h > 0 ? GC : 0) + rowH;
                w = Math.Max(w, sw);
            }
            b.W = ArmX(b) + Math.Max(w, LA * 0.4f);
            b.H = Math.Max(h, b.Node != null ? CA(b.Node) : MinC);
        }

        /// <summary>Sets a block's box from its place along (a) and across (c) the line.</summary>
        void Put(FlowNode node, float a, float c)
        {
            node.Box = Vertical ? new RectangleF(c, a, BoxW(node), BoxH(node)) : new RectangleF(a, c, BoxW(node), BoxH(node));
        }

        void Place(Item it, float x, float y)
        {
            var one = it as One;
            if (one != null) { Put(one.Node, x, y); return; }
            var b = (Blk)it;
            if (b.Node != null) Put(b.Node, x, y);
            float ry = y, ax = x + ArmX(b);
            foreach (var a in b.Arms)
            {
                if (a.Head != null) Put(a.Head, x + LA + GA, ry);
                float cx = ax, rowH = 0;
                foreach (var s in a.Seq) { Place(s, cx, ry); cx += s.W + GA; rowH = Math.Max(rowH, s.H); }
                rowH = Math.Max(rowH, a.Head != null ? CA(a.Head) : 0);
                if (ry == y) rowH = Math.Max(rowH, b.Node != null ? CA(b.Node) : MinC);
                ry += Math.Max(rowH, MinC) + GC;
            }
        }

        /// <summary>Puts blocks you moved by hand back where you left them: each keeps its nudge from its automatic place.</summary>
        public void ApplyPlaces(Func<FlowNode, PointF?> nudgeOf)
        {
            foreach (var node in Nodes)
            {
                var d = nudgeOf(node);
                node.Placed = d != null;
                node.Box = new RectangleF(node.Auto.X + (d == null ? 0 : d.Value.X), node.Auto.Y + (d == null ? 0 : d.Value.Y), node.Box.Width, node.Box.Height);
            }
            Bounds = RectangleF.Empty;
            foreach (var node in Nodes) Bounds = Bounds.IsEmpty ? node.Box : RectangleF.Union(Bounds, node.Box);
        }
    }
}
