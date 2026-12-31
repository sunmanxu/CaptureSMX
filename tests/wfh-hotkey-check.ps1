$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class In {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[In]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [In]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 60 }
function MouseDown(){ [In]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 50 }
function MouseUp(){ [In]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 50 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 30 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([In]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [In]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([In]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [In]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
function Hotkey([byte]$vk){ KeyDown 18; KeyDown 16; Press $vk; KeyUp 16; KeyUp 18 }
function GetWin {
  $p=Get-Process CaptureSMX | Select-Object -First 1
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq 'CaptureSMX 截图'){ return $w } }
  return $null
}
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Hotkey 82; Start-Sleep -Milliseconds 1300
$win=GetWin; "hotkey_record_open=$([bool]$win)"
if($win){ Press 27; Start-Sleep -Milliseconds 500 }
Hotkey 83; Start-Sleep -Milliseconds 1300
$win=GetWin; "hotkey_shot_open=$([bool]$win)"
if($win){ Press 27; Start-Sleep -Milliseconds 500 }
Hotkey 82; Start-Sleep -Milliseconds 1300
$win=GetWin; "hotkey_record2_open=$([bool]$win)"
if($win){
  Drag 500 350 1100 700
  Start-Sleep -Milliseconds 350
  Press 13
  Start-Sleep -Milliseconds 5300
}
Hotkey 82
Start-Sleep -Milliseconds 2800
'--- log tail ---'; Get-Content $log -Tail 20
"overlay_open=$([bool](GetWin))"
$latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"latest_record=$($latest.Name) size=$($latest.Length) mtime=$($latest.LastWriteTime.ToString('HH:mm:ss'))"
Get-Process CaptureSMX | ForEach-Object { "pid=$($_.Id) responding=$($_.Responding)" }
