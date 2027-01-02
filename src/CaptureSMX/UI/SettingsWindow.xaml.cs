using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CaptureSMX.Recording;
using CaptureSMX.Services;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Wave;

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
        readonly Action _installUpdate;
        AppSettings _draft;
        bool _checkingUpdate;
        double _lastUpdateProgress;
        WasapiCapture _micTest;
        volatile float _micPeak;
        System.Windows.Threading.DispatcherTimer _micMeterTimer;

        public SettingsWindow(SettingsService settings, Logger log, Func<AppSettings, string> applySettings, Action installUpdate = null)
        {
            InitializeComponent();
            _settings = settings;
            _log = log;
            _applySettings = applySettings;
            _installUpdate = installUpdate;
            _draft = settings.Current.Clone();
            VersionText.Text = "v" + UpdateService.CurrentVersion;

            ScreenshotHotkeyBox.Hotkey = _draft.ScreenshotHotkey;
            RecordHotkeyBox.Hotkey = _draft.RecordHotkey;
            FullscreenHotkeyBox.Hotkey = _draft.FullscreenHotkey;
            PauseRecordHotkeyBox.Hotkey = _draft.PauseRecordHotkey;
            ToggleRecentHotkeyBox.Hotkey = _draft.ToggleRecentHotkey;
            ScreenshotHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            RecordHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            FullscreenHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            PauseRecordHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            ToggleRecentHotkeyBox.HotkeyChanged += _ => StatusText.Text = "";
            string fmt0 = (_draft.RecordFormat ?? "mp4").Trim().ToLowerInvariant();
            RecordFormatCombo.SelectedIndex = fmt0 == "gif" ? 1 : fmt0 == "wav" ? 2 : 0;
            CopyRecordingToggle.IsChecked = _draft.CopyRecordingToClipboard;
            NameTemplateBox.Text = _draft.ScreenshotNameTemplate;
            AutoSaveToggle.IsChecked = _draft.AutoSaveScreenshot;
            PinFadeToggle.IsChecked = _draft.PinFadeOnBlur;
            SelectComboByInt(RecentMaxCombo, _draft.RecentMaxItems, 1, fallbackComboIndex: 1);
            SelectComboByInt(CleanupCombo, _draft.CleanupDays, 0, fallbackComboIndex: 0);
            string q0 = (_draft.RecordQuality ?? "balanced").Trim().ToLowerInvariant();
            RecordQualityCombo.SelectedIndex = q0 == "high" ? 0 : q0 == "low" ? 2 : 1;
            MicGainSlider.Value = Math.Clamp(_draft.MicrophoneGain * 100.0, 0, 200);
            if (MicGainValueText != null) MicGainValueText.Text = $"{MicGainSlider.Value:F0}%";
            SelectComboByInt(DiskGuardCombo, _draft.MinFreeDiskMB, 2048, fallbackComboIndex: 2);
            SelectComboByInt(MaxSizeCombo, _draft.MaxRecordingSizeMB, 0, fallbackComboIndex: 0);
            SelectComboByInt(MinSecondsCombo, _draft.MinRecordingSeconds, 0, fallbackComboIndex: 0);
            DetailsToggle.IsChecked = _draft.ShowRecordingDetails;
            MicCombo.SelectionChanged += (s, e) => StopMicTest();
            ScreenshotDirBox.Text = _draft.ScreenshotDir;
            VideoDirBox.Text = _draft.VideoDir;
            FpsCombo.SelectedIndex = _draft.DefaultFps == 15 ? 0 : _draft.DefaultFps == 60 ? 2 : 1;
            PointerToggle.IsChecked = _draft.ShowPointer;
            SystemAudioToggle.IsChecked = _draft.RecordSystemAudio;
            CountdownCombo.SelectedIndex = Math.Clamp(_draft.RecordCountdownSeconds, 0, 3);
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
            UpdateProgressTrack.SizeChanged += (s, e) => UpdateProgressFillWidth();
            UpdateService.Checked += OnUpdateChecked;
            UpdateService.StateChanged += OnUpdateStateChanged;
            Loaded += (s, e) =>
            {
                RefreshUpdateUi();
                if (UpdateService.LastResult == null) BeginCheckUpdate();
                EnsureUsableBounds();
                ScheduleBoundsFix(260);
                try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
            };
            DpiChanged += (s, e) => ScheduleBoundsFix(80);
            Closed += (s, e) =>
            {
                StopMicTest();
                try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
                try { UpdateService.Checked -= OnUpdateChecked; } catch { }
                try { UpdateService.StateChanged -= OnUpdateStateChanged; } catch { }
            };
            RefreshUpdateUi();
        }

        bool _boundsFixScheduled;

        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                EnsureUsableBounds();
                ScheduleBoundsFix(260);
            }));
        }

        void ScheduleBoundsFix(int delayMs)
        {
            if (_boundsFixScheduled) return;
            _boundsFixScheduled = true;
            var timer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(40, delayMs))
            };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                _boundsFixScheduled = false;
                EnsureUsableBounds();
            };
            timer.Start();
        }

        /// <summary>
        /// 4K 200% ↔ 2K 100% 等分辨率/DPI 切换后，WPF 透明窗口偶尔会被 WM_DPICHANGED
        /// 压成很小一条或留在屏幕外；这里在切换完成后按当前主屏工作区把主窗口拉回可用尺寸。
        /// </summary>
        void EnsureUsableBounds()
        {
            try
            {
                if (!IsLoaded) return;
                var monitors = MonitorService.Enumerate();
                var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
                if (primary == null) return;
                var dpi = VisualTreeHelper.GetDpi(this);
                double sx = dpi.DpiScaleX > 0.1 ? dpi.DpiScaleX : 1.0;
                double sy = dpi.DpiScaleY > 0.1 ? dpi.DpiScaleY : 1.0;
                double waLeft = primary.WorkArea.Left / sx;
                double waTop = primary.WorkArea.Top / sy;
                double waW = primary.WorkArea.Width / sx;
                double waH = primary.WorkArea.Height / sy;
                double maxW = Math.Max(300, waW - 16);
                double maxH = Math.Max(240, waH - 16);
                double preferredW = Math.Min(784, maxW);
                double preferredH = Math.Min(860, maxH);
                double minW = Math.Min(MinWidth > 0 ? MinWidth : 676, maxW);
                double minH = Math.Min(MinHeight > 0 ? MinHeight : 580, maxH);
                preferredW = Math.Max(minW, preferredW);
                preferredH = Math.Max(minH, preferredH);

                bool collapsedByDpiBug =
                    ActualWidth < 360 || ActualHeight < 300 ||
                    double.IsNaN(Width) || Width < 360 ||
                    double.IsNaN(Height) || Height < 300;
                if (collapsedByDpiBug)
                {
                    Width = preferredW;
                    Height = preferredH;
                }
                else
                {
                    if (ActualWidth > maxW + 1 && WindowState == WindowState.Normal)
                        Width = Math.Max(minW, maxW);
                    if (ActualHeight > maxH + 1 && WindowState == WindowState.Normal)
                        Height = Math.Max(minH, maxH);
                }

                UpdateLayout();
                if (WindowState == WindowState.Normal)
                {
                    double w = ActualWidth > 0 ? Math.Min(ActualWidth, maxW) : Width;
                    double h = ActualHeight > 0 ? Math.Min(ActualHeight, maxH) : Height;
                    if (collapsedByDpiBug || double.IsNaN(Left) || double.IsNaN(Top))
                    {
                        Left = waLeft + Math.Max(0, (waW - w) / 2.0);
                        Top = waTop + Math.Max(0, (waH - h) / 2.0);
                    }
                    else
                    {
                        double maxLeft = waLeft + Math.Max(0, waW - w);
                        double maxTop = waTop + Math.Max(0, waH - h);
                        Left = Math.Clamp(Left, waLeft, Math.Max(waLeft, maxLeft));
                        Top = Math.Clamp(Top, waTop, Math.Max(waTop, maxTop));
                    }
                }
            }
            catch { }
        }

        void OnUpdateChecked(UpdateCheckResult r)
        {
            if (_checkingUpdate) return;
            if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(RefreshUpdateUi));
        }

        void OnUpdateStateChanged()
        {
            if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(RefreshUpdateUi));
        }

        public void BeginCheckUpdate()
        {
            if (_checkingUpdate) return;
            _ = CheckUpdatesAsync();
        }

        async System.Threading.Tasks.Task CheckUpdatesAsync()
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            RefreshUpdateUi();
            try
            {
                _log?.Info("Update check started (settings)");
                var r = await UpdateService.CheckAsync();
                _log?.Info($"Update check finished: success={r?.Success} latest={r?.LatestVersion} available={r?.UpdateAvailable} error={r?.Error}");
            }
            catch (Exception ex) { _log?.Warn("Update check failed: " + ex.Message); }
            finally
            {
                _checkingUpdate = false;
                if (!Dispatcher.HasShutdownStarted)
                {
                    RefreshUpdateUi();
                    _ = Dispatcher.BeginInvoke(new Action(RefreshUpdateUi), System.Windows.Threading.DispatcherPriority.Background);
                }
            }
        }

        void UpdateProgressFillWidth()
        {
            if (UpdateProgressFill == null || UpdateProgressTrack == null) return;
            double w = UpdateProgressTrack.ActualWidth;
            UpdateProgressFill.Width = Math.Max(0, w * Math.Clamp(_lastUpdateProgress, 0, 1));
        }

        static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
        }

        static string ShortMsg(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "未知错误";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 60 ? s.Substring(0, 57) + "..." : s;
        }

        void RefreshUpdateUi()
        {
            if (TxtUpdateStatus == null || BtnUpdateAction == null) return;
            string current = UpdateService.CurrentVersion;
            var r = UpdateService.LastResult;
            TxtUpdateDetail.Text = "当前 v" + current;
            TxtDownloadCount.Visibility = Visibility.Collapsed;
            TxtUpdateSub.Visibility = Visibility.Collapsed;
            UpdateProgressTrack.Visibility = Visibility.Collapsed;
            _lastUpdateProgress = 0;
            BtnUpdateAction.IsEnabled = true;

            if (r != null && r.DownloadCount >= 0)
            {
                TxtDownloadCount.Text = $"下载 {r.DownloadCount} 次";
                TxtDownloadCount.Visibility = Visibility.Visible;
            }
            if (r != null && r.Releases != null && r.Releases.Count > 0)
            {
                TxtUpdateSub.Text = $"共 {r.Releases.Count} 个历史版本可查看";
                TxtUpdateSub.Visibility = Visibility.Visible;
            }

            if (UpdateService.IsInstalling)
            {
                TxtUpdateStatus.Text = "正在安装更新…";
                BtnUpdateAction.Content = "安装中…";
                BtnUpdateAction.IsEnabled = false;
                return;
            }
            if (_checkingUpdate)
            {
                TxtUpdateStatus.Text = "正在检查更新…";
                TxtUpdateDetail.Text = "当前 v" + current + " · 正在连接 GitHub Releases";
                BtnUpdateAction.Content = "检查中…";
                BtnUpdateAction.IsEnabled = false;
                return;
            }
            if (r == null)
            {
                TxtUpdateStatus.Text = "启动时自动检查更新";
                BtnUpdateAction.Content = "检查更新";
                return;
            }
            if (!r.Success)
            {
                TxtUpdateStatus.Text = "检查更新失败：" + ShortMsg(r.Error);
                BtnUpdateAction.Content = "重试检查";
                return;
            }
            if (!r.UpdateAvailable)
            {
                TxtUpdateStatus.Text = $"已是最新版本 v{r.CurrentVersion}";
                TxtUpdateDetail.Text = $"当前 v{r.CurrentVersion} · {r.Releases.Count} 个已发布版本";
                BtnUpdateAction.Content = "检查更新";
                return;
            }

            string latest = r.LatestVersion;
            bool downloaded = UpdateService.IsDownloaded(r);
            bool partial = UpdateService.HasPartial(r);
            long pbytes = UpdateService.GetPartialLength(r);
            long size = r.DownloadSize > 0 ? r.DownloadSize : (UpdateService.TotalBytes > 0 ? UpdateService.TotalBytes : pbytes);

            if (UpdateService.IsDownloading)
            {
                double p = Math.Clamp(UpdateService.DownloadProgress, 0, 1);
                long db = UpdateService.DownloadedBytes, tb = UpdateService.TotalBytes > 0 ? UpdateService.TotalBytes : size;
                TxtUpdateStatus.Text = $"正在下载 v{latest} · {p * 100:0}%";
                TxtUpdateDetail.Text = $"当前 v{current} · {FormatBytes(db)} / {FormatBytes(tb)} · 点击取消会保留已下载部分";
                BtnUpdateAction.Content = "取消下载";
                SetUpdateProgress(p);
                return;
            }
            if (downloaded)
            {
                TxtUpdateStatus.Text = $"新版本 v{latest} 已下载完成";
                TxtUpdateDetail.Text = $"当前 v{current} · 校验通过 · 点击安装后自动重启更新";
                BtnUpdateAction.Content = "安装更新";
                SetUpdateProgress(1);
                return;
            }
            if (partial)
            {
                double p = size > 0 ? Math.Clamp((double)pbytes / size, 0, 1) : 0;
                bool paused = string.IsNullOrEmpty(UpdateService.DownloadError) || UpdateService.DownloadError == "下载已暂停";
                TxtUpdateStatus.Text = (paused ? "下载已暂停" : "下载中断，可继续") + $" · 已下载 {p * 100:0}%";
                TxtUpdateDetail.Text = $"当前 v{current} · 已保留 {FormatBytes(pbytes)} / {FormatBytes(size)} · 再次点击将断点续传";
                BtnUpdateAction.Content = "继续下载";
                SetUpdateProgress(p);
                return;
            }
            if (UpdateService.DownloadError == "下载已暂停")
            {
                TxtUpdateStatus.Text = "下载已暂停";
                TxtUpdateDetail.Text = $"当前 v{current} · 尚未保留可用分片";
                BtnUpdateAction.Content = "重新下载";
                return;
            }
            if (!string.IsNullOrEmpty(UpdateService.DownloadError))
            {
                TxtUpdateStatus.Text = "下载失败：" + ShortMsg(UpdateService.DownloadError);
                TxtUpdateDetail.Text = $"当前 v{current} · 更新包 v{latest}";
                BtnUpdateAction.Content = "重新下载";
                return;
            }
            TxtUpdateStatus.Text = $"发现新版本 v{latest}";
            TxtUpdateDetail.Text = $"当前 v{current}" + (r.DownloadSize > 0 ? $" · 更新包 {FormatBytes(r.DownloadSize)}" : "");
            BtnUpdateAction.Content = "下载更新";
        }

        void SetUpdateProgress(double progress)
        {
            _lastUpdateProgress = Math.Clamp(progress, 0, 1);
            UpdateProgressTrack.Visibility = Visibility.Visible;
            UpdateProgressFillWidth();
        }

        void UpdateNotes_Click(object sender, RoutedEventArgs e)
        {
            UpdateService.LogInfo("Update notes button clicked");
            UpdateDialog.Open(this, UpdateService.LastResult, rel =>
            {
                var r = UpdateService.LastResult;
                if (r != null && rel != null && string.Equals(rel.Version, r.LatestVersion, StringComparison.OrdinalIgnoreCase) && r.UpdateAvailable)
                {
                    _log?.Info($"Update download requested from dialog: version={r.LatestVersion}");
                    _ = UpdateService.StartDownload(r);
                }
            });
        }

        async void UpdateAction_Click(object sender, RoutedEventArgs e)
        {
            if (UpdateService.IsDownloading)
            {
                UpdateService.CancelDownload();
                return;
            }
            var r = UpdateService.LastResult;
            if (r != null && r.Success && r.UpdateAvailable)
            {
                if (UpdateService.IsDownloaded(r))
                {
                    _log?.Info($"Update install requested by user: version={r.LatestVersion}");
                    _installUpdate?.Invoke();
                    return;
                }
                _log?.Info($"Update download requested by user: version={r.LatestVersion} hasPartial={UpdateService.HasPartial(r)}");
                await UpdateService.StartDownload(r);
                return;
            }
            await CheckUpdatesAsync();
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

        void MicGainSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (MicGainValueText != null) MicGainValueText.Text = $"{e.NewValue:F0}%";
        }

        void MicTest_Click(object sender, RoutedEventArgs e)
        {
            if (_micTest != null) { StopMicTest(); return; }
            var choice = MicCombo.SelectedItem as MicChoice;
            if (choice == null || string.IsNullOrWhiteSpace(choice.Id)) { MicTestHint.Text = "未选择麦克风"; return; }
            try
            {
                var en = new MMDeviceEnumerator();
                var dev = en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).FirstOrDefault(d => string.Equals(d.ID, choice.Id, StringComparison.OrdinalIgnoreCase));
                if (dev == null) { MicTestHint.Text = "找不到该麦克风（可能已拔出）"; return; }
                _micPeak = 0;
                _micTest = new WasapiCapture(dev);
                bool isFloat = _micTest.WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat;
                _micTest.DataAvailable += (s, ev) =>
                {
                    float peak = 0;
                    try
                    {
                        if (isFloat)
                        {
                            for (int i = 0; i + 3 < ev.BytesRecorded; i += 4)
                            {
                                float v = Math.Abs(BitConverter.ToSingle(ev.Buffer, i));
                                if (v > peak) peak = v;
                            }
                        }
                        else
                        {
                            for (int i = 0; i + 1 < ev.BytesRecorded; i += 2)
                            {
                                short v = (short)(ev.Buffer[i] | (ev.Buffer[i + 1] << 8));
                                float a = Math.Abs(v / 32768f);
                                if (a > peak) peak = a;
                            }
                        }
                    }
                    catch { }
                    if (peak > _micPeak) _micPeak = peak;
                };
                _micTest.StartRecording();
                MicTestButton.Content = "停止测试";
                MicTestHint.Text = "正在监听…对着麦克风说话";
                _micMeterTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                _micMeterTimer.Tick += (s, ev) =>
                {
                    float pk = _micPeak; _micPeak = 0;
                    double pct = Math.Min(100.0, pk * 100.0 * 1.6);
                    MicLevelBar.Value = pct;
                    MicTestHint.Text = pct < 2 ? "（静音 / 声音很小）" : pcx(pk);
                };
                _micMeterTimer.Start();
            }
            catch (Exception ex)
            {
                _log?.Warn("麦克风测试失败: " + ex.Message);
                MicTestHint.Text = "测试失败：" + ex.Message;
                StopMicTest();
            }
        }

        static string pcx(float peak)
        {
            double db = 20 * Math.Log10(Math.Max(1e-5, peak));
            return $"输入电平 {db:F0} dB";
        }

        void StopMicTest()
        {
            try { _micMeterTimer?.Stop(); } catch { }
            _micMeterTimer = null;
            try { _micTest?.StopRecording(); _micTest?.Dispose(); } catch { }
            _micTest = null;
            try { if (MicTestButton != null) MicTestButton.Content = "测试电平"; if (MicLevelBar != null) MicLevelBar.Value = 0; if (MicTestHint != null) MicTestHint.Text = "对着麦克风说话看电平条是否跳动"; } catch { }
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

        static void SelectComboByInt(ComboBox combo, int value, int defaultTag, int fallbackComboIndex)
        {
            if (combo == null) return;
            int best = fallbackComboIndex;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int tag) && tag == value) { best = i; break; }
            }
            combo.SelectedIndex = Math.Clamp(best, 0, Math.Max(0, combo.Items.Count - 1));
        }

        void Save_Click(object sender, RoutedEventArgs e)
        {
            StatusText.Text = "";
            var draft = _draft.Clone();
            draft.ScreenshotHotkey = ScreenshotHotkeyBox.Hotkey;
            draft.RecordHotkey = RecordHotkeyBox.Hotkey;
            draft.FullscreenHotkey = FullscreenHotkeyBox.Hotkey;
            draft.PauseRecordHotkey = PauseRecordHotkeyBox.Hotkey;
            draft.ToggleRecentHotkey = ToggleRecentHotkeyBox.Hotkey;
            draft.ScreenshotDir = (ScreenshotDirBox.Text ?? "").Trim();
            draft.VideoDir = (VideoDirBox.Text ?? "").Trim();
            draft.ScreenshotNameTemplate = (NameTemplateBox.Text ?? "").Trim();
            draft.AutoSaveScreenshot = AutoSaveToggle.IsChecked == true;
            draft.CopyRecordingToClipboard = CopyRecordingToggle.IsChecked == true;
            draft.PinFadeOnBlur = PinFadeToggle.IsChecked == true;
            if (RecordFormatCombo.SelectedItem is ComboBoxItem fmtItem) draft.RecordFormat = (fmtItem.Tag?.ToString() ?? "mp4").Trim().ToLowerInvariant();
            if (RecordQualityCombo.SelectedItem is ComboBoxItem qItem) draft.RecordQuality = (qItem.Tag?.ToString() ?? "balanced").Trim().ToLowerInvariant();
            draft.MicrophoneGain = Math.Round(Math.Clamp(MicGainSlider.Value, 0, 200)) / 100.0;
            if (DiskGuardCombo.SelectedItem is ComboBoxItem dgItem && int.TryParse(dgItem.Tag?.ToString(), out int dg)) draft.MinFreeDiskMB = dg;
            if (MaxSizeCombo.SelectedItem is ComboBoxItem msItem && int.TryParse(msItem.Tag?.ToString(), out int ms)) draft.MaxRecordingSizeMB = ms;
            if (MinSecondsCombo.SelectedItem is ComboBoxItem mnItem && int.TryParse(mnItem.Tag?.ToString(), out int mn)) draft.MinRecordingSeconds = mn;
            draft.ShowRecordingDetails = DetailsToggle.IsChecked == true;
            if (RecentMaxCombo.SelectedItem is ComboBoxItem rmItem && int.TryParse(rmItem.Tag?.ToString(), out int rm)) draft.RecentMaxItems = rm;
            if (CleanupCombo.SelectedItem is ComboBoxItem clItem && int.TryParse(clItem.Tag?.ToString(), out int cl)) draft.CleanupDays = cl;
            if (FpsCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int fps)) draft.DefaultFps = fps;
            if (CountdownCombo.SelectedItem is ComboBoxItem cdItem && int.TryParse(cdItem.Tag?.ToString(), out int countdown)) draft.RecordCountdownSeconds = Math.Clamp(countdown, 0, 3);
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
                _log?.Info($"Settings saved: screenshotHotkey={draft.ScreenshotHotkey} recordHotkey={draft.RecordHotkey} fps={draft.DefaultFps} countdown={draft.RecordCountdownSeconds}s sysAudio={draft.RecordSystemAudio} mic={draft.MicrophoneDeviceId} pointer={draft.ShowPointer} autoStart={draft.AutoStart} numberLabel={draft.NumberLabelEnabled} preview={draft.ShowPreviewAfterCapture} screenshotDir={draft.ScreenshotDir} videoDir={draft.VideoDir}");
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
