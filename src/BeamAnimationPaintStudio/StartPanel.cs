using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Baps;

public class StartPanel : UserControl
{
    private readonly MainWindow _main;

    // 工程卡片尺寸（Flutter / Material 3 风格卡片：16 圆角、16 内边距、固定比例缩略图）。
    private const double CardWidth = 360;
    private const double CardPadding = 16;
    private const double ThumbWidth = CardWidth - 2 - CardPadding * 2;
    private const double ThumbHeight = 180;
    private const double ThumbCornerRadius = 8;

    public StartPanel(MainWindow main)
    {
        _main = main;
        Content = Build();
    }

    private UIElement Build()
    {
        var headerLeft = UiKit.PageHeader("BeamAnimationPaintStudio", L.T(
            "为 BeamNG.drive 车辆制作带动画的涂装（VP9 WebM 视频），并自动打包成可安装的 BeamNG 模组。\n" +
            "流程：定位游戏目录（或使用自定义 mod 车辆）→ 新建工程并扫描车型/变体 → 选择 UV → 导入素材、编辑图层、调整时间轴 → 导出并打包。"));

        var openBtn = UiKit.Btn(L.T("打开工程…"), false, () => _main.OpenProjectInteractive());
        openBtn.VerticalAlignment = VerticalAlignment.Top;

        var headerGrid = new Grid { ColumnSpacing = 16 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(headerLeft, 0);
        headerGrid.Children.Add(headerLeft);
        Grid.SetColumn(openBtn, 1);
        headerGrid.Children.Add(openBtn);

        var panel = UiKit.PageStack();
        panel.Children.Add(headerGrid);
        panel.Children.Add(BuildNewProjectHero());

        var recentTitle = UiKit.H2(L.T("已保存的工程"));
        recentTitle.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(recentTitle);
        panel.Children.Add(BuildRecentList());

        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
    }

    private Button BuildNewProjectHero()
    {
        var content = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
        };
        content.Children.Add(new FontIcon
        {
            Glyph = "\uE710",
            FontSize = 26,
            Foreground = UiKit.Accent,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        content.Children.Add(new TextBlock
        {
            Text = L.T("新建工程"),
            FontFamily = UiKit.Font,
            FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = UiKit.Ink,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        content.Children.Add(UiKit.Text(L.T("从车辆与 UV 开始创建新的动画涂装工程"), 12, false, UiKit.Muted));

        var hero = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Height = 170,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(16),
            Background = UiKit.White,
            BorderBrush = UiKit.Brush("#E5E5E5"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0),
        };
        try
        {
            hero.Resources["ButtonBackgroundPointerOver"] = UiKit.Brush("#F7F7F7");
            hero.Resources["ButtonBackgroundPressed"] = UiKit.Brush("#F0F0F0");
            hero.Resources["ButtonBorderBrushPointerOver"] = UiKit.Accent;
            hero.Resources["ButtonBorderBrushPressed"] = UiKit.AccentDark;
            // Material 卡片式轻微投影（与工程卡片同款）。
            hero.Shadow = new ThemeShadow();
            hero.Translation = new Vector3(0, 0, 8);
        }
        catch { }
        hero.Click += (_, __) => _main.ShowSetup();
        return hero;
    }

    private UIElement BuildRecentList()
    {
        var list = AppState.Config.RecentProjects ?? new List<RecentProject>();
        if (list.Count == 0)
        {
            return new Border
            {
                Background = UiKit.Brush("#FAFAFA"),
                BorderBrush = UiKit.Brush("#E5E5E5"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(24),
                Child = UiKit.Hint(L.T("还没有保存过的工程。新建或打开工程并保存后，会自动出现在这里。")),
            };
        }

        var wrap = new WrapPanel { ItemSpacing = 16, LineSpacing = 16 };
        foreach (var item in list) wrap.Children.Add(BuildProjectCard(item));
        return wrap;
    }

    private UIElement BuildProjectCard(RecentProject item)
    {
        bool exists = !string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path);

        Project project = null;
        string projectDir = "";
        if (exists)
        {
            try
            {
                projectDir = Path.GetDirectoryName(item.Path) ?? "";
                project = ProjectService.Load(item.Path);
            }
            catch
            {
                project = null;
                projectDir = "";
            }
        }

        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(BuildThumbnail(project, projectDir));

        var texts = new StackPanel { Spacing = 4 };
        var name = UiKit.Text(item.Name + (exists ? "" : "  " + L.T("（文件不存在）")), 16, true,
            exists ? null : UiKit.Red);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.TextWrapping = TextWrapping.NoWrap;
        name.Margin = new Thickness(0, 0, 40, 0);
        texts.Children.Add(name);

        var vehicle = UiKit.Text(L.F("车辆：{0} / {1}", item.Vehicle, item.Variant), 13, false, UiKit.Muted);
        vehicle.TextWrapping = TextWrapping.NoWrap;
        vehicle.TextTrimming = TextTrimming.CharacterEllipsis;
        texts.Children.Add(vehicle);

        var pathHint = UiKit.Text(item.Path ?? "", 12, false, UiKit.Muted);
        pathHint.TextWrapping = TextWrapping.NoWrap;
        pathHint.TextTrimming = TextTrimming.CharacterEllipsis;
        UiKit.Tip(pathHint, item.Path ?? "");
        texts.Children.Add(pathHint);
        content.Children.Add(texts);

        string modified = item.SavedAt ?? "";
        if (string.IsNullOrWhiteSpace(modified) && exists)
        {
            try { modified = File.GetLastWriteTime(item.Path).ToString("yyyy-MM-dd HH:mm:ss"); }
            catch { }
        }
        if (!string.IsNullOrWhiteSpace(modified))
        {
            var time = UiKit.Text(L.F("修改时间：{0}", modified), 11, false, UiKit.Muted);
            time.TextWrapping = TextWrapping.NoWrap;
            time.TextTrimming = TextTrimming.CharacterEllipsis;
            content.Children.Add(time);
        }

        var itemLocal = item;
        var open = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(CardPadding),
            CornerRadius = new CornerRadius(15),
            IsEnabled = exists,
        };
        try
        {
            open.Resources["ButtonBackgroundPointerOver"] = UiKit.Brush("#F7F9FC");
            open.Resources["ButtonBackgroundPressed"] = UiKit.Brush("#EDF2F9");
            open.Resources["ButtonBackgroundDisabled"] = UiKit.Transparent;
            open.Resources["ButtonBorderBrush"] = UiKit.Transparent;
            open.Resources["ButtonBorderBrushPointerOver"] = UiKit.Transparent;
            open.Resources["ButtonBorderBrushPressed"] = UiKit.Transparent;
        }
        catch { }
        open.Click += (_, __) =>
        {
            try
            {
                _main.OpenProjectFile(itemLocal.Path);
            }
            catch (Exception ex)
            {
                UiKit.ShowError(_main, L.T("打开工程失败"), ex.Message);
            }
        };

        var remove = new Button
        {
            Content = new SymbolIcon(Symbol.Delete),
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            // 标题行右侧的 Material 风格图标按钮：竖屏 = 卡片内边距 16 + 缩略图高 180 + 间距 12，再垂直居中于标题行。
            Margin = new Thickness(0, CardPadding + ThumbHeight + 12 - 5, CardPadding, 0),
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(16),
        };
        try
        {
            remove.Resources["ButtonBackgroundPointerOver"] = UiKit.White;
            remove.Resources["ButtonBackgroundPressed"] = UiKit.Brush("#E6E6E6");
            remove.Resources["ButtonBorderBrush"] = UiKit.Transparent;
            remove.Resources["ButtonBorderBrushPointerOver"] = UiKit.Transparent;
            remove.Resources["ButtonBorderBrushPressed"] = UiKit.Transparent;
        }
        catch { }
        UiKit.Tip(remove, L.T("从列表移除"));
        remove.Click += (_, __) =>
        {
            ConfigService.RemoveRecent(itemLocal.Path);
            Content = Build();
            _main.SetStatus(L.T("已从列表移除。"));
        };

        var grid = new Grid();
        grid.Children.Add(open);
        grid.Children.Add(remove);

        var menu = new MenuFlyout();
        var editInfo = new MenuFlyoutItem
        {
            Text = L.T("编辑工程信息"),
            Icon = new FontIcon { Glyph = "\uE70F" },
            IsEnabled = exists,
        };
        editInfo.Click += (_, __) =>
        {
            try { _main.ShowProjectInfoDialog(itemLocal.Path); }
            catch (Exception ex) { UiKit.ShowError(_main, L.T("编辑工程信息失败"), ex.Message); }
        };
        menu.Items.Add(editInfo);
        var openLocation = new MenuFlyoutItem
        {
            Text = L.T("打开文件所在路径"),
            Icon = new FontIcon { Glyph = "\uE838" },
            IsEnabled = exists,
        };
        openLocation.Click += (_, __) => _main.OpenProjectLocation(itemLocal.Path);
        menu.Items.Add(openLocation);

        var card = new Border
        {
            Width = CardWidth,
            Background = UiKit.White,
            BorderBrush = UiKit.Brush("#E3E3E3"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Child = grid,
            ContextFlyout = menu,
        };
        try
        {
            // Material 卡片式轻微投影（Flutter Card elevation 1）。
            card.Shadow = new ThemeShadow();
            card.Translation = new Vector3(0, 0, 8);
        }
        catch { }
        return card;
    }

    /// <summary>主页卡片缩略图：按工程画布比例把 UV 与各可见图层（含对称映射）合成成静态预览，失败时显示占位图标。</summary>
    private static UIElement BuildThumbnail(Project project, string projectDir)
    {
        double innerW = ThumbWidth - 2, innerH = ThumbHeight - 2;
        var host = new Grid
        {
            Width = innerW,
            Height = innerH,
            Background = UiKit.Brush("#0E0F11"),
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, innerW, innerH) },
            IsHitTestVisible = false,
        };

        // 优先使用保存时生成的静态封面文件：小图异步加载，先显示占位图标，再填入图片。
        string coverPath = project != null ? CoverService.PathFor(projectDir) : "";
        if (project != null && !string.IsNullOrWhiteSpace(coverPath) && File.Exists(coverPath))
        {
            var placeholder = new FontIcon
            {
                Glyph = "\uE8A5",
                FontSize = 30,
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x6B, 0x70, 0x79)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var cover = new Image
            {
                Width = innerW,
                Height = innerH,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
            };
            host.Children.Add(placeholder);
            host.Children.Add(cover);
            _ = SetCoverImageAsync(cover, placeholder, coverPath);
            return FrameThumb(host);
        }

        if (project == null || project.CanvasWidth <= 0 || project.CanvasHeight <= 0 || string.IsNullOrWhiteSpace(projectDir))
        {
            host.Children.Add(new FontIcon
            {
                Glyph = "\uE8A5",
                FontSize = 30,
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x6B, 0x70, 0x79)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            return FrameThumb(host);
        }

        double cw = project.CanvasWidth, ch = project.CanvasHeight;
        double scale = Math.Min(innerW / cw, innerH / ch);
        double sw = Math.Max(1, cw * scale), sh = Math.Max(1, ch * scale);
        var stage = new Canvas
        {
            Width = sw,
            Height = sh,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Black),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, sw, sh) },
        };

