using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
namespace AC {
class Game : Form {
  public static volatile string At="Menu"; public static volatile bool ShopBroken, Popup; public static int Buys, Hits, Wins, Gold=120; static string next; static double when; static readonly Stopwatch W=Stopwatch.StartNew(); public static readonly List<string> Trail=new List<string>();
  struct B { public string T,To; public Rectangle R; public Color C; }
  static List<B> Btns(){ var l=new List<B>(); Action<string,string,int,int,int,int,int> add=(t,to,x,y,w,h,c)=>l.Add(new B{T=t,To=to,R=new Rectangle(x,y,w,h),C=Color.FromArgb(255,Color.FromArgb(c))});
    if(Popup){ return l; }
    if(At=="Menu"){ add("Shop","Shop",340,130,280,70,0x3C78D2); add("Fight","Fight",340,220,280,70,0xC8463C); add("Settings","Settings",340,310,280,70,0x505878); }
    if(At=="Shop"){ add("Buy","buy",600,150,200,80,0x28965A); add("Back","Menu",60,380,160,56,0x505878); }
    if(At=="Settings") add("Back","Menu",60,380,160,56,0x505878);
    if(At=="Fight") add("Boss","hit",390,120,180,180,0xC84650);
    if(At=="Win"){ add("Menu","Menu",300,330,170,64,0x505878); add("Shop","Shop",490,330,170,64,0x3C78D2); }
    return l; }
  static void Go(string to){ next=to; when=W.Elapsed.TotalMilliseconds+450; At="Loading"; lock(Trail) Trail.Add(to); }
  public Game(){ Text="Test game"; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; Bounds=new Rectangle(10,10,960,470); DoubleBuffered=true; KeyPreview=true;
    MouseDown+=(s,e)=>{ foreach(var b in Btns()) if(b.R.Contains(e.Location)){ if(b.To=="buy"){ Buys++; Gold-=10; } else if(b.To=="hit"){ Hits++; if(Hits%5==0){ Wins++; Gold+=50; Go("Win"); } } else if(b.To=="Shop"&&At=="Menu"&&ShopBroken){ } else Go(b.To); break; } Invalidate(); };
    KeyDown+=(s,e)=>{ if(e.KeyCode==Keys.Escape){ if(Popup) Popup=false; } Invalidate(); };
    var t=new System.Windows.Forms.Timer{Interval=33}; t.Tick+=(s,e)=>{ if(At=="Loading"&&W.Elapsed.TotalMilliseconds>when) At=next; Invalidate(); }; t.Start(); }
  protected override void OnPaint(PaintEventArgs e){ var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; string at=At; double now=W.Elapsed.TotalSeconds;
    Color a=Color.FromArgb(24,30,58), b=Color.FromArgb(50,40,96); if(at=="Shop"){ a=Color.FromArgb(20,60,70); b=Color.FromArgb(16,34,60);} if(at=="Fight"){ a=Color.FromArgb(74,24,34); b=Color.FromArgb(30,14,30);} if(at=="Win"){ a=Color.FromArgb(96,80,20); b=Color.FromArgb(30,60,40);} if(at=="Settings"){ a=Color.FromArgb(40,44,56); b=Color.FromArgb(28,30,40);} if(at=="Loading"){ a=b=Color.Black; }
    using(var br=new LinearGradientBrush(ClientRectangle,a,b,90f)) g.FillRectangle(br,ClientRectangle);
    using(var f=new Font("Segoe UI",30,FontStyle.Bold)) using(var f2=new Font("Segoe UI",15,FontStyle.Bold)) using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
      if(at=="Loading"){ g.DrawString("Loading...",f2,Brushes.Gray,new Rectangle(0,0,Width,Height),sf); return; }
      // sparks that always move
      for(int i=0;i<14;i++) using(var br=new SolidBrush(Color.FromArgb(120,255,255,255))) g.FillEllipse(br,(float)((i*83+now*40*(1+i%3))%960),(float)((i*57+now*22)%470),6,6);
      g.DrawString(at=="Menu"?"TINY QUEST":at=="Win"?"YOU WON!":at.ToUpper(),f,Brushes.White,new Rectangle(0,34,Width,60),sf); g.DrawString("Gold "+Gold,f2,Brushes.Gold,820,14);
      if(at=="Shop") using(var br=new SolidBrush(Color.FromArgb(200,150,40))) g.FillRectangle(br,160,140,300,180);
      if(at=="Win") using(var br=new SolidBrush(Color.FromArgb(230,190,60))) g.FillPie(br,400,120,160,160,180,180);
      foreach(var x in Btns()){ using(var br=new SolidBrush(x.C)) if(x.To=="hit") g.FillEllipse(br,x.R); else g.FillRectangle(br,x.R); g.DrawString(x.To=="hit"?"HP "+(5-Hits%5):x.T,f2,Brushes.White,x.R,sf); }
      if(Popup){ using(var br=new SolidBrush(Color.FromArgb(235,240,240,250))) g.FillRectangle(br,20,20,920,430); g.DrawString("DAILY GIFT!   (Esc closes this)",f,Brushes.Purple,new Rectangle(20,20,920,430),sf); } } }
}
static class PlacesT {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e); [DllImport("user32.dll")] static extern void keybd_event(byte k,byte s,int f,IntPtr e); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int hh,int f); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string t); delegate bool Each(IntPtr h,IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p,Each f,IntPtr l); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool EnumWindows(Each f,IntPtr l); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 struct R { public int L,T,Ri,B; }
 static Game G; static Process P; static string Exe; static R W; static int bad;
 static void Click(int x,int y,int ms){ SetCursorPos(x,y); Thread.Sleep(90); mouse_event(2,0,0,0,IntPtr.Zero); Thread.Sleep(50); mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(ms); }
 static void Key(byte k){ keybd_event(k,0,0,IntPtr.Zero); Thread.Sleep(50); keybd_event(k,0,2,IntPtr.Zero); }
 static Bitmap Grab(Rectangle r,bool cursor){ var b=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb); using(var g=Graphics.FromImage(b)){ g.CopyFromScreen(r.X,r.Y,0,0,r.Size); if(cursor){ var p=Cursor.Position; Cursors.Arrow.Draw(g,new Rectangle(p.X-r.X,p.Y-r.Y,32,32)); } } return b; }
 static void Out(Bitmap b,string n,long q){ using(var ms=new MemoryStream()){ var enc=Array.Find(ImageCodecInfo.GetImageEncoders(),x=>x.MimeType=="image/jpeg"); var p=new EncoderParameters(1); p.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,q); b.Save(ms,enc,p); var t=Convert.ToBase64String(ms.ToArray()); for(int i=0;i<t.Length;i+=30000) Console.WriteLine("D:"+n+":"+t.Substring(i,Math.Min(30000,t.Length-i))); } b.Dispose(); }
 static void Movie(string n,Rectangle r,double secs,Func<bool> stop){ var l=new List<Bitmap>(); var w=Stopwatch.StartNew(); while(w.Elapsed.TotalSeconds<secs&&!stop()){ double due=l.Count*125; while(w.Elapsed.TotalMilliseconds<due) Thread.Sleep(2); l.Add(Grab(r,true)); } Console.WriteLine("ok   "+n+" frames "+l.Count); for(int i=0;i<l.Count;i++) Out(l[i],n+"_"+i.ToString("000"),70L); }
 static void Check(bool ok,string w){ if(!ok) bad++; Console.WriteLine((ok?"ok   ":"FAIL ")+w); }
 static IntPtr Child(IntPtr top,string text){ IntPtr f=IntPtr.Zero; EnumChildWindows(top,(h,l)=>{ var s=new StringBuilder(200); GetWindowText(h,s,200); if(s.ToString()==text&&f==IntPtr.Zero&&IsWindowVisible(h)) f=h; return true; },IntPtr.Zero); return f; }
 static IntPtr Top(string text){ IntPtr f=IntPtr.Zero; EnumWindows((h,l)=>{ uint p; GetWindowThreadProcessId(h,out p); if(p!=P.Id||!IsWindowVisible(h)) return true; var s=new StringBuilder(200); GetWindowText(h,s,200); if(s.ToString()==text) f=h; return true; },IntPtr.Zero); return f; }
 static bool Press(IntPtr top,string text,int ms){ var h=Child(top,text); if(h==IntPtr.Zero){ Check(false,"no button "+text); return false; } R r; GetWindowRect(h,out r); Click((r.L+r.Ri)/2,(r.T+r.B)/2,ms); return true; }
 static void Start(List<MacroStep> st){ if(P!=null&&!P.HasExited){ P.Kill(); P.WaitForExit(); } Thread.Sleep(400);
   var s=Settings.Load(); s.Mode=4; s.Tab=3; s.Tours=255; s.LimitOn=false; s.MacroGapMs=0; s.CurSlot=0; if(st!=null){ s.Slots[0].Clear(); s.Slots[0].AddRange(st); } s.SlotNames[0]="Tiny Quest"; s.Save();
   var ini=Path.Combine(AppInfo.DataDir,"settings.ini"); var l=File.ReadAllLines(ini).Where(x=>!x.TrimStart('\uFEFF').StartsWith("tutorialSeen=")&&!x.StartsWith("inviteSeen=")&&!x.StartsWith("tours=")&&!x.StartsWith("startDelay=")).ToList(); l.Add("startDelay=0"); l.Add("tutorialSeen=1"); l.Add("inviteSeen=1"); l.Add("tours=255"); File.WriteAllLines(ini,l,new UTF8Encoding(true));
   P=Process.Start(Exe); Thread.Sleep(4500); P.Refresh(); SetWindowPos(P.MainWindowHandle,IntPtr.Zero,1120,10,780,900,4); Thread.Sleep(500); GetWindowRect(P.MainWindowHandle,out W); }
 static void Focus(){ SetForegroundWindow((IntPtr)G.Invoke(new Func<IntPtr>(()=>{ G.Activate(); return G.Handle; }))); Thread.Sleep(150); Click(10+20,10+460,250); }
 static bool Until(Func<bool> f,int ms){ var w=Stopwatch.StartNew(); while(w.ElapsedMilliseconds<ms){ if(f()) return true; Thread.Sleep(20); } return f(); }
 static string Game_(){ return Game.At; }
 static List<MacroStep> Saved(){ Thread.Sleep(700); return Settings.Load().Slots[0]; }
 static Rectangle All=new Rectangle(0,0,1920,1080);
 [STAThread] static int Main(string[] a){ SetProcessDPIAware(); Exe=a[0]; Console.WriteLine("ok   screen "+Screen.PrimaryScreen.Bounds+" data "+AppInfo.DataDir);
  try { Test(); } catch(Exception ex){ Check(false,"threw "+ex); try{ Out(Grab(All,true),"crash",70L);}catch{} }
  try{P.Kill();}catch{} foreach(var f in Directory.GetFiles(Path.Combine(AppInfo.DataDir,"Logs"))) foreach(var x in File.ReadAllLines(f)) if(x.Contains("ERROR")||x.Contains("Exception")||x.Contains("places")) Console.WriteLine((x.Contains("places")?"ok   log ":"FAIL log ")+x);
  Console.WriteLine(bad==0?"ok   ALL GOOD":"FAIL "+bad); Environment.Exit(0); return 0; }
 static void Test(){
  var th=new Thread(()=>{ G=new Game(); Application.Run(G); }); th.SetApartmentState(ApartmentState.STA); th.IsBackground=true; th.Start(); Thread.Sleep(1000);
  P=Process.Start(Exe); Thread.Sleep(7000); P.Refresh(); P.CloseMainWindow(); Thread.Sleep(2000);
  Start(new List<MacroStep>()); Focus(); Thread.Sleep(600);
  Out(Grab(Rectangle.FromLTRB(W.L,W.T,W.Ri,W.B),false),"tab",90L);
  SetForegroundWindow(P.MainWindowHandle); Press(P.MainWindowHandle,"Map",1500); var map=Top("Places"); Check(map!=IntPtr.Zero,"the map opens");
  SetWindowPos(map,IntPtr.Zero,10,486,0,0,5); Thread.Sleep(400); Out(Grab(All,false),"empty",80L);
  // teach: play the game once
  Press(map,"Teach by playing",1500); var bar=Top("Teaching"); Check(bar!=IntPtr.Zero,"the strip shows"); Check(!IsWindowVisible(P.MainWindowHandle),"the app is out of the way");
  Focus(); Key(0x77); Thread.Sleep(1600); Out(Grab(All,true),"teach1",80L);
  Click(10+480,10+165,1500); Check(Game.At=="Shop","in the shop"); Key(0x77); Thread.Sleep(1500); Click(10+700,10+190,500); Click(10+700,10+190,700);
  Click(10+140,10+408,1700); Click(10+480,10+255,1400); Check(Game.At=="Fight","in the fight"); Key(0x77); Thread.Sleep(1500); for(int i=0;i<5;i++) Click(10+480,10+210,300); Thread.Sleep(1000); Check(Game.At=="Win","won"); Key(0x77); Thread.Sleep(1500);
  Out(Grab(All,true),"teach2",80L);
  Click(10+575,10+362,1700); Click(10+140,10+408,1700); Click(10+480,10+255,1300); for(int i=0;i<5;i++) Click(10+480,10+210,260); Thread.Sleep(1200); Click(10+385,10+362,1800);
  bar=Top("Teaching"); if(bar!=IntPtr.Zero) Press(bar,"Finish",2500); map=Top("Places"); if(map!=IntPtr.Zero) SetWindowPos(map,IntPtr.Zero,10,486,0,0,5); SetCursorPos(1060,500); Thread.Sleep(1200);
  Out(Grab(All,false),"learned",88L);
  var st=Saved(); Console.WriteLine("ok   macro:\n"+MacroScript.ToText(st)); var m=Places.Read(st);
  Check(m.Places.Count==4,"4 places: "+string.Join(", ",m.Places.Select(p=>p.Name))); Check(m.Ways.Count==5||m.Ways.Count==6,"the ways: "+string.Join(", ",m.Ways.Select(w=>m.Places[w.From].Name+" > "+m.Places[w.To].Name+(w.ByItself?" by itself":""))));
  Check(!Logic.Check(st,new string[0]).Any(p=>p.Error),"no problems: "+string.Join("; ",Logic.Check(st,new string[0]).Select(p=>p.Text)));
  string[] names={"Menu","Shop","Fight","Win"}; for(int i=0;i<4;i++) Places.Rename(st,"Screen "+(i+1),names[i]);
  // from every screen to the shop
  var way=Places.Read(st); var places=st.Where(s=>!Places.IsHere(s)).ToList(); places.AddRange(Lost());
  Func<string,List<MacroStep>> go=t=>new List<MacroStep>{new MacroStep{Kind=StepKind.Call,X=Places.GoCall,Text=t,Ms=30000},new MacroStep{Kind=StepKind.Jump,Button=(int)JumpType.Stop}}.Concat(places).ToList();
  Start(go("Shop"));
  foreach(var from in new[]{"Menu","Fight","Win","Shop"}){ Game.At=from; Focus(); Game.At=from; Game.Hits=0; lock(Game.Trail) Game.Trail.Clear(); var w=Stopwatch.StartNew(); Key(0x75); bool ok=Until(()=>Game.At=="Shop",20000); Check(ok,"from "+from+" to the shop in "+w.ElapsedMilliseconds+" ms by "+string.Join(", ",Game.Trail)); Thread.Sleep(900); if(!ok){ Out(Grab(All,true),"stuck_"+from,80L); Key(0x75); Thread.Sleep(500);} }
  // a pop-up it never saw: Lost presses Esc
  Game.At="Fight"; Focus(); Game.Popup=true; { var w=Stopwatch.StartNew(); Key(0x75); bool ok=Until(()=>Game.At=="Shop",25000); Check(ok&&!Game.Popup,"a pop-up in the way: there in "+w.ElapsedMilliseconds+" ms"); Thread.Sleep(900); if(!ok){ Out(Grab(All,true),"popup",80L); Key(0x75);} }
  // the shop button in the menu stops working: around by the fight
  Game.At="Menu"; Focus(); Game.ShopBroken=true; Game.Hits=0; lock(Game.Trail) Game.Trail.Clear(); { var w=Stopwatch.StartNew(); Key(0x75); bool ok=Until(()=>Game.At=="Shop",32000); Check(ok,"a broken button: there in "+w.ElapsedMilliseconds+" ms by "+string.Join(", ",Game.Trail)); Thread.Sleep(900); if(!ok){ Out(Grab(All,true),"broken",80L); Key(0x75);} Game.ShopBroken=false; }
  // what teaching made plays by itself: Start buys in the shop
  Check(Places.IsMap(st[0])&&Places.Read(st).Places.Count(p=>p.Auto)==1,"teaching starts with Play the map");
  Start(st); Game.At="Win"; Game.Buys=0; Focus(); Key(0x75); Check(Until(()=>Game.Buys>=4,9000),"Start plays it: "+Game.Buys+" buys"); Key(0x75); Thread.Sleep(600);
  // a pop-up nobody told it about: it keeps the picture, and learns to close it
  var bare=st.Where(s=>!Places.IsMap(s)).ToList(); bare.InsertRange(0,new[]{new MacroStep{Kind=StepKind.Call,X=Places.GoCall,Text="Shop",Ms=7000},new MacroStep{Kind=StepKind.Jump,Button=(int)JumpType.Stop}});
  Start(bare); Game.At="Menu"; Focus(); Game.Popup=true; Key(0x75); Thread.Sleep(8500); Check(Game.Popup,"it can't close it yet"); Game.Popup=false; Focus();
  SetForegroundWindow(P.MainWindowHandle); Press(P.MainWindowHandle,"Map",1500); map=Top("Places"); SetWindowPos(map,IntPtr.Zero,10,486,0,0,5); Thread.Sleep(900); Out(Grab(All,false),"met",85L);
  R r; GetWindowRect(map,out r); Click(r.L+20+60,r.T+511,1500); var met=Top("New screen"); Check(met!=IntPtr.Zero,"it shows the screen it didn't know");
  if(met!=IntPtr.Zero){ Out(Grab(All,true),"met1",85L); Press(met,"It's a pop-up",700); R q; GetWindowRect(met,out q); float k=Math.Min(820f/960,504f/470); int ox=q.L+20+(int)((820-960*k)/2), oy=q.T+70+(int)((504-470*k)/2);
   int x1=ox+(int)(150*k),y1=oy+(int)(150*k),x2=ox+(int)(800*k),y2=oy+(int)(330*k); SetCursorPos(x1,y1); Thread.Sleep(100); mouse_event(2,0,0,0,IntPtr.Zero); for(int i=1;i<=10;i++){ SetCursorPos(x1+(x2-x1)*i/10,y1+(y2-y1)*i/10); Thread.Sleep(25);} Out(Grab(All,true),"met2",85L); mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(400); Out(Grab(All,true),"met3",85L);
   Press(met,"Esc closes it",1200); Check(Top("New screen")==IntPtr.Zero,"it's done with it"); Out(Grab(All,true),"met4",85L); }
  var withPop=Saved(); Check(Places.Read(withPop).Pops.Count==1,"the pop-up is in the macro: "+string.Join(" / ",MacroScript.ToText(withPop.Where(Places.IsPop).ToList()).Split('\n').Take(1)));
  foreach(var from in new[]{"Menu","Fight"}){ Game.At=from; Game.Hits=0; Focus(); Game.Popup=true; var w=Stopwatch.StartNew(); Key(0x75); bool ok=Until(()=>Game.At=="Shop",12000); Check(ok&&!Game.Popup,"the pop-up closed by itself, from "+from+" to the shop in "+w.ElapsedMilliseconds+" ms"); Thread.Sleep(900); if(!ok){ Out(Grab(All,true),"pop_"+from,80L); Key(0x75); Thread.Sleep(500);} }
  // testing the ways, first with a broken button
  foreach(bool broken in new[]{true,false}){ Game.ShopBroken=broken; Game.At="Menu"; Game.Hits=0; Focus(); map=Top("Places"); Press(map,"Test ways",500); Focus(); bool done=Until(()=>Child(map,"Test ways")!=IntPtr.Zero&&File.ReadAllText(LogFile()).Split(new[]{"Tested the ways"},StringSplitOptions.None).Length>(broken?1:2),70000); Thread.Sleep(900); Check(done,"tested the ways: "+File.ReadAllLines(LogFile()).LastOrDefault(l=>l.Contains("Tested the ways"))); SetForegroundWindow(map); Thread.Sleep(500); Out(Grab(All,true),broken?"tested1":"tested2",85L); if(!done){ Key(0x75); Thread.Sleep(500);} }
  Game.ShopBroken=false;
  // on film: Play the map. The shop every 7 s, fights the rest of the time, and a pop-up in the middle of a fight
  var film=withPop.Where(s=>!Places.IsGo(s)&&s.Kind!=StepKind.Jump).ToList(); film.Insert(0,new MacroStep{Kind=StepKind.Call,X=Places.MapCall,Ms=60000});
  film.First(s=>Places.IsPlace(s)&&s.Text=="Shop").Ms=7000; { int f=film.FindIndex(s=>Places.IsPlace(s)&&s.Text=="Fight"); List<MacroStep> hit; int line; string err; MacroScript.TryParse("until at Win limit 10s\nclick left at 490,220\nwait 300ms\nend",out hit,out line,out err); film.InsertRange(f+1,hit); }
  Console.WriteLine("ok   macro:\n"+MacroScript.ToText(film)); Check(!Logic.Check(film,new string[0]).Any(p=>p.Error),"the film's macro is fine");
  Start(film); SetForegroundWindow(P.MainWindowHandle); Press(P.MainWindowHandle,"Map",1500); map=Top("Places"); Check(map!=IntPtr.Zero,"the map opens again"); SetWindowPos(map,IntPtr.Zero,10,486,0,0,5); Thread.Sleep(300);
  Game.At="Menu"; Game.Hits=0; Focus(); Game.Buys=0; Game.Wins=0; Key(0x75); bool popped=false; Movie("film",new Rectangle(0,0,1120,1080),24,()=>{ if(!popped&&Game.Wins>=1&&Game.At=="Fight"&&Game.Hits>=2){ popped=true; Game.Popup=true; } return false; }); Out(Grab(All,true),"running",88L); Key(0x75); Thread.Sleep(700); Check(Game.Buys>=4&&Game.Wins>=2&&popped&&!Game.Popup,"on film: "+Game.Buys+" buys, "+Game.Wins+" wins, pop-up "+(popped?(Game.Popup?"still there":"closed"):"never"));
  SetForegroundWindow(P.MainWindowHandle); Thread.Sleep(1200); Out(Grab(All,false),"after",88L);
  GetWindowRect(map,out r); Game.At="Win"; Focus(); Thread.Sleep(1200);
  Click(r.L+30+60,r.T+290,900); Out(Grab(All,true),"menu",85L); Key(0x28); Thread.Sleep(150); Key(0x0D); { bool ok=Until(()=>Game.At!="Win"&&Game.At!="Loading",9000); Check(ok,"Take me there from the map: now at "+Game.At); }
  Thread.Sleep(800); SetForegroundWindow(map); Thread.Sleep(300); Press(map,"\u00B7\u00B7\u00B7",900); Out(Grab(All,true),"more",85L); Key(0x1B); Thread.Sleep(300);
 }
 static string LogFile(){ return Directory.GetFiles(Path.Combine(AppInfo.DataDir,"Logs")).OrderBy(File.GetLastWriteTime).Last(); }
 static List<MacroStep> Lost(){ var l=Places.NewLost(); l[0].Ms=1500; l.Insert(1,new MacroStep{Kind=StepKind.Press,Vk=0x1B}); l.Insert(2,new MacroStep{Kind=StepKind.Wait,Ms=300}); return l; }
}}
