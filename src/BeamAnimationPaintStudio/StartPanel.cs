using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Baps;

public class StartPanel : UserControl
{
    public StartPanel(MainWindow main)
    {
        var title = UiKit.H1("欢迎使用 BeamAnimationPaintStudio");
        var desc = UiKit.Hint(
            "为 BeamNG.drive 官方车辆制作带动画的涂装（VP9 WebM 视频），并自动打包成可安装的 BeamNG 模组。\n" +
            "流程：定位游戏目录 → 新建工程并扫描车型/变体 → 选择 UV → 导入素材、调整位置和大小 → 导出并打包。");

        var btnNew = UiKit.Btn("新建工程", true, () => main.ShowSetup());
        var btnOpen = UiKit.Btn("打开工程", false, () => main.OpenProjectInteractive());
        btnOpen.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(btnNew);
        buttons.Children.Add(btnOpen);

        var first = new StackPanel();
        first.Children.Add(title);
        first.Children.Add(desc);
        first.Children.Add(buttons);

        var info = new StackPanel();
        info.Children.Add(UiKit.H2("当前状态"));
        var gameLine = UiKit.Text("游戏目录：" + (string.IsNullOrWhiteSpace(main.GameDir) ? "（未设置）" : main.GameDir), 13, wrap: true);
        gameLine.Margin = new Thickness(0, 8, 0, 4);
        info.Children.Add(gameLine);
        info.Children.Add(UiKit.Hint(
            "内置车型目录：" + AppState.Catalog.Vehicles.Count + " 款车型；实际可用车型、变体与 UV 会在新建工程时从游戏目录动态扫描。"));

        var p = AppState.Project;
        if (p != null)
        {
            var projLine = UiKit.Text(
                "上次打开的工程：" + p.Name + "（" + p.VehicleName + " / " + (p.VariantLabel ?? "") + "）",
                13, true);
            projLine.Margin = new Thickness(0, 10, 0, 2);
            info.Children.Add(projLine);
            info.Children.Add(UiKit.Hint("可以点击“打开工程”，或使用窗口右上角的按钮。"));
        }

        var note = new StackPanel();
        note.Children.Add(UiKit.H2("关于此基础版本"));
        var noteText = UiKit.Hint(
            "• 基础版界面使用 WPF（.NET 6）实现。需求文档中的 WinUI 3 依赖（Windows App SDK / Windows SDK / NuGet）在当前环境无法获取，因此以 WPF 作为功能等价的界面层。\n" +
            "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
            "• 当前基础功能：动态扫描车型及两级变体选择、UV 复制入工程、导入图片/视频素材、图层位置/大小/名称调整、时长与速度设置、导出 VP9 WebM 并自动生成 BeamNG 模组（HTML + Lua + jbeam + materials.json）。\n" +
            "• 图层时间轴拖拽、历史记录、绘制工具、中英双语切换等将在后续版本完善。");
        noteText.Margin = new Thickness(0, 8, 0, 0);
        note.Children.Add(noteText);

        var panel = new StackPanel();
        var c1 = UiKit.Card(first, 20);
        c1.Margin = new Thickness(0, 0, 0, 12);
        var c2 = UiKit.Card(info, 16);
        c2.Margin = new Thickness(0, 0, 0, 12);
        var c3 = UiKit.Card(note, 16);
        panel.Children.Add(c1);
        panel.Children.Add(c2);
        panel.Children.Add(c3);

        Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Padding = new Thickness(4), Child = panel },
        };
    }
}
