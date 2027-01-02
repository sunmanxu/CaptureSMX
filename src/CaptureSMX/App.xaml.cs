using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Recording;
using CaptureSMX.Services;
using CaptureSMX.UI;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX
{
    public partial class App : Application
    {
        string Version => UpdateService.CurrentVersion;
        Logger _log;
        SettingsService _settings;
        SingleInstance _single;
        TrayService _tray;
        HotkeyManager _hotkeys;
        ScreenshotService _screenshots;
        RecordingManager _recording;
        SettingsWindow _settingsWindow;
        CapturePreviewWindow _previewWindow;
        RecentScreenshotStore _recentStore;
        RecentScreenshotStore _stagedStore;
        RecentScreenshotsWindow _recentWindow;
        ScreenshotEditStore _editStore;
        readonly List<PinnedImageWindow> _pinWindows = new();
        bool _captureUiBusy;
        bool _exiting;
        string _startupHotkeyError;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += (s, args) =>
            {
                _log?.Error("未处理的 UI 线程异常", args.Exception);
                args.Handled = true;
                try { _tray?.ShowTip("发生错误：" + args.Exception.Message, System.Windows.Forms.ToolTipIcon.Error); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                if (args.ExceptionObject is Exception ex) _log?.Error("未处理的进程异常", ex);
            };
            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                _log?.Error("未观察的后台任务异常", args.Exception);
                args.SetObserved();
            };

            string[] args = e.Args ?? Array.Empty<string>();
            _single = new SingleInstance();
            if (!_single.IsFirstInstance)
            {
                string forwarded = args.Length > 0 ? string.Join(" ", args) : "--show";
                _single.SendToExisting(forwarded);
                Shutdown(0);
                return;
            }

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string configDir = Path.Combine(local, "CaptureSMX");
            _log = new Logger(Path.Combine(configDir, "logs"));
            UpdateService.SetLogger(_log);
            _editStore = new ScreenshotEditStore(configDir, _log);
            try
            {
                _settings = new SettingsService(configDir, _log);
                _screenshots = new ScreenshotService(_log);
                _recentStore = new RecentScreenshotStore(configDir, _log);
                if (!_recentStore.ExistedOnLoad) _recentStore.SeedFromDirectories(new[] { _settings.Current.ScreenshotDir, _settings.Current.VideoDir });
                _stagedStore = new RecentScreenshotStore(configDir, _log, "staged-items.json", 50);
                // 旧数据迁移：暂存目录（Staged）里的文件不应出现在「最近」行（曾经已收藏又留在最近行的条目清理掉）
                try
                {
                    string stagedRoot = Path.GetFullPath(StagedDir).TrimEnd('\\') + "\\";
                    foreach (var p in _recentStore.Snapshot().Where(p => p.StartsWith(stagedRoot, StringComparison.OrdinalIgnoreCase)).ToList())
                    {
                        _recentStore.RemoveEntry(p);
                        _log?.Info("Removed staged file from recent list: " + p);
                    }
                }
                catch { }
                RecoverOrphanedStagedFiles();
                try { _recentStore.SetMaxItems(Math.Clamp(_settings.Current.RecentMaxItems, 4, 100)); } catch { }
                _recentWindow = new RecentScreenshotsWindow(_recentStore, _stagedStore, _log);
                _recentWindow.EditRequested += path => Dispatcher.BeginInvoke(new Action(() => EditScreenshotFile(path)));
                _recentWindow.PinRequested += path => Dispatcher.BeginInvoke(new Action(() => PinExistingFile(path)));
                _recentWindow.StageRequested += path => Dispatcher.BeginInvoke(new Action(() => StageExistingFile(path)));
                _recentWindow.UnstageRequested += path => Dispatcher.BeginInvoke(new Action(() => UnstageFile(path)));
                _hotkeys = new HotkeyManager(_log);
                _hotkeys.Pressed += OnHotkeyPressed;
                var hotkeyErrors = _hotkeys.RegisterAll(_settings.Current);
                if (hotkeyErrors.Count > 0)
                {
                    _startupHotkeyError = string.Join(" ", hotkeyErrors);
                    _log.Warn("Hotkey registration errors at startup: " + _startupHotkeyError);
                }
                StartupService.SetEnabled(_settings.Current.AutoStart, _log);
                _recording = new RecordingManager(_log, Dispatcher, OnRecordingSaved, OnRecordingFailed, msg => { _log?.Info("Recording notice: " + msg); _tray?.ShowTip(msg); });
                RecoverInterruptedRecording();
                _tray = new TrayService(OnTrayCommand, () => _recording.IsRecording, () => _settings.Current.AutoStart, MonitorService.Enumerate, () => _settings.Current.ScreenshotDir, () => _settings.Current.VideoDir, _log);
                _single.CommandReceived += cmd => Dispatcher.BeginInvoke(new Action(async () => await HandleCommandLine(cmd)));
                _single.StartServer();
                _recentWindow.RefreshFromStore();
                _log.Info($"CaptureSMX {Version} started; config={_settings.ConfigPath}; exe={Environment.ProcessPath}");
                if (_settings.Current.CleanupDays > 0)
                    _ = RunAutoCleanupAsync(_settings.Current.CleanupDays, _settings.Current.ScreenshotDir, _settings.Current.VideoDir);
                if (!string.IsNullOrEmpty(_startupHotkeyError))
                    _tray.ShowTip("部分快捷键注册失败：" + _startupHotkeyError, System.Windows.Forms.ToolTipIcon.Warning);
                if (args.Length > 0)
                    Dispatcher.BeginInvoke(new Action(async () => await HandleCommandLine(string.Join(" ", args))), DispatcherPriority.ApplicationIdle);
                Dispatcher.BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        var r = await UpdateService.CheckAsync();
                        _log?.Info($"Startup update check: success={r?.Success} latest={r?.LatestVersion} available={r?.UpdateAvailable} error={r?.Error}");
                        if (r != null && r.Success && r.UpdateAvailable)
                            _tray?.ShowTip($"发现新版本 v{r.LatestVersion}，可在设置中下载更新。");
                    }
                    catch (Exception ex) { _log?.Warn("Startup update check failed: " + ex.Message); }
                }), DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex)
            {
                _log?.Error("CaptureSMX 启动失败", ex);
                MessageBox.Show("CaptureSMX 启动失败：" + ex.Message + "\n日志：" + _log?.CurrentLogPath, "CaptureSMX", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }

        void OnHotkeyPressed(HotkeyAction action)
        {
            switch (action)
            {
                case HotkeyAction.Screenshot:
                    _ = RunScreenshotRegionAsync();
                    break;
                case HotkeyAction.FullscreenScreenshot:
                    _ = RunScreenshotFullAsync();
                    break;
                case HotkeyAction.PauseRecord:
                    if (_recording != null && _recording.IsRecording)
                    {
                        bool paused = _recording.TogglePause();
                        _log?.Info("Recording pause toggled by hotkey: paused=" + paused);
                    }
                    break;
                case HotkeyAction.ToggleRecent:
                    if (_recentWindow == null) break;
                    if (_recentWindow.IsVisible) _recentWindow.HideDock(); else _recentWindow.ShowFromTray();
                    break;
                default:
                    if (_recording != null && _recording.IsRecording) _ = _recording.StopAsync();
                    else _ = RunRecordRegionAsync();
                    break;
            }
        }

        void OnTrayCommand(string command)
        {
            if (_exiting) return;
            // Never open the modal capture overlay directly inside the NotifyIcon WinForms
            // mouse callback; marshal to the WPF dispatcher so the shell event finishes first.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_exiting) return;
                try { _ = HandleCommandLine(command); }
                catch (Exception ex)
                {
                    _log?.Error("处理托盘命令失败: " + command, ex);
                    _tray?.ShowTip("操作失败：" + ex.Message, System.Windows.Forms.ToolTipIcon.Error);
                }
            }));
        }

        async Task HandleCommandLine(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine)) commandLine = "--show";
            string cmd = commandLine.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
            try
            {
                switch (cmd)
                {
                    case "--screenshot":
                    case "screenshot":
                        await RunScreenshotRegionAsync();
                        break;
                    case "--screenshot-full":
                    case "screenshot-full":
                        await RunScreenshotFullAsync();
                        break;
                    case "--record":
                    case "record":
                        await RunRecordRegionAsync();
                        break;
                    case "--record-full":
                    case "record-full":
                        await RunRecordFullAsync();
                        break;
                    case "--stop":
                    case "stop":
                        await StopRecordingFromCommandAsync();
                        break;
                    case "--show-recent":
                    case "show-recent":
                        _recentWindow?.ShowFromTray();
                        break;
                    case "--update":
                    case "update":
                        ShowSettings();
                        _settingsWindow?.BeginCheckUpdate();
                        break;
                    case "--settings":
                    case "settings":
                        ShowSettings();
                        break;
                    case "--toggle-autostart":
                    case "toggle-autostart":
                        ToggleAutoStart();
                        break;
                    case "--clear-cache":
                    case "clear-cache":
                        await ClearStorageAsync();
                        break;
                    case "--close-pins":
                    case "close-pins":
                        CloseAllPins();
                        break;
                    case "--open-screenshot-dir":
                    case "open-screenshot-dir":
                        OpenFolderInExplorer(_settings.Current.ScreenshotDir);
                        break;
                    case "--open-video-dir":
                    case "open-video-dir":
                        OpenFolderInExplorer(_settings.Current.VideoDir);
                        break;
                    case "--exit":
                    case "exit":
                        await ExitAsync();
                        break;
                    case "--show":
                    case "show":
                        _tray?.ShowTip("CaptureSMX 正在运行。右键托盘图标可截图、录屏或打开设置。");
                        break;
                    default:
                        if (cmd.StartsWith("record-monitor:"))
                        {
                            if (int.TryParse(cmd.Substring("record-monitor:".Length), out int idx)) await RunRecordMonitorAsync(idx);
                        }
                        else
                        {
                            _log?.Warn("Unknown command: " + commandLine);
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                _log?.Error("处理命令失败: " + commandLine, ex);
                _tray?.ShowTip("操作失败：" + ex.Message, System.Windows.Forms.ToolTipIcon.Error);
            }
        }

        // ------------------------------------------------------------ screenshots

        async Task RunScreenshotRegionAsync()
        {
            await RunCaptureOverlayAsync(CaptureOverlayMode.Screenshot);
        }

        async Task RunRecordRegionAsync()
        {
            await RunCaptureOverlayAsync(CaptureOverlayMode.RecordRegion);
        }

        /// <summary>
        /// Unified capture overlay: after selecting a region, the same bottom toolbar offers
        /// screenshot confirmation, recording start, and annotation tools regardless of which
        /// hotkey/tray/CLI entry opened it.
        /// </summary>
        async Task RunCaptureOverlayAsync(CaptureOverlayMode initialMode)
        {
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "正在录屏中，请先停止当前录屏。" : "截图/选择窗口已打开。");
                return;
            }
            _captureUiBusy = true;
            _recentWindow?.SuspendForCapture();
            try
            {
                ClosePreviewWindow();
                _log?.Info("Capture overlay begin: capturing virtual screen");
                var frame = _screenshots.CaptureVirtualScreen();
                _log?.Info($"Capture overlay frame ready: {frame.Bounds.Width}x{frame.Bounds.Height}");
                var overlay = new CaptureOverlayWindow(frame, initialMode, _log, _settings.Current.NumberLabelEnabled, _settings.Current.RecordCountdownSeconds);
                _log?.Info("Capture overlay window constructed, showing dialog");
                overlay.ShowDialog();
                _log?.Info($"Capture overlay closed: action={overlay.Action}");
                if (overlay.LongCaptureRegion != null)
                {
                    var region = overlay.LongCaptureRegion.Value;
                    var longImage = await ScrollCaptureService.RunAsync(region, _log);
                    if (longImage != null)
                    {
                        _log.Info($"Scroll capture image ready: {longImage.PixelWidth}x{longImage.PixelHeight} region=({region.X},{region.Y},{region.Width},{region.Height})");
                        SaveCapturedImage(longImage);
                    }
                    else _log.Info("Scroll capture cancelled or too short");
                }
                else if (overlay.Action == CaptureAction.Screenshot && overlay.ResultImage != null)
                {
                    SaveOverlayScreenshot(overlay);
                }
                else if (overlay.Action == CaptureAction.Pin && overlay.ResultImage != null)
                {
                    ShowPinnedImage(overlay.ResultImage, overlay.ResultBaseImage ?? overlay.ResultImage, overlay.ResultAnnotations, overlay.SelectedRegion, overlay.PixelScale);
                }
                else if (overlay.Action == CaptureAction.Record && overlay.SelectedMonitor != null)
                {
                    // The unified overlay already showed the countdown (settings.RecordCountdownSeconds,
                    // default 1s) while keeping the selection frame visible, so start recording immediately.
                    await StartRecordingSafeAsync(overlay.SelectedRegion, overlay.SelectedMonitor, false);
                }
                else
                {
                    _log.Info("Capture overlay cancelled");
                }
            }
            catch (Exception ex)
            {
                _log.Error("截图/录屏框选失败", ex);
                _tray?.ShowTip("截图/录屏失败：" + ex.Message, System.Windows.Forms.ToolTipIcon.Error);
                ShowError("截图/录屏失败", ex);
            }
            finally
            {
                _captureUiBusy = false;
                _recentWindow?.ResumeAfterCapture();
            }
        }

        void SaveOverlayScreenshot(CaptureOverlayWindow overlay) => SaveCapturedImage(overlay.ResultImage);

        void SaveCapturedImage(BitmapSource image)
        {
            if (image == null) return;
            if (_settings.Current.AutoSaveScreenshot == false)
            {
                bool copiedOnly = ClipboardService.SetImage(image);
                _log?.Info("Screenshot copied only (auto-save disabled): clipboard=" + copiedOnly);
                return;
            }
            string path = _screenshots.SavePng(image, _settings.Current.ScreenshotDir, out string err, _settings.Current.ScreenshotNameTemplate);
            if (path == null)
            {
                ShowError("截图保存失败", new IOException(err ?? "未知错误"));
                return;
            }
            bool clip = ClipboardService.SetImageAndFile(image, path);
            if (clip) _log.Info("Screenshot clipboard copy OK: " + path);
            else _log.Warn("Screenshot clipboard copy failed: " + path);
            _recentStore?.Add(path);
            // Deliberately no tray balloon / system sound after screenshots: the bottom-left preview
            // window already gives quiet visual feedback, and a right-bottom popup+sound is jarring.
            ShowScreenshotPreview(path, image, clip);
        }

        /// <summary>把最近/暂存行里的图片重新还原为置顶贴图窗口（浮在最上层，可再次编辑/暂存）。</summary>
        void PinExistingFile(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    _recentStore?.RemoveEntry(path ?? "");
                    _stagedStore?.RemoveEntry(path ?? "");
                    return;
                }
                BitmapSource source;
                try { source = LoadBitmapSource(path); }
                catch (Exception ex)
                {
                    _log?.Warn("读取待置顶图片失败: " + ex.Message);
                    return;
                }
                if (source == null) return;
                BitmapSource baseImage = source;
                var annotations = new List<AnnotationSnapshot>();
                try
                {
                    if (_editStore != null && _editStore.TryLoad(path, out var sidecarBase, out var sidecarAnnotations))
                    {
                        if (sidecarBase != null) baseImage = sidecarBase;
                        if (sidecarAnnotations != null) annotations = sidecarAnnotations;
                    }
                }
                catch { }

                double dpiScale = 1.0;
                try
                {
                    var d = System.Windows.Media.VisualTreeHelper.GetDpi(_recentWindow);
                    if (d.DpiScaleY > 0.1) dpiScale = d.DpiScaleY;
                }
                catch { }
                if (dpiScale <= 0.1)
                {
                    try { uint dpi = NativeMethods.GetDpiForSystem(); if (dpi > 0) dpiScale = dpi / 96.0; } catch { }
                }

                Rectangle area;
                try
                {
                    NativeMethods.GetCursorPos(out var pt);
                    area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).WorkingArea;
                }
                catch { area = MonitorService.GetVirtualScreenBounds(); }
                int w = Math.Max(1, source.PixelWidth), h = Math.Max(1, source.PixelHeight);
                int x = area.Left + Math.Max(0, (area.Width - w) / 2);
                int y = area.Top + Math.Max(0, (area.Height - h) / 2);
                ShowPinnedImage(source, baseImage, annotations, new Rectangle(x, y, w, h), dpiScale);
                _log?.Info($"Existing file restored as pinned window: {path} ({w}x{h})");
            }
            catch (Exception ex)
            {
                _log?.Warn("还原置顶窗口失败: " + ex.Message);
            }
        }

        void ShowPinnedImage(BitmapSource image, BitmapSource baseImage, List<AnnotationSnapshot> annotations, Rectangle region, double dpiScale)
        {
            if (image == null) return;
            try
            {
                var pin = new PinnedImageWindow(image, baseImage ?? image, annotations, region, dpiScale, _settings?.Current.ScreenshotDir, _log, _settings?.Current.PinOpacity ?? 1.0, _settings?.Current.PinFadeOnBlur ?? true);
                _pinWindows.Add(pin);
                pin.Closed += (s, e) => _pinWindows.Remove(pin);
                pin.EditRequested += p => Dispatcher.BeginInvoke(new Action(() => _ = EditPinnedImageAsync(p)));
                pin.StageRequested += p => Dispatcher.BeginInvoke(new Action(() => StagePinnedImage(p)));
                pin.OpacityChanged += op => { try { _settings?.Update(s => s.PinOpacity = op); } catch { } };
                pin.FadeOnBlurChanged += fade => { try { _settings?.Update(s => s.PinFadeOnBlur = fade); } catch { } };
                pin.Show();
                try
                {
                    pin.Activate();
                    pin.Dispatcher.BeginInvoke(new Action(() => { try { pin.Activate(); pin.Focus(); } catch { } }), DispatcherPriority.ApplicationIdle);
                }
                catch { }
                _log.Info($"Pin created: image={image.PixelWidth}x{image.PixelHeight} region=({region.X},{region.Y},{region.Width},{region.Height})");
            }
            catch (Exception ex)
            {
                _log.Error("创建置顶贴图失败", ex);
                ShowError("创建置顶贴图失败", ex);
            }
        }

        void ShowScreenshotPreview(string path, BitmapSource image, bool copied = true)
        {
            if (image == null) return;
            int w = image.PixelWidth, h = image.PixelHeight;
            string hint = copied ? "单击可再次复制图片" : "复制到剪贴板失败 · 单击重试";
            ShowPreviewWindow(() => new CapturePreviewWindow(path, image, false,
                hint, $"{w} × {h}", _log,
                movedPath => _recentStore?.RemoveEntry(movedPath)));
        }

        void ShowRecordingPreview(RecordingResult r)
        {
            double mb = r.SizeBytes / 1048576.0;
            var durSpan = TimeSpan.FromSeconds(Math.Round(Math.Max(0, r.Duration.TotalSeconds)));
            string dur = durSpan.TotalHours >= 1 ? durSpan.ToString(@"hh\:mm\:ss") : durSpan.ToString(@"mm\:ss");
            string hint = $"{r.Duration.TotalSeconds:F1}s · {mb:F1} MB · 双击播放";
            ShowPreviewWindow(() => new CapturePreviewWindow(r.Path, null, true, hint, dur, _log));
        }

        void ShowPreviewWindow(Func<CapturePreviewWindow> factory)
        {
            if (_settings == null || !_settings.Current.ShowPreviewAfterCapture) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ClosePreviewWindow();
                try
                {
                    var w = factory();
                    _previewWindow = w;
                    w.Closed += (s, e) => { if (ReferenceEquals(_previewWindow, w)) _previewWindow = null; };
                    w.Show();
                }
                catch (Exception ex)
                {
                    _log?.Warn("显示预览小窗失败: " + ex.Message);
                }
            }));
        }

        void ClosePreviewWindow()
        {
            var w = _previewWindow;
            _previewWindow = null;
            if (w == null) return;
            try
            {
                if (w.Dispatcher.CheckAccess()) w.Close();
                else w.Dispatcher.BeginInvoke(new Action(() => { try { w.Close(); } catch { } }));
            }
            catch { }
        }

        async Task RunScreenshotFullAsync()
        {
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "正在录屏中，暂时不能截图。" : "截图/选择窗口已打开。");
                return;
            }
            _captureUiBusy = true;
            _recentWindow?.SuspendForCapture();
            try
            {
                ClosePreviewWindow();
                var mon = MonitorService.FromCursor();
                var frame = _screenshots.CaptureScreenRect(mon.Bounds);
                if (_settings.Current.AutoSaveScreenshot == false)
                {
                    bool copiedOnly = ClipboardService.SetImage(frame.Image);
                    _log.Info($"Fullscreen screenshot copied only (auto-save disabled): clipboard={copiedOnly}");
                    return;
                }
                string path = _screenshots.SavePng(frame.Image, _settings.Current.ScreenshotDir, out string err, _settings.Current.ScreenshotNameTemplate);
                if (path == null)
                {
                    ShowError("全屏截图保存失败", new IOException(err ?? "未知错误"));
                    return;
                }
                bool clip = ClipboardService.SetImageAndFile(frame.Image, path);
                _log.Info($"Fullscreen screenshot: monitor={mon.DisplayLabel} path={path} clipboard={clip}");
                if (!clip) _log.Warn("Fullscreen screenshot clipboard copy failed: " + path);
                _recentStore?.Add(path);
                ShowScreenshotPreview(path, frame.Image, clip);
            }
            catch (Exception ex)
            {
                _log.Error("全屏截图失败", ex);
                ShowError("全屏截图失败", ex);
            }
            finally
            {
                _captureUiBusy = false;
                _recentWindow?.ResumeAfterCapture();
            }
            await Task.CompletedTask;
        }

        // ------------------------------------------------------------ recordings

        async Task RunRecordFullAsync()
        {
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "已经在录屏中。" : "截图/选择窗口已打开。");
                return;
            }
            _captureUiBusy = true;
            try
            {
                ClosePreviewWindow();
                var mon = MonitorService.FromCursor();
                await StartRecordingSafeAsync(mon.Bounds, mon, true);
            }
            catch (Exception ex)
            {
                _log.Error("全屏录屏准备失败", ex);
                ShowError("全屏录屏失败", ex);
            }
            finally { _captureUiBusy = false; }
        }

        async Task RunRecordMonitorAsync(int index)
        {
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "已经在录屏中。" : "截图/选择窗口已打开。");
                return;
            }
            var monitors = MonitorService.Enumerate();
            if (index < 0 || index >= monitors.Count)
            {
                _tray?.ShowTip("指定的显示器不存在。", System.Windows.Forms.ToolTipIcon.Warning);
                return;
            }
            _captureUiBusy = true;
            try
            {
                ClosePreviewWindow();
                var mon = monitors[index];
                await StartRecordingSafeAsync(mon.Bounds, mon, true);
            }
            catch (Exception ex)
            {
                _log.Error("指定显示器录屏失败", ex);
                ShowError("录屏失败", ex);
            }
            finally { _captureUiBusy = false; }
        }

        async Task StartRecordingSafeAsync(Rectangle region, MonitorInfo mon, bool countdown)
        {
            try
            {
                bool started = await _recording.StartAsync(region, mon, _settings.Current, countdown);
                if (started) { WriteActiveRecordingMarker(); _log.Info($"Recording UI active: region=({region.X},{region.Y},{region.Width},{region.Height}) monitor={mon.DisplayLabel}"); }
            }
            catch (Exception ex)
            {
                _log.Error("录屏启动失败", ex);
                _tray?.ShowTip("录屏失败：" + ShortMessage(ex.Message), System.Windows.Forms.ToolTipIcon.Error);
                ShowError("录屏失败", ex);
            }
        }

        async Task StopRecordingFromCommandAsync()
        {
            if (!_recording.IsRecording)
            {
                _tray?.ShowTip("当前没有正在进行的录屏。");
                return;
            }
            await _recording.StopAsync();
        }

        string ActiveRecordingMarker => Path.Combine(Path.GetDirectoryName(_settings?.ConfigPath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CaptureSMX", "settings.json")) ?? ".", "active-recording.json");

        void WriteActiveRecordingMarker()
        {
            try
            {
                string activePath = _recording?.Active?.OutputPath;
                if (string.IsNullOrEmpty(activePath)) return;
                File.WriteAllText(ActiveRecordingMarker, activePath);
            }
            catch (Exception ex) { _log?.Warn("写入录制中标记失败: " + ex.Message); }
        }

        void ClearActiveRecordingMarker()
        {
            try { if (File.Exists(ActiveRecordingMarker)) File.Delete(ActiveRecordingMarker); } catch { }
        }

        /// <summary>上次异常退出（崩溃 / 断电）时留下的未完成录制：若文件存在且非空，收进最近栏并记录日志。</summary>
        void RecoverInterruptedRecording()
        {
            try
            {
                string marker = ActiveRecordingMarker;
                if (!File.Exists(marker)) return;
                string path = File.ReadAllText(marker).Trim();
                ClearActiveRecordingMarker();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                var fi = new FileInfo(path);
                if (fi.Length < 1024) return;
                if (!RecentScreenshotStore.IsSupportedFile(path)) return;
                _recentStore?.Add(path);
                _log?.Warn($"Recovered interrupted recording from previous session: {path} ({fi.Length} bytes)");
            }
            catch (Exception ex) { _log?.Warn("恢复中断录制失败: " + ex.Message); }
        }

        void OnRecordingSaved(RecordingResult r)
        {
            ClearActiveRecordingMarker();
            bool copyFile = _settings?.Current?.CopyRecordingToClipboard ?? true;
            bool clip = copyFile ? ClipboardService.SetFile(r.Path) : ClipboardService.SetText(r.Path);
            string name = Path.GetFileName(r.Path);
            double mb = r.SizeBytes / 1048576.0;
            _log.Info($"Recording saved UI: path={r.Path} size={r.SizeBytes} duration={r.Duration.TotalSeconds:F1}s fps={r.FrameRate} softwareFallback={r.UsedSoftwareFallback} clipboardFile={copyFile && clip} clipboard={clip}");
            string tipBody = clip
                ? (copyFile ? $"录屏已保存，成品文件已复制到剪贴板（可直接粘贴）\n{name} · {mb:F1} MB · {r.Duration.TotalSeconds:F1}s"
                            : $"录屏已保存，文件路径已复制到剪贴板\n{name} · {mb:F1} MB · {r.Duration.TotalSeconds:F1}s")
                : $"录屏已保存，但复制到剪贴板失败\n{name} · {mb:F1} MB";
            if (!string.IsNullOrWhiteSpace(r.Notes)) tipBody += "\n" + ShortMessage(r.Notes);
            if (clip) _tray?.ShowTip(tipBody);
            else _tray?.ShowTip(tipBody, System.Windows.Forms.ToolTipIcon.Warning);
            _recentStore?.Add(r.Path);
            ShowRecordingPreview(r);
        }

        void OnRecordingFailed(Exception ex)
        {
            ClearActiveRecordingMarker();
            string msg = ShortMessage(ex.Message);
            _tray?.ShowTip("录屏保存失败：" + msg, System.Windows.Forms.ToolTipIcon.Error);
            ShowError("录屏失败", ex);
        }

        // ------------------------------------------------------------ image re-edit

        static BitmapSource LoadBitmapSource(string path)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        static void WritePngFile(BitmapSource image, string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                encoder.Save(fs);
            File.Move(tmp, path, true);
        }

        // ------------------------------------------------------------ 暂存（第一行）

        /// <summary>暂存文件独立目录：截图目录的同级 Staged 文件夹，清空截图与录屏（Screenshots/Recordings）时不会波及暂存。</summary>
        string StagedDir
        {
            get
            {
                try
                {
                    string ss = _settings?.Current?.ScreenshotDir ?? "";
                    string parent = Path.GetDirectoryName(ss.TrimEnd('\\', '/'));
                    if (string.IsNullOrWhiteSpace(parent)) return Path.Combine(ss, "Staged");
                    return Path.Combine(parent, "Staged");
                }
                catch { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CaptureSMX", "Staged"); }
            }
        }

        void StageExistingFile(string sourcePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                {
                    _recentStore?.RemoveEntry(sourcePath ?? "");
                    return;
                }
                string stagedDir = StagedDir;
                Directory.CreateDirectory(stagedDir);
                string srcFull = Path.GetFullPath(sourcePath);
                string stagedRoot = Path.GetFullPath(stagedDir).TrimEnd('\\') + "\\";
                if (srcFull.StartsWith(stagedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    _stagedStore?.Add(srcFull);
                    _log?.Info("Staged item already in staged dir: " + srcFull);
                    return;
                }
                string ext = Path.GetExtension(srcFull);
                string name = Path.GetFileNameWithoutExtension(srcFull);
                string dest = Path.Combine(stagedDir, name + ext);
                if (File.Exists(dest))
                    dest = Path.Combine(stagedDir, name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ext);
                // 暂存 = 把文件从截图/录屏目录移到 Staged 目录，并从「最近」行移除（不再留在第 2 行）
                try
                {
                    File.Move(srcFull, dest);
                }
                catch
                {
                    File.Copy(srcFull, dest, false);
                    try
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                            srcFull,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    }
                    catch { try { File.Delete(srcFull); } catch { } }
                }
                try { _editStore?.Move(srcFull, dest); } catch { }
                _recentStore?.RemoveEntry(srcFull);
                _stagedStore?.Add(dest);
                _log?.Info($"Staged item moved: {srcFull} -> {dest}");
            }
            catch (Exception ex)
            {
                _log?.Warn("暂存失败: " + ex.Message);
            }
        }

        /// <summary>移出暂存：把文件从 Staged 移回截图 / 录屏目录，并按原来的时间顺序插回「最近」行。</summary>
        void UnstageFile(string stagedPath)
        {
            try
            {
                if (!RestoreStagedFileToRecent(stagedPath)) _stagedStore?.RemoveEntry(stagedPath ?? "");
            }
            catch (Exception ex)
            {
                _log?.Warn("移出暂存失败: " + ex.Message);
            }
        }

        /// <summary>把 Staged 目录里的文件移回截图 / 录屏目录并按时间顺序插回最近行（含标注 sidecar 迁移）。</summary>
        bool RestoreStagedFileToRecent(string stagedPath)
        {
            if (string.IsNullOrWhiteSpace(stagedPath) || !File.Exists(stagedPath)) return false;
            string src = Path.GetFullPath(stagedPath);
            bool isVideo = RecentScreenshotStore.IsVideo(src);
            string dir = isVideo ? _settings.Current.VideoDir : _settings.Current.ScreenshotDir;
            Directory.CreateDirectory(dir);
            string ext = Path.GetExtension(src);
            string name = Path.GetFileNameWithoutExtension(src);
            // 暂存时如遇重名被追加过 _yyyyMMdd_HHmmss_fff 后缀（形如 Screenshot_..._yyyyMMdd_HHmmss_fff），这里优先还原原文件名
            var m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*)_\d{8}_\d{6}_\d{3}$");
            if (m.Success && System.Text.RegularExpressions.Regex.IsMatch(m.Groups[1].Value, @"^(Screenshot|Recording)_\d{8}_\d{6}_\d{3}$"))
                name = m.Groups[1].Value;
            string dest = Path.Combine(dir, name + ext);
            if (File.Exists(dest))
                dest = Path.Combine(dir, name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ext);
            try
            {
                File.Move(src, dest);
            }
            catch
            {
                File.Copy(src, dest, false);
                try { File.Delete(src); } catch { }
            }
            try { _editStore?.Move(src, dest); } catch { }
            _stagedStore?.RemoveEntry(src);
            _recentStore?.InsertByTime(dest, RecentScreenshotStore.GetItemTime(dest));
            _log?.Info($"Staged file restored to recent: {src} -> {dest}");
            return true;
        }

        /// <summary>把 Staged 目录里不在暂存列表中的散落文件（旧版「移出暂存」只移出列表留下的）移回最近行。</summary>
        void RecoverOrphanedStagedFiles()
        {
            try
            {
                string stagedDir = StagedDir;
                if (!Directory.Exists(stagedDir)) return;
                var listed = new HashSet<string>(_stagedStore.Snapshot(), StringComparer.OrdinalIgnoreCase);
                var files = new DirectoryInfo(stagedDir).GetFiles("*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => RecentScreenshotStore.IsSupportedFile(f.FullName) && !listed.Contains(f.FullName))
                    .OrderBy(f => f.LastWriteTimeUtc)
                    .ToList();
                // 同一张图的重名副本（旧版复制暂存留下的）只恢复一次，多余的重复件移到回收站
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in _recentStore.Snapshot())
                {
                    try { seen.Add(RecentScreenshotStore.GetItemTime(p).Ticks + "|" + new FileInfo(p).Length); } catch { }
                }
                foreach (var f in files)
                {
                    string key = RecentScreenshotStore.GetItemTime(f.FullName).Ticks + "|" + f.Length;
                    if (!seen.Add(key))
                    {
                        _log?.Info("Orphan staged duplicate skipped (already in recent), moving stray copy to recycle bin: " + f.FullName);
                        try
                        {
                            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                                f.FullName,
                                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        }
                        catch { }
                        continue;
                    }
                    _log?.Info("Recovering orphaned staged file back to recent: " + f.FullName);
                    RestoreStagedFileToRecent(f.FullName);
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("回收散落暂存文件失败: " + ex.Message);
            }
        }

        void StagePinnedImage(PinnedImageWindow pin)
        {
            if (pin == null) return;
            try
            {
                var image = pin.CurrentImage;
                if (image == null) return;
                string stagedDir = StagedDir;
                Directory.CreateDirectory(stagedDir);
                string path = Path.Combine(stagedDir, "Staged_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                WritePngFile(image, path);
                try { _editStore?.Save(path, pin.CurrentBaseImage ?? image, pin.CurrentAnnotations); } catch { }
                _stagedStore?.Add(path);
                _log?.Info($"Pinned image staged: {path} ({image.PixelWidth}x{image.PixelHeight})");
                pin.ShowStatus("已暂存 ✓");
            }
            catch (Exception ex)
            {
                _log?.Warn("暂存置顶图片失败: " + ex.Message);
                try { pin.ShowStatus("暂存失败：" + ShortMessage(ex.Message)); } catch { }
            }
        }

        void EditScreenshotFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                _recentStore?.RemoveEntry(path ?? "");
                return;
            }
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "正在录屏中，暂时不能编辑截图。" : "请先完成当前截图/选择。");
                return;
            }
            BitmapSource source;
            List<AnnotationSnapshot> existingAnnotations = new();
            if (_editStore != null && _editStore.TryLoad(path, out var sidecarBase, out var sidecarAnnotations))
            {
                source = sidecarBase;
                existingAnnotations = sidecarAnnotations;
            }
            else
            {
                try { source = LoadBitmapSource(path); }
                catch (Exception ex)
                {
                    _log?.Warn("读取待编辑截图失败: " + ex.Message);
                    _tray?.ShowTip("读取截图失败：" + ShortMessage(ex.Message), System.Windows.Forms.ToolTipIcon.Error);
                    return;
                }
            }
            _captureUiBusy = true;
            _recentWindow?.SuspendForCapture();
            try
            {
                ClosePreviewWindow();
                var overlay = new CaptureOverlayWindow(source, path, _log, _settings.Current.NumberLabelEnabled, existingAnnotations);
                overlay.ShowDialog();
                if (overlay.Action == CaptureAction.Screenshot && overlay.ResultImage != null)
                {
                    WritePngFile(overlay.ResultImage, path);
                    try { ClipboardService.SetImageAndFile(overlay.ResultImage, path); } catch { }
                    _editStore?.Save(path, overlay.ResultBaseImage ?? source, overlay.ResultAnnotations);
                    _log.Info($"Screenshot re-edited: {path} ({overlay.ResultImage.PixelWidth}x{overlay.ResultImage.PixelHeight}, annotations={overlay.ResultAnnotations.Count})");
                    // 原地保存：只让所在的那一行（最近 / 暂存）刷新缩略图，不把条目挪到别的行或改变顺序
                    _recentStore?.Touch(path);
                    _stagedStore?.Touch(path);
                }
                else if (overlay.Action == CaptureAction.Pin && overlay.ResultImage != null)
                {
                    ShowPinnedImage(overlay.ResultImage, overlay.ResultBaseImage ?? source, overlay.ResultAnnotations, overlay.SelectedRegion, overlay.PixelScale);
                    _log.Info($"Screenshot pinned from editor: {path} annotations={overlay.ResultAnnotations.Count}");
                }
                else
                {
                    _log.Info("Screenshot edit cancelled: " + path);
                }
            }
            catch (Exception ex)
            {
                _log?.Error("二次编辑截图失败", ex);
                ShowError("编辑截图失败", ex);
            }
            finally
            {
                _captureUiBusy = false;
                _recentWindow?.ResumeAfterCapture();
            }
        }

        async Task EditPinnedImageAsync(PinnedImageWindow pin)
        {
            if (pin == null || pin.CurrentImage == null) return;
            if (_captureUiBusy || _recording.IsRecording)
            {
                _tray?.ShowTip(_recording.IsRecording ? "正在录屏中，暂时不能编辑贴图。" : "请先完成当前截图/选择。");
                return;
            }
            BitmapSource source = pin.CurrentBaseImage ?? pin.CurrentImage;
            var existingAnnotations = pin.CurrentAnnotations;
            _captureUiBusy = true;
            _recentWindow?.SuspendForCapture();
            var others = _pinWindows.Where(p => !ReferenceEquals(p, pin)).ToList();
            foreach (var p in others) { try { p.Topmost = false; } catch { } }
            pin.HideForEdit();
            BitmapSource edited = null;
            BitmapSource editedBase = null;
            List<AnnotationSnapshot> editedAnnotations = null;
            try
            {
                var overlay = new CaptureOverlayWindow(source, "", _log, _settings.Current.NumberLabelEnabled, existingAnnotations);
                overlay.ShowDialog();
                if (overlay.Action == CaptureAction.Screenshot && overlay.ResultImage != null)
                {
                    edited = overlay.ResultImage;
                    editedBase = overlay.ResultBaseImage ?? source;
                    editedAnnotations = overlay.ResultAnnotations;
                    _log.Info($"Pinned image re-edited: {edited.PixelWidth}x{edited.PixelHeight} annotations={editedAnnotations.Count}");
                }
                else if (overlay.Action == CaptureAction.Pin && overlay.ResultImage != null)
                {
                    ShowPinnedImage(overlay.ResultImage, overlay.ResultBaseImage ?? source, overlay.ResultAnnotations, overlay.SelectedRegion, overlay.PixelScale);
                    _log.Info($"Pinned image duplicated as new pin: annotations={overlay.ResultAnnotations.Count}");
                }
                else
                {
                    _log.Info("Pinned image edit cancelled");
                }
            }
            catch (Exception ex)
            {
                _log?.Error("二次编辑置顶贴图失败", ex);
                ShowError("编辑贴图失败", ex);
            }
            finally
            {
                pin.RestoreAfterEdit(edited, editedBase, editedAnnotations);
                foreach (var p in others) { try { p.Topmost = true; } catch { } }
                _captureUiBusy = false;
                _recentWindow?.ResumeAfterCapture();
            }
            await Task.CompletedTask;
        }

        // ------------------------------------------------------------ settings / misc

        void ShowSettings()
        {
            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
                _settingsWindow.Activate();
                return;
            }
            var win = new SettingsWindow(_settings, _log, ApplySettings, () => _ = InstallUpdateAndExitAsync());
            _settingsWindow = win;
            win.Closed += (s, e) => { if (ReferenceEquals(_settingsWindow, win)) _settingsWindow = null; };
            win.Show();
            win.Activate();
            WindowPlacement.ForceForeground(win);
        }

        string ApplySettings(AppSettings draft)
        {
            var errors = draft.Validate();
            if (errors.Count > 0) return string.Join(" ", errors);
            var old = _settings.Current.Clone();
            var hotkeyErrors = _hotkeys.RegisterAll(draft);
            if (hotkeyErrors.Count > 0)
            {
                _hotkeys.RegisterAll(old);
                return string.Join(" ", hotkeyErrors);
            }
            bool startupOk = StartupService.SetEnabled(draft.AutoStart, _log);
            if (!startupOk)
            {
                _hotkeys.RegisterAll(old);
                return "写入开机自启注册表项失败，请查看日志。";
            }
            _settings.Save(draft);
            if (_settingsWindow != null) _settingsWindow.Topmost = draft.TopMost;
            try
            {
                _recentStore?.SetMaxItems(Math.Clamp(draft.RecentMaxItems, 4, 100));
                _stagedStore?.SetMaxItems(Math.Max(50, draft.RecentMaxItems));
            }
            catch (Exception ex) { _log?.Warn("应用最近列表条数失败: " + ex.Message); }
            foreach (var pin in _pinWindows.ToArray())
            {
                try { pin.ApplySettings(draft.PinOpacity, draft.PinFadeOnBlur); } catch { }
            }
            if (draft.CleanupDays > 0) _ = RunAutoCleanupAsync(draft.CleanupDays, draft.ScreenshotDir, draft.VideoDir);
            return null;
        }

        void CloseAllPins()
        {
            var pins = _pinWindows.ToArray();
            foreach (var p in pins)
            {
                try { p.Close(); } catch { }
            }
            _log?.Info($"Closed all pins: {pins.Length}");
        }

        void OpenFolderInExplorer(string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) return;
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { _log?.Warn("打开目录失败: " + ex.Message); }
        }

        /// <summary>自动清理截图 / 录屏目录里超过 N 天的旧文件（不动暂存目录）。</summary>
        async Task RunAutoCleanupAsync(int days, string screenshotDir, string videoDir)
        {
            if (days <= 0) return;
            try
            {
                var cutoff = DateTime.Now.AddDays(-days);
                var result = await Task.Run(() =>
                {
                    int deleted = 0;
                    long bytes = 0;
                    foreach (var dir in new[] { screenshotDir, videoDir })
                    {
                        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                        {
                            try
                            {
                                var fi = new FileInfo(f);
                                if (fi.LastWriteTime >= cutoff) continue;
                                long len = fi.Length;
                                try
                                {
                                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f,
                                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                                }
                                catch { File.Delete(f); }
                                deleted++; bytes += len;
                            }
                            catch { }
                        }
                    }
                    return (Deleted: deleted, Bytes: bytes);
                });
                _recentStore?.RefreshExistence();
                _log?.Info($"Auto cleanup finished: days={days} deleted={result.Deleted} bytes={result.Bytes}");
            }
            catch (Exception ex) { _log?.Warn("自动清理失败: " + ex.Message); }
        }

        void ToggleAutoStart()
        {
            var draft = _settings.Current.Clone();
            draft.AutoStart = !draft.AutoStart;
            string err = ApplySettings(draft);
            if (!string.IsNullOrEmpty(err))
            {
                _tray?.ShowTip("设置开机自启失败：" + err, System.Windows.Forms.ToolTipIcon.Error);
                return;
            }
            _tray?.ShowTip(draft.AutoStart ? "已开启开机自启。" : "已关闭开机自启。");
        }

        async Task ClearStorageAsync()
        {
            if (_recording.IsRecording)
            {
                _tray?.ShowTip("正在录屏中，请先停止录屏再清空。", System.Windows.Forms.ToolTipIcon.Warning);
                return;
            }
            string ssDir = _settings.Current.ScreenshotDir;
            string vDir = _settings.Current.VideoDir;
            try
            {
                var result = await Task.Run(() =>
                {
                    var ss = StorageService.ClearDirectory(ssDir);
                    var vd = StorageService.ClearDirectory(vDir);
                    return (Files: ss.Deleted + vd.Deleted, Bytes: ss.Bytes + vd.Bytes);
                });
                _recentStore?.RefreshExistence();
                _tray?.ShowTip($"已清空截图与录屏：{result.Files} 个文件，释放 {StorageService.FormatBytes(result.Bytes)}。");
                _log?.Info($"Storage cleared: files={result.Files} bytes={result.Bytes}");
            }
            catch (Exception ex)
            {
                _log?.Error("清空缓存失败", ex);
                _tray?.ShowTip("清空缓存失败：" + ex.Message, System.Windows.Forms.ToolTipIcon.Error);
            }
        }

        async Task InstallUpdateAndExitAsync()
        {
            try
            {
                var r = UpdateService.LastResult;
                if (r == null || !UpdateService.IsDownloaded(r))
                {
                    _tray?.ShowTip("更新包尚未下载完成，请重新下载。", System.Windows.Forms.ToolTipIcon.Warning);
                    return;
                }
                if (_recording != null && _recording.IsRecording)
                {
                    _tray?.ShowTip("正在录屏中，请先停止录屏再安装更新。", System.Windows.Forms.ToolTipIcon.Warning);
                    return;
                }
                string sourceDir = await UpdateService.ExtractDownloadedAsync(r);
                if (!UpdateService.LaunchInstaller(sourceDir, out string err))
                {
                    _tray?.ShowTip("启动更新安装失败：" + ShortMessage(err), System.Windows.Forms.ToolTipIcon.Error);
                    return;
                }
                _log?.Info($"Update installer launched, exiting for version {r.LatestVersion}");
                await ExitAsync();
            }
            catch (Exception ex)
            {
                _log?.Error("安装更新失败", ex);
                ShowError("安装更新失败", ex);
            }
        }

        async Task ExitAsync()
        {
            if (_exiting) return;
            _exiting = true;
            try
            {
                if (_recording != null && _recording.IsRecording) await _recording.StopAsync();
            }
            catch (Exception ex) { _log?.Error("退出前停止录屏失败", ex); }
            Shutdown(0);
        }

        void ShowError(string title, Exception ex)
        {
            try
            {
                string msg = $"{title}：{ex.Message}\n错误码：0x{ex.HResult:X8}\n\n日志：{_log?.CurrentLogPath}";
                MessageBox.Show(msg, "CaptureSMX", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
        }

        static string ShortMessage(string s)
        {
            if (string.IsNullOrEmpty(s)) return "未知错误";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 140 ? s.Substring(0, 137) + "..." : s;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { ClosePreviewWindow(); } catch { }
            try { _recentWindow?.Close(); } catch { }
            try
            {
                foreach (var p in _pinWindows.ToArray())
                {
                    try { p.Close(); } catch { }
                }
                _pinWindows.Clear();
            }
            catch { }
            _log?.Info("CaptureSMX exiting");
            try { _hotkeys?.Dispose(); } catch { }
            try { _tray?.Dispose(); } catch { }
            try { _single?.Dispose(); } catch { }
            base.OnExit(e);
        }
    }
}
