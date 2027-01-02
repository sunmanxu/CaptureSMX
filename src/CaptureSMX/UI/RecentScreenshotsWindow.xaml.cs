using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Services;
using Path = System.Windows.Shapes.Path;

namespace CaptureSMX.UI
{
    public partial class RecentScreenshotsWindow : Window
    {
        const int WH_MOUSE_LL = 14;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_RBUTTONDOWN = 0x0204;
        const int WM_MBUTTONDOWN = 0x0207;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string lpModuleName);

        readonly RecentScreenshotStore _store;        // 第二行：最近（自动记录）
        readonly RecentScreenshotStore _stagedStore;  // 第一行：暂存（手动保存，长期保留）
        readonly Logger _log;
        const int VisibleThumbSlots = 8;      // 每行一屏最多显示 8 个缩略图，多出的用滚轮左右滑动查看
        const double ThumbSlotWidth = 74.0;   // 缩略图 68 + 左右 Margin 3+3
        bool _captureHidden;
        bool _wasVisibleBeforeCapture;
        bool _pressed;
        bool _dragging;
        string _pressPath;
        Point _dragStart;
        ContextMenu _thumbMenu;
        bool _thumbMenuOpen;
        bool _panning;
        double _panStartX;
        double _panStartOffset;
        ScrollViewer _panTarget;
        readonly List<Border> _itemBorders = new();
        IntPtr _clickAwayHook;
        LowLevelMouseProc _clickAwayProc;
        readonly Queue<(string Path, Image Target)> _videoThumbQueue = new();
        readonly Dictionary<string, BitmapSource> _videoThumbCache = new(StringComparer.OrdinalIgnoreCase);
        MediaPlayer _videoThumbPlayer;
        Image _videoThumbTarget;
        string _videoThumbPath;
        DispatcherTimer _videoThumbTimer;

        public event Action<string> EditRequested;
        /// <summary>Raised when an image thumbnail should be restored as a topmost pinned window (handled by App).</summary>
        public event Action<string> PinRequested;
        /// <summary>Raised when a recent-row item should be moved into the staged row (handled by App).</summary>
        public event Action<string> StageRequested;
        /// <summary>Raised when a staged item is taken out of staging and should go back to the recent row in time order (handled by App).</summary>
        public event Action<string> UnstageRequested;

