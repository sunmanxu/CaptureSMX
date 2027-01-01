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

        public event Action Changed;
        public bool ExistedOnLoad { get; private set; }

        static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true
        };

        public RecentScreenshotStore(string configDir, Logger log)
        {
            _configDir = configDir;
            _storePath = Path.Combine(configDir, "recent-screenshots.json");
            _log = log;
            ExistedOnLoad = File.Exists(_storePath);
            Load();
        }

        /// <summary>First-run backfill: show the newest existing screenshots from the screenshot folder.</summary>
        public void SeedFromDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return;
            try
            {
                var files = new DirectoryInfo(directory)
                    .GetFiles("*.png", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(MaxItems)
                    .Select(f => f.FullName)
                    .ToList();
                if (files.Count == 0) return;
                lock (_lock)
                {
                    if (_paths.Count > 0) return;
                    foreach (var f in files)
                        if (!_paths.Contains(f)) _paths.Add(f);
                    SaveLocked();
                }
                _log?.Info($"Recent screenshot store seeded from folder: {files.Count} item(s)");
            }
            catch (Exception ex)
            {
                _log?.Warn("初始化最近截图列表失败: " + ex.Message);
            }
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
            if (_paths.Count > MaxItems) _paths.RemoveRange(MaxItems, _paths.Count - MaxItems);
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
                if (_paths.Count > MaxItems) _paths.RemoveRange(MaxItems, _paths.Count - MaxItems);
                SaveLocked();
                changed = true;
            }
            if (changed)
            {
                _log?.Info("Recent screenshot added: " + full);
                Changed?.Invoke();
            }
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
