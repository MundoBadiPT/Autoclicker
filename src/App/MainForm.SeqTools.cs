using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Sequence tab's tools: points that type or play another sequence, shapes, tidying up, and the timeline.
    partial class MainForm
    {
        const int MaxPoints = 500;

        // ----- points without a spot

        void AskText(List<int> which, ClickPoint p)
        {
            string t = PromptForm.Ask(this, "Type a text", "What it types", p != null && p.Kind == 5 ? p.Text : "");
            if (string.IsNullOrEmpty(t)) return;
            if (t.Length > 500) t = t.Substring(0, 500);
            EditPoints(which, q => { q.Kind = 5; q.Text = t; q.Style = 0; }, null);
        }

        /// <summary>The sequences a point here can play: not this one, and none that plays this one.</summary>
        List<string> PlayableSeqs() { return AllSeqNames().Where(n => !SeqModel.Loops(cfg.SeqName, n)).ToList(); }

        void AddPlayItems(ContextMenuStrip m, Func<string, bool> mark, Action<string> pick)
        {
            var names = PlayableSeqs();
            foreach (var n in names)
            {
                string name = n;
                var q = FindSeq(n);
                AddItem(m, (mark == null ? "" : Mark(mark(n))) + n + "   (" + SeqModel.PointCount(q.Points) + (SeqModel.PointCount(q.Points) == 1 ? " point)" : " points)"), () => pick(name));
            }
            if (names.Count == 0) AddItem(m, "Make another sequence first (the picker at the top)", () => { }, false);
        }

        void ShowPlayMenu(PointRow row, List<int> which)
        {
            var m = DarkMenu();
            AddPlayItems(m, n => row.P.Kind == 6 && row.P.Text == n,
                n => EditPoints(which, q => { q.Kind = 6; q.Text = n; q.Style = 0; }, "Plays one round of \"" + n + "\""));
            m.Show(row, new Point((int)(row.Width - Theme.SF(296)), row.Height));
        }

        /// <summary>Adds a point that has no spot (after the picked one, or at the end).</summary>
        void AddSpotless(ClickPoint p, string done)
        {
            if (cfg.Points.Count >= MaxPoints) { Flash("That's the limit (" + MaxPoints + " rows)"); return; }
            int at = cfg.Points.Count;
            var pick = PickedRows();
            if (pick.Count > 0)
            {
                at = pick.Max() + 1;
                var src = cfg.Points[at - 1];
                p.Grouped = src.Grouped || src.IsGroup;
            }
            cfg.Points.Insert(at, p);
            segMode.SelectedIndex = 2;
            RebuildPoints();
            pointList.ScrollTo(at);
            CollectSettings(); cfg.Save();
            Flash(done);
        }

        void AddKeyPoint()
        {
            using (var f = new KeyAskForm("A new point will press it."))
                if (f.ShowDialog(this) == DialogResult.OK && f.Vk > 0)
                    AddSpotless(new ClickPoint { Kind = 1, Vk = f.Vk, Mods = f.Mods }, "Added a point that presses " + Settings.KeyName(f.Vk));
        }

        void AddTextPoint()
        {
            string t = PromptForm.Ask(this, "Type a text", "What the new point types", "");
            if (string.IsNullOrEmpty(t)) return;
            AddSpotless(new ClickPoint { Kind = 5, Text = t.Length > 500 ? t.Substring(0, 500) : t }, "Added a point that types a text");
        }

        void ShowAddPlayMenu(Control at)
        {
            var m = DarkMenu();
            AddPlayItems(m, null, n => AddSpotless(new ClickPoint { Kind = 6, Text = n }, "Added a point that plays \"" + n + "\""));
            m.Show(at, new Point(at.Width - Theme.S(220), at.Height));
        }

        // ----- shapes

        List<Spot> shapeSpots;   // shown on screen while the shape box is open

        void AddShape()
        {
            if (ClickEngine.IsRunning || recording) return;
            int room = MaxPoints - cfg.Points.Count;
            if (room < 2) { Flash("That's the limit (" + MaxPoints + " rows)"); return; }
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap crop;
                var got = PickOverlay.PickRegion("Drag a box where the points should go.     Esc to cancel", false, out crop);
                if (crop != null) crop.Dispose();
                return got;
            });
            if (!r.HasValue) return;
            using (var f = new ShapeForm(r.Value, room - 1))
            {
                f.Changed += l => { shapeSpots = l.Take(200).Select((p, i) => new Spot(p, (i + 1).ToString(), Theme.Accent1)).ToList(); SpotPins.Show(shapeSpots); };
                DialogResult ok;
                try { ok = f.ShowDialog(bigMap != null && !bigMap.IsDisposed && bigMap.ContainsFocus ? (IWin32Window)bigMap : this); }
                finally { shapeSpots = null; SpotPins.Hide(); }
                if (ok != DialogResult.OK) return;
                if (f.AsGroup) cfg.Points.Add(new ClickPoint { Kind = 4, Name = f.ShapeName });
                foreach (var p in f.Spots) cfg.Points.Add(new ClickPoint { X = p.X, Y = p.Y, ExtraMs = f.WaitMs, Grouped = f.AsGroup });
                segMode.SelectedIndex = 2;
                RebuildPoints();
                pointList.ScrollToEnd();
                CollectSettings(); cfg.Save();
                Flash("Added " + f.Spots.Count + " points" + (f.AsGroup ? " in a group" : ""));
            }
        }

        // ----- tidying up

        /// <summary>The picked rows: in the big editor when it has some, else in the tab.</summary>
        List<int> PickedRows()
        {
            var list = bigMap != null && !bigMap.IsDisposed && bigMap.List.SelectedCount > 0 ? bigMap.List : pointList;
            return list.Selected.Where(k => k >= 0 && k < cfg.Points.Count).OrderBy(k => k).ToList();
        }

        /// <summary>The rows a tool works on: the picked ones, or all of them.</summary>
        List<int> ToolRows(out string what)
        {
            var pick = PickedRows();
            foreach (int g in pick.Where(k => cfg.Points[k].IsGroup).ToList()) pick.AddRange(SeqModel.Members(cfg.Points, g));   // a group: its points too
            pick = pick.Distinct().OrderBy(k => k).ToList();
            bool all = pick.Count(k => cfg.Points[k].HasSpot) < 2;
            what = all ? "all points" : pick.Count(k => cfg.Points[k].HasSpot) + " picked points";
            return all ? Enumerable.Range(0, cfg.Points.Count).ToList() : pick;
        }

        void ShowArrangeMenu(Control at)
        {
            if (ClickEngine.IsRunning || recording) return;
            string what;
            var rows = ToolRows(out what);
            int spots = rows.Count(k => cfg.Points[k].HasSpot);
            var m = DarkMenu();
            AddItem(m, "Works on " + what, () => { }, false);
            AddItem(m, "Move them together...", () => MoveTogether(rows), spots > 0);
            AddItem(m, "Fit them into a new box...", () => FitPoints(rows), spots > 1);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Flip left and right", () => FlipPoints(rows, true), spots > 1);
            AddItem(m, "Flip top and bottom", () => FlipPoints(rows, false), spots > 1);
            AddItem(m, "Spread evenly in a line", () => ToolDone(SeqTools.SpreadEvenly(cfg.Points, rows), "Spread {0} between the first and the last one"), spots > 2);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Shortest way (all points)", ShortestWay, cfg.Points.Count(p => p.HasSpot) > 2);
            m.Show(at, new Point(at.Width - Theme.S(220), at.Height));
        }

        void ToolDone(int n, string text)
        {
            RebuildPoints();
            CollectSettings(); cfg.Save();
            Flash(string.Format(text, n + (n == 1 ? " point" : " points")) + ". Ctrl+Z undoes it.");
        }

        void MoveTogether(List<int> rows)
        {
            int first = rows.First(k => cfg.Points[k].HasSpot);
            var from = new Point(cfg.Points[first].X, cfg.Points[first].Y);
            Point? to = WithWindowHidden(() => PickOverlay.Pick("Click the new spot for point " + SeqPointNo(first) + ". The others move along.     Esc to cancel", PointsOnScreen(), SpotSlot(first)));
            if (!to.HasValue) return;
            int dx = to.Value.X - from.X, dy = to.Value.Y - from.Y;
            ToolDone(SeqTools.Map(cfg.Points, rows, p => new Point(p.X + dx, p.Y + dy)), "Moved {0}");
        }

        void FitPoints(List<int> rows)
        {
            var from = SeqTools.Bounds(cfg.Points, rows);
            Rectangle? to = WithWindowHidden(() =>
            {
                Bitmap crop;
                var got = PickOverlay.PickRegion("Drag the box the points should fill now (they fill " + from.Width + " x " + from.Height + ").     Esc to cancel", false, out crop);
                if (crop != null) crop.Dispose();
                return got;
            });
            if (!to.HasValue) return;
            ToolDone(SeqTools.Fit(cfg.Points, rows, from, to.Value), "Moved {0} into the new box");
        }

        void FlipPoints(List<int> rows, bool leftRight)
        {
            var b = SeqTools.Bounds(cfg.Points, rows);
            int sx = b.Left + b.Right - 1, sy = b.Top + b.Bottom - 1;
            ToolDone(SeqTools.Map(cfg.Points, rows, p => leftRight ? new Point(sx - p.X, p.Y) : new Point(p.X, sy - p.Y)), "Flipped {0}");
        }

        void ShortestWay()
        {
            double before, after;
            if (!SeqTools.ShortestWay(cfg.Points, out before, out after)) { Flash("The mouse already takes the shortest way I can find (" + Num(before, "#,##0") + " pixels a round)"); return; }
            RebuildPoints();
            CollectSettings(); cfg.Save();
            Flash("Mouse travel per round: " + Num(before, "#,##0") + " to " + Num(after, "#,##0") + " pixels (" + Num(100 * (before - after) / before, "0") + "% less). Ctrl+Z undoes it.", 6000);
        }

        // ----- the timeline in the big editor

        void UpdateTimeline()
        {
            if (bigMap == null || bigMap.IsDisposed || bigMap.Timeline.Dragging) return;
            bigMap.Timeline.Locked = ClickEngine.IsRunning;
            bigMap.Timeline.Set(cfg.Points, IntervalMs(), cfg.SeqGapMs, cfg.SeqSpeed);
        }

        void SetWaitFromTimeline(int row, int ms)
        {
            if (ClickEngine.IsRunning) return;
            if (row < 0) { stepSeqGap.Value = ms; UpdateTimeline(); return; }
            if (row >= cfg.Points.Count) return;
            EditPoints(new List<int> { row }, q =>
            {
                if (q.WaitMax > q.ExtraMs)
                {
                    // a random wait: the timeline shows its middle, so both ends move
                    int half = (q.WaitMax - q.ExtraMs) / 2, lo = Math.Max(0, ms - half);
                    q.WaitMax = Math.Min(3600000, lo + 2 * half);
                    q.ExtraMs = lo;
                }
                else q.ExtraMs = ms;
            }, null);
        }
    }
}
