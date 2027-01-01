using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    public partial class OcrResultWindow : Window
    {
        readonly Logger _log;

        public OcrResultWindow(Logger log)
        {
            InitializeComponent();
            _log = log;
            StatusText.Text = "识别中…";
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            };
            Loaded += (s, e) => { try { Activate(); } catch { } };
        }

        public void SetResult(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                ResultBox.Text = "";
                StatusText.Text = "未识别到文字";
                CopyButton.IsEnabled = false;
                return;
            }
            ResultBox.Text = text;
            StatusText.Text = $"识别到 {text.Split('\n').Length} 行 · 已自动复制到剪贴板";
            CopyButton.IsEnabled = true;
            try { ClipboardService.SetText(text); } catch { }
        }

        public void SetError(string message)
        {
            StatusText.Text = message ?? "识别失败";
            StatusText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8C, 0x8C));
            CopyButton.IsEnabled = false;
        }

        void Copy_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(ResultBox.Text)) return;
            bool ok = ClipboardService.SetText(ResultBox.Text);
            StatusText.Text = ok ? "已复制到剪贴板 ✓" : "复制失败，请手动全选复制";
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }
    }
}
