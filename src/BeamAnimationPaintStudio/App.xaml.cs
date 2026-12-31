using System;
using Microsoft.UI.Xaml;

namespace Baps;

public partial class App : Application
{
    public static MainWindow MainWindowInstance { get; private set; }

    /// <summary>当前活动窗口（主窗口或首次启动的游戏目录窗口），用于无可选 owner 时承载 WinUI 提示弹窗。</summary>
    public static Window ActiveWindow { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        UiKit.ShowError(null, AppState.AppTitle + " — " + L.T("发生错误"), e.Exception?.ToString() ?? e.Message);
        e.Handled = true;
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        CatalogService.Load();
        AppState.Config = ConfigService.Load();
        AppState.Config.LastProject ??= "";
        L.Lang = AppState.Config.Language == "en" ? "en" : "zh";
        // 先读取配置再检测 FFmpeg，使配置里指定的 FFmpeg 路径在启动时生效。
        FfmpegService.Init();
        UiKit.ApplyTheme(IsThemeDark(AppState.Config.Theme));
        UiKit.EnableSystemThemeWatcher();
        ConfigService.RefreshRecentFromDisk(AppState.Config);
        NotificationService.Initialize();

        if (!ConfigService.SavedPathValid(AppState.Config))
        {
            SteamLookup lookup = SteamLocator.AutoLocate();
            if (lookup != null && lookup.Ok)
            {
                SaveLookup(lookup);
            }
            else
            {
                var w = new GameSetupWindow(lookup);
                ActiveWindow = w;
                w.Closed += (_, __) =>
                {
                    if (w.Accepted) ShowMain();
                    else Exit();
                };
                w.Activate();
                return;
            }
        }
        ShowMain();
    }

    public static void ShowMain()
    {
        var win = new MainWindow();
        MainWindowInstance = win;
        ActiveWindow = win;
        win.Activate();
    }

    /// <summary>按配置的主题模式解析是否使用深色："dark" 直接深色，"system" 跟随 Windows 应用模式。</summary>
    public static bool IsThemeDark(string theme)
    {
        return theme == "dark" || (theme == "system" && UiKit.SystemPrefersDark());
    }

    public static void SaveLookup(SteamLookup lookup)
    {
        if (lookup == null || !lookup.Ok) return;
        var cfg = AppState.Config ?? (AppState.Config = new AppConfig());
        cfg.GameDir = lookup.GameDir ?? "";
        cfg.SteamValid = true;
        cfg.BuildId = lookup.BuildId ?? "";
        cfg.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        ConfigService.Save(cfg);
    }
}
