using System;
using System.Collections.Generic;
using System.Linq;

namespace AC
{
    /// <summary>Turns recorded key presses (with their real timing) into macro steps.</summary>
    static class MacroRecorder
    {
        /// <summary>A recorded event: a key (Vk), a mouse button (Mouse, Vk = 0 left / 1 right / 2 middle) or a wheel turn (Wheel != 0).</summary>
        public struct Ev
        {
            public int Vk; public bool Down; public int T;
            public bool Mouse; public int X, Y, Wheel;
            public int Look;   // a mouse press: what was under it (1 and up, see the recording's looks), 0 = none
            bool SameInput(Ev o) { return o.Mouse == Mouse && o.Vk == Vk && o.Wheel == 0; }
            public bool Matches(Ev o) { return Wheel == 0 && SameInput(o); }
        }

        public static int ModBit(int vk)
        {
            switch (vk)
            {
                case 0x11: case 0xA2: case 0xA3: return 1;   // Ctrl
                case 0x10: case 0xA0: case 0xA1: return 2;   // Shift
                case 0x12: case 0xA4: case 0xA5: return 4;   // Alt
                case 0x5B: case 0x5C: return 8;              // Windows
            }
            return 0;
        }

        static bool IsKeyKind(StepKind k) { return k == StepKind.Press || k == StepKind.Hold; }

