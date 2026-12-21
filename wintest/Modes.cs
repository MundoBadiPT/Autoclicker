using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
class Target : Form {
  public static List<string> Log=new List<string>(); public static Stopwatch W=Stopwatch.StartNew(); public static volatile bool Lit; public static List<double> LitAt=new List<double>();
  public Target(){ FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; Bounds=new Rectangle(20,630,900,85); TopMost=true; BackColor=Color.DimGray; KeyPreview=true; DoubleBuffered=true; Text="Target";
    MouseDown+=(s,e)=>{ var q=PointToScreen(e.Location); lock(Log) Log.Add(W.Elapsed.TotalMilliseconds.ToString("0.0")+" M"+e.Button.ToString()[0]+" "+q.X+","+q.Y); };
    KeyDown+=(s,e)=>{ lock(Log) Log.Add(W.Elapsed.TotalMilliseconds.ToString("0.0")+" K "+e.KeyCode); }; KeyPress+=(s,e)=>{ lock(Log) Log.Add(W.Elapsed.TotalMilliseconds.ToString("0.0")+" C "+e.KeyChar); };
    Paint+=(s,e)=>{ using(var b=new SolidBrush(Lit?Color.FromArgb(0,220,0):Color.DimGray)) e.Graphics.FillRectangle(b,ClientRectangle); }; }
}
static class Modes {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e); [DllImport("user32.dll")] static extern void keybd_event(byte k,byte s,int f,IntPtr e); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 struct R { public int L,T,Ri,B; }
 static void Click(int x,int y,int ms=600){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(2,0,0,0,IntPtr.Zero); Thread.Sleep(40); mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(ms);} 
 static void Drag(int x,int y,int x2,int y2){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(2,0,0,0,IntPtr.Zero); for(int i=1;i<=10;i++){ SetCursorPos(x+(x2-x)*i/10,y+(y2-y)*i/10); Thread.Sleep(20);} mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(700);} 
 static void Shot(string n){ var b=Screen.PrimaryScreen.Bounds; using(var bmp=new Bitmap(b.Width,b.Height)) using(var g=Graphics.FromImage(bmp)){ g.CopyFromScreen(0,0,0,0,b.Size); using(var ms=new MemoryStream()){ var enc=Array.Find(ImageCodecInfo.GetImageEncoders(),x=>x.MimeType=="image/jpeg"); var p=new EncoderParameters(1); p.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,60L); bmp.Save(ms,enc,p); var t=Convert.ToBase64String(ms.ToArray()); for(int i=0;i<t.Length;i+=4000) Console.WriteLine("D:"+n+":"+t.Substring(i,Math.Min(4000,t.Length-i))); } } }
 static Target T; static Process P; static string Exe, Ini; static R W;
 static void Down(byte k){ keybd_event(k,0,0,IntPtr.Zero); } static void Up(byte k){ keybd_event(k,0,2,IntPtr.Zero); } static void Key(byte k){ Down(k); Thread.Sleep(50); Up(k); }
 static void Clear(){ lock(Target.Log) Target.Log.Clear(); } static string[] Got(){ lock(Target.Log) return Target.Log.ToArray(); }
 static void Start(params string[] set){ if(P!=null&&!P.HasExited){ P.Kill(); P.WaitForExit(); } Thread.Sleep(500); var l=File.ReadAllLines(Ini).ToList(); foreach(var s in set){ var k=s.Substring(0,s.IndexOf('=')+1); l.RemoveAll(x=>x.TrimStart('\uFEFF').StartsWith(k)); l.Add(s);} File.WriteAllLines(Ini,l,new UTF8Encoding(true)); P=Process.Start(Exe); Thread.Sleep(5000); P.Refresh(); GetWindowRect(P.MainWindowHandle,out W); }
 static void Focus(){ T.Invoke(new Action(()=>{ T.Activate(); })); SetForegroundWindow((IntPtr)T.Invoke(new Func<IntPtr>(()=>T.Handle))); Click(900,700,200); Clear(); }
 static void Check(bool ok,string w){ Console.WriteLine((ok?"ok   ":"FAIL ")+w); }
 static string B(string s){ return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
 [STAThread] static void Main(string[] a){ SetProcessDPIAware(); Exe=a[0]; Ini=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)+"\\Autoclicker\\settings.ini";
  var th=new Thread(()=>{ T=new Target(); Application.Run(T); }); th.SetApartmentState(ApartmentState.STA); th.IsBackground=true; th.Start(); Thread.Sleep(1000);
  P=Process.Start(Exe); Thread.Sleep(7000); P.Refresh(); P.CloseMainWindow(); Thread.Sleep(2000);
  string[] plain={"tours=255","tutorialSeen=1","inviteSeen=1","unit=0","limitOn=0","startDelay=0","clickRhythm=0,10,1,1,10,2,20","clickKey=0,0,0","clickWatch=0,0,0,0,30","holdKey=0","tab=0","clickArea=0,0,0,0,0,0,40"};
  // area, row by row
  Start(plain.Concat(new[]{"mode=1","speed=50","clickArea=1,40,640,401,51,1,50","x=240","y=665"}).ToArray()); Shot("area"); Focus(); Key(0x75); Thread.Sleep(1500); Shot("arearun"); Key(0x75); Thread.Sleep(300);
  var m=Got().Where(x=>x.Contains(" ML ")).Select(x=>x.Split(' ')[2]).ToArray(); Console.WriteLine("area: "+m.Length+" clicks: "+string.Join(" ",m.Take(30)));
  Check(m.Length>60&&m[0]=="40,640"&&m[1]=="90,640"&&m[9]=="40,690"&&m[18]=="40,640","area goes row by row and starts over");
  // key, rate
  Start(plain.Concat(new[]{"mode=0","speed=100","clickKey=1,69,0"}).ToArray()); Focus(); Key(0x75); Thread.Sleep(3000); Key(0x75); Thread.Sleep(300);
  var k=Got().Where(x=>x.EndsWith("K E")).Select(x=>double.Parse(x.Split(' ')[0],System.Globalization.CultureInfo.InvariantCulture)).ToArray(); double rate=(k.Length-1)*1000.0/(k[k.Length-1]-k[0]); Check(Math.Abs(rate-100)<3,"key E at 100 a second: "+rate.ToString("0.0")); Shot("key");
  // hold to run
  Start(plain.Concat(new[]{"mode=1","x=300","y=670","speed=20","holdKey=1"}).ToArray()); Focus(); double t0=Target.W.Elapsed.TotalMilliseconds; Down(0x75); for(int i=0;i<30;i++){ Thread.Sleep(50); Down(0x75);} Up(0x75); double t1=Target.W.Elapsed.TotalMilliseconds; Thread.Sleep(1200);
  var h=Got().Where(x=>x.Contains(" ML ")).Select(x=>double.Parse(x.Split(' ')[0],System.Globalization.CultureInfo.InvariantCulture)).ToArray(); Check(h.Length>20&&h.Length<40&&h[h.Length-1]<t1+120,"holding F6 for 1.6 s: "+h.Length+" clicks, the last one "+(h.Length>0?(h[h.Length-1]-t1).ToString("0"):"?")+" ms after letting go");
  Clear(); Key(0x75); Thread.Sleep(700); Check(Got().Length<4,"a tap runs only for the tap: "+Got().Length);
  // once each time a color appears
  Start(plain.Concat(new[]{"mode=1","x=300","y=670","speed=50","clickWatch=2,850,660,"+(220<<8)+",20"}).ToArray()); Focus(); Key(0x75); Thread.Sleep(600); Check(!Got().Any(z=>z.Contains(" ML ")),"waits for the color"); Shot("waiting"); var lat=new List<double>();
  for(int i=0;i<8;i++){ Clear(); Target.Lit=true; T.Invoke(new Action(()=>T.Refresh())); double at=Target.W.Elapsed.TotalMilliseconds; Thread.Sleep(350); var g=Got().Where(x=>x.Contains(" ML ")).ToArray(); if(g.Length==1) lat.Add(double.Parse(g[0].Split(' ')[0],System.Globalization.CultureInfo.InvariantCulture)-at); else Check(false,"clicks for one appearance: "+g.Length); Target.Lit=false; T.Invoke(new Action(()=>T.Refresh())); Thread.Sleep(250);} Key(0x75);
  Check(lat.Count==8,"one click each time the color appears, after "+string.Join(" ",lat.Select(x=>x.ToString("0")))+" ms");
  // sequence: click, type, nested, key
  Start(plain.Concat(new[]{"mode=2","tab=1","speed=20","seqGap=0","seqOrder=0","seqSpeed=1","seqName=Main","limitOn=1","limit=2","points=100,670,0,100;"+"0,0,0,0,1,0,500,1,,0,0,0,0,0,3,0,1,100,0,0,0,5000,0,36,1,0,,0,0,"+B("hi you")+",5,0;0,0,0,0,2,0,500,1,,0,0,0,0,0,3,0,1,100,0,0,0,5000,0,36,1,0,,0,0,"+B("Farm")+",6,0","seqLib="+B("Farm")+"~0~0~1~"+B("200,670,0,0;300,670,1,0")}).ToArray()); Shot("seq"); Focus(); Key(0x75); Thread.Sleep(4500);
  string got=string.Join(" ",Got().Where(x=>!x.Contains(" K ")).Select(x=>x.Substring(x.IndexOf(' ')+1).Replace("ML ","L").Replace("MR ","R").Replace("C ",""))); Console.WriteLine(got); string one="L100,670 h i   y o u L200,670 R300,670 L200,670 R300,670"; Check(got==one+" "+one,"sequence with a text and another sequence inside, 2 rounds");
  // the big editor, and a run in it
  Start("limitOn=0","points=60,640,0,300;400,640,0,150;700,700,0,500;200,700,1,250"); int ox=W.L,oy=W.T; SetForegroundWindow(P.MainWindowHandle); Click(ox+534,oy+119,1500); Shot("pins"); Click(ox+534,oy+119,800); Click(ox+633,oy+119,2500); Shot("editor"); Key(0x75); Thread.Sleep(900); Shot("editorrun"); Key(0x75); Thread.Sleep(500);
  Key(0x1B); Thread.Sleep(800);
  Start("mode=1","tab=0","clickArea=1,40,140,801,401,1,60","speed=20"); ox=W.L; oy=W.T; Click(ox+710,oy+192,1500); Shot("areapins"); Click(806,744,1500); Shot("tray"); SetCursorPos(766,683); Thread.Sleep(200); mouse_event(8,0,0,0,IntPtr.Zero); Thread.Sleep(50); mouse_event(16,0,0,0,IntPtr.Zero); Thread.Sleep(1500); Shot("traymenu");
  try{P.Kill();}catch{} Environment.Exit(0); }
}
