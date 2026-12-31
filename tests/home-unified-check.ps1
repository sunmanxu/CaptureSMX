param([string]$OutDir = 'E:\Projects\capture-smx\docs\evidence')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InH {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InH]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InH]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InH]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InH]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 30 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([InH]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InH]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([InH]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InH]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetWin {
  $p=Get-Process CaptureSMX | Select-Object -First 1
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq 'CaptureSMX 截图'){ return $w } }
  return $null
}
function ClickName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  $e=$win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
  if(-not $e){ throw "not found $name" }
  $r=$e.Current.BoundingRectangle
  Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2))
  Start-Sleep -Milliseconds 160
}
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 1700
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$win=GetWin
if(-not $win){ throw 'overlay not found' }
# screenshot overlay crop covering selection plus full toolbar (DPI-aware union)
$minX=360; $minY=280; $maxX=1240; $maxY=820
foreach($ct in @([System.Windows.Automation.ControlType]::Button,[System.Windows.Automation.ControlType]::RadioButton)){
  $els=$win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$ct)))
  foreach($e in $els){ $r=$e.Current.BoundingRectangle; if($r.Width -gt 0){ if($r.Left -lt $minX){$minX=[int]$r.Left}; if($r.Top -lt $minY){$minY=[int]$r.Top}; if($r.Right -gt $maxX){$maxX=[int]$r.Right}; if($r.Bottom -gt $maxY){$maxY=[int]$r.Bottom} } }
}
$minX=[math]::Max(0,$minX-20); $minY=[math]::Max(0,$minY-20); $maxX=[math]::Min(3840,$maxX+20); $maxY=[math]::Min(2400,$maxY+20)
Shot $minX $minY ($maxX-$minX) ($maxY-$minY) (Join-Path $OutDir 'home-4k200-unified.png')
"overlay_crop=${minX},${minY},$($maxX-$minX)x$($maxY-$minY)"
$rads=$win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::RadioButton)))
$sw=@(); foreach($r in $rads){ if($r.Current.Name -eq ''){ $sw += $r } }
$sw=@($sw | Sort-Object { $_.Current.BoundingRectangle.Left })
$g=$sw[3].Current.BoundingRectangle
Click ([int]($g.Left+$g.Width/2)) ([int]($g.Top+$g.Height/2)); Start-Sleep -Milliseconds 160
ClickName $win '矩形' ([System.Windows.Automation.ControlType]::RadioButton); Drag 500 380 700 520
ClickName $win '直线' ([System.Windows.Automation.ControlType]::RadioButton); Drag 720 400 920 480
ClickName $win '箭头' ([System.Windows.Automation.ControlType]::RadioButton); Drag 900 560 1100 680
ClickName $win '高亮' ([System.Windows.Automation.ControlType]::RadioButton); Drag 440 600 1000 600
ClickName $win '序号' ([System.Windows.Automation.ControlType]::RadioButton); Click 1080 430; Click 1080 480
ClickName $win '文字' ([System.Windows.Automation.ControlType]::RadioButton); Click 450 650; Start-Sleep -Milliseconds 450
[System.Windows.Forms.Clipboard]::SetText('家用 4K 200% 统一框选测试')
KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 600
for($i=0; $i -lt 4; $i++){ Press 13; Start-Sleep -Milliseconds 600; if(-not (GetWin)){ break } }
Start-Sleep -Milliseconds 500
'--- log ---'; Get-Content $log -Tail 9
$latest=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"shotfile=$($latest.FullName) size=$($latest.Length) mtime=$($latest.LastWriteTime.ToString('HH:mm:ss'))"
try { $img=[System.Windows.Forms.Clipboard]::GetImage(); if($img){ "clip=$($img.Width)x$($img.Height)"; $img.Save((Join-Path $OutDir 'home-4k200-screenshot-800x500.png'),[System.Drawing.Imaging.ImageFormat]::Png) } else { 'clip=NONE' } } catch { "clipcheck error: $($_.Exception.Message)" }
if(GetWin){ 'WARN overlay still open' } else { 'overlay closed' }