        string uvPath = Path.Combine(projectDir, project.UvFile ?? "");
        if (File.Exists(uvPath))
        {
            var uvImage = new Image
            {
                Width = sw,
                Height = sh,
                Stretch = Stretch.Fill,
                IsHitTestVisible = false,
            };
            _ = SetThumbImageAsync(uvImage, uvPath);
            stage.Children.Add(uvImage);
        }

        foreach (var l in project.Layers ?? new List<Layer>())
        {
            if (l == null || !l.Visible) continue;
            AddThumbLayer(stage, l, sw, sh, projectDir);
            if (SymmetryUtil.IsMapActive(l))
            {
                var mirrored = SymmetryUtil.MirroredLayer(l, keepId: true);
                if (mirrored != null) AddThumbLayer(stage, mirrored, sw, sh, projectDir);
            }
        }
        host.Children.Add(stage);
        return FrameThumb(host);
    }

    private static Border FrameThumb(UIElement child) => new Border
    {
        Width = ThumbWidth,
        Height = ThumbHeight,
        Background = UiKit.Brush("#0E0F11"),
        BorderBrush = UiKit.Brush("#DEDEDE"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(ThumbCornerRadius),
        Child = child,
    };

    private static void AddThumbLayer(Canvas stage, Layer l, double stageW, double stageH, string projectDir)
    {
        string src = ThumbLayerSource(l, projectDir);
        if (string.IsNullOrWhiteSpace(src)) return;
        double w = Math.Max(2, l.Width * stageW), h = Math.Max(2, l.Height * stageH);
        var g = new Grid
        {
            Width = w,
            Height = h,
            Opacity = Math.Clamp(l.Opacity, 0, 1),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform { Angle = l.Rotation },
            Clip = new RectangleGeometry { Rect = new Rect(0, 0, w, h) },
            IsHitTestVisible = false,
        };
        var img = new Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform { ScaleX = l.FlipH ? -1 : 1, ScaleY = l.FlipV ? -1 : 1 },
        };
        // 异步解码首帧为静态位图（动图也不会播放动画），解码完成前保持占位底色。
        _ = SetThumbImageAsync(img, src);
        g.Children.Add(img);
        Canvas.SetLeft(g, l.X * stageW);
        Canvas.SetTop(g, l.Y * stageH);
        stage.Children.Add(g);
    }

    private static async Task SetThumbImageAsync(Image img, string path)
    {
        try
        {
            var src = await MediaUtil.LoadImageAsync(path);
            if (src != null) img.Source = src;
        }
        catch { }
    }

    private static async Task SetCoverImageAsync(Image cover, FontIcon placeholder, string path)
    {
        try
        {
            var src = await MediaUtil.LoadImageAsync(path);
            if (src != null)
            {
                cover.Source = src;
                placeholder.Visibility = Visibility.Collapsed;
            }
        }
        catch { }
    }

    private static string ThumbLayerSource(Layer l, string projectDir)
    {
        if (l == null) return "";
        if (!string.IsNullOrWhiteSpace(l.PreviewPath) && File.Exists(l.PreviewPath)) return l.PreviewPath;
        string src = l.SourcePath ?? "";
        if (string.IsNullOrWhiteSpace(src) || !File.Exists(src)) return "";
        string ext = Path.GetExtension(src);
        if (ext.Equals(".gif", StringComparison.OrdinalIgnoreCase) || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            string frame = FirstPreviewFrame(l.Id, projectDir);
            if (!string.IsNullOrWhiteSpace(frame)) return frame;
            return src;
        }
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) || ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
            return src;
        // 视频图层没有静态预览时使用已抽出的首帧，避免封面空白。
        return FirstPreviewFrame(l.Id, projectDir);
    }

    private static string FirstPreviewFrame(string layerId, string projectDir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(layerId) || string.IsNullOrWhiteSpace(projectDir)) return "";
            string dir = Path.Combine(projectDir, "preview_frames", layerId);
            if (!Directory.Exists(dir)) return "";
            string first = null;
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                string e = Path.GetExtension(f);
                if (!e.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !e.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) &&
                    !e.Equals(".png", StringComparison.OrdinalIgnoreCase)) continue;
                if (first == null || string.CompareOrdinal(Path.GetFileName(f), Path.GetFileName(first)) < 0) first = f;
            }
            return first ?? "";
        }
        catch { return ""; }
    }
}
