using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Sequence tab: a map of the points, the loop settings, and one row per point
    // (name, its click, how many times, the wait after it, on/off and a menu). Also Record clicks.
    partial class MainForm
    {
        PointMap pointMap;
        MapForm bigMap;
        PillButton btnRecPts;
        Stepper stepRounds, stepSeqGap;
        ToggleSwitch tglRounds;
        Segmented segOrder;
        bool recPoints, syncingRounds;

        void BuildSequencePage(Page pg)
        {
            var card = At(pg, new Card { Title = "SEQUENCE" }, 0, 0, 472, 408, Theme.Bg);
            btnShow = card.Add(new PillButton { Text = "Show all", Icon = "eye" }, 254, 6, 98, 24);
            btnShow.FontPx = 11f;
            tips.SetToolTip(btnShow, "Flash every point on screen, in order");
            btnClear = card.Add(new PillButton { Text = "Clear" }, 358, 6, 98, 24);
            btnClear.FontPx = 11f;
            tips.SetToolTip(btnClear, "Remove every point (click twice)");

            seqInfo = card.Add(new TextLabel { TextFont = Theme.F(12.5f), Color = Theme.Muted }, 16, 34, 156, 34);
            btnRecPts = card.Add(new PillButton { Text = "Record clicks", Icon = "record" }, 176, 34, 140, 34);
            tips.SetToolTip(btnRecPts, "Click in your game like normal. Each click becomes a point, and the time between clicks becomes its wait. Esc or your Start key stops.");
            btnAdd = card.Add(new PillButton { Text = "Add points", Icon = "plus", Primary = true }, 322, 34, 134, 34);
            tips.SetToolTip(btnAdd, "Click spots on screen one after another");

            // map of the points, and the loop settings beside it
            pointMap = card.Add(new PointMap(), 16, 76, 168, 98);
            tips.SetToolTip(pointMap, "Your screens and points, zoomed to where your points are. Click to open the big map.");
            pointMap.PointsClicked += FindPoints;
            pointMap.OpenBig += OpenBigMap;
            var lblRounds = card.Add(new TextLabel { Text = "Rounds", IsLink = true }, 194, 76, 70, 30);
            stepRounds = card.Add(new Stepper(), 266, 76, 138, 30);
            tglRounds = card.Add(new ToggleSwitch(), 412, 79, 44, 24);
            tips.SetToolTip(tglRounds, "On: stop after this many rounds. Off: repeat until you stop it.");
            lblRounds.Pressed += (s, e) => { if (!tglRounds.Locked) tglRounds.Checked = !tglRounds.Checked; };
            card.Add(new TextLabel { Text = "Pause (ms)" }, 194, 110, 70, 30);
            stepSeqGap = card.Add(new Stepper(), 266, 110, 190, 30);
            tips.SetToolTip(stepSeqGap, "An extra pause after each round, before it starts again");
            segOrder = card.Add(new Segmented("In order", "Shuffle"), 194, 144, 262, 30);
            segOrder.Tooltips = new[] { "Clicks the points top to bottom", "A new random order every round" };
            stepRounds.Decimals = 0;
            stepRounds.SetRange(1, 10000000);
            stepRounds.StepFn = v => v < 10 ? 1 : v < 100 ? 10 : v < 1000 ? 100 : 1000;
            stepSeqGap.Decimals = 0;
            stepSeqGap.SetRange(0, 3600000);
            stepSeqGap.StepFn = v => v < 100 ? 10 : v < 1000 ? 100 : v < 10000 ? 500 : 5000;

            // the rounds here and "Stop after (rounds)" in the Click tab are the same setting
            tglRounds.Changed += (s, e) => { if (!syncingRounds) tglLimit.Checked = tglRounds.Checked; UpdateLocks(); };
            stepRounds.ValueChanged += (s, e) => { if (!syncingRounds) stepLimit.Value = stepRounds.Value; };
            tglLimit.Changed += (s, e) => SyncRounds();
            stepLimit.ValueChanged += (s, e) => SyncRounds();
            stepSeqGap.ValueChanged += (s, e) =>
            {
                if (applying) return;
                cfg.SeqGapMs = (int)stepSeqGap.Value;
                cfg.Save();
            };
            segOrder.Changed += (s, e) =>
            {
                if (applying) return;
                cfg.SeqShuffle = segOrder.SelectedIndex == 1;
                pointMap.Shuffle = cfg.SeqShuffle;
                pointMap.Invalidate();
                cfg.Save();
                UpdatePositionUi();
            };

            // column captions (they line up with the row columns, which are placed from the right)
            float rw = 440 - 14;   // a row's width when the list shows its scroll bar
            Func<string, float, float, StringAlignment, TextLabel> cap = (t, x, w, a) =>
                card.Add(new TextLabel { Text = t, TextFont = Theme.F(10.5f, true), Color = Theme.Faint, Align = a }, 16 + x, 180, w, 16);
            cap("#", 8, 24, StringAlignment.Center);
            cap("NAME", 44, 80, StringAlignment.Near);
            cap("CLICK", rw - 296 + 4, 96, StringAlignment.Near);
            cap("TIMES", rw - 192, 42, StringAlignment.Center);
            cap("WAIT (MS)", rw - 148, 82, StringAlignment.Center);
            cap("ON", rw - 64, 36, StringAlignment.Center);

            pointList = card.Add(new ScrollList
            {
                RowH = Theme.S(52),
                Gap = Theme.S(4),
                EmptyText = "No points yet.\nAdd points, Record clicks, or press F8 over a spot.",
                Reorderable = true
            }, 16, 198, 440, 200);
            pointList.Reordered += MovePoints;

            btnAdd.Pressed += (s, e) => AddPoints();
            btnShow.Pressed += (s, e) => StartShowAll();
            btnClear.Pressed += (s, e) => ClearPoints();
            btnRecPts.Pressed += (s, e) =>
            {
                bool was = recording;
                ToggleRecord(true);
                if (!was && recording) Flash("Recording clicks. Click in your game, then press Esc or " + Settings.KeyName(cfg.HkStart) + ".");
            };
        }

        /// <summary>Copies the Click tab's "Stop after" into the Rounds row.</summary>
        void SyncRounds()
        {
            if (tglRounds == null) return;
            syncingRounds = true;
            try
            {
                tglRounds.Checked = tglLimit.Checked;
                stepRounds.Value = stepLimit.Value;
            }
            finally { syncingRounds = false; }
        }

        /// <summary>The Sequence tab's own settings, from the loaded session.</summary>
        void ApplySequenceSettings()
        {
            if (stepSeqGap == null) return;
            bool was = applying;
            applying = true;
            stepSeqGap.Value = cfg.SeqGapMs;
            segOrder.SelectedIndex = cfg.SeqShuffle ? 1 : 0;
            applying = was;
            pointMap.Shuffle = cfg.SeqShuffle;
            SyncRounds();
        }

        void RebuildPoints()
        {
            int n = cfg.Points.Count;
            var rows = new List<Control>();
            for (int i = 0; i < n; i++)
            {
                var row = new PointRow(i, cfg.Points[i]);
                row.Act += OnPointAction;
                row.Locked = ClickEngine.IsRunning || recording;
                int k = i;
                row.MouseEnter += (s, e) => SetMapHighlight(k);
                row.MouseLeave += (s, e) => { if (pointMap.Highlight == k && !ClickEngine.IsRunning) SetMapHighlight(-1); };
                rows.Add(row);
            }
            pointList.SetRows(rows);
            lastActive = -1;
            UpdatePointsInfo();
            UpdatePositionUi();
            UpdateLocks();
        }

        void UpdatePointsInfo()
        {
            int n = cfg.Points.Count, off = cfg.Points.Count(p => p.Off);
            seqInfo.Text = n == 0 ? "No points yet" : n + (n == 1 ? " point" : " points") + (off > 0 ? "  ·  " + off + " off" : "");
            seqInfo.Invalidate();
            pointMap.Shuffle = cfg.SeqShuffle;
            pointMap.SetPoints(cfg.Points);
            if (bigMap != null) { bigMap.Map.Shuffle = cfg.SeqShuffle; bigMap.Map.SetPoints(cfg.Points); }
        }

        void SetMapHighlight(int i)
        {
            pointMap.Highlight = i;
            if (bigMap != null) bigMap.Map.Highlight = i;
        }

        /// <summary>A point (or several on one spot) was clicked on a map: pick its rows and show it on screen.</summary>
        void FindPoints(int[] idx)
        {
            idx = idx.Where(i => i >= 0 && i < cfg.Points.Count).ToArray();
            if (idx.Length == 0) return;
            pointList.ScrollTo(idx[0]);
            pointList.SetSelection(idx);
            var p = cfg.Points[idx[0]];
            Marker.Ping(new Point(p.X, p.Y), idx.Length == 1 ? (idx[0] + 1).ToString() : string.Join(", ", idx.Select(i => (i + 1).ToString())));
        }

        /// <summary>Opens the big map (or brings it back), on the points or on the area that was clicked.</summary>
        void OpenBigMap(RectangleF area)
        {
            if (bigMap != null && !bigMap.IsDisposed) { bigMap.Start(area); bigMap.Activate(); return; }
            bigMap = new MapForm(cfg.Points, cfg.SeqShuffle, pointMap.Highlight);
            bigMap.Map.PointsClicked += FindPoints;
            bigMap.FormClosed += (s, e) => { var f = bigMap; bigMap = null; if (f != null) f.Dispose(); };
            bigMap.Start(area);
            bigMap.Show(this);
        }

        /// <summary>The points a row action works on: every picked row if this row is one of them, else just this one.</summary>
        List<int> PointTargets(int i)
        {
            return pointList.SelectedCount > 1 && pointList.Selected.Contains(i) ? pointList.Selected.OrderBy(x => x).ToList() : new List<int> { i };
        }

        void EditPoints(List<int> which, Action<ClickPoint> change, string done)
        {
            if (ClickEngine.IsRunning) return;
            foreach (int k in which) if (k >= 0 && k < cfg.Points.Count) change(cfg.Points[k]);
            var keep = which.Count > 1 ? which : null;
            RebuildPoints();
            if (keep != null) pointList.SetSelection(keep);
            CollectSettings();
            cfg.Save();
            if (done != null) Flash(done);
        }

        void OnPointAction(PointRow row, string what)
        {
            int i = row.Index;
            var pts = cfg.Points;
            if (i < 0 || i >= pts.Count) return;
            switch (what)
            {
                case "ping":
                    Marker.Ping(new Point(row.P.X, row.P.Y), (i + 1).ToString());
                    return;
                case "changed":
                    cfg.Save();
                    return;
                case "toggle":
                {
                    bool off = row.P.Off;   // the row already flipped it
                    var which = PointTargets(i);
                    if (which.Count > 1) { EditPoints(which, p => p.Off = off, (off ? "Turned off " : "Turned on ") + which.Count + " points"); return; }
                    UpdatePointsInfo();
                    UpdatePositionUi();
                    cfg.Save();
                    return;
                }
                case "rename": RenamePoint(i); return;
                case "style": ShowPointClickMenu(row); return;
                case "times": ShowPointTimesMenu(row); return;
                case "menu": ShowPointMenu(row); return;
            }
        }

        void RenamePoint(int i)
        {
            if (ClickEngine.IsRunning || i < 0 || i >= cfg.Points.Count) return;
            string name = PromptForm.Ask(this, "Name this point", "A short name, like Sell button or Open bag. Empty = Point " + (i + 1), cfg.Points[i].Name, true);
            if (name == null) return;
            name = name.Trim();
            if (name.Length > 24) name = name.Substring(0, 24);
            EditPoints(new List<int> { i }, p => p.Name = name, null);
        }

        static string Mark(bool on) { return (on ? "✓  " : "      "); }

        void ShowPointClickMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            var which = PointTargets(row.Index);
            var p = row.P;
            string many = which.Count > 1 ? "  (" + which.Count + " points)" : "";
            var m = DarkMenu();
            AddItem(m, Mark(p.Button == 0) + "Left button" + many, () => EditPoints(which, q => q.Button = 0, null));
            AddItem(m, Mark(p.Button == 1) + "Right button" + many, () => EditPoints(which, q => q.Button = 1, null));
            AddItem(m, Mark(p.Button == 2) + "Middle button" + many, () => EditPoints(which, q => q.Button = 2, null));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, Mark(p.Style == 0) + "Single click", () => EditPoints(which, q => q.Style = 0, null));
            AddItem(m, Mark(p.Style == 1) + "Double click", () => EditPoints(which, q => q.Style = 1, null));
            AddItem(m, Mark(p.Style == 2) + "Hold the button" + (p.Style == 2 ? "  (" + Num(p.HoldMs / 1000.0, "0.##") + " s)" : "") + "...", () => AskHold(which, p.HoldMs));
            m.Show(row, new Point((int)(row.Width - Theme.SF(296)), row.Height));
        }

        void AskHold(List<int> which, int ms)
        {
            string t = PromptForm.Ask(this, "Hold the button", "How many seconds, like 0.5 or 2", Num(ms / 1000.0, "0.##"));
            if (t == null) return;
            double sec;
            if (!double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec) || sec <= 0)
            { Flash("That isn't a number of seconds"); return; }
            int hold = (int)Math.Round(Math.Max(0.01, Math.Min(600, sec)) * 1000);
            EditPoints(which, q => { q.Style = 2; q.HoldMs = hold; }, null);
        }

        void ShowPointTimesMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            var which = PointTargets(row.Index);
            var m = DarkMenu();
            foreach (int n in new[] { 1, 2, 3, 5, 10 })
            {
                int nn = n;
                AddItem(m, Mark(row.P.Times == n) + n + (n == 1 ? " click" : " clicks") + " here", () => EditPoints(which, q => q.Times = nn, null));
            }
            AddItem(m, Mark(new[] { 1, 2, 3, 5, 10 }.All(n => n != row.P.Times)) + "Other...", () =>
            {
                string t = PromptForm.Ask(this, "Clicks on this point", "How many times it clicks here each round (1 to 100)", row.P.Times.ToString());
                int n;
                if (t == null) return;
                if (!int.TryParse(t.Trim(), out n) || n < 1) { Flash("Type a whole number from 1 to 100"); return; }
                EditPoints(which, q => q.Times = Math.Min(100, n), null);
            });
            m.Show(row, new Point((int)(row.Width - Theme.SF(192)), row.Height));
        }

        void ShowPointMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            int i = row.Index;
            var which = PointTargets(i);
            var m = DarkMenu();
            if (which.Count > 1)
            {
                AddItem(m, "Turn on " + which.Count + " points", () => EditPoints(which, q => q.Off = false, "Turned on " + which.Count + " points"));
                AddItem(m, "Turn off " + which.Count + " points", () => EditPoints(which, q => q.Off = true, "Turned off " + which.Count + " points"));
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Delete " + which.Count + " points", () => DeletePoints(which));
            }
            else
            {
                AddItem(m, "Show on screen", () => Marker.Ping(new Point(row.P.X, row.P.Y), (i + 1).ToString()));
                AddItem(m, "Rename...", () => RenamePoint(i));
                AddItem(m, "Move to a new spot...", () => MovePointSpot(i));
                AddItem(m, "Duplicate", () =>
                {
                    cfg.Points.Insert(i + 1, cfg.Points[i].Clone());
                    RebuildPoints();
                    pointList.ScrollTo(i + 1);
                    CollectSettings(); cfg.Save();
                    Flash("Copied point " + (i + 1));
                });
                AddItem(m, "Add a point after this...", () => InsertPointAfter(i));
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Move up", () => MovePoints(i, i - 1), i > 0);
                AddItem(m, "Move down", () => MovePoints(i, i + 1), i < cfg.Points.Count - 1);
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Delete", () => DeletePoints(new List<int> { i }));
            }
            m.Show(row, new Point(row.Width - Theme.S(28), row.Height));
        }

        void MovePointSpot(int i)
        {
            if (ClickEngine.IsRunning || i < 0 || i >= cfg.Points.Count) return;
            Point? p = WithWindowHidden(() => PickOverlay.Pick("Click the new spot for point " + (i + 1) + ".     Esc to cancel", PointsOnScreen(), i));
            if (!p.HasValue) return;
            cfg.Points[i].X = p.Value.X;
            cfg.Points[i].Y = p.Value.Y;
            RebuildPoints();
            Marker.Ping(p.Value, (i + 1).ToString());
            Flash("Moved point " + (i + 1));
            CollectSettings(); cfg.Save();
        }

        void InsertPointAfter(int i)
        {
            if (ClickEngine.IsRunning) return;
            Point? p = WithWindowHidden(() => PickOverlay.Pick("Click the spot for the new point " + (i + 2) + ".     Esc to cancel", PointsOnScreen(), -1));
            if (!p.HasValue) return;
            cfg.Points.Insert(i + 1, new ClickPoint { X = p.Value.X, Y = p.Value.Y });
            RebuildPoints();
            pointList.ScrollTo(i + 1);
            Marker.Ping(p.Value, (i + 2).ToString());
            Flash("Added point " + (i + 2));
            CollectSettings(); cfg.Save();
        }

        /// <summary>The run's points: off ones left out, and a point clicked 3 times listed 3 times (its wait after the last).</summary>
        PointData[] SequenceJob()
        {
            var list = new List<PointData>();
            for (int i = 0; i < cfg.Points.Count; i++)
            {
                var p = cfg.Points[i];
                if (p.Off) continue;
                int t = Math.Max(1, p.Times);
                for (int k = 0; k < t; k++)
                    list.Add(new PointData { X = p.X, Y = p.Y, Button = p.Button, ExtraMs = k == t - 1 ? p.ExtraMs : 0, Index = i, Style = p.Style, HoldMs = p.HoldMs });
            }
            return list.ToArray();
        }

        // ----- Record clicks

        void FinishPointRecording()
        {
            btnRecPts.Text = "Record clicks";
            btnRecPts.Icon = "record";
            btnRecPts.Danger = false;
            btnRecPts.Invalidate();
            var evs = rec ?? new List<MacroRecorder.Ev>();
            rec = null;
            var pts = PointsFromClicks(evs, IntervalMs());
            int room = 500 - cfg.Points.Count;
            if (pts.Count > room) pts = pts.Take(Math.Max(0, room)).ToList();
            cfg.Points.AddRange(pts);
            if (pts.Count > 0) segMode.SelectedIndex = 2;
            RebuildPoints();
            if (pts.Count > 0) pointList.ScrollToEnd();
            CollectSettings();
            cfg.Save();
            Flash(pts.Count == 0 ? "No clicks recorded. Click in your game window, then press Esc or " + Settings.KeyName(cfg.HkStart) + "."
                                 : "Recorded " + pts.Count + (pts.Count == 1 ? " point" : " points") + ". The time between your clicks became waits.");
            Log.Info("Recorded " + pts.Count + " sequence points");
            if (!Visible) ShowFromTray();
        }

        static int Round10(double v) { return (int)(Math.Round(v / 10.0) * 10); }

        /// <summary>
        /// Recorded mouse buttons to points: a press and release is a click at the press, two quick clicks
        /// on one spot are a double click, a long press is a hold. The gap to the next click, minus the
        /// normal click speed, becomes the point's wait.
        /// </summary>
        public static List<ClickPoint> PointsFromClicks(List<MacroRecorder.Ev> evs, double intervalMs)
        {
            var clicks = new List<int[]>();   // x, y, button, down time, up time
            var open = new Dictionary<int, MacroRecorder.Ev>();
            foreach (var e in evs)
            {
                if (!e.Mouse || e.Wheel != 0 || e.Vk > 2) continue;
                if (e.Down) { open[e.Vk] = e; continue; }
                MacroRecorder.Ev d;
                if (!open.TryGetValue(e.Vk, out d)) continue;
                open.Remove(e.Vk);
                clicks.Add(new[] { d.X, d.Y, e.Vk, d.T, e.T });
            }
            clicks.Sort((a, b) => a[3].CompareTo(b[3]));
            var pts = new List<ClickPoint>();
            int lastUp = 0;
            foreach (var c in clicks)
            {
                var last = pts.Count > 0 ? pts[pts.Count - 1] : null;
                if (last != null && last.Style == 0 && last.Button == c[2] && c[3] - lastUp <= 350
                    && Math.Abs(last.X - c[0]) <= 6 && Math.Abs(last.Y - c[1]) <= 6)
                {
                    last.Style = 1;   // a second quick click on the same spot
                    lastUp = c[4];
                    continue;
                }
                if (last != null) last.ExtraMs = Math.Max(0, Round10(c[3] - lastUp - intervalMs));
                var p = new ClickPoint { X = c[0], Y = c[1], Button = c[2] };
                int dur = c[4] - c[3];
                if (dur >= 300) { p.Style = 2; p.HoldMs = Round10(dur); }
                pts.Add(p);
                lastUp = c[4];
            }
            return pts;
        }
    }
}
