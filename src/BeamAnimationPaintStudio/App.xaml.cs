using System;
using Microsoft.UI.Xaml;

namespace Baps;

public partial class App : Application
{
    public static MainWindow MainWindowInstance { get; private set; }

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
        FfmpegService.Init();
        AppState.Config = ConfigService.Load();
        AppState.Config.LastProject ??= "";
        L.Lang = AppState.Config.Language == "en" ? "en" : "zh";
        UiKit.ApplyTheme(AppState.Config.Theme == "dark");
        ConfigService.RefreshRecentFromDisk(AppState.Config);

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
        win.Activate();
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
