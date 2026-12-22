using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Ready-made sequences and circuits: a tile for each one. Click a tile, then pick the spots it asks for.</summary>
    class RecipeForm : Form
    {
        const int Pad = 24, Gap = 10;
        readonly Segmented where;

        public Guide Picked { get; private set; }
        /// <summary>Make a new sequence for it (else it's added at the end of this one).</summary>
        public bool AsNew { get { return where.SelectedIndex == 0; } }

        public RecipeForm(string title, string what, string home, Guide[] all, string current, bool empty, bool canAddNew)
        {
            Text = title;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            int cols = all.Length > 8 ? 3 : 2, W = cols == 3 ? 960 : 760, TileH = cols == 3 ? 116 : 104;   // three beside each other when there are many, so it fits on a small screen
            Put(new TextLabel { Text = title, TextFont = Theme.F(14.5f, true), Align = StringAlignment.Near }, Pad, 18, W - 2 * Pad, 28);
            Put(new TextLabel { Text = what, TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near }, Pad, 44, W - 2 * Pad, 22);
            float w = (W - 2 * Pad - (cols - 1) * Gap) / cols;
            for (int i = 0; i < all.Length; i++)
            {
                var r = all[i];
                var t = Put(new Tile(r), Pad + i % cols * (w + Gap), 78 + i / cols * (TileH + Gap), w, TileH);
                t.Pressed += (s, e) => { Picked = r; DialogResult = DialogResult.OK; Close(); };
            }
            int y = 78 + (all.Length + cols - 1) / cols * (TileH + Gap) + 8;
            Put(new TextLabel { Text = "Put it in", Align = StringAlignment.Near }, Pad, y, 70, 36);
            where = Put(new Segmented("A new " + home, "This one, at the end") { FontPx = 12f }, Pad + 74, y, 330, 36);
            where.SelectedIndex = empty || !canAddNew ? 1 : 0;
            where.Tooltips = new[] { "Your current " + home + " stays in your list (the picker at the top of the tab)", "Added after what's in \"" + current + "\"" };
            var close = Put(new PillButton { Text = "Cancel", FontPx = 13f }, W - Pad - 104, y - 1, 104, 38);
            close.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            ClientSize = new Size(Theme.S(W), Theme.S(y + 56));
        }

        class Tile : SkControl
        {
            readonly Guide r;
            public Tile(Guide r) { this.r = r; AccessibleRole = AccessibleRole.PushButton; AccessibleName = r.Name; AccessibleDescription = r.What; Cursor = Cursors.Hand; }
            protected override void Draw(Graphics g)
            {
                var b = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (var f = new SolidBrush(hover ? RowColors.RaisedHover : RowColors.Raised)) g.FillRectangle(f, b);
                using (var pen = new Pen(hover ? Theme.Accent1 : Theme.CardBorder, hover ? Theme.SF(1.5f) : 1f)) g.DrawRectangle(pen, b.X, b.Y, b.Width, b.Height);
                float s = Theme.SF(38);
                var ic = new RectangleF(Theme.SF(12), Theme.SF(12), s, s);
                using (var f = Theme.Grad(ic, false)) g.FillRectangle(f, ic);
                Glyphs.Draw(g, r.Glyph, ic.X + s / 2, ic.Y + s / 2, s * 0.5f, Theme.OnAccent);
                float x = ic.Right + Theme.SF(12), w = Width - x - Theme.SF(10);
                Theme.DrawText(g, r.Name, Theme.F(13.5f, true), Theme.Text, new RectangleF(x, Theme.SF(10), w, Theme.SF(20)), StringAlignment.Near);
                using (var br = new SolidBrush(Theme.Muted)) g.DrawString(r.What, Theme.F(11.5f), br, new RectangleF(x, Theme.SF(32), w + Theme.SF(3), Height - Theme.SF(36)));
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>
    /// The report of the last sequence run: what every row did, and the few things worth changing (click one to go to
    /// its row). When buttons moved, one press puts the points on their new spots.
    /// </summary>
    class SeqReportForm : Form
    {
        const int W = 780, H = 600;

        class Line { public int Row, Number; public string Name = ""; public SeqStat S; public double Share; public bool Beside; }

        /// <summary>A row was clicked: go to it.</summary>
        public Action<int> GoTo;
        /// <summary>Put these rows on the spots where their pictures were found.</summary>
        public Action<List<int>> UseNewSpots;

        public SeqReportForm(string title, List<ClickPoint> pts, Dictionary<int, SeqStat> stats, long rounds, string head, SeqMore more = null)
        {
            Text = "Report of the last run";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            var cc = CultureInfo.CurrentCulture;
            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            Put(new TextLabel { Text = head, TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near }, 24, 44, W - 48, 22);

            var tips = SeqInsight.Of(pts, stats, rounds, more);
            Put(new TextLabel { Text = "WORTH KNOWING" + (tips.Count > 0 ? "  \u00b7  click one to go to it" : ""), TextFont = Theme.F(10.5f, true), Color = Theme.Muted, Align = StringAlignment.Near }, 24, 78, W - 48, 20);
            var what = Put(new TableView { EmptyText = "Every point did what it should. Nothing to fix." }, 24, 100, W - 48, 150);
            what.Columns.Add(new TableView.Column { Title = "What happened", Weight = 1, Text = o => ((SeqInsight)o).Text, Key = o => tips.IndexOf((SeqInsight)o) });
            what.SetRows(tips.Cast<object>());
            what.SortBy(0, false);
            what.RowClicked = o => Go(((SeqInsight)o).Row);

            Put(new TextLabel { Text = "WHAT EVERY ROW DID", TextFont = Theme.F(10.5f, true), Color = Theme.Muted, Align = StringAlignment.Near }, 24, 262, W - 48, 20);
            var nums = SeqModel.Numbers(pts);
            double all = Enumerable.Range(0, pts.Count).Where(i => stats.ContainsKey(i) && !pts[i].IsGroup && SeqInsight.When(pts, i) != 3).Sum(i => stats[i].TimeMs);
            var lines = Enumerable.Range(0, pts.Count).Where(i => SeqModel.Plays(pts, i)).Select(i => new Line
            {
                Row = i, Number = nums[i], S = stats.ContainsKey(i) ? stats[i] : new SeqStat(), Beside = SeqInsight.When(pts, i) == 3,
                Name = pts[i].IsGroup ? (string.IsNullOrEmpty(pts[i].Name) ? "Group" : pts[i].Name) + " (group)" : string.IsNullOrEmpty(pts[i].Name) ? SeqModel.ActionText(pts[i]) : pts[i].Name,
            }).ToList();
            foreach (var l in lines) l.Share = all > 0 && !l.Beside && !pts[l.Row].IsGroup ? l.S.TimeMs / all : -1;
            Func<long, string> n = v => v == 0 ? "" : v.ToString("#,##0", cc);
            var t = Put(new TableView { EmptyText = "Nothing played yet." }, 24, 284, W - 48, H - 284 - 68);
            t.Columns.Add(new TableView.Column { Title = "#", Weight = 0.35f, Align = StringAlignment.Center, Text = o => ((Line)o).Number > 0 ? ((Line)o).Number.ToString(cc) : "", Key = o => ((Line)o).Row });
            t.Columns.Add(new TableView.Column { Title = "Row", Weight = 1.7f, Text = o => ((Line)o).Name, Key = o => ((Line)o).Name });
            t.Columns.Add(new TableView.Column { Title = "Played", Weight = 0.65f, Align = StringAlignment.Far, Text = o => ((Line)o).S.Plays.ToString("#,##0", cc), Key = o => ((Line)o).S.Plays });
            t.Columns.Add(new TableView.Column { Title = "Left out", Weight = 0.65f, Align = StringAlignment.Far, Text = o => n(((Line)o).S.Skips), Key = o => ((Line)o).S.Skips });
            t.Columns.Add(new TableView.Column { Title = "Missed", Weight = 0.65f, Align = StringAlignment.Far, Text = o => n(((Line)o).S.Misses), Key = o => ((Line)o).S.Misses });
            if (more != null && more.Beat) t.Columns.Add(new TableView.Column { Title = "Too late", Weight = 0.65f, Align = StringAlignment.Far, Text = o => n(((Line)o).S.Late), Key = o => ((Line)o).S.Late });
            else if (more != null && more.Smart) t.Columns.Add(new TableView.Column { Title = "Saved", Weight = 0.75f, Align = StringAlignment.Far, Text = o => ((Line)o).S.SavedMs < 5 ? "" : SeqModel.Duration(((Line)o).S.SavedMs), Key = o => ((Line)o).S.SavedMs });
            t.Columns.Add(new TableView.Column { Title = "Waited for it", Weight = 0.95f, Align = StringAlignment.Far, Text = o => Waited(((Line)o).S), Key = o => ((Line)o).S.WaitedMs });
            if (more == null || !more.Beat) t.Columns.Add(new TableView.Column { Title = "Of the time", Weight = 0.95f, Align = StringAlignment.Far, Text = o => ((Line)o).Beside ? "alongside" : ((Line)o).Share < 0 ? "" : (((Line)o).Share * 100).ToString("0", cc) + "%", Key = o => ((Line)o).Share });
            t.SetRows(lines.Cast<object>());
            t.SortBy(0, false);
            t.RowClicked = o => Go(((Line)o).Row);

            var moved = tips.Where(x => x.NewSpot).Select(x => x.Row).ToList();
            if (moved.Count > 0)
            {
                var use = Put(new PillButton { Text = moved.Count == 1 ? "Use the new spot" : "Use the " + moved.Count + " new spots", Icon = "target", Primary = true, FontPx = 13f }, 24, H - 54, 190, 38);
                use.Pressed += (s, e) => { var a = UseNewSpots; Close(); if (a != null) a(moved); };
            }
            var close = Put(new PillButton { Text = "Close", FontPx = 13f }, W - 24 - 104, H - 54, 104, 38);
            close.Pressed += (s, e) => Close();
        }

        static string Waited(SeqStat s)
        {
            long n = s.Plays + s.Misses;
            return s.WaitedMs < 5 || n == 0 ? "" : SeqModel.Duration(s.WaitedMs / n) + " each";
        }

        void Go(int row) { var g = GoTo; Close(); if (g != null && row >= 0) g(row); }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == Keys.Enter) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
