using System;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    // Step by step (debug): the macro waits before every step until you press Next (or the Pause hotkey).
    partial class MainForm
    {
        DebugForm debugForm;
        bool debugPending;       // the next StartClicking runs step by step
        bool debugShown;
        PillButton btnDebug;

        /// <summary>Plays the macro in the Macro tab step by step, from step <paramref name="from"/>.</summary>
        void StartDebug(int from = 0)
        {
            if (ClickEngine.IsRunning || recording) return;
            if (cfg.Steps.Count == 0) { Flash("This macro has no steps yet"); return; }
            debugPending = true;
            slotOverride = cfg.CurSlot;
            startStepOverride = Math.Max(0, Math.Min(cfg.Steps.Count - 1, from));
            startedFromButton = true;
            Flash("Step by step: press Next (or " + Settings.KeyName(cfg.HkPause) + ") for each step");
            StartClicking(1000);
        }

        void EnsureDebugForm()
        {
            if (debugForm != null && !debugForm.IsDisposed) return;
            debugForm = new DebugForm();
            debugForm.NextRequested += ClickEngine.DebugNext;
            debugForm.RunOnRequested += () => { ClickEngine.DebugRunOn(); Flash("Running on by itself"); };
            debugForm.StopRequested += ClickEngine.Stop;
            debugForm.AskAiRequested += AskAiFromDebug;
        }

        /// <summary>Called by Tick: shows the step-by-step window while a debug run goes on, and hides it after.</summary>
        void UpdateDebug(bool running)
        {
            bool on = running && ClickEngine.Debugging;
            if (!on)
            {
                if (debugShown && debugForm != null) debugForm.Hide();
                debugShown = false;
                return;
            }
            EnsureDebugForm();
            if (!debugShown)
            {
                // bottom right of the screen the app is on, out of the game's way (drag it anywhere)
                var wa = Screen.FromPoint(Visible ? new Point(Left + Width / 2, Top + Height / 2) : Cursor.Position).WorkingArea;
                debugForm.Location = new Point(wa.Right - debugForm.Width - Theme.S(16), wa.Bottom - debugForm.Height - Theme.S(16));
                debugForm.Show();
                debugShown = true;
            }
            var st = ClickEngine.DebugStep;
            bool waiting = ClickEngine.DebugWaiting;
            int at = ClickEngine.DebugIndex, depth = ClickEngine.DebugDepth;
            string next = st == null ? "Starting..." : (depth > 0 ? "Inner step " : "Step ") + (at + 1) + (string.IsNullOrEmpty(st.Note) ? "" : " (" + st.Note + ")")
                + ": " + StepText.Describe(st, k => cfg.SlotNames[Math.Max(0, Math.Min(Settings.SlotCount - 1, k))]) + (st.Off ? " (off, skipped)" : "")
                + (st.Kind == StepKind.Click && !st.At && !st.Off ? ". It clicks where the mouse is: press " + Settings.KeyName(cfg.HkPause) + " with the mouse over the game" : "");
            debugForm.SetState("Step by step  ·  " + runWhat + (depth > 0 ? "  ·  inside another macro" : ""), next, waiting && st != null,
                ClickEngine.DebugLast, ClickEngine.AllVars, Settings.KeyName(cfg.HkPause));
        }
    }
}
