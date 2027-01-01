using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    public partial class CountdownWindow : Window
    {
        readonly MonitorInfo _monitor;
        readonly Logger _log;
        readonly DispatcherTimer _timer;
        int _remaining = 1;

        public bool Completed { get; private set; }

        public CountdownWindow(MonitorInfo monitor, Logger log, int seconds = 3)
        {
            InitializeComponent();
            _monitor = monitor;
            _log = log;
            _remaining = Math.Max(1, seconds);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            WindowPlacement.PlaceCentered(this, _monitor, excludeFromCapture: true, _log);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                WindowPlacement.PlaceCentered(this, _monitor, excludeFromCapture: true, _log);
                Activate();
                WindowPlacement.ForceForeground(this);
                Focus();
                Keyboard.Focus(this);
            }), DispatcherPriority.Loaded);
            CountText.Text = _remaining.ToString();
            MessageText.Text = $"录制将在 {_remaining} 秒后开始";
            _timer.Start();
            _log?.Info($"Countdown started: monitor={_monitor.DisplayLabel} seconds={_remaining}");
        }

        void Timer_Tick(object sender, EventArgs e)
        {
            _remaining--;
            if (_remaining <= 0)
            {
                _timer.Stop();
                Completed = true;
                Close();
                return;
            }
            CountText.Text = _remaining.ToString();
            MessageText.Text = $"录制将在 {_remaining} 秒后开始";
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Cancel();
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        void CancelButton_Click(object sender, RoutedEventArgs e) => Cancel();

        void Cancel()
        {
            _timer.Stop();
            Completed = false;
            _log?.Info("Countdown cancelled by user");
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            _timer.Stop();
            base.OnClosed(e);
        }
    }
}
