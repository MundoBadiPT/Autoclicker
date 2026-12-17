using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// A light, owner-drawn table: click a column title to sort (click again to flip), scroll with the wheel
    /// or the bar, hover highlights a row. Only the rows you can see are drawn, so thousands of rows stay fast.
    /// </summary>
    class TableView : Control, IWheelTarget
    {
        public class Column
        {
            public string Title;
            public float Weight = 1;
            public StringAlignment Align = StringAlignment.Near;
            public Func<object, string> Text;          // what to show
            public Func<object, IComparable> Key;      // what to sort by
        }

        public readonly List<Column> Columns = new List<Column>();
        List<object> rows = new List<object>();
        public string EmptyText = "Nothing here yet.";
        int sortCol = 0;
        bool sortDesc = true;
        int scroll, hover = -1, hoverHead = -1;
        bool dragBar;
        int dragY, dragScroll;
        public event EventHandler Sorted;
        /// <summary>A row was clicked (null: rows can't be clicked).</summary>
        public Action<object> RowClicked;

        int RowH { get { return Theme.S(30); } }
        int HeadH { get { return Theme.S(30); } }
        int BarW { get { return Theme.S(6); } }
        int ViewH { get { return Math.Max(1, Height - HeadH); } }
        int MaxScroll { get { return Math.Max(0, rows.Count * RowH - ViewH); } }

        public TableView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.Table;
        }

        public int SortColumn { get { return sortCol; } }
        public bool SortDescending { get { return sortDesc; } }
        public IList<object> Rows { get { return rows; } }

        /// <summary>Shows these rows, sorted by the current column. Keeps the scroll position when it can.</summary>
        public void SetRows(IEnumerable<object> items)
        {
            rows = items.ToList();
            ApplySort();
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            AccessibleDescription = rows.Count + " rows";
            Invalidate();
        }

        public void SortBy(int col, bool desc)
        {
            sortCol = Math.Max(0, Math.Min(Columns.Count - 1, col));
            sortDesc = desc;
            ApplySort();
            Invalidate();
        }

        void ApplySort()
        {
            if (Columns.Count == 0 || Columns[sortCol].Key == null) return;
            var key = Columns[sortCol].Key;
            // stable sort: equal values keep their order
            var idx = rows.Select((r, i) => new { r, i, k = key(r) }).ToList();
            idx.Sort((a, b) =>
            {
                int c = a.k == null ? (b.k == null ? 0 : -1) : b.k == null ? 1 : a.k.CompareTo(b.k);
                if (sortDesc) c = -c;
                return c != 0 ? c : a.i.CompareTo(b.i);
            });
            rows = idx.Select(x => x.r).ToList();
        }

        float[] Edges()
        {
            float w = Width - (MaxScroll > 0 ? BarW + Theme.S(6) : 0);
            float total = Columns.Sum(c => c.Weight);
            var e = new float[Columns.Count + 1];
            for (int i = 0; i < Columns.Count; i++) e[i + 1] = e[i] + w * Columns[i].Weight / total;
            return e;
        }

        public void Wheel(int delta)
        {
            int before = scroll;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - Math.Sign(delta) * RowH * 3));
            if (scroll == before)
            {
                for (var p = Parent; p != null; p = p.Parent) { var w = p as IWheelTarget; if (w != null) { w.Wheel(delta); return; } }
                return;
            }
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e) { Wheel(e.Delta); }

        RectangleF Thumb()
        {
            float th = Math.Max(Theme.SF(28), ViewH * (float)ViewH / Math.Max(1, rows.Count * RowH));
            float ty = HeadH + (MaxScroll == 0 ? 0 : scroll * (ViewH - th) / MaxScroll);
            return new RectangleF(Width - BarW, ty, BarW, th);
        }

        int HeadAt(Point p)
        {
            if (p.Y >= HeadH) return -1;
            var e = Edges();
            for (int i = 0; i < Columns.Count; i++) if (p.X >= e[i] && p.X < e[i + 1]) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragBar)
            {
                float th = Thumb().Height;
                scroll = Math.Max(0, Math.Min(MaxScroll, dragScroll + (int)((e.Y - dragY) * MaxScroll / Math.Max(1f, ViewH - th))));
                Invalidate();
                return;
            }
            int h = e.Y >= HeadH && e.X < Width - BarW - Theme.S(4) ? (e.Y - HeadH + scroll) / RowH : -1;
            if (h >= rows.Count) h = -1;
            int hh = HeadAt(e.Location);
            Cursor = hh >= 0 || (h >= 0 && RowClicked != null) ? Cursors.Hand : Cursors.Default;
            if (h != hover || hh != hoverHead) { hover = h; hoverHead = hh; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; hoverHead = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (MaxScroll > 0 && e.X >= Width - BarW - Theme.S(4) && e.Y >= HeadH)
            {
                var t = Thumb();
                if (e.Y < t.Top || e.Y > t.Bottom)
                    scroll = Math.Max(0, Math.Min(MaxScroll, (int)((e.Y - HeadH - t.Height / 2f) * MaxScroll / Math.Max(1f, ViewH - t.Height))));
                dragBar = true; dragY = e.Y; dragScroll = scroll; Capture = true;
                Invalidate();
                return;
            }
            int col = HeadAt(e.Location);
            if (col >= 0 && Columns[col].Key != null)
            {
                // a new column starts with the biggest / newest first; clicking again flips it
                SortBy(col, col == sortCol ? !sortDesc : true);
                scroll = 0;
                var h = Sorted; if (h != null) h(this, EventArgs.Empty);
                return;
            }
            int row = e.Y >= HeadH && e.X < Width - BarW - Theme.S(4) ? (e.Y - HeadH + scroll) / RowH : -1;
            if (row >= 0 && row < rows.Count && RowClicked != null) RowClicked(rows[row]);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragBar = false; Capture = false; }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            if (!Backdrop.Paint(g, this)) g.Clear(BackColor);
            Theme.Hi(g);
            var e = Edges();
            float pad = Theme.SF(5);

            // header
            var head = new RectangleF(0, 0, e[Columns.Count], HeadH - Theme.SF(4));
            using (var p = Theme.Round(head, Theme.SF(8))) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
            for (int i = 0; i < Columns.Count; i++)
            {
                var c = Columns[i];
                var r = new RectangleF(e[i] + pad, 0, e[i + 1] - e[i] - pad * 2, head.Height);
                bool on = i == sortCol;
                Color col = on ? Theme.Accent2 : hoverHead == i ? Theme.Text : Theme.Muted;
                string t = c.Title + (on ? (sortDesc ? "  ▼" : "  ▲") : "");
                Theme.DrawText(g, t, Theme.F(10.5f, true), col, r, c.Align);
            }

            // rows (only the visible ones)
            g.SetClip(new RectangleF(0, HeadH, Width, ViewH));
            if (rows.Count == 0)
                Theme.DrawText(g, EmptyText, Theme.F(12f), Theme.Muted, new RectangleF(Theme.SF(10), HeadH, Width - Theme.SF(20), ViewH), StringAlignment.Center, StringAlignment.Center, true);
            int first = scroll / RowH, last = Math.Min(rows.Count - 1, (scroll + ViewH) / RowH);
            var font = Theme.F(11f);
            for (int ri = first; ri <= last; ri++)
            {
                float y = HeadH + ri * RowH - scroll;
                var rr = new RectangleF(0, y + 1, e[Columns.Count], RowH - 2);
                if (ri == hover) using (var p = Theme.Round(rr, Theme.SF(6))) using (var b = new SolidBrush(Theme.TrackHover)) g.FillPath(b, p);
                else if (ri % 2 == 1) using (var p = Theme.Round(rr, Theme.SF(6))) using (var b = new SolidBrush(Theme.Fade(Theme.Track, 0.45f))) g.FillPath(b, p);
                for (int i = 0; i < Columns.Count; i++)
                {
                    var c = Columns[i];
                    string t = c.Text != null ? c.Text(rows[ri]) : "";
                    var r = new RectangleF(e[i] + pad, y, e[i + 1] - e[i] - pad * 2, RowH);
                    Theme.DrawText(g, t, font, i == 0 ? Theme.Text : Theme.Muted, r, c.Align);
                }
            }
            g.ResetClip();

            if (MaxScroll > 0)
            {
                var track = new RectangleF(Width - BarW, HeadH, BarW, ViewH);
                using (var p = Theme.Round(track, BarW / 2f)) using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
                using (var p = Theme.Round(Thumb(), BarW / 2f)) using (var b = new SolidBrush(dragBar ? Theme.Muted : Theme.Faint)) g.FillPath(b, p);
            }
        }
    }
}
