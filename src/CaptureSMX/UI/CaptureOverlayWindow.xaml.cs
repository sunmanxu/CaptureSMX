using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CaptureSMX.Services;
using CaptureSMX.UI;
using Rectangle = System.Drawing.Rectangle;

namespace CaptureSMX.UI
{
    public enum CaptureOverlayMode { Screenshot, RecordRegion }
    public enum CaptureAction { None, Screenshot, Record, Pin }

    enum ToolKind { Select, Rect, Ellipse, Line, Arrow, Pen, Highlight, Text, Number, Mosaic }
    enum DragKind { None, Create, Move, Resize, Draw, EditAnnotation }

    sealed class Annotation
    {
        public AnnotationKind Kind { get; set; }
        public Point Start { get; set; }
        public Point End { get; set; }
        public List<Point> Points { get; set; } = new();
        public string Text { get; set; } = "";
        public string Label { get; set; } = "";
        public string ColorHex { get; set; } = "#FF5A5A";
        public double Thickness { get; set; } = 3;
        public double FontSize { get; set; } = 24;
    }

    public partial class CaptureOverlayWindow : Window
    {
        CapturedBitmap _frame;
        CaptureOverlayMode _mode;
        readonly Logger _log;
        readonly bool _editMode;
        readonly string _editPath;
        readonly int _vx, _vy, _vw, _vh;
        readonly double _dpiScale = 1.0;
        double _editScale = 1.0;
        bool _ready;
        bool _hasSelection;
        Rect _selection;
        Rect _monitorClamp;
        MonitorInfo _recordMonitor;
        ToolKind _tool = ToolKind.Select;
        DragKind _drag = DragKind.None;
        Point _dragStartPhys;
        Rect _dragStartSelection;
        int _resizeHandle = -1;
        readonly List<Annotation> _annotations = new();
        readonly List<List<Annotation>> _undoStack = new();
        readonly List<List<Annotation>> _redoStack = new();
        List<Annotation> _dragCheckpoint;
        Annotation _current;
        string _brushHex = "#FF5A5A";
        int _sizeIndex = 1;
        bool _textEditing;
        bool _suppressTextLostFocus;
        Point _pendingTextAnchor;
        bool _numberLabelEnabled;
        bool _numberLeaderPlacing;
        bool _numberLabelEditing;
        bool _numberLabelEditingExisting;
        string _numberLabelOriginalLabel = "";
        Point _numberLabelOriginalEnd;
        bool _numberLabelDragging;
        bool _suppressNumberLabelLostFocus;
        Point _numberDragStartCursor;
        double _numberDragStartLeft, _numberDragStartTop;
        Annotation _pendingNumber;
        Annotation _editingTextAnnotation;
        Annotation _selectedAnnotation;
        Annotation _annoDragOrig;
        int _annoHandle = -1;
        bool _recordingCountdown;
        int _countdownRemaining;
        int _recordCountdownSeconds = 1;
        DispatcherTimer _countdownTimer;
        int[] _mosaicGrid;
        int _mosaicW, _mosaicH, _mosaicBlock;
        Rect _hoverRect = Rect.Empty;
        string _hoverLabel = "";
        DateTime _lastSmartHoverUtc = DateTime.MinValue;
        Point _lastSmartHoverPoint = new Point(-9999, -9999);
        CancellationTokenSource _hoverCts;
        int _hoverGen;
        bool _hoverBroken;
        bool _pendingHoverSelect;
        Rect _pendingHoverRect = Rect.Empty;
        IntPtr _hwnd, _imeDefault;
        readonly Dictionary<string, SolidColorBrush> _brushCache = new();
        readonly Dictionary<int, SolidColorBrush> _rgbBrushCache = new();
        readonly Typeface _typeface = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        readonly SolidColorBrush _accentBrush = Frozen(Color.FromRgb(0x57, 0xA9, 0xFF));
        readonly SolidColorBrush _whiteBrush = Frozen(Colors.White);
        readonly SolidColorBrush _labelBgBrush = Frozen(Color.FromArgb(225, 11, 18, 32));
        readonly SolidColorBrush _textBgBrush = Frozen(Color.FromArgb(170, 9, 16, 28));
        readonly SolidColorBrush _countdownBgBrush = Frozen(Color.FromArgb(238, 14, 21, 32));
        readonly SolidColorBrush _recordDotBrush = Frozen(Color.FromRgb(0xFF, 0x52, 0x52));

        public CaptureAction Action { get; private set; } = CaptureAction.None;
        public bool Confirmed => Action != CaptureAction.None;
        public double PixelScale => LiveDpiScale;
        public BitmapSource ResultImage { get; private set; }
        public BitmapSource ResultBaseImage { get; private set; }
        public List<AnnotationSnapshot> ResultAnnotations { get; private set; } = new();
        public Rectangle SelectedRegion { get; private set; }
        public Rectangle? LongCaptureRegion { get; private set; }
        public MonitorInfo SelectedMonitor { get; private set; }
        public bool IsEditMode => _editMode;
        public string EditPath => _editPath;
        public BitmapSource EditSource { get; }

        double SizeFactor => _sizeIndex <= 0 ? 0.75 : (_sizeIndex >= 2 ? 1.5 : 1.0);
        double CurrentFontDip => 22.0 * SizeFactor;
        double CurrentLabelEditorFontDip => Math.Max(12.0, CurrentFontDip * 0.82);
        double CurrentStrokePhys => 3.0 * SizeFactor * LiveDpiScale;

        public CaptureOverlayWindow(CapturedBitmap frame, CaptureOverlayMode mode, Logger log, bool numberLabelEnabled = true, int recordCountdownSeconds = 1)
        {
            InitializeComponent();
            _frame = frame ?? throw new ArgumentNullException(nameof(frame));
            _mode = mode;
            _log = log;
            _numberLabelEnabled = numberLabelEnabled;
            _recordCountdownSeconds = Math.Max(0, recordCountdownSeconds);
            _vx = frame.Bounds.X; _vy = frame.Bounds.Y; _vw = frame.Bounds.Width; _vh = frame.Bounds.Height;
            Surface.DrawAction = RenderScene;
            HintText.Text = mode == CaptureOverlayMode.RecordRegion
                ? "移动鼠标自动识别窗口/按钮 · 单击选中 · 拖动自由框选 · Enter 开始录屏 · Esc 取消"
                : "移动鼠标自动识别窗口/按钮 · 单击选中 · 拖动自由框选 · Enter 截图 · Esc 取消";
            TextEditor.LostKeyboardFocus += TextEditor_LostKeyboardFocus;
            NumberLabelEditor.LostKeyboardFocus += NumberLabelEditor_LostKeyboardFocus;
            NumberLabelBox.SizeChanged += (s, e) => { if (_numberLabelEditing && _pendingNumber != null && !_numberLabelDragging) PositionNumberLabelEditor(_pendingNumber); };
            Root.SizeChanged += (s, e) => { UpdateFloatingUi(); Surface.Redraw(); };
            // Tool shortcuts must not be swallowed by a Chinese IME; IME is enabled only while typing text.
            InputMethod.SetIsInputMethodEnabled(Root, false);
            InputMethod.SetIsInputMethodEnabled(Surface, false);
            InputMethod.SetIsInputMethodEnabled(TextEditor, true);
            InputMethod.SetIsInputMethodEnabled(NumberLabelEditor, true);
            UpdateUndoButtons();
            _ready = true;
        }

        /// <summary>
        /// Annotation editing overlay for an existing image (recent screenshot or pinned image).
        /// The source image floats over the desktop (transparent window background) with the
        /// toolbar attached; the whole image is a fixed selection so every annotation tool works
        /// and Enter/Save returns the composed result cropped back to the image bounds.
        /// </summary>
        public CaptureOverlayWindow(BitmapSource source, string editPath, Logger log, bool numberLabelEnabled = true, IEnumerable<AnnotationSnapshot> initialAnnotations = null)
        {
            InitializeComponent();
            // 悬浮编辑窗：透明背景，只显示图片、工具栏与提示，不带不透明的底
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Root.Background = Brushes.Transparent;
            EditSource = source ?? throw new ArgumentNullException(nameof(source));
            // 先按编辑模式的最终可见状态测量工具栏（DIP），悬浮窗底部预留足够高度，避免高 DPI 下工具栏压住图片或被裁掉
            RecordButton.Visibility = Visibility.Collapsed;
            CancelButton.Content = "取消";
            ScreenshotButton.Content = "保存";
            ScreenshotButton.ToolTip = "保存编辑结果（Enter）";
            Toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double toolbarWDip = Toolbar.DesiredSize.Width;
            double toolbarHDip = Toolbar.DesiredSize.Height;
            _frame = BuildEditFrame(source, GetSystemDpiScale(), toolbarWDip, toolbarHDip, out Rectangle imageRect, out double editScale);
            _editScale = editScale > 0.01 ? editScale : 1.0;
            _mode = CaptureOverlayMode.Screenshot;
            _editMode = true;
            _editPath = editPath ?? "";
            _log = log;
            _numberLabelEnabled = numberLabelEnabled;
            _vx = _frame.Bounds.X; _vy = _frame.Bounds.Y; _vw = _frame.Bounds.Width; _vh = _frame.Bounds.Height;
            Surface.DrawAction = RenderScene;
            Hint.Margin = new Thickness(0, 7, 0, 0);
            HintText.Text = "编辑截图 · 拖动空白处移动窗口 · Enter 保存 · Esc 取消";
            TextEditor.LostKeyboardFocus += TextEditor_LostKeyboardFocus;
            NumberLabelEditor.LostKeyboardFocus += NumberLabelEditor_LostKeyboardFocus;
            NumberLabelBox.SizeChanged += (s, e) => { if (_numberLabelEditing && _pendingNumber != null && !_numberLabelDragging) PositionNumberLabelEditor(_pendingNumber); };
            Root.SizeChanged += (s, e) => { UpdateFloatingUi(); Surface.Redraw(); };
            InputMethod.SetIsInputMethodEnabled(Root, false);
            InputMethod.SetIsInputMethodEnabled(Surface, false);
            InputMethod.SetIsInputMethodEnabled(TextEditor, true);
            InputMethod.SetIsInputMethodEnabled(NumberLabelEditor, true);
            _hasSelection = true;
            _selection = new Rect(imageRect.X - _vx, imageRect.Y - _vy, imageRect.Width, imageRect.Height);
            _tool = ToolKind.Select;
            SelectTool.IsChecked = true;
            ImportAnnotations(initialAnnotations, _selection.X, _selection.Y, _editScale);
            UpdateUndoButtons();
            _ready = true;
        }

        static double GetSystemDpiScale()
        {
            try
            {
                uint dpi = NativeMethods.GetDpiForSystem();
                if (dpi >= 96) return dpi / 96.0;
            }
            catch { }
            return 1.0;
        }

        void ImportAnnotations(IEnumerable<AnnotationSnapshot> snapshots, double offsetX, double offsetY, double scale = 1.0)
        {
            if (snapshots == null) return;
            double s = scale > 0.01 ? scale : 1.0;
            foreach (var snap in snapshots)
            {
                if (snap == null) continue;
                var a = new Annotation
                {
                    Kind = snap.Kind,
                    Start = new Point(snap.StartX * s + offsetX, snap.StartY * s + offsetY),
                    End = new Point(snap.EndX * s + offsetX, snap.EndY * s + offsetY),
                    Text = snap.Text ?? "",
                    Label = snap.Label ?? "",
                    ColorHex = string.IsNullOrWhiteSpace(snap.ColorHex) ? "#FF5A5A" : snap.ColorHex,
                    Thickness = (snap.Thickness > 0 ? snap.Thickness : 3) * s,
                    FontSize = (snap.FontSize > 0 ? snap.FontSize : 24) * s
                };
                if (snap.Points != null)
                    foreach (var pt in snap.Points)
                        a.Points.Add(new Point(pt.X * s + offsetX, pt.Y * s + offsetY));
                if ((a.Kind == AnnotationKind.Pen || a.Kind == AnnotationKind.Highlighter || a.Kind == AnnotationKind.Mosaic) && a.Points.Count == 0)
                {
                    a.Points.Add(a.Start);
                    a.Points.Add(a.End);
                }
                _annotations.Add(a);
            }
        }

        List<AnnotationSnapshot> ExportAnnotations()
        {
            var list = new List<AnnotationSnapshot>();
            double ox = _selection.X, oy = _selection.Y;
            double inv = _editMode && _editScale > 0.01 ? 1.0 / _editScale : 1.0;
            foreach (var a in _annotations)
            {
                var s = new AnnotationSnapshot
                {
                    Kind = a.Kind,
                    StartX = (a.Start.X - ox) * inv,
                    StartY = (a.Start.Y - oy) * inv,
                    EndX = (a.End.X - ox) * inv,
                    EndY = (a.End.Y - oy) * inv,
                    Text = a.Text ?? "",
                    Label = a.Label ?? "",
                    ColorHex = a.ColorHex,
                    Thickness = a.Thickness * inv,
                    FontSize = a.FontSize * inv
                };
                foreach (var pt in a.Points)
                    s.Points.Add(new AnnotationPoint { X = (pt.X - ox) * inv, Y = (pt.Y - oy) * inv });
                list.Add(s);
            }
            return list;
        }

