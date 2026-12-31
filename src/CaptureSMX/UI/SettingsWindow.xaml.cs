using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CaptureSMX.Recording;
using CaptureSMX.Services;
using Microsoft.Win32;

namespace CaptureSMX.UI
{
    public partial class SettingsWindow : Window
    {
        sealed class MicChoice
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public override string ToString() => Name;
        }

        readonly SettingsService _settings;
        readonly Logger _log;
        readonly Func<AppSettings, string> _applySettings;
        AppSettings _draft;

        public SettingsWindow(SettingsService settings, Logger log, Func<AppSettings, string> applySettings)
        {
            InitializeComponent();
            _settings = settings;
            _log = log;
            _applySettings = applySettings;
            _draft = settings.Current.Clone();

            ScreenshotHotkeyBox.Hotkey = _draft.ScreenshotHotkey;
            RecordHotkeyBox.Hotkey = _draft.RecordHotkey;
            ScreenshotHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            RecordHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            ScreenshotDirBox.Text = _draft.ScreenshotDir;
            VideoDirBox.Text = _draft.VideoDir;
            FpsCombo.SelectedIndex = _draft.DefaultFps == 15 ? 0 : _draft.DefaultFps == 60 ? 2 : 1;
            PointerToggle.IsChecked = _draft.ShowPointer;
            SystemAudioToggle.IsChecked = _draft.RecordSystemAudio;
            AutoStartToggle.IsChecked = _draft.AutoStart;
            NumberLabelToggle.IsChecked = _draft.NumberLabelEnabled;
            PreviewToggle.IsChecked = _draft.ShowPreviewAfterCapture;
            PinButton.IsChecked = _draft.TopMost;
            Topmost = _draft.TopMost;
            ConfigPathText.Text = settings.ConfigPath;
            LogPathText.Text = log.LogDirectory;
            RefreshMics(_draft.MicrophoneDeviceId);
            UpdateMaxButton();
            StateChanged += (s, e) => UpdateWindowStateVisuals();
            StatusText.Text = "";
        }

        void RefreshMics(string selectId)
        {
            var items = new List<MicChoice> { new MicChoice { Id = "", Name = "不启用麦克风" } };
            var devices = AudioDeviceService.ListActive().Where(d => !d.IsRender).ToList();
            foreach (var d in devices) items.Add(new MicChoice { Id = d.Id, Name = d.Name });
            if (!string.IsNullOrWhiteSpace(selectId) && items.All(i => !string.Equals(i.Id, selectId, StringComparison.OrdinalIgnoreCase)))
                items.Add(new MicChoice { Id = selectId, Name = "已选麦克风（当前不可用）" });
            MicCombo.ItemsSource = items;
            MicCombo.SelectedItem = items.FirstOrDefault(i => string.Equals(i.Id, selectId ?? "", StringComparison.OrdinalIgnoreCase)) ?? items[0];
        }

        void RefreshMic_Click(object sender, RoutedEventArgs e)
        {
            string cur = (MicCombo.SelectedItem as MicChoice)?.Id ?? "";
            RefreshMics(cur);
            StatusText.Text = "";
        }

        void BrowseScreenshot_Click(object sender, RoutedEventArgs e) => BrowseInto(ScreenshotDirBox);
        void BrowseVideo_Click(object sender, RoutedEventArgs e) => BrowseInto(VideoDirBox);

        void BrowseInto(TextBox box)
        {
            try
            {
                var dlg = new OpenFolderDialog
                {
                    Title = "选择保存目录",
                    Multiselect = false
                };
                string cur = box.Text?.Trim();
                if (!string.IsNullOrWhiteSpace(cur))
                {
                    string existing = cur;
                    while (!string.IsNullOrWhiteSpace(existing) && !Directory.Exists(existing))
                    {
                        var parent = Path.GetDirectoryName(existing);
                        if (string.IsNullOrEmpty(parent) || parent == existing) break;
                        existing = parent;
                    }
                    if (Directory.Exists(existing)) dlg.InitialDirectory = existing;
                }
                if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
                    box.Text = dlg.FolderName;
            }
            catch (Exception ex)
            {
                StatusText.Text = "选择目录失败：" + ex.Message;
            }
        }

