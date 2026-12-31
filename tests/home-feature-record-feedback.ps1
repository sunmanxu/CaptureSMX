$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InR2 {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InR2]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InR2]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InR2]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InR2]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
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
function FindById($win,[string]$id){
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id)))
}
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$ev='E:\Projects\capture-smx\docs\evidence'
$start=Get-Date
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2600
Drag 400 300 1200 750
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
$rec = FindByName $win '● 录屏' ([System.Windows.Automation.ControlType]::Button)
if(-not $rec){ throw 'record button not found' }
ClickElement $rec
# countdown should be visible in overlay
Start-Sleep -Milliseconds 650
"overlay_during_countdown=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
Shot 340 260 1200 720 (Join-Path $ev 'home-countdown-overlay.png')
'--- log after record click ---'; Get-Content $log -Tail 5
# wait for recording bar
$bar=$null; $frame=$null
for($i=0;$i -lt 40;$i++){
  Start-Sleep -Milliseconds 200
  $bar=GetWinByName 'CaptureSMX 录制中'
  if($bar){ break }
}
"bar_found=$($bar -ne $null) overlay_after_start=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
$frame=GetWinByName 'CaptureSMX 录制范围'
"frame_found=$($frame -ne $null)"
if($bar){
  $r=$bar.Current.BoundingRectangle; "bar_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
  $regionTxt=FindById $bar 'RecordingRegionText'
  if($regionTxt){ "bar_region_text=$($regionTxt.Current.Name)" }
}
if($frame){
  $fr=$frame.Current.BoundingRectangle; "frame_rect=$([int]$fr.X),$([int]$fr.Y),$([int]$fr.Width)x$([int]$fr.Height)"
}
# capture screen during recording (bar/frame may be excluded from GDI, check anyway)
Shot 1400 30 1100 200 (Join-Path $ev 'home-recording-bar-screen.png')
Shot 360 260 900 560 (Join-Path $ev 'home-recording-frame-screen.png')
# play tone and record about 5 seconds
$sp=[System.Media.SoundPlayer]::new('E:\Projects\capture-smx\tests\tone.wav')
$sp.PlayLooping()
Start-Sleep -Milliseconds 5200
if($bar){
  $stop=FindById $bar 'RecordingStopButton'
  if($stop){ $sr=$stop.Current.BoundingRectangle; "stop_button_rect=$([int]$sr.X),$([int]$sr.Y),$([int]$sr.Width)x$([int]$sr.Height)"; ClickElement $stop }
  else { 'stop_button_not_found' }
}
$sp.Stop()
# wait for preview window & saved file
$pv=$null; $latest=$null
for($i=0;$i -lt 50;$i++){
  Start-Sleep -Milliseconds 250
  $pv=GetWinByName 'CaptureSMX 预览'
  $latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if($pv -and $latest){ break }
}
'--- log after stop ---'; Get-Content $log -Tail 20
"preview_found=$($pv -ne $null) bar_after_stop=$((GetWinByName 'CaptureSMX 录制中') -ne $null) frame_after_stop=$((GetWinByName 'CaptureSMX 录制范围') -ne $null)"
if($latest){
  "recordfile=$($latest.FullName) size=$($latest.Length)"
  Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-feature-recording.mp4') -Force
  $ffprobe='E:\Program Files\音乐格式转换\ffmpeg\bin\ffprobe.exe'
  $ffmpeg='E:\Program Files\音乐格式转换\ffmpeg\bin\ffmpeg.exe'
  & $ffprobe -v error -show_entries format=duration,size -show_entries stream=codec_name,width,height,r_frame_rate,nb_frames,sample_rate,channels -of json $latest.FullName 2>&1
  & $ffmpeg -hide_banner -loglevel error -y -ss 2 -i $latest.FullName -frames:v 1 (Join-Path $ev 'home-feature-recording-frame.png') 2>&1
  "frame_size=$((Get-Item (Join-Path $ev 'home-feature-recording-frame.png')).Length)"
  & $ffmpeg -hide_banner -nostats -i $latest.FullName -vn -af volumedetect -f null NUL 2>&1 | Select-String 'mean_volume|max_volume'
}
if($pv){
  $r=$pv.Current.BoundingRectangle
  "preview_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
  $px=[math]::Max(0,[int]$r.Left-40); $py=[math]::Max(0,[int]$r.Top-40); $pw=[int]$r.Width+80; $ph=[int]$r.Height+80
  if($py+$ph -gt 2400){ $ph=2400-$py }
  Shot $px $py $pw $ph (Join-Path $ev 'home-preview-video.png')
  $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep -Milliseconds 400
}
"preview_after_close=$((GetWinByName 'CaptureSMX 预览') -ne $null)"
