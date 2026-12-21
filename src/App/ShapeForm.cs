using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>"Grid, line or circle": many points at once inside a box you drew. The spots show on screen while you choose.</summary>
    class ShapeForm : Form
    {
        readonly Rectangle area;
        readonly Segmented shape, way, goes;
        readonly Stepper cols, rows, count, wait;
        readonly TextLabel lblA, lblB, lblWay, info;
        readonly ToggleSwitch group;
        readonly PillButton ok, cancel;
        readonly Preview view;
        readonly int room;
        const int W = 560, H = 396;

        /// <summary>The spots changed (to show them on screen).</summary>
        public event Action<List<Point>> Changed;

        public List<Point> Spots { get; private set; }
        public int WaitMs { get { return (int)wait.Value; } }
        public bool AsGroup { get { return group.Checked; } }
        public string ShapeName { get { return new[] { "Grid", "Line", "Circle" }[shape.SelectedIndex]; } }

        public ShapeForm(Rectangle area, int room)
        {
            this.area = area;
            this.room = room;
            Spots = new List<Point>();
            Text = "Grid, line or circle";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { Text = "Grid, line or circle", TextFont = Theme.F(14.5f, true), Align = StringAlignment.Near }, 24, 20, W - 48, 28);
            Put(new TextLabel { Text = area.Width + " x " + area.Height + " pixels at " + area.X + ", " + area.Y, TextFont = Theme.F(11.5f), Color = Theme.Faint, Align = StringAlignment.Near }, 24, 46, W - 48, 20);

            shape = Put(new Segmented("Grid", "Line", "Circle"), 24, 78, 270, 34);
            lblA = Put(new TextLabel { Align = StringAlignment.Near }, 24, 124, 110, 34);
            cols = Put(new Stepper { Decimals = 0, StepFn = v => 1 }, 140, 124, 154, 34);
            count = Put(new Stepper { Decimals = 0, StepFn = v => 1 }, 140, 124, 154, 34);
            lblB = Put(new TextLabel { Text = "Rows", Align = StringAlignment.Near }, 24, 166, 110, 34);
            rows = Put(new Stepper { Decimals = 0, StepFn = v => 1 }, 140, 166, 154, 34);
            lblWay = Put(new TextLabel { Text = "Order", Align = StringAlignment.Near }, 24, 208, 60, 34);
            way = Put(new Segmented("Rows", "Zigzag", "Columns") { FontPx = 11.5f }, 90, 208, 204, 34);
            goes = Put(new Segmented("Down", "Up") { FontPx = 11.5f }, 90, 208, 204, 34);
            Put(new TextLabel { Text = "Wait after (ms)", Align = StringAlignment.Near }, 24, 250, 110, 34);
            wait = Put(new Stepper { Decimals = 0, StepFn = v => v < 100 ? 10 : v < 1000 ? 50 : 500 }, 140, 250, 154, 34);
            Put(new TextLabel { Text = "Put them in a group", Align = StringAlignment.Near }, 24, 292, 180, 34);
            group = Put(new ToggleSwitch(), 250, 296, 44, 24);
            info = Put(new TextLabel { TextFont = Theme.F(11.5f), Color = Theme.Muted, Align = StringAlignment.Near }, 24, H - 46, 260, 26);
            view = Put(new Preview { Box = area.Size }, 314, 78, W - 24 - 314, 248);

            cols.SetRange(1, 50); rows.SetRange(1, 50); count.SetRange(2, 100); wait.SetRange(0, 3600000);
            cols.Value = Math.Max(1, Math.Min(6, Math.Round(area.Width / 90.0)));
            rows.Value = Math.Max(1, Math.Min(6, Math.Round(area.Height / 90.0)));
            count.Value = 8;
            group.Checked = true;
            cancel = Put(new PillButton { Text = "Cancel", FontPx = 13f }, W - 24 - 240, H - 52, 104, 38);
            ok = Put(new PillButton { Text = "Add points", Primary = true, FontPx = 13f }, W - 24 - 128, H - 52, 128, 38);
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            ok.Pressed += (s, e) => Done();
            shape.Changed += (s, e) => Refill();
            way.Changed += (s, e) => Refill();
            goes.Changed += (s, e) => Refill();
            foreach (var st in new[] { cols, rows, count }) st.ValueChanged += (s, e) => Refill();
            Refill();
        }

        void Refill()
        {
            int k = shape.SelectedIndex;
            lblA.Text = k == 0 ? "Columns" : "Points";
            cols.Visible = rows.Visible = lblB.Visible = k == 0;
            count.Visible = k > 0;
            lblWay.Text = k == 1 ? "Goes" : "Order";
            way.Visible = k == 0;
            goes.Visible = k == 1;
            lblWay.Visible = k < 2;
            Spots = k == 0 ? SeqTools.Grid(area, (int)cols.Value, (int)rows.Value, way.SelectedIndex)
                  : k == 1 ? SeqTools.Line(area, (int)count.Value, goes.SelectedIndex == 1)
                  : SeqTools.Circle(area, (int)count.Value);
            bool fits = Spots.Count <= room;
            info.Text = Spots.Count + (Spots.Count == 1 ? " point" : " points") + (fits ? "" : ", but there's only room for " + room);
            info.Color = fits ? Theme.Muted : Color.FromArgb(235, 90, 100);
            info.Invalidate(); lblA.Invalidate(); lblWay.Invalidate();
            ok.Locked = !fits;
            view.Spots = Spots.Select(p => new Point(p.X - area.X, p.Y - area.Y)).ToList();
            view.Invalidate();
            var h = Changed; if (h != null) h(Spots);
        }

        void Done()
        {
            foreach (var st in new[] { cols, rows, count, wait }) st.Commit();
            if (Spots.Count > room) return;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == Keys.Enter) { Done(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); var h = Changed; if (h != null) h(Spots); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>The box with the spots in it, and the way between them.</summary>
        class Preview : SkControl
        {
            public Size Box;
            public List<Point> Spots = new List<Point>();
            public override bool Clickable { get { return false; } }

            protected override void Draw(Graphics g)
            {
                using (var b = new SolidBrush(Theme.Track)) g.FillRectangle(b, 0, 0, Width, Height);
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0.5f, 0.5f, Width - 1, Height - 1);
                float m = Theme.SF(18), k = Math.Min((Width - 2 * m) / Math.Max(1, Box.Width), (Height - 2 * m) / Math.Max(1, Box.Height));
                float w = Box.Width * k, h = Box.Height * k, x0 = (Width - w) / 2, y0 = (Height - h) / 2;
                using (var pen = new Pen(Theme.Fade(Theme.Muted, 0.5f), 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawRectangle(pen, x0, y0, w, h);
                var at = Spots.Select(p => new PointF(x0 + p.X * k, y0 + p.Y * k)).ToArray();
                if (at.Length > 1) using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.7f), Theme.SF(1.5f))) g.DrawLines(pen, at);
                bool numbers = at.Length <= 36;
                float d = Theme.SF(numbers ? 17 : 6);
                for (int i = 0; i < at.Length; i++)
                {
                    var c = new RectangleF(at[i].X - d / 2, at[i].Y - d / 2, d, d);
                    using (var b = new SolidBrush(i == 0 ? Theme.Accent2 : Theme.Accent1)) g.FillEllipse(b, c);
                    if (numbers) Theme.DrawText(g, (i + 1).ToString(), Theme.F(9f, true), i == 0 ? Theme.Bg : Color.White, c);
                }
            }
        }
    }
}
