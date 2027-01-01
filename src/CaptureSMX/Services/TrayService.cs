using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CaptureSMX.Services
{
    public sealed class TrayService : IDisposable
    {
        readonly NotifyIcon _icon;
        readonly ContextMenuStrip _menu;
        readonly ToolStripMenuItem _stopItem;
        readonly ToolStripMenuItem _autoStartItem;
        readonly ToolStripMenuItem _monitorsItem;
        readonly ToolStripMenuItem _usageItem;
        readonly Action<string> _command;
        readonly Func<bool> _isRecording;
        readonly Func<bool> _getAutoStart;
        readonly Func<IReadOnlyList<MonitorInfo>> _getMonitors;
        readonly Func<string> _getScreenshotDir;
        readonly Func<string> _getVideoDir;
        readonly Icon _appIcon;
        readonly Logger _log;

        public TrayService(Action<string> command, Func<bool> isRecording, Func<bool> getAutoStart, Func<IReadOnlyList<MonitorInfo>> getMonitors, Func<string> getScreenshotDir, Func<string> getVideoDir, Logger log)
        {
            _command = command;
            _isRecording = isRecording;
            _getAutoStart = getAutoStart;
            _getMonitors = getMonitors;
            _getScreenshotDir = getScreenshotDir;
            _getVideoDir = getVideoDir;
            _log = log;

            _appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "") ?? SystemIcons.Application;
            _menu = new ContextMenuStrip
            {
                Renderer = new DarkMenuRenderer(),
                BackColor = Color.FromArgb(16, 23, 34),
                ForeColor = Color.FromArgb(233, 238, 246),
                Font = new Font("Microsoft YaHei UI", 9F),
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Padding = new Padding(3, 4, 3, 4)
            };
            _menu.DropShadowEnabled = true;

            _menu.Items.Add(MakeItem("区域截图", "screenshot", "快捷键"));
            _menu.Items.Add(MakeItem("全屏截图（鼠标所在屏幕）", "screenshot-full"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(MakeItem("区域录屏", "record", "快捷键"));
            _menu.Items.Add(MakeItem("全屏录屏（鼠标所在屏幕）", "record-full"));
            _monitorsItem = MakeItem("指定显示器录屏", null);
            _monitorsItem.DropDown.Renderer = _menu.Renderer;
            _monitorsItem.DropDown.BackColor = Color.FromArgb(16, 23, 34);
            _menu.Items.Add(_monitorsItem);
            _stopItem = MakeItem("停止录屏", "stop", "快捷键");
            _menu.Items.Add(_stopItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(MakeItem("最近截图", "show-recent"));
            _menu.Items.Add(MakeItem("检查更新...", "update"));
            _menu.Items.Add(MakeItem("设置...", "settings"));
            _autoStartItem = MakeItem("开机自启", "toggle-autostart");
            _menu.Items.Add(_autoStartItem);
            _menu.Items.Add(new ToolStripSeparator());
            _usageItem = MakeItem("缓存占用：截图 — · 录屏 —", null);
            _usageItem.Enabled = false;
            _usageItem.Font = new Font("Microsoft YaHei UI", 8F);
            _menu.Items.Add(_usageItem);
            _menu.Items.Add(MakeItem("清空截图与录屏", "clear-cache"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(MakeItem("退出 CaptureSMX", "exit"));

            _menu.Opening += (s, e) =>
            {
                _stopItem.Enabled = _isRecording();
                _autoStartItem.Checked = _getAutoStart();
                RebuildMonitors();
                UpdateUsage();
            };

            _icon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "CaptureSMX 截图与录屏",
                Visible = true
            };
            _icon.MouseClick += (s, e) =>
            {
                try
                {
                    _log?.Info($"Tray icon clicked: {e.Button}");
                    if (e.Button == MouseButtons.Left)
                    {
                        _command("screenshot");
                    }
                    else if (e.Button == MouseButtons.Right)
                    {
                        _command("show-recent");
                        ShowTrayMenu();
                    }
                }
                catch (Exception ex)
                {
                    _log?.Error("处理托盘图标点击失败", ex);
                }
            };
        }

        void ShowTrayMenu()
        {
            try
            {
                var cursor = Cursor.Position;
                _menu.Show(cursor);
                // WinForms may open the strip at the cursor inside the taskbar; clamp it fully
                // inside the screen working area so it always sits above the taskbar.
                var wa = Screen.FromPoint(cursor).WorkingArea;
                int x = Math.Min(_menu.Left, wa.Right - _menu.Width);
                int y = Math.Min(_menu.Top, wa.Bottom - _menu.Height);
                x = Math.Max(wa.Left, x);
                y = Math.Max(wa.Top, y);
                _menu.Location = new Point(x, y);
            }
            catch (Exception ex) { _log?.Error("显示托盘菜单失败", ex); }
        }

        ToolStripMenuItem MakeItem(string text, string command, string shortcut = null)
        {
            var item = new ToolStripMenuItem(text)
            {
                ForeColor = Color.FromArgb(233, 238, 246),
                Padding = new Padding(0, 4, 0, 4)
            };
            if (shortcut != null) item.ShortcutKeyDisplayString = shortcut;
            if (command != null)
            {
                item.Click += (s, e) => _command(command);
            }
            return item;
        }

        void RebuildMonitors()
        {
            _monitorsItem.DropDownItems.Clear();
            var monitors = _getMonitors?.Invoke();
            if (monitors == null || monitors.Count == 0)
            {
                _monitorsItem.Enabled = false;
                return;
            }
            _monitorsItem.Enabled = true;
            foreach (var m in monitors)
            {
                var item = MakeItem(m.DisplayLabel, "record-monitor:" + m.Index);
                _monitorsItem.DropDownItems.Add(item);
            }
        }

        void UpdateUsage()
        {
            try
            {
                long ss = StorageService.DirectorySize(_getScreenshotDir?.Invoke() ?? "");
                long vd = StorageService.DirectorySize(_getVideoDir?.Invoke() ?? "");
                _usageItem.Text = $"缓存占用：截图 {StorageService.FormatBytes(ss)} · 录屏 {StorageService.FormatBytes(vd)}";
            }
            catch (Exception ex)
            {
                _log?.Warn("统计缓存占用失败: " + ex.Message);
                _usageItem.Text = "缓存占用：截图 — · 录屏 —";
            }
        }

        public void ShowTip(string text, ToolTipIcon icon = ToolTipIcon.Info, string title = "CaptureSMX")
        {
            try
            {
                if (!_icon.Visible) return;
                string body = text ?? "";
                if (body.Length > 250) body = body.Substring(0, 247) + "...";
                _icon.ShowBalloonTip(3500, title, body, icon);
                _log?.Info($"TrayTip shown [{icon}]: {body.Replace("\r", " ").Replace("\n", " ")}");
            }
            catch (Exception ex) { _log?.Error("显示托盘提示失败", ex); }
        }

        public void Dispose()
        {
            try { _icon.Visible = false; _icon.Dispose(); } catch { }
            try { _menu.Dispose(); } catch { }
            try { _appIcon?.Dispose(); } catch { }
        }
    }

    sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var b = new SolidBrush(Color.FromArgb(16, 23, 34));
            e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var p = new Pen(Color.FromArgb(43, 62, 88));
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled)
            {
                using var b = new SolidBrush(Color.FromArgb(16, 23, 34));
                e.Graphics.FillRectangle(b, new Rectangle(0, 0, e.Item.Width, e.Item.Height));
                return;
            }
            Color c = e.Item.Selected ? Color.FromArgb(45, 127, 224) : Color.FromArgb(16, 23, 34);
            using var brush = new SolidBrush(c);
            e.Graphics.FillRectangle(brush, new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2));
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Color.FromArgb(93, 107, 126) : Color.FromArgb(233, 238, 246);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var p = new Pen(Color.FromArgb(34, 48, 68));
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using var b = new SolidBrush(Color.FromArgb(87, 169, 255));
            var r = e.ImageRectangle;
            e.Graphics.FillRectangle(b, r.X + 4, r.Y + r.Height / 2 - 2, 8, 8);
        }
    }

    sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.FromArgb(16, 23, 34);
        public override Color MenuBorder => Color.FromArgb(43, 62, 88);
        public override Color MenuItemBorder => Color.FromArgb(45, 127, 224);
        public override Color MenuItemSelected => Color.FromArgb(45, 127, 224);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(45, 127, 224);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(45, 127, 224);
        public override Color ImageMarginGradientBegin => Color.FromArgb(16, 23, 34);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(16, 23, 34);
        public override Color ImageMarginGradientEnd => Color.FromArgb(16, 23, 34);
        public override Color SeparatorDark => Color.FromArgb(34, 48, 68);
        public override Color SeparatorLight => Color.FromArgb(34, 48, 68);
    }
}
