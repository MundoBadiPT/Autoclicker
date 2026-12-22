using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>
    /// A macro as text, one step per line, and back. Every step kind and setting round-trips.
    ///   [note] (off) press Ctrl + C          a note in brackets, (off) = turned off (the run skips it)
    ///   // comment                           ignored, like empty lines
    /// See <see cref="Help"/> for every command.
    /// </summary>
    static class MacroScript
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public const string Help =
            "One step per line.\r\n" +
            "[Note] in front names a step, (off) turns it off,\r\n" +
            "// starts a comment. ? = not picked yet.\r\n" +
            "Times: 500ms, 1.5s, or a range 500-900ms.\r\n" +
            "\r\n" +
            "KEYS\r\n" +
            "press Ctrl + C\r\n" +
            "hold E 1500ms            hold E 1000-2000ms\r\n" +
            "down W                   up W\r\n" +
            "type \"Gold: {gold}\"\r\n" +
            "\r\n" +
            "MOUSE\r\n" +
            "click left               click right at 400,300\r\n" +
            "click left at 400,300 hold 300ms\r\n" +
            "click left at 400,300 button \"Play\"   (finds the button near there)\r\n" +
            "move 400,300             scroll down 3\r\n" +
            "drag left 10,20 -> 300,400 300ms\r\n" +
            "\r\n" +
            "WAITS\r\n" +
            "wait 500ms               wait 500-900ms\r\n" +
            "waitcolor 400,300 #FF8800 becomes limit 5000ms\r\n" +
            "waitcolor 400,300 #FF8800 changes\r\n" +
            "waitimage \"Sell\" appears\r\n" +
            "waitimage \"Sell\" appears+click limit 3000ms\r\n" +
            "waitimage \"Sell\" disappears\r\n" +
            "window \"Roblox\" wait\r\n" +
            "window \"Roblox\" wait+front limit 10000ms\r\n" +
            "window \"Notepad\" front\r\n" +
            "screenshot   screenshot window \"Drop {count}\"\r\n" +
            "\r\n" +
            "LOGIC (go to a step number or a \"Note\")\r\n" +
            "repeat 5 from 2          repeat 3 from \"Farm\"\r\n" +
            "if image \"Boss\" goto 7  if no image \"Boss\" goto 7\r\n" +
            "if color 400,300 #FF0000 goto 5\r\n" +
            "if not color 400,300 #FF0000 goto 5\r\n" +
            "if hp < 30 goto \"Heal\"\r\n" +
            "counter 50 stop          counter 50 goto 3\r\n" +
            "findany click limit 5000ms: \"Sell\" -> 4, \"Boss\" -> next\r\n" +
            "run macro 2\r\n" +
            "\r\n" +
            "VARIABLES\r\n" +
            "set gold = gold + 10     set count++\r\n" +
            "read hp from 10,20 to 110,60\r\n" +
            "read hp from 10,20 to 110,60 percent\r\n" +
            "\r\n" +
            "BLOCKS (steps go inside, until end)\r\n" +
            "if hp < 30               elseif image \"Boss\"\r\n" +
            "else                     end\r\n" +
            "loop 5    loop forever   loop i from 1 to 10\r\n" +
            "while hp > 30 limit 60s  until gold >= 1000 limit 2h\r\n" +
            "waituntil front \"Roblox\" limit 30s   timedout\r\n" +
            "random    option 60      option 40\r\n" +
            "choose picture click limit 10s   case \"Claim\"\r\n" +
            "choose value round       case 3    else\r\n" +
            "try       iffails\r\n" +
            "group \"Sell loot\"   (a named set of steps you can fold away, runs once)\r\n" +
            "action Heal              call Heal     return\r\n" +
            "whenever hp < 30 every 250ms\r\n" +
            "whenidle 60s   (runs once you leave the mouse and keyboard alone that long, starts over if you come back)\r\n" +
            "break     next     stop     restart\r\n" +
            "\r\n" +
            "PLACES (your game's screens, see the Map button)\r\n" +
            "place \"Menu\" when image \"Play\"       goto \"Shop\" limit 60s\r\n" +
            "way \"Menu\" to \"Shop\" limit 8s        playplace\r\n" +
            "lost after 4s                        playmap limit 60s\r\n" +
            "place \"Shop\" every 5m when image \"Shop sign\"\r\n" +
            "popup \"Gift\" when image \"Claim\"\r\n" +
            "\r\n" +
            "CHECKS (for if, elseif, while, until, waituntil, whenever)\r\n" +
            "image \"Boss\"   color 400,300 #FF8800   window \"Roblox\"\r\n" +
            "front \"Roblox\"   key Shift   mouse in 0,0 200,200\r\n" +
            "number 10,20 110,60 < 30   chance 30   every 5\r\n" +
            "clock 18:00-22:00   hp < 30   seconds > 600   lap = 3   at \"Shop\"\r\n" +
            "Join them: not, and, or, ( ). Like: image \"Boss\" and not key Shift\r\n";

        // ---------------- steps -> text ----------------

        public static string ToText(IList<MacroStep> steps)
        {
            var sb = new StringBuilder();
            var sh = Logic.Build(steps);
            for (int i = 0; i < steps.Count; i++)
                sb.Append(new string(' ', 4 * Math.Min(12, sh.Depth[i]))).Append(Line(steps[i])).Append("\r\n");   // blocks are indented
            return sb.ToString();
        }

        /// <summary>A key by its name ("Shift", "Left Ctrl", "F5"), or -1.</summary>
        public static int KeyCode(string name) { return KeyByName(name ?? ""); }

        /// <summary>A key's name that reads back as the same key.</summary>
        public static string KeyWordOf(int vk) { return KeyWord(vk); }

        public static string Line(MacroStep st)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(st.Note)) sb.Append('[').Append(st.Note.Replace("\\", "\\\\").Replace("]", "\\]")).Append("] ");
            if (st.Off) sb.Append("(off) ");
            sb.Append(Command(st));
            return sb.ToString();
        }

        static string Q(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\""; }
        static string Ms(int ms) { return ms.ToString(Inv) + "ms"; }
        static string Range(int a, int b) { return b > a ? a.ToString(Inv) + "-" + b.ToString(Inv) + "ms" : Ms(a); }
        static string Pt(bool at, int x, int y) { return at ? x.ToString(Inv) + "," + y.ToString(Inv) : "?"; }
        static string Hex(int c) { return "#" + (c & 0xFFFFFF).ToString("X6", Inv); }
        static string Btn(int b) { return b == 1 ? "right" : b == 2 ? "middle" : "left"; }
        static string Key(MacroStep st)
        {
            if (st.Vk <= 0) return "?";
            string m = MacroStep.ModsText(st.Mods);
            return (m.Length > 0 ? m + " + " : "") + KeyWord(st.Vk);
        }

        static readonly Dictionary<int, string> Aliases = new Dictionary<int, string> { { 0xA0, "Left Shift" }, { 0xA2, "Left Ctrl" }, { 0xA4, "Left Alt" }, { 0x5C, "Right Win" } };

        /// <summary>The key's name, or a name that reads back as exactly this key ("Left Shift", "vk 160").</summary>
        static string KeyWord(int vk)
        {
            string n = Settings.KeyName(vk);
            if (KeyByName(n) == vk) return n;
            string a;
            if (Aliases.TryGetValue(vk, out a)) return a;
            return "vk " + vk.ToString(Inv);
        }
        static string Target(MacroStep st) { return !string.IsNullOrEmpty(st.Goto) ? Q(st.Goto) : Math.Max(1, st.Target).ToString(Inv); }
        static string Limit(int ms) { return ms > 0 ? " limit " + Ms(ms) : ""; }
        static string Name(string s) { return Vars.IsName(s ?? "") ? s : Q(s); }

        static string Command(MacroStep st)
        {
            switch (st.Kind)
            {
                case StepKind.Press: return "press " + Key(st);
                case StepKind.Hold: return "hold " + Key(st) + " " + Range(st.Ms, st.Ms2);
                case StepKind.Down: return "down " + Key(st);
                case StepKind.Up: return "up " + Key(st);
                case StepKind.Type: return "type " + Q(st.Text);
                case StepKind.Wait: return "wait " + Range(st.Ms, st.Ms2);
                case StepKind.Click: return "click " + Btn(st.Button) + (st.At ? " at " + Pt(true, st.X, st.Y) : "") + (st.ClicksPicture ? " button " + Q(st.Text) : "") + (st.Ms > 0 ? " hold " + Ms(st.Ms) : "");
                case StepKind.Move: return "move " + Pt(st.At, st.X, st.Y);
                case StepKind.Scroll: return "scroll " + (st.Button == 1 ? "up " : "down ") + Math.Max(1, st.Count).ToString(Inv);
                case StepKind.Drag: return "drag " + Btn(st.Button) + " " + (st.At ? Pt(true, st.X, st.Y) + " -> " + Pt(true, st.X2, st.Y2) : "?") + (st.Ms > 0 ? " " + Ms(st.Ms) : "");
                case StepKind.Repeat: return "repeat " + Math.Max(1, st.Count).ToString(Inv) + " from " + Target(st);
                case StepKind.WaitColor: return "waitcolor " + Pt(st.At, st.X, st.Y) + " " + Hex(st.Color) + (st.Button == 1 ? " changes" : " becomes") + Limit(st.Ms);
                case StepKind.WaitImage: return "waitimage " + Q(st.Text) + (st.Button == 1 ? " disappears" : st.Count == 1 ? " appears+click" : " appears") + Limit(st.Ms);
                case StepKind.If:
                {
                    string what;
                    switch (st.Button)
                    {
                        case 0: what = "image " + Q(st.Text); break;
                        case 1: what = "no image " + Q(st.Text); break;
                        case 2: what = "color " + Pt(st.At, st.X, st.Y) + " " + Hex(st.Color); break;
                        case 3: what = "not color " + Pt(st.At, st.X, st.Y) + " " + Hex(st.Color); break;
                        default: what = (st.Text ?? "").Trim(); break;
                    }
                    return "if " + what + (what.Length > 0 ? " " : "") + "goto " + Target(st);
                }
                case StepKind.Counter: return "counter " + Math.Max(1, st.Count).ToString(Inv) + (st.Button == 1 ? " goto " + Target(st) : " stop");
                case StepKind.FindAny:
                {
                    var parts = st.Branches().Select(b => Q(b.Name) + " -> " + (!string.IsNullOrEmpty(b.Goto) ? Q(b.Goto) : b.Target > 0 ? b.Target.ToString(Inv) : "next"));
                    return "findany" + (st.Count == 1 ? " click" : "") + Limit(st.Ms) + ": " + string.Join(", ", parts);
                }
                case StepKind.RunMacro: return "run macro " + (Math.Max(0, st.Count) + 1).ToString(Inv);
                case StepKind.SetVar: return "set " + (st.Text ?? "").Trim();
                case StepKind.ReadNumber: return "read " + Name(st.Text) + " from " + (st.At ? Pt(true, st.X, st.Y) + " to " + Pt(true, st.X2, st.Y2) : "?") + (st.Button == 1 ? " percent" : "");
                case StepKind.Screenshot: return "screenshot" + (st.Button == 1 ? " window" : "") + (string.IsNullOrEmpty(st.Text) ? "" : " " + Q(st.Text));
                case StepKind.WaitWindow: return "window " + Q(st.Text) + (st.Button == 2 ? " front" : st.Button == 1 ? " wait+front" : " wait") + (st.Button != 2 ? Limit(st.Ms) : "");
                case StepKind.Block:
                {
                    string c = (st.Text ?? "").Trim();
                    switch (Logic.BT(st))
                    {
                        case BlockType.If: return "if " + c;
                        case BlockType.Loop: if (Logic.IsGroup(st)) return "group " + Name(c);
                                             return st.X == 2 ? "loop " + (Vars.IsName(c) ? c : "i") + " from " + st.Y.ToString(Inv) + " to " + st.X2.ToString(Inv) : st.Count <= 0 ? "loop forever" : "loop " + st.Count.ToString(Inv);
                        case BlockType.While: return "while " + c + Limit(st.Ms);
                        case BlockType.Until: return "until " + c + Limit(st.Ms);
                        case BlockType.WaitUntil: return "waituntil " + c + Limit(st.Ms);
                        case BlockType.Random: return "random";
                        case BlockType.Choose: return st.X == 1 ? "choose picture" + (st.Vk == 1 ? " click" : "") + Limit(st.Ms) : "choose value " + (c.Length > 0 ? c : "0");
                        case BlockType.Try: return "try";
                        case BlockType.Action:
                            string from, to;
                            if (Places.IsPlace(st)) return "place " + Q(c) + (st.Count == 1 ? " never" : st.Ms > 0 ? " every " + Ms(st.Ms) : "") + ((st.Goto ?? "").Trim().Length > 0 ? " when " + st.Goto.Trim() : "");
                            if (Places.IsPop(st)) return "popup " + Q(c) + ((st.Goto ?? "").Trim().Length > 0 ? " when " + st.Goto.Trim() : "");
                            if (Places.IsWay(st)) { Places.Ends(st, out from, out to); return "way " + Q(from) + " to " + Q(to) + Limit(st.Ms); }
                            if (Places.IsLost(st)) return "lost" + (st.Ms > 0 ? " after " + Ms(st.Ms) : "");
                            return "action " + Name(c);
                        case BlockType.Whenever: return "whenever " + c + (st.Ms > 0 ? " every " + Ms(st.Ms) : "");
                        case BlockType.Idle: return "whenidle " + Ms(Logic.IdleMs(st));
                    }
                    break;
                }
                case StepKind.Branch:
                    switch (Logic.RT(st))
                    {
                        case BranchType.ElseIf: return "elseif " + (st.Text ?? "").Trim();
                        case BranchType.Else: return "else";
                        case BranchType.TimedOut: return "timedout";
                        case BranchType.IfFails: return "iffails";
                        case BranchType.Option: return "option " + Math.Max(0, st.Count).ToString(Inv);
                        case BranchType.Case: return "case " + (st.X == 1 ? Q(st.Text) : (st.Text ?? "").Trim());
                    }
                    break;
                case StepKind.End: return "end";
                case StepKind.Jump: return new[] { "break", "next", "stop", "restart", "return" }[(int)Logic.JT(st)];
                case StepKind.Call: if (Places.IsGo(st)) return "goto " + Q((st.Text ?? "").Trim()) + Limit(st.Ms);
                                    if (Places.IsMap(st)) return "playmap" + Limit(st.Ms);
                                    if (Places.IsHere(st)) return "playplace" + Limit(st.Ms);
                                    return "call " + Name((st.Text ?? "").Trim());
            }
            return "// unknown step";
        }

        // ---------------- text -> steps ----------------

        class Bad : Exception { public Bad(string m) : base(m) { } }

        /// <summary>Reads a whole macro. On a mistake: false, the line number (1 = first) and what's wrong.</summary>
        public static bool TryParse(string text, out List<MacroStep> steps, out int errLine, out string error)
        {
            steps = new List<MacroStep>();
            errLine = 0; error = null;
            var lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var lineOf = new List<int>();
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                if (l.Length == 0 || l.StartsWith("//", StringComparison.Ordinal)) continue;
                try { steps.Add(ParseLine(l)); lineOf.Add(i + 1); }
                catch (Bad ex) { errLine = i + 1; error = ex.Message; return false; }
                if (steps.Count > 500) { errLine = i + 1; error = "A macro can have up to 500 steps"; return false; }
            }
            // jumps by note must name a step that exists; numbers must be in range
            for (int k = 0; k < steps.Count; k++)
            {
                var st = steps[k];
                var notes = new List<string>();
                if (st.IsJump && !string.IsNullOrEmpty(st.Goto) && (st.Kind != StepKind.Counter || st.Button == 1)) notes.Add(st.Goto);
                if (st.Kind == StepKind.FindAny) notes.AddRange(st.Branches().Where(b => !string.IsNullOrEmpty(b.Goto)).Select(b => b.Goto));
                foreach (var n in notes)
                    if (MacroStep.FindNote(steps, n) < 0) { errLine = lineOf[k]; error = "No step has the note \"" + n + "\""; return false; }
                if (st.IsJump && string.IsNullOrEmpty(st.Goto) && st.Target > steps.Count && (st.Kind != StepKind.Counter || st.Button == 1))
                { errLine = lineOf[k]; error = "There's no step " + st.Target + " (the macro has " + steps.Count + ")"; return false; }
                if (st.Kind == StepKind.Repeat && string.IsNullOrEmpty(st.Goto) && st.Target > Math.Max(1, k))
                { errLine = lineOf[k]; error = "Repeat goes back to an earlier step"; return false; }
            }
            // blocks must be whole: every If has its end, no Else outside an If
            var sh = Logic.Build(steps);
            var bad = sh.Problems.FirstOrDefault(p => p.Error);
            if (bad != null)
            {
                errLine = bad.Step >= 0 && bad.Step < lineOf.Count ? lineOf[bad.Step] : lines.Length;
                error = bad.Text.Contains(": ") ? bad.Text.Substring(bad.Text.IndexOf(": ", StringComparison.Ordinal) + 2) : bad.Text;
                error = char.ToUpperInvariant(error[0]) + error.Substring(1);
                return false;
            }
            MacroStep.ResolveJumps(steps);
            MacroStep.BindJumps(steps);
            return true;
        }

        /// <summary>A condition with an optional " limit 30s" (or " every 250ms") at its end.</summary>
        static string CondWithTime(string rest, string word, out int ms)
        {
            ms = 0;
            int at = LastWord(rest, word);
            if (at > 0)
            {
                string tail = rest.Substring(at + word.Length).Trim();
                int a;
                try
                {
                    ParseLongTime(tail, out a);
                    ms = a;
                    rest = rest.Substring(0, at).Trim();
                }
                catch (Bad) { }
            }
            Cond c; string err;
            rest = rest.Trim();
            if (!Logic.TryParseCond(rest, out c, out err)) throw new Bad(err);
            return rest;
        }

        /// <summary>"500ms", "30s", "10m", "2h" (one time, up to a day).</summary>
        static void ParseLongTime(string w, out int ms)
        {
            string t = (w ?? "").Trim().ToLowerInvariant();
            if (t.Length == 0 || t.Contains(" ")) throw new Bad("Write a time like 30s");
            double mul = 1;
            if (t.EndsWith("ms", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 2);
            else if (t.EndsWith("s", StringComparison.Ordinal)) { t = t.Substring(0, t.Length - 1); mul = 1000; }
            else if (t.EndsWith("m", StringComparison.Ordinal) || t.EndsWith("min", StringComparison.Ordinal)) { t = t.TrimEnd('n', 'i', 'm'); mul = 60000; }
            else if (t.EndsWith("h", StringComparison.Ordinal)) { t = t.Substring(0, t.Length - 1); mul = 3600000; }
            double x;
            if (!double.TryParse(t, NumberStyles.Float, Inv, out x) || x < 0) throw new Bad("\"" + w + "\" isn't a time: write 30s, 10m or 2h");
            ms = (int)Math.Round(Math.Min(x * mul, 86400000));
        }

        /// <summary>Reads the words of one line.</summary>
        class Rd
        {
            readonly string s;
            int i;
            public Rd(string text) { s = text; }
            public bool End { get { Skip(); return i >= s.Length; } }
            public string Rest { get { Skip(); return s.Substring(i); } }
            void Skip() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

            public string Word()
            {
                Skip();
                int a = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != ':') i++;
                if (i == a) throw new Bad("Something is missing at the end");
                return s.Substring(a, i - a);
            }

            /// <summary>A word that also ends at a comma (Find any's list).</summary>
            public string ListWord()
            {
                Skip();
                int a = i;
                while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != ',') i++;
                if (i == a) throw new Bad("Something is missing at the end");
                return s.Substring(a, i - a);
            }

            public string PeekWord()
            {
                int save = i;
                try { return End ? "" : Word(); }
                catch (Bad) { return ""; }
                finally { i = save; }
            }

            public bool Is(string w)
            {
                if (!string.Equals(PeekWord(), w, StringComparison.OrdinalIgnoreCase)) return false;
                Word();
                return true;
            }

            public void Expect(string w)
            {
                if (!Is(w)) throw new Bad("Expected \"" + w + "\"" + (End ? " at the end" : " before \"" + Rest + "\""));
            }

            public bool StartsQuote { get { Skip(); return i < s.Length && s[i] == '"'; } }

            public string Quoted()
            {
                Skip();
                if (i >= s.Length || s[i] != '"') throw new Bad("Expected text in quotes" + (End ? "" : " before \"" + Rest + "\""));
                i++;
                var sb = new StringBuilder();
                while (i < s.Length && s[i] != '"')
                {
                    if (s[i] == '\\' && i + 1 < s.Length)
                    {
                        i++;
                        char e = s[i++];
                        sb.Append(e == 'n' ? '\n' : e == 'r' ? '\r' : e == 't' ? '\t' : e);
                        continue;
                    }
                    sb.Append(s[i++]);
                }
                if (i >= s.Length) throw new Bad("A quote isn't closed");
                i++;
                return sb.ToString();
            }

            public bool Eat(char c)
            {
                Skip();
                if (i < s.Length && s[i] == c) { i++; return true; }
                return false;
            }

            public bool EatArrow()
            {
                Skip();
                if (i + 1 < s.Length && s[i] == '-' && s[i + 1] == '>') { i += 2; return true; }
                return false;
            }

            /// <summary>"400,300" (also "400, 300") or "?". False for "?".</summary>
            public bool Point(out int x, out int y)
            {
                x = y = 0;
                string w = Word();
                if (w == "?") return false;
                if (w.EndsWith(",", StringComparison.Ordinal) && !End) w += Word();
                var p = w.Split(',');
                if (p.Length != 2 || !int.TryParse(p[0], NumberStyles.Integer, Inv, out x) || !int.TryParse(p[1], NumberStyles.Integer, Inv, out y))
                    throw new Bad("\"" + w + "\" isn't a spot: write x,y like 400,300");
                return true;
            }

            public int Int(int min, int max, string what)
            {
                string w = Word();
                int n;
                if (!int.TryParse(w, NumberStyles.Integer, Inv, out n)) throw new Bad("\"" + w + "\" isn't a number (" + what + ")");
                return Math.Max(min, Math.Min(max, n));
            }
        }

        /// <summary>"500ms", "1.5s", "500-900ms", "1-2s", "500" (ms).</summary>
        static void ParseTime(string w, out int a, out int b)
        {
            string t = w.Trim().ToLowerInvariant();
            double mul = 1;
            if (t.EndsWith("ms", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 2);
            else if (t.EndsWith("s", StringComparison.Ordinal)) { t = t.Substring(0, t.Length - 1); mul = 1000; }
            var p = t.Split('-');
            double x, y;
            if (p.Length > 2 || !double.TryParse(p[0], NumberStyles.Float, Inv, out x) || x < 0) throw new Bad("\"" + w + "\" isn't a time: write 500ms or 1.5s");
            y = x;
            if (p.Length == 2 && (!double.TryParse(p[1], NumberStyles.Float, Inv, out y) || y < x)) throw new Bad("\"" + w + "\" isn't a time range: write 500-900ms");
            a = (int)Math.Round(Math.Min(x * mul, 3600000));
            b = p.Length == 2 ? (int)Math.Round(Math.Min(y * mul, 3600000)) : 0;
        }

        static int Time(Rd r) { int a, b; string w = r.Word(); ParseTime(w, out a, out b); if (b > 0) throw new Bad("Use one time here, not a range"); return a; }

        static int Color(string w)
        {
            int c;
            string h = w.TrimStart('#');
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, Inv, out c)) throw new Bad("\"" + w + "\" isn't a color: write #RRGGBB like #FF8800");
            return c;
        }

        static int Button(string w)
        {
            switch (w.ToLowerInvariant())
            {
                case "left": return 0;
                case "right": return 1;
                case "middle": return 2;
            }
            throw new Bad("\"" + w + "\" isn't a button: left, right or middle");
        }

        /// <summary>goto 5  or  goto "Note"</summary>
        static void ParseTarget(Rd r, MacroStep st)
        {
            if (r.StartsQuote) { st.Goto = r.Quoted(); st.Target = 1; }
            else { st.Target = r.Int(1, 500, "the step to go to"); st.Goto = ""; }
        }

        static int LimitOpt(Rd r) { return r.Is("limit") ? Time(r) : 0; }

        static void Done(Rd r) { if (!r.End) throw new Bad("Didn't understand \"" + r.Rest + "\""); }

        static MacroStep ParseLine(string line)
        {
            var st = new MacroStep();
            var r = new Rd(line);
            // [note]
            if (line.StartsWith("[", StringComparison.Ordinal))
            {
                var sb = new StringBuilder();
                int k = 1;
                for (; k < line.Length && line[k] != ']'; k++)
                {
                    if (line[k] == '\\' && k + 1 < line.Length) k++;
                    sb.Append(line[k]);
                }
                if (k >= line.Length) throw new Bad("The note's ] is missing");
                st.Note = sb.ToString().Trim();
                if (st.Note.Length > Settings.NoteMax) st.Note = st.Note.Substring(0, Settings.NoteMax);
                r = new Rd(line.Substring(k + 1));
            }
            if (r.Is("(off)")) st.Off = true;
            string cmd = r.Word().ToLowerInvariant();
            switch (cmd)
            {
                case "press": case "down": case "up":
                    st.Kind = cmd == "press" ? StepKind.Press : cmd == "down" ? StepKind.Down : StepKind.Up;
                    ParseKey(r.Rest, st);
                    break;
                case "hold":
                {
                    st.Kind = StepKind.Hold;
                    string rest = r.Rest;
                    int sp = rest.LastIndexOf(' ');
                    if (sp < 0) throw new Bad("Write the key and how long: hold E 1500ms");
                    ParseKey(rest.Substring(0, sp), st);
                    int a, b;
                    ParseTime(rest.Substring(sp + 1), out a, out b);
                    st.Ms = Math.Max(50, a); st.Ms2 = b > st.Ms ? b : 0;
                    return st;
                }
                case "type": st.Kind = StepKind.Type; st.Text = r.Quoted(); Done(r); break;
                case "wait":
                {
                    st.Kind = StepKind.Wait;
                    int a, b;
                    ParseTime(r.Word(), out a, out b);
                    st.Ms = a; st.Ms2 = Math.Max(a, b);
                    Done(r);
                    break;
                }
                case "click":
                    st.Kind = StepKind.Click;
                    st.Button = r.End ? 0 : Button(r.Word());
                    if (r.Is("at")) st.At = r.Point(out st.X, out st.Y);
                    if (r.Is("button")) { st.Text = r.Quoted(); if (!st.At) throw new Bad("A click on a button needs its spot too: click left at 400,300 button \"Play\""); }
                    if (r.Is("hold")) st.Ms = Time(r);
                    Done(r);
                    break;
                case "move": st.Kind = StepKind.Move; st.At = r.Point(out st.X, out st.Y); Done(r); break;
                case "scroll":
                {
                    st.Kind = StepKind.Scroll;
                    string d = r.Word().ToLowerInvariant();
                    if (d != "up" && d != "down") throw new Bad("Scroll up or down");
                    st.Button = d == "up" ? 1 : 0;
                    st.Count = r.End ? 1 : r.Int(1, 100, "how many wheel clicks");
                    Done(r);
                    break;
                }
                case "drag":
                    st.Kind = StepKind.Drag;
                    st.Button = Button(r.Word());
                    st.At = r.Point(out st.X, out st.Y);
                    if (st.At)
                    {
                        if (!r.EatArrow()) throw new Bad("Write where the drag ends: drag left 10,20 -> 300,400");
                        if (!r.Point(out st.X2, out st.Y2)) throw new Bad("Pick both spots, or write ? for none");
                    }
                    if (!r.End) st.Ms = Time(r);
                    Done(r);
                    break;
                case "repeat":
                    st.Kind = StepKind.Repeat;
                    st.Count = r.Int(1, 100000, "how many times");
                    r.Expect("from");
                    ParseTarget(r, st);
                    Done(r);
                    break;
                case "waitcolor":
                {
                    st.Kind = StepKind.WaitColor;
                    st.At = r.Point(out st.X, out st.Y);
                    st.Color = Color(r.Word());
                    string m = r.End ? "becomes" : r.Word().ToLowerInvariant();
                    if (m != "becomes" && m != "changes") throw new Bad("Wait until it becomes the color, or changes from it");
                    st.Button = m == "changes" ? 1 : 0;
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                }
                case "waitimage":
                {
                    st.Kind = StepKind.WaitImage;
                    st.Text = r.Quoted();
                    string m = r.End ? "appears" : r.Word().ToLowerInvariant();
                    if (m == "appears") { st.Button = 0; st.Count = 0; }
                    else if (m == "appears+click") { st.Button = 0; st.Count = 1; }
                    else if (m == "disappears") { st.Button = 1; st.Count = 0; }
                    else throw new Bad("Write appears, appears+click or disappears");
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                }
                case "if":
                {
                    string rest = r.Rest;
                    int g = LastWord(rest, "goto");
                    if (g < 0)
                    {
                        // no "goto": an If block (its steps follow, until else / end)
                        int ms0;
                        st.Kind = StepKind.Block; st.Button = (int)BlockType.If;
                        st.Text = CondWithTime(rest, "\u0001", out ms0);
                        return st;
                    }
                    st.Kind = StepKind.If;
                    var cond = new Rd(rest.Substring(0, g));
                    var tail = new Rd(rest.Substring(g + 4));
                    if (cond.Is("image")) { st.Button = 0; st.Text = cond.Quoted(); Done(cond); }
                    else if (cond.PeekWord().ToLowerInvariant() == "no" ) { cond.Word(); cond.Expect("image"); st.Button = 1; st.Text = cond.Quoted(); Done(cond); }
                    else if (cond.Is("color")) { st.Button = 2; st.At = cond.Point(out st.X, out st.Y); st.Color = Color(cond.Word()); Done(cond); }
                    else if (cond.PeekWord().ToLowerInvariant() == "not") { cond.Word(); cond.Expect("color"); st.Button = 3; st.At = cond.Point(out st.X, out st.Y); st.Color = Color(cond.Word()); Done(cond); }
                    else { st.Button = 4; st.Text = rest.Substring(0, g).Trim(); }
                    ParseTarget(tail, st);
                    Done(tail);
                    return st;
                }
                case "counter":
                    st.Kind = StepKind.Counter;
                    st.Count = r.Int(1, 99999, "the count");
                    if (r.Is("stop")) { st.Button = 0; st.Target = 1; }
                    else if (r.Is("goto")) { st.Button = 1; ParseTarget(r, st); }
                    else throw new Bad("Write what happens at the count: stop, or goto 3");
                    Done(r);
                    break;
                case "findany":
                {
                    st.Kind = StepKind.FindAny;
                    if (r.Is("click")) st.Count = 1;
                    st.Ms = LimitOpt(r);
                    if (!r.Eat(':')) throw new Bad("Write the pictures after a colon: findany: \"Sell\" -> 4, \"Boss\" -> next");
                    var list = new List<Branch>();
                    while (!r.End)
                    {
                        var b = new Branch { Name = r.Quoted() };
                        if (!r.EatArrow()) throw new Bad("Write where \"" + b.Name + "\" goes: \"" + b.Name + "\" -> 4");
                        if (r.StartsQuote) b.Goto = r.Quoted();
                        else
                        {
                            string w = r.ListWord();
                            int t;
                            if (string.Equals(w, "next", StringComparison.OrdinalIgnoreCase)) b.Target = 0;
                            else if (int.TryParse(w, NumberStyles.Integer, Inv, out t) && t >= 0 && t <= 500) b.Target = t;
                            else throw new Bad("\"" + w + "\" isn't a step: write a number, next, or a note in quotes");
                        }
                        if (b.Name.Trim().Length > 0 && !list.Any(x => x.Name == b.Name)) list.Add(b);
                        if (!r.Eat(',')) break;
                    }
                    Done(r);
                    if (list.Count > 12) throw new Bad("Up to 12 pictures per step");
                    st.SetBranches(list);
                    break;
                }
                case "run":
                    st.Kind = StepKind.RunMacro;
                    r.Is("macro");
                    st.Count = r.Int(1, Settings.SlotCount, "which macro, 1 to " + Settings.SlotCount) - 1;
                    Done(r);
                    break;
                case "set": st.Kind = StepKind.SetVar; st.Text = r.Rest.Trim(); break;
                case "read":
                    st.Kind = StepKind.ReadNumber;
                    st.Text = r.StartsQuote ? r.Quoted() : r.Word();
                    r.Expect("from");
                    st.At = r.Point(out st.X, out st.Y);
                    if (st.At) { r.Expect("to"); if (!r.Point(out st.X2, out st.Y2)) throw new Bad("Pick both corners, or write ? for none"); }
                    if (r.Is("percent")) st.Button = 1;
                    Done(r);
                    break;
                case "screenshot":
                    st.Kind = StepKind.Screenshot;
                    if (r.Is("window")) st.Button = 1;
                    else r.Is("screen");
                    st.Text = r.End ? "" : r.Quoted();
                    Done(r);
                    break;
                case "window":
                {
                    st.Kind = StepKind.WaitWindow;
                    st.Text = r.Quoted();
                    string m = r.End ? "wait" : r.Word().ToLowerInvariant();
                    if (m == "wait") st.Button = 0;
                    else if (m == "wait+front") st.Button = 1;
                    else if (m == "front") st.Button = 2;
                    else throw new Bad("Write wait, wait+front or front");
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                }
                case "while": case "until": case "waituntil": case "whenever": case "elseif":
                {
                    string rest = r.Rest;
                    int ms;
                    if (cmd == "elseif") { st.Kind = StepKind.Branch; st.Button = (int)BranchType.ElseIf; st.Text = CondWithTime(rest, "\u0001", out ms); return st; }
                    st.Kind = StepKind.Block;
                    st.Button = (int)(cmd == "if" ? BlockType.If : cmd == "while" ? BlockType.While : cmd == "until" ? BlockType.Until : cmd == "waituntil" ? BlockType.WaitUntil : BlockType.Whenever);
                    st.Text = CondWithTime(rest, cmd == "whenever" ? "every" : cmd == "if" ? "\u0001" : "limit", out ms);
                    st.Ms = ms;
                    return st;
                }
                case "loop":
                {
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Loop;
                    if (r.End) { st.Count = 0; break; }
                    if (r.Is("forever")) { st.Count = 0; Done(r); break; }
                    string w = r.PeekWord();
                    int cnt;
                    if (int.TryParse(w, NumberStyles.Integer, Inv, out cnt)) { r.Word(); r.Is("times"); st.Count = Math.Max(0, Math.Min(1000000, cnt)); Done(r); break; }
                    string name = r.Word();
                    if (!Vars.IsName(name)) throw new Bad("Write  loop 5,  loop forever  or  loop i from 1 to 10");
                    r.Expect("from");
                    st.X = 2; st.Text = name;
                    st.Y = r.Int(-1000000, 1000000, "where it starts");
                    r.Expect("to");
                    st.X2 = r.Int(-1000000, 1000000, "where it ends");
                    Done(r);
                    break;
                }
                case "random": st.Kind = StepKind.Block; st.Button = (int)BlockType.Random; Done(r); break;
                case "group":
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Loop; st.Count = 1; st.Vk = Logic.GroupMark;
                    if (r.End) st.Text = "";
                    else if (r.StartsQuote) { st.Text = r.Quoted(); Done(r); }
                    else st.Text = r.Rest.Trim();
                    break;
                case "whenidle":
                {
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Idle;
                    int ms;
                    ParseLongTime(r.Word(), out ms);
                    st.Ms = Math.Max(500, ms);
                    Done(r);
                    break;
                }
                case "try": st.Kind = StepKind.Block; st.Button = (int)BlockType.Try; Done(r); break;
                case "choose":
                {
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Choose;
                    if (r.Is("picture") || r.Is("image"))
                    {
                        st.X = 1;
                        if (r.Is("click")) st.Vk = 1;
                        if (r.Is("limit")) { int ms; ParseLongTime(r.Word(), out ms); st.Ms = ms; }
                        Done(r);
                    }
                    else
                    {
                        r.Is("value");
                        st.X = 0; st.Text = r.Rest.Trim();
                        if (st.Text.Length == 0) throw new Bad("Choose by what? Like  choose value round");
                    }
                    break;
                }
                case "place": case "popup":
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Action; st.Vk = cmd == "place" ? Places.PlaceMark : Places.PopMark;
                    st.Text = Places.Clean(r.StartsQuote ? r.Quoted() : r.Word());
                    if (st.Text.Length == 0) throw new Bad("Name the place, like  place \"Shop\" when image \"Shop sign\"");
                    if (cmd == "place" && r.Is("never")) st.Count = 1;
                    else if (cmd == "place" && r.Is("every")) { int ms; ParseLongTime(r.Word(), out ms); st.Ms = ms; }
                    if (!r.End)
                    {
                        int none;
                        r.Expect("when");
                        st.Goto = CondWithTime(r.Rest, "\u0001", out none);
                    }
                    break;
                case "way":
                {
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Action; st.Vk = Places.WayMark;
                    string a = Places.Clean(r.StartsQuote ? r.Quoted() : r.Word());
                    r.Expect("to");
                    string b = Places.Clean(r.StartsQuote ? r.Quoted() : r.Word());
                    if (a.Length == 0 || b.Length == 0) throw new Bad("Write the two places, like  way \"Menu\" to \"Shop\"");
                    st.Text = Places.WayText(a, b);
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                }
                case "lost":
                    st.Kind = StepKind.Block; st.Button = (int)BlockType.Action; st.Vk = Places.LostMark; st.Text = "Lost";
                    if (r.Is("after")) { int ms; ParseLongTime(r.Word(), out ms); st.Ms = ms; }
                    Done(r);
                    break;
                case "goto":
                    st.Kind = StepKind.Call; st.X = Places.GoCall;
                    st.Text = Places.Clean(r.StartsQuote ? r.Quoted() : r.Word());
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                case "playplace": case "playmap":
                    st.Kind = StepKind.Call; st.X = cmd == "playmap" ? Places.MapCall : Places.HereCall;
                    st.Ms = LimitOpt(r);
                    Done(r);
                    break;
                case "action": case "call":
                {
                    st.Kind = cmd == "action" ? StepKind.Block : StepKind.Call;
                    if (cmd == "action") st.Button = (int)BlockType.Action;
                    st.Text = r.StartsQuote ? r.Quoted() : r.Word();
                    Done(r);
                    break;
                }
                case "option": st.Kind = StepKind.Branch; st.Button = (int)BranchType.Option; st.Count = r.End ? 50 : r.Int(0, 1000000, "the weight"); Done(r); break;
                case "case":
                    st.Kind = StepKind.Branch; st.Button = (int)BranchType.Case;
                    if (r.StartsQuote) { st.X = 1; st.Text = r.Quoted(); Done(r); }
                    else { st.X = 0; st.Text = r.Rest.Trim(); if (st.Text.Length == 0) throw new Bad("Write the value, like  case 3"); }
                    break;
                case "else": st.Kind = StepKind.Branch; st.Button = (int)BranchType.Else; Done(r); break;
                case "timedout": st.Kind = StepKind.Branch; st.Button = (int)BranchType.TimedOut; Done(r); break;
                case "iffails": st.Kind = StepKind.Branch; st.Button = (int)BranchType.IfFails; Done(r); break;
                case "end": st.Kind = StepKind.End; Done(r); break;
                case "break": case "next": case "stop": case "restart": case "return":
                    st.Kind = StepKind.Jump;
                    st.Button = (int)(cmd == "break" ? JumpType.Break : cmd == "next" ? JumpType.Next : cmd == "stop" ? JumpType.Stop : cmd == "restart" ? JumpType.Restart : JumpType.Return);
                    Done(r);
                    break;
                default:
                    throw new Bad("Don't know \"" + cmd + "\". Steps start with press, hold, down, up, type, wait, click, move, scroll, drag, repeat, waitcolor, waitimage, if, counter, findany, run, set, read or window");
            }
            return st;
        }

        /// <summary>Where the last " word " (on its own) is in s, or -1.</summary>
        static int LastWord(string s, string word)
        {
            for (int at = s.LastIndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = at == 0 ? -1 : s.LastIndexOf(word, at - 1, StringComparison.OrdinalIgnoreCase))
            {
                bool before = at == 0 || char.IsWhiteSpace(s[at - 1]);
                bool after = at + word.Length >= s.Length || char.IsWhiteSpace(s[at + word.Length]);
                if (before && after) return at;
            }
            return -1;
        }

        // ---------------- keys ----------------

        static Dictionary<string, int> keyNames;

        static int KeyByName(string name)
        {
            if (keyNames == null)
            {
                var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int vk = 1; vk < 256; vk++)
                {
                    // a key without a name shows as its number ("7"): only the digit keys own those names
                    string n = Settings.KeyName(vk);
                    if (!d.ContainsKey(n) && (!n.All(char.IsDigit) || (vk >= 0x30 && vk <= 0x39))) d[n] = vk;
                    string e = ((System.Windows.Forms.Keys)vk).ToString();   // also "OemMinus", "NumPad3", "Escape"...
                    if (!d.ContainsKey(e) && !e.All(char.IsDigit)) d[e] = vk;
                }
                foreach (var kv in Aliases) d[kv.Value] = kv.Key;
                d["Esc"] = 0x1B; d["Escape"] = 0x1B; d["Return"] = 0x0D; d["Del"] = 0x2E; d["PgUp"] = 0x21; d["PgDn"] = 0x22;
                keyNames = d;
            }
            int v;
            return keyNames.TryGetValue(name.Trim(), out v) ? v : -1;
        }

        /// <summary>"Ctrl + Shift + A", "ctrl+a", "Page Up", "?" (no key yet).</summary>
        static void ParseKey(string text, MacroStep st)
        {
            string t = text.Trim();
            if (t.Length == 0) throw new Bad("Which key? Like: press E  or  press Ctrl + C");
            st.Mods = 0;
            while (true)
            {
                bool found = false;
                foreach (var m in new[] { new { N = "ctrl", B = 1 }, new { N = "shift", B = 2 }, new { N = "alt", B = 4 }, new { N = "win", B = 8 } })
                {
                    if (!t.StartsWith(m.N, StringComparison.OrdinalIgnoreCase)) continue;
                    string after = t.Substring(m.N.Length).TrimStart();
                    if (!after.StartsWith("+", StringComparison.Ordinal) || after.Trim() == "+") continue;   // "Shift" alone is the key itself
                    st.Mods |= m.B;
                    t = after.Substring(1).TrimStart();
                    found = true;
                }
                if (!found) break;
            }
            if (t == "?") { st.Vk = 0; return; }
            int vk = KeyByName(t);
            int code;
            if (vk < 0 && t.StartsWith("vk", StringComparison.OrdinalIgnoreCase) && int.TryParse(t.Substring(2).Trim(), NumberStyles.Integer, Inv, out code) && code > 0 && code < 256) vk = code;
            if (vk < 0 && t.Length == 1 && char.IsLetterOrDigit(t[0])) vk = char.ToUpperInvariant(t[0]);
            if (vk < 0) throw new Bad("Don't know the key \"" + t + "\"");
            st.Vk = vk;
        }
    }
}
