using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace AC
{
    // Editing on the screen (SeqStage), used like you do: with the mouse and the keyboard, in the real window.
    partial class MainForm
    {
        void StageDo(string what, params object[] with)
        {
            typeof(SeqStage).GetMethod(what, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, with);
        }

        void StageKey(Keys k) { StageDo("ProcessCmdKey", new Message(), k); }

        /// <summary>Presses the mouse at a spot of the screen, moves it, and lets go.</summary>
        void StageDrag(int x, int y, int x2, int y2)
        {
            var all = SystemInformation.VirtualScreen;
            Func<int, int, MouseButtons, int, MouseEventArgs> at = (a, b, m, wheel) => new MouseEventArgs(m, 1, a - all.X, b - all.Y, wheel);
            StageDo("OnMouseMove", at(x, y, MouseButtons.None, 0));
            StageDo("OnMouseDown", at(x, y, MouseButtons.Left, 0));
            if (x != x2 || y != y2) for (int k = 1; k <= 4; k++) StageDo("OnMouseMove", at(x + (x2 - x) * k / 4, y + (y2 - y) * k / 4, MouseButtons.Left, 0));
            StageDo("OnMouseUp", at(x2, y2, MouseButtons.Left, 0));
        }

        void StageWheel(int x, int y, int dir)
        {
            var all = SystemInformation.VirtualScreen;
            StageDo("OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, x - all.X, y - all.Y, dir * 120));
        }

        void StageEdits()
        {
            var keep = cfg.Points.Select(p => p.Clone()).ToList();
            cfg.Points.Clear();
            cfg.Points.Add(new ClickPoint { X = 300, Y = 300, ExtraMs = 100 });
            cfg.Points.Add(new ClickPoint { X = 500, Y = 400, ExtraMs = 200, Kind = 2, X2 = 600, Y2 = 450, HoldMs = 100 });
            cfg.Points.Add(new ClickPoint { X = 300, Y = 500, ExtraMs = 300 });
            RebuildPoints(); Checks.Pump(400); TrackNow();
            OpenStage();
            Checks.Pump(200);
            LeakShot("stage-open", stage);
            Checks.Ok(stage != null && stage.Visible && !Visible, "on the screen: it's open and this window is out of the way");
            if (stage == null) return;
            StageDrag(300, 300, 340, 320);
            Checks.Ok(cfg.Points[0].X == 340 && cfg.Points[0].Y == 320, "a drag moves a point: " + cfg.Points[0].X + ", " + cfg.Points[0].Y);
            StageDrag(500, 400, 510, 410);
            Checks.Ok(cfg.Points[1].X == 510 && cfg.Points[1].X2 == 610 && cfg.Points[1].Y2 == 460, "a drag's end goes along with it");
            StageDrag(610, 460, 700, 460);
            Checks.Ok(cfg.Points[1].X == 510 && cfg.Points[1].X2 == 700, "...or moves alone");
            StageWheel(340, 320, 1);
            Checks.Ok(cfg.Points[0].ExtraMs == 150, "the wheel changes the wait: " + cfg.Points[0].ExtraMs);
            StageKey(Keys.Escape);   // nothing picked, so a new one goes to the end
            StageDrag(700, 300, 700, 300);
            Checks.Ok(cfg.Points.Count == 4 && cfg.Points[3].X == 700 && cfg.Points[3].Y == 300, "a click on an empty place adds a point: " + cfg.Points.Count);
            TrackNow();
            StageKey(Keys.Shift | Keys.Right);
            Checks.Ok(cfg.Points[3].X == 710, "Shift and an arrow move it 10 further");
            StageKey(Keys.Control | Keys.Z);
            Checks.Ok(cfg.Points.Count == 4 && cfg.Points[3].X == 700, "Undo takes the last change back: " + (cfg.Points.Count == 4 ? cfg.Points[3].X : -1));
            StageKey(Keys.Control | Keys.Y);
            Checks.Ok(cfg.Points[3].X == 710, "Redo brings it again");
            StageKey(Keys.Delete);
            Checks.Ok(cfg.Points.Count == 3, "Delete takes the picked one out: " + cfg.Points.Count);
            var m = StageMenu(new List<int> { 0 });
            Checks.Ok(m.Items.Count > 10, "a point has its menu");
            m.Dispose();
            var plan = StagePlan();
            Checks.Ok(plan.Key.Count == 3 && plan.Value > 600 && plan.Key[1][1] > plan.Key[0][1], "it plays all three, in order");
            StageKey(Keys.Space); Checks.Pump(300);
            LeakShot("stage", stage);
            StageKey(Keys.Escape);
            Checks.Ok(stage != null, "Esc stops the preview first");
            StageKey(Keys.Escape); if (stage != null) StageKey(Keys.Escape);
            Checks.Pump(250);
            Checks.Ok(stage == null && Visible && !picking, "Esc closes it, and this window is back");
            Checks.Ok(pointList.Rows.OfType<PointRow>().Count() == 3, "the list shows what changed");
            cfg.Points.Clear(); cfg.Points.AddRange(keep);
            RebuildPoints(); Checks.Pump(300);
        }
    }
}
