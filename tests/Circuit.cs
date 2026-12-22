using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AC
{
    // The Circuit tab with real runs in the real window (part of "checks.exe leaks circuit"). Make a folder "shots" next to
    // checks.exe and it also saves pictures of what you'd see.
    partial class MainForm
    {
        static void LeakShot(string name, Control c)
        {
            if (!Directory.Exists("shots")) return;
            Checks.Pump(250);
            var r = c.RectangleToScreen(c.ClientRectangle);
            using (var b = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(Path.Combine("shots", name + ".png"), ImageFormat.Png);
            }
        }

        void LeakMacro(string text)
        {
            FlowSetMap(false);
            cfg.Steps.Clear();
            RebuildSteps();
            FlowInsertSteps(0, LeakSteps(text).ToList());
            Checks.Pump(60);
        }

        /// <summary>Starts the macro like the Start key does, until it's over or the time is up.</summary>
        void LeakPlay(int ms, Action<int> during = null)
        {
            StartClicking(0);
            var sw = Stopwatch.StartNew();
            while (ClickEngine.IsRunning && sw.ElapsedMilliseconds < ms) { Checks.Pump(20); if (during != null) during((int)sw.ElapsedMilliseconds); }
            ClickEngine.Stop();
            Checks.Pump(400);
        }

        static bool LeakNear(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 90; }

        /// <summary>The rewind shows what the screen looked like at that moment.</summary>
        void LeakRewind()
        {
            Point way = Location;
            Location = new Point(10, 200);
            leakGame.BackColor = Color.DarkGreen; leakGame.TopMost = true;
            LeakMacro("set gold = 5\nloop 60\nmove 240,150\nwait 60ms\nset gold = gold + 3\nmove 600,240\nwait 60ms\nif round every 2\nend\nset gold = gold - 1\nend".Replace("if round every 2\nend\n", ""));
            var all = SystemInformation.VirtualScreen;
            Checks.Ok(cfg.FlowFilm, "runs remember the screen unless you say no");
            LeakPlay(4000, ms => { if (ms > 2000) leakGame.BackColor = Color.Firebrick; });
            Checks.Ok(flowLastRun != null && flowLastRun.Film != null && flowLastRun.Film.Count >= 2, "a run keeps pictures of the screen: " + (flowLastRun == null ? "no run" : flowLastRun.Film == null ? "no film" : flowLastRun.Film.Count + " pictures, " + flowLastRun.Film.Bytes / 1024 + " KB"));
            if (flowLastRun == null || flowLastRun.Film == null) { Location = way; return; }
            Func<double, Color> seen = ms =>
            {
                var b = flowLastRun.Film.At(ms);
                return b == null ? Color.Black : b.GetPixel((500 - all.X) * b.Width / all.Width, (200 - all.Y) * b.Height / all.Height);
            };
            Color first = seen(700), last = seen(flowLastRun.Length);
            Checks.Ok(LeakNear(first, Color.DarkGreen) && LeakNear(last, Color.Firebrick), "each moment has its own picture: " + first + " then " + last);
            Checks.Ok(flowPlay != null && flowPlay.Sim == null, "the timeline shows the run by itself");
            var tab = FlowViews().First();
            leakGame.TopMost = false; Activate(); BringToFront(); Checks.Pump(60);
            if (flowPlay != null)
            {
                flowPlay.SeekMs(1000); FlowShowPlayer(false);
                Checks.Ok(tab.Timeline.ChartVar == "gold", "the chart shows the variable that changes: " + tab.Timeline.ChartVar);
                Checks.Ok(tab.Canvas.ScreenShows, "the screen shows in the tab");
                LeakShot("rewind", this);
                FlowGhostRun(0); Checks.Pump(500); flowPlay.Playing = false;
                Checks.Ok(tab.Canvas.ScreenShows, "a ghost run shows the last run's screen at the same step");
            }
            FlowClosePlayer();
            FlowRewind(); flowPlay.SeekMs(1500); FlowShowPlayer(true);
            tab.Canvas.EnlargeScreen(); Checks.Pump(300);
            Checks.Ok(flowBig != null && flowBig.View.Canvas.ScreenShows, "a click on the small screen opens it full screen");
            if (flowBig == null) OpenFlowBig();
            LeakShot("rewind-big", flowBig);
            flowBig.View.Canvas.EnlargeScreen(); Checks.Pump(100);
            LeakShot("rewind-large", flowBig);
            flowBig.Close(); Checks.Pump(100);
            FlowForgetRun();
            leakGame.TopMost = false; leakGame.BackColor = Color.DarkGreen;
            Location = way;
            Activate();
        }

        /// <summary>Changing numbers while it runs: the run follows, the macro keeps them, one Undo takes them back.</summary>
        void LeakTune()
        {
            LeakMacro("loop 3\nwait 3000ms\nend\nstop");
            FlowPick(1);
            bool told = false;
            var sw = Stopwatch.StartNew();
            LeakPlay(9000, ms =>
            {
                if (told || ms < 300) return;
                told = true;
                Checks.Ok(FlowCanTune && FlowViews().First().Row != null, "a running macro can be changed");
                LeakShot("live", this);
                FlowTuneStep(1, KnobsOf(cfg.Steps[1]).First(), 100);
                FlowTuneSpeed(2);
            });
            Checks.Ok(sw.ElapsedMilliseconds < 6000, "the run follows a new wait: " + sw.ElapsedMilliseconds + " ms instead of 9000");
            Checks.Ok(cfg.Steps[1].Ms == 100 && cfg.MacroSpeed == 2, "the macro keeps the new numbers");
            cfg.MacroSpeed = 1; stepSpeedM.Value = 1;
            UndoSteps(); Checks.Pump(60);
            Checks.Ok(cfg.Steps[1].Ms == 3000, "one Undo takes them back: " + cfg.Steps[1].Ms);
            // laps, while it's in the loop
            LeakMacro("loop 1000\nwait 50ms\nend\nset over = 1\nstop");
            told = false;
            sw.Restart();
            LeakPlay(5000, ms => { if (!told && ms > 400) { told = true; FlowTuneStep(0, KnobsOf(cfg.Steps[0]).First(), 5); } });
            Checks.Ok(sw.ElapsedMilliseconds < 3500 && ClickEngine.VarsNow.ContainsKey("over"), "fewer laps end the loop it's in");
        }

        /// <summary>Notes stay with their macro, also when its steps change, and every ready-made circuit opens on the graph.</summary>
        void LeakIdeas()
        {
            var v = FlowViews().First();
            foreach (var r in FlowIdea.All)
            {
                int free = FreeSlot();
                Checks.Ok(free >= 0, "there's room for \"" + r.Name + "\"");
                if (free < 0) return;
                var got = Checks.IdeaPicks(r);
                for (int i = 0; i < got.Count; i++) if (r.Asks[i].Kind == Guide.Want.Picture) got[i].Crop = new Bitmap(targets[i % targets.Count].Path);
                Checks.Ok(SaveIdeaPictures(r, got), "its pictures are saved");
                FlowAddIdea(r, got, true);
                Checks.Pump(120);
                Checks.Ok(cfg.CurSlot == free && cfg.Steps.Count > 3 && cfg.SlotNames[free] == r.Name, "\"" + r.Name + "\" is in its own macro");
                foreach (var row in stepList.Rows.OfType<StepRow>()) Checks.Ok(string.IsNullOrEmpty(row.Problem), "\"" + r.Name + "\", step " + (row.Index + 1) + ": " + row.Problem);
                Checks.Ok(flowNotes.Count == 1 && flowNotes[0].Text == r.Tip, "\"" + r.Name + "\" has its note");
                if (r == FlowIdea.All[0] || r == FlowIdea.All[2]) LeakShot("idea-" + r.Name.Split(' ')[0], this);
            }
            int slot = cfg.CurSlot;
            flowNotes[0].At = new PointF(-140, 77); SaveFlowPlaces();
            FlowInsertSteps(1, LeakSteps("wait 5ms").ToList()); Checks.Pump(60);
            UndoSteps(); Checks.Pump(60);
            Checks.Ok(flowNotes.Count == 1 && flowNotes[0].At == new PointF(-140, 77), "a note stays through changes and Undo");
            SelectSlot(0); Checks.Pump(60);
            Checks.Ok(flowNotes.Count == 0, "a note belongs to its macro");
            SelectSlot(slot); Checks.Pump(60);
            Checks.Ok(flowNotes.Count == 1 && flowNotes[0].At == new PointF(-140, 77), "a note comes back with its macro");
            OpenFlowBig(); SelectSlot(Enumerable.Range(0, Settings.SlotCount).First(k => cfg.SlotNames[k] == FlowIdea.All[0].Name)); Checks.Pump(200);
            flowBig.View.Canvas.FitView(true);
            LeakShot("idea-big", flowBig);
            flowBig.Close(); Checks.Pump(60);
            foreach (var r in FlowIdea.All) for (int k = 0; k < Settings.SlotCount; k++) if (cfg.SlotNames[k] == r.Name) { cfg.Slots[k].Clear(); cfg.SlotNames[k] = "Macro " + (k + 1); cfg.FlowMeta[k] = ""; }
            SelectSlot(0);
            leakShut.Stop();
            using (var f = new RecipeForm("Ready-made circuits", "Pick one, then show it what it asks for. You get a whole macro you can change.", "macro", FlowIdea.All, "Macro 1", false, true)) { f.StartPosition = FormStartPosition.Manual; f.Location = new Point(200, 150); f.Show(); LeakShot("ideas", f); f.Close(); }
            leakShut.Start();
        }

        /// <summary>A check that has to run once, not over and over.</summary>
        static Action<int> LeakOnce(Action what) { bool ran = false; return i => { if (ran) return; ran = true; what(); }; }

        IEnumerable<Checks.Work> LeakCircuit()
        {
            SelectTab(TabFlow); Checks.Pump(150);
            yield return LeakJob("circuit: rewind with your screen", 1, LeakOnce(LeakRewind), 5);
            yield return LeakJob("circuit: changed while it runs", 1, LeakOnce(LeakTune), 5);
            yield return LeakJob("circuit: ideas and notes", 1, LeakOnce(LeakIdeas), 5);
            LeakMacro("loop 100\nset a++\nwait 40ms\nend");
            yield return LeakJob("circuit: pictures of a run", 5, i => { LeakPlay(900); FlowRewind(); Checks.Pump(40); FlowForgetRun(); ClickEngine.LastTape.Film = null; }, 0.4);
            yield return LeakJob("circuit: ideas window", 10, LeakOpen(ShowIdeas));
            yield return LeakJob("circuit: a note", 12, i => { flowNotes.Add(new FlowNote { Text = "Note " + i }); FlowNotesChanged(); Checks.Pump(15); flowNotes.Clear(); FlowNotesChanged(); Checks.Pump(5); });
        }
    }
}