        public static List<MacroStep> Compile(List<Ev> input)
        {
            var evs = input.ToList();

            // 1. Alt+Tab (switching back to Autoclicker) is not part of the macro: cut it and everything after
            var held = new HashSet<int>();
            int altAt = -1;
            for (int i = 0; i < evs.Count; i++)
            {
                var e = evs[i];
                if (e.Mouse) continue;
                if (e.Down)
                {
                    if (ModBit(e.Vk) == 4 && altAt < 0) altAt = i;
                    if (e.Vk == 0x09 && altAt >= 0) { evs = evs.Take(altAt).ToList(); break; }
                    held.Add(e.Vk);
                }
                else
                {
                    held.Remove(e.Vk);
                    if (ModBit(e.Vk) == 4) altAt = -1;
                }
            }

            // 2. keep only presses that have a release (drops keys/buttons still held when recording stopped)
            int n = evs.Count;
            var partner = new int[n];
            for (int i = 0; i < n; i++) partner[i] = -1;
            for (int i = 0; i < n; i++)
            {
                if (evs[i].Wheel != 0) { partner[i] = i; continue; }
                if (!evs[i].Down || partner[i] >= 0) continue;
                for (int j = i + 1; j < n; j++)
                {
                    if (!evs[j].Matches(evs[i])) continue;
                    if (!evs[j].Down) { partner[i] = j; partner[j] = i; }
                    break;
                }
            }
            var kept = new List<Ev>();
            var map = new int[n];
            for (int i = 0; i < n; i++) { map[i] = -1; if (partner[i] >= 0) { map[i] = kept.Count; kept.Add(evs[i]); } }
            var kpart = new int[kept.Count];
            for (int i = 0; i < n; i++) if (map[i] >= 0) kpart[map[i]] = map[partner[i]];
            if (kept.Count == 0) return new List<MacroStep>();

            // 3. turn events into steps, with waits for the gaps
            var steps = new List<MacroStep>();
            var used = new bool[kept.Count];
            int lastT = kept[0].T;
            int mx = int.MinValue, my = int.MinValue;   // where the mouse was last seen
            Func<int, int> nextFree = from => { for (int q = from; q < kept.Count; q++) if (!used[q]) return q; return -1; };
            for (int k = 0; k < kept.Count; k++)
            {
                if (used[k]) continue;
                var e = kept[k];
                used[k] = true;
                if (e.Wheel != 0)
                {
                    // one Scroll step for a quick run of wheel turns in the same direction
                    AddWait(steps, e.T - lastT);
                    int ticks = Math.Max(1, Math.Abs(e.Wheel) / 120);
                    int endT = e.T;
                    for (int q = nextFree(k + 1); q >= 0; q = nextFree(q + 1))
                    {
                        var w = kept[q];
                        if (w.Wheel == 0 || Math.Sign(w.Wheel) != Math.Sign(e.Wheel) || w.T - endT > 400) break;
                        ticks += Math.Max(1, Math.Abs(w.Wheel) / 120);
                        endT = w.T;
                        used[q] = true;
                    }
                    if (Math.Abs(e.X - mx) > 6 || Math.Abs(e.Y - my) > 6)
                        steps.Add(new MacroStep { Kind = StepKind.Move, At = true, X = e.X, Y = e.Y });
                    steps.Add(new MacroStep { Kind = StepKind.Scroll, Count = ticks, Button = e.Wheel > 0 ? 1 : 0 });
                    mx = e.X; my = e.Y;
                    lastT = endT;
                }
                else if (e.Mouse)
                {
                    // a mouse button press + release: a Click at that spot, or a Drag if the mouse moved
                    AddWait(steps, e.T - lastT);
                    var u = kept[kpart[k]];
                    used[kpart[k]] = true;
                    int dur = u.T - e.T;
                    if (Math.Abs(u.X - e.X) <= 6 && Math.Abs(u.Y - e.Y) <= 6)
                        steps.Add(new MacroStep { Kind = StepKind.Click, At = true, X = e.X, Y = e.Y, Button = e.Vk, Ms = dur >= 300 ? Round10(dur) : 0, RecLook = e.Look });
                    else
                        steps.Add(new MacroStep { Kind = StepKind.Drag, At = true, X = e.X, Y = e.Y, X2 = u.X, Y2 = u.Y, Button = e.Vk,
                                                  Ms = Round10(Math.Max(80, Math.Min(5000, dur))) });
                    mx = u.X; my = u.Y;
                    lastT = u.T;
                }
                else if (e.Down)
                {
                    AddWait(steps, e.T - lastT);
                    int nx = nextFree(k + 1);
                    if (nx >= 0 && nx == kpart[k])
                    {
                        int dur = kept[nx].T - e.T;
                        if (dur >= 300) steps.Add(new MacroStep { Kind = StepKind.Hold, Vk = e.Vk, Ms = Round10(dur) });
                        else steps.Add(new MacroStep { Kind = StepKind.Press, Vk = e.Vk });
                        used[nx] = true;
                        lastT = kept[nx].T;
                    }
                    else
                    {
                        steps.Add(new MacroStep { Kind = StepKind.Down, Vk = e.Vk });
                        lastT = e.T;
                    }
                }
                else
                {
                    AddWait(steps, e.T - lastT);
                    steps.Add(new MacroStep { Kind = StepKind.Up, Vk = e.Vk });
                    lastT = e.T;
                }
            }

            // 4. [Ctrl down] [Press C] [Ctrl up]  ->  [Press Ctrl + C]
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < steps.Count && !changed; i++)
                {
                    var d = steps[i];
                    int bit = ModBit(d.Vk);
                    if (d.Kind != StepKind.Down || bit == 0) continue;
                    int waits = 0;
                    int j = i + 1;
                    while (j < steps.Count && steps[j].Kind == StepKind.Wait) waits += steps[j++].Ms;
                    if (j >= steps.Count || !IsKeyKind(steps[j].Kind) || (steps[j].Mods & bit) != 0 || ModBit(steps[j].Vk) == bit) continue;
                    int k = j + 1;
                    while (k < steps.Count && steps[k].Kind == StepKind.Wait) waits += steps[k++].Ms;
                    if (k >= steps.Count || steps[k].Kind != StepKind.Up || steps[k].Vk != d.Vk || waits > 500) continue;
                    steps[j].Mods |= bit;
                    steps.RemoveRange(j + 1, k - j);
                    steps.RemoveRange(i, j - i);
                    changed = true;
                }
            }
            return steps;
        }

        static int Round10(int ms) { return Math.Max(10, (int)Math.Round(ms / 10.0) * 10); }

        static void AddWait(List<MacroStep> steps, int gap)
        {
            if (gap > 60) steps.Add(new MacroStep { Kind = StepKind.Wait, Ms = Round10(gap) });
        }
    }
}