        /// <summary>
        /// Compact floating editor frame: a dark rounded-style window just large enough for the image
        /// plus the two-row annotation toolbar beneath it. The surrounding desktop stays visible.
        /// All design sizes below are in DIPs and converted to physical pixels with the display scale,
        /// so the DIP-laid-out toolbar still fits beneath the image on 4K / 200% scaled displays.
        /// </summary>
        static CapturedBitmap BuildEditFrame(BitmapSource source, double dpiScale, double toolbarWidthDip, double toolbarHeightDip, out Rectangle imageRect, out double scale)
        {
            var primary = MonitorService.Enumerate().FirstOrDefault(m => m.IsPrimary);
            var area = primary != null ? primary.WorkArea : MonitorService.GetVirtualScreenBounds();
            double dpi = dpiScale > 0.1 ? dpiScale : 1.0;
            const double topBarDip = 44;
            const double padXDip = 14;
            const double marginDip = 20;
            const double minWidthDip = 620;
            double bottomDip = Math.Max(104, toolbarHeightDip + 22);
            int topBar = (int)Math.Round(topBarDip * dpi);
            int padX = (int)Math.Round(padXDip * dpi);
            int bottomArea = (int)Math.Round(bottomDip * dpi);
            int margin = (int)Math.Round(marginDip * dpi);
            int minWidth = (int)Math.Round(Math.Max(minWidthDip, toolbarWidthDip + 30) * dpi);
            int srcW = Math.Max(1, source.PixelWidth);
            int srcH = Math.Max(1, source.PixelHeight);
            double availW = Math.Max(120, area.Width - margin * 2 - padX * 2);
            double availH = Math.Max(120, area.Height - margin * 2 - topBar - bottomArea);
            scale = Math.Min(1.0, Math.Min(availW / srcW, availH / srcH));
            if (scale < 0.05) scale = 0.05;
            int dw = Math.Max(1, (int)Math.Round(srcW * scale));
            int dh = Math.Max(1, (int)Math.Round(srcH * scale));
            int winW = Math.Max(minWidth, dw + padX * 2);
            int winH = topBar + dh + bottomArea;
            int imgX = (winW - dw) / 2;
            int imgY = topBar;
            int winX = area.Left + (area.Width - winW) / 2;
            int winY = area.Top + (area.Height - winH) / 2;
            imageRect = new Rectangle(winX + imgX, winY + imgY, dw, dh);

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // 透明底，只画图片本身加一圈细边框，便于在任意桌面背景上识别范围。
                var border = new Pen(new SolidColorBrush(Color.FromArgb(120, 0x57, 0xA9, 0xFF)), 1.0);
                border.Freeze();
                dc.DrawRectangle(null, border, new Rect(imgX - 1, imgY - 1, dw + 2, dh + 2));
                dc.DrawImage(source, new Rect(imgX, imgY, dw, dh));
            }
            var rtb = new RenderTargetBitmap(winW, winH, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return new CapturedBitmap { Image = rtb, Bounds = new Rectangle(winX, winY, winW, winH) };
        }

