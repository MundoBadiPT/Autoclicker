using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>One thing Quick search can find: a tab, a setting, a macro, a session or an action.</summary>
    class QuickItem
    {
        public string Kind = "", Title = "", Words = "", Icon = "search";
        /// <summary>Its keyboard shortcut, shown on the right ("" = none).</summary>
        public string Keys = "";
        public Action Run;
    }

    /// <summary>
    /// Quick search (Ctrl+K): type a few letters to find any tab, setting, macro, session or action and go there.
    /// Up and Down pick, Enter goes, Esc closes. Big square rows close to the box you type in (Fitts's law).
    /// </summary>
    class QuickSearchForm : Form
    {
        readonly List<QuickItem> all;
        readonly InputBox input;
        readonly ResultList list;
        List<QuickItem> shown = new List<QuickItem>();
        const int W = 460, RowH = 44, MaxRows = 8, Top0 = 64;
        public QuickItem Chosen;

        public QuickSearchForm(List<QuickItem> items)
        {
            all = items;
            Text = "Quick search";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Card;
            KeyPreview = true;
            DoubleBuffered = true;

            input = new InputBox { Placeholder = "Search settings, macros, sessions, actions..." };
            input.Box.Font = Theme.F(14f);
            input.Box.MaxLength = 40;
            input.Bounds = new Rectangle(Theme.S(14), Theme.S(14), Theme.S(W - 28), Theme.S(40));
            input.BackColor = Theme.Card;
            Controls.Add(input);

            list = new ResultList { Owner2 = this };
            list.Bounds = new Rectangle(0, Theme.S(Top0), Theme.S(W), Theme.S(RowH * MaxRows));
            Controls.Add(list);

            input.Box.TextChanged += (s, e) => Filter();
            input.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                {
                    int n = shown.Count;
                    if (n > 0) list.Pick = (list.Pick + (e.KeyCode == Keys.Down ? 1 : n - 1)) % n;
                    list.Invalidate();
                    e.Handled = e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Enter) { Go(list.Pick); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { Close(); e.Handled = e.SuppressKeyPress = true; }
            };
            Filter();
        }

        /// <summary>Best matches first: the title starts with what you typed, then a word in it does, then it's anywhere.</summary>
        void Filter()
        {
            string q = input.Box.Text.Trim().ToLowerInvariant();
            var words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) shown = all.Where(x => x.Kind == "Action" || x.Kind == "Tab").Take(MaxRows).ToList();
            else
            {
                Func<QuickItem, int> score = x =>
                {
                    string t = x.Title.ToLowerInvariant(), hay = (x.Kind + " " + x.Title + " " + x.Words).ToLowerInvariant();
                    if (!words.All(w => hay.Contains(w))) return -1;
                    if (t.StartsWith(q)) return 0;
                    if (t.Split(' ', '-', '(', '"').Any(p => p.StartsWith(words[0]))) return 1;
                    if (t.Contains(words[0])) return 2;
                    return 3;
                };
                shown = all.Select((x, i) => new { x, i, s = score(x) }).Where(a => a.s >= 0).OrderBy(a => a.s).ThenBy(a => a.i).Select(a => a.x).Take(40).ToList();
            }
            list.Items = shown;
            list.Pick = 0;
            list.Top0 = 0;
            int rows = Math.Max(1, Math.Min(MaxRows, shown.Count));
            ClientSize = new Size(Theme.S(W), Theme.S(Top0 + RowH * rows + 30));
            list.Height = Theme.S(RowH * rows);
            list.Invalidate();
            Invalidate();
        }

        public void Go(int i)
        {
            if (i < 0 || i >= shown.Count) return;
            Chosen = shown[i];
            Close();
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); input.Box.Focus(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (Visible) BeginInvoke(new Action(Close)); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            string hint = shown.Count == 0 ? "Nothing matches. Try another word." : "↑ ↓ to pick   ·   Enter to go   ·   Esc to close";
            Theme.DrawText(g, hint, Theme.F(10.5f), Theme.Faint, new RectangleF(Theme.SF(16), Height - Theme.SF(28), Width - Theme.SF(32), Theme.SF(24)), StringAlignment.Near);
        }

        /// <summary>The results: square rows (kind tag, title), the picked one lit.</summary>
        class ResultList : Control
        {
            public List<QuickItem> Items = new List<QuickItem>();
            public int Pick, Top0;
            public QuickSearchForm Owner2;
            int hov = -1;

            public ResultList()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                AccessibleName = "Results";
                AccessibleRole = AccessibleRole.List;
            }

            int Rh { get { return Theme.S(RowH); } }
            int Visible2 { get { return Math.Max(1, Height / Rh); } }

            int At(Point p) { int r = Top0 + p.Y / Rh; return r >= 0 && r < Items.Count ? r : -1; }

            protected override void OnMouseMove(MouseEventArgs e) { int r = At(e.Location); if (r != hov) { hov = r; if (r >= 0) Pick = r; Invalidate(); } Cursor = r >= 0 ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Owner2.Go(At(e.Location)); }
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                Top0 = Math.Max(0, Math.Min(Items.Count - Visible2, Top0 - Math.Sign(e.Delta)));
                Invalidate();
                base.OnMouseWheel(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Card);
                Theme.Hi(g);
                if (Pick < Top0) Top0 = Pick;
                if (Pick >= Top0 + Visible2) Top0 = Pick - Visible2 + 1;
                for (int r = Top0; r < Items.Count && r < Top0 + Visible2; r++)
                {
                    var it = Items[r];
                    var row = new RectangleF(0, (r - Top0) * Rh, Width, Rh);
                    if (r == Pick) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.2f))) g.FillRectangle(b, row);
                    if (r == Pick) using (var b = new SolidBrush(Theme.Accent1)) g.FillRectangle(b, 0, row.Y, Theme.SF(3), row.Height);
                    Glyphs.Draw(g, it.Icon, Theme.SF(30), row.Y + row.Height / 2f, Theme.SF(15), r == Pick ? Theme.Text : Theme.Muted);
                    var kf = Theme.F(10f, true);
                    string kind = it.Kind.ToUpperInvariant();
                    float kw = g.MeasureString(kind, kf).Width + Theme.SF(10);
                    var kr = new RectangleF(Width - Theme.SF(16) - kw, row.Y + (row.Height - Theme.SF(20)) / 2f, kw, Theme.SF(20));
                    using (var b = new SolidBrush(Theme.Track)) g.FillRectangle(b, kr);
                    Theme.DrawText(g, kind, kf, Theme.Muted, kr);
                    float right = kr.X;
                    if (!string.IsNullOrEmpty(it.Keys))
                    {
                        var hf = Theme.F(11f);
                        float hw = g.MeasureString(it.Keys, hf).Width + Theme.SF(4);
                        Theme.DrawText(g, it.Keys, hf, Theme.Muted, new RectangleF(kr.X - Theme.SF(8) - hw, row.Y, hw, row.Height), StringAlignment.Far);
                        right = kr.X - Theme.SF(8) - hw;
                    }
                    Theme.DrawText(g, it.Title, Theme.F(13f, r == Pick), Theme.Text, new RectangleF(Theme.SF(52), row.Y, right - Theme.SF(60), row.Height), StringAlignment.Near);
                }
            }
        }
    }
}
