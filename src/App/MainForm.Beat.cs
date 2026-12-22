using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // The Sequence tab's beat grid: switching it on, changing it (also while it plays), playing it in with your keys,
    // and combos: a key for every saved sequence that plays it once, on top of whatever sequence runs.
    partial class MainForm
    {
        BeatGrid miniBeat;
        TextLabel capTimes, capWait;
        int beatSaveAt;               // the grid changed: save it at this tick (0 = nothing to save)
        bool playIn;                  // the rehearsal that runs is there to play points in
        readonly Dictionary<Keys, int[]> playInDown = new Dictionary<Keys, int[]>();   // key: row, pattern, step, when
        string comboRun;              // the run that goes on is just this combo

        bool OnBeat { get { return cfg.SeqMore.Beat; } }

        /// <summary>From one after the other to the beat grid and back. The first time, the points go on it the way they play now.</summary>
        void SetBeat(bool on, bool say = true)
        {
            if (cfg.SeqMore.Beat == on || ClickEngine.IsRunning) return;
            cfg.SeqMore.Beat = on;
            var lanes = Beats.Lanes(cfg.Points);
            bool laid = on && lanes.Count > 0 && lanes.All(i => Beats.Tidy(cfg.Points[i].Beat).Length == 0);
            if (laid) cfg.SeqMore = Beats.FromTiming(cfg.Points, IntervalMs(), cfg.SeqGapMs, 1, cfg.SeqMore);
            ShowOrder();
            RebuildPoints();
            CollectSettings(); cfg.Save();
            if (say) Flash(laid ? "Your points are on the beat grid, the way they played. Click its picture to change it." : on ? "Plays on the beat grid now" : "Plays one point after the other again. The grid is kept.", 5000);
        }

        /// <summary>Lays the grid out again from the points' waits.</summary>
        void BeatFromWaits()
        {
            if (ClickEngine.IsRunning || Beats.Lanes(cfg.Points).Count == 0) return;
            cfg.SeqMore = Beats.FromTiming(cfg.Points, IntervalMs(), cfg.SeqGapMs, 1, cfg.SeqMore);
            BeatChanged();
            Flash("Laid out from your waits: " + Beats.Text(cfg.SeqMore) + ". Ctrl+Z undoes it.");
        }

        void ShowOrder()
        {
            bool was = applying;
            applying = true;
            segOrder.SelectedIndex = OnBeat ? 4 : Math.Max(0, Math.Min(3, cfg.SeqOrder));
            if (bigMap != null && !bigMap.IsDisposed) bigMap.ShowBeat(OnBeat);
            applying = was;
            UpdateModeLbl();
        }

        /// <summary>The step, the steps or the song changed.</summary>
        void ChangeMore(Action<SeqMore> change)
        {
            change(cfg.SeqMore);
            BeatChanged();
        }

        /// <summary>The grid changed: show it, play it if it's playing, and save it in a moment.</summary>
        void BeatChanged()
        {
            ClickEngine.ChangeBeat(cfg.SeqMore, cfg.Points);
            beatSaveAt = Environment.TickCount + 500;
            if (beatSaveAt == 0) beatSaveAt = 1;
            ShowBeat();
            UpdateModeLbl();
            if (!ClickEngine.IsRunning) seqPicker.Set(seqPicker.Number, cfg.SeqName, SeqSummary());
            foreach (var list in PointLists()) foreach (PointRow r in list.Rows) if (r.OnBeat != null) { r.OnBeat = cfg.SeqMore; r.Invalidate(); }
        }

        void ShowBeat()
        {
            if (miniBeat == null) return;
            miniBeat.Visible = OnBeat; pointMap.Visible = !OnBeat;
            capTimes.Text = OnBeat ? "" : "TIMES"; capWait.Text = OnBeat ? "ON THE BEAT" : "WAIT (MS)";
            PlaceSeqCaps();
            miniBeat.Set(cfg.Points, cfg.SeqMore);
            if (bigMap != null && !bigMap.IsDisposed) { bigMap.ShowBeat(OnBeat); bigMap.Beat.Set(cfg.Points, cfg.SeqMore); bigMap.FitTimeline(); }
        }

        /// <summary>Every tick: saves a changed grid, and shows what plays.</summary>
        void BeatTick(bool running)
        {
            if (beatSaveAt != 0 && Environment.TickCount - beatSaveAt >= 0) { beatSaveAt = 0; CollectSettings(); cfg.Save(); }
            if (miniBeat == null) return;
            bool on = running && OnBeat && !runMacro && comboRun == null && segMode.SelectedIndex == 2;
            miniBeat.Play(on && miniBeat.Visible && Visible);
            var now = on ? ClickEngine.Beat : null;
            if (now != null) miniBeat.Pattern = now.Pattern;
            if (bigMap != null && !bigMap.IsDisposed) { bigMap.Beat.Grid.Play(on); bigMap.Beat.Live(now); }
            if (!running)
            {
                comboRun = null;
                if (playIn) { playIn = false; playInDown.Clear(); ShowPlayIn(); }
            }
        }

        // ---------------- playing it in ----------------

        /// <summary>The grid runs without clicking, and every key 1 to 9 (0 = point 10) you press lands on it.</summary>
        void StartPlayIn()
        {
            if (ClickEngine.IsRunning) { ClickEngine.Stop(); return; }
            var lanes = Beats.Lanes(cfg.Points);
            if (lanes.Count == 0) { Flash("Add some points first"); return; }
            playIn = true;
            Rehearse();
            if (!ClickEngine.IsRunning) { playIn = false; return; }
            ShowPlayIn();
            bigMap.Beat.Grid.Focus();
            Flash("Play! Keys 1 to 9 put that point on the grid, hold a key to hold it. Esc stops.", 8000);
        }

        void ShowPlayIn()
        {
            if (bigMap == null || bigMap.IsDisposed) return;
            var b = bigMap.Beat.BtnPlayIn;
            b.Text = playIn ? "Stop" : "Play it in"; b.Icon = playIn ? "stop" : "keyboard"; b.Danger = playIn;
            b.Invalidate();
        }

        static int PadOf(Keys k)
        {
            if (k >= Keys.D1 && k <= Keys.D9) return k - Keys.D1;
            if (k >= Keys.NumPad1 && k <= Keys.NumPad9) return k - Keys.NumPad1;
            return k == Keys.D0 || k == Keys.NumPad0 ? 9 : -1;
        }

        /// <summary>A key in the big editor. True if it was played in.</summary>
        bool PlayInKey(Keys k, bool isDown)
        {
            if (!playIn || !ClickEngine.IsRunning) return false;
            if (k == Keys.Escape) { if (isDown) ClickEngine.Stop(); return true; }
            int pad = PadOf(k);
            var now = ClickEngine.Beat;
            if (pad < 0) return false;
            int[] was;
            if (!isDown)
            {
                if (!playInDown.TryGetValue(k, out was)) return true;
                playInDown.Remove(k);
                int row = was[0];
                if (row >= cfg.Points.Count || !Beats.CanHold(cfg.Points[row])) return true;
                int len = (int)Math.Round((Environment.TickCount - was[3]) * Math.Max(0.05, cfg.SeqSpeed) / cfg.SeqMore.StepMs);
                if (len < 2) return true;
                cfg.Points[row].Beat = Beats.Put(cfg.Points[row].Beat, was[1], cfg.SeqMore.Steps, was[2], len);
                BeatChanged();
                return true;
            }
            var nums = SeqModel.Numbers(cfg.Points);
            int at = Beats.Lanes(cfg.Points).FirstOrDefault(i => nums[i] == pad + 1);
            if (now == null || at >= nums.Length || nums[at] != pad + 1 || playInDown.ContainsKey(k)) return true;   // held down: Windows repeats it
            int bar, step;
            Beats.Nearest(cfg.SeqMore, now, Environment.TickCount, out bar, out step);
            int pattern = cfg.SeqMore.Song[bar] - 'A';
            playInDown[k] = new[] { at, pattern, step, Environment.TickCount };
            cfg.Points[at].Beat = Beats.Put(cfg.Points[at].Beat, pattern, cfg.SeqMore.Steps, step, 1);
            BeatChanged();
            return true;
        }

        // ---------------- filling, moving, copying ----------------

        void ShowFillMenu(Control at, int row, Point where)
        {
            var g = bigMap.Beat.Grid;
            int pat = g.Pattern, steps = cfg.SeqMore.Steps;
            char letter = (char)('A' + pat);
            var lanes = Beats.Lanes(cfg.Points);
            var m = DarkMenu();
            if (row >= 0 && lanes.Contains(row))
            {
                var p = cfg.Points[row];
                string name = "point " + SeqModel.Numbers(cfg.Points)[row] + (string.IsNullOrEmpty(p.Name) ? "" : " (" + p.Name + ")");
                Action<string, Func<string, string>> one = (text, f) => AddItem(m, text, () => { p.Beat = f(p.Beat); BeatChanged(); });
                AddItem(m, "Line of " + name, null, false, true);
                one("Every step", b => Beats.EveryNth(b, pat, steps, 1));
                one("Every 2nd step", b => Beats.EveryNth(b, pat, steps, 2));
                one("Once a beat (every 4th)", b => Beats.EveryNth(b, pat, steps, 4));
                AddItem(m, "So many, spread out evenly...", () =>
                {
                    int n;
                    string t = PromptForm.Ask(bigMap, "Spread out evenly", "How many hits in the " + steps + " steps? 3, 5 or 7 make a groove.", "5");
                    if (t == null) return;
                    if (!int.TryParse(t.Trim(), out n) || n < 0) { Flash("Type a whole number"); return; }
                    p.Beat = Beats.Spread(p.Beat, pat, steps, n); BeatChanged();
                });
                one("One step later", b => Beats.Shift(b, pat, steps, 1));
                one("One step earlier", b => Beats.Shift(b, pat, steps, -1));
                one("Clear this line", b => Beats.Clear(b, pat));
                m.Items.Add(new ToolStripSeparator());
            }
            Action<string, Func<string, string>, bool> all = (text, f, ok) => AddItem(m, text, () => { foreach (int i in lanes) cfg.Points[i].Beat = f(cfg.Points[i].Beat); BeatChanged(); }, ok);
            AddItem(m, "The whole pattern " + letter, null, false, true);
            for (int k = 0; k < Beats.Patterns; k++)
            {
                int to = k;
                if (k != pat) AddItem(m, "Copy it to " + (char)('A' + k), () =>
                {
                    foreach (int i in lanes) cfg.Points[i].Beat = Beats.Copy(cfg.Points[i].Beat, pat, to);
                    if (cfg.SeqMore.Song.IndexOf((char)('A' + to)) < 0 && cfg.SeqMore.Song.Length < SeqMore.MaxSong) cfg.SeqMore.Song += (char)('A' + to);
                    BeatChanged();
                    bigMap.Beat.Patterns.SelectedIndex = to;
                    Flash("Copied to pattern " + (char)('A' + to) + ". The song is " + string.Join(" ", cfg.SeqMore.Song.ToCharArray()) + " now.");
                }, lanes.Any(i => Beats.Any(cfg.Points[i].Beat, pat)));
            }
            all("One step later", b => Beats.Shift(b, pat, steps, 1), true);
            all("One step earlier", b => Beats.Shift(b, pat, steps, -1), true);
            var dice = new Random();
            all("Surprise me", b => Beats.Shift(Beats.Spread(b, pat, steps, new[] { 1, 2, 3, 4, 5, 6, 7 }[dice.Next(7)] * steps / 16), pat, steps, dice.Next(4)), lanes.Count > 0);
            all("Clear it", b => Beats.Clear(b, pat), true);
            m.Items.Add(new ToolStripSeparator());
            AddItem(m, "Lay it all out from your waits", BeatFromWaits, !ClickEngine.IsRunning && lanes.Count > 0);
            AddItem(m, Mark(bigMap.Beat.FollowSong) + "Show the pattern that plays", () => bigMap.Beat.FollowSong = !bigMap.Beat.FollowSong);
            m.Show(at, where);
        }

        // ---------------- combos ----------------

        IEnumerable<SavedSeq> AllSeqs() { yield return FindSeq(cfg.SeqName); foreach (var q in cfg.SeqLib) yield return q; }

        bool IsComboKey(int vk) { return vk != 0 && (cfg.SeqMore.Key == vk || cfg.SeqLib.Any(q => q.More.Key == vk)); }

        /// <summary>A combo's key: plays that sequence once, on top of the sequence that runs, or by itself.</summary>
        void ComboKey(int vk)
        {
            var q = AllSeqs().FirstOrDefault(x => x.More.Key == vk);
            if (q == null || recording || picking || (vk >= 0x20 && vk < 0x5B && Form.ActiveForm != null && (TypingInTextBox() || Form.ActiveForm != this && Form.ActiveForm.ActiveControl is TextBoxBase))) return;   // you're typing it
            if (SeqModel.PointCount(q.Points) == 0) { Flash("\"" + q.Name + "\" has no points yet"); return; }
            if (!ClickEngine.IsRunning) { comboNext = q; StartClicking(0); return; }
            if (comboRun != null) return;   // it's at it already
            if (ClickEngine.PlayCombo(q)) Flash("Combo: " + q.Name, 1500);
            else if (ClickEngine.ComboName == null) Flash(runMacro || segMode.SelectedIndex != 2 ? "Combos play on top of a sequence, or by themselves when nothing runs" : "\"" + q.Name + "\" has nothing to play");
        }

        SavedSeq comboNext;   // the next run is just this sequence, once

        /// <summary>Asks for the key that plays a sequence once.</summary>
        void AskComboKey(string name)
        {
            if (ClickEngine.IsRunning) return;
            int vk;
            using (var f = new KeyAskForm("It plays \"" + name + "\" once: on top of the sequence that runs, or by itself."))
            {
                if (f.ShowDialog(bigMap != null && Form.ActiveForm == bigMap ? (IWin32Window)bigMap : this) != DialogResult.OK || f.Vk <= 0) return;
                vk = f.Vk;
            }
            string used = KeyUse(vk);
            if (used != null) { Flash(Settings.KeyName(vk) + " " + used + ". Pick another key.", 5000); return; }
            foreach (var q in cfg.SeqLib) if (q.More.Key == vk) q.More.Key = 0;
            if (cfg.SeqMore.Key == vk) cfg.SeqMore.Key = 0;
            MoreOf(name).Key = vk;
            CollectSettings(); cfg.Save();
            bool press = cfg.Points.Concat(cfg.SeqLib.SelectMany(q => q.Points)).Any(p => p.Kind == 1 && p.Vk == vk);
            Flash(Settings.KeyName(vk) + " plays \"" + name + "\" once" + (press ? ". A point presses that key too: its own presses don't count." : vk >= 0x30 && vk <= 0x5A ? ". It also works while you type in other apps, so an F key is safer." : ""), 5000);
        }

        SeqMore MoreOf(string name) { return name == cfg.SeqName ? cfg.SeqMore : cfg.SeqLib.First(q => q.Name == name).More; }

        void DropComboKey(string name)
        {
            MoreOf(name).Key = 0;
            CollectSettings(); cfg.Save();
            Flash("\"" + name + "\" has no key now");
        }

        /// <summary>What a key does already ("starts and stops"), null if it's free.</summary>
        string KeyUse(int vk)
        {
            if (vk == 0x1B || vk == 0x08) return "can't be a combo's key";
            if (vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x5B || vk == 0x5C) return "is pressed together with other keys all the time";
            if (vk == cfg.HkStart) return "starts and stops the run";
            if (vk == cfg.HkPause) return "pauses the run";
            if (vk == cfg.HkFixed) return "sets the fixed spot";
            if (vk == cfg.HkAdd) return "adds a point";
            if (vk == cfg.HkRecord) return "records";
            if (vk == cfg.HkPicture) return "takes a picture";
            if (vk == cfg.HkSession) return "switches sessions";
            int s = Array.IndexOf(cfg.SlotKeys, vk);
            return s >= 0 ? "plays the macro \"" + cfg.SlotNames[s] + "\"" : null;
        }

        // ---------------- smart waits ----------------

        void ToggleSmart()
        {
            cfg.SeqMore.Smart = !cfg.SeqMore.Smart;
            CollectSettings(); cfg.Save();
            ShowSpeed();
            int blind = cfg.Points.Count(p => p.HasSpot && !p.Off && PointPics.LookFor(p.Pic) == null);
            Flash(!cfg.SeqMore.Smart ? "Every wait is as long as you set it"
                : "Goes on as soon as the next button shows up, and waits longer when your game is slow" + (blind > 0 ? ". " + blind + (blind == 1 ? " point has" : " points have") + " no picture to look for: \u22ef menu > Take new pictures" : ""), 7000);
        }
    }
}
