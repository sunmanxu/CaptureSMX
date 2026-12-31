$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InPin {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,int d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InPin]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InPin]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 70 }
function MouseDown(){ [InPin]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InPin]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp; Start-Sleep -Milliseconds 140 }
function RClick([int]$x,[int]$y){ MoveTo $x $y; [InPin]::mouse_event(8,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40; [InPin]::mouse_event(16,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 350 }
function Wheel([int]$delta){ [InPin]::mouse_event(0x0800,0,0,$delta,[UIntPtr]::Zero); Start-Sleep -Milliseconds 250 }
function DoubleClick([int]$x,[int]$y){ MoveTo $x $y; Start-Sleep -Milliseconds 50; [InPin]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 25; [InPin]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35; [InPin]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 25; [InPin]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 14;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/14)) ([int]($y1+($y2-$y1)*$i/14)); Start-Sleep -Milliseconds 25 }; MouseUp; Start-Sleep -Milliseconds 180 }
function KeyDown([byte]$vk){ $s=[byte]([InPin]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InPin]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35 }
function KeyUp([byte]$vk){ $s=[byte]([InPin]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InPin]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
function Paste([string]$text){ [System.Windows.Forms.Clipboard]::SetText($text); KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 250 }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetAllWindows {
  $p=GetProc; $r=[System.Windows.Automation.AutomationElement]::RootElement
  return $r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
}
function GetWindowsByName([string]$name){
  $res=@(); foreach($w in (GetAllWindows)){ if($w.Current.Name -eq $name){ $res += $w } }; return $res
}
function GetWinByName([string]$name){ $ws=@(GetWindowsByName $name); if($ws.Count -gt 0){ return $ws[0] }; return $null }
function FindByName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function ClickElement($e){ if(-not $e){ throw 'element not found' }; $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
function RectStr($r){ return "$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)" }
function FindPinWindow {
  $ws=@(GetWindowsByName 'CaptureSMX 置顶'); if($ws.Count -gt 0){ return $ws[0] }; return $null
}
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
$rb=[System.Windows.Automation.ControlType]::RadioButton
# toolbar size/order and polished screenshot
$radios=$win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$rb)))
foreach($r in $radios){ $b=$r.Current.BoundingRectangle; if($r.Current.Name -in @('选择','矩形','椭圆','直线','箭头','画笔','文字','序号','高亮','马赛克','红色','细')){ "ui name=[$($r.Current.Name)] id=[$($r.Current.AutomationId)] rect=$([int]$b.X),$([int]$b.Y),$([int]$b.Width)x$([int]$b.Height)" } }
Shot 0 780 2000 230 (Join-Path $ev 'home-toolbar-polished.png')
# draw rect + text
ClickElement (FindByName $win '矩形' $rb); Drag 520 400 760 560
ClickElement (FindByName $win '文字' $rb); Click 850 450; Start-Sleep -Milliseconds 500; Paste '置顶测试'; Press 13; Start-Sleep -Milliseconds 350
# pin via button
$pinBtn=FindById $win 'PinButton'
if(-not $pinBtn){ throw 'PinButton not found' }
ClickElement $pinBtn
Start-Sleep -Milliseconds 1200
"overlay_after_pin=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
$pin=FindPinWindow; if(-not $pin){ throw 'pin window not found' }
$pr=$pin.Current.BoundingRectangle
"pin_initial_rect=$(RectStr $pr)"
"pin_expected_content=400,300,800x500 shadow=28px expected_window=372,272,856x556"
Shot 300 220 1000 700 (Join-Path $ev 'home-pin-initial.png')
# hover toolbar
MoveTo 600 450; Start-Sleep -Milliseconds 300
foreach($id in 'PinCopyButton','PinSaveButton','PinLockButton','PinCloseButton'){ $b=FindById $pin $id; if($b){ $br=$b.Current.BoundingRectangle; "pin_btn $id rect=$([int]$br.X),$([int]$br.Y),$([int]$br.Width)x$([int]$br.Height)" } else { "pin_btn $id missing" } }
Shot 300 220 1000 700 (Join-Path $ev 'home-pin-hover.png')
# copy
$cb=FindById $pin 'PinCopyButton'; ClickElement $cb; Start-Sleep -Milliseconds 300
try { $img=[System.Windows.Forms.Clipboard]::GetImage(); "pin_clip_img=$($img.Width)x$($img.Height)" } catch { "pin_clip_err=$($_.Exception.Message)" }
$st=FindById $pin 'PinStatusText'; if($st){ "pin_status_after_copy=$($st.Current.Name)" }
Shot 300 220 1000 700 (Join-Path $ev 'home-pin-copied.png')
# save as PNG via Ctrl+S -> default dialog filename -> Enter
$saveStart=Get-Date
KeyDown 17; Press 83; KeyUp 17; Start-Sleep -Milliseconds 1100
Press 13; Start-Sleep -Milliseconds 900
$pinDir=Join-Path $env:USERPROFILE 'Pictures\CaptureSMX\Screenshots'
$saved=Get-ChildItem -LiteralPath $pinDir -Filter 'CaptureSMX_Pin_*.png' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $saveStart.AddSeconds(-2) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if($saved){ $im=[System.Drawing.Image]::FromFile($saved.FullName); "pin_saved_file=$($saved.Name) bytes=$($saved.Length) dims=$($im.Width)x$($im.Height)"; $im.Dispose() } else { "pin_saved_file=NOT_FOUND" }
$stSave=FindById $pin 'PinStatusText'; if($stSave){ "pin_status_after_save=$($stSave.Current.Name)" }
MoveTo 600 450; Start-Sleep -Milliseconds 200
# lock: drag must not move
$lb=FindById $pin 'PinLockButton'; ClickElement $lb; Start-Sleep -Milliseconds 250
$rLock= $pin.Current.BoundingRectangle; $lx=[int]$rLock.X; $ly=[int]$rLock.Y
MoveTo 620 470; Start-Sleep -Milliseconds 200
Drag 620 470 720 520
$rLock2=$pin.Current.BoundingRectangle
"locked_drag_dx=$([int]$rLock2.X-$lx) dy=$([int]$rLock2.Y-$ly)"
# unlock
MoveTo 620 470; Start-Sleep -Milliseconds 250
$lb2=FindById $pin 'PinLockButton'; if($lb2){ ClickElement $lb2 }; Start-Sleep -Milliseconds 250
# move
MoveTo 620 470; Start-Sleep -Milliseconds 100
$rBeforeMove=$pin.Current.BoundingRectangle
Drag 620 470 720 520
$rAfterMove=$pin.Current.BoundingRectangle
"pin_move_dx=$([int]$rAfterMove.X-$rBeforeMove.X) dy=$([int]$rAfterMove.Y-$rBeforeMove.Y)"
Shot 400 270 1100 720 (Join-Path $ev 'home-pin-moved.png')
# wheel zoom around cursor
$r0=$pin.Current.BoundingRectangle; $cx=[int]($r0.X+$r0.Width/2); $cy=[int]($r0.Y+$r0.Height/2)
$contentW0=$r0.Width-56; $contentH0=$r0.Height-56
$px0=$cx - ($r0.X+28); $py0=$cy - ($r0.Y+28)
$u=$px0/$contentW0; $v=$py0/$contentH0
MoveTo $cx $cy; Start-Sleep -Milliseconds 150; Wheel 120
$r1=$pin.Current.BoundingRectangle
"pin_zoom_rect_before=$(RectStr $r0) after=$(RectStr $r1)"
"pin_zoom_content_before=${contentW0}x${contentH0} after=$([int]($r1.Width-56))x$([int]($r1.Height-56))"
$contentOriginX=$r1.X+28; $contentOriginY=$r1.Y+28
$anchorErrX=([int]($contentOriginX + $u*($r1.Width-56)) - $cx); $anchorErrY=([int]($contentOriginY + $v*($r1.Height-56)) - $cy)
"pin_zoom_anchor_err=$anchorErrX,$anchorErrY"
Shot 400 270 1100 760 (Join-Path $ev 'home-pin-zoomed.png')
# ctrl+wheel opacity
KeyDown 17; Wheel -120; KeyUp 17; Start-Sleep -Milliseconds 250
$st2=FindById $pin 'PinStatusText'; if($st2){ "pin_status_after_opacity=$($st2.Current.Name)" }
# corner resize
$rr=$pin.Current.BoundingRectangle
$sx=[int]($rr.Right-28-8); $sy=[int]($rr.Bottom-28-8)
Drag $sx $sy ($sx-100) ($sy-60)
$r2=$pin.Current.BoundingRectangle
$cw2=$r2.Width-56; $ch2=$r2.Height-56
"pin_resize_rect=$(RectStr $r2) content=${cw2}x${ch2} aspect=$([math]::Round($cw2/$ch2,3))"
$st3=FindById $pin 'PinStatusText'; if($st3){ "pin_status_after_resize=$($st3.Current.Name)" }
Shot 400 270 1100 760 (Join-Path $ev 'home-pin-resized.png')
# context menu + submenu via keyboard (UIA root enumeration on popup menus is slow)
$rc=$pin.Current.BoundingRectangle; $mx=[int]($rc.X+$rc.Width/2); $my=[int]($rc.Y+$rc.Height/2)
RClick $mx $my; Start-Sleep -Milliseconds 300
Shot 400 270 1250 820 (Join-Path $ev 'home-pin-menu.png')
Press 40; Press 40; Press 40; Press 40; Start-Sleep -Milliseconds 200
Shot 400 270 1250 820 (Join-Path $ev 'home-pin-menu-highlight.png')
Press 39; Start-Sleep -Milliseconds 450
Shot 400 270 1250 920 (Join-Path $ev 'home-pin-menu-sub.png')
Press 40; Press 40; Press 13; Start-Sleep -Milliseconds 450
$stMenu=FindById $pin 'PinStatusText'; if($stMenu){ "pin_status_after_menu_opacity=$($stMenu.Current.Name)" }
Start-Sleep -Milliseconds 250
"pin_exists_after_menu=$((FindPinWindow) -ne $null)"
if(-not (FindPinWindow)){ throw 'pin closed unexpectedly after context menu' }
# second pin while first exists, using Ctrl+Enter shortcut
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2300
$win2=GetWinByName 'CaptureSMX 截图'; if(-not $win2){ throw 'second overlay not found' }
Drag 1400 300 1750 520
Start-Sleep -Milliseconds 500
$win2=GetWinByName 'CaptureSMX 截图'; if(-not $win2){ throw 'second overlay lost' }
KeyDown 17; Press 13; KeyUp 17; Start-Sleep -Milliseconds 1300
$pins=@(GetWindowsByName 'CaptureSMX 置顶'); "pin_count_after_second=$($pins.Count)"
Shot 300 220 1700 760 (Join-Path $ev 'home-pin-two.png')
# close focused (newest) pin via Esc, then verify first remains
Press 27; Start-Sleep -Milliseconds 500
$pins2=@(GetWindowsByName 'CaptureSMX 置顶'); "pin_count_after_esc_newest=$($pins2.Count)"
$pin1=FindPinWindow; if($pin1){ $r3=$pin1.Current.BoundingRectangle; "remaining_pin_rect=$(RectStr $r3)" }
if($pin1){ $m1x=[int]($r3.X+$r3.Width/2); $m1y=[int]($r3.Y+$r3.Height/2); DoubleClick $m1x $m1y; Start-Sleep -Milliseconds 450 }
"pin_count_after_doubleclick=$(@(GetWindowsByName 'CaptureSMX 置顶').Count)"
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Get-Content $log -Tail 16
