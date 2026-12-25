using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Baps;

public class GameSetupWindow : Window
{
    private readonly TextBlock _status;
    private readonly TextBlock _build;
    private readonly Button _use;
    private SteamLookup _lookup;
    private readonly string _initialPrefix;

    public GameSetupWindow(SteamLookup initial)
    {
        UiKit.StyleWindow(this, AppState.AppTitle + " — 游戏目录");
        Width = 680;
        Height = 380;
        MinWidth = 600;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var title = UiKit.H1("首次启动：寻找 BeamNG.drive");
        var desc = UiKit.Hint(
            "程序会通过 Steam 库寻找已完整安装的 BeamNG.drive（AppID 284160）。" +
            "寻找成功时只把游戏路径保存到本地配置，不会扫描车型，也不会读取 UV 贴图。" +
            "只有在你新建工程时才会扫描车型；确认工程信息后才会把所选 UV 复制到工程文件夹。\n" +
            "如果寻找失败，将无法使用官方车辆。");
        desc.Margin = new Thickness(0, 8, 0, 14);

        _status = UiKit.Text("", 13, wrap: true);
        _build = UiKit.Hint("");
        var statusBox = new Border
        {
            Background = UiKit.CardBg,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Child = new StackPanel { Children = { _status, _build } },
        };
        statusBox.Margin = new Thickness(0, 0, 0, 16);

        _use = UiKit.Btn("使用此目录", true, UseAndClose);
        _use.IsEnabled = false;
        var retry = UiKit.Btn("重试自动检测", false, RetryAuto);
        var manual = UiKit.Btn("手动选择目录…", false, PickManual);
        var exit = UiKit.Btn("退出", false, () => DialogResult = false);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        foreach (var b in new[] { exit, retry, manual, _use })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(b);
        }

        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(desc);
        panel.Children.Add(statusBox);
        panel.Children.Add(buttons);
        Content = new Border { Padding = new Thickness(24), Child = panel };

        if (initial == null)
        {
            _initialPrefix = "自动检测";
            _status.Text = "正在自动检测…";
            Loaded += (_, __) => RetryAuto();
        }
        else
        {
            _initialPrefix = initial.Ok ? "自动检测" : "自动寻找游戏失败";
            Apply(initial, _initialPrefix);
        }
    }

    private void Apply(SteamLookup lookup, string prefix)
    {
        _lookup = lookup;
        if (lookup != null && lookup.Ok)
        {
            _status.Text = prefix + "成功。\n游戏目录：" + lookup.GameDir;
            _build.Text = string.IsNullOrWhiteSpace(lookup.BuildId) ? "" : "Steam 构建号（buildid）：" + lookup.BuildId;
            _use.IsEnabled = true;
        }
        else
        {
            _status.Text = prefix + "失败：\n" + (lookup?.Error ?? "未知错误") +
                "\n\n请点击“手动选择目录…”指定 BeamNG.drive 的安装目录，例如 X:\\SteamLibrary\\steamapps\\common\\BeamNG.drive。";
            _build.Text = "";
            _use.IsEnabled = false;
        }
    }

    private void RetryAuto()
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var lookup = SteamLocator.AutoLocate();
            Apply(lookup, "自动检测");
        }
        finally { Mouse.OverrideCursor = null; }
    }

    private void PickManual()
    {
        var folder = DialogUtil.PickFolder(this, "选择 BeamNG.drive 安装目录", _lookup?.GameDir ?? "");
        if (string.IsNullOrWhiteSpace(folder)) return;
        var lookup = SteamLocator.ValidateManual(folder);
        if (lookup.Ok)
        {
            Apply(lookup, "手动目录校验");
        }
        else
        {
            Apply(lookup, "手动目录校验");
            UiKit.ShowError(this, "目录校验失败", lookup.Error);
        }
    }

    private void UseAndClose()
    {
        if (_lookup == null || !_lookup.Ok)
        {
            UiKit.ShowError(this, "无法继续", "还没有通过校验的游戏目录。");
            return;
        }
        BapsApp.SaveLookup(_lookup);
        DialogResult = true;
    }
}
