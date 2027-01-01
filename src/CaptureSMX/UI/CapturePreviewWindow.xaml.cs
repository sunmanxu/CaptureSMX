using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    public partial class CapturePreviewWindow : Window
    {
        readonly string _path;
        readonly BitmapSource _image;
        readonly bool _isVideo;
        readonly Logger _log;
        readonly string _defaultHint;
        readonly Action<string> _onFileMoved;
        readonly DispatcherTimer _hideTimer;
        readonly DispatcherTimer _statusTimer;
        DispatcherTimer _thumbTimer;
        MediaPlayer _mediaPlayer;
        bool _pressed;
        bool _dragging;
        bool _moved;
        Point _dragStart;
        static readonly SolidColorBrush DefaultHintBrush = Frozen(Color.FromRgb(0x87, 0x95, 0xA8));
        static readonly SolidColorBrush AccentHintBrush = Frozen(Color.FromRgb(0x57, 0xA9, 0xFF));

        static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public CapturePreviewWindow(string path, BitmapSource image, bool isVideo, string defaultHint, string badgeText, Logger log, Action<string> onFileMoved = null)
        {
            InitializeComponent();
            _path = path;
            _image = image;
            _isVideo = isVideo;
            _log = log;
            _defaultHint = defaultHint ?? "";
            _onFileMoved = onFileMoved;
            TitleText.Text = Path.GetFileName(path);
            TitleText.ToolTip = path;
            HintText.Text = _defaultHint;
            BadgeText.Text = badgeText ?? "";
            if (_isVideo)
            {
                ThumbImage.Visibility = Visibility.Collapsed;
                VideoPlaceholder.Visibility = Visibility.Visible;
                DragHint.Text = "拖拽 · Shift 移动";
                StartVideoThumbnail();
            }
            else
            {
                VideoPlaceholder.Visibility = Visibility.Collapsed;
                if (_image != null) ThumbImage.Source = _image;
                DragHint.Text = "拖拽 · Shift 移动";
            }

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _hideTimer.Tick += (s, e) =>
            {
                _hideTimer.Stop();
                if (!IsMouseOver && !_dragging) Close();
            };
            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.7) };
            _statusTimer.Tick += (s, e) =>
            {
                _statusTimer.Stop();
                HintText.Text = _defaultHint;
                HintText.Foreground = DefaultHintBrush;
            };

            Card.MouseEnter += (s, e) => _hideTimer.Stop();
            Card.MouseLeave += (s, e) => ResetHideTimer();
            Card.PreviewMouseLeftButtonDown += Card_PreviewMouseLeftButtonDown;
            Card.PreviewMouseMove += Card_PreviewMouseMove;
            Card.PreviewMouseLeftButtonUp += Card_PreviewMouseLeftButtonUp;
            CloseButton.Click += (s, e) => Close();

            Opacity = 0;
            Loaded += (s, e) =>
            {
                PlacePreview();
                var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
                BeginAnimation(OpacityProperty, anim);
                ResetHideTimer();
                _log?.Info("Preview window shown: " + _path);
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            PlacePreview();
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(PlacePreview), DispatcherPriority.Loaded);
        }

        void StartVideoThumbnail()
        {
            try
            {
                var mp = new MediaPlayer { Volume = 0, ScrubbingEnabled = true };
                _mediaPlayer = mp;
                mp.MediaOpened += (s, e) =>
                {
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
                        _thumbTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                        _thumbTimer.Tick += (s2, e2) =>
                        {
                            _thumbTimer?.Stop();
                            try
                            {
                                mp.Pause();
                                RenderVideoFrame(mp);
                            }
                            catch (Exception ex) { _log?.Warn("Render video thumbnail failed: " + ex.Message); }
                            finally { CloseMediaPlayer(); }
                        };
                        _thumbTimer.Start();
                    }
                    catch (Exception ex)
                    {
                        _log?.Warn("Seek video thumbnail failed: " + ex.Message);
                        CloseMediaPlayer();
                    }
                };
                mp.MediaFailed += (s, e) =>
                {
                    _log?.Warn("Video thumbnail media failed: " + e.ErrorException?.Message);
                    CloseMediaPlayer();
                };
                mp.Open(new Uri(Path.GetFullPath(_path), UriKind.Absolute));
            }
            catch (Exception ex)
            {
                _log?.Warn("Start video thumbnail failed: " + ex.Message);
                CloseMediaPlayer();
            }
        }

        void RenderVideoFrame(MediaPlayer mp)
        {
            int nw = mp.NaturalVideoWidth, nh = mp.NaturalVideoHeight;
            if (nw <= 0 || nh <= 0) return;
            double scale = Math.Min(1.0, 640.0 / nw);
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
            ThumbImage.Source = rtb;
            ThumbImage.Visibility = Visibility.Visible;
            VideoPlaceholder.Visibility = Visibility.Collapsed;
            VideoPlayBadge.Visibility = Visibility.Visible;
            _log?.Info($"Video thumbnail rendered: {w}x{h} for {_path}");
        }

        void CloseMediaPlayer()
        {
            _thumbTimer?.Stop();
            _thumbTimer = null;
            var mp = _mediaPlayer;
            _mediaPlayer = null;
            if (mp == null) return;
            try { mp.Stop(); } catch { }
            try { mp.Close(); } catch { }
        }

        void PlacePreview()
        {
            var primary = MonitorService.Enumerate().FirstOrDefault(m => m.IsPrimary);
            if (primary == null) return;
            WindowPlacement.PlaceBottomLeft(this, primary.WorkArea, 18, excludeFromCapture: false, _log);
        }

        void ResetHideTimer()
        {
            if (_dragging) return;
            _hideTimer.Stop();
            _hideTimer.Start();
        }

        void Card_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (CloseButton.IsMouseOver) return;
            if (e.ClickCount == 2)
            {
                OpenFile();
                e.Handled = true;
                return;
            }
            _pressed = true;
            _dragging = false;
            _dragStart = e.GetPosition(this);
            Card.CaptureMouse();
            _hideTimer.Stop();
        }

        void Card_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
            var pos = e.GetPosition(this);
            double dx = Math.Abs(pos.X - _dragStart.X);
            double dy = Math.Abs(pos.Y - _dragStart.Y);
            if (dx < SystemParameters.MinimumHorizontalDragDistance && dy < SystemParameters.MinimumVerticalDragDistance) return;

            _pressed = false;
            _dragging = true;
            Card.ReleaseMouseCapture();
            try
            {
                if (_moved && !File.Exists(_path))
                {
                    SetStatus("文件已移动，无法再次拖拽");
                    return;
                }
                var data = new DataObject();
                var files = new StringCollection { _path };
                data.SetFileDropList(files);
                data.SetText(_path);
                // Prefer Copy for a normal drag; holding Shift during the drag still lets shell targets
                // (Explorer, desktop, chat apps that support it) switch the operation to Move.
                try
                {
                    // Keep the stream open until DoDragDrop finishes; shell targets read it lazily.
                    var pref = new MemoryStream(BitConverter.GetBytes(unchecked((int)1))); // DROPEFFECT_COPY
                    data.SetData("Preferred DropEffect", pref);
                }
                catch { }
                if (_image != null)
                {
                    try { data.SetData(DataFormats.Bitmap, _image); } catch { }
                }
                var effect = DragDrop.DoDragDrop(Card, data, DragDropEffects.Copy | DragDropEffects.Move);
                if (effect == DragDropEffects.Move)
                {
                    if (!File.Exists(_path))
                    {
                        _moved = true;
                        _defaultHintForMoved();
                        SetStatus("已移动文件 ✓");
                    }
                    else
                    {
                        SetStatus("已请求移动文件 ✓");
                    }
                    _log?.Info("Preview drag completed (Move): " + _path);
                    try { _onFileMoved?.Invoke(_path); } catch { }
                }
                else if (effect == DragDropEffects.Copy)
                {
                    SetStatus("已拖出文件（复制）✓");
                    _log?.Info("Preview drag completed (Copy): " + _path);
                }
                else
                {
                    SetStatus("已取消拖拽");
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("Preview drag failed: " + ex.Message);
                SetStatus("拖拽失败：" + ex.Message);
            }
            finally
            {
                _dragging = false;
                ResetHideTimer();
            }
            e.Handled = true;
        }

        void _defaultHintForMoved()
        {
            HintText.ToolTip = "文件已移动";
        }

        void Card_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_pressed) return;
            _pressed = false;
            Card.ReleaseMouseCapture();
            CopyAgain();
            ResetHideTimer();
            e.Handled = true;
        }

        void CopyAgain()
        {
            try
            {
                if (_isVideo || _image == null)
                {
                    bool ok = ClipboardService.SetText(_path);
                    SetStatus(ok ? "已复制文件路径 ✓" : "复制路径失败");
                }
                else
                {
                    bool ok = ClipboardService.SetImageAndFile(_image, _path);
                    SetStatus(ok ? "已复制图片到剪贴板 ✓" : "复制图片失败");
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("Preview copy failed: " + ex.Message);
                SetStatus("复制失败：" + ex.Message);
            }
        }

        void SetStatus(string text)
        {
            HintText.Text = text;
            HintText.Foreground = AccentHintBrush;
            _statusTimer.Stop();
            _statusTimer.Start();
        }

        void OpenFile()
        {
            try
            {
                Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _log?.Warn("Preview open file failed: " + ex.Message);
                SetStatus("打开失败：" + ex.Message);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _hideTimer.Stop();
            _statusTimer.Stop();
            CloseMediaPlayer();
            base.OnClosed(e);
        }
    }
}
