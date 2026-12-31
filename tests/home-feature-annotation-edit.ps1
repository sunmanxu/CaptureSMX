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
function MoveTo([int]$x,[int]$y){ [InN]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 70 }
function MouseDown(){ [InN]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InN]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp; Start-Sleep -Milliseconds 140 }
function DoubleClick([int]$x,[int]$y){ MoveTo $x $y; Start-Sleep -Milliseconds 50; [InN]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 25; [InN]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35; [InN]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 25; [InN]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 450 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 14;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/14)) ([int]($y1+($y2-$y1)*$i/14)); Start-Sleep -Milliseconds 25 }; MouseUp; Start-Sleep -Milliseconds 160 }
function KeyDown([byte]$vk){ $s=[byte]([InN]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InN]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35 }
function KeyUp([byte]$vk){ $s=[byte]([InN]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InN]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 35 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
function Paste([string]$text){ [System.Windows.Forms.Clipboard]::SetText($text); KeyDown 17; Press 86; KeyUp 17; Start-Sleep -Milliseconds 250 }
function SelectAllPaste([string]$text){ KeyDown 17; Press 65; KeyUp 17; Start-Sleep -Milliseconds 80; Paste $text }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
function PixelHex([string]$path,[int]$gx,[int]$gy,[int]$ox,[int]$oy){ $b=[System.Drawing.Bitmap]::new($path); $c=$b.GetPixel($gx-$ox,$gy-$oy); $b.Dispose(); return ('#{0:X2}{1:X2}{2:X2}' -f $c.R,$c.G,$c.B) }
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
function FindByHelp($win,[string]$help){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::HelpTextProperty,$help)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::RadioButton)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function ClickElement($e){ if(-not $e){ throw 'element not found' }; $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 160 }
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
$rb=[System.Windows.Automation.ControlType]::RadioButton
function Tool([string]$name){ ClickElement (FindByName $win $name $rb) }
# ---- draw all annotation kinds
Tool '矩形'; Drag 480 380 680 500
Tool '椭圆'; Drag 920 380 1080 470
Tool '直线'; Drag 480 560 660 580
Tool '箭头'; Drag 900 540 1080 590
Tool '画笔'; Drag 480 610 600 650
Tool '高亮'; Drag 900 615 1050 625
Tool '文字'; Click 750 425; Start-Sleep -Milliseconds 500; Paste '原文字'; Press 13; Start-Sleep -Milliseconds 350
Tool '序号'; Click 560 720; Start-Sleep -Milliseconds 350; Click 800 710; Start-Sleep -Milliseconds 700
$ne=FindById $win 'NumberLabelEditor'; if(-not $ne){ throw 'number label editor not found' }
Paste '说明A'; Press 13; Start-Sleep -Milliseconds 350
Tool '马赛克'; Drag 960 670 1120 760
Start-Sleep -Milliseconds 300
Shot 380 280 850 550 (Join-Path $ev 'home-edit-annotations-before.png')
# ---- 1) select rect, move, resize, restyle with color/size
Tool '选择'
Click 580 440
Drag 580 440 600 455
Shot 380 280 850 550 (Join-Path $ev 'home-edit-rect-moved.png')
Drag 700 515 740 545
Shot 380 280 850 550 (Join-Path $ev 'home-edit-rect-resized.png')
$pxBefore=PixelHex (Join-Path $ev 'home-edit-rect-resized.png') 560 395 380 280
ClickElement (FindByHelp $win '蓝色')
ClickElement (FindByName $win '粗' $rb)
Shot 380 280 850 550 (Join-Path $ev 'home-edit-rect-styled.png')
$pxAfter=PixelHex (Join-Path $ev 'home-edit-rect-styled.png') 560 395 380 280
"rect_pixel_before=$pxBefore after=$pxAfter"
# ---- 2) double-click text -> edit existing text; then reopen and Esc should preserve committed text
DoubleClick 820 455
$te=FindById $win 'TextEditor'
"text_editor_open=$($te -ne $null) rect=$(if($te){RectStr $te.Current.BoundingRectangle}else{'none'})"
if(-not $te){ throw 'TextEditor did not open on double-click' }
SelectAllPaste '新文字'; Press 13; Start-Sleep -Milliseconds 350
Shot 380 280 850 550 (Join-Path $ev 'home-edit-text-edited.png')
DoubleClick 820 455
$te2=FindById $win 'TextEditor'
if(-not $te2){ throw 'TextEditor did not reopen' }
SelectAllPaste '放弃放弃'; Press 27; Start-Sleep -Milliseconds 350
"overlay_after_text_cancel=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
Shot 380 280 850 550 (Join-Path $ev 'home-edit-text-cancelled.png')
# text move by dragging its body
Drag 820 455 780 490
Start-Sleep -Milliseconds 200
Shot 380 280 850 550 (Join-Path $ev 'home-edit-text-moved.png')
# ---- 3) double-click number -> edit label; then drag label to fine-tune position
DoubleClick 560 720
Start-Sleep -Milliseconds 400
$ne2=FindById $win 'NumberLabelEditor'
if(-not $ne2){ throw 'NumberLabelEditor did not open on double-click' }
$val=$ne2.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
"number_editor_open=$($ne2 -ne $null) value=$val rect=$(RectStr $ne2.Current.BoundingRectangle)"
SelectAllPaste '改后备注'; Press 13; Start-Sleep -Milliseconds 350
Shot 380 280 850 550 (Join-Path $ev 'home-edit-number-edited.png')
Drag 882 710 840 760
Start-Sleep -Milliseconds 250
Shot 380 280 850 550 (Join-Path $ev 'home-edit-number-moved.png')
# ---- 3b) arrow endpoint drag
Click 990 565
Drag 1080 590 1080 630
Shot 380 280 850 550 (Join-Path $ev 'home-edit-arrow-endpoint.png')
# ---- 4) line endpoint drag
Click 570 570
Drag 660 580 720 620
Shot 380 280 850 550 (Join-Path $ev 'home-edit-line-endpoint.png')
# ---- 5) pen bbox resize
Click 540 630
Drag 600 650 660 680
Shot 380 280 850 550 (Join-Path $ev 'home-edit-pen-scaled.png')
# ---- 6) select ellipse and delete
Click 1000 425
Press 46; Start-Sleep -Milliseconds 300
Shot 380 280 850 550 (Join-Path $ev 'home-edit-ellipse-deleted.png')
# ---- 7) confirm screenshot
Press 13; Start-Sleep -Milliseconds 1100
$latest=Get-ChildItem "$env:USERPROFILE\Pictures\CaptureSMX\Screenshots\*.png" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"shotfile=$($latest.FullName) size=$($latest.Length)"
Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-edit-final.png') -Force
$img=[System.Drawing.Image]::FromFile($latest.FullName); "final_dims=$($img.Width)x$($img.Height)"; $img.Dispose()
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Get-Content $log -Tail 6
$pv=$null
for($i=0;$i -lt 25;$i++){ Start-Sleep -Milliseconds 200; $pv=GetWinByName 'CaptureSMX 预览'; if($pv){ break } }
"preview_found=$($pv -ne $null)"
if($pv){ try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }
