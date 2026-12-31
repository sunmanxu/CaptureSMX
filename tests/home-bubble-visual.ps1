$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InV {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left,Top,Right,Bottom; }
}
"@
[InV]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InV]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InV]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InV]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function PrintWin([IntPtr]$hwnd,[string]$path){
  $r=New-Object InV+RECT
  [InV]::GetWindowRect($hwnd,[ref]$r) | Out-Null
  $w=$r.Right-$r.Left; $h=$r.Bottom-$r.Top
  $bmp=[System.Drawing.Bitmap]::new($w,$h,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  $hdc=$g.GetHdc()
  $ok=[InV]::PrintWindow($hwnd,$hdc,2)
  $g.ReleaseHdc($hdc); $g.Dispose()
  $bmp.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  return "printwindow=$ok size=${w}x${h}"
}
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }
  return $null
}
function FindByName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function FindById($win,[string]$id){
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id)))
}
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 200 }
$ev='E:\Projects\capture-smx\docs\evidence'
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2400
Drag 400 300 1400 900
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
$rec=FindByName $win '● 录屏' ([System.Windows.Automation.ControlType]::Button)
ClickElement $rec
$bubble=$null
for($i=0;$i -lt 60;$i++){ Start-Sleep -Milliseconds 200; $bubble=GetWinByName 'CaptureSMX 录制气泡'; if($bubble){ break } }
if(-not $bubble){ throw 'bubble not found' }
Start-Sleep -Milliseconds 900
$hwnd=[IntPtr]$bubble.Current.NativeWindowHandle
"bubble_hwnd=$hwnd"
PrintWin $hwnd (Join-Path $ev 'home-bubble-visual-recording.png')
$r=$bubble.Current.BoundingRectangle
"bubble_dip_rect=$([math]::Round($r.X)),$([math]::Round($r.Y)),$([math]::Round($r.Width))x$([math]::Round($r.Height))"
foreach($id in @('BubbleStatusText','BubbleElapsedText','RecordingPauseButton','RecordingStopButton')){
  $el=FindById $bubble $id
  if($el){ $er=$el.Current.BoundingRectangle; "  $id rect=$([int]$er.X),$([int]$er.Y),$([int]$er.Width)x$([int]$er.Height) inside=$($er.Left -ge $r.Left -and $er.Right -le $r.Right -and $er.Top -ge $r.Top -and $er.Bottom -le $r.Bottom)" }
}
$pause=FindById $bubble 'RecordingPauseButton'; ClickElement $pause; Start-Sleep -Milliseconds 500
PrintWin $hwnd (Join-Path $ev 'home-bubble-visual-paused.png')
ClickElement $pause; Start-Sleep -Milliseconds 400
$stop=FindById $bubble 'RecordingStopButton'; ClickElement $stop
$pv=$null
for($i=0;$i -lt 50;$i++){ Start-Sleep -Milliseconds 250; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
if($pv){ try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { } }
"done preview=$($pv -ne $null)"
