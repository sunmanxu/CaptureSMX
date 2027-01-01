using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

namespace CaptureSMX.Services
{
    public sealed class SmartRegionHit
    {
        public Rectangle LocalBounds { get; set; }
        public string Label { get; set; } = "";
        public string Kind { get; set; } = "";
        public IntPtr WindowHandle { get; set; }
    }

    /// <summary>
    /// Detects the window or UI control under the cursor for the screenshot overlay's
    /// click-to-select hover preview. All cross-process UIAutomation work is cooperative
    /// cancellable and is meant to run on a background thread so a slow target window
    /// can never freeze the capture UI.
    /// </summary>
    public static class SmartRegionDetector
    {
        static readonly HashSet<string> DesktopClasses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow",
            "SysShadow", "ForegroundStaging", "MultitaskingViewFrame", "Xaml_WindowedPopupClass"
        };

        public static SmartRegionHit Detect(IntPtr overlayHwnd, Point screenPoint, Rectangle virtualBounds)
            => Detect(overlayHwnd, screenPoint, virtualBounds, CancellationToken.None);

        public static SmartRegionHit Detect(IntPtr overlayHwnd, Point screenPoint, Rectangle virtualBounds, CancellationToken ct)
        {
            try
            {
                var candidates = new List<IntPtr>();
                NativeMethods.EnumWindows((h, l) =>
                {
                    if (ct.IsCancellationRequested) return false;
                    if (h == overlayHwnd) return true;
                    if (!NativeMethods.IsWindowVisible(h)) return true;
                    if (NativeMethods.IsIconic(h)) return true;
                    candidates.Add(h);
                    return true;
                }, IntPtr.Zero);
                if (ct.IsCancellationRequested) return null;

                uint ownPid = (uint)Environment.ProcessId;
                foreach (var h in candidates)
                {
                    if (ct.IsCancellationRequested) return null;
                    NativeMethods.GetWindowThreadProcessId(h, out uint pid);
                    if (pid == ownPid) continue;
                    try
                    {
                        long ex = NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE).ToInt64();
                        if ((ex & NativeMethods.WS_EX_TRANSPARENT) != 0) continue;
                    }
                    catch { }
                    if (IsCloaked(h)) continue;

                    string cls = GetClassName(h);
                    if (DesktopClasses.Contains(cls)) continue;

                    if (!TryGetBounds(h, out Rectangle wr)) continue;
                    if (wr.Width < 24 || wr.Height < 24) continue;
                    if (screenPoint.X < wr.Left || screenPoint.X >= wr.Right || screenPoint.Y < wr.Top || screenPoint.Y >= wr.Bottom) continue;
                    wr = Rectangle.Intersect(wr, virtualBounds);
                    if (wr.Width < 24 || wr.Height < 24) continue;

                    // Try a specific control / button first, constrained to the window under the cursor.
                    var control = TryDetectControl(screenPoint, wr, virtualBounds, h, ct);
                    if (control != null) return control;

                    string title = GetWindowTitle(h);
                    string label = string.IsNullOrWhiteSpace(title) ? FriendlyWindowName(cls) : title.Trim();
                    if (label.Length > 32) label = label.Substring(0, 31) + "…";
                    return new SmartRegionHit
                    {
                        WindowHandle = h,
                        Kind = "窗口",
                        Label = "窗口 · " + label,
                        LocalBounds = new Rectangle(wr.X - virtualBounds.X, wr.Y - virtualBounds.Y, wr.Width, wr.Height)
                    };
                }
            }
            catch { }

