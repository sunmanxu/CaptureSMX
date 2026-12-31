using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    public partial class RecordingBarWindow : Window
    {
        readonly MonitorInfo _monitor;
        readonly Logger _log;
        readonly DispatcherTimer _timer;
        DateTime _startedUtc;
        bool _stopping;

        public event Action StopRequested;

        public RecordingBarWindow(MonitorInfo monitor, Logger log, int regionWidth = 0, int regionHeight = 0)
        {
            InitializeComponent();
            _monitor = monitor;
            _log = log;
            if (regionWidth > 0 && regionHeight > 0)
                RegionText.Text = $"{regionWidth} × {regionHeight}";
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += (s, e) => Refresh();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            WindowPlacement.PlaceTopCenter(this, _monitor, 26, excludeFromCapture: true, _log);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(() => WindowPlacement.PlaceTopCenter(this, _monitor, 26, excludeFromCapture: true, _log)), DispatcherPriority.Loaded);
            _log?.Info("RecordingBar shown; excluded from capture via WDA_EXCLUDEFROMCAPTURE");
        }

        public void Start(DateTime startedUtc)
        {
            _startedUtc = startedUtc;
            Refresh();
            _timer.Start();
        }

        public void SetStopping(string text = "正在保存…")
        {
            _stopping = true;
            _timer.Stop();
            StopButton.IsEnabled = false;
            StopButton.Content = text;
            RecDot.Opacity = 0.3;
        }

        void Refresh()
        {
            if (_stopping) return;
            var elapsed = DateTime.UtcNow - _startedUtc;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            ElapsedText.Text = elapsed.TotalHours >= 1 ? elapsed.ToString(@"hh\:mm\:ss") : elapsed.ToString(@"mm\:ss");
        }

        void StopButton_Click(object sender, RoutedEventArgs e)
        {
            if (_stopping) return;
            StopRequested?.Invoke();
        }

        void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && !(e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase))
            {
                try { DragMove(); } catch { }
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            base.OnClosed(e);
        }
    }
}
