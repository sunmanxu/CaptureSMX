param(
    [switch]$NoShortcut,
    [switch]$NoRun
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$installDir = 'E:\Program Files\CaptureSMX'
$exe = Join-Path $installDir 'CaptureSMX.exe'

& (Join-Path $root 'build.ps1') -Deploy -StopRunning
if ($LASTEXITCODE -ne 0) { throw '构建或部署失败。' }

Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $installDir -Force
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination $installDir -Force

if (-not $NoShortcut) {
    $programs = [Environment]::GetFolderPath('Programs')
    $shortcutPath = Join-Path $programs 'CaptureSMX.lnk'
    $ws = New-Object -ComObject WScript.Shell
    $sc = $ws.CreateShortcut($shortcutPath)
    $sc.TargetPath = $exe
    $sc.WorkingDirectory = $installDir
    $sc.IconLocation = "$exe,0"
    $sc.Description = 'CaptureSMX 截图与录屏'
    $sc.Save()
    Write-Host "Start menu shortcut: $shortcutPath"
}

Write-Host "Installed: $exe"
if (-not $NoRun) {
    Start-Process -FilePath $exe
    Write-Host 'CaptureSMX started in tray.'
}
