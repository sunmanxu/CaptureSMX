using System;
using System.Threading.Tasks;

namespace CaptureSMX.Recording
{
    /// <summary>Common surface for all recording backends (MP4 via MediaTranscoder, GIF, audio-only WAV).</summary>
    public interface IRecorder : IDisposable
    {
        bool IsPaused { get; }
        TimeSpan Elapsed { get; }
        string OutputPath { get; }
        bool TogglePause();
        Task StartAsync();
        Task<RecordingResult> StopAsync();
    }
}
