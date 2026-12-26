using System;
using System.IO;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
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
    private readonly TextBlock _status = UiKit.Text("", 12, false, UiKit.Muted);
    private readonly TextBlock _titleText;
    private readonly Grid _root;
    private readonly Grid _titleDrag;
    private readonly Button _btnSettings;
    private readonly ColumnDefinition _captionCol;
    private bool _dialogOpen;

    public string GameDir => AppState.Config?.GameDir ?? "";

    /// <summary>Root element used to hook the editor's global PreviewKeyDown.</summary>
    public UIElement ShellRoot => _root;

    public MainWindow()
    {
        UiKit.StyleWindow(this, AppState.AppTitle);

        _root = new Grid
        {
            RequestedTheme = ElementTheme.Light,
            Background = UiKit.White,
        };
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ---- custom title bar: app title on the left, settings button left of the system caption buttons ----
        var titleRow = new Grid { Height = 40 };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _captionCol = new ColumnDefinition { Width = new GridLength(140) };
        titleRow.ColumnDefinitions.Add(_captionCol);

        _titleDrag = new Grid
        {
            Background = UiKit.Transparent,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _titleText = UiKit.Text(AppState.AppTitle, 12.5, true);
        _titleText.VerticalAlignment = VerticalAlignment.Center;
        _titleText.Margin = new Thickness(16, 0, 0, 0);
        _titleDrag.Children.Add(_titleText);
        Grid.SetColumn(_titleDrag, 0);
        titleRow.Children.Add(_titleDrag);

        _btnSettings = new Button
        {
            Content = new FontIcon { Glyph = "\uE713", FontSize = 9 },
            Width = 40,
            Height = 28,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right,
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            Margin = new Thickness(0),
        };
        _btnSettings.Click += (_, __) => ShowSettingsMenu();
        Grid.SetColumn(_btnSettings, 1);
        titleRow.Children.Add(_btnSettings);

        Grid.SetRow(titleRow, 0);
        _root.Children.Add(titleRow);

        // ---- content host ----
        var body = new Border
        {
            Padding = new Thickness(24, 4, 24, 8),
            Child = _content,
        };
        Grid.SetRow(body, 1);
        _root.Children.Add(body);

        // ---- status bar ----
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
        Grid.SetRow(statusBar, 2);
        _root.Children.Add(statusBar);

        Content = _root;

        try
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(_titleDrag);
        }
        catch { }

        ApplyLanguageTexts();
        _root.PreviewKeyDown += OnShellKey;
        _root.Loaded += (_, __) =>
        {
            UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
            UpdateCaptionInset();
            try { SetTitleBar(_titleDrag); } catch { }
            try
            {
                if (_root.XamlRoot != null)
                    _root.XamlRoot.Changed += (_, ___ ) =>
                    {
                        UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
                        UpdateCaptionInset();
                    };
            }
            catch { }
            ShowStart();
        };
        AppWindow.Closing += OnClosing;
        UiKit.SizeWindow(this, 1280, 840, MinWindowWidth, MinWindowHeight);
    }

    private void UpdateCaptionInset()
    {
        try
        {
            // AppWindow.TitleBar.RightInset is in physical pixels; convert to DIP so our
            // settings button sits flush against the system minimize button.
            double scale = UiKit.GetScale(this);
            if (scale <= 0) scale = 1;
            double insetDip = Math.Max(0, AppWindow.TitleBar.RightInset) / scale;
            _captionCol.Width = new GridLength(insetDip);
        }
        catch
        {
            _captionCol.Width = new GridLength(130);
        }
    }

    /// <summary>Refresh texts of the shell after a language change.</summary>
    private void ApplyLanguageTexts()
    {
        UiKit.Tip(_btnSettings, L.T("设置"));
        AutomationProperties.SetName(_btnSettings, L.T("设置"));
        RefreshHeader();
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

    // ---------- settings menu ----------

    private void ShowSettingsMenu()
    {
        try
        {
            MenuFlyoutItem Item(string text, Symbol symbol, Action onClick)
            {
                var item = new MenuFlyoutItem { Text = text };
                try { item.Icon = new SymbolIcon(symbol); } catch { }
                item.Click += (_, __) => onClick?.Invoke();
                return item;
            }

            var flyout = new MenuFlyout();

            // 路径调整
            var pathMenu = new MenuFlyoutSubItem { Text = L.T("路径调整") };
            try { pathMenu.Icon = new SymbolIcon(Symbol.Folder); } catch { }
            string game = GameDir;
            var currentPath = new MenuFlyoutItem
            {
                Text = L.T("当前游戏目录：") + (string.IsNullOrWhiteSpace(game) ? L.T("（未设置）") : ShortPath(game)),
                IsEnabled = false,
            };
            UiKit.Tip(currentPath, string.IsNullOrWhiteSpace(game) ? L.T("（未设置）") : game);
            pathMenu.Items.Add(currentPath);
            var pickPath = new MenuFlyoutItem { Text = L.T("选择游戏目录…") };
            pickPath.Click += (_, __) => OnSwitchGameDir();
            pathMenu.Items.Add(pickPath);
            flyout.Items.Add(pathMenu);

            // 语言
            var langMenu = new MenuFlyoutSubItem { Text = L.T("语言") };
            try { langMenu.Icon = new SymbolIcon(Symbol.Globe); } catch { }
            var zhItem = new ToggleMenuFlyoutItem { Text = "中文", IsChecked = !L.IsEn };
            zhItem.Click += (_, __) => SetLanguage("zh");
            var enItem = new ToggleMenuFlyoutItem { Text = "English", IsChecked = L.IsEn };
            enItem.Click += (_, __) => SetLanguage("en");
            langMenu.Items.Add(zhItem);
            langMenu.Items.Add(enItem);
            flyout.Items.Add(langMenu);

            // 主题（后续版本扩展）
            var themeMenu = new MenuFlyoutSubItem { Text = L.T("主题") };
            themeMenu.Items.Add(new ToggleMenuFlyoutItem { Text = L.T("浅色（当前）"), IsChecked = true, IsEnabled = false });
            themeMenu.Items.Add(new MenuFlyoutItem { Text = L.T("深色（即将推出）"), IsEnabled = false });
            flyout.Items.Add(themeMenu);

            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(Item(L.T("使用的开源项目"), Symbol.Document, ShowOpenSourceDialog));
            flyout.Items.Add(Item(L.T("关于"), Symbol.Message, ShowAboutDialog));
            flyout.Items.Add(Item(L.T("快捷键设置…"), Symbol.Help, ShowShortcuts));

            flyout.ShowAt(_btnSettings);
        }
        catch { }
    }

    /// <summary>Shorten a long path for menu display while keeping root and leaf visible.</summary>
    private static string ShortPath(string path, int max = 36)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        path = path.TrimEnd('\\', '/');
        if (path.Length <= max) return path;
        string root = Path.GetPathRoot(path) ?? "";
        string leaf = Path.GetFileName(path);
        int keep = max - root.Length - leaf.Length - 2;
        if (keep < 3) return root + "…\\" + leaf;
        string rest = path.Substring(root.Length);
        string head = rest.Length > keep ? rest.Substring(0, keep) : rest;
        return root + head + "…\\" + leaf;
    }

    // ---------- dialogs ----------

    public async void ShowShortcuts()
    {
        if (_dialogOpen) return;
        var panel = new StackPanel { Margin = new Thickness(4, 0, 4, 0), Width = 470, Spacing = 2 };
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

    private const string AboutNoteText =
        "• 界面使用 WinUI 3（Windows App SDK 1.8 + .NET 10）实现。\n" +
        "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
        "• 主要功能：动态扫描车型及两级变体选择、自定义 mod 车辆（可导入 UV 或使用黑色画布）、首页已保存工程列表、图片/视频/GIF 图层、图层位置/大小/旋转/镜像、图层对称属性（映射/一次性克隆）、显隐与排序、起始时间/显式长度/裁剪/倍速与不透明度、动画播放方式（循环或停在末帧）、时间轴拖拽、时间轴上方提供上一帧/播放暂停/下一帧控制、画布缩放与随窗口自适应、界面内实时动画预览、撤销/重做、中文/English 切换、导出 VP9 WebM 并自动生成与打包 BeamNG 模组（导出文件名为工程名）。\n" +
        "• 快捷键：Ctrl+S 保存，Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+D 复制图层，Delete 删除选中图层，Ctrl+E 导出并打包，Ctrl+↑/Ctrl+↓ 调整图层顺序，空格 播放/暂停，Ctrl+←/Ctrl+→ 上一帧/下一帧，Ctrl+0 适应窗口，Ctrl+1 缩放 100%；点击画布后可用方向键微调图层位置、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放。完整列表按 F1 或“快捷键…”。";

    private async void ShowAboutDialog()
    {
        if (_dialogOpen) return;
        var panel = new StackPanel { Width = 470, Spacing = 6 };
        var title = UiKit.H3("BeamAnimationPaintStudio 0.1.0");
        panel.Children.Add(title);
        var head = UiKit.H3(L.T("关于此版本"));
        head.Margin = new Thickness(0, 8, 0, 2);
        panel.Children.Add(head);
        var note = UiKit.Text(L.T(AboutNoteText), 12, false, UiKit.Muted, true);
        note.LineHeight = 20;
        panel.Children.Add(note);
        var dlg = new ContentDialog
        {
            Title = L.T("关于"),
            Content = new ScrollViewer
            {
                MaxHeight = 520,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = panel,
            },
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

    private async void ShowOpenSourceDialog()
    {
        if (_dialogOpen) return;
        var panel = new StackPanel { Width = 470, Spacing = 10 };
        void Entry(string name, string desc)
        {
            var sp = new StackPanel { Spacing = 2 };
            sp.Children.Add(UiKit.Text(name, 13, true));
            var d = UiKit.Hint(desc);
            sp.Children.Add(d);
            panel.Children.Add(sp);
        }
        Entry("Windows App SDK / WinUI 3", L.T("用于构建桌面界面的界面框架。"));
        Entry(".NET 10", L.T("应用运行时与基础类库。"));
        Entry("Microsoft.Windows.SDK.BuildTools", L.T("构建 Windows 应用所需的工具集。"));
        Entry("FFmpeg", L.T("用于 VP9 WebM 视频编码与视频帧提取；由系统中已安装的 FFmpeg 提供，本软件不随附。"));
        panel.Children.Add(UiKit.Hint(L.T("各项目的完整许可条款与源码请见其官方网站。")));
        var dlg = new ContentDialog
        {
            Title = L.T("使用的开源项目"),
            Content = new ScrollViewer
            {
                MaxHeight = 520,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = panel,
            },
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

    // ---------- language / status ----------

    public void SetLanguage(string lang)
    {
        lang = lang == "en" ? "en" : "zh";
        if (lang == L.Lang) return;
        if (!SaveQuietly()) return;
        L.Lang = lang;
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
        var p = AppState.Project;
        string title = p == null ? AppState.AppTitle : AppState.AppTitle + "  —  " + p.Name;
        if (_titleText != null)
        {
            _titleText.Text = title;
            string tip = L.T("游戏目录：") + (string.IsNullOrWhiteSpace(GameDir) ? L.T("（未设置）") : GameDir) +
                          "\n" + (p == null
                              ? L.T("当前没有打开的工程")
                              : L.T("当前工程：") + p.Name + "  ·  " + p.VehicleName + "（" + p.VehicleId + "） / " + (p.VariantLabel ?? ""));
            UiKit.Tip(_titleText, tip);
        }
        try { Title = title; } catch { }
    }

    // ---------- navigation ----------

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
