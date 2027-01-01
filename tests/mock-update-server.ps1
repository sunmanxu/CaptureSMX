param(
    [int]$Port = 18765,
    [Parameter(Mandatory=$true)][string]$AssetPath,
    [string]$Version = "0.0.2",
    [int]$DownloadCount = 12,
    [int]$ChunkDelayMs = 25
)

$ErrorActionPreference = 'Stop'
$assetFull = (Resolve-Path -LiteralPath $AssetPath).Path
$bytes = [System.IO.File]::ReadAllBytes($assetFull)
$sha = (Get-FileHash -LiteralPath $assetFull -Algorithm SHA256).Hash.ToLowerInvariant()
$base = "http://127.0.0.1:$Port"
$api = @([ordered]@{
    tag_name = "v$Version"
    name = "CaptureSMX v$Version"
    draft = $false
    prerelease = $false
    html_url = "$base/releases/v$Version"
    published_at = "2027-01-01T10:00:00Z"
    body = "## 本版改动`n- 模拟更新测试版本 v$Version`n- 验证下载取消后继续断点续传`n- 应用更新与开机自启检查"
    assets = @([ordered]@{
        name = [System.IO.Path]::GetFileName($assetFull)
        browser_download_url = "$base/asset"
        size = $bytes.Length
        digest = "sha256:$sha"
        download_count = $DownloadCount
    })
}) | ConvertTo-Json -Depth 8 -Compress
$apiBytes = [System.Text.Encoding]::UTF8.GetBytes($api)
$logPath = Join-Path $PSScriptRoot "mock-update-server.log"
if (Test-Path -LiteralPath $logPath) { Remove-Item -LiteralPath $logPath -Force }
function LogLine([string]$s) {
    Add-Content -LiteralPath $logPath -Value ((Get-Date -Format 'HH:mm:ss.fff') + ' ' + $s) -Encoding utf8
}
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://127.0.0.1:$Port/")
$listener.Start()
LogLine "started port=$Port asset=$assetFull size=$($bytes.Length) sha=$sha"
try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $req = $ctx.Request
        $resp = $ctx.Response
        $path = $req.Url.AbsolutePath
        try {
            if ($path -eq '/releases') {
                $resp.StatusCode = 200
                $resp.ContentType = 'application/json; charset=utf-8'
                $resp.ContentLength64 = $apiBytes.Length
                $resp.OutputStream.Write($apiBytes, 0, $apiBytes.Length)
                LogLine "GET /releases -> 200"
            }
            elseif ($path -eq '/asset') {
                $range = $req.Headers['Range']
                $start = 0
                $status = 200
                if (-not [string]::IsNullOrWhiteSpace($range) -and $range -match 'bytes=(\d+)-') {
                    $start = [long]$Matches[1]
                    if ($start -ge $bytes.Length) {
                        $resp.StatusCode = 416
                        $resp.AddHeader('Content-Range', "bytes */$($bytes.Length)")
                        $resp.ContentLength64 = 0
                        LogLine "GET /asset Range=$range -> 416"
                        $resp.Close()
                        continue
                    }
                    $status = 206
                }
                $len = $bytes.Length - $start
                $resp.StatusCode = $status
                $resp.ContentType = 'application/zip'
                $resp.AddHeader('Accept-Ranges', 'bytes')
                if ($status -eq 206) {
                    $resp.AddHeader('Content-Range', "bytes $start-$($bytes.Length - 1)/$($bytes.Length)")
                }
                $resp.ContentLength64 = $len
                LogLine "GET /asset Range=$range -> $status start=$start length=$len"
                $chunk = 16384
                $pos = [int]$start
                try {
                    while ($pos -lt $bytes.Length) {
                        $n = [Math]::Min($chunk, $bytes.Length - $pos)
                        $resp.OutputStream.Write($bytes, $pos, $n)
                        $resp.OutputStream.Flush()
                        $pos += $n
                        if ($ChunkDelayMs -gt 0) { Start-Sleep -Milliseconds $ChunkDelayMs }
                    }
                }
                catch {
                    LogLine "client disconnected at pos=$pos range=$range"
                }
            }
            else {
                $resp.StatusCode = 404
                $resp.ContentLength64 = 0
            }
        }
        catch { LogLine "handler error: $($_.Exception.Message)" }
        finally { try { $resp.Close() } catch { } }
    }
}
finally {
    try { $listener.Stop(); $listener.Close() } catch { }
    LogLine "stopped"
}
