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
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Baps;

public class EditorPanel : UserControl
{
    private readonly MainWindow _main;
    private Project _p;

    private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp" };
    private static readonly string[] VideoExts = { ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv" };
    private static readonly string[] Tools = { "select", "brush", "eraser", "line", "rect", "ellipse", "fill", "text" };
    private static readonly string[] Palette = { "#FFFFFF", "#000000", "#E53935", "#FB8C00", "#FDD835", "#43A047", "#00ACC1", "#1E88E5", "#8E24AA", "#D81B60" };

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
    private readonly List<UIElement> _previewEls = new();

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

    // Toolbar / paint
    private ComboBox _toolCombo = null!;
    private ComboBox _colorCombo = null!;
    private readonly TextBox _thicknessBox = UiKit.Input("8", 50);
    private readonly TextBox _fontBox = UiKit.Input("64", 50);
    private string _tool = "select";
    private Color _color = Colors.White;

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

    // History
    private sealed class Snapshot
    {
        public string Json = "";
        public Dictionary<string, byte[]> Files = new();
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

    private bool _painting;
    private Layer _paintLayer;
    private Point _paintStartPx;
    private readonly List<Point> _paintPoints = new();
    private Polyline _previewStroke;
    private Shape _previewShape;

    private enum DragMode { None, Move, Resize }

    private sealed class LayerVisual
    {
        public Grid Root;
        public Image Img;
        public TextBlock Placeholder;
        public Border Frame;
        public Border Handle;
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

        BuildUi();
        RebuildAll();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is Window w) w.PreviewKeyDown += OnWindowKey;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is Window w) w.PreviewKeyDown -= OnWindowKey;
    }

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool inText = Keyboard.FocusedElement is TextBox;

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
        if (e.Key == Key.Delete && !inText)
        {
            OnRemoveLayer();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            _tool = "select";
            _toolCombo.SelectedIndex = 0;
            e.Handled = false;
        }
    }

    // ---------------------------------------------------------------- UI

    private void BuildUi()
    {
        // Top toolbar
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        _undoBtn = UiKit.Btn(L.T("撤销"), false, OnUndo);
        _redoBtn = UiKit.Btn(L.T("重做"), false, OnRedo);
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
        AddBtn(L.T("绘制图层"), false, OnAddPaintLayer);
        AddBtn(L.T("撤销"), false, OnUndo);
        AddBtn(L.T("重做"), false, OnRedo);
        AddBtn(L.T("预览动画"), false, OnPreview);
        AddBtn(L.T("保存"), false, OnSave);
        AddBtn(L.T("导出并打包…"), false, OnExport);
        AddBtn(L.T("返回首页"), false, OnBack);
        _undoBtn = (Button)toolbar.Children[2];
        _redoBtn = (Button)toolbar.Children[3];

        // Paint options row
        _toolCombo = UiKit.Combo(120);
        foreach (var s in new[]
        {
            L.T("选择/移动"), L.T("画笔"), L.T("橡皮"), L.T("直线"), L.T("矩形"), L.T("椭圆"), L.T("填充"), L.T("文字")
        }) _toolCombo.Items.Add(s);
        _toolCombo.SelectedIndex = 0;
        _toolCombo.SelectionChanged += (_, __) =>
        {
            if (_toolCombo.SelectedIndex >= 0 && _toolCombo.SelectedIndex < Tools.Length)
                _tool = Tools[_toolCombo.SelectedIndex];
            UpdateAllVisuals();
            _stage.Cursor = _tool == "select" ? Cursors.Arrow : Cursors.Cross;
        };

        _colorCombo = UiKit.Combo(120);
        foreach (var hex in Palette)
        {
            var swatch = new Border
            {
                Width = 14, Height = 14,
                Background = UiKit.Brush(hex),
                BorderBrush = UiKit.Line,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 6, 0),
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(swatch);
            sp.Children.Add(UiKit.Text(hex, 12));
            _colorCombo.Items.Add(new ComboBoxItem { Content = sp, Tag = hex });
        }
        _colorCombo.SelectedIndex = 0;
        _colorCombo.SelectionChanged += (_, __) =>
        {
            if (_colorCombo.SelectedItem is ComboBoxItem it && it.Tag is string hex)
            {
                try { _color = (Color)ColorConverter.ConvertFromString(hex); } catch { _color = Colors.White; }
            }
        };

        var _toolRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        void AddToolLabel(string s)
        {
            var t = UiKit.Text(s, 12, false, UiKit.Muted);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 5, 0);
            _toolRow.Children.Add(t);
        }

        _toolRow.Children.Add(UiKit.Text(L.T("工具"), 12, false, UiKit.Muted));
        _toolRow.Children.Add(_toolCombo);
        AddToolLabel(L.T("颜色"));
        _toolRow.Children.Add(_colorCombo);
        AddToolLabel(L.T("粗细(px)"));
        _toolRow.Children.Add(_thicknessBox);
        AddToolLabel(L.T("字号(px)"));
        _toolRow.Children.Add(_fontBox);

        // Canvas host
        _stage.MouseDown += OnStageMouseDown;
        _stage.MouseMove += OnStageMouseMove;
        _stage.MouseUp += OnStageMouseUp;
        _stage.MouseLeave += (_, __) => { if (!_painting) UpdateCursor(); };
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
        var canvasHost = new Border
        {
            Background = UiKit.Brush("#2B2F36"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8),
            Child = canvasGrid,
        };

        // Timeline
        var tlHead = new WrapPanel { Margin = new Thickness(0, 0, 0, 2), VerticalAlignment = VerticalAlignment.Center };
        tlHead.Children.Add(UiKit.Text(L.T("时间轴"), 14, true, UiKit.Ink));
        var tlHint = UiKit.Text(L.T("拖动条形改开始时间；拖动右端改长度。"), 11, false, UiKit.Muted);
        tlHint.VerticalAlignment = VerticalAlignment.Center;
        tlHint.Margin = new Thickness(10, 0, 0, 0);
        tlHead.Children.Add(tlHint);

        var tlControls = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var tlDurLbl = UiKit.Text(L.T("总时长(秒, 0=自动)"), 11, false, UiKit.Muted);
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
            Child = new StackPanel { Children = { tlHead, tlControls, tlScroll } },
        };

        var leftGrid = new Grid();
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        leftGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(toolbar, 0); leftGrid.Children.Add(toolbar);
        Grid.SetRow(_toolRow, 1); leftGrid.Children.Add(_toolRow);
        Grid.SetRow(canvasHost, 2); leftGrid.Children.Add(canvasHost);
        Grid.SetRow(timelineCard, 3); leftGrid.Children.Add(timelineCard);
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
        AddListBtn(L.T("上移"), () => OnMoveLayer(1));
        AddListBtn(L.T("下移"), () => OnMoveLayer(-1));
        AddListBtn(L.T("复制"), OnDuplicateLayer);
        AddListBtn(L.T("移除"), OnRemoveLayer);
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

        var chkRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 8) };
        chkRow.Children.Add(_chkVisible);
        chkRow.Children.Add(_chkLocked);
        _propsPanel.Children.Add(chkRow);
        _chkVisible.Click += (_, __) => OnToggleFlag(true);
        _chkLocked.Click += (_, __) => OnToggleFlag(false);

        var apply = UiKit.Btn(L.T("应用属性"), true, OnApplyFields);
        _propsPanel.Children.Add(apply);
        var hint = UiKit.Hint(L.T(
            "位置/大小用画布百分比；X/Y 为左上角。\n" +
            "长度 = 0 时：动图/视频按（素材时长 − 裁剪）÷ 速度；静态素材铺到工程结束。\n" +
            "不透明度为 0–100%。锁定的图层不能在画布上拖动或绘制。"));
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

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            e.Handled = true;
            _ = ImportFilesAsync(files);
        }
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
        RebuildCanvas();
        RebuildLayersList();
        RefreshFields();
        RebuildTimeline();
        RefreshHistoryButtons();
        UpdateTotalInfo();
    }

    private void UpdateTotalInfo()
    {
        _totalInfo.Text = L.F("工程总时长：{0:0.00} 秒", Timing.Total(_p));
    }

    private void RebuildCanvas()
    {
        double scale = Math.Min(780.0 / Math.Max(1, _p.CanvasWidth), 470.0 / Math.Max(1, _p.CanvasHeight));
        if (scale <= 0) scale = 1;
        _stageW = Math.Max(64, Math.Round(_p.CanvasWidth * scale));
        _stageH = Math.Max(64, Math.Round(_p.CanvasHeight * scale));
        _stage.Width = _stageW;
        _stage.Height = _stageH;
        _stage.Children.Clear();
        _layerVisuals.Clear();
        _previewEls.Clear();

        var bg = new Rectangle { Width = _stageW, Height = _stageH, Fill = Brushes.Black };
        Canvas.SetLeft(bg, 0); Canvas.SetTop(bg, 0);
        _stage.Children.Add(bg);

        string uvPath = Path.Combine(AppState.ProjectDir, _p.UvFile ?? "");
        if (File.Exists(uvPath))
        {
            var bmp = MediaUtil.LoadImage(uvPath);
            if (bmp != null)
            {
                var uvImg = new Image { Source = bmp, Width = _stageW, Height = _stageH, Stretch = Stretch.Fill };
                Canvas.SetLeft(uvImg, 0); Canvas.SetTop(uvImg, 0);
                _stage.Children.Add(uvImg);
            }
        }

        foreach (var l in _p.Layers) AddLayerVisual(l);
    }

    private void AddLayerVisual(Layer l)
    {
        if (l == null) return;
        var grid = new Grid
        {
            Width = Math.Max(2, l.Width * _stageW),
            Height = Math.Max(2, l.Height * _stageH),
            Opacity = Clamp(l.Opacity, 0, 1),
            Visibility = l.Visible ? Visibility.Visible : Visibility.Collapsed,
        };
        Canvas.SetLeft(grid, l.X * _stageW);
        Canvas.SetTop(grid, l.Y * _stageH);

        Image img = null;
        TextBlock ph = null;
        string source = l.SourcePath ?? "";
        if (l.Missing || !File.Exists(source))
        {
            ph = MakePlaceholder(L.T("⚠ 素材缺失"));
            grid.Children.Add(ph);
        }
        else
        {
            string ext = Path.GetExtension(source).ToLowerInvariant();
            string show = "";
            if (!string.IsNullOrEmpty(l.PreviewPath) && File.Exists(l.PreviewPath)) show = l.PreviewPath;
            else if (IsVideoExt(ext)) show = "";
            else show = source;

            if (show.Length > 0)
            {
                var bmp = MediaUtil.LoadImage(show);
                if (bmp != null)
                {
                    img = new Image { Source = bmp, Stretch = Stretch.Fill };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    grid.Children.Add(img);
                }
                else
                {
                    ph = MakePlaceholder(L.T("⚠ 素材无法预览"));
                    grid.Children.Add(ph);
                }
            }
            else
            {
                ph = MakePlaceholder(L.T("▶ 视频（无预览）"));
                grid.Children.Add(ph);
            }
        }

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

        _stage.Children.Add(grid);
        _layerVisuals[l.Id] = new LayerVisual { Root = grid, Img = img, Placeholder = ph, Frame = frame, Handle = handle };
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

    private void UpdateLayerVisual(Layer l)
    {
        if (l == null || !_layerVisuals.TryGetValue(l.Id, out var v)) return;
        Canvas.SetLeft(v.Root, l.X * _stageW);
        Canvas.SetTop(v.Root, l.Y * _stageH);
        v.Root.Width = Math.Max(2, l.Width * _stageW);
        v.Root.Height = Math.Max(2, l.Height * _stageH);
        v.Root.Opacity = Clamp(l.Opacity, 0, 1);
        v.Root.Visibility = l.Visible ? Visibility.Visible : Visibility.Collapsed;
        bool sel = ReferenceEquals(_selected, l);
        v.Frame.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        v.Frame.BorderBrush = l.Locked ? UiKit.Muted : UiKit.Accent;
        v.Handle.Background = l.Locked ? UiKit.Muted : UiKit.Accent;
        v.Handle.Visibility = sel && !l.Locked && l.Visible && _tool == "select" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateAllVisuals()
    {
        foreach (var l in _p.Layers) UpdateLayerVisual(l);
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
        if (l.IsPaint) name += " ✏";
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
            _chkVisible.IsChecked = false;
            _chkLocked.IsChecked = false;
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
            _chkVisible.IsChecked = l.Visible;
            _chkLocked.IsChecked = l.Locked;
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
        _syncing = false;
    }

    // ---------------------------------------------------------------- History

    private Snapshot Capture()
    {
        var s = new Snapshot { Json = JsonSerializer.Serialize(_p) };
        foreach (var l in _p.Layers)
        {
            if (l.IsPaint && !string.IsNullOrEmpty(l.SourcePath) && File.Exists(l.SourcePath))
            {
                try { s.Files[l.SourcePath] = File.ReadAllBytes(l.SourcePath); } catch { }
            }
        }
        return s;
    }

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
        foreach (var kv in s.Files)
        {
            try
            {
                var dir = Path.GetDirectoryName(kv.Key);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(kv.Key, kv.Value);
            }
            catch { }
        }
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
            !TryParseNum(_opacity, L.T("不透明度(%)"), out var op)) return false;

        double nx = Clamp(px / 100.0, 0, 1);
        double ny = Clamp(py / 100.0, 0, 1);
        double nw = Clamp(pw / 100.0, 0.02, 1);
        double nh = Clamp(ph / 100.0, 0.02, 1);
        if (nx + nw > 1) nx = Math.Max(0, 1 - nw);
        if (ny + nh > 1) ny = Math.Max(0, 1 - nh);
        double ns = Clamp(st, 0, 1800);
        double nl = Clamp(len, 0, 1800);
        double nt = Clamp(tr, 0, l.BaseDuration > 0 ? l.BaseDuration : 0);
        double nsp = Clamp(sp, 0.05, 8);
        double nop = Clamp(op / 100.0, 0, 1);

        bool changed = l.Name != name || Math.Abs(l.X - nx) > 1e-9 || Math.Abs(l.Y - ny) > 1e-9 ||
                       Math.Abs(l.Width - nw) > 1e-9 || Math.Abs(l.Height - nh) > 1e-9 ||
                       Math.Abs(l.Start - ns) > 1e-9 || Math.Abs(l.Length - nl) > 1e-9 ||
                       Math.Abs(l.TrimStart - nt) > 1e-9 || Math.Abs(l.Speed - nsp) > 1e-9 ||
                       Math.Abs(l.Opacity - nop) > 1e-9;
        if (changed)
        {
            PushHistory();
            l.Name = name;
            l.X = nx; l.Y = ny; l.Width = nw; l.Height = nh;
            l.Start = ns; l.Length = nl; l.TrimStart = nt; l.Speed = nsp; l.Opacity = nop;
            RebuildCanvas();
            RebuildLayersList();
            RefreshFields();
            RebuildTimeline();
            UpdateTotalInfo();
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
        double nv = Clamp(v, 0, 1800);
        if (Math.Abs(nv - cur) < 1e-9)
        {
            _tlDurationBox.Text = Fm(cur);
            return;
        }
        PushHistory();
        _p.TimelineDuration = nv;
        RebuildTimeline();
        RefreshFields();
        UpdateTotalInfo();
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
        if (copy.IsPaint)
        {
            string rel = "paint/" + copy.Id + ".png";
            string full = Path.Combine(AppState.ProjectDir, rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                if (File.Exists(copy.SourcePath)) File.Copy(copy.SourcePath, full, true);
                else PaintEngine.CreateCanvasFile(_p.CanvasWidth, _p.CanvasHeight, full, false);
                copy.SourcePath = full;
            }
            catch (Exception ex)
            {
                UiKit.ShowError(_main, L.T("复制图层失败"), ex.Message);
                return;
            }
        }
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

    private void OnAddPaintLayer()
    {
        PushHistory();
        var l = CreatePaintLayerNoHistory();
        _selected = l;
        RebuildAll();
        SetStatus(L.T("已新建绘制图层。选择绘制工具后在画布上绘制。"));
    }

    private Layer CreatePaintLayerNoHistory()
    {
        string id = Guid.NewGuid().ToString("N");
        string rel = "paint/" + id + ".png";
        string full = Path.Combine(AppState.ProjectDir, rel);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            PaintEngine.CreateCanvasFile(_p.CanvasWidth, _p.CanvasHeight, full, false);
        }
        catch { }
        int n = _p.Layers.Count(x => x.IsPaint) + 1;
        var l = new Layer
        {
            Id = id,
            Name = L.F("绘制图层 {0}", n),
            SourcePath = full,
            X = 0, Y = 0, Width = 1, Height = 1,
            Start = 0, Speed = 1, Length = 0, TrimStart = 0, Opacity = 1,
            Visible = true, Locked = false, IsPaint = true,
        };
        _p.Layers.Add(l);
        return l;
    }

    private Layer EnsurePaintLayer()
    {
        if (_selected != null && _selected.IsPaint && !_selected.Locked && _selected.Visible)
            return _selected;
        var existing = _p.Layers.LastOrDefault(l => l.IsPaint && !l.Locked && l.Visible);
        if (existing != null)
        {
            _selected = existing;
            RebuildLayersList();
            RefreshFields();
            UpdateAllVisuals();
            return existing;
        }
        var l = CreatePaintLayerNoHistory();
        _selected = l;
        RebuildCanvas();
        RebuildLayersList();
        RefreshFields();
        return l;
    }

    // ---------------------------------------------------------------- Canvas interaction

    private Point ToPx(Point p)
    {
        return new Point(
            Clamp(p.X / _stageW, 0, 1) * _p.CanvasWidth,
            Clamp(p.Y / _stageH, 0, 1) * _p.CanvasHeight);
    }

    private Point ToStage(Point px)
    {
        return new Point(px.X / _p.CanvasWidth * _stageW, px.Y / _p.CanvasHeight * _stageH);
    }

    private Layer HitTest(Point p)
    {
        double nx = p.X / _stageW, ny = p.Y / _stageH;
        for (int i = _p.Layers.Count - 1; i >= 0; i--)
        {
            var l = _p.Layers[i];
            if (!l.Visible) continue;
            if (nx >= l.X && nx <= l.X + l.Width && ny >= l.Y && ny <= l.Y + l.Height) return l;
        }
        return null;
    }

    private void UpdateCursor()
    {
        if (_tool != "select") return;
        _stage.Cursor = Cursors.Arrow;
    }

    private void OnStageMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        var pos = e.GetPosition(_stage);

        if (_tool != "select")
        {
            BeginPaint(pos, e);
            return;
        }

        var hit = HitTest(pos);
        if (hit == null) return;
        SelectLayer(hit);
        if (hit.Locked) return;

        bool nearHandle = Math.Abs(pos.X - (hit.X + hit.Width) * _stageW) <= 20 &&
                          Math.Abs(pos.Y - (hit.Y + hit.Height) * _stageH) <= 20;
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
        if (_painting)
        {
            PaintMove(pos, e);
            return;
        }
        if (_dragLayer == null)
        {
            if (_tool == "select")
            {
                // Resize cursor feedback near the selected layer's bottom-right corner.
                if (_selected != null && _selected.Visible && !_selected.Locked)
                {
                    bool near = Math.Abs(pos.X - (_selected.X + _selected.Width) * _stageW) <= 20 &&
                                Math.Abs(pos.Y - (_selected.Y + _selected.Height) * _stageH) <= 20;
                    _stage.Cursor = near ? Cursors.SizeNWSE : Cursors.Arrow;
                }
                else _stage.Cursor = Cursors.Arrow;
            }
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
            double nw = Clamp(_dragInitW + dx / _stageW, 0.02, 1 - _dragInitX);
            double nh = Clamp(_dragInitH + dy / _stageH, 0.02, 1 - _dragInitY);
            if (Math.Abs(nw - l.Width) > 1e-9 || Math.Abs(nh - l.Height) > 1e-9)
            {
                if (!_dragPushed) { PushHistory(); _dragPushed = true; }
                l.Width = nw; l.Height = nh;
                UpdateLayerVisual(l);
                RefreshGeometryFields();
            }
        }
    }

    private void OnStageMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_painting)
        {
            FinishPaint(e.GetPosition(_stage), true);
            return;
        }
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

    // ---------------------------------------------------------------- Painting

    private double CanvasThickness()
    {
        return double.TryParse((_thicknessBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Clamp(v, 1, 2000) : 8;
    }

    private double CanvasFontSize()
    {
        return double.TryParse((_fontBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Clamp(v, 4, 2000) : 64;
    }

    private void ClearPreview()
    {
        foreach (var el in _previewEls)
            if (el != null && _stage.Children.Contains(el)) _stage.Children.Remove(el);
        _previewEls.Clear();
        _previewStroke = null;
        _previewShape = null;
    }

    private void BeginPaint(Point pos, MouseButtonEventArgs e)
    {
        var px = ToPx(pos);
        bool isText = _tool == "text";
        string text = null;
        if (isText)
        {
            text = PromptText("");
            if (string.IsNullOrEmpty(text)) return;
        }

        PushHistory();
        _paintLayer = EnsurePaintLayer();
        if (_paintLayer == null) return;
        _paintStartPx = px;
        _paintPoints.Clear();
        _paintPoints.Add(px);
        ClearPreview();

        if (_tool == "fill")
        {
            PaintEngine.FillFile(_paintLayer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, px.X, px.Y);
            AfterPaintCommit();
            return;
        }
        if (isText)
        {
            PaintEngine.TextFile(_paintLayer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasFontSize(), px, text);
            AfterPaintCommit();
            return;
        }

        _painting = true;
        _stage.CaptureMouse();
        double scale = _stageW / Math.Max(1, _p.CanvasWidth);
        double thick = Math.Max(1, CanvasThickness() * scale);
        if (_tool == "brush" || _tool == "eraser")
        {
            _previewStroke = new Polyline
            {
                Stroke = _tool == "eraser" ? UiKit.Brush("#FF8A00") : new SolidColorBrush(_color),
                StrokeThickness = thick,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false,
                Opacity = _tool == "eraser" ? 0.6 : 1,
            };
            _previewStroke.Points.Add(pos);
            _previewEls.Add(_previewStroke);
            _stage.Children.Add(_previewStroke);
        }
        else if (_tool == "line")
        {
            var ln = new Line
            {
                X1 = pos.X, Y1 = pos.Y, X2 = pos.X, Y2 = pos.Y,
                Stroke = new SolidColorBrush(_color), StrokeThickness = thick,
                IsHitTestVisible = false,
            };
            _previewShape = ln;
            _previewEls.Add(ln);
            _stage.Children.Add(ln);
        }
        else
        {
            Shape sh = _tool == "rect"
                ? new Rectangle { Stroke = new SolidColorBrush(_color), StrokeThickness = thick, Fill = Brushes.Transparent }
                : new Ellipse { Stroke = new SolidColorBrush(_color), StrokeThickness = thick, Fill = Brushes.Transparent };
            _previewShape = sh;
            _previewEls.Add(sh);
            _stage.Children.Add(sh);
        }
        e.Handled = true;
        Mouse.OverrideCursor = Cursors.Cross;
    }

    private void PaintMove(Point pos, MouseEventArgs e)
    {
        if (!_painting || _paintLayer == null) return;
        if (_tool == "brush" || _tool == "eraser")
        {
            if (_previewStroke != null)
            {
                var last = _previewStroke.Points.Count > 0 ? _previewStroke.Points[^1] : pos;
                if (Math.Abs(last.X - pos.X) < 0.7 && Math.Abs(last.Y - pos.Y) < 0.7) return;
                _previewStroke.Points.Add(pos);
            }
            _paintPoints.Add(ToPx(pos));
        }
        else if (_tool == "line" && _previewShape is Line ln)
        {
            ln.X2 = pos.X; ln.Y2 = pos.Y;
        }
        else if ((_tool == "rect" || _tool == "ellipse") && _previewShape != null)
        {
            var a = ToStage(_paintStartPx);
            Canvas.SetLeft(_previewShape, Math.Min(a.X, pos.X));
            Canvas.SetTop(_previewShape, Math.Min(a.Y, pos.Y));
            _previewShape.Width = Math.Abs(pos.X - a.X);
            _previewShape.Height = Math.Abs(pos.Y - a.Y);
        }
    }

    private void FinishPaint(Point pos, bool commit)
    {
        _painting = false;
        Mouse.OverrideCursor = null;
        if (_stage.IsMouseCaptured) _stage.ReleaseMouseCapture();
        ClearPreview();
        var layer = _paintLayer;
        _paintLayer = null;
        if (!commit || layer == null) return;

        var px = ToPx(pos);
        bool ok = true;
        switch (_tool)
        {
            case "brush":
                _paintPoints.Add(px);
                ok = PaintEngine.StrokeFile(layer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasThickness(), _paintPoints, false);
                break;
            case "eraser":
                _paintPoints.Add(px);
                ok = PaintEngine.StrokeFile(layer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasThickness(), _paintPoints, true);
                break;
            case "line":
                ok = PaintEngine.LineFile(layer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasThickness(), _paintStartPx, px);
                break;
            case "rect":
                ok = PaintEngine.RectFile(layer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasThickness(), _paintStartPx, px);
                break;
            case "ellipse":
                ok = PaintEngine.EllipseFile(layer.SourcePath, _p.CanvasWidth, _p.CanvasHeight, _color, CanvasThickness(), _paintStartPx, px);
                break;
        }
        _paintPoints.Clear();
        if (ok) AfterPaintCommit();
        else UiKit.ShowError(_main, L.T("绘制失败"), L.T("无法写入绘制图层文件。请检查工程文件夹是否可写。"));
    }

    private void AfterPaintCommit()
    {
        RebuildCanvas();
        UpdateTotalInfo();
        SetStatus(L.T("已绘制。"));
    }

    private string PromptText(string initial)
    {
        var dlg = new Window
        {
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Window.GetWindow(this),
        };
        UiKit.StyleWindow(dlg, L.T("输入文字"));
        var tb = UiKit.Input(initial, double.NaN);
        tb.AcceptsReturn = true;
        tb.TextWrapping = TextWrapping.Wrap;
        tb.Height = 80;
        var ok = UiKit.Btn(L.T("确定"), true, () => { dlg.DialogResult = true; });
        var cancel = UiKit.Btn(L.T("取消"), false, () => { dlg.DialogResult = false; });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        ok.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var sp = new StackPanel { Margin = new Thickness(16) };
        var lbl = UiKit.Hint(L.T("输入要绘制的文字。文字绘制在当前选中的绘制图层上。"));
        lbl.Margin = new Thickness(0, 0, 0, 6);
        sp.Children.Add(lbl);
        sp.Children.Add(tb);
        sp.Children.Add(buttons);
        dlg.Content = sp;
        tb.Loaded += (_, __) => { tb.Focus(); tb.SelectAll(); };
        bool? r = dlg.ShowDialog();
        return r == true ? tb.Text : null;
    }

    // ---------------------------------------------------------------- Timeline

    private void RebuildTimeline()
    {
        _tlRows.Children.Clear();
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
                Text = (l.IsPaint ? "✏ " : "") + (l.Name ?? ""),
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
            double dur = Timing.HasDuration(l) ? Timing.Duration(l) : Math.Max(0, total - start);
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
        double dur = Timing.HasDuration(l) ? Timing.Duration(l) : Math.Max(0, total - start);
        double end = Math.Min(total, start + dur);
        double left = start / total * TlWidth;
        double w = Math.Max(3, (end - start) / total * TlWidth);
        Canvas.SetLeft(_tlRect, left);
        _tlRect.Width = w;
        Canvas.SetLeft(_tlHandle, Math.Max(0, left + w - 6));
        RefreshGeometryFields();
        UpdateTotalInfo();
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
                    Length = 0,
                    TrimStart = 0,
                    Opacity = 1,
                    Visible = true,
                    Locked = false,
                    IsPaint = false,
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
            AppState.Config.LastProject = AppState.ProjectFile ?? "";
            ConfigService.Save(AppState.Config);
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

    private async void OnPreview()
    {
        if (!TryApplyFields(true)) return;
        if (!SaveProject()) return;
        string path = Path.Combine(AppState.ProjectDir, "preview", "preview.mp4");
        SetStatus(L.T("正在生成预览动画（ffmpeg，最多 5 分钟）…"));
        ExportResult res;
        try
        {
            res = await Task.Run(() => ModBuilder.RenderPreview(_p, AppState.ProjectDir, path,
                msg => Dispatcher.Invoke(() => SetStatus(msg))));
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("预览失败"), ex.Message);
            return;
        }
        if (!res.Ok)
        {
            UiKit.ShowError(_main, L.T("预览失败"), res.Error ?? L.T("未知错误"));
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = res.VideoPath, UseShellExecute = true });
            SetStatus(L.T("预览已生成并用系统默认播放器打开：") + res.VideoPath);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, L.T("无法打开预览"),
                res.VideoPath + "\n" + ex.Message + "\n" + L.T("可以手动用播放器打开该文件。"));
        }
    }
}
