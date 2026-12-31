$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InE2 {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
}
"@
[InE2]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InE2]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 70 }
function MouseDown(){ [InE2]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InE2]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function KeyDown([byte]$vk){ $scan=[byte]([InE2]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InE2]::keybd_event($vk,$scan,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function KeyUp([byte]$vk){ $scan=[byte]([InE2]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InE2]::keybd_event($vk,$scan,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function KeyPress([byte]$vk){ KeyDown $vk; KeyUp $vk }
function DragSimple([int]$x1,[int]$y1,[int]$x2,[int]$y2,[bool]$shift){
  MoveTo $x1 $y1; MouseDown
  $start=1
  if($shift){
    for($i=1;$i -le 4;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/16)) ([int]($y1+($y2-$y1)*$i/16)); Start-Sleep -Milliseconds 35 }
    KeyDown 0x10; $start=5
  }
  for($i=$start;$i -le 16;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/16)) ([int]($y1+($y2-$y1)*$i/16)); Start-Sleep -Milliseconds 35 }
  Start-Sleep -Milliseconds 300
  MouseUp; Start-Sleep -Milliseconds 250
  if($shift){ KeyUp 0x10 }
  Start-Sleep -Milliseconds 300
}
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc; $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }; return $null
}
function CloseWin($w){ try { $w.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }
# release any stuck modifiers / mouse
[InE2]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
[InE2]::keybd_event(0x10,0,2,[UIntPtr]::Zero)
[InE2]::keybd_event(0x11,0,2,[UIntPtr]::Zero)
[InE2]::keybd_event(0x12,0,2,[UIntPtr]::Zero)
$r=[System.Windows.Automation.AutomationElement]::RootElement
foreach($w in $r.FindAll([System.Windows.Automation.TreeScope]::Children,[System.Windows.Automation.Condition]::TrueCondition)){
  if($w.Current.ClassName -eq 'CabinetWClass' -and $w.Current.Name -like 'capture-smx-explorer-test*'){ CloseWin $w }
}
Start-Sleep -Milliseconds 400
$folder='E:\Temp\capture-smx-explorer-test'
if(Test-Path -LiteralPath $folder){ Remove-Item -LiteralPath $folder -Recurse -Force }
New-Item -ItemType Directory -Force -Path $folder | Out-Null
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Start-Process $exe | Out-Null
Start-Sleep -Milliseconds 900
Start-Process explorer.exe -ArgumentList $folder
$exp=$null
for($i=0;$i -lt 50;$i++){
  Start-Sleep -Milliseconds 250
  foreach($w in $r.FindAll([System.Windows.Automation.TreeScope]::Children,[System.Windows.Automation.Condition]::TrueCondition)){
    if($w.Current.ClassName -eq 'CabinetWClass' -and $w.Current.Name -like 'capture-smx-explorer-test*'){ $exp=$w; break }
  }
  if($exp){ break }
}
if(-not $exp){ throw 'explorer not found' }
$hwnd=[IntPtr]$exp.Current.NativeWindowHandle
[InE2]::ShowWindow($hwnd,9) | Out-Null
[InE2]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 400
$er=$exp.Current.BoundingRectangle
"explorer_rect=$([int]$er.X),$([int]$er.Y),$([int]$er.Width)x$([int]$er.Height)"
$tx=[int]($er.Left + $er.Width*0.55); $ty=[int]($er.Top + $er.Height*0.55)
function MakeShot([string]$label){
  $t0=Get-Date
  Start-Process $exe -ArgumentList '--screenshot' | Out-Null
  $ov=$null
  for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 150; $ov=GetWinByName 'CaptureSMX 截图'; if($ov){ break } }
  if(-not $ov){ throw "overlay not found $label" }
  Start-Sleep -Milliseconds 250
  DragSimple 400 300 1000 700 $false
  Start-Sleep -Milliseconds 350
  KeyPress 0x0D
  $pv=$null
  for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
  if(-not $pv){ throw "preview not found $label" }
  Start-Sleep -Milliseconds 350
  $shot=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots\*.png" | Where-Object { $_.LastWriteTime -ge $t0 } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if(-not $shot){ throw "screenshot file not found $label" }
  $pr=$pv.Current.BoundingRectangle
  $sx=[int]($pr.Left + $pr.Width/2); $sy=[int]($pr.Top + $pr.Height*0.34)
  return @{ Pv=$pv; Shot=$shot; Sx=$sx; Sy=$sy }
}
# 1) Shift move to empty folder
$a=MakeShot 'A'
"shotA=$($a.Shot.FullName)"
DragSimple $a.Sx $a.Sy $tx $ty $true
Start-Sleep -Milliseconds 1800
"move_folder_has_A=$(Test-Path -LiteralPath (Join-Path $folder $a.Shot.Name)) orig_A_exists_after_move=$(Test-Path -LiteralPath $a.Shot.FullName)"
CloseWin $a.Pv; Start-Sleep -Milliseconds 300
# 2) Normal copy to folder (fresh file)
$b=MakeShot 'B'
"shotB=$($b.Shot.FullName)"
DragSimple $b.Sx $b.Sy $tx $ty $false
Start-Sleep -Milliseconds 1800
"copy_folder_has_B=$(Test-Path -LiteralPath (Join-Path $folder $b.Shot.Name)) orig_B_exists_after_copy=$(Test-Path -LiteralPath $b.Shot.FullName)"
CloseWin $b.Pv; Start-Sleep -Milliseconds 300
CloseWin $exp
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Get-Content $log -Tail 8