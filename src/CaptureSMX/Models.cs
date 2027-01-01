using System;
using System.Collections.Generic;
using System.Drawing;

namespace CaptureSMX
{
    public sealed class AppSettings
    {
        public string ScreenshotHotkey { get; set; } = "Alt+Shift+S";
        public string RecordHotkey { get; set; } = "Alt+Shift+R";
        public string FullscreenHotkey { get; set; } = "Alt+Shift+F";
        public string PauseRecordHotkey { get; set; } = "Alt+Shift+P";
        public string ToggleRecentHotkey { get; set; } = "Alt+Shift+A";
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
        /// <summary>录屏格式：mp4（默认）/ gif / wav（仅音频）。</summary>
        public string RecordFormat { get; set; } = "mp4";
        /// <summary>录屏结束后把成品文件复制到剪贴板（可直接粘贴到聊天窗口 / 资源管理器）。</summary>
        public bool CopyRecordingToClipboard { get; set; } = true;
        /// <summary>截图 / 录屏完成后自动保存到磁盘；关闭后截图只复制到剪贴板不落盘（录屏始终保存）。</summary>
        public bool AutoSaveScreenshot { get; set; } = true;
        /// <summary>截图文件名模板（不含扩展名），支持 {yyyy} {MM} {dd} {HH} {mm} {ss} {fff}。</summary>
        public string ScreenshotNameTemplate { get; set; } = "Screenshot_{yyyyMMdd_HHmmss_fff}";
        /// <summary>最近截图 / 录屏列表最多保留条数。</summary>
        public int RecentMaxItems { get; set; } = 12;
        /// <summary>自动清理超过 N 天的截图 / 录屏（0 = 关闭）。</summary>
        public int CleanupDays { get; set; } = 0;
        /// <summary>贴图不透明度记忆（5%–100%）。</summary>
        public double PinOpacity { get; set; } = 1.0;
        /// <summary>贴图失去焦点 / 鼠标移出时自动变淡，悬停或激活时恢复。</summary>
        public bool PinFadeOnBlur { get; set; } = true;
        /// <summary>录制质量档位：high / balanced（默认）/ low，影响视频码率。</summary>
        public string RecordQuality { get; set; } = "balanced";
        /// <summary>麦克风增益（0–2，默认 1.0 = 100%）。</summary>
        public double MicrophoneGain { get; set; } = 1.0;
        /// <summary>开始录屏前剩余磁盘空间低于该值（MB）时拒绝开始；录制中低于一半时自动停止。0 = 关闭保护。</summary>
        public int MinFreeDiskMB { get; set; } = 2048;
        /// <summary>单个录制文件超过该大小（MB）时自动停止保存；0 = 不限。</summary>
        public int MaxRecordingSizeMB { get; set; } = 0;
        /// <summary>录制时长短于该秒数时自动丢弃（不保存）；0 = 关闭。</summary>
        public int MinRecordingSeconds { get; set; } = 0;
        /// <summary>录制中实际帧率 / 编码器信息用于气泡提示。</summary>
        public bool ShowRecordingDetails { get; set; } = true;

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
                FullscreenHotkey = FullscreenHotkey,
                PauseRecordHotkey = PauseRecordHotkey,
                ToggleRecentHotkey = ToggleRecentHotkey,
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
                RecordCountdownSeconds = RecordCountdownSeconds,
                RecordFormat = RecordFormat,
                CopyRecordingToClipboard = CopyRecordingToClipboard,
                AutoSaveScreenshot = AutoSaveScreenshot,
                ScreenshotNameTemplate = ScreenshotNameTemplate,
                RecentMaxItems = RecentMaxItems,
                CleanupDays = CleanupDays,
                PinOpacity = PinOpacity,
                PinFadeOnBlur = PinFadeOnBlur,
                RecordQuality = RecordQuality,
                MicrophoneGain = MicrophoneGain,
                MinFreeDiskMB = MinFreeDiskMB,
                MaxRecordingSizeMB = MaxRecordingSizeMB,
                MinRecordingSeconds = MinRecordingSeconds,
                ShowRecordingDetails = ShowRecordingDetails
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
            var allHotkeys = new List<(string Label, string Value)>
            {
                ("截图快捷键", ScreenshotHotkey), ("录屏快捷键", RecordHotkey),
                ("全屏截图快捷键", FullscreenHotkey), ("暂停/继续录屏快捷键", PauseRecordHotkey), ("最近栏快捷键", ToggleRecentHotkey)
            };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (label, value) in allHotkeys)
            {
                if (string.IsNullOrWhiteSpace(value)) continue;
                if (!Hotkey.TryParse(value, out _, out _)) { errors.Add($"{label}格式无效，请重新录制。"); continue; }
                if (!seen.Add(value)) errors.Add($"快捷键 {value} 被重复使用，请保持各个快捷键互不相同。");
            }
            if (RecentMaxItems < 4 || RecentMaxItems > 100) errors.Add("最近列表保留条数只能在 4–100 之间。");
            if (CleanupDays < 0 || CleanupDays > 3650) errors.Add("自动清理天数只能是 0–3650（0 表示关闭）。");
            string fmt = (RecordFormat ?? "mp4").Trim().ToLowerInvariant();
            if (fmt != "mp4" && fmt != "gif" && fmt != "wav") errors.Add("录屏格式只能是 MP4 / GIF / WAV（仅音频）。");
            if (double.IsNaN(PinOpacity) || PinOpacity < 0.05 || PinOpacity > 1.0) errors.Add("贴图不透明度必须在 5%–100% 之间。");
            string q = (RecordQuality ?? "balanced").Trim().ToLowerInvariant();
            if (q != "high" && q != "balanced" && q != "low") errors.Add("录制质量只能是 高 / 中 / 低。");
            if (double.IsNaN(MicrophoneGain) || MicrophoneGain < 0 || MicrophoneGain > 2.0) errors.Add("麦克风增益必须在 0%–200% 之间。");
            if (MinFreeDiskMB < 0 || MinFreeDiskMB > 102400) errors.Add("磁盘剩余空间保护阈值无效。");
            if (MaxRecordingSizeMB < 0 || MaxRecordingSizeMB > 65536) errors.Add("单文件大小上限无效。");
            if (MinRecordingSeconds < 0 || MinRecordingSeconds > 10) errors.Add("最短录制时长只能是 0–10 秒。");
            string tpl = ScreenshotNameTemplate ?? "";
            if (string.IsNullOrWhiteSpace(tpl)) errors.Add("截图文件名模板不能为空。");
            else if (tpl.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) errors.Add("截图文件名模板不能包含 \\ / : * ? \" < > | 等非法字符。");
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
        public double MicrophoneGain { get; set; } = 1.0;
        public string RecordQuality { get; set; } = "balanced";
    }
}
