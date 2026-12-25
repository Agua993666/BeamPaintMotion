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
        Build();
    }

    private void Build()
    {
        var title = UiKit.H1(L.T("欢迎使用 BeamAnimationPaintStudio"));
        var desc = UiKit.Text(L.T(
            "为 BeamNG.drive 车辆制作带动画的涂装（VP9 WebM 视频），并自动打包成可安装的 BeamNG 模组。\n" +
            "流程：定位游戏目录（或使用自定义 mod 车辆）→ 新建工程并扫描车型/变体 → 选择 UV → 导入素材、编辑图层、调整时间轴 → 导出并打包。"),
            14, false, UiKit.Muted, true);
        desc.Margin = new Thickness(0, 8, 0, 0);

        var btnNew = UiKit.Btn(L.T("新建工程"), true, () => _main.ShowSetup());
        var btnOpen = UiKit.Btn(L.T("打开工程"), false, () => _main.OpenProjectInteractive());
        var buttons = UiKit.HStack(8, btnNew, btnOpen);
        buttons.Margin = new Thickness(0, 18, 0, 4);

        var hero = new StackPanel();
        hero.Children.Add(title);
        hero.Children.Add(desc);
        hero.Children.Add(buttons);

        var panel = new StackPanel
        {
            MaxWidth = 1040,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 14,
            Padding = new Thickness(0, 4, 0, 16),
        };
        panel.Children.Add(hero);
        panel.Children.Add(UiKit.Card(BuildRecentCard(), 20));
        panel.Children.Add(UiKit.Card(BuildInfoCard(), 20));
        panel.Children.Add(UiKit.Card(BuildNoteCard(), 20));

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
    }

    private UIElement BuildRecentCard()
    {
        var root = new StackPanel();
        root.Children.Add(UiKit.H2(L.T("已保存的工程")));
        var list = AppState.Config.RecentProjects ?? new List<RecentProject>();
        if (list.Count == 0)
        {
            var hint = UiKit.Hint(L.T("还没有保存过的工程。新建或打开工程并保存后，会自动出现在这里。"));
            hint.Margin = new Thickness(0, 10, 0, 0);
            root.Children.Add(hint);
            return root;
        }

        var listView = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = false,
            MaxHeight = 320,
            Margin = new Thickness(0, 6, 0, 0),
            Padding = new Thickness(0),
        };
        ScrollViewer.SetVerticalScrollBarVisibility(listView, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(listView, ScrollBarVisibility.Disabled);

        foreach (var item in list)
        {
            bool exists = !string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path);
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new FontIcon
            {
                Glyph = "\uE8A5",
                FontSize = 20,
                Foreground = exists ? UiKit.Accent : UiKit.Muted,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0),
            };
            Grid.SetColumn(icon, 0);
            row.Children.Add(icon);

            var textPanel = new StackPanel { Spacing = 1 };
            var nameText = UiKit.Text(item.Name + (exists ? "" : "  " + L.T("（文件不存在）")), 14, true,
                exists ? null : UiKit.Red);
            nameText.TextTrimming = TextTrimming.CharacterEllipsis;
            textPanel.Children.Add(nameText);
            var meta = UiKit.Hint(L.F("车辆：{0} / {1}", item.Vehicle, item.Variant) + "  ·  " +
                                   L.F("保存时间：{0}", item.SavedAt ?? ""));
            textPanel.Children.Add(meta);
            var pathHint = UiKit.Hint(item.Path);
            textPanel.Children.Add(pathHint);
            Grid.SetColumn(textPanel, 1);
            row.Children.Add(textPanel);

            var itemLocal = item;
            var open = UiKit.Btn(L.T("打开"), true, () =>
            {
                try
                {
                    _main.OpenProjectFile(itemLocal.Path);
                }
                catch (Exception ex)
                {
                    UiKit.ShowError(_main, L.T("打开工程失败"), ex.Message);
                }
            });
            open.IsEnabled = exists;
            var remove = UiKit.Btn(L.T("从列表移除"), false, () =>
            {
                ConfigService.RemoveRecent(itemLocal.Path);
                Build();
                _main.SetStatus(L.T("已从列表移除。"));
            });
            var btns = UiKit.HStack(6, open, remove);
            btns.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(btns, 2);
            row.Children.Add(btns);

            var lvi = new ListViewItem
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 8, 8, 8),
            };
            listView.Items.Add(lvi);
        }

        root.Children.Add(listView);
        return root;
    }

    private UIElement BuildInfoCard()
    {
        var info = new StackPanel { Spacing = 8 };
        info.Children.Add(UiKit.H2(L.T("当前状态")));

        Grid Row(string label, string value, bool wrap)
        {
            var g = new Grid { ColumnSpacing = 12 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var lbl = UiKit.Text(label, 12, false, UiKit.Muted);
            lbl.VerticalAlignment = VerticalAlignment.Top;
            lbl.Margin = new Thickness(0, 2, 0, 0);
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);
            var val = UiKit.Text(value, 14, false, null, wrap);
            val.TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis;
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            return g;
        }

        string game = _main.GameDir;
        info.Children.Add(Row(L.T("游戏目录"), string.IsNullOrWhiteSpace(game) ? L.T("（未设置）") : game, true));
        info.Children.Add(Row(L.T("内置车型目录"), L.F(
            "{0} 款车型；实际可用车型、变体与 UV 会在新建工程时从游戏目录动态扫描。",
            AppState.Catalog.Vehicles.Count), true));

        var p = AppState.Project;
        if (p != null)
        {
            var projLine = p.Name + "（" + p.VehicleName + " / " + (p.VariantLabel ?? "") + "）";
            info.Children.Add(Row(L.T("上次打开的工程"), projLine, true));
            var hint = UiKit.Hint(L.T("可以点击“打开工程”，或使用窗口右上角的按钮。"));
            info.Children.Add(hint);
        }
        return info;
    }

    private UIElement BuildNoteCard()
    {
        var note = new StackPanel();
        note.Children.Add(UiKit.H2(L.T("关于此版本")));
        var noteText = UiKit.Text(L.T(
            "• 界面使用 WinUI 3（Windows App SDK 1.8 + .NET 10）实现。\n" +
            "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
            "• 主要功能：动态扫描车型及两级变体选择、自定义 mod 车辆（可导入 UV 或使用黑色画布）、首页已保存工程列表、图片/视频/GIF 图层、图层位置/大小/旋转/镜像、图层对称属性（映射/一次性克隆）、显隐与排序、起始时间/显式长度/裁剪/倍速与不透明度、动画播放方式（循环或停在末帧）、时间轴拖拽、时间轴上方提供上一帧/播放暂停/下一帧控制、画布缩放与随窗口自适应、界面内实时动画预览、撤销/重做、中文/English 切换、导出 VP9 WebM 并自动生成与打包 BeamNG 模组（导出文件名为工程名）。\n" +
            "• 快捷键：Ctrl+S 保存，Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+D 复制图层，Delete 删除选中图层，Ctrl+E 导出并打包，Ctrl+↑/Ctrl+↓ 调整图层顺序，空格 播放/暂停，Ctrl+←/Ctrl+→ 上一帧/下一帧，Ctrl+0 适应窗口，Ctrl+1 缩放 100%；点击画布后可用方向键微调图层位置、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放。完整列表按 F1 或“快捷键…”。"),
            12, false, UiKit.Muted, true);
        noteText.Margin = new Thickness(0, 10, 0, 0);
        noteText.LineHeight = 20;
        note.Children.Add(noteText);
        return note;
    }
}
