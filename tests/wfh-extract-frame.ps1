$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase
$mp4='C:\Users\xzf\Videos\CaptureSMX\Recordings\Recording_20261231_184044_953.mp4'
$out='E:\Projects\capture-smx\docs\evidence\company-wfhzy08-2k-recording-frame.png'
function Pump([double]$sec){
  $frame=New-Object System.Windows.Threading.DispatcherFrame
  $timer=New-Object System.Windows.Threading.DispatcherTimer
  $timer.Interval=[TimeSpan]::FromSeconds($sec)
  $timer.Add_Tick({ $timer.Stop(); $frame.Continue=$false })
  $timer.Start()
  [System.Windows.Threading.Dispatcher]::PushFrame($frame)
}
$mp=New-Object System.Windows.Media.MediaPlayer
$script:opened=$false
$mp.add_MediaOpened({ $script:opened=$true })
$mp.Open([Uri]$mp4)
$t=0; while(-not $script:opened -and $t -lt 30){ Pump 0.1; $t++ }
"opened=$script:opened vw=$($mp.NaturalVideoWidth) vh=$($mp.NaturalVideoHeight)"
$mp.Play(); Pump 0.4; $mp.Position=[TimeSpan]::FromSeconds(2.0); Pump 0.6; $mp.Pause(); Pump 0.3
$w=[int]$mp.NaturalVideoWidth; $h=[int]$mp.NaturalVideoHeight
$dv=New-Object System.Windows.Media.DrawingVisual
$dc=$dv.RenderOpen()
$dc.DrawVideo($mp,(New-Object System.Windows.Rect(0,0,$w,$h)))
$dc.Close()
$rtb=New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w,$h,96,96,[System.Windows.Media.PixelFormats]::Pbgra32)
$rtb.Render($dv)
$enc=New-Object System.Windows.Media.Imaging.PngBitmapEncoder
$enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
$fs=[IO.File]::Create($out); $enc.Save($fs); $fs.Close()
$mp.Close()
"frame=$out size=$((Get-Item $out).Length) dims=${w}x${h}"