        public RecentScreenshotsWindow(RecentScreenshotStore store, RecentScreenshotStore stagedStore, Logger log)
        {
            InitializeComponent();
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _stagedStore = stagedStore ?? throw new ArgumentNullException(nameof(stagedStore));
            _log = log;
            _store.Changed += OnStoreChanged;
            _stagedStore.Changed += OnStoreChanged;
            Loaded += (s, e) => { RefreshFromStore(); PlaceWindow(); };
            SizeChanged += (s, e) => { if (IsLoaded && IsVisible) PlaceWindow(); };
            DpiChanged += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    InvalidateMeasure();
                    UpdateLayout();
                    PlaceWindow();
                }
                catch { }
            }), DispatcherPriority.Loaded);
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible)
                {
                    HoverPopup.IsOpen = false;
                    CloseThumbContextMenu();
                    _panning = false;
                    RemoveClickAwayHook();
                }
                else
                {
                    InstallClickAwayHook();
                }
            };
            PreviewMouseWheel += Window_PreviewMouseWheel;
            PreviewMouseDown += (s, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                var sv = ScrollerUnderMouse();
                if (sv == null || sv.ScrollableWidth <= 0) return;
                _panning = true;
                _panTarget = sv;
                _panStartX = e.GetPosition(this).X;
                _panStartOffset = sv.HorizontalOffset;
                HoverPopup.IsOpen = false;
                try { CaptureMouse(); } catch { }
                e.Handled = true;
            };
            PreviewMouseMove += (s, e) =>
            {
                if (!_panning || _panTarget == null) return;
                if (e.MiddleButton != MouseButtonState.Pressed) { EndPan(); return; }
                double dx = _panStartX - e.GetPosition(this).X;
                _panTarget.ScrollToHorizontalOffset(_panStartOffset + dx);
            };
            PreviewMouseUp += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.Middle) EndPan();
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; HideDock(); }
            };
        }

        void EndPan()
        {
            if (!_panning) return;
            _panning = false;
            _panTarget = null;
            try { ReleaseMouseCapture(); } catch { }
        }

        ScrollViewer ScrollerUnderMouse()
        {
            if (StagedScroll != null && StagedScroll.IsMouseOver) return StagedScroll;
            if (ThumbsScroll != null && ThumbsScroll.IsMouseOver) return ThumbsScroll;
            return null;
        }

        // 滚轮在当前鼠标所在那一行上左右滑动：滚轮（含触控板横向滚动）把列表往左/右滚，两行滚动位置互不影响
        void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var sv = ScrollerUnderMouse();
            if (sv == null || sv.ScrollableWidth <= 0) return;
            double target = sv.HorizontalOffset - e.Delta * 0.75;
            if (target < 0) target = 0;
            if (target > sv.ScrollableWidth) target = sv.ScrollableWidth;
            sv.ScrollToHorizontalOffset(target);
            HoverPopup.IsOpen = false;
            e.Handled = true;
        }

        public void SuspendForCapture()
        {
            bool wasVisible = IsVisible;
            if (wasVisible) _wasVisibleBeforeCapture = true;
            _captureHidden = true;
            CloseThumbContextMenu();
            if (IsVisible) Hide();
        }

        public void ResumeAfterCapture()
        {
            bool restore = _wasVisibleBeforeCapture;
            _wasVisibleBeforeCapture = false;
            _captureHidden = false;
            RefreshFromStore();
            if (restore && HasAnyItem())
            {
                if (!IsVisible) Show();
                PlaceWindow();
                Dispatcher.BeginInvoke(new Action(PlaceWindow), DispatcherPriority.Loaded);
            }
        }

        bool HasAnyItem() => _store.Snapshot().Count > 0 || _stagedStore.Snapshot().Count > 0;

        /// <summary>Right-clicking the tray icon expands the recent screenshots dock on demand.</summary>
        public void ShowFromTray()
        {
            if (_captureHidden) return;
            RefreshFromStore();
            if (_captureHidden) return;
            if (!IsVisible) Show();
            PlaceWindow();
            Dispatcher.BeginInvoke(new Action(PlaceWindow), DispatcherPriority.Loaded);
            _log?.Info("Recent screenshot dock expanded from tray");
        }

        public void HideDock()
        {
            HoverPopup.IsOpen = false;
            CloseThumbContextMenu();
            if (IsVisible) Hide();
            _log?.Info("Recent screenshot dock hidden");
        }

        // ---------------------------------------------------------------- click-away

        void InstallClickAwayHook()
        {
            try
            {
                if (_clickAwayHook != IntPtr.Zero) return;
                _clickAwayProc = OnLowLevelMouse;
                _clickAwayHook = SetWindowsHookEx(WH_MOUSE_LL, _clickAwayProc, GetModuleHandle(null), 0);
            }
            catch (Exception ex)
            {
                _log?.Warn("安装点击外部关闭钩子失败: " + ex.Message);
            }
        }

        void RemoveClickAwayHook()
        {
            if (_clickAwayHook == IntPtr.Zero) return;
            try { UnhookWindowsHookEx(_clickAwayHook); } catch { }
            _clickAwayHook = IntPtr.Zero;
            _clickAwayProc = null;
        }

        IntPtr OnLowLevelMouse(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)
                {
                    // 缩略图右键菜单打开时，点击外部只让菜单自己收起，不连最近栏一起关掉
                    if (_thumbMenuOpen) return CallNextHookEx(_clickAwayHook, nCode, wParam, lParam);
                    try
                    {
                        NativeMethods.GetCursorPos(out var pt);
                        if (IsVisible && !IsPointInside(pt.X, pt.Y))
                        {
                            Dispatcher.BeginInvoke(new Action(HideDock), DispatcherPriority.Background);
                        }
                    }
                    catch { }
                }
            }
            return CallNextHookEx(_clickAwayHook, nCode, wParam, lParam);
        }

        bool IsPointInside(int screenX, int screenY)
        {
            try
            {
                var p = PointFromScreen(new Point(screenX, screenY));
                return p.X >= 0 && p.Y >= 0 && p.X < ActualWidth && p.Y < ActualHeight;
            }
            catch { return false; }
        }

        void OnStoreChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshFromStore));
                return;
            }
            RefreshFromStore();
        }

        public void RefreshFromStore()
        {
            var recentPaths = _store.Snapshot();
            var stagedPaths = _stagedStore.Snapshot();
            HoverPopup.IsOpen = false;
            CloseThumbContextMenu();
            _videoThumbQueue.Clear();
            ThumbsPanel.Children.Clear();
            StagedPanel.Children.Clear();
            _itemBorders.Clear();
            try { ThumbsScroll?.ScrollToHorizontalOffset(0); } catch { }
            try { StagedScroll?.ScrollToHorizontalOffset(0); } catch { }

            FillRow(ThumbsPanel, ThumbsScroll, EmptyText, recentPaths, _store, isStagedRow: false);
            FillRow(StagedPanel, StagedScroll, StagedEmpty, stagedPaths, _stagedStore, isStagedRow: true);

            if (_captureHidden || !IsVisible) return;
            PlaceWindow();
            Dispatcher.BeginInvoke(new Action(PlaceWindow), DispatcherPriority.Loaded);
        }

        void FillRow(StackPanel panel, ScrollViewer scroll, TextBlock empty, List<string> paths,
                     RecentScreenshotStore store, bool isStagedRow)
        {
            if (paths.Count == 0)
            {
                empty.Visibility = Visibility.Visible;
                scroll.Visibility = Visibility.Collapsed;
                return;
            }
            empty.Visibility = Visibility.Collapsed;
            foreach (var path in paths)
            {
                var item = BuildThumb(path, store, isStagedRow);
                if (item != null) panel.Children.Add(item);
            }
            scroll.Visibility = Visibility.Visible;
        }

        FrameworkElement BuildThumb(string path, RecentScreenshotStore store, bool isStagedRow)
        {
            bool isVideo = RecentScreenshotStore.IsVideo(path);
            bool isGif = path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
            bool isAudio = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase);
            bool needsVideoFrame = isVideo && !isGif && !isAudio;
            BitmapSource thumb = null;
            if (!isVideo || isGif)
            {
                try { thumb = LoadBitmap(path, 180); }
                catch (Exception ex)
                {
                    _log?.Warn("加载最近截图缩略图失败: " + ex.Message);
                    return null;
                }
            }

            var image = new Image
            {
                Source = thumb,
                Stretch = Stretch.UniformToFill,
                Visibility = needsVideoFrame ? Visibility.Collapsed : Visibility.Visible
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            if (needsVideoFrame)
            {
                // 视频先用占位图，排队用 MediaPlayer 抽一帧做缩略图（和左下角预览窗同一套渲染方式）
                EnqueueVideoThumb(path, image);
            }

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                // 贴着缩略图右上角、向右上探出缩略图一部分，尽量少遮挡画面
                Margin = new Thickness(0, -6, -5, 0),
                Visibility = Visibility.Collapsed
            };
            var editBtn = isVideo
                ? MakeActionButton("IconPlay", "打开播放", (s, e) => OpenFile(path))
                : MakeActionButton("IconEdit", "二次编辑", (s, e) => RequestEdit(path));
            var deleteBtn = MakeActionButton("IconTrash", "删除（移到回收站）", (s, e) => DeleteItem(store, path));
            if (!isVideo)
            {
                var pinBtn = MakeActionButton("IconPin", "置顶显示（还原为置顶贴图）", (s, e) => RequestPin(path));
                actions.Children.Add(pinBtn);
            }
            actions.Children.Add(editBtn);
            actions.Children.Add(deleteBtn);

            var host = new Grid();
            if (isVideo)
            {
                // 视频占位（还没取到缩略图时）；真实的缩略图 Image 叠在占位之上
                var placeholder = new Grid { Background = new SolidColorBrush(Color.FromRgb(0x10, 0x18, 0x26)) };
                placeholder.Children.Add(new Path
                {
                    Data = (Geometry)FindResource("IconPlay"),
                    Fill = new SolidColorBrush(Color.FromRgb(0x5E, 0x74, 0x92)),
                    Width = 18,
                    Height = 18,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                });
                host.Children.Add(placeholder);
                host.Children.Add(image);

                var badge = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x0B, 0x12, 0x1B)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(3, 0, 0, 3),
                    IsHitTestVisible = false,
                    Child = new Path
                    {
                        Data = (Geometry)FindResource("IconPlay"),
                        Fill = new SolidColorBrush(Color.FromRgb(0xE6, 0xEE, 0xFA)),
                        Width = 8,
                        Height = 8,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                host.Children.Add(badge);
            }
            else
            {
                host.Children.Add(image);
            }

            var defaultBorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x42, 0x5C));
            var border = new Border
            {
                Width = 68,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x1B)),
                BorderBrush = defaultBorderBrush,
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = host,
                ToolTip = isVideo
                    ? "拖拽复制 · Shift 拖拽移动 · 单击复制文件路径 · 双击播放 · 右键更多操作\n▶ 播放 · × 删除到回收站"
                    : "拖拽复制 · Shift 拖拽移动 · 单击复制 · 双击打开 · 右键更多操作\n图钉置顶 · 铅笔二次编辑 · × 删除到回收站"
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(border, (isStagedRow ? "Staged" : "Recent") + (isVideo ? "Video_" : "Thumb_") + System.IO.Path.GetFileNameWithoutExtension(path));
            System.Windows.Automation.AutomationProperties.SetName(border, (isStagedRow ? "暂存" : "最近") + (isVideo ? "录屏 " : "截图 ") + System.IO.Path.GetFileName(path));

            border.PreviewMouseRightButtonUp += (s, e) =>
            {
                try { border.ReleaseMouseCapture(); } catch { }
                _pressed = false;
                _dragging = false;
                HoverPopup.IsOpen = false;
                OpenThumbContextMenu(border, path, isVideo, store, isStagedRow);
                e.Handled = true;
            };
            border.MouseEnter += (s, e) =>
            {
                CancelHoverHide();
                actions.Visibility = Visibility.Visible;
                ShowHoverPreview(border, path);
            };
            border.MouseLeave += (s, e) =>
            {
                // 按钮探出缩略图外，鼠标移到按钮上时会先离开 border：延迟一点再判断，避免按钮还没点就消失
                ScheduleHoverHide(() =>
                {
                    if (border.IsMouseOver || actions.IsMouseOver) return;
                    actions.Visibility = Visibility.Collapsed;
                    if (!_dragging) HoverPopup.IsOpen = false;
                });
            };
            actions.MouseEnter += (s, e) => CancelHoverHide();
            actions.MouseLeave += (s, e) => ScheduleHoverHide(() =>
            {
                if (border.IsMouseOver || actions.IsMouseOver) return;
                actions.Visibility = Visibility.Collapsed;
                if (!_dragging) HoverPopup.IsOpen = false;
            });
            border.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (IsInsideButton(e.OriginalSource)) return;
                if (e.ClickCount == 2)
                {
                    OpenFile(path);
                    e.Handled = true;
                    return;
                }
                _pressed = true;
                _dragging = false;
                _pressPath = path;
                _dragStart = e.GetPosition(this);
                HoverPopup.IsOpen = false;
                try { border.CaptureMouse(); } catch { }
            };
            border.PreviewMouseMove += (s, e) => Thumb_PreviewMouseMove(border, store, path, e);
            border.PreviewMouseLeftButtonUp += (s, e) =>
            {
                try { border.ReleaseMouseCapture(); } catch { }
                if (!_pressed) return;
                _pressed = false;
                if (!_dragging && string.Equals(_pressPath, path, StringComparison.OrdinalIgnoreCase)) CopyAgain(store, path);
                _dragging = false;
            };
            _itemBorders.Add(border);
            var outer = new Grid { Width = 68, Height = 44, Margin = new Thickness(3, 0, 3, 0) };
            outer.Children.Add(border);
            outer.Children.Add(actions);
            return outer;
        }

        DispatcherTimer _hoverHideTimer;
        Action _pendingHoverHide;

        void ScheduleHoverHide(Action action)
        {
            _pendingHoverHide = action;
            if (_hoverHideTimer == null)
            {
                _hoverHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                _hoverHideTimer.Tick += (s, e) =>
                {
                    _hoverHideTimer.Stop();
                    var p = _pendingHoverHide;
                    _pendingHoverHide = null;
                    try { p?.Invoke(); } catch { }
                };
            }
            _hoverHideTimer.Stop();
            _hoverHideTimer.Start();
        }

        void CancelHoverHide()
        {
            _pendingHoverHide = null;
            _hoverHideTimer?.Stop();
        }

        // ------------------------------------------------------------ right-click menu

        void CloseThumbContextMenu()
        {
            var menu = _thumbMenu;
            _thumbMenu = null;
            _thumbMenuOpen = false;
            if (menu != null)
            {
                try { menu.IsOpen = false; } catch { }
            }
        }

        void OpenThumbContextMenu(FrameworkElement target, string path, bool isVideo, RecentScreenshotStore store, bool isStagedRow)
        {
            CloseThumbContextMenu();
            var menu = new ContextMenu
            {
                Style = (Style)FindResource("SmxContextMenuStyle"),
                PlacementTarget = target,
                Placement = PlacementMode.Top,
                VerticalOffset = -2,
                HorizontalOffset = 0
            };

            menu.Items.Add(MakeMenuItem(isVideo ? "IconPlay" : "IconExternalLink", isVideo ? "打开播放" : "打开", () => OpenFile(path), filledIcon: isVideo));
            if (!isVideo)
            {
                menu.Items.Add(MakeMenuItem("IconPin", "置顶显示", () => RequestPin(path)));
                menu.Items.Add(MakeMenuItem("IconEdit", "编辑标注", () => RequestEdit(path)));
            }
            menu.Items.Add(MakeMenuItem("IconFolderOpen", "打开所在文件夹", () => RevealInFolder(store, path)));
            menu.Items.Add(new Separator { Style = (Style)FindResource("SmxMenuSeparatorStyle") });
            if (!isVideo) menu.Items.Add(MakeMenuItem("IconCopy", "复制图片", () => CopyAgain(store, path)));
            menu.Items.Add(MakeMenuItem("IconLink", "复制文件路径", () => CopyPath(store, path)));
            if (isStagedRow)
            {
                // 第一行「暂存」→ 移出暂存：文件移回截图/录屏目录，并按原来的时间顺序回到「最近」行
                menu.Items.Add(MakeMenuItem("IconX", "移出暂存", () =>
                {
                    HoverPopup.IsOpen = false;
                    _log?.Info("Staged item unstage requested: " + path);
                    UnstageRequested?.Invoke(path);
                }));
            }
            else
            {
                // 第二行「最近」→ 暂存：与「移出暂存」同一位置（倒数第二项之前、删除上方分隔线上方）
                menu.Items.Add(MakeMenuItem("IconBookmark", "暂存", () =>
                {
                    _log?.Info("Recent thumb stage requested: " + path);
                    StageRequested?.Invoke(path);
                }));
            }
            menu.Items.Add(new Separator { Style = (Style)FindResource("SmxMenuSeparatorStyle") });
            menu.Items.Add(MakeMenuItem("IconTrash", "删除到回收站", () => DeleteItem(store, path), danger: true));

            menu.Opened += (s, e) =>
            {
                _thumbMenuOpen = true;
                HoverPopup.IsOpen = false;
            };
            menu.Closed += (s, e) =>
            {
                _thumbMenuOpen = false;
                if (ReferenceEquals(_thumbMenu, menu)) _thumbMenu = null;
            };
            _thumbMenu = menu;
            menu.IsOpen = true;
            _log?.Info("Recent thumb context menu opened: " + path);
        }

        MenuItem MakeMenuItem(string iconKey, string text, Action action, bool danger = false, bool filledIcon = false)
        {
            var iconBrush = danger
                ? new SolidColorBrush(Color.FromRgb(0xF0, 0x71, 0x78))
                : new SolidColorBrush(Color.FromRgb(0xC3, 0xCC, 0xD8));
            var textBrush = danger
                ? new SolidColorBrush(Color.FromRgb(0xF0, 0x71, 0x78))
                : new SolidColorBrush(Color.FromRgb(0xEC, 0xEF, 0xF4));

            var icon = new Path
            {
                Data = (Geometry)FindResource(iconKey),
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            if (filledIcon)
            {
                icon.Fill = iconBrush;
            }
            else
            {
                icon.Fill = null;
                icon.Stroke = iconBrush;
                icon.StrokeThickness = 1.6;
                icon.StrokeStartLineCap = PenLineCap.Round;
                icon.StrokeEndLineCap = PenLineCap.Round;
                icon.StrokeLineJoin = PenLineJoin.Round;
            }

            var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(icon);
            panel.Children.Add(new TextBlock
            {
                Text = text,
                Margin = new Thickness(10, 0, 0, 0),
                Foreground = textBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            var item = new MenuItem
            {
                Style = (Style)FindResource("SmxMenuItemStyle"),
                Header = panel
            };
            System.Windows.Automation.AutomationProperties.SetName(item, text);
            item.Click += (s, e) =>
            {
                try { action(); }
                catch (Exception ex) { _log?.Warn("最近栏菜单操作失败: " + ex.Message); }
            };
            return item;
        }

        void RevealInFolder(RecentScreenshotStore store, string path)
        {
            HoverPopup.IsOpen = false;
            try
            {
                if (!File.Exists(path)) { store.RemoveEntry(path); return; }
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
                _log?.Info("Recent item revealed in folder: " + path);
            }
            catch (Exception ex)
            {
                _log?.Warn("打开所在文件夹失败: " + ex.Message);
            }
        }

        void CopyPath(RecentScreenshotStore store, string path)
        {
            HoverPopup.IsOpen = false;
            try
            {
                if (!File.Exists(path)) { store.RemoveEntry(path); return; }
                bool ok = ClipboardService.SetText(path);
                _log?.Info("Recent item copy path: " + (ok ? "ok" : "failed") + " " + path);
            }
            catch (Exception ex)
            {
                _log?.Warn("复制文件路径失败: " + ex.Message);
            }
        }

        Button MakeActionButton(string iconKey, string tip, RoutedEventHandler click)
        {
            var btn = new Button
            {
                Style = (Style)FindResource("ThumbActionBtn"),
                ToolTip = tip,
                Margin = new Thickness(2, 0, 0, 0)
            };
            System.Windows.Automation.AutomationProperties.SetName(btn, tip);
            var path = new Path
            {
                Style = (Style)FindResource("ThumbActionIcon"),
                Data = (Geometry)FindResource(iconKey)
            };
            btn.Content = path;
            btn.Click += click;
            return btn;
        }

        static bool IsInsideButton(object source)
        {
            DependencyObject cur = source as DependencyObject;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = cur is Visual || cur is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(cur)
                    : LogicalTreeHelper.GetParent(cur);
            }
            return false;
        }

        void Thumb_PreviewMouseMove(Border border, RecentScreenshotStore store, string path, MouseEventArgs e)
        {
            if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(this);
            if (Math.Abs(pos.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(pos.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (IsInsideButton(e.OriginalSource)) return;
            _pressed = false;
            _dragging = true;
            HoverPopup.IsOpen = false;
            try { border.ReleaseMouseCapture(); } catch { }
            try
            {
                if (!File.Exists(path))
                {
                    store.RemoveEntry(path);
                    return;
                }
                var data = new DataObject();
                data.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
                data.SetText(path);
                try
                {
                    var pref = new MemoryStream(BitConverter.GetBytes(unchecked((int)1))); // DROPEFFECT_COPY
                    data.SetData("Preferred DropEffect", pref);
                }
                catch { }
                try
                {
                    var bmp = LoadBitmap(path, 1200);
                    if (bmp != null) data.SetData(DataFormats.Bitmap, bmp);
                }
                catch { }
                var effect = DragDrop.DoDragDrop(border, data, DragDropEffects.Copy | DragDropEffects.Move);
                if (effect == DragDropEffects.Move)
                {
                    // Shift-drag moves the file; remove its thumbnail from the strip.
                    store.RemoveEntry(path);
                    _log?.Info("Recent screenshot drag completed (Move): " + path);
                }
                else if (effect == DragDropEffects.Copy)
                {
                    _log?.Info("Recent screenshot drag completed (Copy): " + path);
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("Recent screenshot drag failed: " + ex.Message);
            }
            finally
            {
                _dragging = false;
                _pressed = false;
                HoverPopup.IsOpen = false;
            }
        }

        void ShowHoverPreview(Border target, string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                bool isVideo = RecentScreenshotStore.IsVideo(path);
                bool isGif = path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
                bool isAudio = path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase);
                BitmapSource bmp = (isVideo && !isGif && !isAudio)
                    ? (_videoThumbCache.TryGetValue(path, out var cached) ? cached : null)
                    : LoadBitmap(path, 720);
                if (bmp == null) return;
                HoverImage.Source = bmp;
                HoverCaption.Text = System.IO.Path.GetFileName(path) + (isGif ? " · GIF" : isAudio ? " · 录音" : isVideo ? " · 录屏" : "");
                HoverPopup.PlacementTarget = target;
                HoverPopup.Placement = PlacementMode.Top;
                HoverPopup.HorizontalOffset = 0;
                HoverPopup.VerticalOffset = -6;
                HoverPopup.IsOpen = true;
            }
            catch (Exception ex)
            {
                _log?.Warn("显示最近截图放大预览失败: " + ex.Message);
            }
        }

        // ------------------------------------------------------------ video thumbnails

        void EnqueueVideoThumb(string path, Image target)
        {
            target.Tag = path;
            if (_videoThumbCache.TryGetValue(path, out var cached))
            {
                target.Source = cached;
                target.Visibility = Visibility.Visible;
                return;
            }
            _log?.Info("Video thumb queued: " + path);
            _videoThumbQueue.Enqueue((path, target));
            PumpVideoThumbQueue();
        }

        void PumpVideoThumbQueue()
        {
            if (_videoThumbPlayer != null) return;
            while (_videoThumbQueue.Count > 0)
            {
                var (path, target) = _videoThumbQueue.Dequeue();
                _log?.Info("Video thumb dequeued: " + path + " exists=" + File.Exists(path));
                if (!File.Exists(path)) continue;
                if (_videoThumbCache.TryGetValue(path, out var cached))
                {
                    target.Source = cached;
                    target.Visibility = Visibility.Visible;
                    continue;
                }
                try
                {
                    var mp = new MediaPlayer { Volume = 0, ScrubbingEnabled = true };
                    _videoThumbPlayer = mp;
                    _videoThumbTarget = target;
                    _videoThumbPath = path;
                    mp.MediaOpened += VideoThumbPlayer_MediaOpened;
                    mp.MediaFailed += VideoThumbPlayer_MediaFailed;
                    mp.Open(new Uri(System.IO.Path.GetFullPath(path), UriKind.Absolute));
                    _log?.Info("Video thumb open requested");
                    return;
                }
                catch (Exception ex)
                {
                    _log?.Warn("录屏缩略图初始化失败: " + ex.Message);
                    CloseVideoThumbPlayer();
                }
            }
        }

        void VideoThumbPlayer_MediaOpened(object sender, EventArgs e)
        {
            var mp = _videoThumbPlayer;
            _log?.Info("Video thumb MediaOpened, player=" + (mp != null));
            if (mp == null) return;
            try
            {
                double seekMs = 250;
                if (mp.NaturalDuration.HasTimeSpan)
                {
                    var total = mp.NaturalDuration.TimeSpan.TotalMilliseconds;
                    seekMs = Math.Min(400, Math.Max(0, total * 0.15));
                }
                mp.Position = TimeSpan.FromMilliseconds(seekMs);
                mp.Play();
                _videoThumbTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _videoThumbTimer.Tick += (s2, e2) =>
                {
                    _videoThumbTimer?.Stop();
                    _videoThumbTimer = null;
                    var player = _videoThumbPlayer;
                    if (player != null)
                    {
                        try
                        {
                            player.Pause();
                            var bmp = RenderVideoFrame(player, 640);
                            if (bmp != null)
                            {
                                _videoThumbCache[_videoThumbPath] = bmp;
                                if (_videoThumbTarget != null)
                                {
                                    _videoThumbTarget.Source = bmp;
                                    _videoThumbTarget.Visibility = Visibility.Visible;
                                }
                            }
                        }
                        catch (Exception ex) { _log?.Warn("渲染录屏缩略图失败: " + ex.Message); }
                    }
                    CloseVideoThumbPlayer();
                    PumpVideoThumbQueue();
                };
                _videoThumbTimer.Start();
            }
            catch (Exception ex)
            {
                _log?.Warn("录屏缩略图定位失败: " + ex.Message);
                CloseVideoThumbPlayer();
                PumpVideoThumbQueue();
            }
        }

        void VideoThumbPlayer_MediaFailed(object sender, ExceptionEventArgs e)
        {
            _log?.Warn("录屏缩略图加载失败: " + e?.ErrorException?.Message);
            CloseVideoThumbPlayer();
            PumpVideoThumbQueue();
        }

        static BitmapSource RenderVideoFrame(MediaPlayer mp, int maxWidth)
        {
            int nw = mp.NaturalVideoWidth, nh = mp.NaturalVideoHeight;
            if (nw <= 0 || nh <= 0) return null;
            double scale = Math.Min(1.0, (double)maxWidth / nw);
            int w = Math.Max(2, (int)Math.Round(nw * scale));
            int h = Math.Max(2, (int)Math.Round(nh * scale));
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
                dc.DrawVideo(mp, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        void CloseVideoThumbPlayer()
        {
            _videoThumbTimer?.Stop();
            _videoThumbTimer = null;
            var mp = _videoThumbPlayer;
            _videoThumbPlayer = null;
            _videoThumbTarget = null;
            _videoThumbPath = null;
            if (mp == null) return;
            try { mp.Stop(); } catch { }
            try { mp.Close(); } catch { }
            try { mp.MediaOpened -= VideoThumbPlayer_MediaOpened; } catch { }
            try { mp.MediaFailed -= VideoThumbPlayer_MediaFailed; } catch { }
        }

        // 从字节流解码（不用 UriSource），并忽略 WPF 按 URI 的图片缓存：
        // 截图被二次编辑重新保存成同名文件后，缩略图 / 悬停预览也能拿到新画面。
        static BitmapImage LoadBitmap(string path, int decodeWidth)
        {
            var bytes = File.ReadAllBytes(path);
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        void CopyAgain(RecentScreenshotStore store, string path)
        {
            try
            {
                if (!File.Exists(path)) { store.RemoveEntry(path); return; }
                if (RecentScreenshotStore.IsVideo(path))
                {
                    bool okText = ClipboardService.SetText(path);
                    _log?.Info("Recent recording click copy path: " + (okText ? "ok" : "failed") + " " + path);
                    return;
                }
                var bmp = LoadBitmap(path, 1600);
                bool ok = bmp != null && ClipboardService.SetImageAndFile(bmp, path);
                _log?.Info("Recent screenshot click copy: " + (ok ? "ok" : "failed") + " " + path);
            }
            catch (Exception ex)
            {
                _log?.Warn("最近截图单击复制失败: " + ex.Message);
            }
        }

        void OpenFile(string path)
        {
            try
            {
                if (!File.Exists(path)) { _store.RemoveEntry(path); _stagedStore.RemoveEntry(path); return; }
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _log?.Warn("打开最近截图失败: " + ex.Message);
            }
        }

        void DeleteItem(RecentScreenshotStore store, string path)
        {
            HoverPopup.IsOpen = false;
            store.DeleteFile(path);
            _log?.Info("Recent screenshot deleted: " + path);
        }

        void RequestEdit(string path)
        {
            HoverPopup.IsOpen = false;
            if (!File.Exists(path)) { _store.RemoveEntry(path); _stagedStore.RemoveEntry(path); return; }
            EditRequested?.Invoke(path);
        }

        void RequestPin(string path)
        {
            HoverPopup.IsOpen = false;
            if (!File.Exists(path)) { _store.RemoveEntry(path); _stagedStore.RemoveEntry(path); return; }
            PinRequested?.Invoke(path);
        }

        void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            HideDock();
        }

        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    InvalidateMeasure();
                    UpdateLayout();
                    if (IsVisible) PlaceWindow();
                }
                catch { }
            }), DispatcherPriority.Loaded);
        }

        protected override void OnClosed(EventArgs e)
        {
            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            CloseThumbContextMenu();
            _videoThumbQueue.Clear();
            CloseVideoThumbPlayer();
            base.OnClosed(e);
        }

        void PlaceWindow()
        {
            try
            {
                var primary = MonitorService.Enumerate().FirstOrDefault(m => m.IsPrimary) ?? MonitorService.Enumerate().FirstOrDefault();
                if (primary == null) return;
                var wa = primary.WorkArea;
                var dpi = VisualTreeHelper.GetDpi(this);
                double dpiX = dpi.DpiScaleX > 0.1 ? dpi.DpiScaleX : 1.0;
                double dpiY = dpi.DpiScaleY > 0.1 ? dpi.DpiScaleY : 1.0;
                double w = ActualWidth > 0 ? ActualWidth : Width;
                double h = ActualHeight > 0 ? ActualHeight : Height;
                if (double.IsNaN(w) || w <= 0) return;
                // 往右展开：左边缘固定在「两行都满 8 项时的居中位置」，新增条目只会把右边缘往右推；
                // 每行超过 8 项后宽度封顶，改由滚轮左右滑动查看。
                int count = Math.Max(ThumbsPanel.Children.Count, StagedPanel.Children.Count);
                double waWidthDip = wa.Width / dpiX;
                double anchorLeft = count > 0
                    ? wa.Left / dpiX + Math.Max(0, (waWidthDip - (w + Math.Max(0, VisibleThumbSlots - count) * ThumbSlotWidth)) / 2.0)
                    : wa.Left / dpiX + Math.Max(0, (waWidthDip - w) / 2.0);
                if (anchorLeft + w > wa.Left / dpiX + waWidthDip)
                    anchorLeft = wa.Left / dpiX + waWidthDip - w;
                Left = anchorLeft;
                Top = wa.Bottom / dpiY - h - 12;
            }
            catch { }
        }
    }
}
