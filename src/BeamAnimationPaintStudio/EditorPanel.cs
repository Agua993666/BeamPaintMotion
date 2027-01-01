using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Path = System.IO.Path;

namespace Baps;

public class EditorPanel : UserControl
{
    private readonly MainWindow _main;
    private Project _p;

    private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
    private static readonly string[] VideoExts = { ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv" };
    // Canvas
    private sealed class StageCanvas : Canvas
    {
        public void SetPointerCursor(InputCursor cursor) => ProtectedCursor = cursor;
        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    }

    // 画布工作区：接收围栏外（舞台外）的指针事件，同时承载光标样式。
    private sealed class CanvasSurface : Grid
    {
        public void SetPointerCursor(InputCursor cursor) => ProtectedCursor = cursor;
    }

    private readonly InputCursor _arrowCursor = InputSystemCursor.Create(InputSystemCursorShape.Arrow);
    private readonly InputCursor _resizeCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeNorthwestSoutheast);
    private readonly StageCanvas _stage = new()
    {
        Background = new SolidColorBrush(Colors.Transparent),
        IsTabStop = true,
        AllowDrop = true,
    };
    private double _stageW = 640;
    private double _stageH = 480;
    private readonly Dictionary<string, LayerVisual> _layerVisuals = new();
    private ScrollViewer _canvasScroll = null!;
    private CanvasSurface _canvasSurface = null!;
    private Border _hScrollTrack = null!, _vScrollTrack = null!;
    private Border _hScrollThumb = null!, _vScrollThumb = null!;
    private static readonly Brush ScrollTrackBrush = UiKit.Brush("#3F4550");
    private static readonly Brush ScrollThumbBrush = UiKit.Brush("#A7AFBC");
    private bool _hScrollDragging, _vScrollDragging;
    private double _hScrollDragStart, _vScrollDragStart, _hScrollDragOffset, _vScrollDragOffset;
    private Rectangle _bgRect;
    private Image _uvImage;
    private double _scale = 1.0;
    private bool _fitMode = true;
    private TextBlock _zoomLabel = null!;
    private readonly Dictionary<string, LayerMedia> _medias = new();

    // Symmetry (per-layer property; the line is only shown while a mapped layer is being moved)
    private readonly ComboBox _symModeCombo = UiKit.Combo();
    private readonly ComboBox _symAxisCombo = UiKit.Combo();
    private readonly TextBox _symPosBox = UiKit.Input("50");
    private Grid _symAxisRow = null!, _symPosRow = null!;
    private readonly List<SymmetryVisual> _symVisuals = new();
    private Line _symLine;
    private Layer _symLineLayer;
    private bool _symLineDrag;
    private DispatcherTimer _symLineTimer;

    // Right panel
    private readonly ListBox _layerList = new() { Height = 170, FontSize = 12, CornerRadius = new CornerRadius(8), Padding = new Thickness(0) };
    private readonly StackPanel _propsPanel = new();
    private readonly TextBox _name = UiKit.Input("");
    private readonly TextBox _x = UiKit.Input();
    private readonly TextBox _y = UiKit.Input();
    private readonly TextBox _w = UiKit.Input();
    private readonly TextBox _h = UiKit.Input();
    private readonly TextBox _start = UiKit.Input();
    private readonly TextBox _length = UiKit.Input();
    private readonly TextBox _trim = UiKit.Input();
    private readonly TextBox _speed = UiKit.Input();
    private readonly TextBox _opacity = UiKit.Input();
    private readonly CheckBox _chkVisible = new() { Content = L.T("可见"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly CheckBox _chkLocked = new() { Content = L.T("锁定"), VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _chkEmissive = new() { Content = L.T("动态发光"), VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _emissiveBrightness = new() { Minimum = 1, Maximum = 100, StepFrequency = 1, Value = 100, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _emissiveBrightnessText = UiKit.Text("100%", 12, false, UiKit.Muted);
    private Grid _emissiveBrightnessRow = null!;
    private readonly TextBox _rotation = UiKit.Input();
    private readonly CheckBox _chkFlipH = new() { Content = L.T("水平镜像"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly CheckBox _chkFlipV = new() { Content = L.T("垂直镜像"), VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _loopCombo = UiKit.Combo();
    private readonly DispatcherTimer _brightnessApplyTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private bool _brightnessPending;

    // Playback / preview
    private DispatcherTimer _playTimer = null!;
    private readonly Stopwatch _playClock = new();
    private double _playLast;
    private bool _playing;
    private double _currentTime;
    private Slider _timeSlider = null!;
    private TextBlock _timeText = null!;
    private Button _playBtn = null!;
    private bool _seekSync;

    // Timeline
    private readonly StackPanel _tlRows = new();
    private readonly TextBox _tlDurationBox = UiKit.Input("", 60);
    private double _tlWidth = 460;
    private ScrollViewer _tlScroll = null!;
    private double _tlTotal = 1;
    private enum TimelineDragMode { None, Move, TrimStart, ResizeEnd }
    private Canvas _tlRow = null!;
    private Layer _tlLayer;
    private Border _tlFullBar, _tlBar;
    private Border _tlStartHandle, _tlEndHandle;
    private TimelineDragMode _tlMode;
    private double _tlGrab;
    private double _tlEndFixed;
    private double _tlInitStart, _tlInitLength, _tlInitTrim, _tlInitBase, _tlInitSpeed;
    private bool _tlPushed;
    private readonly Dictionary<Layer, (Canvas Canvas, Border FullBar, Border Bar, Border StartHandle, Border EndHandle)> _tlParts = new();
    private readonly List<(Canvas Canvas, Rectangle Line)> _playheadMarkers = new();

    // History
    private sealed class Snapshot
    {
        public string Json = "";
    }
    private readonly List<Snapshot> _undoList = new();
    private readonly List<Snapshot> _redoList = new();
    private readonly JsonSerializerOptions _jsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    private Button _undoBtn = null!, _redoBtn = null!;
    private bool _syncing;
    private Grid _root = null!;
    private ColumnDefinition _rightCol = null!;

    // State
    private Layer _selected;
    private Layer _dragLayer;
    private DragMode _dragMode = DragMode.None;
    private Point _dragStart;
    private double _dragInitX, _dragInitY, _dragInitW, _dragInitH;
    private bool _dragPushed;
    private bool _panning;
    private Point _panStartViewport;
    private double _panStartH, _panStartV;

    // 舞台四周留出可滚动的空白工作区：既能点击落在舞台外的手柄，
    // 也让鼠标中键和光标中心缩放有可平移的空间。
    private const double CanvasWorkspacePadding = 400;

    private enum DragMode { None, Move, Resize }

    private const int FrameCacheCapacity = 32;

    private sealed class LayerMedia
    {
        public bool Animated;
        public bool IsVideo;
        public string SourcePath = "";
        public string[] VideoFrames;
        public bool Loading;
        public bool Failed;
        public double SourceDuration;
        public ImageSource StaticImage;
        public bool StaticLoaded;
        public ImageSource PosterImage;
        public bool PosterLoaded;
        // 已解码的预览帧缓存（按帧序号，LRU 淘汰），避免换帧时用未解码 BitmapImage 造成闪烁。
        public readonly Dictionary<int, ImageSource> FrameCache = new();
        public readonly LinkedList<int> FrameOrder = new();
        public readonly HashSet<int> FrameLoading = new();
    }

    private sealed class SymmetryVisual
    {
        public Layer Source;
        public Layer Mirrored;
        public LayerVisual Visual;
    }

    private sealed class LayerVisual
    {
        public Grid Root;
        public Image Img;
        public Image ImgBack;
        public int ImgGen;
        public TextBlock Placeholder;
        public Border Frame;
        public Border Handle;
        public LayerMedia Media;
        public ScaleTransform Scale;
        public RotateTransform Rotate;
        public RectangleGeometry Clip;
        public string LastKey = "";
    }

    public EditorPanel(MainWindow main)
    {
        _main = main;
        AutomationProperties.SetAutomationId(_stage, "EditorStage");
        _p = AppState.Project;
        if (_p == null)
        {
            Content = UiKit.Hint(L.T("没有打开的工程。"));
            return;
        }
        _p.Layers ??= new List<Layer>();
        _p.Export ??= new ExportSettings();
        AppState.Project = _p;

        _playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _playTimer.Tick += OnPlayTick;
        _brightnessApplyTimer.Tick += (_, __) =>
        {
            _brightnessApplyTimer.Stop();
            _brightnessPending = false;
            ApplyPropertyFieldsQuiet();
        };
        BuildUi();
        RebuildAll();
        if (_selected == null && _p.Layers.Count > 0)
        {
            var initial = _p.Layers.LastOrDefault(x => x.Visible) ?? _p.Layers[_p.Layers.Count - 1];
            SelectLayer(initial);
        }
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_main != null) _main.ShellRoot.PreviewKeyDown += OnWindowKey;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_fitMode)
            {
                UpdateStageLayout();
                CenterCanvasView();
            }
            UpdateTimelineWidth();
        });
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_main != null && _main.ShellRoot != null) _main.ShellRoot.PreviewKeyDown -= OnWindowKey;
        FlushPendingBrightnessOnLeave();
        _brightnessApplyTimer.Stop();
        PausePlayback();
    }

    private void FlushPendingBrightnessOnLeave()
    {
        if (!_brightnessPending) return;
        _brightnessPending = false;
        _brightnessApplyTimer.Stop();
        if (_syncing || _selected == null) return;
        if (_selected.Emissive)
            _selected.EmissiveBrightness = Layer.NormalizeEmissiveBrightness(_emissiveBrightness.Value / 100.0);
    }

    private bool IsPropertyBox(TextBox tb) =>
        ReferenceEquals(tb, _name) || ReferenceEquals(tb, _x) || ReferenceEquals(tb, _y) ||
        ReferenceEquals(tb, _w) || ReferenceEquals(tb, _h) || ReferenceEquals(tb, _start) ||
        ReferenceEquals(tb, _length) || ReferenceEquals(tb, _trim) || ReferenceEquals(tb, _speed) ||
        ReferenceEquals(tb, _opacity) || ReferenceEquals(tb, _rotation) || ReferenceEquals(tb, _symPosBox);

    private void OnWindowKey(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = UiKit.CtrlDown;
        bool shift = UiKit.ShiftDown;
        bool alt = UiKit.AltDown;
        var focused = FocusManager.GetFocusedElement(XamlRoot);
        bool inText = focused is TextBox;
        bool inCombo = focused is ComboBox;
        bool onStage = ReferenceEquals(focused, _stage);

        if (e.Key == VirtualKey.Enter && focused is TextBox tb && !ctrl && !alt)
        {
            if (ReferenceEquals(tb, _tlDurationBox))
            {
                OnApplyTimeline();
                _stage.Focus(FocusState.Programmatic);
                e.Handled = true;
                return;
            }
            if (IsPropertyBox(tb))
            {
                OnApplyFields();
                if (_selected != null) _stage.Focus(FocusState.Programmatic);
                e.Handled = true;
                return;
            }
        }

        if (ctrl && e.Key == VirtualKey.S)
        {
            OnSave();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == VirtualKey.Z && !inText)
        {
            if (shift) OnRedo(); else OnUndo();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == VirtualKey.Y && !inText)
        {
            OnRedo();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == VirtualKey.D && !inText)
        {
            OnDuplicateLayer();
            e.Handled = true;
            return;
        }
        if (e.Key == VirtualKey.Delete && !inText && !inCombo)
        {
            OnRemoveLayer();
            e.Handled = true;
            return;
        }
        if (e.Key == VirtualKey.Escape)
        {
            if (_playing)
            {
                PausePlayback();
                e.Handled = true;
            }
            return;
        }
        if (ctrl && !alt)
        {
            if (e.Key == VirtualKey.E && !inText && !inCombo)
            {
                OnExport();
                e.Handled = true;
                return;
            }
            if ((e.Key == VirtualKey.Left || e.Key == VirtualKey.Right) && !inText && !inCombo)
            {
                StepFrame(e.Key == VirtualKey.Right ? 1 : -1);
                e.Handled = true;
                return;
            }
            if ((e.Key == VirtualKey.Up || e.Key == VirtualKey.Down) && !inText && !inCombo)
            {
                OnMoveLayer(e.Key == VirtualKey.Up ? 1 : -1);
                e.Handled = true;
                return;
            }
            if (e.Key == (VirtualKey)187 || e.Key == VirtualKey.Add)
            {
                ZoomBy(1.25);
                e.Handled = true;
                return;
            }
            if (e.Key == (VirtualKey)189 || e.Key == VirtualKey.Subtract)
            {
                ZoomBy(1 / 1.25);
                e.Handled = true;
                return;
            }
            if (e.Key == VirtualKey.Number0 || e.Key == VirtualKey.NumberPad0)
            {
                SetFitMode();
                e.Handled = true;
                return;
            }
            if (e.Key == VirtualKey.Number1 || e.Key == VirtualKey.NumberPad1)
            {
                _fitMode = false;
                _scale = 1.0;
                UpdateStageLayout();
                e.Handled = true;
                return;
            }
        }
        if (e.Key == VirtualKey.Space && !ctrl && !alt)
        {
            // Space is the global play/pause key throughout the editor: it also works
            // while a numeric property box or a combo box still has keyboard focus
            // (for example right after choosing a symmetry mode), and while Shift is
            // held from resizing. Only the layer-name box keeps Space for typing.
            bool typingName = inText && ReferenceEquals(focused, _name);
            if (!typingName)
            {
                OnPlayPause();
                e.Handled = true;
                return;
            }
        }
        if (onStage && !ctrl && !alt)
        {
            if (e.Key == VirtualKey.Left || e.Key == VirtualKey.Right || e.Key == VirtualKey.Up || e.Key == VirtualKey.Down)
            {
                double step = shift ? 0.001 : 0.01;
                if (e.Key == VirtualKey.Left) NudgeSelectedLayer(-step, 0);
                else if (e.Key == VirtualKey.Right) NudgeSelectedLayer(step, 0);
                else if (e.Key == VirtualKey.Up) NudgeSelectedLayer(0, -step);
                else NudgeSelectedLayer(0, step);
                e.Handled = true;
                return;
            }
            if (shift) return;
            if (e.Key == VirtualKey.Home)
            {
                SetCurrentTime(0);
                e.Handled = true;
                return;
            }
            if (e.Key == VirtualKey.End)
            {
                SetCurrentTime(Math.Max(0.05, Timing.Total(_p)));
                e.Handled = true;
                return;
            }
        }
    }

    private void NudgeSelectedLayer(double dx, double dy)
    {
        if (_selected == null || _selected.Locked) return;
        var l = _selected;
        double nx = l.X + dx;
        double ny = l.Y + dy;
        if (Math.Abs(nx - l.X) < 1e-9 && Math.Abs(ny - l.Y) < 1e-9) return;
        PushHistory();
        l.X = nx;
        l.Y = ny;
        UpdateLayerVisual(l);
        RefreshGeometryFields();
        ShowSymmetryLine(l, false);
        SetStatus(L.T("已微调图层位置。"));
    }

    // ---------------------------------------------------------------- UI

    private void BuildUi()
    {
        // Top toolbar：两行共用网格列，缩放控件与“导入素材…”左对齐、“适应窗口”与“保存”左对齐
        Button ToolBtn(string label, Symbol icon, Action act, string tip = null, bool primary = false)
        {
            var b = UiKit.ToolButton(label, icon, act, tip, primary);
            b.Margin = new Thickness(0);
            return b;
        }
        _undoBtn = ToolBtn(L.T("撤销"), Symbol.Undo, OnUndo, "Ctrl+Z");
        _undoBtn.IsEnabled = false;
        _redoBtn = ToolBtn(L.T("重做"), Symbol.Redo, OnRedo, "Ctrl+Y / Ctrl+Shift+Z");
        _redoBtn.IsEnabled = false;

        var toolbarGrid = new Grid { ColumnSpacing = 2, RowSpacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 5; i++) toolbarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        toolbarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void Place(FrameworkElement el, int col, int row)
        {
            Grid.SetColumn(el, col);
            Grid.SetRow(el, row);
            toolbarGrid.Children.Add(el);
        }
        Place(ToolBtn(L.T("导入素材…"), Symbol.Add, OnImport, null, true), 0, 0);
        Place(ToolBtn(L.T("保存"), Symbol.Save, OnSave, "Ctrl+S"), 1, 0);
        Place(_undoBtn, 2, 0);
        Place(_redoBtn, 3, 0);
        Place(ToolBtn(L.T("快捷键…"), Symbol.Help, () => _main.ShowShortcuts(), "F1"), 4, 0);

        // Canvas zoom row（去掉“缩放”文字，只保留 − / 百分比 / + / 适应窗口）
        Button ZoomBtn(string text, Action act)
        {
            var b = UiKit.Btn(text, false, act);
            b.Padding = new Thickness(8, 2, 8, 2);
            b.MinHeight = 26;
            b.FontSize = 12;
            b.Margin = new Thickness(0);
            return b;
        }
        var zoomGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
        };
        zoomGroup.Children.Add(ZoomBtn("−", () => ZoomBy(1 / 1.25)));
        _zoomLabel = UiKit.Text("100%", 12, false, UiKit.Muted);
        _zoomLabel.VerticalAlignment = VerticalAlignment.Center;
        _zoomLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _zoomLabel.MinWidth = 44;
        _zoomLabel.TextAlignment = TextAlignment.Center;
        zoomGroup.Children.Add(_zoomLabel);
        zoomGroup.Children.Add(ZoomBtn("+", () => ZoomBy(1.25)));
        Place(zoomGroup, 0, 1);
        var fitBtn = ZoomBtn(L.T("适应窗口"), SetFitMode);
        fitBtn.VerticalAlignment = VerticalAlignment.Center;
        UiKit.Tip(fitBtn, "Ctrl+0");
        Place(fitBtn, 1, 1);

        // Canvas host：事件挂在工作区而不是舞台本身，这样拖出舞台外的手柄仍能被点中。
        _stage.DragOver += (_, e) =>
        {
            e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;
            e.Handled = true;
        };
        _stage.Drop += OnFileDrop;

        var canvasGrid = new CanvasSurface
        {
            Background = UiKit.CanvasHostBg,
            Padding = new Thickness(CanvasWorkspacePadding),
        };
        _canvasSurface = canvasGrid;
        canvasGrid.Children.Add(_stage);
        _stage.HorizontalAlignment = HorizontalAlignment.Center;
        _stage.VerticalAlignment = VerticalAlignment.Center;
        canvasGrid.PointerEntered += (_, e) => UpdateStageCursor(e.GetCurrentPoint(_stage).Position);
        canvasGrid.PointerPressed += OnStageMouseDown;
        canvasGrid.PointerMoved += OnStageMouseMove;
        canvasGrid.PointerReleased += OnStageMouseUp;
        canvasGrid.PointerCanceled += (_, __) => EndCanvasGesture();
        canvasGrid.PointerExited += (_, __) =>
        {
            if (_dragLayer == null && !_panning) SetCanvasCursor(_arrowCursor);
        };
        canvasGrid.PointerCaptureLost += (_, __) => EndCanvasGesture();
        _canvasScroll = new ScrollViewer
        {
            Background = UiKit.CanvasHostBg,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Content = canvasGrid,
            IsTabStop = false,
        };
        _canvasScroll.SizeChanged += (_, __) =>
        {
            double vw = _canvasScroll.ActualWidth - 8;
            double vh = _canvasScroll.ActualHeight - 8;
            canvasGrid.MinWidth = Math.Max(0, vw);
            canvasGrid.MinHeight = Math.Max(0, vh);
            double padW = Math.Max(CanvasWorkspacePadding, _canvasScroll.ActualWidth / 2);
            double padH = Math.Max(CanvasWorkspacePadding, _canvasScroll.ActualHeight / 2);
            if (Math.Abs(canvasGrid.Padding.Left - padW) > 0.5 || Math.Abs(canvasGrid.Padding.Top - padH) > 0.5)
                canvasGrid.Padding = new Thickness(padW, padH, padW, padH);
            if (_fitMode) UpdateStageLayout();
            if (_fitMode) CenterCanvasViewDeferred();
            SyncCanvasScrollBars();
        };
        _canvasScroll.ViewChanged += (_, __) => SyncCanvasScrollBars();
        canvasGrid.SizeChanged += (_, __) => SyncCanvasScrollBars();
        // 滚轮在画布上只用于 Ctrl+缩放：在内容层拦截，避免 ScrollViewer 把滚轮当成垂直滚动。
        canvasGrid.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler(OnCanvasWheel), true);

        _hScrollTrack = MakeScrollTrack(true);
        _vScrollTrack = MakeScrollTrack(false);
        var canvasView = new Grid();
        canvasView.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        canvasView.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        canvasView.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        canvasView.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        canvasView.Children.Add(_canvasScroll);
        Grid.SetRow(_hScrollTrack, 1);
        Grid.SetColumn(_hScrollTrack, 0);
        canvasView.Children.Add(_hScrollTrack);
        Grid.SetRow(_vScrollTrack, 0);
        Grid.SetColumn(_vScrollTrack, 1);
        canvasView.Children.Add(_vScrollTrack);

        var canvasHost = new Border
        {
            Background = UiKit.CanvasHostBg,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8),
            Child = canvasView,
            MinHeight = 140,
            AllowDrop = true,
        };
        canvasHost.DragOver += (_, e) =>
        {
            e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;
            e.Handled = true;
        };
        canvasHost.Drop += OnFileDrop;

        // Timeline（不再显示“时间轴”标题与说明）
        var tlTransport = new WrapPanel { Margin = new Thickness(0, 0, 0, 4), VerticalAlignment = VerticalAlignment.Center };
        Button TransportBtn(string text, Action act)
        {
            var b = UiKit.Btn(text, false, act);
            b.Padding = new Thickness(10, 3, 10, 3);
            b.MinHeight = 28;
            b.FontSize = 12;
            b.Margin = new Thickness(0, 0, 6, 0);
            tlTransport.Children.Add(b);
            return b;
        }
        var prevBtn = TransportBtn(L.T("上一帧"), () => StepFrame(-1));
        UiKit.Tip(prevBtn, "Ctrl+Left");
        _playBtn = TransportBtn(L.T("播放"), OnPlayPause);
        UiKit.Tip(_playBtn, L.T("空格"));
        var nextBtn = TransportBtn(L.T("下一帧"), () => StepFrame(1));
        UiKit.Tip(nextBtn, "Ctrl+Right");

        var tlControls = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var tlTimeLbl = UiKit.Text(L.T("预览时间"), 11, false, UiKit.Muted);
        tlTimeLbl.VerticalAlignment = VerticalAlignment.Center;
        tlControls.Children.Add(tlTimeLbl);
        _timeSlider = new Slider
        {
            Width = 180,
            Minimum = 0,
            Maximum = 5,
            Value = 0,
            StepFrequency = 0.01,
            SmallChange = 0.01,
            LargeChange = 1.0,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0),
        };
        _timeSlider.ValueChanged += OnTimeSliderChanged;
        tlControls.Children.Add(_timeSlider);
        _timeText = UiKit.Text("0.00 / 0.00 s", 11, false, UiKit.Ink);
        _timeText.VerticalAlignment = VerticalAlignment.Center;
        _timeText.Margin = new Thickness(0, 0, 10, 0);
        _timeText.MinWidth = 92;
        tlControls.Children.Add(_timeText);
        var tlDurLbl = UiKit.Text(L.T("总时长(秒)"), 11, false, UiKit.Muted);
        tlDurLbl.VerticalAlignment = VerticalAlignment.Center;
        tlControls.Children.Add(tlDurLbl);
        _tlDurationBox.Margin = new Thickness(4, 0, 4, 0);
        _tlDurationBox.VerticalAlignment = VerticalAlignment.Center;
        _tlDurationBox.Width = 72;
        tlControls.Children.Add(UiKit.Numeric(_tlDurationBox, 0.5, OnApplyTimelineQuiet));
        var applyTl = UiKit.Btn(L.T("应用"), false, OnApplyTimeline);
        applyTl.Margin = new Thickness(0, 0, 0, 0);
        applyTl.Padding = new Thickness(10, 3, 10, 3);
        applyTl.MinHeight = 32;
        applyTl.VerticalAlignment = VerticalAlignment.Center;
        tlControls.Children.Add(applyTl);

