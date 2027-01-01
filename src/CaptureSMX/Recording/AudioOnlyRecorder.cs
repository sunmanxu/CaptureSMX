using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CaptureSMX.Services;

namespace CaptureSMX.Recording
{
    /// <summary>
    /// Audio-only recorder: writes system loopback + microphone mix (48 kHz / 16-bit / stereo PCM) into a WAV file.
    /// </summary>
    public sealed class AudioOnlyRecorder : IRecorder
    {
        readonly RecordingOptions _options;
        readonly Logger _log;
        readonly object _lock = new();
        readonly ManualResetEventSlim _stopEvent = new(false);
        readonly Stopwatch _activeClock = new();
        AudioMixCapture _mix;
        FileStream _fs;
        Task _loop;
        long _dataBytes;
        bool _paused;
        bool _disposed;

        public bool IsPaused { get { lock (_lock) return _paused; } }
        public TimeSpan Elapsed { get { lock (_lock) return _activeClock.Elapsed; } }
        public string OutputPath => _options.OutputPath;

        public AudioOnlyRecorder(RecordingOptions options, Logger log)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _log = log;
        }

        public bool TogglePause()
        {
            lock (_lock)
            {
                _paused = !_paused;
                if (_paused) _activeClock.Stop(); else _activeClock.Start();
                return _paused;
            }
        }

        public Task StartAsync()
        {
            if (string.IsNullOrWhiteSpace(_options.MicrophoneDeviceId) && !_options.RecordSystemAudio)
                throw new InvalidOperationException("仅音频录制需要启用系统声音或选择麦克风。");
            Directory.CreateDirectory(Path.GetDirectoryName(_options.OutputPath) ?? ".");
            _fs = new FileStream(_options.OutputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            WriteWavHeader(_fs, 0);
            _mix = new AudioMixCapture(_options.RecordSystemAudio, _options.MicrophoneDeviceId ?? "", (float)Math.Clamp(_options.MicrophoneGain <= 0 ? 0.0 : _options.MicrophoneGain, 0.0, 2.0));
            _mix.Start();
            _activeClock.Start();
            _log?.Info($"Audio-only recorder starting: output={_options.OutputPath} sys={_options.RecordSystemAudio} mic={(string.IsNullOrWhiteSpace(_options.MicrophoneDeviceId) ? "off" : _options.MicrophoneDeviceName)}");
            _loop = Task.Run(PumpLoop);
            return Task.CompletedTask;
        }

        static void WriteWavHeader(Stream s, long dataBytes)
        {
            using var bw = new BinaryWriter(s, System.Text.Encoding.ASCII, leaveOpen: true);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            bw.Write((uint)(36 + dataBytes));
            bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1); // PCM
            bw.Write((short)AudioMixCapture.Channels);
            bw.Write(AudioMixCapture.SampleRate);
            bw.Write(AudioMixCapture.SampleRate * AudioMixCapture.BytesPerFrame);
            bw.Write((short)AudioMixCapture.BytesPerFrame);
            bw.Write((short)16);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            bw.Write((uint)dataBytes);
        }

        void PumpLoop()
        {
            var sw = Stopwatch.StartNew();
            long emittedChunks = 0;
            while (!_stopEvent.IsSet)
            {
                byte[] data;
                int frames;
                try { data = _mix.ReadChunk(false, out frames); }
                catch (Exception ex) { _log?.Warn("音频读取失败: " + ex.Message); _stopEvent.Wait(20); continue; }
                if (data != null && data.Length > 0 && !IsPaused)
                {
                    lock (_lock)
                    {
                        try
                        {
                            _fs.Write(data, 0, data.Length);
                            _dataBytes += data.Length;
                        }
                        catch (Exception ex) { _log?.Warn("写入 WAV 失败: " + ex.Message); }
                    }
                }
                emittedChunks++;
                // 按真实时间节拍：每块 20 ms，若提前完成就补睡，若已落后就不再等待
                long targetMs = emittedChunks * 20;
                long ahead = targetMs - sw.ElapsedMilliseconds;
                if (ahead > 0) _stopEvent.Wait((int)Math.Min(ahead, 20));
            }
        }

        public async Task<RecordingResult> StopAsync()
        {
            _stopEvent.Set();
            try { if (_loop != null) await _loop; } catch { }
            _activeClock.Stop();
            lock (_lock)
            {
                try
                {
                    // 用静音补齐到实际录制时长（最多补 3 秒），保证音频时间轴与录屏气泡显示的时长一致
                    long expected = (long)Math.Round(_activeClock.Elapsed.TotalSeconds * AudioMixCapture.SampleRate) * AudioMixCapture.BytesPerFrame;
                    long pad = expected - _dataBytes;
                    if (pad > 0 && pad <= 3L * AudioMixCapture.SampleRate * AudioMixCapture.BytesPerFrame)
                    {
                        var zeros = new byte[Math.Min(pad, 65536)];
                        long left = pad;
                        while (left > 0)
                        {
                            int n = (int)Math.Min(left, zeros.Length);
                            _fs.Write(zeros, 0, n);
                            left -= n;
                        }
                        _dataBytes += pad;
                    }
                    _fs.Flush();
                    _fs.Seek(0, SeekOrigin.Begin);
                    WriteWavHeader(_fs, _dataBytes);
                    _fs.Flush();
                    _fs.Dispose();
                }
                catch { }
                _fs = null;
            }
            try { _mix?.Dispose(); } catch { }
            _mix = null;
            var fi = new FileInfo(_options.OutputPath);
            if (!fi.Exists || fi.Length <= 44) throw new InvalidOperationException("没有录到任何音频（系统声音与麦克风均无输出）。");
            double seconds = _dataBytes / (double)(AudioMixCapture.SampleRate * AudioMixCapture.BytesPerFrame);
            _log?.Info($"Audio-only saved: {_options.OutputPath} size={fi.Length} duration={seconds:F1}s");
            return new RecordingResult
            {
                Path = _options.OutputPath,
                Duration = TimeSpan.FromSeconds(seconds),
                SizeBytes = fi.Length,
                FrameRate = 0,
                RequestedFps = 0,
                Notes = "仅音频 WAV（48 kHz / 16-bit 立体声）"
            };
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _stopEvent.Set(); } catch { }
            try { _mix?.Dispose(); } catch { }
            try { _fs?.Dispose(); } catch { }
            try { _stopEvent.Dispose(); } catch { }
        }
    }
}
