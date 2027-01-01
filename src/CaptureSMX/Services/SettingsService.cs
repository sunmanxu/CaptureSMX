using System;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CaptureSMX.Services
{
    public sealed class SettingsService
    {
        readonly object _lock = new();
        public string ConfigDirectory { get; }
        public string ConfigPath { get; }
        public AppSettings Current { get; private set; }

        public SettingsService(string configDirectory, Logger log)
        {
            ConfigDirectory = configDirectory;
            ConfigPath = Path.Combine(configDirectory, "settings.json");
            Log = log;
            Directory.CreateDirectory(configDirectory);
            Current = Load();
        }

        public Logger Log { get; }

        AppSettings Load()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return new AppSettings();
                string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (s == null) return new AppSettings();
                s.ScreenshotHotkey ??= "Alt+Shift+S";
                s.RecordHotkey ??= "Alt+Shift+R";
                s.ScreenshotDir = string.IsNullOrWhiteSpace(s.ScreenshotDir) ? AppSettings.DefaultScreenshotDir() : Environment.ExpandEnvironmentVariables(s.ScreenshotDir);
                s.VideoDir = string.IsNullOrWhiteSpace(s.VideoDir) ? AppSettings.DefaultVideoDir() : Environment.ExpandEnvironmentVariables(s.VideoDir);
                s.MicrophoneDeviceId ??= "";
                if (s.RecordCountdownSeconds < 0 || s.RecordCountdownSeconds > 3) s.RecordCountdownSeconds = 1;
                return s;
            }
            catch (Exception ex)
            {
                Log?.Error("读取配置文件失败，已使用默认配置", ex);
                return new AppSettings();
            }
        }

        static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true
        };

        public void Save(AppSettings settings)
        {
            lock (_lock)
            {
                Directory.CreateDirectory(ConfigDirectory);
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                string tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, ConfigPath, true);
                Current = settings.Clone();
            }
        }

        public void Update(Action<AppSettings> mutate)
        {
            lock (_lock)
            {
                var next = Current.Clone();
                mutate(next);
                Save(next);
            }
        }
    }
}
