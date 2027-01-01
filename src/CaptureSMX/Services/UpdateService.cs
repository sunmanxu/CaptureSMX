using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CaptureSMX.Services
{
    public sealed class UpdateRelease
    {
        public string Version { get; set; } = "";
        public string Title { get; set; } = "";
        public string Body { get; set; } = "";
        public string ReleaseUrl { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string PublishedAt { get; set; } = "";
        public string PublishedDate { get; set; } = "";
        public string Digest { get; set; } = "";
        public long Size { get; set; }
        public long DownloadCount { get; set; } = -1;
        public bool Prerelease { get; set; }
        public bool Draft { get; set; }
    }

    public sealed class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; } = "";
        public string LatestVersion { get; set; } = "";
        public string ReleaseTitle { get; set; } = "";
        public string ReleaseNotes { get; set; } = "";
        public string ReleaseUrl { get; set; } = "";
        public string DownloadUrl { get; set; } = "";
        public string DownloadDigest { get; set; } = "";
        public long DownloadSize { get; set; }
        public long DownloadCount { get; set; } = -1;
        public string Error { get; set; } = "";
        public UpdateRelease LatestRelease { get; set; }
        public List<UpdateRelease> Releases { get; set; } = new();
    }

    public static class UpdateService
    {
        const string DefaultApiUrl = "https://api.github.com/repos/sunmanxu/CaptureSMX/releases?per_page=30";
        public const string ReleasesPageUrl = "https://github.com/sunmanxu/CaptureSMX/releases";
        public const string RepoUrl = "https://github.com/sunmanxu/CaptureSMX";

        static Logger _log;
        static readonly object StateLock = new();
        static CancellationTokenSource _cts;
        static DateTime _lastProgressRaised = DateTime.MinValue;
        static Task<bool> _activeDownload;

        public static UpdateCheckResult LastResult { get; private set; }
        public static bool IsDownloading { get; private set; }
        public static bool IsInstalling { get; private set; }
        public static double DownloadProgress { get; private set; }
        public static long DownloadedBytes { get; private set; }
        public static long TotalBytes { get; private set; }
        public static string DownloadError { get; private set; } = "";
        public static string DownloadedPath { get; private set; } = "";
        public static string DownloadedVersion { get; private set; } = "";

        public static event Action<UpdateCheckResult> Checked;
        public static event Action StateChanged;

        public static void SetLogger(Logger log) => _log = log;
        public static void LogInfo(string msg) => _log?.Info(msg);
        public static void LogWarn(string msg) => _log?.Warn(msg);

        public static string CurrentVersion
        {
            get
            {
                try
                {
                    var v = typeof(UpdateService).Assembly.GetName().Version;
                    return v != null ? v.ToString(3) : "0.0.1";
                }
                catch { return "0.0.1"; }
            }
        }

        public static string UpdatesDirectory
        {
            get
            {
                string overrideDir = Environment.GetEnvironmentVariable("CAPTURESMX_UPDATE_DIR");
                if (!string.IsNullOrWhiteSpace(overrideDir)) return overrideDir;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CaptureSMX", "updates");
            }
        }

        static string SafeVersion(string version)
        {
            string safe = string.IsNullOrWhiteSpace(version) ? "latest" : version.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            return safe;
        }

        public static string GetDownloadPath(string version)
            => Path.Combine(UpdatesDirectory, "CaptureSMX-v" + SafeVersion(version) + "-win-x64.zip");

        public static string GetDownloadPath(UpdateCheckResult r)
            => r == null ? "" : GetDownloadPath(r.LatestVersion);

        public static string GetPartialPath(string version) => GetDownloadPath(version) + ".part";

        public static string GetPartialPath(UpdateCheckResult r) => r == null ? "" : GetPartialPath(r.LatestVersion);

        public static bool HasPartial(UpdateCheckResult r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.LatestVersion)) return false;
            try
            {
                var fi = new FileInfo(GetPartialPath(r));
                return fi.Exists && fi.Length > 0;
            }
            catch { return false; }
        }

        public static long GetPartialLength(UpdateCheckResult r)
        {
            if (r == null || string.IsNullOrWhiteSpace(r.LatestVersion)) return 0;
            try
            {
                var fi = new FileInfo(GetPartialPath(r));
                return fi.Exists ? fi.Length : 0;
            }
            catch { return 0; }
        }

        public static bool IsDownloaded(UpdateCheckResult r)
        {
            if (r == null || !r.UpdateAvailable || string.IsNullOrWhiteSpace(r.LatestVersion)) return false;
            string path = GetDownloadPath(r.LatestVersion);
            try
            {
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= 0) return false;
                if (r.DownloadSize > 0 && fi.Length != r.DownloadSize) return false;
                if (!string.IsNullOrWhiteSpace(r.DownloadDigest) && !VerifySha256(path, r.DownloadDigest)) return false;
                return true;
            }
            catch { return false; }
        }

        static void RefreshResumeState(UpdateCheckResult r)
        {
            if (r == null) return;
            if (IsDownloaded(r))
            {
                DownloadedPath = GetDownloadPath(r.LatestVersion);
                DownloadedVersion = r.LatestVersion;
                DownloadProgress = 1;
                DownloadedBytes = TotalBytes = new FileInfo(DownloadedPath).Length;
                DownloadError = "";
                return;
            }
            if (!IsDownloading)
            {
                DownloadedPath = "";
                DownloadedVersion = "";
                string part = GetPartialPath(r);
                long existing = 0;
                try { var fi = new FileInfo(part); if (fi.Exists) existing = fi.Length; } catch { }
                long total = r.DownloadSize > 0 ? r.DownloadSize : 0;
                if (existing > 0 && (total <= 0 || existing <= total))
                {
                    DownloadedBytes = existing;
                    TotalBytes = total;
                    DownloadProgress = total > 0 ? Math.Clamp((double)existing / total, 0, 1) : 0;
                    DownloadError = "";
                }
                else
                {
                    DownloadedBytes = 0;
                    TotalBytes = total;
                    DownloadProgress = 0;
                    DownloadError = "";
                }
            }
        }

        static void RaiseStateChanged()
        {
            try { StateChanged?.Invoke(); } catch { }
        }

        static UpdateCheckResult Done(UpdateCheckResult result)
        {
            LastResult = result;
            try { Checked?.Invoke(result); } catch { }
            return result;
        }

        static string NormalizeDigest(string digest)
        {
            if (string.IsNullOrWhiteSpace(digest)) return "";
            string s = digest.Trim();
            int colon = s.IndexOf(':');
            if (colon >= 0) s = s.Substring(colon + 1);
            return s.Trim();
        }

        static bool VerifySha256(string path, string expectedHex)
        {
            try
            {
                using var fs = File.OpenRead(path);
                string actual = Convert.ToHexString(SHA256.HashData(fs));
                return string.Equals(actual, NormalizeDigest(expectedHex), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static async Task<List<UpdateRelease>> GetReleasesAsync(CancellationToken ct = default)
        {
            var cached = LastResult?.Releases;
            if (cached != null && cached.Count > 0) return cached;
            var r = await CheckAsync(ct).ConfigureAwait(false);
            return r?.Releases ?? new List<UpdateRelease>();
        }

        public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
        {
            string current = CurrentVersion;
            var result = new UpdateCheckResult { CurrentVersion = current, LatestVersion = current };
            try
            {
                string url = Environment.GetEnvironmentVariable("CAPTURESMX_UPDATE_URL");
                if (string.IsNullOrWhiteSpace(url)) url = DefaultApiUrl;

                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
                http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CaptureSMX-UpdateChecker");
                http.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");

                using var resp = await http.GetAsync(url, ct).ConfigureAwait(false);
                if (resp.StatusCode == HttpStatusCode.NotFound)
                {
                    result.Success = true;
                    result.UpdateAvailable = false;
                    RefreshResumeState(result);
                    return Done(result);
                }
                resp.EnsureSuccessStatusCode();
                string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);

                var releases = new List<UpdateRelease>();
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var rel = ParseRelease(item);
                        if (rel != null) releases.Add(rel);
                    }
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    var rel = ParseRelease(doc.RootElement);
                    if (rel != null) releases.Add(rel);
                }

                result.Releases = releases
                    .Where(x => !x.Draft && !x.Prerelease && !string.IsNullOrWhiteSpace(x.Version))
                    .OrderByDescending(x => x.Version, Comparer<string>.Create(CompareVersions))
                    .ToList();

                if (result.Releases.Count == 0)
                {
                    var fallback = releases.FirstOrDefault(x => !x.Draft && !string.IsNullOrWhiteSpace(x.Version));
                    if (fallback != null) result.Releases.Add(fallback);
                }

                var latest = result.Releases.FirstOrDefault();
                result.Success = true;
                if (latest == null)
                {
                    result.LatestVersion = current;
                    result.UpdateAvailable = false;
                    RefreshResumeState(result);
                    return Done(result);
                }

                result.LatestVersion = latest.Version;
                result.ReleaseTitle = latest.Title ?? "";
                result.ReleaseNotes = (latest.Body ?? "").Trim();
                result.ReleaseUrl = string.IsNullOrEmpty(latest.ReleaseUrl) ? ReleasesPageUrl : latest.ReleaseUrl;
                result.DownloadUrl = string.IsNullOrEmpty(latest.DownloadUrl) ? result.ReleaseUrl : latest.DownloadUrl;
                result.DownloadDigest = latest.Digest ?? "";
                result.DownloadSize = latest.Size;
                result.DownloadCount = latest.DownloadCount;
                result.LatestRelease = latest;
                result.UpdateAvailable = CompareVersions(latest.Version, current) > 0;
                RefreshResumeState(result);
                return Done(result);
            }
            catch (OperationCanceledException)
            {
                result.Error = "请求超时，请检查网络";
                Done(result);
                return result;
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                Done(result);
                return result;
            }
        }

        static UpdateRelease ParseRelease(JsonElement root)
        {
            try
            {
                string tag = root.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : "";
                string version = NormalizeVersion(tag);
                if (string.IsNullOrWhiteSpace(version)) return null;

                string title = root.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : "";
                string body = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : "";
                string html = root.TryGetProperty("html_url", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : "";
                string published = root.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : "";
                bool prerelease = root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
                bool draft = root.TryGetProperty("draft", out var dr) && dr.ValueKind == JsonValueKind.True;

                var rel = new UpdateRelease
                {
                    Version = version,
                    Title = title ?? "",
                    Body = body ?? "",
                    ReleaseUrl = string.IsNullOrEmpty(html) ? ReleasesPageUrl : html,
                    PublishedAt = published ?? "",
                    Prerelease = prerelease,
                    Draft = draft,
                    DownloadUrl = string.IsNullOrEmpty(html) ? ReleasesPageUrl : html,
                    DownloadCount = 0
                };
                if (!string.IsNullOrEmpty(rel.PublishedAt) && DateTimeOffset.TryParse(rel.PublishedAt, out var dto))
                    rel.PublishedDate = dto.ToLocalTime().ToString("yyyy-MM-dd");

                long totalDownloads = 0;
                bool hasDownloadCount = false;
                bool fullFound = false;
                string preferredName = "CaptureSMX-v" + version + "-win-x64.zip";
                if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var a in assetsEl.EnumerateArray())
                    {
                        try
                        {
                            string name = a.TryGetProperty("name", out var an) && an.ValueKind == JsonValueKind.String ? an.GetString() ?? "" : "";
                            string assetUrl = a.TryGetProperty("browser_download_url", out var au) && au.ValueKind == JsonValueKind.String ? au.GetString() ?? "" : "";
                            long assetSize = 0;
                            if (a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out long size)) assetSize = size;
                            string assetDigest = "";
                            if (a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String)
                                assetDigest = NormalizeDigest(dg.GetString());
                            if (a.TryGetProperty("download_count", out var dc) && dc.TryGetInt64(out long count))
                            {
                                totalDownloads += Math.Max(0, count);
                                hasDownloadCount = true;
                            }
                            if (string.IsNullOrEmpty(assetUrl)) continue;
                            bool isFull = name.StartsWith("CaptureSMX-v", StringComparison.OrdinalIgnoreCase) &&
                                          name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase);
                            if (!isFull) continue;
                            if (string.Equals(name, preferredName, StringComparison.OrdinalIgnoreCase))
                            {
                                rel.DownloadUrl = assetUrl;
                                rel.Size = assetSize;
                                rel.Digest = assetDigest;
                                fullFound = true;
                            }
                            else if (!fullFound)
                            {
                                rel.DownloadUrl = assetUrl;
                                rel.Size = assetSize;
                                rel.Digest = assetDigest;
                            }
                        }
                        catch { }
                    }
                }
                rel.DownloadCount = hasDownloadCount ? totalDownloads : -1;
                return rel;
            }
            catch { return null; }
        }

        public static void CancelDownload()
        {
            try
            {
                _log?.Info("Update download cancel requested");
                _cts?.Cancel();
            }
            catch { }
        }

        /// <summary>Start downloading the update on a background task; cancellation keeps the .part for resuming.</summary>
        public static Task<bool> StartDownload(UpdateCheckResult r)
        {
            if (IsDownloading && _activeDownload != null) return _activeDownload;
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            _activeDownload = DownloadCoreAsync(r, _cts.Token);
            return _activeDownload;
        }

        public static Task<bool> DownloadAsync(UpdateCheckResult r, CancellationToken ct = default)
        {
            if (IsDownloading) return Task.FromResult(false);
            _cts?.Dispose();
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            return DownloadCoreAsync(r, _cts.Token);
        }

        static void ReportProgress(long received, long total, bool force = false)
        {
            DownloadedBytes = received;
            TotalBytes = total;
            double p = total > 0 ? Math.Clamp((double)received / total, 0, 1) : 0;
            var now = DateTime.UtcNow;
            if (force || p >= 1 || Math.Abs(p - DownloadProgress) >= 0.01 || (now - _lastProgressRaised).TotalMilliseconds >= 150)
            {
                DownloadProgress = p;
                _lastProgressRaised = now;
                RaiseStateChanged();
            }
        }

        static async Task<bool> DownloadCoreAsync(UpdateCheckResult r, CancellationToken ct)
        {
            if (r == null || !r.UpdateAvailable || string.IsNullOrWhiteSpace(r.DownloadUrl))
            {
                DownloadError = "没有可下载的更新包";
                RaiseStateChanged();
                return false;
            }
            if (IsDownloading) return false;

            string path = GetDownloadPath(r.LatestVersion);
            string part = GetPartialPath(r.LatestVersion);
            DownloadError = "";
            IsDownloading = true;
            RaiseStateChanged();

            bool ok = false;
            long total = r.DownloadSize > 0 ? r.DownloadSize : 0;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (IsDownloaded(r))
                {
                    DownloadedPath = path;
                    DownloadedVersion = r.LatestVersion;
                    DownloadedBytes = TotalBytes = new FileInfo(path).Length;
                    DownloadProgress = 1;
                    ok = true;
                    return true;
                }

                long existing = 0;
                try { var fi = new FileInfo(part); if (fi.Exists) existing = fi.Length; } catch { }
                if (existing > 0 && total > 0 && existing > total)
                {
                    try { File.Delete(part); } catch { }
                    existing = 0;
                }
                ReportProgress(existing, total, true);
                _log?.Info($"Update download begin: version={r.LatestVersion} resumeFrom={existing} expectedSize={r.DownloadSize}");

                using var handler = new HttpClientHandler
                {
                    AllowAutoRedirect = true,
                    AutomaticDecompression = DecompressionMethods.None
                };
                using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
                http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "CaptureSMX-UpdateChecker");

                using var req = new HttpRequestMessage(HttpMethod.Get, r.DownloadUrl);
                if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

                bool append = false;
                long startOffset = 0;
                bool alreadyComplete = false;
                if (existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent)
                {
                    var cr = resp.Content.Headers.ContentRange;
                    if (cr == null || !cr.From.HasValue || cr.From.Value != existing || !cr.Length.HasValue)
                    {
                        try { File.Delete(part); } catch { }
                        throw new InvalidOperationException("服务器返回的续传区间无效，已清理缓存，请重新下载");
                    }
                    total = cr.Length.Value;
                    startOffset = existing;
                    append = true;
                    _log?.Info($"Update download resumed with Range: from={existing} total={total}");
                }
                else if (resp.StatusCode == HttpStatusCode.OK)
                {
                    if (existing > 0) _log?.Info("Update server ignored Range; restarting download from zero");
                    total = resp.Content.Headers.ContentLength ?? r.DownloadSize;
                    startOffset = 0;
                    append = false;
                    existing = 0;
                    try { if (File.Exists(part)) File.Delete(part); } catch { }
                    _log?.Info($"Update download fresh HTTP 200: total={total}");
                }
                else if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && existing > 0)
                {
                    long expected = r.DownloadSize > 0 ? r.DownloadSize : total;
                    if (expected > 0 && existing == expected)
                    {
                        alreadyComplete = true;
                        total = expected;
                    }
                    else
                    {
                        try { File.Delete(part); } catch { }
                        throw new InvalidOperationException("下载缓存与服务器不一致，已清理缓存，请重新下载");
                    }
                }
                else
                {
                    resp.EnsureSuccessStatusCode();
                }

                if (!alreadyComplete)
                {
                    if (total <= 0) total = r.DownloadSize;
                    ReportProgress(startOffset, total, true);
                    var fsMode = append ? FileMode.Append : FileMode.Create;
                    await using (var fs = new FileStream(part, fsMode, FileAccess.Write, FileShare.None, 65536, true))
                    {
                        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                        byte[] buffer = new byte[81920];
                        long received = startOffset;
                        int read;
                        while ((read = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
                        {
                            await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                            received += read;
                            ReportProgress(received, total);
                        }
                        await fs.FlushAsync(ct).ConfigureAwait(false);
                        ReportProgress(received, total, true);
                    }
                }

                long finalLen = new FileInfo(part).Length;
                if (total > 0 && finalLen < total)
                {
                    DownloadError = $"下载中断，已保留 {finalLen}/{total} 字节，可继续下载";
                    _log?.Warn($"Update download incomplete: have={finalLen} expected={total}");
                    return false;
                }
                if (r.DownloadSize > 0 && finalLen > r.DownloadSize)
                {
                    try { File.Delete(part); } catch { }
                    throw new InvalidOperationException("安装包大小超出预期，已删除缓存，请重新下载");
                }
                if (!string.IsNullOrWhiteSpace(r.DownloadDigest) && !VerifySha256(part, r.DownloadDigest))
                {
                    try { File.Delete(part); } catch { }
                    throw new InvalidOperationException("安装包 SHA256 校验失败，已删除损坏文件");
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path, true);
                DownloadedPath = path;
                DownloadedVersion = r.LatestVersion;
                DownloadedBytes = TotalBytes = finalLen;
                DownloadProgress = 1;
                DownloadError = "";
                ok = true;
                _log?.Info($"Update downloaded: version={r.LatestVersion} path={path} bytes={finalLen}");
            }
            catch (OperationCanceledException)
            {
                var len = 0L;
                try { var fi = new FileInfo(part); if (fi.Exists) len = fi.Length; } catch { }
                DownloadedBytes = len;
                DownloadProgress = total > 0 ? Math.Clamp((double)len / total, 0, 1) : 0;
                DownloadError = "下载已暂停";
                _log?.Info($"Update download paused by user: bytes={len} total={total}");
            }
            catch (Exception ex)
            {
                var len = 0L;
                try { var fi = new FileInfo(part); if (fi.Exists) len = fi.Length; } catch { }
                if (len > 0) DownloadedBytes = len;
                DownloadProgress = total > 0 ? Math.Clamp((double)len / total, 0, 1) : DownloadProgress;
                DownloadError = ex.Message;
                _log?.Warn("Update download failed: " + ex.Message);
            }
            finally
            {
                IsDownloading = false;
                _cts = null;
                RaiseStateChanged();
            }
            return ok;
        }

        public static async Task<string> ExtractDownloadedAsync(UpdateCheckResult r, CancellationToken ct = default)
        {
            if (r == null || !IsDownloaded(r)) throw new InvalidOperationException("更新包尚未下载完成");
            string zipPath = GetDownloadPath(r);
            string staging = Path.Combine(UpdatesDirectory, "staging-v" + SafeVersion(r.LatestVersion));
            await Task.Run(() =>
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                Directory.CreateDirectory(staging);
                ZipFile.ExtractToDirectory(zipPath, staging, true);
            }, ct).ConfigureAwait(false);
            string appDir = FindAppDirectory(staging);
            if (string.IsNullOrEmpty(appDir))
                throw new InvalidOperationException("安装包中未找到 CaptureSMX.exe");
            _log?.Info($"Update extracted: version={r.LatestVersion} dir={appDir}");
            return appDir;
        }

        static string FindAppDirectory(string root)
        {
            if (File.Exists(Path.Combine(root, "CaptureSMX.exe"))) return root;
            foreach (string dir in Directory.GetDirectories(root))
                if (File.Exists(Path.Combine(dir, "CaptureSMX.exe"))) return dir;
            return null;
        }

        public static bool LaunchInstaller(string sourceDir, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrEmpty(sourceDir) || !Directory.Exists(sourceDir))
                {
                    error = "找不到已解压的更新文件";
                    return false;
                }
                string installDir = Environment.GetEnvironmentVariable("CAPTURESMX_INSTALL_DIR");
                if (string.IsNullOrWhiteSpace(installDir))
                    installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string updatesDir = UpdatesDirectory;
                Directory.CreateDirectory(updatesDir);
                string scriptPath = Path.Combine(updatesDir, "apply-update.ps1");
                string logPath = Path.Combine(updatesDir, "install.log");
                int pid = Environment.ProcessId;

                string script = @"$ErrorActionPreference = 'SilentlyContinue'
