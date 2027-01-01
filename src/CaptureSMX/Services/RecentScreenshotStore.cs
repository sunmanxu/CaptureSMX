using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CaptureSMX.Services
{
    /// <summary>
    /// Persistent ordered list of recently captured screenshot files (newest first).
    /// Only paths are stored; missing files are dropped when loading/refreshing.
    /// </summary>
    public sealed class RecentScreenshotStore
    {
        public const int MaxItems = 12;
        readonly object _lock = new();
        readonly string _configDir;
        readonly string _storePath;
        readonly Logger _log;
        readonly List<string> _paths = new();
        int _maxItems;

        /// <summary>运行时调整保留条数（设置里的「最近列表保留条数」）。</summary>
        public void SetMaxItems(int maxItems)
        {
            if (maxItems < 1) maxItems = MaxItems;
            bool changed = false;
            lock (_lock)
            {
                if (_maxItems == maxItems) return;
                _maxItems = maxItems;
                int before = _paths.Count;
                PruneMissingLocked();
                changed = before != _paths.Count;
                SaveLocked();
                _log?.Info($"Recent store max items set to {_maxItems} (dropped {before - _paths.Count})");
            }
            if (changed) Changed?.Invoke();
        }

        public event Action Changed;
        public bool ExistedOnLoad { get; private set; }

        static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true
        };

        public RecentScreenshotStore(string configDir, Logger log)
            : this(configDir, log, "recent-screenshots.json", MaxItems)
        {
        }

        public RecentScreenshotStore(string configDir, Logger log, string fileName, int maxItems)
        {
            _configDir = configDir;
            _storePath = Path.Combine(configDir, string.IsNullOrWhiteSpace(fileName) ? "recent-screenshots.json" : fileName);
            _log = log;
            _maxItems = maxItems > 0 ? maxItems : MaxItems;
            ExistedOnLoad = File.Exists(_storePath);
            Load();
        }

        /// <summary>首次启动（尚无 recent 列表）时，从截图/录屏目录回填最近的记录。</summary>
        public void SeedFromDirectory(string directory)
        {
            SeedFromDirectories(new[] { directory });
        }

        public void SeedFromDirectories(IEnumerable<string> directories)
        {
            if (directories == null) return;
            try
            {
                var files = new List<string>();
                foreach (var dir in directories)
                {
                    if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                    foreach (var f in new DirectoryInfo(dir).GetFiles("*.*", SearchOption.TopDirectoryOnly))
                    {
                        if (!IsSupportedFile(f.FullName)) continue;
                        files.Add(f.FullName);
                    }
                }
                if (files.Count == 0) return;
                var newest = files
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(_maxItems)
                    .Select(f => f.FullName)
                    .ToList();
                lock (_lock)
                {
                    if (_paths.Count > 0) return;
                    foreach (var f in newest)
                        if (!_paths.Contains(f)) _paths.Add(f);
                    SaveLocked();
                }
                _log?.Info($"Recent store seeded from folder: {newest.Count} item(s)");
            }
            catch (Exception ex)
            {
                _log?.Warn("初始化最近截图列表失败: " + ex.Message);
            }
        }

        public static bool IsVideo(string path) =>
            !string.IsNullOrEmpty(path) && (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase));

        public static bool IsSupportedFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            return path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                || IsVideo(path);
        }

        public string StorePath => _storePath;

        public List<string> Snapshot()
        {
            lock (_lock)
            {
                PruneMissingLocked();
                return new List<string>(_paths);
            }
        }

        void Load()
        {
            try
            {
                Directory.CreateDirectory(_configDir);
                if (!File.Exists(_storePath)) return;
                var items = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_storePath, Encoding.UTF8), JsonOptions);
                if (items == null) return;
                lock (_lock)
                {
                    foreach (var p in items)
                    {
                        if (string.IsNullOrWhiteSpace(p)) continue;
                        string full;
                        try { full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(p)); }
                        catch { continue; }
                        if (_paths.FindIndex(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) < 0) _paths.Add(full);
                    }
                    PruneMissingLocked();
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("加载最近截图列表失败: " + ex.Message);
            }
        }

        void PruneMissingLocked()
        {
            for (int i = _paths.Count - 1; i >= 0; i--)
            {
                if (!File.Exists(_paths[i])) _paths.RemoveAt(i);
            }
            if (_paths.Count > _maxItems) _paths.RemoveRange(_maxItems, _paths.Count - _maxItems);
        }

        void SaveLocked()
        {
            try
            {
                Directory.CreateDirectory(_configDir);
                string tmp = _storePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(_paths, JsonOptions), new UTF8Encoding(false));
                File.Move(tmp, _storePath, true);
            }
            catch (Exception ex)
            {
                _log?.Warn("保存最近截图列表失败: " + ex.Message);
            }
        }

        static string Normalize(string path)
        {
            try { return Path.GetFullPath(path); }
            catch { return path ?? ""; }
        }

        public void Add(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            string full = Normalize(path);
            bool changed = false;
            lock (_lock)
            {
                PruneMissingLocked();
                int idx = _paths.FindIndex(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) _paths.RemoveAt(idx);
                _paths.Insert(0, full);
                if (_paths.Count > _maxItems) _paths.RemoveRange(_maxItems, _paths.Count - _maxItems);
                SaveLocked();
                changed = true;
            }
            if (changed)
            {
                _log?.Info("Recent screenshot added: " + full);
                Changed?.Invoke();
            }
        }

        /// <summary>按文件名里的时间戳（Screenshot_/Recording_/Staged_yyyyMMdd_HHmmss_fff）取条目时间，取不到用文件修改时间。</summary>
        public static DateTime GetItemTime(string path)
        {
            try
            {
                string name = Path.GetFileName(path ?? "");
                var m = System.Text.RegularExpressions.Regex.Match(name, @"(?:Screenshot|Recording|Staged)_(\d{8}_\d{6}_\d{3})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
                    return dt;
            }
            catch { }
            try { return File.GetLastWriteTime(path); } catch { return DateTime.MinValue; }
        }

        /// <summary>按条目时间倒序插入（最新的在最前），用于「移出暂存」回到最近行的原顺序位置。</summary>
        public void InsertByTime(string path, DateTime time)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
            string full = Normalize(path);
            lock (_lock)
            {
                PruneMissingLocked();
                _paths.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
                int idx = _paths.Count;
                for (int i = 0; i < _paths.Count; i++)
                {
                    if (GetItemTime(_paths[i]) < time) { idx = i; break; }
                }
                _paths.Insert(idx, full);
                if (_paths.Count > _maxItems) _paths.RemoveRange(_maxItems, _paths.Count - _maxItems);
                SaveLocked();
            }
            _log?.Info("Recent screenshot inserted by time: " + full);
            Changed?.Invoke();
        }

        /// <summary>Fire Changed (so the dock reloads thumbnails) without adding or reordering; used after in-place re-edit.</summary>
        public void Touch(string path)
        {
            string full = Normalize(path);
            bool exists;
            lock (_lock)
            {
                PruneMissingLocked();
                exists = _paths.Exists(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
            }
            if (exists) Changed?.Invoke();
        }

        /// <summary>Remove a path from the list without touching the file (used after a successful Shift-move).</summary>
        public bool RemoveEntry(string path)
        {
            string full = Normalize(path);
            bool removed;
            lock (_lock)
            {
                removed = _paths.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase)) > 0;
                PruneMissingLocked();
                if (removed) SaveLocked();
            }
            if (removed)
            {
                _log?.Info("Recent screenshot removed from list: " + full);
                Changed?.Invoke();
            }
            return removed;
        }

        /// <summary>Remove from list and send the file to the Recycle Bin (falls back to permanent delete).</summary>
        public bool DeleteFile(string path)
        {
            string full = Normalize(path);
            bool deleted = false;
            try
            {
                if (File.Exists(full))
                {
                    try
                    {
                        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                            full,
                            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                        deleted = true;
                    }
                    catch
                    {
                        File.Delete(full);
                        deleted = true;
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("删除最近截图文件失败: " + ex.Message);
            }
            RemoveEntry(full);
            return deleted;
        }

        /// <summary>Re-evaluate existence after external changes.</summary>
        public void RefreshExistence()
        {
            bool changed = false;
            lock (_lock)
            {
                int before = _paths.Count;
                PruneMissingLocked();
                changed = before != _paths.Count;
                if (changed) SaveLocked();
            }
            if (changed) Changed?.Invoke();
        }
    }
}
