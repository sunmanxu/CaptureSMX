$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InL {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,int d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InL]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InL]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 70 }
function MouseDown(){ [InL]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InL]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp; Start-Sleep -Milliseconds 140 }
function RClick([int]$x,[int]$y){ MoveTo $x $y; [InL]::mouse_event(8,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40; [InL]::mouse_event(16,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 12;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/12)) ([int]($y1+($y2-$y1)*$i/12)); Start-Sleep -Milliseconds 25 }; MouseUp; Start-Sleep -Milliseconds 160 }
function Press([byte]$vk){ $s=[byte]([InL]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InL]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35; [InL]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35 }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWindows {
  $p=GetProc; $r=[System.Windows.Automation.AutomationElement]::RootElement
  return $r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
}
function GetWinByName([string]$name){ foreach($w in (GetWindows)){ if($w.Current.Name -eq $name){ return $w } }; return $null }
function FindByName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function ClickElement($e){ if(-not $e){ throw 'element not found' }; $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
function RectStr($r){ return "$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)" }
$ev='E:\Projects\capture-smx\docs\evidence'
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Start-Process -FilePath $exe
Start-Sleep -Milliseconds 1000
# ---- 1) screenshot mode toolbar layout
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2300
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'; if(-not $win){ throw 'overlay not found' }
$rb=[System.Windows.Automation.ControlType]::RadioButton
$bt=[System.Windows.Automation.ControlType]::Button
$sel=FindById $win 'SelectTool'; $nl=FindById $win 'NumberLabelToggle'; $rec=FindById $win 'RecordButton'; $pin=FindById $win 'PinButton'; $shot=FindById $win 'ScreenshotButton'; $cancel=FindById $win 'CancelButton'
"sel_rect=$(RectStr $sel.Current.BoundingRectangle) name=[$($sel.Current.Name)] help=[$($sel.Current.HelpText)]"
"record_rect=$(RectStr $rec.Current.BoundingRectangle) name=[$($rec.Current.Name)]"
"toggle_rect=$(RectStr $nl.Current.BoundingRectangle)"
"pin_rect=$(RectStr $pin.Current.BoundingRectangle) name=[$($pin.Current.Name)]"
"shot_rect=$(RectStr $shot.Current.BoundingRectangle) name=[$($shot.Current.Name)]"
"cancel_rect=$(RectStr $cancel.Current.BoundingRectangle)"
$selR=$sel.Current.BoundingRectangle; $recR=$rec.Current.BoundingRectangle; $nlR=$nl.Current.BoundingRectangle; $pinR=$pin.Current.BoundingRectangle; $shotR=$shot.Current.BoundingRectangle
"record_in_first_row=$([math]::Abs($recR.Y-$selR.Y) -lt 2) record_after_toggle=$($recR.X -gt $nlR.X)"
"pin_in_second_row=$([math]::Abs($pinR.Y-$shotR.Y) -lt 2) shot_text=[$($shot.Current.Name)]"
Shot 280 790 1100 170 (Join-Path $ev 'home-toolbar-final.png')
# red dot pixel check inside record button (sample near left part of button text)
$bmp=[System.Drawing.Bitmap]::new((Join-Path $ev 'home-toolbar-final.png'))
$redFound=$false
for($yy=[int]($recR.Top-792); $yy -lt [int]($recR.Bottom-792); $yy++){ for($xx=[int]($recR.Left-280); $xx -lt [int]($recR.Right-280); $xx++){ if($xx -ge 0 -and $yy -ge 0 -and $xx -lt 1100 -and $yy -lt 170){ $c=$bmp.GetPixel($xx,$yy); if($c.R -gt 180 -and $c.G -lt 120 -and $c.B -lt 120){ $redFound=$true; break } } }; if($redFound){ break } }
$bmp.Dispose(); "record_red_dot_found=$redFound"
# ---- 2) right click cancels screenshot
$shotDir=Join-Path $env:USERPROFILE 'Pictures\CaptureSMX\Screenshots'
$before=@(Get-ChildItem -LiteralPath $shotDir -Filter '*.png' -ErrorAction SilentlyContinue).Count
ClickElement (FindByName $win '矩形' $rb); Drag 500 400 700 520
RClick 800 500
Start-Sleep -Milliseconds 600
"overlay_after_rightclick=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
"pin_count_after_rightclick=$(@((GetWindows) | Where-Object { $_.Current.Name -eq 'CaptureSMX 置顶' }).Count)"
$after=@(Get-ChildItem -LiteralPath $shotDir -Filter '*.png' -ErrorAction SilentlyContinue).Count
"screenshot_count_delta_after_rightclick=$($after-$before)"
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Get-Content $log -Tail 4
# ---- 3) pin button works in screenshot mode
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2300
Drag 400 300 1200 800; Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'; if(-not $win){ throw 'second overlay not found' }
ClickElement (FindById $win 'PinButton')
Start-Sleep -Milliseconds 1100
$pinWin=GetWinByName 'CaptureSMX 置顶'; if(-not $pinWin){ throw 'pin window not found' }
"pin_rect=$(RectStr $pinWin.Current.BoundingRectangle) expected_shadow14=386,286,828x528"
Press 27; Start-Sleep -Milliseconds 400
"pin_after_esc=$((GetWinByName 'CaptureSMX 置顶') -ne $null)"
# ---- 4) record mode toolbar layout + right click cancel
Start-Process -FilePath $exe -ArgumentList '--record'
Start-Sleep -Milliseconds 2300
Drag 400 300 1200 800; Start-Sleep -Milliseconds 500
$winR=GetWinByName 'CaptureSMX 截图'; if(-not $winR){ throw 'record overlay not found' }
$recR2=(FindById $winR 'RecordButton').Current; $shotR2=(FindById $winR 'ScreenshotButton').Current; $selR2=(FindById $winR 'SelectTool').Current
"recordmode_record_name=[$($recR2.Name)] rect=$(RectStr $recR2.BoundingRectangle) row1=$([math]::Abs($recR2.BoundingRectangle.Y-$selR2.BoundingRectangle.Y) -lt 2)"
"recordmode_shot_name=[$($shotR2.Name)] rect=$(RectStr $shotR2.BoundingRectangle)"
Shot 280 790 1100 170 (Join-Path $ev 'home-toolbar-recordmode.png')
RClick 800 500; Start-Sleep -Milliseconds 500
"recordmode_overlay_after_rightclick=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
Get-Content $log -Tail 6
