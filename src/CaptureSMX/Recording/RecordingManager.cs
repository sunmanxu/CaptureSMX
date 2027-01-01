using System;
using System.IO;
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
        readonly object _sync = new();
        IRecorder _active;
        RecordingBubbleWindow _bubble;
        RecordingFrameWindow _frame;
        Task<bool> _stopTask;

        public bool IsRecording { get { lock (_sync) return _active != null; } }
        public bool IsStopping { get { lock (_sync) return _stopTask != null; } }
        public IRecorder Active { get { lock (_sync) return _active; } }
        public bool IsPaused { get { var rec = Active; return rec != null && rec.IsPaused; } }

        public bool TogglePause()
        {
            var rec = Active;
            if (rec == null) return false;
            return rec.TogglePause();
        }

        public RecordingManager(Logger log, Dispatcher dispatcher, Action<RecordingResult> onSaved, Action<Exception> onFailed)
        {
            _log = log;
            _dispatcher = dispatcher;
            _onSaved = onSaved;
            _onFailed = onFailed;
        }

        public async Task<bool> StartAsync(Rectangle region, MonitorInfo monitor, AppSettings settings, bool showCountdown)
        {
            lock (_sync)
            {
                if (_active != null) return false;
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
                var options = new RecordingOptions
                {
                    Region = region,
                    Monitor = monitor,
                    OutputPath = path,
                    Fps = settings.DefaultFps,
                    IncludeCursor = settings.ShowPointer,
                    RecordSystemAudio = settings.RecordSystemAudio,
                    MicrophoneDeviceId = micId,
                    MicrophoneDeviceName = micName
                };
                _log?.Info($"Starting recording: region=({region.X},{region.Y},{region.Width},{region.Height}) monitor={monitor.DisplayLabel} output={path} fps={options.Fps} format={format}");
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
                lock (_sync) { _active = rec; }
                _dispatcher.Invoke(() =>
                {
                    var bubble = new RecordingBubbleWindow(monitor, _log,
                        () => TogglePause(),
                        () => { _ = StopAsync(); },
                        () => Active != null && Active.IsPaused,
                        () => Active?.Elapsed ?? TimeSpan.Zero);
                    bubble.Show();
                    _bubble = bubble;
                    if (region != monitor.Bounds)
                    {
                        var frame = new RecordingFrameWindow(region, _log);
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

        async Task<bool> StopCoreAsync()
        {
            IRecorder rec;
            RecordingBubbleWindow bubble;
            RecordingFrameWindow frame;
            lock (_sync) { rec = _active; bubble = _bubble; frame = _frame; }
            try
            {
                if (bubble != null) bubble.SetStopping("保存中");
                RecordingResult result = await rec.StopAsync();
                CloseBubble(bubble);
                CloseFrame(frame);
                lock (_sync) { _active = null; _bubble = null; _frame = null; }
                _onSaved?.Invoke(result);
                return true;
            }
            catch (Exception ex)
            {
                _log?.Error("录屏保存失败", ex);
                CloseBubble(bubble);
                CloseFrame(frame);
                lock (_sync) { _active = null; _bubble = null; _frame = null; }
                _onFailed?.Invoke(ex);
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
