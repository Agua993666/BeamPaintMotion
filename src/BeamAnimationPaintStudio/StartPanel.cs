using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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
        var desc = UiKit.Hint(L.T(
            "为 BeamNG.drive 车辆制作带动画的涂装（VP9 WebM 视频），并自动打包成可安装的 BeamNG 模组。\n" +
            "流程：定位游戏目录（或使用自定义 mod 车辆）→ 新建工程并扫描车型/变体 → 选择 UV → 导入素材、编辑图层、调整时间轴 → 导出并打包。"));

        var btnNew = UiKit.Btn(L.T("新建工程"), true, () => _main.ShowSetup());
        var btnOpen = UiKit.Btn(L.T("打开工程"), false, () => _main.OpenProjectInteractive());
        btnOpen.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(btnNew);
        buttons.Children.Add(btnOpen);

        var first = new StackPanel();
        first.Children.Add(title);
        first.Children.Add(desc);
        first.Children.Add(buttons);

        var recentCard = UiKit.Card(BuildRecentCard(), 16);

        var info = new StackPanel();
        info.Children.Add(UiKit.H2(L.T("当前状态")));
        var gameLine = UiKit.Text(L.T("游戏目录：") + (string.IsNullOrWhiteSpace(_main.GameDir) ? L.T("（未设置）") : _main.GameDir), 13, wrap: true);
        gameLine.Margin = new Thickness(0, 8, 0, 4);
        info.Children.Add(gameLine);
        info.Children.Add(UiKit.Hint(L.F(
            "内置车型目录：{0} 款车型；实际可用车型、变体与 UV 会在新建工程时从游戏目录动态扫描。",
            AppState.Catalog.Vehicles.Count)));

        var p = AppState.Project;
        if (p != null)
        {
            var projLine = UiKit.Text(
                L.T("上次打开的工程：") + p.Name + "（" + p.VehicleName + " / " + (p.VariantLabel ?? "") + "）",
                13, true);
            projLine.Margin = new Thickness(0, 10, 0, 2);
            info.Children.Add(projLine);
            info.Children.Add(UiKit.Hint(L.T("可以点击“打开工程”，或使用窗口右上角的按钮。")));
        }

        var note = new StackPanel();
        note.Children.Add(UiKit.H2(L.T("关于此版本")));
        var noteText = UiKit.Hint(L.T(
            "• 界面使用 WinUI 3（Windows App SDK 1.8 + .NET 10）实现。\n" +
            "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
            "• 主要功能：动态扫描车型及两级变体选择、自定义 mod 车辆（可导入 UV 或使用黑色画布）、首页已保存工程列表、图片/视频/GIF 图层、图层位置/大小/旋转/镜像、图层对称属性（映射/一次性克隆）、显隐与排序、起始时间/显式长度/裁剪/倍速与不透明度、动画播放方式（循环或停在末帧）、时间轴拖拽、时间轴上方提供上一帧/播放暂停/下一帧控制、画布缩放与随窗口自适应、界面内实时动画预览、撤销/重做、中文/English 切换、导出 VP9 WebM 并自动生成与打包 BeamNG 模组（导出文件名为工程名）。\n" +
            "• 快捷键：Ctrl+S 保存，Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+D 复制图层，Delete 删除选中图层，Ctrl+E 导出并打包，Ctrl+↑/Ctrl+↓ 调整图层顺序，空格 播放/暂停，Ctrl+←/Ctrl+→ 上一帧/下一帧，Ctrl+0 适应窗口，Ctrl+1 缩放 100%；点击画布后可用方向键微调图层位置、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放。完整列表按 F1 或“快捷键…”。"));
        noteText.Margin = new Thickness(0, 8, 0, 0);
        note.Children.Add(noteText);

        var panel = new StackPanel();
        var c1 = UiKit.Card(first, 20);
        c1.Margin = new Thickness(0, 0, 0, 12);
        recentCard.Margin = new Thickness(0, 0, 0, 12);
        var c2 = UiKit.Card(info, 16);
        c2.Margin = new Thickness(0, 0, 0, 12);
        var c3 = UiKit.Card(note, 16);
        panel.Children.Add(c1);
        panel.Children.Add(recentCard);
        panel.Children.Add(c2);
        panel.Children.Add(c3);

        var sv = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Padding = new Thickness(4), Child = panel },
        };
        Content = sv;
    }

    private UIElement BuildRecentCard()
    {
        var root = new StackPanel();
        root.Children.Add(UiKit.H2(L.T("已保存的工程")));
        var list = AppState.Config.RecentProjects ?? new List<RecentProject>();
        if (list.Count == 0)
        {
            var hint = UiKit.Hint(L.T("还没有保存过的工程。新建或打开工程并保存后，会自动出现在这里。"));
            hint.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(hint);
            return root;
        }

        var listPanel = new StackPanel();
        foreach (var item in list)
        {
            bool exists = !string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path);
            var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textPanel = new StackPanel();
            var nameText = UiKit.Text(item.Name + (exists ? "" : "  " + L.T("（文件不存在）")), 13, true,
                exists ? null : UiKit.Red);
            textPanel.Children.Add(nameText);
            var meta = UiKit.Hint(L.F("车辆：{0} / {1}", item.Vehicle, item.Variant) + "  ·  " +
                                   L.F("保存时间：{0}", item.SavedAt ?? ""));
            meta.Margin = new Thickness(0, 2, 0, 0);
            textPanel.Children.Add(meta);
            var pathHint = UiKit.Hint(item.Path);
            pathHint.Margin = new Thickness(0, 2, 0, 0);
            textPanel.Children.Add(pathHint);
            Grid.SetColumn(textPanel, 0);
            row.Children.Add(textPanel);

            var itemLocal = item;
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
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
            remove.Margin = new Thickness(6, 0, 0, 0);
            btns.Children.Add(open);
            btns.Children.Add(remove);
            Grid.SetColumn(btns, 1);
            row.Children.Add(btns);
            listPanel.Children.Add(row);
            listPanel.Children.Add(new Border { Height = 1, Background = UiKit.Line, Margin = new Thickness(0, 4, 0, 0) });
        }

        var scroll = new ScrollViewer
        {
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 0),
            Content = listPanel,
        };
        root.Children.Add(scroll);
        return root;
    }
}
