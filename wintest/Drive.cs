using System; using System.Diagnostics; using System.Drawing; using System.Drawing.Imaging; using System.IO; using System.Runtime.InteropServices; using System.Text; using System.Threading; using System.Windows.Forms;
static class Drive {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] static extern void mouse_event(int f,int x,int y,int d,IntPtr e); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 struct R { public int L,T,Ri,B; }
 static void Click(int x,int y,bool right=false){ SetCursorPos(x,y); Thread.Sleep(80); mouse_event(right?8:2,0,0,0,IntPtr.Zero); Thread.Sleep(40); mouse_event(right?16:4,0,0,0,IntPtr.Zero); Thread.Sleep(600);} 
 static void Shot(string n){ var b=Screen.PrimaryScreen.Bounds; using(var bmp=new Bitmap(b.Width,b.Height)) using(var g=Graphics.FromImage(bmp)){ g.CopyFromScreen(0,0,0,0,b.Size); using(var s=new Bitmap(bmp,b.Width*3/4,b.Height*3/4)) using(var ms=new MemoryStream()){ var enc=Array.Find(ImageCodecInfo.GetImageEncoders(),x=>x.MimeType=="image/jpeg"); var p=new EncoderParameters(1); p.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,55L); s.Save(ms,enc,p); var t=Convert.ToBase64String(ms.ToArray()); Console.WriteLine("SHOT "+n); for(int i=0;i<t.Length;i+=4000) Console.WriteLine("D:"+n+":"+t.Substring(i,Math.Min(4000,t.Length-i))); } } }
 static void K(string k,int ms=700){ SendKeys.SendWait(k); Thread.Sleep(ms); }
 [STAThread] static void Main(string[] a){ SetProcessDPIAware(); var p=Process.Start(a[0]); Thread.Sleep(6000); p.Refresh(); R r; GetWindowRect(p.MainWindowHandle,out r); Console.WriteLine("window "+r.L+","+r.T+" "+(r.Ri-r.L)+"x"+(r.B-r.T)); SetForegroundWindow(p.MainWindowHandle); int x=r.L,y=r.T;
  Shot("start"); Click(x+375,y+171); Thread.Sleep(1800); Shot("ghost"); Click(x+375,y+171);
  Click(x+455,y+171); Shot("forecast"); Click(x+455,y+171);
  K("l"); Shot("lens"); K("l");K("l");K("l");
  Click(x+135,y+154); Thread.Sleep(7000); Shot("rewind");
  Click(x+690,y+381); Thread.Sleep(700); Shot("full");
  K("/"); K("loop 3; e; wa",500); Shot("type"); K("{ENTER}"); K("{ENTER}"); K("{ESC}"); Shot("typed"); K("^z");
  K("b"); Shot("big"); K("a"); Shot("map"); K("a"); K("{ESC}"); Shot("closed"); 
  p.Refresh(); Console.WriteLine("alive "+!p.HasExited+" mem "+p.WorkingSet64/1048576+" MB"); try{p.Kill();}catch{} }
}
