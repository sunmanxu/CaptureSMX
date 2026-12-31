$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InB {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InB]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InB]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InB]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InB]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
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
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 200 }
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$ev='E:\Projects\capture-smx\docs\evidence'
$start=Get-Date
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2600
Drag 400 300 1200 750
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
$rec=FindByName $win '● 录屏' ([System.Windows.Automation.ControlType]::Button)
if(-not $rec){ throw 'record button not found' }
ClickElement $rec
"overlay_during_countdown=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
$bubble=$null
for($i=0;$i -lt 60;$i++){
  Start-Sleep -Milliseconds 200
  $bubble=GetWinByName 'CaptureSMX 录制气泡'
  if($bubble){ break }
}
$oldbar=GetWinByName 'CaptureSMX 录制中'
"bubble_found=$($bubble -ne $null) old_top_bar_found=$($oldbar -ne $null) overlay_after_start=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
$frame=GetWinByName 'CaptureSMX 录制范围'
"frame_found=$($frame -ne $null)"
$sp=$null
if($args -contains 'tone'){ $sp=[System.Media.SoundPlayer]::new('E:\Projects\capture-smx\tests\tone.wav'); $sp.PlayLooping() }
if($frame){ $fr=$frame.Current.BoundingRectangle; "frame_rect=$([int]$fr.X),$([int]$fr.Y),$([int]$fr.Width)x$([int]$fr.Height)" }
if($bubble){
  $r=$bubble.Current.BoundingRectangle
  "bubble_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
  $px=[math]::Max(0,[int]$r.Left-24); $py=[math]::Max(0,[int]$r.Top-24); $pw=[int]$r.Width+48; $ph=[int]$r.Height+48
  if($py+$ph -gt 2400){ $ph=2400-$py }
  Shot $px $py $pw $ph (Join-Path $ev 'home-bubble-recording.png')
  $status=FindById $bubble 'BubbleStatusText'
  $elapsed=FindById $bubble 'BubbleElapsedText'
  "status_initial=$($status.Current.Name) elapsed_initial=$($elapsed.Current.Name)"
  Start-Sleep -Milliseconds 1100
  "elapsed_before_pause=$($elapsed.Current.Name)"
  $pause=FindById $bubble 'RecordingPauseButton'
  if(-not $pause){ throw 'pause button not found' }
  ClickElement $pause
  Start-Sleep -Milliseconds 450
  "status_after_pause=$($status.Current.Name) elapsed_paused_1=$($elapsed.Current.Name)"
  Shot $px $py $pw $ph (Join-Path $ev 'home-bubble-paused.png')
  Start-Sleep -Milliseconds 1600
  "elapsed_paused_2=$($elapsed.Current.Name)"
  ClickElement $pause
  Start-Sleep -Milliseconds 700
  "status_after_resume=$($status.Current.Name) elapsed_resumed=$($elapsed.Current.Name)"
  Start-Sleep -Milliseconds 1400
  "elapsed_before_stop=$($elapsed.Current.Name)"
  $stop=FindById $bubble 'RecordingStopButton'
  if(-not $stop){ throw 'stop button not found' }
  ClickElement $stop
}
if($sp){ $sp.Stop() }
$pv=$null; $latest=$null
for($i=0;$i -lt 60;$i++){
  Start-Sleep -Milliseconds 250
  $pv=GetWinByName 'CaptureSMX 预览'
  $latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if($pv -and $latest){ break }
}
"preview_found=$($pv -ne $null) bubble_after_stop=$((GetWinByName 'CaptureSMX 录制气泡') -ne $null) frame_after_stop=$((GetWinByName 'CaptureSMX 录制范围') -ne $null)"
if($latest){
  "recordfile=$($latest.FullName) size=$($latest.Length)"
  Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-feature-bubble-pause.mp4') -Force
  $ffprobe='E:\Program Files\音乐格式转换\ffmpeg\bin\ffprobe.exe'
  $ffmpeg='E:\Program Files\音乐格式转换\ffmpeg\bin\ffmpeg.exe'
  $tag = if($args -contains 'tone'){ 'home-feature-bubble-pause-tone' } else { 'home-feature-bubble-pause' }
  Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev ($tag + '.mp4')) -Force
  & $ffprobe -v error -show_entries format=duration,size -show_entries stream=codec_name,width,height,r_frame_rate,nb_frames,sample_rate,channels -of json $latest.FullName 2>&1
  & $ffmpeg -hide_banner -loglevel error -y -ss 1.5 -i $latest.FullName -frames:v 1 (Join-Path $ev ($tag + '-frame.png')) 2>&1
  & $ffmpeg -hide_banner -nostats -i $latest.FullName -vn -af volumedetect -f null NUL 2>&1 | Select-String 'mean_volume|max_volume'
  & $ffmpeg -hide_banner -nostats -ss 0.5 -t 1.0 -i $latest.FullName -vn -af volumedetect -f null NUL 2>&1 | Select-String 'mean_volume|max_volume'
  & $ffmpeg -hide_banner -nostats -ss 3.0 -t 1.0 -i $latest.FullName -vn -af volumedetect -f null NUL 2>&1 | Select-String 'mean_volume|max_volume'
}
if($pv){
  Start-Sleep -Milliseconds 900
  $r=$pv.Current.BoundingRectangle
  "preview_rect=$([int]$r.X),$([int]$r.Y),$([int]$r.Width)x$([int]$r.Height)"
  $px=[math]::Max(0,[int]$r.Left-44); $py=[math]::Max(0,[int]$r.Top-44); $pw=[int]$r.Width+88; $ph=[int]$r.Height+88
  if($py+$ph -gt 2400){ $ph=2400-$py }
  Shot $px $py $pw $ph (Join-Path $ev 'home-preview-video-thumb.png')
  $hint=FindById $pv 'PreviewHintText'
  if($hint){ "preview_hint=$($hint.Current.Name)" }
  $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep -Milliseconds 300
}
'--- log tail ---'; Get-Content $log -Tail 28
