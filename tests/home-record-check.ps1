$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InR {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InR]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InR]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InR]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InR]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([InR]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InR]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([InR]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InR]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$start=Get-Date
Start-Process -FilePath $exe -ArgumentList '--record'
Start-Sleep -Milliseconds 1700
Drag 400 300 1200 750
Start-Sleep -Milliseconds 500
'--- log after selection ---'; Get-Content $log -Tail 2
Press 13
Start-Sleep -Milliseconds 4700
$sp=[System.Media.SoundPlayer]::new('E:\Projects\capture-smx\tests\tone.wav')
$sp.PlayLooping()
Start-Sleep -Milliseconds 5300
Start-Process -FilePath $exe -ArgumentList '--stop'
# wait for output
$latest=$null
for($i=0;$i -lt 40;$i++){
  Start-Sleep -Milliseconds 500
  $latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if($latest){
    $tail=(Get-Content $log -Tail 15) -join "`n"
    if($tail -match 'Recording saved UI'){ break }
  }
}
$sp.Stop()
'--- log ---'; Get-Content $log -Tail 34
if(-not $latest){ throw 'no new recording file found' }
"recordfile=$($latest.FullName) size=$($latest.Length) mtime=$($latest.LastWriteTime.ToString('HH:mm:ss'))"
$ev='E:\Projects\capture-smx\docs\evidence'
Copy-Item -LiteralPath $latest.FullName -Destination (Join-Path $ev 'home-4k200-recording-800x450.mp4') -Force
$ffprobe='E:\Program Files\音乐格式转换\ffmpeg\bin\ffprobe.exe'
$ffmpeg='E:\Program Files\音乐格式转换\ffmpeg\bin\ffmpeg.exe'
"--- ffprobe ---"
& $ffprobe -v error -show_entries format=duration,size,bit_rate -show_entries stream=index,codec_name,codec_type,width,height,r_frame_rate,nb_frames,sample_rate,channels -of json $latest.FullName 2>&1
"--- volumedetect ---"
& $ffmpeg -hide_banner -nostats -i $latest.FullName -vn -af volumedetect -f null NUL 2>&1 | Select-String 'mean_volume|max_volume'
"--- frame ---"
& $ffmpeg -hide_banner -loglevel error -y -ss 2 -i $latest.FullName -frames:v 1 (Join-Path $ev 'home-4k200-recording-frame.png') 2>&1
"frame_size=$((Get-Item (Join-Path $ev 'home-4k200-recording-frame.png')).Length)"
"clip_text=$([System.Windows.Forms.Clipboard]::GetText())"
try { $img=[System.Windows.Forms.Clipboard]::GetImage(); if($img){ "clip_img=$($img.Width)x$($img.Height)" } else { 'clip_img=NONE' } } catch { "clip_img_error=$($_.Exception.Message)" }
Get-Process CaptureSMX | ForEach-Object { "pid=$($_.Id) responding=$($_.Responding)" }
