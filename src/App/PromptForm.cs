using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A small themed dialog asking for one line of text.</summary>
    class PromptForm : Form
    {
        readonly InputBox input, input2;
        readonly PillButton ok, cancel;
        public string Value { get { return input.Box.Text.Trim(); } }
        public string Value2 { get { return input2 == null ? "" : input2.Box.Text.Trim(); } }
        const int W = 360;
        int H = 170;

        /// <summary>With <paramref name="hint2"/>: a second line of text under the first (Tab moves between them).</summary>
        public PromptForm(string title, string hint, string initial, string hint2 = null, string initial2 = null)
        {
            if (hint2 != null) H += 44;
            Text = title;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            var t = new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near };
            t.Bounds = new Rectangle(Theme.S(24), Theme.S(22), Theme.S(W - 48), Theme.S(26));
            t.BackColor = Theme.Bg; Controls.Add(t);

            input = new InputBox { Placeholder = hint };
            input.Box.Font = Theme.F(13f);
            input.Box.Text = initial ?? "";
            input.Bounds = new Rectangle(Theme.S(24), Theme.S(56), Theme.S(W - 48), Theme.S(34));
            input.BackColor = Theme.Card; Controls.Add(input);
            if (hint2 != null)
            {
                input2 = new InputBox { Placeholder = hint2 };
                input2.Box.Font = Theme.F(13f);
                input2.Box.Text = initial2 ?? "";
                input2.Bounds = new Rectangle(Theme.S(24), Theme.S(100), Theme.S(W - 48), Theme.S(34));
                input2.BackColor = Theme.Card; Controls.Add(input2);
            }

            cancel = new PillButton { Text = "Cancel", FontPx = 13f };
            cancel.Bounds = new Rectangle(Theme.S(W - 24 - 200), Theme.S(H - 52), Theme.S(96), Theme.S(36));
            cancel.BackColor = Theme.Bg; Controls.Add(cancel);
            ok = new PillButton { Text = "OK", Primary = true, FontPx = 13f };
            ok.Bounds = new Rectangle(Theme.S(W - 24 - 96), Theme.S(H - 52), Theme.S(96), Theme.S(36));
            ok.BackColor = Theme.Bg; Controls.Add(ok);

            ok.Pressed += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            KeyEventHandler keys = (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; DialogResult = DialogResult.OK; Close(); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            input.Box.KeyDown += keys;
            if (input2 != null) input2.Box.KeyDown += keys;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); TopMost = true; Activate(); input.Box.Focus(); input.Box.SelectAll(); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Native.DragWindow(Handle); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Hi(e.Graphics);
            using (var pen = new Pen(Theme.CardBorder, 1f)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        /// <summary>Shows the dialog and returns the trimmed text, or null if cancelled or empty.</summary>
        public static string Ask(IWin32Window owner, string title, string hint, string initial, bool allowEmpty = false)
        {
            using (var f = new PromptForm(title, hint, initial))
            {
                var r = owner != null ? f.ShowDialog(owner) : f.ShowDialog();
                return r == DialogResult.OK && (allowEmpty || f.Value.Length > 0) ? f.Value : null;
            }
        }

        /// <summary>Two lines of text (either can be empty). Null if cancelled.</summary>
        public static string[] Ask2(IWin32Window owner, string title, string hint, string initial, string hint2, string initial2)
        {
            using (var f = new PromptForm(title, hint, initial, hint2, initial2))
            {
                var r = owner != null ? f.ShowDialog(owner) : f.ShowDialog();
                return r == DialogResult.OK ? new[] { f.Value, f.Value2 } : null;
            }
        }
    }
}

namespace AC
{
    /// <summary>A small themed question with up to three big square buttons. Returns the picked button, or -1 (Esc / closed).</summary>
    class ChoiceForm : Form
    {
        int picked = -1;
        const int W = 420;

        ChoiceForm(string title, string text, string[] buttons, int primary)
        {
            Text = title;
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            int textH = 0;
            if (!string.IsNullOrEmpty(text))
                using (var g = CreateGraphics())
                    textH = (int)Math.Ceiling(g.MeasureString(text, Theme.F(12.5f), Theme.S(W - 48)).Height / Theme.Scale) + 4;
            int h = 22 + 26 + (textH > 0 ? 8 + textH : 0) + 18 + 40 + 22;
            ClientSize = new Size(Theme.S(W), Theme.S(h));

            var t = new TextLabel { TextFont = Theme.F(14.5f, true), Text = title, Align = StringAlignment.Near, Wrap = true };
            t.Bounds = new Rectangle(Theme.S(24), Theme.S(22), Theme.S(W - 48), Theme.S(26));
            t.BackColor = Theme.Bg; Controls.Add(t);
            if (textH > 0)
            {
                var b = new TextLabel { TextFont = Theme.F(12.5f), Text = text, Color = Theme.Muted, Align = StringAlignment.Near, Wrap = true };
                b.Bounds = new Rectangle(Theme.S(24), Theme.S(56), Theme.S(W - 48), Theme.S(textH));
                b.BackColor = Theme.Bg; Controls.Add(b);
            }
            // equal widths: the main choice first and biggest target, Cancel last
            float gap = 8, bw = (W - 48 - gap * (buttons.Length - 1)) / buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                int k = i;
                var pb = new PillButton { Text = buttons[i], Primary = i == primary, FontPx = 12.5f };
                pb.Bounds = new Rectangle(Theme.S(24 + i * (bw + gap)), Theme.S(h - 22 - 40), Theme.S(bw), Theme.S(40));
                pb.BackColor = Theme.Bg; Controls.Add(pb);
                pb.Pressed += (s, e) => { picked = k; DialogResult = DialogResult.OK; Close(); };
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { picked = -1; DialogResult = DialogResult.Cancel; Close(); e.Handled = true; }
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

        public static int Ask(IWin32Window owner, string title, string text, int primary, params string[] buttons)
        {
            using (var f = new ChoiceForm(title, text, buttons, primary))
            {
                if (owner != null) f.ShowDialog(owner); else { f.StartPosition = FormStartPosition.CenterScreen; f.ShowDialog(); }
                return f.picked;
            }
        }
    }
}
