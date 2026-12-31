using System;
using Microsoft.Win32;

namespace CaptureSMX.Services
{
    public static class StartupService
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "CaptureSMX";

        public static bool SetEnabled(bool enabled, Logger log)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                if (key == null)
                {
                    log?.Warn("无法打开 HKCU Run 注册表项");
                    return false;
                }
                if (enabled)
                {
                    string exe = Environment.ProcessPath ?? "";
                    if (string.IsNullOrWhiteSpace(exe)) return false;
                    key.SetValue(ValueName, $"\"{exe}\"", RegistryValueKind.String);
                    log?.Info("AutoStart enabled: " + exe);
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    log?.Info("AutoStart disabled");
                }
                return true;
            }
            catch (Exception ex)
            {
                log?.Error("设置开机自启失败", ex);
                return false;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                string value = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(value);
            }
            catch { return false; }
        }
    }
}
