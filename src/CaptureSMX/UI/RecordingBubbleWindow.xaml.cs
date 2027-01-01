using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    /// <summary>
    /// Compact HubSMX-style recording bubble docked above the taskbar's tray corner. Replaces the
    /// old top-center recording bar: shows active elapsed time, pause/resume and stop buttons only.
    /// </summary>
    public partial class RecordingBubbleWindow : Window
    {
        readonly MonitorInfo _monitor;
        readonly Logger _log;
        readonly Func<bool> _togglePause;
        readonly Action _stop;
        readonly Func<bool> _isPaused;
        readonly Func<TimeSpan> _elapsed;
        readonly Action _cancel;
        readonly Func<string> _detail;
        readonly DispatcherTimer _timer;
        bool _stopping;
        bool _pausedVisual;
        static readonly SolidColorBrush RedBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
        static readonly SolidColorBrush AmberBrush = Frozen(Color.FromRgb(0xFF, 0xB0, 0x20));
        static readonly SolidColorBrush WhiteBrush = Frozen(Color.FromRgb(0xF2, 0xF6, 0xFC));
        static readonly SolidColorBrush GrayBrush = Frozen(Color.FromRgb(0x8A, 0x96, 0xA8));
        static readonly SolidColorBrush RedDotBrush = Frozen(Color.FromRgb(0xFF, 0x54, 0x54));

        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public RecordingBubbleWindow(MonitorInfo monitor, Logger log, Func<bool> togglePause, Action stop, Func<bool> isPaused, Func<TimeSpan> elapsed, Action cancel = null, Func<string> detail = null)
        {
            InitializeComponent();
            _cancel = cancel;
            _detail = detail;
            _monitor = monitor;
            _log = log;
            _togglePause = togglePause;
            _stop = stop;
            _isPaused = isPaused;
            _elapsed = elapsed;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += (s, e) => Refresh();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) WindowPlacement.MakeNonActivating(this, _log);
            PlaceBubble();
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                PlaceBubble();
                Refresh();
                _timer.Start();
                _log?.Info("Recording bubble shown; excluded from capture via WDA_EXCLUDEFROMCAPTURE");
            }), DispatcherPriority.Loaded);
        }

        void PlaceBubble()
        {
            // 录制气泡跟随录制所在的显示器（不再固定主屏右下角）
            var target = _monitor ?? MonitorService.Enumerate().FirstOrDefault(m => m.IsPrimary);
            if (target == null) return;
            // Visual-test hook only: normal runs always exclude the bubble from capture.
            bool exclude = Environment.GetEnvironmentVariable("CAPTURESMX_BUBBLE_VISUAL_TEST") != "1";
            WindowPlacement.PlaceBottomRight(this, target.WorkArea, 12, excludeFromCapture: exclude, _log);
        }

        public void SetStopping(string text = "保存中")
        {
            _stopping = true;
            _timer.Stop();
            PauseButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            StopButton.IsEnabled = false;
            StopButton.Content = text;
            StatusText.Text = "保存中";
            StatusText.Foreground = AmberBrush;
            RecDot.Fill = GrayBrush;
        }

        void Refresh()
        {
            if (_stopping) return;
            TimeSpan el;
            try { el = _elapsed?.Invoke() ?? TimeSpan.Zero; } catch { el = TimeSpan.Zero; }
            if (el < TimeSpan.Zero) el = TimeSpan.Zero;
            ElapsedText.Text = el.TotalHours >= 1 ? el.ToString(@"hh\:mm\:ss") : el.ToString(@"mm\:ss");
            try { if (DetailText != null && _detail != null) DetailText.Text = _detail() ?? string.Empty; } catch { }
            bool paused = false;
            try { paused = _isPaused?.Invoke() == true; } catch { }
            if (paused != _pausedVisual)
            {
                _pausedVisual = paused;
                ApplyPausedVisual(paused);
            }
        }

        void ApplyPausedVisual(bool paused)
        {
            if (paused)
            {
                StatusText.Text = "已暂停";
                StatusText.Foreground = AmberBrush;
                ElapsedText.Foreground = AmberBrush;
                RecDot.Fill = GrayBrush;
                PauseGlyph.Text = "\uE768";
                PauseButton.ToolTip = "继续录制";
            }
            else
            {
                StatusText.Text = "REC";
                StatusText.Foreground = RedBrush;
                ElapsedText.Foreground = WhiteBrush;
                RecDot.Fill = RedDotBrush;
                PauseGlyph.Text = "\uE769";
                PauseButton.ToolTip = "暂停录制";
            }
        }

        void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (_stopping) return;
            try { _togglePause?.Invoke(); } catch (Exception ex) { _log?.Warn("录制暂停切换失败: " + ex.Message); }
            Refresh();
        }

        void StopButton_Click(object sender, RoutedEventArgs e)
        {
            if (_stopping) return;
            _stop?.Invoke();
        }

        void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (_stopping) return;
            _cancel?.Invoke();
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            base.OnClosed(e);
        }
    }
}
