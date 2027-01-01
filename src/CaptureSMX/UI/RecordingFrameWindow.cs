using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CaptureSMX.Services;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX.UI
{
    /// <summary>
    /// Recording outline drawn just outside the recorded region (excluded from capture). The outline ring and the
    /// top drag pill are hit-testable: dragging them moves the recording frame (same size) live — the recorder
    /// switches its crop origin to the new position. Transparent interior remains click-through on layered windows.
    /// </summary>
    public sealed class RecordingFrameWindow : Window
    {
        Rectangle _region;
        readonly Logger _log;
        const int PaddingPhys = 6;
        bool _dragging;
        NativeMethods.POINT _dragStartCursor;

        /// <summary>拖动回调：相对按下时的累计位移（物理像素）。</summary>
        public event Action<int, int> MovedBy;

        /// <summary>按下鼠标那一刻的录制区域（物理像素），用于把累计位移换算成新位置。</summary>
        public Rectangle DragOriginRegion { get; private set; }

        public RecordingFrameWindow(Rectangle region, Logger log)
        {
            _region = region;
            _log = log;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -10000; Top = -10000;
            Title = "CaptureSMX 录制范围";

            var accent = new SolidColorBrush(Color.FromRgb(0x57, 0xA9, 0xFF));
            accent.Freeze();
            var grid = new Grid();
            // 外围描边（只有边框像素可点，内部空白区域在分层透明窗口里自然穿透）
            grid.Children.Add(new Border
            {
                BorderBrush = accent,
                BorderThickness = new Thickness(3),
                Background = null,
                SnapsToDevicePixels = true,
                Opacity = 0.96,
                Cursor = Cursors.SizeAll,
                ToolTip = "拖动边框或顶部拖动条可移动录制范围（尺寸不变）"
            });
            var grip = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0B, 0x12, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x3A, 0x4C, 0x66)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 0, 0),
                Cursor = Cursors.SizeAll,
                ToolTip = "按住拖动可移动录制范围（尺寸不变）"
            };
            grip.Child = new TextBlock
            {
                Text = "⋮⋮ 拖动录制框",
                Foreground = new SolidColorBrush(Color.FromRgb(0xDD, 0xE7, 0xF5)),
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };
            grid.Children.Add(grip);
            Content = grid;

            PreviewMouseLeftButtonDown += OnDown;
            PreviewMouseMove += OnMove;
            PreviewMouseLeftButtonUp += OnUp;
        }

        void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (NativeMethods.GetCursorPos(out _dragStartCursor))
            {
                DragOriginRegion = _region;
                _dragging = true;
                Mouse.Capture(this);
                e.Handled = true;
            }
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            if ((Mouse.LeftButton & MouseButtonState.Pressed) == 0) { EndDrag(); return; }
            if (NativeMethods.GetCursorPos(out var cur))
                MovedBy?.Invoke(cur.X - _dragStartCursor.X, cur.Y - _dragStartCursor.Y);
            e.Handled = true;
        }

        void OnUp(object sender, MouseButtonEventArgs e)
        {
            EndDrag();
            e.Handled = true;
        }

        void EndDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            Mouse.Capture(null);
        }

        public Rectangle Region => _region;

        public void MoveTo(Rectangle region)
        {
            _region = region;
            PlaceFrame();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            PlaceFrame();
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                PlaceFrame();
                _log?.Info($"Recording frame shown: region=({_region.X},{_region.Y},{_region.Width},{_region.Height}); outline excluded from capture; drag ring/pill to move region");
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        void PlaceFrame()
        {
            WindowPlacement.SetPhysicalBounds(this, _region.X - PaddingPhys, _region.Y - PaddingPhys,
                _region.Width + PaddingPhys * 2, _region.Height + PaddingPhys * 2);
            WindowPlacement.ExcludeFromCapture(this, _log);
        }
    }
}
