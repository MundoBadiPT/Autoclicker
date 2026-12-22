using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Compact always-on-top window: Start/Stop, the count and a status line.</summary>
    class MiniForm : Form
    {
        public PillButton Toggle;
        public IconButton Expand;
        TextLabel count, status, vars;
        Bitmap icon;
        public const int W = 320, H = 68, VarsH = 24;

        public event Action ToggleRequested, ExpandRequested, Moved;

        /// <summary>Redraws the small icon in the current icon colors.</summary>
        public void RefreshIcon()
        {
            var old = icon;
            icon = Theme.AppBitmap(Theme.S(16));
            if (old != null) old.Dispose();
            Invalidate();
        }

        public MiniForm()
        {
            Text = AppInfo.Name;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ShowInTaskbar = true;
            TopMost = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            icon = Theme.AppBitmap(Theme.S(16));

            Toggle = Put(new PillButton { Text = "Start", Primary = true, FontPx = 13.5f }, 30, 16, 82, 36);
            count = Put(new TextLabel { TextFont = Theme.F(15f, true), Text = "0 clicks" }, 124, 10, 150, 26);
            status = Put(new TextLabel { TextFont = Theme.F(11f), Color = Theme.Muted, Text = "Ready" }, 124, 36, 150, 20);
            vars = Put(new TextLabel { TextFont = Theme.F(11.5f, true), Color = Theme.Accent2, Text = "" }, 12, H - 2, W - 24, VarsH - 4);
            vars.Visible = false;
            Expand = Put(new IconButton { Glyph = IconButton.Kind.Expand }, W - 44, 1, 43, H - 2);
            Toggle.Pressed += (s, e) => { var h = ToggleRequested; if (h != null) h(); };
            Expand.Pressed += (s, e) => { var h = ExpandRequested; if (h != null) h(); };
            var tips = new ToolTip();
            Disposed += (s, e) => tips.Dispose();
            tips.SetToolTip(Expand, "Back to the full window");
        }

        T Put<T>(T c, float x, float y, float w, float h) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = Theme.Bg;
            Controls.Add(c);
            return c;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000;       // drop shadow
                cp.ExStyle |= 0x08000000;       // WS_EX_NOACTIVATE: clicking it doesn't take focus from your game
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ActiveControl = null; }   // nothing focused until you press Tab

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Native.DragWindow(Handle); var h = Moved; if (h != null) h(); }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Hi(g);
            g.DrawImage(icon, Theme.S(8), (Theme.S(H) - icon.Height) / 2);
            if (vars.Visible)
                using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, Theme.S(12), Theme.S(H - 5), Width - Theme.S(12), Theme.S(H - 5));
            using (var pen = new Pen(Theme.CardBorder, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>The run's variables ("hp 45  coins 1,200") on a line under the status. Empty hides the line.</summary>
        public void SetVars(string text)
        {
            text = text ?? "";
            bool show = text.Length > 0;
            if (show && vars.Text != text) { vars.Text = text; vars.Invalidate(); }
            if (show == vars.Visible) return;
            vars.Visible = show;
            ClientSize = new Size(Theme.S(W), Theme.S(show ? H + VarsH : H));
            Native.RoundCorners(Handle);
            Invalidate();
        }

        public void SetState(string btn, bool danger, string countText, string statusText, Color statusColor)
        {
            if (Toggle.Text != btn || Toggle.Danger != danger) { Toggle.Text = btn; Toggle.Danger = danger; Toggle.Primary = !danger; Toggle.Invalidate(); }
            if (count.Text != countText) count.Text = countText;
            if (status.Text != statusText || status.Color != statusColor) { status.Text = statusText; status.Color = statusColor; status.Invalidate(); }
        }
    }
}
