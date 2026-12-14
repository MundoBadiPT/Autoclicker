using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AC
{
    /// <summary>
    /// An AI Pilot run: look at the game window, let the AI pick a few actions, do them as macro steps, look again,
    /// until it says it's done, gives up, or a limit stops it. Runs on the click engine's thread (see ClickEngine.Ai.cs).
    /// Every action is kept as a real macro step, so a finished run can be saved as a normal macro.
    /// </summary>
    class AiRun
    {
        // ---- set before the run
        public string Goal = "";
        public string RescuePicture;          // a rescue run: the picture to bring back on screen
        public Bitmap RescueImage;            // ...and how it looks (sent to the AI)
        public IntPtr Hwnd;                   // the game window
        public int MaxActions = 60, MaxMs = 180000;
        public double MaxCost = 0.5;
        public bool AskEach, UseMouse = true, AllowType, KeepLogs = true, IsLocal;
        public HashSet<int> Allowed = new HashSet<int>();
        public HashSet<int> Blocked = new HashSet<int>();   // the app's own hotkeys
        public AiConfig Cfg;

        // ---- set by the engine
        public Func<bool> Alive = () => true;
        public Action Gate = () => { };
        public Action<MacroStep> Do = st => { };

        // ---- live state, read by the AI window (lock Sync)
        public readonly object Sync = new object();
        public Bitmap View;                   // the last thing the AI saw
        public Point Marker = new Point(-1, -1);   // where it clicked or aimed, in View's pixels
        public string Say = "";               // the AI's last words
        public readonly List<string> Lines = new List<string>();
        public int Actions, Rounds;
        public double Cost;
        public int StartTick = Environment.TickCount;
        public volatile bool Finished;
        public bool Success;
        public string EndText = "";
        public string Pending;                // "Ask before each action": what it wants to do next (null = nothing waiting)
        volatile int answer;                  // 1 allow, 2 skip, 3 stop
        public readonly List<MacroStep> Recorded = new List<MacroStep>();
        public readonly List<string> NewPictures = new List<string>();
        public string LogFolder;

        /// <summary>The run the engine is doing right now (a Pilot run or a rescue), for the AI window.</summary>
        public static volatile AiRun Active;

        public void Answer(int a) { answer = a; }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        void Line(string s)
        {
            lock (Sync) { Lines.Add(s); if (Lines.Count > 200) Lines.RemoveAt(0); }
            WriteLog(s);
        }

        void End(bool ok, string text)
        {
            Success = ok;
            EndText = text;
            Line((ok ? "Done: " : "Ended: ") + text);
        }

        public void Run()
        {
            StartTick = Environment.TickCount;
            try { Loop(); }
            catch (Exception ex) { Log.Error(ex, "AI run"); End(false, "something went wrong: " + ex.Message); }
            finally { Finished = true; }
        }

        void Loop()
        {
            OpenLog();
            if (Hwnd == IntPtr.Zero) { End(false, "the game window isn't open"); return; }
            var client = AiClient.For(Cfg);
            var chat = new AiChat
            {
                System = SystemText(),
                Effort = "low",
                MaxTokens = 8000,
                Tools = Tools(UseMouse, AllowType)
            };
            AiShot shot = AiShot.Take(Hwnd);
            if (shot == null) { End(false, "can't see the game window (is it minimized?)"); return; }
            ShowShot(shot, -1, -1);
            var first = new List<object>();
            if (RescuePicture != null)
            {
                first.Add(AiChat.Text("A macro is waiting for this picture (\"" + RescuePicture + "\") to show on screen, but it isn't there:"));
                if (RescueImage != null) first.Add(AiChat.Image(AiShot.Jpeg(RescueImage)));
                first.Add(AiChat.Text("Goal: get the game back to where that picture is visible, then call done. If it is already visible, call done now."));
            }
            else first.Add(AiChat.Text("Goal: " + Goal));
            first.Add(AiChat.Text(Status(shot)));
            first.Add(AiChat.Image(shot.Jpeg64));
            chat.User(first);

            int noTools = 0, same = 0;
            while (true)
            {
                if (!Alive()) { End(false, "stopped"); break; }
                int ms = Environment.TickCount - StartTick;
                if (ms > MaxMs) { End(false, "the time limit (" + Fmt(MaxMs) + ") passed"); break; }
                if (!IsLocal && Cost >= MaxCost) { End(false, "the cost limit for a run ($" + MaxCost.ToString("0.00", Inv) + ") was reached"); break; }
                if (!IsLocal && Cfg.MonthLeft <= 0) { End(false, "this month's AI spend limit is used up"); break; }

                Rounds++;
                var reply = client.Send(chat, Alive);
                if (reply.Error != null) { End(false, reply.Error == "stopped" ? "stopped" : reply.Error); break; }
                lock (Sync) Cost += reply.Cost;
                if (!IsLocal) Cfg.AddCost(reply.Cost);
                chat.Assistant(reply.Assistant ?? new List<object>());
                if (reply.Text.Length > 0) { lock (Sync) Say = reply.Text; Line("AI: " + reply.Text); }

                if (reply.Calls.Count == 0)
                {
                    if (++noTools >= 2) { End(false, "the AI stopped without finishing"); break; }
                    chat.User(AiChat.Text("Keep going with the tools. Call done when the goal is reached, or give_up if it can't be."));
                    continue;
                }
                noTools = 0;

                var results = new List<object>();
                bool stop = false, moved = false;
                int before = Actions;
                foreach (var call in reply.Calls)
                {
                    if (stop) { results.Add(AiChat.Result(call.Id, "skipped: the run ended")); continue; }
                    string res;
                    bool err;
                    stop = Handle(call, shot, out res, out err, ref moved);
                    results.Add(AiChat.Result(call.Id, res, err));
                    if (!Alive() && !stop) { End(false, "stopped"); stop = true; }
                }
                if (stop) break;
                if (Actions > before) Recorded.Add(new MacroStep { Kind = StepKind.Wait, Ms = 300 });   // a short breath between turns

                var next = AiShot.Take(Hwnd);
                if (next == null) { End(false, "can't see the game window any more"); break; }
                same = moved && AiShot.Diff(shot, next) < 1.2 ? same + 1 : 0;
                shot.Dispose();
                shot = next;
                ShowShot(shot, -1, -1);
                SaveShot(shot);
                if (same >= 3) { End(false, "stuck: the screen didn't change after 3 tries"); break; }
                results.Add(AiChat.Text(Status(shot)));
                results.Add(AiChat.Image(shot.Jpeg64));
                chat.User(results);
            }
            if (shot != null) shot.Dispose();
        }

        string Status(AiShot shot)
        {
            int left = Math.Max(0, MaxMs - (Environment.TickCount - StartTick)) / 1000;
            return "Screenshot of the game window, " + shot.Small.Width + " x " + shot.Small.Height + " pixels. Actions left: " + Math.Max(0, MaxActions - Actions)
                 + ". Time left: " + left + " s." + (IsLocal ? "" : " Cost so far: $" + Cost.ToString("0.000", Inv) + " of $" + MaxCost.ToString("0.00", Inv) + ".");
        }

        static string Fmt(int ms) { var t = TimeSpan.FromMilliseconds(ms); return (int)t.TotalMinutes + ":" + t.Seconds.ToString("00"); }

        /// <summary>Does one tool call. True when the run ends (done, give up, a limit, stop).</summary>
        bool Handle(AiCall call, AiShot shot, out string res, out bool err, ref bool moved)
        {
            err = false;
            switch (call.Name)
            {
                case "done":
                    res = "ok";
                    End(true, call.Str("summary").Length > 0 ? call.Str("summary") : "the AI says the goal is reached");
                    return true;
                case "give_up":
                    res = "ok";
                    End(false, "the AI gave up: " + call.Str("reason"));
                    return true;
                case "checkpoint":
                {
                    string name = call.Str("name");
                    using (var bmp = shot.Cut(call.Int("x", 0), call.Int("y", 0), call.Int("width", 0), call.Int("height", 0)))
                    {
                        if (bmp == null) { err = true; res = "that box is too small or off the screenshot"; return false; }
                        string saved = AiPictures.Save(bmp, name);
                        lock (Sync) NewPictures.Add(saved);
                        Recorded.Add(new MacroStep { Kind = StepKind.WaitImage, Text = saved, Button = 0, Count = 0, Ms = 8000, Note = "Checkpoint" });
                        Line("Checkpoint picture \"" + saved + "\"");
                        res = "saved as picture \"" + saved + "\"";
                    }
                    return false;
                }
            }
            string why;
            var steps = Steps(call, shot, out why);
            if (steps == null) { err = true; res = why; Line("Not allowed: " + why); return false; }
            if (Actions + 1 > MaxActions) { res = "no actions left"; End(false, "the action limit (" + MaxActions + ") was reached"); return true; }
            string what = Describe(call);
            if (AskEach)
            {
                lock (Sync) Pending = what;
                answer = 0;
                while (answer == 0 && Alive()) Thread.Sleep(30);
                lock (Sync) Pending = null;
                if (!Alive() || answer == 3) { res = "stopped by the user"; End(false, "stopped"); return true; }
                if (answer == 2) { res = "the user skipped this action"; Line("Skipped: " + what); return false; }
            }
            Gate();
            if (!Alive()) { res = "stopped"; End(false, "stopped"); return true; }
            foreach (var st in steps)
            {
                Do(st);
                if (!Alive()) break;
            }
            Recorded.AddRange(steps.Select(s => s.Clone()));
            Actions++;
            if (call.Name != "wait") moved = true;
            Line(Actions + ". " + what);
            res = "done";
            return false;
        }

        string Describe(AiCall c)
        {
            switch (c.Name)
            {
                case "press": return "press " + c.Str("key") + (c.Int("times", 1) > 1 ? " x" + c.Int("times", 1) : "");
                case "hold": return "hold " + c.Str("key") + " " + c.Int("ms", 500) + " ms";
                case "click": return (c.Str("button") == "right" ? "right " : "") + (c.Bool("double") ? "double click" : "click") + " at " + c.Int("x", 0) + ", " + c.Int("y", 0);
                case "move_mouse": return "move the mouse to " + c.Int("x", 0) + ", " + c.Int("y", 0);
                case "drag": return (c.Str("button") == "right" ? "right " : "") + "drag " + c.Int("x1", 0) + "," + c.Int("y1", 0) + " to " + c.Int("x2", 0) + "," + c.Int("y2", 0);
                case "scroll": return "scroll " + c.Str("direction") + " " + c.Int("ticks", 1);
                case "wait": return "wait " + c.Int("ms", 500) + " ms";
                case "type_text": return "type \"" + c.Str("text") + "\"";
            }
            return c.Name;
        }

        /// <summary>The macro steps for an action, or null (and why) if it isn't allowed.</summary>
        List<MacroStep> Steps(AiCall c, AiShot shot, out string why)
        {
            why = null;
            var list = new List<MacroStep>();
            Func<string, int> keyOf = name =>
            {
                int vk = MacroScript.KeyByName(name ?? "");
                if (vk < 0 && name != null && name.Trim().Length == 1 && char.IsLetterOrDigit(name.Trim()[0])) vk = char.ToUpperInvariant(name.Trim()[0]);
                return vk;
            };
            switch (c.Name)
            {
                case "press":
                case "hold":
                {
                    int vk = keyOf(c.Str("key"));
                    if (vk <= 0) { why = "unknown key \"" + c.Str("key") + "\""; return null; }
                    if (!Allowed.Contains(vk) || Blocked.Contains(vk) || AiModels.NeverKeys.Contains(vk)) { why = "the key \"" + c.Str("key") + "\" isn't allowed. Allowed keys: " + string.Join(" ", Allowed.Select(Settings.KeyName)); return null; }
                    if (c.Name == "hold")
                    {
                        list.Add(new MacroStep { Kind = StepKind.Hold, Vk = vk, Ms = Math.Max(30, Math.Min(5000, c.Int("ms", 500))) });
                        return list;
                    }
                    int times = Math.Max(1, Math.Min(10, c.Int("times", 1)));
                    for (int i = 0; i < times; i++)
                    {
                        if (i > 0) list.Add(new MacroStep { Kind = StepKind.Wait, Ms = 80 });
                        list.Add(new MacroStep { Kind = StepKind.Press, Vk = vk });
                    }
                    return list;
                }
                case "click":
                case "move_mouse":
                case "drag":
                case "scroll":
                    if (!UseMouse) { why = "the mouse is turned off for the AI"; return null; }
                    break;
                case "type_text":
                    if (!AllowType) { why = "typing text is turned off for the AI"; return null; }
                    string t = c.Str("text");
                    if (t.Length == 0 || t.Length > 200) { why = "text must be 1 to 200 characters"; return null; }
                    list.Add(new MacroStep { Kind = StepKind.Type, Text = t.Replace("{", "(").Replace("}", ")") });
                    return list;
                case "wait":
                    list.Add(new MacroStep { Kind = StepKind.Wait, Ms = Math.Max(50, Math.Min(10000, c.Int("ms", 500))) });
                    return list;
                default:
                    why = "unknown action \"" + c.Name + "\"";
                    return null;
            }
            int button = c.Str("button") == "right" ? 1 : c.Str("button") == "middle" ? 2 : 0;
            switch (c.Name)
            {
                case "click":
                {
                    var p = shot.ToScreen(c.Int("x", 0), c.Int("y", 0));
                    Mark(c.Int("x", 0), c.Int("y", 0));
                    list.Add(new MacroStep { Kind = StepKind.Click, At = true, X = p.X, Y = p.Y, Button = button });
                    if (c.Bool("double")) { list.Add(new MacroStep { Kind = StepKind.Wait, Ms = 60 }); list.Add(new MacroStep { Kind = StepKind.Click, At = true, X = p.X, Y = p.Y, Button = button }); }
                    return list;
                }
                case "move_mouse":
                {
                    var p = shot.ToScreen(c.Int("x", 0), c.Int("y", 0));
                    Mark(c.Int("x", 0), c.Int("y", 0));
                    list.Add(new MacroStep { Kind = StepKind.Move, At = true, X = p.X, Y = p.Y });
                    return list;
                }
                case "drag":
                {
                    var a = shot.ToScreen(c.Int("x1", 0), c.Int("y1", 0));
                    var b = shot.ToScreen(c.Int("x2", 0), c.Int("y2", 0));
                    Mark(c.Int("x2", 0), c.Int("y2", 0));
                    list.Add(new MacroStep { Kind = StepKind.Drag, At = true, X = a.X, Y = a.Y, X2 = b.X, Y2 = b.Y, Button = button, Ms = Math.Max(100, Math.Min(3000, c.Int("ms", 400))) });
                    return list;
                }
                default:   // scroll
                    list.Add(new MacroStep { Kind = StepKind.Scroll, Button = c.Str("direction") == "up" ? 1 : 0, Count = Math.Max(1, Math.Min(10, c.Int("ticks", 1))) });
                    return list;
            }
        }

        void Mark(int x, int y) { lock (Sync) Marker = new Point(x, y); }

        void ShowShot(AiShot s, int mx, int my)
        {
            var copy = (Bitmap)s.Small.Clone();
            lock (Sync)
            {
                if (View != null) View.Dispose();
                View = copy;
                Marker = new Point(mx, my);
            }
        }

        // ---------------- what the AI is told ----------------

        string SystemText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("You control a player's game on Windows (usually Roblox) through a few actions. You see one screenshot of the game window after every turn.");
            sb.AppendLine("Work in short turns: do 1 to 4 actions, then look at the new screenshot before deciding more. Short moves are safer than long ones.");
            sb.AppendLine("Coordinates are pixels in the latest screenshot, with 0,0 at its top-left corner.");
            sb.AppendLine("Movement in most Roblox games: W forward, S back, A and D sideways, Space jumps. Turn the camera with the Left and Right arrow keys, or by dragging with the right mouse button. Many games open a map with M, and have menus or teleport buttons on screen. Prefer a menu, map or teleport button over a long walk when one is visible.");
            sb.AppendLine("Use hold (with ms) to walk: hold W for 800 to 2000 ms at a time, then look again.");
            sb.AppendLine("Allowed keys: " + string.Join(" ", Allowed.Select(Settings.KeyName)) + ". Other keys are refused." + (UseMouse ? "" : " The mouse is turned off.") + (AllowType ? "" : " Typing text is turned off; never open the chat."));
            sb.AppendLine("When a distinctive thing that doesn't move is visible and shows you are on the right path (a sign, a door, a button, a map marker), call checkpoint with a tight box around it (about 24 to 160 pixels each way). Don't pick players, effects or anything that moves. Use 1 to 4 checkpoints in a run.");
            sb.AppendLine("Call done (with a one-line summary) as soon as the screenshot shows the goal is reached. Call give_up (with the reason) if the goal looks impossible, or you are lost after several tries.");
            sb.AppendLine("Write at most one short sentence before your actions saying what you see and what you'll do. Never chat with other players, never buy anything with real money (Robux), and never change account or game settings.");
            return sb.ToString();
        }

        static Dictionary<string, object> Prop(string type, string desc)
        {
            return new Dictionary<string, object> { { "type", type }, { "description", desc } };
        }

        static Dictionary<string, object> Schema(Dictionary<string, object> props, params string[] required)
        {
            return new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", props },
                { "required", required.Cast<object>().ToList() },
                { "additionalProperties", false }
            };
        }

        static List<AiTool> Tools(bool mouse, bool type)
        {
            var key = Prop("string", "Key name, like W, Space, E, Left, Shift");
            var list = new List<AiTool>
            {
                new AiTool { Name = "press", Description = "Press a key and let go (tap it). times = how many taps (1 to 10).",
                    Schema = Schema(new Dictionary<string, object> { { "key", key }, { "times", Prop("integer", "1 to 10") } }, "key", "times") },
                new AiTool { Name = "hold", Description = "Hold a key down for ms milliseconds (30 to 5000). Use it to walk.",
                    Schema = Schema(new Dictionary<string, object> { { "key", key }, { "ms", Prop("integer", "30 to 5000") } }, "key", "ms") },
                new AiTool { Name = "wait", Description = "Wait ms milliseconds (50 to 10000), for example while something loads.",
                    Schema = Schema(new Dictionary<string, object> { { "ms", Prop("integer", "50 to 10000") } }, "ms") },
                new AiTool { Name = "checkpoint", Description = "Save a small picture of a landmark that's visible now, so replays can check they are on track. Box in screenshot pixels.",
                    Schema = Schema(new Dictionary<string, object>
                    {
                        { "name", Prop("string", "Short name, like Shop door") }, { "x", Prop("integer", "left") }, { "y", Prop("integer", "top") },
                        { "width", Prop("integer", "24 to 160") }, { "height", Prop("integer", "24 to 160") }
                    }, "name", "x", "y", "width", "height") },
                new AiTool { Name = "done", Description = "The goal is reached (the screenshot shows it).",
                    Schema = Schema(new Dictionary<string, object> { { "summary", Prop("string", "One line: what was done") } }, "summary") },
                new AiTool { Name = "give_up", Description = "Stop: the goal can't be reached.",
                    Schema = Schema(new Dictionary<string, object> { { "reason", Prop("string", "One line: why") } }, "reason") },
            };
            if (mouse)
            {
                var btn = new Dictionary<string, object> { { "type", "string" }, { "enum", new List<object> { "left", "right" } } };
                list.Add(new AiTool { Name = "click", Description = "Click at a spot in the screenshot.",
                    Schema = Schema(new Dictionary<string, object> { { "x", Prop("integer", "x") }, { "y", Prop("integer", "y") }, { "button", btn }, { "double", Prop("boolean", "double click") } }, "x", "y", "button", "double") });
                list.Add(new AiTool { Name = "move_mouse", Description = "Move the mouse to a spot (to hover).",
                    Schema = Schema(new Dictionary<string, object> { { "x", Prop("integer", "x") }, { "y", Prop("integer", "y") } }, "x", "y") });
                list.Add(new AiTool { Name = "drag", Description = "Press a mouse button at x1,y1, move to x2,y2 over ms, let go. A right-button drag turns the camera in Roblox.",
                    Schema = Schema(new Dictionary<string, object>
                    {
                        { "x1", Prop("integer", "start x") }, { "y1", Prop("integer", "start y") }, { "x2", Prop("integer", "end x") }, { "y2", Prop("integer", "end y") },
                        { "button", btn }, { "ms", Prop("integer", "100 to 3000") }
                    }, "x1", "y1", "x2", "y2", "button", "ms") });
                list.Add(new AiTool { Name = "scroll", Description = "Scroll the mouse wheel (zooms the camera in many games).",
                    Schema = Schema(new Dictionary<string, object>
                    {
                        { "direction", new Dictionary<string, object> { { "type", "string" }, { "enum", new List<object> { "up", "down" } } } },
                        { "ticks", Prop("integer", "1 to 10") }
                    }, "direction", "ticks") });
            }
            if (type)
                list.Add(new AiTool { Name = "type_text", Description = "Type text into a text box that is already focused (1 to 200 characters).",
                    Schema = Schema(new Dictionary<string, object> { { "text", Prop("string", "the text") } }, "text") });
            return list;
        }

        // ---------------- the run's log (screenshots and lines, on this PC only) ----------------

        void OpenLog()
        {
            if (!KeepLogs) return;
            try
            {
                string name = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", Inv) + " " + Settings.CleanName(RescuePicture != null ? "rescue " + RescuePicture : Goal);
                if (name.Length > 80) name = name.Substring(0, 80).Trim();
                LogFolder = Path.Combine(AiConfig.LogDir, name);
                Directory.CreateDirectory(LogFolder);
                WriteLog((RescuePicture != null ? "Rescue for picture: " + RescuePicture : "Goal: " + Goal) + "\r\nModel: " + (IsLocal ? "local" : Cfg.ModelInfo.Name));
                PruneLogs();
            }
            catch { LogFolder = null; }
        }

        void WriteLog(string s)
        {
            if (LogFolder == null) return;
            try { File.AppendAllText(Path.Combine(LogFolder, "log.txt"), DateTime.Now.ToString("HH:mm:ss", Inv) + "  " + s + "\r\n", Encoding.UTF8); } catch { }
        }

        void SaveShot(AiShot s)
        {
            if (LogFolder == null) return;
            try { File.WriteAllBytes(Path.Combine(LogFolder, "look " + Rounds.ToString("000") + ".jpg"), Convert.FromBase64String(s.Jpeg64)); } catch { }
        }

        /// <summary>Keeps the 30 newest run logs.</summary>
        static void PruneLogs()
        {
            try
            {
                var dirs = new DirectoryInfo(AiConfig.LogDir).GetDirectories().OrderByDescending(d => d.CreationTimeUtc).Skip(30);
                foreach (var d in dirs) d.Delete(true);
            }
            catch { }
        }
    }

    /// <summary>
    /// Build and Fix: one AI call that writes a whole macro as text (the Text view's format), plus pictures it wants cut
    /// from the screenshot. Nothing runs: the steps are shown first.
    /// </summary>
    class AiBuild
    {
        public string Explain = "", Script = "", Error;
        public double Cost;
        public List<MacroStep> Steps;
        public string ParseError;
        public int ParseLine;
        public List<string> Pictures = new List<string>();
        public AiChat Chat;          // kept for "Try again" (the AI sees what went wrong)
        public AiShot Shot;

        static Dictionary<string, object> AnswerSchema()
        {
            Func<string, Dictionary<string, object>> p = t => new Dictionary<string, object> { { "type", t } };
            var pic = new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", new Dictionary<string, object> { { "name", p("string") }, { "x", p("integer") }, { "y", p("integer") }, { "width", p("integer") }, { "height", p("integer") } } },
                { "required", new List<object> { "name", "x", "y", "width", "height" } },
                { "additionalProperties", false }
            };
            return new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", new Dictionary<string, object>
                    {
                        { "explain", p("string") },
                        { "script", p("string") },
                        { "pictures", new Dictionary<string, object> { { "type", "array" }, { "items", pic } } }
                    } },
                { "required", new List<object> { "explain", "script", "pictures" } },
                { "additionalProperties", false }
            };
        }

        static string SystemText(AiConfig cfg, IEnumerable<string> pictureNames, string windowName, bool fix)
        {
            var sb = new StringBuilder();
            sb.AppendLine(fix
                ? "You fix macros for Autoclicker, a Windows autoclicker and macro tool mostly used with Roblox. You get a macro that doesn't work as wanted and what went wrong. Return the whole fixed macro."
                : "You write macros for Autoclicker, a Windows autoclicker and macro tool mostly used with Roblox. The user describes what the macro should do; you write it.");
            sb.AppendLine("Answer as JSON: explain (2 or 3 short plain sentences for the user: what the macro does" + (fix ? " and what you changed and why" : "") + "), script (the macro, one step per line, using only the commands below), pictures (pictures to cut from the screenshot, or an empty list).");
            sb.AppendLine("Macro commands:");
            sb.AppendLine(MacroScript.Help);
            sb.AppendLine("Rules:");
            sb.AppendLine("- Start with: window \"" + windowName + "\" wait+front limit 10000ms");
            sb.AppendLine("- Coordinates (click at, move, drag, waitcolor, if color, read) are pixels in the screenshot you get; the app turns them into screen spots. Without a screenshot, avoid coordinates and prefer keys and pictures.");
            sb.AppendLine("- Prefer waitimage and if image over fixed waits for anything that loads. A picture name must be one of the user's pictures or one you add in pictures.");
            sb.AppendLine("- pictures: a tight box (x, y, width, height in screenshot pixels, about 20 to 200 each way) around a distinctive thing that doesn't change (a button label, an icon, a sign). Names are short, like \"Sell button\".");
            sb.AppendLine("- Keys the user lets the AI use: " + string.Join(" ", cfg.AllowedVks().Select(Settings.KeyName)) + ". Use others only if the task clearly needs them.");
            sb.AppendLine("- Walking: hold W for a time. Keep macros short and readable; use [Notes] to name important steps. Use repeat for loops.");
            sb.AppendLine("- Never type in the chat, never buy with Robux, never change account settings.");
            var names = pictureNames.Take(150).ToList();
            sb.AppendLine("The user's pictures: " + (names.Count == 0 ? "none yet" : string.Join(", ", names.Select(n => "\"" + n + "\""))));
            return sb.ToString();
        }

        /// <summary>Asks for a new macro (or a fixed one when <paramref name="currentScript"/> is given). Runs on a background thread.</summary>
        public static AiBuild Ask(AiConfig cfg, string request, string currentScript, string runInfo, AiShot shot, IEnumerable<string> pictureNames, string windowName, Func<bool> alive)
        {
            bool fix = currentScript != null;
            var b = new AiBuild { Shot = shot };
            b.Chat = new AiChat
            {
                System = SystemText(cfg, pictureNames, windowName, fix),
                Schema = AnswerSchema(),
                Effort = "medium",
                MaxTokens = 16000
            };
            var blocks = new List<object>();
            if (fix)
            {
                blocks.Add(AiChat.Text("The macro now:\n" + currentScript));
                if (!string.IsNullOrWhiteSpace(runInfo)) blocks.Add(AiChat.Text("What the last run did:\n" + runInfo));
                blocks.Add(AiChat.Text("What's wrong, in the user's words: " + (string.IsNullOrWhiteSpace(request) ? "(not given: find the problem from the run info)" : request)));
            }
            else blocks.Add(AiChat.Text("What the macro should do: " + request));
            if (shot != null)
            {
                blocks.Add(AiChat.Text("Screenshot of the game window now, " + shot.Small.Width + " x " + shot.Small.Height + " pixels:"));
                blocks.Add(AiChat.Image(shot.Jpeg64));
            }
            else blocks.Add(AiChat.Text("No screenshot this time."));
            b.Chat.User(blocks);
            if (cfg.Provider != AiConfig.ProviderPaste) b.Call(cfg, alive);
            return b;
        }

        /// <summary>
        /// Copy and paste mode: the whole request as one text, for any AI chat (claude.ai or another).
        /// The screenshot goes separately (see <see cref="Shot"/>).
        /// </summary>
        public string PasteText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Chat.System);
            foreach (var m in Chat.Messages)
            {
                object content;
                if (!m.TryGetValue("content", out content)) continue;
                var list = content as System.Collections.IEnumerable;
                if (content is string) { sb.AppendLine(); sb.AppendLine((string)content); continue; }
                if (list == null) continue;
                foreach (var o in list)
                {
                    var blk = o as Dictionary<string, object>;
                    if (blk == null) continue;
                    object t;
                    if (blk.TryGetValue("type", out t) && (t as string) == "text" && blk.TryGetValue("text", out t)) { sb.AppendLine(); sb.AppendLine(t as string); }
                    else if ((t as string) == "image") { sb.AppendLine(); sb.AppendLine("(I'm pasting the screenshot with this message.)"); }
                }
            }
            sb.AppendLine();
            sb.AppendLine("Answer with only one JSON object in a code block, like:");
            sb.AppendLine("```json");
            sb.AppendLine("{\"explain\": \"...\", \"script\": \"line 1\\nline 2\", \"pictures\": [{\"name\": \"Sell button\", \"x\": 10, \"y\": 20, \"width\": 80, \"height\": 30}]}");
            sb.AppendLine("```");
            return sb.ToString();
        }

        /// <summary>Copy and paste mode: reads the answer the user pasted back from the chat.</summary>
        public void Pasted(string answer)
        {
            Error = null;
            ReadAnswer(answer ?? "");
        }

        /// <summary>Asks again, telling the AI what was wrong with its last answer.</summary>
        public void Again(AiConfig cfg, string note, Func<bool> alive)
        {
            Error = null;
            Chat.User(AiChat.Text(note));
            Call(cfg, alive);
        }

        void Call(AiConfig cfg, Func<bool> alive)
        {
            var reply = AiClient.For(cfg).Send(Chat, alive);
            if (reply.Error != null) { Error = reply.Error; return; }
            Cost += reply.Cost;
            if (cfg.Provider == AiConfig.ProviderClaude) cfg.AddCost(reply.Cost);
            Chat.Assistant(reply.Assistant ?? new List<object> { AiChat.Text(reply.Text) });
            ReadAnswer(reply.Text);
        }

        /// <summary>Takes the AI's answer: JSON {explain, script, pictures}, or (pasted from a chat) just the macro text.</summary>
        void ReadAnswer(string answer)
        {
            Dictionary<string, object> d = null;
            string t = answer.Trim();
            try
            {
                int a = t.IndexOf('{'), z = t.LastIndexOf('}');
                if (a >= 0 && z > a) d = AiClient.Json.DeserializeObject(t.Substring(a, z - a + 1)) as Dictionary<string, object>;
            }
            catch { }
            if (d == null)
            {
                // a chat may answer with the macro alone, maybe in a code block
                string body = t;
                int f = body.IndexOf("```", StringComparison.Ordinal);
                if (f >= 0)
                {
                    int nl = body.IndexOf('\n', f);
                    int end = nl < 0 ? -1 : body.IndexOf("```", nl, StringComparison.Ordinal);
                    if (nl >= 0) body = end > nl ? body.Substring(nl + 1, end - nl - 1) : body.Substring(nl + 1);
                }
                List<MacroStep> probe; int pl; string pe;
                if (body.Trim().Length == 0 || !MacroScript.TryParse(body, out probe, out pl, out pe) && f < 0)
                { Error = "The AI's answer wasn't in the expected form. Try again."; return; }
                d = new Dictionary<string, object> { { "explain", "" }, { "script", body.Trim() } };
            }
            object v;
            Explain = d.TryGetValue("explain", out v) && v != null ? v.ToString() : "";
            Script = d.TryGetValue("script", out v) && v != null ? v.ToString() : "";
            Script = Script.Replace("\r\n", "\n").Replace("\n", "\r\n");
            Pictures.Clear();
            if (Shot != null && d.TryGetValue("pictures", out v) && v is System.Collections.IEnumerable)
            {
                foreach (var o in ((System.Collections.IEnumerable)v).Cast<object>())
                {
                    var p = o as Dictionary<string, object>;
                    if (p == null) continue;
                    Func<string, int> n = k => { object x; try { return p.TryGetValue(k, out x) ? Convert.ToInt32(x, CultureInfo.InvariantCulture) : 0; } catch { return 0; } };
                    string want = p.ContainsKey("name") ? Convert.ToString(p["name"], CultureInfo.InvariantCulture) : "";
                    using (var bmp = Shot.Cut(n("x"), n("y"), n("width"), n("height")))
                    {
                        if (bmp == null) continue;
                        string saved = AiPictures.Save(bmp, want);
                        Pictures.Add(saved);
                        string cleanWant = AiPictures.CleanName(want);
                        if (!string.Equals(saved, want, StringComparison.Ordinal))
                        {
                            Script = Script.Replace("\"" + want + "\"", "\"" + saved + "\"");
                            if (cleanWant != want) Script = Script.Replace("\"" + cleanWant + "\"", "\"" + saved + "\"");
                        }
                    }
                }
            }
            Parse();
        }

        /// <summary>Reads the script into steps, with coordinates moved from the screenshot to the screen.</summary>
        public void Parse()
        {
            List<MacroStep> steps;
            int line; string err;
            if (!MacroScript.TryParse(Script, out steps, out line, out err)) { Steps = null; ParseError = err; ParseLine = line; return; }
            ParseError = null;
            if (Shot != null)
                foreach (var st in steps)
                {
                    bool spot = st.At || st.Kind == StepKind.Move || st.Kind == StepKind.Drag || st.Kind == StepKind.ReadNumber;
                    if (!spot) continue;
                    var p = Shot.ToScreen(st.X, st.Y);
                    st.X = p.X; st.Y = p.Y;
                    if (st.Kind == StepKind.Drag || st.Kind == StepKind.ReadNumber)
                    {
                        var q = Shot.ToScreen(st.X2, st.Y2);
                        st.X2 = q.X; st.Y2 = q.Y;
                    }
                }
            Steps = steps;
        }
    }
}
