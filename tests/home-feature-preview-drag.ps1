$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InD {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InD]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InD]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 60 }
function MouseDown(){ [InD]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InD]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Press([byte]$vk){ $s=[byte]([InD]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InD]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40; [InD]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $all=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)))
  if($all.Count -gt 0){ return $all[0] }
  return $null
}
$dropFile='E:\Temp\capture-smx-drop.txt'
if(Test-Path -LiteralPath $dropFile){ Remove-Item -LiteralPath $dropFile -Force }
$helper=Start-Process pwsh -ArgumentList @('-NoProfile','-Sta','-ExecutionPolicy','Bypass','-File','E:\Projects\capture-smx\tests\drop-target.ps1') -PassThru
Start-Sleep -Milliseconds 1500
$target=GetWinByName 'CaptureSMX DropTarget'
if(-not $target){ Stop-Process -Id $helper.Id -Force -ErrorAction SilentlyContinue; throw 'drop target not found' }
$tr=$target.Current.BoundingRectangle
"target_rect=$([int]$tr.X),$([int]$tr.Y),$([int]$tr.Width)x$([int]$tr.Height)"
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2800
Drag 400 300 850 650
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ Stop-Process -Id $helper.Id -Force -ErrorAction SilentlyContinue; throw 'overlay not found' }
Press 13
Start-Sleep -Milliseconds 1200
$pv=$null
for($i=0;$i -lt 25;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
if(-not $pv){ Stop-Process -Id $helper.Id -Force -ErrorAction SilentlyContinue; throw 'preview not found' }
$pr=$pv.Current.BoundingRectangle
"preview_rect=$([int]$pr.X),$([int]$pr.Y),$([int]$pr.Width)x$([int]$pr.Height)"
$sx=[int]($pr.Left+$pr.Width/2); $sy=[int]($pr.Top+150)
$tx=[int]($tr.Left+$tr.Width/2); $ty=[int]($tr.Top+$tr.Height/2)
"drag_from=$sx,$sy drag_to=$tx,$ty"
MoveTo $sx $sy; MouseDown
for($i=1;$i -le 18;$i++){ MoveTo ([int]($sx+($tx-$sx)*$i/18)) ([int]($sy+($ty-$sy)*$i/18)); Start-Sleep -Milliseconds 50 }
Start-Sleep -Milliseconds 400
MouseUp
Start-Sleep -Milliseconds 1000
"drop_file_exists=$(Test-Path -LiteralPath $dropFile)"
if(Test-Path -LiteralPath $dropFile){ Get-Content -LiteralPath $dropFile }
'--- log tail ---'; Get-Content $log -Tail 12
try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { }
Start-Sleep -Milliseconds 400
Stop-Process -Id $helper.Id -Force -ErrorAction SilentlyContinue
