using System;
using System.Collections.Generic;
using System.Drawing;

namespace CaptureSMX
{
    public sealed class AppSettings
    {
        public string ScreenshotHotkey { get; set; } = "Alt+Shift+S";
        public string RecordHotkey { get; set; } = "Alt+Shift+R";
        public string ScreenshotDir { get; set; } = DefaultScreenshotDir();
        public string VideoDir { get; set; } = DefaultVideoDir();
        public int DefaultFps { get; set; } = 30;
        public bool RecordSystemAudio { get; set; } = true;
        public string MicrophoneDeviceId { get; set; } = "";
        public bool ShowPointer { get; set; } = true;
        public bool AutoStart { get; set; } = false;
        public bool TopMost { get; set; } = false;
        public bool NumberLabelEnabled { get; set; } = true;
        public bool ShowPreviewAfterCapture { get; set; } = true;
        /// <summary>录屏开始前的倒计时秒数：0 = 关闭，1 / 2 / 3 秒。</summary>
        public int RecordCountdownSeconds { get; set; } = 1;

        public static string DefaultScreenshotDir()
        {
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CaptureSMX", "Screenshots");
        }

        public static string DefaultVideoDir()
        {
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "CaptureSMX", "Recordings");
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                ScreenshotHotkey = ScreenshotHotkey,
                RecordHotkey = RecordHotkey,
                ScreenshotDir = ScreenshotDir,
                VideoDir = VideoDir,
                DefaultFps = DefaultFps,
                RecordSystemAudio = RecordSystemAudio,
                MicrophoneDeviceId = MicrophoneDeviceId,
                ShowPointer = ShowPointer,
                AutoStart = AutoStart,
                TopMost = TopMost,
                NumberLabelEnabled = NumberLabelEnabled,
                ShowPreviewAfterCapture = ShowPreviewAfterCapture,
                RecordCountdownSeconds = RecordCountdownSeconds
            };
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (!Hotkey.TryParse(ScreenshotHotkey, out _, out _))
                errors.Add("截图快捷键格式无效，请重新录制。");
            if (!Hotkey.TryParse(RecordHotkey, out _, out _))
                errors.Add("录屏快捷键格式无效，请重新录制。");
            if (!string.IsNullOrWhiteSpace(ScreenshotHotkey) && string.Equals(ScreenshotHotkey, RecordHotkey, StringComparison.OrdinalIgnoreCase))
                errors.Add("截图快捷键和录屏快捷键不能相同。");
            if (string.IsNullOrWhiteSpace(ScreenshotDir))
                errors.Add("截图保存目录不能为空。");
            if (string.IsNullOrWhiteSpace(VideoDir))
                errors.Add("录屏保存目录不能为空。");
            if (DefaultFps != 15 && DefaultFps != 30 && DefaultFps != 60)
                errors.Add("默认帧率只能是 15 / 30 / 60 FPS。");
            if (RecordCountdownSeconds < 0 || RecordCountdownSeconds > 3)
                errors.Add("录屏倒计时只能是 关闭 / 1 秒 / 2 秒 / 3 秒。");
            return errors;
        }
    }

    public sealed class MonitorInfo
    {
        public int Index { get; set; }
        public IntPtr Handle { get; set; }
        public string DeviceName { get; set; } = "";
        public Rectangle Bounds { get; set; }
        public Rectangle WorkArea { get; set; }
        public bool IsPrimary { get; set; }

        public string DisplayLabel
        {
            get
            {
                var p = IsPrimary ? "，主显示器" : "";
                return $"显示器 {Index + 1}（{Bounds.Width}×{Bounds.Height}{p}）";
            }
        }
    }

    public sealed class RecordingResult
    {
        public string Path { get; set; }
        public TimeSpan Duration { get; set; }
        public long SizeBytes { get; set; }
        public bool UsedSoftwareFallback { get; set; }
        public double FrameRate { get; set; }
        public int RequestedFps { get; set; }
        public string Notes { get; set; } = "";
    }

    public sealed class RecordingOptions
    {
        public Rectangle Region { get; set; }
        public MonitorInfo Monitor { get; set; }
        public string OutputPath { get; set; }
        public int Fps { get; set; } = 30;
        public bool IncludeCursor { get; set; } = true;
        public bool RecordSystemAudio { get; set; } = true;
        public string MicrophoneDeviceId { get; set; } = "";
        public string MicrophoneDeviceName { get; set; } = "";
    }
}
