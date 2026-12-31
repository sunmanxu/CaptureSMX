$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$resultFile='E:\Temp\capture-smx-drop-result.txt'
if(Test-Path -LiteralPath $resultFile){ Remove-Item -LiteralPath $resultFile -Force }
$root='E:\Temp\capture-smx-drop-dest'
$copyDir=Join-Path $root 'copy'
$moveDir=Join-Path $root 'move'
New-Item -ItemType Directory -Force -Path $copyDir,$moveDir | Out-Null
$form=New-Object System.Windows.Forms.Form
$form.Text='CaptureSMX DropTarget'
$form.StartPosition='Manual'
$form.Location=[System.Drawing.Point]::new(1500,620)
$form.Size=[System.Drawing.Size]::new(520,300)
$form.TopMost=$true
$form.BackColor=[System.Drawing.Color]::FromArgb(20,28,40)
$lbl=New-Object System.Windows.Forms.Label
$lbl.Text='Drop here (Shift = Move)'
$lbl.ForeColor=[System.Drawing.Color]::White
$lbl.Dock='Fill'
$lbl.TextAlign='MiddleCenter'
$lbl.Font=New-Object System.Drawing.Font('Segoe UI',14)
$form.Controls.Add($lbl)
$form.AllowDrop=$true
function Get-Choice($e){
  if($e.KeyState -band 4){ return [System.Windows.Forms.DragDropEffects]::Move }
  if($e.KeyState -band 8){ return [System.Windows.Forms.DragDropEffects]::Copy }
  return [System.Windows.Forms.DragDropEffects]::Copy
}
$form.Add_DragEnter({
  param($s,$e)
  if($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::FileDrop)){ $e.Effect=(Get-Choice $e) }
  else { $e.Effect=[System.Windows.Forms.DragDropEffects]::None }
})
$form.Add_DragOver({
  param($s,$e)
  if($e.Data.GetDataPresent([System.Windows.Forms.DataFormats]::FileDrop)){ $e.Effect=(Get-Choice $e) }
  else { $e.Effect=[System.Windows.Forms.DragDropEffects]::None }
})
$form.Add_DragDrop({
  param($s,$e)
  try {
    $effect=$e.Effect
    $lines=@()
    $lines += ('effect=' + [string]$effect)
    $lines += ('keystate=' + [string]$e.KeyState)
    $files=$e.Data.GetData([System.Windows.Forms.DataFormats]::FileDrop)
    foreach($f in $files){
      $name=[System.IO.Path]::GetFileName($f)
      if($effect -eq [System.Windows.Forms.DragDropEffects]::Move){
        $dest=Join-Path $moveDir $name
        if(Test-Path -LiteralPath $dest){ Remove-Item -LiteralPath $dest -Force }
        [System.IO.File]::Move($f,$dest)
      } else {
        $dest=Join-Path $copyDir $name
        if(Test-Path -LiteralPath $dest){ Remove-Item -LiteralPath $dest -Force }
        [System.IO.File]::Copy($f,$dest,$true)
      }
      $lines += ('source=' + $f)
      $lines += ('dest=' + $dest)
      $lines += ('source_exists_after=' + [string](Test-Path -LiteralPath $f))
      $lines += ('dest_exists_after=' + [string](Test-Path -LiteralPath $dest))
    }
    [System.IO.File]::WriteAllLines($resultFile,$lines)
    $lbl.Text='DROPPED: ' + [string]$effect
  } catch {
    [System.IO.File]::WriteAllLines($resultFile,@('error=' + $_.Exception.Message))
  }
})
$timer=New-Object System.Windows.Forms.Timer
$timer.Interval=60000
$timer.Add_Tick({ $form.Close() })
$timer.Start()
[System.Windows.Forms.Application]::Run($form)
