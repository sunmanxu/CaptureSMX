using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CaptureSMX.Services;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Security.Cryptography;
using Windows.Storage;
using Windows.Storage.Streams;
using WinRT;

namespace CaptureSMX.Recording
{
    public sealed class RecordingException : Exception
    {
        public int HResultCode { get; }
        public RecordingException(string message, int hresult = 0, Exception inner = null) : base(message, inner)
        {
            HResultCode = hresult != 0 ? hresult : (inner?.HResult ?? 0);
            if (HResultCode != 0) HResult = HResultCode;
        }
    }

    /// <summary>
    /// WGC (Windows.Graphics.Capture) + MediaTranscoder / Media Foundation H.264 + AAC recorder.
    /// Hardware acceleration is attempted first; if prepare fails, the built-in Media Foundation
    /// software H.264 encoder is used as fallback and the real HRESULT is logged.
    /// </summary>
    public sealed class ScreenRecorder : IRecorder
    {
        static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
        const int MaxRing = 6;

        readonly RecordingOptions _options;
        readonly Logger _log;
        readonly int _srcW, _srcH, _outW, _outH;
        volatile int _cropX, _cropY;
        public string EncoderLabel => UsedSoftwareFallback ? "软件编码" : "硬件编码";

        /// <summary>录制中移动录制框（尺寸不变）：更新裁剪原点，后续帧立即从新位置取景。</summary>
        public bool UpdateRegionOrigin(int cropX, int cropY)
        {
            cropX = Math.Clamp(cropX, 0, Math.Max(0, _srcW - _outW));
            cropY = Math.Clamp(cropY, 0, Math.Max(0, _srcH - _outH));
            if (cropX == _cropX && cropY == _cropY) return false;
            _cropX = cropX; _cropY = cropY;
            _log?.Info("Recorder region moved: crop=({_cropX},{_cropY},{_outW},{_outH})");
            return true;
        }

        double QualityFactor => string.Equals(_options.RecordQuality, "high", StringComparison.OrdinalIgnoreCase) ? 1.6
            : string.Equals(_options.RecordQuality, "low", StringComparison.OrdinalIgnoreCase) ? 0.45 : 1.0;
        readonly bool _useAudio;
        uint _bitrate;

        ID3D11Device _device;
        ID3D11DeviceContext _ctx;
        IDirect3DDevice _winrtDevice;
        GraphicsCaptureItem _item;
        Direct3D11CaptureFramePool _pool;
        GraphicsCaptureSession _session;
        ID3D11Texture2D _srcTex;
        ID3D11Texture2D[] _outTex = new ID3D11Texture2D[MaxRing];

        AudioStreamDescriptor _audioDesc;
        MediaEncodingProfile _profile;
        MediaStreamSource _activeSource;
        MediaTranscoder _activeTranscoder;
        PrepareTranscodeResult _prepared;
        IRandomAccessStream _stream;
        IAsyncActionWithProgress<double> _transcodeOp;
        Task _transcodeTask;
        AudioMixCapture _mix;

        readonly object _lock = new();
        readonly SemaphoreSlim _audioGate = new(1, 1);
        TimeSpan _firstTs, _latestTs, _lastMappedTs, _audioNextTs;
        long _version;
        bool _stop, _audioEnded, _stopCalled;
        bool _paused, _resumePending;
        long _timelineOffsetTicks;
        TimeSpan _pausedTotal;
        DateTime _pausedSinceUtc;
        int _slot, _frames, _audioChunks, _videoSamples, _audioPadChunks;
        int _lastProgressDecile = -1;
        DateTime _startedUtc;
        string _hardwareError;
        int _hardwareHResult;
        double _lastVideoSec, _lastAudioSec, _elapsedAtStop;

        public bool UsedSoftwareFallback { get; private set; }
        public bool IsTranscoding { get; private set; }
        public Exception Failure { get; private set; }
        public int ActualFps { get; private set; }
        public string Notes { get; private set; } = "";
        public string OutputPath => _options.OutputPath;
        public bool IsPaused { get { lock (_lock) return _paused; } }
        public TimeSpan Elapsed
        {
            get
            {
                lock (_lock)
                {
                    if (_startedUtc == default) return TimeSpan.Zero;
                    var end = _pausedSinceUtc != default ? _pausedSinceUtc : DateTime.UtcNow;
                    var active = end - _startedUtc - _pausedTotal;
                    return active < TimeSpan.Zero ? TimeSpan.Zero : active;
                }
            }
        }
        public int FramesCaptured { get { lock (_lock) return _frames; } }

