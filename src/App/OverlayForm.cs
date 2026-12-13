using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AC
{
    /// <summary>Small see-through badge on top of your game while a run is going. Clicks pass through it.</summary>
    class OverlayForm : Form
    {
        string lastText = null;
        Color lastDot;
        Rectangle lastScreen;
        int lastPos = -1;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Size = new Size(10, 10);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; // layered, click-through, toolwindow, noactivate, topmost
                return cp;
            }
        }

        /// <summary>Draws the badge (only when something changed). pos: 0 top left, 1 top middle, 2 top right.</summary>
        public void Set(string text, Color dot, Rectangle screen, int pos)
        {
            if (text == lastText && dot == lastDot && screen == lastScreen && pos == lastPos && Visible) return;
            lastText = text; lastDot = dot; lastScreen = screen; lastPos = pos;
            using (var bmp = Render(text, dot))
            {
                int w = bmp.Width, h = bmp.Height, margin = Theme.S(10);
                int x = pos == 0 ? screen.Left + margin : pos == 2 ? screen.Right - w - margin : screen.Left + (screen.Width - w) / 2;
                int y = screen.Top + margin;
                if (!Visible) { Bounds = new Rectangle(x, y, w, h); Show(); }
                Native.SetLayeredBitmap(Handle, bmp, x, y);
            }
        }

        /// <summary>The badge picture (with see-through corners).</summary>
        public static Bitmap Render(string text, Color dot)
        {
            var font = Theme.F(12f, true);
            Size ts;
            using (var tmp = new Bitmap(1, 1))
            using (var g0 = Graphics.FromImage(tmp))
                ts = Size.Ceiling(g0.MeasureString(text, font));
            int h = Theme.S(30), pad = Theme.S(12), dotD = Theme.S(10);
            int w = pad + dotD + Theme.S(8) + ts.Width + pad;
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.Clear(Color.Transparent);
                    var r = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                    using (var path = Theme.Round(r, h / 2f))
                    {
                        using (var b = new SolidBrush(Color.FromArgb(215, 16, 17, 23))) g.FillPath(b, path);
                        using (var pen = new Pen(Color.FromArgb(160, Theme.Accent1), 1f)) g.DrawPath(pen, path);
                    }
                    using (var b = new SolidBrush(dot)) g.FillEllipse(b, pad, (h - dotD) / 2f, dotD, dotD);
                    using (var b = new SolidBrush(Theme.Text))
                        g.DrawString(text, font, b, pad + dotD + Theme.S(8), (h - ts.Height) / 2f + Theme.SF(0.5f));
                }
            }
            return bmp;
        }

        public void HideBadge()
        {
            if (Visible) Hide();
            lastText = null;
        }
    }
}
