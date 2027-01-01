using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        readonly RecentScreenshotStore _store;
        readonly Logger _log;
        bool _captureHidden;
        bool _wasVisibleBeforeCapture;
        bool _pressed;
        bool _dragging;
        string _pressPath;
        Point _dragStart;
        readonly List<Border> _itemBorders = new();

        public event Action<string> EditRequested;

        public RecentScreenshotsWindow(RecentScreenshotStore store, Logger log)
        {
            InitializeComponent();
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _log = log;
            _store.Changed += OnStoreChanged;
            Loaded += (s, e) => { RefreshFromStore(); PlaceWindow(); };
            SizeChanged += (s, e) => { if (IsLoaded && IsVisible) PlaceWindow(); };
            IsVisibleChanged += (s, e) => { if (!IsVisible) HoverPopup.IsOpen = false; };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; HideDock(); }
            };
        }

        public void SuspendForCapture()
        {
            bool wasVisible = IsVisible;
            if (wasVisible) _wasVisibleBeforeCapture = true;
            _captureHidden = true;
            if (IsVisible) Hide();
        }

        public void ResumeAfterCapture()
        {
            bool restore = _wasVisibleBeforeCapture;
            _wasVisibleBeforeCapture = false;
            _captureHidden = false;
            RefreshFromStore();
            if (restore && _store.Snapshot().Count > 0)
            {
                if (!IsVisible) Show();
                PlaceWindow();
                Dispatcher.BeginInvoke(new Action(PlaceWindow), DispatcherPriority.Loaded);
            }
        }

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
            if (IsVisible) Hide();
            _log?.Info("Recent screenshot dock hidden");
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
            var paths = _store.Snapshot();
            HoverPopup.IsOpen = false;
            ThumbsPanel.Children.Clear();
            _itemBorders.Clear();
            CountText.Text = paths.Count.ToString();

            if (paths.Count == 0)
            {
                EmptyText.Visibility = Visibility.Visible;
                HeaderDivider.Visibility = Visibility.Collapsed;
                ThumbsPanel.Visibility = Visibility.Collapsed;
                if (IsVisible) PlaceWindow();
                return;
            }
            EmptyText.Visibility = Visibility.Collapsed;
            foreach (var path in paths)
            {
                var item = BuildThumb(path);
                if (item != null) ThumbsPanel.Children.Add(item);
            }
            HeaderDivider.Visibility = Visibility.Visible;
            ThumbsPanel.Visibility = Visibility.Visible;
            if (_captureHidden || !IsVisible) return;
            PlaceWindow();
            Dispatcher.BeginInvoke(new Action(PlaceWindow), DispatcherPriority.Loaded);
        }

        Border BuildThumb(string path)
        {
            BitmapSource thumb;
            try { thumb = LoadBitmap(path, 180); }
            catch (Exception ex)
            {
                _log?.Warn("加载最近截图缩略图失败: " + ex.Message);
                return null;
            }

            var image = new Image
            {
                Source = thumb,
                Stretch = Stretch.UniformToFill
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 3, 0),
                Visibility = Visibility.Collapsed
            };
            var editBtn = MakeActionButton("IconEdit", "二次编辑", (s, e) => RequestEdit(path));
            var deleteBtn = MakeActionButton("IconTrash", "删除（移到回收站）", (s, e) => DeleteItem(path));
            actions.Children.Add(editBtn);
            actions.Children.Add(deleteBtn);

            var host = new Grid();
            host.Children.Add(image);
            host.Children.Add(actions);

            var border = new Border
            {
                Width = 68,
                Height = 44,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x1B)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x42, 0x5C)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Cursor = System.Windows.Input.Cursors.Hand,
                Child = host,
                Margin = new Thickness(3, 0, 3, 0),
                ToolTip = "拖拽复制 · Shift 拖拽移动 · 单击复制 · 双击打开\n铅笔二次编辑 · × 删除到回收站"
            };
            System.Windows.Automation.AutomationProperties.SetAutomationId(border, "RecentThumb_" + System.IO.Path.GetFileNameWithoutExtension(path));
            System.Windows.Automation.AutomationProperties.SetName(border, "最近截图 " + System.IO.Path.GetFileName(path));

            border.MouseEnter += (s, e) =>
            {
                actions.Visibility = Visibility.Visible;
                ShowHoverPreview(border, path);
            };
            border.MouseLeave += (s, e) =>
            {
                actions.Visibility = Visibility.Collapsed;
                if (!_dragging) HoverPopup.IsOpen = false;
            };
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
            border.PreviewMouseMove += (s, e) => Thumb_PreviewMouseMove(border, path, e);
            border.PreviewMouseLeftButtonUp += (s, e) =>
            {
                try { border.ReleaseMouseCapture(); } catch { }
                if (!_pressed) return;
                _pressed = false;
                if (!_dragging && string.Equals(_pressPath, path, StringComparison.OrdinalIgnoreCase)) CopyAgain(path);
                _dragging = false;
            };
            _itemBorders.Add(border);
            return border;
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

        void Thumb_PreviewMouseMove(Border border, string path, MouseEventArgs e)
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
                    _store.RemoveEntry(path);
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
                    // Shift-drag moves the file; remove its thumbnail from the recent strip.
                    _store.RemoveEntry(path);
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
                var bmp = LoadBitmap(path, 720);
                if (bmp == null) return;
                HoverImage.Source = bmp;
                HoverCaption.Text = System.IO.Path.GetFileName(path);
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

        static BitmapImage LoadBitmap(string path, int decodeWidth)
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        void CopyAgain(string path)
        {
            try
            {
                if (!File.Exists(path)) { _store.RemoveEntry(path); return; }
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
                if (!File.Exists(path)) { _store.RemoveEntry(path); return; }
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _log?.Warn("打开最近截图失败: " + ex.Message);
            }
        }

        void DeleteItem(string path)
        {
            HoverPopup.IsOpen = false;
            _store.DeleteFile(path);
            _log?.Info("Recent screenshot deleted: " + path);
        }

        void RequestEdit(string path)
        {
            HoverPopup.IsOpen = false;
            if (!File.Exists(path)) { _store.RemoveEntry(path); return; }
            EditRequested?.Invoke(path);
        }

        void HeaderButton_Click(object sender, RoutedEventArgs e)
        {
            HideDock();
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
                Left = wa.Left / dpiX + (wa.Width / dpiX - w) / 2.0;
                Top = wa.Bottom / dpiY - h - 12;
            }
            catch { }
        }
    }
}
