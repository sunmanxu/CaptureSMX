using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Services;
using Microsoft.Win32;

namespace CaptureSMX.UI
{
    public partial class PinnedImageWindow : Window
    {
        const double ShadowPad = 14.0;
        const double MinContent = 40.0;
        const double MinZoom = 0.15;
        const double MaxZoom = 4.0;

        BitmapSource _image;
        BitmapSource _baseImage;
        List<AnnotationSnapshot> _annotations;
        readonly System.Drawing.Rectangle _initialRegion;
        readonly double _dpi;
        double _baseContentW;
        double _baseContentH;
        readonly string _defaultDir;
        readonly Logger _log;
        readonly DispatcherTimer _statusTimer;

        double _contentW;
        double _contentH;
        bool _locked;
        bool _ready;

        enum DragMode { None, Move, Resize }
        [Flags]
        enum ResizeDir { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }

        DragMode _dragMode;
        ResizeDir _resizeDir;
        NativeMethods.POINT _dragStartCursor;
        double _dragStartLeft, _dragStartTop, _dragStartW, _dragStartH;

        static SolidColorBrush AccentBrush = Frozen(Color.FromRgb(0x57, 0xA9, 0xFF));

        public BitmapSource CurrentImage => _image;
        public BitmapSource CurrentBaseImage => _baseImage ?? _image;
        public List<AnnotationSnapshot> CurrentAnnotations => _annotations != null ? new List<AnnotationSnapshot>(_annotations) : new List<AnnotationSnapshot>();
        public event Action<PinnedImageWindow> EditRequested;
        public event Action<PinnedImageWindow> StageRequested;
        public event Action<double> OpacityChanged;
        public event Action<bool> FadeOnBlurChanged;
        bool _fadeOnBlur = true;
        bool _topmostOn = true;
        bool _fadingNow;

        public void HideForEdit()
        {
            try { Hide(); } catch { }
        }

        public void RestoreAfterEdit(BitmapSource editedImage, BitmapSource editedBaseImage = null, List<AnnotationSnapshot> editedAnnotations = null)
        {
            if (editedImage != null)
                UpdateContent(editedImage, editedBaseImage ?? _baseImage ?? editedImage, editedAnnotations ?? _annotations ?? new List<AnnotationSnapshot>());
            Show();
            Topmost = _topmostOn;
            Dispatcher.BeginInvoke(new Action(() => { try { Activate(); Focus(); } catch { } }), DispatcherPriority.ApplicationIdle);
        }

        public void UpdateContent(BitmapSource image, BitmapSource baseImage, List<AnnotationSnapshot> annotations)
        {
            if (image == null) return;
            double zoom = _baseContentW > 0 ? _contentW / _baseContentW : 1.0;
            _image = image;
            _baseImage = baseImage ?? image;
            _annotations = annotations != null ? new List<AnnotationSnapshot>(annotations) : new List<AnnotationSnapshot>();
            PinImage.Source = image;
            _baseContentW = image.PixelWidth / _dpi;
            _baseContentH = image.PixelHeight / _dpi;
            SetContentSize(_baseContentW * zoom, _baseContentH * zoom);
            UpdateContentClip();
            _log?.Info($"Pin image updated: {image.PixelWidth}x{image.PixelHeight} annotations={_annotations.Count}");
        }

        static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public PinnedImageWindow(BitmapSource image, BitmapSource baseImage, List<AnnotationSnapshot> annotations, System.Drawing.Rectangle region, double dpiScale, string defaultDir, Logger log, double initialOpacity = 1.0, bool fadeOnBlur = true)
        {
            InitializeComponent();
            _fadeOnBlur = fadeOnBlur;
            Opacity = Math.Clamp(initialOpacity, 0.05, 1.0);
            _image = image ?? throw new ArgumentNullException(nameof(image));
            _baseImage = baseImage ?? image;
            _annotations = annotations != null ? new List<AnnotationSnapshot>(annotations) : new List<AnnotationSnapshot>();
            _initialRegion = region;
            _dpi = dpiScale > 0.1 ? dpiScale : 1.0;
            _baseContentW = image.PixelWidth / _dpi;
            _baseContentH = image.PixelHeight / _dpi;
            _contentW = _baseContentW;
            _contentH = _baseContentH;
            _defaultDir = defaultDir;
            _log = log;

            PinImage.Source = _image;
            Width = _contentW + 2 * ShadowPad;
            Height = _contentH + 2 * ShadowPad;
            Left = region.X / _dpi - ShadowPad;
            Top = region.Y / _dpi - ShadowPad;

            _statusTimer = new DispatcherTimer();
            _statusTimer.Tick += (s, e) =>
            {
                _statusTimer.Stop();
                StatusPill.Visibility = Visibility.Collapsed;
            };

            ContentHost.SizeChanged += (s, e) => UpdateContentClip();
            Loaded += OnPinLoaded;
            MouseLeave += (s, e) =>
            {
                if (_dragMode == DragMode.None) HoverBar.Visibility = Visibility.Collapsed;
                UpdateFade();
            };
            MouseEnter += (s, e) => UpdateFade();
            Activated += (s, e) => UpdateFade();
            Deactivated += (s, e) => UpdateFade();
            UpdateHoverBarForSize();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int padPx = (int)Math.Round(ShadowPad * _dpi);
                NativeMethods.SetWindowPos(hwnd, IntPtr.Zero,
                    _initialRegion.X - padPx, _initialRegion.Y - padPx,
                    _initialRegion.Width + 2 * padPx, _initialRegion.Height + 2 * padPx,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            }
            catch { }
        }

