using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace CaptureSMX.Services
{
    public enum HotkeyAction
    {
        Screenshot,
        ToggleRecord
    }

    public sealed class HotkeyManager : IDisposable
    {
        const int IdScreenshot = 0x51A1;
        const int IdRecord = 0x51A2;
        readonly HwndSource _source;
        readonly Logger _log;
        bool _screenshotRegistered, _recordRegistered;

        public event Action<HotkeyAction> Pressed;

        public HotkeyManager(Logger log)
        {
            _log = log;
            var p = new HwndSourceParameters("CaptureSMX.HotkeyHost")
            {
                ParentWindow = new IntPtr(-3), // HWND_MESSAGE
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == IdScreenshot) { handled = true; Pressed?.Invoke(HotkeyAction.Screenshot); }
                else if (id == IdRecord) { handled = true; Pressed?.Invoke(HotkeyAction.ToggleRecord); }
            }
            return IntPtr.Zero;
        }

        public List<string> RegisterAll(AppSettings settings)
        {
            UnregisterAll();
            var errors = new List<string>();
            if (Hotkey.TryParse(settings.ScreenshotHotkey, out int mods, out uint vk))
            {
                if (NativeMethods.RegisterHotKey(_source.Handle, IdScreenshot, mods | NativeMethods.MOD_NOREPEAT, (int)vk))
                {
                    _screenshotRegistered = true;
                    _log?.Info($"Hotkey registered: screenshot = {settings.ScreenshotHotkey}");
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    errors.Add($"截图快捷键 {settings.ScreenshotHotkey} 注册失败（可能已被其他程序占用，Win32 错误 {err}）。");
                    _log?.Warn($"RegisterHotKey screenshot failed: {settings.ScreenshotHotkey}, win32={err}");
                }
            }
            else errors.Add($"截图快捷键“{settings.ScreenshotHotkey}”格式无效。");

            if (Hotkey.TryParse(settings.RecordHotkey, out mods, out vk))
            {
                if (NativeMethods.RegisterHotKey(_source.Handle, IdRecord, mods | NativeMethods.MOD_NOREPEAT, (int)vk))
                {
                    _recordRegistered = true;
                    _log?.Info($"Hotkey registered: record = {settings.RecordHotkey}");
                }
                else
                {
                    int err = Marshal.GetLastWin32Error();
                    errors.Add($"录屏快捷键 {settings.RecordHotkey} 注册失败（可能已被其他程序占用，Win32 错误 {err}）。");
                    _log?.Warn($"RegisterHotKey record failed: {settings.RecordHotkey}, win32={err}");
                }
            }
            else errors.Add($"录屏快捷键“{settings.RecordHotkey}”格式无效。");
            return errors;
        }

        public void UnregisterAll()
        {
            if (_screenshotRegistered) { NativeMethods.UnregisterHotKey(_source.Handle, IdScreenshot); _screenshotRegistered = false; }
            if (_recordRegistered) { NativeMethods.UnregisterHotKey(_source.Handle, IdRecord); _recordRegistered = false; }
        }

        public void Dispose()
        {
            UnregisterAll();
            try { _source.RemoveHook(WndProc); } catch { }
            _source.Dispose();
        }
    }
}
