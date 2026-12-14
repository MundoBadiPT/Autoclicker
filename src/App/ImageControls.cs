using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>What "Test all now" (or the live finder) says about one picture.</summary>
    class PicNote
    {
        public string Text;
        public int Kind;      // 1 good (found), 2 bad (not found), 3 info
        public int Until;     // Environment.TickCount after which it fades out (0 = stays)
    }

    /// <summary>
    /// The pictures as a grid of big tiles. Click a tile to turn it on or off, drag one to change the order
    /// (the first picture found wins), and use the ··· corner (or right-click) for its menu.
    /// </summary>
    class TileGrid : SkControl, IWheelTarget
    {
        public List<Template> Items = new List<Template>();
        public Func<Template, bool> IsOn = t => false;
        public Func<Template, int> Order = t => 0;          // 1, 2, 3... for pictures that are on (0 = no number)
        public Func<Template, string> Sub = t => "";        // the small line under the name
        public Func<Template, PicNote> Note = t => null;    // a strip over the picture (found / not found)
        public string EmptyText = "";
        public bool Live;                                    // a run is going: locked, but drawn bright (it shows what's found)
        public event Action<Template> Toggle;
        public event Action<Template, Point> Menu;
        public event Action<int, int> Moved;                 // from, to (indexes in Items)

        public const int Cols = 3;
        public static float TileH { get { return Theme.SF(110); } }
        static float Gap { get { return Theme.SF(8); } }
        float scroll;
        int hov = -1, hovZone = -1, kf = -1;   // zone 0 tile, 1 the ··· corner
        int downIdx = -1, dropIdx = -1;
        Point downPt;
        bool dragging;

        protected override bool KeyFocusable { get { return Items.Count > 0; } }
        float BarW { get { return Theme.SF(10); } }
        float TileW { get { return (Width - BarW - Gap * (Cols - 1)) / Cols; } }
        float ContentH { get { int rows = (Items.Count + Cols - 1) / Cols; return rows == 0 ? 0 : rows * TileH + (rows - 1) * Gap; } }
        float MaxScroll { get { return Math.Max(0, ContentH - Height); } }

        public RectangleF TileRect(int i)
        {
            int r = i / Cols, c = i % Cols;
            return new RectangleF(c * (TileW + Gap), r * (TileH + Gap) - scroll, TileW, TileH);
        }

        RectangleF MoreRect(RectangleF t) { float s = Theme.SF(30); return new RectangleF(t.Right - s, t.Bottom - s, s, s); }
        static RectangleF ThumbRect(RectangleF t) { return new RectangleF(t.X + Theme.SF(6), t.Y + Theme.SF(6), t.Width - Theme.SF(12), Theme.SF(60)); }

        int IndexAt(Point p)
        {
            for (int i = 0; i < Items.Count; i++) if (TileRect(i).Contains(p)) return i;
            return -1;
        }

        public void SetItems(List<Template> items)
        {
            Items = items ?? new List<Template>();
            scroll = Math.Min(scroll, MaxScroll);
            if (kf >= Items.Count) kf = Items.Count - 1;
            hov = -1;
            Invalidate();
        }

        public void ScrollTo(int i)
        {
            if (i < 0 || i >= Items.Count) return;
            var r = TileRect(i);
            if (r.Top < 0) scroll += r.Top;
            else if (r.Bottom > Height) scroll += r.Bottom - Height;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            Invalidate();
        }

        public void Wheel(int delta)
        {
            if (MaxScroll <= 0) return;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll - delta * (TileH + Gap) / 120f));
            Invalidate();
        }

        protected override bool Hit(Point p) { return IndexAt(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (downIdx >= 0 && e.Button == MouseButtons.Left && !Locked && Items.Count > 1)
            {
                if (!dragging && (Math.Abs(e.X - downPt.X) > Theme.S(6) || Math.Abs(e.Y - downPt.Y) > Theme.S(6))) dragging = true;
                if (dragging)
                {
                    // scroll when dragging near the top or bottom edge
                    if (e.Y < Theme.S(12)) scroll = Math.Max(0, scroll - Theme.SF(8));
                    else if (e.Y > Height - Theme.S(12)) scroll = Math.Min(MaxScroll, scroll + Theme.SF(8));
                    int d = DropAt(e.Location);
                    if (d != dropIdx) dropIdx = d;
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }
            }
            int h = IndexAt(e.Location);
            int z = h >= 0 && MoreRect(TileRect(h)).Contains(e.Location) ? 1 : 0;
            if (h != hov || z != hovZone) { hov = h; hovZone = z; Invalidate(); }
        }

        /// <summary>The slot a dragged tile goes to: the tile under the mouse (or the last one).</summary>
        int DropAt(Point p)
        {
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < Items.Count; i++)
            {
                var r = TileRect(i);
                double dx = p.X - (r.X + r.Width / 2), dy = p.Y - (r.Y + r.Height / 2);
                double d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Focused && KeyFocusable) Focus();
            downIdx = IndexAt(e.Location);
            downPt = e.Location;
            dragging = false;
            dropIdx = -1;
            if (downIdx >= 0) kf = downIdx;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int was = downIdx;
            bool drag = dragging;
            downIdx = -1; dragging = false;
            pressed = false;
            Cursor = Cursors.Default;
            if (Locked) { Invalidate(); return; }
            if (drag)
            {
                int to = dropIdx; dropIdx = -1;
                Invalidate();
                if (was >= 0 && to >= 0 && to != was) { var h = Moved; if (h != null) h(was, to); }
                return;
            }
            Invalidate();
            int i = IndexAt(e.Location);
            if (i < 0 || i != was) return;
            if (e.Button == MouseButtons.Right || MoreRect(TileRect(i)).Contains(e.Location)) { RaiseMenu(i, e.Location); return; }
            if (e.Button == MouseButtons.Left) { var h = Toggle; if (h != null) h(Items[i]); }
        }

        void RaiseMenu(int i, Point p) { var h = Menu; if (h != null) h(Items[i], p); }

        protected override bool IsInputKey(Keys k)
        {
            k &= Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Items.Count > 0 && !Locked)
            {
                int k = Math.Max(0, kf);
                int n = k;
                bool alt = e.Alt;
                if (e.KeyCode == Keys.Left) n = k - 1;
                else if (e.KeyCode == Keys.Right) n = k + 1;
                else if (e.KeyCode == Keys.Up) n = k - Cols;
                else if (e.KeyCode == Keys.Down) n = k + Cols;
                if (n != k || (kf < 0 && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)))
                {
                    n = Math.Max(0, Math.Min(Items.Count - 1, n));
                    if (alt && kf >= 0 && n != kf) { var h = Moved; int from = kf; kf = n; if (h != null) h(from, n); }
                    else kf = n;
                    ScrollTo(kf);
                    e.Handled = e.SuppressKeyPress = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyActivate()
        {
            if (kf < 0 || kf >= Items.Count) return;
            var h = Toggle; if (h != null) h(Items[kf]);
        }

        protected override void OnMenuKey()
        {
            if (kf < 0 || kf >= Items.Count) return;
            var r = TileRect(kf);
            RaiseMenu(kf, new Point((int)r.X + Theme.S(20), (int)r.Bottom));
        }

        public Template Focus0 { get { return kf >= 0 && kf < Items.Count ? Items[kf] : null; } }

        protected override void Draw(Graphics g)
        {
            if (Items.Count == 0)
            {
                Theme.DrawText(g, EmptyText, Theme.F(12.5f), Theme.Muted, new RectangleF(Theme.SF(20), 0, Width - Theme.SF(40), Height), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }
            var clip = g.Clip;
            for (int i = 0; i < Items.Count; i++)
            {
                var r = TileRect(i);
                if (r.Bottom < 0 || r.Top > Height) continue;
                DrawTile(g, i, r);
            }
            // where a dragged tile will land
            if (dragging && dropIdx >= 0 && downIdx >= 0)
            {
                var r = TileRect(dropIdx);
                float x = dropIdx > downIdx ? r.Right + Gap / 2 : r.Left - Gap / 2;
                using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, x - Theme.SF(1.5f), r.Top, Theme.SF(3), r.Height);
            }
            // scrollbar
            if (MaxScroll > 0)
            {
                float track = Height, thumb = Math.Max(Theme.SF(30), track * Height / ContentH);
                float y = (track - thumb) * scroll / MaxScroll;
                using (var b = new SolidBrush(Theme.Fade(Theme.Muted, 0.45f)))
                    g.FillRectangle(b, Width - Theme.SF(5), y, Theme.SF(4), thumb);
            }
        }

        void DrawTile(Graphics g, int i, RectangleF r)
        {
            var t = Items[i];
            bool on = IsOn(t);
            bool hot = i == hov && !Locked && !dragging;
            bool moving = dragging && i == downIdx;
            float a = (Locked && !Live ? 0.4f : 1f) * (moving ? 0.5f : 1f);
            using (var p = new GraphicsPath()) { p.AddRectangle(r); Theme.FillGlassHover(g, p, hot, a); }
            var th = ThumbRect(r);
            // a checkerboard shows see-through parts of the picture
            using (var b1 = new SolidBrush(Theme.Fade(Color.FromArgb(26, 29, 46), 0.9f * a)))
            using (var b2 = new SolidBrush(Theme.Fade(Color.FromArgb(36, 40, 58), 0.9f * a)))
            {
                g.FillRectangle(b1, th);
                float cs = Theme.SF(6);
                var old = g.Clip;
                g.SetClip(th, CombineMode.Intersect);
                for (float yy = th.Top; yy < th.Bottom; yy += cs)
                    for (float xx = th.Left + (((int)((yy - th.Top) / cs)) % 2) * cs; xx < th.Right; xx += cs * 2)
                        g.FillRectangle(b2, xx, yy, cs, cs);
                g.Clip = old;
            }
            var img = t.Big ?? t.Thumb;
            if (img != null)
            {
                float s = Math.Min((th.Width - Theme.SF(8)) / img.Width, (th.Height - Theme.SF(8)) / img.Height);
                if (t.Big != null) s = Math.Min(s, 2f);
                float w = img.Width * s, h = img.Height * s;
                var ia = new System.Drawing.Imaging.ImageAttributes();
                if (a < 1f)
                {
                    var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = a };
                    ia.SetColorMatrix(cm);
                }
                var ip = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(img, new Rectangle((int)(th.X + (th.Width - w) / 2), (int)(th.Y + (th.Height - h) / 2), (int)w, (int)h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                g.InterpolationMode = ip;
                ia.Dispose();
            }
            // found / not found strip over the bottom of the picture
            var note = Note(t);
            if (note != null && !string.IsNullOrEmpty(note.Text))
            {
                var nr = new RectangleF(th.X, th.Bottom - Theme.SF(20), th.Width, Theme.SF(20));
                Color bg = note.Kind == 1 ? Color.FromArgb(74, 222, 128) : note.Kind == 2 ? Color.FromArgb(11, 13, 26) : Theme.Accent1;
                Color fg = note.Kind == 1 ? Color.FromArgb(8, 36, 15) : note.Kind == 2 ? Color.FromArgb(200, 205, 228) : Color.White;
                using (var b = new SolidBrush(Theme.Fade(bg, 0.92f * a))) g.FillRectangle(b, nr);
                Theme.DrawText(g, note.Text, Theme.F(10.5f, true), Theme.Fade(fg, a), nr);
            }
            // order number and the "on" check
            int ord = Order(t);
            if (on && ord > 0)
            {
                var or = new RectangleF(th.X + Theme.SF(4), th.Y + Theme.SF(4), Theme.SF(22), Theme.SF(20));
                using (var b = new SolidBrush(Color.FromArgb((int)(220 * a), 11, 13, 26))) g.FillRectangle(b, or);
                Theme.DrawText(g, ord.ToString(), Theme.F(11f, true), Theme.Fade(Color.FromArgb(196, 181, 255), a), or);
            }
            var cr = new RectangleF(th.Right - Theme.SF(24), th.Y + Theme.SF(4), Theme.SF(20), Theme.SF(20));
            if (on)
            {
                using (var b = Theme.Grad(cr, true)) g.FillRectangle(b, cr);
                Glyphs.Draw(g, "check", cr.X + cr.Width / 2, cr.Y + cr.Height / 2, Theme.SF(12), Color.White);
            }
            else if (hot)
            {
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.7f), Theme.SF(1.5f))) g.DrawRectangle(pen, cr.X, cr.Y, cr.Width, cr.Height);
            }
            // name, then the small line
            float ty = th.Bottom + Theme.SF(6);
            var more = MoreRect(r);
            Theme.DrawText(g, t.Name, Theme.F(12.5f, true), Theme.Fade(on ? Theme.Text : Theme.Muted, a),
                new RectangleF(r.X + Theme.SF(8), ty, r.Width - Theme.SF(16) - more.Width, Theme.SF(18)), StringAlignment.Near);
            Theme.DrawText(g, Sub(t), Theme.F(10.5f), Theme.Fade(on ? Theme.Muted : Theme.Faint, a),
                new RectangleF(r.X + Theme.SF(8), ty + Theme.SF(18), r.Width - Theme.SF(16) - more.Width, Theme.SF(16)), StringAlignment.Near);
            bool mh = hot && hovZone == 1;
            if (mh) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.25f))) g.FillRectangle(b, more);
            Glyphs.Draw(g, "more", more.X + more.Width / 2, more.Y + more.Height / 2, Theme.SF(14), Theme.Fade(mh ? Theme.Text : Theme.Muted, a));
            // border: accent when on, keyboard focus ring
            if (on || (i == kf && Focused && ShowFocusCues))
            {
                Color bc = i == kf && Focused && ShowFocusCues ? Theme.Accent2 : Theme.Fade(Theme.Accent1, 0.85f * a);
                using (var pen = new Pen(bc, Theme.SF(i == kf && Focused ? 2f : 1.5f)))
                    g.DrawRectangle(pen, r.X + 0.75f, r.Y + 0.75f, r.Width - 1.5f, r.Height - 1.5f);
            }
            else using (var pen = new Pen(Theme.Fade(Theme.Text, 0.1f * a), 1f)) g.DrawRectangle(pen, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
        }
    }

    /// <summary>One row of folder chips: All, each folder, Hidden, + Folder. Too many to fit: the rest go in a More menu.</summary>
    class FolderChips : SkControl
    {
        public class Chip { public string Key, Label; public int Count; }
        public List<Chip> Chips = new List<Chip>();
        public string Selected = "";
        /// <summary>The last chip's words (null = no such chip).</summary>
        public string NewLabel = "+ Folder";
        public event Action<string> Picked;
        public event Action NewFolder;
        public event Action<Point> MoreMenu;
        public event Action<string, Point> ChipMenu;
        List<KeyValuePair<RectangleF, int>> laid = new List<KeyValuePair<RectangleF, int>>();   // -1 new folder, -2 more
        int hov = -2000;

        void Lay(Graphics g)
        {
            laid.Clear();
            float x = 0, gap = Theme.SF(6), pad = Theme.SF(12);
            var f = Theme.F(12f, true);
            Func<string, float> wOf = s => (float)Math.Ceiling(g.MeasureString(s, f).Width) + pad * 2;
            float newW = NewLabel == null ? -gap : wOf(NewLabel), moreW = wOf("More");
            for (int i = 0; i < Chips.Count; i++)
            {
                float w = wOf(Label(Chips[i]));
                bool lastFits = x + w + gap + newW <= Width;
                bool needMore = i < Chips.Count - 1;
                if (!lastFits || (needMore && x + w + gap + moreW + gap + newW > Width && !RestFits(g, i, x, wOf, gap, newW)))
                {
                    laid.Add(new KeyValuePair<RectangleF, int>(new RectangleF(x, 0, moreW, Height), -2));
                    x += moreW + gap;
                    break;
                }
                laid.Add(new KeyValuePair<RectangleF, int>(new RectangleF(x, 0, w, Height), i));
                x += w + gap;
            }
            if (NewLabel != null) laid.Add(new KeyValuePair<RectangleF, int>(new RectangleF(x, 0, newW, Height), -1));
        }

        bool RestFits(Graphics g, int from, float x, Func<string, float> wOf, float gap, float newW)
        {
            for (int i = from; i < Chips.Count; i++) x += wOf(Label(Chips[i])) + gap;
            return x + newW <= Width;
        }

        static string Label(Chip c) { return c.Count > 0 ? c.Label + "  " + c.Count : c.Label; }

        int At(Point p) { foreach (var kv in laid) if (kv.Key.Contains(p)) return kv.Value; return -1000; }
        protected override bool Hit(Point p) { return At(p) != -1000; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hov) { hov = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -2000; base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (Locked) return;
            int k = At(e.Location);
            if (e.Button == MouseButtons.Right && k >= 0) { var h = ChipMenu; if (h != null) h(Chips[k].Key, e.Location); }
        }

        protected override void OnPress(Point p)
        {
            int k = At(p);
            if (k == -1) { var h = NewFolder; if (h != null) h(); }
            else if (k == -2) { var h = MoreMenu; if (h != null) h(new Point(p.X, Height)); }
            else if (k >= 0) { var h = Picked; if (h != null) h(Chips[k].Key); }
        }

        protected override void OnKeyActivate() { var h = MoreMenu; if (h != null) h(new Point(0, Height)); }

        protected override void Draw(Graphics g)
        {
            Lay(g);
            foreach (var kv in laid)
            {
                var r = kv.Key;
                bool sel = kv.Value >= 0 && Chips[kv.Value].Key == Selected;
                bool hot = kv.Value == hov && !Locked;
                string text = kv.Value == -1 ? NewLabel : kv.Value == -2 ? "More" : Label(Chips[kv.Value]);
                if (sel)
                {
                    using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.32f * Alpha))) g.FillRectangle(b, r);
                    using (var pen = new Pen(Theme.Fade(Theme.Accent1, Alpha), Theme.SF(1.5f))) g.DrawRectangle(pen, r.X + 0.75f, r.Y + 0.75f, r.Width - 1.5f, r.Height - 1.5f);
                }
                else
                {
                    using (var p = new GraphicsPath()) { p.AddRectangle(r); Theme.FillGlassHover(g, p, hot, Alpha); }
                    using (var pen = new Pen(Theme.Fade(Theme.Text, 0.12f * Alpha), 1f))
                    {
                        if (kv.Value == -1) pen.DashStyle = DashStyle.Dash;
                        g.DrawRectangle(pen, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                    }
                }
                Theme.DrawText(g, text, Theme.F(12f, true), Theme.Fade(sel ? Theme.Text : Theme.Muted, Alpha), r);
            }
        }
    }

    /// <summary>A small map of the screens with the search area drawn on it. Click a screen to search only it.</summary>
    class ScreenMap : SkControl
    {
        public Rectangle Area;            // the search area (screen pixels); empty = nothing marked
        public bool AreaIsWindow;         // the area follows the window in front (drawn dashed)
        public event Action<int> ScreenClicked;
        int hov = -1;

        RectangleF Desk
        {
            get
            {
                var s = PointMap.Screens;
                var u = s[0];
                foreach (var r in s) u = Rectangle.Union(u, r);
                return u;
            }
        }

        RectangleF Map(RectangleF r)
        {
            var d = Desk;
            float pad = Theme.SF(6);
            float sc = Math.Min((Width - 2 * pad) / d.Width, (Height - 2 * pad) / d.Height);
            float ox = (Width - d.Width * sc) / 2, oy = (Height - d.Height * sc) / 2;
            return new RectangleF(ox + (r.X - d.X) * sc, oy + (r.Y - d.Y) * sc, r.Width * sc, r.Height * sc);
        }

        int At(Point p)
        {
            var s = PointMap.Screens;
            for (int i = 0; i < s.Length; i++) if (Map(s[i]).Contains(p)) return i;
            return -1;
        }

        protected override bool Hit(Point p) { return At(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hov) { hov = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnPress(Point p)
        {
            int i = At(p);
            if (i >= 0) { var h = ScreenClicked; if (h != null) h(i); }
        }

        protected override void Draw(Graphics g)
        {
            using (var b = new SolidBrush(Theme.Fade(Color.FromArgb(16, 18, 31), 0.85f))) g.FillRectangle(b, 0, 0, Width, Height);
            var s = PointMap.Screens;
            var nums = PointMap.ScreenNumbers;
            for (int i = 0; i < s.Length; i++)
            {
                var r = Map(s[i]);
                bool hot = i == hov && !Locked;
                using (var b = new SolidBrush(Theme.Fade(Theme.Text, hot ? 0.12f : 0.04f))) g.FillRectangle(b, r);
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.3f), 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                Theme.DrawText(g, nums[i], Theme.F(10.5f, true), Theme.Muted, new RectangleF(r.X + Theme.SF(4), r.Y + Theme.SF(2), Theme.SF(20), Theme.SF(16)), StringAlignment.Near, StringAlignment.Near);
            }
            if (!Area.IsEmpty)
            {
                var a = Map(Area);
                a.Width = Math.Max(a.Width, Theme.SF(4)); a.Height = Math.Max(a.Height, Theme.SF(4));
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.18f))) g.FillRectangle(b, a);
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2f)))
                {
                    if (AreaIsWindow) pen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(pen, a.X + 1, a.Y + 1, a.Width - 2, a.Height - 2);
                }
            }
        }
    }
}