        void Save_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = "";
            var draft = _draft.Clone();
            draft.ScreenshotHotkey = ScreenshotHotkeyBox.Hotkey;
            draft.RecordHotkey = RecordHotkeyBox.Hotkey;
            draft.ScreenshotDir = (ScreenshotDirBox.Text ?? "").Trim();
            draft.VideoDir = (VideoDirBox.Text ?? "").Trim();
            if (FpsCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int fps)) draft.DefaultFps = fps;
            draft.ShowPointer = PointerToggle.IsChecked == true;
            draft.RecordSystemAudio = SystemAudioToggle.IsChecked == true;
            draft.AutoStart = AutoStartToggle.IsChecked == true;
            draft.NumberLabelEnabled = NumberLabelToggle.IsChecked == true;
            draft.ShowPreviewAfterCapture = PreviewToggle.IsChecked == true;
            draft.TopMost = PinButton.IsChecked == true;
            draft.MicrophoneDeviceId = (MicCombo.SelectedItem as MicChoice)?.Id ?? "";

            var errors = draft.Validate();
            if (errors.Count > 0)
            {
                StatusText.Text = string.Join("  ", errors);
                return;
            }
            try
            {
                string err = _applySettings?.Invoke(draft);
                if (!string.IsNullOrEmpty(err))
                {
                    StatusText.Text = err;
                    _log?.Warn("Settings apply failed: " + err);
                    return;
                }
                _log?.Info($"Settings saved: screenshotHotkey={draft.ScreenshotHotkey} recordHotkey={draft.RecordHotkey} fps={draft.DefaultFps} sysAudio={draft.RecordSystemAudio} mic={draft.MicrophoneDeviceId} pointer={draft.ShowPointer} autoStart={draft.AutoStart} numberLabel={draft.NumberLabelEnabled} preview={draft.ShowPreviewAfterCapture} screenshotDir={draft.ScreenshotDir} videoDir={draft.VideoDir}");
                Close();
            }
            catch (Exception ex)
            {
                StatusText.Text = "保存失败：" + ex.Message;
                _log?.Error("保存设置异常", ex);
            }
        }

        void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        void PinButton_Click(object sender, RoutedEventArgs e)
        {
            bool top = PinButton.IsChecked == true;
            Topmost = top;
            _draft.TopMost = top;
            try { _settings.Update(s => s.TopMost = top); } catch (Exception ex) { _log?.Warn("Persist topmost failed: " + ex.Message); }
        }

        void MinButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        void MaxButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                e.Handled = true;
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed && WindowState == WindowState.Normal)
            {
                try { DragMove(); } catch { }
            }
        }

        void UpdateWindowStateVisuals()
        {
            if (WindowState == WindowState.Maximized)
            {
                ShellBorder.Margin = new Thickness(0);
                ShellBorder.CornerRadius = new CornerRadius(0);
            }
            else
            {
                ShellBorder.Margin = new Thickness(12);
                ShellBorder.CornerRadius = new CornerRadius(14);
            }
            UpdateMaxButton();
        }

        void UpdateMaxButton()
        {
            if (MaxButton == null) return;
            bool max = WindowState == WindowState.Maximized;
            MaxButton.Content = max ? "\uE923" : "\uE922";
            MaxButton.ToolTip = max ? "还原" : "最大化";
        }

        void OpenConfigDir_Click(object sender, RoutedEventArgs e) => OpenFolder(_settings.ConfigDirectory);
        void OpenLogDir_Click(object sender, RoutedEventArgs e) => OpenFolder(_log.LogDirectory);

        void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { StatusText.Text = "打开目录失败：" + ex.Message; }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && Keyboard.FocusedElement is not HotkeyBox)
            {
                e.Handled = true;
                Close();
                return;
            }
            base.OnPreviewKeyDown(e);
        }
    }
}
