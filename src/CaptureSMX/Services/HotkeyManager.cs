using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace CaptureSMX.Services
{
    public enum HotkeyAction
    {
        Screenshot,
        ToggleRecord,
        FullscreenScreenshot,
        PauseRecord,
        ToggleRecent
    }

    public sealed class HotkeyManager : IDisposable
    {
        const int IdScreenshot = 0x51A1;
        const int IdRecord = 0x51A2;
        const int IdFullscreen = 0x51A3;
        const int IdPauseRecord = 0x51A4;
        const int IdToggleRecent = 0x51A5;
        readonly HwndSource _source;
        readonly Logger _log;
        readonly HashSet<int> _registered = new();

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
                HotkeyAction? action = id switch
                {
                    IdScreenshot => HotkeyAction.Screenshot,
                    IdRecord => HotkeyAction.ToggleRecord,
                    IdFullscreen => HotkeyAction.FullscreenScreenshot,
                    IdPauseRecord => HotkeyAction.PauseRecord,
                    IdToggleRecent => HotkeyAction.ToggleRecent,
                    _ => null
                };
                if (action != null)
                {
                    handled = true;
                    Pressed?.Invoke(action.Value);
                }
            }
            return IntPtr.Zero;
        }

        void RegisterOne(int id, string label, string value, bool required, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (required) errors.Add($"{label}不能为空。");
                return;
            }
            if (!Hotkey.TryParse(value, out int mods, out uint vk))
            {
                errors.Add($"{label}“{value}”格式无效。");
                return;
            }
            if (NativeMethods.RegisterHotKey(_source.Handle, id, mods | NativeMethods.MOD_NOREPEAT, (int)vk))
            {
                _registered.Add(id);
                _log?.Info($"Hotkey registered: {label} = {value}");
            }
            else
            {
                int err = Marshal.GetLastWin32Error();
                errors.Add($"{label} {value} 注册失败（可能已被其他程序占用，Win32 错误 {err}）。");
                _log?.Warn($"RegisterHotKey {label} failed: {value}, win32={err}");
            }
        }

        public List<string> RegisterAll(AppSettings settings)
        {
            UnregisterAll();
            var errors = new List<string>();
            RegisterOne(IdScreenshot, "截图快捷键", settings.ScreenshotHotkey, false, errors);
            RegisterOne(IdRecord, "录屏快捷键", settings.RecordHotkey, false, errors);
            RegisterOne(IdFullscreen, "全屏截图快捷键", settings.FullscreenHotkey, false, errors);
            RegisterOne(IdPauseRecord, "暂停/继续录屏快捷键", settings.PauseRecordHotkey, false, errors);
            RegisterOne(IdToggleRecent, "最近栏快捷键", settings.ToggleRecentHotkey, false, errors);
            return errors;
        }

        public void UnregisterAll()
        {
            foreach (int id in _registered)
            {
                try { NativeMethods.UnregisterHotKey(_source.Handle, id); } catch { }
            }
            _registered.Clear();
        }

        public void Dispose()
        {
            UnregisterAll();
            try { _source.RemoveHook(WndProc); } catch { }
            _source.Dispose();
        }
    }
}
