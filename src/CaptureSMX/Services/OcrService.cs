using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using BitmapFrame = System.Windows.Media.Imaging.BitmapFrame;
using BitmapDecoder = System.Windows.Media.Imaging.BitmapDecoder;

namespace CaptureSMX.Services
{
    /// <summary>Offline OCR using the built-in Windows.Media.Ocr engine (no network / no extra install).</summary>
    public static class OcrService
    {
        public static async Task<string> RecognizeAsync(BitmapSource image)
        {
            if (image == null) return "";
            // OCR engine 对超大图片有尺寸限制：按引擎的 MaxImageDimension 等比缩小
            uint maxDim = 0;
            try { maxDim = OcrEngine.MaxImageDimension; } catch { }
            BitmapSource src = image;
            int w = image.PixelWidth, h = image.PixelHeight;
            int longest = Math.Max(w, h);
            if (maxDim > 0 && longest > maxDim)
            {
                double s = (double)maxDim / longest;
                var tb = new TransformedBitmap(image, new ScaleTransform(s, s));
                tb.Freeze();
                src = tb;
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(src));
            byte[] png;
            using (var ms = new MemoryStream())
            {
                encoder.Save(ms);
                png = ms.ToArray();
            }

            using var ras = new InMemoryRandomAccessStream();
            var writer = new DataWriter(ras.GetOutputStreamAt(0));
            writer.WriteBytes(png);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
            ras.Seek(0);

            var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(ras);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            OcrEngine engine = null;
            try { engine = OcrEngine.TryCreateFromUserProfileLanguages(); } catch { }
            if (engine == null)
            {
                foreach (var langTag in new[] { "zh-Hans-CN", "zh-Hans", "zh-CN" })
                {
                    try
                    {
                        var lang = new Language(langTag);
                        if (OcrEngine.IsLanguageSupported(lang)) { engine = OcrEngine.TryCreateFromLanguage(lang); break; }
                    }
                    catch { }
                }
            }
            if (engine == null)
            {
                var first = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
                if (first != null) engine = OcrEngine.TryCreateFromLanguage(first);
            }
            if (engine == null) throw new InvalidOperationException("系统未安装任何 OCR 语言包（请在 Windows 设置 → 语言 中安装中文或英文语言的「光学字符识别」功能）。");

            var result = await engine.RecognizeAsync(bitmap);
            if (result == null) return "";
            return BuildText(result);
        }

        static string BuildText(OcrResult result)
        {
            var lines = new List<string>();
            foreach (var line in result.Lines)
            {
                string raw = string.Join(" ", line.Words.Select(w => w.Text));
                // 中文词之间不保留空格，英文 / 数字之间保留分词空格
                string t = Regex.Replace(raw, @"(?<=[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef])\s+(?=[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef])", "");
                lines.Add(t);
            }
            return string.Join(Environment.NewLine, lines.Where(l => !string.IsNullOrWhiteSpace(l)));
        }
    }
}
