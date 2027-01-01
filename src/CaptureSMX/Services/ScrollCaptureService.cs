using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using Size = System.Drawing.Size;

namespace CaptureSMX.Services
{
    /// <summary>
    /// 滚动长截图：用户在选区内滚动鼠标滚轮，每次滚动停稳后抓一帧，按纵向像素对齐把新增的行拼到结果图底部。
    /// 只支持向下滚动拼接；按「完成 / Enter」输出长图，「取消 / Esc」放弃。
    /// </summary>
    public static class ScrollCaptureService
    {
        const int MaxHeight = 20000;

        public static async Task<BitmapSource> RunAsync(System.Drawing.Rectangle region, Logger log)
        {
            if (region.Width < 40 || region.Height < 40) return null;
            var bar = new ScrollCaptureBarWindow(region, log);
            var finish = new TaskCompletionSource<bool>();
            var wheelSignal = new AutoResetEvent(false);
            var stop = false;
            int captured = 0, accW = region.Width, accH = 0;
            byte[] acc = null;

            bar.FinishRequested += () => { stop = true; finish.TrySetResult(true); };
            bar.CancelRequested += () => { stop = true; finish.TrySetResult(false); };
            bar.WheelInRegion += () => { try { wheelSignal.Set(); } catch { } };

            // capture worker
            var worker = Task.Run(() =>
            {
                try
                {
                    Thread.Sleep(320); // 等遮罩窗口彻底消失再抓首帧，避免首帧混入正在关闭的遮罩
                    var first = CaptureToBgra(region, log);
                    if (first == null) return;
                    acc = first.Item1; accH = first.Item2; accW = first.Item3;
                    captured = 1;
                    UpdateProgress(bar, log, accW, accH, captured);

                    while (!stop)
                    {
                        if (!wheelSignal.WaitOne(120)) continue;
                        if (stop) break;
                        // 等滚轮停下来（期间继续收到滚轮就顺延）
                        while (!stop && wheelSignal.WaitOne(420)) { }
                        if (stop) break;
                        var shot = CaptureToBgra(region, log);
                        if (shot == null) continue;
                        string diag;
                        int added = AppendShot(ref acc, ref accH, accW, shot.Item1, shot.Item2, out diag);
                        if (added > 0)
                        {
                            captured++;
                            UpdateProgress(bar, log, accW, accH, captured);
                            if (accH >= MaxHeight)
                            {
                                stop = true;
                                finish.TrySetResult(true);
                                break;
                            }
                        }
                        else log?.Info($"Scroll capture: frame had no confident match (acc={accW}x{accH}) " + diag);
                    }
                }
                catch (Exception ex) { log?.Error("滚动长截图抓取失败", ex); finish.TrySetResult(false); }
                finally { try { wheelSignal.Dispose(); } catch { } }
            });

            bar.Show();
            try
            {
                bool ok = await finish.Task;
                stop = true;
                try { await worker; } catch { }
                log?.Info($"Scroll capture finished: ok={ok} size={accW}x{accH} frames={captured}");
                if (!ok || acc == null || accH <= region.Height) return null;
                var bmp = BitmapSource.Create(accW, accH, 96, 96, PixelFormats.Bgra32, null, acc, accW * 4);
                bmp.Freeze();
                return bmp;
            }
            finally
            {
                try { bar.Close(); } catch { }
            }
        }

        static void UpdateProgress(ScrollCaptureBarWindow bar, Logger log, int w, int h, int frames)
        {
            try
            {
                bar.Dispatcher.BeginInvoke(new Action(() => bar.SetProgress(w, h, frames)), DispatcherPriority.Background);
            }
            catch { }
        }

