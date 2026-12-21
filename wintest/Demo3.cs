using System; using System.Collections.Generic; using System.Linq;
namespace AC { static class Demo3 { [STAThread] static int Main(string[] a){ int l; string e; 
 string t="loop 4\nclick left at 700,300\nwait 150-250ms\nwait 300ms\nclick left at 1100,700\nset gold += 5\nend\npress E\nwait 2000ms\nwaitimage \"Sell\" appears+click\nwhile image \"Boss\"\npress F\nwait 200ms\nend\nif image \"Kicked\"\nstop\nend\ndrag left 200,200 -> 900,800\nwait 1000ms";
 List<MacroStep> s; if(!MacroScript.TryParse(t,out s,out l,out e)) { Console.WriteLine(e+" "+l); return 1; }
 var c=new Settings(); c.Slots[0]=s; c.SlotNames[0]="Farm"; c.Mode=4; c.Tab=7; c.TutorialSeen=true; c.Save(); Console.WriteLine("saved"); return 0; } } }
