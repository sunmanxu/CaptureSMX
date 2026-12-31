using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CaptureSMX.Services;

namespace CaptureSMX
{
    public static class Hotkey
    {
        public static string Format(ModifierKeys mods, Key key)
        {
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");
            parts.Add(KeyName(key));
            return string.Join("+", parts);
        }

        public static string KeyName(Key key)
        {
            if (key >= Key.D0 && key <= Key.D9) return ((int)(key - Key.D0)).ToString();
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num" + (int)(key - Key.NumPad0);
            return key switch
            {
                Key.Return => "Enter",
                Key.Escape => "Esc",
                Key.Space => "Space",
                Key.Back => "Backspace",
                Key.Delete => "Delete",
                Key.Insert => "Insert",
                Key.Home => "Home",
                Key.End => "End",
                Key.PageUp => "PageUp",
                Key.PageDown => "PageDown",
                Key.Left => "Left",
                Key.Right => "Right",
                Key.Up => "Up",
                Key.Down => "Down",
                Key.OemPlus => "Plus",
                Key.OemMinus => "Minus",
                Key.OemComma => "Comma",
                Key.OemPeriod => "Period",
                Key.Oem1 => "Semicolon",
                Key.Oem2 => "Slash",
                Key.Oem3 => "Tilde",
                Key.Oem4 => "BracketLeft",
                Key.Oem5 => "Backslash",
                Key.Oem6 => "BracketRight",
                Key.Oem7 => "Quote",
                Key.PrintScreen => "PrintScreen",
                Key.Scroll => "ScrollLock",
                Key.Capital => "CapsLock",
                _ => key.ToString()
            };
        }

        static Key ParseKey(string token)
        {
            token = token.Trim();
            if (token.Length == 1 && char.IsDigit(token[0])) return Key.D0 + (token[0] - '0');
            if (token.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && int.TryParse(token.Substring(3), out int n) && n >= 0 && n <= 9)
                return Key.NumPad0 + n;
            switch (token.ToLowerInvariant())
            {
                case "enter": return Key.Return;
                case "esc": case "escape": return Key.Escape;
                case "space": return Key.Space;
                case "backspace": return Key.Back;
                case "delete": case "del": return Key.Delete;
                case "insert": case "ins": return Key.Insert;
                case "home": return Key.Home;
                case "end": return Key.End;
                case "pageup": case "pgup": return Key.PageUp;
                case "pagedown": case "pgdn": return Key.PageDown;
                case "left": return Key.Left;
                case "right": return Key.Right;
                case "up": return Key.Up;
                case "down": return Key.Down;
                case "plus": return Key.OemPlus;
                case "minus": return Key.OemMinus;
                case "comma": return Key.OemComma;
                case "period": return Key.OemPeriod;
                case "semicolon": return Key.Oem1;
                case "slash": return Key.Oem2;
                case "tilde": return Key.Oem3;
                case "bracketleft": return Key.Oem4;
                case "backslash": return Key.Oem5;
                case "bracketright": return Key.Oem6;
                case "quote": return Key.Oem7;
                case "printscreen": return Key.PrintScreen;
                case "scrolllock": return Key.Scroll;
                case "capslock": return Key.Capital;
            }
            if (Enum.TryParse<Key>(token, true, out var key)) return key;
            throw new FormatException("未知按键: " + token);
        }

        public static bool TryParse(string text, out int win32Modifiers, out uint virtualKey)
        {
            win32Modifiers = 0;
            virtualKey = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (parts.Length == 0) return false;
                Key key = Key.None;
                foreach (var raw in parts)
                {
                    string p = raw.Trim();
                    if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase)) win32Modifiers |= NativeMethods.MOD_CONTROL;
                    else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase)) win32Modifiers |= NativeMethods.MOD_ALT;
                    else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase)) win32Modifiers |= NativeMethods.MOD_SHIFT;
                    else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase) || p.Equals("Windows", StringComparison.OrdinalIgnoreCase)) win32Modifiers |= NativeMethods.MOD_WIN;
                    else
                    {
                        if (key != Key.None) return false;
                        key = ParseKey(p);
                    }
                }
                if (key == Key.None || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftCtrl || key == Key.RightCtrl ||
                    key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.System)
                    return false;
                // Require at least one modifier unless it is a function key.
                bool isFunction = key >= Key.F1 && key <= Key.F24;
                if (win32Modifiers == 0 && !isFunction) return false;
                int vk = KeyInterop.VirtualKeyFromKey(key);
                if (vk == 0) return false;
                virtualKey = (uint)vk;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