        static Tuple<byte[], int, int> CaptureToBgra(System.Drawing.Rectangle region, Logger log)
        {
            using var bmp = new Bitmap(region.Width, region.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(region.X, region.Y, 0, 0, new Size(region.Width, region.Height), CopyPixelOperation.SourceCopy);
            var data = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] bytes = new byte[bmp.Width * bmp.Height * 4];
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * stride), bytes, y * bmp.Width * 4, bmp.Width * 4);
                return Tuple.Create(bytes, bmp.Height, bmp.Width);
            }
            finally { bmp.UnlockBits(data); }
        }

        /// <summary>把新一帧底部新增的行拼到累计图后面，返回新增行数（0 表示没找到可信偏移）。</summary>
        static int AppendShot(ref byte[] acc, ref int accH, int w, byte[] shot, int shotH, out string diag)
        {
            diag = "";
            int T = Math.Min(28, Math.Min(accH, shotH) - 6);
            if (T < 8) return 0;
            int maxK = shotH - T;
            int bestK = -1;
            long bestScore = long.MaxValue;
            int sampleCols = 0;
            for (int x = 0; x < w; x += 8) sampleCols++;
            int sampleRows = 0;
            for (int y = 0; y < T; y += 2) sampleRows++;
            long maxAccept = (long)(12.0 * sampleRows * sampleCols * 2);
            for (int k = 0; k <= maxK; k++)
            {
                long score = 0;
                for (int y = 0; y < T; y += 2)
                {
                    int aBase = ((accH - T + y) * w) * 4;
                    int bBase = ((k + y) * w) * 4;
                    for (int x = 0; x < w; x += 8)
                    {
                        int ai = aBase + x * 4, bi = bBase + x * 4;
                        score += Math.Abs(acc[ai + 1] - shot[bi + 1]) + Math.Abs(acc[ai + 2] - shot[bi + 2]);
                    }
                    if (score >= bestScore || score > maxAccept) break;
                }
                if (score < bestScore) { bestScore = score; bestK = k; }
            }
            double avg = bestK < 0 ? -1 : bestScore / (2.0 * sampleRows * sampleCols);
            int foundD = bestK < 0 ? -1 : accH - T - bestK;
            diag = $"avg={avg:F1} (limit 12) k={bestK} d={foundD} T={T}";
            if (bestK < 0 || bestScore > maxAccept) return 0;
            int d = accH - T - bestK; // 页面向上滚动的像素数
            if (d <= 0) return 0;
            int appendStart = T + bestK;
            int addRows = shotH - appendStart;
            if (addRows <= 0) return 0;
            if (accH + addRows > MaxHeight) addRows = MaxHeight - accH;
            if (addRows <= 0) return 0;
            byte[] grown = new byte[w * (accH + addRows) * 4];
            Buffer.BlockCopy(acc, 0, grown, 0, accH * w * 4);
            Buffer.BlockCopy(shot, appendStart * w * 4, grown, accH * w * 4, addRows * w * 4);
            acc = grown;
            accH += addRows;
            return addRows;
        }
    }

    /// <summary>滚动长截图时的顶部提示小条（与录制气泡同风格，不进入抓屏）。</summary>
    public sealed class ScrollCaptureBarWindow : Window
    {
        readonly System.Drawing.Rectangle _region;
        readonly Logger _log;
        readonly TextBlock _progress;
        IntPtr _hook = IntPtr.Zero;
        IntPtr _kbdHook = IntPtr.Zero;
        LowLevelMouseProc _proc;
        LowLevelKeyboardProc _kbdProc;
        const int WH_MOUSE_LL = 14;
        const int WH_KEYBOARD_LL = 13;
        const int WM_MOUSEWHEEL = 0x020A;
        const int WM_KEYDOWN = 0x0100;
        const int WM_SYSKEYDOWN = 0x0104;
        public event Action FinishRequested;
        public event Action CancelRequested;
        public event Action WheelInRegion;

        public ScrollCaptureBarWindow(System.Drawing.Rectangle region, Logger log)
        {
            _region = region;
            _log = log;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -10000; Top = -10000;
            Title = "CaptureSMX 滚动长截图";
            SizeToContent = SizeToContent.WidthAndHeight;

            var root = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x13, 0x1B, 0x27)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x4C, 0x66)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 7, 8, 7)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = "滚动滚轮向下滚动页面，自动拼接",
                Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF6, 0xFC)),
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            _progress = new TextBlock
            {
                Text = "0×0",
                Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0xC5, 0xFF)),
                FontSize = 11.5,
                Margin = new Thickness(10, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(_progress);
            var finishBtn = MakeButton("完成 Enter", Color.FromRgb(0x2D, 0x7F, 0xE0), Colors.White);
            finishBtn.Click += (s, e) => FinishRequested?.Invoke();
            var cancelBtn = MakeButton("取消 Esc", Color.FromRgb(0x22, 0x32, 0x47), Color.FromRgb(0xE4, 0xEC, 0xF8));
            cancelBtn.Click += (s, e) => CancelRequested?.Invoke();
            sp.Children.Add(finishBtn);
            sp.Children.Add(cancelBtn);
            root.Child = sp;
            Content = root;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; FinishRequested?.Invoke(); }
                else if (e.Key == Key.Escape) { e.Handled = true; CancelRequested?.Invoke(); }
            };
        }

        static Button MakeButton(string text, Color bg, Color fg)
        {
            var b = new Button
            {
                Content = text,
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(10, 3, 10, 3),
                Background = new SolidColorBrush(bg),
                Foreground = new SolidColorBrush(fg),
                BorderThickness = new Thickness(0),
                FontSize = 12,
                Cursor = Cursors.Hand,
                Focusable = false
            };
            return b;
        }

        public void SetProgress(int w, int h, int frames)
        {
            if (_progress != null) _progress.Text = $"{w}×{h} · {frames} 帧";
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                WindowPlacement.ExcludeFromCapture(this, _log);
                _proc = HookProc;
                _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, IntPtr.Zero, 0);
                _kbdProc = KeyboardHookProc;
                _kbdHook = SetWindowsHookExKbd(WH_KEYBOARD_LL, _kbdProc, IntPtr.Zero, 0);
            }
            catch (Exception ex) { _log?.Warn("ScrollCaptureBar init failed: " + ex.Message); }
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            try
            {
                UpdateLayout();
                var wa = MonitorService.FromPoint(new System.Drawing.Point(_region.X + _region.Width / 2, _region.Y + _region.Height / 2)).WorkArea;
                var src = PresentationSource.FromVisual(this);
                double dpi = 1.0;
                if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                int pw = Math.Max(1, (int)Math.Round(ActualWidth * dpi)), ph = Math.Max(1, (int)Math.Round(ActualHeight * dpi));
                int x = wa.Left + (wa.Width - pw) / 2;
                int y = wa.Top + 24;
                WindowPlacement.SetPhysicalBounds(this, x, y, pw, ph);
                _log?.Info($"Scroll capture bar placed: phys=({x},{y},{pw},{ph}) dpi={dpi:F2}");
            }
            catch (Exception ex) { _log?.Warn("ScrollCaptureBar placement failed: " + ex.Message); }
        }

        // 全局键盘钩子：用户滚动页面时焦点在别的窗口上，Enter / Esc 也要能结束或取消长截图
        IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        int vk = Marshal.ReadInt32(lParam);
                        if (vk == 0x0D) { FinishRequested?.Invoke(); return (IntPtr)1; }
                        if (vk == 0x1B) { CancelRequested?.Invoke(); return (IntPtr)1; }
                    }
                }
            }
            catch { }
            return CallNextHookEx(_kbdHook, nCode, wParam, lParam);
        }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && wParam.ToInt32() == WM_MOUSEWHEEL)
                {
                    NativeMethods.GetCursorPos(out var pt);
                    if (_region.Contains(new System.Drawing.Point(pt.X, pt.Y)))
                    {
                        var wheel = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                        int delta = (short)((wheel.mouseData >> 16) & 0xFFFF);
                        if (delta < 0) WheelInRegion?.Invoke(); // 仅向下滚动触发抓帧
                    }
                }
            }
            catch { }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        protected override void OnClosed(EventArgs e)
        {
            try { if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook); } catch { }
            try { if (_kbdHook != IntPtr.Zero) UnhookWindowsHookEx(_kbdHook); } catch { }
            _hook = IntPtr.Zero; _kbdHook = IntPtr.Zero;
            base.OnClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }
        delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", EntryPoint = "SetWindowsHookEx", SetLastError = true)]
        static extern IntPtr SetWindowsHookExKbd(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    }
}
