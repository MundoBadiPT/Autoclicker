using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Sequence tab: the sequence picker (a library of sequences), undo, a map of the points, the round
    // settings (rounds, pause, speed, order), and one row per point or group. Also Record clicks, the
    // big editor (map and list side by side, for a big screen), point options, groups, test and play from here.
    partial class MainForm
    {
        PointMap pointMap;
        SeqEditorForm bigMap;
        MacroPicker seqPicker;
        PillButton btnRecPts, btnSeqUndo, btnSeqRedo, btnBigEditor, btnSeqSpeed;
        Stepper stepRounds, stepSeqGap;
        ToggleSwitch tglRounds;
        Segmented segOrder;
        bool recPoints, syncingRounds;

        static readonly string[] OrderNames = { "In order", "Shuffle", "Ping-pong", "Reverse", "Beat" };
        static readonly double[] SeqSpeeds = { 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4 };

        static string SpeedText(double v) { return v.ToString("0.##", CultureInfo.CurrentCulture) + "x"; }

        void BuildSequencePage(Page pg)
        {
            var card = At(pg, new Card { Title = "SEQUENCE" }, 0, 0, 472, 408, Theme.Bg);

            // top row: undo, redo, show all, the big editor, more
            btnSeqUndo = card.Add(new PillButton { Icon = "undo" }, 132, 6, 32, 24);
            btnSeqRedo = card.Add(new PillButton { Icon = "redo" }, 168, 6, 32, 24);
            btnShow = card.Add(new PillButton { Text = "On screen", Icon = "crosshair" }, 206, 6, 90, 24);
            btnBigEditor = card.Add(new PillButton { Text = "Big editor", Icon = "expand" }, 302, 6, 112, 24);
            btnSeqMore = card.Add(new PillButton { Icon = "more" }, 420, 6, 36, 24);
            foreach (var b in new[] { btnSeqUndo, btnSeqRedo, btnShow, btnBigEditor, btnSeqMore }) b.FontPx = 11f;
            tips.SetToolTip(btnSeqUndo, "Undo the last change to the points (Ctrl+Z)");
            tips.SetToolTip(btnSeqRedo, "Redo (Ctrl+Y)");
            tips.SetToolTip(btnShow, "Edit right on your screen: see every point where it clicks, drag them, add new ones, change the waits, and play it without clicking");
            tips.SetToolTip(btnBigEditor, "Open the map and the points side by side in a big window (for your big screen). Drag points on the map to move them.");
            tips.SetToolTip(btnSeqMore, "Copy or paste a sequence code, turn it into a macro, groups, pictures, clear...");

            // the sequence you're using (a library: switch, new, copy, rename), then the two ways to add points
            seqPicker = card.Add(new MacroPicker(), 16, 34, 170, 42);
            tips.SetToolTip(seqPicker, "Your sequences: switch to another one, start a new one, copy, rename or delete");
            btnRecPts = card.Add(new PillButton { Text = "Record clicks", Icon = "record" }, 192, 34, 130, 42);
            tips.SetToolTip(btnRecPts, "Click in your game like normal. Each click becomes a point, and the time between clicks becomes its wait. Esc or your Start key stops.");
            btnAdd = card.Add(new PillButton { Text = "Add points", Icon = "plus", Primary = true }, 328, 34, 128, 42);
            tips.SetToolTip(btnAdd, "Click spots on screen one after another");

            // map of the points, and the round settings beside it
            pointMap = card.Add(new PointMap(), 16, 84, 168, 98);
            tips.SetToolTip(pointMap, "Your screens and points, zoomed to where your points are. Click to open the big editor.");
            pointMap.PointsClicked += FindPoints;
            pointMap.OpenBig += OpenBigMap;
            miniBeat = card.Add(new BeatGrid { Small = true, Visible = false }, 16, 84, 168, 98);
            tips.SetToolTip(miniBeat, "The beat grid: a line for every point, a box for every step. Click to change it in the big editor.");
            miniBeat.OpenBig += () => OpenBigMap(RectangleF.Empty);
            var lblRounds = card.Add(new TextLabel { Text = "Rounds", IsLink = true }, 194, 84, 62, 30);
            stepRounds = card.Add(new Stepper(), 258, 84, 148, 30);
            tglRounds = card.Add(new ToggleSwitch(), 412, 87, 44, 24);
            tips.SetToolTip(tglRounds, "On: stop after this many rounds. Off: repeat until you stop it.");
            lblRounds.Pressed += (s, e) => { if (!tglRounds.Locked) tglRounds.Checked = !tglRounds.Checked; };
            card.Add(new TextLabel { Text = "Pause" }, 194, 118, 62, 30);
            stepSeqGap = card.Add(new Stepper(), 258, 118, 120, 30);
            tips.SetToolTip(stepSeqGap, "An extra pause after each round, in ms, before it starts again");
            btnSeqSpeed = card.Add(new PillButton { Text = "1x" }, 384, 118, 72, 30);
            btnSeqSpeed.FontPx = 12f;
            tips.SetToolTip(btnSeqSpeed, "Speed of the whole sequence: 2x halves every wait, 0.5x doubles them. Your waits stay as they are.");
            segOrder = card.Add(new Segmented(OrderNames) { FontPx = 10.5f, Weights = new[] { 1f, 0.95f, 1.2f, 1f, 0.75f } }, 194, 152, 262, 30);
            segOrder.Tooltips = new[] { "Plays the points top to bottom", "A new random order every round (a group keeps its own order)",
                                        "Top to bottom, then bottom to top, and again", "Bottom to top",
                                        "On a beat grid, like a drum machine: every point has a line, and you pick the steps it plays on" };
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
                UpdatePointsInfo();
            };
            segOrder.Changed += (s, e) =>
            {
                if (applying) return;
                if (segOrder.SelectedIndex == 4) { SetBeat(true); return; }
                SetBeat(false, false);
                cfg.SeqOrder = segOrder.SelectedIndex;
                cfg.SeqShuffle = cfg.SeqOrder == 1;
                cfg.Save();
                UpdatePointsInfo();
                UpdatePositionUi();
            };
            btnSeqSpeed.Pressed += (s, e) => ShowSpeedMenu();

            // column captions (they line up with the row columns, which are placed from the right)
            float rw = 440 - 14;   // a row's width when the list shows its scroll bar
            Func<string, float, float, StringAlignment, TextLabel> cap = (t, x, w, a) =>
                card.Add(new TextLabel { Text = t, TextFont = Theme.F(10.5f, true), Color = Theme.Faint, Align = a }, 16 + x, 188, w, 16);
            cap("#", 8, 24, StringAlignment.Center);
            cap("NAME", 44, 80, StringAlignment.Near);
            seqCaps[0] = cap("DOES", rw - 296 + 4, 96, StringAlignment.Near);
            seqCaps[1] = capTimes = cap("TIMES", rw - 192, 42, StringAlignment.Center);
            seqCaps[2] = capWait = cap("WAIT (MS)", rw - 148, 82, StringAlignment.Center);
            seqCaps[3] = cap("ON", rw - 64, 36, StringAlignment.Center);

            pointList = card.Add(new ScrollList
            {
                RowH = Theme.S(52),
                Gap = Theme.S(4),
                EmptyText = "No points yet.\nAdd points, Record clicks, or press F8 over a spot.\nOr start from a ready-made one: \u22ef menu.",
                Reorderable = true
            }, 16, 206, 440, 192);
            pointList.Reordered += (a, b) => MovePoints(a, b, pointList);
            pointList.SizeChanged += (s, e) => PlaceSeqCaps();

            btnAdd.Pressed += (s, e) => AddPoints();
            btnShow.Pressed += (s, e) => OpenStage();
            btnSeqUndo.Pressed += (s, e) => UndoSeq();
            btnSeqRedo.Pressed += (s, e) => RedoSeq();
            btnBigEditor.Pressed += (s, e) => OpenBigMap(RectangleF.Empty);
            btnSeqMore.Pressed += (s, e) => ShowSeqMoreMenu(btnSeqMore);
            seqPicker.Pressed += (s, e) => ShowSeqLibrary(seqPicker);
            btnRecPts.Pressed += (s, e) => StartPointRecording();
        }

        readonly TextLabel[] seqCaps = new TextLabel[4];

        /// <summary>The captions stay over their columns, which are counted from the right side of the rows (the scroll bar and the window's size move it).</summary>
        void PlaceSeqCaps()
        {
            if (pointList == null || seqCaps[3] == null) return;
            var row = pointList.Rows.Cast<Control>().FirstOrDefault();
            int right = pointList.Left + (row != null && row.Width > Theme.S(300) ? row.Width : pointList.Width - Theme.S(14));
            int[] off = { 292, 192, 148, 64 };
            for (int i = 0; i < off.Length; i++) seqCaps[i].Left = right - Theme.S(off[i]);
            if (OnBeat) capWait.Left = capTimes.Left;   // the point's steps take both columns
            capWait.Width = Theme.S(OnBeat ? 126 : 82);
            capTimes.Visible = !OnBeat;
        }

        void StartPointRecording()
        {
            bool was = recording;
            ToggleRecord(true);
            if (!was && recording) Flash("Recording clicks. Click in your game, then press Esc or " + Settings.KeyName(cfg.HkStart) + ".");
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
            segOrder.SelectedIndex = OnBeat ? 4 : Math.Max(0, Math.Min(3, cfg.SeqOrder));
            applying = was;
            ShowSpeed();
            SyncRounds();
            UpdatePointsInfo();
        }

        void ShowSpeed()
        {
            if (btnSeqSpeed == null) return;
            btnSeqSpeed.Text = SpeedText(cfg.SeqSpeed) + (cfg.SeqMore.Smart ? " smart" : "");
            btnSeqSpeed.FontPx = cfg.SeqMore.Smart ? 11f : 12f;
            btnSeqSpeed.Primary = Math.Abs(cfg.SeqSpeed - 1) > 0.001 || cfg.SeqMore.Smart;
            btnSeqSpeed.Invalidate();
            if (OnBeat) UpdateModeLbl();
        }

        void ShowSpeedMenu()
        {
            if (ClickEngine.IsRunning) return;
            var m = DarkMenu();
            foreach (var v in SeqSpeeds)
            {
                double vv = v;
                AddItem(m, Mark(Math.Abs(cfg.SeqSpeed - v) < 0.001) + SpeedText(v) + (v == 1 ? "  (normal)" : v > 1 ? "  (faster)" : "  (slower)"), () => SetSeqSpeed(vv));
            }
            AddItem(m, Mark(SeqSpeeds.All(v => Math.Abs(cfg.SeqSpeed - v) > 0.001)) + "Other...", () =>
            {
                string t = PromptForm.Ask(this, "Sequence speed", "Like 1.25 (a bit faster) or 0.8 (a bit slower). From 0.1 to 10.", cfg.SeqSpeed.ToString("0.##", CultureInfo.CurrentCulture));
                if (t == null) return;
                double d;
                if (!double.TryParse(t.Trim().TrimEnd('x', 'X').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d <= 0) { Flash("Type a number like 1.5"); return; }
                SetSeqSpeed(Math.Max(0.1, Math.Min(10, d)));
            });
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, Mark(cfg.SeqMore.Smart) + "Smart waits: go on as soon as the next button shows up", ToggleSmart, !OnBeat);
            m.Show(btnSeqSpeed, new Point(0, btnSeqSpeed.Height));
        }

        void SetSeqSpeed(double v)
        {
            cfg.SeqSpeed = v;
            cfg.Save();
            ShowSpeed();
            UpdatePointsInfo();
            UpdatePositionUi();
            Flash("Sequence speed: " + SpeedText(v) + (Math.Abs(v - 1) < 0.001 ? " (normal)" : ""));
        }

        // ---------------- rows ----------------

        /// <summary>The color of a group (by its place among the groups).</summary>
        static Color GroupColor(int ordinal) { var k = Theme.Kinds; return k[ordinal % k.Length]; }

        List<Control> MakePointRows()
        {
            var pts = cfg.Points;
            SeqModel.Normalize(pts);
            var nums = SeqModel.Numbers(pts);
            var rows = new List<Control>();
            int groupNo = -1;
            Color rail = Theme.Accent1;
            bool folded = false;
            bool locked = ClickEngine.IsRunning || recording;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var row = new PointRow(i, nums[i], p);
                if (OnBeat && !p.IsGroup && SeqInsight.When(pts, i) == 0) row.OnBeat = cfg.SeqMore;
                if (p.IsGroup)
                {
                    rail = GroupColor(++groupNo);
                    folded = p.Folded;
                    row.Rail = rail;
                    row.Members = SeqModel.Members(pts, i).Count;
                }
                else if (p.Grouped) { row.Rail = rail; row.HiddenRow = folded; }
                row.Act += OnPointAction;
                row.Locked = locked;
                int k = i;
                row.MouseEnter += (s, e) => SetMapHighlight(k);
                row.MouseLeave += (s, e) => { if (pointMap.Highlight == k && !ClickEngine.IsRunning) SetMapHighlight(-1); };
                rows.Add(row);
            }
            return rows;
        }

        void RebuildPoints()
        {
            pointList.SetRows(MakePointRows());
            PlaceSeqCaps();
            if (stage != null) stage.Renew();   // a point was added with a key
            if (bigMap != null && !bigMap.IsDisposed) bigMap.List.SetRows(MakePointRows());
            lastActive = -1;
            UpdatePointsInfo();
            UpdatePositionUi();
            UpdateLocks();
            UpdateSeqButtons();
        }

        /// <summary>Folds or unfolds groups without making the rows again.</summary>
        void RelayoutPointLists()
        {
            foreach (var list in PointLists())
            {
                bool folded = false;
                foreach (PointRow r in list.Rows)
                {
                    if (r.P.IsGroup) folded = r.P.Folded;
                    else r.HiddenRow = r.P.Grouped && folded;
                    r.Invalidate();
                }
                list.Relayout();
            }
        }

        IEnumerable<ScrollList> PointLists()
        {
            if (pointList != null) yield return pointList;
            if (bigMap != null && !bigMap.IsDisposed) yield return bigMap.List;
        }

        /// <summary>The picker, the map and the editor show the points and how long a round takes.</summary>
        void UpdatePointsInfo()
        {
            if (seqPicker == null) return;
            var pts = cfg.Points;
            int n = SeqModel.PointCount(pts), off = pts.Count(p => !p.IsGroup && p.Off);
            var all = AllSeqNames();
            seqPicker.Set(Math.Max(1, all.IndexOf(cfg.SeqName) + 1), cfg.SeqName, SeqSummary());
            pointMap.Shuffle = cfg.SeqOrder == 1;
            pointMap.SetPoints(pts);
            ShowBeat();
            if (bigMap != null && !bigMap.IsDisposed)
            {
                bigMap.Map.Shuffle = cfg.SeqOrder == 1;
                if (!bigMap.Map.Dragging) bigMap.Map.SetPoints(pts);
                bigMap.NameLabel.Text = cfg.SeqName + "  ·  " + n + (n == 1 ? " point" : " points") + (off > 0 ? ", " + off + " off" : "");
                bigMap.NameLabel.Invalidate();
                UpdateTimeline();
            }
        }

        /// <summary>"5 points · 3.2 s (one round)".</summary>
        string SeqSummary()
        {
            var pts = cfg.Points;
            int n = SeqModel.PointCount(pts);
            if (n == 0) return "No points yet";
            double ms = SeqModel.RoundMs(pts, IntervalMs(), cfg.SeqGapMs, cfg.SeqSpeed, cfg.SeqMore);
            return n + (n == 1 ? " point" : " points") + " · " + SeqModel.Duration(ms);
        }

        void SetMapHighlight(int i)
        {
            pointMap.Highlight = i;
            if (bigMap != null && !bigMap.IsDisposed) bigMap.Map.Highlight = i;
        }

        /// <summary>The point number of a row (1 for none), for "Point 3 of 9".</summary>
        int SeqPointNo(int row)
        {
            if (row < 0 || row >= cfg.Points.Count) return 1;
            var nums = SeqModel.Numbers(cfg.Points);
            for (int k = row; k < nums.Length; k++) if (nums[k] > 0) return nums[k];
            return Math.Max(1, SeqModel.PointCount(cfg.Points));
        }

        /// <summary>Lights the row being played (or its folded group) in both lists, and on the maps.</summary>
        void ShowActivePoint(int active)
        {
            int g = active >= 0 ? SeqModel.GroupOf(cfg.Points, active) : -1;
            int lit = g >= 0 && g != active && cfg.Points[g].Folded ? g : active;
            // what plays alongside, or its folded group
            var beside = litSides.Where(i => i < cfg.Points.Count).Select(i => { int f = SeqModel.GroupOf(cfg.Points, i); return f >= 0 && cfg.Points[f].Folded ? f : i; }).ToArray();
            foreach (var list in PointLists())
            {
                foreach (PointRow r in list.Rows) r.Active = r.Index == lit || Array.IndexOf(beside, r.Index) >= 0;
                if (lit >= 0 && ClickEngine.Beat == null && (list != pointList || pages[TabSequence].Visible)) list.ScrollTo(lit);   // on the beat it would jump all the time
            }
            if (pointMap != null) SetMapHighlight(active);
        }

        bool seqLive;
        string seqLiveText = "";

        /// <summary>While the sequence runs: the round, time per round and time left, in the picker and the editor, and a bar on the maps.</summary>
        void UpdateSeqLive(bool on, int wait)
        {
            if (seqPicker == null) return;
            if (!on || wait > 0 || runIsTest)
            {
                if (!seqLive) return;
                seqLive = false;
                pointMap.Progress = -1; pointMap.Invalidate();
                if (bigMap != null && !bigMap.IsDisposed) { bigMap.Map.Progress = -1; bigMap.Map.Invalidate(); bigMap.Status.Text = ""; bigMap.Status.Invalidate(); bigMap.Timeline.Live(-1); }
                UpdatePointsInfo();
                return;
            }
            seqLive = true;
            if (bigMap != null && !bigMap.IsDisposed) bigMap.Timeline.Live(ClickEngine.CurrentPoint, ClickEngine.SideRows);
            long rounds = ClickEngine.Rounds;
            long ms = ClickEngine.RunMs;
            double est = SeqModel.RoundMs(cfg.Points, IntervalMs(), cfg.SeqGapMs, cfg.SeqSpeed, cfg.SeqMore);
            double avg = rounds > 0 ? (double)ms / rounds : est;
            long limit = cfg.LimitOn ? (long)cfg.Limit : 0;
            int total = Math.Max(1, SeqModel.PointCount(cfg.Points));
            double inRound = Math.Min(0.99, (SeqPointNo(ClickEngine.CurrentPoint) - 1) / (double)total);
            var beatAt = ClickEngine.Beat;
            if (beatAt != null) inRound = Math.Min(0.99, (beatAt.Bar + beatAt.Step / (double)cfg.SeqMore.Steps) / cfg.SeqMore.Song.Length);
            string text = (rehearsing ? "Rehearsing, nothing is clicked · " : "") + "Round " + (rounds + 1).ToString("#,##0", CultureInfo.CurrentCulture) + (limit > 0 ? " of " + limit.ToString("#,##0", CultureInfo.CurrentCulture) : "")
                        + " · " + SeqModel.Duration(avg) + " a round";
            if (ClickEngine.SavedMs >= 1000) text += " · " + SeqModel.Duration(ClickEngine.SavedMs) + " saved";
            if (ClickEngine.ComboName != null) text += " · combo " + ClickEngine.ComboName;
            if (limit > 0) text += " · " + SeqModel.Duration(Math.Max(0, (limit - rounds - inRound) * avg)) + " left";
            float prog = limit > 0 ? (float)Math.Min(1, (rounds + inRound) / limit) : (float)inRound;
            if (text != seqLiveText)
            {
                seqLiveText = text;
                // the small picker: the round on top, then time left (or per round)
                string top = "Round " + (rounds + 1).ToString("#,##0", CultureInfo.CurrentCulture) + (limit > 0 ? " of " + limit.ToString("#,##0", CultureInfo.CurrentCulture) : "");
                string sub = limit > 0 ? SeqModel.Duration(Math.Max(0, (limit - rounds - inRound) * avg)) + " left" : SeqModel.Duration(avg) + "/round";
                seqPicker.Set(seqPicker.Number, top, sub);
                if (bigMap != null && !bigMap.IsDisposed) { bigMap.Status.Text = text; bigMap.Status.Invalidate(); }
            }
            if (Math.Abs(pointMap.Progress - prog) > 0.002) { pointMap.Progress = prog; pointMap.Invalidate(); }
            if (bigMap != null && !bigMap.IsDisposed && Math.Abs(bigMap.Map.Progress - prog) > 0.002) { bigMap.Map.Progress = prog; bigMap.Map.Invalidate(); }
        }

        /// <summary>A point (or several on one spot) was clicked on a map: pick its rows and show it on screen.</summary>
        void FindPoints(int[] idx)
        {
            idx = idx.Where(i => i >= 0 && i < cfg.Points.Count).ToArray();
            if (idx.Length == 0) return;
            // a folded group opens so the row can be seen
            bool unfolded = false;
            foreach (int i in idx) { int g = SeqModel.GroupOf(cfg.Points, i); if (g >= 0 && g != i && cfg.Points[g].Folded) { cfg.Points[g].Folded = false; unfolded = true; } }
            if (unfolded) RelayoutPointLists();
            foreach (var list in PointLists()) { list.ScrollTo(idx[0]); list.SetSelection(idx); }
            var p = cfg.Points[idx[0]];
            var nums = SeqModel.Numbers(cfg.Points);
            if (p.HasSpot) Marker.Ping(new Point(p.X, p.Y), string.Join(", ", idx.Select(i => nums[i].ToString())));
        }

        /// <summary>Opens the big editor (or brings it back), on the points or on the area that was clicked.</summary>
        void OpenBigMap(RectangleF area)
        {
            if (bigMap != null && !bigMap.IsDisposed)
            {
                bigMap.Start(area);
                if (bigMap.WindowState == FormWindowState.Minimized) bigMap.WindowState = FormWindowState.Normal;
                bigMap.Activate();
                return;
            }
            bigMap = new SeqEditorForm(cfg.Points, cfg.SeqOrder == 1, pointMap.Highlight);
            var ed = bigMap;
            ed.Map.PointsClicked += FindPoints;
            ed.Map.PointMoved += i =>
            {
                if (i < 0 || i >= cfg.Points.Count) return;
                var p = cfg.Points[i];
                foreach (var list in PointLists()) foreach (PointRow r in list.Rows) if (r.Index == i) r.Invalidate();
                pointMap.SetPoints(cfg.Points);
                CollectSettings(); cfg.Save();
                Flash("Moved point " + SeqModel.Numbers(cfg.Points)[i] + " to " + p.X + ", " + p.Y + (p.Pic.Length > 0 ? ". Menu > Take a new picture updates its picture." : ""));
            };
            ed.List.Reordered += (a, b) => MovePoints(a, b, ed.List);
            ed.List.SetRows(MakePointRows());
            ed.BtnUndo.Pressed += (s, e) => UndoSeq();
            ed.BtnRedo.Pressed += (s, e) => RedoSeq();
            ed.BtnAdd.Pressed += (s, e) => AddPoints();
            ed.BtnRecord.Pressed += (s, e) => StartPointRecording();
            ed.BtnShow.Pressed += (s, e) => OpenStage();
            ed.BtnMore.Pressed += (s, e) => ShowSeqMoreMenu(ed.BtnMore);
            ed.Timeline.RowClicked += i => FindPoints(new[] { i });
            ed.Timeline.WaitChanged += SetWaitFromTimeline;
            ed.Mode.Changed += (s, e) =>
            {
                if (applying) return;
                SetBeat(ed.Mode.SelectedIndex == 1);
                ShowOrder();   // while it runs it stays as it was
            };
            var bp = ed.Beat;
            bp.Grid.LaneChanged += (row, text) => BeatChanged();
            bp.Grid.RowClicked += i => FindPoints(new[] { i });
            bp.Grid.RowSwitched += i => { cfg.Points[i].Off = !cfg.Points[i].Off; foreach (var list in PointLists()) foreach (PointRow r in list.Rows) r.Invalidate(); BeatChanged(); };
            bp.Grid.LaneMenu += (row, at) => ShowFillMenu(bp.Grid, row, at);
            bp.MoreChanged += ChangeMore;
            bp.BtnFill.Pressed += (s, e) => ShowFillMenu(bp.BtnFill, bp.Grid.CurRow, new Point(0, bp.BtnFill.Height));
            bp.BtnPlayIn.Pressed += (s, e) => StartPlayIn();
            ed.PlayKey = PlayInKey;
            ed.BtnRehearse.Pressed += (s, e) => { Rehearse(); };
            ed.BtnReport.Pressed += (s, e) => ShowSeqReport();
            ed.BtnRecipes.Pressed += (s, e) => ShowRecipes();
            ed.KeyCommand += k => { if (!ClickEngine.IsRunning && !recording) SeqKey(k, ed.List); };
            ed.FormClosed += (s, e) => { if (playIn && ClickEngine.IsRunning) ClickEngine.Stop(); var f = bigMap; bigMap = null; if (f != null) f.Dispose(); };
            ed.ShowBeat(OnBeat);
            ed.Start(area);
            UpdatePointsInfo();
            UpdateSeqButtons();
            ed.Show(this);
        }

        // ---------------- row actions ----------------

        /// <summary>The rows an action works on: every picked row if this row is one of them, else just this one.</summary>
        List<int> PointTargets(PointRow row)
        {
            var list = row.Parent as ScrollList ?? pointList;
            int i = row.Index;
            var pick = list.Selected.Where(k => k >= 0 && k < cfg.Points.Count).ToList();
            return pick.Count > 1 && pick.Contains(i) ? pick.OrderBy(x => x).ToList() : new List<int> { i };
        }

        void EditPoints(List<int> which, Action<ClickPoint> change, string done)
        {
            if (ClickEngine.IsRunning) return;
            foreach (int k in which) if (k >= 0 && k < cfg.Points.Count) change(cfg.Points[k]);
            var keep = which.Count > 1 ? which : null;
            RebuildPoints();
            if (keep != null) foreach (var list in PointLists()) list.SetSelection(keep);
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
                    if (row.P.HasSpot) Marker.Ping(new Point(row.P.X, row.P.Y), row.Number.ToString());
                    else Flash("Point " + row.Number + (row.P.Kind == 5 ? " types a text" : row.P.Kind == 6 ? " plays another sequence" : " presses a key") + ", so it has no spot on screen");
                    return;
                case "changed":
                    foreach (var list in PointLists()) foreach (PointRow r in list.Rows) if (r != row && r.Index == i) r.Invalidate();
                    UpdatePointsInfo();
                    cfg.Save();
                    return;
                case "toggle":
                {
                    bool off = row.P.Off;   // the row already flipped it
                    var which = PointTargets(row);
                    if (which.Count > 1) { EditPoints(which, p => p.Off = off, (off ? "Turned off " : "Turned on ") + which.Count + " rows"); return; }
                    foreach (var list in PointLists()) foreach (PointRow r in list.Rows) r.Invalidate();
                    UpdatePointsInfo();
                    UpdatePositionUi();
                    cfg.Save();
                    return;
                }
                case "fold":
                    if (!row.P.IsGroup) return;
                    row.P.Folded = !row.P.Folded;
                    RelayoutPointLists();
                    cfg.Save();
                    return;
                case "rename":
                case "options": OpenPointOptions(row); return;
                case "style": if (row.P.IsGroup) ShowGroupMenu(row); else ShowPointClickMenu(row); return;
                case "times": ShowPointTimesMenu(row); return;
                case "beat": OpenBigMap(RectangleF.Empty); return;
                case "menu": if (row.P.IsGroup) ShowGroupMenu(row); else ShowPointMenu(row); return;
            }
        }

        static string Mark(bool on) { return (on ? "✓  " : "      "); }

        /// <summary>The options box for a row (or every picked row of the same kind).</summary>
        void OpenPointOptions(PointRow row) { OptionsFor(PointTargets(row).Where(k => cfg.Points[k].IsGroup == row.P.IsGroup).ToList(), row.FindForm() ?? this); }

        void OptionsFor(List<int> which, IWin32Window owner)
        {
            if (ClickEngine.IsRunning || which.Count == 0) return;
            var first = cfg.Points[which[0]];
            string title = which.Count > 1 ? "Options for " + which.Count + (first.IsGroup ? " groups" : " points")
                         : first.IsGroup ? "Group \"" + (string.IsNullOrEmpty(first.Name) ? "Group" : first.Name) + "\""
                         : "Point " + SeqModel.Numbers(cfg.Points)[which[0]] + (string.IsNullOrEmpty(first.Name) ? "" : ": " + first.Name);
            bool inGroup = which.Any(k => cfg.Points[k].Grouped);
            using (var f = new PointOptionsForm(first, title, which.Count > 1, inGroup))
            {
                if (f.ShowDialog(owner) != DialogResult.OK) return;
                var o = f.P;
                EditPoints(which, q =>
                {
                    if (which.Count == 1) { q.Name = o.Name; q.X = o.X; q.Y = o.Y; q.Pic = o.Pic; }
                    if (!inGroup) q.When = o.When;
                    if (q.IsGroup) { q.Times = o.Times; q.Play = o.Play; q.Vk = o.Vk; q.Mods = o.Mods; }
                    q.ExtraMs = o.ExtraMs; q.WaitMax = o.WaitMax; q.Every = o.Every; q.EverySec = o.EverySec; q.Chance = o.Chance;
                    if (!q.IsGroup)
                    {
                        if (q.HasSpot && o.HasSpot) q.Spread = o.Spread;
                        if ((q.Kind == 2 || q.Style == 2) && (o.Kind == 2 || o.Style == 2)) q.HoldMs = o.HoldMs;
                        if (q.HasSpot && o.HasSpot) { q.Find = o.Find; q.FindWait = o.FindWait; q.FindMiss = o.FindMiss; }
                    }
                    q.ColorMode = o.ColorMode; q.Color = o.Color; q.ColorTol = o.ColorTol; q.ColorWait = o.ColorWait; q.ColorMiss = o.ColorMiss;
                    if (q.IsGroup || q.HasSpot == o.HasSpot) { q.EyeOn = o.EyeOn; q.EyeX = o.EyeX; q.EyeY = o.EyeY; }
                }, which.Count > 1 ? "Options saved for " + which.Count + " rows" : null);
                int blind = which.Count(k => cfg.Points[k].Find != 0 && cfg.Points[k].HasSpot && PointPics.LookFor(cfg.Points[k].Pic) == null);
                if (blind > 0) Flash(blind + (blind == 1 ? " point has" : " points have") + " no picture to follow yet. Menu > Take a new picture, on the button's text or icon.", 6000);
            }
        }

        /// <summary>What a point does: the mouse button and click, a key, a drag, a scroll, a text or another sequence.</summary>
        void ShowPointClickMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            var which = PointTargets(row).Where(k => !cfg.Points[k].IsGroup).ToList();
            var p = row.P;
            string many = which.Count > 1 ? "  (" + which.Count + " points)" : "";
            bool click = p.Kind == 0, mouse = p.Kind == 0 || p.Kind == 2;
            var m = DarkMenu();
            AddItem(m, Mark(mouse && p.Button == 0) + "Left button" + many, () => EditPoints(which, q => { q.Button = 0; if (q.Kind != 2) q.Kind = 0; }, null));
            AddItem(m, Mark(mouse && p.Button == 1) + "Right button" + many, () => EditPoints(which, q => { q.Button = 1; if (q.Kind != 2) q.Kind = 0; }, null));
            AddItem(m, Mark(mouse && p.Button == 2) + "Middle button" + many, () => EditPoints(which, q => { q.Button = 2; if (q.Kind != 2) q.Kind = 0; }, null));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, Mark(click && p.Style == 0) + "Single click", () => EditPoints(which, q => { q.Kind = 0; q.Style = 0; }, null));
            AddItem(m, Mark(click && p.Style == 1) + "Double click", () => EditPoints(which, q => { q.Kind = 0; q.Style = 1; }, null));
            AddItem(m, Mark(click && p.Style == 2) + "Hold the button" + (click && p.Style == 2 ? "  (" + Num(p.HoldMs / 1000.0, "0.##") + " s)" : "") + "...", () => AskHold(which, p.HoldMs, 0));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, Mark(p.Kind == 1 && p.Style == 0) + "Press a key" + (p.Kind == 1 ? "  (" + KeyText(p) + ")" : "") + "...", () => AskKey(which, 0));
            if (p.Kind == 1)
            {
                AddItem(m, Mark(p.Style == 1) + "Press it twice", () => EditPoints(which, q => { if (q.Kind == 1) q.Style = 1; }, null));
                AddItem(m, Mark(p.Style == 2) + "Hold the key" + (p.Style == 2 ? "  (" + Num(p.HoldMs / 1000.0, "0.##") + " s)" : "") + "...", () => AskHold(which, p.HoldMs, 1));
            }
            AddItem(m, Mark(p.Kind == 2) + "Drag from here to a spot" + (p.Kind == 2 ? "  (to " + p.X2 + ", " + p.Y2 + ")" : "") + "...", () => AskDrag(row.Index));
            AddItem(m, Mark(p.Kind == 3 && p.Count > 0) + "Scroll down here" + (p.Kind == 3 && p.Count > 0 ? "  (" + p.Count + ")" : "") + "...", () => AskScroll(which, true, p));
            AddItem(m, Mark(p.Kind == 3 && p.Count < 0) + "Scroll up here" + (p.Kind == 3 && p.Count < 0 ? "  (" + -p.Count + ")" : "") + "...", () => AskScroll(which, false, p));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, Mark(p.Kind == 5) + "Type a text" + (p.Kind == 5 ? "  (" + SeqModel.ActionText(p).Substring(5) + ")" : "") + "...", () => AskText(which, p));
            AddItem(m, Mark(p.Kind == 6) + "Play another sequence" + (p.Kind == 6 ? "  (" + p.Text + ")" : "") + "...", () => BeginInvoke(new Action(() => ShowPlayMenu(row, which))));
            m.Show(row, new Point((int)(row.Width - Theme.SF(296)), row.Height));
        }

        static string KeyText(ClickPoint p)
        {
            string mods = MacroStep.ModsText(p.Mods);
            return (mods.Length > 0 ? mods + " + " : "") + (p.Vk > 0 ? Settings.KeyName(p.Vk) : "no key");
        }

        void AskHold(List<int> which, int ms, int kind)
        {
            string t = PromptForm.Ask(this, kind == 1 ? "Hold the key" : "Hold the button", "How many seconds, like 0.5 or 2", Num(ms / 1000.0, "0.##"));
            if (t == null) return;
            double sec;
            if (!double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sec) || sec <= 0)
            { Flash("That isn't a number of seconds"); return; }
            int hold = (int)Math.Round(Math.Max(0.01, Math.Min(600, sec)) * 1000);
            EditPoints(which, q => { if (kind == 1 && q.Kind != 1) return; if (kind == 0) q.Kind = 0; q.Style = 2; q.HoldMs = hold; }, null);
        }

        void AskKey(List<int> which, int style)
        {
            using (var f = new KeyAskForm(which.Count > 1 ? "The " + which.Count + " points will press it." : "The point will press it instead of clicking."))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Vk <= 0) return;
                int vk = f.Vk, mods = f.Mods;
                EditPoints(which, q => { q.Kind = 1; q.Vk = vk; q.Mods = mods; q.Style = style; },
                    "Presses " + (MacroStep.ModsText(mods).Length > 0 ? MacroStep.ModsText(mods) + " + " : "") + Settings.KeyName(vk));
            }
        }

        void AskDrag(int i)
        {
            if (ClickEngine.IsRunning || i < 0 || i >= cfg.Points.Count) return;
            var p = cfg.Points[i];
            Point? end = WithWindowHidden(() => PickOverlay.Pick("Click where the drag ends (it starts at the point).     Esc to cancel", new List<Point> { new Point(p.X, p.Y) }, 0));
            if (!end.HasValue) return;
            EditPoints(new List<int> { i }, q => { q.Kind = 2; q.X2 = end.Value.X; q.Y2 = end.Value.Y; if (q.HoldMs < 80 || q.Style != 2 && q.HoldMs == 500) q.HoldMs = 400; },
                "Drags from " + p.X + ", " + p.Y + " to " + end.Value.X + ", " + end.Value.Y + " (Options: how long it takes)");
        }

        void AskScroll(List<int> which, bool down, ClickPoint p)
        {
            string t = PromptForm.Ask(this, down ? "Scroll down" : "Scroll up", "How many wheel ticks, like 3", (p.Kind == 3 ? Math.Abs(p.Count) : 3).ToString(CultureInfo.CurrentCulture));
            if (t == null) return;
            int n;
            if (!int.TryParse(t.Trim(), out n) || n < 1) { Flash("Type a whole number from 1 to 100"); return; }
            n = Math.Min(100, n);
            EditPoints(which, q => { q.Kind = 3; q.Count = down ? n : -n; }, null);
        }

        void ShowPointTimesMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            var which = PointTargets(row).Where(k => cfg.Points[k].IsGroup == row.P.IsGroup).ToList();
            bool grp = row.P.IsGroup;
            var m = DarkMenu();
            foreach (int n in new[] { 1, 2, 3, 5, 10 })
            {
                int nn = n;
                AddItem(m, Mark(row.P.Times == n) + n + (grp ? (n == 1 ? " time" : " times") + " each round" : (n == 1 ? " time" : " times") + " here"), () => EditPoints(which, q => q.Times = nn, null));
            }
            AddItem(m, Mark(new[] { 1, 2, 3, 5, 10 }.All(n => n != row.P.Times)) + "Other...", () =>
            {
                int max = grp ? 1000 : 100;
                string t = PromptForm.Ask(this, grp ? "Plays of this group" : "Times on this point", "How many times " + (grp ? "the group plays" : "it clicks here") + " each round (1 to " + max + ")", row.P.Times.ToString());
                int n;
                if (t == null) return;
                if (!int.TryParse(t.Trim(), out n) || n < 1) { Flash("Type a whole number from 1 to " + max); return; }
                EditPoints(which, q => q.Times = Math.Min(max, n), null);
            });
            m.Show(row, new Point((int)(row.Width - Theme.SF(192)), row.Height));
        }

        void ShowPointMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            int i = row.Index;
            var which = PointTargets(row);
            var m = DarkMenu();
            if (which.Count > 1)
            {
                int pn = which.Count(k => !cfg.Points[k].IsGroup);
                AddItem(m, "Options for " + pn + " points...", () => OpenPointOptions(row), pn > 0, true);
                AddItem(m, "Set the wait for " + which.Count + " rows...", () => AskWaitMany(which));
                AddItem(m, "Set times for " + which.Count + " rows...", () => AskTimesMany(which));
                AddItem(m, "Make a group of " + pn + " points", () => MakeGroup(which), pn > 0);
                AddItem(m, "Take new pictures of " + pn + " points", () => RetakePictures(which), pn > 0);
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Turn on " + which.Count + " rows", () => EditPoints(which, q => q.Off = false, "Turned on " + which.Count + " rows"));
                AddItem(m, "Turn off " + which.Count + " rows", () => EditPoints(which, q => q.Off = true, "Turned off " + which.Count + " rows"));
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Delete " + which.Count + " rows", () => DeletePoints(which));
            }
            else
            {
                var p = row.P;
                AddItem(m, "Options...", () => OpenPointOptions(row), true, true);
                AddItem(m, "Test this point (plays it once)", () => TestPoint(i));
                AddItem(m, "Play from here", () => PlayFromPoint(i));
                if (!p.Grouped) AddItem(m, "When it plays...", () => BeginInvoke(new Action(() => ShowWhenMenu(row))));
                if (p.HasSpot) AddItem(m, p.Finds ? "Stop following its picture" : "Follow its picture (for buttons that move)", () => ToggleFollow(i));
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Show on screen", () => Marker.Ping(new Point(p.X, p.Y), row.Number.ToString()), p.HasSpot);
                AddItem(m, "Move to a new spot...", () => MovePointSpot(i), p.HasSpot);
                AddItem(m, "Take a new picture", () => RetakePictures(new List<int> { i }), p.HasSpot);
                AddItem(m, "Duplicate", () =>
                {
                    cfg.Points.Insert(i + 1, cfg.Points[i].Clone());
                    RebuildPoints();
                    pointList.ScrollTo(i + 1);
                    CollectSettings(); cfg.Save();
                    Flash("Copied point " + row.Number);
                });
                AddItem(m, "Add a point after this...", () => InsertPointAfter(i));
                m.Items.Add(new ToolStripSeparator());
                if (p.Grouped) AddItem(m, "Take it out of the group", () => TakeOutOfGroup(i));
                else AddItem(m, "Make a group of it", () => MakeGroup(new List<int> { i }));
                AddItem(m, "Move up", () => MovePoints(i, i - 1, row.Parent as ScrollList), i > 0);
                AddItem(m, "Move down", () => MovePoints(i, i + 1, row.Parent as ScrollList), i < cfg.Points.Count - 1);
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Delete", () => DeletePoints(new List<int> { i }));
            }
            m.Show(row, new Point(row.Width - Theme.S(28), row.Height));
        }

        void ShowGroupMenu(PointRow row)
        {
            if (ClickEngine.IsRunning) return;
            int i = row.Index;
            var p = row.P;
            var mem = SeqModel.Members(cfg.Points, i);
            var m = DarkMenu();
            AddItem(m, "Options...", () => OpenPointOptions(row), true, true);
            AddItem(m, "Test this group (plays it once)", () => TestPoint(i), mem.Count > 0);
            AddItem(m, "Play from here", () => PlayFromPoint(i), mem.Count > 0);
            AddItem(m, "When it plays...", () => BeginInvoke(new Action(() => ShowWhenMenu(row))));
            AddItem(m, "How it plays its points...", () => BeginInvoke(new Action(() => ShowPlayModeMenu(row))), mem.Count > 1);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, p.Folded ? "Unfold it" : "Fold it", () => OnPointAction(row, "fold"));
            AddItem(m, "Add points to this group...", () => AddPointsToGroup(i));
            AddItem(m, "Duplicate the group", () => DuplicateGroup(i));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Move up", () => MovePoints(i, i - 1, row.Parent as ScrollList), i > 0);
            AddItem(m, "Move down", () => MovePoints(i, i + 1 + mem.Count, row.Parent as ScrollList), i + mem.Count < cfg.Points.Count - 1);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Ungroup (keep its points)", () => DeletePoints(new List<int> { i }));
            AddItem(m, "Delete the group and its " + mem.Count + (mem.Count == 1 ? " point" : " points"), () =>
            {
                var all = new List<int> { i }; all.AddRange(mem);
                foreach (int k in mem) cfg.Points[k].Grouped = true;
                var keep = cfg.Points.Where((x, k) => !all.Contains(k)).ToList();
                cfg.Points.Clear(); cfg.Points.AddRange(keep);
                SeqModel.Normalize(cfg.Points);
                RebuildPoints(); CollectSettings(); cfg.Save();
                Flash("Deleted the group. Ctrl+Z brings it back.");
            });
            m.Show(row, new Point(row.Width - Theme.S(28), row.Height));
        }

        void AskWaitMany(List<int> which)
        {
            var first = cfg.Points[which[0]];
            string t = PromptForm.Ask(Asker, "Wait after " + which.Count + " rows", "In ms, like 200. For a random wait, a range like 200-500.",
                first.WaitMax > first.ExtraMs ? first.ExtraMs + "-" + first.WaitMax : first.ExtraMs.ToString(CultureInfo.InvariantCulture));
            if (t == null) return;
            var parts = t.Replace(" ", "").Split('-');
            int a, b = 0;
            if (parts.Length < 1 || parts.Length > 2 || !int.TryParse(parts[0], out a) || a < 0 || (parts.Length == 2 && (!int.TryParse(parts[1], out b) || b < a)))
            { Flash("Type a wait like 200, or a range like 200-500"); return; }
            a = Math.Min(3600000, a); b = Math.Min(3600000, b);
            EditPoints(which, q => { q.ExtraMs = a; q.WaitMax = parts.Length == 2 ? b : 0; }, "Set the wait for " + which.Count + " rows");
        }

        void AskTimesMany(List<int> which)
        {
            string t = PromptForm.Ask(Asker, "Times for " + which.Count + " rows", "How many times each point clicks (or each group plays) per round, 1 to 100", cfg.Points[which[0]].Times.ToString(CultureInfo.InvariantCulture));
            int n;
            if (t == null) return;
            if (!int.TryParse(t.Trim(), out n) || n < 1) { Flash("Type a whole number from 1 to 100"); return; }
            EditPoints(which, q => q.Times = Math.Min(q.IsGroup ? 1000 : 100, n), "Set times for " + which.Count + " rows");
        }

        /// <summary>Puts the picked points (not groups) together under a new group row, where the first one was.</summary>
        void MakeGroup(List<int> which)
        {
            if (ClickEngine.IsRunning) return;
            var pts = cfg.Points;
            var rows = which.Where(k => k >= 0 && k < pts.Count && !pts[k].IsGroup).OrderBy(k => k).ToList();
            if (rows.Count == 0) return;
            var moved = rows.Select(k => pts[k]).ToList();
            int firstAt = rows[0];
            var rest = pts.Where((x, k) => !rows.Contains(k)).ToList();
            int at = Math.Min(rest.Count, firstAt);
            // not inside another group: go before it
            while (at > 0 && at < rest.Count && rest[at].Grouped) at--;
            if (at > 0 && at <= rest.Count && at - 1 < rest.Count && rest[at - 1].IsGroup && at < rest.Count && rest[at].Grouped) at--;
            int groups = pts.Count(p => p.IsGroup);
            var head = new ClickPoint { Kind = 4, Name = "Group " + (groups + 1), X = 0, Y = 0 };
            foreach (var p in moved) p.Grouped = true;
            rest.Insert(at, head);
            rest.InsertRange(at + 1, moved);
            pts.Clear(); pts.AddRange(rest);
            SeqModel.Normalize(pts);
            RebuildPoints();
            pointList.ScrollTo(at);
            CollectSettings(); cfg.Save();
            Flash("Made " + head.Name + " with " + moved.Count + (moved.Count == 1 ? " point" : " points") + ". Double-click its name to rename it, or set its plays.");
        }

        void TakeOutOfGroup(int i)
        {
            var pts = cfg.Points;
            int g = SeqModel.GroupOf(pts, i);
            if (g < 0 || g == i) return;
            var mem = SeqModel.Members(pts, g);
            var p = pts[i];
            pts.RemoveAt(i);
            int last = g + mem.Count - 1;   // the group's last point, now that this one is gone
            p.Grouped = false;
            pts.Insert(Math.Min(pts.Count, last + 1), p);
            SeqModel.Normalize(pts);
            RebuildPoints(); CollectSettings(); cfg.Save();
            Flash("Took it out of the group (it now plays right after the group)");
        }

        void AddPointsToGroup(int g)
        {
            if (ClickEngine.IsRunning) return;
            var pics = new List<string>();
            var added = WithWindowHidden(() =>
            {
                var l = PickOverlay.PickMany(PointsOnScreen());
                if (l.Count > 0 && cfg.PointPictures) { System.Threading.Thread.Sleep(120); foreach (var q in l) pics.Add(PointPics.Capture(q)); }
                return l;
            });
            if (added.Count == 0) return;
            int at = g + 1 + SeqModel.Members(cfg.Points, g).Count;
            for (int k = 0; k < added.Count; k++)
                cfg.Points.Insert(at + k, new ClickPoint { X = added[k].X, Y = added[k].Y, Grouped = true, Pic = k < pics.Count ? pics[k] : "" });
            cfg.Points[g].Folded = false;
            RebuildPoints();
            pointList.ScrollTo(at);
            CollectSettings(); cfg.Save();
            Flash("Added " + added.Count + (added.Count == 1 ? " point" : " points") + " to the group");
        }

        void DuplicateGroup(int g)
        {
            var mem = SeqModel.Members(cfg.Points, g);
            var copy = new List<ClickPoint> { cfg.Points[g].Clone() };
            copy[0].Name = (copy[0].Name.Length > 0 ? copy[0].Name : "Group") + " copy";
            if (copy[0].Name.Length > 24) copy[0].Name = copy[0].Name.Substring(0, 24);
            copy.AddRange(mem.Select(k => cfg.Points[k].Clone()));
            cfg.Points.InsertRange(g + 1 + mem.Count, copy);
            RebuildPoints();
            pointList.ScrollTo(g + 1 + mem.Count);
            CollectSettings(); cfg.Save();
            Flash("Copied the group");
        }

        void RetakePictures(List<int> which)
        {
            if (ClickEngine.IsRunning) return;
            var rows = which.Where(k => k >= 0 && k < cfg.Points.Count && cfg.Points[k].HasSpot).ToList();
            if (rows.Count == 0) return;
            var ids = WithWindowHidden(() =>
            {
                if (bigMap != null && !bigMap.IsDisposed && bigMap.Visible) { bigMap.Hide(); Application.DoEvents(); System.Threading.Thread.Sleep(150); }
                try { return rows.Select(k => PointPics.Capture(new Point(cfg.Points[k].X, cfg.Points[k].Y))).ToList(); }
                finally { if (bigMap != null && !bigMap.IsDisposed) bigMap.Show(); }
            });
            for (int k = 0; k < rows.Count; k++) if (ids[k].Length > 0) cfg.Points[rows[k]].Pic = ids[k];
            RebuildPoints(); CollectSettings(); cfg.Save();
            Flash(rows.Count == 1 ? "Took a new picture of the spot" : "Took new pictures of " + rows.Count + " points");
        }

        void TestPoint(int i)
        {
            if (ClickEngine.IsRunning || recording || i < 0 || i >= cfg.Points.Count) return;
            if (segMode.SelectedIndex != 2) segMode.SelectedIndex = 2;
            seqTestOverride = i;
            startedFromButton = true;
            Flash(cfg.Points[i].IsGroup ? "Testing the group once" : "Testing point " + SeqPointNo(i) + " once");
            StartClicking(1000);
        }

        void PlayFromPoint(int i)
        {
            if (ClickEngine.IsRunning || recording || i < 0 || i >= cfg.Points.Count) return;
            if (segMode.SelectedIndex != 2) segMode.SelectedIndex = 2;
            seqStartOverride = i;
            startedFromButton = true;
            Flash("Playing from " + (cfg.Points[i].IsGroup ? "the group" : "point " + SeqPointNo(i)));
            StartClicking(1000);
        }

        void MovePointSpot(int i)
        {
            if (ClickEngine.IsRunning || i < 0 || i >= cfg.Points.Count) return;
            string pic = "";
            Point? p = WithWindowHidden(() =>
            {
                var r = PickOverlay.Pick("Click the new spot for point " + SeqPointNo(i) + ".     Esc to cancel", PointsOnScreen(), SpotSlot(i));
                if (r.HasValue && cfg.PointPictures && cfg.Points[i].Pic.Length > 0) { System.Threading.Thread.Sleep(120); pic = PointPics.Capture(r.Value); }
                return r;
            });
            if (!p.HasValue) return;
            cfg.Points[i].X = p.Value.X;
            cfg.Points[i].Y = p.Value.Y;
            if (pic.Length > 0) cfg.Points[i].Pic = pic;
            RebuildPoints();
            Marker.Ping(p.Value, SeqPointNo(i).ToString());
            Flash("Moved point " + SeqPointNo(i));
            CollectSettings(); cfg.Save();
        }

        void InsertPointAfter(int i)
        {
            if (ClickEngine.IsRunning) return;
            string pic = "";
            Point? p = WithWindowHidden(() =>
            {
                var r = PickOverlay.Pick("Click the spot for the new point.     Esc to cancel", PointsOnScreen(), -1);
                if (r.HasValue && cfg.PointPictures) { System.Threading.Thread.Sleep(120); pic = PointPics.Capture(r.Value); }
                return r;
            });
            if (!p.HasValue) return;
            var src = cfg.Points[i];
            cfg.Points.Insert(i + 1, new ClickPoint { X = p.Value.X, Y = p.Value.Y, Grouped = src.Grouped || src.IsGroup, Pic = pic });
            RebuildPoints();
            pointList.ScrollTo(i + 1);
            Marker.Ping(p.Value, SeqPointNo(i + 1).ToString());
            Flash("Added point " + SeqPointNo(i + 1));
            CollectSettings(); cfg.Save();
        }

        // ---------------- keys ----------------

        /// <summary>Sequence keys (the tab or the big editor): undo, redo, group, select all, delete, copy and paste a code.</summary>
        bool SeqKey(Keys k, ScrollList list)
        {
            if (k == (Keys.Control | Keys.Z)) { UndoSeq(); return true; }
            if (k == (Keys.Control | Keys.Y) || k == (Keys.Control | Keys.Shift | Keys.Z)) { RedoSeq(); return true; }
            if (k == (Keys.Control | Keys.A)) { list.SelectAll(); return true; }
            if (k == Keys.Delete && list.SelectedCount > 0) { DeletePoints(list.Selected.ToList()); return true; }
            if (k == (Keys.Control | Keys.G) && list.SelectedCount > 0) { MakeGroup(list.Selected.ToList()); return true; }
            if (k == (Keys.Control | Keys.Shift | Keys.C)) { CopySeqCode(); return true; }
            if (k == (Keys.Control | Keys.V) && SeqCodeOnClipboard()) { PasteSeqCode(false); return true; }
            return false;
        }

        // ---------------- undo ----------------

        readonly List<string> seqUndo = new List<string>(), seqRedo = new List<string>();
        string seqLastText;
        List<ClickPoint> seqLastList;
        string seqLastName;
        int seqLastPush, seqLastCheck;

        /// <summary>
        /// Watches the points for changes (every few ticks) and keeps the earlier versions. Quick changes in a row
        /// (holding a + button) count as one. Loading a session or switching sequences starts over.
        /// </summary>
        void TrackSeqUndo()
        {
            if (seqPicker == null) return;
            if (!ReferenceEquals(cfg.Points, seqLastList) || cfg.SeqName != seqLastName)
            {
                seqLastList = cfg.Points; seqLastName = cfg.SeqName;
                seqLastText = SeqUndoText();
                seqUndo.Clear(); seqRedo.Clear();
                UpdateSeqButtons();
                return;
            }
            int now = Environment.TickCount;
            if (now - seqLastCheck < 250) return;
            if (bigMap != null && !bigMap.IsDisposed && (bigMap.Map.Dragging || bigMap.Beat.Grid.Dragging)) return;
            if (stage != null && stage.Dragging) return;
            seqLastCheck = now;
            string text = SeqUndoText();
            if (text == seqLastText) return;
            if (!(seqUndo.Count > 0 && now - seqLastPush < 700))
            {
                seqUndo.Add(seqLastText);
                if (seqUndo.Count > 100) seqUndo.RemoveAt(0);
            }
            seqLastPush = now;
            seqRedo.Clear();
            seqLastText = text;
            UpdateSeqButtons();
        }

        void UndoSeq()
        {
            TrackNow();
            if (ClickEngine.IsRunning || seqUndo.Count == 0) { if (seqUndo.Count == 0) Flash("Nothing to undo"); return; }
            seqRedo.Add(seqLastText);
            string t = seqUndo[seqUndo.Count - 1];
            seqUndo.RemoveAt(seqUndo.Count - 1);
            ApplySeqText(t);
            Flash("Undone");
        }

        void RedoSeq()
        {
            TrackNow();
            if (ClickEngine.IsRunning || seqRedo.Count == 0) { if (seqRedo.Count == 0) Flash("Nothing to redo"); return; }
            seqUndo.Add(seqLastText);
            string t = seqRedo[seqRedo.Count - 1];
            seqRedo.RemoveAt(seqRedo.Count - 1);
            ApplySeqText(t);
            Flash("Redone");
        }

        /// <summary>Takes in a change made just now (before undo looks at the list).</summary>
        void TrackNow() { seqLastCheck = 0; seqLastPush = 0; TrackSeqUndo(); }

        /// <summary>What undo keeps: how it plays on the grid (its key isn't part of it), and the points.</summary>
        string SeqUndoText() { var m = cfg.SeqMore.Clone(); m.Key = 0; return m.Save() + "\n" + Settings.PointsText(cfg.Points); }

        void ApplySeqText(string text)
        {
            int nl = text.IndexOf('\n'), key = cfg.SeqMore.Key;
            var pts = Settings.ParsePoints(text.Substring(nl + 1));
            cfg.SeqMore = SeqMore.Parse(text.Substring(0, nl));
            cfg.SeqMore.Key = key;
            ShowOrder(); ShowSpeed();
            cfg.Points.Clear();
            cfg.Points.AddRange(pts);
            seqLastText = SeqUndoText();
            RebuildPoints();
            CollectSettings();
            cfg.Save();
        }

        void UpdateSeqButtons()
        {
            if (btnSeqUndo == null) return;
            bool run = ClickEngine.IsRunning;
            btnSeqUndo.Locked = run || seqUndo.Count == 0;
            btnSeqRedo.Locked = run || seqRedo.Count == 0;
            if (bigMap != null && !bigMap.IsDisposed)
            {
                bigMap.BtnUndo.Locked = btnSeqUndo.Locked;
                bigMap.BtnRedo.Locked = btnSeqRedo.Locked;
                bigMap.BtnAdd.Locked = run || recording;
                bigMap.BtnRecord.Locked = run || (recording && !recPoints);
                bigMap.BtnRecord.Text = btnRecPts.Text; bigMap.BtnRecord.Icon = btnRecPts.Icon; bigMap.BtnRecord.Danger = btnRecPts.Danger;
                bigMap.BtnShow.Locked = run || recording;
                bigMap.BtnMore.Locked = run || recording;
                bigMap.Timeline.Locked = run;
                bigMap.Map.Editable = !run;
                foreach (var b in new[] { bigMap.BtnUndo, bigMap.BtnRedo, bigMap.BtnAdd, bigMap.BtnRecord, bigMap.BtnShow }) b.Invalidate();
                foreach (Control r in bigMap.List.Rows) ((SkControl)r).Locked = run || recording;
            }
        }

        // ---------------- the library of sequences ----------------

        List<string> AllSeqNames()
        {
            var l = cfg.SeqLib.Select(q => q.Name).ToList();
            l.Add(cfg.SeqName);
            return l.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        void ShowSeqLibrary(Control at)
        {
            if (ClickEngine.IsRunning || recording) return;
            var m = DarkMenu();
            var entries = cfg.SeqLib.Select((q, k) => new { Name = q.Name, Count = SeqModel.PointCount(q.Points), Lib = k, Key = q.More.Key })
                .Concat(new[] { new { Name = cfg.SeqName, Count = SeqModel.PointCount(cfg.Points), Lib = -1, Key = cfg.SeqMore.Key } })
                .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var e in entries)
            {
                int lib = e.Lib;
                AddItem(m, Mark(lib < 0) + e.Name + "   (" + e.Count + (e.Count == 1 ? " point)" : " points)") + (e.Key != 0 ? "   key " + Settings.KeyName(e.Key) : ""), () => { if (lib >= 0) SwitchSeq(lib); }, true, lib < 0);
            }
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "New empty sequence...", () => NewSeq(false), cfg.SeqLib.Count < 50);
            AddItem(m, "Save a copy as...", () => NewSeq(true), cfg.SeqLib.Count < 50);
            AddItem(m, cfg.SeqMore.Key == 0 ? "Give it a key (plays it once, any time)..." : "Change its key (" + Settings.KeyName(cfg.SeqMore.Key) + ")...", () => AskComboKey(cfg.SeqName));
            if (cfg.SeqMore.Key != 0) AddItem(m, "Take its key away", () => DropComboKey(cfg.SeqName));
            AddItem(m, "Rename this sequence...", RenameSeq);
            AddItem(m, "Delete this sequence", DeleteSeq, cfg.SeqLib.Count > 0);
            m.Show(at, new Point(0, at.Height));
        }

        /// <summary>A sequence by its name, for points that play another one. The one you're editing counts too.</summary>
        SavedSeq FindSeq(string name)
        {
            if (name == cfg.SeqName) return new SavedSeq { Name = cfg.SeqName, Points = cfg.Points, GapMs = cfg.SeqGapMs, Order = cfg.SeqOrder, Speed = cfg.SeqSpeed, More = cfg.SeqMore };
            return cfg.SeqLib.FirstOrDefault(q => q.Name == name);
        }

        SavedSeq CurrentSeq()
        {
            return new SavedSeq { Name = cfg.SeqName, Points = cfg.Points.Select(p => p.Clone()).ToList(), GapMs = cfg.SeqGapMs, Order = cfg.SeqOrder, Speed = cfg.SeqSpeed, More = cfg.SeqMore.Clone() };
        }

        void LoadSeq(SavedSeq q)
        {
            cfg.SeqName = q.Name;
            cfg.Points = q.Points.Select(p => p.Clone()).ToList();
            cfg.SeqGapMs = q.GapMs;
            cfg.SeqOrder = q.Order;
            cfg.SeqShuffle = q.Order == 1;
            cfg.SeqSpeed = q.Speed;
            cfg.SeqMore = q.More.Clone();
            ApplySequenceSettings();
            RebuildPoints();
            CollectSettings();
            cfg.Save();
        }

        void SwitchSeq(int lib)
        {
            if (lib < 0 || lib >= cfg.SeqLib.Count) return;
            var target = cfg.SeqLib[lib];
            cfg.SeqLib[lib] = CurrentSeq();
            LoadSeq(target);
            Flash("Using \"" + target.Name + "\": " + SeqModel.PointCount(cfg.Points) + " points");
        }

        string UniqueSeqName(string want)
        {
            var names = new HashSet<string>(AllSeqNames(), StringComparer.CurrentCultureIgnoreCase);
            if (!names.Contains(want)) return want;
            for (int k = 2; ; k++) { string n = want + " " + k; if (n.Length > 24) n = n.Substring(n.Length - 24); if (!names.Contains(n)) return n; }
        }

        string AskSeqName(string title, string initial)
        {
            string name = PromptForm.Ask(this, title, "A short name, like Farm, Sell loop or Boss", initial);
            if (name == null) return null;
            name = name.Trim().Replace("|", " ").Replace("~", " ");
            if (name.Length == 0) return null;
            return name.Length > 24 ? name.Substring(0, 24) : name;
        }

        void NewSeq(bool copy)
        {
            string name = AskSeqName(copy ? "Save a copy" : "New sequence", UniqueSeqName(copy ? cfg.SeqName + " copy" : "Sequence " + (cfg.SeqLib.Count + 2)));
            if (name == null) return;
            name = UniqueSeqName(name);
            cfg.SeqLib.Add(CurrentSeq());
            var q = copy ? CurrentSeq() : new SavedSeq { GapMs = cfg.SeqGapMs, Order = cfg.SeqOrder, Speed = cfg.SeqSpeed };
            q.Name = name;
            q.More.Key = 0;   // the key stays with the first one
            LoadSeq(q);
            Flash(copy ? "Saved a copy: \"" + name + "\". You're editing the copy now." : "New sequence \"" + name + "\". Add points to it.");
        }

        void RenameSeq()
        {
            string name = AskSeqName("Rename sequence", cfg.SeqName);
            if (name == null || name == cfg.SeqName) return;
            if (cfg.SeqLib.Any(q => string.Equals(q.Name, name, StringComparison.CurrentCultureIgnoreCase))) { Flash("There's already a sequence called \"" + name + "\""); return; }
            foreach (var p in cfg.SeqLib.SelectMany(q => q.Points)) if (p.Kind == 6 && p.Text == cfg.SeqName) p.Text = name;   // the points that play it
            cfg.SeqName = name;
            seqLastName = name;   // a new name isn't a new sequence: keep its undo
            CollectSettings(); cfg.Save();
            UpdatePointsInfo();
        }

        void DeleteSeq()
        {
            if (cfg.SeqLib.Count == 0) return;
            var ok = MessageBox.Show(this, "Delete the sequence \"" + cfg.SeqName + "\" and its " + SeqModel.PointCount(cfg.Points) + " points?", AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ok != DialogResult.Yes) return;
            string gone = cfg.SeqName;
            var next = cfg.SeqLib.OrderBy(q => q.Name, StringComparer.CurrentCultureIgnoreCase).First();
            cfg.SeqLib.Remove(next);
            LoadSeq(next);
            Flash("Deleted \"" + gone + "\". Using \"" + next.Name + "\" now.");
        }

        // ---------------- more: code, macro, groups, pictures, clear ----------------

        void ShowSeqMoreMenu(Control at)
        {
            if (ClickEngine.IsRunning || recording) return;
            var m = DarkMenu();
            bool any = cfg.Points.Count > 0, code = SeqCodeOnClipboard();
            AddItem(m, "Ready-made sequences...", ShowRecipes, true, true);
            AddItem(m, "Edit on the screen", OpenStage);
            AddItem(m, "Show all points (flash them in order)", StartShowAll, cfg.Points.Any(p => p.HasSpot));
            AddItem(m, "Rehearse (no clicks)", Rehearse, any);
            AddItem(m, "Report of the last run...", ShowSeqReport, ClickEngine.SeqStats.Count > 0);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Add a grid, line or circle...", AddShape);
            AddItem(m, "Add a key to press...", AddKeyPoint);
            AddItem(m, "Add a text to type...", AddTextPoint);
            AddItem(m, "Add another sequence...", () => BeginInvoke(new Action(() => ShowAddPlayMenu(at))));
            AddItem(m, "Arrange points...", () => BeginInvoke(new Action(() => ShowArrangeMenu(at))), cfg.Points.Any(p => p.HasSpot));
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Copy sequence code", CopySeqCode, any);
            AddItem(m, "Paste code: add to the end", () => PasteSeqCode(false), code);
            AddItem(m, "Paste code: as a new sequence", () => PasteSeqCode(true), code && cfg.SeqLib.Count < 50);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Turn into a macro (Macro tab)", SeqToMacroSlot, SeqModel.PointCount(cfg.Points) > 0);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Make a group of the picked points", () => MakeGroup(pointList.Selected.ToList()), pointList.SelectedCount > 0);
            bool anyGroup = cfg.Points.Any(p => p.IsGroup);
            AddItem(m, "Fold every group", () => FoldAllGroups(true), anyGroup);
            AddItem(m, "Unfold every group", () => FoldAllGroups(false), anyGroup);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Take new pictures of every point", () => RetakePictures(Enumerable.Range(0, cfg.Points.Count).ToList()), cfg.Points.Any(p => p.HasSpot));
            AddItem(m, Mark(cfg.PointPictures) + "Take a picture of new points", () =>
            {
                cfg.PointPictures = !cfg.PointPictures; cfg.Save();
                Flash(cfg.PointPictures ? "New points get a small picture of their spot" : "New points won't get a picture");
            });
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Clear all points", ClearPoints, any);
            m.Show(at, new Point(at.Width - Theme.S(220), at.Height));
        }

        void FoldAllGroups(bool fold)
        {
            foreach (var p in cfg.Points) if (p.IsGroup) p.Folded = fold;
            RelayoutPointLists();
            cfg.Save();
        }

        static bool SeqCodeOnClipboard()
        {
            try { return Clipboard.ContainsText() && SeqCode.Has(Clipboard.GetText()); } catch { return false; }
        }

        void CopySeqCode()
        {
            if (cfg.Points.Count == 0) return;
            try
            {
                Clipboard.SetText(SeqCode.Make(cfg.SeqName, cfg.Points, cfg.SeqGapMs, cfg.SeqOrder, cfg.SeqSpeed, cfg.SeqMore));
                Flash("Sequence code copied (" + SeqModel.PointCount(cfg.Points) + " points, with their pictures). Paste it anywhere.");
            }
            catch (Exception ex) { Flash("Couldn't copy: " + ex.Message); }
        }

        void PasteSeqCode(bool asNew)
        {
            if (ClickEngine.IsRunning || recording) return;
            string text = null;
            try { if (Clipboard.ContainsText()) text = Clipboard.GetText(); } catch { }
            SavedSeq q;
            if (!SeqCode.TryRead(text, out q)) { Flash("No sequence code on the clipboard. Copy one first (... > Copy sequence code)."); return; }
            if (asNew)
            {
                cfg.SeqLib.Add(CurrentSeq());
                q.Name = UniqueSeqName(string.IsNullOrEmpty(q.Name) ? "Pasted" : q.Name);
                LoadSeq(q);
                Flash("Pasted \"" + q.Name + "\" as a new sequence (" + SeqModel.PointCount(q.Points) + " points)");
                return;
            }
            int room = 500 - cfg.Points.Count;
            if (room <= 0) { Flash("That's the limit (500 rows)"); return; }
            var add = q.Points.Take(room).ToList();
            cfg.Points.AddRange(add);
            SeqModel.Normalize(cfg.Points);
            RebuildPoints();
            pointList.ScrollToEnd();
            CollectSettings(); cfg.Save();
            Flash("Pasted " + SeqModel.PointCount(add) + " points at the end");
        }

        /// <summary>Copies the sequence into the first empty macro as steps that do the same, and opens it.</summary>
        void SeqToMacroSlot()
        {
            int k = -1;
            for (int j = 0; j < Settings.SlotCount && k < 0; j++) if (cfg.Slots[j].Count == 0) k = j;
            if (k < 0) { Flash("Every macro has steps. Clear one in the Macro tab first."); return; }
            List<string> notes;
            var steps = SeqToMacro.Convert(cfg.Points, cfg.SeqGapMs, IntervalMs(), cfg.Double, out notes, 0, cfg.SeqMore, cfg.SeqSpeed);
            if (steps.Count == 0) { Flash("Nothing to turn into a macro: every point is off"); return; }
            if (steps.Count > 500) { Flash("That makes " + steps.Count + " steps, more than a macro holds (500)"); return; }
            cfg.Slots[k].Clear();
            cfg.Slots[k].AddRange(steps);
            string name = cfg.SeqName + " (seq)";
            cfg.SlotNames[k] = name.Length > 24 ? name.Substring(0, 24) : name;
            if (cfg.SeqOrder == 1 && !OnBeat) notes.Add("Shuffle isn't copied: the macro plays in order");
            cfg.Save();
            SelectSlot(k);
            SelectTab(TabKeys);
            Flash("Made " + cfg.SlotNames[k] + " (" + steps.Count + " steps) from the sequence" + (notes.Count > 0 ? ". " + string.Join(". ", notes) : ""));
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
        /// on one spot are a double click, a long press is a hold, a press that moved far is a drag. The gap
        /// to the next click, minus the normal click speed, becomes the point's wait.
        /// </summary>
        public static List<ClickPoint> PointsFromClicks(List<MacroRecorder.Ev> evs, double intervalMs)
        {
            var clicks = new List<int[]>();   // x, y, button, down time, up time, up x, up y
            var open = new Dictionary<int, MacroRecorder.Ev>();
            foreach (var e in evs)
            {
                if (!e.Mouse || e.Wheel != 0 || e.Vk > 2) continue;
                if (e.Down) { open[e.Vk] = e; continue; }
                MacroRecorder.Ev d;
                if (!open.TryGetValue(e.Vk, out d)) continue;
                open.Remove(e.Vk);
                clicks.Add(new[] { d.X, d.Y, e.Vk, d.T, e.T, e.X, e.Y });
            }
            clicks.Sort((a, b) => a[3].CompareTo(b[3]));
            var pts = new List<ClickPoint>();
            int lastUp = 0;
            foreach (var c in clicks)
            {
                var last = pts.Count > 0 ? pts[pts.Count - 1] : null;
                if (last != null && last.Kind == 0 && last.Style == 0 && last.Button == c[2] && c[3] - lastUp <= 350
                    && Math.Abs(last.X - c[0]) <= 6 && Math.Abs(last.Y - c[1]) <= 6)
                {
                    last.Style = 1;   // a second quick click on the same spot
                    lastUp = c[4];
                    continue;
                }
                if (last != null) last.ExtraMs = Math.Max(0, Round10(c[3] - lastUp - intervalMs));
                var p = new ClickPoint { X = c[0], Y = c[1], Button = c[2] };
                int dur = c[4] - c[3];
                bool moved = Math.Abs(c[5] - c[0]) + Math.Abs(c[6] - c[1]) > 24 && (c[5] != 0 || c[6] != 0);
                if (moved) { p.Kind = 2; p.X2 = c[5]; p.Y2 = c[6]; p.HoldMs = Math.Max(80, Round10(dur)); }
                else if (dur >= 300) { p.Style = 2; p.HoldMs = Round10(dur); }
                pts.Add(p);
                lastUp = c[4];
            }
            return pts;
        }
    }
}
