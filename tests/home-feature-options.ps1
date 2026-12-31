$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InO {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr e);
 [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InO]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InO]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 90 }
function MouseDown(){ [InO]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InO]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60 }
function Click([int]$x,[int]$y){ MoveTo $x $y; MouseDown; MouseUp }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 10;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/10)) ([int]($y1+($y2-$y1)*$i/10)); Start-Sleep -Milliseconds 40 }; MouseUp; Start-Sleep -Milliseconds 150 }
function Press([byte]$vk){ $s=[byte]([InO]::MapVirtualKey([uint32]$vk,0) -band 0xFF); [InO]::keybd_event($vk,$s,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40; [InO]::keybd_event($vk,$s,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
function GetProc { Get-Process CaptureSMX | Select-Object -First 1 }
function GetWinByName([string]$name){
  $p=GetProc
  $r=[System.Windows.Automation.AutomationElement]::RootElement
  $ws=$r.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
  foreach($w in $ws){ if($w.Current.Name -eq $name){ return $w } }
  return $null
}
function FindById($win,[string]$id){ return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$id))) }
function FindByName($win,[string]$name,$type){
  $cond=New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty,$name)),(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,$type)))
  return $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$cond)
}
function ClickElement($e){ $r=$e.Current.BoundingRectangle; Click ([int]($r.Left+$r.Width/2)) ([int]($r.Top+$r.Height/2)); Start-Sleep -Milliseconds 180 }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
$ev='E:\Projects\capture-smx\docs\evidence'
# 1. Settings window new options
Start-Process -FilePath $exe -ArgumentList '--settings'
Start-Sleep -Milliseconds 1400
$sw=GetWinByName 'CaptureSMX 设置'
if(-not $sw){ throw 'settings window not found' }
$nl=FindById $sw 'NumberLabelToggle'; $pv=FindById $sw 'PreviewToggle'
"settings_number_toggle=$($nl -ne $null) checked=$($nl.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
"settings_preview_toggle=$($pv -ne $null) checked=$($pv.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
$sr=$sw.Current.BoundingRectangle
$sx=[math]::Max(0,[int]$sr.Left); $sy=[math]::Max(0,[int]$sr.Top); $sww=[int]$sr.Width; $shh=[int]$sr.Height
if($sx+$sww -gt 3840){ $sww=3840-$sx }; if($sy+$shh -gt 2400){ $shh=2400-$sy }
Shot $sx $sy $sww $shh (Join-Path $ev 'home-settings-options.png')
$save=FindByName $sw '保存并应用' ([System.Windows.Automation.ControlType]::Button)
$save.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 800
'settings_after_save:'; Get-Content "$env:LOCALAPPDATA\CaptureSMX\settings.json"
# 2. Toolbar toggle off disables inline number editor
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2800
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$win=GetWinByName 'CaptureSMX 截图'
if(-not $win){ throw 'overlay not found' }
$toggle=FindById $win 'NumberLabelToggle'
"toolbar_toggle_found=$($toggle -ne $null) name=$($toggle.Current.Name) state=$($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
ClickElement $toggle
$toggle=FindById $win 'NumberLabelToggle'
"toolbar_toggle_state_after_click=$($toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
ClickElement (FindByName $win '序号' ([System.Windows.Automation.ControlType]::RadioButton))
Click 600 420; Start-Sleep -Milliseconds 700
$ed=FindById $win 'NumberLabelEditor'
"editor_when_toggle_off=$($ed.Current.BoundingRectangle.Width -gt 0)"
Press 27; Start-Sleep -Milliseconds 600
"overlay_after_esc=$((GetWinByName 'CaptureSMX 截图') -ne $null)"
Get-Content (Get-ChildItem "$env:LOCALAPPDATA\CaptureSMX\logs" | Sort-Object LastWriteTime -Descending | Select-Object -First 1).FullName -Tail 5
