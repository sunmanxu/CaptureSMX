$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InF {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InF]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InF]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InF]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InF]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([InF]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InF]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([InF]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InF]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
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
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$ev='E:\Projects\capture-smx\docs\evidence'
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2800
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
# Number tool + leader line + draggable inline label editor (2-step placement)
ClickElement (FindByName $win '序号' ([System.Windows.Automation.ControlType]::RadioButton))
Click 600 420; Start-Sleep -Milliseconds 350
MoveTo 760 460; Start-Sleep -Milliseconds 150
Click 760 460; Start-Sleep -Milliseconds 700
$focused=[System.Windows.Automation.AutomationElement]::FocusedElement
"focused_after_number=$($focused.Current.AutomationId)"
$editorCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'NumberLabelEditor')
$ed=$win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$editorCond)
"editor_visible=$($null -ne $ed -and $ed.Current.BoundingRectangle.Width -gt 0) editor_rect=$($ed.Current.BoundingRectangle)"
[System.Windows.Forms.Clipboard]::SetText('流程说明')
KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 500
Shot 340 260 1400 820 (Join-Path $ev 'home-number-label-editing.png')
Press 13; Start-Sleep -Milliseconds 400
# Second number with label
Click 600 520; Start-Sleep -Milliseconds 350
MoveTo 760 560; Start-Sleep -Milliseconds 150
Click 760 560; Start-Sleep -Milliseconds 700
[System.Windows.Forms.Clipboard]::SetText('第二步')
KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 500
Press 13; Start-Sleep -Milliseconds 400
# Third number without label: Esc cancels leader/text but keeps badge
Click 600 660; Start-Sleep -Milliseconds 350
MoveTo 700 680; Start-Sleep -Milliseconds 150
Click 700 680; Start-Sleep -Milliseconds 600
Press 27; Start-Sleep -Milliseconds 400
ClickElement (FindByName $win '选择' ([System.Windows.Automation.ControlType]::RadioButton))
$minX=380; $minY=280; $maxX=1260; $maxY=840
foreach($ct in @([System.Windows.Automation.ControlType]::Button,[System.Windows.Automation.ControlType]::RadioButton)){
  $els=$win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$ct)))
  foreach($e in $els){ $r=$e.Current.BoundingRectangle; if($r.Width -gt 0){ if($r.Left -lt $minX){$minX=[int]$r.Left}; if($r.Top -lt $minY){$minY=[int]$r.Top}; if($r.Right -gt $maxX){$maxX=[int]$r.Right}; if($r.Bottom -gt $maxY){$maxY=[int]$r.Bottom} } }
}
$minX=[math]::Max(0,$minX-20); $minY=[math]::Max(0,$minY-20); $maxX=[math]::Min(3840,$maxX+20); $maxY=[math]::Min(2400,$maxY+20)
Shot $minX $minY ($maxX-$minX) ($maxY-$minY) (Join-Path $ev 'home-number-label-overlay.png')
"overlay_crop=${minX},${minY},$($maxX-$minX)x$($maxY-$minY)"
Press 13; Start-Sleep -Milliseconds 1000
'--- log ---'; Get-Content $log -Tail 8
$latest=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"shotfile=$($latest.FullName) size=$($latest.Length)"
Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-number-label-screenshot.png') -Force
try { $img=[System.Windows.Forms.Clipboard]::GetImage(); "clip_img=$($img.Width)x$($img.Height)" } catch { "clip_img_error=$($_.Exception.Message)" }
# wait for preview window
$pv=$null
for($i=0;$i -lt 20;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
"preview_found=$($pv -ne $null)"
if($pv){
  $r=$pv.Current.BoundingRectangle
  "preview_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
  $px=[math]::Max(0,[int]$r.Left-40); $py=[math]::Max(0,[int]$r.Top-40); $pw=[int]$r.Width+80; $ph=[int]$r.Height+80
  if($py+$ph -gt 2400){ $ph=2400-$py }
  Shot $px $py $pw $ph (Join-Path $ev 'home-preview-screenshot.png')
  # click thumbnail center to copy again
  Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+120))
  Start-Sleep -Milliseconds 500
  $hintCond=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'PreviewHintText')
  $hint=$pv.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$hintCond)
  if($hint){ "preview_hint_after_click=$($hint.Current.Name)" }
  # click close
  $cb=FindByName $pv '关闭' ([System.Windows.Automation.ControlType]::Button)
  if(-not $cb){ $cb=$pv.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$hintCond) }
  # close via UIA window pattern to avoid button name ambiguity
  $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
  Start-Sleep -Milliseconds 500
  "preview_after_close=$((GetWinByName 'CaptureSMX 预览') -ne $null)"
}
if(GetWinByName 'CaptureSMX 截图'){ 'WARN overlay still open' } else { 'overlay closed' }
