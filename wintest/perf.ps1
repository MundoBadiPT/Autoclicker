Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32.dll")] public static extern void keybd_event(byte k, byte s, int f, int e); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);'
$exe = "$pwd\Autoclicker.exe"; $ini = "$env:APPDATA\Autoclicker\settings.ini"
function Quit { try { [Threading.EventWaitHandle]::OpenExisting('Autoclicker.Exit.5b8e').Set() | Out-Null } catch {}; Start-Sleep 2; Get-Process Autoclicker -ErrorAction SilentlyContinue | Stop-Process }
function Cpu($p, $sec, $what) { $p.Refresh(); $a = $p.TotalProcessorTime.TotalMilliseconds; Start-Sleep $sec; $p.Refresh(); $b = $p.TotalProcessorTime.TotalMilliseconds; "{0,-34} cpu {1,6:N2}%  ws {2,4} MB  private {3,4} MB" -f $what, (($b - $a) / $sec / 10), ($p.WorkingSet64 / 1MB -as [int]), ($p.PrivateMemorySize64 / 1MB -as [int]) }
function Set-Ini($h) { $t = Get-Content $ini; foreach ($k in $h.Keys) { $t = @($t | Where-Object { $_ -notmatch "^$k=" }) + "$k=$($h[$k])" }; $t | Set-Content $ini -Encoding utf8 }
$p = Start-Process $exe -PassThru; Start-Sleep 8; Quit
Set-Ini @{ tours = 255; tutorialSeen = 1 }
foreach ($i in 1..5) { $p = Start-Process $exe -PassThru; Start-Sleep 4; if ($i -eq 5) { Start-Sleep 6; Cpu $p 10 'idle, window open' } ; Quit }
$p = Start-Process $exe -ArgumentList '--background' -PassThru; Start-Sleep 9; Cpu $p 10 'idle in the tray'; Quit
foreach ($s in 10, 100, 200) {
  Set-Ini @{ mode = 1; x = 1200; y = 100; speed = $s; unit = 0; startDelay = 0 }
  $p = Start-Process $exe -PassThru; Start-Sleep 6
  [W.U]::keybd_event(0x75, 0, 0, 0); Start-Sleep -Milliseconds 60; [W.U]::keybd_event(0x75, 0, 2, 0); Start-Sleep 2
  Cpu $p 10 "clicking $s/s, window open"
  [W.U]::keybd_event(0x75, 0, 0, 0); Start-Sleep -Milliseconds 60; [W.U]::keybd_event(0x75, 0, 2, 0); Start-Sleep 1; Quit
}
foreach ($t in 1, 3, 7) { Set-Ini @{ tab = $t }; $p = Start-Process $exe -PassThru; Start-Sleep 6; Cpu $p 6 "idle on tab $t"; Quit }
Get-ChildItem "$env:APPDATA\Autoclicker\Logs" | Get-Content | Select-String 'Startup|Run ended|ERROR'
