using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Make your own theme: three glow colors, how thick the glass is, an accent, and a built-in theme
    /// for the text and card colors. Copy code / Paste code share it as one line of text.
    /// </summary>
    class ThemeMakerForm : Form
    {
        const int W = 500, H = 532;
        CustomTheme t;
        readonly ThemePreview preview;
        readonly InputBox name;
        readonly PillButton baseBtn, copy;
        readonly ColorDot[] dots = new ColorDot[3];
        readonly Segmented glass;
        readonly AccentPicker accent;
        bool loading;
        static readonly Random rnd = new Random();

        /// <summary>The theme to use (set when Use theme is pressed).</summary>
        public CustomTheme Result;

        public ThemeMakerForm(CustomTheme start)
        {
            t = start.Clone();
            Text = "Make your own theme";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Make your own theme", Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            Put(new TextLabel
            {
                Text = "Pick the glow colors and how thick the glass is. Copy code shares it, like a session.",
                TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near
            }, 24, 46, W - 48, 34);
            preview = Put(new ThemePreview(), 24, 84, W - 48, 150);

            Put(new TextLabel { Text = "Name" }, 24, 248, 96, 32);
            name = Put(new InputBox { Placeholder = "My theme" }, 124, 248, W - 148, 32);
            name.Box.MaxLength = 40;
            name.Box.TextChanged += (s, e) => { if (!loading) { t.Name = name.Box.Text; Changed(); } };

            Put(new TextLabel { Text = "Colors from" }, 24, 292, 96, 32);
            baseBtn = Put(new PillButton { FontPx = 12.5f }, 124, 292, 180, 32);
            baseBtn.Pressed += (s, e) => ShowBaseMenu();
            Put(new TextLabel { Text = "text and cards", TextFont = Theme.F(11.5f), Color = Theme.Faint }, 314, 292, W - 338, 32);

            Put(new TextLabel { Text = "Glows" }, 24, 336, 96, 32);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                dots[i] = Put(new ColorDot { AccessibleName = "Glow " + (i + 1) }, 124 + 44 * i, 336, 36, 32);
                dots[i].Pressed += (s, e) => PickColor(k);
            }
            var shuffle = Put(new PillButton { Text = "Shuffle", FontPx = 12.5f }, 262, 336, 110, 32);
            shuffle.Pressed += (s, e) => Shuffle();

            Put(new TextLabel { Text = "Glass" }, 24, 380, 96, 32);
            glass = Put(new Segmented(CustomTheme.GlassNames) { FontPx = 11.5f, Tooltips = new[] { "See-through", "", "Like the built-in themes", "", "Almost solid" } }, 124, 380, W - 148, 32);
            glass.Changed += (s, e) => { if (!loading) { t.Glass = glass.SelectedIndex; Changed(); } };

            Put(new TextLabel { Text = "Accent" }, 24, 424, 96, 32);
            accent = Put(new AccentPicker { AccessibleName = "Accent" }, 124, 424, W - 148, 32);
            accent.Changed += (s, e) => { if (!loading) { t.Accent = accent.SelectedIndex; Changed(); } };

            copy = Put(new PillButton { Text = "Copy code", Icon = "share", FontPx = 12.5f }, 24, H - 56, 106, 36);
            var paste = Put(new PillButton { Text = "Paste code", Icon = "import", FontPx = 12.5f }, 138, H - 56, 106, 36);
            var cancel = Put(new PillButton { Text = "Cancel", FontPx = 12.5f }, W - 24 - 120 - 8 - 92, H - 56, 92, 36);
            var use = Put(new PillButton { Text = "Use theme", Primary = true, FontPx = 13f }, W - 24 - 120, H - 56, 120, 36);
            copy.Pressed += (s, e) =>
            {
                try { Clipboard.SetText(t.Code); copy.Text = "Copied"; copy.Invalidate(); } catch { }
            };
            paste.Pressed += (s, e) => PasteCode();
            cancel.Pressed += (s, e) => Close();
            use.Pressed += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(t.Name)) t.Name = "My theme";
                Result = t.Clone();
                DialogResult = DialogResult.OK;
                Close();
            };
            Load();
        }

        new void Load()
        {
            loading = true;
            name.Box.Text = t.Name;
            glass.SelectedIndex = t.Glass;
            accent.SelectedIndex = t.Accent;
            loading = false;
            Changed();
        }

        void Changed()
        {
            baseBtn.Text = Theme.Themes[t.Base].Name + (Theme.Themes[t.Base].Light ? " (light)" : "");
            baseBtn.Invalidate();
            dots[0].Value = t.Glow1; dots[1].Value = t.Glow2; dots[2].Value = t.Glow3;
            foreach (var d in dots) d.Invalidate();
            preview.Set(t.Build());
            if (copy.Text != "Copy code") { copy.Text = "Copy code"; copy.Invalidate(); }
        }

        void ShowBaseMenu()
        {
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            for (int i = 0; i < Theme.Themes.Length; i++)
            {
                int k = i;
                var th = Theme.Themes[i];
                var it = new ToolStripMenuItem((i == t.Base ? "✓  " : "      ") + th.Name + (th.Light ? "  (light)" : ""))
                { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
                it.Click += (s, e) => { t.Base = k; Changed(); };
                m.Items.Add(it);
            }
            m.Show(baseBtn, new Point(0, baseBtn.Height + Theme.S(4)));
        }

        void PickColor(int k)
        {
            using (var d = new ColorDialog { FullOpen = true, AnyColor = true, Color = dots[k].Value })
            {
                d.CustomColors = new[] { Bgr(t.Glow1), Bgr(t.Glow2), Bgr(t.Glow3) };
                if (d.ShowDialog(this) != DialogResult.OK) return;
                var c = Color.FromArgb(d.Color.R, d.Color.G, d.Color.B);
                if (k == 0) t.Glow1 = c; else if (k == 1) t.Glow2 = c; else t.Glow3 = c;
                Changed();
            }
        }

        static int Bgr(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

        /// <summary>Three random glows that go together: hues spread around the color wheel.</summary>
        void Shuffle()
        {
            double h = rnd.NextDouble() * 360, step = 40 + rnd.NextDouble() * 80;
            t.Glow1 = Hsv(h, 0.75, 1);
            t.Glow2 = Hsv(h + step, 0.8, 0.95);
            t.Glow3 = Hsv(h - step * 0.8, 0.7, 0.9);
            Changed();
        }

        static Color Hsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360 / 60;
            int i = (int)h;
            double f = h - i, p = v * (1 - s), q = v * (1 - s * f), r = v * (1 - s * (1 - f));
            double R, G, B;
            switch (i)
            {
                case 0: R = v; G = r; B = p; break;
                case 1: R = q; G = v; B = p; break;
                case 2: R = p; G = v; B = r; break;
                case 3: R = p; G = q; B = v; break;
                case 4: R = r; G = p; B = v; break;
                default: R = v; G = p; B = q; break;
            }
            return Color.FromArgb((int)(R * 255), (int)(G * 255), (int)(B * 255));
        }

        void PasteCode()
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch { }
            var p = CustomTheme.Parse(text);
            if (p == null)
            {
                MessageBox.Show(this, "The clipboard has no theme code. Ask for one that starts with \"" + CustomTheme.Prefix + "\".",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            t = p;
            Load();
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            base.OnKeyDown(e);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); ActiveControl = null; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>A big picture of the app in the theme being made.</summary>
        class ThemePreview : SkControl
        {
            Theme.ThemeSet set;
            public override bool Clickable { get { return false; } }
            public void Set(Theme.ThemeSet s) { set = s; Invalidate(); }

            protected override void Draw(Graphics g)
            {
                if (set == null) return;
                var r = new RectangleF(1, 1, Width - 2, Height - 2);
                ThemePicker.DrawMini(g, set, r, false, false);
                // the theme's name on its own text color, bottom left of the mini window
                Theme.DrawText(g, set.Name, Theme.F(13f, true), set.Text,
                    new RectangleF(r.X + Theme.SF(14), r.Bottom - Theme.SF(30), r.Width - Theme.SF(28), Theme.SF(24)), StringAlignment.Near);
            }
        }

        /// <summary>A round color swatch. Click to change it.</summary>
        class ColorDot : SkControl
        {
            public Color Value = Color.White;

            protected override void Draw(Graphics g)
            {
                float d = Math.Min(Width, Height) - Theme.SF(4);
                var r = new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d);
                using (var b = new SolidBrush(Value)) g.FillEllipse(b, r);
                using (var pen = new Pen(hover ? Theme.Text : Theme.Line.A > 0 ? Theme.Mix(Theme.CardBorder, Theme.Text, 0.3f) : Theme.CardBorder, Theme.SF(hover ? 2f : 1.2f)))
                    g.DrawEllipse(pen, r);
            }
        }
    }
}
