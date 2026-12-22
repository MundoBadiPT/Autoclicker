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

        // ----- when and how rows play

        void ShowWhenMenu(PointRow row)
        {
            var which = PointTargets(row).Where(k => cfg.Points[k].IsGroup == row.P.IsGroup && !cfg.Points[k].Grouped).ToList();
            if (ClickEngine.IsRunning || which.Count == 0) return;
            var names = new[] { "In its turn, every round", "Once, at the start of the run", "Once, at the end of the run", "Alongside: over and over, at the same time as the rest" };
            var m = DarkMenu();
            for (int k = 0; k < names.Length; k++)
            {
                int w = k;
                AddItem(m, Mark(row.P.When == k) + names[k], () => EditPoints(which, q => q.When = w, new[] { "Plays in its turn", "Plays once, when the run starts", "Plays once, when the rounds or the time are up", "Plays at the same time as the rest" }[w]));
            }
            m.Show(row, new Point(row.Width - Theme.S(28), row.Height));
        }

        void ShowPlayModeMenu(PointRow row)
        {
            var which = PointTargets(row).Where(k => cfg.Points[k].IsGroup).ToList();
            if (ClickEngine.IsRunning || which.Count == 0) return;
            var names = new[] { "All of them, in order", "All of them, shuffled every time", "One of them, picked at random", "One of them, taking turns" };
            var m = DarkMenu();
            for (int k = 0; k < names.Length; k++)
            {
                int w = k;
                AddItem(m, Mark(row.P.Play == k) + names[k], () => EditPoints(which, q => q.Play = w, null));
            }
            m.Show(row, new Point(row.Width - Theme.S(28), row.Height));
        }

        /// <summary>Turns "follow its picture" on or off for one point. It takes a picture first if there's none to follow.</summary>
        void ToggleFollow(int i)
        {
            if (ClickEngine.IsRunning || i < 0 || i >= cfg.Points.Count) return;
            var p = cfg.Points[i];
            if (p.Finds) { EditPoints(new List<int> { i }, q => q.Find = 0, "Clicks its spot again"); return; }
            if (PointPics.LookFor(p.Pic) == null) RetakePictures(new List<int> { i });
            if (PointPics.LookFor(p.Pic) == null) { Flash("Around this spot it's all one color, so there's nothing to follow. Move the point onto the button's text or icon first.", 6000); return; }
            EditPoints(new List<int> { i }, q => q.Find = 300, "Looks for its picture up to 300 px around, and clicks it there (Options: how far and how long)");
        }

        // ----- rehearse and report

        /// <summary>Plays the sequence on time without touching anything. Pressed again (or your Start key), it stops.</summary>
        void Rehearse()
        {
            if (rehearsing && ClickEngine.IsRunning) { ClickEngine.Stop(); return; }
            if (ClickEngine.IsRunning || recording) return;
            if (segMode.SelectedIndex != 2) segMode.SelectedIndex = 2;
            rehearseNext = true;
            StartClicking(0);
            ShowRehearsing();
        }

        void ShowRehearsing()
        {
            if (bigMap == null || bigMap.IsDisposed) return;
            bool on = rehearsing && ClickEngine.IsRunning;
            bigMap.BtnRehearse.Text = on ? "Stop" : "Rehearse";
            bigMap.BtnRehearse.Icon = on ? "stop" : "eye";
            bigMap.BtnRehearse.Primary = on;
            bigMap.BtnRehearse.Invalidate();
        }

        void ShowSeqReport()
        {
            if (ClickEngine.IsRunning) return;
            var stats = ClickEngine.SeqStats;
            if (ranPoints == null || stats.Count == 0) { Flash("No run to report on yet. Press Start, let it play a few rounds, then come back."); return; }
            bool same = ranSeq == cfg.SeqName && Settings.PointsText(ranPoints) == Settings.PointsText(cfg.Points);
            long rounds = ClickEngine.Rounds;
            string head = rounds.ToString("#,##0", CultureInfo.CurrentCulture) + (rounds == 1 ? " round in " : " rounds in ") + SeqModel.Duration(ClickEngine.RunMs)
                        + (rounds > 0 ? ", about " + SeqModel.Duration((double)ClickEngine.RunMs / rounds) + " each" : "") + (same ? "" : "  ·  you changed the sequence since");
            using (var f = new SeqReportForm((ranRehearsed ? "Last rehearsal: " : "Last run: ") + ranSeq, ranPoints, stats, rounds, head, ranMore))
            {
                f.GoTo = i => { if (same) FindPoints(new[] { i }); else Flash("The sequence changed since that run"); };
                f.UseNewSpots = rows =>
                {
                    if (!same) { Flash("The sequence changed since that run. Run it again first."); return; }
                    EditPoints(rows, q =>
                    {
                        var st = stats[cfg.Points.IndexOf(q)];
                        q.X += (int)st.MovedX; q.Y += (int)st.MovedY;
                        q.X2 += q.Kind == 2 ? (int)st.MovedX : 0; q.Y2 += q.Kind == 2 ? (int)st.MovedY : 0;
                    }, "Moved " + rows.Count + (rows.Count == 1 ? " point" : " points") + " to where the button is now. Ctrl+Z undoes it.");
                    ranPoints = null;   // those numbers were for the old spots
                };
                f.ShowDialog(Form.ActiveForm == bigMap && bigMap != null ? (IWin32Window)bigMap : this);
            }
        }

        // ----- ready-made sequences

        void ShowRecipes()
        {
            if (ClickEngine.IsRunning || recording) return;
            SeqRecipe r; bool asNew;
            bool big = bigMap != null && !bigMap.IsDisposed && bigMap.Visible;
            using (var f = new RecipeForm("Ready-made sequences", "Pick one, then click the spots it asks for. You can change everything after.", "sequence", SeqRecipe.All, cfg.SeqName, cfg.Points.Count == 0, cfg.SeqLib.Count < 50))
            {
                if (f.ShowDialog(big ? (IWin32Window)bigMap : this) != DialogResult.OK || f.Picked == null) return;
                r = (SeqRecipe)f.Picked; asNew = f.AsNew;
            }
            var got = r.Asks.Length == 0 ? new List<SeqRecipe.Got>() : WithWindowHidden(() =>
            {
                if (big) { bigMap.Hide(); Application.DoEvents(); System.Threading.Thread.Sleep(150); }
                try { return AskSpots(r); }
                finally { if (big && !bigMap.IsDisposed) bigMap.Show(); }
            });
            Action back = () => { if (big && !bigMap.IsDisposed) bigMap.Activate(); };   // the main window came back on top of it
            if (got == null) { Flash("Nothing added"); back(); return; }
            var pts = r.Make(got);
            if (r.More != null && !asNew && cfg.Points.Count > 0 && !OnBeat && cfg.SeqLib.Count < 50) asNew = true;   // a beat can't go on after waits
            if (asNew)
            {
                cfg.SeqLib.Add(CurrentSeq());
                LoadSeq(new SavedSeq { Name = UniqueSeqName(r.Name), Points = pts, Speed = 1, More = r.More == null ? new SeqMore() : r.More.Clone() });
            }
            else
            {
                if (cfg.Points.Count + pts.Count > MaxPoints) { Flash("That's the limit (" + MaxPoints + " rows)"); return; }
                if (r.More != null && cfg.Points.Count == 0) { int key = cfg.SeqMore.Key; cfg.SeqMore = r.More.Clone(); cfg.SeqMore.Key = key; ShowOrder(); }
                cfg.Points.AddRange(pts);
                RebuildPoints();
                pointList.ScrollToEnd();
            }
            segMode.SelectedIndex = 2;
            CollectSettings(); cfg.Save();
            Flash("\"" + r.Name + "\" is ready with " + SeqModel.PointCount(pts) + " points. " + Settings.KeyName(cfg.HkStart) + " starts it.", 6000);
            back();
        }

        /// <summary>Asks for what a ready-made sequence or circuit needs, one after another. Null if you cancel.</summary>
        List<SeqRecipe.Got> AskSpots(Guide r)
        {
            var l = new List<SeqRecipe.Got>();
            Func<List<SeqRecipe.Got>> drop = () => { foreach (var x in l) if (x.Crop != null) x.Crop.Dispose(); return null; };   // cancelled: its pictures were never saved
            Func<Point, string> pic = p => { if (!cfg.PointPictures && !r.Follows) return ""; System.Threading.Thread.Sleep(120); return PointPics.Capture(p); };
            for (int k = 0; k < r.Asks.Length; k++)
            {
                var a = r.Asks[k];
                var g = new SeqRecipe.Got();
                string hint = (r.Asks.Length > 1 ? (k + 1) + " of " + r.Asks.Length + ":  " : "") + a.Text + ".     " + (a.Kind == SeqRecipe.Want.Spots ? "Right-click when done" : "Esc to cancel");
                if (a.First != null)
                    using (var top = new Form { TopMost = true, ShowInTaskbar = false })
                        if (MessageBox.Show(top, a.First, r.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return drop();
                if (a.First != null) System.Threading.Thread.Sleep(250);
                switch (a.Kind)
                {
                    case SeqRecipe.Want.Box:
                    {
                        Bitmap crop;
                        var b = PickOverlay.PickRegion(hint, false, out crop);
                        if (crop != null) crop.Dispose();
                        if (!b.HasValue) return drop();
                        g.Box = b.Value;
                        break;
                    }
                    case Guide.Want.Picture:
                    {
                        var b = PickOverlay.PickRegion(hint, false, out g.Crop);
                        if (!b.HasValue || g.Crop == null) return drop();
                        break;
                    }
                    case Guide.Want.Number: case Guide.Want.Key:
                        for (string note = ""; ; )
                        {
                            string t = PromptForm.Ask(null, r.Name, note + a.Text, a.Name ?? "");
                            if (t == null) return drop();
                            double v;
                            g.Text = a.Kind == Guide.Want.Key ? FlowIdea.KeyWord(t) : Ocr.ParseNumber(t, false, out v) ? v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) : null;
                            if (g.Text != null) break;
                            note = a.Kind == Guide.Want.Key ? "\"" + t + "\" isn't a key. Try one like H, 5 or F2. " : "\"" + t + "\" isn't a number. ";
                        }
                        System.Threading.Thread.Sleep(200);
                        break;
                    case SeqRecipe.Want.Spots:
                        g.Many = PickOverlay.PickMany(null, hint);
                        if (g.Many.Count == 0) return drop();
                        foreach (var p in g.Many) g.Pics.Add(pic(p));
                        break;
                    default:
                    {
                        var p = PickOverlay.Pick(hint);
                        if (!p.HasValue) return drop();
                        g.At = p.Value;
                        g.Pic = pic(p.Value);
                        System.Threading.Thread.Sleep(120);   // the picker is off the screen by then
                        g.Color = Math.Max(0, ClickEngine.ReadPixel(p.Value.X, p.Value.Y));
                        break;
                    }
                }
                l.Add(g);
            }
            return l;
        }

        // ----- the timeline in the big editor

        void UpdateTimeline()
        {
            if (bigMap == null || bigMap.IsDisposed || bigMap.Timeline.Dragging) return;
            if (OnBeat) return;
            bigMap.Timeline.Locked = ClickEngine.IsRunning;
            bigMap.Timeline.Set(cfg.Points, IntervalMs(), cfg.SeqGapMs, cfg.SeqSpeed);
            bigMap.FitTimeline();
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
