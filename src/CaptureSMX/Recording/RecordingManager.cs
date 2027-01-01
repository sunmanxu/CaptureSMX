using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using CaptureSMX.Services;
using CaptureSMX.UI;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX.Recording
{
    public sealed class RecordingManager
    {
        readonly Logger _log;
        readonly Dispatcher _dispatcher;
        readonly Action<RecordingResult> _onSaved;
        readonly Action<Exception> _onFailed;
        readonly Action<string> _onNotice;
        readonly object _sync = new();
        IRecorder _active;
        RecordingBubbleWindow _bubble;
        RecordingFrameWindow _frame;
        Task<bool> _stopTask;
        Timer _guardTimer;
        int _guardBusy;
        string _outputPath = "";
        MonitorInfo _monitor;
        Rectangle _region;
        bool _cancelRequested;
        int _minSeconds;
        long _lowDiskBytes;
        long _maxBytes;

        public bool IsRecording { get { lock (_sync) return _active != null; } }
        public bool IsStopping { get { lock (_sync) return _stopTask != null; } }
        public IRecorder Active { get { lock (_sync) return _active; } }
        public bool IsPaused { get { var rec = Active; return rec != null && rec.IsPaused; } }
        public Rectangle CurrentRegion { get { lock (_sync) return _region; } }

        public bool TogglePause()
        {
            var rec = Active;
            if (rec == null) return false;
            return rec.TogglePause();
        }

        public RecordingManager(Logger log, Dispatcher dispatcher, Action<RecordingResult> onSaved, Action<Exception> onFailed, Action<string> onNotice = null)
        {
            _log = log;
            _dispatcher = dispatcher;
            _onSaved = onSaved;
            _onFailed = onFailed;
            _onNotice = onNotice;
        }

        static long GetFreeBytes(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root)) return long.MaxValue;
                return new DriveInfo(root).AvailableFreeSpace;
            }
            catch { return long.MaxValue; }
        }

        public async Task<bool> StartAsync(Rectangle region, MonitorInfo monitor, AppSettings settings, bool showCountdown)
        {
            lock (_sync)
            {
                if (_active != null) return false;
            }

            // 磁盘空间保护：低于阈值直接拒绝开始
            int minFreeMB = Math.Max(0, settings.MinFreeDiskMB);
            if (minFreeMB > 0)
            {
                long free = GetFreeBytes(settings.VideoDir);
                if (free < (long)minFreeMB * 1024 * 1024)
                {
                    string msg = $"磁盘剩余空间不足（剩余 {free / 1048576.0:F0} MB，保护阈值 {minFreeMB} MB），已取消录制。请清理磁盘或在设置里降低保护阈值。";
                    _log?.Warn("Recording blocked by disk guard: " + msg);
                    _onNotice?.Invoke(msg);
                    throw new InvalidOperationException(msg);
                }
            }

            int countdownSeconds = Math.Max(0, settings.RecordCountdownSeconds);
            if (showCountdown && countdownSeconds > 0)
            {
                var cw = new CountdownWindow(monitor, _log, countdownSeconds);
                cw.ShowDialog();
                if (!cw.Completed)
                {
                    _log?.Info("Recording cancelled during countdown");
                    return false;
                }
            }
            else if (showCountdown)
            {
                _log?.Info("Recording countdown disabled in settings; starting immediately");
            }
            try
            {
                string dir = settings.VideoDir;
                Directory.CreateDirectory(dir);
                string format = (settings.RecordFormat ?? "mp4").Trim().ToLowerInvariant();
                string ext = format == "gif" ? ".gif" : format == "wav" ? ".wav" : ".mp4";
                string baseName = "Recording_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
                string path = Path.Combine(dir, baseName + ext);
                int n = 1;
                while (File.Exists(path)) path = Path.Combine(dir, $"{baseName}_{n++}{ext}");

                string micId = settings.MicrophoneDeviceId ?? "";
                string micName = "";
                if (!string.IsNullOrWhiteSpace(micId))
                {
                    foreach (var d in AudioDeviceService.ListActive())
                        if (string.Equals(d.Id, micId, StringComparison.OrdinalIgnoreCase)) { micName = d.Name; break; }
                }
                double micGain = double.IsNaN(settings.MicrophoneGain) ? 1.0 : Math.Clamp(settings.MicrophoneGain, 0.0, 2.0);
                var options = new RecordingOptions
                {
                    Region = region,
                    Monitor = monitor,
                    OutputPath = path,
                    Fps = settings.DefaultFps,
                    IncludeCursor = settings.ShowPointer,
                    RecordSystemAudio = settings.RecordSystemAudio,
                    MicrophoneDeviceId = micId,
                    MicrophoneDeviceName = micName,
                    MicrophoneGain = micGain,
                    RecordQuality = (settings.RecordQuality ?? "balanced").Trim().ToLowerInvariant()
                };
                _log?.Info($"Starting recording: region=({region.X},{region.Y},{region.Width},{region.Height}) monitor={monitor.DisplayLabel} output={path} fps={options.Fps} format={format} quality={options.RecordQuality} micGain={micGain:F2}");
                IRecorder rec = format == "gif" ? new GifRecorder(options, _log)
                    : format == "wav" ? new AudioOnlyRecorder(options, _log)
                    : new ScreenRecorder(options, _log);
                try
                {
                    await rec.StartAsync();
                }
                catch
                {
                    rec.Dispose();
                    throw;
                }
                lock (_sync)
                {
                    _active = rec;
                    _region = region;
                    _monitor = monitor;
                    _outputPath = path;
                    _cancelRequested = false;
                    _minSeconds = Math.Max(0, settings.MinRecordingSeconds);
                    _lowDiskBytes = minFreeMB > 0 ? (long)minFreeMB * 1024 * 1024 / 2 : 0;
                    _maxBytes = settings.MaxRecordingSizeMB > 0 ? (long)settings.MaxRecordingSizeMB * 1024 * 1024 : 0;
                }
                Interlocked.Exchange(ref _guardBusy, 0);
                _guardTimer = new Timer(_ => GuardTick(), null, 1500, 1500);

                _dispatcher.Invoke(() =>
                {
                    var bubble = new RecordingBubbleWindow(monitor, _log,
                        () => TogglePause(),
                        () => { _ = StopAsync(); },
                        () => Active != null && Active.IsPaused,
                        () => Active?.Elapsed ?? TimeSpan.Zero,
                        () => { _ = CancelAsync(); },
                        () => BuildDetail(settings.ShowRecordingDetails));
                    bubble.Show();
                    _bubble = bubble;
                    if (region != monitor.Bounds)
                    {
                        var frame = new RecordingFrameWindow(region, _log);
                        var frameRef = frame;
                        frame.MovedBy += (dx, dy) => MoveRegionBy(frameRef, dx, dy);
                        frame.Show();
                        _frame = frame;
                    }
                });
                return true;
            }
            catch (Exception ex)
            {
                _log?.Error("录屏启动失败", ex);
                throw;
            }
        }

        /// <summary>录制中移动录制框（尺寸不变）：限制在录制显示器内，并实时切换 MP4 录制器的裁剪原点。</summary>
        void MoveRegionBy(RecordingFrameWindow frame, int dx, int dy)
        {
            MonitorInfo mon;
            lock (_sync) mon = _monitor;
            if (frame == null || mon == null) return;
            var baseR = frame.DragOriginRegion;
            int x = Math.Clamp(baseR.X + dx, mon.Bounds.Left, Math.Max(mon.Bounds.Left, mon.Bounds.Right - baseR.Width));
            int y = Math.Clamp(baseR.Y + dy, mon.Bounds.Top, Math.Max(mon.Bounds.Top, mon.Bounds.Bottom - baseR.Height));
            var nr = new Rectangle(x, y, baseR.Width, baseR.Height);
            lock (_sync)
            {
                if (nr == _region) return;
                _region = nr;
            }
            frame.MoveTo(nr);
            if (Active is ScreenRecorder sr)
                sr.UpdateRegionOrigin(nr.X - mon.Bounds.X, nr.Y - mon.Bounds.Y);
            _log?.Info($"Recording region moved: ({nr.X},{nr.Y},{nr.Width},{nr.Height})");
        }

        /// <summary>气泡上的简要信息：编码器 / 帧率 / 当前文件大小（可关闭）。</summary>
        string BuildDetail(bool enabled)
        {
            if (!enabled) return "";
            var rec = Active;
            if (rec == null) return "";
            try
            {
                string label;
                if (rec is ScreenRecorder sr)
                {
                    int fps = sr.ActualFps > 0 ? sr.ActualFps : 0;
                    label = $"{(sr.UsedSoftwareFallback ? "软编" : "硬编")} {fps}fps";
                }
                else if (rec is GifRecorder) label = "GIF";
                else label = "WAV 仅音频";
                var fi = new FileInfo(_outputPath);
                if (fi.Exists) label += $" · {fi.Length / 1048576.0:F1}MB";
                return label;
            }
            catch { return ""; }
        }

        void GuardTick()
        {
            if (Interlocked.Exchange(ref _guardBusy, 1) == 1) return;
            try
            {
                string path; long low, max;
                lock (_sync) { path = _outputPath; low = _lowDiskBytes; max = _maxBytes; }
                if (Active == null || string.IsNullOrEmpty(path)) return;
                bool lowDisk = low > 0 && GetFreeBytes(path) < low;
                bool tooBig = false;
                if (max > 0)
                {
                    try { var fi = new FileInfo(path); tooBig = fi.Exists && fi.Length >= max; } catch { }
                }
                if (lowDisk || tooBig)
                {
                    string msg = lowDisk ? "磁盘剩余空间过低，已自动停止并保存录制" : "录制文件达到大小上限，已自动停止并保存";
                    _log?.Warn($"Recording guard triggered: lowDisk={lowDisk} tooBig={tooBig} path={path}");
                    _onNotice?.Invoke(msg);
                    _ = StopAsync();
                }
            }
            catch (Exception ex) { _log?.Warn("录制保护检查失败: " + ex.Message); }
            finally { Interlocked.Exchange(ref _guardBusy, 0); }
        }

        public Task<bool> StopAsync()
        {
            lock (_sync)
            {
                if (_stopTask != null) return _stopTask;
                if (_active == null) return Task.FromResult(false);
                _stopTask = StopCoreAsync();
                return _stopTask;
            }
        }

        /// <summary>取消录制：停止并删除输出文件，不进入最近栏、不弹预览。</summary>
        public Task<bool> CancelAsync()
        {
            lock (_sync)
            {
                if (_active == null) return Task.FromResult(false);
                _cancelRequested = true;
                if (_stopTask != null) return _stopTask;
                _stopTask = StopCoreAsync();
                return _stopTask;
            }
        }

        async Task<bool> StopCoreAsync()
        {
            IRecorder rec;
            RecordingBubbleWindow bubble;
            RecordingFrameWindow frame;
            lock (_sync)
            {
                rec = _active; bubble = _bubble; frame = _frame;
                try { _guardTimer?.Dispose(); } catch { }
                _guardTimer = null;
            }
            try
            {
                if (bubble != null)
                {
                    // 可能是定时器线程触发的自动停止（磁盘 / 大小保护），必须回到 UI 线程改气泡控件
                    try
                    {
                        if (_dispatcher.CheckAccess()) bubble.SetStopping("保存中");
                        else _ = _dispatcher.BeginInvoke(new Action(() => { try { bubble.SetStopping("保存中"); } catch { } }));
                    }
                    catch { }
                }
                RecordingResult result = await rec.StopAsync();
                CloseBubble(bubble);
                CloseFrame(frame);
                bool cancelled, tooShort;
                int minSeconds;
                lock (_sync)
                {
                    cancelled = _cancelRequested;
                    minSeconds = _minSeconds;
                    tooShort = minSeconds > 0 && result.Duration.TotalSeconds < minSeconds;
                    _active = null; _bubble = null; _frame = null;
                    _cancelRequested = false;
                }
                if (cancelled || tooShort)
                {
                    try { if (!string.IsNullOrEmpty(result?.Path) && File.Exists(result.Path)) File.Delete(result.Path); } catch (Exception ex) { _log?.Warn("删除丢弃的录制文件失败: " + ex.Message); }
                    _log?.Info($"Recording discarded: cancelled={cancelled} tooShort={tooShort} minSeconds={minSeconds} path={result?.Path}");
                    _onNotice?.Invoke(cancelled ? "已取消录制并删除文件" : $"录制不足 {minSeconds} 秒，已自动丢弃");
                    return true;
                }
                if (_dispatcher.CheckAccess()) _onSaved?.Invoke(result);
                else _dispatcher.Invoke(new Action(() => _onSaved?.Invoke(result)));
                return true;
            }
            catch (Exception ex)
            {
                _log?.Error("录屏保存失败", ex);
                CloseBubble(bubble);
                CloseFrame(frame);
                lock (_sync) { _active = null; _bubble = null; _frame = null; _cancelRequested = false; }
                if (_dispatcher.CheckAccess()) _onFailed?.Invoke(ex);
                else _dispatcher.Invoke(new Action(() => _onFailed?.Invoke(ex)));
                return false;
            }
            finally
            {
                lock (_sync) { _stopTask = null; }
            }
        }

        void CloseBubble(RecordingBubbleWindow bubble)
        {
            if (bubble == null) return;
            try
            {
                if (_dispatcher.CheckAccess()) bubble.Close();
                else _dispatcher.Invoke(() => { try { bubble.Close(); } catch { } });
            }
            catch { }
        }

        void CloseFrame(RecordingFrameWindow frame)
        {
            if (frame == null) return;
            try
            {
                if (_dispatcher.CheckAccess()) frame.Close();
                else _dispatcher.Invoke(() => { try { frame.Close(); } catch { } });
            }
            catch { }
        }
    }
}
