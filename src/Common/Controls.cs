using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Base for all custom-drawn controls.</summary>
    public class SkControl : Control
    {
        protected bool hover, pressed;
        bool locked;

        public event EventHandler Pressed;

        public SkControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        public bool Locked
        {
            get { return locked; }
            set { if (locked != value) { locked = value; OnLockedChanged(); Invalidate(); } }
        }

        public virtual bool Clickable { get { return true; } }
        protected float Alpha { get { return locked ? 0.4f : 1f; } }

        protected virtual void OnLockedChanged() { }
        protected virtual bool Hit(Point p) { return true; }
        protected virtual void OnPress(Point p) { RaisePressed(); }
        protected void RaisePressed() { var h = Pressed; if (h != null) h(this, EventArgs.Empty); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = Hit(e.Location);
            Cursor = (h && Clickable && !locked) ? Cursors.Hand : Cursors.Default;
            if (h != hover) { hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hover || pressed) { hover = false; pressed = false; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            // Clicking any custom control takes focus away from text boxes, so typed values commit.
            var f = FindForm();
            if (f != null && f.ActiveControl != null && !Contains(f.ActiveControl)) f.ActiveControl = null;
            if (e.Button == MouseButtons.Left && Hit(e.Location) && !locked && Clickable) { pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = pressed;
            pressed = false;
            Invalidate();
            base.OnMouseUp(e);
            if (was && e.Button == MouseButtons.Left && Hit(e.Location) && !locked) OnPress(e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Backdrop.Paint(e.Graphics, this)) e.Graphics.Clear(BackColor);
            Theme.Hi(e.Graphics);
            Theme.Square = SquareShapes;
            try { Draw(e.Graphics); }
            finally { Theme.Square = false; }
            // keyboard focus ring (only shown once you use the keyboard, like Windows does)
            if (Focused && ShowFocusCues && KeyFocusable)
            {
                var r = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
                using (var p = Theme.Round(r, SquareShapes ? 0 : Math.Min(Theme.SF(9), Height / 2f - 1)))
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2f)))
                    e.Graphics.DrawPath(pen, p);
            }
        }

        protected virtual void Draw(Graphics g) { }

        /// <summary>Clickable controls draw square shapes (no rounded corners). The big Start button keeps its circle.</summary>
        protected virtual bool SquareShapes { get { return Clickable; } }

        // ---- keyboard: Tab reaches every clickable control, Enter or Space presses it ----

        /// <summary>The name a screen reader says for it.</summary>
        public virtual string AccessibleNameText { set { AccessibleName = value; } }

        /// <summary>Can be reached with Tab. Default: anything you can click.</summary>
        protected virtual bool KeyFocusable { get { return Clickable; } }

        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            SetStyle(ControlStyles.Selectable, KeyFocusable);
            TabStop = KeyFocusable;
        }

        /// <summary>What Enter / Space does. Default: a click in the middle.</summary>
        protected virtual void OnKeyActivate() { OnPress(new Point(Width / 2, Height / 2)); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || locked) return;
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && e.Modifiers == Keys.None)
            {
                OnKeyActivate();
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Apps || (e.KeyCode == Keys.F10 && e.Modifiers == Keys.Shift))
            {
                OnMenuKey();
                e.Handled = e.SuppressKeyPress = true;
            }
        }

        /// <summary>The menu key (or Shift+F10): opens the control's menu, if it has one.</summary>
        protected virtual void OnMenuKey() { }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>Rounded card with a small caps title.</summary>
    public class Card : Panel
    {
        public string Title = "";
        /// <summary>Extra words a search should find this card by.</summary>
        public string Keywords = "";
        bool found;
        /// <summary>Outlined in the accent color (a search found it).</summary>
        public bool Found { get { return found; } set { if (found != value) { found = value; Invalidate(); } } }

        public Card()
        {
            DoubleBuffered = true;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        // ---- fold up: click the title row to show only the title and a short summary ----
        /// <summary>The title row folds the card up and opens it again.</summary>
        public bool Foldable;
        /// <summary>Shown on the title row, on the right (what's set inside, in a few words).</summary>
        public string Summary = "";
        /// <summary>Height when open (unscaled, like Add's numbers).</summary>
        public float OpenHeight;
        bool folded, headHot;
        readonly List<Control> foldHidden = new List<Control>();
        public event EventHandler FoldChanged;
        public static float FoldedHeight { get { return 44; } }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (!Foldable || folded == value) return;
                folded = value;
                if (folded)
                {
                    // (Visible reads false for everything while the window isn't shown yet, so don't ask it)
                    foreach (Control c in Controls)
                        if (c.Top >= Theme.S(30)) { foldHidden.Add(c); c.Visible = false; }
                }
                else
                {
                    foreach (var c in foldHidden) if (!c.IsDisposed) c.Visible = true;
                    foldHidden.Clear();
                }
                AccessibleDescription = folded ? "Folded. Click the title or press Enter to open." : null;
                Invalidate();
                var h = FoldChanged; if (h != null) h(this, EventArgs.Empty);
            }
        }

        /// <summary>The height it should have now (unscaled).</summary>
        public float WantHeight { get { return Foldable && folded ? FoldedHeight : OpenHeight; } }

        bool OnHead(Point p) { return Foldable && p.Y < Theme.S(40); }

        // ---- keyboard: Tab stops on a foldable card's title row, Enter or Space folds and opens it ----
        protected override void OnCreateControl()
        {
            base.OnCreateControl();
            SetStyle(ControlStyles.Selectable, Foldable);
            TabStop = Foldable;
        }

        protected override bool IsInputKey(Keys k) { return (Foldable && (k == Keys.Enter || k == Keys.Space)) || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || !Foldable || e.Modifiers != Keys.None) return;
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Folded = !Folded; e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Left && !folded) { Folded = true; e.Handled = true; }
            else if (e.KeyCode == Keys.Right && folded) { Folded = false; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(new Rectangle(0, 0, Width, Theme.S(40))); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(new Rectangle(0, 0, Width, Theme.S(40))); }

        protected override AccessibleObject CreateAccessibilityInstance() { return new CardAcc(this); }

        /// <summary>A screen reader hears "While running, grouping" and, for foldable cards, whether it's open.</summary>
        class CardAcc : ControlAccessibleObject
        {
            readonly Card c;
            public CardAcc(Card c) : base(c) { this.c = c; }
            public override string Name
            {
                get
                {
                    if (!string.IsNullOrEmpty(c.AccessibleName)) return c.AccessibleName;
                    string t = c.Title ?? "";
                    return t.Length > 1 && t == t.ToUpperInvariant() ? t.Substring(0, 1) + t.Substring(1).ToLowerInvariant() : t;
                }
                set { }
            }
            public override AccessibleRole Role { get { return c.Foldable ? AccessibleRole.OutlineButton : AccessibleRole.Grouping; } }
            public override AccessibleStates State
            {
                get
                {
                    var s = base.State;
                    if (c.Foldable) s |= c.folded ? AccessibleStates.Collapsed : AccessibleStates.Expanded;
                    return s;
                }
            }
            public override string DefaultAction { get { return c.Foldable ? (c.folded ? "Open" : "Fold") : null; } }
            public override void DoDefaultAction() { if (c.Foldable) c.Folded = !c.Folded; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = OnHead(e.Location);
            if (h != headHot) { headHot = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(new Rectangle(0, 0, Width, Theme.S(40))); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (headHot) { headHot = false; Cursor = Cursors.Default; Invalidate(new Rectangle(0, 0, Width, Theme.S(40))); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && OnHead(e.Location)) Folded = !Folded;
        }

        void DrawFoldHead(Graphics g)
        {
            float cy = Theme.SF(20), ax = Width - Theme.SF(24);
            Color c = headHot ? Theme.Text : Theme.Muted;
            Glyphs.Draw(g, folded ? "right" : "down", ax, cy, Theme.SF(13), c);
            if (string.IsNullOrEmpty(Summary)) return;
            float tw = g.MeasureString(Title ?? "", Theme.F(11f, true)).Width;
            float x0 = Theme.SF(25) + tw + Theme.SF(14);
            Theme.DrawText(g, Summary, Theme.F(11.5f), headHot ? Theme.Text : Theme.Muted,
                new RectangleF(x0, Theme.SF(9), Math.Max(1f, ax - Theme.SF(14) - x0), Theme.SF(22)), StringAlignment.Far);
        }

        public T Add<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Card;
            Controls.Add(c);
            return c;
        }

        float Radius { get { return Theme.SF(18); } }

        /// <summary>The frosted glass fill (drawn behind this card and behind everything on it).</summary>
        public void PaintGlass(Graphics g)
        {
            var sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var p = Theme.Round(r, Radius))
            {
                using (var b = new SolidBrush(Theme.Glass)) g.FillPath(b, p);
                // a faint sheen on the top edge, like light on glass
                var top = new RectangleF(r.X, r.Y, r.Width, Math.Max(2f, Math.Min(r.Height, Theme.SF(60))));
                using (var b = new LinearGradientBrush(new RectangleF(top.X, top.Y - 1, top.Width, top.Height + 2),
                    Color.FromArgb(Theme.Light ? 60 : 10, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    var st = g.Save();
                    g.SetClip(top, CombineMode.Intersect);
                    g.FillPath(b, p);
                    g.Restore(st);
                }
            }
            g.SmoothingMode = sm;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!Backdrop.Paint(e.Graphics, this)) base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (Backdrop.Active(this))
            {
                using (var p = Theme.Round(r, Radius))
                {
                    // hairline border, lit by the accent at the top-left
                    using (var lg = new LinearGradientBrush(r, Theme.Mix(Theme.Line, Theme.Fade(Theme.Accent1, 0.8f), Theme.Light ? 0.3f : 0.4f), Theme.Line, 60f))
                    using (var pen = new Pen(lg, 1f))
                        g.DrawPath(pen, p);
                    if (found) using (var pen = new Pen(Theme.Accent2, Theme.SF(2f))) g.DrawPath(pen, p);
                }
            }
            else
            using (var p = Theme.Round(r, Theme.SF(14)))
            {
                using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
                // border: lit by the accent at the top-left, fading to the normal border
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(r,
                    Theme.Mix(Theme.CardBorder, Theme.Accent1, Theme.Light ? 0.35f : 0.45f), Theme.CardBorder, 60f))
                using (var pen = new Pen(lg, 1f))
                    g.DrawPath(pen, p);
                if (found) using (var pen = new Pen(Theme.Accent2, Theme.SF(2f))) g.DrawPath(pen, p);
            }
            if (!string.IsNullOrEmpty(Title))
            {
                // small glowing accent bar before the title
                var bar = new RectangleF(Theme.SF(16), Theme.SF(14), Theme.SF(3), Theme.SF(12));
                using (var glow = Theme.Round(new RectangleF(bar.X - Theme.SF(2), bar.Y - Theme.SF(2), bar.Width + Theme.SF(4), bar.Height + Theme.SF(4)), Theme.SF(3)))
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.25f))) g.FillPath(b, glow);
                using (var bp = Theme.Round(bar, Theme.SF(1.5f)))
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(new RectangleF(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), Theme.Accent1, Theme.Accent2, 90f))
                    g.FillPath(b, bp);
                Theme.DrawText(g, Title, Theme.F(11f, true), Theme.Mix(Theme.Muted, Theme.Text, 0.25f),
                    new RectangleF(Theme.SF(25), Theme.SF(9), Width - Theme.SF(41), Theme.SF(22)), StringAlignment.Near);
            }
            if (Foldable) DrawFoldHead(g);
            // keyboard focus ring on the title row (only after you use the keyboard, like Windows does)
            if (Foldable && Focused && ShowFocusCues)
                using (var p = Theme.Round(new RectangleF(Theme.SF(6), Theme.SF(4), Width - Theme.SF(12), Theme.SF(32)), Theme.SF(9)))
                using (var pen = new Pen(Theme.Accent2, Theme.SF(2f)))
                    g.DrawPath(pen, p);
        }
    }

    /// <summary>Plain or clickable text.</summary>
    public class TextLabel : SkControl
    {
        public Font TextFont = Theme.F(13);
        public Color Color = Theme.Text;
        public Color HoverColor = Theme.Accent2;
        public StringAlignment Align = StringAlignment.Near;
        public StringAlignment VAlign = StringAlignment.Center;
        public bool Wrap;
        public bool IsLink;
        public bool Gradient;   // fill the text with the accent gradient
        string tail = "";
        /// <summary>Gradient text only: small plain words right after it ("clicks").</summary>
        public string Tail { get { return tail; } set { if (tail != value) { tail = value ?? ""; Invalidate(); } } }

        public override bool Clickable { get { return IsLink; } }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void Draw(Graphics g)
        {
            if (Gradient && !string.IsNullOrEmpty(Text))
            {
                var sz = g.MeasureString(Text, TextFont);
                float x0 = Align == StringAlignment.Center ? (Width - sz.Width) / 2f : Align == StringAlignment.Far ? Width - sz.Width : 0;
                var gr = new RectangleF(Math.Max(0, x0), 0, Math.Max(2, Math.Min(Width, sz.Width)), Math.Max(2, Height));
                using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(gr, Theme.Fade(Theme.Accent1, Alpha), Theme.Fade(Theme.Accent2, Alpha), 20f))
                using (var sf = new StringFormat { Alignment = Align, LineAlignment = VAlign, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(Text, TextFont, b, new RectangleF(0, 0, Width, Height), sf);
                if (tail.Length > 0)
                    Theme.DrawText(g, tail, Theme.F(12f), Theme.Fade(Theme.Muted, Alpha), new RectangleF(x0 + sz.Width + Theme.SF(5), Theme.SF(4), Width - x0 - sz.Width, Height - Theme.SF(4)), StringAlignment.Near);
                return;
            }
            Color c = (IsLink && hover) ? HoverColor : Color;
            Theme.DrawText(g, Text, TextFont, Theme.Fade(c, Alpha), new RectangleF(0, 0, Width, Height), Align, VAlign, Wrap);
        }
    }

    /// <summary>Pill-shaped segmented selector with a sliding highlight.</summary>
    public class Segmented : SkControl
    {
        /// <summary>A soft white shine on the top half of a shape (covers the whole shape, so no seams).</summary>
        public static System.Drawing.Drawing2D.LinearGradientBrush Gloss(RectangleF r, float alpha)
        {
            var area = new RectangleF(r.X, r.Y - 1, Math.Max(2, r.Width), Math.Max(4, r.Height + 2));
            var b = new System.Drawing.Drawing2D.LinearGradientBrush(area, Color.FromArgb((int)Math.Max(0, Math.Min(255, alpha)), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f);
            b.Blend = new System.Drawing.Drawing2D.Blend { Factors = new[] { 0f, 0.75f, 1f, 1f }, Positions = new[] { 0f, 0.35f, 0.55f, 1f } };
            return b;
        }

        readonly string[] items;
        /// <summary>The labels (can be changed, then Invalidate).</summary>
        public string[] Items { get { return items; } }
        int sel;
        float pos;
        int hov = -1;
        readonly Timer anim = new Timer { Interval = 15 };
        // a running timer keeps a removed control alive: stop and release it with the control
        protected override void Dispose(bool disposing) { if (disposing) { anim.Stop(); anim.Dispose(); tip.Dispose(); } base.Dispose(disposing); }
        public float FontPx = 12.5f;
        public string[] Icons;
        public Color TrackColor = Theme.Track;
        public bool Border;
        public float[] Weights;          // relative widths (default: equal)
        public string[] Tooltips;        // shown when hovering a segment
        /// <summary>Big tiles with the icon above the label (the Click tab's modes), instead of a sliding pill.</summary>
        public bool Stacked;
        /// <summary>Stacked tiles only: no tile is picked (the choice lives elsewhere). Picking any tile clears it.</summary>
        public bool NoPick;
        readonly ToolTip tip = new ToolTip();

        public event EventHandler Changed;

        public Segmented(params string[] items)
        {
            this.items = items;
            anim.Tick += (s, e) =>
            {
                pos += (sel - pos) * 0.32f;
                if (Math.Abs(sel - pos) < 0.01f) { pos = sel; anim.Stop(); }
                Invalidate();
            };
        }

        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Locked && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                int n = sel + (e.KeyCode == Keys.Right ? 1 : -1);
                // skip icon-only tabs that have no name? no: every segment is a real choice
                if (n >= 0 && n < items.Length) SelectedIndex = n;
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnKeyActivate() { }   // Enter / Space: nothing (arrows choose)

        protected override AccessibleObject CreateAccessibilityInstance() { return new SegAcc(this); }

        class SegAcc : ControlAccessibleObject
        {
            readonly Segmented s;
            public SegAcc(Segmented s) : base(s) { this.s = s; }
            public override AccessibleRole Role { get { return AccessibleRole.PageTabList; } }
            public override string Value
            {
                get
                {
                    int i = s.sel;
                    if (s.NoPick) return "";
                    string t = i >= 0 && i < s.items.Length ? s.items[i] : "";
                    if (t.Length == 0 && s.Tooltips != null && i < s.Tooltips.Length) t = s.Tooltips[i] ?? "";
                    return t;
                }
                set { }
            }
        }

        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                if (value < 0 || value >= items.Length || (value == sel && !NoPick)) return;
                bool fromNone = NoPick;
                NoPick = false;
                sel = value;
                if (IsHandleCreated && Visible && !fromNone) anim.Start(); else { anim.Stop(); pos = sel; }
                Invalidate();
                var h = Changed; if (h != null) h(this, EventArgs.Empty);
            }
        }

        float[] Edges()
        {
            int n = items.Length;
            float pad = Theme.SF(3), total = Width - 2 * pad, sum = 0;
            for (int i = 0; i < n; i++) sum += Weights != null && i < Weights.Length ? Weights[i] : 1f;
            var e = new float[n + 1];
            e[0] = pad;
            float acc = 0;
            for (int i = 0; i < n; i++)
            {
                acc += Weights != null && i < Weights.Length ? Weights[i] : 1f;
                e[i + 1] = pad + total * acc / sum;
            }
            return e;
        }

        int IndexAt(Point p)
        {
            var e = Edges();
            for (int i = 0; i < items.Length; i++) if (p.X < e[i + 1]) return i;
            return items.Length - 1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hov)
            {
                hov = i;
                Invalidate();
                if (Tooltips != null) tip.SetToolTip(this, i >= 0 && i < Tooltips.Length ? Tooltips[i] : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }

        protected override void OnPress(Point p) { SelectedIndex = IndexAt(p); }

        void DrawTiles(Graphics g)
        {
            var ed = Edges();
            float gap = Theme.SF(4), rad = Theme.SF(12);
            bool glass = Backdrop.Active(this);
            for (int i = 0; i < items.Length; i++)
            {
                var cell = new RectangleF(ed[i] + gap - Theme.SF(3), 0.5f, ed[i + 1] - ed[i] - 2 * gap + Theme.SF(3), Height - 1f);
                using (var p = Theme.Round(cell, rad))
                {
                    bool hot = i == hov && !Locked && (i != sel || NoPick);
                    if (glass) Theme.FillGlassHover(g, p, hot, Alpha);
                    else using (var b = new SolidBrush(hot ? Theme.TrackHover : Theme.Track)) g.FillPath(b, p);
                    using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawPath(pen, p);
                }
            }
            // the picked tile glows; it slides to a new pick like the pill does
            if (!NoPick) DrawPick(g, ed, gap, rad);
            var font = Theme.F(FontPx, true);
            for (int i = 0; i < items.Length; i++)
            {
                var cell = new RectangleF(ed[i], 0, ed[i + 1] - ed[i], Height);
                Color c = Theme.Fade(i == sel && !NoPick ? Theme.OnSoftAccent : (i == hov && !Locked ? Theme.Text : Theme.Muted), Alpha);
                if (Icons != null && i < Icons.Length && Icons[i] != null)
                    Glyphs.Draw(g, Icons[i], cell.X + cell.Width / 2f, cell.Y + cell.Height * 0.38f, Theme.SF(20), c);
                Theme.DrawText(g, items[i], font, c, new RectangleF(cell.X, cell.Y + cell.Height * 0.6f, cell.Width, cell.Height * 0.32f));
            }
        }

        void DrawPick(Graphics g, float[] ed, float gap, float rad)
        {
            int i0 = Math.Max(0, Math.Min(items.Length - 1, (int)Math.Floor(pos)));
            int i1 = Math.Min(items.Length - 1, i0 + 1);
            float t = pos - i0;
            float px = ed[i0] + (ed[i1] - ed[i0]) * t;
            float pw = (ed[i0 + 1] - ed[i0]) + ((ed[i1 + 1] - ed[i1]) - (ed[i0 + 1] - ed[i0])) * t;
            var hl = new RectangleF(px + gap - Theme.SF(3), 0.5f, pw - 2 * gap + Theme.SF(3), Height - 1f);
            using (var p = Theme.Round(hl, rad))
            {
                using (var b = Theme.Grad(hl, false, 0.28f * Alpha)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Fade(Theme.Accent1, 0.95f * Alpha), Theme.SF(1.5f))) g.DrawPath(pen, p);
            }
        }

        protected override void Draw(Graphics g)
        {
            if (Stacked) { DrawTiles(g); return; }
            float pad = Theme.SF(3);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool glass = Backdrop.Active(this) && (TrackColor == Theme.Card || TrackColor == Theme.Track);
            float trackRad = glass ? r.Height / 2f : Theme.SF(10), pillRad = glass ? (Height - 2 * pad) / 2f : Theme.SF(8);
            using (var path = Theme.Round(r, trackRad))
            using (var b = new SolidBrush(glass ? (TrackColor == Theme.Card ? Theme.Glass : Theme.Chip) : TrackColor))
            {
                g.FillPath(b, path);
                if (Border) using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f)) g.DrawPath(pen, path);
            }

            var ed = Edges();
            int i0 = Math.Max(0, Math.Min(items.Length - 1, (int)Math.Floor(pos)));
            int i1 = Math.Min(items.Length - 1, i0 + 1);
            float t = pos - i0;
            float px = ed[i0] + (ed[i1] - ed[i0]) * t;
            float pw = (ed[i0 + 1] - ed[i0]) + ((ed[i1 + 1] - ed[i1]) - (ed[i0 + 1] - ed[i0])) * t;
            var pill = new RectangleF(px, pad, pw, Height - 2 * pad);
            for (int gi = 3; gi >= 1; gi--)
            {
                var gl = pill;
                gl.Inflate(gi * Theme.SF(1f), gi * Theme.SF(1f));
                using (var path = Theme.Round(gl, pillRad + gi))
                using (var b = new SolidBrush(Theme.Fade(Theme.Accent1, 0.10f * Alpha)))
                    g.FillPath(b, path);
            }
            using (var path = Theme.Round(pill, pillRad))
            using (var b = Theme.Grad(pill, false, Alpha))
                g.FillPath(b, path);
            using (var path = Theme.Round(pill, pillRad))
            using (var b = Gloss(pill, 46 * Alpha))
                g.FillPath(b, path);

            for (int i = 0; i < items.Length; i++)
            {
                var cell = new RectangleF(ed[i], 0, ed[i + 1] - ed[i], Height);
                Color c = Theme.Fade(i == sel ? (Alpha > 0.7f ? Theme.OnAccent : Theme.Text) : (i == hov && !Locked ? Theme.Text : Theme.Muted), Alpha);
                var font = Theme.F(FontPx, true);
                if (Icons != null && i < Icons.Length && Icons[i] != null && items[i].Length == 0)
                {
                    float isz = Theme.SF(FontPx + 4);
                    Glyphs.Draw(g, Icons[i], cell.X + cell.Width / 2f, cell.Y + cell.Height / 2f, isz, c);
                }
                else if (Icons != null && i < Icons.Length && Icons[i] != null)
                {
                    float isz = Theme.SF(FontPx + 3), gap = Theme.SF(FontPx < 12 ? 5 : 7);
                    float tw = g.MeasureString(items[i], font).Width;
                    float x0 = cell.X + (cell.Width - isz - gap - tw) / 2f;
                    Glyphs.Draw(g, Icons[i], x0 + isz / 2f, cell.Y + cell.Height / 2f, isz, c);
                    Theme.DrawText(g, items[i], font, c, new RectangleF(x0 + isz + gap, cell.Y, tw + Theme.SF(4), cell.Height), StringAlignment.Near);
                }
                else
                {
#if LAYOUTCHECK
                    float need = g.MeasureString(items[i], font).Width + Theme.SF(12);   // text plus breathing room
                    if (Theme.Overflow != null && items[i].Length > 0 && need > cell.Width) Theme.Overflow("[segment] " + items[i], need, cell.Width);
#endif
                    Theme.DrawText(g, items[i], font, c, cell);
                }
            }
        }
    }

    /// <summary>iOS-style on/off switch.</summary>
    public class ToggleSwitch : SkControl
    {
        bool on;
        float k;
        readonly Timer anim = new Timer { Interval = 15 };
        // a running timer keeps a removed control alive: stop and release it with the control
        protected override void Dispose(bool disposing) { if (disposing) { anim.Stop(); anim.Dispose(); } base.Dispose(disposing); }
        public event EventHandler Changed;

        public ToggleSwitch()
        {
            anim.Tick += (s, e) =>
            {
                float t = on ? 1f : 0f;
                k += (t - k) * 0.3f;
                if (Math.Abs(t - k) < 0.01f) { k = t; anim.Stop(); }
                Invalidate();
            };
        }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value;
                if (IsHandleCreated && Visible) anim.Start(); else k = on ? 1 : 0;
                Invalidate();
                var h = Changed; if (h != null) h(this, EventArgs.Empty);
            }
        }

        // switches keep their original pill and round knob (Rafael's call); the whole row stays the hit area
        protected override bool SquareShapes { get { return false; } }

        protected override void OnPress(Point p) { Checked = !Checked; AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); }

        protected override AccessibleObject CreateAccessibilityInstance() { return new SwitchAcc(this); }

        class SwitchAcc : ControlAccessibleObject
        {
            readonly ToggleSwitch t;
            public SwitchAcc(ToggleSwitch t) : base(t) { this.t = t; }
            public override AccessibleRole Role { get { return AccessibleRole.CheckButton; } }
            public override AccessibleStates State { get { return base.State | (t.Checked ? AccessibleStates.Checked : AccessibleStates.None); } }
            public override string DefaultAction { get { return t.Checked ? "Turn off" : "Turn on"; } }
            public override void DoDefaultAction() { if (!t.Locked) t.Checked = !t.Checked; }
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float rad = r.Height / 2f;
            using (var path = Theme.Round(r, rad))
            {
                using (var b = new SolidBrush(Theme.Fade(hover && !Locked ? Theme.Mix(Theme.SwitchOff, Color.White, 0.08f) : Theme.SwitchOff, Alpha)))
                    g.FillPath(b, path);
                if (k > 0.01f)
                    using (var b = Theme.Grad(r, false, k * Alpha))
                        g.FillPath(b, path);
            }
            float m = Theme.SF(3);
            float d = r.Height - 2 * m;
            float x = r.X + m + k * (r.Width - 2 * m - d);
            using (var b = new SolidBrush(Color.FromArgb((int)(50 * Alpha), 0, 0, 0)))
                Theme.FillDot(g, b, x, r.Y + m + Theme.SF(1), d, d);
            using (var b = new SolidBrush(Theme.Fade(Color.White, Alpha)))
                Theme.FillDot(g, b, x, r.Y + m, d, d);
        }
    }

    /// <summary>Number box with - and + buttons. Hold a button to repeat.</summary>
    public class Stepper : SkControl
    {
        readonly TextBox tb;
        double val, min = 0, max = 100;
        public int Decimals = 0;
        /// <summary>Shown after the number, like "%".</summary>
        public string Suffix = "";
        public Func<double, double> StepFn = v => 1;
        public event EventHandler ValueChanged;
        readonly Timer rep = new Timer();
        // a running timer keeps a removed control alive: stop and release it with the control
        protected override void Dispose(bool disposing) { if (disposing) { rep.Stop(); rep.Dispose(); } base.Dispose(disposing); }
        int repDir, zone;

        public Stepper()
        {
            tb = new TextBox
            {
                BorderStyle = BorderStyle.None,
                TextAlign = HorizontalAlignment.Center,
                BackColor = Theme.Track,
                ForeColor = Theme.Text,
                Font = Theme.F(15f, true),
                TabStop = true
            };
            Controls.Add(tb);
            tb.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Commit(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { Commit(); Step(1); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Commit(); Step(-1); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.A) { tb.SelectAll(); e.SuppressKeyPress = true; }
            };
            tb.Leave += (s, e) => Commit();
            // clicking into the box selects the whole number, so typing replaces it
            bool selectOnUp = false;
            tb.Enter += (s, e) => { selectOnUp = true; tb.BeginInvoke(new Action(tb.SelectAll)); };
            tb.MouseUp += (s, e) => { if (selectOnUp) { tb.SelectAll(); selectOnUp = false; } };
            rep.Tick += (s, e) => { rep.Interval = 55; Step(repDir); };
        }

        protected override bool KeyFocusable { get { return false; } }   // its number box takes the focus
        public override string AccessibleNameText { set { AccessibleName = value; tb.AccessibleName = value; } }

        public float ZoneScale = 1f;
        float Zone { get { return Height * ZoneScale; } }
        public float FontPx { set { tb.Font = Theme.F(value, true); PerformLayout(); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int z = (int)Zone;
            tb.Width = Math.Max(10, Width - 2 * z);
            tb.Left = z;
            tb.Top = (Height - tb.Height) / 2;
        }

        public void SetRange(double mn, double mx) { min = mn; max = mx; SetValue(val, false); }

        public double Value
        {
            get { return val; }
            set { SetValue(value, true); }
        }

        void SetValue(double v, bool raise)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = val;
            v = Math.Max(min, Math.Min(max, Math.Round(v, Decimals)));
            bool changed = v != val;
            val = v;
            tb.Text = Format(v);
            Invalidate();
            if (changed && raise) { var h = ValueChanged; if (h != null) h(this, EventArgs.Empty); }
        }

        string Format(double v)
        {
            string fmt = Decimals > 0 ? "#,##0." + new string('#', Decimals) : "#,##0";
            return v.ToString(fmt, CultureInfo.CurrentCulture) + Suffix;
        }

        public void Commit()
        {
            string t = tb.Text.Trim().Replace(" ", "").Replace(" ", "");
            if (Suffix.Length > 0) t = t.Replace(Suffix.Trim(), "");
            double v;
            if (!double.TryParse(t, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out v) &&
                !double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                v = val;
            SetValue(v, true);
        }

        void Step(int dir)
        {
            if (Locked) return;
            double s = StepFn(dir > 0 ? val : val - 1e-9);
            double nv = Math.Round((val + dir * s) / s) * s;
            SetValue(nv, true);
        }

        protected override void OnLockedChanged()
        {
            tb.ReadOnly = Locked;
            tb.ForeColor = Locked ? Theme.Faint : Theme.Text;
            if (Locked) rep.Stop();
        }

        int ZoneAt(Point p) { return p.X < Zone ? -1 : (p.X > Width - Zone ? 1 : 0); }
        protected override bool Hit(Point p) { return ZoneAt(p) != 0; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int z = ZoneAt(e.Location);
            if (z != zone) { zone = z; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { zone = 0; rep.Stop(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int z = ZoneAt(e.Location);
            if (e.Button == MouseButtons.Left && z != 0 && !Locked)
            {
                Commit();
                repDir = z;
                Step(z);
                rep.Interval = 420;
                rep.Start();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e) { rep.Stop(); base.OnMouseUp(e); }
        protected override void OnPress(Point p) { }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            bool glass = Backdrop.Active(this);
            float rad = glass ? r.Height / 2f : Theme.SF(10);
            using (var path = Theme.Round(r, rad))
            {
                using (var b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
                if (glass) using (var pen = new Pen(Theme.Line, 1f)) g.DrawPath(pen, path);
            }

            float z = Zone;
            for (int side = -1; side <= 1; side += 2)
            {
                var zr = side < 0 ? new RectangleF(r.X + Theme.SF(3), r.Y + Theme.SF(3), z - Theme.SF(6), r.Height - Theme.SF(6))
                                  : new RectangleF(r.Right - z + Theme.SF(3), r.Y + Theme.SF(3), z - Theme.SF(6), r.Height - Theme.SF(6));
                bool hz = zone == side && !Locked;
                if (hz)
                {
                    using (var path = Theme.Round(zr, glass ? zr.Height / 2f : Theme.SF(8)))
                    using (var b = new SolidBrush(pressed ? Theme.Mix(Theme.TrackHover, Color.White, 0.08f) : Theme.TrackHover))
                        g.FillPath(b, path);
                }
                float cx = zr.X + zr.Width / 2f, cy = zr.Y + zr.Height / 2f, a = Math.Min(Theme.SF(5), zr.Width * 0.3f);
                using (var pen = new Pen(Theme.Fade(hz ? Theme.Text : Theme.Muted, Alpha), Theme.SF(1.8f)))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, cx - a, cy, cx + a, cy);
                    if (side > 0) g.DrawLine(pen, cx, cy - a, cx, cy + a);
                }
            }
        }
    }

    /// <summary>Rounded button. Primary/Danger use the gradient.</summary>
    public class PillButton : SkControl
    {
        public bool Primary, Danger;
        public string Icon;
        public float FontPx = 12.5f;

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (pressed) r.Inflate(-Theme.SF(1), -Theme.SF(1));
            bool glass = Backdrop.Active(this);
            using (var path = Theme.Round(r, glass ? r.Height / 2f : Math.Min(Theme.SF(12), r.Height / 2f)))
            {
                if (Primary || Danger)
                {
                    using (var b = Theme.Grad(r, Danger, Alpha)) g.FillPath(b, path);
                    using (var b = Segmented.Gloss(r, 40 * Alpha))
                        g.FillPath(b, path);
                    if (hover && !Locked)
                        using (var b = new SolidBrush(Color.FromArgb(pressed ? 10 : 28, 255, 255, 255))) g.FillPath(b, path);
                }
                else if (glass)
                {
                    bool hot = hover && !Locked;
                    Theme.FillGlassHover(g, path, hot);
                    using (var pen = new Pen(hot ? Theme.Fade(Theme.Accent1, 0.55f) : Theme.Line, 1f)) g.DrawPath(pen, path);
                }
                else
                {
                    Color c = hover && !Locked ? Theme.TrackHover : Theme.Track;
                    using (var b = new SolidBrush(c)) g.FillPath(b, path);
                    using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawPath(pen, path);
                }
            }

            Color fg = Theme.Fade(Danger ? Color.White : Primary && Alpha > 0.7f ? Theme.OnAccent : Theme.Text, Alpha);
            var font = Theme.F(FontPx, true);
            string txt = Text ?? "";
            float tw = txt.Length > 0 ? g.MeasureString(txt, font).Width : 0;
            float isz = Theme.SF(FontPx + 2.5f);
            float icon = Icon != null ? isz + (txt.Length > 0 ? Theme.SF(7) : 0) : 0;
            float x = (Width - tw - icon) / 2f;
#if LAYOUTCHECK
            if (Theme.Overflow != null && tw + icon + Theme.SF(14) > Width) Theme.Overflow("[button] " + txt, tw + icon + Theme.SF(14), Width);
#endif
            if (Icon != null) Glyphs.Draw(g, Icon, x + isz / 2f, Height / 2f, isz, fg);
            if (txt.Length > 0)
                Theme.DrawText(g, txt, font, fg, new RectangleF(x + icon, 0, tw + Theme.SF(4), Height), StringAlignment.Near);
        }
    }

    /// <summary>Title bar buttons.</summary>
    public class IconButton : SkControl
    {
        public enum Kind { Close, Minimize, Pin, Mini, Expand, Help, Maximize, Search }
        public Kind Glyph;
        bool active;
        public bool Active { get { return active; } set { active = value; Invalidate(); } }

        protected override void Draw(Graphics g)
        {
            bool close = Glyph == Kind.Close;
            if (hover && Backdrop.Active(this))
            {
                var hr = new RectangleF(Theme.SF(4), Theme.SF(5), Width - Theme.SF(8), Height - Theme.SF(10));
                using (var p = Theme.Round(hr, Theme.SF(8)))
                {
                    if (close) using (var b = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillPath(b, p);
                    else Theme.FillGlassHover(g, p, true);
                }
            }
            else if (hover)
                using (var b = new SolidBrush(close ? Color.FromArgb(232, 17, 35) : Theme.TrackHover))
                    g.FillRectangle(b, ClientRectangle);

            Color c = hover ? (close ? Color.White : Theme.Text) : (active && Glyph != Kind.Maximize ? Theme.Accent2 : Theme.Muted);
            float cx = Width / 2f, cy = Height / 2f, a = Theme.SF(5);
            using (var pen = new Pen(c, Theme.SF(1.3f)))
            {
                if (Glyph == Kind.Close)
                {
                    g.DrawLine(pen, cx - a, cy - a, cx + a, cy + a);
                    g.DrawLine(pen, cx - a, cy + a, cx + a, cy - a);
                }
                else if (Glyph == Kind.Minimize)
                {
                    g.DrawLine(pen, cx - a, cy, cx + a, cy);
                }
                else if (Glyph == Kind.Maximize)
                {
                    // one square; two (restore) while maximized (Active)
                    float q = Theme.SF(9.5f);
                    if (!active) g.DrawRectangle(pen, cx - q / 2, cy - q / 2, q, q);
                    else
                    {
                        float o = Theme.SF(2f);
                        g.DrawRectangle(pen, cx - q / 2 - o / 2, cy - q / 2 + o, q - o, q - o);
                        g.DrawLines(pen, new[] { new PointF(cx - q / 2 + o / 2, cy - q / 2 + o), new PointF(cx - q / 2 + o / 2, cy - q / 2), new PointF(cx + q / 2 + o / 2, cy - q / 2), new PointF(cx + q / 2 + o / 2, cy + q / 2 - o), new PointF(cx + q / 2 - o / 2, cy + q / 2 - o) });
                    }
                }
                else if (Glyph == Kind.Mini)
                {
                    var outer = new RectangleF(cx - Theme.SF(7), cy - Theme.SF(5.5f), Theme.SF(14), Theme.SF(11));
                    using (var p = Theme.Round(outer, Theme.SF(2))) g.DrawPath(pen, p);
                    using (var b = new SolidBrush(c)) g.FillRectangle(b, cx + Theme.SF(0.5f), cy + Theme.SF(0.5f), Theme.SF(4.5f), Theme.SF(3.5f));
                }
                else if (Glyph == Kind.Expand)
                {
                    float e = Theme.SF(5.5f), t = Theme.SF(3f);
                    g.DrawLine(pen, cx - e, cy + e, cx + e, cy - e);
                    g.DrawLine(pen, cx + e - t, cy - e, cx + e, cy - e);
                    g.DrawLine(pen, cx + e, cy - e, cx + e, cy - e + t);
                    g.DrawLine(pen, cx - e, cy + e - t, cx - e, cy + e);
                    g.DrawLine(pen, cx - e, cy + e, cx - e + t, cy + e);
                }
                else if (Glyph == Kind.Search) Glyphs.Draw(g, "search", cx, cy, Theme.SF(15), c);
                else if (Glyph == Kind.Help)
                {
                    var f = Theme.F(13f, true);   // shared cached font: never dispose it
                    using (var b = new SolidBrush(c))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString("?", f, b, new RectangleF(cx - Theme.SF(10), cy - Theme.SF(11), Theme.SF(20), Theme.SF(20)), sf);
                }
                else
                {
                    float s = Theme.SF(9);
                    var back = new RectangleF(cx - s / 2 - Theme.SF(2.5f), cy - s / 2 - Theme.SF(2.5f), s, s);
                    var front = new RectangleF(cx - s / 2 + Theme.SF(2.5f), cy - s / 2 + Theme.SF(2.5f), s, s);
                    using (var p = Theme.Round(back, Theme.SF(2))) g.DrawPath(pen, p);
                    using (var p = Theme.Round(front, Theme.SF(2)))
                    {
                        using (var b = new SolidBrush(hover ? Theme.TrackHover : BackColor)) g.FillPath(b, p);
                        if (active) using (var b = new SolidBrush(Theme.Fade(Theme.Accent2, 0.35f))) g.FillPath(b, p);
                        g.DrawPath(pen, p);
                    }
                }
            }
        }
    }

    /// <summary>The big round Start / Stop button.</summary>
    public class StartButton : SkControl
    {
        protected override bool SquareShapes { get { return false; } }
        public enum Mode { Idle, Countdown, Running }
        Mode mode = Mode.Idle;
        int count;
        float hov;
        string keyLabel = "F6";
        public string KeyLabel { get { return keyLabel; } set { keyLabel = value ?? ""; Invalidate(); } }
        readonly Timer anim = new Timer { Interval = 16 };
        // a running timer keeps a removed control alive: stop and release it with the control
        protected override void Dispose(bool disposing) { if (disposing) { anim.Stop(); anim.Dispose(); FreeLayers(); } base.Dispose(disposing); }

        public StartButton()
        {
            anim.Tick += (s, e) =>
            {
                if (!OnScreen) { anim.Stop(); return; }   // hidden in the tray or minimized: don't burn CPU
                anim.Interval = mode == Mode.Idle ? 16 : 33;
                float t = (hover && !Locked) ? 1f : 0f;
                hov += (t - hov) * 0.22f;
                if (Math.Abs(t - hov) < 0.01f) hov = t;
                Invalidate();
                if (mode == Mode.Idle && hov == t) anim.Stop();
            };
        }

        bool OnScreen
        {
            get
            {
                var f = FindForm();
                return IsHandleCreated && Visible && f != null && f.Visible && f.WindowState != FormWindowState.Minimized;
            }
        }

        public void SetState(Mode m, int countdown)
        {
            if (m == mode && countdown == count)
            {
                if (m != Mode.Idle && !anim.Enabled && OnScreen) anim.Start();   // window shown again during a run
                return;
            }
            mode = m;
            count = countdown;
            if (m != Mode.Running) FreeLayers();
            anim.Start();
            Invalidate();
        }

        float R { get { return Math.Min(Width, Height) * 0.36f; } }

        protected override bool Hit(Point p)
        {
            float dx = p.X - Width / 2f, dy = p.Y - Height / 2f;
            return dx * dx + dy * dy <= R * R;
        }

        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); anim.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); anim.Start(); }

        protected override void Draw(Graphics g)
        {
            bool danger = mode == Mode.Running;
            float cx = Width / 2f, cy = Height / 2f;
            float R0 = R * (pressed ? 0.97f : 1f);
            Color glowC = danger ? Theme.Danger1 : Theme.Accent1;

            // soft glow
            float gr = Math.Min(Width, Height) / 2f - 1;
            // while it runs, only the rings move: the rest is drawn once and kept
            bool keep = mode == Mode.Running && (hov == 0f || hov == 1f) && !pressed;
            if (keep) DrawLayers();
            if (keep) DrawLayer(g, under);
            else DrawGlow(g, cx, cy, R0, gr, glowC);

            // pulse rings while running / counting down
            if (mode != Mode.Idle)
            {
                int period = mode == Mode.Running ? 1300 : 1000;
                for (int i = 0; i < 2; i++)
                {
                    float ph = ((Environment.TickCount + i * period / 2) % period) / (float)period;
                    float rr = R0 + Theme.SF(4) + ph * (gr - R0 - Theme.SF(6));
                    using (var pen = new Pen(Theme.Fade(danger ? Theme.Danger2 : Theme.Accent2, (1 - ph) * 0.7f), Theme.SF(2)))
                        g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2, rr * 2);
                }
            }

            if (keep) DrawLayer(g, over);
            else DrawBody(g, cx, cy, R0, danger);
            if (mode == Mode.Running)
            {
                // a spinning comet on the ring
                float orr = R0 + Theme.SF(9);
                var orect = new RectangleF(cx - orr, cy - orr, orr * 2, orr * 2);
                float ang = (Environment.TickCount % 1600) / 1600f * 360f;
                Color cc = danger ? Theme.Danger2 : Theme.Accent2;
                for (int i = 0; i < 12; i++)
                    using (var pen = new Pen(Theme.Fade(cc, (1f - i / 12f) * 0.9f), Theme.SF(3f)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                        g.DrawArc(pen, orect, ang - i * 6f, 6f);
            }
        }

        // the parts that stay the same during a run
        Bitmap under, over;
        string layersKey = "";

        void DrawLayers()
        {
            string key = Width + "," + Height + "," + hov + "," + Alpha + "," + keyLabel + "," + Theme.Scale + "," + Theme.Danger1.ToArgb() + "," + Theme.Danger2.ToArgb() + "," + Theme.Chip.ToArgb() + "," + Theme.Line.ToArgb() + "," + Backdrop.Active(this);
            if (key == layersKey && under != null) return;
            FreeLayers();
            layersKey = key;
            float cx = Width / 2f, cy = Height / 2f;
            under = Layer(); over = Layer();
            using (var g = Graphics.FromImage(under)) { Theme.Hi(g); DrawGlow(g, cx, cy, R, Math.Min(Width, Height) / 2f - 1, Theme.Danger1); }
            using (var g = Graphics.FromImage(over)) { Theme.Hi(g); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; DrawBody(g, cx, cy, R, true); }
        }

        void DrawLayer(Graphics g, Bitmap b)
        {
            var im = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;   // one to one
            g.DrawImage(b, new Rectangle(0, 0, Width, Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = im;
        }

        Bitmap Layer() { return new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb); }

        void FreeLayers()
        {
            if (under != null) under.Dispose();
            if (over != null) over.Dispose();
            under = over = null;
        }

        void DrawGlow(Graphics g, float cx, float cy, float R0, float gr, Color glowC)
        {
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - gr, cy - gr, gr * 2, gr * 2);
                using (var pb = new PathGradientBrush(gp))
                {
                    float glow = mode == Mode.Idle ? 0.38f + 0.25f * hov : 0.6f;
                    pb.CenterColor = Theme.Fade(glowC, glow);
                    pb.SurroundColors = new[] { Theme.Fade(glowC, 0f) };
                    float f = R0 / gr;
                    pb.FocusScales = new PointF(f, f);
                    g.FillPath(pb, gp);
                }
            }

        }

        void DrawBody(Graphics g, float cx, float cy, float R0, bool danger)
        {
            bool glass = Backdrop.Active(this);
            // orbit ring: a thin track (a frosted halo in glass windows)
            {
                float orr = R0 + Theme.SF(9);
                var orect = new RectangleF(cx - orr, cy - orr, orr * 2, orr * 2);
                if (glass)
                {
                    float hr = R0 + Theme.SF(13);
                    using (var b = new SolidBrush(Theme.Fade(Theme.Chip, Alpha))) g.FillEllipse(b, cx - hr, cy - hr, hr * 2, hr * 2);
                    using (var pen = new Pen(Theme.Fade(Theme.Line, Alpha), 1f)) g.DrawEllipse(pen, cx - hr, cy - hr, hr * 2, hr * 2);
                }
                else
                    using (var pen = new Pen(Theme.Fade(Theme.CardBorder, Alpha), Theme.SF(1.5f))) g.DrawEllipse(pen, orect);
            }

            // button body
            var body = new RectangleF(cx - R0, cy - R0, R0 * 2, R0 * 2);
            if (glass)
            {
                // a bright gradient rim around the orb
                var rim = body;
                rim.Inflate(Theme.SF(3), Theme.SF(3));
                using (var b = Theme.Grad(rim, danger, Alpha)) g.FillEllipse(b, rim);
                using (var b = new SolidBrush(Color.FromArgb((int)(70 * Alpha), 255, 255, 255))) g.FillEllipse(b, rim);
            }
            using (var b = Theme.Grad(body, danger, Alpha)) g.FillEllipse(b, body);
            if (glass)
            {
                using (var bodyPath = new GraphicsPath())
                {
                    bodyPath.AddEllipse(body);
                    var st = g.Save();
                    g.SetClip(bodyPath, CombineMode.Intersect);
                    // soft shade at the bottom, so it looks round
                    using (var b = new LinearGradientBrush(new RectangleF(body.X, body.Y - 1, body.Width, body.Height + 2),
                        Color.FromArgb(0, 0, 0, 0), Color.FromArgb((int)(46 * Alpha), 0, 0, 0), 90f))
                    {
                        b.Blend = new Blend { Positions = new[] { 0f, 0.55f, 1f }, Factors = new[] { 0f, 0f, 1f } };
                        g.FillRectangle(b, body);
                    }
                    // glossy light at the top-left
                    float hr = R0 * 0.78f, hx = cx - R0 * 0.36f, hy = cy - R0 * 0.48f;
                    using (var hp = new GraphicsPath())
                    {
                        hp.AddEllipse(hx - hr, hy - hr, hr * 2, hr * 2);
                        using (var pb = new PathGradientBrush(hp))
                        {
                            pb.CenterColor = Color.FromArgb((int)(120 * Alpha), 255, 255, 255);
                            pb.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                            pb.Blend = new Blend { Positions = new[] { 0f, 0.5f, 1f }, Factors = new[] { 0f, 0.35f, 1f } };
                            g.FillPath(pb, hp);
                        }
                    }
                    g.Restore(st);
                }
            }
            if (hov > 0)
                using (var b = new SolidBrush(Color.FromArgb((int)(26 * hov), 255, 255, 255))) g.FillEllipse(b, body);
            if (!glass)
            {
                var inner = body;
                inner.Inflate(-Theme.SF(7), -Theme.SF(7));
                using (var pen = new Pen(Color.FromArgb(45, 255, 255, 255), Theme.SF(1.5f))) g.DrawEllipse(pen, inner);
            }

            // label
            string big, small;
            if (mode == Mode.Countdown) { big = count.ToString(); small = "get ready"; }
            else if (mode == Mode.Running) { big = "STOP"; small = keyLabel; }
            else { big = "START"; small = keyLabel; }
            float k = Math.Min(1f, Math.Min(Width, Height) / Theme.SF(184)), kt = 0.35f + 0.65f * k;   // smaller words on a smaller button
            float bigPx = (mode == Mode.Countdown ? 44f : glass ? 25f : 22f) * kt;
            if (glass && mode != Mode.Countdown && (danger || Theme.OnAccent == Color.White))
                Theme.DrawText(g, big, Theme.F(bigPx, true), Color.FromArgb(40, 0, 0, 0),
                    new RectangleF(body.X, cy - Theme.SF(bigPx) * 0.85f + Theme.SF(1.5f), body.Width, Theme.SF(bigPx) * 1.4f));
            Color ink = danger ? Color.White : Theme.OnAccent;
            Theme.DrawText(g, big, Theme.F(bigPx, true), ink,
                new RectangleF(body.X, cy - Theme.SF(bigPx) * 0.85f, body.Width, Theme.SF(bigPx) * 1.4f));
            Theme.DrawText(g, small, Theme.F(Math.Max(9.5f, 11.5f * kt), true), Theme.Fade(ink, 0.82f),
                new RectangleF(body.X, cy + Theme.SF((mode == Mode.Countdown ? 24 : 16) * k), body.Width, Theme.SF(18)));
        }
    }

    /// <summary>Keycap hints: [F6] Start / Stop.</summary>
    public class HotkeyHint : SkControl
    {
        public string[][] Rows = new string[0][];
        public float RowH = 28;
        public override bool Clickable { get { return false; } }

        protected override void Draw(Graphics g)
        {
            float y = 0, rowH = Theme.SF(RowH);
            foreach (var row in Rows)
            {
                float tw = g.MeasureString(row[0], Theme.F(11f, true)).Width;
                var cap = new RectangleF(0.5f, y + Theme.SF(RowH < 26 ? 2 : 3), Math.Max(Theme.SF(32), tw + Theme.SF(12)), Theme.SF(Math.Min(22, RowH - 4)));
                bool glass = Backdrop.Active(this);
                using (var p = Theme.Round(cap, Theme.SF(7)))
                using (var b = new SolidBrush(glass ? Theme.Chip : Theme.Card))
                using (var pen = new Pen(glass ? Theme.Line : Theme.CardBorder, 1f))
                {
                    g.FillPath(b, p);
                    g.DrawPath(pen, p);
                }
                Theme.DrawText(g, row[0], Theme.F(11f, true), Theme.Text, cap);
                Theme.DrawText(g, row[1], Theme.F(12.5f), Theme.Muted,
                    new RectangleF(cap.Right + Theme.SF(10), y, Width - cap.Right - Theme.SF(10), rowH), StringAlignment.Near);
                y += rowH;
            }
        }
    }
}
