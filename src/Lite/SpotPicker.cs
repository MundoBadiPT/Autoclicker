using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC.Lite
{
    /// <summary>Dims every screen: click once to say where. Esc or the right button cancels.</summary>
    sealed class SpotPicker : Form
    {
        public Point Spot;

        public SpotPicker()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            Opacity = 0.45;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Text = "Pick a spot";
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Bounds = SystemInformation.VirtualScreen; Activate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Spot = MousePosition; DialogResult = DialogResult.OK; }
            else DialogResult = DialogResult.Cancel;
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; }

        protected override void OnPaint(PaintEventArgs e)
        {
            foreach (var s in Screen.AllScreens)
            {
                var r = RectangleToClient(s.Bounds);
                r.Height = r.Height / 3;
                using (var f = Look.Font(30, true)) TextRenderer.DrawText(e.Graphics, "Click where it should click", f, r, Color.White, Look.Middle);
                r.Y += Look.S(40);
                using (var f = Look.Font(17)) TextRenderer.DrawText(e.Graphics, "Esc cancels", f, r, Color.White, Look.Middle);
            }
        }
    }
}
