using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    /// <summary>
    /// Things that happen by themselves: the stuck watchdog (rescue macro), macros that start on a trigger,
    /// laptop battery care, miss snapshots ("what it saw"), and the click heat map. Plus playing any macro from
    /// the tray, and "Where is this picture used?".
    /// </summary>
    partial class MainForm
    {
        // ---------------- play a macro from the tray (or a trigger) ----------------

        /// <param name="why">Shown after it starts, like "Started from the tray".</param>
        void PlaySlotFromAnywhere(int k, string why)
        {
            if (k < 0 || k >= Settings.SlotCount) return;
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first"); return; }
            if (cfg.Slots[k].Count == 0) { Flash("\"" + cfg.SlotNames[k] + "\" has no steps yet"); return; }
            slotOverride = k;
            startAlone = true;
            StartClicking(0);
            if (ClickEngine.IsRunning)
            {
                Log.Info("Played \"" + cfg.SlotNames[k] + "\": " + why);
                if (!Visible || NotInFront) TrayNote("Playing \"" + cfg.SlotNames[k] + "\"", why + ". " + Settings.KeyName(cfg.HkStart) + " stops it.");
                else Flash("Playing \"" + cfg.SlotNames[k] + "\". " + why + ".");
            }
        }

        // ---------------- every second, from Tick ----------------

        int autoTick;

        void AutoTick(bool running)
        {
            if (Environment.TickCount - autoTick < 1000) return;
            autoTick = Environment.TickCount;
            try { CheckBattery(running); } catch (Exception ex) { Log.Error(ex, "battery check"); }
            try { CheckStuck(running); } catch (Exception ex) { Log.Error(ex, "stuck watchdog"); }
            try { CheckTriggers(running); } catch (Exception ex) { Log.Error(ex, "triggers"); }
            try { GalleryTick(running); } catch (Exception ex) { Log.Error(ex, "gallery"); }
            string miss = ClickEngine.LastMiss;
            if (miss != null)
            {
                ClickEngine.LastMiss = null;
                lastMissWhat = miss;
                Flash("Didn't find \"" + miss + "\" in time. Saved what it saw: Image tab, the picture's menu, What it saw", 5000);
            }
            string drifted = ClickEngine.LastDrift;
            if (drifted != null && miss == null)
            {
                ClickEngine.LastDrift = null;
                Flash("\"" + drifted + "\" looks a bit different lately. Its menu on the Image tab can give it the new look.", 5000);
            }
            if (heat != null && pages[TabStats].Visible && (running || heatStale)) { heat.SetSpots(ClickEngine.ClickSpots()); heatStale = running; }
        }
        string lastMissWhat;
        bool heatStale = true;

        // ---------------- laptop battery ----------------

        bool batteryPaused;

        void CheckBattery(bool running)
        {
            var ps = SystemInformation.PowerStatus;
            if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 || ps.BatteryChargeStatus == BatteryChargeStatus.Unknown) return;
            bool unplugged = ps.PowerLineStatus == PowerLineStatus.Offline;
            if (!running) { batteryPaused = false; return; }
            int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
            if (cfg.LowBatteryStop && unplugged && pct <= 10)
            {
                ClickEngine.Stop();
                Log.Info("Stopped: battery low (" + pct + "%)");
                Note("Battery low", "The battery is at " + pct + "%, so the run stopped.");
                return;
            }
            if (unplugged && cfg.OnBattery == 2)
            {
                ClickEngine.Stop();
                Log.Info("Stopped: the charger was unplugged");
                Note("Charger unplugged", "The run stopped (Settings > Automatic > On battery).");
            }
            else if (unplugged && cfg.OnBattery == 1 && !ClickEngine.Paused && !batteryPaused)
            {
                ClickEngine.Paused = true;
                batteryPaused = true;
                Log.Info("Paused: the charger was unplugged");
                Note("Charger unplugged", "The run is paused until you plug it back in.");
            }
            else if (!unplugged && batteryPaused)
            {
                batteryPaused = false;
                if (ClickEngine.Paused) ClickEngine.Paused = false;
                Log.Info("Resumed: plugged in again");
                Flash("Plugged in again: the run goes on");
            }
        }

        void Note(string title, string text)
        {
            if (!Visible || NotInFront) TrayNote(title, text);
            else Flash(text, 5000);
        }

        // ---------------- stuck watchdog: nothing changes on screen, play a rescue macro, then go on ----------------

        byte[] stuckLast;
        int stuckSince, stuckScanTick, rescueResume = -2, rescueCount, rescueWindow;
        volatile bool stuckBusy;
        volatile byte[] stuckFresh;
        bool rescuePending, rescueRunning, rescueOnceNext;
        const int StuckScanMs = 5000;

        void CheckStuck(bool running)
        {
            if (rescuePending && !running)
            {
                rescuePending = false;
                rescueRunning = true;
                rescueOnceNext = true;
                slotOverride = cfg.StuckSlot;
                startAlone = true;
                StartClicking(0);
                if (!ClickEngine.IsRunning) { rescueRunning = false; rescueOnceNext = false; }
                return;
            }
            if (rescueRunning)
            {
                if (running) return;
                rescueRunning = false;
                stuckLast = null;
                if (lastEnd == EndReason.User || lastEnd == EndReason.Failsafe) { rescueResume = -2; return; }   // you stopped it
                int back = rescueResume;
                rescueResume = -2;
                if (back == -2) return;
                Log.Info("Rescue done, going on");
                if (back >= 0) slotOverride = back;
                startAlone = true;
                StartClicking(0);
                return;
            }
            if (!running || !cfg.StuckOn || runIsTest || playOn || cfg.StuckSlot < 0 || cfg.StuckSlot >= Settings.SlotCount || cfg.Slots[cfg.StuckSlot].Count == 0)
            {
                stuckLast = null;
                return;
            }
            if (ClickEngine.Paused || ClickEngine.MsUntilStart > 0) { stuckSince = Environment.TickCount; return; }   // a pause isn't being stuck
            var fresh = stuckFresh;
            if (fresh != null)
            {
                stuckFresh = null;
                if (stuckLast == null || Changed(stuckLast, fresh)) { stuckLast = fresh; stuckSince = Environment.TickCount; }
                else if (Environment.TickCount - stuckSince >= cfg.StuckMin * 60000) StuckRescue();
            }
            if (!stuckBusy && Environment.TickCount - stuckScanTick >= StuckScanMs)
            {
                stuckScanTick = Environment.TickCount;
                stuckBusy = true;
                var where = Screen.FromPoint(Cursor.Position).Bounds;
                var self = ClickEngine.Exclude;   // our own window (its numbers change while it runs)
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { stuckFresh = Thumb(where, self); }
                    catch { }
                    finally { stuckBusy = false; }
                });
            }
        }

        /// <summary>A 64×36 gray copy of part of the screen (enough to see if anything moves).</summary>
        static byte[] Thumb(Rectangle r, Rectangle hide)
        {
            const int w = 64, h = 36;
            using (var big = new Bitmap(r.Width, r.Height))
            using (var small = new Bitmap(w, h))
            {
                using (var g = Graphics.FromImage(big))
                {
                    g.CopyFromScreen(r.X, r.Y, 0, 0, r.Size, CopyPixelOperation.SourceCopy);
                    if (!hide.IsEmpty) { hide.Offset(-r.X, -r.Y); g.FillRectangle(Brushes.Black, hide); }
                }
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                    g.DrawImage(big, 0, 0, w, h);
                }
                var px = new byte[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = small.GetPixel(x, y);
                        px[y * w + x] = (byte)((c.R * 3 + c.G * 6 + c.B) / 10);
                    }
                return px;
            }
        }

        /// <summary>Did more than 0.5% of the little picture change (by more than a shade)?</summary>
        static bool Changed(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return true;
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 12 && ++n > a.Length / 200) return true;
            return false;
        }

        void StuckRescue()
        {
            if (Environment.TickCount - rescueWindow > 30 * 60000) { rescueWindow = Environment.TickCount; rescueCount = 0; }
            string name = cfg.SlotNames[cfg.StuckSlot];
            if (++rescueCount > 3)
            {
                Log.Info("Stuck again after 3 rescues in 30 min: stopping");
                ClickEngine.Stop();
                Note("Still stuck", "\"" + name + "\" ran 3 times in 30 minutes and the screen still doesn't change, so the run stopped.");
                return;
            }
            Log.Info("Stuck: the screen hasn't changed for " + cfg.StuckMin + " min, playing \"" + name + "\"");
            Note("Nothing changed for " + cfg.StuckMin + " min", "Playing \"" + name + "\", then the run goes on.");
            rescueResume = runMacro && runSlot >= 0 ? runSlot : -1;
            rescuePending = true;
            stuckLast = null;
            ClickEngine.Stop();
        }

        // ---------------- macros that start by themselves ----------------

        readonly bool[] trigWas = new bool[Settings.SlotCount], trigSeen = new bool[Settings.SlotCount];
        readonly bool[] trigPic = new bool[Settings.SlotCount];
        int trigTick;
        volatile bool trigScanBusy;

        void CheckTriggers(bool running)
        {
            if (Environment.TickCount - trigTick < 2000) return;
            trigTick = Environment.TickCount;
            var pics = new List<KeyValuePair<int, Template>>();
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                var t = cfg.SlotTrigs[k];
                if (t.IsNone || cfg.Slots[k].Count == 0) { trigSeen[k] = false; continue; }
                bool now = false;
                if (t.Kind == 1) now = WinFind.Find(t.Value.Trim()) != IntPtr.Zero;
                else if (t.Kind == 2)
                {
                    now = trigPic[k];
                    var tp = targets.FirstOrDefault(x => string.Equals(x.Name, t.Value, StringComparison.OrdinalIgnoreCase));
                    if (tp != null) pics.Add(new KeyValuePair<int, Template>(k, tp));
                }
                else if (t.Kind == 3)
                {
                    TimeSpan at;
                    if (TryParseTime(t.Value, out at)) { var d = DateTime.Now.TimeOfDay; now = d >= at && d < at + TimeSpan.FromMinutes(1); }
                }
                bool rise = now && !trigWas[k] && trigSeen[k];
                trigWas[k] = now;
                trigSeen[k] = true;   // the first look only notes how things are (a game that's already open doesn't count)
                if (rise && !running && !recording && !playOn && capturing == null && stepCap == null && !rescueRunning && !rescuePending)
                {
                    running = true;
                    PlaySlotFromAnywhere(k, "Started by itself: " + t.Text().Substring(0, 1).ToLowerInvariant() + t.Text().Substring(1));
                }
            }
            // pictures are looked for in the background, the answer is used next time
            if (pics.Count > 0 && !trigScanBusy && !running)
            {
                trigScanBusy = true;
                var ex = ClickEngine.Exclude;
                int level = cfg.ImgLevel;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        using (var f = new ImageFinder())
                            foreach (var kv in pics)
                            {
                                Point c; Template w;
                                bool hit = false;
                                try { hit = f.Find(new[] { kv.Value }, SystemInformation.VirtualScreen, level, ex, out c, out w); } catch { }
                                trigPic[kv.Key] = hit;
                            }
                    }
                    finally { trigScanBusy = false; }
                });
            }
        }

        // ---------------- Macro tab > Playback: "Starts by itself" ----------------

        Segmented segTrig;
        PillButton btnTrigValue;
        bool showingTrig;

        void BuildTriggerRow(Card opt, int y)
        {
            opt.Add(new TextLabel { Text = "THIS MACRO STARTS BY ITSELF", TextFont = Theme.F(10.5f, true), Color = Theme.Faint }, 16, y, 300, 22);
            segTrig = opt.Add(new Segmented("Off", "Window", "Picture", "Time") { FontPx = 11.5f }, 16, y + 26, 250, 32);
            btnTrigValue = opt.Add(new PillButton { Text = "", FontPx = 11.5f }, 276, y + 26, 180, 32);
            segTrig.Tooltips = new[] { "It only starts when you start it", "When a window opens (like Roblox)", "When a picture shows up on screen", "Every day at a time" };
            tips.SetToolTip(segTrig, "Starts this macro by itself. It starts once each time it happens: the window has to close, or the picture go away, before it starts again. Never while something else runs.");
            tips.SetToolTip(btnTrigValue, "Which window, picture or time");
            segTrig.Changed += (s, e) =>
            {
                if (showingTrig) return;
                var t = cfg.SlotTrigs[cfg.CurSlot];
                if (segTrig.SelectedIndex == t.Kind) return;
                t.Kind = segTrig.SelectedIndex;
                t.Value = "";
                trigSeen[cfg.CurSlot] = false;
                cfg.Save();
                ShowTrigger();
                if (t.Kind != 0) BeginInvoke(new Action(EditTriggerValue));
            };
            btnTrigValue.Pressed += (s, e) => EditTriggerValue();
        }

        void ShowTrigger()
        {
            if (segTrig == null) return;
            var t = cfg.SlotTrigs[cfg.CurSlot];
            showingTrig = true;
            segTrig.SelectedIndex = t.Kind;
            showingTrig = false;
            // (not hidden when Off: unfolding the card shows every control again)
            btnTrigValue.Text = t.Kind == 0 ? "You start it yourself"
                              : string.IsNullOrWhiteSpace(t.Value) ? (t.Kind == 1 ? "Pick a window..." : t.Kind == 2 ? "Pick a picture..." : "Pick a time...")
                              : t.Kind == 3 ? "Every day " + t.Value : t.Value;
            btnTrigValue.Invalidate();
            segTrig.Locked = ClickEngine.IsRunning;
            btnTrigValue.Locked = ClickEngine.IsRunning || t.Kind == 0;
        }

        void EditTriggerValue()
        {
            if (ClickEngine.IsRunning) return;
            int slot = cfg.CurSlot;
            var t = cfg.SlotTrigs[slot];
            Action<string> set = v =>
            {
                t.Value = (v ?? "").Trim();
                trigSeen[slot] = false;
                cfg.Save();
                ShowTrigger();
                if (!t.IsNone) Flash("\"" + cfg.SlotNames[slot] + "\" starts by itself: " + t.Text().Substring(0, 1).ToLowerInvariant() + t.Text().Substring(1));
            };
            if (t.Kind == 3)
            {
                string v = PromptForm.Ask(this, "Start every day at", "A time like 18:00", string.IsNullOrEmpty(t.Value) ? "18:00" : t.Value);
                if (v == null) return;
                TimeSpan at;
                if (!TryParseTime(v, out at)) { Flash("Type a time like 18:00"); return; }
                set(at.Hours.ToString("00") + ":" + at.Minutes.ToString("00"));
                return;
            }
            var m = DarkMenu();
            if (t.Kind == 1)
            {
                var wins = WinFind.List().GroupBy(w => w.Title).Select(gr => gr.First()).Take(25).ToList();
                if (wins.Count == 0) m.Items.Add(new ToolStripMenuItem("No other windows are open") { Enabled = false });
                foreach (var w in wins)
                {
                    var ww = w;
                    string title = w.Title.Length > 60 ? w.Title.Substring(0, 57) + "..." : w.Title;
                    AddItem(m, title + (w.App.Length > 0 ? "   (" + w.App + ")" : ""), () => set(ww.Title.Length <= 60 ? ww.Title : ww.App));
                }
                m.Items.Add(new ToolStripSeparator());
                AddItem(m, "Type a name...", () => { string v = PromptForm.Ask(this, "Start when this window opens", "Part of its title, or its program name", t.Value); if (v != null) set(v); });
            }
            else
            {
                RefreshTargets();
                var list = targets.Where(x => !Template.IsHidden(x.Group)).Take(40).ToList();
                if (list.Count == 0) m.Items.Add(new ToolStripMenuItem("No pictures yet: capture one in the Image tab") { Enabled = false });
                foreach (var p in list) { var pp = p; AddItem(m, p.Name, () => set(pp.Name), true, string.Equals(p.Name, t.Value, StringComparison.OrdinalIgnoreCase)); }
            }
            m.Show(btnTrigValue, new Point(0, btnTrigValue.Height));
        }

        // ---------------- Settings > Automatic ----------------

        ToggleSwitch tglStuck, tglMiss, tglLowBattery;
        Stepper stepStuck;
        PillButton btnStuckSlot, btnMisses;
        Segmented segBattery;
        const int AutoCardH = 262;

        void BuildAutomaticCard(Control pg, int y)
        {
            var c = At(pg, new Card { Title = "AUTOMATIC" }, 0, y, 472, AutoCardH, Theme.Bg);
            c.Add(new InfoLabel { Title = "If the screen stops changing", Sub = "Plays a rescue macro, then the run goes on." }, 16, 34, 380, 40);
            tglStuck = c.Add(new ToggleSwitch(), 412, 42, 44, 24);
            c.Add(new TextLabel { Text = "After", TextFont = Theme.F(12.5f), Color = Theme.Muted }, 16, 80, 50, 30);
            stepStuck = c.Add(new Stepper { Suffix = " min" }, 66, 78, 120, 32);
            c.Add(new TextLabel { Text = "play", TextFont = Theme.F(12.5f), Color = Theme.Muted }, 196, 80, 40, 30);
            btnStuckSlot = c.Add(new PillButton { Text = "Pick a macro...", FontPx = 12f }, 236, 78, 220, 32);
            stepStuck.Decimals = 0;
            stepStuck.SetRange(1, 120);
            stepStuck.StepFn = v => v < 10 ? 1 : 5;
            tips.SetToolTip(tglStuck, "For disconnects, popups and freezes: when nothing on your screen changes for that long during a run, it stops, plays your rescue macro once (like clicking Reconnect), then starts the run again. 3 rescues in 30 minutes and it stops for good.");
            tglStuck.Changed += (s, e) => { if (applying) return; cfg.StuckOn = tglStuck.Checked; cfg.Save(); SyncAutomaticUi(); if (cfg.StuckOn && cfg.StuckSlot < 0) PickStuckSlot(); };
            stepStuck.ValueChanged += (s, e) => { if (applying) return; cfg.StuckMin = (int)stepStuck.Value; cfg.Save(); };
            btnStuckSlot.Pressed += (s, e) => PickStuckSlot();

            c.Add(new InfoLabel { Title = "Save what it saw on a miss", Sub = "When a picture isn't found in time." }, 16, 122, 260, 40);
            btnMisses = c.Add(new PillButton { Text = "See them", Icon = "image", FontPx = 12f }, 290, 126, 110, 32);
            tglMiss = c.Add(new ToggleSwitch(), 412, 130, 44, 24);
            tips.SetToolTip(tglMiss, "Keeps the last 30 screen shots in the Misses folder, so you can see why a picture wasn't found and capture a fresh one from it.");
            tglMiss.Changed += (s, e) => { if (applying) return; cfg.MissShots = tglMiss.Checked; cfg.Save(); };
            btnMisses.Pressed += (s, e) => ShowMisses(null);

            c.Add(new InfoLabel { Title = "On battery power", Sub = "When the laptop is unplugged." }, 16, 166, 200, 40);
            segBattery = c.Add(new Segmented("Keep going", "Pause", "Stop") { FontPx = 11.5f }, 226, 170, 230, 32);
            tips.SetToolTip(segBattery, "Pause: the run waits until you plug the charger back in, then goes on by itself.");
            segBattery.Changed += (s, e) => { if (applying) return; cfg.OnBattery = segBattery.SelectedIndex; cfg.Save(); };
            c.Add(new InfoLabel { Title = "Stop when the battery is low", Sub = "At 10% the run stops." }, 16, 210, 380, 40);
            tglLowBattery = c.Add(new ToggleSwitch(), 412, 218, 44, 24);
            tglLowBattery.Changed += (s, e) => { if (applying) return; cfg.LowBatteryStop = tglLowBattery.Checked; cfg.Save(); };
        }

        void ApplyAutomaticUi()
        {
            if (tglStuck == null) return;
            bool was = applying;
            applying = true;
            tglStuck.Checked = cfg.StuckOn;
            stepStuck.Value = cfg.StuckMin;
            tglMiss.Checked = cfg.MissShots;
            segBattery.SelectedIndex = cfg.OnBattery;
            tglLowBattery.Checked = cfg.LowBatteryStop;
            applying = was;
            SyncAutomaticUi();
        }

        void SyncAutomaticUi()
        {
            if (btnStuckSlot == null) return;
            bool ok = cfg.StuckSlot >= 0 && cfg.StuckSlot < Settings.SlotCount;
            btnStuckSlot.Text = ok ? cfg.SlotNames[cfg.StuckSlot] : "Pick a macro...";
            btnStuckSlot.Invalidate();
            stepStuck.Locked = btnStuckSlot.Locked = !cfg.StuckOn;
        }

        void PickStuckSlot()
        {
            var m = DarkMenu();
            var used = Enumerable.Range(0, Settings.SlotCount).Where(k => cfg.Slots[k].Count > 0).ToList();
            if (used.Count == 0) m.Items.Add(new ToolStripMenuItem("No macros with steps yet") { Enabled = false });
            foreach (int k in used)
            {
                int kk = k;
                AddItem(m, cfg.SlotNames[k] + "   (" + cfg.Slots[k].Count + " steps)", () =>
                {
                    cfg.StuckSlot = kk; cfg.Save(); SyncAutomaticUi();
                    Flash("If nothing changes on screen for " + cfg.StuckMin + " min, \"" + cfg.SlotNames[kk] + "\" plays once, then the run goes on");
                }, true, cfg.StuckSlot == k);
            }
            m.Show(btnStuckSlot, new Point(0, btnStuckSlot.Height));
        }

        // ---------------- what it saw (miss snapshots) and capturing a fresh picture from one ----------------

        void ShowMisses(string prefer)
        {
            if (ClickEngine.IsRunning) { Flash("Stop the run first"); return; }
            using (var f = new MissesForm(prefer ?? lastMissWhat) { TopMost = TopMost })
            {
                string file = null, what = null;
                f.Recapture += (p, w) => { file = p; what = w; };
                f.ShowDialog(this);
                if (file != null) BeginInvoke(new Action(() => RecaptureFrom(file, what)));
            }
        }

        void RecaptureFrom(string file, string what)
        {
            Bitmap img = null, crop = null;
            try
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read)) using (var b = new Bitmap(fs)) img = new Bitmap(b);
                var origin = MissesForm.OriginOf(file);
                Rectangle? r = WithWindowHidden(() => PickOverlay.PickRegionOn(img, origin, "Drag a box around the new look of the picture.     Esc to cancel", out crop));
                if (!r.HasValue || crop == null) return;
                var names = (what ?? "").Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).ToList();
                RefreshTargets();
                var known = names.Select(n => targets.FirstOrDefault(t => string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase))).Where(t => t != null).ToList();
                var m = DarkMenu();
                var keep = crop;
                crop = null;   // the menu owns it now: gone with it, after what you picked
                m.Disposed += (s, e) => { if (IsHandleCreated) BeginInvoke(new Action(keep.Dispose)); else keep.Dispose(); };
                foreach (var t in known)
                {
                    var tt = t;
                    AddItem(m, "Replace \"" + t.Name + "\" with it", () => ReplacePicture(tt, keep), true, known.Count == 1);
                }
                string dir = known.Count > 0 ? Path.GetDirectoryName(known[0].Path) : AddFolder();   // next to the picture it missed
                AddItem(m, "Save it as a new picture", () => SaveNewPicture(keep, dir));
                SelectTab(TabImage);
                m.Show(this, PointToClient(Cursor.Position));
            }
            catch (Exception ex) { Flash("Couldn't open that snapshot: " + ex.Message); }
            finally { if (img != null) img.Dispose(); if (crop != null) crop.Dispose(); }
        }

        void ReplacePicture(Template t, Bitmap crop)
        {
            try
            {
                if (crop.Width == 1 && crop.Height == 1) { Flash("Drag a box (a single pixel is a color, not a picture)"); return; }
                string path = t.Path;
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    // keep its name: a .jpg or .bmp becomes a .png of the same name
                    string png = Path.ChangeExtension(path, ".png");
                    try { File.Delete(path); } catch { }
                    path = png;
                }
                crop.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                RefreshTargets();
                Flash("\"" + t.Name + "\" now has its new look. Its settings and macro steps are kept.");
                Log.Info("Picture recaptured from a miss snapshot: " + t.Name);
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
            finally { crop.Dispose(); }
        }

        void SaveNewPicture(Bitmap crop, string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                int n = 1;
                while (File.Exists(Path.Combine(dir, "Target " + n + ".png")) || targets.Any(t => string.Equals(t.Name, "Target " + n, StringComparison.OrdinalIgnoreCase))) n++;
                crop.Save(Path.Combine(dir, "Target " + n + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                cfg.SetImgOn("Target " + n, false);   // for your macro steps: Find image doesn't start clicking it by itself
                cfg.Save();
                RefreshTargets();
                Flash("Saved \"Target " + n + "\" next to the picture it missed. It's off in Find image; rename it or turn it on in its menu.");
            }
            catch (Exception ex) { Flash("Couldn't save the picture: " + ex.Message); }
            finally { crop.Dispose(); }
        }

        // ---------------- where a picture is used ----------------

        /// <summary>Every place a picture is used: macro steps (slot, step), Find image, the stop picture, triggers.</summary>
        List<Tuple<string, Action>> PictureUses(string name)
        {
            var list = new List<Tuple<string, Action>>();
            string q = "\"" + name + "\"";
            for (int k = 0; k < Settings.SlotCount; k++)
            {
                var steps = cfg.Slots[k];
                for (int i = 0; i < steps.Count; i++)
                {
                    var st = steps[i];
                    bool hit = (st.UsesPictures && (string.Equals(st.Text, name, StringComparison.OrdinalIgnoreCase) || st.Pictures().Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase))))
                            || (Logic.IsLogic(st.Kind) && (st.Text ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) continue;
                    int kk = k, ii = i;
                    list.Add(Tuple.Create<string, Action>(cfg.SlotNames[k] + ", step " + (i + 1) + ":  " + StepText.Describe(st, j => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, j))]), () =>
                    {
                        SelectTab(TabKeys);
                        if (cfg.CurSlot != kk) SelectSlot(kk);
                        if (cfg.CurSlot == kk && ii < cfg.Steps.Count) { stepList.ScrollTo(ii); stepList.SetSelection(new List<int> { ii }); }
                    }));
                }
            }
            if (cfg.IsImgOn(name)) list.Add(Tuple.Create<string, Action>("Find image (it's turned on)", () => SelectTab(TabImage)));
            if (string.Equals(cfg.StopImg, name, StringComparison.OrdinalIgnoreCase) && cfg.StopImgOn) list.Add(Tuple.Create<string, Action>("Click tab: stops the run when it appears", () => SelectTab(TabClick)));
            for (int k = 0; k < Settings.SlotCount; k++)
                if (cfg.SlotTrigs[k].Kind == 2 && string.Equals(cfg.SlotTrigs[k].Value, name, StringComparison.OrdinalIgnoreCase))
                {
                    int kk = k;
                    list.Add(Tuple.Create<string, Action>("Starts \"" + cfg.SlotNames[k] + "\" when it shows up", () => { SelectTab(TabKeys); SelectSlot(kk); }));
                }
            return list;
        }

        void ShowPictureUses(Template t, Control c, Point at)
        {
            var uses = PictureUses(t.Name);
            var m = DarkMenu();
            m.Items.Add(new ToolStripMenuItem(uses.Count == 0 ? "\"" + t.Name + "\" isn't used anywhere" : "\"" + t.Name + "\" is used in " + uses.Count + (uses.Count == 1 ? " place" : " places")) { Enabled = false });
            foreach (var u in uses.Take(30))
            {
                string text = u.Item1.Length > 90 ? u.Item1.Substring(0, 87) + "..." : u.Item1;
                AddItem(m, text, u.Item2);
            }
            m.Show(c, at);
        }

        // ---------------- Stats > where it clicked ----------------

        HeatMap heat;
        Card heatCard;
        const int HeatCardH = 270;
    }
}
