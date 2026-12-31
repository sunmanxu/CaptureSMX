$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InVS {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InVS]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InVS]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InVS]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InVS]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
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
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$env:CAPTURESMX_BUBBLE_VISUAL_TEST='1'
Start-Process -FilePath $exe | Out-Null
Start-Sleep -Milliseconds 1200
Start-Process -FilePath $exe -ArgumentList '--screenshot' | Out-Null
Start-Sleep -Milliseconds 2400
Drag 400 300 1400 900
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
$rec=FindByName $win '● 录屏' ([System.Windows.Automation.ControlType]::Button)
ClickElement $rec
$bubble=$null
for($i=0;$i -lt 60;$i++){ Start-Sleep -Milliseconds 200; $bubble=GetWinByName 'CaptureSMX 录制气泡'; if($bubble){ break } }
if(-not $bubble){ throw 'bubble not found' }
Start-Sleep -Milliseconds 1100
$r=$bubble.Current.BoundingRectangle
$px=[math]::Max(0,[int]$r.Left-18); $py=[math]::Max(0,[int]$r.Top-18); $pw=[int]$r.Width+36; $ph=[int]$r.Height+36
"bubble_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
Shot $px $py $pw $ph (Join-Path $ev 'home-bubble-visual-recording.png')
$pause=FindById $bubble 'RecordingPauseButton'; ClickElement $pause; Start-Sleep -Milliseconds 550
Shot $px $py $pw $ph (Join-Path $ev 'home-bubble-visual-paused.png')
ClickElement $pause; Start-Sleep -Milliseconds 400
$stop=FindById $bubble 'RecordingStopButton'; ClickElement $stop
$pv=$null
for($i=0;$i -lt 60;$i++){ Start-Sleep -Milliseconds 250; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
Start-Sleep -Milliseconds 900
if($pv){
  $pr=$pv.Current.BoundingRectangle
  $ppx=[math]::Max(0,[int]$pr.Left-16); $ppy=[math]::Max(0,[int]$pr.Top-16); $ppw=[int]$pr.Width+32; $pph=[int]$pr.Height+32
  Shot $ppx $ppy $ppw $pph (Join-Path $ev 'home-preview-video-thumb-screen.png')
  try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { }
}
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Remove-Item Env:CAPTURESMX_BUBBLE_VISUAL_TEST -ErrorAction SilentlyContinue
Start-Process -FilePath $exe | Out-Null
Start-Sleep -Milliseconds 800
"restarted_normal_pid=$((GetProc).Id)"
