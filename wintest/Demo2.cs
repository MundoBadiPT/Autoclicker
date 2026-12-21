using System; using System.Collections.Generic; using System.Linq;
namespace AC { static class Demo2 { [STAThread] static int Main(string[] a){ int l; string e; 
 string t="set gold = 0\nloop 4\nclick left at 500,640\nwait 150-250ms\nset gold += 5\nif gold >= 10\nset rich++\nelse\nwait 100ms\nend\nend\nif round >= 3\nstop\nend";
 List<MacroStep> s; if(!MacroScript.TryParse(t,out s,out l,out e)) { Console.WriteLine(e+" "+l); return 1; }
 List<MacroStep> s2; MacroScript.TryParse("press E\nwait 250ms\npress Enter",out s2,out l,out e);
 List<MacroStep> s3; MacroScript.TryParse("whenever hp < 30 every 500ms\npress H\nend\nloop forever\nclick left\nwait 100ms\nend",out s3,out l,out e);
 var c=new Settings(); c.Slots[0]=s; c.Slots[1]=s2; c.Slots[2]=s3; c.SlotNames[0]="Farm"; c.SlotNames[1]="Buy seeds"; c.SlotNames[2]="Heal bot"; c.SlotVars[0]="hp=100;bag=0"; c.Mode=4; c.Tab=7; c.TutorialSeen=true; c.Save(); Console.WriteLine("saved"); return 0; } } }
