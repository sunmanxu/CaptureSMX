using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Services;

namespace CaptureSMX.UI
{
    public partial class UpdateDialog : Window
    {
        static UpdateDialog _open;
        List<UpdateRelease> _releases = new();
        UpdateRelease _selected;
        UpdateCheckResult _result;
        string _latestVersion = "";
        string _preferredVersion = "";
        bool _loaded;
        readonly DispatcherTimer _copyTimer = new() { Interval = TimeSpan.FromSeconds(1.6) };
        readonly Dictionary<string, (Button Button, Border Bar, TextBlock Text)> _items = new();

        public event Action<UpdateRelease> DownloadRequested;

        public static bool IsOpen => _open != null;

        public UpdateDialog()
        {
            InitializeComponent();
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
            _copyTimer.Tick += (_, __) => { _copyTimer.Stop(); try { BtnCopyLink.Content = "复制链接"; } catch { } };
            Loaded += async (_, __) => await LoadReleasesAsync();
            Closed += (_, __) => { if (ReferenceEquals(_open, this)) _open = null; _copyTimer.Stop(); };
            TxtVersionMeta.Text = $"当前版本 v{UpdateService.CurrentVersion}";
        }

        public static void Open(Window owner, UpdateCheckResult result, Action<UpdateRelease> onDownload = null)
        {
            try
            {
                if (_open != null)
                {
                    _open.ApplyInitial(result);
                    if (onDownload != null) _open.DownloadRequested = onDownload;
                    if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
                    _open.Activate();
                    UpdateService.LogInfo("Update dialog reused");
                    return;
                }
                UpdateService.LogInfo($"Opening update dialog: owner={(owner != null ? owner.GetType().Name + ":" + owner.WindowState : "null")} result={result?.LatestVersion ?? UpdateService.LastResult?.LatestVersion}");
                var dlg = new UpdateDialog();
                if (owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized)
                {
                    dlg.Owner = owner;
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }
                else
                {
                    dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
                dlg.DownloadRequested = onDownload;
                dlg.ApplyInitial(result);
                _open = dlg;
                dlg.Show();
                dlg.Activate();
                UpdateService.LogInfo($"Update dialog shown: visible={dlg.IsVisible} state={dlg.WindowState}");
            }
            catch (Exception ex)
            {
                UpdateService.LogWarn("打开更新内容窗口失败: " + ex);
                try { MessageBox.Show("打开更新内容失败：" + ex.Message, "CaptureSMX"); } catch { }
            }
        }

        void ApplyInitial(UpdateCheckResult result)
        {
            _result = result ?? UpdateService.LastResult;
            if (_result == null) return;
            _latestVersion = _result.LatestVersion ?? "";
            if (_result.Releases != null && _result.Releases.Count > 0)
            {
                _releases = _result.Releases;
                RenderVersionList();
                SelectPreferred();
            }
        }

        async Task LoadReleasesAsync()
        {
            if (_loaded) return;
            _loaded = true;
            var r = UpdateService.LastResult;
            if (r != null)
            {
                _result = r;
                if (string.IsNullOrEmpty(_latestVersion)) _latestVersion = r.LatestVersion ?? "";
                if (_releases.Count == 0 && r.Releases != null && r.Releases.Count > 0)
                {
                    _releases = r.Releases;
                    RenderVersionList();
                    SelectPreferred();
                    return;
                }
            }
            if (_releases.Count == 0)
            {
                try
                {
                    var list = await UpdateService.GetReleasesAsync();
                    _releases = list ?? new List<UpdateRelease>();
                    _result = UpdateService.LastResult ?? _result;
                    if (string.IsNullOrEmpty(_latestVersion))
                    {
                        _latestVersion = _result?.LatestVersion ?? "";
                        if (string.IsNullOrEmpty(_latestVersion) && _releases.Count > 0) _latestVersion = _releases[0].Version;
                    }
                    RenderVersionList();
                    SelectPreferred();
                }
                catch (Exception ex)
                {
                    TxtNotes.Text = "加载版本更新内容失败：" + ex.Message;
                }
            }
            else
            {
                SelectPreferred();
            }
        }

        void SelectPreferred()
        {
            if (_releases.Count == 0)
            {
                TxtVersionTitle.Text = "版本更新内容";
                TxtVersionMeta.Text = $"当前版本 v{UpdateService.CurrentVersion}";
                string err = UpdateService.LastResult?.Error ?? "";
                TxtNotes.Text = string.IsNullOrWhiteSpace(err)
                    ? "暂无版本更新记录，可点击下方按钮打开在线更新内容。"
                    : "加载版本更新内容失败：" + err + "\n可点击下方按钮打开在线更新内容。";
                TxtFooterHint.Text = "";
                BtnOpenOnline.IsEnabled = true;
                UpdateSelectionButtons(false);
                return;
            }
            UpdateRelease target = null;
            if (!string.IsNullOrEmpty(_preferredVersion))
                target = _releases.FirstOrDefault(x => string.Equals(x.Version, _preferredVersion, StringComparison.OrdinalIgnoreCase));
            if (target == null && !string.IsNullOrEmpty(_latestVersion))
                target = _releases.FirstOrDefault(x => string.Equals(x.Version, _latestVersion, StringComparison.OrdinalIgnoreCase));
            if (target == null) target = _releases[0];
            SelectRelease(target);
        }

        void RenderVersionList()
        {
            VersionListPanel.Children.Clear();
            _items.Clear();
            if (_releases.Count == 0)
            {
                VersionListPanel.Children.Add(new TextBlock
                {
                    Text = "暂无版本记录",
                    FontSize = 11,
                    Foreground = (Brush)FindResource("DimB"),
                    Margin = new Thickness(10, 8, 4, 0)
                });
                return;
            }
            foreach (var rel in _releases)
            {
                var btn = new Button
                {
                    Style = (Style)FindResource("VerItemBtn"),
                    Tag = rel,
                    Background = Brushes.Transparent
                };
                System.Windows.Automation.AutomationProperties.SetAutomationId(btn, "VersionItem_" + rel.Version);
                System.Windows.Automation.AutomationProperties.SetName(btn, "v" + rel.Version);
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var bar = new Border
                {
                    Width = 3,
                    Height = 20,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(Color.FromRgb(0x57, 0xA9, 0xFF)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Hidden
                };
                Grid.SetColumn(bar, 0);
                grid.Children.Add(bar);
                var txt = new TextBlock
                {
                    Text = "v" + rel.Version,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(13, 0, 0, 0),
                    Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xB6, 0xC9))
                };
                Grid.SetColumn(txt, 1);
                grid.Children.Add(txt);
                btn.Content = grid;
                btn.Click += (s, e) => { if (s is Button b && b.Tag is UpdateRelease r) SelectRelease(r); };
                VersionListPanel.Children.Add(btn);
                _items[rel.Version] = (btn, bar, txt);
            }
        }

