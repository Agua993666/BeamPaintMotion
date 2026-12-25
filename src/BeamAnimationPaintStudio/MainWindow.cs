using System;
using System.IO;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Baps;

public class MainWindow : Window
{
    private readonly ContentControl _content = new();
    private readonly TextBlock _gamePath = new();
    private readonly TextBlock _projectInfo = new();
    private readonly TextBlock _status;
    private readonly TextBlock _subtitle;
    private readonly Button _btnNew, _btnOpen, _btnSwitch, _btnLang, _btnHelp;
    private readonly Grid _root;
    private bool _dialogOpen;

    public string GameDir => AppState.Config?.GameDir ?? "";

    /// <summary>Root element used to hook the editor's global PreviewKeyDown.</summary>
    public UIElement ShellRoot => _root;

    public MainWindow()
    {
        UiKit.StyleWindow(this, AppState.AppTitle);
        _root = new Grid();
        _root.RequestedTheme = ElementTheme.Light;
        _root.Background = UiKit.PanelBg;
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = UiKit.Text("BeamAnimationPaintStudio", 17, true);
        _subtitle = UiKit.Text(L.T("BeamNG.drive 动画涂装制作工具"), 11, false, UiKit.Muted);
        var titlePanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titlePanel.Children.Add(title);
        titlePanel.Children.Add(_subtitle);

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
        _btnNew = UiKit.Btn(L.T("新建工程"), false, OnNewProject);
        _btnOpen = UiKit.Btn(L.T("打开工程"), false, OnOpenProject);
        _btnSwitch = UiKit.Btn(L.T("切换游戏目录"), false, OnSwitchGameDir);
        _btnHelp = UiKit.Btn(L.T("快捷键…"), false, ShowShortcuts);
        UiKit.Tip(_btnHelp, "F1");
        _btnLang = UiKit.Btn(L.IsEn ? "中文" : "English", false, OnToggleLanguage);
        foreach (var b in new[] { _btnNew, _btnOpen, _btnSwitch, _btnHelp, _btnLang })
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
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255)),
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerGrid,
        };

        _status = UiKit.Text(L.T("就绪。"), 12, false, UiKit.Muted);
        var statusBar = new Border
        {
            Background = UiKit.Brush("#ECEFF4"),
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 5, 16, 5),
            Child = _status,
        };

        var body = new Border
        {
            Padding = new Thickness(16, 12, 16, 12),
            Child = _content,
        };
        Grid.SetRow(header, 0);
        Grid.SetRow(body, 1);
        Grid.SetRow(statusBar, 2);
        _root.Children.Add(header);
        _root.Children.Add(body);
        _root.Children.Add(statusBar);
        Content = _root;

        ApplyLanguageTexts();
        _root.PreviewKeyDown += OnShellKey;
        _root.Loaded += (_, __) => ShowStart();
        AppWindow.Closing += OnClosing;
        UiKit.SizeWindow(this, 1280, 840, 1000, 680);
    }

    /// <summary>Refresh texts of the shell after a language change.</summary>
    private void ApplyLanguageTexts()
    {
        _subtitle.Text = L.T("BeamNG.drive 动画涂装制作工具");
        _btnNew.Content = L.T("新建工程");
        _btnOpen.Content = L.T("打开工程");
        _btnSwitch.Content = L.T("切换游戏目录");
        _btnHelp.Content = L.T("快捷键…");
        _btnLang.Content = L.IsEn ? "中文" : "English";
        SetStatus(L.T("就绪。"));
    }

    private void OnShellKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Handled) return;
        if (_dialogOpen) return;
        if (e.Key == VirtualKey.F1)
        {
            e.Handled = true;
            ShowShortcuts();
            return;
        }
        bool ctrl = UiKit.CtrlDown;
        bool alt = UiKit.AltDown;
        if (!ctrl || alt) return;
        if (e.Key == VirtualKey.N)
        {
            e.Handled = true;
            OnNewProject();
        }
        else if (e.Key == VirtualKey.O)
        {
            e.Handled = true;
            OnOpenProject();
        }
    }

    public async void ShowShortcuts()
    {
        if (_dialogOpen) return;
        var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 14), Width = 540 };
        void AddSection(string title, string[] lines)
        {
            var h = UiKit.H2(title);
            h.Margin = new Thickness(0, 10, 0, 6);
            panel.Children.Add(h);
            foreach (var line in lines)
            {
                var t = UiKit.Text(line, 12.5, wrap: true);
                t.Margin = new Thickness(0, 0, 0, 4);
                panel.Children.Add(t);
            }
        }
        AddSection(L.T("编辑器"), new[]
        {
            L.T("Ctrl+S：保存工程"),
            L.T("Ctrl+Z：撤销"),
            L.T("Ctrl+Y 或 Ctrl+Shift+Z：重做"),
            L.T("Ctrl+D：复制选中图层"),
            L.T("Delete：删除选中图层"),
            L.T("Ctrl+E：导出并打包"),
            L.T("Ctrl+↑ / Ctrl+↓：图层上移 / 下移"),
            L.T("空格：播放 / 暂停"),
            L.T("Ctrl+← / Ctrl+→：上一帧 / 下一帧"),
            L.T("Enter：在属性输入框中应用修改"),
            L.T("Esc：暂停播放"),
            L.T("Ctrl+加号 / Ctrl+减号：放大 / 缩小画布"),
            L.T("Ctrl+0：适应窗口；Ctrl+1：缩放 100%"),
            L.T("Ctrl+滚轮：放大 / 缩小画布"),
        });
        AddSection(L.T("点击画布后"), new[]
        {
            L.T("方向键：微调选中图层位置 1%（Shift 为 0.1%）"),
            L.T("Home / End：跳到时间轴开头 / 结尾"),
            L.T("按住 Shift 拖动右下角手柄：按原比例缩放图层"),
        });
        AddSection(L.T("全局"), new[]
        {
            L.T("Ctrl+N：新建工程"),
            L.T("Ctrl+O：打开工程"),
            L.T("F1：打开快捷键说明"),
        });
        var sv = new ScrollViewer
        {
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
        var dlg = new ContentDialog
        {
            Title = L.T("快捷键"),
            Content = sv,
            CloseButtonText = L.T("关闭"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = _root.XamlRoot,
        };
        _dialogOpen = true;
        try { await dlg.ShowAsync(); }
        catch { }
        finally { _dialogOpen = false; }
    }

    private void OnToggleLanguage()
    {
        if (!SaveQuietly()) return;
        L.Lang = L.IsEn ? "zh" : "en";
        AppState.Config.Language = L.Lang;
        ConfigService.Save(AppState.Config);
        ApplyLanguageTexts();
        RefreshHeader();

        var current = _content.Content;
        if (current is EditorPanel)
        {
            _content.Content = new EditorPanel(this);
            SetStatus(L.T("已切换界面语言。"));
        }
        else if (current is ExportPanel)
        {
            _content.Content = new ExportPanel(this);
            SetStatus(L.T("已切换界面语言。"));
        }
        else if (current is SetupPanel)
        {
            _content.Content = new SetupPanel(this);
            SetStatus(L.T("已切换界面语言。"));
        }
        else
        {
            _content.Content = new StartPanel(this);
            SetStatus(L.T("就绪。"));
        }
    }

    public void SetStatus(string text)
    {
        if (_status != null) _status.Text = text ?? "";
    }

    public void RefreshHeader()
    {
        if (_gamePath == null || _projectInfo == null) return;
        string game = GameDir;
        _gamePath.Text = L.T("游戏目录：") + (string.IsNullOrWhiteSpace(game) ? L.T("（未设置）") : game) +
                         (ConfigService.SavedPathValid(AppState.Config) ? "" : "  " + L.T("⚠ 无效"));
        var p = AppState.Project;
        _projectInfo.Text = p == null
            ? L.T("当前没有打开的工程")
            : L.T("当前工程：") + p.Name + "  ·  " + p.VehicleName + "（" + p.VehicleId + "） / " + (p.VariantLabel ?? "");
    }

    public void ShowStart()
    {
        SaveQuietly();
        RefreshHeader();
        _content.Content = new StartPanel(this);
        SetStatus(L.T("就绪。"));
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
            ConfigService.RememberProject(AppState.Project, AppState.ProjectFile ?? "");
            return true;
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("保存失败"), ex.Message);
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
        var file = DialogUtil.PickFile(this, L.T("打开 BAPS 工程"), "BAPS (*.baps)|*.baps|" + L.T("所有文件 (*.*)") + "|*.*");
        if (file == null) return;
        try
        {
            OpenProjectFile(file);
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("打开工程失败"), ex.Message);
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
            throw new Exception(L.T("工程缺少 UV 贴图文件：") + Path.Combine(dir, p.UvFile ?? "") +
                "\n" + L.T("请恢复该文件，或重新创建工程。"));
        AppState.Project = p;
        AppState.ProjectDir = dir;
        AppState.ProjectFile = Path.GetFullPath(file);
        ConfigService.RememberProject(p, AppState.ProjectFile);
        ShowEditor();
        SetStatus(L.T("已打开工程：") + p.Name);
    }

    private void OnSwitchGameDir()
    {
        string initial = AppState.Config.GameDir ?? "";
        var folder = DialogUtil.PickFolder(this, L.T("选择 BeamNG.drive 安装目录"), initial);
        if (string.IsNullOrWhiteSpace(folder)) return;
        var lookup = SteamLocator.ValidateManual(folder);
        if (!lookup.Ok)
        {
            UiKit.ShowError(this, L.T("目录校验失败"), lookup.Error);
            return;
        }
        App.SaveLookup(lookup);
        RefreshHeader();
        ShowStart();
        SetStatus(L.T("已切换游戏目录：") + lookup.GameDir);
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        try
        {
            if (AppState.Project != null && !string.IsNullOrWhiteSpace(AppState.ProjectDir))
            {
                ProjectService.Save(AppState.Project, AppState.ProjectDir);
                ConfigService.RememberProject(AppState.Project, AppState.ProjectFile ?? "");
            }
            else
            {
                ConfigService.Save(AppState.Config);
            }
        }
        catch { }
    }
}
