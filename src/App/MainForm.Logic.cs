using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // Macro tab: logic blocks in the step list (If / Else, loops, Wait until, Random, Choose, Try, Actions, Watchers).
    // The rows get their indent, colored lines, sentence and fold state here; clicks on them land here too.
    partial class MainForm
    {
        Shape logicShape;
        int liveSeen = -1;

        // ---------------- rows ----------------

        /// <summary>Gives each row its place in the blocks (indent, colors, folded, the End row's buttons).</summary>
        void DecorateLogic(List<Control> rows)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            logicShape = sh;
            liveSeen = -1;
            if (!sh.Any) return;
            var hid = Logic.Hidden(st, sh);
            for (int i = 0; i < rows.Count && i < sh.N; i++)
            {
                var r = rows[i] as StepRow;
                if (r == null) continue;
                r.Depth = sh.Depth[i];
                r.RailColors = sh.Rails[i] == null ? null : sh.Rails[i].Select(Logic.BlockColor).ToArray();
                r.HiddenRow = hid[i];
                var s = st[i];
                if (!Logic.IsLogic(s.Kind)) continue;
                r.LogicColor = Logic.RowColor(st, sh, i);
                if (sh.IsOpener(i)) r.InsideCount = Logic.Inside(st, sh, i);
                int o = sh.Open[i];
                if (s.Kind == StepKind.End && o >= 0)
                {
                    var t = Logic.BT(st[o]);
                    var have = sh.Br[o].Select(b => Logic.RT(st[b])).ToList();
                    switch (t)
                    {
                        case BlockType.If:
                            r.AddBranches.Add(BranchType.ElseIf);
                            if (!have.Contains(BranchType.Else)) r.AddBranches.Add(BranchType.Else);
                            break;
                        case BlockType.WaitUntil: if (!have.Contains(BranchType.TimedOut)) r.AddBranches.Add(BranchType.TimedOut); break;
                        case BlockType.Try: if (!have.Contains(BranchType.IfFails)) r.AddBranches.Add(BranchType.IfFails); break;
                        case BlockType.Random: r.AddBranches.Add(BranchType.Option); break;
                        case BlockType.Choose:
                            r.AddBranches.Add(BranchType.Case);
                            if (!have.Contains(BranchType.Else)) r.AddBranches.Add(BranchType.Else);
                            break;
                    }
                    if (r.AddBranches.Count == 0) r.Sentence = Logic.IsGroup(st[o]) ? "end of group " + Logic.GroupName(st[o])
                                                               : "end of " + (Places.IsPlace(st[o]) ? "place" : Places.IsWay(st[o]) ? "way" : Places.IsPop(st[o]) ? "pop-up" : Places.IsLost(st[o]) ? "Lost" : Logic.BlockNames[(int)t]) + (t == BlockType.Action && !Places.IsLost(st[o]) ? " " + Logic.RowText(st[o]) : "");
                }
                if (s.Kind == StepKind.Branch && Logic.RT(s) == BranchType.Option && o >= 0)
                {
                    int sum = sh.Br[o].Where(b => Logic.RT(st[b]) == BranchType.Option).Sum(b => Math.Max(0, st[b].Count));
                    r.Sentence = "weight " + Math.Max(0, s.Count) + "   ·   " + (sum > 0 ? Math.Round(100.0 * Math.Max(0, s.Count) / sum) : 0) + "% of the time";
                }
            }
            foreach (var p in sh.Problems)
                if (p.Error && p.Step >= 0 && p.Step < rows.Count && rows[p.Step] is StepRow)
                    ((StepRow)rows[p.Step]).Problem = p.Text;
        }

        /// <summary>Clicks on logic rows. True when it was one.</summary>
        bool LogicAction(StepRow row, string what)
        {
            int i = row.Index;
            var s = row.S;
            if (ClickEngine.IsRunning || recording) return what != "toggle" && what != "changed";
            if (what.StartsWith("addbr:")) { AddBranch(i, (BranchType)int.Parse(what.Substring(6))); return true; }
            if (!Logic.IsLogic(s.Kind)) return false;
            switch (what)
            {
                case "kind": case "menu": ShowLogicMenu(row); return true;
                case "fold": ToggleFold(i); return true;
                case "limit": EditLimit(i); return true;
                case "ltext": EditLogicText(row); return true;
                case "delete": DeleteSteps(new List<int> { i }); return true;
            }
            return false;
        }

        void LogicChanged(int select = -1, bool merge = false)
        {
            RebuildSteps();
            cfg.Save();
            int n = undoStack.Count;
            StepsCommitted();
            if (merge && undoStack.Count > n) { undoStack.RemoveAt(undoStack.Count - 1); UpdateUndoButton(); }
            if (select >= 0 && select < cfg.Steps.Count) stepList.ScrollTo(select);
        }

        // ---------------- adding blocks ----------------

        /// <summary>A block from the step picker: 0-9 a BlockType, 100 Call, 200+ a JumpType.</summary>
        void InsertLogicAt(int at, int code)
        {
            if (ClickEngine.IsRunning || recording) return;
            at = Math.Max(0, Math.Min(cfg.Steps.Count, at));
            if (code >= StepPalette.PlaceCode && code <= StepPalette.PopCode) { InsertPlaceStep(at, code); return; }
            List<MacroStep> add;
            if (code >= 200) add = new List<MacroStep> { new MacroStep { Kind = StepKind.Jump, Button = code - 200 } };
            else if (code == 100) add = new List<MacroStep> { new MacroStep { Kind = StepKind.Call, Text = ActionNames().FirstOrDefault() ?? "" } };
            else if (code == StepPalette.GroupCode) add = Logic.NewGroup("Steps " + (at + 1));
            else add = Logic.NewBlock((BlockType)code);
            if (cfg.Steps.Count + add.Count > 500) { Flash("That's the limit (500 steps)"); return; }
            if ((BlockType)code == BlockType.Action && code < 100) add[0].Text = NewActionName();
            if (code == StepPalette.GroupCode)
            {
                string gname = PromptForm.Ask(this, "New group", "A name for these steps, like Sell loot or Walk to shop", "");
                if (gname == null) return;
                add[0].Text = gname.Length > 40 ? gname.Substring(0, 40) : gname;
            }
            var order = cfg.Steps.ToList();
            order.InsertRange(at, add);
            ApplyStepOrder(order);
            stepList.ClearSelection();
            stepList.ScrollTo(Math.Min(cfg.Steps.Count - 1, at + add.Count - 1));
            stepList.ScrollTo(at);
            var first = add[0];
            if (Logic.HasCond(first))
            {
                if (!EditLogicCond(at, true)) Flash("Click its words to pick what it checks");
                return;
            }
            if (code == 100)
            {
                if (ActionNames().Count == 0) Flash("Add an Action block first (Add step > Action), then Call runs it");
                else Flash("Step " + (at + 1) + " runs the action \"" + first.Text + "\". Click its name to pick another.");
                return;
            }
            if (code == StepPalette.GroupCode)
            {
                Flash("Put steps between \"" + Logic.GroupName(first) + "\" and End. Fold it with the arrow to tidy up.");
                return;
            }
            if (code >= 200)
            {
                Flash("Step " + (at + 1) + ": " + Logic.Title(first) + ", " + Logic.JumpSubs[code - 200]);
                return;
            }
            switch ((BlockType)code)
            {
                case BlockType.Loop: Flash("Put steps between Loop and End. Click \"5 times\" to change it."); break;
                case BlockType.Random: Flash("Each Option gets a weight. Put steps under each Option."); break;
                case BlockType.Choose: EditCase(at + 1, true); break;
                case BlockType.Try: Flash("Put steps under Try. If one fails (a wait runs out of time), If it fails runs."); break;
                case BlockType.Action: Flash("Put steps inside, then use Call action to run \"" + first.Text + "\" from anywhere"); break;
                case BlockType.Idle: Flash("Put steps inside. They run after 1 min with no mouse or keyboard (click the time to change it). Touch them and it starts over."); break;
            }
        }

        List<string> ActionNames()
        {
            return cfg.Steps.Where(x => x.Kind == StepKind.Block && Logic.BT(x) == BlockType.Action && !Places.IsAny(x) && !string.IsNullOrWhiteSpace(x.Text))
                .Select(x => x.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        string NewActionName()
        {
            var have = ActionNames();
            foreach (var n in new[] { "Heal", "Sell", "Collect", "Reset" }) if (!have.Contains(n, StringComparer.OrdinalIgnoreCase)) return n;
            for (int k = 2; ; k++) if (!have.Contains("Action " + k, StringComparer.OrdinalIgnoreCase)) return "Action " + k;
        }

        /// <summary>"+ Else if" style buttons on End rows.</summary>
        void AddBranch(int endRow, BranchType b)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            if (endRow < 0 || endRow >= sh.N || sh.Open[endRow] < 0) return;
            int o = sh.Open[endRow];
            int at = endRow;
            var elseAt = sh.Br[o].Where(k => Logic.RT(st[k]) == BranchType.Else).ToList();
            if ((b == BranchType.ElseIf || b == BranchType.Case) && elseAt.Count > 0) at = elseAt[0];
            var m = new MacroStep { Kind = StepKind.Branch, Button = (int)b };
            if (b == BranchType.Option) m.Count = 50;
            if (b == BranchType.Case) m.X = st[o].X == 1 ? 1 : 0;
            var order = st.ToList();
            order.Insert(at, m);
            ApplyStepOrder(order);
            stepList.ScrollTo(at);
            if (b == BranchType.ElseIf) EditLogicCond(at, true);
            else if (b == BranchType.Case) EditCase(at, true);
            else Flash("Step " + (at + 1) + ": " + Logic.Title(m) + ". Put its steps right below it.");
        }

        // ---------------- editing the words ----------------

        void EditLogicText(StepRow row)
        {
            int i = row.Index;
            var s = row.S;
            if (EditPlaceText(row)) return;
            if (Logic.HasCond(s)) { EditLogicCond(i); return; }
            if (s.Kind == StepKind.Call) { ShowCallMenu(row); return; }
            if (s.Kind == StepKind.Branch)
            {
                if (Logic.RT(s) == BranchType.Option) EditWeight(i);
                else if (Logic.RT(s) == BranchType.Case) EditCase(i);
                return;
            }
            if (Logic.IsGroup(s)) { RenameGroup(i); return; }
            switch (Logic.BT(s))
            {
                case BlockType.Loop: ShowLoopMenu(row); break;
                case BlockType.Action: RenameAction(i); break;
                case BlockType.Choose: ShowChooseMenu(row); break;
                case BlockType.Idle: ShowIdleMenu(row); break;
            }
        }

        /// <summary>When idle: how long you must leave the mouse and keyboard alone (big preset rows, then Other).</summary>
        void ShowIdleMenu(StepRow row)
        {
            int i = row.Index;
            var s = row.S;
            var m = LMenu();
            foreach (int sec in new[] { 10, 30, 60, 120, 300, 600, 1800 })
            {
                int ms = sec * 1000;
                m.Items.Add(LItem(Logic.TimeText(ms) + " away", () => SetIdleTime(i, ms), true, Logic.IdleMs(s) == ms));
            }
            m.Items.Add(LItem("Other time...", () => EditIdleTime(i)));
            ShowLMenu(m, row);
        }

        void SetIdleTime(int i, int ms, bool merge = false)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            cfg.Steps[i].Ms = ms;
            LogicChanged(i, merge);
            Flash("Step " + (i + 1) + ": its steps run after " + Logic.TimeText(ms) + " with no mouse or keyboard. Touch them and it starts over.");
        }

        void EditIdleTime(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            var cc = CultureInfo.CurrentCulture;
            string v = PromptForm.Ask(this, "Seconds away before it runs", "Seconds, like 90", (Logic.IdleMs(cfg.Steps[i]) / 1000.0).ToString("0.##", cc));
            if (v == null) return;
            double sec;
            if (!double.TryParse(v, NumberStyles.Float, cc, out sec) || sec < 0.5 || sec > 86400) { Flash("Type seconds from 0.5 to 86400 (a day)"); return; }
            SetIdleTime(i, (int)Math.Round(sec * 1000));
        }

        /// <summary>Opens the condition picker for an If / Else if / While / Until / Wait until / Whenever step.</summary>
        bool EditLogicCond(int i, bool merge = false)
        {
            if (i < 0 || i >= cfg.Steps.Count) return false;
            var s = cfg.Steps[i];
            string head = s.Kind == StepKind.Branch ? "Else if" : Logic.BlockNames[(int)Logic.BT(s)];
            string t = AskCondition("What step " + (i + 1) + " checks (" + head + ")", head, s.Text);
            if (t == null) return false;
            s.Text = t;
            LogicChanged(i, merge);
            Flash("Step " + (i + 1) + ": " + head.ToLowerInvariant() + " " + Logic.DescribeText(t));
            return true;
        }

        /// <summary>The condition picker. Null when cancelled.</summary>
        string AskCondition(string title, string head, string text)
        {
            using (var f = new CondEditor(title, head, text))
            {
                f.PicturePicker = (anchor, cur, picked) => ShowPictureMenu(anchor, new Point(0, anchor.Height), cur, picked);
                f.PixelPicker = () => WithWindowHidden(() =>
                {
                    var r = PickOverlay.Pick("Click the pixel to check. Its color right now is the one it compares with.     Esc to cancel");
                    if (!r.HasValue) return (Tuple<Point, int>)null;
                    Thread.Sleep(80);
                    return Tuple.Create(r.Value, ScreenColor(r.Value));
                });
                f.AreaPicker = hint => WithWindowHidden(() =>
                {
                    Bitmap crop;
                    var r = PickOverlay.PickRegion(hint, false, out crop);
                    if (crop != null) crop.Dispose();
                    return r;
                });
                f.Tester = TestCondition;
                f.PlaceNames = cfg.Steps.Where(x => Places.IsPlace(x) && !string.IsNullOrWhiteSpace(x.Text)).Select(x => x.Text.Trim()).ToList();
                f.VarNames = Logic.VarUses(cfg.Steps).Keys.Concat(Logic.ParseVars(cfg.Vars0).Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                return f.ShowDialog(this) == DialogResult.OK ? f.Result : null;
            }
        }

        string TestCondition(string text)
        {
            RefreshTargets();
            var imgs = new Dictionary<string, Template>();
            foreach (var t in targets) if (!imgs.ContainsKey(t.Name)) imgs[t.Name] = t;
            var start = Logic.ParseVars(cfg.Vars0);
            foreach (var kv in ClickEngine.VarsNow) start[kv.Key] = kv.Value;
            string err;
            var r = ClickEngine.TestNow(text, imgs, cfg.ImgLevel, start, out err, ResolvedCopy(cfg.Steps));
            if (r == null) return "Can't check it: " + err;
            return r.Value ? "TRUE right now" : "FALSE right now";
        }

        /// <summary>Pictures in the Images folder (with thumbnails), or capture a new one.</summary>
        void ShowPictureMenu(Control anchor, Point at, string current, Action<string> picked)
        {
            RefreshTargets();
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = true, Font = Theme.F(12.5f) };
            m.ImageScalingSize = new Size(Theme.S(24), Theme.S(24));
            foreach (var t in targets.Where(t => !t.IsColor).Take(40))
            {
                var tt = t;
                var it = new ToolStripMenuItem(t.Name, t.Thumb) { Padding = new Padding(Theme.S(2)) };
                if (current == t.Name) it.Font = Theme.F(12.5f, true);
                it.Click += (s, e) => BeginInvoke(new Action(() => picked(tt.Name)));
                m.Items.Add(it);
            }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            var cap = new ToolStripMenuItem("Capture a new picture...");
            cap.Click += (s, e) => BeginInvoke(new Action(() => { string name = CaptureTarget(true); if (name != null) picked(name); }));
            m.Items.Add(cap);
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(anchor, at);
        }

        ContextMenuStrip LMenu() { return new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) }; }

        ToolStripMenuItem LItem(string text, Action act, bool on = true, bool bold = false)
        {
            var it = new ToolStripMenuItem(text) { Enabled = on, Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) };
            if (bold) it.Font = Theme.F(12.5f, true);
            if (act != null) it.Click += (s, e) => BeginInvoke(act);
            return it;
        }

        void ShowLMenu(ContextMenuStrip m, StepRow row, float x = 116)
        {
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(row, new Point(Theme.S(x), row.Height - Theme.S(4)));
        }

        void ShowLoopMenu(StepRow row)
        {
            int i = row.Index;
            var s = row.S;
            var m = LMenu();
            foreach (int n in new[] { 2, 3, 5, 10, 20, 50, 100 })
            {
                int nn = n;
                m.Items.Add(LItem(n + " times", () => { s.X = 0; s.Count = nn; LogicChanged(i); }, true, s.X != 2 && s.Count == n));
            }
            m.Items.Add(LItem("Forever (until Break or Stop)", () => { s.X = 0; s.Count = 0; LogicChanged(i); }, true, s.X != 2 && s.Count <= 0));
            m.Items.Add(LItem("Other number of times...", () =>
            {
                string t = PromptForm.Ask(this, "Loop: how many times", "1 to 100000", s.X != 2 && s.Count > 0 ? s.Count.ToString() : "");
                int n;
                if (t == null) return;
                if (!int.TryParse(t, out n) || n < 1 || n > 100000) { Flash("Type a number from 1 to 100000"); return; }
                s.X = 0; s.Count = n; LogicChanged(i);
            }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Count with a variable (i from 1 to 10)...", () =>
            {
                string cur = s.X == 2 ? (s.Text ?? "i") + " from " + s.Y + " to " + s.X2 : "i from 1 to 10";
                string t = PromptForm.Ask(this, "Loop with a counter", "Like: i from 1 to 10. Each lap, i goes up by 1 (use it in checks and Type {i}).", cur);
                if (t == null) return;
                var p = t.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int a, b;
                if (p.Length != 5 || !Vars.IsName(p[0]) || !p[1].Equals("from", StringComparison.OrdinalIgnoreCase) || !int.TryParse(p[2], out a)
                    || !p[3].Equals("to", StringComparison.OrdinalIgnoreCase) || !int.TryParse(p[4], out b)) { Flash("Write it like: i from 1 to 10"); return; }
                s.X = 2; s.Text = p[0]; s.Y = a; s.X2 = b;
                LogicChanged(i);
            }, true, s.X == 2));
            ShowLMenu(m, row);
        }

        void RenameAction(int i)
        {
            var s = cfg.Steps[i];
            string old = (s.Text ?? "").Trim();
            string t = PromptForm.Ask(this, "Name of the action", "Like Heal or Sell. Call steps run it by this name.", old);
            if (t == null) return;
            t = t.Trim();
            if (ActionNames().Any(n => n.Equals(t, StringComparison.OrdinalIgnoreCase)) && !t.Equals(old, StringComparison.OrdinalIgnoreCase)) { Flash("There's already an action called \"" + t + "\""); return; }
            int calls = 0;
            foreach (var c in cfg.Steps)
                if (Places.IsPlainCall(c) && string.Equals((c.Text ?? "").Trim(), old, StringComparison.OrdinalIgnoreCase)) { c.Text = t; calls++; }
            s.Text = t;
            LogicChanged(i);
            Flash("Action renamed to \"" + t + "\"" + (calls > 0 ? ", and " + calls + (calls == 1 ? " Call" : " Calls") + " with it" : ""));
        }

        void ShowCallMenu(StepRow row)
        {
            int i = row.Index;
            var s = row.S;
            var m = LMenu();
            var names = ActionNames();
            foreach (var n in names)
            {
                string nn = n;
                m.Items.Add(LItem("Run \"" + n + "\"", () => { s.Text = nn; LogicChanged(i); }, true, string.Equals((s.Text ?? "").Trim(), n, StringComparison.OrdinalIgnoreCase)));
            }
            if (names.Count > 0) m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("+ New action at the end of the macro", () =>
            {
                string nm = NewActionName();
                var blk = Logic.NewBlock(BlockType.Action);
                blk[0].Text = nm;
                s.Text = nm;
                var order = cfg.Steps.ToList();
                order.AddRange(blk);
                ApplyStepOrder(order);
                stepList.ScrollTo(cfg.Steps.Count - 1);
                Flash("Added the action \"" + nm + "\" at the end. Put its steps inside.");
            }, cfg.Steps.Count + 2 <= 500));
            var at = cfg.Steps.FindIndex(x => x.Kind == StepKind.Block && Logic.BT(x) == BlockType.Action && !Places.IsAny(x) && string.Equals((x.Text ?? "").Trim(), (s.Text ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            m.Items.Add(LItem("Show the action", () => { stepList.ScrollTo(at); stepList.SetSelection(new List<int> { at }); }, at >= 0));
            ShowLMenu(m, row);
        }

        void ShowChooseMenu(StepRow row)
        {
            int i = row.Index;
            var s = row.S;
            var m = LMenu();
            m.Items.Add(LItem("By the first picture seen (each Case is a picture)", () => SetChooseMode(i, 1), true, s.X == 1));
            m.Items.Add(LItem("By a variable's value (each Case is a number)...", () =>
            {
                string t = PromptForm.Ask(this, "Choose by", "A variable or math, like zone or hp / 10", s.X == 0 ? s.Text ?? "" : "zone");
                if (t == null) return;
                string err;
                if (!MathOk(t, out err)) { Flash(err); return; }
                s.Text = t.Trim();
                SetChooseMode(i, 0);
            }, true, s.X == 0));
            if (s.X == 1) m.Items.Add(LItem(s.Vk == 1 ? "✓ Click the picture it found" : "Click the picture it found", () => { s.Vk = s.Vk == 1 ? 0 : 1; LogicChanged(i); }));
            ShowLMenu(m, row);
        }

        void SetChooseMode(int i, int mode)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            st[i].X = mode;
            if (mode == 1 && st[i].Ms <= 0) st[i].Ms = 10000;
            foreach (int b in sh.Br[i]) if (Logic.RT(st[b]) == BranchType.Case) { if (st[b].X != mode) st[b].Text = ""; st[b].X = mode; }
            LogicChanged(i);
        }

        static bool MathOk(string t, out string err)
        {
            string nm; Func<Func<string, double>, double> f;
            return Vars.TryParseSet("x = " + t, out nm, out f, out err);
        }

        void EditWeight(int i)
        {
            var s = cfg.Steps[i];
            string t = PromptForm.Ask(this, "Option weight", "Bigger = picked more often. Two options with 50 and 50 are a coin flip; 90 and 10 is mostly the first.", Math.Max(0, s.Count).ToString());
            int n;
            if (t == null) return;
            if (!int.TryParse(t, out n) || n < 0 || n > 10000) { Flash("Type a number from 0 to 10000"); return; }
            s.Count = n;
            LogicChanged(i);
        }

        void EditCase(int i, bool merge = false)
        {
            if (i < 0 || i >= cfg.Steps.Count) return;
            var s = cfg.Steps[i];
            if (s.X == 1)
            {
                var row = i < stepList.Rows.Count ? stepList.Rows[i] : null;
                if (row == null) return;
                ShowPictureMenu(row, new Point(Theme.S(116), row.Height - Theme.S(4)), s.Text, n => { s.Text = n; LogicChanged(i, merge); });
                return;
            }
            string t = PromptForm.Ask(this, "Case", "The value that runs the steps below, like 1 or 2. Math works too.", s.Text ?? "");
            if (t == null) return;
            string err;
            if (!MathOk(t, out err)) { Flash(err); return; }
            s.Text = t.Trim();
            LogicChanged(i, merge);
        }

        void EditLimit(int i)
        {
            var s = cfg.Steps[i];
            if (Places.IsAny(s) || Places.IsMove(s)) { EditPlaceLimit(i); return; }
            var t = Logic.BT(s);
            var cc = CultureInfo.CurrentCulture;
            if (t == BlockType.Whenever)
            {
                string w = PromptForm.Ask(this, "How often it checks", "Seconds between checks, like 0.25. Faster checks use more of your PC.", (Math.Max(50, s.Ms) / 1000.0).ToString("0.###", cc));
                double sec;
                if (w == null) return;
                if (!double.TryParse(w, NumberStyles.Float, cc, out sec) || sec < 0.05 || sec > 3600) { Flash("Type seconds from 0.05 to 3600"); return; }
                s.Ms = (int)Math.Round(sec * 1000);
                LogicChanged(i);
                return;
            }
            string hint = t == BlockType.WaitUntil ? "The longest it waits, in seconds. Then Timed out runs. Empty = wait forever."
                        : t == BlockType.Choose ? "The longest it looks for a picture, in seconds. Empty = keep looking."
                        : "The loop stops after this many seconds even if the check says go on. Empty = no limit.";
            string v = PromptForm.Ask(this, "Time limit for step " + (i + 1), hint, s.Ms > 0 ? (s.Ms / 1000.0).ToString("0.##", cc) : "", true);
            if (v == null) return;
            if (v.Trim().Length == 0) s.Ms = 0;
            else
            {
                double sec;
                if (!double.TryParse(v, NumberStyles.Float, cc, out sec) || sec < 0.05 || sec > 86400) { Flash("Type seconds, like 30"); return; }
                s.Ms = (int)Math.Round(sec * 1000);
            }
            LogicChanged(i);
        }

        // ---------------- fold, take apart, change type ----------------

        void ToggleFold(int i)
        {
            var st = cfg.Steps;
            if (logicShape == null || !logicShape.IsOpener(i)) return;
            st[i].Y2 = st[i].Y2 == 1 ? 0 : 1;
            var hid = Logic.Hidden(st, logicShape);
            for (int k = 0; k < stepList.Rows.Count && k < hid.Length; k++)
            {
                var r = stepList.Rows[k] as StepRow;
                if (r != null) r.HiddenRow = hid[k];
            }
            stepList.Rows[i].Invalidate();
            stepList.Relayout();
            cfg.Save();
            stepSnap = CloneSteps(cfg.Steps);   // folding isn't an edit (no undo step)
        }

        void FoldAll(bool fold)
        {
            var sh = Logic.Build(cfg.Steps);
            for (int i = 0; i < sh.N; i++) if (sh.IsOpener(i)) cfg.Steps[i].Y2 = fold ? 1 : 0;
            RebuildSteps();
            cfg.Save();
            stepSnap = CloneSteps(cfg.Steps);
        }

        /// <summary>Removes the block's header, branch markers and End; the steps inside stay.</summary>
        void TakeApart(int o)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            if (!sh.IsOpener(o)) return;
            var drop = new HashSet<MacroStep> { st[o] };
            foreach (int b in sh.Br[o]) drop.Add(st[b]);
            if (sh.End[o] < st.Count) drop.Add(st[sh.End[o]]);
            var order = st.Where(x => !drop.Contains(x)).ToList();
            ApplyStepOrder(order);
            Flash("Block taken apart. Its steps stay. Ctrl+Z puts it back.");
        }

        bool CanBecome(int o, BlockType t)
        {
            var st = cfg.Steps;
            var sh = logicShape ?? Logic.Build(st);
            if (!sh.IsOpener(o)) return false;
            return sh.Br[o].All(b => Logic.Allows(t, Logic.RT(st[b])));
        }

        void ChangeBlock(int o, BlockType t)
        {
            var s = cfg.Steps[o];
            var was = Logic.BT(s);
            if (was == t) return;
            bool hadCond = Logic.HasCond(s);
            s.Button = (int)t;
            if (!Logic.HasCond(s) && t != BlockType.Action && t != BlockType.Choose) s.Text = "";
            if (t == BlockType.Loop) { s.X = 0; if (s.Count <= 0 && was != BlockType.Loop) s.Count = 5; }
            if (t == BlockType.Whenever && s.Ms <= 0) s.Ms = 250;
            if (t == BlockType.WaitUntil && s.Ms <= 0) s.Ms = 30000;
            if (t == BlockType.Idle && s.Ms < 1000) s.Ms = 60000;
            if (t == BlockType.Action) s.Text = NewActionName();
            LogicChanged(o);
            if (Logic.HasCond(s) && (!hadCond || string.IsNullOrWhiteSpace(s.Text))) EditLogicCond(o, true);
        }

        /// <summary>The rows a block covers (header to End).</summary>
        List<int> BlockRows(int o)
        {
            var sh = Logic.Build(cfg.Steps);
            if (!sh.IsOpener(o)) return new List<int> { o };
            int e = Math.Min(sh.N - 1, sh.End[o]);
            return Enumerable.Range(o, e - o + 1).ToList();
        }

        /// <summary>Deleting a header or End takes its whole block; deleting a branch marker takes its steps.</summary>
        List<int> ExpandBlockRows(List<int> which)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            if (!sh.Any) return which;
            var set = new HashSet<int>(which);
            foreach (int k in which)
            {
                if (k < 0 || k >= sh.N) continue;
                int o = sh.Open[k];
                if (o < 0) continue;
                if (st[k].Kind == StepKind.Block || st[k].Kind == StepKind.End)
                {
                    int e = Math.Min(sh.N - 1, sh.End[o]);
                    for (int x = o; x <= e; x++) set.Add(x);
                }
                else if (st[k].Kind == StepKind.Branch)
                {
                    int stop = Math.Min(sh.N, sh.End[o]);
                    foreach (int b in sh.Br[o]) if (b > k) { stop = b; break; }
                    for (int x = k; x < stop; x++) set.Add(x);
                }
            }
            return set.OrderBy(x => x).ToList();
        }

        // ---------------- wrap ----------------

        /// <summary>Puts a block around steps first..last (they must hold whole blocks only).</summary>
        void WrapInBlock(List<int> pick, BlockType t, Action<MacroStep> setup = null)
        {
            if (pick.Count == 0) return;
            int first = pick.Min(), last = pick.Max();
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            // grow the range so it never cuts a block in half
            for (int guard = 0; guard < 50; guard++)
            {
                int f0 = first, l0 = last;
                for (int k = first; k <= last; k++)
                {
                    int o = sh.Open[k];
                    if (o >= 0 && (st[k].Kind != StepKind.Block || sh.IsOpener(k)))
                    {
                        if (o < first) first = o;
                        int e = Math.Min(sh.N - 1, sh.End[o]);
                        if (e > last) last = e;
                    }
                }
                if (f0 == first && l0 == last) break;
            }
            for (int k = first; k <= last; k++)
                if (sh.Parent[k] != sh.Parent[first] && !(sh.Parent[k] >= first && sh.Parent[k] <= last)) { Flash("Those steps are in different blocks. Pick steps that sit side by side."); return; }
            var blk = Logic.NewBlock(t);
            if (cfg.Steps.Count + 2 > 500) { Flash("That's the limit (500 steps)"); return; }
            var opener = blk[0];
            if (t == BlockType.Action) opener.Text = NewActionName();
            if (setup != null) setup(opener);
            var order = st.ToList();
            order.Insert(last + 1, blk[blk.Count - 1]);
            // the block's own branches (If's Else) go after the wrapped steps, so they start empty
            for (int k = blk.Count - 2; k >= 1; k--) order.Insert(last + 1, blk[k]);
            order.Insert(first, opener);
            ApplyStepOrder(order);
            int at = cfg.Steps.IndexOf(opener);
            stepList.ScrollTo(at);
            if (setup != null) return;
            if (Logic.HasCond(opener)) EditLogicCond(at, true);
            else if (t == BlockType.Idle) Flash("Steps " + (first + 1) + " to " + (last + 1) + " now run when you're away for 1 min. Click the time to change it.");
            else Flash("Steps " + (first + 1) + " to " + (last + 1) + " are now inside " + Logic.BlockNames[(int)t]);
        }

        /// <summary>Puts a named group around the picked steps (and folds it, since that's what groups are for).</summary>
        void WrapInGroup(List<int> pick)
        {
            string name = PromptForm.Ask(this, "Group these steps", "A name, like Sell loot or Walk to shop", "");
            if (name == null) return;
            MacroStep made = null;
            WrapInBlock(pick, BlockType.Loop, s => { s.Count = 1; s.Vk = Logic.GroupMark; s.X = 0; s.Text = name.Length > 40 ? name.Substring(0, 40) : name; made = s; });
            if (made != null && cfg.Steps.Contains(made)) Flash("Grouped as \"" + Logic.GroupName(made) + "\". Click its arrow to fold it away.");
        }

        void RenameGroup(int i)
        {
            var s = cfg.Steps[i];
            string name = PromptForm.Ask(this, "Rename group", "A name, like Sell loot or Walk to shop", s.Text ?? "");
            if (name == null) return;
            s.Text = name.Length > 40 ? name.Substring(0, 40) : name;
            LogicChanged(i);
        }

        void ShowWrapMenu(Control anchor, Point at, List<int> pick)
        {
            var m = LMenu();
            m.Items.Add(LItem("Group  (name them, fold them away)", () => WrapInGroup(pick)));
            m.Items.Add(LItem("If  (only when something is true)", () => WrapInBlock(pick, BlockType.If)));
            m.Items.Add(LItem("Loop  (N times)", () => WrapInBlock(pick, BlockType.Loop)));
            m.Items.Add(LItem("While  (repeat while true)", () => WrapInBlock(pick, BlockType.While)));
            m.Items.Add(LItem("Until  (repeat until true)", () => WrapInBlock(pick, BlockType.Until)));
            m.Items.Add(LItem("Try  (catch a step that fails)", () => WrapInBlock(pick, BlockType.Try)));
            m.Items.Add(LItem("Action  (name them, run with Call)", () => WrapInBlock(pick, BlockType.Action)));
            m.Items.Add(LItem("When idle  (run when you're away)", () => WrapInBlock(pick, BlockType.Idle)));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(LItem("Old style: Repeat step (go back)", () => WrapInRepeat(pick)));
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(anchor, at);
        }

        // ---------------- the menu of a logic row ----------------

        void ShowLogicMenu(StepRow row)
        {
            if (ClickEngine.IsRunning || recording) return;
            int i = row.Index;
            var s = row.S;
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            var m = LMenu();
            if (s.Kind == StepKind.Block && sh.IsOpener(i))
            {
                var t = Logic.BT(s);
                if (Logic.HasCond(s)) m.Items.Add(LItem("Change the check...", () => EditLogicCond(i), true, true));
                if (t == BlockType.Idle) m.Items.Add(LItem("Change how long you're away...", () => ShowIdleMenu(row), true, true));
                var to = LItem("Change to", null);
                foreach (var bt in new[] { BlockType.If, BlockType.While, BlockType.Until, BlockType.Loop, BlockType.WaitUntil, BlockType.Try, BlockType.Whenever, BlockType.Idle, BlockType.Action })
                {
                    var b2 = bt;
                    to.DropDownItems.Add(LItem(Logic.BlockNames[(int)bt], () => ChangeBlock(i, b2), bt != t && CanBecome(i, bt), bt == t));
                }
                if (!Places.IsAny(s)) m.Items.Add(to);
                else if (Places.HasLook(s)) m.Items.Add(LItem(Places.IsPop(s) ? "Name and look..." : "Name, look and ways...", () => EditPlaceText(row), true, true));
                else m.Items.Add(LItem("Open the map", ShowPlaces, true, true));
                m.Items.Add(LItem(s.Y2 == 1 ? "Show the steps inside" : "Fold (hide the steps inside)", () => ToggleFold(i)));
                m.Items.Add(LItem("Fold all blocks", () => FoldAll(true)));
                m.Items.Add(LItem("Show all blocks", () => FoldAll(false)));
                m.Items.Add(new ToolStripSeparator());
                var rows = BlockRows(i);
                m.Items.Add(LItem("Play from here", () => PlayFromStep(i)));
                m.Items.Add(LItem("Step by step from here", () => StartDebug(i)));
                m.Items.Add(LItem(string.IsNullOrEmpty(s.Note) ? "Add a note..." : "Edit note...", () => EditStepNote(i)));
                m.Items.Add(LItem(s.Off ? "Turn on" : "Turn off (skip the whole block)", () => SetStepsOff(new List<int> { i }, !s.Off)));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Pick the whole block", () => stepList.SetSelection(rows)));
                m.Items.Add(LItem("Copy the whole block", () => CopySteps(rows.Select(k => st[k]).ToList())));
                m.Items.Add(LItem("Duplicate the whole block", () =>
                {
                    var copies = rows.Select(k => st[k].Clone()).ToList();
                    var order = st.ToList();
                    order.InsertRange(rows.Last() + 1, copies);
                    ApplyStepOrder(order, copies);
                }, st.Count + rows.Count <= 500));
                m.Items.Add(LItem("Take apart (keep the steps inside)", () => TakeApart(i)));
                m.Items.Add(new ToolStripSeparator());
                int inside = Logic.Inside(st, sh, i);
                m.Items.Add(LItem(inside == 0 ? "Delete the block" : "Delete the block and its " + inside + (inside == 1 ? " step" : " steps"), () => DeleteSteps(new List<int> { i })));
            }
            else if (s.Kind == StepKind.Branch)
            {
                var rt = Logic.RT(s);
                int o = i < sh.N ? sh.Open[i] : -1;
                if (rt == BranchType.ElseIf)
                {
                    m.Items.Add(LItem("Change the check...", () => EditLogicCond(i), true, true));
                    bool hasElse = o >= 0 && sh.Br[o].Any(b => Logic.RT(st[b]) == BranchType.Else);
                    m.Items.Add(LItem("Make it Else (no check)", () => { s.Button = (int)BranchType.Else; s.Text = ""; LogicChanged(i); }, !hasElse));
                }
                if (rt == BranchType.Else && o >= 0 && Logic.BT(st[o]) == BlockType.If)
                    m.Items.Add(LItem("Make it Else if...", () => { s.Button = (int)BranchType.ElseIf; LogicChanged(i); EditLogicCond(i, true); }, true, true));
                if (rt == BranchType.Option) m.Items.Add(LItem("Change the weight...", () => EditWeight(i), true, true));
                if (rt == BranchType.Case) m.Items.Add(LItem("Change the case...", () => EditCase(i), true, true));
                m.Items.Add(LItem(string.IsNullOrEmpty(s.Note) ? "Add a note..." : "Edit note...", () => EditStepNote(i)));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Move up   (Alt+Up)", () => StepUpDown(i, true), i > 0));
                m.Items.Add(LItem("Move down   (Alt+Down)", () => StepUpDown(i, false), Math.Min(sh.N - 1, sh.IsOpener(i) ? sh.End[i] : i) < st.Count - 1));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Delete " + Logic.Title(s) + " and its steps", () => DeleteSteps(new List<int> { i })));
            }
            else if (s.Kind == StepKind.End)
            {
                int o = i < sh.N ? sh.Open[i] : -1;
                if (o >= 0)
                {
                    var rows = BlockRows(o);
                    m.Items.Add(LItem("Show the start of this block (step " + (o + 1) + ")", () => stepList.ScrollTo(o)));
                    m.Items.Add(LItem("Pick the whole block", () => stepList.SetSelection(rows)));
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(LItem("Move up   (Alt+Up)", () => StepUpDown(i, true), i > o + 1));
                    m.Items.Add(LItem("Move down   (Alt+Down)", () => StepUpDown(i, false), i < st.Count - 1));
                    m.Items.Add(new ToolStripSeparator());
                    m.Items.Add(LItem("Delete the whole block", () => DeleteSteps(new List<int> { i })));
                }
                else m.Items.Add(LItem("Delete this End (it has no block)", () => DeleteSteps(new List<int> { i })));
            }
            else
            {
                if (s.Kind == StepKind.Jump)
                {
                    for (int j = 0; j < Logic.JumpTags.Length; j++)
                    {
                        int jj = j;
                        string nm = Logic.Title(new MacroStep { Kind = StepKind.Jump, Button = j });
                        m.Items.Add(LItem(nm + ":  " + Logic.JumpSubs[j], () => { s.Button = jj; LogicChanged(i); }, true, s.Button == j));
                    }
                }
                else if (Places.IsGo(s)) AddGoItems(m, s, i);
                else if (Places.IsHere(s) || Places.IsMap(s)) m.Items.Add(LItem("Open the map", ShowPlaces, true, true));
                else
                {
                    foreach (var n in ActionNames())
                    {
                        string nn = n;
                        m.Items.Add(LItem("Run \"" + n + "\"", () => { s.Text = nn; LogicChanged(i); }, true, string.Equals((s.Text ?? "").Trim(), n, StringComparison.OrdinalIgnoreCase)));
                    }
                }
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Play from here", () => PlayFromStep(i)));
                m.Items.Add(LItem(string.IsNullOrEmpty(s.Note) ? "Add a note..." : "Edit note...", () => EditStepNote(i)));
                m.Items.Add(LItem(s.Off ? "Turn on" : "Turn off (skip it)", () => SetStepsOff(new List<int> { i }, !s.Off)));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Move up   (Alt+Up)", () => StepUpDown(i, true), i > 0));
                m.Items.Add(LItem("Move down   (Alt+Down)", () => StepUpDown(i, false), i < st.Count - 1));
                m.Items.Add(LItem("Duplicate", () => DuplicateStep(i), st.Count < 500));
                m.Items.Add(LItem("Copy", () => CopySteps(new List<MacroStep> { st[i] })));
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(LItem("Delete", () => DeleteSteps(new List<int> { i })));
            }
            ShowLMenu(m, row, 38);
        }

        // ---------------- live view while it runs ----------------

        /// <summary>Puts TRUE / FALSE / lap chips on block headers and fades the branches the run skipped.</summary>
        void UpdateLogicLive(bool running)
        {
            if (logicShape == null || !logicShape.Any) return;
            int v = running ? ClickEngine.LiveVersion : -2;
            if (v == liveSeen) return;
            liveSeen = v;
            var st = cfg.Steps;
            var sh = logicShape;
            Dictionary<int, string> chips = null; Dictionary<int, int> taken = null;
            if (running) ClickEngine.LiveState(out chips, out taken);
            var dim = new bool[sh.N];
            if (running)
                foreach (var kv in taken)
                {
                    int o = kv.Key;
                    if (!sh.IsOpener(o)) continue;
                    var marks = new List<int> { o };
                    marks.AddRange(sh.Br[o]);
                    if (marks.Count < 2 && kv.Value != -1) continue;   // one section: nothing to fade unless it was skipped
                    int end = Math.Min(sh.N, sh.End[o]);
                    for (int m = 0; m < marks.Count; m++)
                    {
                        if (marks[m] == kv.Value) continue;
                        int from = m == 0 ? o + 1 : marks[m], to = m + 1 < marks.Count ? marks[m + 1] : end;
                        for (int k = from; k < to; k++) dim[k] = true;
                    }
                }
            Color green = Theme.Kinds[Math.Min(3, Theme.Kinds.Length - 1)];
            for (int i = 0; i < stepList.Rows.Count && i < sh.N; i++)
            {
                var r = stepList.Rows[i] as StepRow;
                if (r == null) continue;
                string chip = null;
                if (running && chips.ContainsKey(i)) chip = chips[i];
                Color cc = chip == "TRUE" ? green : chip == "FALSE" ? Theme.Faint : Theme.Accent2;
                if (r.Chip != chip || r.Dim != dim[i] || r.ChipColor != cc)
                {
                    r.Chip = chip; r.ChipColor = cc; r.Dim = dim[i];
                    r.Invalidate();
                }
            }
        }

        // ---------------- variables, Set builder, problem check ----------------

        VarsForm varsForm;
        PillButton btnVars;

        void ShowVars()
        {
            if (varsForm == null || varsForm.IsDisposed)
            {
                varsForm = new VarsForm
                {
                    Steps = () => cfg.Steps,
                    StartText = () => cfg.Vars0,
                    SaveStart = t => { cfg.Vars0 = t; cfg.Save(); },
                    ShowStep = i => { if (i >= 0 && i < cfg.Steps.Count) { SelectTab(TabKeys); stepList.ScrollTo(i); stepList.SetSelection(new List<int> { i }); } }
                };
                varsForm.Owner = this;
                // next to the app, on the side with room (Fitts: close to where you work)
                var wa = Screen.FromControl(this).WorkingArea;
                int x = Right + Theme.S(8);
                if (x + varsForm.Width > wa.Right) x = Math.Max(wa.Left, Left - varsForm.Width - Theme.S(8));
                varsForm.Location = new Point(x, Math.Max(wa.Top, Math.Min(Top, wa.Bottom - varsForm.Height)));
            }
            varsForm.Rebuild();
            varsForm.Show();
            varsForm.Activate();
        }

        void RefreshVarsWindow()
        {
            if (varsForm != null && !varsForm.IsDisposed && varsForm.Visible) varsForm.Rebuild();
            if (placesForm != null && !placesForm.IsDisposed && placesForm.Visible) RefreshPlaces();
        }

        /// <summary>A Set step from dropdowns. True when it changed.</summary>
        bool BuildSetStep(int i, bool merge = false)
        {
            if (i < 0 || i >= cfg.Steps.Count || cfg.Steps[i].Kind != StepKind.SetVar) return false;
            var s = cfg.Steps[i];
            var names = Logic.VarUses(cfg.Steps).Keys.Concat(Logic.ParseVars(cfg.Vars0).Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            using (var f = new SetBuilder("Set a variable (step " + (i + 1) + ")", s.Text, names))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return false;
                s.Text = f.Result;
            }
            LogicChanged(i, merge);
            return true;
        }

        List<LogicProblem> FindProblems()
        {
            return Logic.Check(cfg.Steps, Logic.ParseVars(cfg.Vars0).Keys.ToList());
        }

        void ShowProblems()
        {
            using (var f = new ProblemsForm())
            {
                f.Find = FindProblems;
                f.ShowStep = i => { if (i >= 0 && i < cfg.Steps.Count) { stepList.ScrollTo(i); stepList.SetSelection(new List<int> { i }); } };
                f.ApplyFix = p =>
                {
                    if (p.Apply == null) return;
                    var l = cfg.Steps.ToList();
                    p.Apply(l);
                    if (l.Count > 500) { Flash("That would go over 500 steps"); return; }
                    ApplyStepOrder(l);
                };
                f.Rebuild();
                f.ShowDialog(this);
            }
        }

        void TurnJumpsIntoBlocks()
        {
            var l = cfg.Steps.ToList();
            int n = Logic.ConvertJumps(l);
            if (n == 0) { Flash("No old jumps could be turned into blocks (they cross each other or jump into the middle of something)"); return; }
            ApplyStepOrder(l);
            Flash(n + (n == 1 ? " jump" : " jumps") + " turned into blocks. Ctrl+Z undoes it.");
        }

        // ---------------- moving blocks ----------------

        /// <summary>Moving a block's header moves the whole block. True when it handled the move.</summary>
        bool MoveBlock(int from, int to)
        {
            var st = cfg.Steps;
            var sh = Logic.Build(st);
            if (!sh.IsOpener(from)) return false;
            int e = Math.Min(sh.N - 1, sh.End[from]);
            if (to >= from && to <= e) return true;   // inside itself: nothing to do
            var list = st.ToList();
            var blk = list.GetRange(from, e - from + 1);
            list.RemoveRange(from, blk.Count);
            int at = to > e ? to - blk.Count + 1 : to;
            list.InsertRange(Math.Max(0, Math.Min(list.Count, at)), blk);
            ApplyStepOrder(list, new[] { blk[0] });
            KeepPicked(blk[0]);
            return true;
        }
    }
}
