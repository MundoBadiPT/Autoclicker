using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// A point's (or a group's) options: its name, when it plays, waits, every N rounds, chance, its own clock, following
    /// its picture, and rules about a color. With several rows picked, the options go to all of them.
    /// Rows that don't matter right now are hidden, so the box stays short.
    /// </summary>
    class PointOptionsForm : Form
    {
        /// <summary>A line of the box: its controls, how high it is, and when it shows.</summary>
        class Line { public readonly List<Control> Parts = new List<Control>(); public int H = 44; public Func<bool> On; }

        public readonly ClickPoint P;
        readonly bool many;
        readonly InputBox name;
        readonly Stepper waitMin, waitMax, every, clock, chance, spread, hold, tol, limit, times, findWait;
        readonly Segmented when, play, find, findMiss, colorMode, colorMiss;
        readonly Panel swatch;
        readonly TextLabel hex, eye;
        readonly PillButton readBtn, holdKey, cancel, ok;
        readonly List<Line> lines = new List<Line>();
        readonly ToolTip tips = new ToolTip();
        Line line;
        const int W = 600, Lx = 24, Cx = 176, Cw = W - 24 - Cx;
        static readonly int[] FindPx = { 0, 60, 300, -1 };

        /// <summary>inGroup: it's in a group, and the group says when it plays.</summary>
        public PointOptionsForm(ClickPoint p, string title, bool manyPoints, bool inGroup = false)
        {
            P = p.Clone();
            many = manyPoints;
            Text = "Point options";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near }, Lx, 18, W - 48, 28);
            if (many) Put(new TextLabel { Text = "These options go to every picked row.", TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Near }, Lx, 42, W - 48, 20);

            bool group = p.IsGroup;
            if (!many)
            {
                Row("Name", null);
                name = Add(new InputBox { Placeholder = group ? "Like Farm or Sell" : "Like Sell button or Open bag" }, Cx, Cw);
                name.BackColor = Theme.Card;
                name.Box.Text = p.Name ?? "";
                name.Box.MaxLength = 24;
            }
            if (!inGroup)
            {
                Row("Plays", "When it plays in a run");
                when = Add(new Segmented("In its turn", "At the start", "At the end", "Alongside") { FontPx = 11f }, Cx, Cw);
                when.Tooltips = new[] { "Every round, in the order of the list", "Once, before the first round. Like opening a menu.",
                                        "Once, when the rounds or the time are up. Like selling everything. Not when you stop the run yourself.",
                                        "Over and over, at the same time as the rest, with its own waits. Like clicking a target while a rotation of keys goes on." };
                when.SelectedIndex = Math.Max(0, Math.Min(3, p.When));
            }
            if (group)
            {
                Row("Its points", "How the group plays its points each time");
                play = Add(new Segmented("All", "Shuffled", "One at random", "Take turns") { FontPx = 11f }, Cx, Cw);
                play.Tooltips = new[] { "All of them, top to bottom", "All of them, in a new random order every time", "Picks one of them every time", "The first one, next time the second one, and so on" };
                play.SelectedIndex = Math.Max(0, Math.Min(3, p.Play));

                Row("Plays (times)", "How many times the group plays its points each round");
                line.On = () => !Repeats;
                times = Add(Num(1, 1000, v => v < 10 ? 1 : v < 100 ? 5 : 50), Cx, 142);
                times.Value = Math.Max(1, p.Times);
                Hint("each round", Cx + 152);

                Row("Pause after (ms)", null);
                waitMin = Add(Num(0, 3600000, WaitStep), Cx, 142);
                waitMin.Value = p.ExtraMs;
            }
            else
            {
                Row("Wait after (ms)", "The wait after this point. Set \"up to\" higher for a random wait each time.");
                waitMin = Add(Num(0, 3600000, WaitStep), Cx, 142);
                waitMin.Value = p.ExtraMs;
                Add(new TextLabel { Text = "up to", Color = Theme.Muted, Align = StringAlignment.Center }, Cx + 142, 56);
                waitMax = Add(Num(0, 3600000, WaitStep), Cx + 198, 142);
                waitMax.Value = Math.Max(p.ExtraMs, p.WaitMax);
                tips.SetToolTip(waitMax, "Higher than the first number: each wait is a random time between the two. The same: always that wait.");
            }

            Row("Every N rounds", "Only plays on rounds N, 2N, 3N... (1 = every round). Like selling every 10 rounds.");
            every = Add(Num(1, 10000, v => v < 10 ? 1 : v < 100 ? 5 : 50), Cx, 142);
            every.Value = Math.Max(1, p.Every);
            var cl = Add(new TextLabel { Text = "Chance %", Color = Theme.Text, Align = StringAlignment.Far }, Cx + 146, 100);
            chance = Add(Num(1, 100, v => 5), Cx + 256, 142);
            chance.Value = Math.Max(1, Math.Min(100, p.Chance));
            foreach (Control c in new Control[] { cl, chance }) tips.SetToolTip(c, "Only plays this % of the time. 100 = always.");

            Row("Own clock (s)", "Plays at the start, then once every so many seconds, however short a round is. Like selling every 5 minutes. 0 = off.");
            clock = Add(Num(0, 86400, v => v < 10 ? 1 : v < 60 ? 5 : v < 600 ? 30 : 300), Cx, 142);
            clock.Value = Math.Max(0, p.EverySec);
            Hint("0 = off, 60 = once a minute", Cx + 152);

            if (group)
            {
                Row("Holds a key", "Keeps a key down the whole time the group plays, like Shift or W");
                holdKey = Add(new PillButton { FontPx = 12f }, Cx, 142);
                holdKey.Pressed += (s, e) => ShowHoldMenu();
                Hint("down while it plays", Cx + 152);
                ShowHold();
            }
            else
            {
                if (p.HasSpot)
                {
                    Row("Spread (px)", "Clicks a random spot up to this far from the point, every time (0 = the exact spot)");
                    spread = Add(Num(0, 500, v => v < 10 ? 1 : 5), Cx, 142);
                    spread.Value = p.Spread;
                    Hint("0 = the exact spot", Cx + 152);
                }
                if (p.Kind == 2 || (p.Kind < 2 && p.Style == 2))
                {
                    Row(p.Kind == 2 ? "Drag takes (ms)" : "Hold (ms)", null);
                    hold = Add(Num(10, 600000, v => v < 100 ? 10 : v < 1000 ? 50 : 500), Cx, 142);
                    hold.Value = p.HoldMs;
                }
                if (p.HasSpot)
                {
                    Split();
                    Row("Follow its picture", "Looks for the point's little picture first and clicks it where it is now. For buttons that move.");
                    find = Add(new Segmented("Off", "Close by", "Further", "Anywhere") { FontPx = 11f }, Cx, Cw);
                    find.Tooltips = new[] { "Always clicks its spot", "Looks up to 60 px around its spot", "Looks up to 300 px around its spot", "Looks on the whole screen" };
                    find.SelectedIndex = p.Find == 0 ? 0 : p.Find < 0 ? 3 : p.Find <= 60 ? 1 : 2;
                    find.Changed += (s, e) => { if (find.SelectedIndex > 0 && !many) NeedPicture(); Arrange(); };

                    Row("Look for up to (s)", "How long it keeps looking. Good for buttons that take a moment to show up.");
                    line.On = () => find.SelectedIndex > 0;
                    findWait = Add(new Stepper { Decimals = 1, StepFn = v => v < 5 ? 0.5 : v < 30 ? 1 : 5 }, Cx, 142);
                    findWait.SetRange(0, 3600);
                    findWait.Value = p.FindWait / 1000.0;
                    findMiss = Add(new Segmented("Not there: skip", "Click old spot") { FontPx = 11f }, Cx + 152, Cw - 152);
                    findMiss.SelectedIndex = p.FindMiss == 1 ? 1 : 0;
                }
            }

            // a rule about a color
            Split();
            Row("Color rule", group ? "Plays the group until a color shows up somewhere, or only when it does" : "Waits for a color, or only plays when it's there. Good for buttons that light up and bars that fill.");
            colorMode = Add(new Segmented(group ? new[] { "Off", "Until it shows", "Till it's gone", "Only if", "Not if" } : new[] { "Off", "Wait for it", "Till it's gone", "Only if", "Not if" }) { FontPx = 11f }, Cx, Cw);
            colorMode.Tooltips = group
                ? new[] { "No rule", "Plays again and again until the spot is this color", "Plays again and again until the spot isn't this color any more", "Plays only when the spot is this color at that moment", "Plays only when the spot isn't this color at that moment" }
                : new[] { "No rule", "Waits until the spot is this color", "Waits until the spot isn't this color any more", "Plays only when the spot is this color at that moment", "Plays only when the spot isn't this color at that moment" };
            colorMode.SelectedIndex = Math.Max(0, Math.Min(4, p.ColorMode));
            colorMode.Changed += (s, e) => Arrange();

            Row("Color", null);
            line.On = () => colorMode.SelectedIndex > 0;
            swatch = Add(new Panel(), Cx, 30);
            swatch.BackColor = Color.FromArgb(255, Color.FromArgb(p.Color));
            hex = Add(new TextLabel { TextFont = Theme.F(12f, true), Align = StringAlignment.Near }, Cx + 38, 76);
            readBtn = Add(new PillButton { Text = "Pick it on screen", Icon = "crosshair", FontPx = 12f }, Cx + 114, 158);
            tips.SetToolTip(readBtn, "Click the spot to watch. Its color now is the one to look for.");
            readBtn.Pressed += (s, e) => PickColor();
            Add(new TextLabel { Text = "\u00b1", Color = Theme.Muted, Align = StringAlignment.Center }, Cx + 276, 20);
            tol = Add(Num(0, 255, v => 4), Cx + 298, Cw - 298);
            tol.Value = p.ColorTol;
            tips.SetToolTip(tol, "How close a color counts as the same (0 = exact)");

            Row("At", "The spot it watches");
            line.H = 32;
            line.On = () => colorMode.SelectedIndex > 0;
            eye = Add(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near }, Cx, Cw);

            Row("Give up after (s)", "0 = never");
            line.On = () => colorMode.SelectedIndex == 1 || colorMode.SelectedIndex == 2;
            limit = Add(new Stepper { Decimals = 1, StepFn = v => v < 5 ? 0.5 : v < 30 ? 1 : 5 }, Cx, 104);
            limit.SetRange(0, 3600);
            limit.Value = p.ColorWait / 1000.0;
            colorMiss = Add(new Segmented(group ? new[] { "Go on", "New round", "Stop" } : new[] { "Skip it", "Anyway", "New round", "Stop" }) { FontPx = 11f }, Cx + 112, Cw - 112);
            colorMiss.SelectedIndex = group ? (p.ColorMiss == 3 ? 1 : p.ColorMiss == 2 ? 2 : 0) : p.ColorMiss == 3 ? 2 : p.ColorMiss == 2 ? 3 : Math.Max(0, Math.Min(1, p.ColorMiss));
            colorMiss.Tooltips = group ? new[] { "Go on with what's next", "Leave the rest and start the next round", "Stop the run" }
                                       : new[] { "Skip this point this time", "Do it anyway", "Leave the rest and start the next round", "Stop the run" };

            cancel = Put(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 220, 0, 104, 38);
            ok = Put(new PillButton { Text = "Save", Primary = true, FontPx = 13f }, W - 24 - 108, 0, 108, 38);
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            ok.Pressed += (s, e) => Save();
            ShowEye();
            Arrange();
        }

        /// <summary>A group that plays until a color: how many times doesn't count then.</summary>
        bool Repeats { get { return P.IsGroup && colorMode != null && (colorMode.SelectedIndex == 1 || colorMode.SelectedIndex == 2); } }

        // ---- the lines ----

        void Row(string label, string tip)
        {
            lines.Add(line = new Line());
            var l = Add(new TextLabel { Text = label, Align = StringAlignment.Near }, Lx, Cx - Lx - 8);
            if (tip != null) tips.SetToolTip(l, tip);
        }

        void Split()
        {
            lines.Add(line = new Line { H = 12 });
            Add(new Rule(), Lx, W - 48);
        }

        T Add<T>(T c, float x, float w) where T : Control
        {
            Put(c, x, 0, w, c is Rule ? 1 : c is Panel ? 30 : 34);
            line.Parts.Add(c);
            return c;
        }

        void Hint(string t, float x) { Add(new TextLabel { Text = t, TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Near }, x, W - 24 - x); }

        static Stepper Num(double min, double max, Func<double, double> step)
        {
            var s = new Stepper { Decimals = 0, StepFn = step };
            s.SetRange(min, max);
            return s;
        }

        /// <summary>Shows the lines that count now, one under the other, and fits the box to them.</summary>
        void Arrange()
        {
            if (ok == null) return;   // still being made
            SuspendLayout();
            float y = many ? 72 : 58;
            foreach (var l in lines)
            {
                bool on = l.On == null || l.On();
                foreach (var c in l.Parts)
                {
                    c.Visible = on;
                    c.Top = Theme.S(y + (c is Panel ? 2 : c is Rule ? 2 : l.H < 40 && l.H > 12 ? -4 : 0));
                }
                if (on) y += l.H;
            }
            int h = (int)y + 62;
            var mid = new Point(Left + Width / 2, Top + Height / 2);
            ClientSize = new Size(Theme.S(W), Theme.S(h));
            cancel.Top = ok.Top = Theme.S(h - 52);
            if (Visible)
            {
                var r = Screen.FromPoint(mid).WorkingArea;
                Top = Math.Max(r.Top, Math.Min(r.Bottom - Height, Top));
            }
            ResumeLayout();
            Invalidate();
        }

        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }

        static double WaitStep(double v) { return v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 1000; }

        static string Hex(int c) { return "#" + (c & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture); }

        // ---- the held key ----

        void ShowHold() { holdKey.Text = P.Holds ? SeqModel.HoldText(P) : "None"; holdKey.Primary = P.Holds; holdKey.Invalidate(); }

        void ShowHoldMenu()
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            Action<string, int, int> item = (t, vk, mods) => m.Items.Add(new ToolStripMenuItem(t, null, (s, e) => { P.Vk = vk; P.Mods = mods; ShowHold(); }) { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) });
            item("None", 0, 0);
            item("Shift", 0, 2);
            item("Ctrl", 0, 1);
            item("Alt", 0, 4);
            m.Items.Add(new ToolStripMenuItem("Another key...", null, (s, e) => BeginInvoke(new Action(() =>
            {
                using (var f = new KeyAskForm("It stays down while the group plays."))
                    if (f.ShowDialog(this) == DialogResult.OK && f.Vk > 0) { P.Vk = f.Vk; P.Mods = f.Mods; ShowHold(); }
            }))) { Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5)) });
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(holdKey, new Point(0, holdKey.Height));
        }

        // ---- the screen: a color, a picture ----

        void ShowEye()
        {
            hex.Text = Hex(P.Color);
            hex.Invalidate();
            swatch.BackColor = Color.FromArgb(255, Color.FromArgb(P.Color));
            var at = P.Eye;
            bool own = P.HasSpot && !P.EyeOn, none = !P.HasSpot && at.X == 0 && at.Y == 0;
            eye.Text = none ? "Pick the spot to watch first" : own ? "Its own spot (" + at.X + ", " + at.Y + ")" : at.X + ", " + at.Y;
            eye.Invalidate();
        }

        /// <summary>Hides this box and the window behind it, does something with the screen, and brings them back.</summary>
        void OnScreen(Action act)
        {
            var hidden = new List<Form>();
            Hide();
            foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) if (f != this && f.Visible && (f == Owner || f is SeqEditorForm)) { f.Hide(); hidden.Add(f); }
            Application.DoEvents();
            Thread.Sleep(250);
            try { act(); }
            finally
            {
                foreach (var f in hidden) f.Show();
                Show();
                Activate();
            }
        }

        /// <summary>Click the spot to watch: right at the point means the point's own spot.</summary>
        void PickColor()
        {
            OnScreen(() =>
            {
                var picked = PickOverlay.Pick("Click the spot to watch, while it has the color to look for.     Esc to cancel", P.HasSpot ? new List<Point> { new Point(P.X, P.Y) } : null);
                if (!picked.HasValue) return;
                Thread.Sleep(120);
                var at = picked.Value;
                int c = ClickEngine.ReadPixel(at.X, at.Y);
                if (c < 0) return;
                P.Color = c;
                if (P.IsGroup) { P.EyeX = at.X; P.EyeY = at.Y; }
                else if (P.HasSpot)
                {
                    P.EyeOn = Math.Abs(at.X - P.X) + Math.Abs(at.Y - P.Y) > 6;
                    if (P.EyeOn) { P.EyeX = at.X; P.EyeY = at.Y; }
                }
                else { P.X = at.X; P.Y = at.Y; P.EyeOn = false; }
                if (colorMode.SelectedIndex == 0) colorMode.SelectedIndex = 1;
            });
            ShowEye();
            Arrange();
        }

        /// <summary>A point that follows its picture needs one with something to see in it.</summary>
        void NeedPicture()
        {
            if (PointPics.LookFor(P.Pic) != null) return;
            string id = "";
            OnScreen(() => id = PointPics.Capture(new Point(P.X, P.Y)));
            if (PointPics.LookFor(id) != null) { P.Pic = id; return; }
            find.SelectedIndex = 0;
            MessageBox.Show(this, "Around this spot it's all one color, so there's nothing to look for.\n\nMove the point onto the button's text or icon first, then try again.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void Save()
        {
            foreach (var s in new[] { waitMin, waitMax, every, clock, chance, spread, hold, tol, limit, times, findWait }) if (s != null) s.Commit();
            if (name != null) P.Name = name.Box.Text.Trim().Length > 24 ? name.Box.Text.Trim().Substring(0, 24) : name.Box.Text.Trim();
            if (when != null) P.When = when.SelectedIndex;
            if (play != null) P.Play = play.SelectedIndex;
            if (times != null) P.Times = (int)times.Value;
            P.ExtraMs = (int)waitMin.Value;
            P.WaitMax = waitMax != null && waitMax.Value > waitMin.Value ? (int)waitMax.Value : 0;
            P.Every = (int)every.Value;
            P.EverySec = (int)clock.Value;
            P.Chance = (int)chance.Value;
            if (spread != null) P.Spread = (int)spread.Value;
            if (hold != null) P.HoldMs = (int)hold.Value;
            if (find != null)
            {
                P.Find = FindPx[find.SelectedIndex];
                P.FindWait = (int)Math.Round(findWait.Value * 1000);
                P.FindMiss = findMiss.SelectedIndex;
            }
            P.ColorMode = colorMode.SelectedIndex;
            P.ColorTol = (int)tol.Value;
            P.ColorWait = (int)Math.Round(limit.Value * 1000);
            P.ColorMiss = P.IsGroup ? new[] { 0, 3, 2 }[colorMiss.SelectedIndex] : new[] { 0, 1, 3, 2 }[colorMiss.SelectedIndex];
            if (P.ColorMode > 0 && !P.HasSpot && !many && P.Eye.X == 0 && P.Eye.Y == 0) { PickColor(); return; }   // it needs a spot to watch
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == Keys.Enter && !(ActiveControl is TextBoxBase && ((TextBoxBase)ActiveControl).Multiline)) { Save(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            if (c.BackColor != Theme.Card && !(c is Panel)) c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        /// <summary>A thin line between parts.</summary>
        class Rule : Control
        {
            protected override void OnPaint(PaintEventArgs e) { using (var b = new SolidBrush(Theme.Line)) e.Graphics.FillRectangle(b, ClientRectangle); }
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); if (name != null) { name.Box.Focus(); name.Box.SelectAll(); } }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}

namespace AC
{
    /// <summary>"Press the key": catches one key with Ctrl / Shift / Alt / Win held. Esc cancels.</summary>
    class KeyAskForm : Form
    {
        public int Vk { get; private set; }
        public int Mods { get; private set; }
        const int W = 400, H = 170;

        public KeyAskForm(string what)
        {
            Text = "Press a key";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            Add(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Press the key", Align = StringAlignment.Near }, 24, 20, W - 48, 28);
            Add(new TextLabel { Text = what + " Hold Ctrl, Shift or Alt with it for a combo. Esc cancels.", TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 24, 56, W - 48, 50);
            var cancel = Add(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 104, H - 52, 104, 38);
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        }

        T Add<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var k = keyData & Keys.KeyCode;
            if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin || k == Keys.None) return true;
            Vk = (int)k;
            Mods = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Shift) != 0 ? 2 : 0) | ((keyData & Keys.Alt) != 0 ? 4 : 0);
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); Focus(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
