using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Baps;

public class GameSetupWindow : Window
{
    private SteamLookup _lookup;
    private string _kind = "auto"; // auto | manual
    private string _state = "";    // "" (checking) | ok | fail
    private Grid _root;
    private InfoBar _ffmpegBar;
    private string _fstate = "";   // "" | found | checking | downloading | done | fail
    private string _ftext = "";
    private string _ferror = "";
    private bool _fstarted;

    public bool Accepted { get; private set; }

    public GameSetupWindow(SteamLookup initial)
    {
        _lookup = initial;
        _state = initial == null ? "" : (initial.Ok ? "ok" : "fail");
        BuildUi();
        UiKit.ThemeChanged += ApplyThemeToWindow;

        _root.Loaded += (_, __) =>
        {
            if (initial == null) RetryAuto();
            else StartFfmpegCheck();
        };
        UiKit.SizeWindow(this, 760, 480, 660, 460);
    }

    private void ApplyThemeToWindow()
    {
        if (_root == null) return;
        _root.RequestedTheme = UiKit.CurrentTheme;
        UiKit.ApplyWindowTheme(this);
    }

    private void BuildUi()
    {
        UiKit.StyleWindow(this, AppState.AppTitle + " — " + L.T("游戏目录"));

        _root = new Grid();
        _root.RequestedTheme = UiKit.CurrentTheme;
        _root.Background = UiKit.WindowSurface;

        var title = UiKit.Text(L.T("首次启动：寻找 BeamNG.drive"), 24, true, null, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        var lang = UiKit.Btn(L.IsEn ? "中文" : "English", false, () =>
        {
            L.Lang = L.IsEn ? "zh" : "en";
            AppState.Config.Language = L.Lang;
            ConfigService.Save(AppState.Config);
            BuildUi();
        });
        var head = new Grid { ColumnSpacing = 12 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(title, 0);
        Grid.SetColumn(lang, 1);
        lang.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(title);
        head.Children.Add(lang);

        var desc = UiKit.Text(L.T(
            "程序会通过 Steam 库寻找已完整安装的 BeamNG.drive（AppID 284160）。" +
            "寻找成功时只把游戏路径保存到本地配置，不会扫描车型，也不会读取 UV 贴图。" +
            "只有在你新建工程时才会扫描车型；确认工程信息后才会把所选 UV 复制到工程文件夹。\n" +
            "如果寻找失败，将无法使用官方车辆（仍可新建自定义 mod 车辆工程）。"),
            14, false, UiKit.Muted, true);
        desc.Margin = new Thickness(0, 10, 0, 14);

        bool ok = _lookup != null && _lookup.Ok;
        var severity = _state == ""
            ? InfoBarSeverity.Informational
            : (ok ? InfoBarSeverity.Success : InfoBarSeverity.Error);
        var status = new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            Message = StatusText(),
            Severity = severity,
        };
        status.IsHitTestVisible = true;

        var panel = new StackPanel
        {
            MaxWidth = 860,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 0,
            Padding = new Thickness(32, 24, 32, 24),
        };
        panel.Children.Add(head);
        panel.Children.Add(desc);
        panel.Children.Add(status);
        _ffmpegBar = new InfoBar
        {
            IsOpen = true,
            IsClosable = false,
            IsHitTestVisible = true,
            Margin = new Thickness(0, 10, 0, 0),
        };
        panel.Children.Add(_ffmpegBar);
        UpdateFfmpegBar();

        string buildText = BuildText();
        if (!string.IsNullOrEmpty(buildText))
        {
            var build = UiKit.Hint(buildText);
            build.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(build);
        }

        var use = UiKit.Btn(L.T("使用此目录"), true, UseAndClose);
        use.IsEnabled = ok;
        var retry = UiKit.Btn(L.T("重试自动检测"), false, RetryAuto);
        var manual = UiKit.Btn(L.T("手动选择目录…"), false, PickManual);
        var exit = UiKit.Btn(L.T("退出"), false, () => Close());
        var buttons = new WrapPanel
        {
            ItemSpacing = 8,
            LineSpacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
        };
        buttons.Children.Add(exit);
        buttons.Children.Add(retry);
        buttons.Children.Add(manual);
        buttons.Children.Add(use);
        panel.Children.Add(buttons);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
        _root.Children.Add(scroll);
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
        StartFfmpegCheck();
    }

    /// <summary>游戏目录检测结束后再检测 FFmpeg；没有时在后台从 GitHub 下载并显示进度。</summary>
    private void StartFfmpegCheck()
    {
        if (_fstarted) return;
        _fstarted = true;
        if (FfmpegService.HasFfmpeg)
        {
            _fstate = "found";
            UpdateFfmpegBar();
            return;
        }
        _fstate = "checking";
        UpdateFfmpegBar();
        void Report(string text)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                _fstate = "downloading";
                _ftext = text;
                UpdateFfmpegBar();
            });
        }
        _ = Task.Run(async () =>
        {
            bool ok;
            string error = "";
            try
            {
                ok = await FfmpegService.EnsureAsync(Report);
                error = FfmpegService.LastError;
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }
            DispatcherQueue.TryEnqueue(() =>
            {
                _fstate = ok ? "done" : "fail";
                _ferror = error;
                UpdateFfmpegBar();
            });
        });
    }

    private void UpdateFfmpegBar()
    {
        if (_ffmpegBar == null) return;
        if (_fstate == "")
        {
            _ffmpegBar.Visibility = Visibility.Collapsed;
            return;
        }
        _ffmpegBar.Visibility = Visibility.Visible;
        switch (_fstate)
        {
            case "found":
                _ffmpegBar.Severity = InfoBarSeverity.Success;
                _ffmpegBar.Message = L.F("已找到 FFmpeg：{0}", FfmpegService.FfmpegPath);
                break;
            case "checking":
                _ffmpegBar.Severity = InfoBarSeverity.Informational;
                _ffmpegBar.Message = L.T("正在检测 FFmpeg…");
                break;
            case "downloading":
                _ffmpegBar.Severity = InfoBarSeverity.Informational;
                _ffmpegBar.Message = _ftext;
                break;
            case "done":
                _ffmpegBar.Severity = InfoBarSeverity.Success;
                _ffmpegBar.Message = L.T("FFmpeg 已下载并启用。");
                break;
            default:
                _ffmpegBar.Severity = InfoBarSeverity.Error;
                _ffmpegBar.Message = L.F("FFmpeg 下载失败：{0}", _ferror);
                break;
        }
    }

    private void PickManual()
    {
        var folder = DialogUtil.PickFolder(this, L.T("选择 BeamNG.drive 安装目录"), _lookup?.GameDir ?? "");
        if (string.IsNullOrWhiteSpace(folder)) return;
        _kind = "manual";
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