        void OnPinLoaded(object sender, RoutedEventArgs e)
        {
            if (_ready) return;
            _ready = true;
            UpdateContentClip();
            UpdateHoverBarForSize();

            RootGrid.Opacity = 1;
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140));
            RootGrid.BeginAnimation(OpacityProperty, fade);

            Dispatcher.BeginInvoke(new Action(() =>
            {
                FocusPin();
                ShowStatus("已置顶 · 滚轮缩放 · 右键更多", 2600);
            }), DispatcherPriority.Input);
        }

        void UpdateContentClip()
        {
            double w = ContentHost.ActualWidth, h = ContentHost.ActualHeight;
            if (w <= 0 || h <= 0) return;
            ContentHost.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 10, 10);
        }

        void UpdateHoverBarForSize()
        {
            if (CopyPinButton == null) return;
            bool compact = _contentW < 118;
            bool tiny = _contentW < 56;
            EditPinButton.Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
            CopyPinButton.Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
            SavePinButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            LockPinButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }

        double ZoomPercent => _baseContentW > 0 ? _contentW / _baseContentW * 100.0 : 100.0;
        double MinZoomAllowed => Math.Max(MinZoom, Math.Max(MinContent / _baseContentW, MinContent / _baseContentH));
        double MaxZoomAllowed => Math.Max(MinZoomAllowed, MaxZoom);

        void SetContentSize(double w, double h)
        {
            _contentW = Math.Max(MinContent, w);
            _contentH = Math.Max(MinContent, h);
            Width = _contentW + 2 * ShadowPad;
            Height = _contentH + 2 * ShadowPad;
            UpdateHoverBarForSize();
        }

        void FocusPin()
        {
            try
            {
                Activate();
                Focus();
            }
            catch { }
        }

        public void ShowStatus(string text, double ms = 1400)
        {
            if (StatusText == null) return;
            StatusText.Text = text;
            StatusPill.Visibility = Visibility.Visible;
            _statusTimer.Stop();
            _statusTimer.Interval = TimeSpan.FromMilliseconds(ms);
            _statusTimer.Start();
        }

        bool IsInsideContent(Point rootPoint)
        {
            double cx = rootPoint.X - ShadowPad, cy = rootPoint.Y - ShadowPad;
            return cx >= 0 && cy >= 0 && cx <= _contentW && cy <= _contentH;
        }

        ResizeDir HitResizeZone(Point rootPoint)
        {
            double cx = rootPoint.X - ShadowPad, cy = rootPoint.Y - ShadowPad;
            const double tol = 8.0;
            if (cx < -4 || cx > _contentW + 4 || cy < -4 || cy > _contentH + 4) return ResizeDir.None;
            ResizeDir dir = ResizeDir.None;
            if (cx <= tol) dir |= ResizeDir.Left;
            else if (_contentW - cx <= tol) dir |= ResizeDir.Right;
            if (cy <= tol) dir |= ResizeDir.Top;
            else if (_contentH - cy <= tol) dir |= ResizeDir.Bottom;
            return dir;
        }

        static bool IsInsideButton(object source)
        {
            DependencyObject cur = source as DependencyObject;
            while (cur != null)
            {
                if (cur is Button) return true;
                if (cur is Visual) cur = VisualTreeHelper.GetParent(cur);
                else cur = LogicalTreeHelper.GetParent(cur);
            }
            return false;
        }

        void UpdateHoverAndCursor(Point rootPoint)
        {
            if (IsInsideContent(rootPoint) || HoverBar.IsMouseOver)
            {
                if (HoverBar.Visibility != Visibility.Visible) HoverBar.Visibility = Visibility.Visible;
            }
            else if (HoverBar.Visibility == Visibility.Visible && _dragMode == DragMode.None)
            {
                HoverBar.Visibility = Visibility.Collapsed;
            }

            if (HoverBar.IsMouseOver)
            {
                Cursor = Cursors.Arrow;
                return;
            }
            if (_locked)
            {
                Cursor = Cursors.Arrow;
                return;
            }
            var zone = HitResizeZone(rootPoint);
            if (zone == ResizeDir.None)
            {
                Cursor = IsInsideContent(rootPoint) ? Cursors.SizeAll : Cursors.Arrow;
                return;
            }
            bool l = (zone & ResizeDir.Left) != 0, r = (zone & ResizeDir.Right) != 0;
            bool t = (zone & ResizeDir.Top) != 0, b = (zone & ResizeDir.Bottom) != 0;
            if ((l && t) || (r && b)) Cursor = Cursors.SizeNWSE;
            else if ((r && t) || (l && b)) Cursor = Cursors.SizeNESW;
            else if (l || r) Cursor = Cursors.SizeWE;
            else Cursor = Cursors.SizeNS;
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (!_ready) return;
            if (_dragMode == DragMode.Move)
            {
                UpdateMove();
                e.Handled = true;
                return;
            }
            if (_dragMode == DragMode.Resize)
            {
                UpdateResize();
                e.Handled = true;
                return;
            }
            UpdateHoverAndCursor(e.GetPosition(RootGrid));
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            if (!_ready) return;
            if (IsInsideButton(e.OriginalSource) || HoverBar.IsMouseOver) return;
            if (e.ClickCount == 2)
            {
                e.Handled = true;
                if (_locked)
                {
                    ShowStatus("已锁定位置与尺寸 · Esc 可关闭");
                    FocusPin();
                }
                else Close();
                return;
            }
            FocusPin();
            if (_locked)
            {
                e.Handled = true;
                return;
            }
            Point root = e.GetPosition(RootGrid);
            var zone = HitResizeZone(root);
            if (zone != ResizeDir.None)
            {
                StartResize(zone);
                e.Handled = true;
                return;
            }
            if (IsInsideContent(root))
            {
                StartMove();
                e.Handled = true;
            }
        }

        void StartMove()
        {
            _dragMode = DragMode.Move;
            NativeMethods.GetCursorPos(out _dragStartCursor);
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _dragStartW = Width;
            _dragStartH = Height;
            HoverBar.Visibility = Visibility.Collapsed;
            Cursor = Cursors.SizeAll;
            Mouse.Capture(this);
        }

        void UpdateMove()
        {
            NativeMethods.GetCursorPos(out var cur);
            double dx = (cur.X - _dragStartCursor.X) / _dpi;
            double dy = (cur.Y - _dragStartCursor.Y) / _dpi;
            double l = _dragStartLeft + dx, t = _dragStartTop + dy;
            ClampWindowIntoVirtual(ref l, ref t);
            Left = l;
            Top = t;
        }

        void ClampWindowIntoVirtual(ref double left, ref double top)
        {
            try
            {
                var vs = MonitorService.GetVirtualScreenBounds();
                double vLeft = vs.Left / _dpi, vTop = vs.Top / _dpi;
                double vRight = vs.Right / _dpi, vBottom = vs.Bottom / _dpi;
                double minL = vLeft - ShadowPad, maxL = vRight - Width + ShadowPad;
                double minT = vTop - ShadowPad, maxT = vBottom - Height + ShadowPad;
                if (maxL >= minL) left = Math.Clamp(left, minL, maxL);
                if (maxT >= minT) top = Math.Clamp(top, minT, maxT);
            }
            catch { }
        }

        void StartResize(ResizeDir zone)
        {
            _dragMode = DragMode.Resize;
            _resizeDir = zone;
            NativeMethods.GetCursorPos(out _dragStartCursor);
            _dragStartLeft = Left;
            _dragStartTop = Top;
            _dragStartW = _contentW;
            _dragStartH = _contentH;
            HoverBar.Visibility = Visibility.Collapsed;
            Mouse.Capture(this);
            ShowStatus($"缩放 {ZoomPercent:F0}%");
        }

        void UpdateResize()
        {
            NativeMethods.GetCursorPos(out var cur);
            double dx = (cur.X - _dragStartCursor.X) / _dpi;
            double dy = (cur.Y - _dragStartCursor.Y) / _dpi;
            bool l = (_resizeDir & ResizeDir.Left) != 0;
            bool r = (_resizeDir & ResizeDir.Right) != 0;
            bool t = (_resizeDir & ResizeDir.Top) != 0;
            bool b = (_resizeDir & ResizeDir.Bottom) != 0;
            bool hasH = l || r, hasV = t || b;
            if (!hasH && !hasV) return;

            double wx = hasH ? _dragStartW : 0;
            double wy = hasV ? _dragStartH : 0;
            double dxAlong = hasH ? dx * (r ? 1 : -1) : 0;
            double dyAlong = hasV ? dy * (b ? 1 : -1) : 0;
            double denom = wx * wx + wy * wy;
            if (denom <= 0.0001) return;

            double scale = 1.0 + (dxAlong * wx + dyAlong * wy) / denom;
            double zoom = Math.Clamp((_dragStartW * scale) / _baseContentW, MinZoomAllowed, MaxZoomAllowed);
            double newW = _baseContentW * zoom;
            double newH = _baseContentH * zoom;

            double newLeft = _dragStartLeft;
            double newTop = _dragStartTop;
            if (l) newLeft = _dragStartLeft + _dragStartW - newW;
            else if (!r) newLeft = _dragStartLeft + (_dragStartW - newW) / 2.0;
            if (t) newTop = _dragStartTop + _dragStartH - newH;
            else if (!b) newTop = _dragStartTop + (_dragStartH - newH) / 2.0;

            SetContentSize(newW, newH);
            Left = newLeft;
            Top = newTop;
            ShowStatus($"缩放 {ZoomPercent:F0}%");
        }

        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonUp(e);
            if (_dragMode == DragMode.None) return;
            _dragMode = DragMode.None;
            _resizeDir = ResizeDir.None;
            Mouse.Capture(null);
            e.Handled = true;
            FocusPin();
            Point mp = Mouse.GetPosition(RootGrid);
            UpdateHoverAndCursor(mp);
            if (_dragMode == DragMode.None)
            {
                // keep the hover bar for the next mouse move, cursor is refreshed immediately
            }
        }

        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            base.OnPreviewMouseWheel(e);
            if (!_ready) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                double step = (e.Delta / 120.0) * 0.05;
                SetOpacity(Opacity + step);
                e.Handled = true;
                return;
            }
            double factor = Math.Pow(1.1, e.Delta / 120.0);
            ZoomAt(e.GetPosition(RootGrid), factor);
            e.Handled = true;
        }

        void ZoomAt(Point rootPoint, double factor)
        {
            double curZoom = _contentW / _baseContentW;
            double newZoom = Math.Clamp(curZoom * factor, MinZoomAllowed, MaxZoomAllowed);
            if (Math.Abs(newZoom - curZoom) < 0.0005) return;
            double cx = rootPoint.X - ShadowPad, cy = rootPoint.Y - ShadowPad;
            double u = Math.Clamp(cx / _contentW, 0.0, 1.0);
            double v = Math.Clamp(cy / _contentH, 0.0, 1.0);
            double anchorScreenX = Left + ShadowPad + cx;
            double anchorScreenY = Top + ShadowPad + cy;
            double newW = _baseContentW * newZoom, newH = _baseContentH * newZoom;
            SetContentSize(newW, newH);
            double newLeft = anchorScreenX - ShadowPad - u * newW;
            double newTop = anchorScreenY - ShadowPad - v * newH;
            ClampWindowIntoVirtual(ref newLeft, ref newTop);
            Left = newLeft;
            Top = newTop;
            ShowStatus($"缩放 {ZoomPercent:F0}%");
            _log?.Info($"Pin zoom: {ZoomPercent:F0}%");
        }

        void SetZoomPreset(double zoom)
        {
            double cur = _contentW / _baseContentW;
            if (cur <= 0.0001) return;
            double target = Math.Clamp(zoom, MinZoomAllowed, MaxZoomAllowed);
            ZoomAt(new Point(Width / 2.0, Height / 2.0), target / cur);
        }

        void SetOpacity(double value)
        {
            double op = Math.Clamp(Math.Round(value * 100.0) / 100.0, 0.05, 1.0);
            Opacity = op;
            ShowStatus($"不透明度 {op * 100:F0}%");
            _log?.Info($"Pin opacity: {op * 100:F0}%");
            try { OpacityChanged?.Invoke(op); } catch { }
        }

        /// <summary>失去焦点且鼠标不在贴图上时让画面变淡（不改变用户设定的不透明度），悬停 / 激活 / 拖动时恢复。</summary>
        void UpdateFade()
        {
            if (!_ready) return;
            bool shouldFade = _fadeOnBlur && !IsActive && !IsMouseOver && _dragMode == DragMode.None
                && (ContextMenu == null || !ContextMenu.IsOpen);
            if (shouldFade == _fadingNow) return;
            _fadingNow = shouldFade;
            double target = shouldFade ? 0.35 : 1.0;
            var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(140));
            RootGrid.BeginAnimation(OpacityProperty, anim);
            _log?.Info("Pin fade on blur: " + shouldFade);
        }

        /// <summary>设置里改了贴图默认不透明度 / 失焦变淡后同步到已打开的贴图。</summary>
        public void ApplySettings(double opacity, bool fadeOnBlur)
        {
            _fadeOnBlur = fadeOnBlur;
            Opacity = Math.Clamp(opacity, 0.05, 1.0);
            FadeMenuItem.IsChecked = fadeOnBlur;
            FadeOnBlurChanged?.Invoke(fadeOnBlur);
            UpdateFade();
        }

        void ToggleTopmost()
        {
            _topmostOn = !_topmostOn;
            Topmost = _topmostOn;
            TopmostMenuItem.IsChecked = _topmostOn;
            ShowStatus(_topmostOn ? "已恢复置顶（始终显示在最上层）" : "已取消置顶（可被其他窗口盖住）");
            _log?.Info("Pin topmost: " + _topmostOn);
            Dispatcher.BeginInvoke(new Action(FocusPin), DispatcherPriority.Input);
        }

        void TopmostMenu_Click(object sender, RoutedEventArgs e) => ToggleTopmost();

        void FadeMenu_Click(object sender, RoutedEventArgs e)
        {
            _fadeOnBlur = !_fadeOnBlur;
            FadeMenuItem.IsChecked = _fadeOnBlur;
            ShowStatus(_fadeOnBlur ? "已开启：失去焦点时自动变淡" : "已关闭：失去焦点时变淡");
            _log?.Info("Pin fade on blur: " + _fadeOnBlur);
            try { FadeOnBlurChanged?.Invoke(_fadeOnBlur); } catch { }
            UpdateFade();
            Dispatcher.BeginInvoke(new Action(FocusPin), DispatcherPriority.Input);
        }

        void SetLocked(bool locked)
        {
            _locked = locked;
            if (_locked)
            {
                _dragMode = DragMode.None;
                Mouse.Capture(null);
                HoverBar.Visibility = Visibility.Collapsed;
                Cursor = Cursors.Arrow;
            }
            LockIcon.Data = (Geometry)FindResource(_locked ? "IconLock" : "IconLockOpen");
            LockPinButton.Background = _locked ? AccentBrush : Brushes.Transparent;
            LockPinButton.ToolTip = _locked ? "解锁位置与尺寸" : "锁定位置与尺寸";
            System.Windows.Automation.AutomationProperties.SetName(LockPinButton, _locked ? "解锁位置与尺寸" : "锁定位置与尺寸");
            LockMenuItem.IsChecked = _locked;
            ShowStatus(_locked ? "已锁定位置与尺寸" : "已解锁位置与尺寸");
            _log?.Info("Pin lock: " + _locked);
            FocusPin();
        }

        void Nudge(double dx, double dy)
        {
            double l = Left + dx, t = Top + dy;
            ClampWindowIntoVirtual(ref l, ref t);
            Left = l;
            Top = t;
        }

        void CopyImage()
        {
            bool ok = false;
            for (int i = 0; i < 5 && !ok; i++)
            {
                try
                {
                    Clipboard.SetImage(_image);
                    ok = true;
                }
                catch (COMException) { Thread.Sleep(40); }
                catch (ExternalException) { Thread.Sleep(40); }
                catch { Thread.Sleep(40); }
            }
            _log?.Info("Pin copy image: " + (ok ? "ok" : "failed"));
            ShowStatus(ok ? "已复制到剪贴板 ✓" : "复制失败");
            FocusPin();
        }

        void SaveAsPng()
        {
            try
            {
                string initDir = _defaultDir;
                if (string.IsNullOrWhiteSpace(initDir))
                    initDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                try { Directory.CreateDirectory(initDir); } catch { }
                var dlg = new SaveFileDialog
                {
                    Title = "置顶贴图另存为 PNG",
                    Filter = "PNG 图片 (*.png)|*.png",
                    DefaultExt = ".png",
                    FileName = "CaptureSMX_Pin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png",
                    InitialDirectory = initDir,
                    OverwritePrompt = true
                };
                if (dlg.ShowDialog(this) != true)
                {
                    FocusPin();
                    return;
                }
                string path = dlg.FileName;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(_image));
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                    encoder.Save(fs);
                _log?.Info($"Pin saved: {path} ({new FileInfo(path).Length} bytes)");
                ShowStatus("已另存为 PNG ✓");
                FocusPin();
            }
            catch (Exception ex)
            {
                _log?.Error("保存置顶贴图失败", ex);
                ShowStatus("保存失败：" + ex.Message);
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (!_ready) return;
            if (ContextMenu != null && ContextMenu.IsOpen) return;
            var mods = Keyboard.Modifiers;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            if (e.Key == Key.C && mods == ModifierKeys.Control)
            {
                e.Handled = true;
                CopyImage();
                return;
            }
            if (e.Key == Key.S && mods == ModifierKeys.Control)
            {
                e.Handled = true;
                SaveAsPng();
                return;
            }
            if (e.Key == Key.D0 && mods == ModifierKeys.Control)
            {
                e.Handled = true;
                SetZoomPreset(1.0);
                return;
            }
            if (e.Key == Key.OemPlus || e.Key == Key.Add)
            {
                e.Handled = true;
                ZoomAt(new Point(Width / 2.0, Height / 2.0), 1.1);
                return;
            }
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
            {
                e.Handled = true;
                ZoomAt(new Point(Width / 2.0, Height / 2.0), 1.0 / 1.1);
                return;
            }
            if (mods == ModifierKeys.None || mods == ModifierKeys.Shift)
            {
                double step = mods == ModifierKeys.Shift ? 10.0 : 1.0;
                double dx = 0, dy = 0;
                if (e.Key == Key.Left) dx = -step;
                else if (e.Key == Key.Right) dx = step;
                else if (e.Key == Key.Up) dy = -step;
                else if (e.Key == Key.Down) dy = step;
                if ((dx != 0 || dy != 0) && !_locked)
                {
                    e.Handled = true;
                    Nudge(dx, dy);
                    return;
                }
            }
        }

        // ------------------------------------------------------------ toolbar / menu handlers

        void Copy_Click(object sender, RoutedEventArgs e) => CopyImage();
        void SaveAs_Click(object sender, RoutedEventArgs e) => SaveAsPng();
        void CloseMenu_Click(object sender, RoutedEventArgs e) => Close();

        void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (_locked)
            {
                ShowStatus("已锁定位置与尺寸，请先解锁再编辑");
                FocusPin();
                return;
            }
            _dragMode = DragMode.None;
            Mouse.Capture(null);
            HoverBar.Visibility = Visibility.Collapsed;
            _log?.Info("Pin edit requested");
            EditRequested?.Invoke(this);
        }

        void Stage_Click(object sender, RoutedEventArgs e)
        {
            _log?.Info("Pin stage requested");
            StageRequested?.Invoke(this);
        }

        void LockButton_Click(object sender, RoutedEventArgs e)
        {
            SetLocked(!_locked);
        }

        void LockMenu_Click(object sender, RoutedEventArgs e)
        {
            SetLocked(!_locked);
        }

        void OpacityPreset_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && double.TryParse(Convert.ToString(mi.Tag, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double op))
            {
                SetOpacity(op);
                Dispatcher.BeginInvoke(new Action(FocusPin), DispatcherPriority.Input);
            }
        }

        void ZoomPreset_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && double.TryParse(Convert.ToString(mi.Tag, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double zoom))
            {
                SetZoomPreset(zoom);
                Dispatcher.BeginInvoke(new Action(FocusPin), DispatcherPriority.Input);
            }
        }

        void ContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            LockMenuItem.IsChecked = _locked;
            TopmostMenuItem.IsChecked = _topmostOn;
            FadeMenuItem.IsChecked = _fadeOnBlur;
            UpdateFade();
        }

        protected override void OnClosed(EventArgs e)
        {
            _statusTimer?.Stop();
            try { Mouse.Capture(null); } catch { }
            _log?.Info("Pin closed");
            base.OnClosed(e);
        }
    }
}
