using System;
using System.Drawing;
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
            Theme.DrawText(g, Number.ToString(), Theme.F(11.5f, true), Theme.Fade(Color.White, Alpha), badge);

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

    /// <summary>The list that drops down from the macro picker: every macro, with its steps and hotkey, and a pencil to rename it.</summary>
    class SlotList : Control
    {
        public struct Item { public string Name; public int Steps; public string Key; }

        readonly Item[] items;
        readonly int current;
        int hov = -1;
        bool hovPen;

        /// <summary>A macro was picked (its index).</summary>
        public event Action<int> Picked;
        /// <summary>The pencil of a macro was clicked (its index).</summary>
        public event Action<int> Rename;

        int RowH { get { return Theme.S(40); } }
        int HeadH { get { return Theme.S(26); } }

        public SlotList(Item[] items, int current, int width)
        {
            this.items = items;
            this.current = current;
            hov = current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card;
            Size = new Size(width, HeadH + items.Length * RowH + Theme.S(2));
            AccessibleName = "Your macros";
            AccessibleRole = AccessibleRole.List;
        }

        RectangleF Row(int i) { return new RectangleF(0, HeadH + i * RowH, Width, RowH); }
        RectangleF PenBox(int i) { var r = Row(i); float s = Theme.SF(26); return new RectangleF(r.Right - Theme.SF(34) - s, r.Y + (r.Height - s) / 2f, s, s); }
        /// <summary>Where a click renames: the pencil's whole column, full row height (a bigger target than the icon).</summary>
        RectangleF PenHit(int i) { var r = Row(i); var b = PenBox(i); return new RectangleF(b.X - Theme.SF(4), r.Y, b.Width + Theme.SF(8), r.Height); }

        int RowAt(Point p)
        {
            if (p.Y < HeadH) return -1;
            int i = (p.Y - HeadH) / RowH;
            return i >= 0 && i < items.Length ? i : -1;
        }

        bool Empty(int i) { return items[i].Steps == 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = RowAt(e.Location);
            bool pen = i >= 0 && !Empty(i) && PenHit(i).Contains(e.Location);
            if (i != hov || pen != hovPen) { hov = i; hovPen = pen; Invalidate(); }
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = RowAt(e.Location);
            if (i < 0) return;
            if (!Empty(i) && PenHit(i).Contains(e.Location)) { var h = Rename; if (h != null) h(i); }
            else { var h = Picked; if (h != null) h(i); }
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.F2 || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                int n = items.Length;
                hov = ((hov < 0 ? current : hov) + (e.KeyCode == Keys.Down ? 1 : n - 1)) % n;
                hovPen = false;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.Focus, hov);
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Enter && hov >= 0) { var h = Picked; if (h != null) h(hov); e.Handled = true; return; }
            if (e.KeyCode == Keys.F2 && hov >= 0) { var h = Rename; if (h != null) h(hov); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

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
            Theme.DrawText(g, "YOUR MACROS", Theme.F(10.5f, true), Theme.Faint, new RectangleF(Theme.SF(12), 0, Width - Theme.SF(24), HeadH), StringAlignment.Near);
            for (int i = 0; i < items.Length; i++)
            {
                var r = Row(i);
                var it = items[i];
                bool cur = i == current, hot = i == hov, empty = Empty(i);
                if (cur || hot)
                    using (var p = Theme.Round(r, Theme.SF(9)))
                    using (var b = new SolidBrush(cur ? Theme.Fade(Theme.Accent1, hot ? 0.26f : 0.18f) : Theme.RaisedHover))
                        g.FillPath(b, p);

                float d = Theme.SF(22), cy = r.Y + r.Height / 2f;
                var badge = new RectangleF(r.X + Theme.SF(8), cy - d / 2f, d, d);
                if (cur) using (var b = Theme.Grad(badge, false)) Theme.FillDot(g, b, badge);
                else using (var b = new SolidBrush(Theme.Track)) Theme.FillDot(g, b, badge);
                Theme.DrawText(g, (i + 1).ToString(), Theme.F(10.5f, true), cur ? Color.White : empty ? Theme.Faint : Theme.Text, badge);

                // right side, from the edge in: check (current), pencil (on hover), hotkey, step count
                float right = r.Right - Theme.SF(10);
                if (cur) Glyphs.Draw(g, "check", right - Theme.SF(9), cy, Theme.SF(14), Theme.Accent2);
                right -= Theme.SF(26);
                if (hot && !empty)
                {
                    var pr = PenBox(i);
                    if (hovPen) using (var b = new SolidBrush(Theme.TrackHover)) g.FillRectangle(b, PenHit(i));
                    Glyphs.Draw(g, "pencil", pr.X + pr.Width / 2f, cy, Theme.SF(13), hovPen ? Theme.Text : Theme.Muted);
                }
                right -= Theme.SF(34);
                if (!string.IsNullOrEmpty(it.Key))
                {
                    var kf = Theme.F(10.5f, true);
                    float kw = Math.Max(Theme.SF(26), g.MeasureString(it.Key, kf).Width + Theme.SF(8));
                    var kr = new RectangleF(right - kw, cy - Theme.SF(10), kw, Theme.SF(20));
                    using (var p = Theme.Round(kr, Theme.SF(6)))
                    {
                        using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.12f))) g.FillPath(b, p);
                        using (var pen = new Pen(Theme.Fade(Theme.Accent2, 0.45f), 1f)) g.DrawPath(pen, p);
                    }
                    Theme.DrawText(g, it.Key, kf, Theme.Mix(Theme.Accent2, Theme.Text, Theme.Light ? 0.6f : 0.2f), kr);
                    right = kr.X - Theme.SF(8);
                }
                else right -= Theme.SF(34);   // keeps the step counts in one column
                string count = empty ? (hot && !cur ? "click to use it" : "") : it.Steps + (it.Steps == 1 ? " step" : " steps");
                float cw = count.Length == 0 ? 0 : g.MeasureString(count, Theme.F(11f)).Width + Theme.SF(4);
                if (cw > 0) Theme.DrawText(g, count, Theme.F(11f), empty ? Theme.Faint : Theme.Muted, new RectangleF(right - cw, r.Y, cw, r.Height), StringAlignment.Far);

                float tx = badge.Right + Theme.SF(10);
                string name = empty && IsDefaultName(it.Name, i) ? "Empty slot" : it.Name;
                Theme.DrawText(g, name, Theme.F(12.5f, !empty), empty ? Theme.Faint : Theme.Text,
                    new RectangleF(tx, r.Y, Math.Max(Theme.SF(20), right - cw - tx - Theme.SF(6)), r.Height), StringAlignment.Near);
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
