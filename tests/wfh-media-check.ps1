$ErrorActionPreference='Stop'
$dir='E:\Program Files\CaptureSMX'
[System.Reflection.Assembly]::LoadFrom((Join-Path $dir 'SharpGen.Runtime.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $dir 'SharpGen.Runtime.COM.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $dir 'NAudio.Core.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $dir 'NAudio.Wasapi.dll')) | Out-Null
$latest=Get-ChildItem "$env:USERPROFILE\Videos\CaptureSMX\Recordings\*.mp4" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$path=$latest.FullName
"file=$path"
$reader=[NAudio.Wave.MediaFoundationReader]::new($path)
try {
  $fmt=$reader.WaveFormat
  "format=$($fmt.Encoding) $($fmt.SampleRate)Hz $($fmt.Channels)ch $($fmt.BitsPerSample)bit duration=$([math]::Round($reader.TotalTime.TotalSeconds,2))s"
  $buf=New-Object byte[] 8192
  $sec=0; $secSum=0.0; $secN=0; $peak=0.0; $totalSamples=0; $rows=@()
  while($true){
    $read=$reader.Read($buf,0,$buf.Length)
    if($read -le 0){ break }
    for($i=0;$i -lt $read;$i+=2){
      $s=[BitConverter]::ToInt16($buf,$i)/32768.0
      $secSum += $s*$s
      $a=[math]::Abs($s); if($a -gt $peak){ $peak=$a }
      $secN++
    }
    $samplesPerSec=$fmt.SampleRate*$fmt.Channels
    if($secN -ge $samplesPerSec){
      $rms=[math]::Sqrt($secSum/$secN)
      $rows += "sec=$sec rms=$([math]::Round($rms,4))"
      $sec++; $secSum=0; $secN=0
      if($sec -ge 8){ break }
    }
  }
  if($secN -gt 0){ $rows += "sec=$sec rms=$([math]::Round([math]::Sqrt($secSum/$secN),4))" }
  $rows
  "peak=$([math]::Round($peak,4))"
} finally { $reader.Dispose() }