namespace AC
{
    /// <summary>
    /// A picture, big, to edit: click to set where it gets clicked, drag a box to trim it,
    /// or paint over parts that change so they are ignored (they become see-through).
    /// </summary>
    class PicEditor : SkControl
    {
        Bitmap pic;
        public int Mode;                         // 0 click spot, 1 trim, 2 erase
        public Point Spot = new Point(-1, -1);   // in picture pixels (-1 = the center)
        public event Action SpotChanged, Edited;
        readonly Stack<Bitmap> undo = new Stack<Bitmap>();
        bool drag;
        Point dragFrom, dragTo, mouse = new Point(-1, -1);
        public bool CanUndo { get { return undo.Count > 0; } }

        public Bitmap Pic
        {
            get { return pic; }
            set
            {
                ClearUndo();
                if (pic != null && pic != value) pic.Dispose();
                pic = value;
                Invalidate();
            }
        }

        void ClearUndo() { while (undo.Count > 0) undo.Pop().Dispose(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ClearUndo(); if (pic != null) pic.Dispose(); pic = null; }
            base.Dispose(disposing);
        }

        public void Undo()
        {
            if (undo.Count == 0) return;
            var old = pic;
            pic = undo.Pop();
            if (old != null) old.Dispose();
            if (Spot.X >= pic.Width || Spot.Y >= pic.Height) Spot = new Point(-1, -1);
            Invalidate();
            var h = Edited; if (h != null) h();
        }

