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

    /// <summary>A folder in the picture grid: open it like a folder on your PC.</summary>
    class FolderTile
    {
        public string Key = "";        // the folder's path, like "Farm\Trees" ("" = the top)
        public string Label = "";
        public string Sub = "";
        public bool Up;                // the "back up one folder" tile
        public bool Hidden;            // the Hidden folder: drawn dim
        public List<Bitmap> Peek = new List<Bitmap>();   // a few of its pictures, shown peeking out
    }

    /// <summary>
    /// The pictures as a grid of big tiles, with the folders first, like a folder on your PC.
    /// Click a folder to open it. Click a picture to turn it on or off, drag it to change the order
    /// (the first picture found wins) or drop it on a folder to move it there. Use the ··· corner (or right-click) for a menu.
    /// </summary>
    class TileGrid : SkControl, IWheelTarget
    {
        public List<Template> Items = new List<Template>();
        public List<FolderTile> Folders = new List<FolderTile>();
        public Func<Template, bool> IsOn = t => false;
        public Func<Template, int> Order = t => 0;          // 1, 2, 3... for pictures that are on (0 = no number)
        public Func<Template, string> Sub = t => "";        // the small line under the name
        public Func<Template, PicNote> Note = t => null;    // a strip over the picture (found / not found)
        public string EmptyText = "";
        public bool Live;                                    // a run is going: locked, but drawn bright (it shows what's found)
        public event Action<Template> Toggle;
        public event Action<Template, Point> Menu;
        public event Action<int, int> Moved;                 // from, to (indexes in Items)
        public event Action<FolderTile> FolderOpen;
        public event Action<FolderTile, Point> FolderMenu;
        public event Action<Template, FolderTile> DroppedInFolder;
        public event Action<Template, FolderTile> DeleteKey;  // the Delete key on a picture or a folder
        public event Action BackKey;                          // Backspace: up one folder

        public const int Cols = 3;
        public static float TileH { get { return Theme.SF(110); } }
        static float Gap { get { return Theme.SF(8); } }
        float scroll;
        int hov = -1, hovZone = -1, kf = -1;   // cell indexes (folders first, then pictures); zone 0 tile, 1 the ··· corner
        int downIdx = -1, dropIdx = -1, dropFolder = -1;
        Point downPt;
        bool dragging;

        int F { get { return Folders.Count; } }
        int Cells { get { return Folders.Count + Items.Count; } }
        bool IsFolderCell(int c) { return c >= 0 && c < F; }
        bool IsPicCell(int c) { return c >= F && c < Cells; }

        protected override bool KeyFocusable { get { return Cells > 0; } }
        float BarW { get { return Theme.SF(10); } }
        float TileW { get { return (Width - BarW - Gap * (Cols - 1)) / Cols; } }
        float ContentH { get { int rows = (Cells + Cols - 1) / Cols; return rows == 0 ? 0 : rows * TileH + (rows - 1) * Gap; } }
        float MaxScroll { get { return Math.Max(0, ContentH - Height); } }

        RectangleF CellRect(int i)
        {
            int r = i / Cols, c = i % Cols;
            return new RectangleF(c * (TileW + Gap), r * (TileH + Gap) - scroll, TileW, TileH);
        }

        /// <summary>Where picture <paramref name="i"/> (an index in Items) is drawn.</summary>
        public RectangleF TileRect(int i) { return CellRect(F + i); }

        RectangleF MoreRect(RectangleF t) { float s = Theme.SF(30); return new RectangleF(t.Right - s, t.Bottom - s, s, s); }
        static RectangleF ThumbRect(RectangleF t) { return new RectangleF(t.X + Theme.SF(6), t.Y + Theme.SF(6), t.Width - Theme.SF(12), Theme.SF(60)); }

        int IndexAt(Point p)
        {
            for (int i = 0; i < Cells; i++) if (CellRect(i).Contains(p)) return i;
            return -1;
        }

        public void SetItems(List<Template> items) { SetItems(Folders, items); }

        public void SetItems(List<FolderTile> folders, List<Template> items)
        {
            Folders = folders ?? new List<FolderTile>();
            Items = items ?? new List<Template>();
            scroll = Math.Min(scroll, MaxScroll);
            if (kf >= Cells) kf = Cells - 1;
            hov = -1;
            Invalidate();
        }

        /// <summary>Back to the top (after opening another folder).</summary>
        public void ScrollHome() { scroll = 0; kf = Cells > 0 ? 0 : -1; Invalidate(); }

        /// <summary>Scrolls picture <paramref name="i"/> (an index in Items) into view.</summary>
        public void ScrollTo(int i) { if (i >= 0 && i < Items.Count) ScrollToCell(F + i); }

        void ScrollToCell(int c)
        {
            if (c < 0 || c >= Cells) return;
            var r = CellRect(c);
            if (r.Top < 0) scroll += r.Top;
            else if (r.Bottom > Height) scroll += r.Bottom - Height;
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
            Invalidate();
        }

        public void Wheel(int delta)
        {
            float before = scroll;
            if (MaxScroll > 0) scroll = Math.Max(0, Math.Min(MaxScroll, scroll - delta * (TileH + Gap) / 120f));
            if (scroll == before)
            {
                // the grid can't scroll further (or at all): scroll the page around it instead
                for (var p = Parent; p != null; p = p.Parent)
                {
                    var w = p as IWheelTarget;
                    if (w != null) { w.Wheel(delta); return; }
                }
                return;
            }
            Invalidate();
        }

        protected override bool Hit(Point p) { return IndexAt(p) >= 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (IsPicCell(downIdx) && e.Button == MouseButtons.Left && !Locked && (Items.Count > 1 || F > 0))
            {
                if (!dragging && (Math.Abs(e.X - downPt.X) > Theme.S(6) || Math.Abs(e.Y - downPt.Y) > Theme.S(6))) dragging = true;
                if (dragging)
                {
                    // scroll when dragging near the top or bottom edge
                    if (e.Y < Theme.S(12)) scroll = Math.Max(0, scroll - Theme.SF(8));
                    else if (e.Y > Height - Theme.S(12)) scroll = Math.Min(MaxScroll, scroll + Theme.SF(8));
                    int over = IndexAt(e.Location);
                    dropFolder = IsFolderCell(over) ? over : -1;
                    dropIdx = dropFolder >= 0 ? -1 : DropAt(e.Location);
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                    return;
                }
            }
            int h = IndexAt(e.Location);
            int z = h >= 0 && !(IsFolderCell(h) && Folders[h].Up) && MoreRect(CellRect(h)).Contains(e.Location) ? 1 : 0;
            if (h != hov || z != hovZone) { hov = h; hovZone = z; Invalidate(); }
        }

        /// <summary>The picture slot a dragged tile goes to: the picture tile nearest the mouse.</summary>
        int DropAt(Point p)
        {
            int best = -1; double bd = double.MaxValue;
            for (int i = F; i < Cells; i++)
            {
                var r = CellRect(i);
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
            dropIdx = dropFolder = -1;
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
                int to = dropIdx, inF = dropFolder; dropIdx = dropFolder = -1;
                Invalidate();
                if (IsPicCell(was) && IsFolderCell(inF)) { var hf = DroppedInFolder; if (hf != null) hf(Items[was - F], Folders[inF]); return; }
                if (IsPicCell(was) && IsPicCell(to) && to != was) { var h = Moved; if (h != null) h(was - F, to - F); }
                return;
            }
            Invalidate();
            int i = IndexAt(e.Location);
            if (i < 0 || i != was) return;
            bool menu = e.Button == MouseButtons.Right || (!(IsFolderCell(i) && Folders[i].Up) && MoreRect(CellRect(i)).Contains(e.Location));
            if (menu) { RaiseMenu(i, e.Location); return; }
            if (e.Button == MouseButtons.Left) Activate(i);
        }

        void Activate(int c)
        {
            if (IsFolderCell(c)) { var h = FolderOpen; if (h != null) h(Folders[c]); }
            else if (IsPicCell(c)) { var h = Toggle; if (h != null) h(Items[c - F]); }
        }

        void RaiseMenu(int c, Point p)
        {
            if (IsFolderCell(c)) { if (Folders[c].Up) return; var h = FolderMenu; if (h != null) h(Folders[c], p); }
            else if (IsPicCell(c)) { var h = Menu; if (h != null) h(Items[c - F], p); }
        }

        protected override bool IsInputKey(Keys k)
        {
            k &= Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Locked && e.Modifiers == Keys.None && e.KeyCode == Keys.Back)
            {
                var h = BackKey; if (h != null) h();
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (!Locked && e.Modifiers == Keys.None && e.KeyCode == Keys.Delete && kf >= 0 && kf < Cells && !(IsFolderCell(kf) && Folders[kf].Up))
            {
                var h = DeleteKey;
                if (h != null) h(IsPicCell(kf) ? Items[kf - F] : null, IsFolderCell(kf) ? Folders[kf] : null);
                e.Handled = e.SuppressKeyPress = true;
                return;
            }
            if (Cells > 0 && !Locked)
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
                    n = Math.Max(0, Math.Min(Cells - 1, n));
                    if (alt && IsPicCell(kf) && IsPicCell(n) && n != kf) { var h = Moved; int from = kf; kf = n; if (h != null) h(from - F, n - F); }
                    else if (!alt) kf = n;
                    ScrollToCell(kf);
                    e.Handled = e.SuppressKeyPress = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyActivate() { if (kf >= 0 && kf < Cells) Activate(kf); }

        protected override void OnMenuKey()
        {
            if (kf < 0 || kf >= Cells) return;
            var r = CellRect(kf);
            RaiseMenu(kf, new Point((int)r.X + Theme.S(20), (int)r.Bottom));
        }

        public Template Focus0 { get { return IsPicCell(kf) ? Items[kf - F] : null; } }

        protected override void Draw(Graphics g)
        {
            if (Cells == 0 || (Items.Count == 0 && F == 1 && Folders[0].Up))
            {
                for (int i = 0; i < F; i++) DrawFolder(g, i, CellRect(i));
                float top = F > 0 ? TileH + Gap : 0;
                Theme.DrawText(g, EmptyText, Theme.F(12.5f), Theme.Muted, new RectangleF(Theme.SF(20), top, Width - Theme.SF(40), Height - top), StringAlignment.Center, StringAlignment.Center, true);
                return;
            }
            for (int i = 0; i < Cells; i++)
            {
                var r = CellRect(i);
                if (r.Bottom < 0 || r.Top > Height) continue;
                if (i < F) DrawFolder(g, i, r); else DrawTile(g, i, r);
            }
            // where a dragged tile will land
            if (dragging && dropIdx >= 0 && downIdx >= 0)
            {
                var r = CellRect(dropIdx);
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

        void DrawFolder(Graphics g, int i, RectangleF r)
        {
            var f = Folders[i];
            bool hot = i == hov && !Locked && !dragging;
            bool drop = dragging && i == dropFolder;
            float a = Locked && !Live ? 0.4f : 1f;
            using (var p = new GraphicsPath()) { p.AddRectangle(r); Theme.FillGlassHover(g, p, hot || drop, a); }
            if (drop) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.22f))) g.FillRectangle(b, r);
            var th = ThumbRect(r);
            Color tint = f.Hidden || f.Up ? Theme.Muted : Theme.Accent1;
            // the folder: a back with a tab, a few pictures peeking out, then the front
            float fw = Math.Min(th.Width * 0.62f, Theme.SF(92)), fh = th.Height - Theme.SF(6);
            float fx = th.X + (th.Width - fw) / 2, fy = th.Y + Theme.SF(4);
            var back = new RectangleF(fx, fy + Theme.SF(7), fw, fh - Theme.SF(7));
            using (var b = new SolidBrush(Theme.Fade(tint, 0.38f * a)))
            {
                g.FillRectangle(b, back);
                g.FillPolygon(b, new[] { new PointF(fx, fy + Theme.SF(7)), new PointF(fx, fy), new PointF(fx + fw * 0.36f, fy),
                                         new PointF(fx + fw * 0.44f, fy + Theme.SF(7)) });
            }
            if (!f.Up && f.Peek.Count > 0)
            {
                var ip = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                int n = Math.Min(3, f.Peek.Count);
                float pw = Theme.SF(26), ph = Theme.SF(22), step = Theme.SF(20);
                float px0 = fx + (fw - (pw + step * (n - 1))) / 2;
                for (int k = 0; k < n; k++)
                {
                    var bm = f.Peek[k];
                    if (bm == null) continue;
                    var pr = new RectangleF(px0 + k * step, back.Y + Theme.SF(4) + (k % 2) * Theme.SF(2), pw, ph);
                    using (var bb = new SolidBrush(Theme.Fade(Color.FromArgb(26, 29, 46), 0.95f * a))) g.FillRectangle(bb, pr);
                    float s = Math.Min((pr.Width - 2) / bm.Width, (pr.Height - 2) / bm.Height);
                    float w = bm.Width * s, h = bm.Height * s;
                    var ia = new System.Drawing.Imaging.ImageAttributes();
                    if (a < 1f) ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = a });
                    g.DrawImage(bm, new Rectangle((int)(pr.X + (pr.Width - w) / 2), (int)(pr.Y + (pr.Height - h) / 2), Math.Max(1, (int)w), Math.Max(1, (int)h)), 0, 0, bm.Width, bm.Height, GraphicsUnit.Pixel, ia);
                    ia.Dispose();
                    using (var pen = new Pen(Theme.Fade(Color.White, 0.5f * a), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);
                }
                g.InterpolationMode = ip;
            }
            var front = new RectangleF(fx, back.Y + fh * 0.36f, fw, back.Bottom - (back.Y + fh * 0.36f));
            using (var b = new LinearGradientBrush(front, Theme.Fade(tint, 0.85f * a), Theme.Fade(tint, 0.62f * a), 90f)) g.FillRectangle(b, front);
            if (f.Up) Glyphs.Draw(g, "up", front.X + front.Width / 2, front.Y + front.Height / 2, Theme.SF(14), Theme.Fade(Color.White, a));
            else if (f.Hidden) Glyphs.Draw(g, "eye", front.X + front.Width / 2, front.Y + front.Height / 2, Theme.SF(13), Theme.Fade(Color.White, 0.85f * a));
            // name, then the small line
            float ty = th.Bottom + Theme.SF(6);
            var more = MoreRect(r);
            float tw = r.Width - Theme.SF(16) - (f.Up ? 0 : more.Width);
            Theme.DrawText(g, f.Label, Theme.F(12.5f, true), Theme.Fade(f.Hidden || f.Up ? Theme.Muted : Theme.Text, a),
                new RectangleF(r.X + Theme.SF(8), ty, tw, Theme.SF(18)), StringAlignment.Near);
            Theme.DrawText(g, drop ? "Drop to move it here" : f.Sub, Theme.F(10.5f, drop), Theme.Fade(drop ? Theme.Accent2 : Theme.Muted, a),
                new RectangleF(r.X + Theme.SF(8), ty + Theme.SF(18), tw, Theme.SF(16)), StringAlignment.Near);
            if (!f.Up)
            {
                bool mh = hot && hovZone == 1;
                if (mh) using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.25f))) g.FillRectangle(b, more);
                Glyphs.Draw(g, "more", more.X + more.Width / 2, more.Y + more.Height / 2, Theme.SF(14), Theme.Fade(mh ? Theme.Text : Theme.Muted, a));
            }
            bool focus = i == kf && Focused && ShowFocusCues;
            if (drop || focus)
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2f))) g.DrawRectangle(pen, r.X + 1f, r.Y + 1f, r.Width - 2f, r.Height - 2f);
            else
                using (var pen = new Pen(Theme.Fade(Theme.Text, 0.1f * a), 1f)) { if (f.Up) pen.DashStyle = DashStyle.Dash; g.DrawRectangle(pen, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f); }
        }

        void DrawTile(Graphics g, int i, RectangleF r)
        {
            var t = Items[i - F];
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
                Glyphs.Draw(g, "check", cr.X + cr.Width / 2, cr.Y + cr.Height / 2, Theme.SF(12), Theme.OnAccent);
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

    /// <summary>
    /// The Image tab's address bar, like a folder window on your PC: Back, where you are (click a part to go there),
    /// All pictures, delete this folder, and + Folder at the right edge.
    /// </summary>
    class FolderBar : SkControl
    {
        public const string AllKey = "*";
        /// <summary>The folder you're in: "" the top, "Farm\Trees", "Hidden", or AllKey (every picture).</summary>
        public string Current = "";
        public string RootLabel = "Pictures";
        public ToolTip Tips;
        public event Action<string> Navigate;
        public event Action NewFolder;
        public event Action<Point> DeleteFolder;
        public event Action<string, Point> CrumbMenu;

        // part kinds: 0 back, 1 crumb, 2 all, 3 delete, 4 new folder, 5 "…" (folders not shown)
        struct Part { public RectangleF R; public int Kind; public string Key, Text; }
        readonly List<Part> parts = new List<Part>();
        int hov = -1;

        bool InFolder { get { return Current.Length > 0 && Current != AllKey; } }
        bool CanDelete { get { return InFolder; } }

        static string Up(string key)
        {
            if (key == AllKey) return "";
            int i = key.LastIndexOf('\\');
            return i < 0 ? "" : key.Substring(0, i);
        }

        void Lay(Graphics g)
        {
            parts.Clear();
            float h = Height, gap = Theme.SF(6), pad = Theme.SF(12);
            var fb = Theme.F(12f, true);
            Func<string, float> wOf = s => (float)Math.Ceiling(g.MeasureString(s, fb).Width) + pad * 2;
            // right edge first: + Folder at the very edge, then delete, then All
            float right = Width;
            if (Current != AllKey && !Current.StartsWith(Template.HiddenGroup, StringComparison.Ordinal))
            {
                float w = wOf("+ Folder") + Theme.SF(4);
                right -= w;
                parts.Add(new Part { R = new RectangleF(right, 0, w, h), Kind = 4, Text = "+ Folder" });
                right -= gap;
            }
            if (CanDelete)
            {
                right -= h;
                parts.Add(new Part { R = new RectangleF(right, 0, h, h), Kind = 3 });
                right -= gap;
            }
            {
                float w = wOf("All");
                right -= w;
                parts.Add(new Part { R = new RectangleF(right, 0, w, h), Kind = 2, Text = "All", Key = AllKey });
                right -= gap;
            }
            // left: Back, then the crumbs
            parts.Add(new Part { R = new RectangleF(0, 0, h, h), Kind = 0, Key = Up(Current) });
            float x = h + gap, room = right - Theme.SF(4);
            var crumbs = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("", RootLabel) };
            if (Current == AllKey) crumbs.Add(new KeyValuePair<string, string>(AllKey, "All pictures"));
            else if (Current.Length > 0)
            {
                string acc = "";
                foreach (var n in Current.Split('\\'))
                {
                    acc = acc.Length == 0 ? n : acc + "\\" + n;
                    crumbs.Add(new KeyValuePair<string, string>(acc, n));
                }
            }
            float sep = Theme.SF(16), dotsW = wOf("…") - pad;
            Func<int, float> cw = i => (float)Math.Ceiling(g.MeasureString(crumbs[i].Value, fb).Width) + pad;
            // too long: keep the first and the last ones, the middle becomes "…"
            int skipFrom = -1, skipTo = -1;
            float total = 0;
            for (int i = 0; i < crumbs.Count; i++) total += cw(i) + (i > 0 ? sep : 0);
            if (x + total > room && crumbs.Count > 2)
            {
                skipFrom = 1; skipTo = 1;
                while (skipTo < crumbs.Count - 2)
                {
                    float t = cw(0) + sep + dotsW;
                    for (int i = skipTo + 1; i < crumbs.Count; i++) t += sep + cw(i);
                    if (x + t <= room) break;
                    skipTo++;
                }
            }
            for (int i = 0; i < crumbs.Count; i++)
            {
                if (skipFrom >= 0 && i >= skipFrom && i <= skipTo)
                {
                    if (i == skipFrom)
                    {
                        if (i > 0) x += sep;
                        parts.Add(new Part { R = new RectangleF(x, 0, dotsW, h), Kind = 5, Key = crumbs[skipTo].Key, Text = "…" });
                        x += dotsW;
                    }
                    continue;
                }
                if (i > 0) x += sep;
                float w = Math.Min(cw(i), Math.Max(Theme.SF(30), room - x));
                parts.Add(new Part { R = new RectangleF(x, 0, w, h), Kind = 1, Key = crumbs[i].Key, Text = crumbs[i].Value });
                x += w;
            }
        }

        int At(Point p) { for (int i = 0; i < parts.Count; i++) if (parts[i].R.Contains(p)) return i; return -1; }

        bool IsOn(Part p)
        {
            if (p.Kind == 0) return Current.Length > 0;
            if (p.Kind == 1) return p.Key != Current;
            return true;
        }

        protected override bool Hit(Point p) { int i = At(p); return i >= 0 && IsOn(parts[i]); }

        string TipOf(Part p)
        {
            switch (p.Kind)
            {
                case 0: return "Back up one folder (Backspace)";
                case 1: return p.Key == Current ? "You're here" : "Go to " + p.Text;
                case 2: return Current == AllKey ? "Back to folders" : "See every picture at once, from all folders";
                case 3: return "Delete this folder";
                case 4: return "Make a new folder here";
                case 5: return "More folders on the way here";
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location);
            if (h != hov)
            {
                hov = h;
                if (Tips != null) Tips.SetToolTip(this, h >= 0 ? TipOf(parts[h]) : null);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (Locked || e.Button != MouseButtons.Right) return;
            int k = At(e.Location);
            if (k >= 0 && parts[k].Kind == 1 && parts[k].Key.Length > 0 && parts[k].Key != AllKey) { var h = CrumbMenu; if (h != null) h(parts[k].Key, e.Location); }
        }

        protected override void OnPress(Point pt)
        {
            int k = At(pt);
            if (k < 0) return;
            var p = parts[k];
            if (!IsOn(p)) return;
            switch (p.Kind)
            {
                case 0: case 1: case 5: { var h = Navigate; if (h != null) h(p.Key); break; }
                case 2: { var h = Navigate; if (h != null) h(Current == AllKey ? "" : AllKey); break; }
                case 3: { var h = DeleteFolder; if (h != null) h(new Point((int)p.R.X, Height)); break; }
                case 4: { var h = NewFolder; if (h != null) h(); break; }
            }
        }

        /// <summary>Enter: up one folder.</summary>
        protected override void OnKeyActivate() { if (Current.Length > 0) { var h = Navigate; if (h != null) h(Up(Current)); } }

        protected override void Draw(Graphics g)
        {
            Lay(g);
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                var r = p.R;
                bool on = IsOn(p);
                bool hot = i == hov && on && !Locked;
                float a = Alpha * (on || p.Kind == 1 ? 1f : 0.45f);
                switch (p.Kind)
                {
                    case 0:
                    case 3:
                    case 4:
                    case 2:
                        bool sel = p.Kind == 2 && Current == AllKey;
                        if (sel)
                        {
                            using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.32f * Alpha))) g.FillRectangle(b, r);
                            using (var pen = new Pen(Theme.Fade(Theme.Accent1, Alpha), Theme.SF(1.5f))) g.DrawRectangle(pen, r.X + 0.75f, r.Y + 0.75f, r.Width - 1.5f, r.Height - 1.5f);
                        }
                        else
                        {
                            using (var gp = new GraphicsPath()) { gp.AddRectangle(r); Theme.FillGlassHover(g, gp, hot, a); }
                            if (p.Kind == 3 && hot) using (var b = new SolidBrush(Color.FromArgb((int)(60 * a), 239, 68, 68))) g.FillRectangle(b, r);
                            using (var pen = new Pen(Theme.Fade(Theme.Text, 0.12f * a), 1f))
                            {
                                if (p.Kind == 4) pen.DashStyle = DashStyle.Dash;
                                g.DrawRectangle(pen, r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                            }
                        }
                        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
                        if (p.Kind == 0) Glyphs.Draw(g, "left", cx, cy, Theme.SF(14), Theme.Fade(Theme.Text, a));
                        else if (p.Kind == 3) Glyphs.Draw(g, "trash", cx, cy, Theme.SF(14), Theme.Fade(hot ? Color.FromArgb(248, 113, 113) : Theme.Muted, a));
                        else Theme.DrawText(g, p.Text, Theme.F(12f, true), Theme.Fade(sel || hot ? Theme.Text : Theme.Muted, a), r);
                        break;
                    default:
                        // a crumb: plain words, underlined on hover; the folder you're in is bold and bright
                        bool here = p.Kind == 1 && p.Key == Current;
                        if (hot) using (var gp = new GraphicsPath()) { gp.AddRectangle(r); Theme.FillGlassHover(g, gp, true, Alpha); }
                        Theme.DrawText(g, p.Text, Theme.F(12f, true), Theme.Fade(here ? Theme.Text : hot ? Theme.Accent2 : Theme.Muted, Alpha), r);
                        break;
                }
            }
            // › between crumbs
            Part prev = new Part { Kind = -1 };
            foreach (var p in parts)
            {
                if ((p.Kind == 1 || p.Kind == 5) && (prev.Kind == 1 || prev.Kind == 5))
                {
                    float mx = (prev.R.Right + p.R.Left) / 2;
                    Glyphs.Draw(g, "right", mx, Height / 2f, Theme.SF(9), Theme.Fade(Theme.Faint, Alpha));
                }
                if (p.Kind == 1 || p.Kind == 5) prev = p;
            }
        }
    }

    /// <summary>A frame flashed on screen for a moment around an area (where pictures are looked for). Clicks go through it.</summary>
    static class AreaFlash
    {
        static Form open;

        public static void Show(Rectangle area, string label)
        {
            if (area.Width <= 0 || area.Height <= 0) return;
            if (open != null && !open.IsDisposed) open.Close();
            var f = new FlashForm(area, label);
            open = f;
            f.Show();
        }

        class FlashForm : Form
        {
            readonly string label;
            readonly Timer timer = new Timer { Interval = 1800 };

            public FlashForm(Rectangle area, string label)
            {
                this.label = label;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                Bounds = area;
                BackColor = Color.Magenta;
                TransparencyKey = Color.Magenta;
                timer.Tick += (s, e) => Close();
                timer.Start();
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x20 | 0x80 | 0x08000000 | 0x80000;   // click-through, tool window, no activate, layered
                    return cp;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                float w = Math.Max(3f, Theme.SF(4));
                using (var pen = new Pen(Theme.Accent2, w)) g.DrawRectangle(pen, w / 2, w / 2, Width - w, Height - w);
                using (var pen = new Pen(Color.White, 1f)) g.DrawRectangle(pen, w, w, Width - 2 * w - 1, Height - 2 * w - 1);
                if (!string.IsNullOrEmpty(label))
                {
                    var font = Theme.F(13f, true);
                    var sz = g.MeasureString(label + "  " + Width + " × " + Height, font);
                    var r = new RectangleF(w, w, sz.Width + Theme.SF(16), sz.Height + Theme.SF(8));
                    using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, r);
                    TextRenderer.DrawText(g, label + "  " + Width + " × " + Height, font, Rectangle.Round(r), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }

            protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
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