$waitPid = " + pid + @"
$source = '" + PsQuote(sourceDir) + @"'
$target = '" + PsQuote(installDir) + @"'
$exe = Join-Path $target 'CaptureSMX.exe'
$log = '" + PsQuote(logPath) + @"'
for ($i = 0; $i -lt 120; $i++) {
    $p = Get-Process -Id $waitPid -ErrorAction SilentlyContinue
    if (-not $p) { break }
    Start-Sleep -Milliseconds 500
}
Start-Sleep -Milliseconds 450
try {
    & robocopy $source $target /E /R:5 /W:1 /NFL /NDL /NJH /NJS /NP 2>&1 | Out-File -FilePath $log -Encoding utf8
    Add-Content -Path $log -Value ('robocopy exit=' + $LASTEXITCODE) -Encoding utf8
} catch {
    $_ | Out-File -FilePath $log -Append -Encoding utf8
}
if (Test-Path $exe) { Start-Process -FilePath $exe }
";
                File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
                var psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
                IsInstalling = true;
                RaiseStateChanged();
                _log?.Info($"Update installer launched: source={sourceDir} target={installDir} script={scriptPath}");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _log?.Warn("启动更新安装脚本失败: " + ex.Message);
                return false;
            }
        }

        static string PsQuote(string s) => (s ?? "").Replace("'", "''");

        static string NormalizeVersion(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return "";
            string s = tag.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut > 0) s = s.Substring(0, cut);
            return s;
        }

        static int CompareVersions(string a, string b)
        {
            var va = Parse(a);
            var vb = Parse(b);
            if (va == null && vb == null) return 0;
            if (va == null) return -1;
            if (vb == null) return 1;
            int[] pa = { va.Major, va.Minor, Math.Max(0, va.Build) };
            int[] pb = { vb.Major, vb.Minor, Math.Max(0, vb.Build) };
            for (int i = 0; i < 3; i++)
                if (pa[i] != pb[i]) return pa[i] > pb[i] ? 1 : -1;
            int[] ra = { Math.Max(0, va.Revision) };
            int[] rb = { Math.Max(0, vb.Revision) };
            if (ra[0] != rb[0]) return ra[0] > rb[0] ? 1 : -1;
            return 0;
        }

        static Version Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            return Version.TryParse(s, out var v) ? v : null;
        }
    }
}
