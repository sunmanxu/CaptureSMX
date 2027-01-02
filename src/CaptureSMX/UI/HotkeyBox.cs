using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CaptureSMX.UI
{
    public sealed class HotkeyBox : Border
    {
        readonly TextBlock _text = new();
        string _hotkey = "";
        string _oldHotkey = "";
        bool _capturing;
        SolidColorBrush _normalBg = new(Color.FromRgb(0x0E, 0x15, 0x20));
        SolidColorBrush _normalBorder = new(Color.FromRgb(0x2B, 0x3E, 0x58));
        SolidColorBrush _focusBg = new(Color.FromRgb(0x12, 0x22, 0x34));
        SolidColorBrush _focusBorder = new(Color.FromRgb(0x57, 0xA9, 0xFF));

        public event Action<string> HotkeyChanged;

        public string Hotkey
        {
            get => _hotkey;
            set { _hotkey = value ?? ""; if (!_capturing) UpdateText(); }
        }

        public HotkeyBox()
        {
            Focusable = true;
            Cursor = Cursors.Hand;
            Height = 34;
            MinWidth = 210;
            CornerRadius = new CornerRadius(8);
            Background = _normalBg;
            BorderBrush = _normalBorder;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(11, 0, 10, 0);
            _text.VerticalAlignment = VerticalAlignment.Center;
            _text.Foreground = new SolidColorBrush(Color.FromRgb(0xE9, 0xEE, 0xF6));
            _text.FontSize = 12.5;
            _text.FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            Child = _text;

            GotKeyboardFocus += (s, e) => BeginCapture();
            LostKeyboardFocus += (s, e) => { if (_capturing) EndCapture(false); };
            PreviewKeyDown += OnKeyDown;
            MouseLeftButtonDown += (s, e) => { Focus(); e.Handled = true; };
            MouseRightButtonDown += (s, e) => { ClearHotkey(); e.Handled = true; };
            ToolTip = "点击后按下新组合键；想取消这个快捷键，按 Backspace / Delete，或直接右键清除";
        }

        void UpdateText()
        {
            _text.Text = string.IsNullOrWhiteSpace(_hotkey) ? "未设置" : _hotkey;
            _text.Foreground = string.IsNullOrWhiteSpace(_hotkey)
                ? new SolidColorBrush(Color.FromRgb(0x7C, 0x8C, 0xA3))
                : new SolidColorBrush(Color.FromRgb(0xE9, 0xEE, 0xF6));
        }

        void BeginCapture()
        {
            if (_capturing) return;
            _capturing = true;
            _oldHotkey = _hotkey;
            Background = _focusBg;
            BorderBrush = _focusBorder;
            _text.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xCD, 0xFF));
            _text.Text = "请按下新的快捷键…";
        }

        void EndCapture(bool apply)
        {
            _capturing = false;
            Background = _normalBg;
            BorderBrush = _normalBorder;
            if (!apply) _hotkey = _oldHotkey;
            UpdateText();
        }

        void ClearHotkey()
        {
            _capturing = false;
            _hotkey = "";
            _oldHotkey = "";
            Background = _normalBg;
            BorderBrush = _normalBorder;
            UpdateText();
            HotkeyChanged?.Invoke("");
        }

        static bool IsModifierKey(Key key)
        {
            return key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
                or Key.LWin or Key.RWin or Key.System or Key.None or Key.ImeProcessed or Key.DeadCharProcessed;
        }

        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (!_capturing) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (key == Key.Escape)
            {
                EndCapture(false);
                Keyboard.ClearFocus();
                return;
            }
            if (key == Key.Back || key == Key.Delete)
            {
                ClearHotkey();
                Keyboard.ClearFocus();
                return;
            }
            if (IsModifierKey(key)) return;
            var mods = Keyboard.Modifiers;
            bool isFunction = key >= Key.F1 && key <= Key.F24;
            if (mods == ModifierKeys.None && !isFunction)
            {
                _text.Text = "需配合 Ctrl / Alt / Shift / Win…";
                return;
            }
            string value = CaptureSMX.Hotkey.Format(mods, key);
            if (!CaptureSMX.Hotkey.TryParse(value, out _, out _))
            {
                _text.Text = "这个按键不支持，请换一个…";
                return;
            }
            _hotkey = value;
            EndCapture(true);
            HotkeyChanged?.Invoke(value);
            Keyboard.ClearFocus();
        }
    }
}
