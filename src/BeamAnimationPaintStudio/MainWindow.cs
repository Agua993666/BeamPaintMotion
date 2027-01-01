using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.System;

namespace Baps;

public class MainWindow : Window
{
    private const double MinWindowWidth = 900;
    private const double MinWindowHeight = 600;
    private const double StartupWindowRatio = 0.8;

    private enum ShellPage { Start, Setup, Editor, Export }

    private readonly Grid _bodyHost = new();
    private Grid _workspaceHost;
    private Border _pageBorder;
    private Grid _pageHost;
    private UIElement _currentPageLayer;
    private NavigationView _workspace;
    private NavigationViewItem _navHome;
    private NavigationViewItem _navEditor;
    private NavigationViewItem _navExport;
    private NavigationViewItem _navSettings;
    private ShellPage _page = ShellPage.Start;
    private readonly TextBlock _status = UiKit.Text("", 12, false, UiKit.Muted);
    private readonly TitleBar _titleBar;
    private readonly Grid _root;
    private readonly List<ShellPage> _backHistory = new();
    private bool _navigatingBack;
    private bool _dialogOpen;
    private bool _exportInProgress;
    private readonly CancellationTokenSource _updateCts = new();
    private bool _updateFlowRunning;
    private bool _updateInstallScheduled;
    private bool _windowClosed;

    public string GameDir => AppState.Config?.GameDir ?? "";

    /// <summary>导出期间锁定窗口级操作（关闭、快捷键、返回导航）。</summary>
    public void SetExportInProgress(bool inProgress) => _exportInProgress = inProgress;

    /// <summary>Root element used to hook the editor's global PreviewKeyDown.</summary>
    public UIElement ShellRoot => _root;

    /// <summary>主题切换后刷新本窗口（系统标题栏配色、根元素 RequestedTheme）。</summary>
    private void ApplyWindowThemeToShell()
    {
        try { UiKit.ApplyWindowTheme(this); } catch { }
    }

    public MainWindow()
    {
        UiKit.StyleWindow(this, AppState.AppTitle);
        UiKit.ThemeChanged += ApplyWindowThemeToShell;

        _root = new Grid
        {
            RequestedTheme = UiKit.CurrentTheme,
            Background = UiKit.WindowSurface,
        };
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ---- WinUI 官方 TitleBar 控件：返回按钮、标题、右侧设置按钮，最小化/最大化/关闭由系统处理 ----
        _titleBar = new TitleBar
        {
            Height = 48,
            IsPaneToggleButtonVisible = false,
            IsBackButtonVisible = true,
            IsBackButtonEnabled = false,
            Background = UiKit.Transparent,
        };
        _titleBar.BackRequested += (_, __) => NavigateBack();

        Grid.SetRow(_titleBar, 0);
        _root.Children.Add(_titleBar);

        // ---- content host: every page (home, setup, editor, export) lives inside the
        // NavigationView workspace so the left pane is always available ----
        Grid.SetRow(_bodyHost, 1);
        _root.Children.Add(_bodyHost);

        // ---- status bar ----
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.VerticalAlignment = VerticalAlignment.Center;
        var brand = UiKit.Text(AppState.AppTitle + " " + AppVersion.Display + "  ·  WinUI 3 / Fluent", 11, false, UiKit.Muted);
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

        // 点击页面空白处时让输入框失焦（覆盖主页、新建工程、设计、导出等所有页面）。
        UiKit.EnableBlankClickBlur(_root);

        Content = _root;

        try
        {
            ExtendsContentIntoTitleBar = true;
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            SetTitleBar(_titleBar);
        }
        catch { }

        ApplyLanguageTexts();
        _root.PreviewKeyDown += OnShellKey;
        _root.Loaded += (_, __) =>
        {
            UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
            try { SetTitleBar(_titleBar); } catch { }
            try
            {
                if (_root.XamlRoot != null)
                    _root.XamlRoot.Changed += (_, ___ ) =>
                    {
                        UiKit.ApplyMinSize(this, MinWindowWidth, MinWindowHeight);
                        DispatcherQueue.TryEnqueue(() => ApplyTitleBarPadding());
                    };
            }
            catch { }
            ShowStart();
            DispatcherQueue.TryEnqueue(() => ApplyTitleBarPadding());
            _titleBar.SizeChanged += (_, __) => ApplyTitleBarPadding();
            EnsureFfmpegInBackground();
            StartAutoUpdateCheck();
        };
        AppWindow.Closing += OnClosing;
        Closed += (_, __) =>
        {
            _windowClosed = true;
            try { _updateCts.Cancel(); } catch { }
        };
        bool restored = false;
        if (AppState.Config.WindowRemember)
        {
            restored = UiKit.TryRestoreWindow(this, AppState.Config.WindowX, AppState.Config.WindowY,
                AppState.Config.WindowWidth, AppState.Config.WindowHeight, MinWindowWidth, MinWindowHeight);
        }
        if (!restored)
        {
            UiKit.SizeWindowProportional(this, StartupWindowRatio, MinWindowWidth, MinWindowHeight);
        }
    }

    /// <summary>WinUI 1.8 的 TitleBar 在非 100% 缩放下把 AppWindow.TitleBar.RightInset（物理像素）直接写入
    /// RightPaddingColumn（期望 DIP），会把右侧内容推得过左；这里按实际缩放换算回 DIP。</summary>
    private void ApplyTitleBarPadding()
    {
        try
        {
            var scale = _root.XamlRoot?.RasterizationScale ?? 1.0;
            if (scale <= 0) scale = 1.0;
            if (VisualTreeHelper.GetChild(_titleBar, 0) is Grid g && g.ColumnDefinitions.Count >= 12)
            {
                var insetDip = AppWindow.TitleBar.RightInset / scale;
                if (Math.Abs(g.ColumnDefinitions[11].Width.Value - insetDip) > 0.01)
                    g.ColumnDefinitions[11].Width = new GridLength(insetDip);
            }
        }
        catch { }
    }

    /// <summary>Refresh texts of the shell after a language change.</summary>
    private void ApplyLanguageTexts()
    {
        UpdateWorkspaceTexts();
        RefreshHeader();
    }

    // ---------- editor workspace (custom Fluent-style left pane) ----------
    // ---------- left pane workspace (Fluent NavigationView) ----------

