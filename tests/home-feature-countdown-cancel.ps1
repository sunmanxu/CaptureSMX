$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InC {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InC]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InC]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InC]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InC]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function Press([byte]$vk){ $s=[byte]([InC]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InC]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40; [InC]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function GetWinByName([string]$name){
  $p=Get-Process CaptureSMX | Select-Object -First 1
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }
  return $null
}
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$start=Get-Date
Start-Process -FilePath $exe -ArgumentList '--record'
Start-Sleep -Milliseconds 2800
Drag 400 300 1000 650
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
Press 13
Start-Sleep -Milliseconds 700
"overlay_in_countdown=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
Press 27
Start-Sleep -Milliseconds 1600
"overlay_after_esc=$((GetWinByName 'CaptureSMX 截图') -ne $null) bar_after_esc=$((GetWinByName 'CaptureSMX 录制中') -ne $null) frame_after_esc=$((GetWinByName 'CaptureSMX 录制范围') -ne $null)"
Get-Content $log -Tail 8
$newVid=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start }
"new_recording_files=$($newVid.Count)"
