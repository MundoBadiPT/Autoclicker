using System;
using System.Collections.Generic;
using System.Linq;

namespace AC
{
    /// <summary>Turns recorded key presses (with their real timing) into macro steps.</summary>
    static class MacroRecorder
    {
        public struct Ev { public int Vk; public bool Down; public int T; }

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

            // 2. keep only presses that have a release (drops keys still held when recording stopped)
            int n = evs.Count;
            var partner = new int[n];
            for (int i = 0; i < n; i++) partner[i] = -1;
            for (int i = 0; i < n; i++)
            {
                if (!evs[i].Down || partner[i] >= 0) continue;
                for (int j = i + 1; j < n; j++)
                {
                    if (evs[j].Vk != evs[i].Vk) continue;
                    if (!evs[j].Down) { partner[i] = j; partner[j] = i; }
                    break;
                }
            }
            var kept = new List<Ev>();
            for (int i = 0; i < n; i++) if (partner[i] >= 0) kept.Add(evs[i]);
            if (kept.Count == 0) return new List<MacroStep>();

            // 3. turn events into steps, with waits for the gaps
            var steps = new List<MacroStep>();
            int lastT = kept[0].T;
            for (int k = 0; k < kept.Count; k++)
            {
                var e = kept[k];
                AddWait(steps, e.T - lastT);
                if (e.Down)
                {
                    bool next = k + 1 < kept.Count && !kept[k + 1].Down && kept[k + 1].Vk == e.Vk;
                    if (next)
                    {
                        int dur = kept[k + 1].T - e.T;
                        if (dur >= 300) steps.Add(new MacroStep { Kind = StepKind.Hold, Vk = e.Vk, Ms = Round10(dur) });
                        else steps.Add(new MacroStep { Kind = StepKind.Press, Vk = e.Vk });
                        lastT = kept[k + 1].T;
                        k++;
                    }
                    else
                    {
                        steps.Add(new MacroStep { Kind = StepKind.Down, Vk = e.Vk });
                        lastT = e.T;
                    }
                }
                else
                {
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
