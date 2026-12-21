using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
class Farm : Form {
  public const int GX=30, GY=36, T=70; readonly double[] at=new double[60]; readonly bool[] gold=new bool[60]; int n; Stopwatch w=Stopwatch.StartNew();
  public Farm(){ FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual; Bounds=new Rectangle(110,20,760,466); TopMost=true; DoubleBuffered=true; ShowInTaskbar=false; for(int i=0;i<60;i++) at[i]=-9e9;
    MouseDown+=(s,e)=>{ int c=(e.X-GX)/T, r=(e.Y-GY)/T; if(e.X<GX||e.Y<GY||c>9||r>5) return; at[r*10+c]=w.Elapsed.TotalMilliseconds; gold[r*10+c]=e.Button==MouseButtons.Right; n++; Invalidate(); };
    var t=new System.Windows.Forms.Timer{Interval=33}; t.Tick+=(s,e)=>Invalidate(); t.Start(); }
  protected override void OnPaint(PaintEventArgs e){ var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias; g.Clear(Color.FromArgb(38,70,44)); double now=w.Elapsed.TotalMilliseconds;
    using(var f=new Font("Segoe UI",11,FontStyle.Bold)){ g.DrawString("Test farm",f,Brushes.White,28,8); g.DrawString("Harvested: "+n,f,Brushes.White,590,8); }
    for(int i=0;i<60;i++){ int x=GX+i%10*T,y=GY+i/10*T; double a=now-at[i]; using(var b=new SolidBrush(Color.FromArgb(104,72,46))) g.FillRectangle(b,x+3,y+3,T-6,T-6); if(a<420){ using(var b=new SolidBrush(gold[i]?Color.FromArgb(255,205,60):Color.FromArgb(120,230,120))) g.FillRectangle(b,x+3,y+3,T-6,T-6); using(var f=new Font("Segoe UI",13,FontStyle.Bold)) g.DrawString(gold[i]?"x2":"+1",f,Brushes.Black,x+18,y+20); }
      else { float k=(float)Math.Min(1,(a-420)/2600); float d=8+k*30; using(var b=new SolidBrush(Color.FromArgb(70,180,75))) g.FillEllipse(b,x+T/2-d/2,y+T/2-d/2,d,d); if(k>=1) using(var b=new SolidBrush(Color.FromArgb(240,90,80))) g.FillEllipse(b,x+T/2-6,y+T/2-6,12,12); } } }
  protected override bool ShowWithoutActivation { get { return true; } }
}
static class Film {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e); [DllImport("user32.dll")] static extern void keybd_event(byte k,byte s,int f,IntPtr e); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int hh,int f); [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string t);
 struct R { public int L,T,Ri,B; }
 static void Click(int x,int y,int ms){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(2,0,0,0,IntPtr.Zero); Thread.Sleep(40); mouse_event(4,0,0,0,IntPtr.Zero); Thread.Sleep(ms); }
 static void Key(byte k){ keybd_event(k,0,0,IntPtr.Zero); Thread.Sleep(50); keybd_event(k,0,2,IntPtr.Zero); }
 static Bitmap Grab(Rectangle r,bool cursor){ var b=new Bitmap(r.Width,r.Height,PixelFormat.Format24bppRgb); using(var g=Graphics.FromImage(b)){ g.CopyFromScreen(r.X,r.Y,0,0,r.Size); if(cursor){ var p=Cursor.Position; Cursors.Arrow.Draw(g,new Rectangle(p.X-r.X,p.Y-r.Y,32,32)); } } return b; }
 static void Out(Bitmap b,string n,long q){ using(var ms=new MemoryStream()){ var enc=Array.Find(ImageCodecInfo.GetImageEncoders(),x=>x.MimeType=="image/jpeg"); var p=new EncoderParameters(1); p.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,q); b.Save(ms,enc,p); var t=Convert.ToBase64String(ms.ToArray()); for(int i=0;i<t.Length;i+=30000) Console.WriteLine("D:"+n+":"+t.Substring(i,Math.Min(30000,t.Length-i))); } b.Dispose(); }
 static void Movie(string n,Rectangle r,double secs){ var l=new List<Bitmap>(); var w=Stopwatch.StartNew(); while(w.Elapsed.TotalSeconds<secs){ double due=l.Count*80; while(w.Elapsed.TotalMilliseconds<due) Thread.Sleep(2); l.Add(Grab(r,true)); } Console.WriteLine("ok   "+n+" frames "+l.Count+" in "+w.ElapsedMilliseconds); for(int i=0;i<l.Count;i++) Out(l[i],n+"_"+i.ToString("000"),72L); }
 static Process P; static string Exe, Ini; static R W; static Farm F;
 static void Start(params string[] set){ if(P!=null&&!P.HasExited){ P.Kill(); P.WaitForExit(); } Thread.Sleep(500); var l=File.ReadAllLines(Ini).ToList(); foreach(var s in set){ var k=s.Substring(0,s.IndexOf('=')+1); l.RemoveAll(x=>x.TrimStart('\uFEFF').StartsWith(k)); l.Add(s);} File.WriteAllLines(Ini,l,new UTF8Encoding(true)); P=Process.Start(Exe); Thread.Sleep(5000); P.Refresh(); GetWindowRect(P.MainWindowHandle,out W); Console.WriteLine("ok   window "+W.L+","+W.T+" "+(W.Ri-W.L)+"x"+(W.B-W.T)); }
 static void Win(int x,int y,int w,int h){ SetWindowPos(P.MainWindowHandle,IntPtr.Zero,x,y,w,h,4); Thread.Sleep(900); GetWindowRect(P.MainWindowHandle,out W); }
 static Rectangle App(){ return Rectangle.FromLTRB(W.L,W.T,W.Ri,W.B); }
 static void Show(bool on){ F.Invoke(new Action(()=>F.Visible=on)); Thread.Sleep(300); }
 static string Pt(int c,int r,int b,int wait){ return (110+30+35+70*c)+","+(20+36+35+70*r)+","+b+","+wait; }
 [STAThread] static void Main(string[] a){ SetProcessDPIAware(); Exe=a[0]; Ini=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)+"\\Autoclicker\\settings.ini"; Console.WriteLine("ok   screen "+Screen.PrimaryScreen.Bounds);
  var th=new Thread(()=>{ F=new Farm(); Application.Run(F); }); th.SetApartmentState(ApartmentState.STA); th.IsBackground=true; th.Start(); Thread.Sleep(1000);
  P=Process.Start(Exe); Thread.Sleep(7000); P.Refresh(); P.CloseMainWindow(); Thread.Sleep(2000);
  string[] plain={"tours=255","tutorialSeen=1","inviteSeen=1","unit=0","limitOn=0","startDelay=0","clickRhythm=0,10,1,1,10,2,20","clickKey=0,0,0","clickWatch=0,0,0,0,30","holdKey=0","tab=0","clickArea=1,175,91,631,351,2,70","x=490","y=266","mode=1","speed=15","winX=110","winY=500"};
  // 1: an area, zigzag
  Start(plain); Win(110,500,760,540); SetCursorPos(880,900); Thread.Sleep(300); Key(0x75); Movie("click",new Rectangle(100,10,780,1035),5.6); Key(0x75); Thread.Sleep(500);
  // 2: the whole Click tab
  Show(false); Start(plain.Concat(new[]{"clickRhythm=1,8,1.5,1,10,2,20","clickWatch=2,490,266,4633670,30","holdKey=1"}).ToArray()); Win(110,10,760,1060); SetCursorPos(1500,1000); Thread.Sleep(600); Out(Grab(App(),false),"clicktab",90L);
  // 3: a sequence in the big editor
  string ring=string.Join(";",new[]{Pt(4,1,0,110),Pt(5,1,0,110),Pt(6,2,0,110),Pt(6,3,0,110),Pt(5,4,0,110),Pt(4,4,0,110),Pt(3,3,0,110),Pt(3,2,0,350),Pt(0,0,1,180),Pt(9,0,1,180),Pt(9,5,1,180),Pt(0,5,1,500)});
  Show(true); Start(plain.Concat(new[]{"mode=2","tab=1","speed=20","seqGap=0","seqOrder=0","seqSpeed=1","seqName=Farm loop","seqLib=","points="+ring}).ToArray()); Win(110,500,760,540); SetCursorPos(1500,1000); Thread.Sleep(500);
  Out(Grab(App(),false),"seqtab",90L); SetForegroundWindow(P.MainWindowHandle); Click(W.L+633,W.T+119,2500);
  var h=FindWindow(null,"Sequence editor"); Console.WriteLine("ok   editor "+h); SetWindowPos(h,IntPtr.Zero,10,500,980,570,4); Thread.Sleep(900); SetCursorPos(1500,1000); Thread.Sleep(500); Key(0x75); Movie("seq",new Rectangle(0,10,1000,1065),6.4); Key(0x75); Thread.Sleep(400);
  try{P.Kill();}catch{} Environment.Exit(0); }
}
