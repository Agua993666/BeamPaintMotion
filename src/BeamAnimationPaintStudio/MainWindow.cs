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
    private const double MinWindowWidth = 900;
    private const double MinWindowHeight = 600;

    private readonly ContentControl _content = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    private readonly TextBlock _gamePath = UiKit.Text("", 12, false, UiKit.Muted);
    private readonly TextBlock _projectInfo = UiKit.Text("", 13, false, UiKit.Ink);
    private readonly TextBlock _status = UiKit.Text("", 12, false, UiKit.Muted);
    private readonly Button _btnOpen;
    private readonly Grid _root;
    private readonly NavigationView _nav;
    private readonly NavigationViewItem _navHome, _navNew, _navEditor, _navExport, _navGame, _navHelp, _navLang;
    private bool _dialogOpen;
    private bool _navSync;

    public string GameDir => AppState.Config?.GameDir ?? "";

    /// <summary>Root element used to hook the editor's global PreviewKeyDown.</summary>
    public UIElement ShellRoot => _root;

    public MainWindow()
    {
        UiKit.StyleWindow(this, AppState.AppTitle);

        _root = new Grid
        {
            RequestedTheme = ElementTheme.Light,
            Background = UiKit.Transparent,
        };

        // NavigationView (top mode) is the Fluent shell: main pages on the left, utilities on the right.
        _nav = new NavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Top,
            IsSettingsVisible = false,
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsPaneToggleButtonVisible = false,
            IsTitleBarAutoPaddingEnabled = false,
            SelectionFollowsFocus = NavigationViewSelectionFollowsFocus.Disabled,
            Background = UiKit.Transparent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        try
        {
            _nav.Resources["NavigationViewTopPaneBackground"] = UiKit.Transparent;
            _nav.Resources["NavigationViewContentBackground"] = UiKit.Transparent;
            _nav.Resources["NavigationViewDefaultPaneBackground"] = UiKit.Transparent;
            _nav.Resources["NavigationViewExpandedPaneBackground"] = UiKit.Transparent;
        }
        catch { }

        _navHome = NavItem(L.T("首页"), Symbol.Home, "home");
        _navNew = NavItem(L.T("新建工程"), Symbol.Add, "new");
        _navEditor = NavItem(L.T("编辑器"), Symbol.Edit, "editor");
        _navExport = NavItem(L.T("导出"), Symbol.Share, "export");
        _nav.MenuItems.Add(_navHome);
        _nav.MenuItems.Add(_navNew);
        _nav.MenuItems.Add(_navEditor);
        _nav.MenuItems.Add(_navExport);

        _navGame = NavItem(L.T("切换游戏目录"), Symbol.Folder, "game");
        _navHelp = NavItem(L.T("快捷键…"), Symbol.Help, "help");
        _navLang = NavItem(L.IsEn ? "中文" : "English", Symbol.Globe, "lang");
        foreach (var item in new[] { _navGame, _navHelp, _navLang })
        {
            item.SelectsOnInvoked = false;
            _nav.FooterMenuItems.Add(item);
        }
        _nav.SelectionChanged += OnNavSelectionChanged;
        _nav.ItemInvoked += OnNavItemInvoked;

        // Info strip: game / project context on the left, open button on the right.
        _gamePath.TextTrimming = TextTrimming.CharacterEllipsis;
        _projectInfo.TextTrimming = TextTrimming.CharacterEllipsis;
        _gamePath.HorizontalAlignment = HorizontalAlignment.Stretch;
        _projectInfo.HorizontalAlignment = HorizontalAlignment.Stretch;
        var infoText = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        infoText.Children.Add(_gamePath);
        infoText.Children.Add(_projectInfo);

        _btnOpen = UiKit.Btn(L.T("打开工程"), false, OnOpenProject);
        _btnOpen.VerticalAlignment = VerticalAlignment.Center;
        var infoGrid = new Grid
        {
            Margin = new Thickness(24, 2, 24, 8),
            ColumnSpacing = 12,
        };
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(infoText, 0);
        infoGrid.Children.Add(infoText);
        Grid.SetColumn(_btnOpen, 1);
        infoGrid.Children.Add(_btnOpen);

        // Content host.
        var body = new Border
        {
            Padding = new Thickness(24, 2, 24, 10),
            Child = _content,
        };

        // Status bar.
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.VerticalAlignment = VerticalAlignment.Center;
        var brand = UiKit.Text("BeamAnimationPaintStudio 0.1.0  ·  WinUI 3 / Fluent", 11, false, UiKit.Muted);
        brand.VerticalAlignment = VerticalAlignment.Center;
        var statusGrid = new Grid { ColumnSpacing = 16 };
        statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_status, 0);
        statusGrid.Children.Add(_status);
        Grid.SetColumn(brand, 1);
        statusGrid.Children.Add(brand);
        var statusBar = new Border
        {
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 5, 24, 5),
            Child = statusGrid,
        };

        var bodyRoot = new Grid();
        bodyRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bodyRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bodyRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(infoGrid, 0);
        bodyRoot.Children.Add(infoGrid);
        Grid.SetRow(body, 1);
        bodyRoot.Children.Add(body);
        Grid.SetRow(statusBar, 2);
        bodyRoot.Children.Add(statusBar);

        _nav.Content = bodyRoot;
        _root.Children.Add(_nav);
        Content = _root;

        ApplyLanguageTexts();
        _root.PreviewKeyDown += OnShellKey;
        _root.Loaded += (_, __) =>
        {
            UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
            try
            {
                if (_root.XamlRoot != null)
                    _root.XamlRoot.Changed += (_, ___ ) => UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
            }
            catch { }
            ShowStart();
        };
        AppWindow.Closing += OnClosing;
        UiKit.SizeWindow(this, 1280, 840, MinWindowWidth, MinWindowHeight);
    }

    private static NavigationViewItem NavItem(string text, Symbol symbol, string tag) => new()
    {
        Content = text,
        Icon = new SymbolIcon(symbol),
        Tag = tag,
    };

    /// <summary>Refresh texts of the shell after a language change.</summary>
    private void ApplyLanguageTexts()
    {
        _navHome.Content = L.T("首页");
        _navNew.Content = L.T("新建工程");
        _navEditor.Content = L.T("编辑器");
        _navExport.Content = L.T("导出");
        _navGame.Content = L.T("切换游戏目录");
        _navHelp.Content = L.T("快捷键…");
        _navLang.Content = L.IsEn ? "中文" : "English";
        _btnOpen.Content = L.T("打开工程");
        RefreshHeader();
    }

    private void SelectNav(string tag)
    {
        NavigationViewItem item = tag switch
        {
            "home" => _navHome,
            "new" => _navNew,
            "editor" => _navEditor,
            "export" => _navExport,
            _ => null,
        };
        if (item == null || ReferenceEquals(_nav.SelectedItem, item)) return;
        _navSync = true;
        try { _nav.SelectedItem = item; }
        finally { _navSync = false; }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_navSync) return;
        if (args.SelectedItemContainer?.Tag is not string tag) return;
        switch (tag)
        {
            case "home": ShowStart(); break;
            case "new": ShowSetup(); break;
            case "editor":
                if (AppState.Project != null) ShowEditor(); else ShowStart();
                break;
            case "export":
                if (AppState.Project != null) ShowExport(); else ShowStart();
                break;
        }
    }

    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is not NavigationViewItem item) return;
        switch (item.Tag as string)
        {
            case "game":
                OnSwitchGameDir();
                break;
            case "help":
                ShowShortcuts();
                break;
            case "lang":
                OnToggleLanguage();
                break;
        }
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
        var panel = new StackPanel { Margin = new Thickness(4, 0, 4, 0), Width = 520, Spacing = 2 };
        void AddSection(string title, string[] lines)
        {
            var h = UiKit.H3(title);
            h.Margin = new Thickness(0, 12, 0, 4);
            panel.Children.Add(h);
            foreach (var line in lines)
            {
                var t = UiKit.Text(line, 13, wrap: true);
                t.Margin = new Thickness(0, 0, 0, 2);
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
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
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
        if (_status != null)
        {
            _status.Text = text ?? "";
            UiKit.Tip(_status, _status.Text);
        }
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
        UiKit.Tip(_gamePath, _gamePath.Text);
        UiKit.Tip(_projectInfo, _projectInfo.Text);
        bool hasProject = p != null;
        if (_navEditor != null) _navEditor.IsEnabled = hasProject;
        if (_navExport != null) _navExport.IsEnabled = hasProject;
    }

    public void ShowStart()
    {
        SaveQuietly();
        SelectNav("home");
        RefreshHeader();
        _content.Content = new StartPanel(this);
        SetStatus(L.T("就绪。"));
    }

    public void ShowSetup()
    {
        if (!SaveQuietly()) return;
        SelectNav("new");
        RefreshHeader();
        _content.Content = new SetupPanel(this);
    }

    public void ShowEditor()
    {
        SelectNav("editor");
        RefreshHeader();
        _content.Content = new EditorPanel(this);
    }

    public void ShowExport()
    {
        SelectNav("export");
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
