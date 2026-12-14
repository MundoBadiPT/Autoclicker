using System;
using System.Collections.Generic;
using System.Threading;

namespace AC
{
    // The AI inside the click engine: an AI Pilot run, and AI rescue for a Wait for picture step that ran out of time.
    // The AI's actions run as ordinary macro steps on the engine's thread, so Stop, pause, the failsafe corner,
    // "pause when the game isn't in front" and held-key release all work as they do for macros.
    static partial class ClickEngine
    {
        const int MaxRescuesPerRun = 5;
        [ThreadStatic] static int rescuesThisRun;   // each run has its own thread, so this starts at 0

        static void AiLoop(ClickJob job)
        {
            var held = new HashSet<int>();
            Action releaseHeld = () => { foreach (int vk in held) Key(vk, true); };
            Action pressHeld = () => { foreach (int vk in held) Key(vk, false); };
            try
            {
                if (job.FocusHwnd != IntPtr.Zero) { ActivateRoot(job.FocusHwnd, GetForegroundWindow()); awayTarget = job.FocusHwnd; }
                RunAi(job.Ai, job, held, releaseHeld, pressHeld);
            }
            finally { foreach (int vk in held) Key(vk, true); }
        }

        static void RunAi(AiRun run, ClickJob job, HashSet<int> held, Action releaseHeld, Action pressHeld)
        {
            run.Alive = () => running && !TimeUp();
            run.Gate = () => PauseGate(releaseHeld, pressHeld);
            run.Do = st =>
            {
                RunStep(st, job, held, releaseHeld, pressHeld);
                Interlocked.Increment(ref clicks);
            };
            AiRun.Active = run;
            try { run.Run(); }
            finally { if (AiRun.Active == run) AiRun.Active = null; }
        }

        /// <summary>Asks the AI to bring the step's picture back on screen. True if it says it did.</summary>
        static bool AiRescue(MacroStep st, ClickJob job, Action releaseHeld, Action pressHeld)
        {
            if (job.RescueFor == null || job.Ai != null || string.IsNullOrEmpty(st.Text)) return false;
            if (rescuesThisRun >= MaxRescuesPerRun) return false;
            AiRun run;
            try { run = job.RescueFor(st.Text); } catch { run = null; }
            if (run == null) return false;
            rescuesThisRun++;
            try { RunAi(run, job, new HashSet<int>(), releaseHeld, pressHeld); }
            finally { if (run.RescueImage != null) run.RescueImage.Dispose(); }
            stepNote = "AI rescue: " + (run.Success ? "done" : "didn't work") + (string.IsNullOrEmpty(run.EndText) ? "" : " (" + run.EndText + ")");
            return run.Success && running;
        }
    }
}
