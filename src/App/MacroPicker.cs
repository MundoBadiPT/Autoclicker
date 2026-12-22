using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>The macro you are editing, as a dropdown button: number, full name, steps and hotkey.</summary>
    class MacroPicker : SkControl
    {
        public int Number = 1;
        public string Title = "", Sub = "";
        bool open;
        /// <summary>True while its list is showing (the arrow points up).</summary>
        public bool Open { get { return open; } set { if (open != value) { open = value; Invalidate(); } } }

        public void Set(int number, string title, string sub)
        {
            if (Number == number && Title == title && Sub == sub) return;
            Number = number; Title = title ?? ""; Sub = sub ?? "";
            AccessibleName = "Macro: " + Title + (Sub.Length > 0 ? ", " + Sub : "");
            Invalidate();
        }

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

            float d = Theme.SF(24), cy = Height / 2f;
            var badge = new RectangleF(Theme.SF(9), cy - d / 2f, d, d);
            using (var b = Theme.Grad(badge, false, Alpha)) Theme.FillDot(g, b, badge);
            Theme.DrawText(g, Number.ToString(), Theme.F(11.5f, true), Theme.Fade(Theme.OnAccent, Alpha), badge);

            float tx = badge.Right + Theme.SF(10), tw = Width - tx - Theme.SF(30);
            if (Sub.Length == 0)
                Theme.DrawText(g, Title, Theme.F(13f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(tx, 0, tw, Height), StringAlignment.Near);
            else
            {
                Theme.DrawText(g, Title, Theme.F(13f, true), Theme.Fade(Theme.Text, Alpha), new RectangleF(tx, 0, tw, Height * 0.56f), StringAlignment.Near, StringAlignment.Far);
                Theme.DrawText(g, Sub, Theme.F(11f), Theme.Fade(Theme.Muted, Alpha), new RectangleF(tx, Height * 0.56f, tw, Height * 0.4f), StringAlignment.Near, StringAlignment.Near);
            }
            Glyphs.Draw(g, open ? "up" : "down", Width - Theme.SF(16), cy, Theme.SF(14), Theme.Fade(hot ? Theme.Text : Theme.Muted, Alpha));
        }
    }

    /// <summary>
    /// The macro library that drops down from the macro picker: starred macros first, then the rest, then one empty slot
    /// for a new macro. Type to search names, notes and tags. Each row: number, name (and its note), steps, hotkey,
    /// a star to pin it to the top, and a pencil to rename it. Scrolls when there are more than fit.
    /// </summary>
    class SlotList : Control
    {
        public struct Item { public string Name; public int Steps; public string Key; public string Note; public string Tag; public bool Fav; }

        readonly Item[] items;
        readonly int current;
        List<int> view = new List<int>();   // slot indexes shown, in order
        string filter = "";
        int top;                            // first row shown (scrolled)
        int hov = -1;                       // row (in view) under the mouse / picked with the arrow keys
        int hovZone;                        // 0 row, 1 pencil, 2 star
        readonly ToolTip tip = new ToolTip { InitialDelay = 500, ReshowDelay = 100 };
        string tipText;
        const int MaxRows = 9;

        /// <summary>A macro was picked (its slot index).</summary>
        public event Action<int> Picked;
        /// <summary>The pencil of a macro was clicked (its slot index).</summary>
        public event Action<int> Rename;
        /// <summary>The star of a macro was clicked (its slot index).</summary>
        public event Action<int> Star;

        int RowH { get { return Theme.S(44); } }
        int HeadH { get { return Theme.S(30); } }
        int Rows { get { return Math.Max(1, (Height - HeadH) / RowH); } }

        public SlotList(Item[] items, int current, int width)
        {
            this.items = items;
            this.current = current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            BuildView();
            Size = new Size(width, HeadH + Math.Min(MaxRows, Math.Max(1, view.Count)) * RowH + Theme.S(2));
            hov = view.IndexOf(current);
            if (hov >= MaxRows) top = hov - MaxRows + 1;
            AccessibleName = "Your macros. Type to search.";
            AccessibleRole = AccessibleRole.List;
        }

        bool Used(int k)
        {
            var it = items[k];
            return it.Steps > 0 || it.Key != null || it.Fav || !string.IsNullOrEmpty(it.Note) || !string.IsNullOrEmpty(it.Tag) || !IsDefaultName(it.Name, k);
        }

        bool Empty(int slot) { return items[slot].Steps == 0; }

        /// <summary>Starred first, then the macros you use (by number), then the first empty slot (for a new one). The current one always shows.</summary>
        void BuildView()
        {
            var words = filter.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Func<int, bool> match = k =>
            {
                if (words.Length == 0) return true;
                var it = items[k];
                string hay = ((it.Name ?? "") + " " + (it.Note ?? "") + " " + (it.Tag ?? "") + " " + (k + 1)).ToLowerInvariant();
                return words.All(w => hay.Contains(w));
            };
            var used = Enumerable.Range(0, items.Length).Where(k => (Used(k) || k == current) && match(k)).ToList();
            view = used.Where(k => items[k].Fav).Concat(used.Where(k => !items[k].Fav)).ToList();
            if (words.Length == 0)
            {
                var free = Enumerable.Range(0, items.Length).Where(k => !Used(k) && k != current).Take(1).ToList();
                view.AddRange(free);   // one empty slot, for a new macro
            }
            top = Math.Max(0, Math.Min(top, view.Count - Rows));
            if (hov >= view.Count) hov = view.Count - 1;
        }

        RectangleF Row(int r) { return new RectangleF(0, HeadH + (r - top) * RowH, Width, RowH); }
        RectangleF PenBox(int r) { var b = Row(r); float s = Theme.SF(26); return new RectangleF(b.Right - Theme.SF(34) - s, b.Y + (b.Height - s) / 2f, s, s); }
        /// <summary>Where a click renames: the pencil's whole column, full row height (a bigger target than the icon).</summary>
        RectangleF PenHit(int r) { var b = Row(r); var p = PenBox(r); return new RectangleF(p.X - Theme.SF(4), b.Y, p.Width + Theme.SF(8), b.Height); }
        RectangleF StarHit(int r) { var p = PenHit(r); return new RectangleF(p.X - Theme.SF(36), p.Y, Theme.SF(36), p.Height); }

        int RowAt(Point p)
        {
            if (p.Y < HeadH) return -1;
            int r = top + (p.Y - HeadH) / RowH;
            return r >= 0 && r < view.Count && r < top + Rows ? r : -1;
        }

        int ZoneAt(int r, Point p)
        {
            if (r < 0 || Empty(view[r]) && !items[view[r]].Fav) return 0;
            if (PenHit(r).Contains(p)) return 1;
            if (StarHit(r).Contains(p)) return 2;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int r = RowAt(e.Location);
            int z = ZoneAt(r, e.Location);
            if (r != hov || z != hovZone) { hov = r; hovZone = z; Invalidate(); }
            Cursor = r >= 0 ? Cursors.Hand : Cursors.Default;
            string t = r < 0 ? null : z == 1 ? "Rename" : z == 2 ? (items[view[r]].Fav ? "Unstar: stop pinning it to the top" : "Star: pin it to the top")
                     : string.IsNullOrEmpty(items[view[r]].Note) ? null : items[view[r]].Note;
            if (t != tipText) { tipText = t; tip.SetToolTip(this, t); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int was = top;
            top = Math.Max(0, Math.Min(view.Count - Rows, top - Math.Sign(e.Delta) * 2));
            if (top != was) { hov = RowAt(PointToClient(MousePosition)); Invalidate(); }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int r = RowAt(e.Location);
            if (r < 0) return;
            int k = view[r], z = ZoneAt(r, e.Location);
            if (z == 1) { var h = Rename; if (h != null) h(k); }
            else if (z == 2) { var h = Star; if (h != null) h(k); var it = items[k]; it.Fav = !it.Fav; items[k] = it; BuildView(); Invalidate(); }
            else { var h = Picked; if (h != null) h(k); }
        }

        protected override bool IsInputKey(Keys k)
        {
            return k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.F2 || k == Keys.Back || k == Keys.PageUp || k == Keys.PageDown || base.IsInputKey(k);
        }

        void Show(int r)
        {
            if (r < top) top = r;
            else if (r >= top + Rows) top = r - Rows + 1;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = view.Count;
            if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown) && n > 0)
            {
                int step = e.KeyCode == Keys.PageUp || e.KeyCode == Keys.PageDown ? Rows : 1;
                bool down = e.KeyCode == Keys.Down || e.KeyCode == Keys.PageDown;
                hov = hov < 0 ? 0 : step == 1 ? (hov + (down ? 1 : n - 1)) % n : Math.Max(0, Math.Min(n - 1, hov + (down ? step : -step)));
                hovZone = 0;
                Show(hov);
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.Focus, hov);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter && hov >= 0 && hov < n) { var h = Picked; if (h != null) h(view[hov]); e.Handled = true; return; }
            if (e.KeyCode == Keys.F2 && hov >= 0 && hov < n) { var h = Rename; if (h != null) h(view[hov]); e.Handled = true; return; }
            if (e.KeyCode == Keys.Back && filter.Length > 0) { SetFilter(filter.Substring(0, filter.Length - 1)); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && filter.Length < 30) { SetFilter(filter + e.KeyChar); e.Handled = true; return; }
            base.OnKeyPress(e);
        }

        void SetFilter(string f)
        {
            filter = f;
            BuildView();
            hov = view.Count > 0 ? 0 : -1;
            top = 0;
            Invalidate();
        }

        protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Square = true;   // clickable rows: square, and no gaps between them
            try { PaintRows(e.Graphics); }
            finally { Theme.Square = false; }
        }

        void PaintRows(Graphics g)
        {
            g.Clear(Theme.Card);
            Theme.Hi(g);
            var head = new RectangleF(Theme.SF(12), 0, Width - Theme.SF(24), HeadH);
            if (filter.Length == 0)
            {
                Theme.DrawText(g, "YOUR MACROS", Theme.F(10.5f, true), Theme.Faint, head, StringAlignment.Near);
                Theme.DrawText(g, "type to search", Theme.F(10.5f), Theme.Faint, head, StringAlignment.Far);
            }
            else
            {
                Glyphs.Draw(g, "search", head.X + Theme.SF(6), HeadH / 2f, Theme.SF(12), Theme.Accent2);
                Theme.DrawText(g, filter + "|", Theme.F(12f, true), Theme.Text, new RectangleF(head.X + Theme.SF(18), 0, head.Width - Theme.SF(18), HeadH), StringAlignment.Near);
                Theme.DrawText(g, view.Count == 0 ? "no match" : view.Count + (view.Count == 1 ? " match" : " matches"), Theme.F(10.5f), Theme.Faint, head, StringAlignment.Far);
            }
            var clip = g.Clip;
            g.SetClip(new RectangleF(0, HeadH, Width, Height - HeadH));
            for (int r = top; r < view.Count && r < top + Rows + 1; r++) PaintRow(g, r);
            g.Clip = clip;
            // more below / above: a thin bar on the right edge
            if (view.Count > Rows)
            {
                float trackH = Height - HeadH - Theme.SF(8), barH = Math.Max(Theme.SF(20), trackH * Rows / view.Count);
                float y = HeadH + Theme.SF(4) + (trackH - barH) * top / Math.Max(1, view.Count - Rows);
                using (var b = new SolidBrush(Theme.Fade(Theme.Muted, 0.5f))) g.FillRectangle(b, Width - Theme.SF(4), y, Theme.SF(3), barH);
            }
        }

        void PaintRow(Graphics g, int r)
        {
            int i = view[r];
            var row = Row(r);
            var it = items[i];
            bool cur = i == current, hot = r == hov, empty = Empty(i) && !it.Fav;
            if (cur || hot)
                using (var b = new SolidBrush(cur ? Theme.Fade(Theme.Accent1, hot ? 0.26f : 0.18f) : Theme.RaisedHover))
                    g.FillRectangle(b, row);

            float d = Theme.SF(22), cy = row.Y + row.Height / 2f;
            var badge = new RectangleF(row.X + Theme.SF(8), cy - d / 2f, d, d);
            if (cur) using (var b = Theme.Grad(badge, false)) Theme.FillDot(g, b, badge);
            else using (var b = new SolidBrush(Theme.Track)) Theme.FillDot(g, b, badge);
            Theme.DrawText(g, (i + 1).ToString(), Theme.F(10.5f, true), cur ? Theme.OnAccent : empty ? Theme.Faint : Theme.Text, badge);

            // right side, from the edge in: check (current), pencil (on hover), star, hotkey, step count
            float right = row.Right - Theme.SF(10);
            if (cur) Glyphs.Draw(g, "check", right - Theme.SF(9), cy, Theme.SF(14), Theme.Accent2);
            if (!empty)
            {
                if (hot)
                {
                    var pr = PenBox(r);
                    if (hovZone == 1) using (var b = new SolidBrush(Theme.TrackHover)) g.FillRectangle(b, PenHit(r));
                    Glyphs.Draw(g, "pencil", pr.X + pr.Width / 2f, cy, Theme.SF(13), hovZone == 1 ? Theme.Text : Theme.Muted);
                }
                var sr = StarHit(r);
                if (hot && hovZone == 2) using (var b = new SolidBrush(Theme.TrackHover)) g.FillRectangle(b, sr);
                if (it.Fav || hot)
                    Glyphs.Draw(g, it.Fav ? "starfill" : "star", sr.X + sr.Width / 2f, cy, Theme.SF(14), it.Fav ? Theme.Accent2 : hovZone == 2 ? Theme.Text : Theme.Faint);
                right = sr.X - Theme.SF(4);
            }
            else right -= Theme.SF(26 + 34 + 36);
            if (!string.IsNullOrEmpty(it.Key))
            {
                var kf = Theme.F(10.5f, true);
                float kw = Math.Max(Theme.SF(26), g.MeasureString(it.Key, kf).Width + Theme.SF(8));
                var kr = new RectangleF(right - kw, cy - Theme.SF(10), kw, Theme.SF(20));
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.12f))) g.FillRectangle(b, kr);
                using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.45f), 1f)) g.DrawRectangle(pen, kr.X, kr.Y, kr.Width, kr.Height);
                Theme.DrawText(g, it.Key, kf, Theme.Mix(Theme.Accent2, Theme.Text, Theme.Light ? 0.6f : 0.2f), kr);
                right = kr.X - Theme.SF(8);
            }
            string count = empty ? (hot && !cur ? "click to use it" : "") : it.Steps + (it.Steps == 1 ? " step" : " steps");
            float cw = count.Length == 0 ? 0 : g.MeasureString(count, Theme.F(11f)).Width + Theme.SF(4);
            if (cw > 0) Theme.DrawText(g, count, Theme.F(11f), empty ? Theme.Faint : Theme.Muted, new RectangleF(right - cw, row.Y, cw, row.Height), StringAlignment.Far);

            float tx = badge.Right + Theme.SF(10), tw = Math.Max(Theme.SF(20), right - cw - tx - Theme.SF(6));
            string name = empty && IsDefaultName(it.Name, i) ? "Empty slot" : it.Name;
            string sub = (string.IsNullOrEmpty(it.Tag) ? "" : "#" + it.Tag + "  ") + (it.Note ?? "");
            if (sub.Trim().Length == 0)
                Theme.DrawText(g, name, Theme.F(12.5f, !empty), empty ? Theme.Faint : Theme.Text, new RectangleF(tx, row.Y, tw, row.Height), StringAlignment.Near);
            else
            {
                Theme.DrawText(g, name, Theme.F(12.5f, !empty), Theme.Text, new RectangleF(tx, row.Y + Theme.SF(3), tw, row.Height * 0.52f), StringAlignment.Near, StringAlignment.Far);
                Theme.DrawText(g, sub.Trim(), Theme.F(10.5f), Theme.Muted, new RectangleF(tx, row.Y + row.Height * 0.54f, tw, row.Height * 0.4f), StringAlignment.Near, StringAlignment.Near);
            }
        }

        static bool IsDefaultName(string name, int i) { return string.IsNullOrEmpty(name) || name == "Macro " + (i + 1); }

        /// <summary>Shows the list under a control. The list closes itself when something is picked.</summary>
        public static ToolStripDropDown ShowUnder(Control anchor, SlotList list)
        {
            var dd = new ToolStripDropDown { Renderer = new Tray.DarkRenderer(), DropShadowEnabled = true, AutoSize = true };
            var host = new ToolStripControlHost(list) { AutoSize = false, Size = list.Size, Margin = Padding.Empty, Padding = Padding.Empty };
            dd.Items.Add(host);
            list.Picked += k => dd.Close();
            list.Rename += k => dd.Close();
            dd.Closed += (s, e) => anchor.BeginInvoke(new Action(dd.Dispose));
            DropGuard.Watch(dd, anchor);
            dd.Show(anchor, new Point(0, anchor.Height + Theme.S(4)));
            list.Focus();
            return dd;
        }
    }
}
