using System; using System.Collections.Generic; using System.Linq; using System.Text; using System.Threading; using System.Windows.Forms;
namespace AC { static class SimTest {
  static Random r;
  static void Body(StringBuilder s, int depth, bool loop, bool act, ref int budget) {
    int k = r.Next(1,4);
    for (int j=0;j<k && budget>0;j++) {
      budget--;
      int c = r.Next(depth>=3?5:17);
      switch(c) {
        case 0: s.AppendLine("set a = a + "+r.Next(1,4)); break;
        case 1: s.AppendLine("set b += "+r.Next(1,3)); break;
        case 2: s.AppendLine((r.Next(4)==0?"(off) ":"")+"set c = a - b"); break;
        case 3: if (loop) { s.AppendLine("if a > "+r.Next(3,30)); s.AppendLine(r.Next(2)==0?"break":"next"); s.AppendLine("end"); } else if (act) s.AppendLine("return"); else s.AppendLine("wait 1ms"); break;
        case 4: s.AppendLine("call Foo"); break;
        case 5: s.AppendLine((r.Next(6)==0?"(off) ":"")+"loop "+r.Next(1,4)); Body(s,depth+1,true,act,ref budget); s.AppendLine("end"); break;
        case 6: s.AppendLine("loop i"+depth+" from "+r.Next(0,3)+" to "+r.Next(0,4)); Body(s,depth+1,true,act,ref budget); s.AppendLine("end"); break;
        case 7: case 8: s.AppendLine("if a < "+r.Next(1,25)); Body(s,depth+1,loop,act,ref budget);
          if (r.Next(2)==0) { s.AppendLine("elseif b > "+r.Next(1,12)); Body(s,depth+1,loop,act,ref budget);} 
          if (r.Next(2)==0) { s.AppendLine("else"); Body(s,depth+1,loop,act,ref budget);} s.AppendLine("end"); break;
        case 9: s.AppendLine("set w"+depth+" = 0"); s.AppendLine("while w"+depth+" < "+r.Next(0,4)); s.AppendLine("set w"+depth+"++"); Body(s,depth+1,false,act,ref budget); s.AppendLine("end"); break;
        case 10: s.AppendLine("set u"+depth+" = 0"); s.AppendLine("until u"+depth+" >= "+r.Next(0,4)); s.AppendLine("set u"+depth+"++"); Body(s,depth+1,false,act,ref budget); s.AppendLine("end"); break;
        case 11: s.AppendLine("try"); Body(s,depth+1,loop,act,ref budget); if(r.Next(2)==0) s.AppendLine("waituntil a < 0 limit 3ms\nend"); s.AppendLine("iffails"); Body(s,depth+1,loop,act,ref budget); s.AppendLine("end"); break;
        case 12: s.AppendLine("choose value b"); s.AppendLine("case 2"); Body(s,depth+1,loop,act,ref budget); s.AppendLine("case 4"); Body(s,depth+1,loop,act,ref budget); if(r.Next(2)==0){ s.AppendLine("else"); Body(s,depth+1,loop,act,ref budget);} s.AppendLine("end"); break;
        case 13: s.AppendLine("group G"); Body(s,depth+1,false,act,ref budget); s.AppendLine("end"); break;
        case 14: s.AppendLine("run macro 2"); break;
        case 15: s.AppendLine("waituntil round > "+r.Next(0,3)+" limit 2ms"); if(r.Next(2)==0){ s.AppendLine("timedout"); Body(s,depth+1,loop,act,ref budget);} s.AppendLine("end"); break;
        case 16: if(depth==0 && !act) { s.AppendLine("counter "+r.Next(2,5)+(r.Next(3)==0?" stop":" goto 1")); } else s.AppendLine("set b++"); break;
      }
    }
  }
  static List<MacroStep> Parse(string t) { List<MacroStep> st; int l; string e; if(!MacroScript.TryParse(t,out st,out l,out e)) throw new Exception(e+" line "+l+"\n"+t); return st; }
  [STAThread] static int Main(string[] args) {
    int bad=0, total=0, N=int.Parse(args[0]), seed0=int.Parse(args[1]); long moves=0;
    var sub = Parse("set b += 1\nif b > 6\nset b = 0\nend\nloop 2\nset a++\nend\n");
    for (int seed=seed0; seed<seed0+N; seed++) {
      r = new Random(seed); var sb=new StringBuilder(); int budget=14;
      if (r.Next(4)==0) { sb.AppendLine("set q = 0"); }
      Body(sb,0,false,false,ref budget);
      if (r.Next(3)==0) { sb.AppendLine("set z++"); sb.AppendLine("repeat "+r.Next(2,4)+" from 1"); }
      if (r.Next(4)==0) { sb.AppendLine("if a < 9 goto 1"); }
      sb.AppendLine("action Foo"); budget=5; Body(sb,1,false,true,ref budget); sb.AppendLine("end");
      List<MacroStep> st; try { st = Parse(sb.ToString().Replace("call Foo", "call Foo")); } catch (Exception ex) { Console.WriteLine("PARSE "+ex.Message); bad++; continue; }
      total++;
      var arr = st.Select(x=>x.Clone()).ToArray(); var slots = new MacroStep[30][]; slots[1]=sub.ToArray(); slots[0]=arr;
      var job = new ClickJob { Mode=4, Steps=arr, SlotSteps=slots, MacroSpeed=1, MaxRounds=3, StartDelayMs=0, TimeSteps=true };
      ClickEngine.Start(job);
      int t0=Environment.TickCount; while (ClickEngine.IsRunning && Environment.TickCount-t0<1500) Thread.Sleep(2);
      ClickEngine.Stop(); Thread.Sleep(3);
      var real = ClickEngine.LastTape;
      var sim = new FlowSim(arr, new FlowSim.Options{ Slots=slots }, 1, true);
      while (sim.Rounds<3 && sim.Tape.Moves.Count<real.Moves.Count+real.Dropped+5 && sim.Next()) {}
      int n=Math.Min(real.Moves.Count, sim.Tape.Moves.Count); string why=null;
      if (real.Dropped>0) continue;
      for (int i=0;i<n && why==null;i++) if (real.Moves[i].Step!=sim.Tape.Moves[i].Step || real.Moves[i].Round!=sim.Tape.Moves[i].Round) why="move "+i+": real "+(real.Moves[i].Step+1)+" sim "+(sim.Tape.Moves[i].Step+1);
      if (why==null && Environment.TickCount-t0<1400 && Math.Abs(real.Moves.Count-sim.Tape.Moves.Count)>0) why="count real "+real.Moves.Count+" sim "+sim.Tape.Moves.Count+" "+sim.EndText;
      if (why==null && Environment.TickCount-t0<1400) { var a=new FlowPlayer(real); a.ToEnd(); var b=new FlowPlayer(sim.Tape); b.ToEnd();
        foreach (var kv in a.VarsNow) { double v; if (!b.VarsNow.TryGetValue(kv.Key,out v) || Math.Abs(v-kv.Value)>1e-6) why="var "+kv.Key+" "+kv.Value+" vs "+v; }
        foreach (var kv in a.Notes) { string v; b.Notes.TryGetValue(kv.Key,out v); if (why==null && v!=kv.Value && st[kv.Key].Kind==StepKind.Block) why="note "+(kv.Key+1)+" \""+kv.Value+"\" vs \""+v+"\""; } }
      moves+=n;
      if (why!=null) { bad++; if (bad<4) Console.WriteLine("SEED "+seed+": "+why+"\n"+string.Join("\n", MacroScript.ToText(st).Split('\n').Select((x,i)=>(i+1)+" "+x))); }
    }
    Console.WriteLine("macros "+total+" bad "+bad+" moves compared "+moves); return bad;
  } } }
