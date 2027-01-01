using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CaptureSMX.Services;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX.Recording
{
    /// <summary>
    /// Lightweight GIF recorder: grabs the selected region at a modest frame rate with GDI,
    /// downsizes very large regions (max width 800 px) and encodes a looping GIF on stop.
    /// Pause intervals are not sampled, so they don't appear in the GIF timeline.
    /// </summary>
    public sealed class GifRecorder : IRecorder
    {
        const int MaxWidth = 800;
        const int MaxFrames = 1200;
        readonly RecordingOptions _options;
        readonly Logger _log;
        readonly object _lock = new();
        readonly List<BitmapSource> _frames = new();
        readonly List<int> _delaysCs = new();
        readonly ManualResetEventSlim _stopEvent = new(false);
        readonly Stopwatch _activeClock = new();
        Task _loop;
        int _fps;
        bool _paused;
        bool _disposed;
        double _scale = 1.0;

        public bool IsPaused { get { lock (_lock) return _paused; } }
        public TimeSpan Elapsed { get { lock (_lock) return _activeClock.Elapsed; } }
        public string OutputPath => _options.OutputPath;

        public GifRecorder(RecordingOptions options, Logger log)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _log = log;
            _fps = Math.Clamp(options.Fps <= 0 ? 12 : options.Fps, 5, 15);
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
            if (_options.Region.Width < 8 || _options.Region.Height < 8)
                throw new InvalidOperationException("GIF 录制区域无效。");
            Directory.CreateDirectory(Path.GetDirectoryName(_options.OutputPath) ?? ".");
            _scale = _options.Region.Width > MaxWidth ? (double)MaxWidth / _options.Region.Width : 1.0;
            _activeClock.Start();
            _log?.Info($"GIF recorder starting: region=({_options.Region.X},{_options.Region.Y},{_options.Region.Width},{_options.Region.Height}) fps={_fps} scale={_scale:F2} output={_options.OutputPath}");
            _loop = Task.Run(CaptureLoop);
            return Task.CompletedTask;
        }

        void CaptureLoop()
        {
            int intervalMs = Math.Max(50, 1000 / _fps);
            var sw = Stopwatch.StartNew();
            while (!_stopEvent.IsSet)
            {
                if (!IsPaused)
                {
                    bool stop = false;
                    lock (_lock) { stop = _frames.Count >= MaxFrames; }
                    if (stop) break;
                    try
                    {
                        var frame = CaptureOne();
                        if (frame != null)
                        {
                            lock (_lock)
                            {
                                _frames.Add(frame);
                                _delaysCs.Add((int)Math.Round(1000.0 / _fps / 10.0));
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _log?.Warn("GIF 抓帧失败: " + ex.Message);
                    }
                }
                int wait = intervalMs - (int)(sw.ElapsedMilliseconds % intervalMs);
                _stopEvent.Wait(Math.Max(10, wait));
            }
        }

        BitmapSource CaptureOne()
        {
            var r = _options.Region;
            using var bmp = new Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(r.X, r.Y, 0, 0, new System.Drawing.Size(r.Width, r.Height), CopyPixelOperation.SourceCopy);
            IntPtr hbmp = bmp.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                if (_scale < 0.999)
                {
                    var tb = new TransformedBitmap(src, new ScaleTransform(_scale, _scale));
                    tb.Freeze();
                    return tb;
                }
                src.Freeze();
                return src;
            }
            finally { NativeGdi.DeleteObject(hbmp); }
        }

        public async Task<RecordingResult> StopAsync()
        {
            _stopEvent.Set();
            try { if (_loop != null) await _loop; } catch { }
            _activeClock.Stop();
            List<BitmapSource> frames;
            List<int> delays;
            lock (_lock)
            {
                frames = new List<BitmapSource>(_frames);
                delays = new List<int>(_delaysCs);
            }
            if (frames.Count == 0) throw new InvalidOperationException("GIF 没有捕获到任何画面。");
            var result = await Task.Run(() => EncodeGif(frames, delays));
            try { _frames.Clear(); } catch { }
            return result;
        }

        RecordingResult EncodeGif(List<BitmapSource> frames, List<int> delays)
        {
            var encoder = new GifBitmapEncoder();
            for (int i = 0; i < frames.Count; i++)
            {
                var meta = new BitmapMetadata("gif");
                meta.SetQuery("/grctlext/Delay", (ushort)Math.Max(2, delays[i]));
                encoder.Frames.Add(BitmapFrame.Create(frames[i], null, meta, null));
            }
            using (var fs = new FileStream(_options.OutputPath, FileMode.Create, FileAccess.Write, FileShare.None))
                encoder.Save(fs);
            var fi = new FileInfo(_options.OutputPath);
            _log?.Info($"GIF saved: {_options.OutputPath} frames={frames.Count} size={fi.Length} duration={frames.Count / (double)_fps:F1}s");
            return new RecordingResult
            {
                Path = _options.OutputPath,
                Duration = TimeSpan.FromSeconds(frames.Count / (double)_fps),
                SizeBytes = fi.Length,
                FrameRate = _fps,
                RequestedFps = _fps,
                Notes = frames.Count >= MaxFrames ? "达到 GIF 最大帧数上限，已自动结束" : ""
            };
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _stopEvent.Set(); } catch { }
            try { _stopEvent.Dispose(); } catch { }
        }
    }
}
