$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class DpiH { [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v); }
"@
[DpiH]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
$logFile='E:\Temp\capture-smx-drop.txt'
if(Test-Path -LiteralPath $logFile){ Remove-Item -LiteralPath $logFile -Force }
$form=New-Object System.Windows.Forms.Form
$form.Text='CaptureSMX DropTarget'
$form.StartPosition='Manual'
$form.Location=[System.Drawing.Point]::new(1800,950)
$form.Size=[System.Drawing.Size]::new(520,300)
$form.TopMost=$true
$form.BackColor=[System.Drawing.Color]::FromArgb(20,28,40)
$lbl=New-Object System.Windows.Forms.Label
$lbl.Text='Drop here'
$lbl.ForeColor=[System.Drawing.Color]::White
$lbl.Dock='Fill'
$lbl.TextAlign='MiddleCenter'
$lbl.Font=New-Object System.Drawing.Font('Segoe UI',16)
$form.Controls.Add($lbl)
$form.AllowDrop=$true
$form.Add_DragEnter({
  param($s,$e)
  if($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::FileDrop)){ $e.Effect=[System.Windows.Forms.DragDropEffects]::Copy }
  else { $e.Effect=[System.Windows.Forms.DragDropEffects]::None }
})
$form.Add_DragDrop({
  param($s,$e)
  $lines=@()
  $files=$e.Data.GetData([System.Windows.Forms.DataFormats]::FileDrop)
  foreach($f in $files){ $lines += [string]$f }
  if($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::Bitmap)){ $lines += 'BITMAP=YES' } else { $lines += 'BITMAP=NO' }
  if($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::UnicodeText)){ $lines += ('TEXT=' + [string]$e.Data.GetData([System.Windows.Forms.DataFormats]::UnicodeText)) }
  [System.IO.File]::WriteAllLines($logFile,$lines)
  $lbl.Text='DROPPED: ' + ($lines -join ' | ')
})
$timer=New-Object System.Windows.Forms.Timer
$timer.Interval=30000
$timer.Add_Tick({ $form.Close() })
$timer.Start()
[System.Windows.Forms.Application]::Run($form)
