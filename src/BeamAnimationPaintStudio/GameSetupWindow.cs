using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Baps;

public class GameSetupWindow : Window
{
    private SteamLookup _lookup;
    private string _kind = "auto"; // auto | manual
    private string _state = "";    // "" (checking) | ok | fail
    private Grid _root;

    public bool Accepted { get; private set; }

    public GameSetupWindow(SteamLookup initial)
    {
        _lookup = initial;
        BuildUi();

        if (initial == null)
        {
            _state = "";
            _root.Loaded += (_, __) => RetryAuto();
        }
        else
        {
            _state = initial.Ok ? "ok" : "fail";
        }
        UiKit.SizeWindow(this, 700, 420, 620, 420);
        try
        {
            if (AppWindow.Presenter is OverlappedPresenter op)
            {
                op.IsResizable = false;
                op.IsMaximizable = false;
                op.IsMinimizable = true;
            }
        }
        catch { }
    }

    private void BuildUi()
    {
        UiKit.StyleWindow(this, AppState.AppTitle + " — " + L.T("游戏目录"));

        _root = new Grid();
        _root.RequestedTheme = ElementTheme.Light;
        _root.Background = UiKit.PanelBg;

        var title = UiKit.H1(L.T("首次启动：寻找 BeamNG.drive"));
        var lang = UiKit.Btn(L.IsEn ? "中文" : "English", false, () =>
        {
            L.Lang = L.IsEn ? "zh" : "en";
            AppState.Config.Language = L.Lang;
            ConfigService.Save(AppState.Config);
            BuildUi();
        });
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(title, 0);
        Grid.SetColumn(lang, 1);
        head.Children.Add(title);
        head.Children.Add(lang);

        var desc = UiKit.Hint(L.T(
            "程序会通过 Steam 库寻找已完整安装的 BeamNG.drive（AppID 284160）。" +
            "寻找成功时只把游戏路径保存到本地配置，不会扫描车型，也不会读取 UV 贴图。" +
            "只有在你新建工程时才会扫描车型；确认工程信息后才会把所选 UV 复制到工程文件夹。\n" +
            "如果寻找失败，将无法使用官方车辆（仍可新建自定义 mod 车辆工程）。"));
        desc.Margin = new Thickness(0, 8, 0, 14);

        var status = UiKit.Text(StatusText(), 13, wrap: true);
        var build = UiKit.Hint(BuildText());
        var statusStack = new StackPanel();
        statusStack.Children.Add(status);
        statusStack.Children.Add(build);
        var statusBox = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Child = statusStack,
        };
        statusBox.Margin = new Thickness(0, 0, 0, 16);

        var use = UiKit.Btn(L.T("使用此目录"), true, UseAndClose);
        use.IsEnabled = _lookup != null && _lookup.Ok;
        var retry = UiKit.Btn(L.T("重试自动检测"), false, RetryAuto);
        var manual = UiKit.Btn(L.T("手动选择目录…"), false, PickManual);
        var exit = UiKit.Btn(L.T("退出"), false, () => Close());
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        foreach (var b in new[] { exit, retry, manual, use })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(b);
        }

        var panel = new StackPanel();
        panel.Children.Add(head);
        panel.Children.Add(desc);
        panel.Children.Add(statusBox);
        panel.Children.Add(buttons);
        _root.Children.Add(new Border { Padding = new Thickness(24), Child = panel });
        Content = _root;
    }

    private string StatusText()
    {
        if (_state == "")
            return L.T("正在自动检测…");
        if (_lookup != null && _lookup.Ok)
            return (_kind == "manual" ? L.T("手动目录校验成功。") : L.T("自动检测成功。")) +
                   "\n" + L.T("游戏目录：") + _lookup.GameDir;
        return (_kind == "manual" ? L.T("手动目录校验失败：") : L.T("自动寻找游戏失败：")) +
               "\n" + (_lookup?.Error ?? L.T("未知错误")) +
               "\n\n" + L.T("请点击“手动选择目录…”指定 BeamNG.drive 的安装目录，例如 X:\\SteamLibrary\\steamapps\\common\\BeamNG.drive。");
    }

    private string BuildText()
    {
        if (_lookup != null && _lookup.Ok && !string.IsNullOrWhiteSpace(_lookup.BuildId))
            return L.T("Steam 构建号（buildid）：") + _lookup.BuildId;
        return "";
    }

    private void RetryAuto()
    {
        _kind = "auto";
        try
        {
            _lookup = SteamLocator.AutoLocate();
            _state = _lookup.Ok ? "ok" : "fail";
            BuildUi();
        }
        catch (System.Exception ex)
        {
            _lookup = new SteamLookup { Ok = false, Error = ex.Message };
            _state = "fail";
            BuildUi();
        }
    }

    private void PickManual()
    {
        _kind = "manual";
        var folder = DialogUtil.PickFolder(this, L.T("选择 BeamNG.drive 安装目录"), _lookup?.GameDir ?? "");
        if (string.IsNullOrWhiteSpace(folder)) return;
        _lookup = SteamLocator.ValidateManual(folder);
        _state = _lookup.Ok ? "ok" : "fail";
        BuildUi();
        if (!_lookup.Ok)
            UiKit.ShowError(this, L.T("目录校验失败"), _lookup.Error);
    }

    private void UseAndClose()
    {
        if (_lookup == null || !_lookup.Ok)
        {
            UiKit.ShowError(this, L.T("无法继续"), L.T("还没有通过校验的游戏目录。"));
            return;
        }
        App.SaveLookup(_lookup);
        Accepted = true;
        Close();
    }
}
