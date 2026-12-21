using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
static class Drive {
 [DllImport("user32.dll")] static extern void mouse_event(uint f,int x,int y,int d,UIntPtr e);
 [DllImport("user32.dll")] static extern void keybd_event(byte vk,byte sc,uint f,UIntPtr e);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int w,int hh,uint f);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 delegate bool EP(IntPtr h,IntPtr l); [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p,EP e,IntPtr l);
 struct R{public int L,T,Rt,B;}
 static List<string> log=new List<string>(); static Form target; static int fails; static List<string> shots=new List<string>();
 static string dir=AppDomain.CurrentDomain.BaseDirectory; static IntPtr app;
 static void Say(string s){Console.WriteLine(s);}
 static void Ok(bool b,string s){ if(!b)fails++; Say((b?"PASS ":"FAIL ")+s);}
 static void Shot(string n){ var b=Screen.PrimaryScreen.Bounds; using(var m=new Bitmap(b.Width,b.Height)){using(var g=Graphics.FromImage(m))g.CopyFromScreen(0,0,0,0,b.Size); var jc=System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg"); var ep=new System.Drawing.Imaging.EncoderParameters(1); ep.Param[0]=new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality,70L); using(var ms=new MemoryStream()){m.Save(ms,jc,ep); shots.Add("SHOT "+n+" "+Convert.ToBase64String(ms.ToArray()));}} }
 static void Click(int x,int y){ SetCursorPos(x,y); Thread.Sleep(60); mouse_event(2,0,0,0,UIntPtr.Zero); Thread.Sleep(50); mouse_event(4,0,0,0,UIntPtr.Zero); }
 static void Key(int vk){ keybd_event((byte)vk,0,0,UIntPtr.Zero); Thread.Sleep(50); keybd_event((byte)vk,0,2,UIntPtr.Zero); }
 static void Ctrl(int vk){ keybd_event(0x11,0,0,UIntPtr.Zero); Thread.Sleep(30); Key(vk); keybd_event(0x11,0,2,UIntPtr.Zero); }
 static Dictionary<string,Point> Kids(){ var d=new Dictionary<string,Point>(); EnumChildWindows(app,(h,l)=>{ if(IsWindowVisible(h)){var s=new StringBuilder(300);GetWindowText(h,s,300);R r;GetWindowRect(h,out r); if(s.Length>0&&!d.ContainsKey(s.ToString()))d[s.ToString()]=new Point((r.L+r.Rt)/2,(r.T+r.B)/2);} return true;},IntPtr.Zero); return d; }
 static string FindT(string part){ return Kids().Keys.FirstOrDefault(k=>k.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0); }
 static bool Press(string part){ var k=FindT(part); if(k==null){Ok(false,"control \""+part+"\" not found");return false;} var p=Kids()[k]; Say("press \""+k+"\" at "+p); Click(p.X,p.Y); return true; }
 static List<string> Steps(){ // kind,vk,ms,count,x,y of macro 1
   Thread.Sleep(1200); var f=Directory.GetFiles(Path.Combine(dir,"Autoclicker Data"),"settings.ini")[0];
   foreach(var l in File.ReadAllLines(f)) if(System.Text.RegularExpressions.Regex.IsMatch(l,"^macro=")){ return l.Substring(l.IndexOf('=')+1).Split(';').Where(x=>x.Length>0).Select(x=>{var c=x.Split(',');return c[0]+(c[0]=="0"?" key"+c[1]:c[0]=="5"?" "+c[3]+"ms":c[0]=="6"?" @"+c[7]+","+c[8]:c[0]=="20"?" x"+c[11]:"");}).ToList(); }
   Say("settings keys: "+string.Join(" ",File.ReadAllLines(f).Select(l=>l.Split('=')[0]))); return new List<string>(); }
 static string Show(List<string> l){return l.Count+": "+string.Join(" | ",l);}
 [STAThread] static int Main(){
  SetProcessDPIAware(); Say("screen "+Screen.PrimaryScreen.Bounds);
  int tx=Screen.PrimaryScreen.Bounds.Width-330;
  var up=new ManualResetEvent(false);
  var th=new Thread(()=>{ target=new Form{Text="Loop target",StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(tx,60,320,420),KeyPreview=true,TopMost=true};
    int i=0; foreach(var n in new[]{"A","B"}){ var b=new Button{Text="Button "+n,Bounds=new Rectangle(40,40+i*160,220,90),TabStop=false,Font=new Font("Segoe UI",20)}; var nn=n; b.MouseDown+=(s,e)=>{lock(log)log.Add(nn);}; target.Controls.Add(b); i++; }
    target.KeyDown+=(s,e)=>{if(e.KeyCode!=Keys.F10&&e.KeyCode!=Keys.F6)lock(log)log.Add("key"+(int)e.KeyCode);e.Handled=true;}; target.Shown+=(s,e)=>up.Set(); Application.Run(target);}); th.SetApartmentState(ApartmentState.STA); th.IsBackground=true; th.Start(); up.WaitOne(10000);
  var p=Process.Start(Path.Combine(dir,"Autoclicker.exe"));
  for(int i=0;i<60;i++){ Thread.Sleep(500); p.Refresh(); if(p.MainWindowHandle!=IntPtr.Zero)break; } Thread.Sleep(4000); p.Refresh(); app=p.MainWindowHandle; SetWindowPos(app,IntPtr.Zero,20,5,0,0,1|4); Thread.Sleep(800); SetForegroundWindow(app); Shot("1-start");
  if(FindT("Record")==null) Say("no Record button. texts: "+string.Join(" / ",Kids().Keys.Take(60)));
  int ax=tx+8+150, ay=60+31+85, by=ay+160; var rnd=new Random(3);
  Click(ax,60+31+330); Thread.Sleep(300); lock(log)log.Clear();
  Key(0x79); Thread.Sleep(600);
  for(int k=0;k<5;k++){ Click(ax+rnd.Next(-6,7),ay+rnd.Next(-5,6)); Thread.Sleep(250+rnd.Next(80)); if(k==4)break; Key(0x45); Thread.Sleep(250+rnd.Next(80)); Click(ax+rnd.Next(-6,7),by+rnd.Next(-5,6)); Thread.Sleep(350+rnd.Next(80)); if(k==3)Shot("2-recording"); }
  Thread.Sleep(400); Key(0x79); Thread.Sleep(1200); Shot("3-tidy");
  List<string> done; lock(log)done=log.ToList(); Say("done by hand: "+string.Join(" ",done)); Ok(done.Count==13,"target saw 13 actions by hand");
  var raw=Steps(); Say("recorded "+Show(raw)); Ok(raw.Count(s=>s[0]!='5')==13,"13 actions recorded");
  Ok(FindT("times (or forever)")=="4 times (or forever)","panel offers 4 times (or forever): "+FindT("forever"));
  Press("(or forever)"); Thread.Sleep(500); Ok(FindT("forever (or 4 times)")!=null,"switched to forever"); Shot("4-forever"); var fv=FindT("steps into"); Press("forever (or"); Thread.Sleep(500); Ok(FindT("steps into")!=fv,"button text follows: "+fv+" -> "+FindT("steps into"));
  Press("steps into"); Thread.Sleep(1200); Shot("5-loop");
  var t=Steps(); Say("tidied "+Show(t)); Ok(t.Count(s=>s.StartsWith("20 x4"))==1&&t.Count(s=>s=="22")==1&&t.Count(s=>s[0]!='5')==6,"one loop of 4 laps with 3 actions, 1 action after");
  // play it once
  lock(log)log.Clear(); Click(ax,60+31+330); Thread.Sleep(400); Key(0x75); Thread.Sleep(3000); Shot("6-playing"); Thread.Sleep(9000); List<string> pl; lock(log)pl=log.ToList(); Say("played: "+string.Join(" ",pl)); Ok(pl.SequenceEqual(done),"the loop does exactly what was done by hand"); Shot("7-after");
  // undo, then the menu command through Quick search
  SetForegroundWindow(app); Thread.Sleep(500); R r; GetWindowRect(app,out r); Click(r.L+(r.Rt-r.L)/2-60,r.T+18); Thread.Sleep(500); Ctrl(0x5A); Thread.Sleep(800); var un=Steps(); Say("undone "+Show(un)); Ok(un.SequenceEqual(raw),"Ctrl+Z gives the recording back exactly");
  Ctrl(0x4B); Thread.Sleep(900); foreach(char c in "FIND A REPEAT"){Key(c==' '?0x20:(int)c);Thread.Sleep(20);} Thread.Sleep(700); Shot("8-search"); Key(0x0D); Thread.Sleep(1200); Shot("9-menu"); var mn=Steps(); Say("menu "+Show(mn)); Ok(mn.Count(s=>s.StartsWith("20 x4"))==1,"Find a repeat and loop it");
  // nothing repeats now
  Ctrl(0x4B); Thread.Sleep(900); foreach(char c in "FIND A REPEAT"){Key(c==' '?0x20:(int)c);Thread.Sleep(20);} Thread.Sleep(500); Key(0x0D); Thread.Sleep(800); Shot("10-again"); Ok(Steps().SequenceEqual(mn),"asking again changes nothing");
  p.Refresh(); Ok(!p.HasExited&&p.Responding,"app still running"); foreach(var f in Directory.GetFiles(Path.Combine(dir,"Autoclicker Data"),"*.log",SearchOption.AllDirectories)) Say("--- "+f+"\n"+File.ReadAllText(f));
  try{p.Kill();}catch{} foreach(var x in shots)Say(x); Say(fails+" failed"); return fails==0?0:1;
 }}
