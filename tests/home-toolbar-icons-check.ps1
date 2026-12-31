$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class InN2 {
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
}
"@
[InN2]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
function MoveTo([int]$x,[int]$y){ [InN2]::SetCursorPos($x,$y) | Out-Null; Start-Sleep -Milliseconds 80 }
function MouseDown(){ [InN2]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 90 }
function MouseUp(){ [InN2]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 70 }
function Drag([int]$x1,[int]$y1,[int]$x2,[int]$y2){ MoveTo $x1 $y1; MouseDown; for($i=1;$i -le 12;$i++){ MoveTo ([int]($x1+($x2-$x1)*$i/12)) ([int]($y1+($y2-$y1)*$i/12)); Start-Sleep -Milliseconds 30 }; MouseUp; Start-Sleep -Milliseconds 150 }
function Shot([int]$x,[int]$y,[int]$w,[int]$h,[string]$path){ $b=[System.Drawing.Bitmap]::new($w,$h); $g=[System.Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($x,$y,0,0,[System.Drawing.Size]::new($w,$h)); $g.Dispose(); $b.Save($path,[System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose() }
$exe='E:\Program Files\CaptureSMX\CaptureSMX.exe'
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Start-Process -FilePath $exe
Start-Sleep -Milliseconds 900
Start-Process -FilePath $exe -ArgumentList '--screenshot'
Start-Sleep -Milliseconds 2500
Drag 400 300 1200 800
Start-Sleep -Milliseconds 500
$p=Get-Process CaptureSMX | Select-Object -First 1
$root=[System.Windows.Automation.AutomationElement]::RootElement
$ws=$root.FindAll([System.Windows.Automation.TreeScope]::Children,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty,$p.Id)))
$win=$null; foreach($w in $ws){ if($w.Current.Name -eq 'CaptureSMX 截图'){ $win=$w } }
if(-not $win){ throw 'overlay not found' }
"win=$($win.Current.BoundingRectangle)"
$radios=$win.FindAll([System.Windows.Automation.TreeScope]::Descendants,(New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::RadioButton)))
foreach($r in $radios){ $b=$r.Current.BoundingRectangle; "radio name=[$($r.Current.Name)] id=[$($r.Current.AutomationId)] rect=$([int]$b.X),$([int]$b.Y),$([int]$b.Width)x$([int]$b.Height) help=[$($r.Current.HelpText)]" }
Shot 350 780 1250 150 'E:\Projects\capture-smx\docs\evidence\home-icons-toolbar.png'
Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force
