using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The Variables window: every variable of the macro with its start value (editable), its value right now
    /// while it plays, and the steps that use it. Below: the built-in values and the last decisions the blocks made.
    /// Stays open next to the app (not modal).
    /// </summary>
    class VarsForm : Form
    {
        public Func<IList<MacroStep>> Steps;
        public Func<string> StartText;
        public Action<string> SaveStart;
        public Action<int> ShowStep;

        const int W = 520, RowH = 34;
        readonly Panel table;
        readonly TextLabel title, sub, live, decided;
        readonly PillButton addBtn, clearBtn, closeBtn;
        readonly List<Tuple<string, TextLabel>> nowLabels = new List<Tuple<string, TextLabel>>();
        int lastDecisions = -1;

        public VarsForm()
        {
            Text = "Variables";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(600));

            title = Add(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Variables", Align = StringAlignment.Near }, 20, 14, 300, 26);
            sub = Add(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Near, Wrap = true,
                Text = "Start values are set each time the macro starts. Use them in checks (hp < 30), Set steps and Type ({hp})." }, 20, 42, W - 90, 34);
            closeBtn = Add(new PillButton { Icon = "x" }, W - 20 - 40, 12, 40, 32);
            closeBtn.Pressed += (s, e) => Hide();

            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "NAME" }, 20, 80, 120, 18);
            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "START" }, 150, 80, 100, 18);
            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "NOW" }, 256, 80, 90, 18);
            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "USED IN STEPS" }, 350, 80, 150, 18);
            table = Add(new Panel { AutoScroll = true }, 16, 100, W - 32, 230);

            addBtn = Add(new PillButton { Text = "+ New variable", FontPx = 12f }, 20, 338, 150, 34);
            clearBtn = Add(new PillButton { Text = "Clear start values", FontPx = 12f }, 176, 338, 160, 34);
            addBtn.Pressed += (s, e) => NewVar();
            clearBtn.Pressed += (s, e) => { if (SaveStart != null) SaveStart(""); Rebuild(); };

            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "BUILT-IN VALUES  (always there, no need to set them)" }, 20, 384, W - 40, 18);
            live = Add(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Text, Align = StringAlignment.Near, VAlign = StringAlignment.Near, Wrap = true }, 20, 404, W - 40, 70);
            Add(new TextLabel { TextFont = Theme.F(10f, true), Color = Theme.Faint, Text = "LAST DECISIONS  (newest first, while it plays)" }, 20, 480, W - 40, 18);
            decided = Add(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Muted, Align = StringAlignment.Near, VAlign = StringAlignment.Near, Wrap = true }, 20, 500, W - 40, 90);
        }

        T Add<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        T TAdd<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            table.Controls.Add(c);
            return c;
        }

        Dictionary<string, double> Start() { return Logic.ParseVars(StartText != null ? StartText() : ""); }

        /// <summary>The list of variables again (after the macro changed).</summary>
        public void Rebuild()
        {
            if (Steps == null) return;
            table.SuspendLayout();
            foreach (Control c in table.Controls.Cast<Control>().ToList()) { table.Controls.Remove(c); c.Dispose(); }
            nowLabels.Clear();
            var uses = Logic.VarUses(Steps());
            var start = Start();
            var names = uses.Keys.Concat(start.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            int y = 0;
            if (names.Count == 0)
                TAdd(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true, Align = StringAlignment.Near,
                    Text = "No variables yet. Add one here, or use a Set step (gold = gold + 10) or Read number." }, 4, 4, W - 50, 44);
            foreach (var n in names)
            {
                string nn = n;
                TAdd(new TextLabel { TextFont = Theme.F(12.5f, true), Text = n, Align = StringAlignment.Near }, 4, y, 128, RowH);
                var box = TAdd(new InputBox { Placeholder = "0" }, 134, y + 2, 96, RowH - 4);
                box.Box.Font = Theme.F(12f);
                double sv;
                box.Box.Text = start.TryGetValue(n, out sv) ? Vars.Show(sv) : "";
                box.Box.Leave += (s, e) => SetStart(nn, box.Box.Text);
                box.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { SetStart(nn, box.Box.Text); e.Handled = e.SuppressKeyPress = true; } };
                var now = TAdd(new TextLabel { TextFont = Theme.F(12.5f, true), Color = Theme.Accent2, Text = "–", Align = StringAlignment.Near }, 240, y, 90, RowH);
                nowLabels.Add(Tuple.Create(n, now));
                List<int> where;
                string used = uses.TryGetValue(n, out where) ? string.Join(", ", where.Take(8).Select(i => (i + 1).ToString())) + (where.Count > 8 ? "..." : "") : "not used yet";
                var u = TAdd(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Text = used, Align = StringAlignment.Near, IsLink = where != null && where.Count > 0 }, 334, y, W - 32 - 340, RowH);
                if (where != null && where.Count > 0) u.Click += (s, e) => { if (ShowStep != null) ShowStep(where[0]); };
                y += RowH + 2;
            }
            table.ResumeLayout();
            Tick(ClickEngine.IsRunning);
        }

        void SetStart(string name, string text)
        {
            var d = Start();
            text = (text ?? "").Trim();
            double v;
            if (text.Length == 0) d.Remove(name);
            else if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) d[name] = v;
            else return;
            if (SaveStart != null) SaveStart(Logic.VarsText(d));
        }

        void NewVar()
        {
            string n = PromptForm.Ask(this, "New variable", "A name (letters, digits and _), like hp or gold", "");
            if (n == null) return;
            n = n.Trim();
            if (!Vars.IsName(n) || Logic.IsBuiltIn(n)) { sub.Text = "\"" + n + "\" can't be a name. Use letters, digits and _ (and not a built-in name)."; sub.Color = Theme.Danger1; sub.Invalidate(); return; }
            var d = Start();
            if (!d.ContainsKey(n)) d[n] = 0;
            if (SaveStart != null) SaveStart(Logic.VarsText(d));
            Rebuild();
        }

        /// <summary>Live values (called by the main window's timer).</summary>
        public void Tick(bool running)
        {
            var now = running ? ClickEngine.VarsNow : new Dictionary<string, double>();
            foreach (var t in nowLabels)
            {
                double v;
                string s = now.TryGetValue(t.Item1, out v) ? Vars.Show(v) : "–";
                if (t.Item2.Text != s) { t.Item2.Text = s; t.Item2.Invalidate(); }
            }
            var p = Cursor.Position;
            var dt = DateTime.Now;
            string b = "round  " + (running ? (ClickEngine.Rounds + 1).ToString() : "–") + "      lap  (the loop's lap)      seconds / minutes  (since Start)\n"
                     + "hour  " + dt.Hour + "      minute  " + dt.Minute + "      mouse_x  " + p.X + "      mouse_y  " + p.Y + "\n"
                     + "found_x / found_y  (where the last picture was found)      random  (0 to 99)";
            if (live.Text != b) { live.Text = b; live.Invalidate(); }
            var dec = ClickEngine.Decisions;
            int h = dec.Length == 0 ? 0 : dec[0].GetHashCode() ^ dec.Length;
            if (h != lastDecisions)
            {
                lastDecisions = h;
                decided.Text = dec.Length == 0 ? "Nothing yet. Play the macro and its If, Loop and Choose blocks say here what they did." : string.Join("\n", dec.Take(5));
                decided.Invalidate();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>Builds a Set step from dropdowns: [variable] [add / take away / set to ...] [value]. "Type it" keeps the old text box.</summary>
    class SetBuilder : Form
    {
        public string Result { get; private set; }
        public IList<string> VarNames = new List<string>();
        readonly InputBox nameBox, valueBox;
        readonly PillButton nameMenu, opBtn, valueMenu, okBtn, cancelBtn;
        readonly TextLabel reads;
        int op;
        static readonly string[] OpText = { "=", "+=", "-=", "*=", "/=", "++", "--" };
        static readonly string[] OpNames = { "set to", "add", "take away", "times", "divide by", "add 1", "take away 1" };
        const int W = 560;

        public SetBuilder(string title, string text, IList<string> names)
        {
            VarNames = names ?? new List<string>();
            Text = title;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(206));

            Add(new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            nameBox = Add(new InputBox { Placeholder = "gold" }, 24, 60, 130, 38);
            nameMenu = Add(new PillButton { Text = "▾", FontPx = 12f }, 156, 60, 30, 38);
            opBtn = Add(new PillButton { Text = "", FontPx = 12.5f, Primary = true }, 192, 60, 140, 38);
            valueBox = Add(new InputBox { Placeholder = "10" }, 338, 60, 164, 38);
            valueMenu = Add(new PillButton { Text = "▾", FontPx = 12f }, 504, 60, 32, 38);
            nameBox.Box.Font = valueBox.Box.Font = Theme.F(13f);
            reads = Add(new TextLabel { TextFont = Theme.F(12.5f, true), Align = StringAlignment.Near, Wrap = true }, 24, 106, W - 48, 40);
            cancelBtn = Add(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 228, 152, 110, 40);
            okBtn = Add(new PillButton { Text = "OK", Primary = true, FontPx = 13f }, W - 24 - 114, 152, 114, 40);

            nameMenu.Pressed += (s, e) => NameMenu(nameMenu, n => nameBox.Box.Text = n, true);
            valueMenu.Pressed += (s, e) => NameMenu(valueMenu, n => { valueBox.Box.Text = valueBox.Box.Text.Trim().Length == 0 ? n : valueBox.Box.Text.TrimEnd() + " + " + n; }, false);
            opBtn.Pressed += (s, e) => OpMenu();
            nameBox.Box.TextChanged += (s, e) => Update2();
            valueBox.Box.TextChanged += (s, e) => Update2();
            okBtn.Pressed += (s, e) => Finish();
            cancelBtn.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            // read the old text back into the boxes
            text = (text ?? "").Trim();
            op = 0;
            int at = -1;
            for (int k = 0; k < OpText.Length; k++)
            {
                int i = text.IndexOf(OpText[k], StringComparison.Ordinal);
                if (i > 0 && (at < 0 || i < at || (i == at && OpText[k].Length > OpText[op].Length))) { at = i; op = k; }
            }
            if (at > 0) { nameBox.Box.Text = text.Substring(0, at).Trim(); valueBox.Box.Text = text.Substring(at + OpText[op].Length).Trim(); }
            else nameBox.Box.Text = VarNames.FirstOrDefault() ?? "gold";
            Update2();
        }

        T Add<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        string Current
        {
            get
            {
                string n = nameBox.Box.Text.Trim();
                return op >= 5 ? n + OpText[op] : n + " " + OpText[op] + " " + valueBox.Box.Text.Trim();
            }
        }

        void Update2()
        {
            opBtn.Text = OpNames[op] + "  ▾";
            opBtn.Invalidate();
            valueBox.Visible = valueMenu.Visible = op < 5;
            string n = nameBox.Box.Text.Trim(), v = valueBox.Box.Text.Trim();
            string nm; Func<Func<string, double>, double> f; string err;
            if (!Vars.TryParseSet(Current, out nm, out f, out err)) { reads.Text = err; reads.Color = Theme.Danger1; }
            else
            {
                switch (op)
                {
                    case 0: reads.Text = "Sets " + n + " to " + v; break;
                    case 1: reads.Text = "Adds " + v + " to " + n; break;
                    case 2: reads.Text = "Takes " + v + " away from " + n; break;
                    case 3: reads.Text = "Multiplies " + n + " by " + v; break;
                    case 4: reads.Text = "Divides " + n + " by " + v; break;
                    case 5: reads.Text = "Adds 1 to " + n; break;
                    default: reads.Text = "Takes 1 away from " + n; break;
                }
                reads.Color = Theme.Text;
            }
            reads.Invalidate();
        }

        void OpMenu()
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            for (int k = 0; k < OpText.Length; k++)
            {
                int kk = k;
                var it = new ToolStripMenuItem(OpNames[k] + "     " + OpText[k]) { Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(6), Theme.S(4)) };
                if (k == op) it.Font = Theme.F(12.5f, true);
                it.Click += (s, e) => { op = kk; Update2(); };
                m.Items.Add(it);
            }
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(opBtn, new Point(0, opBtn.Height));
        }

        void NameMenu(Control anchor, Action<string> picked, bool own)
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            foreach (var n in VarNames.Take(20))
            {
                string nn = n;
                var it = new ToolStripMenuItem(n) { Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(6), Theme.S(4)) };
                it.Click += (s, e) => picked(nn);
                m.Items.Add(it);
            }
            if (!own)
            {
                if (VarNames.Count > 0) m.Items.Add(new ToolStripSeparator());
                foreach (var n in new[] { "random(1, 6)", "round", "lap", "seconds", "mouse_x", "mouse_y", "hour" })
                {
                    string nn = n;
                    var it = new ToolStripMenuItem(n) { Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(6), Theme.S(4)) };
                    it.Click += (s, e) => picked(nn);
                    m.Items.Add(it);
                }
            }
            if (m.Items.Count == 0) m.Items.Add(new ToolStripMenuItem("No variables yet: type a name") { Enabled = false });
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        void Finish()
        {
            string nm; Func<Func<string, double>, double> f; string err;
            if (!Vars.TryParseSet(Current, out nm, out f, out err)) { reads.Text = err; reads.Color = Theme.Danger1; reads.Invalidate(); return; }
            Result = Current;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Enter) { Finish(); e.Handled = e.SuppressKeyPress = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); valueBox.Box.Focus(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>The problem check: a list of what could go wrong, each with a Fix button when there's a quick fix.</summary>
    class ProblemsForm : Form
    {
        public Func<List<LogicProblem>> Find;
        public Action<LogicProblem> ApplyFix;
        public Action<int> ShowStep;
        readonly Panel list;
        readonly TextLabel sub;
        const int W = 560;

        public ProblemsForm()
        {
            Text = "Check for problems";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(440));
            Add(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Check for problems", Align = StringAlignment.Near }, 24, 18, 360, 26);
            sub = Add(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Align = StringAlignment.Near, Wrap = true }, 24, 46, W - 48, 22);
            list = Add(new Panel { AutoScroll = true }, 16, 76, W - 32, 300);
            var close = Add(new PillButton { Text = "Done", Primary = true, FontPx = 13f }, W - 24 - 114, 386, 114, 40);
            close.Pressed += (s, e) => Close();
        }

        T Add<T>(T c, int x, int y, int w, int h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        public void Rebuild()
        {
            foreach (Control c in list.Controls.Cast<Control>().ToList()) { list.Controls.Remove(c); c.Dispose(); }
            var ps = Find != null ? Find() : new List<LogicProblem>();
            int errs = ps.Count(p => p.Error);
            sub.Text = ps.Count == 0 ? "All good. Nothing to fix." : errs > 0 ? errs + (errs == 1 ? " problem stops" : " problems stop") + " the macro from running as it reads. " + (ps.Count - errs) + " more to look at."
                                                                 : ps.Count + (ps.Count == 1 ? " thing" : " things") + " to look at. The macro still runs.";
            sub.Color = errs > 0 ? Theme.Danger1 : Theme.Muted;
            sub.Invalidate();
            int y = 0;
            foreach (var p in ps.Take(40))
            {
                var pp = p;
                int fixW = p.Apply != null && p.Fix.Length > 0 ? 150 : 0;
                var dot = new TextLabel { TextFont = Theme.F(12f, true), Text = p.Error ? "■" : "□", Color = p.Error ? Theme.Danger1 : Theme.Accent2, Align = StringAlignment.Center };
                dot.Bounds = new Rectangle(0, Theme.S(y), Theme.S(22), Theme.S(44)); dot.BackColor = Theme.Bg; list.Controls.Add(dot);
                var t = new TextLabel { TextFont = Theme.F(12f), Text = p.Text, Wrap = true, Align = StringAlignment.Near, IsLink = p.Step >= 0 };
                t.Bounds = new Rectangle(Theme.S(24), Theme.S(y), Theme.S(W - 32 - 30 - fixW - 8), Theme.S(44)); t.BackColor = Theme.Bg; list.Controls.Add(t);
                if (p.Step >= 0) t.Click += (s, e) => { if (ShowStep != null) ShowStep(pp.Step); };
                if (fixW > 0)
                {
                    var b = new PillButton { Text = p.Fix, FontPx = 11.5f };
                    b.Bounds = new Rectangle(Theme.S(W - 32 - 20 - fixW), Theme.S(y + 4), Theme.S(fixW), Theme.S(36)); b.BackColor = Theme.Bg; list.Controls.Add(b);
                    b.Pressed += (s, e) => { if (ApplyFix != null) ApplyFix(pp); BeginInvoke(new Action(Rebuild)); };
                }
                y += 48;
            }
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