    private void EnsureWorkspace()
    {
        if (_workspace != null) return;

        _navHome = new NavigationViewItem { Tag = "home" };
        _navHome.Icon = new SymbolIcon { Symbol = Symbol.Home };
        _navEditor = new NavigationViewItem { Tag = "editor" };
        _navEditor.Icon = new FontIcon { Glyph = "\uE70F", FontSize = 16 };
        _navExport = new NavigationViewItem { Tag = "export" };
        _navExport.Icon = new SymbolIcon { Symbol = Symbol.Share };
        _navSettings = new NavigationViewItem { Tag = "settings" };
        _navSettings.Icon = new FontIcon { Glyph = "\uE713", FontSize = 16 };

        _workspace = new NavigationView
        {
            PaneDisplayMode = NavigationViewPaneDisplayMode.Left,
            IsPaneOpen = !AppState.Config.NavPaneCollapsed,
            IsPaneVisible = true,
            OpenPaneLength = 260,
            CompactPaneLength = 48,
            IsPaneToggleButtonVisible = true,
            IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
            IsSettingsVisible = false,
            IsTitleBarAutoPaddingEnabled = false,
            SelectionFollowsFocus = NavigationViewSelectionFollowsFocus.Disabled,
            Background = UiKit.Transparent,
        };
        _workspace.MenuItems.Add(_navHome);
        _workspace.MenuItems.Add(_navEditor);
        _workspace.MenuItems.Add(_navExport);
        _workspace.FooterMenuItems.Add(_navSettings);
        _workspace.ItemInvoked += (_, args) =>
        {
            if (args.InvokedItemContainer is NavigationViewItem item && item.Tag is string tag)
            {
                if (tag == "home") { if (_page != ShellPage.Start) ShowStart(); }
                else if (tag == "editor") { if (_page != ShellPage.Editor) ShowEditor(); }
                else if (tag == "export") { if (_page != ShellPage.Export) ShowExport(); }
                else if (tag == "settings") ShowSettingsDialog();
            }
        };
        _workspace.PaneOpened += (_, __) => OnPaneCompactState(false);
        _workspace.PaneClosed += (_, __) => OnPaneCompactState(true);

        _workspaceHost = new Grid();
        _workspaceHost.Children.Add(_workspace);
        // 页面容器常驻，切换页面时用 UIElement 隐式过渡做淡入 + 平移
        _pageHost = new Grid();
        _pageHost.SizeChanged += (_, e) =>
            _pageHost.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        _pageBorder = new Border
        {
            Padding = new Thickness(UiKit.PageSidePadding, UiKit.WorkspaceTopPadding, UiKit.PageSidePadding, UiKit.WorkspaceBottomPadding),
            Child = _pageHost,
        };
        _workspace.Content = _pageBorder;
        UpdateWorkspaceTexts();
    }

    private void OnPaneCompactState(bool collapsed)
    {
        if (AppState.Config.NavPaneCollapsed == collapsed) return;
        AppState.Config.NavPaneCollapsed = collapsed;
        ConfigService.Save(AppState.Config);
    }

    private void UpdateWorkspaceTexts()
    {
        if (_workspace == null) return;
        _navHome.Content = L.T("主页");
        _navEditor.Content = L.T("设计");
        _navExport.Content = L.T("导出");
        AutomationProperties.SetName(_navHome, L.T("主页"));
        AutomationProperties.SetName(_navEditor, L.T("设计"));
        AutomationProperties.SetName(_navExport, L.T("导出"));
        UiKit.Tip(_navHome, L.T("主页"));
        UiKit.Tip(_navEditor, L.T("设计"));
        UiKit.Tip(_navExport, L.T("导出"));
        if (_navSettings != null)
        {
            _navSettings.Content = L.T("设置");
            AutomationProperties.SetName(_navSettings, L.T("设置"));
            UiKit.Tip(_navSettings, L.T("设置"));
        }
        UpdateNavEnabled();
    }

    /// <summary>点击底部“设置”入口后，把导航选中项恢复到当前页面。</summary>
    private void RestoreNavSelection()
    {
        if (_workspace == null) return;
        _workspace.SelectedItem = _page == ShellPage.Editor ? (object)_navEditor
            : _page == ShellPage.Export ? _navExport
            : _navHome;
    }

    private void UpdateNavEnabled()
    {
        if (_navEditor == null) return;
        bool hasProject = AppState.Project != null;
        _navEditor.IsEnabled = hasProject;
        _navExport.IsEnabled = hasProject;
    }

    private const int PageTransitionMs = 240;
    private const float PageSlideDistance = 40f;

    private void ShowWorkspace(ShellPage page, UIElement panel)
    {
        EnsureWorkspace();
        if (_bodyHost.Children.Count != 1 || !ReferenceEquals(_bodyHost.Children[0], _workspaceHost))
        {
            _bodyHost.Children.Clear();
            _bodyHost.Children.Add(_workspaceHost);
        }
        bool back = _navigatingBack;
        bool samePage = _currentPageLayer != null && page == _page;
        if (!_navigatingBack && page != _page)
        {
            _backHistory.Add(_page);
            if (_backHistory.Count > 50) _backHistory.RemoveAt(0);
        }
        _page = page;
        _workspace.SelectedItem = page == ShellPage.Editor ? (object)_navEditor
            : page == ShellPage.Export ? _navExport
            : _navHome;
        SwitchPage(panel, back, !samePage);
        UpdateNavEnabled();
        UpdateBackState();
    }

