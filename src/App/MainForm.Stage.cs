using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Editing the sequence right on the screen (see SeqStage): opens it, and gives it the menu, undo and the preview's timing.
    partial class MainForm
    {
        SeqStage stage;
        /// <summary>The window that asks questions: the one you see.</summary>
        Form Asker { get { return stage != null && !stage.IsDisposed ? stage : (Form)this; } }

        void OpenStage()
        {
            if (stage != null || ClickEngine.IsRunning || recording || picking) return;
            RebaseSpots(false);
            showTimer.Stop();
            bool big = bigMap != null && !bigMap.IsDisposed && bigMap.Visible, top = TopMost;
            picking = true;
            SpotPins.Hide();
            Hide();
            if (big) bigMap.Hide();
            Application.DoEvents();
            System.Threading.Thread.Sleep(big ? 300 : 220);
            string before = Settings.PointsText(cfg.Points);
            var st = stage = new SeqStage(cfg.Points)
            {
                TakePictures = cfg.PointPictures,
                OnBeat = OnBeat,
                Plan = StagePlan,
                Changed = () => { CollectSettings(); cfg.Save(); },
                Undo = back => { if (back) UndoSeq(); else RedoSeq(); }
            };
            st.MenuOf = StageMenu;
            st.FormClosed += (s, e) =>
            {
                stage = null;
                picking = false;
                if (exiting) { DropGuard.Later(this, st.Dispose); return; }
                if (cfg.Points.Count > 0 && !ClickEngine.IsRunning && Settings.PointsText(cfg.Points) != before) segMode.SelectedIndex = 2;
                RebuildPoints();
                CollectSettings(); cfg.Save();
                Show(); TopMost = top;
                if (big && bigMap != null && !bigMap.IsDisposed) { bigMap.Show(); bigMap.Activate(); } else Activate();
                DropGuard.Later(this, st.Dispose);
            };
            st.Show();
        }

        /// <summary>What the preview shows: every hit of a round (the row, when, how long), and how long the round is.</summary>
        KeyValuePair<List<double[]>, double> StagePlan()
        {
            var l = new List<double[]>();
            double speed = Math.Max(0.05, cfg.SeqSpeed), end;
            if (OnBeat)
            {
                l = Beats.Hits(cfg.Points, cfg.SeqMore).Select(h => new[] { h[0], h[1] / speed, h[2] / speed }).ToList();
                end = Beats.SongMs(cfg.SeqMore, speed) + cfg.SeqGapMs / speed;
            }
            else
            {
                bool more;
                var segs = SeqTools.Timeline(cfg.Points, IntervalMs(), cfg.SeqGapMs, speed, 1500, out more);
                foreach (var s in segs)
                {
                    if (s.Row < 0 || s.Act <= 0 || cfg.Points[s.Row].IsGroup) continue;
                    var p = cfg.Points[s.Row];
                    int n = p.Kind == 6 ? 1 : Math.Max(1, p.Times);
                    double held = p.Kind == 2 || p.Style == 2 ? p.HoldMs / speed : 0;
                    for (int k = 0; k < n && l.Count < 5000; k++) l.Add(new[] { s.Row, s.At + k * s.Act / n, held });
                }
                end = segs.Count == 0 ? 0 : segs[segs.Count - 1].End;
            }
            return new KeyValuePair<List<double[]>, double>(l, end);
        }

        /// <summary>An edit from the menu, then the screen shows it.</summary>
        void StageEdit(List<int> rows, Action<ClickPoint> change)
        {
            foreach (int i in rows) if (i < cfg.Points.Count) change(cfg.Points[i]);
            CollectSettings(); cfg.Save();
            if (stage != null) stage.Renew();
        }

        ContextMenuStrip StageMenu(List<int> rows)
        {
            var m = DarkMenu();
            if (stage == null || rows.Count == 0) return m;
            var first = cfg.Points[rows[0]];
            bool one = rows.Count == 1;
            Action<string, bool, Action<ClickPoint>> act = (t, on, change) => AddItem(m, Mark(on) + t, () => StageEdit(rows, change));
            AddItem(m, one ? "Options..." : "Options for " + rows.Count + " points...", () => { OptionsFor(rows, stage); if (stage != null) stage.Renew(); }, true, true);
            AddItem(m, "Wait after " + (one ? "it" : "them") + "...", () => { AskWaitMany(rows); if (stage != null) stage.Renew(); }, !OnBeat);
            AddItem(m, "Times...", () => { AskTimesMany(rows); if (stage != null) stage.Renew(); }, !OnBeat);
            if (one) AddItem(m, "Name...", () =>
            {
                string t = PromptForm.Ask(Asker, "Name of the point", "Like Shop, Sell or Boss", first.Name ?? "");
                if (t != null) StageEdit(rows, p => p.Name = t.Trim());
            });
            m.Items.Add(new ToolStripSeparator());
            act("Left click", first.Kind == 0 && first.Button == 0 && first.Style == 0, p => { p.Kind = 0; p.Button = 0; p.Style = 0; });
            act("Right click", first.Kind == 0 && first.Button == 1, p => { p.Kind = 0; p.Button = 1; p.Style = 0; });
            act("Double click", first.Kind == 0 && first.Style == 1, p => { p.Kind = 0; p.Style = 1; });
            act("Hold the button", first.Kind == 0 && first.Style == 2, p => { p.Kind = 0; p.Style = 2; });
            act("Drag (then move its end)", first.Kind == 2, p => { if (p.Kind != 2) { p.Kind = 2; p.X2 = p.X + Theme.S(140); p.Y2 = p.Y; if (p.HoldMs < 80) p.HoldMs = 400; } });
            m.Items.Add(new ToolStripSeparator());
            bool off = !rows.All(i => cfg.Points[i].Off);
            AddItem(m, off ? "Turn off" : "Turn on", () => StageEdit(rows, p => p.Off = off));
            if (one) AddItem(m, "Make it the first one", () => { MovePoints(rows[0], 0, null); if (stage != null) stage.Renew(); }, rows[0] > 0 && !first.Grouped);
            AddItem(m, one ? "Delete" : "Delete " + rows.Count + " points", () => { DeletePoints(rows); if (stage != null) stage.Renew(); });
            return m;
        }
    }
}
