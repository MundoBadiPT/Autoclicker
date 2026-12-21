using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Macro version history: the last 10 saved versions of each macro, one click to bring one back.
    partial class MainForm
    {
        /// <summary>Keeps the current version of one macro (or all of them with -1) in its history.</summary>
        void KeepVersions(int slot = -1)
        {
            for (int i = 0; i < Settings.SlotCount; i++)
                if (slot < 0 || i == slot) MacroHistory.Save(currentSession, i, cfg.SlotNames[i], cfg.Slots[i]);
        }

        /// <summary>The "Version history" part of the macro menu: one item per kept version, newest first.</summary>
        ToolStripMenuItem VersionMenu(int k)
        {
            var pad = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5));
            var menu = new ToolStripMenuItem("Version history") { Padding = pad };
            ((ToolStripDropDownMenu)menu.DropDown).ShowImageMargin = false;
            menu.DropDown.Renderer = new Tray.DarkRenderer();
            var list = MacroHistory.Load(currentSession, k);
            string now = cfg.Slots[k].Count > 0 ? Settings.StepsText(cfg.Slots[k]) : "";
            foreach (var v in list)
            {
                bool same = v.Raw == now;
                int n = v.Count;
                var it = new ToolStripMenuItem(MacroHistory.WhenText(v.When) + "   ·   " + n + (n == 1 ? " step" : " steps") + (same ? "   (what you have now)" : ""))
                {
                    Padding = pad,
                    Enabled = !same
                };
                var vv = v;
                it.Click += (s, e) => BeginInvoke(new Action(() => RestoreVersion(k, vv)));
                menu.DropDownItems.Add(it);
            }
            if (list.Count == 0)
            {
                menu.DropDownItems.Add(new ToolStripMenuItem("Nothing kept yet") { Enabled = false, Padding = pad });
                menu.DropDownItems.Add(new ToolStripMenuItem("A version is kept when you save, load or run") { Enabled = false, Padding = pad });
            }
            else
            {
                menu.DropDownItems.Add(new ToolStripSeparator());
                menu.DropDownItems.Add(new ToolStripMenuItem("Keeps the last " + MacroHistory.Keep + ". Undo works after a restore.") { Enabled = false, Padding = pad });
            }
            return menu;
        }

        void RestoreVersion(int k, MacroHistory.Version v)
        {
            if (ClickEngine.IsRunning || recording || k != cfg.CurSlot) return;
            KeepVersions(k);   // what you have now stays in the history too
            var steps = v.Steps;
            FlowStepsReplaced(steps);
            cfg.Steps.Clear();
            cfg.Steps.AddRange(steps);
            RebuildSteps();
            cfg.Save();
            StepsCommitted();
            Flash("Restored " + cfg.SlotNames[k] + " from " + MacroHistory.WhenText(v.When) + " (" + steps.Count + " steps). Undo takes it back.");
        }
    }
}
