using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// The main menu down the left side of the window: every page with its icon and name, in groups. The light behind the
    /// picked one glides to where you click. Up and down arrows choose too.
    /// </summary>
    class NavRail : SkControl
    {
        public class Item { public string Name, Icon, Title, Sub; }

        /// <summary>Unscaled heights: a page's row, and a group's caption above its first row.</summary>
        const float RowH = 36, CapH = 23;

        readonly Item[] items;
        readonly string[] groups;   // the caption above an item (null: it belongs to the group before)
        int sel, hov = -1;
        float pos;                  // where the light is now, in rows (between two while it glides)
        readonly Timer anim = new Timer { Interval = 15 };
        protected override void Dispose(bool disposing) { if (disposing) { anim.Stop(); anim.Dispose(); } base.Dispose(disposing); }

        public event EventHandler Changed;

        public NavRail(Item[] items, string[] groups)
        {
            this.items = items;
            this.groups = groups;
            anim.Tick += (s, e) =>
            {
                float to = Top(sel);
                pos += (to - pos) * 0.3f;
                if (Math.Abs(to - pos) < 0.4f) { pos = to; anim.Stop(); }
                Invalidate();
            };
        }

        public Item Current { get { return items[sel]; } }

        /// <summary>How high the whole menu is (unscaled).</summary>
        public float Need { get { return Top(items.Length - 1) + RowH; } }

        /// <summary>Where a page's row starts (unscaled).</summary>
        new float Top(int i)
        {
            float y = 0;
            for (int k = 0; k <= i; k++) { if (groups[k] != null) y += CapH; if (k < i) y += RowH; }
            return y;
        }

        RectangleF Row(int i) { return new RectangleF(0, Theme.SF(Top(i)), Width, Theme.SF(RowH)); }

        int IndexAt(Point p) { for (int i = 0; i < items.Length; i++) if (Row(i).Contains(p)) return i; return -1; }

        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                if (value < 0 || value >= items.Length || value == sel) return;
                if (pos == 0) pos = Top(sel);
                sel = value;
                if (IsHandleCreated && Visible) anim.Start(); else pos = Top(sel);
                Invalidate();
                var h = Changed; if (h != null) h(this, EventArgs.Empty);
            }
        }

        protected override bool Hit(Point p) { return IndexAt(p) >= 0; }
        protected override void OnPress(Point p) { int i = IndexAt(p); if (i >= 0) SelectedIndex = i; }
        protected override void OnKeyActivate() { }   // Enter / Space: nothing (arrows choose)
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Locked && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down))
            {
                SelectedIndex = sel + (e.KeyCode == Keys.Down ? 1 : -1);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hov) { hov = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }

        class Acc : ControlAccessibleObject
        {
            readonly NavRail r;
            public Acc(NavRail r) : base(r) { this.r = r; }
            public override AccessibleRole Role { get { return AccessibleRole.PageTabList; } }
            public override string Value { get { return r.Current.Name; } set { } }
        }

        static void Fill(Graphics g, RectangleF r, Color left, Color right)
        {
            using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, Math.Max(1, r.Height)), left, right, 0f)) g.FillRectangle(b, r);
        }

        protected override void Draw(Graphics g)
        {
            float y = pos == 0 && !anim.Enabled ? Top(sel) : pos;
            var lit = new RectangleF(0, Theme.SF(y), Width, Theme.SF(RowH));
            Fill(g, lit, Theme.Fade(Theme.Accent1, Theme.Light ? 0.42f : 0.62f), Theme.Fade(Theme.Accent1, 0f));
            var edge = new RectangleF(0, lit.Y, Width, Math.Max(1f, Theme.SF(1)));
            Fill(g, edge, Theme.Fade(Theme.Accent2, 0.75f), Theme.Fade(Theme.Accent2, 0f));
            edge.Y = lit.Bottom - edge.Height;
            Fill(g, edge, Theme.Fade(Theme.Accent2, 0.45f), Theme.Fade(Theme.Accent2, 0f));
            using (var b = new SolidBrush(Theme.Accent2)) g.FillRectangle(b, 0, lit.Y, Theme.SF(3), lit.Height);

            for (int i = 0; i < items.Length; i++)
            {
                var r = Row(i);
                if (groups[i] != null)
                {
                    var cap = new RectangleF(Theme.SF(14), r.Y - Theme.SF(CapH), Width - Theme.SF(14), Theme.SF(CapH));
                    Theme.DrawText(g, groups[i], Theme.F(9.5f, true), Theme.Faint, cap, StringAlignment.Near);
                }
                bool on = i == sel, hot = i == hov && !Locked;
                if (hot && !on) Fill(g, r, Theme.Fade(Theme.ChipHover, 1f), Theme.Fade(Theme.ChipHover, 0f));
                Color ink = on || hot ? Theme.Text : Theme.Mix(Theme.Muted, Theme.Text, 0.35f);
                Glyphs.Draw(g, items[i].Icon, r.X + Theme.SF(26), r.Y + r.Height / 2f, Theme.SF(17), Theme.Fade(on ? (Theme.Light ? Theme.Text : Theme.Accent2) : hot ? Theme.Text : Theme.Muted, Alpha));
                Theme.DrawText(g, items[i].Name, Theme.F(13.5f, on), Theme.Fade(ink, Alpha), new RectangleF(r.X + Theme.SF(46), r.Y, r.Width - Theme.SF(76), r.Height), StringAlignment.Near);
                // Ctrl + this number opens it
                if (on || hot) Theme.DrawText(g, (i + 1).ToString(), Theme.F(10.5f, true), Theme.Faint, new RectangleF(r.Right - Theme.SF(26), r.Y, Theme.SF(16), r.Height));
            }
        }
    }

    /// <summary>The search box look in the menu: a click opens quick search.</summary>
    class RailSearch : SkControl
    {
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var b = new SolidBrush(hover ? Theme.ChipHover : Theme.Chip)) g.FillRectangle(b, r);
            using (var pen = new Pen(hover ? Theme.Fade(Theme.Accent2, 0.6f) : Theme.Line, 1f)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            Glyphs.Draw(g, "search", Theme.SF(18), Height / 2f, Theme.SF(14), hover ? Theme.Text : Theme.Muted);
            Theme.DrawText(g, "Search everything", Theme.F(12f), hover ? Theme.Text : Theme.Muted, new RectangleF(Theme.SF(34), 0, Width - Theme.SF(84), Height), StringAlignment.Near);
            Theme.DrawText(g, "Ctrl K", Theme.F(10.5f, true), Theme.Faint, new RectangleF(Width - Theme.SF(52), 0, Theme.SF(46), Height), StringAlignment.Far);
        }
    }
}
