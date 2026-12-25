using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace Baps;

public class EditorPanel : UserControl
{
    private readonly MainWindow _main;
    private Project _p;

    private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
    private static readonly string[] VideoExts = { ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv" };
    // Canvas
    private readonly Canvas _stage = new()
    {
        Background = Brushes.Transparent,
        ClipToBounds = true,
        Focusable = true,
        AllowDrop = true,
    };
    private double _stageW = 640;
    private double _stageH = 480;
    private readonly Dictionary<string, LayerVisual> _layerVisuals = new();
    private ScrollViewer _canvasScroll = null!;
    private Rectangle _bgRect;
    private Image _uvImage;
    private double _scale = 1.0;
    private bool _fitMode = true;
    private TextBlock _zoomLabel = null!;
    private readonly Dictionary<string, LayerMedia> _medias = new();

    // Symmetry tool
    private Border _symCard = null!;
    private RadioButton _symHorizRadio = null!, _symVertRadio = null!;
    private TextBox _symPosBox = null!;
    private Button _symApplyBtn = null!, _symDeleteBtn = null!;
    private ComboBox _symModeCombo = null!;
    private WrapPanel _symLayerPanel = null!;
    private TextBlock _symHint = null!;
    private Line _symLine;
    private readonly List<SymmetryVisual> _symVisuals = new();
    private bool _symSync;

    // Right panel
    private readonly ListBox _layerList = new() { Height = 170, FontSize = 12 };
    private readonly StackPanel _propsPanel = new();
    private readonly TextBox _name = UiKit.Input("", 210);
    private readonly TextBox _x = UiKit.Input("", 62);
    private readonly TextBox _y = UiKit.Input("", 62);
    private readonly TextBox _w = UiKit.Input("", 62);
    private readonly TextBox _h = UiKit.Input("", 62);
    private readonly TextBox _start = UiKit.Input("", 62);
    private readonly TextBox _length = UiKit.Input("", 62);
    private readonly TextBox _trim = UiKit.Input("", 62);
    private readonly TextBox _speed = UiKit.Input("", 62);
    private readonly TextBox _opacity = UiKit.Input("", 62);
    private readonly CheckBox _chkVisible = new() { Content = L.T("可见"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly CheckBox _chkLocked = new() { Content = L.T("锁定"), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _rotation = UiKit.Input("", 62);
    private readonly CheckBox _chkFlipH = new() { Content = L.T("水平镜像"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly CheckBox _chkFlipV = new() { Content = L.T("垂直镜像"), VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _loopCombo = UiKit.Combo(170);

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
    private readonly TextBlock _totalInfo = UiKit.Hint("");
    private const double TlWidth = 600;
    private double _tlTotal = 1;
    private Canvas _tlRow = null!;
    private Layer _tlLayer;
    private Rectangle _tlRect;
    private Rectangle _tlHandle;
    private bool _tlResize;
    private double _tlGrab;
    private bool _tlPushed;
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

    // State
    private Layer _selected;
    private Layer _dragLayer;
    private DragMode _dragMode = DragMode.None;
    private Point _dragStart;
    private double _dragInitX, _dragInitY, _dragInitW, _dragInitH;
    private bool _dragPushed;

    private enum DragMode { None, Move, Resize }

    private sealed class LayerMedia
    {
        public bool Animated;
        public bool IsVideo;
        public string SourcePath = "";
        public string[] VideoFrames;
        public bool Loading;
        public bool Failed;
        public double SourceDuration;
        public BitmapSource StaticImage;
        public bool StaticLoaded;
        public BitmapSource PosterImage;
        public bool PosterLoaded;
        // 翻转后的位图按 4 种翻转组合分别缓存：映射模式下本体与镜像图层共享同一份 LayerMedia。
        public readonly Dictionary<string, BitmapSource> StaticFlips = new();
        public readonly Dictionary<string, BitmapSource> PosterFlips = new();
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
        public TextBlock Placeholder;
        public Border Frame;
        public Border Handle;
        public LayerMedia Media;
        public ScaleTransform Scale;
        public RotateTransform Rotate;
        public string LastKey = "";
    }

    private sealed class LayerRow : Grid
    {
        public Layer Layer;
    }

    public EditorPanel(MainWindow main)
    {
        _main = main;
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
        if (Window.GetWindow(this) is Window w) w.PreviewKeyDown += OnWindowKey;
        Dispatcher.BeginInvoke(new Action(() => { if (_fitMode) UpdateStageLayout(); }), DispatcherPriority.Loaded);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is Window w) w.PreviewKeyDown -= OnWindowKey;
        PausePlayback();
    }

    private bool IsPropertyBox(TextBox tb) =>
        ReferenceEquals(tb, _name) || ReferenceEquals(tb, _x) || ReferenceEquals(tb, _y) ||
        ReferenceEquals(tb, _w) || ReferenceEquals(tb, _h) || ReferenceEquals(tb, _start) ||
        ReferenceEquals(tb, _length) || ReferenceEquals(tb, _trim) || ReferenceEquals(tb, _speed) ||
        ReferenceEquals(tb, _opacity) || ReferenceEquals(tb, _rotation);

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        var focused = Keyboard.FocusedElement;
        bool inText = focused is TextBox;
        bool inCombo = focused is ComboBox;
        bool onStage = _stage.IsKeyboardFocusWithin;

        if (e.Key == Key.Enter && focused is TextBox tb && !ctrl && !alt)
        {
            if (ReferenceEquals(tb, _tlDurationBox))
            {
                OnApplyTimeline();
                _stage.Focus();
                e.Handled = true;
                return;
            }
            if (IsPropertyBox(tb))
            {
                OnApplyFields();
                if (_selected != null) _stage.Focus();
                e.Handled = true;
                return;
            }
        }

        if (ctrl && e.Key == Key.S)
        {
            OnSave();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.Z && !inText)
        {
            if (shift) OnRedo(); else OnUndo();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.Y && !inText)
        {
            OnRedo();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.D && !inText)
        {
            OnDuplicateLayer();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && !inText && !inCombo)
        {
            OnRemoveLayer();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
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
            if (e.Key == Key.E && !inText && !inCombo)
            {
                OnExport();
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.Left || e.Key == Key.Right) && !inText && !inCombo)
            {
                StepFrame(e.Key == Key.Right ? 1 : -1);
                e.Handled = true;
                return;
            }
            if ((e.Key == Key.Up || e.Key == Key.Down) && !inText && !inCombo)
            {
                OnMoveLayer(e.Key == Key.Up ? 1 : -1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.OemPlus || e.Key == Key.Add)
            {
                ZoomBy(1.25);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
            {
                ZoomBy(1 / 1.25);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.D0 || e.Key == Key.NumPad0)
            {
                SetFitMode();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.D1 || e.Key == Key.NumPad1)
            {
                _fitMode = false;
                _scale = 1.0;
                UpdateStageLayout();
                e.Handled = true;
                return;
            }
        }
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None && !inText && !inCombo)
        {
            // Space is always play/pause, even when a toolbar button (for example
            // "上一帧") still has keyboard focus; otherwise pressing Space at 0 s
            // would re-activate that button and look like Play does nothing.
            OnPlayPause();
            e.Handled = true;
            return;
        }
        if (onStage && !ctrl && !alt)
        {
            if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)
            {
                double step = shift ? 0.001 : 0.01;
                if (e.Key == Key.Left) NudgeSelectedLayer(-step, 0);
                else if (e.Key == Key.Right) NudgeSelectedLayer(step, 0);
                else if (e.Key == Key.Up) NudgeSelectedLayer(0, -step);
                else NudgeSelectedLayer(0, step);
                e.Handled = true;
                return;
            }
            if (shift) return;
            if (e.Key == Key.Home)
            {
                SetCurrentTime(0);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.End)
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
        double nx = Clamp(l.X + dx, 0, Math.Max(0, 1 - l.Width));
        double ny = Clamp(l.Y + dy, 0, Math.Max(0, 1 - l.Height));
        if (Math.Abs(nx - l.X) < 1e-9 && Math.Abs(ny - l.Y) < 1e-9) return;
        PushHistory();
        l.X = nx;
        l.Y = ny;
        UpdateLayerVisual(l);
        RefreshGeometryFields();
        SetStatus(L.T("已微调图层位置。"));
    }

    // ---------------------------------------------------------------- UI

    private void BuildUi()
    {
        // Top toolbar
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        Button AddBtn(string text, bool primary, Action act)
        {
            var b = UiKit.Btn(text, primary, act);
            b.Margin = new Thickness(0, 0, 6, 5);
            b.Padding = new Thickness(10, 4, 10, 4);
            b.MinHeight = 30;
            b.FontSize = 12;
            toolbar.Children.Add(b);
            return b;
        }
        AddBtn(L.T("导入素材…"), true, OnImport);
        _undoBtn = AddBtn(L.T("撤销"), false, OnUndo);
        _undoBtn.ToolTip = "Ctrl+Z";
        _redoBtn = AddBtn(L.T("重做"), false, OnRedo);
        _redoBtn.ToolTip = "Ctrl+Y / Ctrl+Shift+Z";
        AddBtn(L.T("保存"), false, OnSave).ToolTip = "Ctrl+S";
        AddBtn(L.T("导出并打包…"), false, OnExport).ToolTip = "Ctrl+E";
        AddBtn(L.T("返回首页"), false, OnBack);
        var symBtn = AddBtn(L.T("对称工具"), false, OnToggleSymmetryPanel);
        symBtn.ToolTip = L.T("显示/隐藏对称线工具");
        var helpBtn = AddBtn(L.T("快捷键…"), false, () => _main.ShowShortcuts());
        helpBtn.ToolTip = "F1";

        // Canvas zoom row
        var viewRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        void AddViewLabel(string s)
        {
            var t = UiKit.Text(s, 12, false, UiKit.Muted);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 5, 0);
            viewRow.Children.Add(t);
        }

        Button ZoomBtn(string text, Action act)
        {
            var b = UiKit.Btn(text, false, act);
            b.Padding = new Thickness(8, 2, 8, 2);
            b.MinHeight = 26;
            b.FontSize = 12;
            b.Margin = new Thickness(0, 0, 4, 0);
            return b;
        }
        AddViewLabel(L.T("缩放"));
        viewRow.Children.Add(ZoomBtn("−", () => ZoomBy(1 / 1.25)));
        _zoomLabel = UiKit.Text("100%", 12, false, UiKit.Muted);
        _zoomLabel.VerticalAlignment = VerticalAlignment.Center;
        _zoomLabel.Margin = new Thickness(0, 0, 4, 0);
        _zoomLabel.MinWidth = 38;
        _zoomLabel.TextAlignment = TextAlignment.Right;
        viewRow.Children.Add(_zoomLabel);
        viewRow.Children.Add(ZoomBtn("+", () => ZoomBy(1.25)));
        var fitBtn = ZoomBtn(L.T("适应窗口"), SetFitMode);
        fitBtn.ToolTip = "Ctrl+0";
        viewRow.Children.Add(fitBtn);

        // Symmetry panel (hidden until the 对称工具 button is pressed)
        _symCard = BuildSymmetryCard();

        // Canvas host
        _stage.MouseDown += OnStageMouseDown;
        _stage.MouseMove += OnStageMouseMove;
        _stage.MouseUp += OnStageMouseUp;
        _stage.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        };
        _stage.Drop += OnFileDrop;

        var canvasGrid = new Grid { Background = UiKit.Brush("#2B2F36") };
        canvasGrid.Children.Add(_stage);
        _stage.HorizontalAlignment = HorizontalAlignment.Center;
        _stage.VerticalAlignment = VerticalAlignment.Center;
        _canvasScroll = new ScrollViewer
        {
            Background = UiKit.Brush("#2B2F36"),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = canvasGrid,
            Focusable = false,
        };
        _canvasScroll.SizeChanged += (_, __) =>
        {
            double vw = _canvasScroll.ActualWidth - 8;
            double vh = _canvasScroll.ActualHeight - 8;
            canvasGrid.MinWidth = Math.Max(0, vw);
            canvasGrid.MinHeight = Math.Max(0, vh);
            if (_fitMode) UpdateStageLayout();
        };
        _canvasScroll.PreviewMouseWheel += OnCanvasWheel;
        var canvasHost = new Border
        {
            Background = UiKit.Brush("#2B2F36"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            Child = _canvasScroll,
            MinHeight = 220,
            AllowDrop = true,
        };
        canvasHost.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effects = DragDropEffects.Copy;
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        };
        canvasHost.Drop += OnFileDrop;

        // Timeline
        var tlHead = new WrapPanel { Margin = new Thickness(0, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        tlHead.Children.Add(UiKit.Text(L.T("时间轴"), 14, true, UiKit.Ink));
        var tlHint = UiKit.Text(L.T("拖动条形改开始时间；拖动右端改长度。"), 11, false, UiKit.Muted);
        tlHint.VerticalAlignment = VerticalAlignment.Center;
        tlHint.Margin = new Thickness(10, 0, 0, 0);
        tlHead.Children.Add(tlHint);

        var tlTransport = new WrapPanel { Margin = new Thickness(0, 2, 0, 4), VerticalAlignment = VerticalAlignment.Center };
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
        prevBtn.ToolTip = "Ctrl+Left";
        _playBtn = TransportBtn(L.T("播放"), OnPlayPause);
        _playBtn.ToolTip = L.T("空格");
        var nextBtn = TransportBtn(L.T("下一帧"), () => StepFrame(1));
        nextBtn.ToolTip = "Ctrl+Right";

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
        _tlDurationBox.Width = 64;
        tlControls.Children.Add(_tlDurationBox);
        var applyTl = UiKit.Btn(L.T("应用"), false, OnApplyTimeline);
        applyTl.Margin = new Thickness(0, 0, 0, 0);
        applyTl.Padding = new Thickness(10, 3, 10, 3);
        applyTl.MinHeight = 26;
        tlControls.Children.Add(applyTl);
        _totalInfo.Margin = new Thickness(10, 0, 0, 0);
        _totalInfo.VerticalAlignment = VerticalAlignment.Center;
        tlControls.Children.Add(_totalInfo);

        var tlScroll = new ScrollViewer
        {
            MaxHeight = 150,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _tlRows,
        };
        var timelineCard = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 8, 0, 0),
            Child = new StackPanel { Children = { tlHead, tlTransport, tlControls, tlScroll } },
        };

        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(toolbar, 0); leftGrid.Children.Add(toolbar);
        Grid.SetRow(viewRow, 1); leftGrid.Children.Add(viewRow);
        Grid.SetRow(_symCard, 2); leftGrid.Children.Add(_symCard);
        Grid.SetRow(canvasHost, 3); leftGrid.Children.Add(canvasHost);
        Grid.SetRow(timelineCard, 4); leftGrid.Children.Add(timelineCard);
        leftGrid.Margin = new Thickness(0, 0, 12, 0);

        // Right panel
        var layersTitle = UiKit.Text(L.T("图层（从上到下 = 从前到后）"), 14, true);
        _layerList.SelectionChanged += OnLayerSelectionChanged;
        var listBorder = new Border
        {
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 6, 0, 6),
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
        AddListBtn(L.T("上移"), () => OnMoveLayer(1)).ToolTip = "Ctrl+Up";
        AddListBtn(L.T("下移"), () => OnMoveLayer(-1)).ToolTip = "Ctrl+Down";
        AddListBtn(L.T("复制"), OnDuplicateLayer).ToolTip = "Ctrl+D";
        AddListBtn(L.T("移除"), OnRemoveLayer).ToolTip = "Delete";
        AddListBtn(L.T("重新指定素材…"), OnRelocate);

        // Fields
        _propsPanel.Children.Add(UiKit.H2(L.T("选中图层属性")));
        _propsPanel.Children.Add(UiKit.FormRow(L.T("名称"), _name, 90));

        FrameworkElement Pair(FrameworkElement a, FrameworkElement b)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(a, 0); g.Children.Add(a);
            Grid.SetColumn(b, 1); g.Children.Add(b);
            return g;
        }
        _propsPanel.Children.Add(Pair(UiKit.FormRow(L.T("X (%)"), _x, 68), UiKit.FormRow(L.T("Y (%)"), _y, 68)));
        _propsPanel.Children.Add(Pair(UiKit.FormRow(L.T("宽 (%)"), _w, 68), UiKit.FormRow(L.T("高 (%)"), _h, 68)));
        _propsPanel.Children.Add(Pair(UiKit.FormRow(L.T("开始(秒)"), _start, 62), UiKit.FormRow(L.T("长度(秒)"), _length, 62)));
        _propsPanel.Children.Add(Pair(UiKit.FormRow(L.T("裁剪(秒)"), _trim, 62), UiKit.FormRow(L.T("速度(倍)"), _speed, 62)));
        _propsPanel.Children.Add(UiKit.FormRow(L.T("不透明度(%)"), _opacity, 90));
        _propsPanel.Children.Add(UiKit.FormRow(L.T("旋转(°)"), _rotation, 90));

        var flipRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        flipRow.Children.Add(_chkFlipH);
        flipRow.Children.Add(_chkFlipV);
        _propsPanel.Children.Add(flipRow);

        _loopCombo.Items.Clear();
        _loopCombo.Items.Add(L.T("循环播放"));
        _loopCombo.Items.Add(L.T("播完停在最后一帧"));
        _loopCombo.SelectedIndex = 0;
        _propsPanel.Children.Add(UiKit.FormRow(L.T("动画播放"), _loopCombo, 90));

        var chkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
        chkRow.Children.Add(_chkVisible);
        chkRow.Children.Add(_chkLocked);
        _propsPanel.Children.Add(chkRow);
        _chkVisible.Click += (_, __) => OnToggleFlag(true);
        _chkLocked.Click += (_, __) => OnToggleFlag(false);

        var apply = UiKit.Btn(L.T("应用属性"), true, OnApplyFields);
        apply.ToolTip = "Enter";
        _propsPanel.Children.Add(apply);
        var hint = UiKit.Hint(L.T(
            "位置/大小用画布百分比；X/Y 为左上角；旋转角度顺时针为正，镜像按图层中心翻转。\n" +
            "每层长度必须大于 0 秒；工程时间轴上方设置工程总时长。\n" +
            "动画素材可选择循环播放，或播完后停在最后一帧。不透明度为 0–100%。\n" +
            "锁定的图层不能在画布上拖动或缩放。"));
        hint.Margin = new Thickness(0, 10, 0, 0);
        _propsPanel.Children.Add(hint);

        var rightPanel = new StackPanel();
        rightPanel.Children.Add(layersTitle);
        rightPanel.Children.Add(listBorder);
        rightPanel.Children.Add(orderBtns);
        rightPanel.Children.Add(_propsPanel);

        var rightScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Padding = new Thickness(12), Child = rightPanel },
        };
        var rightCard = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = rightScroll,
        };

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        Grid.SetColumn(leftGrid, 0); root.Children.Add(leftGrid);
        Grid.SetColumn(rightCard, 1); root.Children.Add(rightCard);
        Content = root;
    }

    private Border BuildSymmetryCard()
    {
        _symHorizRadio = new RadioButton
        {
            Content = L.T("水平居中（上下对称）"),
            GroupName = "symAxis",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 2, 0),
            FontSize = 12,
        };
        _symVertRadio = new RadioButton
        {
            Content = L.T("垂直居中（左右对称）"),
            GroupName = "symAxis",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 2, 0),
            FontSize = 12,
            IsChecked = true,
        };
        _symPosBox = UiKit.Input("50", 52);
        _symPosBox.Width = 56;
        _symPosBox.VerticalAlignment = VerticalAlignment.Center;

        _symApplyBtn = UiKit.Btn(L.T("创建对称线"), true, OnApplySymmetry);
        _symApplyBtn.Padding = new Thickness(10, 3, 10, 3);
        _symApplyBtn.MinHeight = 28;
        _symApplyBtn.FontSize = 12;
        _symApplyBtn.Margin = new Thickness(0, 0, 5, 0);
        _symDeleteBtn = UiKit.Btn(L.T("删除对称线"), false, OnDeleteSymmetry);
        _symDeleteBtn.Padding = new Thickness(10, 3, 10, 3);
        _symDeleteBtn.MinHeight = 28;
        _symDeleteBtn.FontSize = 12;
        _symDeleteBtn.Margin = new Thickness(0, 0, 5, 0);

        _symModeCombo = UiKit.Combo(140);
        _symModeCombo.Items.Add(L.T("映射模式"));
        _symModeCombo.Items.Add(L.T("克隆模式"));
        _symModeCombo.SelectedIndex = 0;
        _symModeCombo.VerticalAlignment = VerticalAlignment.Center;
        _symModeCombo.SelectionChanged += (_, __) => OnSymmetryModeChanged();

        _symHint = UiKit.Hint("");
        _symHint.Margin = new Thickness(0, 2, 0, 2);

        _symLayerPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 2, 0, 2),
        };

        var lineRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
        var lineLbl = UiKit.Text(L.T("对称线"), 12, true, UiKit.Ink);
        lineLbl.VerticalAlignment = VerticalAlignment.Center;
        lineRow.Children.Add(lineLbl);
        lineRow.Children.Add(_symHorizRadio);
        lineRow.Children.Add(_symVertRadio);
        var posLbl = UiKit.Text(L.T("位置(%)"), 12, false, UiKit.Muted);
        posLbl.VerticalAlignment = VerticalAlignment.Center;
        posLbl.Margin = new Thickness(8, 0, 4, 0);
        lineRow.Children.Add(posLbl);
        lineRow.Children.Add(_symPosBox);
        var gap = new Border { Width = 8 };
        lineRow.Children.Add(gap);
        lineRow.Children.Add(_symApplyBtn);
        lineRow.Children.Add(_symDeleteBtn);

        var modeRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) };
        var modeLbl = UiKit.Text(L.T("模式"), 12, false, UiKit.Muted);
        modeLbl.VerticalAlignment = VerticalAlignment.Center;
        modeLbl.Margin = new Thickness(0, 0, 5, 0);
        modeRow.Children.Add(modeLbl);
        modeRow.Children.Add(_symModeCombo);

        var layerScroll = new ScrollViewer
        {
            MaxHeight = 72,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _symLayerPanel,
        };

        var stack = new StackPanel();
        stack.Children.Add(lineRow);
        stack.Children.Add(modeRow);
        stack.Children.Add(_symHint);
        stack.Children.Add(layerScroll);

        _symHorizRadio.Checked += (_, __) => UpdateSymmetryHint();
        _symVertRadio.Checked += (_, __) => UpdateSymmetryHint();

        return new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 0, 0, 8),
            Child = stack,
            Visibility = Visibility.Collapsed,
        };
    }

    private void OnToggleSymmetryPanel()
    {
        if (_symCard == null) return;
        bool show = _symCard.Visibility != Visibility.Visible;
        _symCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) RefreshSymmetryUi();
        SetStatus(show ? L.T("已打开对称工具。") : L.T("已关闭对称工具。"));
    }

    private void UpdateSymmetryHint()
    {
        if (_symHint == null || _symModeCombo == null || _symVertRadio == null) return;
        bool horizontal = _symVertRadio.IsChecked != true;
        string pos = horizontal ? L.T("位置：0=顶部，100=底部。") : L.T("位置：0=左边，100=右边。");
        string mode = _symModeCombo.SelectedIndex == 1
            ? L.T("克隆模式：勾选后自动创建独立的对称图层。")
            : L.T("映射模式：对称结果跟随本体，不能单独调整。");
        _symHint.Text = pos + " " + mode;
    }

    private void RefreshSymmetryUi()
    {
        if (_p == null || _symCard == null) return;
        _p.Symmetry ??= new SymmetrySettings();
        var s = SymmetryUtil.Normalize(_p.Symmetry);
        _symSync = true;
        try
        {
            bool horizontal = s.Axis == SymmetryUtil.AxisHorizontal;
            _symHorizRadio.IsChecked = horizontal;
            _symVertRadio.IsChecked = !horizontal;
            _symPosBox.Text = (s.Position * 100.0).ToString("0.##", CultureInfo.InvariantCulture);
            _symModeCombo.SelectedIndex = s.Mode == SymmetryUtil.ModeClone ? 1 : 0;
            _symApplyBtn.Content = L.T(s.Enabled ? "更新对称线" : "创建对称线");
            _symDeleteBtn.IsEnabled = s.Enabled;
            _symModeCombo.IsEnabled = s.Enabled;
            _symLayerPanel.Children.Clear();
            if (!s.Enabled)
            {
                _symLayerPanel.Children.Add(UiKit.Hint(L.T("请先创建对称线，再选择要对称的元素。")));
            }
            else
            {
                string want = s.Mode == SymmetryUtil.ModeClone ? SymmetryUtil.ModeClone : SymmetryUtil.ModeMap;
                var lbl = UiKit.Text(L.T("对称元素："), 12, false, UiKit.Muted);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                _symLayerPanel.Children.Add(lbl);
                for (int i = _p.Layers.Count - 1; i >= 0; i--)
                {
                    var l = _p.Layers[i];
                    if (l == null) continue;
                    var layer = l;
                    var cb = new CheckBox
                    {
                        Content = l.Name ?? "",
                        IsChecked = l.Symmetry == want,
                        FontSize = 12,
                        Margin = new Thickness(6, 1, 8, 1),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = want == SymmetryUtil.ModeClone
                            ? L.T("勾选后创建独立的对称克隆图层")
                            : L.T("勾选后映射到对称位置（跟随本体）"),
                    };
                    cb.Click += (_, __) => OnSymmetryLayerToggled(layer, cb.IsChecked == true);
                    _symLayerPanel.Children.Add(cb);
                }
            }
            UpdateSymmetryHint();
        }
        finally
        {
            _symSync = false;
        }
    }

    private void OnApplySymmetry()
    {
        if (_p == null) return;
        if (!TryParseNum(_symPosBox, L.T("位置(%)"), out var v)) return;
        if (v < 0 || v > 100)
        {
            UiKit.ShowError(_main, L.T("输入无效"), L.T("位置(%) 必须在 0 到 100 之间。"));
            return;
        }
        var s = _p.Symmetry ??= new SymmetrySettings();
        string axis = _symVertRadio.IsChecked == true ? SymmetryUtil.AxisVertical : SymmetryUtil.AxisHorizontal;
        double pos = Math.Clamp(v / 100.0, 0, 1);
        if (s.Enabled && s.Axis == axis && Math.Abs(s.Position - pos) < 1e-9)
        {
            SetStatus(L.T("对称线未变化。"));
            return;
        }
        PushHistory();
        s.Enabled = true;
        s.Axis = axis;
        s.Position = pos;
        RebuildCanvas();
        RefreshSymmetryUi();
        SetStatus(L.T("已应用对称线。"));
    }

    private void OnDeleteSymmetry()
    {
        if (_p == null) return;
        var s = _p.Symmetry;
        if (s == null || !s.Enabled) return;
        PushHistory();
        s.Enabled = false;
        foreach (var l in _p.Layers)
            if (l != null) l.Symmetry = "";
        RebuildAll();
        RefreshSymmetryUi();
        SetStatus(L.T("已删除对称线。"));
    }

    private void OnSymmetryModeChanged()
    {
        if (_symSync || _p == null || _symModeCombo == null) return;
        var s = _p.Symmetry ??= new SymmetrySettings();
        if (!s.Enabled)
        {
            UpdateSymmetryHint();
            return;
        }
        string mode = _symModeCombo.SelectedIndex == 1 ? SymmetryUtil.ModeClone : SymmetryUtil.ModeMap;
        if (s.Mode == mode)
        {
            UpdateSymmetryHint();
            return;
        }
        PushHistory();
        s.Mode = mode;
        RebuildCanvas();
        RefreshSymmetryUi();
        SetStatus(L.T("已切换对称模式。"));
    }

    private void OnSymmetryLayerToggled(Layer l, bool on)
    {
        if (_symSync || _p == null || l == null) return;
        var s = _p.Symmetry ??= new SymmetrySettings();
        if (!s.Enabled)
        {
            RefreshSymmetryUi();
            return;
        }
        string mode = s.Mode == SymmetryUtil.ModeClone ? SymmetryUtil.ModeClone : SymmetryUtil.ModeMap;
        if (mode == SymmetryUtil.ModeMap)
        {
            string next = on ? SymmetryUtil.ModeMap : (l.Symmetry == SymmetryUtil.ModeMap ? "" : l.Symmetry);
            if (l.Symmetry == next)
            {
                RefreshSymmetryUi();
                return;
            }
            PushHistory();
            l.Symmetry = next;
            RebuildCanvas();
            RefreshSymmetryUi();
            SetStatus(on ? L.T("已把图层映射到对称位置。") : L.T("已取消对称映射。"));
            return;
        }

        if (on)
        {
            if (l.Symmetry == SymmetryUtil.ModeClone)
            {
                RefreshSymmetryUi();
                return;
            }
            var copy = SymmetryUtil.MirroredLayer(l, s, keepId: false);
            if (copy == null) return;
            PushHistory();
            string baseName = string.IsNullOrWhiteSpace(l.Name) ? L.T("图层") : l.Name;
            copy.Name = baseName + " " + L.T("对称副本");
            l.Symmetry = SymmetryUtil.ModeClone;
            int idx = _p.Layers.IndexOf(l);
            if (idx < 0) _p.Layers.Add(copy);
            else _p.Layers.Insert(idx + 1, copy);
            _selected = copy;
            RebuildAll();
            RefreshSymmetryUi();
            SetStatus(L.T("已创建对称克隆图层。"));
        }
        else
        {
            if (l.Symmetry != SymmetryUtil.ModeClone)
            {
                RefreshSymmetryUi();
                return;
            }
            PushHistory();
            l.Symmetry = "";
            RefreshSymmetryUi();
            SetStatus(L.T("已取消对称克隆标记（克隆图层保留，可单独删除）。"));
        }
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            _ = ImportFilesAsync(files);
        }
    }

    private void OnCanvasWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;
        ZoomBy(e.Delta > 0 ? 1.1 : 1 / 1.1);
    }

    private void ZoomBy(double factor)
    {
        _fitMode = false;
        _scale = Math.Clamp(_scale * factor, 0.05, 5.0);
        UpdateStageLayout();
    }

    private void SetFitMode()
    {
        _fitMode = true;
        UpdateStageLayout();
    }

    private void OnTimeSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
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

    private void OnPlayTick(object sender, EventArgs e)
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
        double x = Clamp(_currentTime / total, 0, 1) * TlWidth;
        foreach (var (_, line) in _playheadMarkers)
            Canvas.SetLeft(line, Math.Clamp(x - 1, 0, TlWidth - 2));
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
    }

    private static bool IsVideoExt(string ext) => VideoExts.Contains(ext ?? "", StringComparer.OrdinalIgnoreCase);
    private static bool IsImageExt(string ext) => ImageExts.Contains(ext ?? "", StringComparer.OrdinalIgnoreCase);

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
        UpdateTotalInfo();
        SyncTimeUi();
        UpdatePlayheadUI();
        RefreshSymmetryUi();
    }

    private void UpdateTotalInfo()
    {
        _totalInfo.Text = L.F("工程总时长：{0:0.00} 秒", Timing.Total(_p));
    }

    private void RebuildCanvas()
    {
        ComputeStageSize();
        _stage.Children.Clear();
        _layerVisuals.Clear();
        _symVisuals.Clear();
        _symLine = null;

        _bgRect = new Rectangle { Width = _stageW, Height = _stageH, Fill = Brushes.Black };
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
        AddSymmetryLineVisual();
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
        var grid = new Grid
        {
            Width = Math.Max(2, l.Width * _stageW),
            Height = Math.Max(2, l.Height * _stageH),
            Opacity = Clamp(l.Opacity, 0, 1),
            Visibility = Visibility.Collapsed,
            ClipToBounds = true,
        };
        Canvas.SetLeft(grid, l.X * _stageW);
        Canvas.SetTop(grid, l.Y * _stageH);

        var img = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        grid.Children.Add(img);

        var ph = MakePlaceholder("");
        ph.Visibility = Visibility.Collapsed;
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
            Placeholder = ph,
            Frame = frame,
            Handle = handle,
            Media = l.Visible ? GetOrCreateMedia(l) : null,
        };
        // Mirroring is applied to the bitmap shown in the preview (see FlipForPreview),
        // not through a negative scale transform. A negative RenderTransform made the
        // video/GIF layers unreliable in the live preview on some systems, so the
        // grid itself stays unmirrored and the handle/resize math stays simple.
        var scale = new ScaleTransform(1, 1);
        var rotate = new RotateTransform(l.Rotation);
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
        if (source == null || _p?.Symmetry == null) return;
        if (!SymmetryUtil.IsMapActive(_p)) return;
        if (SymmetryUtil.NormalizeMode(source.Symmetry) != SymmetryUtil.ModeMap) return;
        var mirrored = SymmetryUtil.MirroredLayer(source, _p.Symmetry, keepId: true);
        if (mirrored == null) return;
        mirrored.Symmetry = "";
        var v = CreateLayerVisual(mirrored);
        if (v == null) return;
        ApplyVisualGeometry(mirrored, v);
        _symVisuals.Add(new SymmetryVisual { Source = source, Mirrored = mirrored, Visual = v });
    }

    private void AddSymmetryLineVisual()
    {
        _symLine = null;
        if (_p?.Symmetry == null || !_p.Symmetry.Enabled) return;
        var line = new Line
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0x6A, 0x00)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 6, 4 },
            IsHitTestVisible = false,
        };
        _symLine = line;
        UpdateSymmetryLineGeometry();
        _stage.Children.Add(line);
    }

    private void UpdateSymmetryLineGeometry()
    {
        if (_symLine == null || _p?.Symmetry == null) return;
        var s = SymmetryUtil.Normalize(_p.Symmetry);
        if (s.Axis == SymmetryUtil.AxisHorizontal)
        {
            double y = s.Position * _stageH;
            _symLine.X1 = 0; _symLine.X2 = _stageW;
            _symLine.Y1 = y; _symLine.Y2 = y;
        }
        else
        {
            double x = s.Position * _stageW;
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
            var mirrored = SymmetryUtil.MirroredLayer(source, _p.Symmetry, keepId: true);
            if (mirrored == null) continue;
            mirrored.Symmetry = "";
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
        if (Directory.Exists(dir))
        {
            var existing = Directory.GetFiles(dir, "*.jpg").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (existing.Length > 0)
            {
                m.VideoFrames = existing;
                return;
            }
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
            Dispatcher.BeginInvoke(new Action(() =>
            {
                m.Loading = false;
                if (!ok || count <= 0)
                {
                    m.Failed = true;
                    return;
                }
                try { m.VideoFrames = Directory.GetFiles(dir, "*.jpg").OrderBy(x => x, StringComparer.Ordinal).ToArray(); }
                catch { m.Failed = true; return; }
                if (_p != null && _p.Layers.Contains(l) && _medias.TryGetValue(id, out var cur) && ReferenceEquals(cur, m))
                {
                    ApplyTimeToLayer(l);
                    ApplyMirrorVisualsFor(l);
                }
            }));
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
            v.Img.Source = img;
            v.LastKey = key;
        }
        v.Img.Visibility = Visibility.Visible;
        v.Placeholder.Visibility = Visibility.Collapsed;
    }

    private void SetVisualPlaceholder(LayerVisual v, string text)
    {
        string key = "ph:" + text;
        if (v.LastKey != key)
        {
            v.Placeholder.Text = text;
            v.LastKey = key;
        }
        v.Placeholder.Visibility = Visibility.Visible;
        v.Img.Visibility = Visibility.Collapsed;
    }

    // Renders the mirror flag directly into the preview bitmap. Using a negative
    // RenderTransform on the layer grid could make video/GIF frames disappear from
    // the live preview (while export was still fine), so mirroring is done in pixels.
    private static BitmapSource FlipForPreview(BitmapSource src, bool flipH, bool flipV)
    {
        if (src == null || (!flipH && !flipV)) return src;
        var bgra = new FormatConvertedBitmap();
        bgra.BeginInit();
        bgra.Source = src;
        bgra.DestinationFormat = PixelFormats.Bgra32;
        bgra.EndInit();
        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        if (w <= 0 || h <= 0) return src;
        int stride = w * 4;
        byte[] px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);
        byte[] dst = new byte[px.Length];
        for (int y = 0; y < h; y++)
        {
            int sy = flipV ? h - 1 - y : y;
            if (!flipH)
            {
                Buffer.BlockCopy(px, sy * stride, dst, y * stride, stride);
            }
            else
            {
                int sb = sy * stride;
                int db = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int s = sb + (w - 1 - x) * 4;
                    int d = db + x * 4;
                    dst[d] = px[s];
                    dst[d + 1] = px[s + 1];
                    dst[d + 2] = px[s + 2];
                    dst[d + 3] = px[s + 3];
                }
            }
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, dst, stride);
        bmp.Freeze();
        return bmp;
    }

    private BitmapSource GetPoster(Layer l, LayerMedia m)
    {
        if (!m.PosterLoaded)
        {
            m.PosterImage = !string.IsNullOrEmpty(l.PreviewPath) && File.Exists(l.PreviewPath)
                ? MediaUtil.LoadImage(l.PreviewPath) : null;
            m.PosterLoaded = true;
        }
        return m.PosterImage;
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
        bool selectedForEdit = !mirror && !_playing && ReferenceEquals(l, _selected);
        bool show = l.Visible && (inWindow || selectedForEdit);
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
        string flipSuffix = (l.FlipH ? "h" : "-") + (l.FlipV ? "v" : "-");
        if (!m.Animated)
        {
            if (!m.StaticLoaded)
            {
                m.StaticImage = MediaUtil.LoadImage(source);
                m.StaticLoaded = true;
            }
            if (m.StaticImage == null) SetVisualPlaceholder(v, L.T("⚠ 素材无法预览"));
            else
            {
                if (!m.StaticFlips.TryGetValue(flipSuffix, out var flipped))
                {
                    flipped = FlipForPreview(m.StaticImage, l.FlipH, l.FlipV);
                    m.StaticFlips[flipSuffix] = flipped;
                }
                SetVisualImage(v, flipped, "static:" + flipSuffix);
            }
        }
        else if (m.IsVideo)
        {
            if (m.VideoFrames != null && m.VideoFrames.Length > 0)
            {
                double local = inWindow ? t - start : 0;
                double dur = l.BaseDuration > 0 ? l.BaseDuration : m.SourceDuration;
                if (dur <= 0) dur = m.VideoFrames.Length / (double)FfmpegService.PreviewFps;
                double st = LocalSourceTime(l, local, dur);
                int n = m.VideoFrames.Length;
                int idx = Math.Clamp((int)Math.Floor(st / Math.Max(1e-6, dur) * n), 0, n - 1);
                string key = "video:" + idx + ":" + flipSuffix;
                if (v.LastKey != key)
                {
                    var bmp = MediaUtil.LoadImage(m.VideoFrames[idx]);
                    if (bmp != null) SetVisualImage(v, FlipForPreview(bmp, l.FlipH, l.FlipV), key);
                    else SetVisualPlaceholder(v, L.T("⚠ 素材无法预览"));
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
                if (poster != null)
                {
                    if (!m.PosterFlips.TryGetValue(flipSuffix, out var pflip))
                    {
                        pflip = FlipForPreview(poster, l.FlipH, l.FlipV);
                        m.PosterFlips[flipSuffix] = pflip;
                    }
                    SetVisualImage(v, pflip, "poster:" + flipSuffix);
                }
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
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        };
    }

    private void ApplyVisualGeometry(Layer l, LayerVisual v)
    {
        Canvas.SetLeft(v.Root, l.X * _stageW);
        Canvas.SetTop(v.Root, l.Y * _stageH);
        v.Root.Width = Math.Max(2, l.Width * _stageW);
        v.Root.Height = Math.Max(2, l.Height * _stageH);
        v.Root.Opacity = Clamp(l.Opacity, 0, 1);
        // FlipH/FlipV are rendered into the preview bitmap; the grid only rotates.
        v.Rotate.Angle = l.Rotation;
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
        LayerRow selectedRow = null;
        for (int i = _p.Layers.Count - 1; i >= 0; i--)
        {
            var l = _p.Layers[i];
            var row = BuildLayerRow(l);
            _layerList.Items.Add(row);
            if (ReferenceEquals(l, _selected)) selectedRow = row;
        }
        _layerList.SelectedItem = selectedRow;
        _syncing = false;
    }

    private LayerRow BuildLayerRow(Layer l)
    {
        var row = new LayerRow { Layer = l };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Margin = new Thickness(2, 2, 2, 2);

        var cb = new CheckBox
        {
            IsChecked = l.Visible,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
            ToolTip = L.T("显示/隐藏"),
        };
        Grid.SetColumn(cb, 0);
        row.Children.Add(cb);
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
            ToolTip = l.SourcePath ?? "",
        };
        Grid.SetColumn(tb, 1);
        row.Children.Add(tb);
        return row;
    }

    private void OnLayerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        _selected = (_layerList.SelectedItem as LayerRow)?.Layer;
        RefreshFields();
        UpdateAllVisuals();
        RebuildTimeline();
    }

    private void SelectLayer(Layer l)
    {
        if (l == null || ReferenceEquals(l, _selected)) return;
        _selected = l;
        _syncing = true;
        LayerRow found = null;
        foreach (var item in _layerList.Items)
        {
            if (item is LayerRow r && ReferenceEquals(r.Layer, l)) { found = r; break; }
        }
        _layerList.SelectedItem = found;
        _syncing = false;
        RefreshFields();
        UpdateAllVisuals();
        RebuildTimeline();
    }

    private void RefreshFields()
    {
        _syncing = true;
        if (_selected == null)
        {
            _propsPanel.IsEnabled = false;
            _name.Text = _x.Text = _y.Text = _w.Text = _h.Text = "";
            _start.Text = _length.Text = _trim.Text = _speed.Text = _opacity.Text = "";
            _rotation.Text = "";
            _chkVisible.IsChecked = false;
            _chkLocked.IsChecked = false;
            _chkFlipH.IsChecked = false;
            _chkFlipV.IsChecked = false;
            _loopCombo.SelectedIndex = 0;
            _loopCombo.IsEnabled = false;
        }
        else
        {
            _propsPanel.IsEnabled = true;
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
            _loopCombo.SelectedIndex = l.Loop ? 0 : 1;
            string loopExt = Path.GetExtension(l.SourcePath ?? "").ToLowerInvariant();
            _loopCombo.IsEnabled = l.BaseDuration > 0 || loopExt == ".gif" || IsVideoExt(loopExt);
        }
        if (_tlDurationBox != null)
            _tlDurationBox.Text = Fm(_p.TimelineDuration);
        _syncing = false;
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

    private bool TryParseNum(TextBox tb, string label, out double v)
    {
        v = 0;
        string s = (tb.Text ?? "").Trim();
        if (s.Length == 0)
        {
            UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不能为空。", label));
            return false;
        }
        if (!(double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ||
              double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v)))
        {
            UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不是有效数字：{1}", label, s));
            return false;
        }
        if (double.IsNaN(v) || double.IsInfinity(v))
        {
            UiKit.ShowError(_main, L.T("输入无效"), L.F("{0} 不是有效数字：{1}", label, s));
            return false;
        }
        return true;
    }

    private void OnApplyFields() => TryApplyFields(true);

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
        if (!TryParseNum(_x, L.T("X (%)"), out var px) || !TryParseNum(_y, L.T("Y (%)"), out var py) ||
            !TryParseNum(_w, L.T("宽 (%)"), out var pw) || !TryParseNum(_h, L.T("高 (%)"), out var ph) ||
            !TryParseNum(_start, L.T("开始(秒)"), out var st) || !TryParseNum(_length, L.T("长度(秒)"), out var len) ||
            !TryParseNum(_trim, L.T("裁剪(秒)"), out var tr) || !TryParseNum(_speed, L.T("速度(倍)"), out var sp) ||
            !TryParseNum(_opacity, L.T("不透明度(%)"), out var op) || !TryParseNum(_rotation, L.T("旋转(°)"), out var rot)) return false;

        double nx = Clamp(px / 100.0, 0, 1);
        double ny = Clamp(py / 100.0, 0, 1);
        double nw = Clamp(pw / 100.0, 0.02, 1);
        double nh = Clamp(ph / 100.0, 0.02, 1);
        if (nx + nw > 1) nx = Math.Max(0, 1 - nw);
        if (ny + nh > 1) ny = Math.Max(0, 1 - nh);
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

        bool changed = l.Name != name || Math.Abs(l.X - nx) > 1e-9 || Math.Abs(l.Y - ny) > 1e-9 ||
                       Math.Abs(l.Width - nw) > 1e-9 || Math.Abs(l.Height - nh) > 1e-9 ||
                       Math.Abs(l.Start - ns) > 1e-9 || Math.Abs(l.Length - nl) > 1e-9 ||
                       Math.Abs(l.TrimStart - nt) > 1e-9 || Math.Abs(l.Speed - nsp) > 1e-9 ||
                       Math.Abs(l.Opacity - nop) > 1e-9 || Math.Abs(l.Rotation - nrot) > 1e-9 ||
                       l.FlipH != nFlipH || l.FlipV != nFlipV || l.Loop != nLoop;
        if (changed)
        {
            PushHistory();
            l.Name = name;
            l.X = nx; l.Y = ny; l.Width = nw; l.Height = nh;
            l.Start = ns; l.Length = nl; l.TrimStart = nt; l.Speed = nsp; l.Opacity = nop;
            l.Rotation = nrot; l.FlipH = nFlipH; l.FlipV = nFlipV; l.Loop = nLoop;
            RebuildAll();
        }
        if (showErrors) SetStatus(L.T("已应用图层属性。"));
        return true;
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
        UpdateTotalInfo();
    }

    private void OnApplyTimeline()
    {
        double cur = _p.TimelineDuration;
        if (!TryParseNum(_tlDurationBox, L.T("总时长(秒)"), out var v)) return;
        if (v < 0.05 || v > 1800)
        {
            UiKit.ShowError(_main, L.T("输入无效"), L.T("工程总时长必须在 0.05 到 1800 秒之间。"));
            return;
        }
        double nv = v;
        if (Math.Abs(nv - cur) < 1e-9)
        {
            _tlDurationBox.Text = Fm(cur);
            return;
        }
        PushHistory();
        _p.TimelineDuration = nv;
        if (_currentTime > nv) _currentTime = nv;
        RebuildAll();
        SetStatus(L.T("已更新时间轴总时长。"));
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

    private void OnStageMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        _stage.Focus();
        var pos = e.GetPosition(_stage);
        PausePlayback();

        var hit = HitTest(pos);
        if (hit == null) return;
        SelectLayer(hit);
        if (hit.Locked) return;

        bool nearHandle = NearHandle(hit, pos);
        _dragMode = nearHandle ? DragMode.Resize : DragMode.Move;
        _dragLayer = hit;
        _dragStart = pos;
        _dragInitX = hit.X; _dragInitY = hit.Y; _dragInitW = hit.Width; _dragInitH = hit.Height;
        _dragPushed = false;
        _stage.CaptureMouse();
        e.Handled = true;
    }

    private void OnStageMouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(_stage);
        if (_dragLayer == null)
        {
            // Resize cursor feedback near the selected layer's bottom-right corner.
            if (_selected != null && _selected.Visible && !_selected.Locked && NearHandle(_selected, pos))
                _stage.Cursor = Cursors.SizeNWSE;
            else _stage.Cursor = Cursors.Arrow;
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(null); return; }

        double dx = pos.X - _dragStart.X, dy = pos.Y - _dragStart.Y;
        var l = _dragLayer;
        if (_dragMode == DragMode.Move)
        {
            double nx = Clamp(_dragInitX + dx / _stageW, 0, 1 - _dragInitW);
            double ny = Clamp(_dragInitY + dy / _stageH, 0, 1 - _dragInitH);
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
            double nw = Clamp(_dragInitW + localDx / _stageW, 0.02, 1.0);
            double nh = Clamp(_dragInitH + localDy / _stageH, 0.02, 1.0);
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
            double nx = Clamp((ncx - nw * _stageW / 2.0) / _stageW, 0, 1 - nw);
            double ny = Clamp((ncy - nh * _stageH / 2.0) / _stageH, 0, 1 - nh);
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

    private void OnStageMouseUp(object sender, MouseButtonEventArgs e)
    {
        EndDrag(e.GetPosition(_stage));
    }

    private void EndDrag(Point? pos)
    {
        if (_dragLayer == null) return;
        var l = _dragLayer;
        _dragLayer = null;
        _dragMode = DragMode.None;
        if (_stage.IsMouseCaptured) _stage.ReleaseMouseCapture();
        if (_dragPushed)
        {
            RebuildTimeline();
            UpdateTotalInfo();
            RefreshFields();
            SetStatus(L.T("已调整图层。"));
        }
    }

    // ---------------------------------------------------------------- Timeline

    private void RebuildTimeline()
    {
        _tlRows.Children.Clear();
        _playheadMarkers.Clear();
        _tlTotal = Math.Max(0.1, Timing.Total(_p));
        double total = _tlTotal;

        // Ruler
        var rulerRow = new Grid();
        rulerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        rulerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var rulerCanvas = new Canvas { Width = TlWidth, Height = 16 };
        double step = total <= 10 ? 0.5 : total <= 30 ? 1 : total <= 120 ? 5 : 10;
        for (double t = 0; t <= total + 1e-6; t += step)
        {
            double x = t / total * TlWidth;
            var tick = new Rectangle { Width = 1, Height = 5, Fill = UiKit.Line };
            Canvas.SetLeft(tick, x);
            Canvas.SetTop(tick, 10);
            rulerCanvas.Children.Add(tick);
            var lbl = new TextBlock
            {
                Text = t.ToString("0.#", CultureInfo.InvariantCulture) + "s",
                FontSize = 9,
                Foreground = UiKit.Muted,
            };
            Canvas.SetLeft(lbl, Math.Min(TlWidth - 28, x + 2));
            Canvas.SetTop(lbl, 0);
            rulerCanvas.Children.Add(lbl);
        }
        var rulerMarker = new Rectangle { Width = 2, Height = 16, Fill = UiKit.Brush("#FF6A00"), IsHitTestVisible = false };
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
                ToolTip = l.Name,
                Width = 104,
            };
            Grid.SetColumn(name, 0);
            row.Children.Add(name);

            var canvas = new Canvas
            {
                Width = TlWidth,
                Height = 18,
                Background = Brushes.Transparent,
                ClipToBounds = false,
                Tag = l,
            };
            Grid.SetColumn(canvas, 1);
            row.Children.Add(canvas);

            double start = Clamp(l.Start, 0, total);
            double dur = Math.Max(0.05, l.Length);
            double end = Math.Min(total, start + dur);
            double w = Math.Max(3, (end - start) / total * TlWidth);
            double left = start / total * TlWidth;

            var rect = new Rectangle
            {
                Height = 12,
                Width = w,
                RadiusX = 3,
                RadiusY = 3,
                Fill = ReferenceEquals(l, _selected) ? UiKit.Accent : UiKit.Brush("#9DB8F0"),
                Opacity = l.Visible ? 1 : 0.4,
                ToolTip = l.Name + "  ·  " + L.F("开始 {0:0.##} 秒", l.Start) + "  ·  " + L.F("时长 {0:0.##} 秒", dur),
                Cursor = Cursors.Hand,
                Tag = l,
            };
            Canvas.SetLeft(rect, left);
            Canvas.SetTop(rect, 2);
            canvas.Children.Add(rect);

            var handle = new Rectangle
            {
                Height = 12,
                Width = 6,
                Fill = Brushes.White,
                Stroke = UiKit.Muted,
                StrokeThickness = 1,
                Opacity = 0.95,
                Cursor = Cursors.SizeWE,
                Tag = l,
            };
            Canvas.SetLeft(handle, Math.Max(0, left + w - 6));
            Canvas.SetTop(handle, 2);
            canvas.Children.Add(handle);

            var marker = new Rectangle { Width = 2, Height = 18, Fill = UiKit.Brush("#FF6A00"), IsHitTestVisible = false };
            Canvas.SetTop(marker, 0);
            canvas.Children.Add(marker);
            _playheadMarkers.Add((canvas, marker));

            rect.MouseDown += (s, e) => TimelineBarDown(l, canvas, rect, handle, false, e);
            handle.MouseDown += (s, e) => TimelineBarDown(l, canvas, rect, handle, true, e);
            canvas.MouseMove += TimelineMouseMove;
            canvas.MouseUp += TimelineMouseUp;
            canvas.MouseDown += (s, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, canvas)) SelectLayer(l);
            };
            _tlRows.Children.Add(row);
        }
    }

    private void TimelineBarDown(Layer layer, Canvas row, Rectangle rect, Rectangle handle, bool resize, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        SelectLayer(layer);
        _tlRow = row;
        _tlLayer = layer;
        _tlRect = rect;
        _tlHandle = handle;
        _tlResize = resize;
        _tlTotal = Math.Max(0.1, Timing.Total(_p));
        _tlPushed = false;
        var pos = e.GetPosition(row);
        _tlGrab = resize ? 0 : pos.X - Clamp(layer.Start, 0, _tlTotal) / _tlTotal * TlWidth;
        row.CaptureMouse();
        e.Handled = true;
    }

    private void TimelineMouseMove(object sender, MouseEventArgs e)
    {
        if (_tlLayer == null || !ReferenceEquals(sender, _tlRow)) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            TimelineEndDrag(sender);
            return;
        }
        double x = e.GetPosition(_tlRow).X;
        var l = _tlLayer;
        double total = _tlTotal;
        if (_tlResize)
        {
            double len = Clamp(x / TlWidth * total - l.Start, 0.05, 1800);
            if (len != l.Length)
            {
                if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                l.Length = len;
            }
        }
        else
        {
            double ns = Clamp((x - _tlGrab) / TlWidth * total, 0, Math.Max(0, total - 0.01));
            if (Math.Abs(ns - l.Start) > 1e-9)
            {
                if (!_tlPushed) { PushHistory(); _tlPushed = true; }
                l.Start = ns;
            }
        }

        // Update bar geometry live.
        double start = Clamp(l.Start, 0, total);
        double dur = Math.Max(0.05, l.Length);
        double end = Math.Min(total, start + dur);
        double left = start / total * TlWidth;
        double w = Math.Max(3, (end - start) / total * TlWidth);
        Canvas.SetLeft(_tlRect, left);
        _tlRect.Width = w;
        Canvas.SetLeft(_tlHandle, Math.Max(0, left + w - 6));
        RefreshGeometryFields();
        UpdateTotalInfo();
        ApplyTimeToAll();
    }

    private void TimelineMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_tlLayer == null || !ReferenceEquals(sender, _tlRow)) return;
        TimelineEndDrag(sender);
    }

    private void TimelineEndDrag(object sender)
    {
        if (_tlLayer == null) return;
        if (sender is UIElement el && el.IsMouseCaptured) el.ReleaseMouseCapture();
        var row = _tlLayer;
        _tlLayer = null; _tlRect = null; _tlHandle = null; _tlRow = null;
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
        Mouse.OverrideCursor = Cursors.Wait;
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
            Mouse.OverrideCursor = null;
        }

        if (ok > 0)
        {
            RebuildAll();
            UpdateTotalInfo();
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
        UpdateTotalInfo();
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

    private void OnBack()
    {
        if (!TryApplyFields(true)) return;
        if (!SaveProject()) return;
        _main.ShowStart();
    }
}

