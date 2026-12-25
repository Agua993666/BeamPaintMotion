using System.Windows;

namespace Baps;

public class BapsApp : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            try
            {
                MessageBox.Show(ex.Exception.ToString(), AppState.AppTitle + " — " + L.T("发生错误"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
                ex.Handled = true;
            }
            catch { }
        };

        CatalogService.Load();
        FfmpegService.Init();
        AppState.Config = ConfigService.Load();
        AppState.Config.LastProject = AppState.Config.LastProject ?? "";
        L.Lang = string.Equals(AppState.Config.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
        ConfigService.RefreshRecentFromDisk(AppState.Config);

        if (!ConfigService.SavedPathValid(AppState.Config))
        {
            // First launch: only locate the Steam installation and remember its path.
            var lookup = SteamLocator.AutoLocate();
            if (lookup.Ok)
            {
                SaveLookup(lookup);
            }
            else
            {
                var dlg = new GameSetupWindow(lookup);
                if (dlg.ShowDialog() != true)
                {
                    Shutdown();
                    return;
                }
            }
        }

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }

    public static void SaveLookup(SteamLookup lookup)
    {
        if (lookup == null || !lookup.Ok) return;
        AppState.Config.GameDir = lookup.GameDir;
        AppState.Config.SteamValid = true;
        AppState.Config.BuildId = lookup.BuildId ?? "";
        AppState.Config.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        ConfigService.Save(AppState.Config);
    }
}
