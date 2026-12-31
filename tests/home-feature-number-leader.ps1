$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InN {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InN]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InN]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 80 }
function MouseDown(){ [InN]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InN]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 70 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 12;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/12)) ([int]($y1+($y2-$y1)*$i/12)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([InN]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InN]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([InN]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InN]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc; $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }; return $null
}
function FindByName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
function RectStr($r){ return "$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)" }
$ev='E:\Projects\capture-smx\docs\evidence'
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Start-Process -FilePath $exe
Start-Sleep -Milliseconds 900
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2500
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
ClickElement (FindByName $win '序号' ([System.Windows.Automation.ControlType]::RadioButton))
# 1) first click -> badge + rubber-band leader (no text box yet)
Click 600 420; Start-Sleep -Milliseconds 450
$ed0=FindById $win 'NumberLabelEditor'
"after_first_click_editor=$($ed0 -ne $null)"
if($ed0){ "after_first_click_editor_rect=$(RectStr $ed0.Current.BoundingRectangle)" }
"focused_after_first_click=$([System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId)"
MoveTo 700 455; MoveTo 820 485; MoveTo 900 500; Start-Sleep -Milliseconds 350
$ed1=FindById $win 'NumberLabelEditor'
if($ed1){ "after_move_editor_rect=$(RectStr $ed1.Current.BoundingRectangle)" } else { "after_move_editor=not_in_tree" }
Shot 340 260 1400 720 (Join-Path $ev 'home-number-leader-preview.png')
# 2) second click sets leader endpoint and opens text editor there
Click 900 500; Start-Sleep -Milliseconds 800
"focused_after_second_click=$([System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId)"
$editor=FindById $win 'NumberLabelEditor'
if(-not $editor){ throw 'NumberLabelEditor not found after second click' }
$er=$editor.Current.BoundingRectangle
$ex0=[int]$er.X; $ey0=[int]$er.Y
"editor_rect_after_second_click=$(RectStr $er)"
Shot 340 260 1400 720 (Join-Path $ev 'home-number-leader-editing.png')
# 3) drag text box by its grip for fine positioning (grip is the 22 DIP left strip of the box)
$scale=$er.Height/31.0
$gx=[int]($er.X - 11*$scale); $gy=[int]($er.Y + $er.Height/2)
"grip_center=$gx,$gy scale=$scale"
Drag $gx $gy ($gx-100) ($gy+160)
Start-Sleep -Milliseconds 500
$er2=$editor.Current.BoundingRectangle
"editor_rect_after_drag=$(RectStr $er2) dx=$([int]($er2.X-$ex0)) dy=$([int]($er2.Y-$ey0))"
"focused_after_drag=$([System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId)"
Shot 340 260 1400 720 (Join-Path $ev 'home-number-leader-dragged.png')
# 4) type label text (IME-free clipboard paste), commit, then place badge #2 and Esc-cancel its leader
[System.Windows.Forms.Clipboard]::SetText('流程说明')
KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 450
Shot 340 260 1400 720 (Join-Path $ev 'home-number-leader-typed.png')
Press 13; Start-Sleep -Milliseconds 450
$ed2=FindById $win 'NumberLabelEditor'
"editor_after_commit=$($ed2 -ne $null)"
if($ed2){ "editor_rect_after_commit=$(RectStr $ed2.Current.BoundingRectangle)" }
Click 600 600; Start-Sleep -Milliseconds 350
MoveTo 760 640; MoveTo 820 660; Start-Sleep -Milliseconds 300
Press 27; Start-Sleep -Milliseconds 450
"overlay_after_esc_still_open=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
$ed3=FindById $win 'NumberLabelEditor'
if($ed3){ "editor_rect_after_esc=$(RectStr $ed3.Current.BoundingRectangle)" } else { "editor_after_esc=not_in_tree" }
Shot 340 260 1400 720 (Join-Path $ev 'home-number-leader-committed.png')
# 5) confirm screenshot and inspect PNG
ClickElement (FindByName $win '选择' ([System.Windows.Automation.ControlType]::RadioButton))
Press 13; Start-Sleep -Milliseconds 1100
$latest=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots\*.png" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"shotfile=$($latest.FullName) size=$($latest.Length)"
Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-number-leader-screenshot.png') -Force
try { $img=[System.Windows.Forms.Clipboard]::GetImage(); "clip_img=$($img.Width)x$($img.Height)" } catch { "clip_img_error=$($_.Exception.Message)" }
$pv=$null
for($i=0;$i -lt 25;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
"preview_found=$($pv -ne $null)"
if($pv){ try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Get-Content $log -Tail 8