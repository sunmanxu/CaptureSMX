using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CaptureSMX.Services;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX.UI
{
    /// <summary>
    /// Click-through border drawn just outside the recorded region. Excluded from capture so the
    /// outline stays visible to the user during recording without appearing in the MP4.
    /// </summary>
    public sealed class RecordingFrameWindow : Window
    {
        readonly Rectangle _region;
        readonly Logger _log;
        const int PaddingPhys = 6;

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
            IsHitTestVisible = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -10000; Top = -10000;
            Title = "CaptureSMX 录制范围";
            var accent = new SolidColorBrush(Color.FromRgb(0x57, 0xA9, 0xFF));
            accent.Freeze();
            Content = new Border
            {
                BorderBrush = accent,
                BorderThickness = new Thickness(2),
                Background = Brushes.Transparent,
                SnapsToDevicePixels = true,
                Opacity = 0.96
            };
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
                _log?.Info($"Recording frame shown: region=({_region.X},{_region.Y},{_region.Width},{_region.Height}); click-through and excluded from capture");
            }), DispatcherPriority.Loaded);
        }

        void PlaceFrame()
        {
            WindowPlacement.SetPhysicalBounds(this, _region.X - PaddingPhys, _region.Y - PaddingPhys,
                _region.Width + PaddingPhys * 2, _region.Height + PaddingPhys * 2);
            WindowPlacement.MakeClickThrough(this, _log);
            WindowPlacement.ExcludeFromCapture(this, _log);
        }
    }
}
