using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace AC.Lite
{
    /// <summary>Lite's colors (light or dark, like Windows) and sizes. The app's own purple and blue, and nothing see-through.</summary>
    static class Look
    {
        public static float Scale = 1;
        public static int S(float v) { return (int)Math.Round(v * Scale); }

        public static bool Light;
        public static Color Bg, Box, BoxHover, Line, Text, Muted, Off, Accent, Link;
        public static readonly Color Go1 = Color.FromArgb(112, 82, 236), Go2 = Color.FromArgb(28, 122, 204);
        public static readonly Color Stop1 = Color.FromArgb(214, 40, 78), Stop2 = Color.FromArgb(196, 76, 24);

        public static void Pick()
        {
            Light = false;
            try
            {
                object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
                Light = v is int && (int)v != 0;
            }
            catch { }
            Accent = Go1;
            if (Light)
            {
                Bg = Color.FromArgb(243, 245, 252); Box = Color.White; BoxHover = Color.FromArgb(232, 236, 249); Line = Color.FromArgb(207, 213, 232);
                Text = Color.FromArgb(20, 26, 46); Muted = Color.FromArgb(84, 91, 120); Off = Color.FromArgb(150, 157, 184); Link = Color.FromArgb(91, 60, 214);
            }
            else
            {
                Bg = Color.FromArgb(14, 16, 30); Box = Color.FromArgb(27, 30, 48); BoxHover = Color.FromArgb(41, 45, 68); Line = Color.FromArgb(52, 56, 80);
                Text = Color.FromArgb(243, 244, 251); Muted = Color.FromArgb(169, 174, 203); Off = Color.FromArgb(98, 104, 134); Link = Color.FromArgb(178, 164, 255);
            }
        }

        public static Font Font(float px, bool bold = false) { return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", px * Scale, FontStyle.Regular, GraphicsUnit.Pixel); }

        public static GraphicsPath Round(Rectangle r, int d)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Rectangle r, float radius, Color fill, Color? line = null)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            r.Width--; r.Height--;
            using (var p = Round(r, S(radius * 2)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                if (line.HasValue) using (var pen = new Pen(line.Value)) g.DrawPath(pen, p);
            }
        }

        /// <summary>The ring around the control the keyboard is on.</summary>
        public static void Focus(Graphics g, Rectangle r, float radius, Color c)
        {
            r.Inflate(-S(2), -S(2)); r.Width--; r.Height--;
            using (var p = Round(r, S(radius * 2)))
            using (var pen = new Pen(c, S(1.5f)) { DashStyle = DashStyle.Dot }) g.DrawPath(pen, p);
        }

        public const TextFormatFlags Middle = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;
    }

    /// <summary>One choice of a row. A real radio button (arrow keys and screen readers work), drawn flat.</summary>
    sealed class Choice : RadioButton
    {
        bool hot;
        public Choice(string text)
        {
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var r = ClientRectangle;
            e.Graphics.Clear(Look.Box);
            if (Checked) Look.Fill(e.Graphics, r, 7, Enabled ? Look.Accent : Look.BoxHover);
            else if (hot && Enabled) Look.Fill(e.Graphics, r, 7, Look.BoxHover);
            var c = !Enabled ? (Checked ? Look.Muted : Look.Off) : Checked ? Color.White : Look.Text;
            TextRenderer.DrawText(e.Graphics, Text, Font, r, c, Look.Middle);
            if (Focused && ShowFocusCues) Look.Focus(e.Graphics, r, 6, c);
        }
    }

    /// <summary>A row of choices, one of them picked.</summary>
    sealed class ChoiceRow : Panel
    {
        readonly Choice[] items;
        bool setting;
        public event Action Picked;
        /// <summary>The one that was already picked was clicked again.</summary>
        public event Action PickedAgain;

        public ChoiceRow(string name, params string[] texts)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            AccessibleName = name;
            AccessibleRole = AccessibleRole.Grouping;
            items = new Choice[texts.Length];
            for (int i = 0; i < texts.Length; i++)
            {
                var c = items[i] = new Choice(texts[i]);
                bool was = false;
                c.MouseDown += (s, e) => was = c.Checked;
                c.CheckedChanged += (s, e) => { if (c.Checked && !setting && Picked != null) Picked(); };
                c.Click += (s, e) => { if (was && PickedAgain != null) PickedAgain(); was = false; };
                Controls.Add(c);
            }
        }

        public int Index
        {
            get { for (int i = 0; i < items.Length; i++) if (items[i].Checked) return i; return 0; }
            set { setting = true; items[value].Checked = true; setting = false; }
        }

        public void Place(int x, int y, int w, int h)
        {
            SetBounds(x, y, w, h);
            int pad = Look.S(3), inner = w - pad * 2, n = items.Length;
            for (int i = 0; i < n; i++)
                items[i].SetBounds(pad + inner * i / n, pad, inner * (i + 1) / n - inner * i / n, h - pad * 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Look.Bg);
            Look.Fill(e.Graphics, ClientRectangle, 10, Look.Box, Look.Line);
        }
    }

    /// <summary>A flat button: − and +, the key, and links.</summary>
    class FlatBtn : Button
    {
        protected bool Hot, Down;
        /// <summary>Drawn as colored text only.</summary>
        public bool AsLink;
        public ContentAlignment Align = ContentAlignment.MiddleCenter;
        public Color Back = Color.Empty;

        public FlatBtn(string text)
        {
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hot = Down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var r = ClientRectangle;
            e.Graphics.Clear(Back.IsEmpty ? Look.Bg : Back);
            Color c = !Enabled ? Look.Off : AsLink ? Look.Link : Look.Text;
            if (!AsLink || Hot && Enabled) Look.Fill(e.Graphics, r, 7, Hot && Enabled ? Look.BoxHover : Look.Box);
            var f = Look.Middle;
            if (Align == ContentAlignment.MiddleRight) { f = (f & ~TextFormatFlags.HorizontalCenter) | TextFormatFlags.Right; r.Width -= Look.S(6); }
            if (Align == ContentAlignment.MiddleLeft) { f &= ~TextFormatFlags.HorizontalCenter; r.X += Look.S(6); }
            TextRenderer.DrawText(e.Graphics, Text, Font, r, c, f);
            if (Focused && ShowFocusCues) Look.Focus(e.Graphics, ClientRectangle, 6, Look.Link);
        }
    }

    /// <summary>The big Start / Stop button.</summary>
    sealed class GoButton : FlatBtn
    {
        public bool Running;
        public string Sub = "";
        public Font SubFont;
        public GoButton() : base("Start") { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            g.Clear(Look.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color a = Running ? Look.Stop1 : Look.Go1, b = Running ? Look.Stop2 : Look.Go2;
            if (Hot) { a = ControlPaint.Light(a, Down ? 0f : 0.15f); b = ControlPaint.Light(b, Down ? 0f : 0.15f); }
            var box = new Rectangle(0, 0, r.Width - 1, r.Height - 1);
            using (var p = Look.Round(box, Look.S(28)))
            using (var br = new LinearGradientBrush(new Rectangle(-1, -1, r.Width + 2, r.Height + 2), a, b, 0f)) g.FillPath(br, p);
            int mid = r.Height * 58 / 100;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, Look.S(4), r.Width, mid - Look.S(2)), Color.White, Look.Middle);
            TextRenderer.DrawText(g, Sub, SubFont ?? Font, new Rectangle(0, mid - Look.S(3), r.Width, r.Height - mid - Look.S(4)), Color.White, Look.Middle);
            if (Focused && ShowFocusCues) Look.Focus(g, r, 12, Color.White);
        }
    }

    /// <summary>A small on / off switch with its text (a real check box).</summary>
    sealed class Switch : CheckBox
    {
        public Switch(string text)
        {
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Look.Bg);
            int w = Look.S(32), h = Look.S(18);
            var track = new Rectangle(Width - w - Look.S(1), (Height - h) / 2, w, h);
            Look.Fill(g, track, 8.5f, Checked ? Look.Accent : Look.Box, Checked ? Look.Accent : Look.Muted);
            int d = h - Look.S(8);
            using (var b = new SolidBrush(Checked ? Color.White : Look.Muted))
                g.FillEllipse(b, Checked ? track.Right - d - Look.S(5) : track.X + Look.S(4), track.Y + (h - d) / 2f - 0.5f, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, track.X - Look.S(8), Height), Look.Text,
                (Look.Middle & ~TextFormatFlags.HorizontalCenter) | TextFormatFlags.Right);
            if (Focused && ShowFocusCues) Look.Focus(g, ClientRectangle, 6, Look.Link);
        }
    }

    /// <summary>A whole number with − and + (hold them to go on), typing, arrow keys and the mouse wheel.</summary>
    sealed class NumberBox : Panel
    {
        readonly TextBox box = new TextBox { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center, MaxLength = 7 };
        readonly FlatBtn less = new FlatBtn("\u2212") { AccessibleName = "Less", TabStop = false }, more = new FlatBtn("+") { AccessibleName = "More", TabStop = false };
        readonly Timer again = new Timer();
        int value = 1, max = 100, dir;
        bool setting;
        public event Action Changed;

        public NumberBox(string name)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            box.AccessibleName = name;
            Controls.Add(box); Controls.Add(less); Controls.Add(more);
            box.TextChanged += (s, e) =>
            {
                int n;
                if (setting || !int.TryParse(box.Text, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1) return;
                value = Math.Min(max, n);
                if (Changed != null) Changed();
            };
            box.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && (e.KeyChar < '0' || e.KeyChar > '9')) e.Handled = true; };
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Up) Step(1); else if (e.KeyCode == Keys.Down) Step(-1); else if (e.KeyCode == Keys.Enter) Show_(); else return;
                e.Handled = e.SuppressKeyPress = true;
            };
            box.MouseWheel += (s, e) => { Step(Math.Sign(e.Delta)); ((HandledMouseEventArgs)e).Handled = true; };
            box.Leave += (s, e) => Show_();     // back to the number it uses, if what you typed isn't one
            foreach (var b in new[] { less, more })
            {
                int d = b == more ? 1 : -1;
                b.MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) return; dir = d; Step(d); again.Interval = 400; again.Start(); };
                b.MouseUp += (s, e) => again.Stop();
                b.MouseCaptureChanged += (s, e) => again.Stop();
            }
            // the screen reader's or keyboard's way to press them (the mouse already did it on the way down)
            less.Click += (s, e) => { if (!(e is MouseEventArgs)) Step(-1); };
            more.Click += (s, e) => { if (!(e is MouseEventArgs)) Step(1); };
            again.Tick += (s, e) => { again.Interval = 60; Step(dir); };
        }

        public int Max { set { max = value; if (this.value > max) Value = max; } }

        public int Value
        {
            get { return value; }
            set { this.value = Math.Max(1, Math.Min(max, value)); Show_(); }
        }

        void Show_()
        {
            string t = value.ToString(CultureInfo.InvariantCulture);
            if (box.Text == t) return;
            setting = true; box.Text = t; box.SelectionStart = t.Length; setting = false;
        }

        /// <summary>Bigger steps for bigger numbers, always to a round one.</summary>
        void Step(int d)
        {
            int v = value, by = 1;
            while (v + (d < 0 ? -1 : 0) >= by * 20) by *= 10;
            if (by > 1) by /= 2;
            int n = d > 0 ? (v / by + 1) * by : ((v + by - 1) / by - 1) * by;
            Value = n;
            if (value != v && Changed != null) Changed();
        }

        public void Place(int x, int y, int w, int h)
        {
            SetBounds(x, y, w, h);
            int pad = Look.S(3), b = h - pad * 2;
            less.SetBounds(pad, pad, b, b);
            more.SetBounds(w - pad - b, pad, b, b);
            box.Width = w - (pad + b) * 2 - Look.S(2);
            box.Location = new Point(pad + b + Look.S(1), (h - box.Height) / 2);
        }

        public void Restyle(Font number, Font sign)
        {
            box.Font = number; less.Font = more.Font = sign;
            less.Back = more.Back = Look.Box;
            Colors();
        }

        void Colors() { box.BackColor = Look.Box; box.ForeColor = Enabled ? Look.Text : Look.Off; }

        protected override void OnEnabledChanged(EventArgs e) { again.Stop(); base.OnEnabledChanged(e); Colors(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Look.Bg);
            Look.Fill(e.Graphics, ClientRectangle, 10, Look.Box, Look.Line);
        }

        protected override void Dispose(bool disposing) { if (disposing) again.Dispose(); base.Dispose(disposing); }
    }
}
