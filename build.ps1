param(
    [switch]$Deploy,
    [switch]$StopRunning,
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnet = 'E:\Program Files\dotnet-sdk-8\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw '未找到 .NET 8 SDK（dotnet.exe）。' }
    $dotnet = $cmd.Source
}
$project = Join-Path $root 'src\CaptureSMX\CaptureSMX.csproj'
$dist = Join-Path $root 'dist\CaptureSMX'
$installDir = 'E:\Program Files\CaptureSMX'

& $dotnet publish $project -c Release -r win-x64 --self-contained false -o $dist
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败，退出码 $LASTEXITCODE" }
Write-Host "Published to $dist"

if ($Deploy) {
    if ($StopRunning) {
        Get-Process CaptureSMX -ErrorAction SilentlyContinue | ForEach-Object {
            try { $_.CloseMainWindow() | Out-Null } catch { }
        }
        Start-Sleep -Milliseconds 400
        Get-Process CaptureSMX -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 300
    }
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    Copy-Item -Path (Join-Path $dist '*') -Destination $installDir -Recurse -Force
    Write-Host "Deployed to $installDir\CaptureSMX.exe"
}

if ($Run) {
    Start-Process -FilePath (Join-Path $installDir 'CaptureSMX.exe')
    Write-Host 'Started CaptureSMX'
}
