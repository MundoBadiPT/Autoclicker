using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AC
{
    // Text view: the macro as script-like text in a window beside the step list, both ways.
    partial class MainForm
    {
        MacroTextForm textForm;

        void ShowTextView()
        {
            if (textForm == null || textForm.IsDisposed)
            {
                textForm = new MacroTextForm();
                textForm.ApplyRequested += ApplyText;
                textForm.ReloadRequested += () => SyncTextView(true);
            }
            // beside the main window: on the right if it fits, else on the left
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Right + Theme.S(8);
            if (x + textForm.Width > wa.Right) x = Math.Max(wa.Left, Left - textForm.Width - Theme.S(8));
            textForm.Location = new Point(x, Math.Max(wa.Top, Math.Min(Top, wa.Bottom - textForm.Height)));
            SyncTextView(true);
            if (!textForm.Visible) textForm.Show(this);
            textForm.Activate();
        }

        /// <summary>Shows the current macro in the text view, unless it has changes of its own (or <paramref name="force"/>).</summary>
        void SyncTextView(bool force = false)
        {
            if (textForm == null || textForm.IsDisposed || (!textForm.Visible && !force)) return;
            if (textForm.Dirty && !force) return;
            textForm.SetSteps(cfg.SlotNames[cfg.CurSlot], cfg.Steps);
            textForm.SetLocked(ClickEngine.IsRunning || recording);
        }

        void ApplyText(List<MacroStep> steps)
        {
            if (ClickEngine.IsRunning || recording) { Flash("Stop the run first, then apply"); return; }
            CancelStepCapture();
            cfg.Steps.Clear();
            cfg.Steps.AddRange(steps);
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            SyncTextView(true);
            Flash(cfg.SlotNames[cfg.CurSlot] + ": " + steps.Count + (steps.Count == 1 ? " step" : " steps") + " from the text. Undo takes it back.");
        }
    }
}
