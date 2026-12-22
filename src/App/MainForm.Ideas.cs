using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Circuit tab: ready-made circuits. Pick one, show it the spots and pictures it needs, and it's a working macro.
    partial class MainForm
    {
        void ShowIdeas()
        {
            if (FlowLocked) { Flash("Stop the macro first"); return; }
            FlowIdea r; bool asNew;
            bool big = flowBig != null && !flowBig.IsDisposed;
            int free = FreeSlot();
            using (var f = new RecipeForm("Ready-made circuits", "Pick one, then show it what it asks for. You get a whole macro you can change.", "macro", FlowIdea.All, cfg.SlotNames[cfg.CurSlot], cfg.Steps.Count == 0, free >= 0))
            {
                if (f.ShowDialog(big ? (IWin32Window)flowBig : this) != DialogResult.OK || f.Picked == null) return;
                r = (FlowIdea)f.Picked; asNew = f.AsNew;
            }
            var got = WithWindowHidden(() =>
            {
                if (big) { flowBig.Hide(); Application.DoEvents(); System.Threading.Thread.Sleep(150); }
                try { return AskSpots(r); }
                finally { if (big && flowBig != null && !flowBig.IsDisposed) flowBig.Show(); }
            });
            if (big && flowBig != null && !flowBig.IsDisposed) flowBig.Activate();   // the main window came back on top of it
            if (got == null) { Flash("Nothing added"); return; }
            if (!SaveIdeaPictures(r, got)) return;
            FlowAddIdea(r, got, asNew);
        }

        /// <summary>The next macro slot without steps, from the current one on (-1: they're all in use).</summary>
        int FreeSlot()
        {
            for (int d = 0; d < Settings.SlotCount; d++)
            {
                int j = (cfg.CurSlot + d) % Settings.SlotCount;
                if (cfg.Slots[j].Count == 0) return j;
            }
            return -1;
        }

        /// <summary>The pictures you took go in the picture library under a name that says what they are.</summary>
        bool SaveIdeaPictures(FlowIdea r, List<Guide.Got> got)
        {
            try
            {
                if (got.All(g => g.Crop == null)) return true;
                string dir = AddFolder();
                RefreshTargets();
                var taken = new HashSet<string>(targets.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < got.Count; i++)
                {
                    if (got[i].Crop == null) continue;
                    string first = r.Asks[i].Name ?? "Target", name = first;
                    for (int n = 2; taken.Contains(name) || File.Exists(Path.Combine(dir, name + ".png")); n++) name = first + " " + n;
                    got[i].Crop.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    taken.Add(name);
                    got[i].Pic = name;
                    cfg.SetImgOn(name, false);   // for this macro: Find image doesn't start clicking it by itself
                }
                cfg.Save();
                RefreshTargets();
                return true;
            }
            catch (Exception ex) { Log.Error(ex, "saving pictures of a circuit"); Flash("Couldn't save the picture: " + ex.Message); return false; }
            finally { foreach (var g in got) if (g.Crop != null) { g.Crop.Dispose(); g.Crop = null; } }
        }

        /// <summary>Writes the circuit's steps in a new macro, or at the end of this one.</summary>
        void FlowAddIdea(FlowIdea r, List<Guide.Got> got, bool asNew)
        {
            List<MacroStep> st; int line; string err;
            if (!MacroScript.TryParse(r.Make(got), out st, out line, out err)) { Log.Info("Circuit \"" + r.Name + "\", line " + line + ": " + err); Flash("Couldn't make that circuit: " + err); return; }
            if (asNew)
            {
                int k = FreeSlot();
                if (k < 0) { Flash("All " + Settings.SlotCount + " macros have steps. Clear one first."); return; }
                cfg.SlotNames[k] = r.Name.Length > 24 ? r.Name.Substring(0, 24) : r.Name;
                if (k != cfg.CurSlot) SelectSlot(k);
                UpdateHotkeyLabels();
                UpdateSlotBar();
            }
            else
            {
                var own = ActionNames();
                var twice = st.FirstOrDefault(s => s.Kind == StepKind.Block && Logic.BT(s) == BlockType.Action && own.Contains(s.Text, StringComparer.OrdinalIgnoreCase));
                if (twice != null) { Flash("This macro already has an action called \"" + twice.Text + "\". Put the circuit in a new macro.", 5000); return; }
            }
            FlowSetMap(false);
            bool empty = cfg.Steps.Count == 0;
            flowRefitNext = true;
            if (!FlowInsertSteps(cfg.Steps.Count, st)) return;
            segMode.SelectedIndex = 4;
            if (empty && r.Tip != null && flowGraph != null)
            {
                // what's worth changing: a note above the graph
                var b = flowGraph.Bounds;
                var at = new PointF(b.X, b.Y - 100);
                flowNotes.Add(new FlowNote { Text = r.Tip, At = at, AtV = at });
                FlowNotesChanged();
            }
            CollectSettings(); cfg.Save();
            foreach (var v in FlowViews()) v.Canvas.FitView(true);
            Flash("\"" + r.Name + "\" is ready. Press G to try it without clicking, or " + Settings.KeyName(cfg.HkStart) + " to start it.", 7000);
        }
    }
}
