using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// After recording: the picture each click saved of its button. Click one to drop it (that click then goes to its
    /// spot only), for example a click on plain background or a picture that changes all the time.
    /// </summary>
    class ButtonReviewForm : Form
    {
        const int W = 560, H = 520, Tile = 116, Gap = 10;

        /// <summary>One recorded click and its button picture.</summary>
        public class Item { public int Step; public string Name = ""; public Bitmap Look; public bool Drop; }

        readonly List<Item> items;
        readonly TilePanel tiles;
        readonly TextLabel count;

        public ButtonReviewForm(List<Item> list)
        {
            items = list;
            Text = "Recorded buttons";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Recorded buttons", Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            Put(new TextLabel { Text = "Each click looks for the button it was recorded on. Click a picture to drop it if it's plain background or something that changes (a timer, a number): that click then goes to its spot only.",
                                TextFont = Theme.F(12f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 24, 48, W - 48, 54);
            tiles = Put(new TilePanel(this), 24, 108, W - 48, H - 108 - 68);
            count = Put(new TextLabel { TextFont = Theme.F(12f), Color = Theme.Muted, Align = StringAlignment.Near }, 24, H - 50, 300, 28);
            var done = Put(new PillButton { Text = "Done", Primary = true, FontPx = 13f }, W - 24 - 96, H - 52, 96, 36);
            done.Pressed += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            UpdateCount();
        }

        void UpdateCount()
        {
            int drop = items.Count(i => i.Drop);
            count.Text = (items.Count - drop) + " of " + items.Count + " clicks find their button" + (drop > 0 ? "  \u00b7  " + drop + " go to their spot" : "");
            count.Invalidate();
        }

        /// <summary>The pictures, in rows; scrolls with the wheel when there are many.</summary>
        class TilePanel : Control
        {
            readonly ButtonReviewForm owner;
            int scroll, hot = -1;

            public TilePanel(ButtonReviewForm f)
            {
                owner = f;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
            }

            int Cols { get { return Math.Max(1, (Width + Theme.S(Gap)) / Theme.S(Tile + Gap)); } }

            Rectangle TileRect(int i)
            {
                int t = Theme.S(Tile), g = Theme.S(Gap);
                return new Rectangle((i % Cols) * (t + g), (i / Cols) * (t + g) - scroll, t, t);
            }

            int MaxScroll { get { int rows = (owner.items.Count + Cols - 1) / Cols; return Math.Max(0, rows * Theme.S(Tile + Gap) - Theme.S(Gap) - Height); } }

            int At(Point p)
            {
                for (int i = 0; i < owner.items.Count; i++) if (TileRect(i).Contains(p)) return i;
                return -1;
            }

            protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta / 2)); Invalidate(); base.OnMouseWheel(e); }
            protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                int i = At(e.Location);
                if (i >= 0 && e.Button == MouseButtons.Left)
                {
                    owner.items[i].Drop = !owner.items[i].Drop;
                    owner.UpdateCount();
                    Invalidate();
                }
                base.OnMouseClick(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Bg);
                Theme.Hi(g);
                var small = Theme.F(11f);
                for (int i = 0; i < owner.items.Count; i++)
                {
                    var r = TileRect(i);
                    if (r.Bottom < 0 || r.Top > Height) continue;
                    var it = owner.items[i];
                    using (var p = Theme.Round(r, Theme.SF(10)))
                    {
                        Theme.FillGlassHover(g, p, i == hot);
                        using (var pen = new Pen(it.Drop ? Theme.Line : Theme.Fade(Theme.Accent2, 0.7f), Theme.SF(1.5f))) g.DrawPath(pen, p);
                    }
                    // the picture, scaled up with sharp pixels
                    int box = Theme.S(64);
                    var pic = new Rectangle(r.X + (r.Width - box) / 2, r.Y + Theme.S(10), box, box);
                    if (it.Look != null)
                    {
                        var old = g.InterpolationMode;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(it.Look, pic);
                        g.InterpolationMode = old;
                        g.PixelOffsetMode = PixelOffsetMode.Default;
                        if (it.Drop) using (var veil = new SolidBrush(Theme.Fade(Theme.Bg, 0.7f))) g.FillRectangle(veil, pic);
                    }
                    var label = new RectangleF(r.X, pic.Bottom + Theme.S(4), r.Width, r.Bottom - pic.Bottom - Theme.S(6));
                    Theme.DrawText(g, "Step " + it.Step + (it.Drop ? ": spot only" : ""), small, it.Drop ? Theme.Faint : Theme.Text, label);
                }
            }
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); return; }
            base.OnKeyDown(e);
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
