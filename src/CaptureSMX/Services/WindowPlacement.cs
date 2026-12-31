using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace CaptureSMX.Services
{
    public static class WindowPlacement
    {
        public static void ExcludeFromCapture(Window window, Logger log = null)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                if (!NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE))
                    log?.Warn($"SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE) 失败，Win32={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}，窗口={window.GetType().Name}");
            }
            catch (Exception ex) { log?.Warn("ExcludeFromCapture 异常: " + ex.Message); }
        }

        public static void PlaceCentered(Window window, MonitorInfo monitor, bool excludeFromCapture, Logger log = null)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero || monitor == null) return;
            int ww = window.ActualWidth > 0 ? (int)Math.Round(window.ActualWidth) : 360;
            int wh = window.ActualHeight > 0 ? (int)Math.Round(window.ActualHeight) : 180;
            if (NativeMethods.GetWindowRect(hwnd, out var wr)) { ww = wr.Width; wh = wr.Height; }
            int x = monitor.Bounds.X + (monitor.Bounds.Width - ww) / 2;
            int y = monitor.Bounds.Y + (monitor.Bounds.Height - wh) / 2;
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            if (excludeFromCapture) ExcludeFromCapture(window, log);
        }

        public static void PlaceTopCenter(Window window, MonitorInfo monitor, double topDip, bool excludeFromCapture, Logger log = null)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero || monitor == null) return;
            var dpi = VisualTreeHelper.GetDpi(window);
            int ww = window.ActualWidth > 0 ? (int)Math.Round(window.ActualWidth) : 360;
            int wh = window.ActualHeight > 0 ? (int)Math.Round(window.ActualHeight) : 60;
            if (NativeMethods.GetWindowRect(hwnd, out var wr)) { ww = wr.Width; wh = wr.Height; }
            int x = monitor.Bounds.X + (monitor.Bounds.Width - ww) / 2;
            int y = monitor.Bounds.Y + (int)Math.Round(topDip * dpi.DpiScaleY);
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            if (excludeFromCapture) ExcludeFromCapture(window, log);
        }

        public static void ForceForeground(Window window)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                // Cross-process SetForegroundWindow/AttachThreadInput can occasionally block for seconds
                // when another app's foreground thread is busy. Run it on a worker so countdown timers
                // and the WPF dispatcher are never delayed.
                System.Threading.ThreadPool.QueueUserWorkItem(_ => ForceForegroundCore(hwnd));
            }
            catch { }
        }

        static void ForceForegroundCore(IntPtr hwnd)
        {
            try
            {
                var fg = NativeMethods.GetForegroundWindow();
                uint fgPid;
                uint fgThread = fg == IntPtr.Zero ? 0 : NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                uint cur = NativeMethods.GetCurrentThreadId();
                bool attached = fgThread != 0 && fgThread != cur && NativeMethods.AttachThreadInput(cur, fgThread, true);
                try
                {
                    NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_SHOWWINDOW);
                    NativeMethods.BringWindowToTop(hwnd);
                    NativeMethods.SetForegroundWindow(hwnd);
                    NativeMethods.SetFocus(hwnd);
                }
                finally
                {
                    if (attached) NativeMethods.AttachThreadInput(cur, fgThread, false);
                }
            }
            catch { }
        }

        public static void SetPhysicalBounds(Window window, int x, int y, int width, int height)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, width, height, NativeMethods.SWP_SHOWWINDOW);
        }

        public static void MakeClickThrough(Window window, Logger log = null)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                ex |= NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch (Exception ex) { log?.Warn("MakeClickThrough 异常: " + ex.Message); }
        }

        public static void MakeNonActivating(Window window, Logger log = null)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
                ex |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
                NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
            }
            catch (Exception ex) { log?.Warn("MakeNonActivating 异常: " + ex.Message); }
        }

        public static void PlaceBottomLeft(Window window, System.Drawing.Rectangle workArea, double marginDip, bool excludeFromCapture, Logger log = null)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var dpi = VisualTreeHelper.GetDpi(window);
            int ww = window.ActualWidth > 0 ? (int)Math.Round(window.ActualWidth) : 280;
            int wh = window.ActualHeight > 0 ? (int)Math.Round(window.ActualHeight) : 200;
            if (NativeMethods.GetWindowRect(hwnd, out var wr)) { ww = wr.Width; wh = wr.Height; }
            int margin = (int)Math.Round(marginDip * dpi.DpiScaleX);
            int x = workArea.Left + margin;
            int y = workArea.Bottom - wh - margin;
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            if (excludeFromCapture) ExcludeFromCapture(window, log);
        }

        public static void PlaceBottomRight(Window window, System.Drawing.Rectangle workArea, double marginDip, bool excludeFromCapture, Logger log = null)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var dpi = VisualTreeHelper.GetDpi(window);
            int ww = window.ActualWidth > 0 ? (int)Math.Round(window.ActualWidth) : 280;
            int wh = window.ActualHeight > 0 ? (int)Math.Round(window.ActualHeight) : 56;
            if (NativeMethods.GetWindowRect(hwnd, out var wr)) { ww = wr.Width; wh = wr.Height; }
            int margin = (int)Math.Round(marginDip * dpi.DpiScaleX);
            int x = workArea.Right - ww - margin;
            int y = workArea.Bottom - wh - margin;
            NativeMethods.SetWindowPos(hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0, NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
            if (excludeFromCapture) ExcludeFromCapture(window, log);
        }
    }
}
