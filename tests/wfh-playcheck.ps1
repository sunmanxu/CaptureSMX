$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase
$latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$path=$latest.FullName
function Pump([double]$sec){
  $frame=New-Object System.Windows.Threading.DispatcherFrame
  $timer=New-Object System.Windows.Threading.DispatcherTimer
  $timer.Interval=[TimeSpan]::FromSeconds($sec)
  $timer.Add_Tick({ $timer.Stop(); $frame.Continue=$false })
  $timer.Start()
  [System.Windows.Threading.Dispatcher]::PushFrame($frame)
}
$mp=New-Object System.Windows.Media.MediaPlayer
$script:opened=$false; $script:failed=''
$mp.add_MediaOpened({ $script:opened=$true })
$mp.add_MediaFailed({ param($s,$e) $script:failed=$e.ErrorException.Message })
$mp.Open([Uri]$path)
Pump 3
"opened=$script:opened failed=$script:failed duration=$($mp.NaturalDuration) vw=$($mp.NaturalVideoWidth) vh=$($mp.NaturalVideoHeight) hasAudio=$($mp.HasAudio) hasVideo=$($mp.HasVideo)"
if($script:opened){
  $mp.Play()
  Pump 1.5
  "position=$([math]::Round($mp.Position.TotalSeconds,2))s"
  $mp.Stop()
}
$mp.Close()
