using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>The theme you use, as a dropdown button: a tiny picture of the app in it, its name, and an arrow.</summary>
    class ThemeDrop : SkControl
    {
        int sel;
        bool open;

        /// <summary>The picked theme. Setting it only redraws (the table's Picked does the switching).</summary>
        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                value = Theme.ValidIndex(value);
                if (sel == value) return;
                sel = value;
                AccessibleName = "Theme: " + Theme.Get(sel).Name;
                Invalidate();
            }
        }

        /// <summary>True while its table is showing (the arrow points up).</summary>
        public bool Open { get { return open; } set { if (open != value) { open = value; Invalidate(); } } }

        public ThemeDrop() { AccessibleName = "Theme: " + Theme.Get(0).Name; }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool glass = Backdrop.Active(this);
            bool hot = (hover || open) && !Locked;
            using (var p = Theme.Round(r, Theme.SF(10)))
            {
                if (glass) Theme.FillGlassHover(g, p, hot, Alpha);
                else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                using (var pen = new Pen(hot ? Theme.Fade(Theme.Accent1, 0.7f) : glass ? Theme.Line : Theme.CardBorder, open ? Theme.SF(1.5f) : 1f))
                    g.DrawPath(pen, p);
            }

            var t = Theme.Get(sel);
            float pad = Theme.SF(6), ph = Height - pad * 2, pw = ph * 1.6f;
            ThemeTable.Picture(g, t, new RectangleF(pad, pad, pw, ph));

            float tx = pad + pw + Theme.SF(12), tw = Width - tx - Theme.SF(34), cy = Height / 2f;
            Theme.DrawText(g, t.Name, Theme.F(13f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(tx, 0, tw, Height * 0.56f), StringAlignment.Near, StringAlignment.Far);
            string sub = (t.Light ? "Light" : "Dark") + "  ·  " + Theme.Themes.Length + " themes, click to see them all";
            Theme.DrawText(g, sub, Theme.F(11f), Theme.Fade(Theme.Muted, Alpha), new RectangleF(tx, Height * 0.56f, tw, Height * 0.4f), StringAlignment.Near, StringAlignment.Near);
            Glyphs.Draw(g, open ? "up" : "down", Width - Theme.SF(18), cy, Theme.SF(14), Theme.Fade(hot ? Theme.Text : Theme.Muted, Alpha));
        }
    }

    /// <summary>
    /// Makes a dropdown button a toggle: clicking it while its list is open only closes the list.
    /// Windows can close the list before the button's click (the click outside) or after it (when the
    /// new list takes over), so both are handled: an open list is closed here, and a list that the same
    /// click just closed is not opened again.
    /// </summary>
    static class DropGuard
    {
        static ToolStripDropDown open;
        static Control openFor, closedBy;
        static int closedAt;

        /// <summary>
        /// Does something right after this, like freeing a menu that just closed. A menu can still be open while its window closes:
        /// then the window can't pass it on anymore, and the thread itself does.
        /// </summary>
        public static void Later(Control c, Action what)
        {
            if (c.IsHandleCreated && !c.IsDisposed) { try { c.BeginInvoke(what); return; } catch (InvalidOperationException) { } }
            var thread = System.Threading.SynchronizationContext.Current;
            if (thread != null) thread.Post(_ => what(), null);
        }

        /// <summary>Tracks a list shown under a button.</summary>
        public static void Watch(ToolStripDropDown dd, Control anchor)
        {
            open = dd;
            openFor = anchor;
            dd.Closed += (s, e) =>
            {
                if (open == dd) { open = null; openFor = null; }
                if (e.CloseReason != ToolStripDropDownCloseReason.AppClicked || anchor.IsDisposed) return;
                if (!anchor.ClientRectangle.Contains(anchor.PointToClient(Cursor.Position))) return;
                closedBy = anchor;
                closedAt = Environment.TickCount;
            };
        }

        /// <summary>
        /// Call when the button is pressed. True means "don't open": its list was open (now closed),
        /// or this same click just closed it.
        /// </summary>
        public static bool JustClosed(Control anchor)
        {
            if (open != null && openFor == anchor)   // still open, or closing but not closed yet
            {
                var dd = open;
                open = null; openFor = null; closedBy = null;
                if (!dd.IsDisposed && dd.Visible) dd.Close(ToolStripDropDownCloseReason.CloseCalled);
                return true;
            }
            bool hit = closedBy == anchor && unchecked(Environment.TickCount - closedAt) < 800;
            closedBy = null;
            return hit;
        }
    }

    /// <summary>
    /// The table that drops down from the theme button (and the title bar chip): every theme in a grid,
    /// dark ones first, then light ones. Big square cells with no gaps, so any spot picks a theme.
    /// </summary>
    class ThemeTable : Control
    {
        public const int Columns = 3;

        struct Cell { public int Index; public RectangleF R; }

        readonly List<Cell> cells = new List<Cell>();
        readonly List<KeyValuePair<string, float>> heads = new List<KeyValuePair<string, float>>();
        readonly int current;
        readonly string footer;
        RectangleF footRect;
        int hov = -1;            // position in cells, or FootHov for the footer row
        const int FootHov = -2;

        /// <summary>A theme was picked (its index).</summary>
        public event Action<int> Picked;
        /// <summary>The footer row was clicked.</summary>
        public event Action Footer;

        int CellH { get { return Theme.S(54); } }
        int HeadH { get { return Theme.S(28); } }

        public ThemeTable(int current, int width, string footer = null)
        {
            this.current = current;
            this.footer = footer;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            AccessibleName = "Themes";
            AccessibleRole = AccessibleRole.Table;

            float y = 0, cw = width / (float)Columns;
            foreach (bool light in new[] { false, true })
            {
                var list = new List<int>();
                for (int i = 0; i < Theme.Themes.Length; i++) if (Theme.Themes[i].Light == light) list.Add(i);
                if (list.Count == 0) continue;
                heads.Add(new KeyValuePair<string, float>(light ? "LIGHT THEMES" : "DARK THEMES", y));
                y += HeadH;
                for (int k = 0; k < list.Count; k++)
                {
                    var r = new RectangleF((k % Columns) * cw, y + (k / Columns) * CellH, cw, CellH);
                    cells.Add(new Cell { Index = list[k], R = r });
                    if (list[k] == current) hov = cells.Count - 1;
                }
                y += ((list.Count + Columns - 1) / Columns) * CellH;
            }
            if (footer != null)
            {
                y += Theme.S(6);
                footRect = new RectangleF(0, y, width, Theme.S(40));
                y = footRect.Bottom;
            }
            Size = new Size(width, (int)Math.Ceiling(y) + Theme.S(2));
        }

        int At(Point p)
        {
            for (int i = 0; i < cells.Count; i++) if (cells[i].R.Contains(p)) return i;
            if (footer != null && footRect.Contains(p)) return FootHov;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i != hov && i != -1) { hov = i; Invalidate(); }
            Cursor = i != -1 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            Press(At(e.Location));
        }

        void Press(int i)
        {
            if (i == FootHov) { var f = Footer; if (f != null) f(); }
            else if (i >= 0) { var h = Picked; if (h != null) h(cells[i].Index); }
        }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || k == Keys.Enter || k == Keys.Space || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int from = hov == FootHov ? cells.Count : Math.Max(0, hov);
            int to = -1;
            switch (e.KeyCode)
            {
                case Keys.Left: to = hov == FootHov ? cells.Count - 1 : Math.Max(0, from - 1); break;
                case Keys.Right: to = Math.Min(cells.Count - 1, from + 1); break;
                case Keys.Up: to = hov == FootHov ? cells.Count - 1 : Vertical(from, -1); break;
                case Keys.Down: to = hov == FootHov ? FootHov : Vertical(from, 1); break;
                case Keys.Enter:
                case Keys.Space: Press(hov); e.Handled = true; return;
            }
            if (to != -1 || e.KeyCode == Keys.Down)
            {
                if (to != -1 && to != hov) { hov = to; Invalidate(); if (to >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, to); }
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        /// <summary>The cell above or below (the closest one in the next row), or the footer past the last row.</summary>
        int Vertical(int from, int dir)
        {
            var c = cells[from].R;
            float cx = c.X + c.Width / 2f, best = float.MaxValue, rowY = float.NaN;
            int pick = -1;
            for (int i = 0; i < cells.Count; i++)
            {
                var r = cells[i].R;
                if (dir > 0 ? r.Y <= c.Y : r.Y >= c.Y) continue;
                // only the nearest row
                if (float.IsNaN(rowY) || (dir > 0 ? r.Y < rowY : r.Y > rowY)) { rowY = r.Y; best = float.MaxValue; pick = -1; }
                if (r.Y != rowY) continue;
                float d = Math.Abs(r.X + r.Width / 2f - cx);
                if (d < best) { best = d; pick = i; }
            }
            if (pick >= 0) return pick;
            return dir > 0 && footer != null ? FootHov : from;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            Theme.Hi(g);
            foreach (var h in heads)
                Theme.DrawText(g, h.Key, Theme.F(10.5f, true), Theme.Faint, new RectangleF(Theme.SF(12), h.Value, Width - Theme.SF(24), HeadH), StringAlignment.Near);
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                var t = Theme.Themes[c.Index];
                bool cur = c.Index == current, hot = i == hov;
                // clickable cells: square, and touching (no dead gaps between them)
                if (cur || hot)
                    using (var b = new SolidBrush(cur ? Theme.Fade(Theme.Accent1, hot ? 0.26f : 0.18f) : Theme.RaisedHover))
                        g.FillRectangle(b, c.R);
                float pad = Theme.SF(8), ph = c.R.Height - pad * 2, pw = ph * 1.5f;
                Picture(g, t, new RectangleF(c.R.X + pad, c.R.Y + pad, pw, ph));
                float tx = c.R.X + pad + pw + Theme.SF(8), right = c.R.Right - Theme.SF(6);
                if (cur) { Glyphs.Draw(g, "check", right - Theme.SF(8), c.R.Y + c.R.Height / 2f, Theme.SF(13), Theme.Accent2); right -= Theme.SF(20); }
                Theme.DrawText(g, t.Name, Theme.F(12.5f, cur), hot || cur ? Theme.Text : Theme.Mix(Theme.Muted, Theme.Text, 0.6f),
                    new RectangleF(tx, c.R.Y, Math.Max(Theme.SF(10), right - tx), c.R.Height), StringAlignment.Near);
            }
            if (footer != null)
            {
                using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawLine(pen, 0, footRect.Y - Theme.SF(3), Width, footRect.Y - Theme.SF(3));
                bool hot = hov == FootHov;
                if (hot) using (var b = new SolidBrush(Theme.RaisedHover)) g.FillRectangle(b, footRect);
                Theme.DrawText(g, footer, Theme.F(12.5f), hot ? Theme.Text : Theme.Muted,
                    new RectangleF(footRect.X + Theme.SF(12), footRect.Y, footRect.Width - Theme.SF(24), footRect.Height), StringAlignment.Near);
            }
        }

        /// <summary>A tiny picture of the app in a theme: its glows, the round start button and a glass card. A picture, so it keeps its rounding.</summary>
        internal static void Picture(Graphics g, Theme.ThemeSet t, RectangleF pv)
        {
            bool sq = Theme.Square;
            Theme.Square = false;
            try
            {
                var a = Theme.Accents[Math.Max(0, Math.Min(Theme.Accents.Length - 1, t.Accent))];
                using (var p = Theme.Round(pv, Theme.SF(6)))
                {
                    Backdrop.Preview(g, p, pv, t);
                    using (var pen = new Pen(t.CardBorder, 1f)) g.DrawPath(pen, p);
                }
                float pad = Math.Max(Theme.SF(3), pv.Height * 0.14f);
                float d = pv.Height * 0.46f;
                var btn = new RectangleF(pv.X + pad, pv.Y + (pv.Height - d) / 2f, d, d);
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(btn, a.A, a.B, 35f)) Theme.FillDot(g, b, btn);
                var card = new RectangleF(btn.Right + pad * 0.8f, pv.Y + pad, pv.Right - btn.Right - pad * 1.8f, pv.Height - pad * 2);
                using (var p = Theme.Round(card, Theme.SF(3)))
                {
                    using (var b = new SolidBrush(t.Glass.A > 0 ? t.Glass : t.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(t.Line.A > 0 ? t.Line : t.CardBorder, 1f)) g.DrawPath(pen, p);
                }
                float ip = Math.Max(2f, card.Height * 0.16f);
                var pill = new RectangleF(card.X + ip, card.Y + ip, card.Width * 0.55f, Math.Max(3f, card.Height * 0.2f));
                using (var p = Theme.Round(pill, pill.Height / 2f))
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(pill.X - 1, pill.Y, pill.Width + 2, pill.Height), a.A, a.B, 0f))
                    g.FillPath(b, p);
                using (var b = new SolidBrush(t.Muted))
                {
                    float lh = Math.Max(1.5f, card.Height * 0.07f);
                    g.FillRectangle(b, card.X + ip, pill.Bottom + card.Height * 0.14f, card.Width * 0.7f, lh);
                    g.FillRectangle(b, card.X + ip, pill.Bottom + card.Height * 0.32f, card.Width * 0.45f, lh);
                }
            }
            finally { Theme.Square = sq; }
        }

        /// <summary>Shows the table under a control. It closes itself when something is picked.</summary>
        public static ToolStripDropDown ShowUnder(Control anchor, ThemeTable table)
        {
            var dd = new ToolStripDropDown { Renderer = new Tray.DarkRenderer(), DropShadowEnabled = true, AutoSize = true };
            var host = new ToolStripControlHost(table) { AutoSize = false, Size = table.Size, Margin = Padding.Empty, Padding = Padding.Empty };
            dd.Items.Add(host);
            table.Picked += k => dd.Close();
            table.Footer += () => dd.Close();
            dd.Closed += (s, e) => DropGuard.Later(anchor, dd.Dispose);
            DropGuard.Watch(dd, anchor);
            // no room under it (the menu's chip sits at the bottom of the window): open it above
            var at = anchor.PointToScreen(Point.Empty);
            var room = Screen.FromControl(anchor).WorkingArea;
            int need = dd.GetPreferredSize(Size.Empty).Height + Theme.S(4);
            bool above = at.Y + anchor.Height + need > room.Bottom && at.Y - need >= room.Top;
            dd.Show(anchor, new Point(0, above ? -need : anchor.Height + Theme.S(4)));
            table.Focus();
            return dd;
        }
    }
}
