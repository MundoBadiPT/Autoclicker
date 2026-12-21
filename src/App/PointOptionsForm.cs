using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// A point's (or a group's) options: name, a random wait, every N rounds, chance, spread, hold or drag time,
    /// and waiting for a color at its spot. With several points picked, the options go to all of them.
    /// </summary>
    class PointOptionsForm : Form
    {
        public readonly ClickPoint P;
        readonly InputBox name;
        readonly Stepper waitMin, waitMax, every, clock, chance, spread, hold, tol, limit, times;
        readonly Segmented colorMode, colorMiss;
        readonly Panel swatch;
        readonly TextLabel hex;
        readonly PillButton readBtn;
        readonly Control[] colorParts;
        readonly bool many;
        const int W = 540;
        int H;

        public PointOptionsForm(ClickPoint p, string title, bool manyPoints)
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

            float y = 20, lx = 24, cx = 172, cw = W - 24 - 172;
            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near }, lx, y, W - 48, 28);
            y += 44;
            if (many)
            {
                Put(new TextLabel { Text = "These options go to every picked row.", TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Near }, lx, y - 12, W - 48, 22);
                y += 14;
            }
            Func<string, string, TextLabel> label = (t, tipText) =>
            {
                var l = Put(new TextLabel { Text = t, Align = StringAlignment.Near }, lx, y, cx - lx - 8, 34);
                if (tipText != null) tips.SetToolTip(l, tipText);
                return l;
            };
            Func<double, double, Func<double, double>, Stepper> stepper = (mn, mx, fn) =>
            {
                var s = new Stepper { Decimals = 0, StepFn = fn };
                s.SetRange(mn, mx);
                return s;
            };

            if (!many)
            {
                label("Name", null);
                name = Put(new InputBox { Placeholder = p.IsGroup ? "Like Farm or Sell" : "Like Sell button or Open bag" }, cx, y, cw, 34);
                name.BackColor = Theme.Card;
                name.Box.Text = p.Name ?? "";
                name.Box.MaxLength = 24;
                y += 46;
            }

            if (p.IsGroup)
            {
                label("Plays (times)", "How many times the group plays its points each round");
                times = Put(stepper(1, 1000, v => v < 10 ? 1 : v < 100 ? 5 : 50), cx, y, 180, 34);
                times.Value = Math.Max(1, p.Times);
                Hint("each round", cx + 190, y);
                y += 46;
                label("Pause after (ms)", null);
                waitMin = Put(stepper(0, 3600000, WaitStep), cx, y, 180, 34);
                waitMin.Value = p.ExtraMs;
                y += 46;
            }
            else
            {
                label("Wait after (ms)", "The wait after this point. Set \"up to\" higher for a random wait each time.");
                waitMin = Put(stepper(0, 3600000, WaitStep), cx, y, 142, 34);
                waitMin.Value = p.ExtraMs;
                Put(new TextLabel { Text = "up to", Color = Theme.Muted, Align = StringAlignment.Center }, cx + 144, y, 52, 34);
                waitMax = Put(stepper(0, 3600000, WaitStep), cx + 198, y, cw - 198, 34);
                waitMax.Value = Math.Max(p.ExtraMs, p.WaitMax);
                tips.SetToolTip(waitMax, "Higher than the first number: each wait is a random time between the two. The same: always that wait.");
                y += 46;
            }

            label("Every N rounds", "Only plays on rounds N, 2N, 3N... (1 = every round). Like selling every 10 rounds.");
            every = Put(stepper(1, 10000, v => v < 10 ? 1 : v < 100 ? 5 : 50), cx, y, 180, 34);
            every.Value = Math.Max(1, p.Every);
            Hint("1 = every round", cx + 190, y);
            y += 46;

            label("Own clock (s)", "Plays at the start, then once every so many seconds, however short a round is. Like selling every 5 minutes. 0 = off.");
            clock = Put(new Stepper { Decimals = 0, StepFn = v => v < 10 ? 1 : v < 60 ? 5 : v < 600 ? 30 : 300 }, cx, y, 180, 34);
            clock.SetRange(0, 86400);
            clock.Value = Math.Max(0, p.EverySec);
            Hint("0 = off (every round)", cx + 190, y);
            y += 46;

            label("Chance (%)", "Only plays this % of the time. 100 = always.");
            chance = Put(stepper(1, 100, v => 5), cx, y, 180, 34);
            chance.Value = Math.Max(1, Math.Min(100, p.Chance));
            Hint("100 = always", cx + 190, y);
            y += 46;

            if (!p.IsGroup)
            {
                if (p.HasSpot)
                {
                    label("Spread (px)", "Clicks a random spot up to this far from the point, every time (0 = the exact spot)");
                    spread = Put(stepper(0, 500, v => v < 10 ? 1 : 5), cx, y, 180, 34);
                    spread.Value = p.Spread;
                    Hint("0 = the exact spot", cx + 190, y);
                    y += 46;
                }
                bool showHold = p.Kind == 2 || (p.Kind < 2 && p.Style == 2);
                if (showHold)
                {
                    label(p.Kind == 2 ? "Drag takes (ms)" : "Hold (ms)", null);
                    hold = Put(stepper(10, 600000, v => v < 100 ? 10 : v < 1000 ? 50 : 500), cx, y, 180, 34);
                    hold.Value = p.HoldMs;
                    y += 46;
                }

                // wait for a color at its spot
                Put(new Rule(), lx, y + 2, W - 48, 1);
                y += 12;
                label("Wait for color", "Before it clicks, wait until its spot shows a color (or until it changes). Good for buttons that light up.");
                colorMode = Put(new Segmented("Off", "Until it is", "Until it changes") { FontPx = 11.5f }, cx, y, cw, 34);
                colorMode.SelectedIndex = Math.Max(0, Math.Min(2, p.ColorMode));
                y += 46;
                var cl = label("Color", null);
                swatch = Put(new Panel(), cx, y + 2, 30, 30);
                swatch.BackColor = Color.FromArgb(255, Color.FromArgb(p.Color));
                hex = Put(new TextLabel { Text = Hex(p.Color), TextFont = Theme.F(12f, true), Align = StringAlignment.Near }, cx + 38, y, 84, 34);
                readBtn = Put(new PillButton { Text = !p.HasSpot ? "Pick a spot" : "Read it now", Icon = "crosshair", FontPx = 12f }, cx + 124, y, 140, 34);
                tips.SetToolTip(readBtn, !p.HasSpot ? "Click the spot to watch. Its color now is the one to wait for." : "Reads the color at the point's spot right now (this window hides for a moment)");
                readBtn.Pressed += (s, e) => ReadColor();
                var tl = Put(new TextLabel { Text = "±", Color = Theme.Muted, Align = StringAlignment.Center }, cx + 268, y, 20, 34);
                tol = Put(stepper(0, 255, v => 4), cx + 290, y, cw - 290, 34);
                tol.Value = p.ColorTol;
                tips.SetToolTip(tol, "How close a color counts as the same (0 = exact)");
                y += 46;
                var ll = label("Give up after (s)", "0 = wait forever");
                limit = Put(new Stepper { Decimals = 1, StepFn = v => v < 5 ? 0.5 : v < 30 ? 1 : 5 }, cx, y, 104, 34);
                limit.SetRange(0, 3600);
                limit.Value = p.ColorWait / 1000.0;
                colorMiss = Put(new Segmented("Skip it", p.HasSpot ? "Click anyway" : "Go on", "New round", "Stop") { FontPx = 10.5f }, cx + 112, y, cw - 112, 34);
                colorMiss.SelectedIndex = p.ColorMiss == 3 ? 2 : p.ColorMiss == 2 ? 3 : Math.Max(0, Math.Min(1, p.ColorMiss));
                colorMiss.Tooltips = new[] { "Skip this point this time", "Do it anyway", "Leave the rest and start the next round", "Stop the run" };
                y += 46;
                colorParts = new Control[] { cl, swatch, hex, readBtn, tl, tol, ll, limit, colorMiss };
                colorMode.Changed += (s, e) => ShowColor();
            }

            H = (int)y + 64;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            cancel = Put(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 220, H - 52, 104, 38);
            ok = Put(new PillButton { Text = "Save", Primary = true, FontPx = 13f }, W - 24 - 108, H - 52, 108, 38);
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            ok.Pressed += (s, e) => Save();
            if (colorMode != null) ShowColor();
        }

        PillButton cancel, ok;
        const int ColorRowsH = 92;   // the color rows, hidden while Wait for color is off

        readonly ToolTip tips = new ToolTip();
        protected override void Dispose(bool disposing) { if (disposing) tips.Dispose(); base.Dispose(disposing); }

        static double WaitStep(double v) { return v < 100 ? 10 : v < 1000 ? 50 : v < 10000 ? 500 : 1000; }

        static string Hex(int c) { return "#" + (c & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture); }

        void Hint(string t, float x, float y)
        {
            Put(new TextLabel { Text = t, TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Near }, x, y, W - 24 - x, 34);
        }

        void ShowColor()
        {
            bool on = colorMode.SelectedIndex > 0;
            foreach (var c in colorParts) c.Visible = on;
            // the box is shorter while they're hidden (nothing but the buttons sits under them)
            int h = on ? H : H - ColorRowsH;
            ClientSize = new Size(Theme.S(W), Theme.S(h));
            cancel.Top = Theme.S(h - 52);
            ok.Top = Theme.S(h - 52);
        }

        /// <summary>Reads the color at the point's spot (or a spot you click, for a key point).</summary>
        void ReadColor()
        {
            var owner = Owner;
            Hide();
            bool ownerShown = owner != null && owner.Visible;
            if (ownerShown) owner.Hide();
            Application.DoEvents();
            Thread.Sleep(250);
            try
            {
                Point at = new Point(P.X, P.Y);
                if (!P.HasSpot)
                {
                    var picked = PickOverlay.Pick("Click the spot to watch.     Esc to cancel");
                    if (!picked.HasValue) return;
                    at = picked.Value;
                    Thread.Sleep(120);
                    P.X = at.X; P.Y = at.Y;
                }
                int c = ClickEngine.ReadPixel(at.X, at.Y);
                if (c < 0) return;
                P.Color = c;
                swatch.BackColor = Color.FromArgb(255, Color.FromArgb(c));
                hex.Text = Hex(c);
                hex.Invalidate();
                if (colorMode.SelectedIndex == 0) colorMode.SelectedIndex = 1;
            }
            finally
            {
                if (ownerShown) owner.Show();
                Show();
                Activate();
            }
        }

        void Save()
        {
            foreach (var s in new[] { waitMin, waitMax, every, clock, chance, spread, hold, tol, limit, times }) if (s != null) s.Commit();
            if (name != null) P.Name = name.Box.Text.Trim().Length > 24 ? name.Box.Text.Trim().Substring(0, 24) : name.Box.Text.Trim();
            if (times != null) P.Times = (int)times.Value;
            P.ExtraMs = (int)waitMin.Value;
            P.WaitMax = waitMax != null && waitMax.Value > waitMin.Value ? (int)waitMax.Value : 0;
            P.Every = (int)every.Value;
            P.EverySec = (int)clock.Value;
            P.Chance = (int)chance.Value;
            if (spread != null) P.Spread = (int)spread.Value;
            if (hold != null) P.HoldMs = (int)hold.Value;
            if (colorMode != null)
            {
                P.ColorMode = colorMode.SelectedIndex;
                P.ColorTol = (int)tol.Value;
                P.ColorWait = (int)Math.Round(limit.Value * 1000);
                P.ColorMiss = new[] { 0, 1, 3, 2 }[colorMiss.SelectedIndex];
            }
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
