using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AC
{
    /// <summary>
    /// Variables and simple math for macros. Names are letters, digits and _ (not case sensitive);
    /// a name that was never set is 0. Numbers use a dot for decimals.
    ///   Set step:  "gold = gold + 10", "hp -= 5", "count++", "x = random(1, 6) * 2"
    ///   If step:   "hp < 30", "gold >= 1000", "a = b", "x != 0"
    /// Functions: min(a, b), max(a, b), abs(a), round(a), floor(a), random(a, b) (a whole number from a to b).
    /// The run's round number is available as "round".
    /// </summary>
    static class Vars
    {
        public const int MaxNameLength = 24;

        public static bool IsName(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxNameLength || !(char.IsLetter(s[0]) || s[0] == '_')) return false;
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
            return true;
        }

        /// <summary>"gold = gold + 10" into name "gold" and how to get the new value. False with an error if it isn't one.</summary>
        public static bool TryParseSet(string text, out string name, out Func<Func<string, double>, double> value, out string error)
        {
            name = null; value = null; error = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) { error = "Write something like  gold = gold + 10"; return false; }
            string op = null;
            int at = -1;
            foreach (var o in new[] { "+=", "-=", "*=", "/=", "++", "--", "=" })
            {
                int i = text.IndexOf(o, StringComparison.Ordinal);
                if (i > 0 && (at < 0 || i < at)) { at = i; op = o; }
            }
            if (op == null) { error = "Missing \"=\": write  name = value"; return false; }
            name = text.Substring(0, at).Trim();
            if (!IsName(name)) { error = "\"" + name + "\" can't be a name: use letters, digits and _"; return false; }
            string rest = text.Substring(at + op.Length).Trim();
            if (op == "++" || op == "--")
            {
                if (rest.Length > 0) { error = "Nothing goes after " + op; return false; }
                string n = name;
                double d = op == "++" ? 1 : -1;
                value = get => get(n) + d;
                return true;
            }
            Node expr;
            if (!TryParseExpr(rest, out expr, out error)) return false;
            string nm = name;
            switch (op)
            {
                case "+=": value = get => get(nm) + expr(get); break;
                case "-=": value = get => get(nm) - expr(get); break;
                case "*=": value = get => get(nm) * expr(get); break;
                case "/=": value = get => { double b = expr(get); return b == 0 ? 0 : get(nm) / b; }; break;
                default: value = get => expr(get); break;
            }
            return true;
        }

        /// <summary>"hp &lt; 30" into a test. False with an error if it isn't one.</summary>
        public static bool TryParseCondition(string text, out Func<Func<string, double>, bool> test, out string error)
        {
            test = null; error = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) { error = "Write something like  hp < 30"; return false; }
            string[] ops = { "<=", ">=", "!=", "<>", "==", "<", ">", "=" };
            int at = -1; string op = null;
            for (int i = 0; i < text.Length && op == null; i++)
                foreach (var o in ops)
                    if (string.CompareOrdinal(text, i, o, 0, o.Length) == 0) { at = i; op = o; break; }
            if (op == null) { error = "Compare with < <= = != >= or >, like  hp < 30"; return false; }
            Node a, b;
            if (!TryParseExpr(text.Substring(0, at), out a, out error)) return false;
            if (!TryParseExpr(text.Substring(at + op.Length), out b, out error)) return false;
            switch (op)
            {
                case "<": test = g => a(g) < b(g); break;
                case "<=": test = g => a(g) <= b(g); break;
                case ">": test = g => a(g) > b(g); break;
                case ">=": test = g => a(g) >= b(g); break;
                case "!=": case "<>": test = g => Math.Abs(a(g) - b(g)) > 1e-9; break;
                default: test = g => Math.Abs(a(g) - b(g)) <= 1e-9; break;
            }
            return true;
        }

        /// <summary>"Gold: {gold}" with the value put in. Whole numbers show without decimals.</summary>
        public static string Fill(string text, Func<string, double> get)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text;
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                int end = text[i] == '{' ? text.IndexOf('}', i + 1) : -1;
                string n = end > i ? text.Substring(i + 1, end - i - 1).Trim() : null;
                if (n != null && IsName(n)) { sb.Append(Show(get(n))); i = end; }
                else sb.Append(text[i]);
            }
            return sb.ToString();
        }

        public static string Show(double v)
        {
            if (Math.Abs(v - Math.Round(v)) < 1e-9 && Math.Abs(v) < 1e15) return ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture);
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        // ---------------- expressions: + - * / ( ), numbers, names, functions ----------------

        delegate double Node(Func<string, double> get);

        [ThreadStatic] static Random rnd;

        static bool TryParseExpr(string s, out Node node, out string error)
        {
            var p = new Parser { S = s ?? "" };
            node = null; error = null;
            try
            {
                node = p.Sum();
                p.Skip();
                if (p.I < p.S.Length) throw new FormatException("Didn't understand \"" + p.S.Substring(p.I) + "\"");
                return true;
            }
            catch (FormatException ex) { error = ex.Message; return false; }
        }

        class Parser
        {
            public string S; public int I;

            public void Skip() { while (I < S.Length && char.IsWhiteSpace(S[I])) I++; }
            bool Eat(char c) { Skip(); if (I < S.Length && S[I] == c) { I++; return true; } return false; }

            public Node Sum()
            {
                Node a = Product();
                while (true)
                {
                    if (Eat('+')) { var l = a; var r = Product(); a = g => l(g) + r(g); }
                    else if (Eat('-')) { var l = a; var r = Product(); a = g => l(g) - r(g); }
                    else return a;
                }
            }

            Node Product()
            {
                Node a = Unary();
                while (true)
                {
                    if (Eat('*')) { var l = a; var r = Unary(); a = g => l(g) * r(g); }
                    else if (Eat('/')) { var l = a; var r = Unary(); a = g => { double d = r(g); return d == 0 ? 0 : l(g) / d; }; }
                    else if (Eat('%')) { var l = a; var r = Unary(); a = g => { double d = r(g); return d == 0 ? 0 : l(g) % d; }; }
                    else return a;
                }
            }

            Node Unary()
            {
                if (Eat('-')) { var x = Unary(); return g => -x(g); }
                if (Eat('+')) return Unary();
                return Atom();
            }

            Node Atom()
            {
                Skip();
                if (I >= S.Length) throw new FormatException("Something is missing at the end");
                if (Eat('('))
                {
                    var x = Sum();
                    if (!Eat(')')) throw new FormatException("A \")\" is missing");
                    return x;
                }
                char c = S[I];
                if (char.IsDigit(c) || c == '.')
                {
                    int st = I;
                    while (I < S.Length && (char.IsDigit(S[I]) || S[I] == '.')) I++;
                    double v;
                    if (!double.TryParse(S.Substring(st, I - st), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        throw new FormatException("\"" + S.Substring(st, I - st) + "\" isn't a number");
                    return g => v;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int st = I;
                    while (I < S.Length && (char.IsLetterOrDigit(S[I]) || S[I] == '_')) I++;
                    string name = S.Substring(st, I - st);
                    if (Eat('(')) return Call(name);
                    if (name.Length > MaxNameLength) throw new FormatException("\"" + name + "\" is too long for a name");
                    return g => g(name);
                }
                throw new FormatException("Didn't understand \"" + S.Substring(I) + "\"");
            }

            Node Call(string fn)
            {
                var args = new List<Node>();
                if (!Eat(')'))
                {
                    do args.Add(Sum()); while (Eat(','));
                    if (!Eat(')')) throw new FormatException("A \")\" is missing after " + fn + "(...");
                }
                Func<int, bool> need = n => { if (args.Count != n) throw new FormatException(fn + " needs " + n + (n == 1 ? " value" : " values")); return true; };
                switch (fn.ToLowerInvariant())
                {
                    case "min": need(2); return g => Math.Min(args[0](g), args[1](g));
                    case "max": need(2); return g => Math.Max(args[0](g), args[1](g));
                    case "abs": need(1); return g => Math.Abs(args[0](g));
                    case "round": need(1); return g => Math.Round(args[0](g), MidpointRounding.AwayFromZero);
                    case "floor": need(1); return g => Math.Floor(args[0](g));
                    case "random":
                        need(2);
                        return g =>
                        {
                            if (rnd == null) rnd = new Random();
                            int a = (int)Math.Round(args[0](g)), b = (int)Math.Round(args[1](g));
                            if (b < a) { int t = a; a = b; b = t; }
                            return rnd.Next(a, b + 1);
                        };
                }
                throw new FormatException("There's no " + fn + "(...). Try min, max, abs, round, floor or random");
            }
        }
    }
}
