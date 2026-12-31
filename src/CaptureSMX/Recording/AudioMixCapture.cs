using System;
using System.Collections.Generic;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace CaptureSMX.Recording
{
    public sealed class AudioDeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsRender { get; set; }
    }

    public static class AudioDeviceService
    {
        public static List<AudioDeviceInfo> ListActive()
        {
            var result = new List<AudioDeviceInfo>();
            try
            {
                using var en = new MMDeviceEnumerator();
                foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                {
                    foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
                    {
                        try { result.Add(new AudioDeviceInfo { Id = d.ID, Name = d.FriendlyName, IsRender = flow == DataFlow.Render }); } catch { }
                    }
                }
            }
            catch { }
            return result;
        }
    }

    /// <summary>Captures WASAPI loopback and/or microphone, resamples to 48 kHz stereo float, mixes to PCM16.</summary>
    public sealed class AudioMixCapture : IDisposable
    {
        public const int SampleRate = 48000;
        public const int Channels = 2;
        public const int BytesPerFrame = 4;
        public const int FramesPerChunk = 960; // 20 ms
        public const int BytesPerChunk = FramesPerChunk * BytesPerFrame;

        sealed class SourceState
        {
            public readonly Queue<float> Frames = new();
            public double Phase;
            public float PrevL, PrevR;
            public bool HasPrev;
            public long TotalFrames;
        }

        readonly object _lock = new();
        readonly SourceState _sys = new();
        readonly SourceState _mic = new();
        readonly bool _useSys, _useMic;
        readonly float _micGain;
        readonly string _micDeviceId;
        WasapiLoopbackCapture _loop;
        NAudio.CoreAudioApi.WasapiCapture _micCapture;
        WaveFormat _sysFmt, _micFmt;
        MMDevice _renderDev, _micDev;
        bool _started;
        bool _firstWaitDone;
        long _lastDataTick;
        public long SystemFrames { get { lock (_lock) return _sys.TotalFrames; } }
        public long MicFrames { get { lock (_lock) return _mic.TotalFrames; } }

        public void ClearBufferedAudio()
        {
            lock (_lock)
            {
                _sys.Frames.Clear();
                _mic.Frames.Clear();
                Monitor.PulseAll(_lock);
            }
        }

        public AudioMixCapture(bool useSystem, string micDeviceId, float micGain = 1.0f)
        {
            _useSys = useSystem;
            _useMic = !string.IsNullOrWhiteSpace(micDeviceId);
            _micDeviceId = micDeviceId;
            _micGain = micGain;
        }

        public void Start()
        {
            if (_started) return;
            _started = true;
            var en = new MMDeviceEnumerator();
            try
            {
                lock (_lock) { _firstWaitDone = false; _lastDataTick = 0; }
                if (_useSys)
                {
                    _renderDev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    if (_renderDev.State != DeviceState.Active) throw new InvalidOperationException("默认播放设备未激活，无法录制系统声音。");
                    _loop = new WasapiLoopbackCapture(_renderDev);
                    _sysFmt = _loop.WaveFormat;
                    _loop.DataAvailable += (s, e) => { if (e.BytesRecorded > 0) AddSamples(_sys, e.Buffer, e.BytesRecorded, _sysFmt); };
                    _loop.StartRecording();
                }
                if (_useMic)
                {
                    _micDev = en.GetDevice(_micDeviceId);
                    if (_micDev == null) throw new InvalidOperationException("找不到所选麦克风设备，请在设置中重新选择。");
                    if (_micDev.State != DeviceState.Active) throw new InvalidOperationException($"麦克风“{_micDev.FriendlyName}”当前不可用（{_micDev.State}）。");
                    _micCapture = new NAudio.CoreAudioApi.WasapiCapture(_micDev);
                    _micFmt = _micCapture.WaveFormat;
                    _micCapture.DataAvailable += (s, e) => { if (e.BytesRecorded > 0) AddSamples(_mic, e.Buffer, e.BytesRecorded, _micFmt); };
                    _micCapture.StartRecording();
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        void AddSamples(SourceState st, byte[] buffer, int bytes, WaveFormat fmt)
        {
            try
            {
                int ch = Math.Max(1, fmt.Channels);
                int bps = fmt.BitsPerSample / 8;
                if (bps < 1) return;
                int frameBytes = ch * bps;
                int frames = bytes / frameBytes;
                if (frames <= 0) return;
                bool isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat;
                double step = (double)fmt.SampleRate / SampleRate;
                var output = new List<float>((int)(frames / step) * 2 + 8);
                for (int i = 0; i < frames; i++)
                {
                    int off = i * frameBytes;
                    float l = ReadSample(buffer, off, bps, isFloat);
                    float r = ch >= 2 ? ReadSample(buffer, off + bps, bps, isFloat) : l;
                    if (float.IsNaN(l) || float.IsInfinity(l)) l = 0;
                    if (float.IsNaN(r) || float.IsInfinity(r)) r = 0;
                    if (!st.HasPrev)
                    {
                        st.PrevL = l; st.PrevR = r; st.HasPrev = true; st.Phase = 0;
                        continue;
                    }
                    int guard = 0;
                    while (st.Phase < 1.0 && guard++ < 64)
                    {
                        float t = (float)st.Phase;
                        output.Add(st.PrevL * (1 - t) + l * t);
                        output.Add(st.PrevR * (1 - t) + r * t);
                        st.Phase += step;
                    }
                    st.Phase -= 1.0;
                    if (st.Phase < 0) st.Phase = 0;
                    st.PrevL = l; st.PrevR = r;
                }
                if (output.Count == 0) return;
                lock (_lock)
                {
                    long maxFrames = SampleRate * 4L;
                    long current = st.Frames.Count / 2;
                    if (current > maxFrames)
                    {
                        int drop = (int)((current - maxFrames) * 2);
                        for (int i = 0; i < drop && st.Frames.Count > 0; i++) st.Frames.Dequeue();
                    }
                    foreach (var f in output) st.Frames.Enqueue(f);
                    st.TotalFrames += output.Count / 2;
                    _lastDataTick = Environment.TickCount64;
                    Monitor.PulseAll(_lock);
                }
            }
            catch { }
        }

        static float ReadSample(byte[] b, int off, int bps, bool isFloat)
        {
            return bps switch
            {
                4 when isFloat => BitConverter.ToSingle(b, off),
                4 => BitConverter.ToInt32(b, off) / 2147483648f,
                3 => (b[off] | (b[off + 1] << 8) | ((sbyte)b[off + 2] << 16)) / 8388608f,
                2 => BitConverter.ToInt16(b, off) / 32768f,
                1 => (b[off] - 128) / 128f,
                _ => 0f
            };
        }

        long AvailableFramesLocked()
        {
            long s = _useSys ? _sys.Frames.Count / 2 : long.MaxValue;
            long m = _useMic ? _mic.Frames.Count / 2 : long.MaxValue;
            long min = Math.Min(s, m);
            return min == long.MaxValue ? 0 : min;
        }

        /// <summary>Returns the next PCM16 chunk, or null when stopped and drained.</summary>
        public byte[] ReadChunk(bool stopping, out int frames)
        {
            const int chunkFrames = FramesPerChunk;
            frames = chunkFrames;
            var outBytes = new byte[BytesPerChunk];
            lock (_lock)
            {
                // Wait briefly for the very first WASAPI buffer so real audio lines up with t=0, but never
                // stall the whole audio stream for seconds when nothing is playing (silent desktop):
                // after a short grace period emit timestamped 20 ms silence chunks instead.
                bool anyData = (!_useSys || _sys.TotalFrames > 0) && (!_useMic || _mic.TotalFrames > 0);
                long now = Environment.TickCount64;
                long deadline;
                if (!anyData && !_firstWaitDone)
                {
                    deadline = now + 300;
                }
                else if (anyData && (now - _lastDataTick) < 400)
                {
                    deadline = now + 120;
                }
                else
                {
                    // Silent desktop / loopback stopped delivering: hand back a 20 ms silence chunk
                    // immediately. Realtime pacing is done by ScreenRecorder's async audio delivery.
                    deadline = now;
                }
                while (AvailableFramesLocked() < chunkFrames && !stopping)
                {
                    int wait = (int)(deadline - Environment.TickCount64);
                    if (wait <= 0) break;
                    Monitor.Wait(_lock, wait);
                }
                if (!anyData && !_firstWaitDone) _firstWaitDone = true;
                long avail = AvailableFramesLocked();
                int take;
                if (stopping)
                {
                    if (avail <= 0) return null;
                    take = (int)Math.Min(chunkFrames, avail);
                }
                else
                {
                    if (avail == 0) return outBytes;
                    take = chunkFrames;
                }
                for (int i = 0; i < take; i++)
                {
                    float l = 0, r = 0;
                    if (_useSys && _sys.Frames.Count >= 2) { l += _sys.Frames.Dequeue(); r += _sys.Frames.Dequeue(); }
                    if (_useMic && _mic.Frames.Count >= 2) { float ml = _mic.Frames.Dequeue(), mr = _mic.Frames.Dequeue(); l += ml * _micGain; r += mr * _micGain; }
                    l = Math.Clamp(l, -1f, 1f);
                    r = Math.Clamp(r, -1f, 1f);
                    short sl = (short)Math.Round(l * 32767f), sr = (short)Math.Round(r * 32767f);
                    outBytes[i * 4] = (byte)sl; outBytes[i * 4 + 1] = (byte)(sl >> 8);
                    outBytes[i * 4 + 2] = (byte)sr; outBytes[i * 4 + 3] = (byte)(sr >> 8);
                }
                frames = take;
                if (take < chunkFrames) Array.Resize(ref outBytes, take * 4);
                return outBytes;
            }
        }

        public void Dispose()
        {
            try { _loop?.StopRecording(); } catch { }
            try { _micCapture?.StopRecording(); } catch { }
            try { _loop?.Dispose(); } catch { }
            try { _micCapture?.Dispose(); } catch { }
            _loop = null; _micCapture = null;
            try { _renderDev?.Dispose(); } catch { }
            try { _micDev?.Dispose(); } catch { }
        }
    }
}