        static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;
            if (_hwnd != IntPtr.Zero) _imeDefault = NativeMethods.ImmAssociateContext(_hwnd, IntPtr.Zero);
            WindowPlacement.SetPhysicalBounds(this, _vx, _vy, _vw, _vh);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                WindowPlacement.SetPhysicalBounds(this, _vx, _vy, _vw, _vh);
                UpdateFloatingUi();
                Surface.Redraw();
                Activate();
                WindowPlacement.ForceForeground(this);
                Surface.Focus();
                Keyboard.Focus(Surface);
                _log?.Info($"Capture overlay ready: mode={_mode} virtual=({_vx},{_vy},{_vw},{_vh}) windowDip={ActualWidth:F1}x{ActualHeight:F1} dpiScale={GetDpiScale():F2}");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_editMode) ScheduleSmartHover(GetCursorLocal(), true);
                }), DispatcherPriority.Background);
            }), DispatcherPriority.Loaded);
        }

        double GetDpiScale()
        {
            try
            {
                var d = VisualTreeHelper.GetDpi(this);
                return d.DpiScaleY > 0 ? d.DpiScaleY : 1.0;
            }
            catch { return 1.0; }
        }

        double Scale
        {
            get
            {
                double s = _dpiScale;
                return s > 0 ? s : 1.0;
            }
        }

        double DipScale => GetDpiScale();

        Point GetCursorLocal()
        {
            if (!NativeMethods.GetCursorPos(out var pt)) return new Point(0, 0);
            return new Point(pt.X - _vx, pt.Y - _vy);
        }

        static Rect Normalize(Point a, Point b)
        {
            return new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        Rect BoundsLocal => _mode == CaptureOverlayMode.RecordRegion && _monitorClamp.Width > 0
            ? _monitorClamp
            : new Rect(0, 0, _vw, _vh);

        static Point ClampPoint(Point p, Rect b)
        {
            return new Point(Math.Clamp(p.X, b.Left, b.Right), Math.Clamp(p.Y, b.Top, b.Bottom));
        }

        Point ClampToSelection(Point p) => ClampPoint(p, _selection);

        Rectangle SelectionToGlobal()
        {
            int x = (int)Math.Round(_selection.X), y = (int)Math.Round(_selection.Y);
            int r = (int)Math.Round(_selection.Right), b = (int)Math.Round(_selection.Bottom);
            x = Math.Clamp(x, 0, _vw - 1); y = Math.Clamp(y, 0, _vh - 1);
            r = Math.Clamp(r, x + 1, _vw); b = Math.Clamp(b, y + 1, _vh);
            return new Rectangle(_vx + x, _vy + y, r - x, b - y);
        }

        // ---------------------------------------------------------------- input

        protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseRightButtonDown(e);
            if (!_ready) return;
            e.Handled = true;
            // 右键取消仅在没有框选选区时生效；画好框之后右键不再取消。
            if (_hasSelection) return;
            _log?.Info("Overlay cancelled by right click");
            Cancel();
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (e.ChangedButton != MouseButton.Left) return;
            if (_recordingCountdown)
            {
                e.Handled = true;
                return;
            }
            if (_numberLeaderPlacing && _pendingNumber != null)
            {
                if (Toolbar.IsMouseOver || Hint.IsMouseOver)
                {
                    // Clicking the toolbar mid-placement keeps the number badge and drops the unfinished leader.
                    CancelNumberLeaderPlacement();
                }
                else
                {
                    FinishNumberLeaderAt(ClampToSelection(GetCursorLocal()));
                    e.Handled = true;
                    return;
                }
            }
            if (_numberLabelEditing && !NumberLabelBox.IsMouseOver)
            {
                bool overToolbar = Toolbar.IsMouseOver || Hint.IsMouseOver;
                CommitNumberLabel();
                if (!overToolbar)
                {
                    e.Handled = true;
                    return;
                }
            }
            if (Toolbar.IsMouseOver || TextEditor.IsMouseOver || NumberLabelBox.IsMouseOver || Hint.IsMouseOver) return;
            if (TextEditor.IsKeyboardFocusWithin || NumberLabelEditor.IsKeyboardFocusWithin) return;

            _dpiScalePlaceholder();
            Point p = GetCursorLocal();
            if (_editMode && _hasSelection && !_selection.Contains(p))
            {
                try { DragMove(); } catch { }
                e.Handled = true;
                return;
            }
            if (!_hasSelection)
            {
                if (!_editMode && _hoverRect.Width >= 8 && _hoverRect.Height >= 8 && _hoverRect.Contains(p))
                {
                    _drag = DragKind.Create;
                    _dragStartPhys = p;
                    _pendingHoverSelect = true;
                    _pendingHoverRect = _hoverRect;
                    _selection = _hoverRect;
                    Toolbar.Visibility = Visibility.Collapsed;
                    Hint.Visibility = Visibility.Collapsed;
                    Cursor = Cursors.Cross;
                    Surface.Redraw();
                }
                else
                {
                    StartCreate(p);
                }
            }
            else if (_tool == ToolKind.Select)
            {
                int h = _editMode ? -1 : HitHandle(p);
                if (h >= 0)
                {
                    _selectedAnnotation = null;
                    _drag = DragKind.Resize;
                    _resizeHandle = h;
                    _dragStartPhys = p;
                    _dragStartSelection = _selection;
                }
                else
                {
                    var hit = HitAnnotation(p);
                    if (hit != null)
                    {
                        if (e.ClickCount == 2 && (hit.Kind == AnnotationKind.Text || hit.Kind == AnnotationKind.Number))
                        {
                            _selectedAnnotation = hit;
                            _drag = DragKind.None;
                            BeginExistingAnnotationEdit(hit);
                            e.Handled = true;
                            Surface.Redraw();
                            return;
                        }
                        _selectedAnnotation = hit;
                        _annoDragOrig = CloneAnnotation(hit);
                        _dragCheckpoint = SnapshotAnnotations();
                        _annoHandle = HitAnnotationHandle(hit, p);
                        if (hit.Kind == AnnotationKind.Number && !string.IsNullOrWhiteSpace(hit.Label) && GetNumberLabelRect(hit).Contains(p))
                            _annoHandle = 1;
                        _drag = DragKind.EditAnnotation;
                        _dragStartPhys = p;
                        Surface.Redraw();
                    }
                    else if (_selection.Contains(p))
                    {
                        _selectedAnnotation = null;
                        if (_editMode)
                        {
                            Surface.Redraw();
                        }
                        else
                        {
                            _drag = DragKind.Move;
                            _dragStartPhys = p;
                            _dragStartSelection = _selection;
                        }
                    }
                    else
                    {
                        _selectedAnnotation = null;
                        if (!_editMode)
                        {
                            ClearAnnotations();
                            StartCreate(p);
                        }
                        else
                        {
                            Surface.Redraw();
                        }
                    }
                }
            }
            else
            {
                Point cp = ClampToSelection(p);
                if (_tool == ToolKind.Text)
                {
                    _selectedAnnotation = null;
                    BeginText(cp);
                    e.Handled = true;
                    return;
                }
                if (_tool == ToolKind.Number)
                {
                    _selectedAnnotation = null;
                    AddNumber(cp);
                    e.Handled = true;
                    return;
                }
                StartAnnotation(cp);
            }

            if (_drag != DragKind.None)
            {
                Mouse.Capture(Surface);
                e.Handled = true;
            }
        }

        void _dpiScalePlaceholder()
        {
            // DPI scale is queried live so resizing/moving the overlay never leaves stale coordinates.
        }

        double LiveDpiScale => DipScale;

        void StartCreate(Point p)
        {
            if (_mode == CaptureOverlayMode.RecordRegion)
            {
                _recordMonitor = MonitorService.FromPoint(new System.Drawing.Point(_vx + (int)p.X, _vy + (int)p.Y));
                var b = _recordMonitor.Bounds;
                _monitorClamp = new Rect(b.X - _vx, b.Y - _vy, b.Width, b.Height);
                _monitorClamp.Intersect(new Rect(0, 0, _vw, _vh));
            }
            p = ClampPoint(p, BoundsLocal);
            _drag = DragKind.Create;
            _dragStartPhys = p;
            _hasSelection = false;
            _selection = new Rect(p, p);
            Toolbar.Visibility = Visibility.Collapsed;
            Hint.Visibility = Visibility.Collapsed;
            Cursor = Cursors.Cross;
            Surface.Redraw();
        }

        void StartAnnotation(Point p)
        {
            _selectedAnnotation = null;
            AnnotationKind kind;
            switch (_tool)
            {
                case ToolKind.Rect: kind = AnnotationKind.Rect; break;
                case ToolKind.Ellipse: kind = AnnotationKind.Ellipse; break;
                case ToolKind.Line: kind = AnnotationKind.Line; break;
                case ToolKind.Arrow: kind = AnnotationKind.Arrow; break;
                case ToolKind.Pen: kind = AnnotationKind.Pen; break;
                case ToolKind.Highlight: kind = AnnotationKind.Highlighter; break;
                case ToolKind.Mosaic: kind = AnnotationKind.Mosaic; break;
                default: return;
            }
            double scale = LiveDpiScale;
            var a = new Annotation
            {
                Kind = kind,
                Start = p,
                End = p,
                ColorHex = _brushHex,
                Thickness = Math.Max(1.5, CurrentStrokePhys),
                FontSize = CurrentFontDip * scale
            };
            if (kind == AnnotationKind.Pen || kind == AnnotationKind.Highlighter || kind == AnnotationKind.Mosaic) a.Points.Add(p);
            PushUndoSnapshot();
            _annotations.Add(a);
            _current = a;
            _dragCheckpoint = null;
            _drag = DragKind.Draw;
            UpdateUndoButtons();
            Surface.Redraw();
        }

        void AddNumber(Point p)
        {
            _selectedAnnotation = null;
            int next = 1;
            foreach (var existing in _annotations)
                if (existing.Kind == AnnotationKind.Number) next++;
            double scale = LiveDpiScale;
            var a = new Annotation
            {
                Kind = AnnotationKind.Number,
                Start = p,
                End = p,
                Text = next.ToString(CultureInfo.InvariantCulture),
                ColorHex = _brushHex,
                Thickness = Math.Max(1.5, CurrentStrokePhys),
                FontSize = CurrentFontDip * scale
            };
            PushUndoSnapshot();
            _annotations.Add(a);
            if (_numberLabelEnabled) BeginNumberLeader(a);
            UpdateUndoButtons();
            Surface.Redraw();
        }

        void BeginNumberLeader(Annotation a)
        {
            if (_textEditing) CommitText();
            if (_numberLabelEditing) CommitNumberLabel();
            if (_numberLeaderPlacing) CancelNumberLeaderPlacement();
            if (a == null) return;
            _pendingNumber = a;
            _numberLeaderPlacing = true;
            Cursor = Cursors.Cross;
            UpdateUndoButtons();
        }

        void CancelNumberLeaderPlacement()
        {
            if (!_numberLeaderPlacing) return;
            _numberLeaderPlacing = false;
            if (_pendingNumber != null) _pendingNumber.End = _pendingNumber.Start;
            _pendingNumber = null;
            UpdateUndoButtons();
            UpdateHoverCursor(GetCursorLocal());
            UpdateFloatingUi();
            Surface.Redraw();
        }

        void FinishNumberLeaderAt(Point anchor)
        {
            if (!_numberLeaderPlacing || _pendingNumber == null) return;
            var a = _pendingNumber;
            a.End = anchor;
            _numberLeaderPlacing = false;
            BeginNumberLabel(a);
        }

        static Annotation CloneAnnotation(Annotation a)
        {
            return new Annotation
            {
                Kind = a.Kind,
                Start = a.Start,
                End = a.End,
                Points = new List<Point>(a.Points),
                Text = a.Text,
                Label = a.Label,
                ColorHex = a.ColorHex,
                Thickness = a.Thickness,
                FontSize = a.FontSize
            };
        }

        void BeginExistingAnnotationEdit(Annotation a)
        {
            if (a == null) return;
            if (a.Kind == AnnotationKind.Text) BeginExistingTextEdit(a);
            else if (a.Kind == AnnotationKind.Number) BeginNumberLabel(a, true);
        }

        static double DistanceToSegment(Point p, Point a, Point b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            if (len2 < 0.0001) return (p - a).Length;
            double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2, 0.0, 1.0);
            return (p - new Point(a.X + dx * t, a.Y + dy * t)).Length;
        }

        Rect GetNumberLabelRect(Annotation a, out FormattedText lft)
        {
            lft = null;
            if (a == null || string.IsNullOrWhiteSpace(a.Label)) return Rect.Empty;
            double scale = LiveDpiScale;
            double labelFont = Math.Max(10.0, a.FontSize * 0.82);
            lft = new FormattedText(a.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, labelFont, GetBrush(a.ColorHex), 1.0)
            {
                TextAlignment = TextAlignment.Left
            };
            double gap = NumberLabelGap(a);
            double padX = 5 * scale, padY = 3 * scale;
            double lx = a.End.X + gap;
            double ly = a.End.Y - (lft.Height + padY * 2) / 2;
            return new Rect(lx, ly, lft.Width + padX * 2, lft.Height + padY * 2);
        }

        Rect GetNumberLabelRect(Annotation a) => GetNumberLabelRect(a, out _);

        Rect GetTextRect(Annotation a, out FormattedText ft)
        {
            double scale = LiveDpiScale;
            double fontSize = Math.Max(8, a.FontSize);
            ft = new FormattedText(a.Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, fontSize, GetBrush(a.ColorHex), 1.0)
            {
                TextAlignment = TextAlignment.Left
            };
            double pad = 4 * scale;
            return new Rect(a.Start.X, a.Start.Y, ft.Width + pad * 2, ft.Height + pad * 1.4);
        }

        Rect GetTextRect(Annotation a) => GetTextRect(a, out _);

        Rect NormalizePointsBounds(List<Point> pts)
        {
            if (pts == null || pts.Count == 0) return Rect.Empty;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var pt in pts)
            {
                minX = Math.Min(minX, pt.X); minY = Math.Min(minY, pt.Y);
                maxX = Math.Max(maxX, pt.X); maxY = Math.Max(maxY, pt.Y);
            }
            return new Rect(minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY));
        }

        Rect GetAnnotationBounds(Annotation a)
        {
            if (a == null) return Rect.Empty;
            switch (a.Kind)
            {
                case AnnotationKind.Rect:
                case AnnotationKind.Ellipse:
                    return Normalize(a.Start, a.End);
                case AnnotationKind.Mosaic:
                    {
                        var mb = NormalizePointsBounds(a.Points);
                        double r = MosaicBrushWidth(a) / 2.0;
                        return InflateRect(mb, r);
                    }
                case AnnotationKind.Line:
                case AnnotationKind.Arrow:
                    return Normalize(a.Start, a.End);
                case AnnotationKind.Pen:
                case AnnotationKind.Highlighter:
                    return NormalizePointsBounds(a.Points);
                case AnnotationKind.Text:
                    return GetTextRect(a);
                case AnnotationKind.Number:
                    {
                        double scale = LiveDpiScale;
                        double r = NumberRadius(a);
                        double minX = a.Start.X - r, minY = a.Start.Y - r, maxX = a.Start.X + r, maxY = a.Start.Y + r;
                        if (!string.IsNullOrWhiteSpace(a.Label))
                        {
                            var lr = GetNumberLabelRect(a);
                            minX = Math.Min(minX, lr.Left); minY = Math.Min(minY, lr.Top);
                            maxX = Math.Max(maxX, lr.Right); maxY = Math.Max(maxY, lr.Bottom);
                        }
                        if ((a.End - a.Start).Length > r)
                        {
                            double dr = 2.2 * scale;
                            minX = Math.Min(minX, a.End.X - dr); minY = Math.Min(minY, a.End.Y - dr);
                            maxX = Math.Max(maxX, a.End.X + dr); maxY = Math.Max(maxY, a.End.Y + dr);
                        }
                        return new Rect(minX, minY, Math.Max(0, maxX - minX), Math.Max(0, maxY - minY));
                    }
            }
            return Rect.Empty;
        }

        static Rect InflateRect(Rect r, double d)
        {
            return new Rect(r.X - d, r.Y - d, r.Width + 2 * d, r.Height + 2 * d);
        }

        Point[] BoxHandlePoints(Rect b)
        {
            double mx = (b.Left + b.Right) / 2, my = (b.Top + b.Bottom) / 2;
            return new[]
            {
                new Point(b.Left, b.Top), new Point(mx, b.Top), new Point(b.Right, b.Top),
                new Point(b.Right, my), new Point(b.Right, b.Bottom), new Point(mx, b.Bottom),
                new Point(b.Left, b.Bottom), new Point(b.Left, my)
            };
        }

        Point[] AnnotationHandlePoints(Annotation a)
        {
            if (a == null) return Array.Empty<Point>();
            if (a.Kind == AnnotationKind.Line || a.Kind == AnnotationKind.Arrow) return new[] { a.Start, a.End };
            if (a.Kind == AnnotationKind.Text) return Array.Empty<Point>();
            if (a.Kind == AnnotationKind.Number) return string.IsNullOrWhiteSpace(a.Label) ? Array.Empty<Point>() : new[] { a.End };
            return BoxHandlePoints(GetAnnotationBounds(a));
        }

        int HitAnnotationHandle(Annotation a, Point p)
        {
            if (a == null) return -1;
            double tol = Math.Max(7.0, 8.0 * LiveDpiScale);
            var pts = AnnotationHandlePoints(a);
            for (int i = 0; i < pts.Length; i++)
            {
                if (Math.Abs(p.X - pts[i].X) <= tol && Math.Abs(p.Y - pts[i].Y) <= tol) return i;
            }
            return -1;
        }

        Annotation HitAnnotation(Point p)
        {
            double scale = LiveDpiScale;
            double tol = Math.Max(6.0 * scale, 8.0 * scale);
            for (int i = _annotations.Count - 1; i >= 0; i--)
            {
                var a = _annotations[i];
                switch (a.Kind)
                {
                    case AnnotationKind.Rect:
                    case AnnotationKind.Ellipse:
                        if (InflateRect(Normalize(a.Start, a.End), tol).Contains(p)) return a;
                        break;
                    case AnnotationKind.Mosaic:
                        {
                            double strokeTol = Math.Max(tol, MosaicBrushWidth(a) * 0.5);
                            if (a.Points.Count == 1 && (p - a.Points[0]).Length <= strokeTol) return a;
                            for (int j = 1; j < a.Points.Count; j++)
                                if (DistanceToSegment(p, a.Points[j - 1], a.Points[j]) <= strokeTol) return a;
                            break;
                        }
                    case AnnotationKind.Line:
                    case AnnotationKind.Arrow:
                        if (DistanceToSegment(p, a.Start, a.End) <= tol) return a;
                        break;
                    case AnnotationKind.Pen:
                    case AnnotationKind.Highlighter:
                        {
                            double strokeTol = Math.Max(tol, a.Thickness * (a.Kind == AnnotationKind.Highlighter ? 2.2 : 0.8));
                            if (a.Points.Count == 1 && (p - a.Points[0]).Length <= strokeTol) return a;
                            for (int j = 1; j < a.Points.Count; j++)
                                if (DistanceToSegment(p, a.Points[j - 1], a.Points[j]) <= strokeTol) return a;
                            break;
                        }
                    case AnnotationKind.Text:
                        if (InflateRect(GetTextRect(a), tol * 0.5).Contains(p)) return a;
                        break;
                    case AnnotationKind.Number:
                        if ((p - a.Start).Length <= NumberRadius(a) + tol) return a;
                        if (!string.IsNullOrWhiteSpace(a.Label) && InflateRect(GetNumberLabelRect(a), tol * 0.5).Contains(p)) return a;
                        if ((a.End - a.Start).Length > NumberRadius(a) && DistanceToSegment(p, a.Start, a.End) <= tol) return a;
                        break;
                }
            }
            return null;
        }

        static Rect ResizeBoxByHandle(Rect orig, int handle, double dx, double dy, Rect limit, double minSize)
        {
            double l = orig.Left, t = orig.Top, r = orig.Right, b = orig.Bottom;
            bool left = handle == 0 || handle == 6 || handle == 7;
            bool right = handle == 2 || handle == 3 || handle == 4;
            bool top = handle == 0 || handle == 1 || handle == 2;
            bool bottom = handle == 4 || handle == 5 || handle == 6;
            if (left) l = Math.Max(limit.Left, Math.Min(orig.Left + dx, r - minSize));
            if (right) r = Math.Min(limit.Right, Math.Max(orig.Right + dx, l + minSize));
            if (top) t = Math.Max(limit.Top, Math.Min(orig.Top + dy, b - minSize));
            if (bottom) b = Math.Min(limit.Bottom, Math.Max(orig.Bottom + dy, t + minSize));
            l = Math.Max(limit.Left, Math.Min(l, limit.Right));
            r = Math.Max(l, Math.Min(r, limit.Right));
            t = Math.Max(limit.Top, Math.Min(t, limit.Bottom));
            b = Math.Max(t, Math.Min(b, limit.Bottom));
            return new Rect(l, t, r - l, b - t);
        }

        static void ClampMoveDelta(Rect bounds, Rect limit, ref double dx, ref double dy)
        {
            double minDx = limit.Left - bounds.Left, maxDx = limit.Right - bounds.Right;
            double minDy = limit.Top - bounds.Top, maxDy = limit.Bottom - bounds.Bottom;
            if (minDx <= maxDx) dx = Math.Clamp(dx, minDx, maxDx);
            if (minDy <= maxDy) dy = Math.Clamp(dy, minDy, maxDy);
        }

        void ApplyAnnotationEditDrag(Annotation a, Annotation orig, Point p)
        {
            double dx = p.X - _dragStartPhys.X, dy = p.Y - _dragStartPhys.Y;
            if (_annoHandle < 0)
            {
                var b = GetAnnotationBounds(orig);
                ClampMoveDelta(b, _selection, ref dx, ref dy);
                var v = new Vector(dx, dy);
                a.Start = orig.Start + v;
                a.End = orig.End + v;
                a.Points.Clear();
                foreach (var pt in orig.Points) a.Points.Add(pt + v);
                return;
            }
            if (a.Kind == AnnotationKind.Number)
            {
                a.Start = orig.Start;
                var lr = GetNumberLabelRect(orig);
                if (lr.Width > 0 && lr.Height > 0)
                {
                    double dr = 2.4 * LiveDpiScale;
                    double minX = Math.Min(lr.Left, orig.End.X - dr), minY = Math.Min(lr.Top, orig.End.Y - dr);
                    double maxX = Math.Max(lr.Right, orig.End.X + dr), maxY = Math.Max(lr.Bottom, orig.End.Y + dr);
                    var ab = new Rect(minX, minY, maxX - minX, maxY - minY);
                    ClampMoveDelta(ab, _selection, ref dx, ref dy);
                    a.End = new Point(orig.End.X + dx, orig.End.Y + dy);
                }
                else
                {
                    a.End = ClampToSelection(orig.End + new Vector(dx, dy));
                }
                return;
            }
            if (a.Kind == AnnotationKind.Line || a.Kind == AnnotationKind.Arrow)
            {
                if (_annoHandle == 0)
                {
                    a.Start = ClampToSelection(orig.Start + new Vector(dx, dy));
                    a.End = orig.End;
                }
                else
                {
                    a.Start = orig.Start;
                    a.End = ClampToSelection(orig.End + new Vector(dx, dy));
                }
                return;
            }
            if (a.Kind == AnnotationKind.Pen || a.Kind == AnnotationKind.Highlighter || a.Kind == AnnotationKind.Mosaic)
            {
                var ob = NormalizePointsBounds(orig.Points);
                if (ob.Width <= 0.01 && ob.Height <= 0.01) return;
                var nb = ResizeBoxByHandle(ob, _annoHandle, dx, dy, _selection, 2.0 * LiveDpiScale);
                a.Points.Clear();
                foreach (var pt in orig.Points)
                {
                    double rx = ob.Width > 0.01 ? (pt.X - ob.Left) / ob.Width : 0.5;
                    double ry = ob.Height > 0.01 ? (pt.Y - ob.Top) / ob.Height : 0.5;
                    a.Points.Add(new Point(nb.Left + rx * nb.Width, nb.Top + ry * nb.Height));
                }
                return;
            }
            if (a.Kind == AnnotationKind.Rect || a.Kind == AnnotationKind.Ellipse)
            {
                var ob = Normalize(orig.Start, orig.End);
                var nb = ResizeBoxByHandle(ob, _annoHandle, dx, dy, _selection, Math.Max(4.0, 4.0 * LiveDpiScale));
                a.Start = new Point(nb.Left, nb.Top);
                a.End = new Point(nb.Right, nb.Bottom);
            }
        }

        int HitHandle(Point p)
        {
            if (_editMode || !_hasSelection) return -1;
            return HitHandleCore(p);
        }

        int HitHandleCore(Point p)
        {
            var pts = HandlePoints();
            double tol = Math.Max(7.0, 8.0 * LiveDpiScale);
            for (int i = 0; i < pts.Length; i++)
            {
                if (Math.Abs(p.X - pts[i].X) <= tol && Math.Abs(p.Y - pts[i].Y) <= tol) return i;
            }
            return -1;
        }

        Point[] HandlePoints()
        {
            double mx = (_selection.Left + _selection.Right) / 2;
            double my = (_selection.Top + _selection.Bottom) / 2;
            return new[]
            {
                new Point(_selection.Left, _selection.Top),
                new Point(mx, _selection.Top),
                new Point(_selection.Right, _selection.Top),
                new Point(_selection.Right, my),
                new Point(_selection.Right, _selection.Bottom),
                new Point(mx, _selection.Bottom),
                new Point(_selection.Left, _selection.Bottom),
                new Point(_selection.Left, my)
            };
        }

        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e);
            if (_recordingCountdown || _numberLabelDragging) return;
            if (_numberLeaderPlacing && _pendingNumber != null)
            {
                Point lp = ClampToSelection(GetCursorLocal());
                if (_pendingNumber.End != lp)
                {
                    _pendingNumber.End = lp;
                    Surface.Redraw();
                }
                Cursor = Cursors.Cross;
                e.Handled = true;
                return;
            }
            if (Toolbar.IsMouseOver && _drag == DragKind.None) return;
            Point p = GetCursorLocal();
            if (_drag == DragKind.None)
            {
                if (!_hasSelection && !_editMode) ScheduleSmartHover(p);
                UpdateHoverCursor(p);
                return;
            }
            switch (_drag)
            {
                case DragKind.Create:
                    {
                        if (_pendingHoverSelect)
                        {
                            if ((p - _dragStartPhys).Length < Math.Max(4.0, 4.0 * LiveDpiScale)) break;
                            _pendingHoverSelect = false;
                            _pendingHoverRect = Rect.Empty;
                            _hoverRect = Rect.Empty;
                            _hoverLabel = "";
                        }
                        Point cp = ClampPoint(p, BoundsLocal);
                        _selection = Normalize(_dragStartPhys, cp);
                        break;
                    }
                case DragKind.Move:
                    {
                        var b = BoundsLocal;
                        double dx = p.X - _dragStartPhys.X, dy = p.Y - _dragStartPhys.Y;
                        double x = Math.Clamp(_dragStartSelection.X + dx, b.Left, Math.Max(b.Left, b.Right - _dragStartSelection.Width));
                        double y = Math.Clamp(_dragStartSelection.Y + dy, b.Top, Math.Max(b.Top, b.Bottom - _dragStartSelection.Height));
                        double mdx = x - _selection.X, mdy = y - _selection.Y;
                        if (mdx != 0 || mdy != 0)
                        {
                            _selection = new Rect(x, y, _dragStartSelection.Width, _dragStartSelection.Height);
                            TranslateAnnotations(mdx, mdy);
                        }
                        break;
                    }
                case DragKind.Resize:
                    ResizeSelection(p);
                    break;
                case DragKind.EditAnnotation:
                    if (_selectedAnnotation != null && _annoDragOrig != null)
                        ApplyAnnotationEditDrag(_selectedAnnotation, _annoDragOrig, p);
                    break;
                case DragKind.Draw:
                    {
                        if (_current == null) break;
                        Point cp = ClampToSelection(p);
                        if (_current.Kind == AnnotationKind.Pen || _current.Kind == AnnotationKind.Highlighter || _current.Kind == AnnotationKind.Mosaic)
                        {
                            var last = _current.Points[_current.Points.Count - 1];
                            if ((cp - last).Length >= Math.Max(1.2, 1.2 * LiveDpiScale)) _current.Points.Add(cp);
                        }
                        else
                        {
                            _current.End = cp;
                        }
                        break;
                    }
            }
            Surface.Redraw();
            e.Handled = true;
        }

        void TranslateAnnotations(double dx, double dy)
        {
            // Moving the selection frame carries all annotations with it (QQ/Snipaste behaviour);
            // resizing keeps annotations anchored to their original screen positions.
            var v = new Vector(dx, dy);
            foreach (var a in _annotations)
            {
                a.Start += v;
                a.End += v;
                for (int i = 0; i < a.Points.Count; i++) a.Points[i] += v;
            }
        }

        void ResizeSelection(Point p)
        {
            var b = BoundsLocal;
            double l = _dragStartSelection.Left, t = _dragStartSelection.Top, r = _dragStartSelection.Right, bot = _dragStartSelection.Bottom;
            double dx = p.X - _dragStartPhys.X, dy = p.Y - _dragStartPhys.Y;
            bool left = _resizeHandle == 0 || _resizeHandle == 6 || _resizeHandle == 7;
            bool right = _resizeHandle == 2 || _resizeHandle == 3 || _resizeHandle == 4;
            bool top = _resizeHandle == 0 || _resizeHandle == 1 || _resizeHandle == 2;
            bool bottom = _resizeHandle == 4 || _resizeHandle == 5 || _resizeHandle == 6;
            if (left) l += dx;
            if (right) r += dx;
            if (top) t += dy;
            if (bottom) bot += dy;
            l = Math.Clamp(l, b.Left, b.Right - 8);
            r = Math.Clamp(r, b.Left + 8, b.Right);
            t = Math.Clamp(t, b.Top, b.Bottom - 8);
            bot = Math.Clamp(bot, b.Top + 8, b.Bottom);
            if (r - l < 8) { if (left) l = r - 8; else r = l + 8; }
            if (bot - t < 8) { if (top) t = bot - 8; else bot = t + 8; }
            l = Math.Clamp(l, b.Left, b.Right - 8); r = Math.Clamp(r, l + 8, b.Right);
            t = Math.Clamp(t, b.Top, b.Bottom - 8); bot = Math.Clamp(bot, t + 8, b.Bottom);
            _selection = new Rect(l, t, r - l, bot - t);
        }

        protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseUp(e);
            if (e.ChangedButton != MouseButton.Left || _drag == DragKind.None) return;
            var drag = _drag;
            Mouse.Capture(null);
            e.Handled = true;

            if (drag == DragKind.Create)
            {
                _drag = DragKind.None;
                if (_pendingHoverSelect)
                {
                    Rect hr = _pendingHoverRect;
                    _pendingHoverSelect = false;
                    _pendingHoverRect = Rect.Empty;
                    if (hr.Width >= 8 && hr.Height >= 8)
                    {
                        _selection = hr;
                        _hoverRect = Rect.Empty;
                        _hoverLabel = "";
                        _hasSelection = true;
                        _tool = ToolKind.Select;
                        SelectTool.IsChecked = true;
                        Hint.Visibility = Visibility.Collapsed;
                        UpdateUndoButtons();
                        UpdateFloatingUi();
                        UpdateHoverCursor(GetCursorLocal());
                        Surface.Redraw();
                        return;
                    }
                }
                double min = 8.0;
                if (_selection.Width >= min && _selection.Height >= min)
                {
                    _hasSelection = true;
                    _tool = ToolKind.Select;
                    SelectTool.IsChecked = true;
                    Hint.Visibility = Visibility.Collapsed;
                    UpdateUndoButtons();
                    UpdateFloatingUi();
                    UpdateHoverCursor(GetCursorLocal());
                }
                else
                {
                    _hasSelection = false;
                    _selection = Rect.Empty;
                    Hint.Visibility = Visibility.Visible;
                    Toolbar.Visibility = Visibility.Collapsed;
                    Cursor = Cursors.Cross;
                    ScheduleSmartHover(GetCursorLocal(), true);
                }
                Surface.Redraw();
                return;
            }

            if (drag == DragKind.Move || drag == DragKind.Resize)
            {
                _drag = DragKind.None;
                UpdateFloatingUi();
                UpdateHoverCursor(GetCursorLocal());
                Surface.Redraw();
                return;
            }

            if (drag == DragKind.EditAnnotation)
            {
                _drag = DragKind.None;
                CommitDragCheckpoint();
                _annoDragOrig = null;
                _annoHandle = -1;
                UpdateFloatingUi();
                UpdateHoverCursor(GetCursorLocal());
                Surface.Redraw();
                return;
            }

            if (drag == DragKind.Draw)
            {
                bool valid = true;
                if (_current != null)
                {
                    switch (_current.Kind)
                    {
                        case AnnotationKind.Rect:
                        case AnnotationKind.Ellipse:
                            double w = Math.Abs(_current.End.X - _current.Start.X), h = Math.Abs(_current.End.Y - _current.Start.Y);
                            valid = w >= 4 && h >= 4;
                            break;
                        case AnnotationKind.Line:
                        case AnnotationKind.Arrow:
                            valid = (_current.End - _current.Start).Length >= Math.Max(4.0, 3.0 * LiveDpiScale);
                            break;
                        case AnnotationKind.Pen:
                        case AnnotationKind.Highlighter:
                            valid = _current.Points.Count >= 2;
                            break;
                        case AnnotationKind.Mosaic:
                            valid = _current.Points.Count >= 1;
                            break;
                    }
                    if (!valid)
                    {
                        _annotations.Remove(_current);
                        if (_undoStack.Count > 0) _undoStack.RemoveAt(_undoStack.Count - 1);
                    }
                }
                _current = null;
                _drag = DragKind.None;
                UpdateUndoButtons();
                UpdateFloatingUi();
                Surface.Redraw();
            }
        }

        void UpdateHoverCursor(Point p)
        {
            if (_recordingCountdown) { Cursor = Cursors.Arrow; return; }
            if (_numberLeaderPlacing) { Cursor = Cursors.Cross; return; }
            if (_numberLabelDragging) return;
            if (_tool != ToolKind.Select)
            {
                Cursor = _tool == ToolKind.Text ? Cursors.IBeam : Cursors.Cross;
                return;
            }
            if (!_hasSelection) { Cursor = Cursors.Cross; return; }
            if (_selectedAnnotation != null)
            {
                int ah = HitAnnotationHandle(_selectedAnnotation, p);
                if (ah >= 0) { Cursor = Cursors.SizeAll; return; }
            }
            if (HitAnnotation(p) != null) { Cursor = Cursors.SizeAll; return; }
            if (_editMode) { Cursor = Cursors.Arrow; return; }
            int h = HitHandle(p);
            if (h < 0) { Cursor = _selection.Contains(p) ? Cursors.SizeAll : Cursors.Cross; return; }
            Cursor = h switch
            {
                0 or 4 => Cursors.SizeNWSE,
                2 or 6 => Cursors.SizeNESW,
                1 or 5 => Cursors.SizeNS,
                _ => Cursors.SizeWE
            };
        }

        /// <summary>
        /// Smart hover detection runs off the UI thread. UIAutomation can block for a long
        /// time on unresponsive target windows, so we never call it synchronously here; results
        /// are posted back only if the pointer has not moved since the request was issued.
        /// </summary>
        void ScheduleSmartHover(Point p, bool force = false)
        {
            if (_editMode || _hasSelection || _drag != DragKind.None || _hwnd == IntPtr.Zero || _hoverBroken) return;
            var now = DateTime.UtcNow;
            if (!force)
            {
                if ((p - _lastSmartHoverPoint).Length < 3) return;
                if ((now - _lastSmartHoverUtc).TotalMilliseconds < 80) return;
            }
            _lastSmartHoverPoint = p;
            _lastSmartHoverUtc = now;

            _hoverGen++;
            int gen = _hoverGen;
            try { _hoverCts?.Cancel(); _hoverCts?.Dispose(); } catch { }
            _hoverCts = new CancellationTokenSource();
            var ct = _hoverCts.Token;
            var screen = new System.Drawing.Point(_vx + (int)Math.Round(p.X), _vy + (int)Math.Round(p.Y));
            var bounds = new Rectangle(_vx, _vy, _vw, _vh);
            var hwnd = _hwnd;
            var log = _log;

            Task.Run(() =>
            {
                SmartRegionHit hit = null;
                try
                {
                    hit = SmartRegionDetector.Detect(hwnd, screen, bounds, ct);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    log?.Warn("智能悬停识别失败: " + ex.Message);
                    return;
                }
                if (ct.IsCancellationRequested) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_hoverBroken || _hoverGen != gen || ct.IsCancellationRequested) return;
                    ApplySmartHover(hit);
                }), DispatcherPriority.Background);
            }, ct);
        }

        void ApplySmartHover(SmartRegionHit hit)
        {
            try
            {
                Rect nr = Rect.Empty;
                string lbl = "";
                if (hit != null && hit.Kind != "屏幕" && hit.LocalBounds.Width >= 8 && hit.LocalBounds.Height >= 8)
                {
                    nr = new Rect(hit.LocalBounds.X, hit.LocalBounds.Y, hit.LocalBounds.Width, hit.LocalBounds.Height);
                    nr.Intersect(new Rect(0, 0, _vw, _vh));
                    if (nr.Width >= 8 && nr.Height >= 8) lbl = hit.Label ?? "";
                }
                if (nr != _hoverRect || lbl != _hoverLabel)
                {
                    _hoverRect = nr;
                    _hoverLabel = lbl;
                    if (!nr.IsEmpty)
                        _log?.Info($"Smart hover detected: [{lbl}] rect=({(int)nr.X},{(int)nr.Y},{(int)nr.Width},{(int)nr.Height})");
                    Surface.Redraw();
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("应用智能悬停结果失败: " + ex.Message);
                _hoverBroken = true;
                _hoverRect = Rect.Empty;
                _hoverLabel = "";
            }
        }

        void DrawHoverChrome(DrawingContext dc)
        {
            double scale = LiveDpiScale;
            var borderPen = new Pen(_accentBrush, Math.Max(1.4, 1.8 * scale));
            borderPen.Freeze();
            dc.DrawRectangle(null, borderPen, _hoverRect);
            string label = string.IsNullOrEmpty(_hoverLabel)
                ? $"{Math.Max(1, (int)Math.Round(_hoverRect.Width))} × {Math.Max(1, (int)Math.Round(_hoverRect.Height))}"
                : $"{_hoverLabel}  {Math.Max(1, (int)Math.Round(_hoverRect.Width))} × {Math.Max(1, (int)Math.Round(_hoverRect.Height))}";
            var ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                Math.Max(9, 13 * scale), _whiteBrush, 1.0);
            double padX = 9 * scale, padY = 4 * scale;
            double lw = ft.Width + padX * 2, lh = ft.Height + padY * 2;
            double lx = Math.Clamp(_hoverRect.Left, 4, Math.Max(4, _vw - lw - 4));
            double ly = _hoverRect.Bottom + 7 * scale;
            if (ly + lh > _vh - 4) ly = _hoverRect.Top - lh - 7 * scale;
            if (ly < 4) ly = Math.Min(_vh - lh - 4, _hoverRect.Top + 8 * scale);
            dc.DrawRoundedRectangle(_labelBgBrush, null, new Rect(lx, ly, lw, lh), 5 * scale, 5 * scale);
            dc.DrawText(ft, new Point(lx + padX, ly + padY));
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (_recordingCountdown)
            {
                if (e.Key == Key.Escape) { e.Handled = true; Cancel(); }
                else e.Handled = true;
                return;
            }
            if (_numberLeaderPlacing)
            {
                if (e.Key == Key.Escape) { e.Handled = true; CancelNumberLeaderPlacement(); }
                else e.Handled = true;
                return;
            }
            if (NumberLabelEditor.IsKeyboardFocusWithin)
            {
                if (e.Key == Key.Enter) { e.Handled = true; CommitNumberLabel(); }
                else if (e.Key == Key.Escape) { e.Handled = true; CancelNumberLabel(); }
                return;
            }
            if (TextEditor.IsKeyboardFocusWithin)
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; CommitText(); }
                else if (e.Key == Key.Escape) { e.Handled = true; CancelText(); }
                return;
            }
            if ((e.Key == Key.Delete || e.Key == Key.Back) && _selectedAnnotation != null && _tool == ToolKind.Select)
            {
                e.Handled = true;
                DeleteSelectedAnnotation();
                return;
            }
            if (e.Key == Key.Escape && _selectedAnnotation != null && _tool == ToolKind.Select)
            {
                e.Handled = true;
                _selectedAnnotation = null;
                Surface.Redraw();
                return;
            }
            if (e.Key == Key.Escape) { e.Handled = true; Cancel(); return; }
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                e.Handled = true;
                ConfirmPin();
                return;
            }
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (_mode == CaptureOverlayMode.RecordRegion) ConfirmRecord(); else ConfirmScreenshot();
                return;
            }

            var mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) != 0 && (mods & ModifierKeys.Alt) == 0)
            {
                if (e.Key == Key.Z)
                {
                    e.Handled = true;
                    if ((mods & ModifierKeys.Shift) != 0) Redo(); else Undo();
                    return;
                }
                if (e.Key == Key.Y) { e.Handled = true; Redo(); return; }
            }
            if (_hasSelection && mods == ModifierKeys.None)
            {
                RadioButton target = e.Key switch
                {
                    Key.V => SelectTool,
                    Key.R => RectTool,
                    Key.E => EllipseTool,
                    Key.L => LineTool,
                    Key.A => ArrowTool,
                    Key.P => PenTool,
                    Key.H => HighlightTool,
                    Key.T => TextTool,
                    Key.N => NumberTool,
                    Key.M => MosaicTool,
                    _ => null
                };
                if (target != null)
                {
                    e.Handled = true;
                    target.IsChecked = true;
                }
            }
        }

        void Tool_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            if (_numberLeaderPlacing) CancelNumberLeaderPlacement();
            if (sender is RadioButton rb && Enum.TryParse<ToolKind>(rb.Tag as string, out var t))
            {
                _tool = t;
                if (t != ToolKind.Select && _selectedAnnotation != null)
                {
                    _selectedAnnotation = null;
                    Surface.Redraw();
                }
                UpdateHoverCursor(GetCursorLocal());
                Surface.Redraw();
            }
        }

        void Color_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            if (sender is RadioButton rb && rb.Tag is string hex && !string.IsNullOrWhiteSpace(hex))
            {
                _brushHex = hex;
                if (_textEditing) TextEditor.Foreground = GetBrush(_brushHex);
                if (_numberLabelEditing) NumberLabelEditor.Foreground = GetBrush(_brushHex);
                if (_selectedAnnotation != null && !_textEditing && !_numberLabelEditing)
                {
                    PushUndoSnapshot();
                    _selectedAnnotation.ColorHex = _brushHex;
                    Surface.Redraw();
                }
            }
        }

        void Size_Checked(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            if (sender is RadioButton rb && rb.Tag is string tag && int.TryParse(tag, out int idx))
            {
                _sizeIndex = Math.Clamp(idx, 0, 2);
                if (_textEditing) TextEditor.FontSize = CurrentFontDip;
                if (_numberLabelEditing) NumberLabelEditor.FontSize = CurrentLabelEditorFontDip;
                if (_selectedAnnotation != null && !_textEditing && !_numberLabelEditing)
                {
                    PushUndoSnapshot();
                    var a = _selectedAnnotation;
                    a.Thickness = Math.Max(1.5, 3.0 * SizeFactor * LiveDpiScale);
                    if (a.Kind == AnnotationKind.Text || a.Kind == AnnotationKind.Number)
                        a.FontSize = 22.0 * SizeFactor * LiveDpiScale;
                    Surface.Redraw();
                }
            }
        }

        void Undo_Click(object sender, RoutedEventArgs e) => Undo();
        void Redo_Click(object sender, RoutedEventArgs e) => Redo();
        void Cancel_Click(object sender, RoutedEventArgs e) => Cancel();
        void Screenshot_Click(object sender, RoutedEventArgs e) => ConfirmScreenshot();
        void Record_Click(object sender, RoutedEventArgs e) => ConfirmRecord();
        void Pin_Click(object sender, RoutedEventArgs e) => ConfirmPin();

        async void Ocr_Click(object sender, RoutedEventArgs e)
        {
            if (!_hasSelection || _recordingCountdown) return;
            if (_textEditing) CommitText();
            if (_numberLabelEditing) CommitNumberLabel();
            BitmapSource img = null;
            try { img = ComposeSelectionBase(); }
            catch (Exception ex) { _log?.Error("OCR 取图失败", ex); return; }
            if (img == null) return;
            var win = new OcrResultWindow(_log);
            try { win.Owner = this; } catch { }
            win.Show();
            try
            {
                string text = await OcrService.RecognizeAsync(img);
                win.SetResult(text);
                _log?.Info($"OCR finished: chars={text?.Length ?? 0}");
            }
            catch (Exception ex)
            {
                _log?.Error("文字识别失败", ex);
                try { win.SetError("识别失败：" + ex.Message); } catch { }
            }
        }

        void LongShot_Click(object sender, RoutedEventArgs e)
        {
            if (!_hasSelection || _recordingCountdown || _editMode) return;
            if (_textEditing) CommitText();
            if (_numberLabelEditing) CommitNumberLabel();
            var r = SelectionToGlobal();
            if (r.Width < 40 || r.Height < 40) return;
            LongCaptureRegion = r;
            Action = CaptureAction.None;
            DialogResult = false;
            Close();
        }

        // ---- 全量快照式撤销 / 重做：覆盖新增、移动、缩放、改色、改大小、改文字 / 序号、删除等所有标注改动 ----

        List<Annotation> SnapshotAnnotations() => _annotations.Select(CloneAnnotation).ToList();

        static bool AnnotationEquals(Annotation a, Annotation b)
        {
            if (a == null || b == null) return ReferenceEquals(a, b);
            if (a.Kind != b.Kind || a.Start != b.Start || a.End != b.End || a.Text != b.Text || a.Label != b.Label
                || a.ColorHex != b.ColorHex || Math.Abs(a.Thickness - b.Thickness) > 0.001 || Math.Abs(a.FontSize - b.FontSize) > 0.001) return false;
            if (a.Points.Count != b.Points.Count) return false;
            for (int i = 0; i < a.Points.Count; i++) if (a.Points[i] != b.Points[i]) return false;
            return true;
        }

        static bool StateEquals(List<Annotation> x, List<Annotation> y)
        {
            if (ReferenceEquals(x, y)) return true;
            if (x == null || y == null || x.Count != y.Count) return false;
            for (int i = 0; i < x.Count; i++) if (!AnnotationEquals(x[i], y[i])) return false;
            return true;
        }

        void PushUndoSnapshot()
        {
            _undoStack.Add(SnapshotAnnotations());
            if (_undoStack.Count > 100) _undoStack.RemoveAt(0);
            _redoStack.Clear();
            UpdateUndoButtons();
        }

        void CommitDragCheckpoint()
        {
            var cp = _dragCheckpoint;
            _dragCheckpoint = null;
            if (cp == null) return;
            if (StateEquals(cp, _annotations)) return;
            _undoStack.Add(cp);
            if (_undoStack.Count > 100) _undoStack.RemoveAt(0);
            _redoStack.Clear();
            UpdateUndoButtons();
        }

        void RestoreSnapshot(List<Annotation> snapshot)
        {
            _annotations.Clear();
            if (snapshot != null) _annotations.AddRange(snapshot.Select(CloneAnnotation));
            _current = null;
            _pendingNumber = null;
            _selectedAnnotation = null;
            _annoDragOrig = null;
            _annoHandle = -1;
            _drag = DragKind.None;
            UpdateUndoButtons();
            Surface.Redraw();
        }

        void Undo()
        {
            if (_textEditing || _numberLabelEditing || _numberLeaderPlacing || _current != null || _drag != DragKind.None || _undoStack.Count == 0) return;
            _redoStack.Add(SnapshotAnnotations());
            var snap = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            RestoreSnapshot(snap);
            UpdateFloatingUi();
            UpdateHoverCursor(GetCursorLocal());
            _log?.Info($"Undo: remaining undo={_undoStack.Count} redo={_redoStack.Count}");
        }

        void Redo()
        {
            if (_textEditing || _numberLabelEditing || _numberLeaderPlacing || _current != null || _drag != DragKind.None || _redoStack.Count == 0) return;
            _undoStack.Add(SnapshotAnnotations());
            var snap = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            RestoreSnapshot(snap);
            UpdateFloatingUi();
            UpdateHoverCursor(GetCursorLocal());
            _log?.Info($"Redo: remaining undo={_undoStack.Count} redo={_redoStack.Count}");
        }

        void DeleteSelectedAnnotation()
        {
            if (_selectedAnnotation == null) return;
            var a = _selectedAnnotation;
            _selectedAnnotation = null;
            _annoDragOrig = null;
            _annoHandle = -1;
            PushUndoSnapshot();
            if (_annotations.Remove(a))
            {
                UpdateUndoButtons();
                Surface.Redraw();
            }
            else if (_undoStack.Count > 0)
            {
                _undoStack.RemoveAt(_undoStack.Count - 1);
            }
        }

        void ClearAnnotations()
        {
            _annotations.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            _current = null;
            _pendingNumber = null;
            _selectedAnnotation = null;
            _annoDragOrig = null;
            _annoHandle = -1;
            _numberLeaderPlacing = false;
            _dragCheckpoint = null;
            UpdateUndoButtons();
        }

        void UpdateUndoButtons()
        {
            if (UndoButton == null || RedoButton == null) return;
            bool busy = _textEditing || _numberLabelEditing || _numberLeaderPlacing || _current != null;
            UndoButton.IsEnabled = !busy && _undoStack.Count > 0;
            RedoButton.IsEnabled = !busy && _redoStack.Count > 0;
        }

        void PositionTextEditor(Point anchor)
        {
            double dipX = anchor.X / Math.Max(0.0001, _vw) * Root.ActualWidth;
            double dipY = anchor.Y / Math.Max(0.0001, _vh) * Root.ActualHeight;
            double maxLeft = Math.Max(4, Root.ActualWidth - 300);
            double maxTop = Math.Max(4, Root.ActualHeight - 48);
            Canvas.SetLeft(TextEditor, Math.Clamp(dipX + 2, 4, maxLeft));
            Canvas.SetTop(TextEditor, Math.Clamp(dipY + 2, 4, maxTop));
        }

        void BeginText(Point anchor)
        {
            if (_textEditing) CommitText();
            _editingTextAnnotation = null;
            BeginTextEditorCore(anchor, "", CurrentFontDip, _brushHex, 0);
        }

        void BeginExistingTextEdit(Annotation a)
        {
            if (a == null) return;
            if (_textEditing) CommitText();
            if (_numberLabelEditing) CommitNumberLabel();
            _editingTextAnnotation = a;
            _selectedAnnotation = a;
            _brushHex = a.ColorHex;
            BeginTextEditorCore(a.Start, a.Text ?? "", Math.Max(10.0, a.FontSize / LiveDpiScale), a.ColorHex, (a.Text ?? "").Length);
        }

        void BeginTextEditorCore(Point anchor, string text, double fontDip, string colorHex, int caret)
        {
            _textEditing = true;
            _pendingTextAnchor = anchor;
            if (_hwnd != IntPtr.Zero) NativeMethods.ImmAssociateContext(_hwnd, _imeDefault);
            TextEditor.Text = text;
            TextEditor.FontSize = fontDip;
            TextEditor.Foreground = GetBrush(colorHex);
            TextEditor.Visibility = Visibility.Visible;
            PositionTextEditor(anchor);
            UpdateUndoButtons();
            Surface.Redraw();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                TextEditor.Focus();
                Keyboard.Focus(TextEditor);
                TextEditor.CaretIndex = Math.Min(caret, TextEditor.Text.Length);
            }), DispatcherPriority.Input);
        }

        void TextEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_textEditing && !_suppressTextLostFocus && TextEditor.Visibility == Visibility.Visible)
            {
                Dispatcher.BeginInvoke(new Action(() => { if (_textEditing) CommitText(); }), DispatcherPriority.Input);
            }
        }

        void CommitText()
        {
            if (!_textEditing) return;
            _textEditing = false;
            string text = TextEditor.Text ?? "";
            var anchor = _pendingTextAnchor;
            var existing = _editingTextAnnotation;
            double editorFont = TextEditor.FontSize;
            _editingTextAnnotation = null;
            _suppressTextLostFocus = true;
            TextEditor.Visibility = Visibility.Collapsed;
            TextEditor.Text = "";
            _suppressTextLostFocus = false;
            if (_hwnd != IntPtr.Zero) NativeMethods.ImmAssociateContext(_hwnd, IntPtr.Zero);
            if (!string.IsNullOrWhiteSpace(text))
            {
                double scale = LiveDpiScale;
                if (existing != null)
                {
                    PushUndoSnapshot();
                    existing.Text = text;
                    existing.FontSize = Math.Max(8.0, editorFont * scale);
                    existing.ColorHex = _brushHex;
                    _selectedAnnotation = existing;
                }
                else
                {
                    var a = new Annotation
                    {
                        Kind = AnnotationKind.Text,
                        Start = anchor,
                        End = anchor,
                        Text = text,
                        ColorHex = _brushHex,
                        Thickness = 3 * scale,
                        FontSize = CurrentFontDip * scale
                    };
                    PushUndoSnapshot();
                    _annotations.Add(a);
                }
            }
            else if (existing != null)
            {
                PushUndoSnapshot();
                _annotations.Remove(existing);
                if (ReferenceEquals(_selectedAnnotation, existing)) _selectedAnnotation = null;
            }
            Surface.Focus();
            Keyboard.Focus(Surface);
            UpdateUndoButtons();
            Surface.Redraw();
            UpdateFloatingUi();
        }

        void CancelText()
        {
            if (!_textEditing) return;
            _textEditing = false;
            _editingTextAnnotation = null;
            _suppressTextLostFocus = true;
            TextEditor.Visibility = Visibility.Collapsed;
            TextEditor.Text = "";
            _suppressTextLostFocus = false;
            if (_hwnd != IntPtr.Zero) NativeMethods.ImmAssociateContext(_hwnd, IntPtr.Zero);
            Surface.Focus();
            Keyboard.Focus(Surface);
            UpdateUndoButtons();
            Surface.Redraw();
            UpdateFloatingUi();
        }

        void BeginNumberLabel(Annotation a, bool existingEdit = false)
        {
            if (_textEditing) CommitText();
            if (_numberLabelEditing) CommitNumberLabel();
            if (_numberLeaderPlacing) _numberLeaderPlacing = false;
            if (a == null) return;
            _numberLabelEditing = true;
            _numberLabelEditingExisting = existingEdit;
            _pendingNumber = a;
            _numberLabelOriginalLabel = a.Label ?? "";
            _numberLabelOriginalEnd = a.End;
            if (existingEdit)
            {
                _selectedAnnotation = a;
                _brushHex = a.ColorHex;
                double radius = NumberRadius(a);
                if (string.IsNullOrWhiteSpace(a.Label) && (a.End - a.Start).Length <= radius + 0.5)
                    a.End = new Point(a.Start.X + radius + 2 * LiveDpiScale, a.Start.Y);
            }
            if (_hwnd != IntPtr.Zero) NativeMethods.ImmAssociateContext(_hwnd, _imeDefault);
            NumberLabelEditor.Text = existingEdit ? (a.Label ?? "") : "";
            NumberLabelEditor.FontSize = existingEdit
                ? Math.Max(12.0, a.FontSize * 0.82 / LiveDpiScale)
                : CurrentLabelEditorFontDip;
            NumberLabelEditor.Foreground = GetBrush(a.ColorHex);
            NumberLabelBox.Visibility = Visibility.Visible;
            PositionNumberLabelEditor(a);
            UpdateUndoButtons();
            Surface.Redraw();
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_numberLabelEditing && ReferenceEquals(_pendingNumber, a))
                {
                    NumberLabelEditor.Focus();
                    Keyboard.Focus(NumberLabelEditor);
                    NumberLabelEditor.CaretIndex = existingEdit ? NumberLabelEditor.Text.Length : 0;
                }
            }), DispatcherPriority.Input);
        }

        double NumberRadius(Annotation a) => Math.Max(11.0 * LiveDpiScale, a.FontSize * 0.72);
        double NumberLabelGap(Annotation a) => Math.Max(4 * LiveDpiScale, NumberRadius(a) * 0.25);

        (double minL, double maxL, double minT, double maxT) LabelClampBounds(double sx, double sy, double bw, double bh)
        {
            double rootW = Root.ActualWidth, rootH = Root.ActualHeight;
            double l = _selection.Width > 0 ? Math.Max(0, _selection.X * sx) : 0;
            double t = _selection.Height > 0 ? Math.Max(0, _selection.Y * sy) : 0;
            double r = _selection.Width > 0 ? Math.Min(rootW, _selection.Right * sx) : rootW;
            double b = _selection.Height > 0 ? Math.Min(rootH, _selection.Bottom * sy) : rootH;
            double minL = l, maxL = r - bw;
            double minT = t, maxT = b - bh;
            if (maxL < minL)
            {
                minL = Math.Clamp(l, 0, Math.Max(0, rootW - bw));
                maxL = minL;
            }
            if (maxT < minT)
            {
                minT = Math.Clamp(t, 0, Math.Max(0, rootH - bh));
                maxT = minT;
            }
            return (minL, maxL, minT, maxT);
        }

        void PositionNumberLabelEditor(Annotation a)
        {
            if (a == null || Root.ActualWidth <= 0 || Root.ActualHeight <= 0) return;
            double sx = Root.ActualWidth / Math.Max(1, _vw);
            double sy = Root.ActualHeight / Math.Max(1, _vh);
            NumberLabelBox.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double bw = NumberLabelBox.ActualWidth > 0 ? NumberLabelBox.ActualWidth : Math.Max(170, NumberLabelBox.DesiredSize.Width);
            double bh = NumberLabelBox.ActualHeight > 0 ? NumberLabelBox.ActualHeight : Math.Max(34, NumberLabelBox.DesiredSize.Height);
            var (minL, maxL, minT, maxT) = LabelClampBounds(sx, sy, bw, bh);
            double gap = NumberLabelGap(a);
            double left = Math.Clamp(a.End.X * sx + gap * sx, minL, maxL);
            double top = Math.Clamp(a.End.Y * sy - bh / 2.0, minT, maxT);
            Canvas.SetLeft(NumberLabelBox, left);
            Canvas.SetTop(NumberLabelBox, top);
            // Keep the leader endpoint glued to the actual (clamped/dragged) text box anchor.
            a.End = new Point((left - gap * sx) / sx, (top + bh / 2.0) / sy);
        }

        void NumberLabelGrip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_numberLabelEditing || _pendingNumber == null) return;
            _suppressNumberLabelLostFocus = true;
            _numberLabelDragging = true;
            _numberDragStartCursor = e.GetPosition(OverlayCanvas);
            _numberDragStartLeft = Canvas.GetLeft(NumberLabelBox);
            _numberDragStartTop = Canvas.GetTop(NumberLabelBox);
            NumberLabelGrip.CaptureMouse();
            e.Handled = true;
        }

        void NumberLabelGrip_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_numberLabelDragging || _pendingNumber == null) return;
            Point cur = e.GetPosition(OverlayCanvas);
            double sx = Root.ActualWidth / Math.Max(1, _vw);
            double sy = Root.ActualHeight / Math.Max(1, _vh);
            double bw = NumberLabelBox.ActualWidth > 0 ? NumberLabelBox.ActualWidth : 170;
            double bh = NumberLabelBox.ActualHeight > 0 ? NumberLabelBox.ActualHeight : 34;
            var (minL, maxL, minT, maxT) = LabelClampBounds(sx, sy, bw, bh);
            double left = Math.Clamp(_numberDragStartLeft + (cur.X - _numberDragStartCursor.X), minL, maxL);
            double top = Math.Clamp(_numberDragStartTop + (cur.Y - _numberDragStartCursor.Y), minT, maxT);
            Canvas.SetLeft(NumberLabelBox, left);
            Canvas.SetTop(NumberLabelBox, top);
            double gap = NumberLabelGap(_pendingNumber);
            _pendingNumber.End = new Point((left - gap * sx) / sx, (top + bh / 2.0) / sy);
            Surface.Redraw();
            e.Handled = true;
        }

        void NumberLabelGrip_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_numberLabelDragging) return;
            _numberLabelDragging = false;
            NumberLabelGrip.ReleaseMouseCapture();
            e.Handled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_numberLabelEditing && _pendingNumber != null)
                {
                    NumberLabelEditor.Focus();
                    Keyboard.Focus(NumberLabelEditor);
                }
                _suppressNumberLabelLostFocus = false;
            }), DispatcherPriority.Input);
        }

        void NumberLabelEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_numberLabelEditing && !_numberLabelDragging && !_suppressNumberLabelLostFocus && NumberLabelBox.Visibility == Visibility.Visible)
            {
                Dispatcher.BeginInvoke(new Action(() => { if (_numberLabelEditing) CommitNumberLabel(); }), DispatcherPriority.Input);
            }
        }

        void CommitNumberLabel() => FinishNumberLabel(true);

        void CancelNumberLabel() => FinishNumberLabel(false);

        void FinishNumberLabel(bool commitText)
        {
            if (!_numberLabelEditing) return;
            _numberLabelEditing = false;
            string label = commitText ? (NumberLabelEditor.Text ?? "").Trim() : "";
            var number = _pendingNumber;
            bool wasExisting = _numberLabelEditingExisting;
            string origLabel = _numberLabelOriginalLabel;
            Point origEnd = _numberLabelOriginalEnd;
            double editorFont = NumberLabelEditor.FontSize;
            _pendingNumber = null;
            _numberLabelEditingExisting = false;
            _suppressNumberLabelLostFocus = true;
            NumberLabelBox.Visibility = Visibility.Collapsed;
            NumberLabelEditor.Text = "";
            _suppressNumberLabelLostFocus = false;
            if (_hwnd != IntPtr.Zero) NativeMethods.ImmAssociateContext(_hwnd, IntPtr.Zero);
            if (number != null)
            {
                if (commitText) PushUndoSnapshot();
                if (commitText)
                {
                    number.Label = label;
                    number.ColorHex = _brushHex;
                    number.FontSize = Math.Max(8.0, editorFont * Math.Max(0.5, LiveDpiScale) / 0.82);
                    if (string.IsNullOrWhiteSpace(label)) number.End = number.Start;
                }
                else if (wasExisting)
                {
                    number.Label = origLabel;
                    number.End = origEnd;
                }
                else
                {
                    number.Label = "";
                    number.End = number.Start;
                }
            }
            Surface.Focus();
            Keyboard.Focus(Surface);
            UpdateUndoButtons();
            Surface.Redraw();
            UpdateFloatingUi();
        }

        void ConfirmScreenshot()
        {
            if (!_hasSelection) return;
            if (_numberLabelEditing) CommitNumberLabel();
            if (_textEditing) CommitText();
            try
            {
                ResultImage = ComposeSelection();
                ResultBaseImage = ComposeSelectionBase();
                ResultAnnotations = ExportAnnotations();
                SelectedRegion = SelectionToGlobal();
                Action = CaptureAction.Screenshot;
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                _log?.Error("合成截图失败", ex);
                MessageBox.Show(this, "生成截图失败：" + ex.Message, "CaptureSMX", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        void ConfirmPin()
        {
            if (!_hasSelection || _recordingCountdown) return;
            if (_numberLabelEditing) CommitNumberLabel();
            if (_textEditing) CommitText();
            try
            {
                ResultImage = ComposeSelection();
                ResultBaseImage = ComposeSelectionBase();
                ResultAnnotations = ExportAnnotations();
                SelectedRegion = SelectionToGlobal();
                Action = CaptureAction.Pin;
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                _log?.Error("生成置顶贴图失败", ex);
                MessageBox.Show(this, "生成置顶贴图失败：" + ex.Message, "CaptureSMX", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        void ConfirmRecord()
        {
            if (!_hasSelection || _recordingCountdown) return;
            if (_numberLabelEditing) CommitNumberLabel();
            if (_textEditing) CommitText();
            if (!TryPrepareRecordSelection(out var region, out var monitor, out string error))
            {
                MessageBox.Show(this, error, "CaptureSMX", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            SelectedRegion = region;
            SelectedMonitor = monitor;
            _log?.Info($"Record action chosen from overlay: initialMode={_mode} region=({region.X},{region.Y},{region.Width},{region.Height}) monitor={monitor.DisplayLabel}");
            BeginRecordingCountdown();
        }

        void BeginRecordingCountdown()
        {
            int seconds = Math.Max(0, _recordCountdownSeconds);
            if (seconds <= 0)
            {
                // 设置里关闭了倒计时：选好区域立刻开始录屏
                Action = CaptureAction.Record;
                _log?.Info("Recording countdown disabled in overlay; starting immediately");
                try { DialogResult = true; } catch { }
                Close();
                return;
            }
            _recordingCountdown = true;
            _countdownRemaining = seconds;
            _drag = DragKind.None;
            _tool = ToolKind.Select;
            SelectTool.IsChecked = true;
            Toolbar.Visibility = Visibility.Collapsed;
            Hint.Visibility = Visibility.Collapsed;
            Cursor = Cursors.Arrow;
            UpdateUndoButtons();
            _countdownTimer?.Stop();
            _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _countdownTimer.Tick += CountdownTimer_Tick;
            _countdownTimer.Start();
            _log?.Info($"Recording countdown started in overlay: seconds={seconds} region=({SelectedRegion.X},{SelectedRegion.Y},{SelectedRegion.Width},{SelectedRegion.Height})");
            Surface.Redraw();
        }

        void CountdownTimer_Tick(object sender, EventArgs e)
        {
            _countdownRemaining--;
            if (_countdownRemaining <= 0)
            {
                _countdownTimer?.Stop();
                _recordingCountdown = false;
                Action = CaptureAction.Record;
                _log?.Info("Recording countdown completed in overlay");
                try { DialogResult = true; } catch { }
                Close();
                return;
            }
            _log?.Info($"Recording countdown tick: remaining={_countdownRemaining}");
            Surface.Redraw();
        }

        bool TryPrepareRecordSelection(out Rectangle region, out MonitorInfo monitor, out string error)
        {
            region = Rectangle.Empty;
            monitor = null;
            error = null;
            var globalSel = SelectionToGlobal();
            if (_mode == CaptureOverlayMode.RecordRegion && _recordMonitor != null)
            {
                monitor = _recordMonitor;
            }
            else
            {
                int cx = globalSel.X + globalSel.Width / 2;
                int cy = globalSel.Y + globalSel.Height / 2;
                monitor = MonitorService.FromPoint(new System.Drawing.Point(cx, cy));
            }
            if (monitor == null)
            {
                error = "无法确定录屏所在显示器，请重新框选。";
                return false;
            }
            var clip = Rectangle.Intersect(globalSel, monitor.Bounds);
            if (clip.Width < 16 || clip.Height < 16)
            {
                error = "录屏区域必须位于同一个显示器内，且至少 16×16 像素。";
                return false;
            }
            if (clip != globalSel)
                _log?.Info($"Record selection clipped to monitor: selection=({globalSel.X},{globalSel.Y},{globalSel.Width},{globalSel.Height}) clipped=({clip.X},{clip.Y},{clip.Width},{clip.Height}) monitor={monitor.DisplayLabel}");
            region = clip;
            return true;
        }

        void Cancel()
        {
            if (_recordingCountdown)
            {
                _recordingCountdown = false;
                _countdownTimer?.Stop();
                _log?.Info("Recording countdown cancelled in overlay");
            }
            if (_numberLabelEditing) CancelNumberLabel();
            if (_textEditing) CancelText();
            Action = CaptureAction.None;
            try { DialogResult = false; } catch { }
            Close();
        }

        // ---------------------------------------------------------------- floating UI

        void UpdateFloatingUi()
        {
            if (!_ready) return;
            if (_recordingCountdown)
            {
                Toolbar.Visibility = Visibility.Collapsed;
                Hint.Visibility = Visibility.Collapsed;
                return;
            }
            if (!_hasSelection || _drag == DragKind.Create)
            {
                Toolbar.Visibility = Visibility.Collapsed;
                Hint.Visibility = (_hasSelection || _drag == DragKind.Create) ? Visibility.Collapsed : Visibility.Visible;
                return;
            }
            Hint.Visibility = Visibility.Collapsed;
            UpdateActionButtons();
            Toolbar.Visibility = Visibility.Visible;
            Toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tw = Toolbar.ActualWidth > 0 ? Toolbar.ActualWidth : Toolbar.DesiredSize.Width;
            double th = Toolbar.ActualHeight > 0 ? Toolbar.ActualHeight : Toolbar.DesiredSize.Height;
            if (Root.ActualWidth <= 0 || Root.ActualHeight <= 0) return;
            double sx = Root.ActualWidth / _vw, sy = Root.ActualHeight / _vh;
            double left = _selection.Left * sx + (_selection.Width * sx - tw) / 2.0;
            double below = _selection.Bottom * sy + 10;
            double top;
            if (below + th + 8 <= Root.ActualHeight) top = below;
            else
            {
                double above = _selection.Top * sy - th - 10;
                top = above >= 8 ? above : Math.Max(8, _selection.Bottom * sy - th - 10);
            }
            left = Math.Clamp(left, 8, Math.Max(8, Root.ActualWidth - tw - 8));
            Canvas.SetLeft(Toolbar, left);
            Canvas.SetTop(Toolbar, top);
            if (_textEditing) PositionTextEditor(_pendingTextAnchor);
            if (_numberLabelEditing) PositionNumberLabelEditor(_pendingNumber);
        }

        void SetRecordButtonLabel(string label)
        {
            var tb = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            tb.Inlines.Add(new Run("●") { Foreground = _recordDotBrush });
            tb.Inlines.Add(new Run(" " + label));
            RecordButton.Content = tb;
            System.Windows.Automation.AutomationProperties.SetName(RecordButton, "● " + label);
        }

        void UpdateActionButtons()
        {
            if (ScreenshotButton == null || RecordButton == null) return;
            var primary = (Style)FindResource("PrimaryBtn");
            var secondary = (Style)FindResource("SecondaryBtn");
            if (_editMode)
            {
                RecordButton.Visibility = Visibility.Collapsed;
                if (LongShotButton != null) LongShotButton.Visibility = Visibility.Collapsed;
                PinButton.Visibility = Visibility.Visible;
                CancelButton.Content = "取消";
                ScreenshotButton.Content = "保存";
                ScreenshotButton.Style = primary;
                ScreenshotButton.ToolTip = "保存编辑结果（Enter）";
                System.Windows.Automation.AutomationProperties.SetName(ScreenshotButton, "保存");
                return;
            }
            if (_mode == CaptureOverlayMode.RecordRegion)
            {
                SetRecordButtonLabel("开始录屏 Enter");
                RecordButton.Style = primary;
                ScreenshotButton.Content = "截图";
                ScreenshotButton.Style = secondary;
            }
            else
            {
                ScreenshotButton.Content = "完成";
                ScreenshotButton.Style = primary;
                SetRecordButtonLabel("录屏");
                RecordButton.Style = secondary;
            }
        }

        // ---------------------------------------------------------------- rendering

        void RenderScene(DrawingContext dc)
        {
            if (_frame == null || _vw <= 0 || _vh <= 0 || Surface.ActualWidth <= 0 || Surface.ActualHeight <= 0) return;
            double sx = Surface.ActualWidth / _vw, sy = Surface.ActualHeight / _vh;
            dc.PushTransform(new ScaleTransform(sx, sy));
            dc.DrawImage(_frame.Image, new Rect(0, 0, _vw, _vh));

            bool showSel = _hasSelection || (_drag == DragKind.Create && _selection.Width >= 1 && _selection.Height >= 1);
            if (_recordingCountdown && _hasSelection) showSel = true;
            bool hoverPreview = !showSel && !_editMode && _drag != DragKind.Create &&
                                _hoverRect.Width >= 2 && _hoverRect.Height >= 2;

            if (showSel && _selection.Width > 0 && _selection.Height > 0)
            {
                if (_recordingCountdown)
                {
                    DrawRecordingCountdownChrome(dc);
                }
                else
                {
                    dc.PushClip(new RectangleGeometry(_selection));
                    foreach (var a in _annotations) DrawAnnotation(dc, a);
                    if (_selectedAnnotation != null && _annotations.Contains(_selectedAnnotation)
                        && !_textEditing && !_numberLabelEditing && !_numberLeaderPlacing)
                        DrawAnnotationSelection(dc, _selectedAnnotation);
                    dc.Pop();
                    DrawSelectionChrome(dc);
                }
            }
            else if (hoverPreview)
            {
                DrawHoverChrome(dc);
            }
            dc.Pop();
        }

        SolidColorBrush GetBrush(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) hex = "#FF5A5A";
            if (_brushCache.TryGetValue(hex, out var b)) return b;
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(hex); } catch { c = Colors.Red; }
            b = Frozen(c);
            _brushCache[hex] = b;
            return b;
        }

        SolidColorBrush GetRgbBrush(int rgb)
        {
            if (_rgbBrushCache.TryGetValue(rgb, out var b)) return b;
            b = Frozen(Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF)));
            _rgbBrushCache[rgb] = b;
            return b;
        }

        Pen MakePen(Annotation a)
        {
            var pen = new Pen(GetBrush(a.ColorHex), Math.Max(1.0, a.Thickness))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        void DrawAnnotation(DrawingContext dc, Annotation a)
        {
            double scale = LiveDpiScale;
            var brush = GetBrush(a.ColorHex);
            var pen = MakePen(a);
            switch (a.Kind)
            {
                case AnnotationKind.Rect:
                    dc.DrawRectangle(null, pen, Normalize(a.Start, a.End));
                    break;
                case AnnotationKind.Ellipse:
                    {
                        var r = Normalize(a.Start, a.End);
                        dc.DrawEllipse(null, pen, new Point(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Height / 2);
                        break;
                    }
                case AnnotationKind.Line:
                    dc.DrawLine(pen, a.Start, a.End);
                    break;
                case AnnotationKind.Arrow:
                    DrawArrow(dc, a.Start, a.End, pen, brush);
                    break;
                case AnnotationKind.Pen:
                    if (a.Points.Count >= 2)
                        DrawPolyline(dc, a.Points, pen);
                    break;
                case AnnotationKind.Highlighter:
                    if (a.Points.Count >= 2)
                        DrawPolyline(dc, a.Points, MakeHighlightPen(a));
                    break;
                case AnnotationKind.Text:
                    DrawTextAnnotation(dc, a, brush, scale);
                    break;
                case AnnotationKind.Number:
                    DrawNumberAnnotation(dc, a);
                    break;
                case AnnotationKind.Mosaic:
                    DrawMosaic(dc, a);
                    break;
            }
        }

        double MosaicBrushWidth(Annotation a)
        {
            return Math.Max(8.0, (a?.Thickness ?? 3.0) * (22.0 / 3.0));
        }

        static void DrawPolyline(DrawingContext dc, List<Point> points, Pen pen)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(points[0], false, false);
                for (int i = 1; i < points.Count; i++) g.LineTo(points[i], true, true);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        Pen MakeHighlightPen(Annotation a)
        {
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(a.ColorHex); } catch { c = Color.FromRgb(0xE4, 0x5C, 0xFF); }
            var hb = Frozen(Color.FromArgb(105, c.R, c.G, c.B));
            var pen = new Pen(hb, Math.Max(8.0, a.Thickness * 4.0))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        void DrawLeaderLine(DrawingContext dc, Annotation a, double radius)
        {
            var v = a.End - a.Start;
            double len = v.Length;
            double scale = LiveDpiScale;
            if (len <= radius + 2 * scale) return;
            var dir = v / len;
            var start = a.Start + dir * radius;
            var brush = GetBrush(a.ColorHex);
            var pen = new Pen(brush, Math.Max(1.5 * scale, a.Thickness * 0.6))
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            dc.DrawLine(pen, start, a.End);
            dc.DrawEllipse(brush, null, a.End, 2.2 * scale, 2.2 * scale);
        }

        void DrawNumberAnnotation(DrawingContext dc, Annotation a)
        {
            double scale = LiveDpiScale;
            string text = a.Text ?? "1";
            double fontSize = Math.Max(10.0, a.FontSize * (text.Length >= 2 ? 0.62 : 0.80));
            double radius = NumberRadius(a);
            dc.DrawEllipse(GetBrush(a.ColorHex), null, a.Start, radius, radius);
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, fontSize, _whiteBrush, 1.0)
            {
                TextAlignment = TextAlignment.Left
            };
            dc.DrawText(ft, new Point(a.Start.X - ft.Width / 2, a.Start.Y - ft.Height / 2));
            DrawLeaderLine(dc, a, radius);
            if (!string.IsNullOrWhiteSpace(a.Label))
            {
                double labelFont = Math.Max(10.0, a.FontSize * 0.82);
                var lft = new FormattedText(a.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, labelFont, GetBrush(a.ColorHex), 1.0)
                {
                    TextAlignment = TextAlignment.Left
                };
                double gap = NumberLabelGap(a);
                double padX = 5 * scale, padY = 3 * scale;
                double lx = a.End.X + gap;
                double ly = a.End.Y - (lft.Height + padY * 2) / 2;
                dc.DrawRoundedRectangle(_textBgBrush, null, new Rect(lx, ly, lft.Width + padX * 2, lft.Height + padY * 2), 4 * scale, 4 * scale);
                dc.DrawText(lft, new Point(lx + padX, ly + padY));
            }
        }

        void DrawArrow(DrawingContext dc, Point start, Point end, Pen pen, SolidColorBrush brush)
        {
            var d = end - start;
            double len = d.Length;
            if (len < 1.5) return;
            double scale = LiveDpiScale;
            double head = Math.Max(pen.Thickness * 4.2, 11.0 * scale);
            head = Math.Min(head, len * 0.65);
            var u = d / len;
            var n = new Vector(-u.Y, u.X);
            var baseCenter = end - u * head;
            var p1 = baseCenter + n * (head * 0.52);
            var p2 = baseCenter - n * (head * 0.52);
            dc.DrawLine(pen, start, baseCenter + u * (head * 0.15));
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(end, true, true);
                g.LineTo(p1, true, false);
                g.LineTo(p2, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(brush, null, geo);
        }

        void DrawTextAnnotation(DrawingContext dc, Annotation a, SolidColorBrush brush, double scale)
        {
            double fontSize = Math.Max(8, a.FontSize);
            var ft = new FormattedText(a.Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, fontSize, brush, 1.0)
            {
                TextAlignment = TextAlignment.Left
            };
            double pad = 4 * scale;
            var bg = new Rect(a.Start.X, a.Start.Y, ft.Width + pad * 2, ft.Height + pad * 1.4);
            dc.DrawRoundedRectangle(_textBgBrush, null, bg, 3 * scale, 3 * scale);
            dc.DrawText(ft, new Point(a.Start.X + pad, a.Start.Y + pad * 0.7));
        }

        void EnsureMosaic()
        {
            if (_mosaicGrid != null) return;
            double scale = LiveDpiScale;
            int block = Math.Max(4, (int)Math.Round(8 * scale));
            var conv = new FormatConvertedBitmap(_frame.Image, PixelFormats.Bgra32, null, 0);
            int stride = _vw * 4;
            var pixels = new byte[stride * _vh];
            conv.CopyPixels(pixels, stride, 0);
            int gw = (_vw + block - 1) / block, gh = (_vh + block - 1) / block;
            var grid = new int[gw * gh];
            for (int by = 0; by < gh; by++)
            {
                int sy = Math.Min(_vh - 1, by * block + block / 2);
                for (int bx = 0; bx < gw; bx++)
                {
                    int sx = Math.Min(_vw - 1, bx * block + block / 2);
                    int off = sy * stride + sx * 4;
                    int b = pixels[off], g = pixels[off + 1], r = pixels[off + 2];
                    grid[by * gw + bx] = (r << 16) | (g << 8) | b;
                }
            }
            _mosaicGrid = grid;
            _mosaicW = gw; _mosaicH = gh; _mosaicBlock = block;
        }

        void DrawMosaic(DrawingContext dc, Annotation a)
        {
            if (a == null || a.Points == null || a.Points.Count == 0) return;
            EnsureMosaic();
            int block = _mosaicBlock;
            if (block <= 0) return;
            double radius = MosaicBrushWidth(a) / 2.0;
            if (radius <= 0.1) return;
            var cells = new HashSet<int>();
            double includeR = radius + block * 0.45;
            double includeR2 = includeR * includeR;
            int span = (int)Math.Ceiling(radius / block) + 1;
            double step = Math.Max(2.0, Math.Min(radius * 0.6, block * 0.75));
            void AddPoint(Point pt)
            {
                int pcx = (int)Math.Floor(pt.X / block);
                int pcy = (int)Math.Floor(pt.Y / block);
                int x0 = Math.Max(0, pcx - span), x1 = Math.Min(_mosaicW - 1, pcx + span);
                int y0 = Math.Max(0, pcy - span), y1 = Math.Min(_mosaicH - 1, pcy + span);
                for (int by = y0; by <= y1; by++)
                {
                    double cy = by * block + block * 0.5;
                    double dy = cy - pt.Y;
                    for (int bx = x0; bx <= x1; bx++)
                    {
                        double cx = bx * block + block * 0.5;
                        double dx = cx - pt.X;
                        if (dx * dx + dy * dy <= includeR2) cells.Add(by * _mosaicW + bx);
                    }
                }
            }
            AddPoint(a.Points[0]);
            for (int i = 1; i < a.Points.Count; i++)
            {
                Point p0 = a.Points[i - 1], p1 = a.Points[i];
                double dist = (p1 - p0).Length;
                if (dist <= 0.01) continue;
                int n = Math.Max(1, (int)Math.Ceiling(dist / step));
                for (int k = 1; k <= n; k++)
                {
                    double t = (double)k / n;
                    AddPoint(new Point(p0.X + (p1.X - p0.X) * t, p0.Y + (p1.Y - p0.Y) * t));
                }
            }
            foreach (int key in cells)
            {
                int by = key / _mosaicW;
                int bx = key - by * _mosaicW;
                int rgb = _mosaicGrid[key];
                dc.DrawRectangle(GetRgbBrush(rgb), null, new Rect(bx * block, by * block, block + 0.6, block + 0.6));
            }
        }

        void DrawRecordingCountdownChrome(DrawingContext dc)
        {
            double scale = LiveDpiScale;
            var borderPen = new Pen(_accentBrush, Math.Max(2.0, 2.2 * scale));
            borderPen.Freeze();
            dc.DrawRectangle(null, borderPen, _selection);

            int w = Math.Max(1, (int)Math.Round(_selection.Width));
            int h = Math.Max(1, (int)Math.Round(_selection.Height));
            string text = $"● 录制倒计时  {_countdownRemaining} 秒  ·  {w} × {h}  ·  Esc 取消";
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface,
                Math.Max(12, 15 * scale), _whiteBrush, 1.0);
            double padX = 14 * scale, padY = 8 * scale;
            double bw = ft.Width + padX * 2, bh = ft.Height + padY * 2;
            double bx = _selection.X + (_selection.Width - bw) / 2;
            double by = _selection.Y + 14 * scale;
            bx = Math.Clamp(bx, 6 * scale, Math.Max(6 * scale, _vw - bw - 6 * scale));
            by = Math.Clamp(by, 6 * scale, Math.Max(6 * scale, _vh - bh - 6 * scale));
            var pillPen = new Pen(_accentBrush, Math.Max(1, 1.2 * scale));
            pillPen.Freeze();
            dc.DrawRoundedRectangle(_countdownBgBrush, pillPen, new Rect(bx, by, bw, bh), 10 * scale, 10 * scale);
            dc.DrawText(ft, new Point(bx + padX, by + padY));
        }

        void DrawAnnotationSelection(DrawingContext dc, Annotation a)
        {
            double scale = LiveDpiScale;
            var selPen = new Pen(_accentBrush, Math.Max(1.2, 1.5 * scale))
            {
                DashStyle = new DashStyle(new double[] { 4, 3 }, 0)
            };
            selPen.Freeze();
            var handlePen = new Pen(_accentBrush, Math.Max(1.0, 1.2 * scale));
            handlePen.Freeze();
            double hs = Math.Max(7.0, 5.0 * scale);

            if (a.Kind == AnnotationKind.Number)
            {
                double radius = NumberRadius(a);
                var ringPen = new Pen(_accentBrush, Math.Max(1.2, 1.5 * scale));
                ringPen.Freeze();
                dc.DrawEllipse(null, ringPen, a.Start, radius + 2.5 * scale, radius + 2.5 * scale);
                var lr = GetNumberLabelRect(a);
                if (lr.Width > 0 && lr.Height > 0)
                    dc.DrawRoundedRectangle(null, selPen, InflateRect(lr, 1.5 * scale), 4 * scale, 4 * scale);
                if (!string.IsNullOrWhiteSpace(a.Label))
                {
                    var hp = a.End;
                    dc.DrawRoundedRectangle(_whiteBrush, handlePen, new Rect(hp.X - hs / 2, hp.Y - hs / 2, hs, hs), 1.5 * scale, 1.5 * scale);
                }
                return;
            }

            var b = GetAnnotationBounds(a);
            if (b.Width <= 0 && b.Height <= 0) return;
            if (a.Kind != AnnotationKind.Line && a.Kind != AnnotationKind.Arrow)
                dc.DrawRectangle(null, selPen, InflateRect(b, 1.5 * scale));
            foreach (var pt in AnnotationHandlePoints(a))
            {
                var r = new Rect(pt.X - hs / 2, pt.Y - hs / 2, hs, hs);
                dc.DrawRoundedRectangle(_whiteBrush, handlePen, r, 1.5 * scale, 1.5 * scale);
            }
        }

        void DrawSelectionChrome(DrawingContext dc)
        {
            double scale = LiveDpiScale;
            var borderPen = new Pen(_accentBrush, Math.Max(1.2, 1.6 * scale));
            borderPen.Freeze();
            dc.DrawRectangle(null, borderPen, _selection);

            bool showHandles = _tool == ToolKind.Select && !_textEditing && !_numberLabelEditing && _selectedAnnotation == null && _drag != DragKind.Draw && !_editMode;
            if (showHandles)
            {
                double hs = Math.Max(7.0, 5.0 * scale);
                var handlePen = new Pen(_accentBrush, Math.Max(1.0, 1.2 * scale));
                handlePen.Freeze();
                foreach (var pt in HandlePoints())
                {
                    var r = new Rect(pt.X - hs / 2, pt.Y - hs / 2, hs, hs);
                    dc.DrawRoundedRectangle(_whiteBrush, handlePen, r, 1.5 * scale, 1.5 * scale);
                }
            }

            string label = $"{Math.Max(1, (int)Math.Round(_selection.Width))} × {Math.Max(1, (int)Math.Round(_selection.Height))}";
            var ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                Math.Max(9, 13 * scale), _whiteBrush, 1.0);
            double padX = 8 * scale, padY = 4 * scale;
            double lw = ft.Width + padX * 2, lh = ft.Height + padY * 2;
            double lx = Math.Clamp(_selection.Left, 4, Math.Max(4, _vw - lw - 4));
            double ly = _selection.Top - lh - 7 * scale;
            if (ly < 4) ly = Math.Min(_vh - lh - 4, _selection.Top + 8 * scale);
            dc.DrawRoundedRectangle(_labelBgBrush, null, new Rect(lx, ly, lw, lh), 5 * scale, 5 * scale);
            dc.DrawText(ft, new Point(lx + padX, ly + padY));
        }

        BitmapSource ComposeSelectionBase()
        {
            if (_editMode && EditSource != null) return EditSource;
            int x = (int)Math.Round(_selection.X), y = (int)Math.Round(_selection.Y);
            int r = (int)Math.Round(_selection.Right), b = (int)Math.Round(_selection.Bottom);
            x = Math.Clamp(x, 0, _vw - 1); y = Math.Clamp(y, 0, _vh - 1);
            r = Math.Clamp(r, x + 1, _vw); b = Math.Clamp(b, y + 1, _vh);
            int w = r - x, h = b - y;
            var cropped = new CroppedBitmap(_frame.Image, new Int32Rect(x, y, w, h));
            cropped.Freeze();
            return cropped;
        }

        BitmapSource ComposeEditSelection()
        {
            var src = EditSource;
            int w = Math.Max(1, src.PixelWidth), h = Math.Max(1, src.PixelHeight);
            double s = _editScale > 0.01 ? _editScale : 1.0;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(src, new Rect(0, 0, w, h));
                if (_annotations.Count > 0)
                {
                    var tg = new TransformGroup();
                    tg.Children.Add(new ScaleTransform(1.0 / s, 1.0 / s));
                    tg.Children.Add(new TranslateTransform(-_selection.X / s, -_selection.Y / s));
                    tg.Freeze();
                    dc.PushTransform(tg);
                    foreach (var a in _annotations) DrawAnnotation(dc, a);
                    dc.Pop();
                }
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            _log?.Info($"Screenshot composed (edit): image=({w},{h}) displayScale={s:F2} annotations={_annotations.Count}");
            return rtb;
        }

        BitmapSource ComposeSelection()
        {
            if (_editMode && EditSource != null) return ComposeEditSelection();
            int x = (int)Math.Round(_selection.X), y = (int)Math.Round(_selection.Y);
            int r = (int)Math.Round(_selection.Right), b = (int)Math.Round(_selection.Bottom);
            x = Math.Clamp(x, 0, _vw - 1); y = Math.Clamp(y, 0, _vh - 1);
            r = Math.Clamp(r, x + 1, _vw); b = Math.Clamp(b, y + 1, _vh);
            int w = r - x, h = b - y;
            var cropped = new CroppedBitmap(_frame.Image, new Int32Rect(x, y, w, h));
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(cropped, new Rect(0, 0, w, h));
                dc.PushTransform(new TranslateTransform(-x, -y));
                foreach (var a in _annotations) DrawAnnotation(dc, a);
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            _log?.Info($"Screenshot composed: selection=({x},{y},{w},{h}) annotations={_annotations.Count}");
            return rtb;
        }

        protected override void OnClosed(EventArgs e)
        {
            _countdownTimer?.Stop();
            try { Mouse.Capture(null); } catch { }
            try { _hoverCts?.Cancel(); _hoverCts?.Dispose(); } catch { }
            _hoverCts = null;
            base.OnClosed(e);
        }
    }
}
