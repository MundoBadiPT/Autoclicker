using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AC
{
    /// <summary>
    /// Ready-made pieces of a macro you can drop on a wire, and your own (saved as text files, one each, in
    /// %APPDATA%\Autoclicker\Blueprints). They're written in the same words as Edit as text (MacroScript).
    /// </summary>
    static class FlowBlueprints
    {
        public class Item { public string Name, Text; public bool Mine; }

        // "?" is a spot you still have to pick; a picture you don't have shows a problem badge until you pick yours
        static readonly string[][] Ready =
        {
            new[] { "Click a picture, retry 3 times", "loop 3\ntry\nwaitimage \"Button\" appears+click limit 5000ms\nbreak\niffails\nwait 1000ms\nend\nend" },
            new[] { "Farm loop that stops after 1 hour", "loop forever\nclick left at ?\nwait 300-600ms\nif minutes >= 60\nstop\nend\nend" },
            new[] { "Heal when health is low", "whenever hp < 30 every 500ms\npress H\nwait 1000ms\nend" },
            new[] { "Collect 20, then sell", "set items++\nif items >= 20\nclick left at ?\nwait 500ms\nset items = 0\nend" },
            new[] { "Stop after 50 rounds", "if round >= 50\nstop\nend" },
            new[] { "Every 10th round", "if every 10\nwait 1000ms\nend" },
            new[] { "Human-like pause", "random\noption 90\nwait 300-900ms\noption 10\nwait 2000-5000ms\nend" },
            new[] { "Pick 1 of 3 paths by chance", "random\noption 34\nwait 100ms\noption 33\nwait 100ms\noption 33\nwait 100ms\nend" },
            new[] { "Reconnect when kicked", "if image \"Reconnect\"\nwaitimage \"Reconnect\" appears+click limit 5000ms\nwait 15000ms\nrestart\nend" },
            new[] { "Open the game first", "window \"Roblox\" wait+front limit 30000ms\nwait 1000ms" },
            new[] { "Only while I'm away", "whenidle 60s\nclick left at ?\nwait 1000ms\nend" },
            new[] { "Hold a key and click fast", "down W\nloop 20\nclick left\nwait 50ms\nend\nup W" },
        };

        public static List<Item> BuiltIn { get { return Ready.Select(r => new Item { Name = r[0], Text = r[1] }).ToList(); } }

        public static string Folder { get { return Path.Combine(Settings.Folder, "Blueprints"); } }

        public static List<Item> Own()
        {
            var list = new List<Item>();
            try
            {
                if (!Directory.Exists(Folder)) return list;
                foreach (var f in Directory.GetFiles(Folder, "*.txt").OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(60))
                    if (new FileInfo(f).Length < 200000) list.Add(new Item { Name = Path.GetFileNameWithoutExtension(f), Text = File.ReadAllText(f, Encoding.UTF8), Mine = true });
            }
            catch (Exception ex) { Log.Error(ex, "reading blueprints"); }
            return list;
        }

        /// <summary>A file name for a blueprint's name (letters Windows doesn't allow become _).</summary>
        static string PathOf(string name)
        {
            string s = new string((name ?? "").Trim().Select(ch => Path.GetInvalidFileNameChars().Contains(ch) || "\\/:*?\"<>|".IndexOf(ch) >= 0 ? '_' : ch).ToArray()).Trim(' ', '.');
            if (s.Length > 40) s = s.Substring(0, 40).Trim(' ', '.');
            return s.Length == 0 ? null : Path.Combine(Folder, s + ".txt");
        }

        public static bool Has(string name) { var p = PathOf(name); return p != null && File.Exists(p); }

        public static bool Save(string name, IList<MacroStep> steps, out string error)
        {
            error = null;
            string text = MacroScript.ToText(steps), path = PathOf(name);
            List<MacroStep> back; int line;
            if (path == null) { error = "it needs a name"; return false; }
            if (!MacroScript.TryParse(text, out back, out line, out error)) return false;   // like a jump to a step that isn't in it
            try { Directory.CreateDirectory(Folder); File.WriteAllText(path, text, Encoding.UTF8); return true; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static void Delete(string name)
        {
            var p = PathOf(name);
            try { if (p != null && File.Exists(p)) File.Delete(p); } catch (Exception ex) { Log.Error(ex, "deleting a blueprint"); }
        }
    }

    /// <summary>
    /// Typing steps in the Circuit tab: the words of Edit as text, several split by ";", with a few shortcuts
    /// ("500ms" waits, "E" or "ctrl+c" presses, "click 400 300" clicks there) and Ends added for you.
    /// </summary>
    static class FlowTyping
    {
        public static readonly KeyValuePair<string, string>[] Commands = new[]
        {
            "press E|press a key", "hold W 1500ms|hold a key", "type \"hello\"|write text", "click left|click where the mouse is", "click left at 400,300|click a spot",
            "move 400,300|move the mouse", "scroll down 3|turn the wheel", "drag left 10,20 -> 300,400|drag", "wait 500ms|pause", "wait 500-900ms|random pause",
            "waitimage \"Sell\" appears+click limit 5000ms|wait for a picture", "waitcolor 400,300 #FF8800 becomes|wait for a color", "window \"Roblox\" wait+front limit 10000ms|bring a window up",
            "loop 5|repeat steps", "loop forever|repeat for good", "if hp < 30|only when true", "if image \"Boss\"|when a picture shows", "while hp > 30|repeat while true", "until gold >= 1000|repeat until true",
            "waituntil front \"Roblox\" limit 30s|pause until true", "whenever hp < 30 every 250ms|watch for it", "random; option 60; option 40|by chance", "try; iffails|catch a failure",
            "set gold = gold + 10|do math", "set count++|count up", "action Heal|a reusable piece", "call Heal|run an action", "run macro 2|play another macro",
            "break|leave the loop", "next|skip to the next lap", "stop|end the macro", "restart|back to the top", "screenshot|save the screen",
        }.Select(x => new KeyValuePair<string, string>(x.Substring(0, x.LastIndexOf('|')), x.Substring(x.LastIndexOf('|') + 1))).ToArray();

        /// <summary>The commands that fit what's typed so far (the last one, after a ";").</summary>
        public static List<KeyValuePair<string, string>> Fits(string text, int max)
        {
            string last = Split(text ?? "").LastOrDefault() ?? "";
            string t = last.TrimStart().ToLowerInvariant();
            if (t.Length == 0) return Commands.Where((c, i) => i == 0 || i == 3 || i == 8 || i == 13 || i == 15 || i == 23).Take(max).ToList();
            var a = Commands.Where(c => c.Key.ToLowerInvariant().StartsWith(t, StringComparison.Ordinal)).ToList();
            if (t.IndexOf(' ') < 0) a.AddRange(Commands.Where(c => !a.Contains(c) && (c.Key.ToLowerInvariant().Contains(t) || c.Value.Contains(t))));
            return a.Take(max).ToList();
        }

        /// <summary>Puts a picked command in place of the last one typed.</summary>
        public static string Complete(string text, string command)
        {
            var parts = Split(text ?? "");
            if (parts.Count == 0) return command;
            parts[parts.Count - 1] = command;
            return string.Join("; ", parts.Select(p => p.Trim()));
        }

        /// <summary>Splits at ";" and new lines, but not inside quotes.</summary>
        static List<string> Split(string text)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\\' && q && i + 1 < text.Length) { sb.Append(ch).Append(text[++i]); continue; }
                if (ch == '"') q = !q;
                if ((ch == ';' && !q) || ch == '\n') { list.Add(sb.ToString()); sb.Clear(); continue; }
                sb.Append(ch);
            }
            list.Add(sb.ToString());
            return list;
        }

        static string Friendly(string s)
        {
            s = s.Trim();
            if (s.Length == 0) return s;
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^\d+([.]\d+)?(-\d+([.]\d+)?)?\s*(ms|s)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success) return s.Length == 1 ? "press " + s : "wait " + s.Replace(" ", "");   // "5" is the key, "50" is a pause
            m = System.Text.RegularExpressions.Regex.Match(s, @"^(click|move)\s+(left\s+|right\s+|middle\s+)?(at\s+)?(-?\d+)\s*[, ]\s*(-?\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string at = m.Groups[4].Value + "," + m.Groups[5].Value, b = m.Groups[2].Value.Trim();
                return m.Groups[1].Value.ToLowerInvariant() == "move" ? "move " + at : "click " + (b.Length > 0 ? b : "left") + " at " + at;
            }
            // just a key, or a combo: E, F5, ctrl+c
            string first = s.Split(' ')[0].ToLowerInvariant();
            string key = s.Contains("+") ? s.Substring(s.LastIndexOf('+') + 1).Trim() : s;
            if (key.Length > 0 && MacroScript.KeyCode(key) > 0 && !(s == key && Words.Contains(first))) return "press " + s;
            return s;
        }

        static readonly HashSet<string> Words = new HashSet<string>(new[] { "press", "hold", "down", "up", "type", "wait", "click", "move", "scroll", "drag", "repeat", "loop", "if", "else", "end", "while", "until",
            "random", "option", "choose", "case", "try", "iffails", "group", "action", "call", "return", "whenever", "whenidle", "break", "next", "stop", "restart", "set", "read", "run", "window", "screenshot", "counter", "findany", "place", "way", "lost", "goto", "playplace", "playmap", "popup" });

        /// <summary>Reads what's typed. Blocks left open get their End.</summary>
        public static bool TryRead(string text, out List<MacroStep> steps, out string error)
        {
            var lines = Split(text ?? "").Select(Friendly).Where(l => l.Length > 0).ToList();
            steps = new List<MacroStep>(); error = null;
            if (lines.Count == 0) { error = "Type a step"; return false; }
            int line;
            for (int guard = 0; guard < 12; guard++)
            {
                if (MacroScript.TryParse(string.Join("\n", lines), out steps, out line, out error)) return true;
                if (error == null || error.IndexOf("has no End", StringComparison.OrdinalIgnoreCase) < 0) return false;
                lines.Add("end");
            }
            return false;
        }
    }
}
