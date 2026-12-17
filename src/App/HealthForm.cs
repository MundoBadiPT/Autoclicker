using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Macro health: how many of the macro's recent runs went clean, the steps that fail most (click one to go to it),
    /// and waits that can be shorter because the next step's picture is ready sooner (click one to shorten it).
    /// </summary>
    class HealthForm : Form
    {
        const int W = 620, H = 560;

        /// <summary>A step that failed in recent runs.</summary>
        public class FailRow { public int Step; public string Label = "", Tip = ""; public int Fails, Runs; }

        /// <summary>A Wait step that learned how soon the next step's picture is ready.</summary>
        public class WaitRow { public int Step; public string Label = ""; public int WaitMs, AvgMs, MaxMs, Times, Late, SuggestMs; }

        /// <summary>A step row was clicked: go to that step (step number - 1).</summary>
        public Action<int> GoToStep;
        /// <summary>A wait row was clicked: shorten that step (step number - 1) to this many ms.</summary>
        public Action<int, int> ShortenWait;
        /// <summary>Opens the step timing report of the last run.</summary>
        public Action ShowTiming;

        public HealthForm(string macroName, int runs, int clean, List<FailRow> fails, List<WaitRow> waits, bool hasTiming)
        {
            Text = "Macro health";
            Icon = Theme.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(Theme.S(W), Theme.S(H));
            var cc = CultureInfo.CurrentCulture;

            Put(new TextLabel { TextFont = Theme.F(14.5f, true), Text = "Health: " + macroName, Align = StringAlignment.Near }, 24, 18, W - 48, 26);
            string score;
            if (runs == 0) score = "No runs to look at yet. Play this macro a few times and come back: every run adds to it.";
            else
            {
                int pct = (int)Math.Round(100.0 * clean / runs);
                score = (runs == 1 ? "The last run " + (clean == 1 ? "went clean" : "had a problem")
                                   : "Last " + runs + " runs: " + clean + " went clean (" + pct + "%)")
                      + ". Clean means no step failed and it didn't end in an error.";
            }
            Put(new TextLabel { Text = score, TextFont = Theme.F(12f), Color = runs > 0 && clean < runs ? Theme.Text : Theme.Muted, Wrap = true, VAlign = StringAlignment.Near }, 24, 48, W - 48, 40);

            // steps that fail
            Put(new TextLabel { Text = "STEPS THAT FAIL  \u00b7  click one to go to it", TextFont = Theme.F(10.5f, true), Color = Theme.Muted, Align = StringAlignment.Near }, 24, 94, W - 48, 20);
            var ft = Put(new TableView { EmptyText = runs == 0 ? "Nothing yet." : "No step failed. Nice." }, 24, 116, W - 48, 186);
            ft.Columns.Add(new TableView.Column { Title = "#", Weight = 0.35f, Align = StringAlignment.Center, Text = o => ((FailRow)o).Step.ToString(cc), Key = o => -((FailRow)o).Step });
            ft.Columns.Add(new TableView.Column { Title = "Step", Weight = 1.7f, Text = o => ((FailRow)o).Label, Key = o => ((FailRow)o).Label });
            ft.Columns.Add(new TableView.Column { Title = "Failed", Weight = 0.55f, Align = StringAlignment.Far, Text = o => ((FailRow)o).Fails.ToString("N0", cc), Key = o => ((FailRow)o).Fails });
            ft.Columns.Add(new TableView.Column { Title = "In runs", Weight = 0.6f, Align = StringAlignment.Far, Text = o => ((FailRow)o).Runs + " of " + runs, Key = o => ((FailRow)o).Runs });
            ft.Columns.Add(new TableView.Column { Title = "What to try", Weight = 2.4f, Text = o => ((FailRow)o).Tip, Key = o => ((FailRow)o).Tip });
            ft.SetRows(fails.Cast<object>());
            ft.SortBy(3, true);
            ft.RowClicked = o => { var g = GoToStep; Close(); if (g != null) g(((FailRow)o).Step - 1); };

            // smarter waits
            Put(new TextLabel { Text = "SMARTER WAITS  \u00b7  the picture of the next step was ready sooner", TextFont = Theme.F(10.5f, true), Color = Theme.Muted, Align = StringAlignment.Near }, 24, 314, W - 48, 20);
            var wt = Put(new TableView { EmptyText = "Nothing learned yet. A Wait of 0.6 s or more, followed by a step that waits for (or checks) a picture, learns how soon that picture is ready." }, 24, 336, W - 48, 150);
            wt.Columns.Add(new TableView.Column { Title = "#", Weight = 0.35f, Align = StringAlignment.Center, Text = o => ((WaitRow)o).Step.ToString(cc), Key = o => -((WaitRow)o).Step });
            wt.Columns.Add(new TableView.Column { Title = "Waits", Weight = 0.6f, Align = StringAlignment.Far, Text = o => TimingForm.Ms(((WaitRow)o).WaitMs), Key = o => ((WaitRow)o).WaitMs });
            wt.Columns.Add(new TableView.Column { Title = "Ready after", Weight = 1.25f, Align = StringAlignment.Far, Text = o => ReadyText((WaitRow)o), Key = o => ((WaitRow)o).MaxMs });
            wt.Columns.Add(new TableView.Column { Title = "Times", Weight = 0.5f, Align = StringAlignment.Far, Text = o => ((WaitRow)o).Times.ToString("N0", cc), Key = o => ((WaitRow)o).Times });
            wt.Columns.Add(new TableView.Column { Title = "Suggestion", Weight = 2.2f, Text = o => SuggestText((WaitRow)o), Key = o => ((WaitRow)o).WaitMs - ((WaitRow)o).SuggestMs });
            wt.SetRows(waits.Cast<object>());
            wt.SortBy(4, true);
            wt.RowClicked = o =>
            {
                var w = (WaitRow)o;
                if (w.SuggestMs <= 0) return;
                var s = ShortenWait;
                Close();
                if (s != null) s(w.Step - 1, w.SuggestMs);
            };

            var timing = Put(new PillButton { Text = "Step timing", Icon = "chart", FontPx = 13f, Enabled = hasTiming }, 24, H - 52, 140, 36);
            var close = Put(new PillButton { Text = "Close", Primary = true, FontPx = 13f }, W - 24 - 96, H - 52, 96, 36);
            timing.Pressed += (s, e) => { var t = ShowTiming; Close(); if (t != null) t(); };
            close.Pressed += (s, e) => Close();
        }

        static string ReadyText(WaitRow w)
        {
            if (w.Times == w.Late) return "not in time";
            return TimingForm.Ms(w.AvgMs) + " (longest " + TimingForm.Ms(w.MaxMs) + ")";
        }

        static string SuggestText(WaitRow w)
        {
            if (w.SuggestMs > 0) return "Click to wait " + TimingForm.Ms(w.SuggestMs) + " instead";
            if (w.Late > 0) return "Keep it: the picture was late " + w.Late + (w.Late == 1 ? " time" : " times");
            if (w.Times < HealthMin) return "Learning (" + w.Times + " of " + HealthMin + " waits)";
            return "Keep it: it needs about all of it";
        }

        /// <summary>Waits measured before a suggestion is made.</summary>
        public const int HealthMin = 3;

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
