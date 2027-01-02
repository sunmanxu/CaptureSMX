using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CaptureSMX.Services
{
    internal static class TrayMenuColors
    {
        public static readonly Color Bg = Color.FromArgb(28, 32, 38);
        public static readonly Color BgTop = Color.FromArgb(34, 38, 45);
        public static readonly Color BgBottom = Color.FromArgb(24, 28, 34);
        public static readonly Color Border = Color.FromArgb(96, 102, 110);
        public static readonly Color BorderSoft = Color.FromArgb(50, 55, 63);
        public static readonly Color Text = Color.FromArgb(240, 242, 246);
        public static readonly Color Muted = Color.FromArgb(143, 149, 157);
        public static readonly Color Divider = Color.FromArgb(62, 68, 78);
        public static readonly Color HoverTop = Color.FromArgb(56, 63, 74);
        public static readonly Color HoverBottom = Color.FromArgb(44, 50, 60);
        public static readonly Color Hover = Color.FromArgb(50, 56, 66);
        public static readonly Color HoverDangerTop = Color.FromArgb(108, 48, 54);
        public static readonly Color HoverDangerBottom = Color.FromArgb(84, 38, 43);
        public static readonly Color HoverDanger = Color.FromArgb(92, 42, 48);
        public static readonly Color Icon = Color.FromArgb(224, 228, 234);
        public static readonly Color IconDanger = Color.FromArgb(232, 120, 127);
        public static readonly Color TextDanger = Color.FromArgb(242, 142, 148);
        public static readonly Color Accent = Color.FromArgb(87, 169, 255);
    }

    internal sealed class TrayMenuItem : ToolStripMenuItem
    {
        public string Glyph { get; }

        public TrayMenuItem(string text, string glyph) : base(text)
        {
            Glyph = glyph;
        }
    }

    internal sealed class TrayMenu : ContextMenuStrip
    {
        public float DpiScale { get; private set; }

        public TrayMenu(float scale = 1f, int minWidthDip = 216)
        {
            DpiScale = scale > 0.1f ? scale : 1f;
            BackColor = TrayMenuColors.Bg;
            ForeColor = TrayMenuColors.Text;
            Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            ShowImageMargin = false;
            ShowCheckMargin = false;
            DropShadowEnabled = true;
            ApplyScale(DpiScale, minWidthDip);
        }

        public void ApplyScale(float scale, int minWidthDip)
        {
            float s = scale > 0.1f ? scale : 1f;
            DpiScale = s;
            Renderer = new TrayMenuRenderer(s);
            Padding = new Padding((int)Math.Round(6 * s));
            MinimumSize = new Size((int)Math.Round(minWidthDip * s), 0);
            if (IsHandleCreated)
            {
                PerformLayout();
                ApplyRoundedRegion();
                Invalidate();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyRoundedRegion();
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            ApplyRoundedRegion();
            ClampAboveTaskbar();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyRoundedRegion();
        }

        // 只改位置、不改激活/置顶：把菜单底边强行收敛到工作区底边（任务栏之上），
        // 并以鼠标（任务栏图标）位置为左锚点让菜单朝右展开，右侧不够时才整体左移，
        // 避免菜单压在任务栏、朝左铺开占屏，或与任务栏上方的悬浮面板（如 HubSMX）交叉。
        void ClampAboveTaskbar()
        {
            try
            {
                var cursor = Cursor.Position;
                var wa = Screen.FromPoint(cursor).WorkingArea;
                int x, y = Top;
                x = cursor.X;
                if (x + Width > wa.Right) x = wa.Right - Width;
                if (x < wa.Left) x = wa.Left;
                if (y + Height > wa.Bottom) y = wa.Bottom - Height;
                if (y < wa.Top) y = wa.Top;
                if (x != Left || y != Top) Location = new Point(x, y);
                ApplyRoundedRegion();
            }
            catch { }
        }

        void ApplyRoundedRegion()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            using var path = RoundedRect(new RectangleF(0, 0, Width, Height), 11 * DpiScale);
            var r = new Region(path);
            var old = Region;
            Region = r;
            old?.Dispose();
        }

        internal static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Font _iconFont;
        readonly float _s;

        public TrayMenuRenderer(float scale = 1f) : base(new TrayMenuColorTable())
        {
            _s = scale > 0.1f ? scale : 1f;
            RoundedEdges = false;
            _iconFont = new Font(ResolveIconFont(), 12f, FontStyle.Regular, GraphicsUnit.Point);
        }

        int Px(float dip) => (int)Math.Round(dip * _s);

        static string ResolveIconFont()
        {
            string fallback = "Segoe MDL2 Assets";
            try
            {
                var names = new List<string>();
                foreach (var family in FontFamily.Families) names.Add(family.Name);
                foreach (var candidate in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                    if (names.Exists(n => string.Equals(n, candidate, StringComparison.OrdinalIgnoreCase)))
                        return candidate;
            }
            catch { }
            return fallback;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(0, 0, e.AffectedBounds.Width, e.AffectedBounds.Height);
            using var bg = new LinearGradientBrush(rect, TrayMenuColors.BgTop, TrayMenuColors.BgBottom, LinearGradientMode.Vertical);
            g.FillRectangle(bg, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var outer = new RectangleF(0.5f, 0.5f, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            using var path = TrayMenu.RoundedRect(outer, 10.5f * _s);
            using var border = new LinearGradientBrush(outer, Color.FromArgb(106, 112, 122), TrayMenuColors.BorderSoft, LinearGradientMode.Vertical);
            using var pen = new Pen(border, Math.Max(1f, _s));
            g.DrawPath(pen, path);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || !e.Item.Selected) return;
            string tag = e.Item.Tag as string;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(Px(3), Px(2), e.Item.Width - Px(6), e.Item.Height - Px(4));
            using var path = TrayMenu.RoundedRect(r, 7 * _s);
            Color top = tag == "danger" ? TrayMenuColors.HoverDangerTop : TrayMenuColors.HoverTop;
            Color bottom = tag == "danger" ? TrayMenuColors.HoverDangerBottom : TrayMenuColors.HoverBottom;
            using var fill = new LinearGradientBrush(r, top, bottom, LinearGradientMode.Vertical);
            g.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(24, 255, 255, 255), Math.Max(1f, _s));
            g.DrawPath(pen, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            string tag = e.Item.Tag as string;
            bool danger = tag == "danger";
            Color textColor, iconColor;
            if (!e.Item.Enabled)
            {
                textColor = TrayMenuColors.Muted;
                iconColor = TrayMenuColors.Muted;
            }
            else if (e.Item.Selected)
            {
                textColor = Color.White;
                iconColor = Color.White;
            }
            else
            {
                textColor = danger ? TrayMenuColors.TextDanger : TrayMenuColors.Text;
                iconColor = danger ? TrayMenuColors.IconDanger : TrayMenuColors.Icon;
            }

            int textLeft = Px(13);
            if (e.Item is TrayMenuItem iconItem && !string.IsNullOrEmpty(iconItem.Glyph))
            {
                var iconRect = new Rectangle(Px(12), 0, Px(20), e.Item.Height);
                TextRenderer.DrawText(e.Graphics, iconItem.Glyph, _iconFont, iconRect, iconColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                textLeft = Px(39);
            }

            bool checkedItem = (e.Item as ToolStripMenuItem)?.Checked == true;
            int right = checkedItem ? Px(30) : Px(12);
            var bounds = new Rectangle(textLeft, 0, Math.Max(0, e.Item.Width - textLeft - right), e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.Item.Font, bounds, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

            if (checkedItem)
            {
                var checkRect = new Rectangle(e.Item.Width - Px(28), 0, Px(16), e.Item.Height);
                TextRenderer.DrawText(e.Graphics, "\uE73E", _iconFont, checkRect, TrayMenuColors.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(TrayMenuColors.Divider, Math.Max(1f, _s));
            e.Graphics.DrawLine(pen, Px(13), y, e.Item.Width - Px(13), y);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, "\uE76C", _iconFont, e.ArrowRectangle, TrayMenuColors.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class TrayMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => TrayMenuColors.Bg;
        public override Color MenuBorder => TrayMenuColors.Border;
        public override Color MenuItemBorder => TrayMenuColors.Hover;
        public override Color MenuItemSelected => TrayMenuColors.Hover;
        public override Color ImageMarginGradientBegin => TrayMenuColors.Bg;
        public override Color ImageMarginGradientMiddle => TrayMenuColors.Bg;
        public override Color ImageMarginGradientEnd => TrayMenuColors.Bg;
        public override Color SeparatorDark => TrayMenuColors.Divider;
        public override Color SeparatorLight => TrayMenuColors.Divider;
    }

    public sealed class TrayService : IDisposable
    {
        // 以下设计尺寸均为 DIP（100% 缩放下 1:1），实际像素按当前系统 DPI 缩放，
        // 每次打开菜单前都会重新读取 DPI，避免 4K 200% 与 2K 100% 之间切换后仍沿用旧比例。
        int ItemW;
        int ItemH;
        float _dpiScale;

        readonly NotifyIcon _icon;
        readonly TrayMenu _menu;
        readonly TrayMenu _monitorsMenu;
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

            _dpiScale = GetSystemDpiScale();
            ItemW = Px(288);
            ItemH = Px(34);

            _appIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "") ?? SystemIcons.Application;

            _menu = new TrayMenu(_dpiScale, 300);

            ToolStripMenuItem AddItem(string text, string glyph, string cmd, string tag = null)
            {
                var it = new TrayMenuItem(text, glyph)
                {
                    AutoSize = false,
                    Width = ItemW,
                    Height = ItemH,
                    Padding = new Padding(0),
                    Margin = new Padding(0),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Tag = tag,
                    ForeColor = TrayMenuColors.Text
                };
                if (cmd != null) it.Click += (s, e) => _command(cmd);
                _menu.Items.Add(it);
                return it;
            }

            ToolStripSeparator AddSeparator()
            {
                var sep = new ToolStripSeparator { AutoSize = false, Width = ItemW, Height = Px(10), Margin = new Padding(0) };
                _menu.Items.Add(sep);
                return sep;
            }

            AddItem("区域截图", "\uEB1D", "screenshot");
            AddItem("全屏截图（鼠标所在屏幕）", "\uEBD2", "screenshot-full");
            AddSeparator();
            AddItem("区域录屏", "\uEF04", "record");
            AddItem("全屏录屏（鼠标所在屏幕）", "\uEF07", "record-full");
            _monitorsItem = AddItem("指定显示器录屏", "\uEDD8", null);
            _monitorsMenu = new TrayMenu(_dpiScale, 190);
            _monitorsItem.DropDown = _monitorsMenu;
            _stopItem = AddItem("停止录屏", "\uEE83", "stop");
            AddSeparator();
            AddItem("最近截图", "\uEBDE", "show-recent");
            AddItem("关闭全部贴图", "\uE840", "close-pins");
            AddItem("打开截图文件夹", "\uE838", "open-screenshot-dir");
            AddItem("打开录屏文件夹", "\uE714", "open-video-dir");
            AddItem("检查更新...", "\uE72C", "update");
            AddItem("设置...", "\uE713", "settings");
            _autoStartItem = AddItem("开机自启", "\uE7E8", "toggle-autostart");
            AddSeparator();
            _usageItem = new ToolStripMenuItem("缓存占用：截图 — · 录屏 —")
            {
                AutoSize = false,
                Width = ItemW,
                Height = Px(24),
                Padding = new Padding(0),
                Margin = new Padding(0),
                Enabled = false,
                Font = new Font("Microsoft YaHei UI", 8f),
                ForeColor = TrayMenuColors.Muted
            };
            _menu.Items.Add(_usageItem);
            AddItem("清空截图与录屏（进回收站）", "\uEB2E", "clear-cache");
            AddSeparator();
            AddItem("退出 CaptureSMX", "\uE711", "exit", "danger");

            _menu.Opening += (s, e) =>
            {
                RefreshDpiScale();
                _stopItem.Enabled = _isRecording();
                _autoStartItem.Checked = _getAutoStart();
                RebuildMonitors();
                UpdateUsage();
            };

            _icon = new NotifyIcon
            {
                Icon = _appIcon,
                Text = "CaptureSMX 截图与录屏",
                Visible = true,
                ContextMenuStrip = _menu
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
                        // 最近截图边栏由右键唤起；菜单本身交给 NotifyIcon.ContextMenuStrip
                        // 自动弹出，这样点击外部会自动收起。
                        _command("show-recent");
                    }
                }
                catch (Exception ex)
                {
                    _log?.Error("处理托盘图标点击失败", ex);
                }
            };
        }

        int Px(int dip) => (int)Math.Round(dip * _dpiScale);

        void RefreshDpiScale()
        {
            try
            {
                float scale = GetSystemDpiScale();
                if (Math.Abs(scale - _dpiScale) < 0.001f) return;
                _dpiScale = scale;
                ItemW = Px(288);
                ItemH = Px(34);
                foreach (ToolStripItem item in _menu.Items)
                {
                    if (item == _usageItem)
                    {
                        item.Width = ItemW;
                        item.Height = Px(24);
                    }
                    else if (item is ToolStripSeparator)
                    {
                        item.Width = ItemW;
                        item.Height = Px(10);
                    }
                    else if (item is ToolStripMenuItem)
                    {
                        item.Width = ItemW;
                        item.Height = ItemH;
                    }
                    item.Padding = new Padding(0);
                    item.Margin = new Padding(0);
                }
                _menu.ApplyScale(_dpiScale, 300);
                _monitorsMenu.ApplyScale(_dpiScale, 190);
                _log?.Info($"Tray menu scale refreshed: {scale:0.##}x");
            }
            catch (Exception ex)
            {
                _log?.Warn("刷新托盘菜单 DPI 失败: " + ex.Message);
            }
        }

        static float GetSystemDpiScale()
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForSystem();
                if (dpi >= 96) return dpi / 96f;
            }
            catch { }
            return 1f;
        }

        void RebuildMonitors()
        {
            _monitorsMenu.Items.Clear();
            var monitors = _getMonitors?.Invoke();
            if (monitors == null || monitors.Count == 0)
            {
                _monitorsItem.Enabled = false;
                return;
            }
            _monitorsItem.Enabled = true;
            foreach (var m in monitors)
            {
                var it = new ToolStripMenuItem(m.DisplayLabel)
                {
                    AutoSize = false,
                    Width = Px(178),
                    Height = Px(32),
                    Padding = new Padding(0),
                    Margin = new Padding(0),
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = TrayMenuColors.Text
                };
                it.Click += (s, e) => _command("record-monitor:" + m.Index);
                _monitorsMenu.Items.Add(it);
            }
        }

        void UpdateUsage()
        {
            try
            {
                long ss = StorageService.DirectorySize(_getScreenshotDir?.Invoke() ?? "");
                long vd = StorageService.DirectorySize(_getVideoDir?.Invoke() ?? "");
                _usageItem.Text = $"缓存占用：截图 {StorageService.FormatBytes(ss)} · 录屏 {StorageService.FormatBytes(vd)}";
                _log?.Info("Tray menu usage refreshed: " + _usageItem.Text);
            }
            catch (Exception ex)
            {
                _log?.Warn("统计缓存占用失败: " + ex.Message);
                _usageItem.Text = "缓存占用：截图 — · 录屏 —";
            }
        }

        // 按要求：彻底去掉右下角托盘气泡弹窗（ShowBalloonTip），只记日志。
        // 所有原 ShowTip 调用点保持不变，不再向用户弹任何系统通知气泡。
        public void ShowTip(string text, ToolTipIcon icon = ToolTipIcon.Info, string title = "CaptureSMX")
        {
            try
            {
                string body = text ?? "";
                if (body.Length > 250) body = body.Substring(0, 247) + "...";
                _log?.Info($"TrayTip suppressed [{icon}]: {body.Replace("\r", " ").Replace("\n", " ")}");
            }
            catch { }
        }

        public void Dispose()
        {
            try { _icon.Visible = false; _icon.Dispose(); } catch { }
            try { _menu.Dispose(); } catch { }
            try { _appIcon?.Dispose(); } catch { }
        }
    }
}
