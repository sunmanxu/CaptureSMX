param(
    [switch]$Deploy,
    [switch]$StopRunning,
    [switch]$Run,
    [switch]$Installer,
    [switch]$FrameworkDependent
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

# 读取 csproj 里的版本号（<Version>x.y.z</Version>）
$version = '0.0.1'
try {
    $projXml = [xml](Get-Content -LiteralPath $project -Raw)
    $v = $projXml.Project.PropertyGroup.Version | Select-Object -First 1
    if ($v) { $version = $v.Trim() }
} catch { }

& $dotnet publish $project -c Release -r win-x64 --self-contained false -o $dist
if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败，退出码 $LASTEXITCODE" }
Write-Host "Published to $dist"

if ($Installer) {
    $iscc = 'E:\Program Files\Inno Setup 6\ISCC.exe'
    if (-not (Test-Path -LiteralPath $iscc)) {
        $cmd = Get-Command ISCC -ErrorAction SilentlyContinue
        if (-not $cmd) { throw '未找到 Inno Setup 编译器 ISCC.exe。' }
        $iscc = $cmd.Source
    }
    $stage = Join-Path $root 'dist\CaptureSMX-install'
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    # 安装包默认打自包含版本（目标机不需要装 .NET 8 桌面运行时）
    $selfContained = 'true'
    if ($FrameworkDependent) { $selfContained = 'false' }
    & $dotnet publish $project -c Release -r win-x64 --self-contained $selfContained -o $stage
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish (installer staging) 失败，退出码 $LASTEXITCODE" }
    Write-Host "Staged installer payload to $stage (selfContained=$selfContained)"

    $iss = Join-Path $root 'installer\CaptureSMX.iss'
    $issText = Get-Content -LiteralPath $iss -Raw
    $issFixed = $issText -replace '(#define\s+MyAppVersion\s+)"[^"]*"', "`$1`"$version`""
    if ($issFixed -ne $issText) { Set-Content -LiteralPath $iss -Value $issFixed -Encoding UTF8 -NoNewline }

    & $iscc $iss
    if ($LASTEXITCODE -ne 0) { throw "ISCC 编译失败，退出码 $LASTEXITCODE" }
    $out = Join-Path $root "dist\CaptureSMX-Setup-$version.exe"
    if (-not (Test-Path -LiteralPath $out)) { throw "未生成安装包：$out" }
    Write-Host "Installer built: $out"
}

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
    # 先清掉旧版本文件（避免自包含安装留下的运行时文件与框架依赖发布混在一起导致启动失败），
    # 但保留 Inno Setup 的卸载器文件。
    Get-ChildItem -LiteralPath $installDir -Force | Where-Object { $_.Name -notlike 'unins000.*' } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item -Path (Join-Path $dist '*') -Destination $installDir -Recurse -Force
    Write-Host "Deployed to $installDir\CaptureSMX.exe"
}

if ($Run) {
    Start-Process -FilePath (Join-Path $installDir 'CaptureSMX.exe')
    Write-Host 'Started CaptureSMX'
}
