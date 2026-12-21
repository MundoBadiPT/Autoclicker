using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Click mode's extras in the Click tab: an area to click in, rhythms, a key instead of a click, a color to watch,
    // the Start key held to run, and the live speed at the top. Their settings are cfg.Click.
    partial class MainForm
    {
        Segmented segAreaPath, segRhythm, segWatch, segStartKey;
        Stepper stepAreaStep, stepRhythmA, stepRhythmB, stepWatchTol;
        TextLabel lblAreaStep, lblRhythmA, lblRhythmB, lblClickKey, lblWatchHex, lblWatchTol, lblStartKey, lblDouble;
        PillButton btnClickKey, btnWatchPick;
        Panel watchSwatch;
        Card cardWhen;
        const int WhenFold = 64;      // its bit in cfg.ClickFolds: set = open
        int lastMouseButton;          // the button under the Key choice (Find image still clicks with it)

        static readonly string[] AreaPathNames = { "Random", "Rows", "Zigzag", "Spiral" };

        void BuildClickExtras()
        {
            // ----- area: how the spots follow each other
            segAreaPath = cardPos.Add(new Segmented(AreaPathNames)
            {
                FontPx = 11.5f,
                Tooltips = new[] { "A new random spot in the area every time", "Row by row, from the top left, then again", "Row by row, back and forth", "From the middle outwards, then again" }
            }, 16, 162, 270, 32);
            lblAreaStep = cardPos.Add(new TextLabel { Text = "Every", Align = StringAlignment.Far, Color = Theme.Muted }, 290, 162, 44, 32);
            stepAreaStep = cardPos.Add(new Stepper { Decimals = 0, Suffix = " px" }, 340, 162, 116, 32);
            stepAreaStep.FontPx = 12.5f;
            stepAreaStep.SetRange(ClickExtras.MinStep, ClickExtras.MaxStep);
            stepAreaStep.StepFn = v => v < 20 ? 1 : v < 100 ? 5 : 25;
            tips.SetToolTip(stepAreaStep, "How far apart the spots are");
            segAreaPath.Changed += (s, e) => ClickExtra(x => x.AreaPath = segAreaPath.SelectedIndex, true);
            stepAreaStep.ValueChanged += (s, e) => ClickExtra(x => x.AreaStep = (int)stepAreaStep.Value, false);

            // ----- rhythm: how the speed changes while it runs
            segRhythm = cardSpeed.Add(new Segmented("Steady", "Bursts", "Warm up", "Waves")
            {
                FontPx = 11.5f,
                Tooltips = new[] { "The same speed all the time", "Some clicks, a rest, and again", "Starts slow and gets faster until it's at your speed", "Gets faster and slower, over and over" }
            }, 16, 150, 440, 32);
            stepRhythmA = cardSpeed.Add(new Stepper(), 16, 190, 130, 32);
            lblRhythmA = cardSpeed.Add(new TextLabel { Color = Theme.Muted, Align = StringAlignment.Center, TextFont = Theme.F(12f) }, 148, 190, 118, 32);
            stepRhythmB = cardSpeed.Add(new Stepper(), 268, 190, 130, 32);
            lblRhythmB = cardSpeed.Add(new TextLabel { Color = Theme.Muted, Align = StringAlignment.Near, TextFont = Theme.F(12f) }, 406, 190, 56, 32);
            segRhythm.Changed += (s, e) => { ClickExtra(x => x.Rhythm = segRhythm.SelectedIndex, false); ShowRhythm(); };
            stepRhythmA.ValueChanged += (s, e) => ClickExtra(x =>
            {
                if (x.Rhythm == 1) x.BurstClicks = (int)stepRhythmA.Value;
                else if (x.Rhythm == 2) x.WarmFrom = stepRhythmA.Value;
                else if (x.Rhythm == 3) x.WaveLow = stepRhythmA.Value;
            }, false);
            stepRhythmB.ValueChanged += (s, e) => ClickExtra(x =>
            {
                if (x.Rhythm == 1) x.BurstRest = stepRhythmB.Value;
                else if (x.Rhythm == 2) x.WarmSec = stepRhythmB.Value;
                else if (x.Rhythm == 3) x.WaveSec = stepRhythmB.Value;
            }, false);

            // ----- a key instead of a click
            lblClickKey = cardOpt.Add(new TextLabel { Text = "Key it presses" }, 16, 150, 210, 32);
            btnClickKey = cardOpt.Add(new PillButton { Text = "Choose a key", Icon = "keyboard", FontPx = 12f }, 236, 150, 220, 32);
            tips.SetToolTip(btnClickKey, "The key to press over and over, with Ctrl, Shift or Alt if you like");
            btnClickKey.Pressed += (s, e) => AskClickKey();
            segButton.Tooltips = new[] { null, null, null, "Presses a key instead of clicking" };
            segButton.Changed += (s, e) =>
            {
                bool key = segButton.SelectedIndex == 3;
                if (!key) lastMouseButton = segButton.SelectedIndex;
                if (applying || cfg.Click.KeyOn == key) { ShowClickKey(); return; }
                ClickExtra(x => x.KeyOn = key, true);
                ShowClickKey();
                if (key && cfg.Click.KeyVk == 0) BeginInvoke(new Action(AskClickKey));
            };

            // ----- only when a color shows
            segWatch = cardWhen.Add(new Segmented("Always", "Color is there", "Color appears", "Color is gone")
            {
                FontPx = 11.5f,
                Tooltips = new[] { "Clicks all the time", "Clicks as long as a spot on screen has your color", "Clicks once every time the color shows up: a very fast reaction", "Clicks as long as the color isn't there" }
            }, 16, 38, 440, 32);
            watchSwatch = cardWhen.Add(new Panel(), 16, 80, 32, 32);
            lblWatchHex = cardWhen.Add(new TextLabel { TextFont = Theme.F(12f, true), Align = StringAlignment.Near }, 56, 80, 148, 32);
            btnWatchPick = cardWhen.Add(new PillButton { Text = "Pick it", Icon = "crosshair", FontPx = 12f }, 208, 80, 110, 32);
            tips.SetToolTip(btnWatchPick, "Click the spot to watch, while it shows the color you're waiting for");
            btnWatchPick.Pressed += (s, e) => PickWatch();
            lblWatchTol = cardWhen.Add(new TextLabel { Text = "\u00b1", Color = Theme.Muted, Align = StringAlignment.Center }, 320, 80, 20, 32);
            stepWatchTol = cardWhen.Add(new Stepper { Decimals = 0, StepFn = v => 5 }, 342, 80, 114, 32);
            stepWatchTol.FontPx = 12.5f;
            stepWatchTol.SetRange(0, 255);
            tips.SetToolTip(stepWatchTol, "How different a color may be and still count as the same (0 = exactly the same)");
            stepWatchTol.ValueChanged += (s, e) => ClickExtra(x => x.WatchTol = (int)stepWatchTol.Value, false);
            segWatch.Changed += (s, e) =>
            {
                if (applying) { ShowWatch(); return; }
                bool first = cfg.Click.Watch == 0 && cfg.Click.WatchX == 0 && cfg.Click.WatchY == 0;
                ClickExtra(x => x.Watch = segWatch.SelectedIndex, true);
                ShowWatch();
                if (first && segWatch.SelectedIndex > 0) BeginInvoke(new Action(PickWatch));
            };

            // ----- the Start key
            lblStartKey = cardTimer.Add(new TextLabel { Text = "Start key" }, 16, 236, 210, 32);
            segStartKey = cardTimer.Add(new Segmented("Press", "Hold")
            {
                Tooltips = new[] { "Press it to start, press it again to stop", "Runs only while you hold the key down. Let go and it stops." }
            }, 236, 236, 220, 32);
            segStartKey.Changed += (s, e) => ClickExtra(x => x.HoldKey = segStartKey.SelectedIndex == 1, false);

            cardWhen.Folded = (cfg.ClickFolds & WhenFold) == 0;   // folded unless you opened it
            cardWhen.FoldChanged += (s, e) =>
            {
                cfg.ClickFolds = cardWhen.Folded ? cfg.ClickFolds & ~WhenFold : cfg.ClickFolds | WhenFold;
                cfg.Save();
                LayoutClickPage();
            };
        }

        /// <summary>A change to one of these settings: keep it, and refresh what the tab says.</summary>
        void ClickExtra(Action<ClickExtras> change, bool layout)
        {
            if (applying) return;
            change(cfg.Click);
            cfg.Save();
            if (layout) LayoutClickPage();
            UpdateSpeedHint();
            UpdatePositionUi();
        }

        /// <summary>Shows cfg.Click in the controls.</summary>
        void ApplyClickExtras()
        {
            if (segWatch == null) return;
            var x = cfg.Click;
            bool was = applying;
            applying = true;
            if (cfg.Mode < 2) segClick.SelectedIndex = cfg.Mode == 1 ? (x.AreaOn ? 2 : 1) : 0;   // setting it clears NoPick, so not in the other modes
            segAreaPath.SelectedIndex = x.AreaPath;
            stepAreaStep.Value = x.AreaStep;
            lastMouseButton = cfg.Button;
            segButton.SelectedIndex = x.KeyOn ? 3 : cfg.Button;
            segRhythm.SelectedIndex = x.Rhythm;
            segWatch.SelectedIndex = x.Watch;
            stepWatchTol.Value = x.WatchTol;
            segStartKey.SelectedIndex = x.HoldKey ? 1 : 0;
            applying = was;
            ShowRhythm();
            ShowClickKey();
            ShowWatch();
        }

        /// <summary>It clicks somewhere in a box (Fixed spot mode, with the Area tile).</summary>
        bool AreaMode { get { return segMode.SelectedIndex == 1 && cfg.Click.AreaOn; } }
        /// <summary>Click mode itself: your mouse, a spot or an area.</summary>
        bool PlainClicks { get { return segMode.SelectedIndex < 2; } }

        /// <summary>Follow mouse, Fixed spot or Area was picked.</summary>
        void PickClickTile(int tile)
        {
            if (applying) return;
            bool area = tile == 2;
            if (tile > 0 && cfg.Click.AreaOn != area) { cfg.Click.AreaOn = area; cfg.Save(); }
            int mode = tile == 0 ? 0 : 1;
            if (segMode.SelectedIndex != mode) segMode.SelectedIndex = mode;
            LayoutClickPage();
            UpdatePositionUi();
            UpdateSpeedHint();
            if (area && !cfg.Click.HasArea && Visible) BeginInvoke(new Action(PickClickArea));
        }

        void PickClickArea()
        {
            if (ClickEngine.IsRunning || picking) return;
            Rectangle? r = WithWindowHidden(() =>
            {
                Bitmap crop;
                var got = PickOverlay.PickRegion("Drag a box around the area to click in.     Esc to cancel", false, out crop);
                if (crop != null) crop.Dispose();
                return got;
            });
            if (!r.HasValue) { if (!cfg.Click.HasArea) segClick.SelectedIndex = 1; return; }
            cfg.Click.AreaOn = true;
            cfg.Click.Area = r.Value;
            SetSpot(new Point(r.Value.X + r.Value.Width / 2, r.Value.Y + r.Value.Height / 2));   // its middle: what older versions click
            segClick.SelectedIndex = 2;
            CollectSettings(); cfg.Save();
            Flash("Clicks inside " + r.Value.Width + " x " + r.Value.Height + " pixels now. Dry run shows the first spots.", 4500);
        }

        void ShowRhythm()
        {
            var x = cfg.Click;
            bool was = applying;
            applying = true;
            Action<Stepper, int, double, double, Func<double, double>, double> set = (st, dec, min, max, step, v) =>
            {
                st.Decimals = dec; st.SetRange(min, max); st.StepFn = step; st.Value = v;
            };
            Func<double, double> rate = v => v < 1 ? 0.1 : v < 20 ? 1 : 5, secs = v => v < 2 ? 0.1 : v < 20 ? 1 : 10;
            if (x.Rhythm == 1) { set(stepRhythmA, 0, 1, 10000, v => v < 20 ? 1 : v < 100 ? 5 : 50, x.BurstClicks); set(stepRhythmB, 1, 0.1, 3600, secs, x.BurstRest); }
            else if (x.Rhythm == 2) { set(stepRhythmA, 1, 0.1, 200, rate, x.WarmFrom); set(stepRhythmB, 0, 1, 3600, v => v < 20 ? 1 : 10, x.WarmSec); }
            else if (x.Rhythm == 3) { set(stepRhythmA, 1, 0.1, 200, rate, x.WaveLow); set(stepRhythmB, 0, 2, 3600, v => v < 20 ? 1 : 10, x.WaveSec); }
            lblRhythmA.Text = new[] { "", "clicks, then rest", "a second, then", "a second at the" }[x.Rhythm];
            lblRhythmB.Text = new[] { "", "seconds", "s to full", "s waves" }[x.Rhythm];
            string[][] tip = { null, new[] { "How many clicks in one burst", "How long it rests after a burst" }, new[] { "The speed it starts with", "How long it takes to reach your speed" },
                               new[] { "The slowest speed of a wave (the fastest is your speed)", "How long one wave takes, from slow to fast to slow" } };
            if (tip[x.Rhythm] != null) { tips.SetToolTip(stepRhythmA, tip[x.Rhythm][0]); tips.SetToolTip(stepRhythmB, tip[x.Rhythm][1]); }
            lblRhythmA.Text = x.Rhythm == 3 ? "a second at least," : lblRhythmA.Text;
            applying = was;
            LayoutClickPage();
        }

        void ShowClickKey()
        {
            bool key = segButton.SelectedIndex == 3;
            lblClickKey.Visible = btnClickKey.Visible = key;
            cardOpt.OpenHeight = key ? 192 : 152;
            btnClickKey.Text = cfg.Click.KeyVk > 0 ? ClickKeyText() : "Choose a key";
            btnClickKey.Primary = key && cfg.Click.KeyVk == 0;
            btnClickKey.Invalidate();
            if (lblDouble != null) { lblDouble.Text = key ? "Press it twice" : "Double click"; lblDouble.Invalidate(); }
            LayoutClickPage();
        }

        string ClickKeyText()
        {
            string mods = MacroStep.ModsText(cfg.Click.KeyMods);
            return (mods.Length > 0 ? mods + " + " : "") + Settings.KeyName(cfg.Click.KeyVk);
        }

        void AskClickKey()
        {
            if (ClickEngine.IsRunning) return;
            using (var f = new KeyAskForm("Click mode will press it over and over."))
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.Vk <= 0)
                {
                    if (cfg.Click.KeyVk == 0) segButton.SelectedIndex = lastMouseButton;   // no key: back to clicking
                    return;
                }
                if (f.Vk == cfg.HkStart || f.Vk == cfg.HkPause) { Flash(Settings.KeyName(f.Vk) + " starts, stops or pauses the run, so it can't be the key to press"); if (cfg.Click.KeyVk == 0) segButton.SelectedIndex = lastMouseButton; return; }
                int vk = f.Vk, mods = f.Mods;
                ClickExtra(x => { x.KeyVk = vk; x.KeyMods = mods; }, false);
                ShowClickKey();
            }
        }

        void ShowWatch()
        {
            var x = cfg.Click;
            bool on = segWatch.SelectedIndex > 0;
            foreach (var c in new Control[] { watchSwatch, lblWatchHex, btnWatchPick, lblWatchTol, stepWatchTol }) c.Visible = on;
            watchSwatch.BackColor = Color.FromArgb(255, Color.FromArgb(x.WatchColor));
            lblWatchHex.Text = "#" + x.WatchColor.ToString("X6", CultureInfo.InvariantCulture) + "  at " + x.WatchX + ", " + x.WatchY;
            lblWatchHex.Invalidate();
            cardWhen.OpenHeight = on ? 128 : 86;
            LayoutClickPage();
        }

        /// <summary>Click the spot to watch: its color now is the one to wait for.</summary>
        void PickWatch()
        {
            if (ClickEngine.IsRunning || picking) return;
            int color = -1;
            Point? p = WithWindowHidden(() =>
            {
                var at = PickOverlay.Pick("Click the spot to watch, while it shows the color.     Esc to cancel");
                if (at.HasValue) { System.Threading.Thread.Sleep(120); color = ClickEngine.ReadPixel(at.Value.X, at.Value.Y); }
                return at;
            });
            if (!p.HasValue || color < 0)
            {
                if (cfg.Click.WatchX == 0 && cfg.Click.WatchY == 0) segWatch.SelectedIndex = 0;   // nothing picked yet: off again
                return;
            }
            ClickExtra(x => { x.WatchX = p.Value.X; x.WatchY = p.Value.Y; x.WatchColor = color; if (x.Watch == 0) x.Watch = 1; }, false);
            applying = true; segWatch.SelectedIndex = cfg.Click.Watch; applying = false;
            ShowWatch();
            Marker.Ping(p.Value);
        }

        /// <summary>Its part of LayoutClickPage: places the rhythm rows under the speed hint. Gives the Speed card's height.</summary>
        float LayoutRhythm(float y, Action<Control, float, float> put)
        {
            if (segRhythm == null) return y;
            bool show = PlainClicks, more = show && cfg.Click.Rhythm > 0;
            segRhythm.Visible = show;
            foreach (var c in new Control[] { stepRhythmA, lblRhythmA, stepRhythmB, lblRhythmB }) c.Visible = more;
            if (!show) return y;
            put(segRhythm, y, 32);
            y += 32;
            if (more)
            {
                y += 8;
                foreach (var c in new Control[] { stepRhythmA, lblRhythmA, stepRhythmB, lblRhythmB }) put(c, y, 32);
                y += 32;
            }
            return y + 16;
        }

        float LayoutArea()
        {
            if (segAreaPath == null) return 166;
            bool area = AreaMode;
            segAreaPath.Visible = area;
            lblAreaStep.Visible = stepAreaStep.Visible = area && cfg.Click.AreaPath > 0;
            return area ? 208 : 166;
        }

        void LockClickExtras(bool run)
        {
            if (segWatch == null) return;
            foreach (var c in new SkControl[] { segAreaPath, stepAreaStep, segRhythm, stepRhythmA, stepRhythmB, btnClickKey, segWatch, btnWatchPick, stepWatchTol, segStartKey }) c.Locked = run;
        }

        // ----- what the tab says about them

        /// <summary>"640 x 300 area, random spots".</summary>
        string AreaText()
        {
            var r = cfg.Click.Area;
            if (!cfg.Click.HasArea) return "No area yet";
            return r.Width + " x " + r.Height + " area, " + new[] { "random spots", "row by row", "zigzag", "spiral" }[cfg.Click.AreaPath];
        }

        /// <summary>", in bursts of 10 with 1 s rest" for the sentence at the top ("" = steady).</summary>
        string RhythmText()
        {
            var x = cfg.Click;
            if (x.Watch == 2) return "";   // the color sets the pace
            switch (x.Rhythm)
            {
                case 1: return ", in **bursts of " + x.BurstClicks + "** with " + Num(x.BurstRest, "0.#") + " s rest";
                case 2: return ", **warming up** from " + Num(x.WarmFrom, "0.#") + " a second in " + Num(x.WarmSec, "0") + " s";
                case 3: return ", in **waves** down to " + Num(x.WaveLow, "0.#") + " a second";
            }
            return "";
        }

        string WatchText()
        {
            switch (cfg.Click.Watch)
            {
                case 1: return ", **while the color is there**";
                case 2: return ", **once each time the color appears**";
                case 3: return ", **while the color is gone**";
            }
            return "";
        }

        /// <summary>What's wrong with these settings (null = nothing), checked when a run starts.</summary>
        string ClickProblem()
        {
            if (AreaMode && !cfg.Click.HasArea) return "Draw the area to click in first (Pick area)";
            if (cfg.Click.KeyOn && cfg.Click.KeyVk == 0) return "Choose the key to press first (Click style)";
            return null;
        }

        /// <summary>The first spots of the area, in order, for the dry run and the pins.</summary>
        List<Point> AreaSpots(int max)
        {
            var x = cfg.Click;
            var l = new List<Point>();
            if (!x.HasArea) return l;
            var path = new AreaPath(x.Area.Size, x.AreaPath, x.AreaStep);
            var r = new Random(7);
            int n = path.Count == 0 ? Math.Min(max, 25) : Math.Min(max, path.Count);
            for (int k = 0; k < n; k++) l.Add(path.Spot(x.Area, k, r));
            return l;
        }

        // ----- the Start key held down

        bool holdRun;        // this run lives as long as the Start key is down
        int holdGone;        // updates in a row that the key looked up

        void HoldKeyDown()
        {
            StartClicking(0);
            holdRun = ClickEngine.IsRunning;
            holdGone = 0;
        }

        /// <summary>The Start key came up (from the hook), or a run it started should have ended by now (from the timer).</summary>
        void CheckHoldKey(bool released)
        {
            if (!holdRun) return;
            if (!ClickEngine.IsRunning) { holdRun = false; return; }
            if (!released)
            {
                // the hook can miss the key coming up (lock screen, an admin window): look at the key itself
                holdGone = Native.KeyDown(cfg.HkStart) ? 0 : holdGone + 1;
                if (holdGone < 5) return;
            }
            holdRun = false;
            ClickEngine.Stop();
            Tick();
        }

        // ----- the live speed

        const int LiveEvery = 250, LiveKeep = 80;   // a sample every 250 ms, 20 seconds of them
        readonly List<float> liveRates = new List<float>();
        readonly Queue<long[]> liveCounts = new Queue<long[]>();
        int liveTick;

        /// <summary>While Click mode runs, the top of the Click tab shows the real clicks a second.</summary>
        void UpdateClickLive(bool running, int wait)
        {
            if (startSummary == null) return;
            bool on = running && wait == 0 && !runMacro && !runIsTest && PlainClicks;
            if (!on)
            {
                if (startSummary.Live != null) { startSummary.Live = null; startSummary.Invalidate(); }
                liveRates.Clear(); liveCounts.Clear();
                return;
            }
            int now = Environment.TickCount;
            if (liveCounts.Count > 0 && now - liveTick < LiveEvery) return;
            liveTick = now;
            long n = ClickEngine.Clicks;
            liveCounts.Enqueue(new[] { (long)now, n });
            while (liveCounts.Count > 9) liveCounts.Dequeue();      // the last two seconds
            var old = liveCounts.Peek();
            double ms = now - old[0];
            if (ms < LiveEvery - 50) return;
            float rate = (float)((n - old[1]) * 1000.0 / ms);
            liveRates.Add(rate);
            if (liveRates.Count > LiveKeep) liveRates.RemoveAt(0);
            double run = ClickEngine.RunMs / 1000.0;
            double set = 1000.0 / IntervalMs(), low = IntervalMaxMs() > 0 ? 1000.0 / IntervalMaxMs() : set;
            var live = new StartSummary.LiveSpeed { Rates = liveRates.ToArray(), Top = (float)set, Unit = cfg.Click.KeyOn ? "presses" : "clicks" };
            live.Now = Num(rate, rate < 10 ? "0.#" : "0");
            if (cfg.Click.Watch == 2) { set = 0; live.Top = 0; }
            string asked = low < set ? Num(low, "0.#") + " to " + Num(set, "0.#") : Num(set, "0.#");
            live.Line = cfg.Click.Watch == 2 ? "Once each time the color appears" : "Set to " + asked + "  ·  " + Num(run > 0.5 ? n / run : rate, "0.#") + " on average";
            if (pages[TabClick].Visible || startSummary.Live == null) { startSummary.Live = live; startSummary.Invalidate(); }
        }
    }
}