        _tlScroll = new ScrollViewer
        {
            MaxHeight = 150,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _tlRows,
        };
        _tlScroll.SizeChanged += (_, __) => UpdateTimelineWidth();
        var timelineCard = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 8, 0, 0),
            Child = new StackPanel { Children = { tlTransport, tlControls, _tlScroll } },
        };

        var topBar = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Child = toolbarGrid,
        };

        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(topBar, 0); leftGrid.Children.Add(topBar);
        Grid.SetRow(canvasHost, 1); leftGrid.Children.Add(canvasHost);
        Grid.SetRow(timelineCard, 2); leftGrid.Children.Add(timelineCard);
        leftGrid.Margin = new Thickness(0, 0, 12, 0);

        // Right panel
        var layersTitle = UiKit.Text(L.T("图层"), 14, true);
        // 列表项选中改用深灰配色（默认是强调色蓝），文字随之变白。
        _layerList.Resources["ListViewItemBackground"] = UiKit.Transparent;
        _layerList.Resources["ListViewItemBackgroundPointerOver"] = UiKit.LayerHoverBg;
        _layerList.Resources["ListViewItemBackgroundPressed"] = UiKit.LayerHoverBg;
        _layerList.Resources["ListViewItemBackgroundSelected"] = UiKit.LayerSelectedBg;
        _layerList.Resources["ListViewItemBackgroundSelectedPointerOver"] = UiKit.LayerSelectedBg;
        _layerList.Resources["ListViewItemBackgroundSelectedPressed"] = UiKit.LayerSelectedBg;
        _layerList.Resources["ListViewItemForegroundSelected"] = UiKit.OnAccent;
        _layerList.SelectionChanged += OnLayerSelectionChanged;
        var listBorder = new Border
        {
            Background = UiKit.LayerBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 8, 0, 8),
            Child = _layerList,
        };

        var orderBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        Button AddListBtn(string text, Action act)
        {
            var b = UiKit.Btn(text, false, act);
            b.Margin = new Thickness(0, 0, 6, 5);
            b.Padding = new Thickness(10, 4, 10, 4);
            b.MinHeight = 28;
            b.FontSize = 12;
            orderBtns.Children.Add(b);
            return b;
        }
        UiKit.Tip(AddListBtn(L.T("上移"), () => OnMoveLayer(1)), "Ctrl+Up");
        UiKit.Tip(AddListBtn(L.T("下移"), () => OnMoveLayer(-1)), "Ctrl+Down");
        UiKit.Tip(AddListBtn(L.T("复制"), OnDuplicateLayer), "Ctrl+D");
        UiKit.Tip(AddListBtn(L.T("移除"), OnRemoveLayer), "Delete");
        AddListBtn(L.T("重新指定素材…"), OnRelocate);

        // Fields：两列配对排布，所有标签列宽一致，输入框左右边垂直对齐
        const double LabelSize = 12;
        double LabelW = L.IsEn ? 84 : 52;
        var propsHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        // 与上方“图层”标题同字号（14 半粗），标题与下方输入区的间距和标题与上方按钮行的间距一致。
        propsHeader.Children.Add(UiKit.Text(L.T("选中图层属性"), 14, true));
        propsHeader.Children.Add(UiKit.HelpIcon(L.T(
            "位置/大小用画布百分比；X/Y 为左上角；旋转角度顺时针为正，镜像按图层中心翻转。\n" +
            "每层长度必须大于 0 秒；工程时间轴上方设置工程总时长。\n" +
            "动画素材可选择循环播放，或播完后停在最后一帧。不透明度为 0–100%。\n" +
            "锁定的图层不能在画布上拖动或缩放。\n" +
            "拖动右下角手柄缩放时按住 Shift 会按素材首次导入时的原始宽高比缩放。")));
        propsHeader.Margin = new Thickness(0, 0, 0, 16);
        _propsPanel.Children.Add(propsHeader);
        FrameworkElement Pair(FrameworkElement a, FrameworkElement b)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2), ColumnSpacing = 8 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(a, 0); g.Children.Add(a);
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return g;
        }
        FrameworkElement NumRow(string label, TextBox box, double step)
            => UiKit.FormRow(label, UiKit.Numeric(box, step, ApplyFromSpin), LabelW, true, LabelSize);
        _propsPanel.Children.Add(UiKit.FormRow(L.T("名称"), _name, LabelW, true, LabelSize));
        _propsPanel.Children.Add(Pair(NumRow(L.T("X (%)"), _x, 0.5), NumRow(L.T("Y (%)"), _y, 0.5)));
        _propsPanel.Children.Add(Pair(NumRow(L.T("宽 (%)"), _w, 0.5), NumRow(L.T("高 (%)"), _h, 0.5)));
        _propsPanel.Children.Add(Pair(NumRow(L.T("开始"), _start, 0.1), NumRow(L.T("长度"), _length, 0.1)));
        _propsPanel.Children.Add(Pair(NumRow(L.T("裁剪"), _trim, 0.1), NumRow(L.T("倍速"), _speed, 0.1)));
        _propsPanel.Children.Add(Pair(NumRow(L.T("不透明度"), _opacity, 1), NumRow(L.T("旋转"), _rotation, 1)));

        var flipRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        flipRow.Children.Add(_chkFlipH);
        flipRow.Children.Add(_chkFlipV);
        _propsPanel.Children.Add(flipRow);
        _chkFlipH.Click += (_, __) => AutoApplyPropertyFields();
        _chkFlipV.Click += (_, __) => AutoApplyPropertyFields();

        _loopCombo.Items.Clear();
        _loopCombo.Items.Add(L.T("循环播放"));
        _loopCombo.Items.Add(L.T("播完停在最后一帧"));
        _loopCombo.SelectedIndex = 0;
        _loopCombo.SelectionChanged += (_, __) => AutoApplyPropertyFields();
        _propsPanel.Children.Add(UiKit.FormRow(L.T("动画播放"), _loopCombo, LabelW, true, LabelSize));

        _symModeCombo.Items.Clear();
        _symModeCombo.Items.Add(L.T("无"));
        _symModeCombo.Items.Add(L.T("映射"));
        _symModeCombo.Items.Add(L.T("克隆"));
        _symModeCombo.SelectedIndex = 0;
        _symAxisCombo.Items.Clear();
        _symAxisCombo.Items.Add(L.T("垂直居中（左右对称）"));
        _symAxisCombo.Items.Add(L.T("水平居中（上下对称）"));
        _symAxisCombo.SelectedIndex = 0;

        _propsPanel.Children.Add(UiKit.FormRow(L.T("对称"), _symModeCombo, LabelW, true, LabelSize,
            UiKit.HelpIcon(L.T("对称：映射时镜像随本体联动，移动/缩放本层时显示对称线，导出时多生成一份镜像；克隆是按当前对称线和位置生成一个独立图层的动作，完成后两层互不关联。"))));
        _symAxisRow = UiKit.FormRow(L.T("对称线"), _symAxisCombo, LabelW, true, LabelSize);
        _symPosRow = UiKit.FormRow(L.T("对称位置"), UiKit.Numeric(_symPosBox, 1, ApplyFromSpin), LabelW, true, LabelSize);
        _symAxisRow.Visibility = Visibility.Collapsed;
        _symPosRow.Visibility = Visibility.Collapsed;
        _propsPanel.Children.Add(_symAxisRow);
        _propsPanel.Children.Add(_symPosRow);
        _symModeCombo.SelectionChanged += (_, __) =>
        {
            if (_syncing) return;
            UpdateSymmetryRows();
            AutoApplyPropertyFields();
        };
        _symAxisCombo.SelectionChanged += (_, __) => AutoApplyPropertyFields();

        var chkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 6) };
        chkRow.Children.Add(_chkVisible);
        chkRow.Children.Add(_chkLocked);
        _propsPanel.Children.Add(chkRow);
        _chkVisible.Click += (_, __) => OnToggleFlag(true);
        _chkLocked.Click += (_, __) => OnToggleFlag(false);

        var glowRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        glowRow.Children.Add(_chkEmissive);
        ToolTipService.SetToolTip(_chkEmissive, L.T("勾选后该图层同时写入基础纹理与发光纹理；发光纹理保留原素材颜色并直接显示，明暗由“发光亮度”调节；未勾选的区域为黑色不发光。"));
        _propsPanel.Children.Add(glowRow);
        _chkEmissive.Click += (_, __) => OnToggleEmissive();

        var brightGrid = new Grid { ColumnSpacing = 8 };
        brightGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        brightGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _emissiveBrightnessText.VerticalAlignment = VerticalAlignment.Center;
        _emissiveBrightnessText.MinWidth = 44;
        _emissiveBrightnessText.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(_emissiveBrightness, 0);
        Grid.SetColumn(_emissiveBrightnessText, 1);
        brightGrid.Children.Add(_emissiveBrightness);
        brightGrid.Children.Add(_emissiveBrightnessText);
        string brightnessTip = L.T("1–100%：100% 保持原素材颜色亮度，数值越低越暗；0 不可用。图层不透明度也会影响发光显示强度。");
        AutomationProperties.SetName(_emissiveBrightness, L.T("发光亮度"));
        ToolTipService.SetToolTip(_emissiveBrightness, brightnessTip);
        _emissiveBrightnessRow = UiKit.FormRow(L.T("发光亮度"), brightGrid, LabelW, true, LabelSize, UiKit.HelpIcon(brightnessTip));
        _emissiveBrightnessRow.Visibility = Visibility.Collapsed;
        _propsPanel.Children.Add(_emissiveBrightnessRow);
        _emissiveBrightness.ValueChanged += (_, __) =>
        {
            if (_syncing) return;
            _emissiveBrightnessText.Text = Fm(_emissiveBrightness.Value) + "%";
            // 拖动过程中先只更新百分比，停下后再统一写回，避免为每一格拖动都生成撤销记录。
            _brightnessPending = true;
            _brightnessApplyTimer.Stop();
            _brightnessApplyTimer.Start();
        };

        foreach (var box in new[] { _name, _x, _y, _w, _h, _start, _length, _trim, _speed, _opacity, _rotation, _symPosBox })
            box.LostFocus += (_, __) => ApplyPropertyFieldsOnBlur();

        var rightPanel = new StackPanel();
        rightPanel.Children.Add(layersTitle);
        rightPanel.Children.Add(listBorder);
        rightPanel.Children.Add(orderBtns);
        rightPanel.Children.Add(_propsPanel);

        var rightScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new Border { Padding = new Thickness(12), Child = rightPanel },
        };
        var rightCard = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Child = rightScroll,
        };

        var root = new Grid();
        _root = root;
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _rightCol = new ColumnDefinition { Width = new GridLength(360) };
        root.ColumnDefinitions.Add(_rightCol);
        Grid.SetColumn(leftGrid, 0); root.Children.Add(leftGrid);
        Grid.SetColumn(rightCard, 1); root.Children.Add(rightCard);
        root.SizeChanged += (_, __) => UpdateResponsiveColumns();

        var header = UiKit.PageHeader(L.T("设计"), L.T("导入素材、调整图层与时间轴，在画布上拖动或缩放图层；右侧可编辑选中图层的属性。"));
        header.Margin = new Thickness(0, UiKit.PageTopPadding, 0, UiKit.PageContentSpacing);

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(header, 0); page.Children.Add(header);
        Grid.SetRow(root, 1); page.Children.Add(root);
        Content = page;
    }

    private void UpdateResponsiveColumns()
    {
        if (_root == null || _rightCol == null) return;
        double w = _root.ActualWidth;
        double target = w < 1000 ? 300 : (w < 1240 ? 330 : 360);
        if (Math.Abs(_rightCol.Width.Value - target) > 0.5) _rightCol.Width = new GridLength(target);
    }

    private void UpdateTimelineWidth()
    {
        if (_tlScroll == null) return;
        double avail = _tlScroll.ActualWidth;
        if (avail < 80) return;
        double target = Math.Max(120, avail - 112 - 24);
        if (Math.Abs(target - _tlWidth) < 6) return;
        _tlWidth = target;
        if (_tlLayer != null) return; // do not rebuild while dragging a timeline bar
        RebuildTimeline();
        UpdatePlayheadUI();
    }

    private async void OnFileDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            e.Handled = true;
            var items = await e.DataView.GetStorageItemsAsync();
            var files = new List<string>();
            foreach (var it in items)
            {
                if (it is Windows.Storage.StorageFile sf && !string.IsNullOrWhiteSpace(sf.Path)) files.Add(sf.Path);
            }
            if (files.Count > 0) _ = ImportFilesAsync(files.ToArray());
        }
        catch { }
    }

    private void OnCanvasWheel(object sender, PointerRoutedEventArgs e)
    {
        // 禁用画布滚轮的默认垂直滚动；Ctrl+滚轮才缩放。
        e.Handled = true;
        if (!UiKit.CtrlDown) return;
        var point = e.GetCurrentPoint(_canvasScroll);
        double delta = point.Properties.MouseWheelDelta;
        var stagePoint = e.GetCurrentPoint(_stage).Position;
        ZoomAt(stagePoint, point.Position, delta > 0 ? 1.1 : 1 / 1.1);
    }

    private void ZoomBy(double factor)
    {
        if (_canvasScroll == null || _stage == null) return;
        // 工具条按钮和快捷键保持“围绕视口中心缩放”。
        var viewportCenter = new Point(_canvasScroll.ActualWidth / 2.0, _canvasScroll.ActualHeight / 2.0);
        var stageOrigin = _stage.TransformToVisual(_canvasScroll).TransformPoint(new Point(0, 0));
        var stagePoint = new Point(viewportCenter.X - stageOrigin.X, viewportCenter.Y - stageOrigin.Y);
        ZoomAt(stagePoint, viewportCenter, factor);
    }

    private void ZoomAt(Point stagePoint, Point viewportPoint, double factor)
    {
        double oldScale = _scale;
        _fitMode = false;
        _scale = Math.Clamp(_scale * factor, 0.05, 5.0);
        if (Math.Abs(_scale - oldScale) < 1e-9) return;
        UpdateStageLayout();
        _canvasScroll.UpdateLayout();
        double ratio = _scale / oldScale;
        var anchorNow = _stage.TransformToVisual(_canvasScroll).TransformPoint(
            new Point(stagePoint.X * ratio, stagePoint.Y * ratio));
        double h = Math.Clamp(_canvasScroll.HorizontalOffset + (anchorNow.X - viewportPoint.X), 0, _canvasScroll.ScrollableWidth);
        double v = Math.Clamp(_canvasScroll.VerticalOffset + (anchorNow.Y - viewportPoint.Y), 0, _canvasScroll.ScrollableHeight);
        _canvasScroll.ChangeView(h, v, null, true);
    }

    private void SetFitMode()
    {
        _fitMode = true;
        UpdateStageLayout();
        CenterCanvasViewDeferred();
    }

    private void SetCanvasCursor(InputCursor cursor)
    {
        _canvasSurface?.SetPointerCursor(cursor);
        _stage?.SetPointerCursor(cursor);
    }

    private void CenterCanvasViewDeferred()
    {
        if (DispatcherQueue == null) return;
        DispatcherQueue.TryEnqueue(() => CenterCanvasView());
    }

    private void CenterCanvasView()
    {
        if (_canvasScroll == null) return;
        _canvasScroll.UpdateLayout();
        double h = _canvasScroll.ScrollableWidth / 2.0;
        double v = _canvasScroll.ScrollableHeight / 2.0;
        _canvasScroll.ChangeView(h, v, null, true);
    }

    // Always-visible, draggable scroll bars for the canvas viewport (WinUI's built-in
    // auto-hide scroll bars are practically invisible with a mouse).
    private Border MakeScrollTrack(bool horizontal)
    {
        var track = new Border
        {
            Background = ScrollTrackBrush,
            CornerRadius = new CornerRadius(7),
            Height = horizontal ? 14 : double.NaN,
            Width = horizontal ? double.NaN : 14,
            Margin = horizontal ? new Thickness(0, 4, 0, 0) : new Thickness(4, 0, 0, 0),
            Visibility = Visibility.Visible,
        };
        var thumb = new Border
        {
            Background = ScrollThumbBrush,
            CornerRadius = new CornerRadius(7),
            HorizontalAlignment = horizontal ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
            VerticalAlignment = horizontal ? VerticalAlignment.Stretch : VerticalAlignment.Top,
        };
        track.Child = thumb;
        track.SizeChanged += (_, __) => SyncCanvasScrollBars();
        if (horizontal) { _hScrollTrack = track; _hScrollThumb = thumb; }
        else { _vScrollTrack = track; _vScrollThumb = thumb; }
        thumb.PointerPressed += (_, e) => BeginScrollDrag(horizontal, e);
        thumb.PointerMoved += (_, e) => MoveScrollDrag(horizontal, e);
        thumb.PointerReleased += (_, e) => EndScrollDrag(horizontal);
        thumb.PointerCaptureLost += (_, e) => EndScrollDrag(horizontal);
        track.PointerPressed += (_, e) => TrackPress(horizontal, e);
        return track;
    }

    private void SyncCanvasScrollBars()
    {
        if (_canvasScroll == null || _hScrollTrack == null || _vScrollTrack == null) return;
        double sw = _canvasScroll.ScrollableWidth;
        double sh = _canvasScroll.ScrollableHeight;
        bool needH = sw > 0.5;
        bool needV = sh > 0.5;
        Brush hBg = needH ? ScrollTrackBrush : UiKit.Transparent;
        Brush vBg = needV ? ScrollTrackBrush : UiKit.Transparent;
        if (!ReferenceEquals(_hScrollTrack.Background, hBg)) _hScrollTrack.Background = hBg;
        if (!ReferenceEquals(_vScrollTrack.Background, vBg)) _vScrollTrack.Background = vBg;
        var hv = needH ? Visibility.Visible : Visibility.Collapsed;
        if (_hScrollThumb.Visibility != hv) _hScrollThumb.Visibility = hv;
        var vv = needV ? Visibility.Visible : Visibility.Collapsed;
        if (_vScrollThumb.Visibility != vv) _vScrollThumb.Visibility = vv;
        if (needH)
        {
            double trackLen = _hScrollTrack.ActualWidth;
            if (trackLen > 0)
            {
                double ratio = _canvasScroll.ViewportWidth / Math.Max(1e-6, _canvasScroll.ViewportWidth + sw);
                double thumbLen = Math.Clamp(Math.Round(trackLen * ratio), Math.Min(24, trackLen), trackLen);
                _hScrollThumb.Width = thumbLen;
                double max = Math.Max(1, trackLen - thumbLen);
                double x = Math.Clamp(_canvasScroll.HorizontalOffset / Math.Max(1e-6, sw) * max, 0, max);
                _hScrollThumb.Margin = new Thickness(x, 0, 0, 0);
            }
        }
        if (needV)
        {
            double trackLen = _vScrollTrack.ActualHeight;
            if (trackLen > 0)
            {
                double ratio = _canvasScroll.ViewportHeight / Math.Max(1e-6, _canvasScroll.ViewportHeight + sh);
                double thumbLen = Math.Clamp(Math.Round(trackLen * ratio), Math.Min(24, trackLen), trackLen);
                _vScrollThumb.Height = thumbLen;
                double max = Math.Max(1, trackLen - thumbLen);
                double y = Math.Clamp(_canvasScroll.VerticalOffset / Math.Max(1e-6, sh) * max, 0, max);
                _vScrollThumb.Margin = new Thickness(0, y, 0, 0);
            }
        }
    }

    private void BeginScrollDrag(bool horizontal, PointerRoutedEventArgs e)
    {
        var track = horizontal ? _hScrollTrack : _vScrollTrack;
        var thumb = horizontal ? _hScrollThumb : _vScrollThumb;
        var pt = e.GetCurrentPoint(track).Position;
        if (horizontal) { _hScrollDragging = true; _hScrollDragStart = pt.X; _hScrollDragOffset = _canvasScroll.HorizontalOffset; }
        else { _vScrollDragging = true; _vScrollDragStart = pt.Y; _vScrollDragOffset = _canvasScroll.VerticalOffset; }
        thumb.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void MoveScrollDrag(bool horizontal, PointerRoutedEventArgs e)
    {
        if (horizontal ? !_hScrollDragging : !_vScrollDragging) return;
        var track = horizontal ? _hScrollTrack : _vScrollTrack;
        var thumb = horizontal ? _hScrollThumb : _vScrollThumb;
        double pos = horizontal ? e.GetCurrentPoint(track).Position.X : e.GetCurrentPoint(track).Position.Y;
        double trackLen = horizontal ? _hScrollTrack.ActualWidth : _vScrollTrack.ActualHeight;
        double thumbLen = horizontal ? _hScrollThumb.ActualWidth : _vScrollThumb.ActualHeight;
        double max = horizontal ? _canvasScroll.ScrollableWidth : _canvasScroll.ScrollableHeight;
        double denom = Math.Max(1, trackLen - thumbLen);
        double delta = (pos - (horizontal ? _hScrollDragStart : _vScrollDragStart)) * max / denom;
        double off = Math.Clamp((horizontal ? _hScrollDragOffset : _vScrollDragOffset) + delta, 0, max);
        if (horizontal) _canvasScroll.ChangeView(off, null, null, true);
        else _canvasScroll.ChangeView(null, off, null, true);
    }

    private void EndScrollDrag(bool horizontal)
    {
        bool was = horizontal ? _hScrollDragging : _vScrollDragging;
        if (horizontal) _hScrollDragging = false;
        else _vScrollDragging = false;
        if (!was) return;
        var thumb = horizontal ? _hScrollThumb : _vScrollThumb;
        if (thumb != null && thumb.PointerCaptures != null && thumb.PointerCaptures.Count > 0)
            thumb.ReleasePointerCaptures();
    }

    private void TrackPress(bool horizontal, PointerRoutedEventArgs e)
    {
        if (_canvasScroll == null) return;
        var track = horizontal ? _hScrollTrack : _vScrollTrack;
        var thumb = horizontal ? _hScrollThumb : _vScrollThumb;
        double len = horizontal ? track.ActualWidth : track.ActualHeight;
        double thumbLen = horizontal ? thumb.ActualWidth : thumb.ActualHeight;
        if (len <= thumbLen + 1) return;
        double pos = horizontal ? e.GetCurrentPoint(track).Position.X : e.GetCurrentPoint(track).Position.Y;
        double ratio = Math.Clamp((pos - thumbLen / 2) / (len - thumbLen), 0, 1);
        double max = horizontal ? _canvasScroll.ScrollableWidth : _canvasScroll.ScrollableHeight;
        double off = ratio * max;
        if (horizontal) _canvasScroll.ChangeView(off, null, null, true);
        else _canvasScroll.ChangeView(null, off, null, true);
        e.Handled = true;
    }

    private void OnTimeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_seekSync || _p == null) return;
        if (_playing) PausePlayback();
        SetCurrentTime(e.NewValue);
    }

    private void OnPlayPause()
    {
        bool timerRunning = _playTimer != null && _playTimer.IsEnabled;
        if (_playing && timerRunning)
        {
            PausePlayback();
            return;
        }
        // Recover from a stale "playing" flag if the timer was stopped unexpectedly,
        // so clicking Play at 0 s can never leave the control stuck.
        if (_playing) _playing = false;
        StartPlayback();
    }

    private void StepFrame(int dir)
    {
        if (_p == null) return;
        if (_playing) PausePlayback();
        double fps = _p.Export != null && _p.Export.Fps > 0 ? _p.Export.Fps : 30;
        fps = Math.Clamp(fps, 1, 240);
        double total = Math.Max(0.05, Timing.Total(_p));
        SetCurrentTime(Clamp(_currentTime + dir / fps, 0, total));
    }

    private void StartPlayback()
    {
        if (_p == null || _playTimer == null) return;
        double total = Math.Max(0.05, Timing.Total(_p));
        if (_currentTime >= total - 0.002) _currentTime = 0;
        _playing = true;
        if (_playBtn != null) _playBtn.Content = L.T("暂停");
        _playLast = 0;
        _playClock.Restart();
        _playTimer.Stop();
        _playTimer.Start();
        SetCurrentTime(_currentTime);
    }

    private void PausePlayback()
    {
        if (!_playing) return;
        _playing = false;
        _playTimer?.Stop();
        _playClock.Stop();
        if (_playBtn != null) _playBtn.Content = L.T("播放");
        ApplyTimeToAll();
    }

    private void OnPlayTick(object sender, object e)
    {
        if (!_playing || _p == null) return;
        double now = _playClock.Elapsed.TotalSeconds;
        double dt = now - _playLast;
        _playLast = now;
        if (dt < 0) dt = 0;
        if (dt > 0.25) dt = 0.25;
        double total = Math.Max(0.05, Timing.Total(_p));
        double t = _currentTime + dt;
        if (t >= total) t = 0;
        SetCurrentTime(t);
    }

    private void SetCurrentTime(double t)
    {
        double total = Math.Max(0.05, Timing.Total(_p));
        _currentTime = Clamp(t, 0, total);
        if (_timeSlider != null)
        {
            _seekSync = true;
            _timeSlider.Minimum = 0;
            _timeSlider.Maximum = total;
            _timeSlider.Value = _currentTime;
            _seekSync = false;
        }
        UpdateTimeText(total);
        ApplyTimeToAll();
    }

    private void UpdateTimeText(double total)
    {
        if (_timeText != null)
            _timeText.Text = _currentTime.ToString("0.00", CultureInfo.InvariantCulture) + " / " +
                             total.ToString("0.00", CultureInfo.InvariantCulture) + " s";
    }

    private void SyncTimeUi()
    {
        double total = Math.Max(0.05, Timing.Total(_p));
        if (_currentTime > total) _currentTime = total;
        if (_currentTime < 0) _currentTime = 0;
        if (_timeSlider != null)
        {
            _seekSync = true;
            _timeSlider.Minimum = 0;
            _timeSlider.Maximum = total;
            _timeSlider.Value = _currentTime;
            _seekSync = false;
        }
        UpdateTimeText(total);
    }

    private void UpdatePlayheadUI()
    {
        if (_p == null) return;
        double total = Math.Max(0.05, Timing.Total(_p));
        double x = Clamp(_currentTime / total, 0, 1) * _tlWidth;
        foreach (var (_, line) in _playheadMarkers)
            Canvas.SetLeft(line, Math.Clamp(x - 1, 0, _tlWidth - 2));
    }

    private void ComputeStageSize()
    {
        if (_p == null) return;
        double cw = Math.Max(1, _p.CanvasWidth), ch = Math.Max(1, _p.CanvasHeight);
        if (_fitMode)
        {
            double availW = _canvasScroll != null && _canvasScroll.ActualWidth > 80 ? _canvasScroll.ActualWidth - 28 : 700;
            double availH = _canvasScroll != null && _canvasScroll.ActualHeight > 60 ? _canvasScroll.ActualHeight - 28 : 440;
            double fit = Math.Min(Math.Max(80, availW) / cw, Math.Max(60, availH) / ch);
            _scale = Math.Clamp(fit, 0.02, 4.0);
        }
        else _scale = Math.Clamp(_scale, 0.05, 5.0);
        _stageW = Math.Max(16, Math.Round(cw * _scale));
        _stageH = Math.Max(16, Math.Round(ch * _scale));
        _stage.Width = _stageW;
        _stage.Height = _stageH;
        if (_zoomLabel != null) _zoomLabel.Text = (_scale * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
    }

    private void UpdateStageLayout()
    {
        if (_p == null) return;
        ComputeStageSize();
        if (_bgRect != null)
        {
            _bgRect.Width = _stageW;
            _bgRect.Height = _stageH;
        }
        if (_uvImage != null)
        {
            _uvImage.Width = _stageW;
            _uvImage.Height = _stageH;
        }
        foreach (var l in _p.Layers) UpdateLayerVisual(l);
        UpdateSymmetryLineGeometry();
        ApplyTimeToAll();
        if (DispatcherQueue != null) DispatcherQueue.TryEnqueue(() => SyncCanvasScrollBars());
    }

    private static bool IsVideoExt(string ext) => VideoExts.Contains(ext ?? "", StringComparer.OrdinalIgnoreCase);
    private static bool IsImageExt(string ext) => ImageExts.Contains(ext ?? "", StringComparer.OrdinalIgnoreCase);

    /// <summary>读取源素材的原始像素宽高比，用于给旧工程补齐当时没有保存的 SourceAspect。</summary>
    private static double ReadSourceAspectFromFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return 0;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        int w = 0, h = 0;
        if (ext == ".gif" || IsVideoExt(ext))
        {
            if (!FfmpegService.Probe(path, out _, out w, out h)) return 0;
        }
        else if (IsImageExt(ext))
        {
            if (!MediaUtil.TryGetImageSize(path, out w, out h)) return 0;
        }
        return w > 0 && h > 0 ? w / (double)h : 0;
    }

    private static string Fm(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static double Clamp(double v, double lo, double hi) => Math.Clamp(v, lo, hi);

    // ---------------------------------------------------------------- Rendering

    private void RebuildAll()
    {
        if (_selected != null && !_p.Layers.Contains(_selected))
            _selected = null;
        double total = Math.Max(0.05, Timing.Total(_p));
        if (_currentTime < 0) _currentTime = 0;
        if (_currentTime > total) _currentTime = total;
        RebuildCanvas();
        RebuildLayersList();
        RefreshFields();
        RebuildTimeline();
        RefreshHistoryButtons();
        SyncTimeUi();
        UpdatePlayheadUI();
    }

    private void RebuildCanvas()
    {
        ComputeStageSize();
        _stage.Children.Clear();
        _layerVisuals.Clear();
        _symVisuals.Clear();
        _symLineTimer?.Stop();
        _symLine = null;
        _symLineLayer = null;
        _symLineDrag = false;

        _bgRect = new Rectangle { Width = _stageW, Height = _stageH, Fill = new SolidColorBrush(Colors.Black), IsHitTestVisible = false };
        Canvas.SetLeft(_bgRect, 0); Canvas.SetTop(_bgRect, 0);
        _stage.Children.Add(_bgRect);

        _uvImage = null;
        string uvPath = Path.Combine(AppState.ProjectDir, _p.UvFile ?? "");
        if (File.Exists(uvPath))
        {
            var bmp = MediaUtil.LoadImage(uvPath);
            if (bmp != null)
            {
                _uvImage = new Image { Source = bmp, Width = _stageW, Height = _stageH, Stretch = Stretch.Fill, IsHitTestVisible = false };
                Canvas.SetLeft(_uvImage, 0); Canvas.SetTop(_uvImage, 0);
                _stage.Children.Add(_uvImage);
            }
        }

        var live = new HashSet<string>(_p.Layers.Select(x => x.Id));
        foreach (var key in _medias.Keys.ToList())
            if (!live.Contains(key)) _medias.Remove(key);

        foreach (var l in _p.Layers)
        {
            AddLayerVisual(l);
            AddSymmetryVisualIfNeeded(l);
        }
        ApplyTimeToAll();
    }

    private void AddLayerVisual(Layer l)
    {
        if (l == null) return;
        var visual = CreateLayerVisual(l);
        _layerVisuals[l.Id] = visual;
        UpdateLayerVisual(l);
    }

    private LayerVisual CreateLayerVisual(Layer l)
    {
        if (l == null) return null;
        double initW = Math.Max(2, l.Width * _stageW);
        double initH = Math.Max(2, l.Height * _stageH);
        var clip = new RectangleGeometry { Rect = new Rect(0, 0, initW, initH) };
        var grid = new Grid
        {
            Width = initW,
            Height = initH,
            Opacity = Clamp(l.Opacity, 0, 1),
            Visibility = Visibility.Collapsed,
            Clip = clip,
        };
        Canvas.SetLeft(grid, l.X * _stageW);
        Canvas.SetTop(grid, l.Y * _stageH);

        var img = new Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform { ScaleX = 1, ScaleY = 1 },
        };
        var imgBack = new Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform { ScaleX = 1, ScaleY = 1 },
        };
        grid.Children.Add(imgBack);
        grid.Children.Add(img);

        var ph = MakePlaceholder("");
        ph.Visibility = Visibility.Collapsed;
        img.ImageFailed += (_, __) =>
        {
            ph.Text = L.T("⚠ 素材无法预览");
            ph.Visibility = Visibility.Visible;
            img.Visibility = Visibility.Collapsed;
            imgBack.Visibility = Visibility.Collapsed;
        };
        imgBack.ImageFailed += (_, __) =>
        {
            ph.Text = L.T("⚠ 素材无法预览");
            ph.Visibility = Visibility.Visible;
            img.Visibility = Visibility.Collapsed;
            imgBack.Visibility = Visibility.Collapsed;
        };
        grid.Children.Add(ph);

        var frame = new Border
        {
            BorderBrush = l.Locked ? UiKit.Muted : UiKit.Accent,
            BorderThickness = new Thickness(2),
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        grid.Children.Add(frame);

        var handle = new Border
        {
            Width = 14,
            Height = 14,
            Background = l.Locked ? UiKit.Muted : UiKit.Accent,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        grid.Children.Add(handle);

        var visual = new LayerVisual
        {
            Root = grid,
            Img = img,
            ImgBack = imgBack,
            Clip = clip,
            Placeholder = ph,
            Frame = frame,
            Handle = handle,
            Media = l.Visible ? GetOrCreateMedia(l) : null,
        };
        // Mirroring is applied to the bitmap shown in the preview (see FlipForPreview),
        // not through a negative scale transform. A negative RenderTransform made the
        // video/GIF layers unreliable in the live preview on some systems, so the
        // grid itself stays unmirrored and the handle/resize math stays simple.
        var scale = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
        var rotate = new RotateTransform { Angle = l.Rotation };
        var tg = new TransformGroup();
        tg.Children.Add(scale);
        tg.Children.Add(rotate);
        grid.RenderTransformOrigin = new Point(0.5, 0.5);
        grid.RenderTransform = tg;
        visual.Scale = scale;
        visual.Rotate = rotate;

        _stage.Children.Add(grid);
        return visual;
    }

    private void AddSymmetryVisualIfNeeded(Layer source)
    {
        if (source == null || !SymmetryUtil.IsMapActive(source)) return;
        var mirrored = SymmetryUtil.MirroredLayer(source, keepId: true);
        if (mirrored == null) return;
        var v = CreateLayerVisual(mirrored);
        if (v == null) return;
        ApplyVisualGeometry(mirrored, v);
        _symVisuals.Add(new SymmetryVisual { Source = source, Mirrored = mirrored, Visual = v });
    }

    /// <summary>显示某个映射图层的橙色虚线对称线；移动时持续显示，其余情况短暂显示后隐藏。</summary>
    private void ShowSymmetryLine(Layer layer, bool whileDragging)
    {
        if (layer == null || !SymmetryUtil.IsMapActive(layer))
        {
            HideSymmetryLine();
            return;
        }
        if (_symLine == null)
        {
            _symLine = new Line
            {
                Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xFF, 0x6A, 0x00)),
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 6, 4 },
                IsHitTestVisible = false,
            };
            _stage.Children.Add(_symLine);
        }
        _symLineLayer = layer;
        _symLineDrag = whileDragging;
        UpdateSymmetryLineGeometry();
        if (whileDragging)
        {
            _symLineTimer?.Stop();
        }
        else
        {
            if (_symLineTimer == null)
            {
                _symLineTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
                _symLineTimer.Tick += (_, __) =>
                {
                    _symLineTimer.Stop();
                    if (!_symLineDrag) HideSymmetryLine();
                };
            }
            _symLineTimer.Stop();
            _symLineTimer.Start();
        }
    }

    private void HideSymmetryLine()
    {
        _symLineTimer?.Stop();
        if (_symLine != null && _stage.Children.Contains(_symLine)) _stage.Children.Remove(_symLine);
        _symLine = null;
        _symLineLayer = null;
        _symLineDrag = false;
    }

    private void UpdateSymmetryLineGeometry()
    {
        if (_symLine == null || _symLineLayer == null) return;
        var l = _symLineLayer;
        if (SymmetryUtil.NormalizeAxis(l.SymmetryAxis) == SymmetryUtil.AxisHorizontal)
        {
            double y = SymmetryUtil.NormalizePosition(l.SymmetryPosition) * _stageH;
            _symLine.X1 = 0; _symLine.X2 = _stageW;
            _symLine.Y1 = y; _symLine.Y2 = y;
        }
        else
        {
            double x = SymmetryUtil.NormalizePosition(l.SymmetryPosition) * _stageW;
            _symLine.X1 = x; _symLine.X2 = x;
            _symLine.Y1 = 0; _symLine.Y2 = _stageH;
        }
    }

    private void UpdateMirrorVisualsFor(Layer source)
    {
        if (source == null || _symVisuals.Count == 0) return;
        foreach (var sv in _symVisuals)
        {
            if (!ReferenceEquals(sv.Source, source)) continue;
            var mirrored = SymmetryUtil.MirroredLayer(source, keepId: true);
            if (mirrored == null) continue;
            sv.Mirrored = mirrored;
            ApplyVisualGeometry(mirrored, sv.Visual);
        }
    }

    private void ApplyMirrorVisualsFor(Layer source)
    {
        if (source == null || _symVisuals.Count == 0) return;
        foreach (var sv in _symVisuals)
            if (ReferenceEquals(sv.Source, source)) ApplyVisual(sv.Mirrored, sv.Visual, true);
    }

    private LayerMedia GetOrCreateMedia(Layer l)
    {
        string src = l.SourcePath ?? "";
        if (_medias.TryGetValue(l.Id, out var m) && m.SourcePath == src) return m;
        m = new LayerMedia { SourcePath = src };
        _medias[l.Id] = m;
        if (l.Missing || string.IsNullOrWhiteSpace(src) || !File.Exists(src)) return m;
        string ext = Path.GetExtension(src).ToLowerInvariant();
        if (ext == ".gif" || IsVideoExt(ext))
        {
            m.Animated = true;
            m.IsVideo = true;
            m.SourceDuration = l.BaseDuration;
            EnsureVideoFrames(l, m);
        }
        return m;
    }

    private void EnsureVideoFrames(Layer l, LayerMedia m)
    {
        if (m.IsVideo != true || m.Loading || m.Failed || m.VideoFrames != null) return;
        string dir = Path.Combine(AppState.ProjectDir, "preview_frames", l.Id);
        // 新版透明视频预览使用 PNG 帧，已缓存时可直接复用（不再要求 FFmpeg 可用）。
        // 旧版 JPEG 帧不区分是否丢过透明通道，交给后台重新识别：不透明素材会直接复用 JPEG，
        // 透明 MOV 则会删掉旧 JPEG 并重抽带 alpha 的 PNG。
        var cached = FfmpegService.ListPreviewFrames(dir);
        if (cached.Length > 0 && (cached.Any(f => Path.GetExtension(f).Equals(".png", StringComparison.OrdinalIgnoreCase)) || !FfmpegService.HasFfmpeg))
        {
            m.VideoFrames = cached;
            PrefetchFrames(m, l.Id, 0, cached.Length);
            return;
        }
        m.Loading = true;
        string source = l.SourcePath;
        string id = l.Id;
        Task.Run(() =>
        {
            int count;
            string err;
            bool ok;
            try { ok = FfmpegService.ExtractPreviewFrames(source, dir, out count, out err); }
            catch { ok = false; count = 0; err = ""; }
            DispatcherQueue.TryEnqueue(() =>
            {
                m.Loading = false;
                if (!ok || count <= 0)
                {
                    m.Failed = true;
                    return;
                }
                var frames = FfmpegService.ListPreviewFrames(dir);
                if (frames.Length == 0) { m.Failed = true; return; }
                m.VideoFrames = frames;
                PrefetchFrames(m, id, 0, m.VideoFrames.Length);
                if (_p != null && _p.Layers.Contains(l) && _medias.TryGetValue(id, out var cur) && ReferenceEquals(cur, m))
                {
                    ApplyTimeToLayer(l);
                    ApplyMirrorVisualsFor(l);
                }
            });
        });
    }

    private void InvalidateMedia(Layer l)
    {
        if (l != null) _medias.Remove(l.Id);
    }

    private void ApplyTimeToAll()
    {
        if (_p == null) return;
        foreach (var l in _p.Layers) ApplyTimeToLayer(l);
        foreach (var sv in _symVisuals) ApplyVisual(sv.Mirrored, sv.Visual, true);
        UpdatePlayheadUI();
    }

    private static double LocalSourceTime(Layer l, double local, double mediaDur)
    {
        double speed = l.Speed > 0 ? l.Speed : 1.0;
        double dur = Math.Max(0, mediaDur);
        double trim = Math.Clamp(l.TrimStart, 0, dur);
        double remain = Math.Max(0, dur - trim);
        double naturalOut = remain / speed;
        if (naturalOut <= 1e-9) return trim;
        if (local < 0) local = 0;
        if (l.Loop) local %= naturalOut;
        else local = Math.Min(local, naturalOut - 1e-6);
        return Math.Clamp(trim + local * speed, 0, dur);
    }

    private void SetVisualImage(LayerVisual v, ImageSource img, string key)
    {
        if (v.LastKey != key)
        {
            // Keep the previous frame on screen until the new image has been
            // rendered at least once. Hiding the old image in the same UI frame
            // made every layer flash blank when all layers switched frames.
            var old = v.Img;
            var next = v.ImgBack;
            next.Source = img;
            next.Visibility = Visibility.Visible;
            int gen = ++v.ImgGen;
            v.Img = next;
            v.ImgBack = old;
            v.LastKey = key;
            HideAfterRender(v, old, gen);
        }
        v.Img.Visibility = Visibility.Visible;
        v.Placeholder.Visibility = Visibility.Collapsed;
    }

    private void HideAfterRender(LayerVisual v, Image old, int gen)
    {
        if (old == null) return;
        int frames = 0;
        EventHandler<object> onRender = null;
        DispatcherTimer fallback = null;
        void Unhook()
        {
            if (onRender != null) CompositionTarget.Rendering -= onRender;
            if (fallback != null) fallback.Stop();
        }
        onRender = (_, __) =>
        {
            frames++;
            if (v.ImgGen != gen) { Unhook(); return; }
            if (frames >= 2)
            {
                Unhook();
                old.Visibility = Visibility.Collapsed;
            }
        };
        CompositionTarget.Rendering += onRender;
        fallback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        fallback.Tick += (_, __) =>
        {
            fallback.Stop();
            if (onRender != null) CompositionTarget.Rendering -= onRender;
            if (v.ImgGen == gen) old.Visibility = Visibility.Collapsed;
        };
        fallback.Start();
    }

    private void SetVisualPlaceholder(LayerVisual v, string text)
    {
        string key = "ph:" + text;
        if (v.LastKey != key)
        {
            v.Placeholder.Text = text;
            v.LastKey = key;
        }
        v.ImgGen++;
        v.Placeholder.Visibility = Visibility.Visible;
        v.Img.Visibility = Visibility.Collapsed;
        if (v.ImgBack != null) v.ImgBack.Visibility = Visibility.Collapsed;
    }

    private ImageSource GetPoster(Layer l, LayerMedia m)
    {
        if (!m.PosterLoaded)
        {
            m.PosterImage = !string.IsNullOrEmpty(l.PreviewPath) && File.Exists(l.PreviewPath)
                ? MediaUtil.LoadImage(l.PreviewPath) : null;
            m.PosterLoaded = true;
        }
        return m.PosterImage;
    }

    private ImageSource GetCachedFrame(LayerMedia m, int idx)
    {
        if (!m.FrameCache.TryGetValue(idx, out var img)) return null;
        m.FrameOrder.Remove(idx);
        m.FrameOrder.AddLast(idx);
        return img;
    }

    private void RequestFrame(LayerMedia m, string layerId, int idx)
    {
        if (m.VideoFrames == null || idx < 0 || idx >= m.VideoFrames.Length) return;
        if (m.FrameCache.ContainsKey(idx) || !m.FrameLoading.Add(idx)) return;
        _ = LoadFrameAsync(m, layerId, idx, m.VideoFrames[idx]);
    }

    private void PrefetchFrames(LayerMedia m, string layerId, int current, int count)
    {
        if (count <= 0) return;
        for (int k = 1; k <= 3; k++) RequestFrame(m, layerId, (current + k) % count);
        RequestFrame(m, layerId, current);
    }

    private async Task LoadFrameAsync(LayerMedia m, string layerId, int idx, string path)
    {
        ImageSource img = await MediaUtil.LoadImageAsync(path);
        m.FrameLoading.Remove(idx);
        if (img == null) return;
        if (m.FrameCache.ContainsKey(idx)) return;
        m.FrameCache[idx] = img;
        m.FrameOrder.AddLast(idx);
        while (m.FrameOrder.Count > FrameCacheCapacity)
        {
            int old = m.FrameOrder.First!.Value;
            m.FrameOrder.RemoveFirst();
            m.FrameCache.Remove(old);
        }
        if (_p == null) return;
        if (_medias.TryGetValue(layerId, out var cur) && ReferenceEquals(cur, m))
            ApplyTimeToAll();
    }

    private void ApplyTimeToLayer(Layer l)
    {
        if (l == null || !_layerVisuals.TryGetValue(l.Id, out var v)) return;
        ApplyVisual(l, v, false);
    }

    private void ApplyVisual(Layer l, LayerVisual v, bool mirror)
    {
        double t = _currentTime;
        double start = Math.Max(0, l.Start);
        double end = Timing.End(l);
        bool inWindow = t >= start - 1e-9 && t <= end + 1e-9;
        // 画布始终严格按当前预览时间显示（所见即所得）：暂停时也不再额外显示时间窗外的选中图层。
        bool show = l.Visible && inWindow;
        v.Root.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
        {
            if (!mirror) UpdateSelectionVisual(l, v);
            return;
        }

        string source = l.SourcePath ?? "";
        if (l.Missing || string.IsNullOrWhiteSpace(source) || !File.Exists(source))
        {
            SetVisualPlaceholder(v, L.T("⚠ 素材缺失"));
            if (!mirror) UpdateSelectionVisual(l, v);
            return;
        }

        var m = v.Media;
        if (m == null)
        {
            m = GetOrCreateMedia(l);
            v.Media = m;
        }
        if (!m.Animated)
        {
            if (!m.StaticLoaded)
            {
                m.StaticImage = MediaUtil.LoadImage(source);
                m.StaticLoaded = true;
            }
            if (m.StaticImage == null) SetVisualPlaceholder(v, L.T("⚠ 素材无法预览"));
            else SetVisualImage(v, m.StaticImage, "static");
        }
        else if (m.IsVideo)
        {
            if (m.VideoFrames != null && m.VideoFrames.Length > 0)
            {
                double local = t - start;
                double dur = l.BaseDuration > 0 ? l.BaseDuration : m.SourceDuration;
                if (dur <= 0) dur = m.VideoFrames.Length / (double)FfmpegService.PreviewFps;
                double st = LocalSourceTime(l, local, dur);
                int n = m.VideoFrames.Length;
                int idx = Math.Clamp((int)Math.Floor(st / Math.Max(1e-6, dur) * n), 0, n - 1);
                string key = "video:" + idx;
                if (v.LastKey != key)
                {
                    var img = GetCachedFrame(m, idx);
                    if (img != null)
                    {
                        SetVisualImage(v, img, key);
                        PrefetchFrames(m, l.Id, idx, n);
                    }
                    else
                    {
                        RequestFrame(m, l.Id, idx);
                        // 新帧还没解码好时保留上一帧画面；换 Source 时不能用未解码的
                        // BitmapImage，否则播放时每换一帧都会闪一下空白。
                        if (!v.LastKey.StartsWith("video:", StringComparison.Ordinal))
                        {
                            var poster = GetPoster(l, m);
                            if (poster != null) SetVisualImage(v, poster, "poster");
                            else if (m.Failed) SetVisualPlaceholder(v, L.T("▶ 视频（无预览）"));
                            else SetVisualPlaceholder(v, L.T("▶ 视频（正在准备预览…）"));
                        }
                    }
                }
                else
                {
                    v.Img.Visibility = Visibility.Visible;
                    v.Placeholder.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                var poster = GetPoster(l, m);
                if (poster != null) SetVisualImage(v, poster, "poster");
                else if (m.Failed) SetVisualPlaceholder(v, L.T("▶ 视频（无预览）"));
                else SetVisualPlaceholder(v, L.T("▶ 视频（正在准备预览…）"));
            }
        }
        else
        {
            SetVisualPlaceholder(v, L.T("⚠ 素材无法预览"));
        }
        if (!mirror) UpdateSelectionVisual(l, v);
    }

    private void UpdateSelectionVisual(Layer l, LayerVisual v)
    {
        bool selected = ReferenceEquals(_selected, l);
        bool shown = v.Root.Visibility == Visibility.Visible;
        v.Frame.Visibility = selected && shown ? Visibility.Visible : Visibility.Collapsed;
        v.Frame.BorderBrush = l.Locked ? UiKit.Muted : UiKit.Accent;
        v.Handle.Background = l.Locked ? UiKit.Muted : UiKit.Accent;
        v.Handle.Visibility = selected && shown && !l.Locked ? Visibility.Visible : Visibility.Collapsed;
    }

    private static TextBlock MakePlaceholder(string text)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground = new SolidColorBrush(Colors.White),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false,
        };
    }

    private void ApplyVisualGeometry(Layer l, LayerVisual v)
    {
        Canvas.SetLeft(v.Root, l.X * _stageW);
        Canvas.SetTop(v.Root, l.Y * _stageH);
        v.Root.Width = Math.Max(2, l.Width * _stageW);
        v.Root.Height = Math.Max(2, l.Height * _stageH);
        if (v.Clip != null) v.Clip.Rect = new Rect(0, 0, v.Root.Width, v.Root.Height);
        ApplyImageFlip(v.Img, l.FlipH, l.FlipV);
        ApplyImageFlip(v.ImgBack, l.FlipH, l.FlipV);
        v.Root.Opacity = Clamp(l.Opacity, 0, 1);
        v.Rotate.Angle = l.Rotation;
    }

    private static void ApplyImageFlip(Image img, bool flipH, bool flipV)
    {
        if (img != null && img.RenderTransform is ScaleTransform st)
        {
            st.ScaleX = flipH ? -1 : 1;
            st.ScaleY = flipV ? -1 : 1;
        }
    }

    private void UpdateLayerVisual(Layer l)
    {
        if (l == null || !_layerVisuals.TryGetValue(l.Id, out var v)) return;
        ApplyVisualGeometry(l, v);
        UpdateSelectionVisual(l, v);
        UpdateMirrorVisualsFor(l);
    }

    private void UpdateAllVisuals()
    {
        foreach (var l in _p.Layers) UpdateLayerVisual(l);
        ApplyTimeToAll();
    }

    private void RebuildLayersList()
    {
        _syncing = true;
        _layerList.Items.Clear();
        ListBoxItem selectedRow = null;
        for (int i = _p.Layers.Count - 1; i >= 0; i--)
        {
            var l = _p.Layers[i];
            var row = BuildLayerRow(l);
            _layerList.Items.Add(row);
            if (ReferenceEquals(l, _selected)) selectedRow = row;
        }
        _layerList.SelectedItem = selectedRow;
        _syncing = false;
        RefreshLayerRowColors();
    }

    /// <summary>列表项选中时显示左侧圆角强调色指示条 + 浅灰底，文字保持常规颜色（WinUI ListView 风格）。</summary>
    private void RefreshLayerRowColors()
    {
        foreach (var obj in _layerList.Items)
        {
            if (obj is not ListBoxItem item || item.Tag is not Layer l) continue;
            bool selected = ReferenceEquals(l, _selected);
            item.Background = selected ? UiKit.LayerSelectedBg : UiKit.Transparent;
            if (item.Content is not Grid row || row.Children.Count == 0 || row.Children[0] is not Grid content) continue;
            if (content.Children.Count > 0 && content.Children[0] is Border indicator)
                AnimateLayerIndicator(indicator, selected);
            if (row.Children.Count > 1 && row.Children[1] is Border sep)
                sep.Background = UiKit.Line;
            foreach (var child in content.Children)
            {
                if (child is TextBlock tb)
                    tb.Foreground = l.Visible ? UiKit.Ink : UiKit.Muted;
            }
        }
    }

    /// <summary>WinUI 列表选中指示器动画：指示条淡入并从略缩短展开到全高；失选时反向淡出。指示条始终占位，保证各行复选框纵向对齐。</summary>
    private static void AnimateLayerIndicator(Border indicator, bool selected, bool animate = true)
    {
        if (indicator.RenderTransform is not ScaleTransform scale)
        {
            scale = new ScaleTransform { ScaleY = selected ? 1 : 0.4 };
            indicator.RenderTransform = scale;
            indicator.RenderTransformOrigin = new Point(0.5, 0.5);
        }
        bool was = indicator.Tag is bool b && b;
        indicator.Tag = selected;
        if (!animate || was == selected)
        {
            indicator.Opacity = selected ? 1 : 0;
            scale.ScaleY = selected ? 1 : 0.4;
            return;
        }
        var sb = new Storyboard();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation
        {
            From = indicator.Opacity,
            To = selected ? 1 : 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(selected ? 150 : 110)),
            EasingFunction = ease,
        };
        Storyboard.SetTarget(fade, indicator);
        Storyboard.SetTargetProperty(fade, "Opacity");
        sb.Children.Add(fade);
        var grow = new DoubleAnimation
        {
            From = scale.ScaleY,
            To = selected ? 1 : 0.4,
            Duration = new Duration(TimeSpan.FromMilliseconds(selected ? 170 : 110)),
            EasingFunction = ease,
        };
        Storyboard.SetTarget(grow, scale);
        Storyboard.SetTargetProperty(grow, "ScaleY");
        sb.Children.Add(grow);
        sb.Begin();
    }

    private ListBoxItem BuildLayerRow(Layer l)
    {
        var content = new Grid { Margin = new Thickness(2, 3, 4, 3) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // WinUI 风格选中指示器：左侧圆角强调色竖条。未选中时宽度仍保留（只把透明度设为 0），保证各行复选框对齐。
        bool initiallySelected = ReferenceEquals(l, _selected);
        var indicator = new Border
        {
            Width = 4,
            Height = 20,
            CornerRadius = new CornerRadius(2),
            Background = UiKit.Accent,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 9, 0),
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Grid.SetColumn(indicator, 0);
        content.Children.Add(indicator);
        AnimateLayerIndicator(indicator, initiallySelected, false);

        var cb = new CheckBox
        {
            IsChecked = l.Visible,
            MinWidth = 0,
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        UiKit.Tip(cb, L.T("显示/隐藏"));
        Grid.SetColumn(cb, 1);
        content.Children.Add(cb);
        cb.Click += (_, __) =>
        {
            if (_syncing) return;
            bool nv = cb.IsChecked == true;
            if (nv == l.Visible) return;
            PushHistory();
            l.Visible = nv;
            UpdateAllVisuals();
            RebuildLayersList();
            RebuildTimeline();
            RefreshFields();
        };

        string name = l.Name ?? "";
        if (l.Locked) name += " 🔒";
        if (l.Missing) name += " ⚠";
        var tb = new TextBlock
        {
            Text = name,
            FontSize = 12,
            Foreground = l.Visible ? UiKit.Ink : UiKit.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        UiKit.Tip(tb, l.SourcePath ?? "");
        Grid.SetColumn(tb, 2);
        content.Children.Add(tb);

        var row = new Grid();
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.Children.Add(content);
        var sep = new Border { Height = 1, Background = UiKit.Line, Margin = new Thickness(6, 0, 6, 0) };
        Grid.SetRow(sep, 1);
        row.Children.Add(sep);

        var item = new ListBoxItem
        {
            Content = row,
            Tag = l,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 1, 0, 0),
            Background = UiKit.Transparent,
            Template = LayerItemTemplate(),
        };
        // 自定义模板去掉了系统选中高亮（浅蓝），这里自己提供悬停反馈
        item.PointerEntered += (_, __) =>
        {
            if (!ReferenceEquals(l, _selected) && !_syncing) item.Background = UiKit.LayerHoverBg;
        };
        item.PointerExited += (_, __) =>
        {
            if (!ReferenceEquals(l, _selected)) item.Background = UiKit.Transparent;
        };
        return item;
    }

    private static ControlTemplate _layerItemTemplate;

    /// <summary>图层列表项只用最简模板，去掉系统默认的蓝色选中底色，由选中逻辑自己画深灰圆角底。</summary>
    private static ControlTemplate LayerItemTemplate()
    {
        if (_layerItemTemplate == null)
        {
            const string xaml =
                "<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"ListBoxItem\">" +
                "<Border Background=\"{TemplateBinding Background}\" CornerRadius=\"{TemplateBinding CornerRadius}\" Padding=\"{TemplateBinding Padding}\">" +
                "<ContentPresenter Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\" " +
                "HorizontalContentAlignment=\"{TemplateBinding HorizontalContentAlignment}\" VerticalContentAlignment=\"{TemplateBinding VerticalContentAlignment}\"/>" +
                "</Border></ControlTemplate>";
            _layerItemTemplate = (ControlTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(xaml);
        }
        return _layerItemTemplate;
    }

    private void OnLayerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        // 列表选择会刷新属性面板；先把当前输入写回旧图层，避免刚输入的内容被覆盖。
        if (_selected != null) TryApplyFields(false);
        _selected = (_layerList.SelectedItem as ListBoxItem)?.Tag as Layer;
        RefreshLayerRowColors();
        RefreshFields();
        UpdateAllVisuals();
        RebuildTimeline();
    }

    private void SelectLayer(Layer l)
    {
        if (l == null || ReferenceEquals(l, _selected)) return;
        _selected = l;
        SetCanvasCursor(_arrowCursor);
        _syncing = true;
        ListBoxItem found = null;
        foreach (var item in _layerList.Items)
        {
            if (item is ListBoxItem r && ReferenceEquals(r.Tag, l)) { found = r; break; }
        }
        _layerList.SelectedItem = found;
        _syncing = false;
        RefreshLayerRowColors();
        RefreshFields();
        UpdateAllVisuals();
        RefreshTimelineSelection();
    }

    private void RefreshTimelineSelection()
    {
        foreach (var kv in _tlParts)
        {
            var l = kv.Key;
            var p = kv.Value;
            bool selected = ReferenceEquals(l, _selected);
            p.FullBar.Background = selected ? UiKit.TimelineBarSelectedBg : UiKit.TimelineBarBg;
            p.FullBar.Opacity = l.Visible ? 1 : 0.35;
            p.Bar.Background = selected ? UiKit.Accent : UiKit.TimelineBarSelectedBg;
            p.Bar.Opacity = l.Visible ? 1 : 0.4;
            p.StartHandle.BorderBrush = selected ? UiKit.Accent : UiKit.TimelineHandleBorder;
            p.EndHandle.BorderBrush = selected ? UiKit.Accent : UiKit.TimelineHandleBorder;
            p.StartHandle.Opacity = l.Visible ? 1 : 0.5;
            p.EndHandle.Opacity = l.Visible ? 1 : 0.5;
        }
    }

    private void ClearSelection()
    {
        if (_selected == null) return;
        _selected = null;
        SetCanvasCursor(_arrowCursor);
        _syncing = true;
        _layerList.SelectedItem = null;
        _syncing = false;
        RefreshLayerRowColors();
        RefreshFields();
        UpdateAllVisuals();
        RefreshTimelineSelection();
    }

    private void RefreshFields()
    {
        _syncing = true;
        if (_selected == null)
        {
            SetPropsEnabled(false);
            _name.Text = _x.Text = _y.Text = _w.Text = _h.Text = "";
            _start.Text = _length.Text = _trim.Text = _speed.Text = _opacity.Text = "";
            _rotation.Text = "";
            _chkVisible.IsChecked = false;
            _chkLocked.IsChecked = false;
            _chkFlipH.IsChecked = false;
            _chkFlipV.IsChecked = false;
            _chkEmissive.IsChecked = false;
            _emissiveBrightness.Value = 100;
            _emissiveBrightnessText.Text = "100%";
            _loopCombo.SelectedIndex = 0;
            _loopCombo.IsEnabled = false;
            _symModeCombo.SelectedIndex = 0;
            _symAxisCombo.SelectedIndex = 0;
            _symPosBox.Text = "";
        }
        else
        {
            SetPropsEnabled(true);
            var l = _selected;
            _name.Text = l.Name ?? "";
            _x.Text = Fm(l.X * 100);
            _y.Text = Fm(l.Y * 100);
            _w.Text = Fm(l.Width * 100);
            _h.Text = Fm(l.Height * 100);
            _start.Text = Fm(l.Start);
            _length.Text = Fm(l.Length);
            _trim.Text = Fm(l.TrimStart);
            _speed.Text = Fm(l.Speed);
            _opacity.Text = Fm(l.Opacity * 100);
            _rotation.Text = Fm(l.Rotation);
            _chkVisible.IsChecked = l.Visible;
            _chkLocked.IsChecked = l.Locked;
            _chkFlipH.IsChecked = l.FlipH;
            _chkFlipV.IsChecked = l.FlipV;
            _chkEmissive.IsChecked = l.Emissive;
            double eb = Layer.NormalizeEmissiveBrightness(l.EmissiveBrightness);
            _emissiveBrightness.Value = eb * 100.0;
            _emissiveBrightnessText.Text = Fm(eb * 100.0) + "%";
            _loopCombo.SelectedIndex = l.Loop ? 0 : 1;
            string loopExt = Path.GetExtension(l.SourcePath ?? "").ToLowerInvariant();
            _loopCombo.IsEnabled = l.BaseDuration > 0 || loopExt == ".gif" || IsVideoExt(loopExt);
            _symModeCombo.SelectedIndex = l.Symmetry == SymmetryUtil.ModeMap ? 1 : 0;
            _symAxisCombo.SelectedIndex = SymmetryUtil.NormalizeAxis(l.SymmetryAxis) == SymmetryUtil.AxisHorizontal ? 1 : 0;
            _symPosBox.Text = Fm(SymmetryUtil.NormalizePosition(l.SymmetryPosition) * 100);
        }
        if (_tlDurationBox != null)
            _tlDurationBox.Text = Fm(_p.TimelineDuration);
        UpdateSymmetryRows();
        UpdateEmissiveBrightnessRow();
        _syncing = false;
    }

    private void UpdateEmissiveBrightnessRow()
    {
        if (_emissiveBrightnessRow == null) return;
        bool show = _selected != null && _chkEmissive.IsChecked == true;
        _emissiveBrightnessRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSymmetryRows()
    {
        if (_symAxisRow == null || _symPosRow == null) return;
        bool show = _selected != null && _symModeCombo.SelectedIndex > 0;
        var v = show ? Visibility.Visible : Visibility.Collapsed;
        _symAxisRow.Visibility = v;
        _symPosRow.Visibility = v;
    }

    private void SetPropsEnabled(bool enabled)
    {
        SetEnabledRecursive(_propsPanel, enabled);
    }

    private static void SetEnabledRecursive(UIElement element, bool enabled)
    {
        if (element == null) return;
        if (element is Control c)
        {
            c.IsEnabled = enabled;
            return;
        }
        if (element is Panel p)
        {
            foreach (var child in p.Children) SetEnabledRecursive(child, enabled);
            return;
        }
        if (element is Border b) SetEnabledRecursive(b.Child, enabled);
    }

    private void RefreshGeometryFields()
    {
        if (_selected == null) return;
        _syncing = true;
        _x.Text = Fm(_selected.X * 100);
        _y.Text = Fm(_selected.Y * 100);
        _w.Text = Fm(_selected.Width * 100);
        _h.Text = Fm(_selected.Height * 100);
        _start.Text = Fm(_selected.Start);
        _length.Text = Fm(_selected.Length);
        _rotation.Text = Fm(_selected.Rotation);
        _syncing = false;
    }

    // ---------------------------------------------------------------- History

    private Snapshot Capture() => new Snapshot { Json = JsonSerializer.Serialize(_p) };

    private void PushHistory()
    {
        _undoList.Add(Capture());
        if (_undoList.Count > 40) _undoList.RemoveAt(0);
        _redoList.Clear();
        RefreshHistoryButtons();
    }

    private void RefreshHistoryButtons()
    {
        if (_undoBtn != null) _undoBtn.IsEnabled = _undoList.Count > 0;
        if (_redoBtn != null) _redoBtn.IsEnabled = _redoList.Count > 0;
    }

    private void RestoreSnapshot(Snapshot s)
    {
        string oldId = _selected?.Id;
        Project p;
        try { p = JsonSerializer.Deserialize<Project>(s.Json, _jsonOpts); }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("撤销/重做失败"), ex.Message);
            return;
        }
        if (p == null) return;
        p.Layers ??= new List<Layer>();
        p.Export ??= new ExportSettings();
        foreach (var l in p.Layers)
            l.Missing = !File.Exists(l.SourcePath ?? "");
        AppState.Project = p;
        _p = p;
        _selected = p.Layers.FirstOrDefault(l => l.Id == oldId)
                    ?? p.Layers.LastOrDefault(l => l.Visible)
                    ?? p.Layers.FirstOrDefault();
        RebuildAll();
    }

    private void OnUndo()
    {
        if (_undoList.Count == 0) return;
        _redoList.Add(Capture());
        var s = _undoList[^1];
        _undoList.RemoveAt(_undoList.Count - 1);
        RestoreSnapshot(s);
        SetStatus(L.T("已撤销。"));
    }

    private void OnRedo()
    {
        if (_redoList.Count == 0) return;
        _undoList.Add(Capture());
        var s = _redoList[^1];
        _redoList.RemoveAt(_redoList.Count - 1);
        RestoreSnapshot(s);
        SetStatus(L.T("已重做。"));
    }

    // ---------------------------------------------------------------- Fields / layer ops

    private bool TryParseNum(TextBox tb, string label, out double v, bool showErrors = true)
    {
        v = 0;
        string s = (tb.Text ?? "").Trim();
        if (s.Length == 0)
        {
            if (showErrors) UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不能为空。", label));
            return false;
        }
        if (!(double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ||
              double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v)))
        {
            if (showErrors) UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不是有效数字：{1}", label, s));
            return false;
        }
        if (double.IsNaN(v) || double.IsInfinity(v))
        {
            if (showErrors) UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不是有效数字：{1}", label, s));
            return false;
        }
        return true;
    }

    private void OnApplyFields() => TryApplyFields(true);

    private void ApplyFromSpin()
    {
        if (_selected == null) return;
        TryApplyFields(false);
    }

    private void AutoApplyPropertyFields()
    {
        if (_syncing || _selected == null) return;
        TryApplyFields(false);
    }

    private void ApplyPropertyFieldsQuiet()
    {
        if (_syncing || _selected == null) return;
        if (!TryApplyFields(false)) RefreshFields();
    }

    private void ApplyPropertyFieldsOnBlur()
    {
        if (_syncing || _selected == null) return;
        if (!TryApplyFields(false)) RefreshFields();
    }

    private bool TryApplyFields(bool showErrors)
    {
        if (_selected == null) return true;
        var l = _selected;
        string name = (_name.Text ?? "").Trim();
        if (name.Length == 0)
        {
            if (showErrors) UiKit.ShowError(_main, L.T("输入无效"), L.T("名称不能为空。"));
            return false;
        }
        if (!TryParseNum(_x, L.T("X (%)"), out var px, showErrors) || !TryParseNum(_y, L.T("Y (%)"), out var py, showErrors) ||
            !TryParseNum(_w, L.T("宽 (%)"), out var pw, showErrors) || !TryParseNum(_h, L.T("高 (%)"), out var ph, showErrors) ||
            !TryParseNum(_start, L.T("开始"), out var st, showErrors) || !TryParseNum(_length, L.T("长度"), out var len, showErrors) ||
            !TryParseNum(_trim, L.T("裁剪"), out var tr, showErrors) || !TryParseNum(_speed, L.T("倍速"), out var sp, showErrors) ||
            !TryParseNum(_opacity, L.T("不透明度"), out var op, showErrors) || !TryParseNum(_rotation, L.T("旋转"), out var rot, showErrors)) return false;

        double nx = px / 100.0;
        double ny = py / 100.0;
        double nw = Clamp(pw / 100.0, 0.02, 1);
        double nh = Clamp(ph / 100.0, 0.02, 1);
        double ns = Clamp(st, 0, 1800);
        double nl = Clamp(len, 0.05, 1800);
        if (ns + nl > 1800) ns = Math.Max(0, 1800 - nl);
        double nt = Clamp(tr, 0, l.BaseDuration > 0 ? l.BaseDuration : 0);
        double nsp = Clamp(sp, 0.05, 8);
        double nop = Clamp(op / 100.0, 0, 1);
        double nrot = rot % 360;
        if (nrot > 180) nrot -= 360;
        if (nrot <= -180) nrot += 360;
        bool nFlipH = _chkFlipH.IsChecked == true;
        bool nFlipV = _chkFlipV.IsChecked == true;
        bool nLoop = _loopCombo.SelectedIndex != 1;
        bool nEmissive = _chkEmissive.IsChecked == true;
        double nBright = Layer.NormalizeEmissiveBrightness(_emissiveBrightness.Value / 100.0);

        if (!TryParseNum(_symPosBox, L.T("对称位置"), out var spos, showErrors)) return false;
        double npos = Clamp(spos / 100.0, 0, 1);
        int symIdx = _symModeCombo.SelectedIndex;
        string nmode = symIdx == 1 ? SymmetryUtil.ModeMap : "";
        string naxis = _symAxisCombo.SelectedIndex == 1 ? SymmetryUtil.AxisHorizontal : SymmetryUtil.AxisVertical;

        bool changed = l.Name != name || Math.Abs(l.X - nx) > 1e-9 || Math.Abs(l.Y - ny) > 1e-9 ||
                       Math.Abs(l.Width - nw) > 1e-9 || Math.Abs(l.Height - nh) > 1e-9 ||
                       Math.Abs(l.Start - ns) > 1e-9 || Math.Abs(l.Length - nl) > 1e-9 ||
                       Math.Abs(l.TrimStart - nt) > 1e-9 || Math.Abs(l.Speed - nsp) > 1e-9 ||
                       Math.Abs(l.Opacity - nop) > 1e-9 || Math.Abs(l.Rotation - nrot) > 1e-9 ||
                       l.FlipH != nFlipH || l.FlipV != nFlipV || l.Loop != nLoop ||
                       l.Emissive != nEmissive ||
                       (nEmissive && Math.Abs(Layer.NormalizeEmissiveBrightness(l.EmissiveBrightness) - nBright) > 1e-9) ||
                       l.Symmetry != nmode || l.SymmetryAxis != naxis || Math.Abs(l.SymmetryPosition - npos) > 1e-9;

        if (symIdx == 2)
        {
            // Clone is a one-shot action: copy the element to its mirrored place and
            // leave both layers unrelated. The source keeps no symmetry mode afterwards.
            PushHistory();
            l.Name = name;
            l.X = nx; l.Y = ny; l.Width = nw; l.Height = nh;
            l.Start = ns; l.Length = nl; l.TrimStart = nt; l.Speed = nsp; l.Opacity = nop;
            l.Rotation = nrot; l.FlipH = nFlipH; l.FlipV = nFlipV; l.Loop = nLoop;
            l.Emissive = nEmissive;
            if (nEmissive) l.EmissiveBrightness = nBright;
            l.Symmetry = "";
            l.SymmetryAxis = naxis;
            l.SymmetryPosition = npos;
            var copy = SymmetryUtil.MirroredLayer(l, naxis, npos, keepId: false);
            if (copy != null)
            {
                copy.Name = name + " " + L.T("对称副本");
                copy.Symmetry = "";
                copy.SymmetryAxis = naxis;
                copy.SymmetryPosition = npos;
                int idx = _p.Layers.IndexOf(l);
                _p.Layers.Insert(Math.Max(0, idx) + 1, copy);
                _selected = copy;
            }
            RebuildAll();
            SetStatus(L.T("已创建对称克隆图层。"));
            return true;
        }

        if (changed)
        {
            bool nameChanged = l.Name != name;
            PushHistory();
            l.Name = name;
            l.X = nx; l.Y = ny; l.Width = nw; l.Height = nh;
            l.Start = ns; l.Length = nl; l.TrimStart = nt; l.Speed = nsp; l.Opacity = nop;
            l.Rotation = nrot; l.FlipH = nFlipH; l.FlipV = nFlipV; l.Loop = nLoop;
            l.Emissive = nEmissive;
            if (nEmissive) l.EmissiveBrightness = nBright;
            l.Symmetry = nmode;
            l.SymmetryAxis = naxis;
            l.SymmetryPosition = npos;
            // 不重建图层列表，避免在“改完属性后直接点击另一个图层”时把点击目标重建掉。
            if (nameChanged) RefreshLayerRowText(l);
            RebuildCanvas();
            RefreshFields();
            RebuildTimeline();
            RefreshHistoryButtons();
            SyncTimeUi();
            UpdatePlayheadUI();
        }
        if (showErrors) SetStatus(L.T("已应用图层属性。"));
        return true;
    }

    private void RefreshLayerRowText(Layer l)
    {
        foreach (var obj in _layerList.Items)
        {
            if (obj is ListBoxItem item && ReferenceEquals(item.Tag, l) &&
                item.Content is Grid row && row.Children.Count > 0 &&
                row.Children[0] is Grid content && content.Children.Count > 2 &&
                content.Children[2] is TextBlock tb)
            {
                string name = l.Name ?? "";
                if (l.Locked) name += " 🔒";
                if (l.Missing) name += " ⚠";
                tb.Text = name;
                tb.Foreground = l.Visible ? UiKit.Ink : UiKit.Muted;
                break;
            }
        }
    }

    private void OnToggleFlag(bool visibleFlag)
    {
        if (_syncing || _selected == null) return;
        var l = _selected;
        bool nv = visibleFlag ? (_chkVisible.IsChecked == true) : (_chkLocked.IsChecked == true);
        bool cur = visibleFlag ? l.Visible : l.Locked;
        if (nv == cur) return;
        PushHistory();
        if (visibleFlag) l.Visible = nv; else l.Locked = nv;
        UpdateAllVisuals();
        RebuildLayersList();
        RebuildTimeline();
        RefreshFields();
    }

    private void OnToggleEmissive()
    {
        if (_syncing || _selected == null) return;
        var l = _selected;
        bool nv = _chkEmissive.IsChecked == true;
        if (nv == l.Emissive) return;
        PushHistory();
        l.Emissive = nv;
        RefreshFields();
        SetStatus(nv ? L.T("该图层将写入动态发光纹理。") : L.T("已取消该图层的动态发光。"));
    }

    private void OnApplyTimeline() => OnApplyTimeline(true);

    private void OnApplyTimelineQuiet() => OnApplyTimeline(false);

    private void OnApplyTimeline(bool showErrors)
    {
        double cur = _p.TimelineDuration;
        if (!TryParseNum(_tlDurationBox, L.T("总时长(秒)"), out var v, showErrors)) return;
        if (v < 0.05 || v > 1800)
        {
            if (showErrors) UiKit.ShowError(_main, L.T("输入无效"), L.T("工程总时长必须在 0.05 到 1800 秒之间。"));
            return;
        }
        double nv = v;
        if (Math.Abs(nv - cur) < 1e-9)
        {
            if (showErrors) _tlDurationBox.Text = Fm(cur);
            return;
        }
        PushHistory();
        _p.TimelineDuration = nv;
        if (_currentTime > nv) _currentTime = nv;
        RebuildAll();
        if (showErrors) SetStatus(L.T("已更新时间轴总时长。"));
    }

    private void OnRemoveLayer()
    {
        if (_selected == null) return;
        var l = _selected;
        int idx = _p.Layers.IndexOf(l);
        PushHistory();
        _p.Layers.Remove(l);
        _selected = _p.Layers.Count == 0 ? null
            : _p.Layers[Math.Min(idx, _p.Layers.Count - 1)];
        RebuildAll();
        SetStatus(L.T("已移除图层。"));
    }

    private void OnDuplicateLayer()
    {
        if (_selected == null) return;
        var src = _selected;
        PushHistory();
        Layer copy;
        try { copy = JsonSerializer.Deserialize<Layer>(JsonSerializer.Serialize(src), _jsonOpts); }
        catch { return; }
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = (src.Name ?? "") + " " + L.T("副本");
        copy.Missing = false;
        copy.Symmetry = "";
        int idx = _p.Layers.IndexOf(src);
        _p.Layers.Insert(idx + 1, copy);
        _selected = copy;
        RebuildAll();
        SetStatus(L.T("已复制图层。"));
    }

    private void OnMoveLayer(int dir)
    {
        if (_selected == null) return;
        int i = _p.Layers.IndexOf(_selected);
        int j = i + dir;
        if (j < 0 || j >= _p.Layers.Count) return;
        PushHistory();
        (_p.Layers[i], _p.Layers[j]) = (_p.Layers[j], _p.Layers[i]);
        RebuildCanvas();
        RebuildLayersList();
        RebuildTimeline();
    }

    // ---------------------------------------------------------------- Canvas interaction

    private Layer HitTest(Point p)
    {
        for (int i = _p.Layers.Count - 1; i >= 0; i--)
        {
            var l = _p.Layers[i];
            if (!l.Visible) continue;
            if (LayerContainsPoint(l, p)) return l;
        }
        return null;
    }

    private bool LayerContainsPoint(Layer l, Point stagePos)
    {
        double w = Math.Max(2, l.Width * _stageW), h = Math.Max(2, l.Height * _stageH);
        double cx = l.X * _stageW + w / 2.0, cy = l.Y * _stageH + h / 2.0;
        double dx = stagePos.X - cx, dy = stagePos.Y - cy;
        double rad = -l.Rotation * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        double lx = dx * cos - dy * sin;
        double ly = dx * sin + dy * cos;
        return Math.Abs(lx) <= w / 2 + 0.5 && Math.Abs(ly) <= h / 2 + 0.5;
    }

    private Point HandlePoint(Layer l)
    {
        double w = Math.Max(2, l.Width * _stageW), h = Math.Max(2, l.Height * _stageH);
        double cx = l.X * _stageW + w / 2.0, cy = l.Y * _stageH + h / 2.0;
        double qx = w / 2.0;
        double qy = h / 2.0;
        double rad = l.Rotation * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        return new Point(cx + qx * cos - qy * sin, cy + qx * sin + qy * cos);
    }

    private bool NearHandle(Layer l, Point stagePos)
    {
        var hp = HandlePoint(l);
        return Math.Abs(stagePos.X - hp.X) <= 20 && Math.Abs(stagePos.Y - hp.Y) <= 20;
    }

    private void UpdateStageCursor(Point pos)
    {
        bool resize;
        if (_dragLayer != null)
        {
            resize = _dragMode == DragMode.Resize;
        }
        else
        {
            var hit = HitTest(pos);
            resize = hit != null && !hit.Locked && ReferenceEquals(hit, _selected) && NearHandle(hit, pos);
        }
        SetCanvasCursor(resize ? _resizeCursor : _arrowCursor);
    }

    private void OnStageMouseDown(object sender, PointerRoutedEventArgs e)
    {
        var surfacePoint = e.GetCurrentPoint(_canvasSurface);
        if (surfacePoint.Properties.IsMiddleButtonPressed)
        {
            BeginPan(e);
            e.Handled = true;
            return;
        }
        if (!surfacePoint.Properties.IsLeftButtonPressed) return;
        _stage.Focus(FocusState.Programmatic);
        var pos = e.GetCurrentPoint(_stage).Position;
        PausePlayback();

        var hit = HitTest(pos);
        if (hit == null)
        {
            ClearSelection();
            UpdateStageCursor(pos);
            e.Handled = true;
            return;
        }
        SelectLayer(hit);
        if (hit.Locked)
        {
            UpdateStageCursor(pos);
            return;
        }

        bool nearHandle = NearHandle(hit, pos);
        _dragMode = nearHandle ? DragMode.Resize : DragMode.Move;
        UpdateStageCursor(pos);
        _dragLayer = hit;
        _dragStart = pos;
        _dragInitX = hit.X; _dragInitY = hit.Y; _dragInitW = hit.Width; _dragInitH = hit.Height;
        _dragPushed = false;
        _canvasSurface.CapturePointer(e.Pointer);
        ShowSymmetryLine(hit, true);
        e.Handled = true;
    }

    private void OnStageMouseMove(object sender, PointerRoutedEventArgs e)
    {
        if (_panning)
        {
            var point = e.GetCurrentPoint(_canvasScroll);
            if (!point.Properties.IsMiddleButtonPressed)
            {
                EndPan();
                e.Handled = true;
                return;
            }
            double panDx = point.Position.X - _panStartViewport.X;
            double panDy = point.Position.Y - _panStartViewport.Y;
            double h = Math.Clamp(_panStartH - panDx, 0, _canvasScroll.ScrollableWidth);
            double v = Math.Clamp(_panStartV - panDy, 0, _canvasScroll.ScrollableHeight);
            _canvasScroll.ChangeView(h, v, null, true);
            e.Handled = true;
            return;
        }
        var pos = e.GetCurrentPoint(_stage).Position;
        UpdateStageCursor(pos);
        if (_dragLayer == null)
        {
            return;
        }
        if (!e.GetCurrentPoint(_stage).Properties.IsLeftButtonPressed) { EndDrag(null); return; }

        double dx = pos.X - _dragStart.X, dy = pos.Y - _dragStart.Y;
        var l = _dragLayer;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return;
        if (_dragMode == DragMode.Move)
        {
            double nx = _dragInitX + dx / _stageW;
            double ny = _dragInitY + dy / _stageH;
            if (Math.Abs(nx - l.X) > 1e-9 || Math.Abs(ny - l.Y) > 1e-9)
            {
                if (!_dragPushed) { PushHistory(); _dragPushed = true; }
                l.X = nx; l.Y = ny;
                UpdateLayerVisual(l);
                RefreshGeometryFields();
            }
        }
        else if (_dragMode == DragMode.Resize)
        {
            // Convert the mouse delta into the layer-local (unrotated, unmirrored)
            // axes. Mirroring only flips the content inside the box, so it must not
            // invert the resize direction: the handle always sits at the geometric
            // bottom-right corner (see UpdateLayerVisual).
            double rad = -l.Rotation * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            double localDx = dx * cos - dy * sin;
            double localDy = dx * sin + dy * cos;
            double nw, nh;
            if (UiKit.ShiftDown)
            {
                // 按住 Shift 时按素材首次导入的原始宽高比缩放（旧工程缺少记录时从源素材补全并写回该图层）。
                double sourceAspect = Layer.NormalizeSourceAspect(l.SourceAspect);
                if (!(sourceAspect > 0))
                {
                    double measured = ReadSourceAspectFromFile(l.SourcePath);
                    if (measured > 0)
                    {
                        l.SourceAspect = sourceAspect = measured;
                    }
                }
                var sized = Layer.ComputeAspectResize(_dragInitW, _dragInitH, localDx, localDy, _stageW, _stageH, sourceAspect);
                nw = sized.Width;
                nh = sized.Height;
            }
            else
            {
                nw = Clamp(_dragInitW + localDx / _stageW, 0.02, 1.0);
                nh = Clamp(_dragInitH + localDy / _stageH, 0.02, 1.0);
            }
            // Keep the opposite (top-left) corner fixed in stage space so rotated
            // layers resize under the cursor instead of drifting.
            double th = l.Rotation * Math.PI / 180.0;
            double tc = Math.Cos(th), ts = Math.Sin(th);
            double ow = _dragInitW * _stageW, oh = _dragInitH * _stageH;
            double c0x = (_dragInitX + _dragInitW / 2.0) * _stageW;
            double c0y = (_dragInitY + _dragInitH / 2.0) * _stageH;
            double tlx = c0x - (ow / 2.0) * tc + (oh / 2.0) * ts;
            double tly = c0y - (ow / 2.0) * ts - (oh / 2.0) * tc;
            double ncx = tlx + (nw * _stageW / 2.0) * tc - (nh * _stageH / 2.0) * ts;
            double ncy = tly + (nw * _stageW / 2.0) * ts + (nh * _stageH / 2.0) * tc;
            double nx = (ncx - nw * _stageW / 2.0) / _stageW;
            double ny = (ncy - nh * _stageH / 2.0) / _stageH;
            if (Math.Abs(nw - l.Width) > 1e-9 || Math.Abs(nh - l.Height) > 1e-9 ||
                Math.Abs(nx - l.X) > 1e-9 || Math.Abs(ny - l.Y) > 1e-9)
            {
                if (!_dragPushed) { PushHistory(); _dragPushed = true; }
                l.Width = nw; l.Height = nh; l.X = nx; l.Y = ny;
                UpdateLayerVisual(l);
                RefreshGeometryFields();
            }
        }
    }

    private void OnStageMouseUp(object sender, PointerRoutedEventArgs e)
    {
        if (_panning)
        {
            EndPan();
            e.Handled = true;
            return;
        }
        EndDrag(e.GetCurrentPoint(_stage).Position);
    }

    private void BeginPan(PointerRoutedEventArgs e)
    {
        if (_dragLayer != null) EndDrag(null);
        var point = e.GetCurrentPoint(_canvasScroll);
        _panning = true;
        _panStartViewport = point.Position;
        _panStartH = _canvasScroll.HorizontalOffset;
        _panStartV = _canvasScroll.VerticalOffset;
        _canvasSurface.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void EndPan()
    {
        if (!_panning) return;
        _panning = false;
        if (_canvasSurface.PointerCaptures != null && _canvasSurface.PointerCaptures.Count > 0)
            _canvasSurface.ReleasePointerCaptures();
        if (_dragLayer == null) SetCanvasCursor(_arrowCursor);
    }

    private void EndCanvasGesture()
    {
        if (_panning) EndPan();
        EndDrag(null);
    }

    private void EndDrag(Point? pos)
    {
        if (_dragLayer == null) return;
        var l = _dragLayer;
        _dragLayer = null;
        _dragMode = DragMode.None;
        if (pos.HasValue) UpdateStageCursor(pos.Value);
        else SetCanvasCursor(_arrowCursor);
        if (_canvasSurface.PointerCaptures != null && _canvasSurface.PointerCaptures.Count > 0)
            _canvasSurface.ReleasePointerCaptures();
        HideSymmetryLine();
        if (_dragPushed)
        {
            RebuildTimeline();
            RefreshFields();
            SetStatus(L.T("已调整图层。"));
        }
    }

    // ---------------------------------------------------------------- Timeline

    // 时间轴几何：亮条=可见段 [Start, Start+Length]；FullBar=完整元素范围（含被裁剪的源素材部分，AE 风格）
    private void TimelineGeometry(Layer l, double total, out double left, out double w, out double fullLeft, out double fullW)
    {
        double start = Clamp(l.Start, 0, total);
        double dur = Math.Max(0.05, l.Length);
        double end = Math.Min(total, start + dur);
        left = start / total * _tlWidth;
        w = Math.Max(10, (end - start) / total * _tlWidth);
        fullLeft = left;
        fullW = w;
        if (l.BaseDuration > 0 && l.Speed > 0)
        {
            double speed = Math.Max(0.05, l.Speed);
            double base0 = l.Start - Math.Max(0, l.TrimStart) / speed;
            double fullEnd = base0 + l.BaseDuration / speed;
            double fl = Clamp(base0, 0, total) / total * _tlWidth;
            double fr = Clamp(fullEnd, 0, total) / total * _tlWidth;
            fullLeft = Math.Min(fl, left);
            fullW = Math.Max(10, Math.Max(fr, left + w) - fullLeft);
        }
    }

    private void UpdateTimelineBarGeometry(Layer l)
    {
        if (_tlRow == null || l == null) return;
        TimelineGeometry(l, _tlTotal, out double left, out double w, out double fullLeft, out double fullW);
        if (_tlFullBar != null) { Canvas.SetLeft(_tlFullBar, fullLeft); _tlFullBar.Width = fullW; }
        if (_tlBar != null) { Canvas.SetLeft(_tlBar, left); _tlBar.Width = w; }
        if (_tlStartHandle != null) Canvas.SetLeft(_tlStartHandle, Math.Max(0, left - 5));
        if (_tlEndHandle != null) Canvas.SetLeft(_tlEndHandle, Math.Max(0, Math.Min(_tlWidth - 10, left + w - 5)));
    }

    private void RebuildTimeline()
    {
        _tlRows.Children.Clear();
        _tlParts.Clear();
        _playheadMarkers.Clear();
        _tlTotal = Math.Max(0.1, Timing.Total(_p));
        double total = _tlTotal;

        // Ruler：按可用宽度选步长并跳过会重叠的标签
        var rulerRow = new Grid();
        rulerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        rulerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var rulerCanvas = new Canvas { Width = _tlWidth, Height = 16 };
        double[] steps = { 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 20, 30, 60 };
        double maxLabels = Math.Max(2, _tlWidth / 42.0);
        double step = steps[^1];
        foreach (var s in steps)
        {
            if (total / s <= maxLabels) { step = s; break; }
        }
        double lastRight = double.NegativeInfinity;
        for (double t = 0; t <= total + 1e-6; t += step)
        {
            double x = t / total * _tlWidth;
            var tick = new Rectangle { Width = 1, Height = 5, Fill = UiKit.Line };
            Canvas.SetLeft(tick, x);
            Canvas.SetTop(tick, 10);
            rulerCanvas.Children.Add(tick);
            string txt = t.ToString("0.#", CultureInfo.InvariantCulture) + "s";
            var lbl = new TextBlock
            {
                Text = txt,
                FontSize = 9,
                Foreground = UiKit.Muted,
            };
            lbl.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double lw = lbl.DesiredSize.Width;
            // 文本以刻度为中心；靠两端时夹在画布内，避免溢出
            double lx = x - lw / 2.0;
            if (lx < 0) lx = 0;
            if (lx > _tlWidth - lw) lx = _tlWidth - lw;
            if (lx < lastRight + 2) continue;
            Canvas.SetLeft(lbl, lx);
            Canvas.SetTop(lbl, 0);
            rulerCanvas.Children.Add(lbl);
            lastRight = lx + lw;
        }
        var rulerMarker = new Rectangle { Width = 2, Height = 16, Fill = UiKit.Playhead, IsHitTestVisible = false };
        Canvas.SetTop(rulerMarker, 0);
        rulerCanvas.Children.Add(rulerMarker);
        _playheadMarkers.Add((rulerCanvas, rulerMarker));
        Grid.SetColumn(rulerCanvas, 1);
        rulerRow.Children.Add(rulerCanvas);
        _tlRows.Children.Add(rulerRow);

        foreach (var l in _p.Layers)
        {
            var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = new TextBlock
            {
                Text = l.Name ?? "",
                FontSize = 11,
                Foreground = l.Visible ? UiKit.Ink : UiKit.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Width = 104,
            };
            UiKit.Tip(name, l.Name);
            Grid.SetColumn(name, 0);
            row.Children.Add(name);

            var canvas = new Canvas
            {
                Width = _tlWidth,
                Height = 24,
                Background = new SolidColorBrush(Colors.Transparent),
                Tag = l,
            };
            Grid.SetColumn(canvas, 1);
            row.Children.Add(canvas);

            TimelineGeometry(l, total, out double left, out double w, out double fullLeft, out double fullW);
            bool selected = ReferenceEquals(l, _selected);

            // 完整元素条（含被裁剪部分，暗淡显示），位于亮条之下且不参与命中
            var fullBar = new Border
            {
                Height = 16,
                Width = fullW,
                CornerRadius = new CornerRadius(8),
                Background = selected ? UiKit.TimelineBarSelectedBg : UiKit.TimelineBarBg,
                Opacity = l.Visible ? 1 : 0.35,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(fullBar, fullLeft);
            Canvas.SetTop(fullBar, 4);
            canvas.Children.Add(fullBar);

            var bar = new Border
            {
                Height = 16,
                Width = w,
                CornerRadius = new CornerRadius(8),
                Background = selected ? UiKit.Accent : UiKit.TimelineBarSelectedBg,
                Opacity = l.Visible ? 1 : 0.4,
                Tag = l,
            };
            UiKit.Tip(bar, l.Name + "  ·  " + L.F("开始 {0:0.##} 秒", l.Start) + "  ·  " + L.F("时长 {0:0.##} 秒", Math.Max(0.05, l.Length)));
            Canvas.SetLeft(bar, left);
            Canvas.SetTop(bar, 4);
            canvas.Children.Add(bar);

            Border MakeHandle()
            {
                var h = new Border
                {
                    Width = 10,
                    Height = 20,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Colors.White),
                    BorderBrush = selected ? UiKit.Accent : UiKit.TimelineHandleBorder,
                    BorderThickness = new Thickness(1),
                    Opacity = l.Visible ? 1 : 0.5,
                    Tag = l,
                };
                Canvas.SetTop(h, 2);
                return h;
            }
            var startHandle = MakeHandle();
            var endHandle = MakeHandle();
            Canvas.SetLeft(startHandle, Math.Max(0, left - 5));
            Canvas.SetLeft(endHandle, Math.Max(0, Math.Min(_tlWidth - 10, left + w - 5)));
            canvas.Children.Add(startHandle);
            canvas.Children.Add(endHandle);

            var marker = new Rectangle { Width = 2, Height = 24, Fill = UiKit.Playhead, IsHitTestVisible = false };
            Canvas.SetTop(marker, 0);
            canvas.Children.Add(marker);
            _playheadMarkers.Add((canvas, marker));
            _tlParts[l] = (canvas, fullBar, bar, startHandle, endHandle);

            bar.PointerPressed += (s, e) => TimelineBarDown(l, TimelineDragMode.Move, e);
            startHandle.PointerPressed += (s, e) => TimelineBarDown(l, TimelineDragMode.TrimStart, e);
            endHandle.PointerPressed += (s, e) => TimelineBarDown(l, TimelineDragMode.ResizeEnd, e);
            canvas.PointerMoved += TimelineMouseMove;
            canvas.PointerReleased += TimelineMouseUp;
            canvas.PointerPressed += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, canvas)) SelectLayer(l);
            };
            _tlRows.Children.Add(row);
        }
    }


    private void TimelineBarDown(Layer layer, TimelineDragMode mode, PointerRoutedEventArgs e)
    {
        if (!_tlParts.TryGetValue(layer, out var cur)) return;
        if (!e.GetCurrentPoint(cur.Canvas).Properties.IsLeftButtonPressed) return;
        if (!ReferenceEquals(layer, _selected)) SelectLayer(layer);
        _tlTotal = Math.Max(0.1, Timing.Total(_p));
        if (!_tlParts.TryGetValue(layer, out var parts)) return;
        _tlRow = parts.Canvas;
        _tlLayer = layer;
        _tlFullBar = parts.FullBar;
        _tlBar = parts.Bar;
        _tlStartHandle = parts.StartHandle;
        _tlEndHandle = parts.EndHandle;
        _tlMode = mode;
        _tlPushed = false;
        _tlEndFixed = layer.Start + Math.Max(0.05, layer.Length);
        _tlInitStart = layer.Start;
        _tlInitLength = layer.Length;
        _tlInitTrim = Math.Max(0, layer.TrimStart);
        _tlInitBase = layer.BaseDuration;
        _tlInitSpeed = Math.Max(0.05, layer.Speed);
        var pos = e.GetCurrentPoint(_tlRow).Position;
        _tlGrab = mode == TimelineDragMode.Move ? pos.X - Clamp(layer.Start, 0, _tlTotal) / _tlTotal * _tlWidth : 0;
        bool cap = _tlRow.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void TimelineMouseMove(object sender, PointerRoutedEventArgs e)
    {
        if (_tlLayer == null || !ReferenceEquals(sender, _tlRow)) return;
        if (!e.GetCurrentPoint(_tlRow).Properties.IsLeftButtonPressed)
        {
            TimelineEndDrag(sender);
            return;
        }
        double x = e.GetCurrentPoint(_tlRow).Position.X;
        var l = _tlLayer;
        double total = _tlTotal;
        if (_tlMode == TimelineDragMode.TrimStart)
        {
            double speed = _tlInitSpeed;
            double maxStartByEnd = Math.Max(0, _tlEndFixed - 0.05);
            double targetStart = Clamp(x / _tlWidth * total, 0, total);
            if (_tlInitBase > 0)
            {
                // 左柄 = 裁剪开始（AE 式）：拖动直接改 TrimStart，元素完整范围左端不动，
                // 被裁掉的部分在时间条上以暗淡色保留，向左拖回即可恢复。
                double minStart = Math.Max(0, _tlInitStart - _tlInitTrim / speed);
                targetStart = Clamp(targetStart, minStart, Math.Max(minStart, maxStartByEnd));
                double maxTrim = Math.Max(0, _tlInitBase - 0.001);
                double trim = _tlInitTrim + (targetStart - _tlInitStart) * speed;
                trim = Clamp(trim, 0, maxTrim);
                double ns = _tlInitStart + (trim - _tlInitTrim) / speed;
                ns = Clamp(ns, 0, maxStartByEnd);
                double nl = Clamp(_tlEndFixed - ns, 0.05, 1800);
                if (Math.Abs(trim - l.TrimStart) > 1e-9 || Math.Abs(ns - l.Start) > 1e-9 || Math.Abs(nl - l.Length) > 1e-9)
                {
                    if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                    l.TrimStart = trim;
                    l.Start = ns;
                    l.Length = nl;
                }
            }
            else
            {
                // 静态图没有源素材可裁，左柄只收短可见起点（End 固定）
                double ns = Clamp(targetStart, _tlInitStart, Math.Max(_tlInitStart, maxStartByEnd));
                double nl = Clamp(_tlEndFixed - ns, 0.05, 1800);
                if (Math.Abs(ns - l.Start) > 1e-9 || Math.Abs(nl - l.Length) > 1e-9)
                {
                    if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                    l.Start = ns;
                    l.Length = nl;
                }
            }
        }
        else if (_tlMode == TimelineDragMode.ResizeEnd)
        {
            double len = Clamp(x / _tlWidth * total - l.Start, 0.05, 1800);
            if (len != l.Length)
            {
                if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                l.Length = len;
            }
        }
        else
        {
            double ns = Clamp((x - _tlGrab) / _tlWidth * total, 0, Math.Max(0, total - 0.01));
            if (Math.Abs(ns - l.Start) > 1e-9)
            {
                if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                l.Start = ns;
            }
        }

        // Update bar geometry live.
        UpdateTimelineBarGeometry(l);
        RefreshGeometryFields();
        ApplyTimeToAll();
    }

    private void TimelineMouseUp(object sender, PointerRoutedEventArgs e)
    {
        if (_tlLayer == null || !ReferenceEquals(sender, _tlRow)) return;
        TimelineEndDrag(sender);
    }

    private void TimelineEndDrag(object sender)
    {
        if (_tlLayer == null) return;
        if (sender is UIElement el && el.PointerCaptures != null && el.PointerCaptures.Count > 0) el.ReleasePointerCaptures();
        _tlLayer = null; _tlFullBar = null; _tlBar = null; _tlStartHandle = null; _tlEndHandle = null; _tlRow = null;
        _tlMode = TimelineDragMode.None;
        bool pushed = _tlPushed;
        _tlPushed = false;
        RebuildTimeline();
        RefreshFields();
        ApplyTimeToAll();
        if (pushed) SetStatus(L.T("已调整时间轴。"));
    }

    // ---------------------------------------------------------------- Import / relocate

    private void OnImport()
    {
        string filter = L.T("图片与视频") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.webm;*.mp4;*.mov;*.mkv;*.avi;*.m4v;*.ogv|" +
                        L.T("图片") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|" +
                        L.T("视频") + "|*.webm;*.mp4;*.mov;*.mkv;*.avi;*.m4v;*.ogv|" +
                        L.T("所有文件 (*.*)") + "|*.*";
        var files = DialogUtil.PickFiles(_main, L.T("导入图片或视频素材"), filter);
        if (files == null || files.Length == 0) return;
        _ = ImportFilesAsync(files);
    }

    private async Task ImportFilesAsync(string[] files)
    {
        if (files == null || files.Length == 0) return;

        int ok = 0, failed = 0;
        bool pushed = false;
        try
        {
            string previewDir = Path.Combine(AppState.ProjectDir, "preview");
            foreach (var raw in files)
            {
                string file = raw?.Trim('"') ?? "";
                if (file.Length == 0) { failed++; continue; }
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (!IsImageExt(ext) && !IsVideoExt(ext)) { failed++; continue; }
                if (!File.Exists(file)) { failed++; continue; }

                double duration = 0;
                int w = 0, h = 0;
                bool timed = false;
                if (ext == ".gif" || IsVideoExt(ext))
                {
                    var info = await Task.Run(() =>
                    {
                        double d; int ww, hh;
                        bool okp = FfmpegService.Probe(file, out d, out ww, out hh);
                        return (okp, d, ww, hh);
                    });
                    if (!info.okp)
                    {
                        failed++;
                        continue;
                    }
                    duration = Math.Max(0, info.d);
                    w = info.ww; h = info.hh;
                    timed = duration > 0;
                }
                else
                {
                    if (!MediaUtil.TryGetImageSize(file, out var iw, out var ih)) { failed++; continue; }
                    w = iw; h = ih;
                }

                if (!pushed) { PushHistory(); pushed = true; }

                double defaultLen = timed
                    ? Clamp(duration, 0.05, 1800)
                    : Clamp(_p.TimelineDuration > 0 ? _p.TimelineDuration : Timing.Total(_p), 0.05, 1800);

                string id = Guid.NewGuid().ToString("N");
                string preview = "";
                if (timed)
                {
                    try
                    {
                        Directory.CreateDirectory(previewDir);
                        string ppath = Path.Combine(previewDir, id + ".png");
                        double at = Math.Min(0.5, duration * 0.2);
                        bool ffOk = await Task.Run(() => FfmpegService.ExtractFrame(file, ppath, at));
                        if (ffOk && File.Exists(ppath)) preview = ppath;
                    }
                    catch { }
                }

                double aspect = w > 0 && h > 0 ? w / h : 1.0;
                double cw = _p.CanvasWidth, ch = _p.CanvasHeight;
                double lw = 0.5;
                double lh = lw * (cw / ch) / aspect;
                if (lh > 0.95) { lh = 0.95; lw = lh * aspect / (cw / ch); }
                lw = Clamp(lw, 0.02, 0.95);
                lh = Clamp(lh, 0.02, 0.95);

                var layer = new Layer
                {
                    Id = id,
                    Name = Path.GetFileNameWithoutExtension(file),
                    SourcePath = file,
                    SourceAspect = aspect,
                    X = (1 - lw) / 2,
                    Y = (1 - lh) / 2,
                    Width = lw,
                    Height = lh,
                    Start = 0,
                    Speed = 1,
                    BaseDuration = timed ? duration : 0,
                    Length = defaultLen,
                    TrimStart = 0,
                    Opacity = 1,
                    Visible = true,
                    Locked = false,
                    PreviewPath = preview,
                };
                _p.Layers.Add(layer);
                _selected = layer;
                ok++;
            }
        }
        finally
        {
        }

        if (ok > 0)
        {
            RebuildAll();
            string msg = L.F("已导入 {0} 个素材。", ok);
            if (failed > 0) msg += " " + L.F("{0} 个素材未能读取（时长/尺寸未知或格式不支持）。", failed);
            SetStatus(msg);
        }
        else
        {
            UiKit.ShowError(_main, L.T("导入失败"),
                L.T("没有素材被导入。请确认文件格式受支持且（对视频/GIF）ffmpeg 可以读取其时长。"));
        }
    }

    private void OnRelocate()
    {
        if (_selected == null) return;
        string filter = L.T("图片与视频") + "|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.webm;*.mp4;*.mov;*.mkv;*.avi;*.m4v;*.ogv|" +
                        L.T("所有文件 (*.*)") + "|*.*";
        var file = DialogUtil.PickFile(_main, L.T("重新指定素材文件"), filter);
        if (string.IsNullOrWhiteSpace(file)) return;
        string ext = Path.GetExtension(file).ToLowerInvariant();
        if (!IsImageExt(ext) && !IsVideoExt(ext))
        {
            UiKit.ShowError(_main, L.T("不支持的素材"), L.T("不支持的素材格式。"));
            return;
        }
        double duration = 0;
        int w = 0, h = 0;
        bool timed = false;
        if (ext == ".gif" || IsVideoExt(ext))
        {
            if (!FfmpegService.Probe(file, out duration, out w, out h))
            {
                UiKit.ShowError(_main, L.T("素材读取失败"), L.T("无法读取该视频/GIF 的时长或尺寸。"));
                return;
            }
            duration = Math.Max(0, duration);
            timed = duration > 0;
        }
        else
        {
            MediaUtil.TryGetImageSize(file, out w, out h);
        }
        PushHistory();
        var l = _selected;
        l.SourcePath = file;
        l.SourceAspect = w > 0 && h > 0 ? w / (double)h : 0;
        l.BaseDuration = timed ? duration : 0;
        l.PreviewPath = "";
        l.Missing = !File.Exists(file);
        l.TrimStart = Clamp(l.TrimStart, 0, l.BaseDuration);
        InvalidateMedia(l);
        try
        {
            string oldFrames = Path.Combine(AppState.ProjectDir, "preview_frames", l.Id);
            if (Directory.Exists(oldFrames)) Directory.Delete(oldFrames, true);
        }
        catch { }
        if (timed)
        {
            try
            {
                string previewDir = Path.Combine(AppState.ProjectDir, "preview");
                Directory.CreateDirectory(previewDir);
                string ppath = Path.Combine(previewDir, l.Id + ".png");
                if (FfmpegService.ExtractFrame(file, ppath, Math.Min(0.5, duration * 0.2)) && File.Exists(ppath))
                    l.PreviewPath = ppath;
            }
            catch { }
        }
        RebuildCanvas();
        RefreshFields();
        RebuildTimeline();
        SetStatus(L.T("已重新指定素材。"));
    }

    // ---------------------------------------------------------------- Commands

    private void SetStatus(string text) => _main.SetStatus(text);

    private bool SaveProject()
    {
        if (!TryApplyFields(true)) return false;
        try
        {
            ProjectService.Save(_p, AppState.ProjectDir);
            ConfigService.RememberProject(_p, AppState.ProjectFile ?? "");
            _main.RefreshHeader();
            return true;
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("保存失败"), ex.Message);
            return false;
        }
    }

    private void OnSave()
    {
        if (!TryApplyFields(true)) return;
        if (SaveProject())
            SetStatus(L.F("工程已保存：{0}", AppState.ProjectFile));
    }

    private void OnExport()
    {
        if (!TryApplyFields(true)) return;
        if (!SaveProject()) return;
        _main.ShowExport();
    }
}