        float Zoom
        {
            get
            {
                if (pic == null) return 1;
                float pad = Theme.SF(16);
                return Math.Max(0.05f, Math.Min(Math.Min((Width - pad) / pic.Width, (Height - pad) / pic.Height), 8f));
            }
        }

        RectangleF View
        {
            get
            {
                if (pic == null) return RectangleF.Empty;
                float s = Zoom, w = pic.Width * s, h = pic.Height * s;
                return new RectangleF((float)Math.Floor((Width - w) / 2), (float)Math.Floor((Height - h) / 2), w, h);
            }
        }

        Point ToPic(Point p)
        {
            var v = View; float s = Zoom;
            return new Point((int)Math.Floor((p.X - v.X) / s), (int)Math.Floor((p.Y - v.Y) / s));
        }

        protected override bool Hit(Point p) { return pic != null && View.Contains(p); }
        protected override bool SquareShapes { get { return true; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (pic == null || Locked) return;
            if (e.Button == MouseButtons.Right && Mode == 0) { Spot = new Point(-1, -1); Invalidate(); var h = SpotChanged; if (h != null) h(); return; }
            if (e.Button != MouseButtons.Left) return;
            drag = true;
            dragFrom = dragTo = e.Location;
            if (Mode == 2) { undo.Push(new Bitmap(pic)); EraseAt(e.Location); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mouse = e.Location;
            if (drag)
            {
                dragTo = e.Location;
                if (Mode == 2) EraseAt(e.Location);
            }
            if (Mode != 0) Cursor = Cursors.Cross;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { mouse = new Point(-1, -1); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = drag;
            drag = false;
            pressed = false;
            if (!was || pic == null || Locked) { Invalidate(); return; }
            if (Mode == 0)
            {
                var p = ToPic(e.Location);
                if (p.X >= 0 && p.Y >= 0 && p.X < pic.Width && p.Y < pic.Height)
                {
                    Spot = p;
                    var h = SpotChanged; if (h != null) h();
                }
            }
            else if (Mode == 1)
            {
                var a = ToPic(dragFrom); var b = ToPic(dragTo);
                var r = Rectangle.FromLTRB(Math.Max(0, Math.Min(a.X, b.X)), Math.Max(0, Math.Min(a.Y, b.Y)),
                                           Math.Min(pic.Width, Math.Max(a.X, b.X) + 1), Math.Min(pic.Height, Math.Max(a.Y, b.Y) + 1));
                if (r.Width >= 2 && r.Height >= 2 && r.Size != pic.Size)
                {
                    undo.Push(pic);
                    pic = pic.Clone(r, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    if (Spot.X >= 0) { Spot = new Point(Spot.X - r.X, Spot.Y - r.Y); if (Spot.X < 0 || Spot.Y < 0 || Spot.X >= r.Width || Spot.Y >= r.Height) Spot = new Point(-1, -1); }
                    var h = Edited; if (h != null) h();
                }
            }
            else { var h = Edited; if (h != null) h(); }
            Invalidate();
        }

        float BrushPx { get { return Math.Max(1f, Theme.SF(9) / Zoom); } }   // brush radius in picture pixels

        void EraseAt(Point screen)
        {
            var c = ToPic(screen);
            float r = BrushPx;
            int x0 = Math.Max(0, (int)(c.X - r)), x1 = Math.Min(pic.Width - 1, (int)(c.X + r));
            int y0 = Math.Max(0, (int)(c.Y - r)), y1 = Math.Min(pic.Height - 1, (int)(c.Y + r));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if ((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y) <= r * r) pic.SetPixel(x, y, Color.Transparent);
        }

        protected override void Draw(Graphics g)
        {
            using (var b = new SolidBrush(Theme.Fade(Color.FromArgb(16, 18, 31), 0.85f))) g.FillRectangle(b, 0, 0, Width, Height);
            if (pic == null) return;
            var v = View;
            // checkerboard: see-through parts show it
            using (var b1 = new SolidBrush(Color.FromArgb(26, 29, 46)))
            using (var b2 = new SolidBrush(Color.FromArgb(40, 44, 64)))
            {
                g.FillRectangle(b1, v);
                float cs = Theme.SF(8);
                var old = g.Clip;
                g.SetClip(v, CombineMode.Intersect);
                for (float yy = v.Top; yy < v.Bottom; yy += cs)
                    for (float xx = v.Left + (((int)((yy - v.Top) / cs)) % 2) * cs; xx < v.Right; xx += cs * 2)
                        g.FillRectangle(b2, xx, yy, cs, cs);
                g.Clip = old;
            }
            var ip = g.InterpolationMode; var pm = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(pic, new Rectangle((int)v.X, (int)v.Y, (int)v.Width, (int)v.Height), 0, 0, pic.Width, pic.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = ip; g.PixelOffsetMode = pm;
            using (var pen = new Pen(Theme.Fade(Theme.Text, 0.25f), 1f)) g.DrawRectangle(pen, v.X - 1, v.Y - 1, v.Width + 1, v.Height + 1);

            // the click spot
            float s = Zoom;
            float sx = Spot.X >= 0 ? v.X + (Spot.X + 0.5f) * s : v.X + v.Width / 2;
            float sy = Spot.Y >= 0 ? v.Y + (Spot.Y + 0.5f) * s : v.Y + v.Height / 2;
            var gold = Color.FromArgb(252, 211, 77);
            using (var pen = new Pen(Theme.Fade(gold, Mode == 0 ? 1f : 0.5f), Theme.SF(2)))
            {
                float r = Theme.SF(9);
                bool sq = Theme.Square; Theme.Square = false;
                g.DrawEllipse(pen, sx - r, sy - r, 2 * r, 2 * r);
                Theme.Square = sq;
                g.DrawLine(pen, sx - r * 1.8f, sy, sx + r * 1.8f, sy);
                g.DrawLine(pen, sx, sy - r * 1.8f, sx, sy + r * 1.8f);
            }
            // trim box while dragging
            if (Mode == 1 && drag)
            {
                var r = RectangleF.FromLTRB(Math.Min(dragFrom.X, dragTo.X), Math.Min(dragFrom.Y, dragTo.Y), Math.Max(dragFrom.X, dragTo.X), Math.Max(dragFrom.Y, dragTo.Y));
                r.Intersect(v);
                using (var b = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                {
                    var region = new Region(v); region.Exclude(r);
                    g.FillRegion(b, region); region.Dispose();
                }
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            }
            // eraser brush
            if (Mode == 2 && mouse.X >= 0 && v.Contains(mouse))
            {
                float r = BrushPx * s;
                bool sq = Theme.Square; Theme.Square = false;
                using (var pen = new Pen(Color.FromArgb(248, 113, 113), Theme.SF(1.5f))) g.DrawEllipse(pen, mouse.X - r, mouse.Y - r, 2 * r, 2 * r);
                Theme.Square = sq;
            }
        }
    }
}
