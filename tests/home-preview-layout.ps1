$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InL {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InL]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InL]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 80 }
function MouseDown(){ [InL]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InL]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 35 }; MouseUp }
function Key([byte]$vk){ $scan=[byte]([InL]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InL]::keybd_event($vk,$scan,0,[UIntPtr]::Zero); [InL]::keybd_event($vk,$scan,2,[UIntPtr]::Zero) }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }
  return $null
}
# ensure no stale overlay
$ov=GetWinByName 'CaptureSMX 截图'; if($ov){ Key 0x1B; Start-Sleep -Milliseconds 500 }
Start-Process $exe -ArgumentList '--screenshot' | Out-Null
for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 150; $ov=GetWinByName 'CaptureSMX 截图'; if($ov){ break } }
if(-not $ov){ throw 'overlay not found' }
Start-Sleep -Milliseconds 400
Drag 400 300 1000 700
Start-Sleep -Milliseconds 450
Key 0x0D
$pv=$null
for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
if(-not $pv){ throw 'preview not found' }
Start-Sleep -Milliseconds 300
$wr=$pv.Current.BoundingRectangle
"window_rect=$([math]::Round($wr.X)),$([math]::Round($wr.Y)),$([math]::Round($wr.Width))x$([math]::Round($wr.Height))"
$all=$pv.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition)
foreach($e in $all){
  $br=$e.Current.BoundingRectangle
  if($br.Width -gt 0 -and $br.Height -gt 0){
    $inside = ($br.Left -ge $wr.Left - 1 -and $br.Right -le $wr.Right + 1 -and $br.Top -ge $wr.Top - 1 -and $br.Bottom -le $wr.Bottom + 1)
    "$($e.Current.ControlType.ProgrammaticName) name='$($e.Current.Name)' id='$($e.Current.AutomationId)' rect=$([math]::Round($br.X)),$([math]::Round($br.Y)),$([math]::Round($br.Width))x$([math]::Round($br.Height)) inside=$inside"
  }
}
try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {}
