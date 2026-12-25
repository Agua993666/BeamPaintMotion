using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Baps;

public class EditorPanel : UserControl
{
    private class LayerVisual
    {
        public Grid Root;
        public Image Img;
        public Border Placeholder;
        public Border Frame;
        public Border Handle;
    }

    private enum DragMode { None, Move, Resize }

    private const double PreviewWidth = 1000.0;
    private readonly MainWindow _main;
    private readonly Project _p;
    private readonly Canvas _canvas = new();
    private readonly Viewbox _viewbox = new();
    private readonly ListBox _layerList = new();
    private readonly TextBox _nameBox = UiKit.Input("", 280);
    private readonly TextBox _xBox = UiKit.Input("", 120);
    private readonly TextBox _yBox = UiKit.Input("", 120);
    private readonly TextBox _wBox = UiKit.Input("", 120);
    private readonly TextBox _hBox = UiKit.Input("", 120);
    private readonly TextBox _startBox = UiKit.Input("", 120);
    private readonly TextBox _speedBox = UiKit.Input("", 120);
    private readonly TextBlock _durationHint = UiKit.Hint("");
    private readonly Button _btnApply;
    private readonly Button _btnRemove;
    private readonly Button _btnRelocate;
    private readonly Dictionary<string, LayerVisual> _visuals = new();
    private readonly HashSet<string> _imageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp",
    };
    private readonly HashSet<string> _videoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".webm", ".mp4", ".mov", ".mkv", ".avi", ".m4v", ".ogv",
    };
    private double _pvW = PreviewWidth, _pvH = PreviewWidth;
    private Layer _selected;
    private bool _syncing;
    private DragMode _drag = DragMode.None;
    private Point _dragStart;
    private double _dragX, _dragY, _dragW, _dragH;

    private const string MediaFilter =
        "图片或视频|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.webm;*.mp4;*.mov;*.mkv;*.avi;*.m4v;*.ogv|所有文件 (*.*)|*.*";

    public EditorPanel(MainWindow main)
    {
        _main = main;
        _p = AppState.Project;
        if (_p == null)
        {
            Content = UiKit.Text("没有打开的工程。", 14);
            return;
        }
        _p.Layers ??= new List<Layer>();
        if (_p.Export == null) _p.Export = new ExportSettings();
        if (_p.CanvasWidth <= 0) _p.CanvasWidth = 1024;
        if (_p.CanvasHeight <= 0) _p.CanvasHeight = 1024;

        // ----- Toolbar -----
        var btnImport = UiKit.Btn("导入素材…", true, OnImport);
        var btnSave = UiKit.Btn("保存", false, OnSave);
        var btnExport = UiKit.Btn("导出并打包…", false, OnExport);
        var btnBack = UiKit.Btn("返回首页", false, OnBack);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        foreach (var b in new[] { btnImport, btnSave, btnExport, btnBack })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            toolbar.Children.Add(b);
        }
        var toolbarHint = UiKit.Hint("画布中拖动图层移动；拖动右下角蓝色手柄缩放；下方的位置/大小也可直接输入。");
        toolbarHint.VerticalAlignment = VerticalAlignment.Center;
        toolbarHint.Margin = new Thickness(6, 0, 0, 0);
        toolbar.Children.Add(toolbarHint);

        // ----- Preview canvas -----
        _pvW = PreviewWidth;
        _pvH = Math.Round(PreviewWidth * _p.CanvasHeight / Math.Max(1, _p.CanvasWidth), 2);
        if (_pvH < 100) _pvH = 100;
        _canvas.Width = _pvW;
        _canvas.Height = _pvH;
        _canvas.Background = Brushes.Transparent;
        _canvas.ClipToBounds = true;
        _canvas.MouseMove += OnCanvasMouseMove;
        _canvas.MouseLeftButtonUp += OnCanvasMouseUp;
        _canvas.MouseLeftButtonDown += (_, __) => SelectLayer(null);
        _viewbox.Stretch = Stretch.Uniform;
        _viewbox.HorizontalAlignment = HorizontalAlignment.Stretch;
        _viewbox.VerticalAlignment = VerticalAlignment.Stretch;
        _viewbox.Child = _canvas;

        var previewHead = UiKit.H2("UV 预览（画布 " + _p.CanvasWidth + " × " + _p.CanvasHeight + "）");
        previewHead.Margin = new Thickness(0, 0, 0, 6);
        var previewStack = new DockPanel();
        DockPanel.SetDock(previewHead, Dock.Top);
        previewStack.Children.Add(previewHead);
        previewStack.Children.Add(new Border
        {
            Background = UiKit.Brush("#FFFFFF"),
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Child = _viewbox,
        });
        var previewCard = UiKit.Card(previewStack, 12);

        // ----- Right panel -----
        _layerList.Height = 170;
        _layerList.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _layerList.SelectionChanged += OnLayerListSelectionChanged;

        var listHead = UiKit.H2("图层（从上到下 = 从前到后）");
        listHead.Margin = new Thickness(0, 0, 0, 6);

        _nameBox.IsEnabled = false;
        _xBox.IsEnabled = _yBox.IsEnabled = _wBox.IsEnabled = _hBox.IsEnabled = _startBox.IsEnabled = _speedBox.IsEnabled = false;

        var wrap = new StackPanel();
        wrap.Children.Add(listHead);
        wrap.Children.Add(_layerList);
        wrap.Children.Add(new Border { Height = 8 });
        wrap.Children.Add(UiKit.FormRow("名称", _nameBox, 90));
        wrap.Children.Add(UiKit.FormRow("X / Y (%)", Row(_xBox, _yBox), 90));
        wrap.Children.Add(UiKit.FormRow("宽 / 高 (%)", Row(_wBox, _hBox), 90));
        wrap.Children.Add(UiKit.FormRow("开始 (秒)", _startBox, 90));
        wrap.Children.Add(UiKit.FormRow("速度 (倍)", _speedBox, 90));
        wrap.Children.Add(_durationHint);
        wrap.Children.Add(UiKit.Hint("位置和大小以 UV 画布比例表示；X/Y 为左上角。速度 1 = 原速；开始时间为图层出现的时间（秒）。图片素材为静态图层，不决定工程总时长。"));

        _btnApply = UiKit.Btn("应用属性", false, () => { if (ApplyFields(true)) _main.SetStatus("属性已应用。"); });
        _btnRemove = UiKit.Btn("移除图层", false, OnRemove);
        _btnRelocate = UiKit.Btn("重新指定素材…", false, OnRelocate);
        var propButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var b in new[] { _btnApply, _btnRemove, _btnRelocate })
        {
            b.Margin = new Thickness(0, 0, 6, 0);
            propButtons.Children.Add(b);
        }
        _btnApply.IsEnabled = _btnRemove.IsEnabled = _btnRelocate.IsEnabled = false;
        wrap.Children.Add(propButtons);

        var rightCard = UiKit.Card(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = wrap,
        }, 14);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(430) });
        previewCard.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(previewCard, 0);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(previewCard);
        grid.Children.Add(rightCard);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);
        root.Children.Add(grid);
        Content = root;

        RefreshMissing();
        RefreshList();
        RebuildCanvas();

        // Select first layer so the fields are immediately usable.
        _selected = _p.Layers.Count > 0 ? _p.Layers[0] : null;
        ApplySelectionState();
    }

    private static StackPanel Row(params UIElement[] items)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var it in items)
        {
            if (it is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 8, 0);
            sp.Children.Add(it);
        }
        return sp;
    }

    // ---------- helpers ----------

    private static double Clamp(double v, double min, double max) => Math.Max(min, Math.Min(max, v));
    private static string Fmt(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private static bool TryNum(string s, out double value)
    {
        value = 0;
        string t = (s ?? "").Trim();
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }

    private bool IsVideo(string path)
    {
        return !string.IsNullOrWhiteSpace(path) && _videoExts.Contains(Path.GetExtension(path));
    }

    private void RefreshMissing()
    {
        foreach (var l in _p.Layers)
            l.Missing = string.IsNullOrWhiteSpace(l.SourcePath) || !File.Exists(l.SourcePath);
    }

    private string BuildLayerSubtitle(Layer l)
    {
        if (l.Missing) return "⚠ 素材缺失：" + Path.GetFileName(l.SourcePath ?? "");
        string s = Fmt(l.X * 100) + "%, " + Fmt(l.Y * 100) + "%, " + Fmt(l.Width * 100) + "% × " + Fmt(l.Height * 100) + "%";
        if (l.BaseDuration > 0 && l.Speed > 0) s += "  ·  " + Fmt(l.BaseDuration / l.Speed) + "s";
        return s;
    }

    private ListBoxItem MakeItem(Layer l)
    {
        var sp = new StackPanel { Margin = new Thickness(2, 1, 2, 1) };
        var t = UiKit.Text(string.IsNullOrWhiteSpace(l.Name) ? "（未命名图层）" : l.Name, 13, true);
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        var sub = UiKit.Text(BuildLayerSubtitle(l), 11, false, l.Missing ? UiKit.Red : UiKit.Muted);
        sub.TextTrimming = TextTrimming.CharacterEllipsis;
        sp.Children.Add(t);
        sp.Children.Add(sub);
        return new ListBoxItem
        {
            Content = sp,
            Tag = l,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 4, 6, 4),
        };
    }

    private void RefreshList()
    {
        _syncing = true;
        _layerList.Items.Clear();
        foreach (var l in _p.Layers) _layerList.Items.Add(MakeItem(l));
        _syncing = false;
        SyncListSelection();
    }

    private void SyncListSelection()
    {
        _syncing = true;
        ListBoxItem found = null;
        foreach (var obj in _layerList.Items)
        {
            if (obj is ListBoxItem li && ReferenceEquals(li.Tag, _selected)) { found = li; break; }
        }
        _layerList.SelectedItem = found;
        _syncing = false;
    }

    private void OnLayerListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var li = _layerList.SelectedItem as ListBoxItem;
        _selected = li?.Tag as Layer;
        ApplySelectionState();
    }

    private void ApplySelectionState()
    {
        UpdateSelectionVisuals();
        SyncListSelection();
        UpdateFieldsFromSelected();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool has = _selected != null;
        _btnApply.IsEnabled = has;
        _btnRemove.IsEnabled = has;
        _btnRelocate.IsEnabled = has && _selected.Missing;
    }

    private void UpdateFieldsFromSelected()
    {
        bool has = _selected != null;
        _nameBox.IsEnabled = _xBox.IsEnabled = _yBox.IsEnabled = _wBox.IsEnabled = _hBox.IsEnabled = _startBox.IsEnabled = _speedBox.IsEnabled = has;
        if (!has)
        {
            _nameBox.Text = _xBox.Text = _yBox.Text = _wBox.Text = _hBox.Text = _startBox.Text = _speedBox.Text = "";
            _durationHint.Text = "";
            return;
        }
        var l = _selected;
        _nameBox.Text = l.Name ?? "";
        UpdateGeometryFields();
        _startBox.Text = Fmt(l.Start);
        _speedBox.Text = Fmt(l.Speed);
        string dur;
        if (l.BaseDuration > 0 && l.Speed > 0)
            dur = "素材时长 " + Fmt(l.BaseDuration) + " s  ·  图层实际时长 " + Fmt(l.BaseDuration / l.Speed) + " s";
        else
            dur = "静态素材（不决定工程总时长）";
        _durationHint.Text = dur + "  ·  工程总时长 " + Fmt(ComputeTotalDuration()) + " s";
    }

    private void UpdateGeometryFields()
    {
        if (_selected == null) return;
        var l = _selected;
        _xBox.Text = Fmt(l.X * 100);
        _yBox.Text = Fmt(l.Y * 100);
        _wBox.Text = Fmt(l.Width * 100);
        _hBox.Text = Fmt(l.Height * 100);
    }

    private double ComputeTotalDuration()
    {
        double total = 0;
        foreach (var l in _p.Layers)
        {
            if (l.BaseDuration > 0 && l.Speed > 0)
                total = Math.Max(total, Math.Max(0, l.Start) + l.BaseDuration / l.Speed);
        }
        return total > 0 ? total : 1.0;
    }

    // ---------- canvas ----------

    private void RebuildCanvas()
    {
        _canvas.Children.Clear();
        _visuals.Clear();

        var uvPath = Path.Combine(AppState.ProjectDir, _p.UvFile ?? "");
        if (File.Exists(uvPath))
        {
            try
            {
                var bmp = MediaUtil.LoadImage(uvPath);
                if (bmp != null)
                {
                    var bg = new Image
                    {
                        Source = bmp,
                        Width = _pvW,
                        Height = _pvH,
                        Stretch = Stretch.Fill,
                        IsHitTestVisible = false,
                    };
                    Canvas.SetLeft(bg, 0);
                    Canvas.SetTop(bg, 0);
                    _canvas.Children.Add(bg);
                }
            }
            catch { }
        }

        foreach (var l in _p.Layers) AddLayerVisual(l);
        UpdateSelectionVisuals();
    }

    private void AddLayerVisual(Layer l)
    {
        var root = new Grid
        {
            Background = Brushes.Transparent,
            ClipToBounds = true,
            Cursor = Cursors.SizeAll,
        };

        ImageSource src = null;
        if (!l.Missing)
        {
            if (IsVideo(l.SourcePath))
            {
                if (!string.IsNullOrWhiteSpace(l.PreviewPath) && File.Exists(l.PreviewPath))
                    src = MediaUtil.LoadImage(l.PreviewPath);
            }
            else
            {
                src = MediaUtil.LoadImage(l.SourcePath);
            }
        }

        var img = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, Source = src };

        string placeholderText = "";
        if (l.Missing) placeholderText = "⚠ 素材缺失";
        else if (src == null && IsVideo(l.SourcePath)) placeholderText = "▶ 视频（无预览）";
        else if (src == null) placeholderText = "⚠ 无法读取预览";
        var placeholder = new Border
        {
            Background = UiKit.Brush("#AA6B7280"),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = placeholderText.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
            Child = new TextBlock
            {
                Text = placeholderText,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
            },
        };

        var frame = new Border
        {
            BorderBrush = UiKit.Accent,
            BorderThickness = new Thickness(2),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        var handle = new Border
        {
            Width = 14,
            Height = 14,
            Background = UiKit.Accent,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = Cursors.SizeNWSE,
            ToolTip = "拖动缩放",
            Visibility = Visibility.Collapsed,
        };

        root.Children.Add(img);
        root.Children.Add(placeholder);
        root.Children.Add(frame);
        root.Children.Add(handle);

        root.MouseLeftButtonDown += (_, e) =>
        {
            BeginDrag(l, DragMode.Move, e, root);
        };
        handle.MouseLeftButtonDown += (_, e) =>
        {
            BeginDrag(l, DragMode.Resize, e, handle);
        };

        var visual = new LayerVisual { Root = root, Img = img, Placeholder = placeholder, Frame = frame, Handle = handle };
        _visuals[l.Id] = visual;
        _canvas.Children.Add(root);
        UpdateVisual(l);
    }

    private void UpdateVisual(Layer l)
    {
        if (!_visuals.TryGetValue(l.Id, out var v)) return;
        Canvas.SetLeft(v.Root, l.X * _pvW);
        Canvas.SetTop(v.Root, l.Y * _pvH);
        v.Root.Width = Math.Max(1, l.Width * _pvW);
        v.Root.Height = Math.Max(1, l.Height * _pvH);
        bool sel = ReferenceEquals(l, _selected);
        v.Frame.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        v.Handle.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var l in _p.Layers)
        {
            if (!_visuals.TryGetValue(l.Id, out var v)) continue;
            bool sel = ReferenceEquals(l, _selected);
            v.Frame.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
            v.Handle.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void SelectLayer(Layer l)
    {
        if (ReferenceEquals(_selected, l)) return;
        _selected = l;
        ApplySelectionState();
    }

    private void BeginDrag(Layer l, DragMode mode, MouseButtonEventArgs e, UIElement captureTarget)
    {
        if (!ReferenceEquals(_selected, l)) SelectLayer(l);
        _drag = mode;
        _dragStart = e.GetPosition(_canvas);
        _dragX = l.X;
        _dragY = l.Y;
        _dragW = l.Width;
        _dragH = l.Height;
        try { captureTarget.CaptureMouse(); } catch { }
        e.Handled = true;
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (_drag == DragMode.None || _selected == null) return;
        var l = _selected;
        var p = e.GetPosition(_canvas);
        double dx = p.X - _dragStart.X;
        double dy = p.Y - _dragStart.Y;
        if (_drag == DragMode.Move)
        {
            l.X = Clamp(_dragX + dx / _pvW, 0, 1 - _dragW);
            l.Y = Clamp(_dragY + dy / _pvH, 0, 1 - _dragH);
        }
        else
        {
            l.Width = Clamp(_dragW + dx / _pvW, 0.02, 1 - l.X);
            l.Height = Clamp(_dragH + dy / _pvH, 0.02, 1 - l.Y);
        }
        UpdateVisual(l);
        UpdateGeometryFields();
        if (!_p.Layers.Contains(l)) return;
        // Keep the list subtitle in sync via fields only (list refresh is done on mouse up).
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == DragMode.None) return;
        _drag = DragMode.None;
        try { Mouse.Captured?.ReleaseMouseCapture(); } catch { }
        e.Handled = true;
        RefreshList();
        UpdateFieldsFromSelected();
        _main.SetStatus("图层位置/大小已更新（尚未保存）。");
    }

    // ---------- actions ----------

    private async void OnImport()
    {
        var files = DialogUtil.PickFiles(_main, "导入图片或视频素材", MediaFilter);
        if (files == null || files.Length == 0) return;
        _main.SetStatus("正在读取素材信息…");
        int added = 0, failed = 0;
        try
        {
            foreach (var file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                bool image = _imageExts.Contains(ext);
                bool video = _videoExts.Contains(ext);
                if (!image && !video) { failed++; continue; }

                int vw = 0, vh = 0;
                double duration = 0;
                if (image)
                {
                    MediaUtil.TryGetImageSize(file, out vw, out vh);
                }
                else
                {
                    var pr = await Task.Run(() => { bool ok = FfmpegService.Probe(file, out var d, out var w, out var h); return (ok, d, w, h); });
                    if (pr.ok) { duration = pr.d; vw = pr.w; vh = pr.h; }
                }

                var layer = new Layer
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    SourcePath = Path.GetFullPath(file),
                    Start = 0,
                    Speed = 1,
                    BaseDuration = video ? Math.Max(0, duration) : 0,
                };

                double cw = Math.Max(1, _p.CanvasWidth), ch = Math.Max(1, _p.CanvasHeight);
                double w = 0.5, h = 0.5;
                if (vw > 0 && vh > 0)
                {
                    double pxW = w * cw;
                    double pxH = pxW * vh / vw;
                    h = pxH / ch;
                    if (h > 0.95)
                    {
                        h = 0.95;
                        w = h * ch * vw / vh / cw;
                    }
                    if (w > 0.95)
                    {
                        w = 0.95;
                        h = w * cw * vh / vw / ch;
                    }
                }
                layer.Width = Clamp(w, 0.02, 1);
                layer.Height = Clamp(h, 0.02, 1);
                layer.X = (1 - layer.Width) / 2;
                layer.Y = (1 - layer.Height) / 2;

                if (video)
                {
                    string preview = Path.Combine(AppState.ProjectDir, "preview", layer.Id + ".png");
                    double at = duration > 0 ? Math.Min(0.5, duration * 0.2) : 0.0;
                    bool ok = await Task.Run(() => FfmpegService.ExtractFrame(file, preview, at));
                    layer.PreviewPath = ok ? preview : "";
                    if (duration <= 0) failed++;
                }

                _p.Layers.Add(layer);
                _selected = layer;
                added++;
            }
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "导入失败", ex.Message);
            return;
        }

        RefreshMissing();
        RefreshList();
        RebuildCanvas();
        ApplySelectionState();
        _main.SetStatus("已导入 " + added + " 个素材" + (failed > 0 ? "（有 " + failed + " 个素材无法读取时长或格式不受支持）" : "") + "。");
    }

    private bool ApplyFields(bool showErrors)
    {
        if (_selected == null) return true;
        var l = _selected;
        if (!TryNum(_xBox.Text, out var x) || !TryNum(_yBox.Text, out var y) ||
            !TryNum(_wBox.Text, out var w) || !TryNum(_hBox.Text, out var h) ||
            !TryNum(_startBox.Text, out var start) || !TryNum(_speedBox.Text, out var speed))
        {
            if (showErrors) UiKit.ShowError(_main, "数值无效", "X、Y、宽、高、开始时间、速度都必须是数字（位置和大小使用百分比）。");
            return false;
        }

        double nx = Clamp(x / 100.0, 0, 1);
        double ny = Clamp(y / 100.0, 0, 1);
        double nw = Clamp(w / 100.0, 0.02, 1);
        double nh = Clamp(h / 100.0, 0.02, 1);
        if (nx + nw > 1) nx = Math.Max(0, 1 - nw);
        if (ny + nh > 1) ny = Math.Max(0, 1 - nh);

        l.Name = string.IsNullOrWhiteSpace(_nameBox.Text) ? "图层" : _nameBox.Text.Trim();
        l.X = nx;
        l.Y = ny;
        l.Width = nw;
        l.Height = nh;
        l.Start = Clamp(start, 0, 1800);
        l.Speed = Clamp(speed, 0.05, 8);

        UpdateVisual(l);
        RefreshList();
        UpdateFieldsFromSelected();
        return true;
    }

    private void OnRemove()
    {
        if (_selected == null) return;
        int index = _p.Layers.IndexOf(_selected);
        _p.Layers.Remove(_selected);
        _selected = _p.Layers.Count == 0 ? null : _p.Layers[Math.Clamp(index, 0, _p.Layers.Count - 1)];
        RefreshList();
        RebuildCanvas();
        ApplySelectionState();
        _main.SetStatus("已移除图层（尚未保存）。");
    }

    private async void OnRelocate()
    {
        if (_selected == null || !_selected.Missing) return;
        var file = DialogUtil.PickFile(_main, "重新指定素材文件", MediaFilter);
        if (string.IsNullOrWhiteSpace(file)) return;
        if (!File.Exists(file))
        {
            UiKit.ShowError(_main, "文件不存在", "所选文件不存在。");
            return;
        }
        try
        {
            var l = _selected;
            l.SourcePath = Path.GetFullPath(file);
            l.Missing = false;
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (IsVideo(l.SourcePath))
            {
                var pr = await Task.Run(() => { bool ok = FfmpegService.Probe(l.SourcePath, out var d, out var w, out var h); return (ok, d, w, h); });
                if (pr.ok) l.BaseDuration = Math.Max(0, pr.d);
                string preview = Path.Combine(AppState.ProjectDir, "preview", l.Id + ".png");
                bool ok2 = await Task.Run(() => FfmpegService.ExtractFrame(l.SourcePath, preview, pr.d > 0 ? Math.Min(0.5, pr.d * 0.2) : 0.0));
                l.PreviewPath = ok2 ? preview : "";
            }
            else
            {
                l.BaseDuration = 0;
                l.PreviewPath = "";
                if (!_imageExts.Contains(ext))
                {
                    UiKit.ShowError(_main, "格式不支持", "该文件类型不受支持：" + ext);
                }
            }
            RefreshMissing();
            RefreshList();
            RebuildCanvas();
            ApplySelectionState();
            _main.SetStatus("已重新指定图层素材。");
        }
        catch (Exception ex)
        {
            UiKit.ShowError(_main, "重新指定素材失败", ex.Message);
        }
    }

    private void OnSave()
    {
        if (!ApplyFields(true)) return;
        if (_main.SaveQuietly())
            _main.SetStatus("工程已保存：" + AppState.ProjectFile);
    }

    private void OnExport()
    {
        if (!ApplyFields(true)) return;
        if (!_main.SaveQuietly()) return;
        _main.ShowExport();
    }

    private void OnBack()
    {
        ApplyFields(false);
        _main.SaveQuietly();
        _main.ShowStart();
    }
}
