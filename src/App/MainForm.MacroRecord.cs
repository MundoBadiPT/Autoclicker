using System;
using System.Collections.Generic;
using System.Drawing;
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
            put(new TextLabel { Text = "TIDY UP THE RECORDING?", TextFont = Theme.F(10.5f, true), Color = Theme.Muted }, 14, 10, 300, 22);
            string[] names = { "Merge waits in a row", "Round waits to 10 ms", "Key down + up becomes Press or Hold", "Drop waits under 30 ms" };
            string[] tipsText =
            {
                "Two or more Wait steps next to each other become one",
                "412 ms becomes 410 ms: easier to read, the same in the game",
                "A key pressed and let go becomes one step: Press (quick) or Hold (150 ms or more)",
                "Tiny pauses between keys and clicks the recording caught"
            };
            tidyOpts = new ToggleSwitch[4];
            for (int i = 0; i < 4; i++)
            {
                var lab = (TextLabel)put(new TextLabel { Text = names[i], IsLink = true }, 14, 38 + i * 34, 330, 30);
                tidyOpts[i] = (ToggleSwitch)put(new ToggleSwitch { Checked = true }, 366, 41 + i * 34, 44, 24);
                var sw = tidyOpts[i];
                lab.Pressed += (s, e) => sw.Checked = !sw.Checked;
                tips.SetToolTip(lab, tipsText[i]);
                sw.Changed += (s, e) => UpdateTidyButton();
            }
            btnTidy = (PillButton)put(new PillButton { Primary = true, FontPx = 13f }, 14, 186, 262, 44);
            btnTidyKeep = (PillButton)put(new PillButton { Text = "Keep as is", FontPx = 13f }, 282, 186, 128, 44);
            btnTidy.Pressed += (s, e) => ApplyTidy();
            btnTidyKeep.Pressed += (s, e) => CloseTidy();
            put(new TextLabel { Text = "One Undo (Ctrl+Z) puts the recording back as it was.", TextFont = Theme.F(11f), Color = Theme.Faint }, 14, 236, 396, 24);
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
            if (!MacroTidy.Worth(part)) return;
            tidyFrom = from;
            tidyCount = count;
            foreach (var o in tidyOpts) o.Checked = true;
            UpdateTidyButton();
            tidyOpen = true;
            UpdateMacroOverlays();
        }

        void UpdateTidyButton()
        {
            if (btnTidy == null || tidyCount == 0 || tidyFrom + tidyCount > cfg.Steps.Count) return;
            var t = TidyResult();
            btnTidy.Text = t.Count < tidyCount ? "Tidy " + tidyCount + " steps into " + t.Count : "Tidy " + tidyCount + " steps";
            btnTidy.Locked = !tidyOpts.Any(o => o.Checked);
            btnTidy.Invalidate();
        }

        List<MacroStep> TidyResult()
        {
            return MacroTidy.Tidy(cfg.Steps.GetRange(tidyFrom, tidyCount), tidyOpts[0].Checked, tidyOpts[1].Checked, tidyOpts[2].Checked, tidyOpts[3].Checked);
        }

        void ApplyTidy()
        {
            if (ClickEngine.IsRunning || recording || tidyFrom + tidyCount > cfg.Steps.Count) { CloseTidy(); return; }
            var t = TidyResult();
            int was = tidyCount;
            // the recording went at the end, so nothing jumps into it: replace it in place
            cfg.Steps.RemoveRange(tidyFrom, tidyCount);
            cfg.Steps.InsertRange(tidyFrom, t);
            CloseTidy();
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            stepList.ScrollToEnd();
            Flash("Tidied: " + was + " steps became " + t.Count + ". Ctrl+Z undoes it.");
        }

        void CloseTidy()
        {
            if (btnTidy == null) return;
            tidyOpen = false;
            tidyCount = 0;
            UpdateMacroOverlays();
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
