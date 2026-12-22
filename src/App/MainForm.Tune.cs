using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AC
{
    // Circuit tab: changing the macro while it runs. The numbers under the graph go to the run and to the saved macro at
    // the same time. One Undo takes back everything you changed during a run.
    partial class MainForm
    {
        bool flowTuned;

        /// <summary>The macro on the graph is running (as itself, not a test and not step by step).</summary>
        bool FlowCanTune { get { return ClickEngine.IsRunning && runMacro && !runIsTest && !runAlone && runSlot == cfg.CurSlot && runStepCount == cfg.Steps.Count; } }

        /// <summary>One number of a step that can change while it runs.</summary>
        class Knob { public string Name; public double Min, Max; public Func<double, double> By; public Func<MacroStep, double> Get; public Action<MacroStep, double> Set; }

        static readonly Func<double, double> KnobMs = v => v >= 5000 ? 500 : v >= 1000 ? 100 : v >= 200 ? 50 : 10;

        static IEnumerable<Knob> KnobsOf(MacroStep s)
        {
            if (s.Kind == StepKind.Wait || s.Kind == StepKind.Hold)
            {
                string what = s.Kind == StepKind.Wait ? "Wait" : "Hold";
                int most = 3600000;
                if (s.Ms2 > s.Ms)
                {
                    // the run may read them at any moment: the first one never passes the second
                    yield return new Knob { Name = what + " from (ms)", Max = most, By = KnobMs, Get = x => x.Ms, Set = (x, v) => { if (v > x.Ms2) x.Ms2 = (int)v; x.Ms = (int)v; } };
                    yield return new Knob { Name = "to", Max = most, By = KnobMs, Get = x => x.Ms2, Set = (x, v) => { if (v < x.Ms) x.Ms = (int)v; x.Ms2 = (int)v; } };
                }
                else yield return new Knob { Name = what + " (ms)", Max = most, By = KnobMs, Get = x => x.Ms, Set = (x, v) => x.Ms = (int)v };
            }
            else if (s.Kind == StepKind.Block && Logic.BT(s) == BlockType.Loop && s.X != 2 && s.Count > 0)
                yield return new Knob { Name = "Laps", Min = 1, Max = 1000000, By = v => v >= 1000 ? 100 : v >= 100 ? 10 : 1, Get = x => x.Count, Set = (x, v) => x.Count = (int)v };
            else if (s.Kind == StepKind.Scroll || s.Kind == StepKind.Repeat)
                yield return new Knob { Name = s.Kind == StepKind.Scroll ? "Ticks" : "Times", Min = 1, Max = s.Kind == StepKind.Scroll ? 100 : 100000, By = v => 1, Get = x => x.Count, Set = (x, v) => x.Count = (int)v };
        }

        /// <summary>The bar under the graph while the macro runs: the picked step's numbers, and the macro's speed.</summary>
        Control FlowTuneBar(int step)
        {
            var bar = new GlassPanel { BackColor = Theme.Bg };
            var knobs = step < 0 ? new List<Knob>() : KnobsOf(cfg.Steps[step]).ToList();
            var items = new List<Control>(); var widths = new List<float>();
            Action<Control, float> add = (c, w) => { c.BackColor = Theme.Bg; bar.Controls.Add(c); items.Add(c); widths.Add(w); };
            Func<string, bool, TextLabel> label = (t, strong) => new TextLabel { Text = t, TextFont = Theme.F(11.5f, strong), Color = strong ? Theme.Text : Theme.Muted, Align = StringAlignment.Near };
            Action<string, float, Stepper, string> number = (name, w, st, tip) =>
            {
                add(label(name, false), w);
                st.AccessibleNameText = name;
                st.FontPx = 12.5f;
                add(st, 104);
                tips.SetToolTip(st, tip);
            };
            foreach (var k in knobs)
            {
                var knob = k;
                var box = new Stepper { StepFn = knob.By };
                box.SetRange(knob.Min, knob.Max);
                box.Value = knob.Get(cfg.Steps[step]);
                box.ValueChanged += (s, e) => FlowTuneStep(step, knob, box.Value);
                number(knob.Name, knob.Name.Length * 6.6f + 6, box, "Changes step " + (step + 1) + " right now, from its next turn on");
            }
            var speed = new Stepper { Decimals = 2, StepFn = v => 0.25 };
            speed.SetRange(0.25, 4);
            speed.Value = cfg.MacroSpeed;
            speed.ValueChanged += (s, e) => FlowTuneSpeed(speed.Value);
            number("Speed", 40, speed, "The whole macro's speed right now: 2 = twice as fast, 0.5 = half speed");
            var say = label(knobs.Count > 0 ? "" : step < 0 ? "Pick a wait, a hold or a loop to change it live" : "Step " + (step + 1) + " has nothing to change live", false);
            add(say, 0);
            // the window's tooltips would hold on to the number boxes of every bar there ever was
            bar.Disposed += (s, e) => { foreach (var c in items) tips.SetToolTip(c, null); };
            bar.Layout += (s, e) =>
            {
                float x = 4;
                for (int i = 0; i < items.Count; i++)
                {
                    float w = i == items.Count - 1 ? Math.Max(10, bar.Width / Theme.Scale - x - 4) : widths[i];
                    items[i].Bounds = new Rectangle(Theme.S(x), Theme.S(6), Theme.S(w), Theme.S(30));
                    x += w + (items[i] is Stepper ? 14 : 4);
                }
            };
            return bar;
        }

        /// <summary>A number of a step changed while it runs: the run and the saved macro both get it.</summary>
        void FlowTuneStep(int step, Knob knob, double v)
        {
            if (!FlowCanTune || step < 0 || step >= cfg.Steps.Count) return;
            if (!ClickEngine.TuneStep(step, s => knob.Set(s, v))) return;
            knob.Set(cfg.Steps[step], v);
            flowTuned = true;
            FlowTuneDraw();
        }

        void FlowTuneSpeed(double v)
        {
            if (!FlowCanTune || !ClickEngine.TuneSpeed(v, (int)cfg.MacroGapMs)) return;
            cfg.MacroSpeed = v;
            if (stepSpeedM != null) stepSpeedM.Value = v;
        }

        bool flowTuneDraw;

        /// <summary>The block shows its new number too (once, after a burst of changes).</summary>
        void FlowTuneDraw()
        {
            if (flowTuneDraw) return;
            flowTuneDraw = true;
            BeginInvoke(new Action(() => { flowTuneDraw = false; if (!IsDisposed && FlowShowing) RedrawFlowGraphs(); }));
        }

        /// <summary>The run is over: the Macro tab's rows show the new numbers, and one Undo takes them all back.</summary>
        void FlowTuneOver()
        {
            if (!flowTuned) return;
            flowTuned = false;
            StepsCommitted();
            RebuildSteps();
            cfg.Save();
            Flash("Your changes during the run are saved. Ctrl+Z takes them back.", 5000);
        }
    }
}
