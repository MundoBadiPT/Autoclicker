using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Macro tab: the recording panel, tidying a recording, starters for an empty macro,
    // and the live line while it plays (round, step, time left).
    partial class MainForm
    {
        RecordPanel recPanel;
        List<Control> tidyCtl = new List<Control>();
        bool tidyOpen;
        ToggleSwitch[] tidyOpts;
        PillButton btnTidy, btnTidyKeep;
        StarterPanel starters;
        int recStartTick, recPanelTick, tidyFrom, tidyCount;
        bool liveShown;

        void BuildMacroExtras(Card card)
        {
            recPanel = card.Add(new RecordPanel(), 32, ListTop, 424, ListH);
            recPanel.Visible = false;
            recPanel.Pressed += (s, e) => StopRecording();

            starters = card.Add(new StarterPanel(), 32, ListTop, 424, ListH);
            starters.Visible = false;
            starters.Picked += k => BeginInvoke(new Action(() => LoadStarter(k)));

            // the tidy offer sits straight on the card (glass shows through) in place of the list
            Func<Control, float, float, float, float, Control> put = (c, x, y, w, h) =>
            {
                card.Add(c, 32 + x, ListTop + y, w, h);
                c.Visible = false;
                tidyCtl.Add(c);
                return c;
            };
            put(new TextLabel { Text = "TIDY UP THE RECORDING?", TextFont = Theme.F(10.5f, true), Color = Theme.Muted }, 14, 8, 300, 22);
            string[] names = { "Merge waits in a row", "Round waits to 10 ms", "Key down + up becomes Press or Hold", "Drop waits under 30 ms", "Clicks find their button", "Turn the repeat into a loop" };
            string[] tipsText =
            {
                "Two or more Wait steps next to each other become one",
                "412 ms becomes 410 ms: easier to read, the same in the game",
                "A key pressed and let go becomes one step: Press (quick) or Hold (150 ms or more)",
                "Tiny pauses between keys and clicks the recording caught",
                "Each click looks for the button it was recorded on, near its spot, and clicks it there (its spot if the button isn't seen). Off: clicks go to their spot only.",
                LoopTip
            };
            tidyOpts = new ToggleSwitch[6];
            for (int i = 0; i < tidyOpts.Length; i++)
            {
                var lab = (TextLabel)put(new TextLabel { Text = names[i], IsLink = true }, 14, 33 + i * 26, i >= 4 ? 190 : 330, 26);
                tidyOpts[i] = (ToggleSwitch)put(new ToggleSwitch { Checked = true }, 366, 34 + i * 26, 44, 24);
                if (i == LoopOpt) lblLoop = lab;
                var sw = tidyOpts[i];
                lab.Pressed += (s, e) => sw.Checked = !sw.Checked;
                tips.SetToolTip(lab, tipsText[i]);
                sw.Changed += (s, e) => UpdateTidyButton();
            }
            // the pictures the clicks saved: look at them and drop the bad ones
            lblSeeButtons = (TextLabel)put(new TextLabel { IsLink = true, Color = Theme.Accent2, TextFont = Theme.F(12f), Align = StringAlignment.Far }, 204, 33 + 4 * 26, 154, 26);
            tips.SetToolTip(lblSeeButtons, "See the picture each click saved, and drop the ones that are plain background or change all the time");
            lblSeeButtons.Pressed += (s, e) => ReviewButtons();
            tidyOpts[4].Changed += (s, e) => UpdateSeeButtons();
            // the repeat it found: how many laps, or forever
            lblLaps = (TextLabel)put(new TextLabel { IsLink = true, Color = Theme.Accent2, TextFont = Theme.F(12f), Align = StringAlignment.Far }, 204, 33 + LoopOpt * 26, 154, 26);
            tips.SetToolTip(lblLaps, "Click to switch between as many laps as you did and forever (until you stop it)");
            lblLaps.Pressed += (s, e) =>
            {
                if (tidyLoop == null || !tidyLoop.CanForever || !tidyOpts[LoopOpt].Checked) return;
                tidyForever = !tidyForever;
                UpdateTidyButton();
            };
            btnTidy = (PillButton)put(new PillButton { Primary = true, FontPx = 13f }, 14, 192, 262, 44);
            btnTidyKeep = (PillButton)put(new PillButton { Text = "Keep as is", FontPx = 13f }, 282, 192, 128, 44);
            btnTidy.Pressed += (s, e) => ApplyTidy();
            btnTidyKeep.Pressed += (s, e) => CloseTidy();
            put(new TextLabel { Text = "One Undo (Ctrl+Z) puts the recording back as it was.", TextFont = Theme.F(11f), Color = Theme.Faint }, 14, 242, 396, 24);
        }

        /// <summary>Shows whichever panel the list needs: recording, tidy, starters, or none.</summary>
        void UpdateMacroOverlays()
        {
            if (starters == null) return;
            bool rec = recording && !recPoints;
            bool tidy = tidyOpen && !rec;
            foreach (var c in tidyCtl) if (c.Visible != tidy) c.Visible = tidy;
            bool list = !tidy && !rec;
            if (stepList.Visible != list) { stepList.Visible = list; flowGutter.Visible = list; }
            bool start = !rec && !tidy && cfg.Steps.Count == 0 && !ClickEngine.IsRunning;
            if (recPanel.Visible != rec) { recPanel.Visible = rec; if (rec) recPanel.BringToFront(); }
            if (starters.Visible != start) { starters.Visible = start; if (start) starters.BringToFront(); }
        }

        // ---- recording ----

        void RecordingStarted()
        {
            recStartTick = Environment.TickCount;
            recPanelTick = 0;
            CloseTidy();
            recPanel.Count = 0;
            recPanel.Lines = new string[0];
            recPanel.ElapsedMs = 0;
            recPanel.Loop = "";
            UpdateMacroOverlays();
        }

        /// <summary>Every tick: the recording panel's time, count and last steps; the live line while playing.</summary>
        void UpdateMacroLive(bool running, int wait)
        {
            if (recPanel == null) return;
            if (recording && !recPoints && rec != null)
            {
                recPanel.ElapsedMs = Environment.TickCount - recStartTick;
                if (Environment.TickCount - recPanelTick > 250)
                {
                    recPanelTick = Environment.TickCount;
                    var steps = MacroRecorder.Compile(rec.ToList());
                    var lp = LoopFinder.Find(steps, null, Theme.Dpi);
                    recPanel.Loop = lp == null || !lp.Sure ? "" : "Repeat spotted: " + LoopWords(lp) + ". Stop when you like, it can loop it.";
                    recPanel.Count = steps.Count;
                    recPanel.Lines = steps.Skip(Math.Max(0, steps.Count - 5)).Select(s => StepText.Describe(s, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))])).ToArray();
                }
                recPanel.Invalidate();
            }

            // while this macro plays: the round, the step and the time left, where the summary is
            bool live = running && runMacro && runSlot == cfg.CurSlot && wait == 0;
            UpdateLogicLive(running && runMacro && runSlot == cfg.CurSlot);
            if (varsForm != null && !varsForm.IsDisposed && varsForm.Visible) varsForm.Tick(running);
            if (live)
            {
                long r = ClickEngine.Rounds;
                long limit = cfg.LimitOn ? (long)cfg.Limit : 0;
                int cur = ClickEngine.CurrentPoint;
                string t = "Playing round " + (r + 1).ToString("#,##0") + (limit > 0 ? " of " + limit.ToString("#,##0") : "")
                         + (cur >= 0 ? ", step " + (cur + 1) : "");
                if (limit > 0)
                {
                    bool unsure;
                    double ms = MacroEstimate.RoundMs(cfg.Steps, stepGap.Value, stepSpeedM.Value, out unsure);
                    if (ms > 0) t += ". About " + MacroEstimate.Text(Math.Max(0, limit - r) * ms) + " left";
                }
                if (keysInfo.Text != t || keysInfo.Color != Theme.Accent2) { keysInfo.Text = t; keysInfo.Color = Theme.Accent2; keysInfo.Invalidate(); }
                liveShown = true;
            }
            else if (liveShown)
            {
                liveShown = false;
                keysInfo.Color = Theme.Muted;
                RefreshMacroSummary();
                keysInfo.Invalidate();
            }
        }

        /// <summary>After a recording was added: offer to tidy it when that would change something.</summary>
        void AfterRecording(int from, int count)
        {
            UpdateMacroOverlays();
            if (count < 2 || from < 0 || from + count > cfg.Steps.Count) return;
            var part = cfg.Steps.GetRange(from, count);
            bool buttons = part.Any(st => st.ClicksPicture && recButtons.Contains(st.Text));
            var loop = LoopFinder.Find(MacroTidy.Tidy(part, true, true, true, true), IsRecordedButton, Theme.Dpi);
            if (!MacroTidy.Worth(part) && !buttons && loop == null) return;
            tidyFrom = from;
            tidyCount = count;
            foreach (var o in tidyOpts) o.Checked = true;
            recDropped.Clear();
            tidyOpts[4].Locked = !buttons;
            tidyOpts[4].Checked = buttons;
            tidyForever = false;
            tidyOpts[LoopOpt].Checked = loop != null && loop.Sure;
            UpdateSeeButtons();
            UpdateTidyButton();
            tidyOpen = true;
            UpdateMacroOverlays();
        }

        void UpdateTidyButton()
        {
            if (btnTidy == null || tidyCount == 0 || tidyFrom + tidyCount > cfg.Steps.Count) return;
            var t = TidyResult();
            UpdateLoopOffer();
            btnTidy.Text = t.Count < tidyCount ? "Tidy " + tidyCount + " steps into " + t.Count : tidyOpts.Take(4).Any(o => o.Checked) ? "Tidy " + tidyCount + " steps" : "Done";
            btnTidy.Locked = !tidyOpts.Any(o => o.Checked) && tidyOpts[4].Locked;   // with buttons, Done also drops them when that's off
            btnTidy.Invalidate();
        }

        List<MacroStep> TidyResult()
        {
            var t = MacroTidy.Tidy(cfg.Steps.GetRange(tidyFrom, tidyCount), tidyOpts[0].Checked, tidyOpts[1].Checked, tidyOpts[2].Checked, tidyOpts[3].Checked);
            if (!tidyOpts[4].Checked)
                foreach (var st in t) if (st.ClicksPicture && recButtons.Contains(st.Text)) st.Text = "";   // clicks go to their spot only
            foreach (var st in t) if (st.ClicksPicture && recDropped.Contains(st.Text)) st.Text = "";      // dropped in "See them"
            // the repeat is looked for in the tidied steps, so it's found the same way with any of the switches
            tidyLoop = LoopFinder.Find(t, IsRecordedButton, Theme.Dpi);
            return tidyLoop != null && tidyOpts[LoopOpt].Checked ? tidyLoop.Build(tidyForever) : t;
        }

        // ---- the loop finder: something done a few times in a row becomes one lap in a Loop ----

        const int LoopOpt = 5;
        const string LoopTip = "You did the same thing a few times in a row? It becomes one lap in a Loop, with the middle time of each wait. Off: the steps stay as recorded.";
        LoopFound tidyLoop;      // the repeat in the tidy offer's steps (null = none)
        bool tidyForever;        // loop it until stopped instead of as many laps as recorded
        TextLabel lblLoop, lblLaps;

        /// <summary>"4 actions, 3 times".</summary>
        static string LoopWords(LoopFound l) { return l.Actions + (l.Actions == 1 ? " action, " : " actions, ") + l.Laps + " times"; }

        /// <summary>A picture made by a recording (now or before): every recorded click has its own.</summary>
        bool IsRecordedButton(string name)
        {
            if (recButtons.Contains(name)) return true;
            try { return File.Exists(Path.Combine(Template.DirOf(RecordedGroup), name + ".png")); } catch { return false; }
        }

        /// <summary>The loop row of the tidy offer: what it found, or locked when nothing repeats.</summary>
        void UpdateLoopOffer()
        {
            var l = tidyLoop;
            tidyOpts[LoopOpt].Locked = l == null;
            if (l == null) tidyForever = false;
            string t = l == null ? "nothing repeats" : !tidyOpts[LoopOpt].Checked ? LoopWords(l)
                     : !l.CanForever ? l.Laps + " times" : tidyForever ? "forever (or " + l.Laps + " times)" : l.Laps + " times (or forever)";
            if (lblLaps.Text != t) { lblLaps.Text = t; lblLaps.Invalidate(); }
            tips.SetToolTip(lblLoop, l == null ? LoopTip : "Found: " + LoopWords(l) + ". " + LoopTip
                + (l.Spread > 0 ? " The same click landed up to " + l.Spread + " pixels apart: the loop uses the one closest to the middle." : ""));
        }

        /// <summary>The macro menu: finds a repeat in the macro as it is now and makes it a loop.</summary>
        void LoopTheRepeat()
        {
            if (ClickEngine.IsRunning || recording) return;
            CloseTidy();
            // steps are taken out, so a jump by step number could end up somewhere else
            if (cfg.Steps.Any(s => s.IsJump || s.Kind == StepKind.FindAny)) { Flash("This macro jumps to step numbers. Use \"Turn old jumps into blocks\" first."); return; }
            var l = LoopFinder.Find(cfg.Steps, IsRecordedButton, Theme.Dpi);
            if (l == null) { Flash("Nothing repeats in this macro. Do the same thing 3 times in a row and it's found."); return; }
            int was = cfg.Steps.Count, at = l.Before.Count;
            var t = l.Build(false);
            CancelStepCapture();
            FlowStepsReplaced(t);
            cfg.Steps.Clear();
            cfg.Steps.AddRange(t);
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            stepList.ScrollTo(at);
            Flash("Found a repeat: " + LoopWords(l) + ". " + was + " steps became " + t.Count + ". Ctrl+Z undoes it.", 8000);
        }

        /// <summary>Button pictures dropped in the review: those clicks go to their spot only.</summary>
        readonly HashSet<string> recDropped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TextLabel lblSeeButtons;

        /// <summary>The recorded clicks of the tidy offer that found a button picture.</summary>
        List<KeyValuePair<int, string>> TidyButtons()
        {
            var res = new List<KeyValuePair<int, string>>();
            if (tidyCount == 0 || tidyFrom + tidyCount > cfg.Steps.Count) return res;
            for (int i = tidyFrom; i < tidyFrom + tidyCount; i++)
            {
                var st = cfg.Steps[i];
                if (st.ClicksPicture && recButtons.Contains(st.Text)) res.Add(new KeyValuePair<int, string>(i + 1, st.Text));
            }
            return res;
        }

        void UpdateSeeButtons()
        {
            if (lblSeeButtons == null) return;
            var b = TidyButtons();
            int drop = b.Count(kv => recDropped.Contains(kv.Value));
            lblSeeButtons.Text = b.Count == 0 || !tidyOpts[4].Checked ? "" : drop > 0 ? "See them (" + drop + " dropped)" : "See them (" + b.Count + ")";
            lblSeeButtons.Invalidate();
        }

        /// <summary>Shows the picture each recorded click saved; the ones you drop go to their spot only once you tidy.</summary>
        void ReviewButtons()
        {
            var b = TidyButtons();
            if (b.Count == 0 || !tidyOpts[4].Checked) return;
            string dir = Template.DirOf(RecordedGroup);
            var items = new List<ButtonReviewForm.Item>();
            try
            {
                foreach (var kv in b)
                {
                    Bitmap look = null;
                    try { using (var f = new Bitmap(Path.Combine(dir, kv.Value + ".png"))) look = new Bitmap(f); } catch { }
                    items.Add(new ButtonReviewForm.Item { Step = kv.Key, Name = kv.Value, Look = look, Drop = recDropped.Contains(kv.Value) });
                }
                using (var f = new ButtonReviewForm(items) { TopMost = TopMost }) f.ShowDialog(this);
                recDropped.Clear();
                foreach (var it in items) if (it.Drop) recDropped.Add(it.Name);
            }
            finally { foreach (var it in items) if (it.Look != null) it.Look.Dispose(); }
            UpdateSeeButtons();
            UpdateTidyButton();
        }

        void ApplyTidy()
        {
            if (ClickEngine.IsRunning || recording || tidyFrom + tidyCount > cfg.Steps.Count) { CloseTidy(); return; }
            var t = TidyResult();
            int was = tidyCount;
            string loop = tidyLoop == null || !tidyOpts[LoopOpt].Checked ? "" : tidyForever && tidyLoop.CanForever ? ", in a loop that goes on until you stop it" : ", with a loop of " + tidyLoop.Laps + " laps";
            // the recording went at the end, so nothing jumps into it: replace it in place
            cfg.Steps.RemoveRange(tidyFrom, tidyCount);
            cfg.Steps.InsertRange(tidyFrom, t);
            if (!tidyOpts[4].Checked || recDropped.Count > 0) DropUnusedButtons();
            recDropped.Clear();
            CloseTidy();
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            stepList.ScrollToEnd();
            Flash("Tidied: " + was + " steps became " + t.Count + loop + ". Ctrl+Z undoes it.");
        }

        void CloseTidy()
        {
            if (btnTidy == null) return;
            tidyOpen = false;
            tidyCount = 0;
            UpdateMacroOverlays();
        }

        // ---- record by meaning: each recorded click keeps a small picture of what was under it ----

        /// <summary>Half the size of the picture taken around a recorded click (64 x 64 at most).</summary>
        const int RecLookHalf = 32;
        /// <summary>The looks taken during the recording (an event's Look 1 = the first).</summary>
        readonly List<Bitmap> recLooks = new List<Bitmap>();
        /// <summary>Pictures the last recordings made for their clicks (so the tidy offer can drop them again).</summary>
        readonly HashSet<string> recButtons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The picture folder recorded buttons go in.</summary>
        const string RecordedGroup = "Recorded";

        /// <summary>What's under the mouse right now, centered on it. Null near the screen's edge.</summary>
        static Bitmap GrabLook(int x, int y)
        {
            try
            {
                var vs = SystemInformation.VirtualScreen;
                int half = Math.Min(RecLookHalf, Math.Min(Math.Min(x - vs.Left, vs.Right - 1 - x), Math.Min(y - vs.Top, vs.Bottom - 1 - y)));
                if (half < 12) return null;
                var b = new Bitmap(half * 2, half * 2, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(x - half, y - half, 0, 0, b.Size, CopyPixelOperation.SourceCopy);
                return b;
            }
            catch { return null; }
        }

        void ClearRecLooks()
        {
            foreach (var b in recLooks) if (b != null) b.Dispose();
            recLooks.Clear();
        }

        /// <summary>
        /// A look worth finding again: enough detail (not a plain background, where a picture would match anywhere
        /// or nowhere). Checks how much the brightness varies and how many pixels stand out.
        /// </summary>
        static bool HasDetail(Bitmap b)
        {
            int min = 255, max = 0, n = 0;
            var lum = new int[b.Width * b.Height];
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                {
                    var c = b.GetPixel(x, y);
                    int l = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                    lum[n++] = l;
                    if (l < min) min = l;
                    if (l > max) max = l;
                }
            if (max - min < 28) return false;
            int avg = (int)lum.Average();
            int off = lum.Count(l => Math.Abs(l - avg) > 20);
            return off >= lum.Length / 12 && off <= lum.Length * 11 / 12;
        }

        /// <summary>
        /// Saves the look under each recorded click that has enough detail as a picture in Images\Recorded (turned
        /// off in Find image), and points the click at it. Gives how many clicks got one. Frees the looks.
        /// </summary>
        int SaveRecordedButtons(List<MacroStep> steps)
        {
            int made = 0;
            try
            {
                var clicks = steps.Where(st => st.Kind == StepKind.Click && st.At && st.RecLook > 0 && st.RecLook <= recLooks.Count).ToList();
                if (clicks.Count == 0) return 0;
                string dir = Template.DirOf(RecordedGroup);
                Directory.CreateDirectory(dir);
                RefreshTargets();
                var taken = new HashSet<string>((targets ?? new List<Template>()).Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
                string macro = new string((cfg.SlotNames[cfg.CurSlot] ?? "Macro").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch).ToArray()).Trim();
                if (macro.Length == 0) macro = "Macro";
                if (macro.Length > 40) macro = macro.Substring(0, 40).Trim();
                int k = 1;
                foreach (var st in clicks)
                {
                    var look = recLooks[st.RecLook - 1];
                    st.RecLook = 0;
                    if (look == null || !HasDetail(look)) continue;
                    string name;
                    do name = macro + " button " + k++; while (taken.Contains(name) || File.Exists(Path.Combine(dir, name + ".png")));
                    look.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    taken.Add(name);
                    cfg.SetImgOn(name, false);   // Find image doesn't start clicking it by itself
                    st.Text = name;
                    recButtons.Add(name);
                    made++;
                }
                if (made > 0) { RefreshTargets(); Log.Info("Record by meaning: " + made + " clicks find their button"); }
            }
            catch (Exception ex) { Log.Error(ex, "record buttons"); }
            finally
            {
                foreach (var st in steps) st.RecLook = 0;
                ClearRecLooks();
            }
            return made;
        }

        /// <summary>Deletes recorded button pictures no macro step uses anymore.</summary>
        void DropUnusedButtons()
        {
            try
            {
                var used = new HashSet<string>(cfg.Slots.Where(sl => sl != null).SelectMany(sl => sl).Concat(cfg.Steps)
                                                  .Where(st => st.ClicksPicture).Select(st => st.Text), StringComparer.OrdinalIgnoreCase);
                string dir = Template.DirOf(RecordedGroup);
                foreach (var name in recButtons.Where(n => !used.Contains(n)).ToList())
                {
                    try { File.Delete(Path.Combine(dir, name + ".png")); } catch { }
                    recButtons.Remove(name);
                }
                RefreshTargets();
            }
            catch (Exception ex) { Log.Error(ex, "drop recorded buttons"); }
        }

        // ---- starters ----

        void LoadStarter(MacroStarter k)
        {
            if (ClickEngine.IsRunning || recording || cfg.Steps.Count > 0 || k == null) return;
            List<MacroStep> steps; int line; string err;
            if (!MacroScript.TryParse(k.Script, out steps, out line, out err)) { Log.Info("Starter \"" + k.Name + "\" line " + line + ": " + err); return; }
            cfg.Steps.AddRange(steps);
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            Flash(k.After ?? "Loaded \"" + k.Name + "\". Change anything, then press Start.", 8000);
        }
    }
}
