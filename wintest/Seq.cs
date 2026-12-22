using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
namespace AC {
class Ev { public double T; public string What; public int X, Y; public bool Shift; public string On; }
/// A small test game: a boss, skills on 1 to 4, a chest that moves, a bar to fill, and a field.
class Game : Form {
  public static readonly Stopwatch W=Stopwatch.StartNew(); public static readonly List<Ev> Log=new List<Ev>();
  public static readonly Rectangle Boss=new Rectangle(60,90,190,190), Fill=new Rectangle(330,330,150,50), Collect=new Rectangle(760,330,140,50), Bar=new Rectangle(60,340,250,30);
  static readonly Point[] Spots={new Point(330,110),new Point(560,200),new Point(420,240),new Point(690,90)}; public static readonly Size ChestSize=new Size(150,56);
  public static volatile int Chest, Full, Hits; public static volatile bool ChestOn=true; readonly double[] flash=new double[5]; double boss=-9e9, chest=-9e9; public static int Chests, Collected;
  public static Rectangle ChestR { get { return new Rectangle(Spots[Chest],ChestSize); } }
  public Game(){ Text="Test game"; FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; Bounds=new Rectangle(10,10,960,470); TopMost=true; DoubleBuffered=true; KeyPreview=true; for(int i=0;i<5;i++) flash[i]=-9e9;
    MouseDown+=(s,e)=>{ string on=""; double now=W.Elapsed.TotalMilliseconds;
      if(ChestOn&&ChestR.Contains(e.Location)){ on="chest"; Chest=(Chest+1)%4; Chests++; chest=now; } else if(Boss.Contains(e.Location)){ on="boss"; Hits++; boss=now; } else if(Fill.Contains(e.Location)){ on="fill"; Full=Math.Min(10,Full+1); } else if(Collect.Contains(e.Location)){ on="collect"; Collected+=Full; Full=0; }
      lock(Log) Log.Add(new Ev{T=now,What=e.Button==MouseButtons.Left?"L":"R",X=e.X,Y=e.Y,Shift=(ModifierKeys&Keys.Shift)!=0,On=on}); Invalidate(); };
    KeyDown+=(s,e)=>{ double now=W.Elapsed.TotalMilliseconds; int k=e.KeyValue-0x31; if(k>=0&&k<4) flash[k]=now; if(k>=0&&k<4) lock(Log) Log.Add(new Ev{T=now,What="K"+e.KeyValue,On=""}); };
    var t=new System.Windows.Forms.Timer{Interval=33}; t.Tick+=(s,e)=>Invalidate(); t.Start(); }
  static void Btn(Graphics g,Rectangle r,Color c,string t){ using(var b=new SolidBrush(c)) g.FillRectangle(b,r); using(var f=new Font("Segoe UI",14,FontStyle.Bold)) using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}) g.DrawString(t,f,Brushes.White,r,sf); }
  protected override void OnPaint(PaintEventArgs e){ var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias; g.Clear(Color.FromArgb(34,40,64)); double now=W.Elapsed.TotalMilliseconds;
    using(var f=new Font("Segoe UI",13,FontStyle.Bold)) g.DrawString("Test game      Hits "+Hits+"      Chests "+Chests+"      Collected "+Collected,f,Brushes.White,24,20);
    int k=now-boss<90?8:0; var br=Rectangle.Inflate(Boss,-k,-k); using(var b=new SolidBrush(now-boss<90?Color.FromArgb(255,140,120):Color.FromArgb(200,70,80))) g.FillEllipse(b,br); g.FillEllipse(Brushes.White,br.X+50,br.Y+60,26,26); g.FillEllipse(Brushes.White,br.Right-76,br.Y+60,26,26); g.FillEllipse(Brushes.Black,br.X+58,br.Y+68,11,11); g.FillEllipse(Brushes.Black,br.Right-68,br.Y+68,11,11);
    if(ChestOn){ var r=ChestR; Btn(g,r,Color.FromArgb(214,150,40),"CHEST"); }
    using(var b=new SolidBrush(Color.FromArgb(60,68,100))) g.FillRectangle(b,Bar); using(var b=new SolidBrush(Color.FromArgb(0x33,0xCC,0x55))) g.FillRectangle(b,Bar.X,Bar.Y,Bar.Width*Full/10,Bar.Height);
    Btn(g,Fill,Color.FromArgb(60,120,210),"Mine"); Btn(g,Collect,Color.FromArgb(40,150,90),"Collect");
    for(int i=0;i<4;i++) Btn(g,new Rectangle(330+i*110,400,96,50),now-flash[i]<260?Color.FromArgb(150,90,240):Color.FromArgb(58,62,96),"Skill "+(i+1)); }
}
static class SeqT {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e); [DllImport("user32.dll")] static extern void keybd_event(byte k,byte s,int f,IntPtr e); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int hh,int f); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string t); delegate bool Each(IntPtr h,IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p,Each f,IntPtr l); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 struct R { public int L,T,Ri,B; }
 static Game G; static Process P; static string Exe; static R W; static int bad;
 static void Click(int x,int y,int ms){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(2,0,0,0,IntPtr.Zero); Thread.Sleep(40); mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(ms); }
 static void Key(byte k){ keybd_event(k,0,0,IntPtr.Zero); Thread.Sleep(50); keybd_event(k,0,2,IntPtr.Zero); }
 static Bitmap Grab(Rectangle r,bool cursor){ var b=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb); using(var g=Graphics.FromImage(b)){ g.CopyFromScreen(r.X,r.Y,0,0,r.Size); if(cursor){ var p=Cursor.Position; Cursors.Arrow.Draw(g,new Rectangle(p.X-r.X,p.Y-r.Y,32,32)); } } return b; }
 static void Out(Bitmap b,string n,long q){ using(var ms=new MemoryStream()){ var enc=Array.Find(ImageCodecInfo.GetImageEncoders(),x=>x.MimeType=="image/jpeg"); var p=new EncoderParameters(1); p.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,q); b.Save(ms,enc,p); var t=Convert.ToBase64String(ms.ToArray()); for(int i=0;i<t.Length;i+=30000) Console.WriteLine("D:"+n+":"+t.Substring(i,Math.Min(30000,t.Length-i))); } b.Dispose(); }
 static void Movie(string n,Rectangle r,double secs){ var l=new List<Bitmap>(); var w=Stopwatch.StartNew(); while(w.Elapsed.TotalSeconds<secs){ double due=l.Count*80; while(w.Elapsed.TotalMilliseconds<due) Thread.Sleep(2); l.Add(Grab(r,true)); } Console.WriteLine("ok   "+n+" frames "+l.Count); for(int i=0;i<l.Count;i++) Out(l[i],n+"_"+i.ToString("000"),72L); }
 static void Check(bool ok,string w){ if(!ok) bad++; Console.WriteLine((ok?"ok   ":"FAIL ")+w); }
 static IntPtr Child(IntPtr top,string text){ IntPtr f=IntPtr.Zero; EnumChildWindows(top,(h,l)=>{ var s=new StringBuilder(200); GetWindowText(h,s,200); if(s.ToString()==text&&f==IntPtr.Zero) f=h; return true; },IntPtr.Zero); return f; }
 static bool Press(IntPtr top,string text,int ms){ var h=Child(top,text); if(h==IntPtr.Zero){ Check(false,"no button "+text); return false; } R r; GetWindowRect(h,out r); Click((r.L+r.Ri)/2,(r.T+r.B)/2,ms); return true; }
 static ClickPoint At(Rectangle r,int wait){ return new ClickPoint{X=10+r.X+r.Width/2,Y=10+r.Y+r.Height/2,ExtraMs=wait}; }
 static ClickPoint K(int vk,int wait){ return new ClickPoint{Kind=1,Vk=vk,ExtraMs=wait}; }
 static ClickPoint In(ClickPoint p){ p.Grouped=true; return p; }
 static void Start(int rounds,double speed,params ClickPoint[] pts){ if(P!=null&&!P.HasExited){ P.Kill(); P.WaitForExit(); } Thread.Sleep(400);
   var s=Settings.Load(); s.Mode=2; s.Tab=1; s.Tours=255; s.LimitOn=rounds>0; if(rounds>0) s.Limit=rounds; s.Unit=0; s.SeqName="Boss fight"; s.SeqGapMs=0; s.SeqOrder=0; s.SeqSpeed=1; s.Points.Clear(); s.Points.AddRange(pts); s.Save();
   var ini=Path.Combine(AppInfo.DataDir,"settings.ini"); var l=File.ReadAllLines(ini).Where(x=>!x.TrimStart('\uFEFF').StartsWith("speed=")&&!x.StartsWith("tutorialSeen=")&&!x.StartsWith("inviteSeen=")&&!x.StartsWith("tours=")).ToList(); l.RemoveAll(x=>x.StartsWith("startDelay=")); l.Add("startDelay=0"); l.Add("speed="+speed); l.Add("tutorialSeen=1"); l.Add("inviteSeen=1"); l.Add("tours=255"); File.WriteAllLines(ini,l,new UTF8Encoding(true));
   P=Process.Start(Exe); Thread.Sleep(4500); P.Refresh(); SetWindowPos(P.MainWindowHandle,IntPtr.Zero,1120,10,780,900,4); Thread.Sleep(500); GetWindowRect(P.MainWindowHandle,out W); }
 static void Focus(){ G.Invoke(new Action(()=>G.Activate())); SetForegroundWindow((IntPtr)G.Invoke(new Func<IntPtr>(()=>G.Handle))); Click(700,470,250); lock(Game.Log) Game.Log.Clear(); Game.Full=0; }
 static List<Ev> Run(int ms,bool stop){ Focus(); Key(0x75); Thread.Sleep(ms); if(stop) Key(0x75); Thread.Sleep(400); lock(Game.Log) return Game.Log.ToList(); }
 static string Gaps(IEnumerable<Ev> l){ var a=l.Select(x=>x.T).ToArray(); return string.Join(" ",a.Skip(1).Select((t,i)=>(t-a[i]).ToString("0"))); }
 [STAThread] static int Main(string[] a){ SetProcessDPIAware(); Exe=a[0]; Console.WriteLine("ok   screen "+Screen.PrimaryScreen.Bounds+" data "+AppInfo.DataDir);
  var th=new Thread(()=>{ G=new Game(); Application.Run(G); }); th.SetApartmentState(ApartmentState.STA); th.IsBackground=true; th.Start(); Thread.Sleep(1000);
  P=Process.Start(Exe); Thread.Sleep(7000); P.Refresh(); P.CloseMainWindow(); Thread.Sleep(2000);
  // alongside: the boss 20 times a second, two skills on their own cooldown, a start and an end
  var s1=K(0x31,0); s1.When=3; s1.EverySec=1; var s2=K(0x32,0); s2.When=3; s2.EverySec=2; var st=At(Game.Fill,0); st.When=1; var en=At(Game.Collect,0); en.When=2;
  Start(120,20,s1,At(Game.Boss,0),en,s2,st); var l=Run(8500,false);
  var boss=l.Where(x=>x.On=="boss").ToList(); var k1=l.Where(x=>x.What=="K49").ToList(); var k2=l.Where(x=>x.What=="K50").ToList(); double rate=(boss.Count-1)*1000/(boss.Last().T-boss[0].T);
  Check(boss.Count==120&&rate>19&&rate<20.5,"boss: "+boss.Count+" clicks at "+rate.ToString("0.0")+" a second with two skills alongside"); Check(k1.Count>=6&&k1.Count<=7&&k2.Count>=3&&k2.Count<=4,"skill 1: "+Gaps(k1)+" ms, skill 2: "+Gaps(k2)+" ms");
  Check(l.Count(x=>x.On=="fill")==1&&l[0].On=="fill"&&l.Count(x=>x.On=="collect")==1&&l.Last().On=="collect","once at the start, once at the end: "+string.Join(" ",l.Take(3).Select(x=>x.On+x.What))+" ... "+string.Join(" ",l.Skip(l.Count-3).Select(x=>x.On+x.What)));
  // Shift held during a group, not outside of it
  var hold=new ClickPoint{Kind=4,Mods=2}; Start(5,20,hold,In(At(Game.Fill,0)),In(At(Game.Fill,0)),At(Game.Boss,0)); l=Run(2000,false);
  Check(l.Count(x=>x.On=="fill"&&x.Shift)==10&&l.Count(x=>x.On=="boss"&&!x.Shift)==5&&l.Count(x=>x.On!="")==15,"Shift is down in the group only: "+string.Join(" ",l.Where(x=>x.On!="").Select(x=>x.On+(x.Shift?"+":""))));
  // a chest that moves, found by its picture; the picture is taken like the app does it
  Game.Chest=0; Thread.Sleep(300); var ch=At(Game.ChestR,200); ch.Pic=PointPics.Capture(new Point(ch.X,ch.Y)); Check(PointPics.LookFor(ch.Pic)!=null,"the chest's picture can be followed"); ch.Find=-1; ch.FindWait=3000;
  Start(8,20,ch); l=Run(5500,false); Check(l.Count(x=>x.On=="chest")==8&&l.Count(x=>x.What=="L")==8,"follows the chest around the screen: "+l.Count(x=>x.On=="chest")+" of 8, every "+Gaps(l.Where(x=>x.On=="chest"))+" ms");
  var near=ch.Clone(); near.Find=60; near.FindWait=300; Game.Chest=1; Start(3,20,near,At(Game.Boss,0)); l=Run(2500,false); Check(l.Count(x=>x.On=="chest")==0&&l.Count(x=>x.On=="boss")==3,"too far away to look for: left out");
  // a picture that isn't there doesn't hold up what plays alongside
  Game.ChestOn=false; ch.FindWait=1500; Start(2,20,ch,s1); l=Run(3600,false); Check(l.Count(x=>x.What=="L")==0&&l.Count(x=>x.What=="K49")>=3,"no chest: "+l.Count(x=>x.What=="K49")+" skills while it looks"); Game.ChestOn=true;
  // fill the bar until its end is green, then collect
  var fill=new ClickPoint{Kind=4,Name="Fill",ColorMode=1,EyeX=10+Game.Bar.Right-8,EyeY=10+Game.Bar.Y+15,Color=0x33CC55,ColorWait=8000}; Start(3,10,fill,In(At(Game.Fill,0)),At(Game.Collect,150)); Game.Collected=0; l=Run(6500,false);
  Check(Game.Collected==30&&l.Count(x=>x.On=="fill")>=30&&l.Count(x=>x.On=="fill")<=33,"fills the bar 3 times and collects "+Game.Collected+" with "+l.Count(x=>x.On=="fill")+" clicks");
  // the big editor: rehearse, then a real run on film, then the report
  Game.Hits=Game.Chests=Game.Collected=0; Game.Chest=0;
  var skills=new ClickPoint{Kind=4,Name="Skills",When=3,Play=3,ExtraMs=0}; var b0=At(Game.Boss,40); b0.Name="Hit the boss"; b0.Times=5; var c0=ch.Clone(); c0.Name="Chest"; c0.FindWait=1000; c0.ExtraMs=150; var m0=At(Game.Fill,60); m0.Name="Mine"; m0.Times=3; var e0=At(Game.Collect,300); e0.Name="Collect"; e0.Every=2;
  var pots=K(0x34,0); pots.Name="Skill 4"; pots.When=3; pots.EverySec=2;
  Start(0,20,b0,c0,m0,e0,skills,In(K(0x31,300)),In(K(0x32,300)),In(K(0x33,300)),pots);
  Out(Grab(Rectangle.FromLTRB(W.L,W.T,W.Ri,W.B),false),"seqtab",90L);
  SetForegroundWindow(P.MainWindowHandle); Press(P.MainWindowHandle,"Big editor",2500); var h=FindWindow(null,"Sequence editor"); SetWindowPos(h,IntPtr.Zero,10,490,1000,570,4); Thread.Sleep(900);
  Focus(); SetForegroundWindow(h); if(Press(h,"Rehearse",300)){ var cur=Cursor.Position; Thread.Sleep(2500); Out(Grab(new Rectangle(0,0,1020,1065),false),"rehearse",88L); Check(Cursor.Position==cur,"a rehearsal leaves the mouse alone"); lock(Game.Log) Check(Game.Log.Count==0,"...and clicks nothing: "+Game.Log.Count); Press(h,"Stop",800); }
  l=null; Focus(); Key(0x75); Movie("seq",new Rectangle(0,0,1020,1065),7); Key(0x75); Thread.Sleep(600); lock(Game.Log) l=Game.Log.ToList(); Check(l.Count(x=>x.On=="chest")>=4&&l.Count(x=>x.What[0]=='K')>=12,"on film: "+l.Count(x=>x.On=="boss")+" boss, "+l.Count(x=>x.On=="chest")+" chests, "+l.Count(x=>x.What[0]=='K')+" skills");
  SetForegroundWindow(h); SetCursorPos(1500,1000); Press(h,"Report",1500); Out(Grab(new Rectangle(0,0,1020,1065),false),"report",90L); Key(0x1B); Thread.Sleep(700);
  Press(h,"Ready-made",1500); Out(Grab(new Rectangle(0,0,1020,1065),false),"ready",90L); Key(0x1B); Thread.Sleep(700);
  try{P.Kill();}catch{} foreach(var f in Directory.GetFiles(Path.Combine(AppInfo.DataDir,"Logs"))) foreach(var x in File.ReadAllLines(f)) if(x.Contains("ERROR")||x.Contains("Exception")) Console.WriteLine("FAIL log "+x);
  Console.WriteLine(bad==0?"ok   ALL GOOD":"FAIL "+bad); Environment.Exit(0); return 0; }
}}
