using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace CaptureSMX.Services
{
    public static class MonitorService
    {
        public static Rectangle GetVirtualScreenBounds()
        {
            int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int w = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int h = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            if (w <= 0 || h <= 0) throw new InvalidOperationException("无法获取虚拟屏幕尺寸。");
            return new Rectangle(x, y, w, h);
        }

        public static List<MonitorInfo> Enumerate()
        {
            var raw = new List<MonitorInfo>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref NativeMethods.RECT rect, IntPtr data) =>
            {
                var mi = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
                if (NativeMethods.GetMonitorInfo(hMon, ref mi))
                {
                    raw.Add(new MonitorInfo
                    {
                        Handle = hMon,
                        DeviceName = mi.szDevice ?? "",
                        Bounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom),
                        WorkArea = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
                        IsPrimary = (mi.dwFlags & 1) != 0
                    });
                }
                return true;
            }, IntPtr.Zero);

            var ordered = raw.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ToList();
            for (int i = 0; i < ordered.Count; i++) ordered[i].Index = i;
            return ordered;
        }

        public static MonitorInfo FromPoint(Point physicalPoint)
        {
            var h = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = physicalPoint.X, Y = physicalPoint.Y }, NativeMethods.MONITOR_DEFAULTTONEAREST);
            return FromHandle(h) ?? Enumerate().FirstOrDefault() ?? throw new InvalidOperationException("未找到可用显示器。");
        }

        public static MonitorInfo FromCursor()
        {
            if (!NativeMethods.GetCursorPos(out var pt)) throw new InvalidOperationException("无法获取鼠标位置。");
            return FromPoint(new Point(pt.X, pt.Y));
        }

        public static MonitorInfo FromHandle(IntPtr hMon)
        {
            if (hMon == IntPtr.Zero) return null;
            var mi = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
            if (!NativeMethods.GetMonitorInfo(hMon, ref mi)) return null;
            var bounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            // Use the enumerated list to keep stable displayed indices.
            var all = Enumerate();
            var match = all.FirstOrDefault(m => m.Handle == hMon) ?? all.FirstOrDefault(m => m.Bounds == bounds);
            return match ?? new MonitorInfo
            {
                Handle = hMon,
                DeviceName = mi.szDevice ?? "",
                Bounds = bounds,
                WorkArea = Rectangle.FromLTRB(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
                IsPrimary = (mi.dwFlags & 1) != 0
            };
        }
    }
}
