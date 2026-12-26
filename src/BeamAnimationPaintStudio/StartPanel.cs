using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Baps;

public class StartPanel : UserControl
{
    private readonly MainWindow _main;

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

        var icon = new FontIcon
        {
            Glyph = "\uE8A5",
            FontSize = 22,
            Foreground = exists ? UiKit.Accent : UiKit.Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var name = UiKit.Text(item.Name + (exists ? "" : "  " + L.T("（文件不存在）")), 14, true,
            exists ? null : UiKit.Red);
        name.TextTrimming = TextTrimming.CharacterEllipsis;

        var meta = UiKit.Hint(L.F("车辆：{0} / {1}", item.Vehicle, item.Variant) + "  ·  " +
                               L.F("保存时间：{0}", item.SavedAt ?? ""));
        meta.TextWrapping = TextWrapping.NoWrap;
        meta.TextTrimming = TextTrimming.CharacterEllipsis;

        var pathHint = UiKit.Hint(item.Path ?? "");
        pathHint.TextWrapping = TextWrapping.NoWrap;
        pathHint.TextTrimming = TextTrimming.CharacterEllipsis;
        UiKit.Tip(pathHint, item.Path ?? "");

        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(name);
        texts.Children.Add(meta);
        texts.Children.Add(pathHint);

        var inner = new Grid { ColumnSpacing = 10 };
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(icon, 0);
        inner.Children.Add(icon);
        Grid.SetColumn(texts, 1);
        inner.Children.Add(texts);

        var itemLocal = item;
        var open = new Button
        {
            Content = inner,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 10, 8, 10),
            CornerRadius = new CornerRadius(8),
            IsEnabled = exists,
        };
        try
        {
            open.Resources["ButtonBackgroundPointerOver"] = UiKit.Brush("#F5F5F5");
            open.Resources["ButtonBackgroundPressed"] = UiKit.Brush("#EEEEEE");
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
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 4, 0),
        };
        UiKit.Tip(remove, L.T("从列表移除"));
        remove.Click += (_, __) =>
        {
            ConfigService.RemoveRecent(itemLocal.Path);
            Content = Build();
            _main.SetStatus(L.T("已从列表移除。"));
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(open, 0);
        grid.Children.Add(open);
        Grid.SetColumn(remove, 1);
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

        return new Border
        {
            Width = 360,
            Background = UiKit.White,
            BorderBrush = UiKit.Brush("#E5E5E5"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Child = grid,
            ContextFlyout = menu,
        };
    }
}
