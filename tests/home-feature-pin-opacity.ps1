$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InOp {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,int d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InOp]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InOp]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 60 }
function MouseDown(){ [InOp]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 70 }
function MouseUp(){ [InOp]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp; Start-Sleep -Milliseconds 130 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 20 }; MouseUp; Start-Sleep -Milliseconds 140 }
function Wheel([int]$delta){ [InOp]::mouse_event(0x0800,0,0,$delta,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function KeyDown([byte]$vk){ $s=[byte]([InOp]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InOp]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
function KeyUp([byte]$vk){ $s=[byte]([InOp]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InOp]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 30 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetWindows {
  $p=Get-Process CaptureSMX | Select-Object -First 1; $r=[System.Windows.Automation.AutomationElement]::RootElement
  return $r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
}
function GetWinByName([string]$name){ foreach($w in (GetWindows)){ if($w.Current.Name -eq $name){ return $w } }; return $null }
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function ClickElement($e){ if(-not $e){ throw 'element not found' }; $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 150 }
function RectStr($r){ return "$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)" }
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Start-Process -FilePath $exe; Start-Sleep -Milliseconds 1000
Start-Process -FilePath $exe -ArgumentList '--screenshot'; Start-Sleep -Milliseconds 2200
Drag 400 300 1200 800; Start-Sleep -Milliseconds 400
$win=GetWinByName 'CaptureSMX 截图'; if(-not $win){ throw 'overlay not found' }
ClickElement (FindById $win 'PinButton'); Start-Sleep -Milliseconds 1100
$pin=GetWinByName 'CaptureSMX 置顶'; if(-not $pin){ throw 'pin not found' }
$r=$pin.Current.BoundingRectangle; "pin_rect=$(RectStr $r)"
$cx=[int]($r.X+$r.Width/2); $cy=[int]($r.Y+$r.Height/2)
MoveTo $cx $cy; Start-Sleep -Milliseconds 150
KeyDown 17
for($i=0;$i -lt 25;$i++){ Wheel -120 }
Start-Sleep -Milliseconds 250
$st=FindById $pin 'PinStatusText'; if($st){ "status_min=$($st.Current.Name)" }
KeyUp 17
Start-Sleep -Milliseconds 150
KeyDown 17
for($i=0;$i -lt 25;$i++){ Wheel 120 }
Start-Sleep -Milliseconds 250
$st2=FindById $pin 'PinStatusText'; if($st2){ "status_max=$($st2.Current.Name)" }
KeyUp 17
Start-Sleep -Milliseconds 150
Press 27; Start-Sleep -Milliseconds 350
"pin_after_esc=$((GetWinByName 'CaptureSMX 置顶') -ne $null)"
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$lines=Get-Content $log; "opacity_min_log=" + (($lines | Select-String 'Pin opacity: 5%' | Measure-Object).Count -gt 0); "opacity_max_log=" + (($lines | Select-String 'Pin opacity: 100%' | Measure-Object).Count -gt 0); $lines | Select-Object -Last 10
