using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace AC
{
    // The ghost run (FlowSim) has to do what the real engine does. This writes random macros out of every kind of block,
    // plays each one both ways and compares every step, every variable and what every block said.
    static partial class Checks
    {
        static Random dice;

        static string Pick(int oneIn, string text) { return dice.Next(oneIn) == 0 ? text : ""; }

        static void Body(StringBuilder s, int depth, bool loop, bool action, ref int budget)
        {
            int k = dice.Next(1, 4);
            for (int j = 0; j < k && budget > 0; j++)
            {
                budget--;
                switch (dice.Next(depth >= 3 ? 5 : 17))
                {
                    case 0: s.AppendLine("set a = a + " + dice.Next(1, 4)); break;
                    case 1: s.AppendLine("set b += " + dice.Next(1, 3)); break;
                    case 2: s.AppendLine(Pick(4, "(off) ") + "set c = a - b"); break;
                    case 3:
                        if (loop) s.AppendLine("if a > " + dice.Next(3, 30) + "\n" + (dice.Next(2) == 0 ? "break" : "next") + "\nend");
                        else s.AppendLine(action ? "return" : "wait 1ms");
                        break;
                    case 4:
                        if (!withPlaces || dice.Next(3) == 0) s.AppendLine("call Foo");
                        else if (action) s.AppendLine("if at " + "ABC"[dice.Next(3)] + "\nset e++\nend");   // Go to inside a place could go round for good
                        else s.AppendLine(dice.Next(3) == 0 ? (dice.Next(2) == 0 ? "playplace" : "playmap limit 300ms") : dice.Next(8) == 0 ? "set p = 3" : "goto " + "ABC"[dice.Next(3)]);
                        break;
                    case 5: s.AppendLine(Pick(6, "(off) ") + "loop " + dice.Next(1, 4)); Body(s, depth + 1, true, action, ref budget); s.AppendLine("end"); break;
                    case 6: s.AppendLine("loop i" + depth + " from " + dice.Next(0, 3) + " to " + dice.Next(0, 4)); Body(s, depth + 1, true, action, ref budget); s.AppendLine("end"); break;
                    case 7:
                    case 8:
                        s.AppendLine("if a < " + dice.Next(1, 25)); Body(s, depth + 1, loop, action, ref budget);
                        if (dice.Next(2) == 0) { s.AppendLine("elseif b > " + dice.Next(1, 12)); Body(s, depth + 1, loop, action, ref budget); }
                        if (dice.Next(2) == 0) { s.AppendLine("else"); Body(s, depth + 1, loop, action, ref budget); }
                        s.AppendLine("end");
                        break;
                    case 9: s.AppendLine("set w" + depth + " = 0\nwhile w" + depth + " < " + dice.Next(0, 4) + "\nset w" + depth + "++"); Body(s, depth + 1, false, action, ref budget); s.AppendLine("end"); break;
                    case 10: s.AppendLine("set u" + depth + " = 0\nuntil u" + depth + " >= " + dice.Next(0, 4) + "\nset u" + depth + "++"); Body(s, depth + 1, false, action, ref budget); s.AppendLine("end"); break;
                    case 11:
                        s.AppendLine("try"); Body(s, depth + 1, loop, action, ref budget);
                        if (dice.Next(2) == 0) s.AppendLine("waituntil a < 0 limit 3ms\nend");
                        s.AppendLine("iffails"); Body(s, depth + 1, loop, action, ref budget);
                        s.AppendLine("end");
                        break;
                    case 12:
                        s.AppendLine("choose value b\ncase 2"); Body(s, depth + 1, loop, action, ref budget);
                        s.AppendLine("case 4"); Body(s, depth + 1, loop, action, ref budget);
                        if (dice.Next(2) == 0) { s.AppendLine("else"); Body(s, depth + 1, loop, action, ref budget); }
                        s.AppendLine("end");
                        break;
                    case 13: s.AppendLine("group G"); Body(s, depth + 1, false, action, ref budget); s.AppendLine("end"); break;
                    case 14: s.AppendLine("run macro 2"); break;
                    case 15:
                        s.AppendLine("waituntil round > " + dice.Next(0, 3) + " limit 2ms");
                        if (dice.Next(2) == 0) { s.AppendLine("timedout"); Body(s, depth + 1, loop, action, ref budget); }
                        s.AppendLine("end");
                        break;
                    case 16: s.AppendLine(depth == 0 && !action ? "counter " + dice.Next(2, 5) + (dice.Next(3) == 0 ? " stop" : " goto 1") : "set b++"); break;
                }
            }
        }

        static bool withPlaces;

        static string RandomMacro()
        {
            var s = new StringBuilder();
            int budget = 14;
            withPlaces = dice.Next(2) == 0;
            if (dice.Next(4) == 0) s.AppendLine("set q = 0");
            Body(s, 0, false, false, ref budget);
            if (dice.Next(3) == 0) s.AppendLine("set z++\nrepeat " + dice.Next(2, 4) + " from 1");
            if (dice.Next(4) == 0) s.AppendLine("if a < 9 goto 1");
            s.AppendLine("action Foo"); budget = 5; Body(s, 1, false, true, ref budget); s.AppendLine("end");
            if (withPlaces)
            {
                // places told by a variable: A to B to C and round again, a shortcut that doesn't work and one that leads
                // somewhere else, and Lost for when it's on no place at all
                foreach (var n in new[] { "A 0", "B 1", "C 2" })
                {
                    s.AppendLine("place " + n[0] + " when p = " + n[2]); budget = 3;
                    if (dice.Next(3) > 0) Body(s, 2, false, true, ref budget);
                    if (dice.Next(3) == 0) s.AppendLine("set p = " + dice.Next(0, 4));
                    s.AppendLine("end");
                }
                s.AppendLine("way A to B limit 3ms\nset p = 1\nend\nway B to C limit 3ms\nset d++\nset p = 2\nend\nway C to A limit 3ms\nset p = 0\nend");
                if (dice.Next(2) == 0) s.AppendLine("way A to C limit 3ms\nset d++\nend");
                if (dice.Next(4) == 0) s.AppendLine("way C to B limit 3ms\nset p = 0\nend");
                if (dice.Next(4) == 0) s.AppendLine("way B to A limit 3ms\nwaituntil a < 0 limit 1ms\nend\nset p = 0\nend");
                s.AppendLine("lost after 1ms\nset p = " + dice.Next(0, 3) + "\nend");
            }
            return s.ToString();
        }

        static int EngineAgainstGhost(int count, int seed0)
        {
            const int Longest = 1500;   // ms: a macro still going then is only compared as far as it got
            int total = 0, wrong = 0; long moves = 0;
            var other = M("set b += 1\nif b > 6\nset b = 0\nend\nloop 2\nset a++\nend\n");
            for (int seed = seed0; seed < seed0 + count; seed++)
            {
                dice = new Random(seed);
                var st = M(RandomMacro()).ToArray();
                var slots = new MacroStep[Settings.SlotCount][];
                slots[0] = st; slots[1] = other.ToArray();
                ClickEngine.ForgetWays();
                ClickEngine.Start(new ClickJob { Mode = 4, Steps = st, SlotSteps = slots, MacroSpeed = 1, MaxRounds = 3, StartDelayMs = 0, TimeSteps = true });
                int t0 = Environment.TickCount;
                while (ClickEngine.IsRunning && Environment.TickCount - t0 < Longest) Thread.Sleep(2);
                bool over = Environment.TickCount - t0 < Longest - 100;
                ClickEngine.Stop();
                Thread.Sleep(3);
                var real = ClickEngine.LastTape;
                if (real.Dropped > 0) continue;
                var sim = new FlowSim(st, new FlowSim.Options { Slots = slots }, 1, true);
                while (sim.Rounds < 3 && sim.Tape.Moves.Count < real.Moves.Count + 5 && sim.Next()) { }
                string why = Difference(real, sim, st, over);
                total++;
                moves += Math.Min(real.Moves.Count, sim.Tape.Moves.Count);
                if (why == null) continue;
                if (++wrong <= 3) Console.WriteLine("FAILED: seed " + seed + ": " + why + "\n" + string.Join("\n", MacroScript.ToText(st).Split('\n').Select((x, i) => (i + 1) + " " + x)));
            }
            Console.WriteLine((wrong == 0 && total > 0 ? "ok      " : "FAILED  ") + "engine against ghost: " + total + " macros, " + moves + " steps compared, " + wrong + " different");
            return total == 0 ? 1 : wrong;
        }

        static string Difference(FlowTape real, FlowSim sim, MacroStep[] st, bool over)
        {
            var ghost = sim.Tape;
            for (int i = 0; i < Math.Min(real.Moves.Count, ghost.Moves.Count); i++)
                if (real.Moves[i].Step != ghost.Moves[i].Step || real.Moves[i].Round != ghost.Moves[i].Round)
                    return "move " + i + ": the engine is at step " + (real.Moves[i].Step + 1) + ", the ghost at " + (ghost.Moves[i].Step + 1);
            if (!over) return null;
            if (real.Moves.Count != ghost.Moves.Count) return "the engine made " + real.Moves.Count + " moves, the ghost " + ghost.Moves.Count + " " + sim.EndText;
            var a = new FlowPlayer(real); a.ToEnd();
            var b = new FlowPlayer(ghost); b.ToEnd();
            foreach (var kv in a.VarsNow)
            {
                double v;
                if (!b.VarsNow.TryGetValue(kv.Key, out v) || Math.Abs(v - kv.Value) > 1e-6) return kv.Key + " is " + kv.Value + " in the engine, " + v + " in the ghost";
            }
            foreach (var kv in a.Notes)
            {
                string v;
                b.Notes.TryGetValue(kv.Key, out v);
                if (v != kv.Value && st[kv.Key].Kind == StepKind.Block) return "step " + (kv.Key + 1) + " says \"" + kv.Value + "\" in the engine, \"" + v + "\" in the ghost";
            }
            return null;
        }
    }
}