        public bool Pause()
        {
            lock (_lock)
            {
                if (_stop || _paused) return false;
                _paused = true;
                _pausedSinceUtc = DateTime.UtcNow;
                _log?.Info($"Recording paused: elapsed={Elapsed.TotalSeconds:F1}s");
                Monitor.PulseAll(_lock);
            }
            try { _mix?.ClearBufferedAudio(); } catch { }
            return true;
        }

        public bool Resume()
        {
            lock (_lock)
            {
                if (_stop || !_paused) return false;
                if (_pausedSinceUtc != default) _pausedTotal += DateTime.UtcNow - _pausedSinceUtc;
                _pausedSinceUtc = default;
                _paused = false;
                _resumePending = true;
                _log?.Info($"Recording resumed: elapsed={Elapsed.TotalSeconds:F1}s paused={_pausedTotal.TotalSeconds:F1}s");
                Monitor.PulseAll(_lock);
            }
            try { _mix?.ClearBufferedAudio(); } catch { }
            return true;
        }

        public bool TogglePause() { lock (_lock) { return _paused ? Resume() : Pause(); } }

        public ScreenRecorder(RecordingOptions options, Logger log)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _log = log;
            ActualFps = options?.Fps ?? 30;
            if (options.Monitor == null) throw new InvalidOperationException("未指定录制显示器。");
            if (options.Fps != 15 && options.Fps != 30 && options.Fps != 60) throw new InvalidOperationException("帧率只能是 15 / 30 / 60。");
            _useAudio = options.RecordSystemAudio || !string.IsNullOrWhiteSpace(options.MicrophoneDeviceId);

            _item = CreateItemForMonitor(options.Monitor.Handle);
            _srcW = _item.Size.Width;
            _srcH = _item.Size.Height;
            if (_srcW <= 0 || _srcH <= 0) throw new InvalidOperationException("WGC 返回的显示器尺寸无效。");

            _cropX = options.Region.X - options.Monitor.Bounds.X;
            _cropY = options.Region.Y - options.Monitor.Bounds.Y;
            _outW = Math.Min(options.Region.Width, _srcW - Math.Max(0, _cropX)) & ~1;
            _outH = Math.Min(options.Region.Height, _srcH - Math.Max(0, _cropY)) & ~1;
            if (_cropX < 0 || _cropY < 0 || _outW < 16 || _outH < 16)
                throw new InvalidOperationException($"录制区域无效：选区 {options.Region.Width}×{options.Region.Height}，裁剪 ({_cropX},{_cropY})，输出 {_outW}×{_outH}。");

