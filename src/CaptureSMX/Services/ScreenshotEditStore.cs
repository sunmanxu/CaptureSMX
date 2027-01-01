using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace CaptureSMX.Services
{
    /// <summary>
    /// Sidecar storage for editable screenshot annotations: keeps the unannotated base PNG and
    /// the serialized annotation list next to each other under the app config directory.
    /// </summary>
    public sealed class ScreenshotEditStore
    {
        readonly string _root;
        readonly Logger _log;

        static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true
        };

        public ScreenshotEditStore(string configDir, Logger log)
        {
            _root = Path.Combine(configDir, "screenshot-edits");
            _log = log;
        }

        string DirFor(string screenshotPath)
        {
            string full;
            try { full = Path.GetFullPath(screenshotPath); } catch { full = screenshotPath ?? ""; }
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(full.ToLowerInvariant()));
            string key = Convert.ToHexString(hash, 0, 12).ToLowerInvariant();
            return Path.Combine(_root, key);
        }

        public bool TryLoad(string screenshotPath, out BitmapSource baseImage, out List<AnnotationSnapshot> annotations)
        {
            baseImage = null;
            annotations = new List<AnnotationSnapshot>();
            if (string.IsNullOrWhiteSpace(screenshotPath)) return false;
            try
            {
                string dir = DirFor(screenshotPath);
                string basePath = Path.Combine(dir, "base.png");
                string annoPath = Path.Combine(dir, "annotations.json");
                if (!File.Exists(basePath) || !File.Exists(annoPath)) return false;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(basePath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                baseImage = bmp;

                var list = JsonSerializer.Deserialize<List<AnnotationSnapshot>>(File.ReadAllText(annoPath, Encoding.UTF8), JsonOptions);
                annotations = list ?? new List<AnnotationSnapshot>();
                _log?.Info($"Screenshot edit sidecar loaded: {screenshotPath} annotations={annotations.Count}");
                return true;
            }
            catch (Exception ex)
            {
                _log?.Warn("读取截图编辑侧车失败: " + ex.Message);
                baseImage = null;
                annotations = new List<AnnotationSnapshot>();
                return false;
            }
        }

        /// <summary>Move the editable sidecar (base + annotations) when the screenshot file itself is moved (e.g. staged).</summary>
        public void Move(string fromScreenshotPath, string toScreenshotPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(fromScreenshotPath) || string.IsNullOrWhiteSpace(toScreenshotPath)) return;
                string from = DirFor(fromScreenshotPath);
                if (!Directory.Exists(from)) return;
                string to = DirFor(toScreenshotPath);
                if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
                if (Directory.Exists(to)) { try { Directory.Delete(to, true); } catch { } }
                Directory.CreateDirectory(_root);
                Directory.Move(from, to);
                _log?.Info($"Screenshot edit sidecar moved: {fromScreenshotPath} -> {toScreenshotPath}");
            }
            catch (Exception ex)
            {
                _log?.Warn("迁移截图编辑侧车失败: " + ex.Message);
            }
        }

        public void Save(string screenshotPath, BitmapSource baseImage, List<AnnotationSnapshot> annotations)
        {
            if (string.IsNullOrWhiteSpace(screenshotPath) || baseImage == null) return;
            try
            {
                string dir = DirFor(screenshotPath);
                Directory.CreateDirectory(dir);
                string basePath = Path.Combine(dir, "base.png");
                string tmpBase = basePath + ".tmp";
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(baseImage));
                using (var fs = new FileStream(tmpBase, FileMode.Create, FileAccess.Write, FileShare.None))
                    encoder.Save(fs);
                File.Move(tmpBase, basePath, true);

                string annoPath = Path.Combine(dir, "annotations.json");
                string tmpAnno = annoPath + ".tmp";
                File.WriteAllText(tmpAnno, JsonSerializer.Serialize(annotations ?? new List<AnnotationSnapshot>(), JsonOptions), new UTF8Encoding(false));
                File.Move(tmpAnno, annoPath, true);
                _log?.Info($"Screenshot edit sidecar saved: {screenshotPath} annotations={annotations?.Count ?? 0}");
            }
            catch (Exception ex)
            {
                _log?.Warn("保存截图编辑侧车失败: " + ex.Message);
            }
        }
    }
}