    /// <summary>切换页面内容，用 UIElement 的隐式过渡（Opacity/Translation）做淡入平移；
    /// 返回上一页时方向相反。原地刷新同一页面时不做动画。</summary>
    private void SwitchPage(UIElement panel, bool back, bool animate)
    {
        UIElement old = _currentPageLayer;
        for (int i = _pageHost.Children.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(_pageHost.Children[i], old)) _pageHost.Children.RemoveAt(i);
        }
        int dir = back ? -1 : 1;
        var layer = new Grid
        {
            Opacity = animate ? 0 : 1,
            Translation = animate ? new Vector3(dir * PageSlideDistance, 0, 0) : Vector3.Zero,
        };
        layer.Children.Add(panel);
        if (animate)
        {
            layer.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(PageTransitionMs) };
            layer.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(PageTransitionMs) };
        }
        _currentPageLayer = layer;
        if (!animate)
        {
            _pageHost.Children.Add(layer);
            if (old != null) _pageHost.Children.Remove(old);
            return;
        }
        // 先订阅 Loaded 再加入可视树：Loaded 可能在 Children.Add 时同步触发，
        // 若漏掉该事件，该层会一直停在 Opacity=0。
        bool layerShown = false;
        void ShowLayer()
        {
            if (layerShown) return;
            layerShown = true;
            layer.Loaded -= OnLayerLoaded;
            layer.Opacity = 1;
            layer.Translation = Vector3.Zero;
        }
        void OnLayerLoaded(object s, RoutedEventArgs e) => ShowLayer();
        layer.Loaded += OnLayerLoaded;
        _pageHost.Children.Add(layer);
        if (layer.IsLoaded) ShowLayer();
        if (old != null && _pageHost.Children.Contains(old))
        {
            old.Opacity = 0;
            old.Translation = new Vector3(-dir * PageSlideDistance * 0.6f, 0, 0);
            _ = Task.Delay(PageTransitionMs + 40).ContinueWith(_ =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!ReferenceEquals(_currentPageLayer, old) && _pageHost.Children.Contains(old))
                        _pageHost.Children.Remove(old);
                });
            });
        }
    }

    private void UpdateBackState()
    {
        if (_titleBar != null) _titleBar.IsBackButtonEnabled = _backHistory.Count > 0;
    }

    /// <summary>标题栏返回按钮：回到上一个访问过的页面。</summary>
    public void NavigateBack()
    {
        if (_exportInProgress) return;
        if (_backHistory.Count == 0) return;
        ShellPage target = _backHistory[_backHistory.Count - 1];
        _backHistory.RemoveAt(_backHistory.Count - 1);
        _navigatingBack = true;
        try
        {
            switch (target)
            {
                case ShellPage.Setup: ShowSetup(); break;
                case ShellPage.Editor: ShowEditor(); break;
                case ShellPage.Export: ShowExport(); break;
                default: ShowStart(); break;
            }
        }
        finally
        {
            _navigatingBack = false;
            UpdateBackState();
        }
    }


    private void OnShellKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Handled) return;
        if (_dialogOpen) return;
        if (_exportInProgress) return;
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

    // ---------- settings dialog ----------

    private async void ShowSettingsDialog()
    {
        if (_dialogOpen) return;

        string page = "storage";
        ContentDialog dlg = null;
        Grid pageHost = null;
        StackPanel pagePanel = null;
        bool ffBusy = false;
        string ffMessage = "";
        bool ffMessageIsError = false;
        TextBlock ffStatusBlock = null;
        bool updateBusy = false;

        void AddHeader(string text)
        {
            var h = UiKit.H2(text);
            pagePanel.Children.Add(h);
        }

        void AddParagraph(string text)
        {
            var t = UiKit.Text(text, 13, false, UiKit.Muted, true);
            pagePanel.Children.Add(t);
        }

        void OpenFfmpegFolder()
        {
            if (!FfmpegService.HasFfmpeg)
            {
                ffMessage = L.T("未找到 FFmpeg，无法打开所在位置。");
                ffMessageIsError = true;
                if (page == "storage") BuildPage();
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + FfmpegService.FfmpegPath + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                UiKit.ShowError(this, L.T("打开文件所在路径失败"), ex.Message);
            }
        }

        async void DownloadFfmpeg()
        {
            if (ffBusy) return;
            ffBusy = true;
            ffMessage = L.T("正在下载 FFmpeg…");
            ffMessageIsError = false;
            BuildPage();
            var report = new Action<string>(s =>
            {
                ffMessage = s ?? "";
                ffMessageIsError = false;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (ffStatusBlock != null)
                    {
                        ffStatusBlock.Text = ffMessage;
                        ffStatusBlock.Foreground = UiKit.Muted;
                        ffStatusBlock.Visibility = Visibility.Visible;
                    }
                    if (!string.IsNullOrWhiteSpace(ffMessage)) SetStatus(ffMessage);
                });
            });
            try
            {
                bool ok = await FfmpegService.ForceDownloadAsync(report);
                if (ok)
                {
                    ffMessage = L.T("FFmpeg 已下载并启用。");
                    ffMessageIsError = false;
                }
                else
                {
                    ffMessage = L.F("FFmpeg 下载失败：{0}", FfmpegService.LastError ?? "");
                    ffMessageIsError = true;
                }
            }
            catch (Exception ex)
            {
                ffMessage = L.F("FFmpeg 下载失败：{0}", ex.Message);
                ffMessageIsError = true;
            }
            ffBusy = false;
            if (page == "storage") BuildPage();
            if (!string.IsNullOrWhiteSpace(ffMessage)) SetStatus(ffMessage);
        }

        void BuildPage(bool animate = false, bool forward = true)
        {
            if (pageHost == null) return;
            var old = pagePanel != null && ReferenceEquals(pagePanel.Parent, pageHost) ? pagePanel : null;
            for (int i = pageHost.Children.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(pageHost.Children[i], old)) pageHost.Children.RemoveAt(i);
            }
            var panel = new StackPanel { Spacing = 10 };
            pagePanel = panel;
            ffStatusBlock = null;
            if (page == "storage")
            {
                AddHeader(L.T("存储"));

                var gameHead = UiKit.H3(L.T("BeamNG.drive 游戏目录"));
                gameHead.Margin = new Thickness(0, 4, 0, 0);
                pagePanel.Children.Add(gameHead);
                AddParagraph(L.T("新建工程将从这里设置的游戏目录扫描车型与 UV。"));
                var pathBox = new Border
                {
                    Background = UiKit.LayerBg,
                    BorderBrush = UiKit.Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 10, 12, 10),
                    Child = UiKit.Text(string.IsNullOrWhiteSpace(GameDir) ? L.T("（未设置）") : GameDir, 13, wrap: true),
                };
                UiKit.Tip(pathBox, GameDir);
                pagePanel.Children.Add(pathBox);
                var pathError = UiKit.Text("", 13, false, UiKit.Red, true);
                pathError.Visibility = Visibility.Collapsed;
                var pick = UiKit.Btn(L.T("选择游戏目录…"), false, () =>
                {
                    string err = null;
                    if (PickAndApplyGameDir(e => err = e))
                    {
                        BuildPage();
                    }
                    else if (!string.IsNullOrWhiteSpace(err))
                    {
                        pathError.Text = err;
                        pathError.Visibility = Visibility.Visible;
                    }
                });
                pick.HorizontalAlignment = HorizontalAlignment.Left;
                pagePanel.Children.Add(pick);
                pagePanel.Children.Add(pathError);

                pagePanel.Children.Add(UiKit.Divider(12, 8));

                var ffHead = UiKit.H3(L.T("FFmpeg 管理"));
                ffHead.Margin = new Thickness(0, 4, 0, 0);
                pagePanel.Children.Add(ffHead);
                AddParagraph(L.T("用于视频编码与帧提取。可以查看当前 FFmpeg 的位置、改用其他 FFmpeg，或让软件重新下载一份。"));

                string ffPath = FfmpegService.FfmpegPath ?? "";
                bool hasFf = FfmpegService.HasFfmpeg;
                string customFfPath = AppState.Config?.FfmpegPath ?? "";
                bool sourceIsCustom = !string.IsNullOrWhiteSpace(customFfPath)
                    && string.Equals(ffPath, customFfPath, StringComparison.OrdinalIgnoreCase);
                pagePanel.Children.Add(UiKit.Text(L.T("当前使用的 FFmpeg："), 13, true));
                var ffBox = new Border
                {
                    Background = UiKit.LayerBg,
                    BorderBrush = UiKit.Line,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 10, 12, 10),
                    Child = UiKit.Text(hasFf ? ffPath : L.T("（未找到 FFmpeg）"), 13, wrap: true),
                };
                UiKit.Tip(ffBox, ffPath);
                if (!hasFf) ffBox.BorderBrush = UiKit.Red;
                pagePanel.Children.Add(ffBox);
                if (hasFf)
                {
                    string ffSource = FfmpegService.IsManagedPath(ffPath)
                        ? L.T("由软件下载")
                        : (sourceIsCustom ? L.T("手动选择") : L.T("电脑中已有"));
                    pagePanel.Children.Add(UiKit.Text(L.F("来源：{0}", ffSource), 12, false, UiKit.Muted, true));

                    string ffDir = "";
                    try { ffDir = Path.GetDirectoryName(ffPath) ?? ""; } catch { }
                    if (!string.IsNullOrWhiteSpace(ffDir))
                    {
                        var locRow = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
                        locRow.Children.Add(UiKit.Text(L.T("存放位置："), 13, true));
                        var locLink = new HyperlinkButton
                        {
                            Content = UiKit.Text(ffDir, 13, false, UiKit.Accent, true),
                            Padding = new Thickness(0),
                            MinHeight = 0,
                            HorizontalAlignment = HorizontalAlignment.Left,
                            HorizontalContentAlignment = HorizontalAlignment.Left,
                            IsEnabled = !ffBusy,
                        };
                        UiKit.Tip(locLink, L.T("点击打开所在文件夹"));
                        locLink.Click += (_, __) => OpenFfmpegFolder();
                        locRow.Children.Add(locLink);
                        pagePanel.Children.Add(locRow);
                    }
                }
                AddParagraph(L.T("选择其他 ffmpeg.exe 后会立即切换并记住该位置；重新下载会把 FFmpeg 保存到软件目录的 ffmpeg 文件夹并设为当前使用。"));

                var ffPick = UiKit.Btn(L.T("更改 FFmpeg 位置…"), false, () =>
                {
                    if (ffBusy) return;
                    string err = null;
                    var file = DialogUtil.PickFile(this, L.T("选择 FFmpeg 可执行文件"),
                        "FFmpeg (ffmpeg.exe)|ffmpeg.exe|" + L.T("所有文件 (*.*)") + "|*.*");
                    if (string.IsNullOrWhiteSpace(file)) return;
                    if (!FfmpegService.SetCustomPath(file, out err))
                    {
                        ffMessage = err ?? L.T("无法使用所选的 FFmpeg。");
                        ffMessageIsError = true;
                        BuildPage();
                        return;
                    }
                    ffMessage = L.F("已切换 FFmpeg：{0}", FfmpegService.FfmpegPath);
                    ffMessageIsError = false;
                    BuildPage();
                });
                ffPick.IsEnabled = !ffBusy;

                var ffActions = new WrapPanel { ItemSpacing = 8, LineSpacing = 6, Margin = new Thickness(0, 2, 0, 0) };
                ffActions.Children.Add(ffPick);
                if (!hasFf)
                {
                    var ffDownloadPrimary = UiKit.Btn(ffBusy ? L.T("正在下载 FFmpeg…") : L.T("下载 FFmpeg"), true, () => DownloadFfmpeg());
                    ffDownloadPrimary.IsEnabled = !ffBusy;
                    ffActions.Children.Add(ffDownloadPrimary);
                }
                if (!string.IsNullOrWhiteSpace(customFfPath))
                {
                    var ffReset = UiKit.Btn(L.T("恢复自动检测"), false, () =>
                    {
                        if (ffBusy) return;
                        FfmpegService.ClearCustomPath();
                        ffMessage = L.T("FFmpeg 已恢复为自动检测。");
                        ffMessageIsError = false;
                        BuildPage();
                    });
                    ffReset.IsEnabled = !ffBusy;
                    ffActions.Children.Add(ffReset);
                }
                pagePanel.Children.Add(ffActions);

                var ffStatus = UiKit.Text(ffMessage ?? "", 13, false, ffMessageIsError ? UiKit.Red : UiKit.Muted, true);
                ffStatus.Visibility = string.IsNullOrWhiteSpace(ffMessage) ? Visibility.Collapsed : Visibility.Visible;
                ffStatusBlock = ffStatus;
                pagePanel.Children.Add(ffStatus);

                // FFmpeg 已可用时，重新下载只在底部保留一个不显眼的按钮；缺失时才用主按钮下载。
                if (hasFf)
                {
                    var ffRedownload = UiKit.Btn(ffBusy ? L.T("正在下载 FFmpeg…") : L.T("重新下载 FFmpeg"), false, () => DownloadFfmpeg());
                    ffRedownload.IsEnabled = !ffBusy;
                    ffRedownload.FontSize = 12;
                    ffRedownload.MinHeight = 28;
                    ffRedownload.Padding = new Thickness(10, 4, 10, 4);
                    ffRedownload.Foreground = UiKit.Muted;
                    ffRedownload.HorizontalAlignment = HorizontalAlignment.Left;
                    ffRedownload.Margin = new Thickness(0, 2, 0, 0);
                    pagePanel.Children.Add(ffRedownload);
                }
            }
            else if (page == "lang")
            {
                AddHeader(L.T("语言"));
                AddParagraph(L.T("选择应用的界面语言。"));
                var zh = new RadioButton { Content = "中文", GroupName = "bapsLang", IsChecked = !L.IsEn };
                zh.Click += (_, __) =>
                {
                    if (L.IsEn)
                    {
                        SetLanguage("zh");
                        RebuildDialogTexts();
                    }
                };
                var en = new RadioButton { Content = "English", GroupName = "bapsLang", IsChecked = L.IsEn };
                en.Click += (_, __) =>
                {
                    if (!L.IsEn)
                    {
                        SetLanguage("en");
                        RebuildDialogTexts();
                    }
                };
                pagePanel.Children.Add(zh);
                pagePanel.Children.Add(en);
            }
            else if (page == "theme")
            {
                AddHeader(L.T("个性化"));
                AddParagraph(L.T("选择界面使用的主题。"));
                string mode = AppState.Config.Theme == "dark" ? "dark" : AppState.Config.Theme == "system" ? "system" : "light";
                foreach (var item in new[] { ("light", L.T("浅色")), ("dark", L.T("深色")), ("system", L.T("跟随系统")) })
                {
                    string value = item.Item1;
                    var rb = new RadioButton
                    {
                        Content = item.Item2,
                        GroupName = "bapsTheme",
                        IsChecked = mode == value,
                    };
                    rb.Click += (_, __) => { if (mode != value) ApplyThemeChoice(value); };
                    pagePanel.Children.Add(rb);
                }
                AddParagraph(L.T("选择“跟随系统”时，界面会随 Windows 的深色/浅色应用模式自动切换。"));
                var winHead = UiKit.H3(L.T("窗口行为"));
                winHead.Margin = new Thickness(0, 16, 0, 0);
                pagePanel.Children.Add(winHead);
                AddParagraph(L.T("选择应用启动时的窗口大小与位置。"));
                var center = new RadioButton
                {
                    Content = L.T("每次启动居中（显示器工作区的 80%）"),
                    GroupName = "bapsWindow",
                    IsChecked = !AppState.Config.WindowRemember,
                };
                center.Click += (_, __) =>
                {
                    if (!AppState.Config.WindowRemember) return;
                    AppState.Config.WindowRemember = false;
                    ConfigService.Save(AppState.Config);
                };
                var remember = new RadioButton
                {
                    Content = L.T("恢复上次窗口大小与位置"),
                    GroupName = "bapsWindow",
                    IsChecked = AppState.Config.WindowRemember,
                };
                remember.Click += (_, __) =>
                {
                    if (AppState.Config.WindowRemember) return;
                    AppState.Config.WindowRemember = true;
                    ConfigService.Save(AppState.Config);
                };
                pagePanel.Children.Add(center);
                pagePanel.Children.Add(remember);
                AddParagraph(L.T("“恢复上次”会在正常关闭窗口时记住位置和大小；窗口处于最大化或最小化时不更新记录。"));
            }
            else if (page == "update")
            {
                AddHeader(L.T("软件更新"));
                AddParagraph(L.F("当前版本：{0}", AppVersion.Display));

                var autoCheck = new CheckBox
                {
                    Content = L.T("启动时自动检查更新"),
                    IsChecked = AppState.Config.AutoCheckUpdates,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                autoCheck.Click += (_, __) =>
                {
                    bool value = autoCheck.IsChecked == true;
                    if (AppState.Config.AutoCheckUpdates == value) return;
                    AppState.Config.AutoCheckUpdates = value;
                    ConfigService.Save(AppState.Config);
                };
                pagePanel.Children.Add(autoCheck);
                AddParagraph(L.T("开启后，应用启动时会在后台通过 GitHub 检查新版本。发现新版本会自动在后台下载安装包，下载完成后再由你选择何时安装。"));

                var manualCheck = UiKit.Btn(L.T("立即检查更新"), false, () =>
                {
                    if (updateBusy) return;
                    updateBusy = true;
                    SetStatus(L.T("正在检查更新…"));
                    try { dlg?.Hide(); }
                    catch { updateBusy = false; return; }
                    _ = CheckForUpdatesManuallyAsync();
                });
                manualCheck.HorizontalAlignment = HorizontalAlignment.Left;
                pagePanel.Children.Add(manualCheck);
                AddParagraph(L.T("更新通过 GitHub Releases 发布。关闭程序后更新时，安装程序会在程序退出后自动运行。"));
            }
            else
            {
                pagePanel.Children.Add(BuildAboutContent());
                var osHead = UiKit.H3(L.T("使用的开源项目"));
                osHead.Margin = new Thickness(0, 16, 0, 2);
                pagePanel.Children.Add(osHead);
                pagePanel.Children.Add(BuildOpenSourceContent());
            }

            TimeSpan duration = TimeSpan.FromMilliseconds(PageTransitionMs);
            if (animate && old != null)
            {
                int dir = forward ? 1 : -1;
                panel.Opacity = 0;
                panel.Translation = new Vector3(dir * PageSlideDistance, 0, 0);
                panel.OpacityTransition = new ScalarTransition { Duration = duration };
                panel.TranslationTransition = new Vector3Transition { Duration = duration };
                // Loaded 可能在 Children.Add 时同步触发（切换“关于”页曾出现）：
                // 必须先订阅再入树，否则新面板停在 Opacity=0，页内文字不可见。
                bool panelShown = false;
                void ShowPanel()
                {
                    if (panelShown) return;
                    panelShown = true;
                    panel.Loaded -= OnPanelLoaded;
                    panel.Opacity = 1;
                    panel.Translation = Vector3.Zero;
                }
                void OnPanelLoaded(object s, RoutedEventArgs e) => ShowPanel();
                panel.Loaded += OnPanelLoaded;
                pageHost.Children.Add(panel);
                if (panel.IsLoaded) ShowPanel();
                old.OpacityTransition = new ScalarTransition { Duration = duration };
                old.TranslationTransition = new Vector3Transition { Duration = duration };
                old.Opacity = 0;
                old.Translation = new Vector3(-dir * 24, 0, 0);
                var outgoing = old;
                DispatcherQueue.TryEnqueue(async () =>
                {
                    await Task.Delay(280);
                    if (ReferenceEquals(outgoing.Parent, pageHost)) pageHost.Children.Remove(outgoing);
                });
            }
            else
            {
                pageHost.Children.Clear();
                pageHost.Children.Add(panel);
            }
        }

        Grid BuildRoot()
        {
            var list = new ListView
            {
                SelectionMode = ListViewSelectionMode.Single,
                IsItemClickEnabled = false,
                Width = 176,
                Padding = new Thickness(0),
                Background = UiKit.Transparent,
            };
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ListViewItem selectRow = null;
            void AddItem(string key, string text, Symbol symbol)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                try { row.Children.Add(new SymbolIcon(symbol) { VerticalAlignment = VerticalAlignment.Center }); } catch { }
                row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
                var item = new ListViewItem
                {
                    Content = row,
                    Tag = key,
                    Padding = new Thickness(10, 8, 10, 8),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                };
                AutomationProperties.SetName(item, text);
                list.Items.Add(item);
                if (key == page) selectRow = item;
            }
            AddItem("storage", L.T("存储"), Symbol.Folder);
            AddItem("lang", L.T("语言"), Symbol.Globe);
            AddItem("theme", L.T("个性化"), Symbol.Repair);
            AddItem("update", L.T("更新"), Symbol.Download);
            AddItem("about", L.T("关于"), Symbol.Message);

            pageHost = new Grid();
            pageHost.SizeChanged += (_, e) =>
            {
                pageHost.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
            };
            pagePanel = null;
            BuildPage();

            if (selectRow != null) list.SelectedItem = selectRow;
            string[] order = { "storage", "lang", "theme", "update", "about" };
            list.SelectionChanged += (_, __) =>
            {
                if (pageHost == null) return;
                if (list.SelectedItem is ListViewItem li && li.Tag is string key)
                {
                    if (key == page) return;
                    bool forward = Array.IndexOf(order, key) >= Array.IndexOf(order, page);
                    page = key;
                    BuildPage(true, forward);
                }
            };

            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(20, 0, 8, 0),
                Content = pageHost,
            };
            var root = new Grid { Width = 780, Height = 500 };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(list, 0);
            Grid.SetColumn(sv, 1);
            root.Children.Add(list);
            root.Children.Add(sv);
            return root;
        }

        void ApplyThemeChoice(string theme)
        {
            theme = theme == "dark" ? "dark" : theme == "system" ? "system" : "light";
            string current = AppState.Config.Theme == "dark" ? "dark" : AppState.Config.Theme == "system" ? "system" : "light";
            if (current == theme) return;
            if (!SaveQuietly()) return;
            AppState.Config.Theme = theme;
            ConfigService.Save(AppState.Config);
            UiKit.ApplyTheme(App.IsThemeDark(theme));
            SetStatus(L.T("已切换界面主题。"));
            RebuildDialogTexts();
        }

        void RebuildDialogTexts()
        {
            if (dlg == null) return;
            dlg.Title = L.T("设置");
            dlg.CloseButtonText = L.T("关闭");
            dlg.RequestedTheme = UiKit.CurrentTheme;
            dlg.Content = BuildRoot();
        }

        dlg = new ContentDialog
        {
            Title = L.T("设置"),
            Content = BuildRoot(),
            CloseButtonText = L.T("关闭"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        try
        {
            dlg.Resources["ContentDialogMaxWidth"] = 900.0;
            dlg.Resources["ContentDialogMinWidth"] = 700.0;
            dlg.Resources["ContentDialogMaxHeight"] = 760.0;
        }
        catch { }

        _dialogOpen = true;
        try { await dlg.ShowAsync(); }
        catch { }
        finally
        {
            _dialogOpen = false;
            RestoreNavSelection();
        }
    }

    private bool PickAndApplyGameDir(Action<string> onError = null)
    {
        string initial = AppState.Config.GameDir ?? "";
        var folder = DialogUtil.PickFolder(this, L.T("选择 BeamNG.drive 安装目录"), initial);
        if (string.IsNullOrWhiteSpace(folder)) return false;
        var lookup = SteamLocator.ValidateManual(folder);
        if (!lookup.Ok)
        {
            if (onError != null) onError(lookup.Error);
            else UiKit.ShowError(this, L.T("目录校验失败"), lookup.Error);
            return false;
        }
        App.SaveLookup(lookup);
        RefreshHeader();
        if (_page == ShellPage.Setup) ShowSetup();
        SetStatus(L.T("已切换游戏目录：") + lookup.GameDir);
        return true;
    }

    // ---------- standalone dialogs ----------

    public async void ShowShortcuts()
    {
        if (_dialogOpen) return;
        var panel = BuildShortcutsContent();
        panel.Width = 470;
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
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        _dialogOpen = true;
        try { await dlg.ShowAsync(); }
        catch { }
        finally { _dialogOpen = false; }
    }

    /// <summary>在资源管理器中选中工程文件所在位置（文件不存在时改为打开所在文件夹）。</summary>
    public void OpenProjectLocation(string projectFile)
    {
        try
        {
            string full = string.IsNullOrWhiteSpace(projectFile) ? "" : Path.GetFullPath(projectFile);
            if (full.Length > 0 && File.Exists(full))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + full + "\"") { UseShellExecute = true });
                return;
            }
            string dir = full.Length > 0 ? (Path.GetDirectoryName(full) ?? "") : "";
            if (dir.Length > 0 && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
                return;
            }
            UiKit.ShowError(this, L.T("工程文件不存在"), projectFile ?? "");
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("打开文件所在路径失败"), ex.Message);
        }
    }

    /// <summary>删除主页上的工程：先让用户确认，再删除工程文件夹并从最近工程列表中移除。</summary>
    public async Task DeleteProjectAsync(string projectFile, string projectName = "")
    {
        if (_dialogOpen || string.IsNullOrWhiteSpace(projectFile)) return;

        string full;
        string dir;
        try
        {
            full = Path.GetFullPath(projectFile);
            dir = Path.GetDirectoryName(full) ?? "";
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("删除工程失败"), ex.Message);
            return;
        }

        string name = string.IsNullOrWhiteSpace(projectName)
            ? Path.GetFileNameWithoutExtension(full)
            : projectName.Trim();
        bool fileExists = File.Exists(full);
        bool dirExists = dir.Length > 0 && Directory.Exists(dir);

        if (fileExists && !IsSafeProjectDirectory(dir))
        {
            UiKit.ShowError(this, L.T("删除工程失败"), L.T("无法删除工程：该位置不是可安全删除的工程文件夹。"));
            return;
        }

        string message = fileExists
            ? L.F("确定要删除工程“{0}”吗？\n\n此操作会永久删除下面的工程文件夹及其中的所有文件，且无法恢复：\n{1}", name, dir)
            : L.F("工程文件不存在，将只从最近工程列表中移除：\n{0}", full);
        var body = new TextBlock
        {
            Text = message,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
            IsTextSelectionEnabled = true,
        };
        var content = new ScrollViewer
        {
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
        };
        var dlg = new ContentDialog
        {
            Title = L.T("删除工程"),
            Content = content,
            PrimaryButtonText = L.T("删除"),
            CloseButtonText = L.T("取消"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };

        _dialogOpen = true;
        ContentDialogResult result = ContentDialogResult.None;
        try { result = await dlg.ShowAsync(); }
        catch { }
        finally { _dialogOpen = false; }
        if (result != ContentDialogResult.Primary) return;

        // 如果删除的是当前打开的工程（或它位于将删除的文件夹内），先清空当前工程状态，
        // 避免删除期间切换页面或关闭窗口时又把工程保存回原位置。
        Project oldProject = AppState.Project;
        string oldDir = AppState.ProjectDir;
        string oldFile = AppState.ProjectFile;
        bool wasCurrent = (!string.IsNullOrWhiteSpace(oldDir) && dir.Length > 0 && IsSameOrInside(oldDir, dir))
            || (!string.IsNullOrWhiteSpace(oldFile) && dir.Length > 0 && IsSameOrInside(oldFile, dir));
        if (wasCurrent && fileExists && dirExists)
        {
            AppState.Project = null;
            AppState.ProjectDir = "";
            AppState.ProjectFile = "";
        }

        if (fileExists && dirExists)
        {
            try
            {
                await Task.Run(() => Directory.Delete(dir, true));
            }
            catch (Exception ex)
            {
                if (wasCurrent)
                {
                    AppState.Project = oldProject;
                    AppState.ProjectDir = oldDir;
                    AppState.ProjectFile = oldFile;
                    RefreshHeader();
                }
                UiKit.ShowError(this, L.T("删除工程失败"), ex.Message);
                return;
            }
        }

        if (wasCurrent)
        {
            AppState.Project = null;
            AppState.ProjectDir = "";
            AppState.ProjectFile = "";
        }
        ConfigService.RemoveRecent(full);
        if (_page == ShellPage.Start) ShowStart();
        SetStatus(fileExists ? L.T("已删除工程。") : L.T("已从列表移除。"));
    }

    /// <summary>判断工程文件夹是否允许删除，避免把工程文件直接放在用户目录/系统目录时误删整个目录。</summary>
    private static bool IsSafeProjectDirectory(string dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            string full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetPathRoot(Path.GetFullPath(dir))?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) ?? "";
            if (full.Length == 0 || string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;

            string sep = Path.DirectorySeparatorChar.ToString();
            foreach (var sf in new[]
            {
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic,
                Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.ApplicationData,
            })
            {
                string special = Environment.GetFolderPath(sf);
                if (string.IsNullOrWhiteSpace(special)) continue;
                special = Path.GetFullPath(special).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(full, special, StringComparison.OrdinalIgnoreCase) ||
                    special.StartsWith(full + sep, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            foreach (var sf in new[]
            {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
            })
            {
                string special = Environment.GetFolderPath(sf);
                if (string.IsNullOrWhiteSpace(special)) continue;
                special = Path.GetFullPath(special).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(full, special, StringComparison.OrdinalIgnoreCase) ||
                    full.StartsWith(special + sep, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            foreach (var name in new[] { "BeamPaintMotion", "BeamAnimationPaintStudio" })
            {
                string projectRoot = Path.Combine(docs, name)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(full, projectRoot, StringComparison.OrdinalIgnoreCase) ||
                    projectRoot.StartsWith(full + sep, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }
        catch { return false; }
    }

    private static bool IsSameOrInside(string path, string dir)
    {
        try
        {
            string p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(p, d, StringComparison.OrdinalIgnoreCase) ||
                   p.StartsWith(d + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>从主页工程卡片的右键菜单打开：编辑该工程的工程信息（mod_info.json 字段、涂装名称等）并写回工程文件。</summary>
    public async void ShowProjectInfoDialog(string projectFile)
    {
        if (_dialogOpen) return;
        if (string.IsNullOrWhiteSpace(projectFile) || !File.Exists(projectFile))
        {
            UiKit.ShowError(this, L.T("工程文件不存在"), projectFile ?? "");
            return;
        }
        Project p;
        try { p = ProjectService.Load(projectFile); }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("读取工程文件失败"), ex.Message);
            return;
        }
        if (p == null)
        {
            UiKit.ShowError(this, L.T("读取工程文件失败"), projectFile);
            return;
        }
        string fullPath = Path.GetFullPath(projectFile);

        var nameBox = UiKit.Input(p.Name ?? "");
        var authorBox = UiKit.Input(p.Author ?? "");
        var versionBox = UiKit.Input(p.ModVersion ?? "");
        var descBox = new TextBox
        {
            Text = p.Description ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            MinHeight = 72,
            MaxHeight = 140,
            PlaceholderText = L.T("模组描述（留空时自动生成）"),
        };
        var tagsBox = UiKit.Input(p.Tags ?? "");
        tagsBox.PlaceholderText = L.T("用逗号分隔，例如：Paint, Livery");
        var directCheck = new CheckBox
        {
            Content = L.T("允许直接下载（directDownload）"),
            IsChecked = p.DirectDownload,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        var urlBox = UiKit.Input(p.DownloadUrl ?? "");
        var skinBox = UiKit.Input(p.SkinName ?? "");
        skinBox.PlaceholderText = L.T("留空自动生成 baps_<模组ID>");

        var panel = new StackPanel { Spacing = 0, Width = 500 };
        var title = UiKit.H3(L.T("模组信息（写入 mod_info.json）"));
        title.Margin = new Thickness(0, 0, 0, 2);
        panel.Children.Add(title);
        var note = UiKit.Hint(L.T("这些内容会写入导出模组的 mod_info.json；工程名称、涂装名称同时用于导出文件命名。") + "\n" + L.T("带 * 的为必填项。"));
        note.Margin = new Thickness(0, 0, 0, 10);
        panel.Children.Add(note);
        panel.Children.Add(UiKit.FormRow(L.T("工程名称"), nameBox, 96, true, 13, null, true));
        panel.Children.Add(UiKit.FormRow(L.T("作者"), authorBox, 96, true, 13, null, true));
        panel.Children.Add(UiKit.FormRow(L.T("版本"), versionBox, 96, true, 13, null, true));
        panel.Children.Add(UiKit.FormRow(L.T("描述") + L.T("（选填）"), descBox, 96, true));
        panel.Children.Add(UiKit.FormRow(L.T("标签") + L.T("（选填）"), tagsBox, 96, true));
        panel.Children.Add(UiKit.FormRow(L.T("直接下载") + L.T("（选填）"), directCheck, 96, true));
        panel.Children.Add(UiKit.FormRow(L.T("下载链接") + L.T("（选填）"), urlBox, 96, true));
        panel.Children.Add(UiKit.FormRow(L.T("涂装名称") + L.T("（选填）"), skinBox, 96, true));
        var fileHint = UiKit.Hint(L.T("工程文件：") + fullPath);
        fileHint.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(fileHint);

        var sv = new ScrollViewer
        {
            MaxHeight = 600,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = panel,
        };
        var dlg = new ContentDialog
        {
            Title = L.T("编辑工程信息"),
            Content = sv,
            PrimaryButtonText = L.T("保存"),
            CloseButtonText = L.T("取消"),
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        try
        {
            dlg.Resources["ContentDialogMaxWidth"] = 620.0;
            dlg.Resources["ContentDialogMinWidth"] = 560.0;
        }
        catch { }
        // 对话框内容位于独立的 XamlRoot 弹出层，主窗口根元素的空白点击处理覆盖不到这里；
        // 挂在整个对话框上，标题、内边距等空白区域也能让输入框失焦。
        UiKit.EnableBlankClickBlur(panel, dlg);

        _dialogOpen = true;
        ContentDialogResult result = ContentDialogResult.None;
        try { result = await dlg.ShowAsync(); }
        catch { }
        finally { _dialogOpen = false; }
        if (result != ContentDialogResult.Primary) return;

        string newName = (nameBox.Text ?? "").Trim();
        if (newName.Length == 0)
        {
            UiKit.ShowError(this, L.T("工程信息无效"), L.T("工程名称不能为空。"));
            return;
        }
        string newAuthor = (authorBox.Text ?? "").Trim();
        if (newAuthor.Length == 0)
        {
            UiKit.ShowError(this, L.T("模组信息无效"), L.T("请填写作者。"));
            return;
        }
        string newVersion = (versionBox.Text ?? "").Trim();
        if (newVersion.Length == 0)
        {
            UiKit.ShowError(this, L.T("模组信息无效"), L.T("请填写版本。"));
            return;
        }
        p.Name = newName;
        p.Author = newAuthor;
        p.ModVersion = newVersion;
        p.Description = (descBox.Text ?? "").Trim();
        p.Tags = (tagsBox.Text ?? "").Trim();
        p.DirectDownload = directCheck.IsChecked == true;
        p.DownloadUrl = (urlBox.Text ?? "").Trim();
        p.SkinName = (skinBox.Text ?? "").Trim();
        try
        {
            ProjectService.Save(p, Path.GetDirectoryName(fullPath) ?? "");
        }
        catch (Exception ex)
        {
            UiKit.ShowError(this, L.T("保存工程文件失败"), ex.Message);
            return;
        }
        ConfigService.RememberProject(p, fullPath);
        if (string.Equals(AppState.ProjectFile, fullPath, StringComparison.OrdinalIgnoreCase))
            AppState.Project = p;
        RefreshHeader();
        if (_page == ShellPage.Start) ShowStart();
        SetStatus(L.T("已更新工程信息。"));
    }

    private StackPanel BuildShortcutsContent()
    {
        var panel = new StackPanel { Margin = new Thickness(4, 0, 4, 0), Spacing = 2 };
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
            L.T("按住 Shift 拖动右下角手柄：按素材首次导入时的原始宽高比缩放图层"),
        });
        AddSection(L.T("全局"), new[]
        {
            L.T("Ctrl+N：新建工程"),
            L.T("Ctrl+O：打开工程"),
            L.T("F1：打开快捷键说明"),
        });
        return panel;
    }

    private const string AboutNoteText =
        "• 界面使用 WinUI 3（Windows App SDK 1.8 + .NET 10）实现。\n" +
        "• 官方车辆 UV 不随本软件分发；开发/测试用 UV 只保存在本机游戏的 content\\vehicles 中，工程项目文件夹里的 UV 仅作为本机实验数据使用，请勿公开分发官方 UV 贴图。\n" +
        "• 主要功能：动态扫描车型及两级变体选择、自定义 mod 车辆（可导入 UV 或使用黑色画布）、首页已保存工程列表、图片/视频/GIF 图层、图层位置/大小/旋转/镜像、图层对称属性（映射/一次性克隆）、显隐与排序、起始时间/显式长度/裁剪/倍速与不透明度、动画播放方式（循环或停在末帧）、时间轴拖拽、时间轴上方提供上一帧/播放暂停/下一帧控制、画布缩放与随窗口自适应、界面内实时动画预览、撤销/重做、中文/English 切换、导出 VP9 WebM 并自动生成与打包 BeamNG 模组（导出文件名为工程名）。\n" +
        "• 快捷键：Ctrl+S 保存，Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+D 复制图层，Delete 删除选中图层，Ctrl+E 导出并打包，Ctrl+↑/Ctrl+↓ 调整图层顺序，空格 播放/暂停，Ctrl+←/Ctrl+→ 上一帧/下一帧，Ctrl+0 适应窗口，Ctrl+1 缩放 100%；点击画布后可用方向键微调图层位置、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按素材首次导入时的原始宽高比缩放。完整列表按 F1 或“快捷键…”。";

    private StackPanel BuildAboutContent()
    {
        var panel = new StackPanel { Spacing = 6 };

        // 顶部：应用图标 + 名称 + 制作信息（居中排列）
        var hero = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 3,
            Margin = new Thickness(0, 4, 0, 12),
        };
        var logo = new Image
        {
            Width = 96,
            Height = 96,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        string logoPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "app.png");
        if (System.IO.File.Exists(logoPath)) _ = LoadAboutLogoAsync(logo, logoPath);
        hero.Children.Add(logo);

        var appName = UiKit.Text(AppState.AppTitle, 24, true);
        appName.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(appName);

        var powered = UiKit.Hint(L.F("版本 {0} · 由 WinUI 3 驱动", AppVersion.Display));
        powered.TextWrapping = TextWrapping.NoWrap;
        powered.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(powered);

        var credit = UiKit.Hint(L.T("By Agua123 · 使用 DeepSeek Harness 制作"));
        credit.TextWrapping = TextWrapping.NoWrap;
        credit.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(credit);
        panel.Children.Add(hero);

        var head = UiKit.H3(L.T("关于此版本"));
        head.Margin = new Thickness(0, 4, 0, 2);
        panel.Children.Add(head);
        var note = UiKit.Text(L.T(AboutNoteText), 12, false, UiKit.Muted, true);
        note.LineHeight = 20;
        panel.Children.Add(note);
        return panel;
    }

    private static async Task LoadAboutLogoAsync(Image image, string path)
    {
        try
        {
            var src = await MediaUtil.LoadImageAsync(path);
            if (src != null) image.Source = src;
        }
        catch { }
    }

    private StackPanel BuildOpenSourceContent()
    {
        var panel = new StackPanel { Spacing = 10 };
        void Entry(string name, string desc)
        {
            var sp = new StackPanel { Spacing = 2 };
            sp.Children.Add(UiKit.Text(name, 13, true));
            sp.Children.Add(UiKit.Hint(desc));
            panel.Children.Add(sp);
        }
        Entry("Windows App SDK / WinUI 3", L.T("用于构建桌面界面的界面框架。"));
        Entry(".NET 10", L.T("应用运行时与基础类库。"));
        Entry("Microsoft.Windows.SDK.BuildTools", L.T("构建 Windows 应用所需的工具集。"));
        Entry("FFmpeg", L.T("用于 VP9 WebM 视频编码与视频帧提取；优先使用系统中已安装的 FFmpeg，未找到时会从 GitHub 下载静态构建并保存到程序安装目录的 ffmpeg 文件夹。"));
        panel.Children.Add(UiKit.Hint(L.T("各项目的完整许可条款与源码请见其官方网站。")));
        return panel;
    }

    /// <summary>本机没有 FFmpeg 时在后台从 GitHub 下载到程序安装目录，并用状态栏提示进度。</summary>
    private void EnsureFfmpegInBackground()
    {
        if (FfmpegService.HasFfmpeg) return;
        void Report(string text) => DispatcherQueue.TryEnqueue(() => SetStatus(text));
        Report(L.T("未找到 FFmpeg，正在从 GitHub 下载…"));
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
            if (ok) Report(L.T("FFmpeg 已下载并启用。"));
            else Report(L.F("FFmpeg 下载失败：{0}", error));
        });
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

        switch (_page)
        {
            case ShellPage.Editor:
                ShowEditor();
                SetStatus(L.T("已切换界面语言。"));
                break;
            case ShellPage.Export:
                ShowExport();
                SetStatus(L.T("已切换界面语言。"));
                break;
            case ShellPage.Setup:
                ShowSetup();
                SetStatus(L.T("已切换界面语言。"));
                break;
            default:
                ShowStart();
                break;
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
        if (_titleBar != null)
        {
            _titleBar.Title = title;
            string tip = L.T("游戏目录：") + (string.IsNullOrWhiteSpace(GameDir) ? L.T("（未设置）") : GameDir) +
                          "\n" + (p == null
                              ? L.T("当前没有打开的工程")
                              : L.T("当前工程：") + p.Name + "  ·  " + p.VehicleName + "（" + p.VehicleId + "） / " + (p.VariantLabel ?? ""));
            UiKit.Tip(_titleBar, tip);
        }
        try { Title = title; } catch { }
        UpdateNavEnabled();
    }

    // ---------- navigation ----------

    public void ShowStart()
    {
        SaveQuietly();
        RefreshHeader();
        ShowWorkspace(ShellPage.Start, new StartPanel(this));
        SetStatus(L.T("就绪。"));
    }

    public void ShowSetup()
    {
        if (!SaveQuietly()) return;
        RefreshHeader();
        ShowWorkspace(ShellPage.Setup, new SetupPanel(this));
    }

    public void ShowEditor()
    {
        if (AppState.Project == null) return;
        RefreshHeader();
        ShowWorkspace(ShellPage.Editor, new EditorPanel(this));
    }

    public void ShowExport()
    {
        if (AppState.Project == null) return;
        RefreshHeader();
        ShowWorkspace(ShellPage.Export, new ExportPanel(this));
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

    // ---------- auto update ----------

    private void StartAutoUpdateCheck()
    {
        if (!AppState.Config.AutoCheckUpdates) return;
        _ = AutoCheckForUpdatesAsync();
    }

    private async Task AutoCheckForUpdatesAsync()
    {
        try { await Task.Delay(2500, _updateCts.Token); }
        catch (OperationCanceledException) { return; }
        if (_windowClosed || !AppState.Config.AutoCheckUpdates) return;
        await RunUpdateFlowAsync(false);
    }

    private async Task CheckForUpdatesManuallyAsync()
    {
        for (int i = 0; i < 50 && _dialogOpen; i++)
        {
            try { await Task.Delay(50, _updateCts.Token); }
            catch { return; }
        }
        if (_windowClosed) return;
        await RunUpdateFlowAsync(true);
    }

    private async Task RunUpdateFlowAsync(bool manual)
    {
        if (_updateInstallScheduled) return;
        if (_updateFlowRunning)
        {
            if (manual) SetStatus(L.T("正在检查更新…"));
            return;
        }
        _updateFlowRunning = true;
        try
        {
            if (manual) SetStatus(L.T("正在检查更新…"));
            var info = await UpdateService.CheckForUpdateAsync(_updateCts.Token);
            if (!info.UpdateAvailable)
            {
                if (manual)
                {
                    SetStatus(L.T("已是最新版本。"));
                    UiKit.ShowInfo(this, L.T("检查更新"), L.T("已是最新版本。"));
                }
                return;
            }
            if (manual) SetStatus(L.F("发现新版本 {0}，正在后台下载更新…", info.Version));
            string installerPath = await UpdateService.DownloadUpdateAsync(info, null, _updateCts.Token);
            if (_windowClosed || _updateInstallScheduled) return;
            await ShowUpdateReadyDialogAsync(info, installerPath);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (manual) UiKit.ShowError(this, L.T("检查更新失败"), ex.Message);
        }
        finally
        {
            _updateFlowRunning = false;
        }
    }

    private async Task ShowUpdateReadyDialogAsync(UpdateCheckResult info, string installerPath)
    {
        if (_windowClosed || _updateInstallScheduled || _root.XamlRoot == null) return;

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(UiKit.Text(L.F("新版本 {0} 已下载完成。", info.Version), 15, true, wrap: true));
        content.Children.Add(UiKit.Text(L.T("现在重启更新，或关闭程序后更新。"), 13, false, UiKit.Muted, true));
        if (!string.IsNullOrWhiteSpace(info.Notes))
        {
            var notesTitle = UiKit.Text(L.T("更新内容"), 13, true);
            notesTitle.Margin = new Thickness(0, 6, 0, 0);
            content.Children.Add(notesTitle);
            var notes = UiKit.Text(info.Notes.Trim(), 12, false, UiKit.Muted, true);
            notes.IsTextSelectionEnabled = true;
            content.Children.Add(new Border
            {
                Background = UiKit.LayerBg,
                BorderBrush = UiKit.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                Child = notes,
            });
        }
        var body = new ScrollViewer
        {
            MaxHeight = 430,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = content,
        };
        var dlg = new ContentDialog
        {
            Title = L.T("软件更新"),
            Content = body,
            PrimaryButtonText = L.T("现在重启更新"),
            SecondaryButtonText = L.T("关闭程序后更新"),
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = UiKit.CurrentTheme,
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        try { dlg.Resources["ContentDialogMaxWidth"] = 560.0; } catch { }

        ContentDialogResult result = ContentDialogResult.None;
        bool shown = false;
        for (int attempt = 0; attempt < 600 && !_windowClosed && !_updateInstallScheduled; attempt++)
        {
            try
            {
                result = await dlg.ShowAsync();
                shown = true;
                break;
            }
            catch
            {
                try { await Task.Delay(500, _updateCts.Token); }
                catch { return; }
            }
        }
        if (!shown || _windowClosed || _updateInstallScheduled) return;
        if (result != ContentDialogResult.Primary && result != ContentDialogResult.Secondary) return;

        bool restart = result == ContentDialogResult.Primary;
        if (!UpdateService.ScheduleInstall(installerPath, restart, out string error))
        {
            UiKit.ShowError(this, L.T("无法启动更新安装程序"), error);
            return;
        }
        _updateInstallScheduled = true;
        if (restart)
        {
            Close();
        }
        else
        {
            SetStatus(L.T("更新将在关闭程序后安装。"));
        }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (_exportInProgress)
        {
            e.Cancel = true;
            return;
        }
        try
        {
            if (AppState.Config.WindowRemember) SaveWindowPlacement();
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

    /// <summary>保存当前正常状态（非最大化/最小化）的窗口大小与位置，供“恢复上次窗口大小与位置”使用。</summary>
    private void SaveWindowPlacement()
    {
        try
        {
            if (AppWindow.Presenter is OverlappedPresenter op && op.State != OverlappedPresenterState.Restored) return;
            SizeInt32 size = AppWindow.Size;
            PointInt32 pos = AppWindow.Position;
            if (size.Width <= 0 || size.Height <= 0) return;
            AppState.Config.WindowX = pos.X;
            AppState.Config.WindowY = pos.Y;
            AppState.Config.WindowWidth = size.Width;
            AppState.Config.WindowHeight = size.Height;
        }
        catch { }
    }
}