        void SelectRelease(UpdateRelease rel)
        {
            if (rel == null) return;
            _selected = rel;
            foreach (var kv in _items)
            {
                bool selected = string.Equals(kv.Key, rel.Version, StringComparison.OrdinalIgnoreCase);
                var (btn, bar, txt) = kv.Value;
                btn.Background = selected ? new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x40)) : Brushes.Transparent;
                bar.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
                txt.Foreground = selected ? new SolidColorBrush(Color.FromRgb(0xE9, 0xEE, 0xF6)) : new SolidColorBrush(Color.FromRgb(0xA9, 0xB6, 0xC9));
                txt.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }

            bool isLatest = string.Equals(rel.Version, _latestVersion, StringComparison.OrdinalIgnoreCase);
            TxtVersionTitle.Text = (isLatest ? "最新版本 v" : "版本 v") + rel.Version;
            string date = string.IsNullOrEmpty(rel.PublishedDate) ? "未知" : rel.PublishedDate;
            string channel = rel.Prerelease ? "beta" : "stable";
            TxtVersionMeta.Text = $"发布日期：{date} · {channel} 渠道 · 当前版本 v{UpdateService.CurrentVersion}";
            string notes = FormatNotes(rel.Body);
            TxtNotes.Text = string.IsNullOrEmpty(notes) ? "该版本没有填写更新说明。" : notes;
            TxtFooterHint.Text = isLatest ? "最新发布版本" : "历史发布版本";
            _copyTimer.Stop();
            BtnCopyLink.Content = "复制链接";
            var cur = UpdateService.LastResult ?? _result;
            bool hasUpdateAsset = isLatest && cur != null && cur.UpdateAvailable &&
                                  !string.IsNullOrEmpty(cur.DownloadUrl) &&
                                  !string.Equals(cur.DownloadUrl, cur.ReleaseUrl, StringComparison.OrdinalIgnoreCase);
            BtnDownload.Content = hasUpdateAsset ? "下载" : "打开发布页";
            UpdateSelectionButtons(true);
            NotesScroll.ScrollToHome();
        }

        void UpdateSelectionButtons(bool hasSelection)
        {
            if (BtnDownload != null) BtnDownload.IsEnabled = hasSelection;
            if (BtnCopyLink != null) BtnCopyLink.IsEnabled = hasSelection;
        }

        static string ExtractSection(string text, params string[] headings)
        {
            var lines = text.Split('\n');
            int start = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (!t.StartsWith("#")) continue;
                foreach (string heading in headings)
                    if (t.Contains(heading)) { start = i + 1; break; }
                if (start >= 0) break;
            }
            if (start < 0) return "";
            var sb = new StringBuilder();
            for (int i = start; i < lines.Length; i++)
            {
                string t = lines[i].TrimStart();
                if (t.StartsWith("#")) break;
                sb.Append(lines[i]).Append('\n');
            }
            return sb.ToString().Trim();
        }

        static string FormatNotes(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            string s = body.Replace("\r\n", "\n").Replace("\r", "\n").Trim();
            string changes = ExtractSection(s, "本版改动", "更新内容", "更新日志", "更新说明");
            string src = string.IsNullOrWhiteSpace(changes) ? s : changes;
            var lines = src.Split('\n');
            var sb = new StringBuilder();
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                string t = line.Trim();
                if (t.Length == 0)
                {
                    if (sb.Length > 0 && !sb.ToString().EndsWith("\n\n")) sb.Append('\n');
                    continue;
                }
                if (t.StartsWith("---")) continue;
                if (t.StartsWith("SHA256", StringComparison.OrdinalIgnoreCase)) continue;
                while (t.StartsWith("#")) t = t.Substring(1).TrimStart();
                t = t.Replace("**", "").Replace("__", "").Replace("`", "");
                if (t.StartsWith("- ") || t.StartsWith("* ")) t = "• " + t.Substring(2).Trim();
                sb.Append(t).Append('\n');
            }
            return sb.ToString().Trim();
        }

        void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void Download_Click(object sender, RoutedEventArgs e)
        {
            if (_selected == null) return;
            bool isLatest = string.Equals(_selected.Version, _latestVersion, StringComparison.OrdinalIgnoreCase);
            var cur = UpdateService.LastResult ?? _result;
            if (isLatest && cur != null && cur.UpdateAvailable && DownloadRequested != null &&
                !string.Equals(_selected.DownloadUrl, _selected.ReleaseUrl, StringComparison.OrdinalIgnoreCase))
            {
                try { DownloadRequested(_selected); } catch { }
                Close();
                return;
            }
            OpenUrl(string.IsNullOrEmpty(_selected.DownloadUrl) ? _selected.ReleaseUrl : _selected.DownloadUrl);
        }

        void CopyLink_Click(object sender, RoutedEventArgs e)
        {
            if (_selected == null) return;
            string url = string.IsNullOrEmpty(_selected.ReleaseUrl) ? _selected.DownloadUrl : _selected.ReleaseUrl;
            try
            {
                Clipboard.SetText(url);
                BtnCopyLink.Content = "已复制";
                _copyTimer.Stop();
                _copyTimer.Start();
            }
            catch { }
        }

        void OpenOnline_Click(object sender, RoutedEventArgs e)
        {
            string url = _selected != null && !string.IsNullOrEmpty(_selected.ReleaseUrl) ? _selected.ReleaseUrl : UpdateService.ReleasesPageUrl;
            OpenUrl(url);
        }

        static void OpenUrl(string url)
        {
            try { if (!string.IsNullOrWhiteSpace(url)) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        public void RenderToPng(string path)
        {
            UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(this);
            int w = Math.Max(1, (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX));
            int h = Math.Max(1, (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
            var rtb = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            rtb.Render(Root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = System.IO.File.Create(path);
            enc.Save(fs);
        }
    }
}
