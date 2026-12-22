using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AC
{
    // ---------------- logic blocks: If / Else if / Else, loops, Wait until, Random, Choose, Try, Actions, Watchers ----------------
    //
    // A block is a flat run of steps: an opener (StepKind.Block), the steps inside it, branch markers (StepKind.Branch, like Else)
    // and an End (StepKind.End). Keeping the list flat means every older feature (picking, moving, copy, undo, text view)
    // keeps working on blocks. The step fields a block uses:
    //   Block:  Button = BlockType, Text = its condition (If, While, Until, Wait until, Whenever), its name (Action)
    //           or what Choose looks at, Count = Loop times (0 = forever), Ms = time limit (While, Until, Wait until,
    //           Choose by picture) or how often a Watcher checks, X = Loop mode (0 times, 2 count with a variable) or
    //           Choose mode (0 by value, 1 by first picture seen), Y / X2 = Loop count from / to, Y2 = 1 folded in the list.
    //           Choose by picture: Vk = 1 clicks the picture it found.
    //   Branch: Button = BranchType, Text = Else if's condition or a Case's value / picture (X = 1 picture), Count = Option weight.
    //   Jump:   Button = JumpType (Break, Next lap, Stop, Restart, Return).
    //   Call:   Text = the Action's name.
    //           With X = 1 it's "Go to" a place, X = 2 "Play the place I'm at" (see Places.cs, also for the marked Actions).
    //   When idle (Block, BlockType.Idle): Ms = how long you must leave the mouse and keyboard alone before its steps run.

    enum BlockType { If = 0, Loop = 1, While = 2, Until = 3, WaitUntil = 4, Random = 5, Choose = 6, Try = 7, Action = 8, Whenever = 9, Idle = 10 }
    enum BranchType { ElseIf = 0, Else = 1, TimedOut = 2, IfFails = 3, Option = 4, Case = 5 }
    enum JumpType { Break = 0, Next = 1, Stop = 2, Restart = 3, Return = 4 }

    /// <summary>One thing the problem check found (Step is the step's index, -1 = the whole macro).</summary>
    class LogicProblem
    {
        public int Step = -1;
        public string Text = "";
        public bool Error;        // the macro can't run the way it reads (an If with no End, an Else outside an If)
        public string Fix = "";   // the button's words ("" = no quick fix)
        public Action<List<MacroStep>> Apply;
    }

    /// <summary>How the blocks of a macro nest: worked out from the flat list of steps.</summary>
    class Shape
    {
        public int N;
        public int[] Depth;        // how deep each row sits (steps inside an If are 1 deeper than the If)
        public int[] Open;         // Branch / End: their block's opener (-1: they don't belong to one). Opener: itself.
        public int[] End;          // opener: its End (N when it has none)
        public int[] Parent;       // the innermost block a row is inside (-1 = none). Branch / End rows: their opener's parent.
        public List<int>[] Br;     // opener: its branch markers, in order
        public BlockType[][] Rails;   // the blocks a row is inside, outermost first (for the colored lines on the left)
        public List<LogicProblem> Problems = new List<LogicProblem>();
        public bool Any;           // the macro has blocks at all
        public bool OnlyActions;   // nothing stands outside its Action blocks

        public bool IsOpener(int i) { return i >= 0 && i < N && Open[i] == i; }
    }

    /// <summary>A condition: checks combined with and / or / not.</summary>
    class Cond
    {
        public enum Op { And, Or, Not, Check }
        public enum K { Image, Color, Number, Window, Front, Key, Mouse, Chance, Every, Clock, Yes, No, Math, At, Look }

        public Op Kind;
        public List<Cond> Kids = new List<Cond>();
        // a check
        public K What;
        public string Name = "";         // picture / window / place name, key name
        public int[] Pts;                 // Look: x, y, color for every spot
        public int X, Y, X2, Y2, Color, Vk;
        public bool Percent;              // Number: "45/150" reads as 30 (percent)
        public string Cmp = "<", Rhs = "0"; // Number: compare with
        public string MathText = "";      // Math: "hp < 30"
        public int A, B;                  // Chance: percent. Every: N. Clock: minutes after midnight, from A to B
        public Func<Func<string, double>, bool> MathFn;   // compiled once

        public static Cond Check(K k) { return new Cond { Kind = Op.Check, What = k }; }
        public Cond Clone()
        {
            var c = (Cond)MemberwiseClone();
            c.Kids = Kids.Select(x => x.Clone()).ToList();
            if (Pts != null) c.Pts = (int[])Pts.Clone();
            return c;
        }
    }

    /// <summary>What a condition reads at run time (the engine gives the real screen, keys and variables).</summary>
    interface ICondEnv
    {
        bool Image(string name, out Point at);
        int Pixel(int x, int y);
        string ReadText(Rectangle area);
        bool WindowOpen(string name);
        bool WindowFront(string name);
        /// <summary>The place with this name is on the screen (its own check is true).</summary>
        bool AtPlace(string name);
        double Var(string name);
        long Round { get; }
        Random Rng { get; }
    }

    static class Logic
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>Number check: the name the number read from the screen goes by in its compare.</summary>
        const string NumVar = "__screen_number";

        public static readonly string[] BlockTags = { "IF", "LOOP", "WHILE", "UNTIL", "WAIT UNTIL", "RANDOM", "CHOOSE", "TRY", "ACTION", "WHENEVER", "WHEN IDLE" };
        public static readonly string[] BlockNames = { "If", "Loop", "While", "Until", "Wait until", "Random", "Choose", "Try", "Action", "Whenever", "When idle" };
        public static readonly string[] BranchTags = { "ELSE IF", "ELSE", "TIMED OUT", "IF IT FAILS", "OPTION", "CASE" };
        public static readonly string[] JumpTags = { "BREAK", "NEXT LAP", "STOP", "RESTART", "RETURN" };
        public static readonly string[] JumpSubs = { "leave the loop", "skip to the next lap", "end the macro", "back to the top", "back to where it was called" };

        public static bool IsLogic(StepKind k) { return k == StepKind.Block || k == StepKind.Branch || k == StepKind.End || k == StepKind.Jump || k == StepKind.Call; }
        /// <summary>The newest block type: files keep block types up to this one (raise it when you add one).</summary>
        public const BlockType LastBlockType = BlockType.Idle;
        public static BlockType BT(MacroStep s) { return (BlockType)Math.Max(0, Math.Min((int)LastBlockType, s.Button)); }
        public static BranchType RT(MacroStep s) { return (BranchType)Math.Max(0, Math.Min(5, s.Button)); }
        public static JumpType JT(MacroStep s) { return (JumpType)Math.Max(0, Math.Min(4, s.Button)); }

        public static bool IsLoop(BlockType t) { return t == BlockType.Loop || t == BlockType.While || t == BlockType.Until; }

        /// <summary>Marks a Loop that runs once as a Group (Vk = GroupMark): a named, foldable set of steps.</summary>
        public const int GroupMark = 7;

        /// <summary>
        /// A Group: a few steps under a name, folded away to keep long macros tidy. It's stored as "Loop 1 time" with a
        /// mark and its name in Text, so it runs the same everywhere, and versions without groups play it the same way.
        /// </summary>
        public static bool IsGroup(MacroStep s)
        {
            return s != null && s.Kind == StepKind.Block && BT(s) == BlockType.Loop && s.Vk == GroupMark && s.X == 0 && s.Count == 1;
        }

        public static string GroupName(MacroStep s) { return string.IsNullOrWhiteSpace(s.Text) ? "Steps" : s.Text.Trim(); }

        public static List<MacroStep> NewGroup(string name)
        {
            var l = NewBlock(BlockType.Loop);
            l[0].Count = 1; l[0].Vk = GroupMark; l[0].Text = name ?? "";
            return l;
        }

        /// <summary>The step holds a condition in its Text.</summary>
        public static bool HasCond(MacroStep s)
        {
            if (s.Kind == StepKind.Branch) return RT(s) == BranchType.ElseIf;
            if (s.Kind != StepKind.Block) return false;
            var t = BT(s);
            return t == BlockType.If || t == BlockType.While || t == BlockType.Until || t == BlockType.WaitUntil || t == BlockType.Whenever;
        }

        /// <summary>The branch kinds a block can have.</summary>
        public static bool Allows(BlockType t, BranchType b)
        {
            switch (t)
            {
                case BlockType.If: return b == BranchType.ElseIf || b == BranchType.Else;
                case BlockType.WaitUntil: return b == BranchType.TimedOut;
                case BlockType.Try: return b == BranchType.IfFails;
                case BlockType.Random: return b == BranchType.Option;
                case BlockType.Choose: return b == BranchType.Case || b == BranchType.Else;
            }
            return false;
        }

        /// <summary>The theme color of a kind of block: If is mint, loops violet, waits amber, Random / Choose pink, Actions cyan.</summary>
        public static Color BlockColor(BlockType t)
        {
            int i;
            switch (t)
            {
                case BlockType.If: i = 3; break;
                case BlockType.Loop: case BlockType.While: case BlockType.Until: i = 0; break;
                case BlockType.WaitUntil: case BlockType.Try: case BlockType.Idle: i = 2; break;
                case BlockType.Random: case BlockType.Choose: i = 4; break;
                default: i = 1; break;
            }
            return Theme.Kinds[Math.Min(i, Theme.Kinds.Length - 1)];
        }

        /// <summary>The color a logic row is drawn in.</summary>
        public static Color RowColor(IList<MacroStep> steps, Shape sh, int i)
        {
            var s = steps[i];
            if (Places.IsPlace(s)) return BlockColor(BlockType.If);
            if (Places.IsLost(s) || Places.IsPop(s)) return BlockColor(BlockType.Try);
            if (s.Kind == StepKind.Block) return BlockColor(BT(s));
            if (s.Kind == StepKind.End && sh != null && i < sh.N && sh.Open[i] >= 0 && Places.IsAny(steps[sh.Open[i]])) return RowColor(steps, sh, sh.Open[i]);
            if ((s.Kind == StepKind.Branch || s.Kind == StepKind.End) && sh != null && i < sh.N && sh.Open[i] >= 0) return BlockColor(BT(steps[sh.Open[i]]));
            if (s.Kind == StepKind.Jump) return JT(s) == JumpType.Stop ? Theme.Kinds[Math.Min(4, Theme.Kinds.Length - 1)] : BlockColor(BlockType.Loop);
            if (s.Kind == StepKind.Call) return BlockColor(BlockType.Action);
            return Theme.Kinds[Math.Min(3, Theme.Kinds.Length - 1)];
        }

        // ---------------- shape ----------------

        public static Shape Build(IList<MacroStep> st)
        {
            int n = st == null ? 0 : st.Count;
            var sh = new Shape
            {
                N = n, Depth = new int[n], Open = new int[n], End = new int[n], Parent = new int[n],
                Br = new List<int>[n], Rails = new BlockType[n][]
            };
            var stack = new List<int>();
            Func<int, BlockType[]> rails = cut => stack.Take(Math.Max(0, stack.Count - cut)).Select(k => BT(st[k])).ToArray();
            for (int i = 0; i < n; i++)
            {
                var s = st[i];
                sh.Open[i] = -1; sh.End[i] = -1;
                switch (s.Kind)
                {
                    case StepKind.Block:
                        sh.Any = true;
                        sh.Depth[i] = stack.Count;
                        sh.Parent[i] = stack.Count > 0 ? stack[stack.Count - 1] : -1;
                        sh.Rails[i] = rails(0);
                        sh.Open[i] = i;
                        sh.End[i] = n;
                        sh.Br[i] = new List<int>();
                        stack.Add(i);
                        break;
                    case StepKind.Branch:
                    case StepKind.End:
                        sh.Any = true;
                        if (stack.Count == 0)
                        {
                            sh.Depth[i] = 0; sh.Parent[i] = -1; sh.Rails[i] = new BlockType[0];
                            sh.Problems.Add(new LogicProblem
                            {
                                Step = i, Error = true,
                                Text = s.Kind == StepKind.End ? "Step " + (i + 1) + ": an End with no block above it" : "Step " + (i + 1) + ": " + Title(s) + " has no block above it",
                                Fix = "Delete it", Apply = l => l.RemoveAt(i)
                            });
                            break;
                        }
                        int o = stack[stack.Count - 1];
                        sh.Depth[i] = stack.Count - 1;
                        sh.Parent[i] = sh.Parent[o];
                        sh.Rails[i] = rails(1);
                        if (s.Kind == StepKind.End)
                        {
                            sh.Open[i] = o;
                            sh.End[o] = i;
                            stack.RemoveAt(stack.Count - 1);
                        }
                        else if (Allows(BT(st[o]), RT(s)))
                        {
                            sh.Open[i] = o;
                            sh.Br[o].Add(i);
                        }
                        else
                        {
                            sh.Problems.Add(new LogicProblem
                            {
                                Step = i, Error = true,
                                Text = "Step " + (i + 1) + ": " + Title(s) + " can't go in " + (BT(st[o]) == BlockType.If ? "an " : "a ") + BlockNames[(int)BT(st[o])] + " block",
                                Fix = "Delete it", Apply = l => l.RemoveAt(i)
                            });
                        }
                        break;
                    default:
                        if (s.Kind == StepKind.Jump || s.Kind == StepKind.Call) sh.Any = true;
                        sh.Depth[i] = stack.Count;
                        sh.Parent[i] = stack.Count > 0 ? stack[stack.Count - 1] : -1;
                        sh.Rails[i] = rails(0);
                        break;
                }
            }
            foreach (int o in stack)
            {
                sh.Problems.Add(new LogicProblem
                {
                    Step = o, Error = true,
                    Text = "Step " + (o + 1) + ": the " + BlockNames[(int)BT(st[o])] + " block has no End",
                    Fix = "Add an End", Apply = l => l.Add(new MacroStep { Kind = StepKind.End })
                });
            }
            sh.OnlyActions = true;
            for (int i = 0; i < n && sh.OnlyActions; i++)
            {
                if (sh.Open[i] == i && BT(st[i]) == BlockType.Action) i = Math.Min(n, sh.End[i]);
                else if (st[i].Kind != StepKind.End && st[i].Kind != StepKind.Branch) sh.OnlyActions = false;
            }
            return sh;
        }

        /// <summary>
        /// A row the run only passes by, which isn't a step it played: an End, an Else, an Else if (it comes to that row when
        /// the part above it is done, its check is made by the If), an Action's own row (its steps run when it's called).
        /// An Action's row does count when there's nothing else, because a round needs something.
        /// </summary>
        public static bool Passes(IList<MacroStep> st, Shape sh, int i)
        {
            var s = st[i];
            if (s.Kind == StepKind.Block) return BT(s) == BlockType.Action && !sh.OnlyActions;
            return s.Kind == StepKind.End || s.Kind == StepKind.Branch;
        }

        /// <summary>"If", "Else if", "End", "Break", "Call" for messages.</summary>
        public static string Title(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.Block: return IsGroup(s) ? "Group" : Places.IsPlace(s) ? "Place" : Places.IsWay(s) ? "Way" : Places.IsLost(s) ? "Lost" : Places.IsPop(s) ? "Pop-up" : BlockNames[(int)BT(s)];
                case StepKind.Branch: return new[] { "Else if", "Else", "Timed out", "If it fails", "Option", "Case" }[(int)RT(s)];
                case StepKind.End: return "End";
                case StepKind.Jump: return new[] { "Break", "Next lap", "Stop", "Restart", "Return" }[(int)JT(s)];
                case StepKind.Call: return Places.IsGo(s) ? "Go to" : Places.IsHere(s) ? "Play this place" : Places.IsMap(s) ? "Play the map" : "Call";
            }
            return s.Kind.ToString();
        }

        /// <summary>The square tag of a logic row: IF, LOOP, PLACE, GO TO.</summary>
        public static string Tag(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.Block: return IsGroup(s) ? "GROUP" : Places.IsAny(s) ? Title(s).ToUpperInvariant() : BlockTags[(int)BT(s)];
                case StepKind.Branch: return BranchTags[(int)RT(s)];
                case StepKind.End: return "END";
                case StepKind.Jump: return JumpTags[(int)JT(s)];
                case StepKind.Call: return Places.IsGo(s) ? "GO TO" : Places.IsHere(s) || Places.IsMap(s) ? "PLAY" : "CALL";
            }
            return "";
        }

        /// <summary>Rows inside a folded block (they're hidden in the list).</summary>
        public static bool[] Hidden(IList<MacroStep> st, Shape sh)
        {
            var hid = new bool[sh.N];
            for (int i = 0; i < sh.N; i++)
            {
                if (!sh.IsOpener(i) || st[i].Y2 != 1 || hid[i]) continue;
                int e = Math.Min(sh.N - 1, sh.End[i]);
                for (int k = i + 1; k <= e; k++) hid[k] = true;
            }
            return hid;
        }

        /// <summary>How many steps a block holds (markers not counted).</summary>
        public static int Inside(IList<MacroStep> st, Shape sh, int o)
        {
            int e = Math.Min(sh.N, sh.End[o]), c = 0;
            for (int k = o + 1; k < e; k++) if (st[k].Kind != StepKind.Branch && st[k].Kind != StepKind.End) c++;
            return c;
        }

        /// <summary>Steps between a marker (opener or branch) and the next marker of the same block.</summary>
        public static int SectionSize(IList<MacroStep> st, Shape sh, int from)
        {
            int o = st[from].Kind == StepKind.Block ? from : sh.Open[from];
            if (o < 0) return 0;
            int stop = Math.Min(sh.N, sh.End[o]);
            foreach (int b in sh.Br[o]) if (b > from) { stop = b; break; }
            int c = 0;
            for (int k = from + 1; k < stop; k++) if (sh.Depth[k] == sh.Depth[o] + 1) c++;
            return c;
        }

        // ---------------- new blocks ----------------

        /// <summary>The steps a new block starts with (opener, branches, End).</summary>
        public static List<MacroStep> NewBlock(BlockType t)
        {
            var l = new List<MacroStep>();
            var o = new MacroStep { Kind = StepKind.Block, Button = (int)t };
            switch (t)
            {
                case BlockType.Loop: o.Count = 5; break;
                case BlockType.While: o.Text = "hp > 30"; break;
                case BlockType.Until: o.Text = "gold >= 1000"; o.Ms = 60000; break;
                case BlockType.WaitUntil: o.Ms = 30000; break;
                case BlockType.Whenever: o.Text = "hp < 30"; o.Ms = 250; break;
                case BlockType.Action: o.Text = "Heal"; break;
                case BlockType.Choose: o.X = 1; o.Ms = 10000; break;
                case BlockType.Idle: o.Ms = 60000; break;
            }
            l.Add(o);
            switch (t)
            {
                case BlockType.If: l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.Else }); break;
                case BlockType.WaitUntil: l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.TimedOut }); break;
                case BlockType.Try: l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.IfFails }); break;
                case BlockType.Random:
                    l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.Option, Count = 50 });
                    l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.Option, Count = 50 });
                    break;
                case BlockType.Choose:
                    l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.Case, X = 1 });
                    l.Add(new MacroStep { Kind = StepKind.Branch, Button = (int)BranchType.Else });
                    break;
            }
            l.Add(new MacroStep { Kind = StepKind.End });
            return l;
        }

        // ---------------- conditions: text <-> checks ----------------

        class Tok { public string T; public int A, B; public bool Q; }

        static List<Tok> Lex(string s)
        {
            var l = new List<Tok>();
            int i = 0, n = s.Length;
            while (i < n)
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }
                int a = i;
                if (s[i] == '"')
                {
                    i++;
                    var sb = new StringBuilder();
                    while (i < n && s[i] != '"') { if (s[i] == '\\' && i + 1 < n) i++; sb.Append(s[i++]); }
                    if (i >= n) throw new FormatException("A quote isn't closed");
                    i++;
                    l.Add(new Tok { T = sb.ToString(), A = a, B = i, Q = true });
                    continue;
                }
                if (s[i] == '(' || s[i] == ')') { l.Add(new Tok { T = s[i].ToString(), A = a, B = i + 1 }); i++; continue; }
                while (i < n && !char.IsWhiteSpace(s[i]) && s[i] != '"' && s[i] != ')')
                {
                    if (s[i] == '(')
                    {
                        if (i == a) break;
                        // a function call like max(a, b): keep the brackets in the word
                        int depth = 0;
                        for (; i < n; i++) { if (s[i] == '(') depth++; else if (s[i] == ')') { depth--; if (depth == 0) { i++; break; } } }
                        continue;
                    }
                    i++;
                }
                if (i == a) { i++; continue; }
                l.Add(new Tok { T = s.Substring(a, i - a), A = a, B = i });
            }
            return l;
        }

        class P
        {
            public string S; public List<Tok> T; public int I;
            public Tok Peek { get { return I < T.Count ? T[I] : null; } }
            public bool IsWord(string w) { var t = Peek; return t != null && !t.Q && string.Equals(t.T, w, StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>Reads a condition like  image "Boss" and hp &lt; 30  or  not key Shift. False with an error if it isn't one.</summary>
        public static bool TryParseCond(string text, out Cond c, out string error)
        {
            c = null; error = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) { error = "Pick what to check"; return false; }
            try
            {
                var p = new P { S = text, T = Lex(text) };
                c = ParseOr(p);
                if (p.Peek != null) throw new FormatException("Didn't understand \"" + text.Substring(p.Peek.A) + "\"");
                return true;
            }
            catch (FormatException ex) { error = ex.Message; c = null; return false; }
        }

        static Cond ParseOr(P p)
        {
            var a = ParseAnd(p);
            if (!p.IsWord("or")) return a;
            var or = new Cond { Kind = Cond.Op.Or };
            or.Kids.Add(a);
            while (p.IsWord("or")) { p.I++; or.Kids.Add(ParseAnd(p)); }
            return or;
        }

        static Cond ParseAnd(P p)
        {
            var a = ParseNot(p);
            if (!p.IsWord("and")) return a;
            var and = new Cond { Kind = Cond.Op.And };
            and.Kids.Add(a);
            while (p.IsWord("and")) { p.I++; and.Kids.Add(ParseNot(p)); }
            return and;
        }

        static Cond ParseNot(P p)
        {
            if (p.IsWord("not")) { p.I++; var n = new Cond { Kind = Cond.Op.Not }; n.Kids.Add(ParseNot(p)); return n; }
            var t = p.Peek;
            if (t == null) throw new FormatException("Something is missing at the end");
            if (!t.Q && t.T == "(")
            {
                p.I++;
                var inner = ParseOr(p);
                var close = p.Peek;
                if (close == null || close.Q || close.T != ")") throw new FormatException("A bracket isn't closed");
                p.I++;
                return inner;
            }
            return ParseCheck(p);
        }

        static Cond ParseCheck(P p)
        {
            int first = p.I;
            while (p.Peek != null && !p.IsWord("and") && !p.IsWord("or") && !(!p.Peek.Q && p.Peek.T == ")")) p.I++;
            if (p.I == first) throw new FormatException("A check is missing");
            var toks = p.T.GetRange(first, p.I - first);
            string raw = p.S.Substring(toks[0].A, toks[toks.Count - 1].B - toks[0].A).Trim();
            string w = toks[0].Q ? "" : toks[0].T.ToLowerInvariant();
            Func<int, string> word = k => k < toks.Count ? toks[k].T : null;
            Action<int> need = k => { if (toks.Count != k) throw new FormatException("Didn't understand \"" + raw + "\""); };
            Cond c;
            switch (w)
            {
                case "image": case "picture":
                    if (toks.Count < 2) throw new FormatException("Which picture? Like  image \"Boss\"");
                    need(2);
                    c = Cond.Check(Cond.K.Image); c.Name = word(1); return c;
                case "color":
                {
                    need(3);
                    c = Cond.Check(Cond.K.Color);
                    Pt(word(1), out c.X, out c.Y);
                    c.Color = Hex(word(2));
                    return c;
                }
                case "number":
                {
                    if (toks.Count < 5) throw new FormatException("Write  number 10,20 110,60 < 30");
                    c = Cond.Check(Cond.K.Number);
                    Pt(word(1), out c.X, out c.Y); Pt(word(2), out c.X2, out c.Y2);
                    int k = 3;
                    if (string.Equals(word(3), "percent", StringComparison.OrdinalIgnoreCase)) { c.Percent = true; k = 4; }
                    if (k >= toks.Count) throw new FormatException("Compare the number, like  < 30");
                    string rest = p.S.Substring(toks[k].A, toks[toks.Count - 1].B - toks[k].A).Trim();
                    string op = new[] { "<=", ">=", "!=", "<>", "==", "<", ">", "=" }.FirstOrDefault(o => rest.StartsWith(o, StringComparison.Ordinal));
                    if (op == null) throw new FormatException("Compare the number with < <= = != >= or >");
                    c.Cmp = op == "==" ? "=" : op == "<>" ? "!=" : op;
                    c.Rhs = rest.Substring(op.Length).Trim();
                    string err;
                    if (!Vars.TryParseCondition(NumVar + " " + c.Cmp + " " + c.Rhs, out c.MathFn, out err)) throw new FormatException(err);
                    return c;
                }
                case "window": case "front":
                    if (toks.Count < 2) throw new FormatException("Which window? Like  window \"Roblox\"");
                    need(2);
                    c = Cond.Check(w == "window" ? Cond.K.Window : Cond.K.Front); c.Name = word(1); return c;
                case "at":
                    if (toks.Count != 2) break;
                    c = Cond.Check(Cond.K.At); c.Name = word(1); return c;
                case "look":
                {
                    if (toks.Count < 3 || word(1).IndexOf(',') < 0) break;
                    if (toks.Count % 2 == 0) throw new FormatException("A look is spots with their colors, like  look 10,20 #FF8800 300,40 #FFFFFF");
                    c = Cond.Check(Cond.K.Look);
                    c.Pts = new int[(toks.Count - 1) / 2 * 3];
                    for (int k = 0; k < c.Pts.Length / 3; k++)
                    {
                        Pt(word(1 + k * 2), out c.Pts[k * 3], out c.Pts[k * 3 + 1]);
                        c.Pts[k * 3 + 2] = Hex(word(2 + k * 2));
                    }
                    return c;
                }
                case "key":
                {
                    if (toks.Count < 2) throw new FormatException("Which key? Like  key Shift");
                    string kn = string.Join(" ", toks.Skip(1).Select(t => t.T));
                    int vk = MacroScript.KeyCode(kn);
                    if (vk <= 0) throw new FormatException("Don't know the key \"" + kn + "\"");
                    c = Cond.Check(Cond.K.Key); c.Vk = vk; c.Name = Settings.KeyName(vk); return c;
                }
                case "mouse":
                {
                    int k = 1;
                    if (string.Equals(word(1), "in", StringComparison.OrdinalIgnoreCase)) k = 2;
                    need(k + 2);
                    c = Cond.Check(Cond.K.Mouse);
                    Pt(word(k), out c.X, out c.Y); Pt(word(k + 1), out c.X2, out c.Y2);
                    return c;
                }
                case "chance":
                {
                    need(2);
                    c = Cond.Check(Cond.K.Chance);
                    c.A = Math.Max(0, Math.Min(100, Num(word(1).TrimEnd('%'), "the chance"))); return c;
                }
                case "every":
                    need(2);
                    c = Cond.Check(Cond.K.Every); c.A = Math.Max(1, Math.Min(100000, Num(word(1), "every N rounds"))); return c;
                case "clock":
                {
                    need(2);
                    var parts = word(1).Split('-');
                    if (parts.Length != 2) throw new FormatException("Write  clock 18:00-22:00");
                    c = Cond.Check(Cond.K.Clock); c.A = Clock(parts[0]); c.B = Clock(parts[1]); return c;
                }
                case "yes": case "true": case "always":
                    need(1); return Cond.Check(Cond.K.Yes);
                case "no": case "false": case "never":
                    if (toks.Count == 1) return Cond.Check(Cond.K.No);
                    break;
            }
            // anything else is math: hp < 30, gold >= 1000, seconds > 600
            c = Cond.Check(Cond.K.Math);
            c.MathText = raw;
            string e2;
            if (!Vars.TryParseCondition(raw, out c.MathFn, out e2)) throw new FormatException(e2);
            return c;
        }

        static int Num(string w, string what)
        {
            int n;
            if (w == null || !int.TryParse(w, NumberStyles.Integer, Inv, out n)) throw new FormatException("\"" + w + "\" isn't a number (" + what + ")");
            return n;
        }

        static void Pt(string w, out int x, out int y)
        {
            var p = (w ?? "").Split(',');
            if (p.Length != 2 || !int.TryParse(p[0], NumberStyles.Integer, Inv, out x) || !int.TryParse(p[1], NumberStyles.Integer, Inv, out y))
                throw new FormatException("\"" + w + "\" isn't a spot: write x,y like 400,300");
        }

        static int Hex(string w)
        {
            int c;
            string h = (w ?? "").TrimStart('#');
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, Inv, out c)) throw new FormatException("\"" + w + "\" isn't a color: write #RRGGBB like #FF8800");
            return c;
        }

        static int Clock(string w)
        {
            var p = w.Split(':');
            int h, m = 0;
            if (p.Length < 1 || p.Length > 2 || !int.TryParse(p[0], NumberStyles.Integer, Inv, out h) || (p.Length == 2 && !int.TryParse(p[1], NumberStyles.Integer, Inv, out m)) || h < 0 || h > 24 || m < 0 || m > 59)
                throw new FormatException("\"" + w + "\" isn't a time: write 18:00");
            return Math.Min(24 * 60, h * 60 + m);
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        static string HexText(int c) { return "#" + (c & 0xFFFFFF).ToString("X6", Inv); }
        static string ClockText(int m) { return (m / 60).ToString("00", Inv) + ":" + (m % 60).ToString("00", Inv); }

        /// <summary>A condition as text that reads back the same.</summary>
        public static string CondText(Cond c)
        {
            switch (c.Kind)
            {
                case Cond.Op.And: return string.Join(" and ", c.Kids.Select(k => k.Kind == Cond.Op.Or ? "(" + CondText(k) + ")" : CondText(k)));
                case Cond.Op.Or: return string.Join(" or ", c.Kids.Select(CondText));
                case Cond.Op.Not:
                {
                    var k = c.Kids.Count > 0 ? c.Kids[0] : Cond.Check(Cond.K.No);
                    return "not " + (k.Kind == Cond.Op.Check || k.Kind == Cond.Op.Not ? CondText(k) : "(" + CondText(k) + ")");
                }
            }
            switch (c.What)
            {
                case Cond.K.Image: return "image " + Q(c.Name);
                case Cond.K.Color: return "color " + c.X.ToString(Inv) + "," + c.Y.ToString(Inv) + " " + HexText(c.Color);
                case Cond.K.Number: return "number " + c.X.ToString(Inv) + "," + c.Y.ToString(Inv) + " " + c.X2.ToString(Inv) + "," + c.Y2.ToString(Inv) + (c.Percent ? " percent" : "") + " " + c.Cmp + " " + c.Rhs;
                case Cond.K.Window: return "window " + Q(c.Name);
                case Cond.K.At: return "at " + Q(c.Name);
                case Cond.K.Look: return "look " + string.Join(" ", Enumerable.Range(0, (c.Pts ?? new int[0]).Length / 3).Select(k => c.Pts[k * 3].ToString(Inv) + "," + c.Pts[k * 3 + 1].ToString(Inv) + " " + HexText(c.Pts[k * 3 + 2])));
                case Cond.K.Front: return "front " + Q(c.Name);
                case Cond.K.Key: return "key " + MacroScript.KeyWordOf(c.Vk);
                case Cond.K.Mouse: return "mouse in " + c.X.ToString(Inv) + "," + c.Y.ToString(Inv) + " " + c.X2.ToString(Inv) + "," + c.Y2.ToString(Inv);
                case Cond.K.Chance: return "chance " + c.A.ToString(Inv);
                case Cond.K.Every: return "every " + c.A.ToString(Inv);
                case Cond.K.Clock: return "clock " + ClockText(c.A) + "-" + ClockText(c.B);
                case Cond.K.Yes: return "yes";
                case Cond.K.No: return "no";
            }
            return c.MathText ?? "";
        }

        static string OpWords(string op)
        {
            switch (op)
            {
                case "<": return "is below";
                case "<=": return "is at most";
                case ">": return "is above";
                case ">=": return "is at least";
                case "!=": case "<>": return "isn't";
            }
            return "is";
        }

        /// <summary>"hp &lt; 30" as "hp is below 30".</summary>
        public static string MathWords(string m, bool not = false)
        {
            m = (m ?? "").Trim();
            foreach (var op in new[] { "<=", ">=", "!=", "<>", "==", "<", ">", "=" })
            {
                int at = m.IndexOf(op, StringComparison.Ordinal);
                if (at > 0) return m.Substring(0, at).Trim() + " " + (not ? NotOpWords(op) : OpWords(op)) + " " + m.Substring(at + op.Length).Trim();
            }
            return (not ? "not " : "") + m;
        }

        static string NotOpWords(string op)
        {
            switch (op)
            {
                case "<": return "isn't below";
                case "<=": return "is above";
                case ">": return "isn't above";
                case ">=": return "is below";
                case "!=": case "<>": return "is";
            }
            return "isn't";
        }

        /// <summary>A condition in plain words: "picture Boss is on screen and hp is below 30".</summary>
        public static string Describe(Cond c, bool not = false)
        {
            switch (c.Kind)
            {
                case Cond.Op.Not: return c.Kids.Count > 0 ? Describe(c.Kids[0], !not) : "never";
                case Cond.Op.And:
                case Cond.Op.Or:
                {
                    bool and = (c.Kind == Cond.Op.And) != not;   // not (a and b) = not a or not b
                    var parts = c.Kids.Select(k => (k.Kind == Cond.Op.And || k.Kind == Cond.Op.Or) && k.Kids.Count > 1 ? "(" + Describe(k, not) + ")" : Describe(k, not)).ToList();
                    if (parts.Count == 0) return and ? "always" : "never";
                    if (parts.Count == 1) return parts[0];
                    string last = parts[parts.Count - 1];
                    return (and ? "" : "either ") + string.Join(", ", parts.Take(parts.Count - 1)) + (and ? " and " : " or ") + last;
                }
            }
            switch (c.What)
            {
                case Cond.K.Image: return "picture \"" + c.Name + "\"" + (not ? " isn't on screen" : " is on screen");
                case Cond.K.Color: return "the pixel at " + c.X + ", " + c.Y + (not ? " isn't " : " is ") + HexText(c.Color);
                case Cond.K.Number: return "the number on screen" + (c.Percent ? " (as %)" : "") + " " + (not ? "doesn't match " + c.Cmp + " " + c.Rhs : OpWords(c.Cmp) + " " + c.Rhs);
                case Cond.K.Window: return "window \"" + c.Name + "\"" + (not ? " isn't open" : " is open");
                case Cond.K.Front: return "\"" + c.Name + "\"" + (not ? " isn't in front" : " is in front");
                case Cond.K.Key: return c.Name + (not ? " isn't held down" : " is held down");
                case Cond.K.At: return (not ? "not at " : "at ") + "the place \"" + c.Name + "\"";
                case Cond.K.Look: return "the screen " + (not ? "doesn't look" : "looks") + " like its picture (" + (c.Pts ?? new int[0]).Length / 3 + " spots)";
                case Cond.K.Mouse: return "the mouse" + (not ? " isn't" : " is") + " in the area " + c.X + "," + c.Y + " to " + c.X2 + "," + c.Y2;
                case Cond.K.Chance: return (not ? 100 - c.A : c.A) + "% of the time";
                case Cond.K.Every: return (not ? "not every " : "every ") + Ordinal(c.A) + " round";
                case Cond.K.Clock: return "the clock" + (not ? " isn't" : " is") + " between " + ClockText(c.A) + " and " + ClockText(c.B);
                case Cond.K.Yes: return not ? "never" : "always";
                case Cond.K.No: return not ? "always" : "never";
            }
            return MathWords(c.MathText, not);
        }

        static string Ordinal(int n)
        {
            if (n == 1) return "";
            int t = n % 100;
            string suf = t >= 11 && t <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th";
            return n + suf;
        }

        /// <summary>A condition's text in plain words (or the text itself when it can't be read).</summary>
        public static string DescribeText(string text)
        {
            Cond c; string err;
            if (string.IsNullOrWhiteSpace(text)) return "";
            return TryParseCond(text, out c, out err) ? Describe(c) : text;
        }

        /// <summary>Every picture a condition looks for.</summary>
        public static IEnumerable<string> Pictures(Cond c)
        {
            if (c == null) yield break;
            if (c.Kind == Cond.Op.Check)
            {
                if (c.What == Cond.K.Image && !string.IsNullOrEmpty(c.Name)) yield return c.Name;
                yield break;
            }
            foreach (var k in c.Kids) foreach (var n in Pictures(k)) yield return n;
        }

        public static IEnumerable<string> CondPictures(string text)
        {
            Cond c; string err;
            if (string.IsNullOrWhiteSpace(text) || !TryParseCond(text, out c, out err)) return new string[0];
            return Pictures(c).Distinct().ToList();
        }

        /// <summary>The places a condition looks for (at "Shop").</summary>
        public static IEnumerable<string> CondPlaces(string text)
        {
            Cond c; string err;
            var l = new List<string>();
            if ((text ?? "").IndexOf("at", StringComparison.OrdinalIgnoreCase) < 0 || !TryParseCond(text, out c, out err)) return l;
            Action<Cond> walk = null;
            walk = x => { if (x.Kind == Cond.Op.Check && x.What == Cond.K.At) l.Add(x.Name); foreach (var k in x.Kids) walk(k); };
            walk(c);
            return l.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Changes the checks inside a condition's text. The text stays as it is when nothing changed.</summary>
        public static string EditCond(string text, Func<Cond, bool> change)
        {
            Cond c; string err;
            if (string.IsNullOrWhiteSpace(text) || !TryParseCond(text, out c, out err)) return text;
            bool any = false;
            Action<Cond> walk = null;
            walk = x => { foreach (var k in x.Kids) walk(k); if (x.Kind == Cond.Op.Check) any |= change(x); };
            walk(c);
            return any ? CondText(c) : text;
        }

        /// <summary>Moves the spots a condition looks at (the game's window moved, or the screens changed).</summary>
        public static string MoveSpots(string text, Func<int, int, Point> f)
        {
            if ((text ?? "").IndexOf(',') < 0) return text;
            return EditCond(text, x =>
            {
                bool any = false, area = x.What == Cond.K.Number || x.What == Cond.K.Mouse;
                if (area || x.What == Cond.K.Color) { var p = f(x.X, x.Y); any |= p.X != x.X || p.Y != x.Y; x.X = p.X; x.Y = p.Y; }
                if (area) { var p = f(x.X2, x.Y2); any |= p.X != x.X2 || p.Y != x.Y2; x.X2 = p.X; x.Y2 = p.Y; }
                if (x.What == Cond.K.Look)
                    for (int k = 0; k + 2 < x.Pts.Length; k += 3) { var p = f(x.Pts[k], x.Pts[k + 1]); any |= p.X != x.Pts[k] || p.Y != x.Pts[k + 1]; x.Pts[k] = p.X; x.Pts[k + 1] = p.Y; }
                return any;
            });
        }

        /// <summary>Every variable a condition or a math text uses (lower case).</summary>
        public static IEnumerable<string> Names(string text)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(text)) return l;
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == '"') { int e = text.IndexOf('"', i + 1); i = e < 0 ? text.Length : e + 1; continue; }
                if (char.IsLetter(text[i]) || text[i] == '_')
                {
                    int a = i;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                    if (i < text.Length && text[i] == '(') continue;   // a function
                    l.Add(text.Substring(a, i - a).ToLowerInvariant());
                    continue;
                }
                i++;
            }
            return l;
        }

        // ---------------- checking at run time ----------------

        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);

        public static bool Eval(Cond c, ICondEnv env)
        {
            switch (c.Kind)
            {
                case Cond.Op.And: foreach (var k in c.Kids) if (!Eval(k, env)) return false; return true;
                case Cond.Op.Or: foreach (var k in c.Kids) if (Eval(k, env)) return true; return false;
                case Cond.Op.Not: return c.Kids.Count == 0 || !Eval(c.Kids[0], env);
            }
            switch (c.What)
            {
                case Cond.K.Image: { Point at; return env.Image(c.Name, out at); }
                case Cond.K.Color:
                {
                    int px = env.Pixel(c.X, c.Y);
                    return px >= 0 && ColorNear(px, c.Color, 36);
                }
                case Cond.K.Number:
                {
                    var r = Rectangle.FromLTRB(Math.Min(c.X, c.X2), Math.Min(c.Y, c.Y2), Math.Max(c.X, c.X2), Math.Max(c.Y, c.Y2));
                    double v;
                    if (!Ocr.ParseNumber(env.ReadText(r), c.Percent, out v)) return false;
                    if (c.MathFn == null) { string e; if (!Vars.TryParseCondition(NumVar + " " + c.Cmp + " " + c.Rhs, out c.MathFn, out e)) return false; }
                    double val = v;
                    return c.MathFn(n => string.Equals(n, NumVar, StringComparison.OrdinalIgnoreCase) ? val : env.Var(n));
                }
                case Cond.K.Window: return env.WindowOpen(c.Name);
                case Cond.K.At: return env.AtPlace(c.Name);
                case Cond.K.Look: return Places.LookTrue(c.Pts, env.Pixel);
                case Cond.K.Front: return env.WindowFront(c.Name);
                case Cond.K.Key: try { return (GetAsyncKeyState(c.Vk) & 0x8000) != 0; } catch { return false; }
                case Cond.K.Mouse:
                {
                    Point p;
                    try { if (!GetCursorPos(out p)) return false; } catch { return false; }
                    return p.X >= Math.Min(c.X, c.X2) && p.X <= Math.Max(c.X, c.X2) && p.Y >= Math.Min(c.Y, c.Y2) && p.Y <= Math.Max(c.Y, c.Y2);
                }
                case Cond.K.Chance: return env.Rng.Next(100) < c.A;
                case Cond.K.Every: return c.A <= 1 || env.Round % c.A == 0;
                case Cond.K.Clock:
                {
                    int m = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
                    return c.A <= c.B ? m >= c.A && m < c.B : m >= c.A || m < c.B;   // 22:00-02:00 goes past midnight
                }
                case Cond.K.Yes: return true;
                case Cond.K.No: return false;
            }
            if (c.MathFn == null) { string e; if (!Vars.TryParseCondition(c.MathText, out c.MathFn, out e)) return false; }
            return c.MathFn(env.Var);
        }

        public static bool ColorNear(int a, int b, int tol)
        {
            int dr = ((a >> 16) & 255) - ((b >> 16) & 255), dg = ((a >> 8) & 255) - ((b >> 8) & 255), db = (a & 255) - (b & 255);
            return Math.Abs(dr) <= tol && Math.Abs(dg) <= tol && Math.Abs(db) <= tol;
        }

        // ---------------- sentences for the list and the debugger ----------------

        static string Secs(int ms)
        {
            if (ms <= 0) return "no limit";
            if (ms < 1000) return ms + " ms";
            if (ms < 60000) return (ms / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) + " s";
            if (ms < 3600000) return (ms / 60000.0).ToString("0.#", CultureInfo.CurrentCulture) + " min";
            return (ms / 3600000.0).ToString("0.#", CultureInfo.CurrentCulture) + " h";
        }
        public static string TimeText(int ms) { return Secs(ms); }

        /// <summary>The words shown on a logic row after its tag: "hp is below 30", "5 times", "Heal".</summary>
        public static string RowText(MacroStep s)
        {
            switch (s.Kind)
            {
                case StepKind.Block:
                    switch (BT(s))
                    {
                        case BlockType.If: case BlockType.While: case BlockType.Until: case BlockType.WaitUntil: case BlockType.Whenever:
                            return string.IsNullOrWhiteSpace(s.Text) ? "" : DescribeText(s.Text);
                        case BlockType.Loop: return IsGroup(s) ? GroupName(s) : LoopText(s);
                        case BlockType.Random: return "pick one option each time";
                        case BlockType.Choose: return s.X == 1 ? "by the first picture seen" : "by the value of " + (string.IsNullOrWhiteSpace(s.Text) ? "?" : s.Text.Trim());
                        case BlockType.Try: return "if a step fails, go to If it fails";
                        case BlockType.Action:
                            if (Places.IsLost(s)) return "when it doesn't know the screen";
                            if (Places.HasLook(s) && string.IsNullOrWhiteSpace(s.Goto)) return (s.Text ?? "").Trim() + "   (how does it look?)";
                            return string.IsNullOrWhiteSpace(s.Text) ? "?" : Places.IsWay(s) ? s.Text.Trim().Replace(" > ", " \u2192 ") : s.Text.Trim();
                        case BlockType.Idle: return IdleText(s);
                    }
                    break;
                case StepKind.Branch:
                    switch (RT(s))
                    {
                        case BranchType.ElseIf: return string.IsNullOrWhiteSpace(s.Text) ? "" : DescribeText(s.Text);
                        case BranchType.Else: return "otherwise";
                        case BranchType.TimedOut: return "it didn't happen in time";
                        case BranchType.IfFails: return "a step above failed";
                        case BranchType.Option: return Math.Max(0, s.Count) + " (weight)";
                        case BranchType.Case: return s.X == 1 ? (string.IsNullOrEmpty(s.Text) ? "pick a picture" : "\"" + s.Text + "\"") : (string.IsNullOrWhiteSpace(s.Text) ? "?" : "= " + s.Text.Trim());
                    }
                    break;
                case StepKind.End: return "";
                case StepKind.Jump: return JumpSubs[(int)JT(s)];
                case StepKind.Call: return Places.IsHere(s) ? "the place I'm at" : Places.IsMap(s) ? "the map: the place whose turn it is" : string.IsNullOrWhiteSpace(s.Text) ? Places.IsGo(s) ? "pick a place" : "pick an action" : s.Text.Trim();
            }
            return "";
        }

        /// <summary>When idle: "1 min away (no mouse or keys)". The time comes first, so a narrow row still shows it.</summary>
        public static string IdleText(MacroStep s) { return Secs(IdleMs(s)) + " away (no mouse or keys)"; }

        /// <summary>When idle: how long you must be away (at least half a second).</summary>
        public static int IdleMs(MacroStep s) { return Math.Max(500, s.Ms); }

        public static string LoopText(MacroStep s)
        {
            if (s.X == 2) return (Vars.IsName(s.Text ?? "") ? s.Text : "i") + " from " + s.Y + " to " + s.X2;
            return s.Count <= 0 ? "forever" : s.Count == 1 ? "1 time" : s.Count + " times";
        }

        /// <summary>A short line for a logic step, for the dry run, the timing report and the debugger.</summary>
        public static string Describe(MacroStep s)
        {
            string t = RowText(s);
            switch (s.Kind)
            {
                case StepKind.Block:
                    switch (BT(s))
                    {
                        case BlockType.If: return "if " + t;
                        case BlockType.Loop: return IsGroup(s) ? "group " + t : "loop " + t;
                        case BlockType.While: return "while " + t + (s.Ms > 0 ? " (max " + Secs(s.Ms) + ")" : "");
                        case BlockType.Until: return "until " + t + (s.Ms > 0 ? " (max " + Secs(s.Ms) + ")" : "");
                        case BlockType.WaitUntil: return "wait until " + t + (s.Ms > 0 ? " (max " + Secs(s.Ms) + ")" : "");
                        case BlockType.Whenever: return "whenever " + t;
                        case BlockType.Action: return (Places.IsPlace(s) ? "place " : Places.IsWay(s) ? "way " : Places.IsLost(s) ? "lost: " : Places.IsPop(s) ? "pop-up " : "action ") + t;
                        case BlockType.Choose: return "choose " + t;
                        case BlockType.Random: return "random: " + t;
                        case BlockType.Try: return "try";
                        case BlockType.Idle: return "when idle: " + t;
                    }
                    break;
                case StepKind.Branch: return Title(s).ToLowerInvariant() + (RT(s) == BranchType.ElseIf || RT(s) == BranchType.Case ? " " + t : RT(s) == BranchType.Option ? " " + Math.Max(0, s.Count) : "");
                case StepKind.End: return "end";
                case StepKind.Jump: return Title(s).ToLowerInvariant() + ": " + t;
                case StepKind.Call: return Places.IsGo(s) ? "go to " + t + (s.Ms > 0 ? " (max " + Secs(s.Ms) + ")" : "") : Places.IsHere(s) || Places.IsMap(s) ? "play " + t : "call " + t;
            }
            return t;
        }

        // ---------------- the problem check ----------------

        /// <summary>Everything worth a look: broken blocks, loops that never wait, empty branches, unused variables, old jumps.</summary>
        public static List<LogicProblem> Check(IList<MacroStep> st, IList<string> startVars)
        {
            var sh = Build(st);
            var list = new List<LogicProblem>(sh.Problems);
            int n = st.Count;
            var actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++) if (st[i].Kind == StepKind.Block && BT(st[i]) == BlockType.Action && !Places.IsAny(st[i]) && !string.IsNullOrWhiteSpace(st[i].Text)) actions.Add(st[i].Text.Trim());
            for (int i = 0; i < n; i++)
            {
                var s = st[i];
                if (HasCond(s))
                {
                    string err = null; Cond c;
                    if (string.IsNullOrWhiteSpace(s.Text)) err = "pick what to check";
                    else TryParseCond(s.Text, out c, out err);
                    if (err != null) list.Add(new LogicProblem { Step = i, Error = true, Text = "Step " + (i + 1) + " (" + Title(s) + "): " + err });
                }
                if (sh.IsOpener(i))
                {
                    var t = BT(s);
                    int e = sh.End[i];
                    if (IsLoop(t) && !s.Off)
                    {
                        bool waits = false;
                        for (int k = i + 1; k < Math.Min(n, e) && !waits; k++) waits = TakesTime(st[k]);
                        if (!waits && (t != BlockType.Loop || s.Count <= 0 || s.Count > 100))
                            list.Add(new LogicProblem
                            {
                                Step = i, Text = "Step " + (i + 1) + ": this " + BlockNames[(int)t] + " has no wait. It can run thousands of times a second.",
                                Fix = "Add a 100 ms wait",
                                Apply = l => { int at = l.IndexOf(s); var sh2 = Build(l); if (at >= 0) l.Insert(Math.Min(l.Count, sh2.End[at]), new MacroStep { Kind = StepKind.Wait, Ms = 100, Ms2 = 100 }); }
                            });
                    }
                    if (t == BlockType.Random && sh.Br[i].Count == 0)
                        list.Add(new LogicProblem { Step = i, Error = true, Text = "Step " + (i + 1) + ": Random needs at least one Option" });
                    if (t == BlockType.Choose && !sh.Br[i].Any(b => RT(st[b]) == BranchType.Case))
                        list.Add(new LogicProblem { Step = i, Error = true, Text = "Step " + (i + 1) + ": Choose needs at least one Case" });
                    if ((t == BlockType.Random || t == BlockType.Choose) && sh.Br[i].Count > 0 && sh.Br[i][0] > i + 1)
                        list.Add(new LogicProblem { Step = i + 1, Text = "Step " + (i + 2) + ": steps before the first " + (t == BlockType.Random ? "Option" : "Case") + " never run" });
                    if (t == BlockType.Action && !Places.IsAny(s) && string.IsNullOrWhiteSpace(s.Text))
                        list.Add(new LogicProblem { Step = i, Error = true, Text = "Step " + (i + 1) + ": give the Action a name" });
                    if (t == BlockType.If)
                    {
                        // an Else that isn't the last branch hides the ones after it
                        var brs = sh.Br[i];
                        for (int k = 0; k < brs.Count - 1; k++)
                            if (RT(st[brs[k]]) == BranchType.Else)
                                list.Add(new LogicProblem { Step = brs[k + 1], Text = "Step " + (brs[k + 1] + 1) + ": this Else if comes after Else, so it never runs" });
                    }
                    if (t != BlockType.Action && t != BlockType.Whenever && t != BlockType.Random && t != BlockType.Choose && SectionSize(st, sh, i) == 0 && e < n && t != BlockType.WaitUntil)
                        list.Add(new LogicProblem { Step = i, Text = "Step " + (i + 1) + ": the " + BlockNames[(int)t] + " block is empty" });
                }
                if (s.Kind == StepKind.Jump && !s.Off)
                {
                    var jt = JT(s);
                    if (jt == JumpType.Break || jt == JumpType.Next)
                    {
                        bool inLoop = false;
                        for (int p = sh.Parent[i]; p >= 0 && !inLoop; p = sh.Parent[p]) inLoop = IsLoop(BT(st[p]));
                        if (!inLoop) list.Add(new LogicProblem { Step = i, Text = "Step " + (i + 1) + ": " + Title(s) + " only works inside a Loop, While or Until", Fix = "Delete it", Apply = l => l.Remove(s) });
                    }
                    if (jt == JumpType.Return)
                    {
                        bool inAct = false;
                        for (int p = sh.Parent[i]; p >= 0 && !inAct; p = sh.Parent[p]) inAct = BT(st[p]) == BlockType.Action || BT(st[p]) == BlockType.Whenever;
                        if (!inAct) list.Add(new LogicProblem { Step = i, Text = "Step " + (i + 1) + ": Return only works inside an Action or a Whenever" });
                    }
                }
                if (Places.IsPlainCall(s) && !s.Off && !actions.Contains((s.Text ?? "").Trim()))
                    list.Add(new LogicProblem { Step = i, Error = true, Text = "Step " + (i + 1) + ": there's no Action called \"" + (s.Text ?? "").Trim() + "\"" });
            }

            Places.Check(st, sh, list);

            // variables that are set or given a start value but never read
            var setOnly = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                var s = st[i];
                if (s.Kind == StepKind.SetVar)
                {
                    string nm; Func<Func<string, double>, double> f; string err;
                    if (Vars.TryParseSet(s.Text, out nm, out f, out err))
                    {
                        if (!setOnly.ContainsKey(nm)) setOnly[nm] = i;
                        string rhs = s.Text.Substring(Math.Min(s.Text.Length, s.Text.IndexOf(nm, StringComparison.OrdinalIgnoreCase) + nm.Length));
                        foreach (var x in Names(rhs.TrimStart('+', '-', '*', '/', '=', ' '))) read.Add(x);
                        if (s.Text.Contains("+=") || s.Text.Contains("-=") || s.Text.Contains("*=") || s.Text.Contains("/=") || s.Text.Contains("++") || s.Text.Contains("--")) { }
                    }
                }
                else if (s.Kind == StepKind.ReadNumber) { if (Vars.IsName(s.Text ?? "") && !setOnly.ContainsKey(s.Text)) setOnly[s.Text] = i; }
                else if (s.Kind == StepKind.Block && BT(s) == BlockType.Loop && s.X == 2) { }
                else if (HasCond(s) || s.Kind == StepKind.Type || (s.Kind == StepKind.Block && BT(s) == BlockType.Choose && s.X == 0) || (s.Kind == StepKind.Branch && RT(s) == BranchType.Case && s.X == 0))
                {
                    string txt = s.Text ?? "";
                    if (s.Kind == StepKind.Type)
                    {
                        for (int a = txt.IndexOf('{'); a >= 0; a = txt.IndexOf('{', a + 1))
                        {
                            int b = txt.IndexOf('}', a + 1);
                            if (b > a) read.Add(txt.Substring(a + 1, b - a - 1).Trim());
                        }
                    }
                    else foreach (var x in Names(txt)) read.Add(x);
                }
                if (Places.HasLook(s)) foreach (var x in CondVars(s.Goto)) read.Add(x);
            }
            if (startVars != null) foreach (var v in startVars) if (!setOnly.ContainsKey(v)) setOnly[v] = -1;
            foreach (var kv in setOnly)
                if (!read.Contains(kv.Key) && !IsBuiltIn(kv.Key))
                    list.Add(new LogicProblem { Step = kv.Value, Text = "\"" + kv.Key + "\" is set but never used" });

            if (st.Any(x => x.Kind == StepKind.Repeat || (x.Kind == StepKind.If && x.Target > 0)))
                list.Add(new LogicProblem { Step = -1, Text = "This macro uses old \"go to step\" jumps. Blocks are easier to read.", Fix = "Turn into blocks", Apply = l => ConvertJumps(l) });
            return list;
        }

        static bool TakesTime(MacroStep s)
        {
            if (s.Off) return false;
            switch (s.Kind)
            {
                case StepKind.Wait: return Math.Max(s.Ms, s.Ms2) >= 20;
                case StepKind.Hold: case StepKind.WaitColor: case StepKind.WaitImage: case StepKind.WaitWindow: case StepKind.FindAny:
                case StepKind.Click: case StepKind.Drag: case StepKind.Type: case StepKind.RunMacro: case StepKind.ReadNumber: case StepKind.Call:
                    return true;
                case StepKind.Block: return BT(s) == BlockType.WaitUntil || BT(s) == BlockType.Idle || (BT(s) == BlockType.Choose && s.X == 1);
            }
            return false;
        }

        /// <summary>The variables a condition reads (not its keywords or picture names), lower case.</summary>
        public static IEnumerable<string> CondVars(string text)
        {
            Cond c; string err;
            var l = new List<string>();
            if (string.IsNullOrWhiteSpace(text) || !TryParseCond(text, out c, out err)) return l;
            Action<Cond> walk = null;
            walk = x =>
            {
                if (x.Kind != Cond.Op.Check) { foreach (var k in x.Kids) walk(k); return; }
                if (x.What == Cond.K.Math) l.AddRange(Names(x.MathText));
                else if (x.What == Cond.K.Number) l.AddRange(Names(x.Rhs));
            };
            walk(c);
            return l.Distinct();
        }

        /// <summary>Every variable the macro uses, with the steps that use it (built-in values left out).</summary>
        public static SortedDictionary<string, List<int>> VarUses(IList<MacroStep> st)
        {
            var d = new SortedDictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            Action<string, int> use = (nm, i) =>
            {
                if (string.IsNullOrWhiteSpace(nm) || !Vars.IsName(nm) || IsBuiltIn(nm)) return;
                List<int> l;
                if (!d.TryGetValue(nm, out l)) d[nm] = l = new List<int>();
                if (!l.Contains(i)) l.Add(i);
            };
            for (int i = 0; i < st.Count; i++)
            {
                var s = st[i];
                string txt = s.Text ?? "";
                if (s.Kind == StepKind.SetVar)
                {
                    string nm; Func<Func<string, double>, double> f; string err;
                    if (Vars.TryParseSet(txt, out nm, out f, out err)) use(nm, i);
                    foreach (var x in Names(txt)) use(x, i);
                }
                else if (s.Kind == StepKind.ReadNumber) use(txt.Trim(), i);
                else if (s.Kind == StepKind.If && s.IsMathIf) foreach (var x in Names(txt)) use(x, i);
                else if (s.Kind == StepKind.Block && BT(s) == BlockType.Loop && s.X == 2) use(txt.Trim(), i);
                else if (HasCond(s)) foreach (var x in CondVars(txt)) use(x, i);
                else if (Places.HasLook(s)) foreach (var x in CondVars(s.Goto)) use(x, i);
                else if ((s.Kind == StepKind.Block && BT(s) == BlockType.Choose && s.X == 0) || (s.Kind == StepKind.Branch && RT(s) == BranchType.Case && s.X == 0))
                    foreach (var x in Names(txt)) use(x, i);
                else if (s.Kind == StepKind.Type)
                    for (int a = txt.IndexOf('{'); a >= 0; a = txt.IndexOf('{', a + 1))
                    {
                        int b = txt.IndexOf('}', a + 1);
                        if (b > a) use(txt.Substring(a + 1, b - a - 1).Trim(), i);
                    }
            }
            return d;
        }

        /// <summary>"hp=100;bag=0" as names and start values.</summary>
        public static Dictionary<string, double> ParseVars(string text)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (text ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string n = part.Substring(0, eq).Trim();
                double v;
                if (Vars.IsName(n) && double.TryParse(part.Substring(eq + 1).Trim(), NumberStyles.Float, Inv, out v)) d[n] = v;
            }
            return d;
        }

        public static string VarsText(IEnumerable<KeyValuePair<string, double>> vars)
        {
            return string.Join(";", vars.Where(kv => Vars.IsName(kv.Key)).Select(kv => kv.Key + "=" + kv.Value.ToString("R", Inv)));
        }

        public static readonly string[] BuiltIns = { "round", "lap", "seconds", "minutes", "hour", "minute", "mouse_x", "mouse_y", "found_x", "found_y", "random", "yes", "no" };
        public static bool IsBuiltIn(string name) { return BuiltIns.Any(b => string.Equals(b, name, StringComparison.OrdinalIgnoreCase)); }

        // ---------------- old jumps -> blocks ----------------

        /// <summary>
        /// Turns old jumps into blocks where it's safe: a Repeat that goes back becomes a Loop around those steps,
        /// and an If that jumps forward becomes "If not ..." around the steps it skips. Gives how many it changed.
        /// </summary>
        public static int ConvertJumps(List<MacroStep> l)
        {
            int changed = 0;
            for (int guard = 0; guard < 200; guard++)
            {
                MacroStep.ResolveJumps(l);
                int found = -1;
                for (int i = 0; i < l.Count && found < 0; i++)
                {
                    var s = l[i];
                    if (s.Off) continue;
                    if (s.Kind == StepKind.Repeat && s.Target >= 1 && s.Target - 1 < i && SafeRange(l, s.Target - 1, i, i)) found = i;
                    else if (s.Kind == StepKind.If && s.Target - 1 > i + 1 && s.Target - 1 <= l.Count && SafeRange(l, i + 1, s.Target - 1, i)) found = i;
                }
                if (found < 0) break;
                // remember where every jump goes (by step), so the numbers can follow the steps that move
                var aim = new Dictionary<MacroStep, MacroStep>();
                var aimB = new Dictionary<MacroStep, List<MacroStep>>();
                foreach (var j in l)
                {
                    if (j.IsJump && j.Target >= 1 && j.Target <= l.Count) aim[j] = l[j.Target - 1];
                    if (j.Kind == StepKind.FindAny) aimB[j] = j.Branches().Select(b => b.Target >= 1 && b.Target <= l.Count ? l[b.Target - 1] : null).ToList();
                }
                var st = l[found];
                MacroStep repl = null;
                if (st.Kind == StepKind.Repeat)
                {
                    int from = st.Target - 1;
                    var loop = new MacroStep { Kind = StepKind.Block, Button = (int)BlockType.Loop, Count = Math.Max(1, st.Count), Note = st.Note };
                    repl = l[found] = new MacroStep { Kind = StepKind.End };
                    l.Insert(from, loop);
                }
                else
                {
                    int to = st.Target - 1;   // the step it jumps to: the If covers found+1 .. to-1
                    var cond = IfAsCond(st);
                    var blk = new MacroStep { Kind = StepKind.Block, Button = (int)BlockType.If, Text = cond == null ? "yes" : "not " + (cond.Kind == Cond.Op.Check ? CondText(cond) : "(" + CondText(cond) + ")"), Note = st.Note };
                    if (cond != null && cond.Kind == Cond.Op.Not && cond.Kids.Count == 1) blk.Text = CondText(cond.Kids[0]);
                    l.Insert(to, new MacroStep { Kind = StepKind.End });
                    repl = l[found] = blk;
                }
                foreach (var kv in aim)
                {
                    var to = kv.Value;
                    int at = l.IndexOf(to == st ? repl : to);   // the jump that became a block (or End): its new step
                    if (at >= 0) kv.Key.Target = at + 1;
                }
                foreach (var kv in aimB)
                {
                    var bs = kv.Key.Branches();
                    for (int k = 0; k < bs.Count && k < kv.Value.Count; k++)
                    {
                        int at = kv.Value[k] == null ? -1 : l.IndexOf(kv.Value[k]);
                        if (at >= 0) bs[k].Target = at + 1;
                    }
                    kv.Key.SetBranches(bs);
                }
                changed++;
            }
            MacroStep.BindJumps(l);
            return changed;
        }

        /// <summary>An old If step's check as a condition.</summary>
        static Cond IfAsCond(MacroStep s)
        {
            Cond c;
            switch (s.Button)
            {
                case 0: c = Cond.Check(Cond.K.Image); c.Name = s.Text ?? ""; return c;
                case 1: c = Cond.Check(Cond.K.Image); c.Name = s.Text ?? ""; return new Cond { Kind = Cond.Op.Not, Kids = { c } };
                case 2: c = Cond.Check(Cond.K.Color); c.X = s.X; c.Y = s.Y; c.Color = s.Color; return c;
                case 3: c = Cond.Check(Cond.K.Color); c.X = s.X; c.Y = s.Y; c.Color = s.Color; return new Cond { Kind = Cond.Op.Not, Kids = { c } };
            }
            string err;
            return TryParseCond(s.Text, out c, out err) ? c : null;
        }

        /// <summary>No other jump goes into or out of steps a..b (inclusive of a, exclusive of b), and blocks there are whole.</summary>
        static bool SafeRange(List<MacroStep> l, int a, int b, int self)
        {
            for (int i = 0; i < l.Count; i++)
            {
                if (i == self) continue;
                var s = l[i];
                var targets = new List<int>();
                if (s.IsJump && (s.Kind != StepKind.Counter || s.Button == 1)) targets.Add(s.Target - 1);
                if (s.Kind == StepKind.FindAny) targets.AddRange(s.Branches().Where(x => x.Target > 0).Select(x => x.Target - 1));
                bool inside = i >= a && i < b;
                foreach (int t in targets)
                {
                    bool tin = t >= a && t < b;
                    if (inside != tin && t != a && t != b) return false;
                    if (!inside && t > a && t < b) return false;
                }
            }
            int depth = 0;
            for (int i = a; i < b; i++)
            {
                if (l[i].Kind == StepKind.Block) depth++;
                else if (l[i].Kind == StepKind.End) { depth--; if (depth < 0) return false; }
                else if (l[i].Kind == StepKind.Branch && depth == 0) return false;
            }
            return depth == 0;
        }

        // ---------------- estimate ----------------

        /// <summary>One round's time with blocks (If counts its first branch, loops their laps). Null when there are no blocks.</summary>
        public static double? EstimateMs(IList<MacroStep> st, Func<MacroStep, double> stepMs, out bool unsure)
        {
            unsure = false;
            var sh = Build(st);
            if (!sh.Any) return null;
            bool u = false;
            double ms = Range(st, sh, 0, st.Count, stepMs, ref u, 0);
            unsure = u;
            return ms;
        }

        static double Range(IList<MacroStep> st, Shape sh, int a, int b, Func<MacroStep, double> stepMs, ref bool unsure, int depth)
        {
            double ms = 0;
            if (depth > 30) { unsure = true; return 0; }
            for (int i = a; i < b; i++)
            {
                var s = st[i];
                if (s.Kind == StepKind.Branch || s.Kind == StepKind.End) continue;
                if (Places.IsMove(s)) { if (!s.Off) { unsure = true; ms += 1000; } continue; }   // where it is decides
                if (s.Kind == StepKind.Call)
                {
                    int at = -1;
                    for (int k = 0; k < st.Count && at < 0; k++) if (sh.IsOpener(k) && BT(st[k]) == BlockType.Action && string.Equals((st[k].Text ?? "").Trim(), (s.Text ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) at = k;
                    if (at >= 0 && !s.Off) ms += Range(st, sh, at + 1, Math.Min(st.Count, sh.End[at]), stepMs, ref unsure, depth + 1);
                    continue;
                }
                if (s.Kind == StepKind.Jump) { if (!s.Off) unsure = true; continue; }
                if (!sh.IsOpener(i)) { ms += stepMs(s); continue; }
                int e = Math.Min(st.Count, sh.End[i]);
                int next = e;   // skip to after the block
                if (s.Off) { i = next; continue; }
                var t = BT(s);
                var brs = sh.Br[i];
                int firstEnd = brs.Count > 0 ? brs[0] : e;
                switch (t)
                {
                    case BlockType.Action: case BlockType.Whenever: break;
                    case BlockType.Loop:
                    {
                        int laps = s.X == 2 ? Math.Abs(s.X2 - s.Y) + 1 : s.Count;
                        if (laps <= 0) { unsure = true; laps = 1; }
                        ms += laps * Range(st, sh, i + 1, e, stepMs, ref unsure, depth + 1);
                        break;
                    }
                    case BlockType.Random:
                    {
                        double sum = 0, w = 0;
                        for (int k = 0; k < brs.Count; k++)
                        {
                            int end = k + 1 < brs.Count ? brs[k + 1] : e;
                            double wt = Math.Max(0, st[brs[k]].Count);
                            sum += wt * Range(st, sh, brs[k] + 1, end, stepMs, ref unsure, depth + 1);
                            w += wt;
                        }
                        if (w > 0) ms += sum / w;
                        break;
                    }
                    case BlockType.Choose:
                    {
                        unsure = true;
                        if (brs.Count > 0) ms += Range(st, sh, brs[0] + 1, brs.Count > 1 ? brs[1] : e, stepMs, ref unsure, depth + 1);
                        break;
                    }
                    default:
                        unsure |= t != BlockType.Try;
                        ms += Range(st, sh, i + 1, firstEnd, stepMs, ref unsure, depth + 1);
                        break;
                }
                i = next;
            }
            return ms;
        }
    }
}
