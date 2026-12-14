using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // The AI window's link to the app: screenshots of the game, the macro as text, applying the AI's steps,
    // starting an AI Pilot run on the click engine, and AI rescue for macros that have it on.
    partial class MainForm
    {
        AiForm aiForm;
        PillButton btnAi;
        bool runAi;   // the run going now is an AI Pilot run

        void ShowAi(int view, string fixNote = null)
        {
            if (aiForm == null || aiForm.IsDisposed)
            {
                aiForm = new AiForm
                {
                    TakeShot = TakeGameShot,
                    PictureNames = () => { RefreshTargets(); return targets.Select(t => t.Name).Distinct().ToList(); },
                    CurrentScript = () => MacroScript.ToText(cfg.Steps),
                    RunInfo = AiRunInfo,
                    Busy = () => ClickEngine.IsRunning || recording
                };
                aiForm.ApplyRequested += ApplyAi;
                aiForm.PilotRequested += StartAiPilot;
                aiForm.StopRequested += () => { if (ClickEngine.IsRunning) ClickEngine.Stop(); };
                aiForm.PicturesChanged += () => { RefreshTargets(); };
                aiForm.RescueChanged += on =>
                {
                    var ai = AiConfig.Current;
                    if (on) ai.RescueSlots.Add(cfg.CurSlot); else ai.RescueSlots.Remove(cfg.CurSlot);
                    ai.Save();
                };
            }
            var wa = Screen.FromControl(this).WorkingArea;
            if (!aiForm.Visible)
            {
                // beside the main window: on the right if it fits, else on the left
                int x = Right + Theme.S(8);
                if (x + aiForm.Width > wa.Right) x = Math.Max(wa.Left, Left - aiForm.Width - Theme.S(8));
                aiForm.Location = new Point(x, Math.Max(wa.Top, Math.Min(Top, wa.Bottom - aiForm.Height)));
                aiForm.Show(this);
            }
            aiForm.Open(view);
            if (fixNote != null) aiForm.OpenFix(fixNote);
            aiForm.Activate();
        }

        /// <summary>A screenshot of the game window, brought to the front first so nothing covers it.</summary>
        AiShot TakeGameShot()
        {
            IntPtr h = WinFind.Find(AiConfig.Current.Window);
            if (h == IntPtr.Zero) return null;
            try { Native.SetForegroundWindow(h); } catch { }
            Thread.Sleep(350);
            var shot = AiShot.Take(h);
            try { if (aiForm != null && aiForm.Visible) aiForm.Activate(); } catch { }
            return shot;
        }

        /// <summary>The app's hotkeys: the AI may never press them (they would stop or start runs).</summary>
        HashSet<int> HotkeySet()
        {
            var set = new HashSet<int> { cfg.HkStart, cfg.HkFixed, cfg.HkAdd, cfg.HkPause, cfg.HkRecord, cfg.HkSession, cfg.HkPicture };
            foreach (int k in cfg.SlotKeys) set.Add(k);
            set.Remove(0);
            return set;
        }

        /// <summary>What the last run of this macro did, for Fix.</summary>
        string AiRunInfo()
        {
            var t = ClickEngine.LastTiming;
            if (t == null || timingSlot != cfg.CurSlot) return "This macro hasn't run since " + AppInfo.Name + " opened.";
            var sb = new StringBuilder();
            sb.AppendLine("The last run ended: " + EndText(lastEnd) + ". It did " + (timingRounds + 1) + " round(s).");
            if (!string.IsNullOrEmpty(ClickEngine.DebugLast)) sb.AppendLine("Last step result: " + ClickEngine.DebugLast);
            sb.AppendLine("Each step: times it ran, average ms, longest ms (steps not listed never ran):");
            foreach (var s in t.OrderBy(x => x.Index))
                sb.AppendLine("step " + (s.Index + 1) + ": " + s.Runs + "x, " + Math.Round(s.AvgMs) + " ms, " + Math.Round(s.MaxMs) + " ms");
            return sb.ToString();
        }

        /// <summary>Puts the AI's steps in: 0 in place of the macro's, 1 after them, 2 as a new macro.</summary>
        void ApplyAi(List<MacroStep> steps, int how, string what)
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then use the AI's steps"); return; }
            CancelStepCapture();
            if (how == 2)
            {
                int k = -1;
                for (int d = 0; d < Settings.SlotCount && k < 0; d++)
                {
                    int j = (cfg.CurSlot + d) % Settings.SlotCount;
                    if (cfg.Slots[j].Count == 0) k = j;
                }
                if (k < 0) { Flash("All " + Settings.SlotCount + " macros have steps. Clear one, or use Add to this macro."); return; }
                string name = (what ?? "").Trim();
                if (name.Length == 0) name = "AI macro";
                if (name.Length > 24) name = name.Substring(0, 24).Trim();
                cfg.SlotNames[k] = name;
                if (k != cfg.CurSlot) SelectSlot(k);
                UpdateHotkeyLabels();
                UpdateSlotBar();
            }
            if (how != 1) cfg.Steps.Clear();
            cfg.Steps.AddRange(steps);
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            SyncTextView(true);
            if (Visible) SelectTab(TabKeys);
            Flash(cfg.SlotNames[cfg.CurSlot] + ": " + steps.Count + (steps.Count == 1 ? " step" : " steps") + " from " + (how == 2 ? "the AI's run" : what)
                + (how == 2 ? "" : ". Undo takes it back."));
        }

        /// <summary>Starts an AI Pilot run on the click engine, so Stop, pause and the failsafe all work as for macros.</summary>
        void StartAiPilot(AiRun run)
        {
            if (ClickEngine.IsRunning || recording) { run.EndText = "Stop the run first."; return; }
            var ai = AiConfig.Current;
            IntPtr h = WinFind.Find(ai.Window);
            if (h == IntPtr.Zero) { run.EndText = "The game window (\"" + ai.Window + "\") isn't open. Open the game, or change Settings > Safety > Game window."; return; }
            CancelStepCapture();
            run.Hwnd = h;
            run.Blocked = HotkeySet();
            var job = new ClickJob
            {
                Mode = 4,
                Ai = run,
                SlotSteps = new MacroStep[0][],
                StepArea = SystemInformation.VirtualScreen,
                PauseAway = ai.OnlyFront,
                Failsafe = true,   // always on for the AI
                FailsafeCorner = FailsafeCornerPoint(),
                FocusHwnd = h,
                FocusAlways = true,
                StartDelayMs = 800,
                StopGameClosed = true
            };
            runAi = true;
            runMacro = false;
            runIsTest = false;
            runStarted = DateTime.Now;
            runWhat = "AI Pilot";
            runSlot = -1;
            runStepCount = 0;
            runNotes = new string[0];
            lastFinds = 0;
            lastEnd = EndReason.User;
            everRan = true;
            Log.Info("AI Pilot started (" + (ai.Provider == AiConfig.ProviderClaude ? ai.ModelInfo.Name : ai.Provider == AiConfig.ProviderLocal ? "local " + ai.LocalModel : "?") + ")");
            ClickEngine.Start(job);
            Tick();
        }

        /// <summary>AI rescue for a macro run, if it's on for this macro (null = off).</summary>
        Func<string, AiRun> AiRescueFactory(int slot, Dictionary<string, Template> images)
        {
            var ai = AiConfig.Current;
            if (slot < 0 || !ai.RescueSlots.Contains(slot) || !ai.CanPlay || ai.Problem.Length > 0 || !ai.NoticeOk) return null;
            var allowed = ai.AllowedVks();
            var blocked = HotkeySet();
            string win = ai.Window;
            var paths = images.ToDictionary(kv => kv.Key, kv => kv.Value.Path);
            return name =>
            {
                IntPtr h = WinFind.Find(win);
                if (h == IntPtr.Zero) return null;
                Bitmap img = null;
                string path;
                if (paths.TryGetValue(name, out path) && File.Exists(path))
                    try { using (var b = new Bitmap(path)) img = new Bitmap(b); } catch { img = null; }
                return new AiRun
                {
                    RescuePicture = name,
                    RescueImage = img,
                    Hwnd = h,
                    Cfg = ai,
                    MaxActions = Math.Min(ai.MaxActions, ai.RescueMax),
                    MaxMs = Math.Min(ai.MaxSec, 90) * 1000,
                    MaxCost = ai.MaxRunCost,
                    UseMouse = ai.UseMouse,
                    KeepLogs = ai.KeepLogs,
                    IsLocal = ai.Provider != AiConfig.ProviderClaude,
                    Allowed = allowed,
                    Blocked = blocked
                };
            };
        }

        /// <summary>The status line while the AI plays (null when it isn't).</summary>
        string AiStatusText()
        {
            var r = AiRun.Active;
            if (r != null && r.RescuePicture != null) return "AI rescue: bringing back \"" + r.RescuePicture + "\"  ·  " + r.Actions + " actions";
            if (!runAi) return null;
            if (r == null) return "AI Pilot  ·  starting";
            return "AI Pilot  ·  " + r.Actions + " of " + r.MaxActions + " actions" + (r.IsLocal ? "" : "  ·  $" + r.Cost.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)) + "  ·  Esc stops";
        }

        /// <summary>Step by step's "Ask AI": stop, and open Fix with what happened.</summary>
        void AskAiFromDebug()
        {
            var st = ClickEngine.DebugStep;
            int at = ClickEngine.DebugIndex;
            string note = "Step by step stopped before step " + (at + 1)
                + (st == null ? "" : " (" + StepText.Describe(st, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]) + ")")
                + (string.IsNullOrEmpty(ClickEngine.DebugLast) ? "." : ". The step before it: " + ClickEngine.DebugLast + ".")
                + " Why doesn't it work?";
            if (ClickEngine.IsRunning) ClickEngine.Stop();
            ShowAi(2, note);
        }
    }
}
