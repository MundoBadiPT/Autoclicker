using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>After a macro run: how long each step took (average, longest, all together), slowest first.</summary>
    class TimingForm : Form
    {
        const int W = 560, H = 440;
        readonly ClickEngine.StepTiming[] rows;
        readonly string title;

        public TimingForm(ClickEngine.StepTiming[] timing, string macroName, long rounds, Func<int, string> slotName)
        {
            rows = timing;
            title = macroName;
            Text = "Step timing";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));

            double all = timing.Sum(t => t.TotalMs);
            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Step timing: " + macroName, Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            Put(new TextLabel
            {
                Text = "Last run: " + rounds + (rounds == 1 ? " full round" : " full rounds") + ", " + Ms(all) + " in the steps (pauses and the step gap aren't counted). Click a column to sort.",
                TextFont = Theme.F(11.5f), Color = Theme.Muted, Wrap = true, VAlign = StringAlignment.Near
            }, 24, 48, W - 48, 36);

            var table = Put(new TableView { EmptyText = "No steps ran." }, 24, 92, W - 48, H - 92 - 64);
            var cc = CultureInfo.CurrentCulture;
            table.Columns.Add(new TableView.Column { Title = "#", Weight = 0.35f, Align = StringAlignment.Center, Text = o => (((ClickEngine.StepTiming)o).Index + 1).ToString(cc), Key = o => -((ClickEngine.StepTiming)o).Index });
            table.Columns.Add(new TableView.Column { Title = "Step", Weight = 2.6f, Text = o => Label((ClickEngine.StepTiming)o, slotName), Key = o => Label((ClickEngine.StepTiming)o, slotName) });
            table.Columns.Add(new TableView.Column { Title = "Runs", Weight = 0.6f, Align = StringAlignment.Far, Text = o => ((ClickEngine.StepTiming)o).Runs.ToString("N0", cc), Key = o => ((ClickEngine.StepTiming)o).Runs });
            table.Columns.Add(new TableView.Column { Title = "Average", Weight = 0.8f, Align = StringAlignment.Far, Text = o => Ms(((ClickEngine.StepTiming)o).AvgMs), Key = o => ((ClickEngine.StepTiming)o).AvgMs });
            table.Columns.Add(new TableView.Column { Title = "Longest", Weight = 0.8f, Align = StringAlignment.Far, Text = o => Ms(((ClickEngine.StepTiming)o).MaxMs), Key = o => ((ClickEngine.StepTiming)o).MaxMs });
            table.Columns.Add(new TableView.Column { Title = "Share", Weight = 0.75f, Align = StringAlignment.Far, Text = o => all > 0 ? (((ClickEngine.StepTiming)o).TotalMs / all).ToString("P0", cc) : "", Key = o => ((ClickEngine.StepTiming)o).TotalMs });
            table.SetRows(timing.Cast<object>());
            table.SortBy(5, true);

            var copy = Put(new PillButton { Text = "Copy", Icon = "list", FontPx = 13f }, 24, H - 52, 96, 36);
            var close = Put(new PillButton { Text = "Close", Primary = true, FontPx = 13f }, W - 24 - 96, H - 52, 96, 36);
            copy.Pressed += (s, e) => { try { Clipboard.SetText(AsText(slotName)); copy.Text = "Copied"; copy.Invalidate(); } catch { } };
            close.Pressed += (s, e) => Close();
        }

        static string Label(ClickEngine.StepTiming t, Func<int, string> slotName)
        {
            string d = StepText.Describe(t.Step, slotName);
            return string.IsNullOrEmpty(t.Step.Note) ? d : t.Step.Note + ": " + d;
        }

        /// <summary>"35 ms", "1.24 s", "2m 05s".</summary>
        public static string Ms(double ms)
        {
            var cc = CultureInfo.CurrentCulture;
            if (ms < 1000) return Math.Round(ms).ToString("N0", cc) + " ms";
            if (ms < 60000) return (ms / 1000).ToString("0.##", cc) + " s";
            var t = TimeSpan.FromMilliseconds(ms);
            return (int)t.TotalMinutes + "m " + t.Seconds.ToString("00", cc) + "s";
        }

        string AsText(Func<int, string> slotName)
        {
            var sb = new System.Text.StringBuilder("Step timing: " + title + "\r\n");
            foreach (var t in rows.OrderByDescending(x => x.TotalMs))
                sb.Append("Step " + (t.Index + 1) + "  " + Label(t, slotName) + "  runs " + t.Runs + ", average " + Ms(t.AvgMs) + ", longest " + Ms(t.MaxMs) + ", total " + Ms(t.TotalMs) + "\r\n");
            return sb.ToString();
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
            if (e.KeyCode == Keys.Escape) { Close(); return; }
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
