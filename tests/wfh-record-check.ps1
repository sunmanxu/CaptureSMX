$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class In {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[In]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [In]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 60 }
function MouseDown(){ [In]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 50 }
function MouseUp(){ [In]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 50 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 30 }; MouseUp; Start-Sleep -Milliseconds 150 }
function KeyDown([byte]$vk){ $s=[byte]([In]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [In]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function KeyUp([byte]$vk){ $s=[byte]([In]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [In]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Press([byte]$vk){ KeyDown $vk; KeyUp $vk }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
Start-Process -FilePath $exe -ArgumentList '--record'
Start-Sleep -Milliseconds 1600
Drag 400 300 1200 750
Start-Sleep -Milliseconds 450
'--- log after selection ---'; Get-Content $log -Tail 2
Press 13
Start-Sleep -Milliseconds 4500
$sp=[System.Media.SoundPlayer]::new('E:\Projects\capture-smx\tests\tone.wav')
$sp.PlayLooping()
Start-Sleep -Milliseconds 5200
Start-Process -FilePath $exe -ArgumentList '--stop'
Start-Sleep -Milliseconds 3200
$sp.Stop()
'--- log ---'; Get-Content $log -Tail 30
$latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
"recordfile=$($latest.FullName) size=$($latest.Length) mtime=$($latest.LastWriteTime.ToString('HH:mm:ss'))"
$bytes=[IO.File]::ReadAllBytes($latest.FullName)
$ascii=[Text.Encoding]::ASCII.GetString($bytes)
foreach($tag in @('ftyp','moov','mdat','avc1','mp4a')){ "$tag=$($ascii.Contains($tag))" }
$sh=New-Object -ComObject Shell.Application
$folder=$sh.Namespace($latest.DirectoryName)
$item=$folder.ParseName($latest.Name)
for($i=0;$i -lt 330;$i++){
  $n=$folder.GetDetailsOf($null,$i)
  $v=$folder.GetDetailsOf($item,$i)
  if($v -and $n -match 'Length|Duration|Frame width|Frame height|Data rate|Total bitrate|Video compression|Audio|尺寸|时长|帧|比特率|数据速率|压缩'){ "$n = $v" }
}
Add-Type -AssemblyName System.Windows.Forms
try { $files=[System.Windows.Forms.Clipboard]::GetFileDropList(); "clipfiles=$($files.Count) first=$($files[0])" } catch { "clipfiles error: $($_.Exception.Message)" }
