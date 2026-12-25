using System.Windows;
using System.Windows.Controls;

namespace Baps;

public class StartPanel : UserControl
{
    public StartPanel(MainWindow main)
    {
        var title = UiKit.H1(L.T("欢迎使用 BeamAnimationPaintStudio"));
        var desc = UiKit.Hint(L.T(
            "为 BeamNG.drive 车辆制作带动画的涂装（VP9 WebM 视频），并自动打包成可安装的 BeamNG 模组。\n" +
            "流程：定位游戏目录（或使用自定义 mod 车辆）→ 新建工程并扫描车型/变体 → 选择 UV → 导入素材、绘制与编辑图层、调整时间轴 → 导出并打包。"));

        var btnNew = UiKit.Btn(L.T("新建工程"), true, () => main.ShowSetup());
        var btnOpen = UiKit.Btn(L.T("打开工程"), false, () => main.OpenProjectInteractive());
        btnOpen.Margin = new Thickness(8, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(btnNew);
        buttons.Children.Add(btnOpen);

        var first = new StackPanel();
        first.Children.Add(title);
        first.Children.Add(desc);
        first.Children.Add(buttons);

        var info = new StackPanel();
        info.Children.Add(UiKit.H2(L.T("当前状态")));
        var gameLine = UiKit.Text(L.T("游戏目录：") + (string.IsNullOrWhiteSpace(main.GameDir) ? L.T("（未设置）") : main.GameDir), 13, wrap: true);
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
            "• 界面使用 WPF（.NET 6）实现。需求文档中的 WinUI 3 依赖（Windows App SDK / Windows SDK / NuGet）在开发环境无法获取，因此以 WPF 作为功能等价的界面层。\n" +
            "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
            "• 主要功能：动态扫描车型及两级变体选择、自定义 mod 车辆（可导入 UV 或使用黑色画布）、图片/视频/GIF 图层、画布拖放与位置/大小调整、图层显隐与排序、每层起始时间/长度/倍速与不透明度、时间轴拖拽、撤销/重做、绘制工具（画笔/橡皮/形状/文字/填充）、中文/English 切换、导出 VP9 WebM 并自动生成与打包 BeamNG 模组。\n" +
            "• 快捷键：Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+S 保存，Ctrl+D 复制图层，Delete 删除选中图层；在画布上可用鼠标拖动、缩放图层。"));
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
