using System.Drawing;
using System;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Window step (pick an open window by name, its time limit) and the per-step timing report.
    partial class MainForm
    {
        /// <summary>Lists the open windows; picking one puts its name in the step.</summary>
        void ShowWindowMenu(StepRow row)
        {
            if (ClickEngine.IsRunning || recording) return;
            int i = row.Index;
            var m = new ContextMenuStrip { Renderer = new Tray.DarkRenderer(), ShowImageMargin = false, Font = Theme.F(12.5f) };
            var wins = WinFind.List().GroupBy(w => w.Title).Select(gr => gr.First()).Take(25).ToList();
            if (wins.Count == 0) m.Items.Add(new ToolStripMenuItem("No other windows are open") { Enabled = false });
            foreach (var w in wins)
            {
                string title = w.Title.Length > 60 ? w.Title.Substring(0, 57) + "..." : w.Title;
                var it = new ToolStripMenuItem(title + (w.App.Length > 0 ? "   (" + w.App + ")" : "")) { Padding = new Padding(Theme.S(4), Theme.S(2), Theme.S(4), Theme.S(2)) };
                var ww = w;
                it.Click += (s, e) => BeginInvoke(new Action(() => SetWindowName(i, ww.Title.Length <= 60 ? ww.Title : ww.App)));
                m.Items.Add(it);
                if (w.App.Length > 0 && !string.Equals(w.App, "explorer", StringComparison.OrdinalIgnoreCase))
                {
                    var by = new ToolStripMenuItem("Any window of " + w.App) { Padding = it.Padding, ForeColor = Theme.Muted };
                    by.Click += (s, e) => BeginInvoke(new Action(() => SetWindowName(i, ww.App)));
                    it.DropDownItems.Add(by);
                }
            }
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            m.Show(row, new Point(Theme.S(214), row.Height - Theme.S(4)));
        }

        void SetWindowName(int i, string name)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning) return;
            cfg.Steps[i].Text = name;
            RebuildSteps();
            stepList.ScrollTo(i);
            cfg.Save();
            StepsCommitted();
            Flash("Step " + (i + 1) + " looks for \"" + name + "\"");
        }

        void EditWindowLimit(int i)
        {
            if (i < 0 || i >= cfg.Steps.Count || ClickEngine.IsRunning || recording) return;
            var st = cfg.Steps[i];
            string t = PromptForm.Ask(this, "Give up after", "Seconds to wait for the window, then go on with the next step. Empty = wait forever.",
                st.Ms > 0 ? (st.Ms / 1000.0).ToString("0.#", CultureInfo.CurrentCulture) : "", true);
            if (t == null) return;
            double sec = 0;
            if (t.Trim().Length > 0 && !double.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out sec)
                && !double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec)) { Flash("Type a number of seconds"); return; }
            if (i >= cfg.Steps.Count) return;
            cfg.Steps[i].Ms = (int)Math.Round(Math.Max(0, Math.Min(86400, sec)) * 1000);
            cfg.Save();
            StepsCommitted();
            Flash(cfg.Steps[i].Ms > 0 ? "Step " + (i + 1) + " gives up after " + sec.ToString("0.#", CultureInfo.CurrentCulture) + " s" : "Step " + (i + 1) + " waits until the window opens");
        }
    
        int timingSlot = -1;
        string timingName = "";
        long timingRounds;

        /// <summary>The timing report of the last macro run.</summary>
        void ShowTiming()
        {
            var t = ClickEngine.LastTiming;
            if (t == null || timingSlot < 0) { Flash("Run the macro once, then see how long each step took"); return; }
            if (ClickEngine.IsRunning) { Flash("The report is ready when the run ends"); return; }
            using (var f = new TimingForm(t, timingName, timingRounds, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]))
                f.ShowDialog(this);
        }
    }
}