            // Desktop / nothing selectable: fall back to the monitor under the cursor.
            try
            {
                if (ct.IsCancellationRequested) return null;
                var mon = MonitorService.FromPoint(screenPoint);
                if (mon != null)
                {
                    var b = Rectangle.Intersect(mon.Bounds, virtualBounds);
                    return new SmartRegionHit
                    {
                        Kind = "屏幕",
                        Label = "屏幕 · " + mon.Index,
                        LocalBounds = new Rectangle(b.X - virtualBounds.X, b.Y - virtualBounds.Y, b.Width, b.Height)
                    };
                }
            }
            catch { }
            return null;
        }

        static SmartRegionHit TryDetectControl(Point screenPoint, Rectangle windowRect, Rectangle virtualBounds, IntPtr windowHwnd, CancellationToken ct)
        {
            try
            {
                AutomationElement winEl = null;
                try { winEl = AutomationElement.FromHandle(windowHwnd); } catch { return null; }
                if (winEl == null) return null;

                AutomationElement bestEl = null;
                Rectangle bestRect = Rectangle.Empty;
                double bestArea = double.MaxValue;
                ControlType bestType = null;
                string bestName = "";
                int visited = 0;
                const int MaxVisited = 1600;

                var stack = new Stack<(AutomationElement El, int Depth)>();
                stack.Push((winEl, 0));
                while (stack.Count > 0 && visited < MaxVisited)
                {
                    if (ct.IsCancellationRequested) return null;
                    var (parent, depth) = stack.Pop();
                    if (parent == null || depth > 12) continue;

                    AutomationElement child = null;
                    try { child = TreeWalker.ControlViewWalker.GetFirstChild(parent); } catch { child = null; }
                    int guard = 0;
                    while (child != null && guard++ < 160 && visited < MaxVisited)
                    {
                        if (ct.IsCancellationRequested) return null;
                        visited++;
                        try
                        {
                            var cur = child.Current;
                            var ur = cur.BoundingRectangle;
                            if (!ur.IsEmpty && !double.IsInfinity(ur.Width) && !double.IsInfinity(ur.Height) &&
                                !double.IsNaN(ur.Width) && !double.IsNaN(ur.Height) && ur.Width >= 2 && ur.Height >= 2 &&
                                screenPoint.X >= ur.X - 1 && screenPoint.X <= ur.Right + 1 &&
                                screenPoint.Y >= ur.Y - 1 && screenPoint.Y <= ur.Bottom + 1)
                            {
                                var ctType = cur.ControlType;
                                string name = (cur.Name ?? "").Trim();
                                var raw = new Rectangle((int)Math.Round(ur.X), (int)Math.Round(ur.Y), (int)Math.Round(ur.Width), (int)Math.Round(ur.Height));
                                Rectangle er = Rectangle.Intersect(raw, windowRect);
                                if (er.Width >= 12 && er.Height >= 10)
                                {
                                    double area = (double)er.Width * er.Height;
                                    double ratio = area / Math.Max(1.0, (double)windowRect.Width * windowRect.Height);
                                    if (IsInteractive(ctType) && ratio < 0.98)
                                    {
                                        if (area < bestArea)
                                        {
                                            bestEl = child;
                                            bestRect = er;
                                            bestArea = area;
                                            bestType = ctType;
                                            bestName = name;
                                        }
                                    }
                                    else
                                    {
                                        stack.Push((child, depth + 1));
                                    }
                                }
                            }
                        }
                        catch { }
                        try { child = TreeWalker.ControlViewWalker.GetNextSibling(child); } catch { break; }
                    }
                }

                if (bestEl != null && bestType != null)
                {
                    bestRect = Rectangle.Intersect(bestRect, virtualBounds);
                    if (bestRect.Width >= 8 && bestRect.Height >= 8)
                        return MakeHit(bestRect, virtualBounds, windowHwnd, ControlLabel(bestType), bestName);
                }
            }
            catch { }
            return null;
        }

        static SmartRegionHit MakeHit(Rectangle er, Rectangle virtualBounds, IntPtr hwnd, string kind, string name)
        {
            er = Rectangle.Intersect(er, virtualBounds);
            if (name.Length > 32) name = name.Substring(0, 31) + "…";
            return new SmartRegionHit
            {
                WindowHandle = hwnd,
                Kind = "控件",
                Label = string.IsNullOrWhiteSpace(name) ? kind : kind + " · " + name,
                LocalBounds = new Rectangle(er.X - virtualBounds.X, er.Y - virtualBounds.Y, er.Width, er.Height)
            };
        }

        static bool IsInteractive(ControlType ct)
        {
            return ct == ControlType.Button || ct == ControlType.MenuItem || ct == ControlType.TabItem ||
                   ct == ControlType.ListItem || ct == ControlType.Edit || ct == ControlType.CheckBox ||
                   ct == ControlType.ComboBox || ct == ControlType.Hyperlink || ct == ControlType.RadioButton ||
                   ct == ControlType.TreeItem || ct == ControlType.Slider || ct == ControlType.Thumb ||
                   ct == ControlType.Menu || ct == ControlType.Spinner || ct == ControlType.DataItem;
        }

        static string ControlLabel(ControlType ct)
        {
            if (ct == ControlType.Button) return "按钮";
            if (ct == ControlType.MenuItem) return "菜单";
            if (ct == ControlType.TabItem) return "标签";
            if (ct == ControlType.ListItem || ct == ControlType.DataItem) return "列表项";
            if (ct == ControlType.Edit) return "输入框";
            if (ct == ControlType.CheckBox) return "复选框";
            if (ct == ControlType.RadioButton) return "单选项";
            if (ct == ControlType.ComboBox) return "下拉框";
            if (ct == ControlType.Hyperlink) return "链接";
            if (ct == ControlType.TreeItem) return "树节点";
            if (ct == ControlType.Slider) return "滑块";
            if (ct == ControlType.Thumb) return "滚动块";
            if (ct == ControlType.Text) return "文字";
            if (ct == ControlType.Image) return "图片";
            if (ct == ControlType.Menu) return "菜单";
            return "控件";
        }

        static bool TryGetBounds(IntPtr hwnd, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            try
            {
                int size = Marshal.SizeOf<NativeMethods.RECT>();
                if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out NativeMethods.RECT r, size) == 0 &&
                    r.Right > r.Left && r.Bottom > r.Top)
                {
                    rect = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                    return true;
                }
            }
            catch { }
            if (NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT gr) && gr.Right > gr.Left && gr.Bottom > gr.Top)
            {
                rect = new Rectangle(gr.Left, gr.Top, gr.Right - gr.Left, gr.Bottom - gr.Top);
                return true;
            }
            return false;
        }

        static bool IsCloaked(IntPtr hwnd)
        {
            try
            {
                if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0)
                    return cloaked != 0;
            }
            catch { }
            return false;
        }

        static string GetClassName(IntPtr hwnd)
        {
            try
            {
                var sb = new StringBuilder(256);
                int n = NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString(0, n) : "";
            }
            catch { return ""; }
        }

        static string GetWindowTitle(IntPtr hwnd)
        {
            try
            {
                var sb = new StringBuilder(512);
                int n = NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString(0, n) : "";
            }
            catch { return ""; }
        }

        static string FriendlyWindowName(string cls)
        {
            if (string.IsNullOrWhiteSpace(cls)) return "窗口";
            if (cls.StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase)) return "浏览器窗口";
            if (cls.StartsWith("CabinetWClass", StringComparison.OrdinalIgnoreCase)) return "文件资源管理器";
            if (cls.StartsWith("Notepad", StringComparison.OrdinalIgnoreCase)) return "记事本";
            if (cls == "#32770") return "对话框";
            return "窗口";
        }
    }
}
