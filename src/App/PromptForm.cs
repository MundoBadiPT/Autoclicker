using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    /// <summary>A small themed dialog asking for one line of text.</summary>
    class PromptForm : Form
    {
        readonly InputBox input;
        readonly PillButton ok, cancel;
        public string Value { get { return input.Box.Text.Trim(); } }
        const int W = 360, H = 170;

        public PromptForm(string title, string hint, string initial)
        {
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

            cancel = new PillButton { Text = "Cancel", FontPx = 13f };
            cancel.Bounds = new Rectangle(Theme.S(W - 24 - 200), Theme.S(H - 52), Theme.S(96), Theme.S(36));
            cancel.BackColor = Theme.Bg; Controls.Add(cancel);
            ok = new PillButton { Text = "OK", Primary = true, FontPx = 13f };
            ok.Bounds = new Rectangle(Theme.S(W - 24 - 96), Theme.S(H - 52), Theme.S(96), Theme.S(36));
            ok.BackColor = Theme.Bg; Controls.Add(ok);

            ok.Pressed += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Pressed += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            input.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; DialogResult = DialogResult.OK; Close(); }
                else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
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
    }
}
