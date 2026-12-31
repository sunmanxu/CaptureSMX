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
function MoveTo([int]$x,[int]$y){ [InD]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 70 }
function MouseDown(){ [InD]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 100 }
function MouseUp(){ [InD]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function DragSlow([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 14;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/14)) ([int]($y1+($y2-$y1)*$i/14)); Start-Sleep -Milliseconds 35 }; MouseUp; Start-Sleep -Milliseconds 200 }
function KeyDown([byte]$vk){ $scan=[byte]([InD]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InD]::keybd_event($vk,$scan,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function KeyUp([byte]$vk){ $scan=[byte]([InD]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InD]::keybd_event($vk,$scan,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function DragSlowWithShift([int]$x1,[int]$y1,[int]$x2,[int]$y2){
  MoveTo $x1 $y1; MouseDown
  for($i=1;$i -le 4;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/14)) ([int]($y1+($y2-$y1)*$i/14)); Start-Sleep -Milliseconds 35 }
  KeyDown 0x10
  for($i=5;$i -le 14;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/14)) ([int]($y1+($y2-$y1)*$i/14)); Start-Sleep -Milliseconds 35 }
  Start-Sleep -Milliseconds 250
  MouseUp; Start-Sleep -Milliseconds 200
  KeyUp 0x10
}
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
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$ev='E:\Projects\capture-smx\docs\evidence'
$resultFile='E:\Temp\capture-smx-drop-result.txt'
$root='E:\Temp\capture-smx-drop-dest'
if(Test-Path -LiteralPath $root){ Remove-Item -LiteralPath $root -Recurse -Force }
if(Test-Path -LiteralPath $resultFile){ Remove-Item -LiteralPath $resultFile -Force }
$target=Start-Process -FilePath 'pwsh' -ArgumentList '-NoProfile','-ExecutionPolicy','Bypass','-File','E:\Projects\capture-smx\tests\drop-target-move.ps1' -PassThru
Start-Sleep -Milliseconds 900
$start=Get-Date
Start-Process -FilePath $exe -ArgumentList '--screenshot' | Out-Null
Start-Sleep -Milliseconds 2400
DragSlow 400 300 1200 750
Start-Sleep -Milliseconds 500
KeyDown 0x0D; KeyUp 0x0D
$pv=$null
for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
if(-not $pv){ throw 'preview not found' }
Start-Sleep -Milliseconds 500
$shot=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots\*.png" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if(-not $shot){ throw 'screenshot file not found' }
"shot=$($shot.FullName)"
$rect=New-Object System.Drawing.Rectangle([int]$pv.Current.BoundingRectangle.X,[int]$pv.Current.BoundingRectangle.Y,[int]$pv.Current.BoundingRectangle.Width,[int]$pv.Current.BoundingRectangle.Height)
"screenshot_preview_rect=$($rect.X),$($rect.Y),$($rect.Width)x$($rect.Height)"
Shot ([math]::Max(0,$rect.X-10)) ([math]::Max(0,$rect.Y-10)) ($rect.Width+20) ($rect.Height+20) (Join-Path $ev 'home-preview-screenshot-new.png')
$sx=[int]($rect.Left + $rect.Width/2); $sy=[int]($rect.Top + $rect.Height*0.34)
$tx=1760; $ty=770
"drag_from=$sx,$sy to=$tx,$ty"
DragSlow $sx $sy $tx $ty
Start-Sleep -Milliseconds 1200
"copy_drag_result:"
if(Test-Path -LiteralPath $resultFile){ Get-Content -LiteralPath $resultFile } else { 'NO RESULT FILE (copy)' }
$copyExists = (Test-Path -LiteralPath (Join-Path $root ("copy\" + $shot.Name)))
$origExistsAfterCopy = (Test-Path -LiteralPath $shot.FullName)
"copy_orig_exists=$origExistsAfterCopy copy_dest_exists=$copyExists"
$pv2=GetWinByName 'CaptureSMX 预览'
if($pv2 -and -not $pv2.Current.BoundingRectangle.IsEmpty){
  $rect2=New-Object System.Drawing.Rectangle([int]$pv2.Current.BoundingRectangle.X,[int]$pv2.Current.BoundingRectangle.Y,[int]$pv2.Current.BoundingRectangle.Width,[int]$pv2.Current.BoundingRectangle.Height)
  $sx2=[int]($rect2.Left + $rect2.Width/2); $sy2=[int]($rect2.Top + $rect2.Height*0.34)
  DragSlowWithShift $sx2 $sy2 ($tx+20) ($ty+10)
  Start-Sleep -Milliseconds 1200
  "move_drag_result:"
  if(Test-Path -LiteralPath $resultFile){ Get-Content -LiteralPath $resultFile } else { 'NO RESULT FILE (move)' }
  $moveExists = (Test-Path -LiteralPath (Join-Path $root ("move\" + $shot.Name)))
  $origExistsAfterMove = (Test-Path -LiteralPath $shot.FullName)
  "move_orig_exists=$origExistsAfterMove move_dest_exists=$moveExists"
} else { 'preview not available for move drag' }
$hintEl=$pv2.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'PreviewHintText')))
if($hintEl){ "hint_after=$($hintEl.Current.Name)" }
'--- log tail ---'; Get-Content $log -Tail 12
try { if($pv2){ $pv2.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } } catch { }
try { if(-not $target.HasExited){ Stop-Process -Id $target.Id -Force } } catch { }