            // D3D11 device used only to copy/crop WGC frames. Encoding is done by MediaTranscoder.
            try
            {
                _device = D3D11.D3D11CreateDevice(DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                    new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0 });
                _ctx = _device.ImmediateContext;
                using var dxgi = _device.QueryInterface<IDXGIDevice>();
                Marshal.ThrowExceptionForHR(Native.CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out IntPtr pDev));
                try { _winrtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(pDev); }
                finally { Marshal.Release(pDev); }
            }
            catch (Exception ex)
            {
                _log?.Error("创建 Direct3D11 设备失败", ex);
                throw new RecordingException("创建 Direct3D11 设备失败：" + ex.Message, ex.HResult, ex);
            }

            _srcTex = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)_srcW, Height = (uint)_srcH, MipLevels = 1, ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource, CPUAccessFlags = CpuAccessFlags.None,
                MiscFlags = ResourceOptionFlags.None
            });
            for (int i = 0; i < _outTex.Length; i++)
            {
                _outTex[i] = _device.CreateTexture2D(new Texture2DDescription
                {
                    Width = (uint)_outW, Height = (uint)_outH, MipLevels = 1, ArraySize = 1,
                    Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                    Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget, CPUAccessFlags = CpuAccessFlags.None,
                    MiscFlags = ResourceOptionFlags.None
                });
            }

            _bitrate = (uint)Math.Clamp((long)(_outW * _outH * options.Fps / 10 * QualityFactor), (long)(4_000_000 * QualityFactor), (long)(40_000_000 * QualityFactor));
            _profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Auto);
            _profile.Video.Subtype = "H264";
            _profile.Video.Width = (uint)_outW;
            _profile.Video.Height = (uint)_outH;
            _profile.Video.Bitrate = _bitrate;
            _profile.Video.FrameRate.Numerator = (uint)options.Fps;
            _profile.Video.FrameRate.Denominator = 1;
            _profile.Video.PixelAspectRatio.Numerator = 1;
            _profile.Video.PixelAspectRatio.Denominator = 1;
            if (_useAudio)
            {
                _profile.Audio = AudioEncodingProperties.CreateAac(AudioMixCapture.SampleRate, AudioMixCapture.Channels, 192000);
            }

            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_winrtDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, _item.Size);
            _pool.FrameArrived += OnFrame;
            _session = _pool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = options.IncludeCursor;
            try { _session.IsBorderRequired = false; } catch { }

            _log?.Info($"Recorder ready: monitor={options.Monitor.DeviceName} item={_srcW}x{_srcH} region=({_cropX},{_cropY},{_outW},{_outH}) fps={options.Fps} cursor={options.IncludeCursor} bitrate={_bitrate} audio={_useAudio} sys={options.RecordSystemAudio} mic={(string.IsNullOrWhiteSpace(options.MicrophoneDeviceId) ? "off" : options.MicrophoneDeviceName)}");
        }

        static GraphicsCaptureItem CreateItemForMonitor(IntPtr hmon)
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new InvalidOperationException("当前系统不支持 Windows.Graphics.Capture。");
            if (hmon == IntPtr.Zero) throw new InvalidOperationException("显示器句柄为空。");
            Guid iidInterop = IID_IGraphicsCaptureItemInterop;
            string cls = "Windows.Graphics.Capture.GraphicsCaptureItem";
            Marshal.ThrowExceptionForHR(Native.WindowsCreateString(cls, cls.Length, out IntPtr hstr));
            IntPtr factory;
            try { Marshal.ThrowExceptionForHR(Native.RoGetActivationFactory(hstr, ref iidInterop, out factory)); }
            finally { Native.WindowsDeleteString(hstr); }
            try
            {
                var interop = (IGraphicsCaptureItemInterop)Marshal.GetObjectForIUnknown(factory);
                Guid iidItem = IID_IGraphicsCaptureItem;
                Marshal.ThrowExceptionForHR(interop.CreateForMonitor(hmon, ref iidItem, out IntPtr pItem));
                try { return MarshalInspectable<GraphicsCaptureItem>.FromAbi(pItem); }
                finally { Marshal.Release(pItem); }
            }
            finally { Marshal.Release(factory); }
        }

        MediaStreamSource CreateSource()
        {
            // MediaStreamDescriptor instances are tied to a single MediaStreamSource, so build fresh ones for every attempt.
            var videoDesc = new VideoStreamDescriptor(VideoEncodingProperties.CreateUncompressed("BGRA8", (uint)_outW, (uint)_outH))
            {
                Name = "Video",
                Label = "Video"
            };
            var src = new MediaStreamSource(videoDesc) { BufferTime = TimeSpan.Zero };
            if (_useAudio)
            {
                _audioDesc = new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(AudioMixCapture.SampleRate, AudioMixCapture.Channels, 16))
                {
                    Name = "Audio",
                    Label = "Audio"
                };
                src.AddStreamDescriptor(_audioDesc);
            }
            src.Starting += OnStarting;
            src.SampleRequested += OnSample;
            src.Closed += OnSourceClosed;
            return src;
        }

        sealed class PrepareAttempt
        {
            public bool Success;
            public bool Hardware;
            public int HResult;
            public string Detail;
        }

        async Task<PrepareAttempt> TryPrepareAsync(bool hardware)
        {
            var att = new PrepareAttempt { Hardware = hardware };
            try
            {
                if (File.Exists(_options.OutputPath)) File.Delete(_options.OutputPath);
                string dir = Path.GetDirectoryName(_options.OutputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                _stream = await FileRandomAccessStream.OpenAsync(_options.OutputPath, FileAccessMode.ReadWrite, StorageOpenOptions.None, FileOpenDisposition.CreateNew);
                _activeSource = CreateSource();
                _activeTranscoder = new MediaTranscoder { HardwareAccelerationEnabled = hardware, AlwaysReencode = true };
                _prepared = await _activeTranscoder.PrepareMediaStreamSourceTranscodeAsync(_activeSource, _stream, _profile);
                if (!_prepared.CanTranscode)
                {
                    att.HResult = (int)_prepared.FailureReason;
                    att.Detail = $"{_prepared.FailureReason} (HRESULT=0x{att.HResult:X8})";
                    _log?.Warn($"MediaTranscoder prepare failed (hardware={hardware}): {att.Detail}");
                    DisposeAttempt();
                    return att;
                }
                att.Success = true;
                _log?.Info($"MediaTranscoder prepared: hardware={hardware}, fallback={!hardware}, video=H264 {_outW}x{_outH}@{_options.Fps} {_bitrate}bps, audio={(_useAudio ? "AAC 48kHz stereo 192k" : "off")}");
                return att;
            }
            catch (Exception ex)
            {
                att.HResult = ex.HResult;
                att.Detail = $"HRESULT=0x{ex.HResult:X8} {ex.Message}";
                _log?.Error($"MediaTranscoder prepare exception (hardware={hardware})", ex);
                DisposeAttempt();
                return att;
            }
        }

        void DisposeAttempt()
        {
            try { _stream?.Dispose(); } catch { }
            _stream = null;
            _activeSource = null;
            _activeTranscoder = null;
            _prepared = null;
            _transcodeOp = null;
        }

        public async Task StartAsync()
        {
            if (_transcodeTask != null) throw new InvalidOperationException("录屏已经启动。");
            try
            {
                PrepareAttempt att = null;
                bool hardwareWorked = false;
                // Hardware first (unless a previous attempt in this process already proved it unusable).
                if (HardwareProbe.KnownUnavailable)
                {
                    _hardwareHResult = HardwareProbe.LastHResult;
                    _hardwareError = HardwareProbe.LastError;
                    _log?.Warn($"MediaTranscoder 硬件编码此前已确认不可用，直接使用软件 H.264 回退（原 HRESULT=0x{_hardwareHResult:X8}）。");
                }
                else
                {
                    att = await TryPrepareAsync(true);
                    if (att.Success)
                    {
                        hardwareWorked = true;
                        HardwareProbe.KnownAvailable = true;
                    }
                    else
                    {
                        _hardwareHResult = att.HResult;
                        _hardwareError = att.Detail;
                        HardwareProbe.KnownUnavailable = true;
                        HardwareProbe.LastHResult = att.HResult;
                        HardwareProbe.LastError = att.Detail;
                        _log?.Warn($"H.264 硬件编码不可用，回退到 Windows 自带 Media Foundation 软件 H.264 编码器。硬件 HRESULT=0x{att.HResult:X8} ({att.Detail})");
                    }
                }

                if (!hardwareWorked)
                {
                    // The inbox Media Foundation software H.264 encoder cannot sustain 4K at 30/60 fps on every machine.
                    // Downshift the profile fps for very high pixel rates so the output timeline still matches wall-clock time.
                    int effectiveFps = _options.Fps;
                    while (effectiveFps > 15 && (long)_outW * _outH * effectiveFps > 180_000_000L)
                        effectiveFps = effectiveFps == 60 ? 30 : 15;
                    if (effectiveFps != _options.Fps)
                    {
                        ActualFps = effectiveFps;
                        _bitrate = (uint)Math.Clamp((long)(_outW * _outH * effectiveFps / 10 * QualityFactor), (long)(4_000_000 * QualityFactor), (long)(40_000_000 * QualityFactor));
                        _profile.Video.FrameRate.Numerator = (uint)effectiveFps;
                        _profile.Video.FrameRate.Denominator = 1;
                        _profile.Video.Bitrate = _bitrate;
                        Notes = $"软件编码在 {_outW}×{_outH} 下无法稳定跑满 {_options.Fps} FPS，已自动按 {effectiveFps} FPS 录制以保证成片时长完整。";
                        _log?.Warn(Notes);
                    }
                    att = await TryPrepareAsync(false);
                    if (!att.Success)
                    {
                        string msg = $"无法初始化 H.264 编码器。硬件尝试：0x{_hardwareHResult:X8} {_hardwareError}；软件回退：0x{att.HResult:X8} {att.Detail}";
                        throw new RecordingException(msg, att.HResult);
                    }
                    UsedSoftwareFallback = true;
                }

                _session.StartCapture();
                lock (_lock)
                {
                    long end = Environment.TickCount64 + 5000;
                    while (_version == 0 && Environment.TickCount64 < end) Monitor.Wait(_lock, 20);
                    if (_version == 0) throw new TimeoutException("Windows.Graphics.Capture 未在 5 秒内产生首帧。");
                    _audioNextTs = _firstTs;
                }
                if (_useAudio)
                {
                    _mix = new AudioMixCapture(_options.RecordSystemAudio, _options.MicrophoneDeviceId, (float)Math.Clamp(_options.MicrophoneGain <= 0 ? 0.0 : _options.MicrophoneGain, 0.0, 2.0));
                    _mix.Start();
                    _log?.Info($"Audio capture started: system={_options.RecordSystemAudio}, microphone={(string.IsNullOrWhiteSpace(_options.MicrophoneDeviceId) ? "disabled" : _options.MicrophoneDeviceName)}");
                }
                _startedUtc = DateTime.UtcNow;
                _transcodeOp = _prepared.TranscodeAsync();
                _transcodeOp.Progress = (info, progress) =>
                {
                    int decile = (int)(progress / 10);
                    if (decile > _lastProgressDecile)
                    {
                        _lastProgressDecile = decile;
                        _log?.Info($"Transcode progress: {progress:F0}% elapsed={Elapsed.TotalSeconds:F1}s frames={FramesCaptured}");
                    }
                };
                _transcodeTask = RunTranscodeAsync(_transcodeOp);
            }
            catch (Exception ex)
            {
                _log?.Error("启动录屏失败", ex);
                Cleanup();
                throw;
            }
        }

        async Task RunTranscodeAsync(IAsyncActionWithProgress<double> op)
        {
            IsTranscoding = true;
            try
            {
                await op;
                _log?.Info($"Transcode completed: frames={FramesCaptured} audioChunks={_audioChunks} elapsed={Elapsed.TotalSeconds:F1}s");
            }
            catch (Exception ex)
            {
                Failure = ex;
                _log?.Error("MediaTranscoder 转码失败", ex);
            }
            finally
            {
                IsTranscoding = false;
            }
        }

        void OnFrame(Direct3D11CaptureFramePool sender, object args)
        {
            try
            {
                using var frame = sender.TryGetNextFrame();
                if (frame == null) return;
                bool skipping;
                lock (_lock) skipping = _stop || _paused;
                if (skipping) return;
                var access = frame.Surface.As<IDxgiInterfaceAccess>();
                Guid iid = IID_ID3D11Texture2D;
                Marshal.ThrowExceptionForHR(access.GetInterface(ref iid, out IntPtr pTex));
                using var tex = new ID3D11Texture2D(pTex);
                lock (_lock)
                {
                    if (_stop || _paused) return;
                    var rawTs = frame.SystemRelativeTime;
                    if (_resumePending)
                    {
                        // Resume the output timeline where it paused: map this first post-pause frame
                        // one frame after the last active frame so the paused interval is omitted.
                        long frameStep = (long)(TimeSpan.TicksPerSecond / (double)Math.Max(1, ActualFps));
                        _timelineOffsetTicks = rawTs.Ticks - (_lastMappedTs.Ticks + frameStep);
                        _resumePending = false;
                        _log?.Info($"Recording timeline resumed: shift={TimeSpan.FromTicks(_timelineOffsetTicks).TotalSeconds:F2}s");
                    }
                    var mapped = TimeSpan.FromTicks(rawTs.Ticks - _timelineOffsetTicks);
                    if (_version > 0 && mapped < _lastMappedTs) mapped = _lastMappedTs;
                    _ctx.CopySubresourceRegion(_srcTex, 0, 0, 0, 0, tex, 0, null);
                    _lastMappedTs = mapped;
                    _latestTs = mapped;
                    if (_version == 0) _firstTs = mapped;
                    _version++;
                    _frames++;
                    Monitor.PulseAll(_lock);
                }
            }
            catch (Exception ex)
            {
                if (Failure == null) Failure = ex;
                _log?.Error("WGC 帧回调异常", ex);
            }
        }

        void OnStarting(MediaStreamSource sender, MediaStreamSourceStartingEventArgs args)
        {
            lock (_lock)
            {
                long end = Environment.TickCount64 + 5000;
                while (_version == 0 && Environment.TickCount64 < end) Monitor.Wait(_lock, 20);
                if (_version == 0) throw new TimeoutException("等待 WGC 首帧超时，无法开始编码。");
                args.Request.SetActualStartPosition(_firstTs);
                _audioNextTs = _firstTs;
                _log?.Info($"MediaStreamSource starting: firstTs={_firstTs}");
                Monitor.PulseAll(_lock);
            }
        }

        void OnSourceClosed(MediaStreamSource sender, MediaStreamSourceClosedEventArgs args)
        {
            _log?.Info("MediaStreamSource closed: " + args.Request.Reason);
        }

        async Task HandleAudioAsync(MediaStreamSourceSampleRequest req)
        {
            MediaStreamSourceSampleRequestDeferral deferral = null;
            try { deferral = req.GetDeferral(); } catch { deferral = null; }
            try
            {
                await _audioGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (_audioEnded) { req.Sample = null; return; }
                    var mix = _mix;
                    if (mix == null) { _audioEnded = true; req.Sample = null; return; }
                    // Pause-aware, realtime-paced audio delivery done asynchronously through the WinRT
                    // sample-request deferral so silent WASAPI waiting never blocks video sample requests.
                    while (!_stop)
                    {
                        double ahead;
                        bool pausedNow;
                        lock (_lock)
                        {
                            pausedNow = _paused;
                            ahead = (_audioNextTs - _firstTs).TotalSeconds - Elapsed.TotalSeconds;
                        }
                        if (pausedNow) { await Task.Delay(30).ConfigureAwait(false); continue; }
                        if (ahead <= 0.05) break;
                        await Task.Delay((int)Math.Min(50, Math.Max(5, ahead * 1000))).ConfigureAwait(false);
                    }
                    if (_stop && _audioEnded) { req.Sample = null; return; }
                    byte[] pcm = mix.ReadChunk(_stop, out int frames);
                    if (pcm == null || frames <= 0)
                    {
                        // If loopback/mic started late or could not fill the tail, pad silence so the AAC track
                        // reaches the same timeline end as the video track instead of ending early.
                        double target = _lastVideoSec;
                        double cur = (_audioNextTs - _firstTs).TotalSeconds;
                        if (_stop && target > cur + 0.02)
                        {
                            int padFrames = (int)Math.Min(AudioMixCapture.FramesPerChunk, Math.Ceiling((target - cur) * AudioMixCapture.SampleRate));
                            if (padFrames > 0)
                            {
                                pcm = new byte[padFrames * AudioMixCapture.BytesPerFrame];
                                frames = padFrames;
                                _audioPadChunks++;
                                if (_audioPadChunks == 1 || _audioPadChunks % 25 == 0)
                                    _log?.Info($"Audio tail padded with silence: {padFrames} frames (audio={cur:F2}s video={target:F2}s, padChunks={_audioPadChunks})");
                            }
                        }
                        if (pcm == null || frames <= 0)
                        {
                            _audioEnded = true;
                            req.Sample = null;
                            _log?.Info($"Audio stream ended: chunks={_audioChunks}");
                            return;
                        }
                    }
                    IBuffer buf = CryptographicBuffer.CreateFromByteArray(pcm);
                    TimeSpan dur = TimeSpan.FromTicks((long)(TimeSpan.TicksPerSecond * frames / (double)AudioMixCapture.SampleRate));
                    var sample = MediaStreamSample.CreateFromBuffer(buf, _audioNextTs);
                    sample.Duration = dur;
                    req.Sample = sample;
                    _audioNextTs += dur;
                    _audioChunks++;
                    double relAudio = (_audioNextTs - _firstTs).TotalSeconds;
                    if (relAudio > _lastAudioSec) _lastAudioSec = relAudio;
                    if (_audioChunks <= 3 || _audioChunks % 100 == 0)
                        _log?.Info($"Audio chunk={_audioChunks} frames={frames} sysFrames={mix.SystemFrames} micFrames={mix.MicFrames}");
                }
                finally
                {
                    try { _audioGate.Release(); } catch { }
                }
            }
            catch (Exception ex)
            {
                Failure ??= ex;
                _log?.Error("Audio sample request failed", ex);
                try { req.Sample = null; } catch { }
            }
            finally
            {
                if (deferral != null) { try { deferral.Complete(); } catch { } }
            }
        }

        void OnSample(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
        {
            try
            {
                if (_useAudio && args.Request.StreamDescriptor is AudioStreamDescriptor)
                {
                    _ = HandleAudioAsync(args.Request);
                    return;
                }
                if (_stop)
                {
                    args.Request.Sample = null;
                    return;
                }
                IDirect3DSurface surface;
                TimeSpan ts;
                lock (_lock)
                {
                    while (true)
                    {
                        if (_stop) { args.Request.Sample = null; return; }
                        if (_paused) { Monitor.Wait(_lock, 50); continue; }
                        long seen = _version;
                        long end = Environment.TickCount64 + 2500;
                        while (_version == seen && !_stop && !_paused && Environment.TickCount64 < end) Monitor.Wait(_lock, 20);
                        if (_stop) { args.Request.Sample = null; return; }
                        if (_paused) continue;
                        if (_version == seen) { args.Request.Sample = null; return; }
                        int slot = _slot++ % _outTex.Length;
                        _ctx.CopySubresourceRegion(_outTex[slot], 0, 0, 0, 0, _srcTex, 0,
                            new Box(_cropX, _cropY, 0, _cropX + _outW, _cropY + _outH, 1));
                        _ctx.Flush();
                        using var dxgiSurface = _outTex[slot].QueryInterface<IDXGISurface>();
                        Marshal.ThrowExceptionForHR(Native.CreateDirect3D11SurfaceFromDXGISurface(dxgiSurface.NativePointer, out IntPtr pSurf));
                        try { surface = MarshalInterface<IDirect3DSurface>.FromAbi(pSurf); }
                        finally { Marshal.Release(pSurf); }
                        ts = _latestTs;
                        break;
                    }
                }
                args.Request.Sample = MediaStreamSample.CreateFromDirect3D11Surface(surface, ts);
                _videoSamples++;
                double relVideo = (ts - _firstTs).TotalSeconds;
                if (relVideo > _lastVideoSec) _lastVideoSec = relVideo;
            }
            catch (Exception ex)
            {
                if (Failure == null) Failure = ex;
                _log?.Error("MediaStreamSource 取样异常", ex);
                args.Request.Sample = null;
            }
        }

        public async Task<RecordingResult> StopAsync()
        {
            if (_stopCalled)
                throw new InvalidOperationException("StopAsync 已经调用。");
            _stopCalled = true;
            lock (_lock)
            {
                _elapsedAtStop = Elapsed.TotalSeconds;
                _stop = true;
                _paused = false;
                _resumePending = false;
                Monitor.PulseAll(_lock);
                _log?.Info($"Stop requested: frames={_frames} elapsed={_elapsedAtStop:F1}s");
            }
            // Stop audio capture first so its queue drains and the audio stream can end cleanly.
            // Keep WGC session/pool alive until MediaTranscoder finishes; disposing them while the
            // encoder still holds D3D surfaces can crash the Media Foundation pipeline.
            try { _mix?.Dispose(); } catch { }

            if (_transcodeTask != null)
            {
                var finished = await Task.WhenAny(_transcodeTask, Task.Delay(30000));
                if (finished != _transcodeTask)
                {
                    Failure ??= new TimeoutException("保存录屏超时（30 秒内 MediaTranscoder 未完成）。");
                    _log?.Error("StopAsync: transcode timed out");
                }
                else
                {
                    try { await _transcodeTask; } catch (Exception ex) { Failure ??= ex; }
                }
            }

            try { _stream?.Dispose(); } catch { }
            _stream = null;
            var failure = Failure;
            Cleanup();

            if (failure != null)
            {
                TryDelete(_options.OutputPath);
                string msg = $"录屏编码/保存失败：{failure.Message} (HRESULT=0x{failure.HResult:X8})";
                _log?.Error(msg, failure);
                throw new RecordingException(msg, failure.HResult, failure);
            }

            var fi = new FileInfo(_options.OutputPath);
            if (!fi.Exists || fi.Length < 1024)
            {
                string msg = $"录屏文件未生成或为空：{_options.OutputPath}";
                _log?.Error(msg);
                TryDelete(_options.OutputPath);
                throw new RecordingException(msg);
            }
            double timeline = Math.Max(_lastVideoSec, _lastAudioSec);
            if (timeline <= 0.05) timeline = _elapsedAtStop;
            string notes = Notes ?? "";
            if (timeline < _elapsedAtStop - 0.45)
            {
                string lag = $"编码速度不足：实际录制 {_elapsedAtStop:F1}s，成片时间轴 {timeline:F1}s。建议降低帧率或缩小录制区域。";
                notes = string.IsNullOrWhiteSpace(notes) ? lag : notes + " " + lag;
                _log?.Warn($"{lag} (wgcFrames={_frames}, deliveredVideoSamples={_videoSamples}, audioChunks={_audioChunks})");
            }
            var result = new RecordingResult
            {
                Path = _options.OutputPath,
                Duration = TimeSpan.FromSeconds(timeline),
                SizeBytes = fi.Length,
                UsedSoftwareFallback = UsedSoftwareFallback,
                FrameRate = ActualFps,
                RequestedFps = _options.Fps,
                Notes = notes
            };
            _log?.Info($"Recording saved: {result.Path} size={result.SizeBytes} timeline={timeline:F1}s elapsed={_elapsedAtStop:F1}s videoSamples={_videoSamples} lastVideo={_lastVideoSec:F2}s lastAudio={_lastAudioSec:F2}s wgcFrames={_frames} fps={ActualFps}/{_options.Fps} fallback={result.UsedSoftwareFallback} notes={notes}");
            return result;
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        void Cleanup()
        {
            try { _mix?.Dispose(); } catch { }
            _mix = null;
            try { if (_pool != null) _pool.FrameArrived -= OnFrame; } catch { }
            try { _session?.Dispose(); } catch { }
            try { _pool?.Dispose(); } catch { }
            _session = null; _pool = null;
            try { _activeSource = null; _activeTranscoder = null; _prepared = null; _activeSource = null; } catch { }
            try { _stream?.Dispose(); } catch { }
            _stream = null;
            if (_outTex != null)
            {
                foreach (var t in _outTex) { try { t?.Dispose(); } catch { } }
                _outTex = null;
            }
            try { _srcTex?.Dispose(); } catch { }
            _srcTex = null;
            try { _ctx?.Dispose(); } catch { }
            _ctx = null;
            try { _device?.Dispose(); } catch { }
            _device = null;
            _winrtDevice = null;
            _item = null;
        }

        public void Dispose() => Cleanup();

        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IGraphicsCaptureItemInterop
        {
            [PreserveSig] int CreateForWindow(IntPtr hwnd, ref Guid iid, out IntPtr item);
            [PreserveSig] int CreateForMonitor(IntPtr hmon, ref Guid iid, out IntPtr item);
        }

        [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDxgiInterfaceAccess
        {
            [PreserveSig] int GetInterface(ref Guid iid, out IntPtr ppv);
        }

        static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

        static class Native
        {
            [DllImport("d3d11.dll")]
            public static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

            [DllImport("d3d11.dll")]
            public static extern int CreateDirect3D11SurfaceFromDXGISurface(IntPtr dxgiSurface, out IntPtr graphicsSurface);

            [DllImport("combase.dll", CharSet = CharSet.Unicode)]
            public static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

            [DllImport("combase.dll")]
            public static extern int WindowsDeleteString(IntPtr hstring);

            [DllImport("combase.dll")]
            public static extern int RoGetActivationFactory(IntPtr hstring, ref Guid iid, out IntPtr factory);
        }
    }

    static class HardwareProbe
    {
        public static bool KnownUnavailable;
        public static bool KnownAvailable;
        public static int LastHResult;
        public static string LastError;
    }
}
