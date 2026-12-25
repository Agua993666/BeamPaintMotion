using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Baps;

public class MainWindow : Window
{
    private readonly ContentControl _content = new();
    private readonly TextBlock _gamePath = new();
    private readonly TextBlock _projectInfo = new();
    private readonly TextBlock _status = new();

    public string GameDir => AppState.Config?.GameDir ?? "";

    public MainWindow()
    {
        UiKit.StyleWindow(this, AppState.AppTitle);
        Width = 1280;
        Height = 840;
        MinWidth = 1000;
        MinHeight = 680;

        // Header
        var title = UiKit.Text("BeamAnimationPaintStudio", 17, true);
        var subtitle = UiKit.Text("BeamNG.drive 动画涂装制作工具", 11, false, UiKit.Muted);
        var titlePanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titlePanel.Children.Add(title);
        titlePanel.Children.Add(subtitle);

        _gamePath = UiKit.Text("", 12, false, UiKit.Muted, true);
        _projectInfo = UiKit.Text("", 12, false, UiKit.Ink, true);
        var mid = new StackPanel
        {
            Margin = new Thickness(24, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        mid.Children.Add(_gamePath);
        mid.Children.Add(_projectInfo);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var btnNew = UiKit.Btn("新建工程", false, OnNewProject);
        var btnOpen = UiKit.Btn("打开工程", false, OnOpenProject);
        var btnSwitch = UiKit.Btn("切换游戏目录", false, OnSwitchGameDir);
        foreach (var b in new[] { btnNew, btnOpen, btnSwitch })
        {
            b.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(b);
        }

        var headerGrid = new Grid { Margin = new Thickness(16, 10, 16, 10) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(titlePanel, 0);
        headerGrid.Children.Add(titlePanel);
        Grid.SetColumn(mid, 1);
        headerGrid.Children.Add(mid);
        Grid.SetColumn(actions, 2);
        headerGrid.Children.Add(actions);

        var header = new Border
        {
            Background = Brushes.White,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerGrid,
        };

        // Status bar
        _status = UiKit.Text("就绪。", 12, false, UiKit.Muted);
        var statusBar = new Border
        {
            Background = UiKit.Brush("#ECEFF4"),
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 5, 16, 5),
            Child = _status,
        };

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);
        _content = new ContentControl();
        root.Children.Add(new Border
        {
            Padding = new Thickness(16, 12, 16, 12),
            Child = _content,
        });
        Content = root;

        Loaded += (_, __) => ShowStart();
        Closing += OnClosing;
    }

    public void SetStatus(string text)
    {
        if (_status != null) _status.Text = text ?? "";
    }

    public void RefreshHeader()
    {
        if (_gamePath == null || _projectInfo == null) return;
        string game = GameDir;
        _gamePath.Text = "游戏目录：" + (string.IsNullOrWhiteSpace(game) ? "（未设置）" : game) +
                         (ConfigService.SavedPathValid(AppState.Config) ? "" : "  ⚠ 无效");
        var p = AppState.Project;
        _projectInfo.Text = p == null
            ? "当前没有打开的工程"
            : "当前工程：" + p.Name + "  ·  " + p.VehicleName + "（" + p.VehicleId + "） / " + (p.VariantLabel ?? "");
    }

    public void ShowStart()
    {
        SaveQuietly();
        RefreshHeader();
        _content.Content = new StartPanel(this);
        SetStatus("就绪。");
    }

    public void ShowSetup()
    {
        if (!SaveQuietly()) return;
        RefreshHeader();
        _content.Content = new SetupPanel(this);
    }

    public void ShowEditor()
    {
        RefreshHeader();
        _content.Content = new EditorPanel(this);
    }

    public void ShowExport()
    {
        RefreshHeader();
        _content.Content = new ExportPanel(this);
    }

    public bool SaveQuietly()
    {
        if (AppState.Project == null || string.IsNullOrWhiteSpace(AppState.ProjectDir)) return true;
        try
        {
            ProjectService.Save(AppState.Project, AppState.ProjectDir);
            AppState.Config.LastProject = AppState.ProjectFile ?? "";
            ConfigService.Save(AppState.Config);
            return true;
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, "保存失败", ex.Message);
            return false;
        }
    }

    private void OnNewProject()
    {
        if (!SaveQuietly()) return;
        ShowSetup();
    }

    private void OnOpenProject()
    {
        if (!SaveQuietly()) return;
        var file = DialogUtil.PickFile(this, "打开 BAPS 工程", "BAPS 工程 (*.baps)|*.baps|所有文件 (*.*)|*.*");
        if (file == null) return;
        try
        {
            OpenProjectFile(file);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, "打开工程失败", ex.Message);
        }
    }

    public void OpenProjectInteractive()
    {
        OnOpenProject();
    }

    public void OpenProjectFile(string file)
    {
        var p = ProjectService.Load(file);
        var dir = Path.GetDirectoryName(Path.GetFullPath(file))!;
        if (!ProjectService.UvExists(p, dir))
            throw new Exception("工程缺少 UV 贴图文件：" + Path.Combine(dir, p.UvFile ?? "") +
                "\n请恢复该文件，或重新创建工程。");
        AppState.Project = p;
        AppState.ProjectDir = dir;
        AppState.ProjectFile = Path.GetFullPath(file);
        AppState.Config.LastProject = AppState.ProjectFile;
        ConfigService.Save(AppState.Config);
        ShowEditor();
        SetStatus("已打开工程：" + p.Name);
    }

    private void OnSwitchGameDir()
    {
        string initial = AppState.Config.GameDir ?? "";
        var folder = DialogUtil.PickFolder(this, "选择 BeamNG.drive 安装目录", initial);
        if (string.IsNullOrWhiteSpace(folder)) return;
        var lookup = SteamLocator.ValidateManual(folder);
        if (!lookup.Ok)
        {
            UiKit.ShowError(this, "目录校验失败", lookup.Error);
            return;
        }
        BapsApp.SaveLookup(lookup);
        RefreshHeader();
        ShowStart();
        SetStatus("已切换游戏目录：" + lookup.GameDir);
    }

    private void OnClosing(object sender, CancelEventArgs e)
    {
        try
        {
            if (AppState.Project != null && !string.IsNullOrWhiteSpace(AppState.ProjectDir))
            {
                ProjectService.Save(AppState.Project, AppState.ProjectDir);
                AppState.Config.LastProject = AppState.ProjectFile ?? "";
            }
            ConfigService.Save(AppState.Config);
        }
        catch { }
    }
}
