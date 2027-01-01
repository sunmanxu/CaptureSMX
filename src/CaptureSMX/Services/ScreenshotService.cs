using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace CaptureSMX.Services
{
    public sealed class CapturedBitmap
    {
        public BitmapSource Image { get; set; }
        public Rectangle Bounds { get; set; }
    }

    public sealed class ScreenshotService
    {
        readonly Logger _log;
        public ScreenshotService(Logger log) { _log = log; }

        public CapturedBitmap CaptureVirtualScreen()
        {
            var vs = MonitorService.GetVirtualScreenBounds();
            return CaptureScreenRect(vs);
        }

        public CapturedBitmap CaptureScreenRect(Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentException("截图区域尺寸无效。");
            using var bmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(rect.X, rect.Y, 0, 0, new System.Drawing.Size(rect.Width, rect.Height), CopyPixelOperation.SourceCopy);
            }
            IntPtr hbmp = bmp.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(hbmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return new CapturedBitmap { Image = src, Bounds = rect };
            }
            finally
            {
                NativeGdi.DeleteObject(hbmp);
            }
        }

        public static string BuildFileName(string template, DateTime now)
        {
            string tpl = string.IsNullOrWhiteSpace(template) ? "Screenshot_{yyyyMMdd_HHmmss_fff}" : template.Trim();
            // 只把 {…} 里的内容当作日期格式串求值，花括号外的文字原样保留（不能整串套 DateTime.ToString：Screenshot 里的 S/h/m/t 会被当成时间格式符）
            string name = System.Text.RegularExpressions.Regex.Replace(tpl, @"\{([^{}]*)\}", m =>
            {
                string fmt = m.Groups[1].Value;
                if (fmt.Length == 0) return "";
                try { return now.ToString(fmt); } catch { return m.Value; }
            });
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (string.IsNullOrWhiteSpace(name)) name = "Screenshot_" + now.ToString("yyyyMMdd_HHmmss_fff");
            return name;
        }

        public string SavePng(BitmapSource image, string directory, out string error, string nameTemplate = null)
        {
            error = null;
            try
            {
                if (string.IsNullOrWhiteSpace(directory)) throw new InvalidOperationException("截图保存目录为空。");
                Directory.CreateDirectory(directory);
                string baseName = BuildFileName(nameTemplate, DateTime.Now);
                string path = Path.Combine(directory, baseName + ".png");
                int n = 1;
                while (File.Exists(path)) path = Path.Combine(directory, $"{baseName}_{n++}.png");
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    encoder.Save(fs);
                var fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 64) throw new IOException("PNG 文件写入后为空。");
                _log?.Info($"Screenshot saved: {path} ({fi.Length} bytes, {image.PixelWidth}x{image.PixelHeight})");
                return path;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                _log?.Error("保存截图失败", ex);
                return null;
            }
        }
    }

    internal static class NativeGdi
    {
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);
    }
}
