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
function MouseDown(){ [InN]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80 }
function MouseUp(){ [InN]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 70 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 35 }; MouseUp }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc; $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }; return $null
}
function FindByName($win,[string]$name,$type){ $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type))); return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond) }
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 200 }
$log=(Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName
$start=Get-Date
$ov=GetWinByName 'CaptureSMX 截图'; if($ov){ [InN]::keybd_event(0x1B,0,0,[UIntPtr]::Zero); [InN]::keybd_event(0x1B,0,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 500 }
Start-Process $exe -ArgumentList '--screenshot' | Out-Null
for($i=0;$i -lt 40;$i++){ Start-Sleep -Milliseconds 150; $ov=GetWinByName 'CaptureSMX 截图'; if($ov){ break } }
Drag 400 300 1200 750; Start-Sleep -Milliseconds 450
$win=GetWinByName 'CaptureSMX 截图'
$rec=FindByName $win '● 录屏' ([System.Windows.Automation.ControlType]::Button)
ClickElement $rec
$bubble=$null
for($i=0;$i -lt 60;$i++){ Start-Sleep -Milliseconds 200; $bubble=GetWinByName 'CaptureSMX 录制气泡'; if($bubble){ break } }
if(-not $bubble){ throw 'bubble missing' }
$sp=$null
if($args -contains 'tone'){ $sp=[System.Media.SoundPlayer]::new('E:\Projects\capture-smx\tests\tone.wav'); $sp.PlayLooping() }
Start-Sleep -Milliseconds 5200
if($sp){ $sp.Stop() }
$stop=FindById $bubble 'RecordingStopButton'
$sr=$stop.Current.BoundingRectangle
Click ([int]($sr.Left+$sr.Width/2)) ([int]($sr.Top+$sr.Height/2))
$pv=$null; $latest=$null
for($i=0;$i -lt 60;$i++){
  Start-Sleep -Milliseconds 250
  $pv=GetWinByName 'CaptureSMX 预览'
  $latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" | Where-Object { $_.LastWriteTime -ge $start } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if($pv -and $latest){ break }
}
if($latest){
  "file=$($latest.FullName) size=$($latest.Length)"
  $ffprobe='E:\Program Files\音乐格式转换\ffmpeg\bin\ffprobe.exe'
  & $ffprobe -v error -show_entries format=duration -show_entries stream=codec_name,width,height,nb_frames -of json $latest.FullName 2>&1
}
if($pv){ try { $pv.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }
Get-Content $log -Tail 12
