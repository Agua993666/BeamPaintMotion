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

    private enum ShellPage { Start, Setup, Editor, Export }

    private readonly ContentControl _simpleContent = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    private readonly Border _simpleFrame;
    private readonly Grid _bodyHost = new();
    private Grid _workspaceHost;
    private Border _pane;
    private Grid _paneHeader;
    private StackPanel _paneItems;
    private StackPanel _paneInfo;
    private Button _btnPaneBack;
    private Button _btnPaneToggle;
    private Button _navEditorBtn;
    private Button _navExportBtn;
    private StackPanel _navEditorContent;
    private StackPanel _navExportContent;
    private TextBlock _navEditorLabel;
    private TextBlock _navExportLabel;
    private Border _navEditorBar;
    private Border _navExportBar;
    private ContentControl _workspaceContent;
    private TextBlock _paneTitle;
    private TextBlock _paneVehicle;
    private bool _paneCollapsed;
    private ShellPage _page = ShellPage.Start;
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
        _btnSettings.Click += (_, __) => ShowSettingsDialog();
        Grid.SetColumn(_btnSettings, 1);
        titleRow.Children.Add(_btnSettings);

        Grid.SetRow(titleRow, 0);
        _root.Children.Add(titleRow);

        // ---- content host: simple pages (home/setup) are padded; the editor workspace
        // uses a self-drawn Fluent-style pane on the left with project info + back-home at its top ----
        _simpleFrame = new Border
        {
            Padding = new Thickness(24, 4, 24, 8),
            Child = _simpleContent,
        };
        _bodyHost.Children.Add(_simpleFrame);
        Grid.SetRow(_bodyHost, 1);
        _root.Children.Add(_bodyHost);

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
        UpdateWorkspaceTexts();
        RefreshHeader();
    }

    // ---------- editor workspace (custom Fluent-style left pane) ----------

    private void EnsureWorkspace()
    {
        if (_pane != null) return;

        _btnPaneBack = new Button
        {
            Content = new FontIcon { Glyph = "\uE76B", FontSize = 16 },
            Width = 36,
            Height = 36,
            Padding = new Thickness(0),
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiKit.Tip(_btnPaneBack, L.T("返回首页"));
        AutomationProperties.SetName(_btnPaneBack, L.T("返回首页"));
        _btnPaneBack.Click += (_, __) => ShowStart();

        _paneTitle = UiKit.Text("", 14, true);
        _paneTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        _paneTitle.MaxLines = 1;
        _paneVehicle = UiKit.Text("", 11, false, UiKit.Muted);
        _paneVehicle.TextTrimming = TextTrimming.CharacterEllipsis;
        _paneVehicle.MaxLines = 1;
        var vehicleTag = new Border
        {
            Background = UiKit.Brush("#F0F0F0"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _paneVehicle,
        };
        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(_paneTitle);
        info.Children.Add(vehicleTag);
        _paneInfo = info;

        _paneHeader = new Grid { ColumnSpacing = 6, Padding = new Thickness(8, 10, 8, 10) };
        _paneHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _paneHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _paneHeader.Children.Add(_btnPaneBack);
        Grid.SetColumn(info, 1);
        _paneHeader.Children.Add(info);

        _navEditorBtn = MakePaneNavButton(out _navEditorContent, out _navEditorLabel, out _navEditorBar, "\uE70F", "编辑界面");
        _navExportBtn = MakePaneNavButton(out _navExportContent, out _navExportLabel, out _navExportBar, "\uE72D", "导出");
        _navEditorBtn.Click += (_, __) => { if (_page != ShellPage.Editor) ShowEditor(); };
        _navExportBtn.Click += (_, __) => { if (_page != ShellPage.Export) ShowExport(); };

        _paneItems = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Top };
        _paneItems.Children.Add(_navEditorBtn);
        _paneItems.Children.Add(_navExportBtn);

        _btnPaneToggle = new Button
        {
            Content = new FontIcon { Glyph = "\uE700", FontSize = 16 },
            Width = 36,
            Height = 36,
            Padding = new Thickness(0),
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _btnPaneToggle.Click += (_, __) => SetPaneCollapsed(!_paneCollapsed, true);

        var paneGrid = new Grid();
        paneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        paneGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        paneGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        paneGrid.Children.Add(_paneHeader);
        Grid.SetRow(_paneItems, 1);
        paneGrid.Children.Add(_paneItems);
        Grid.SetRow(_btnPaneToggle, 2);
        paneGrid.Children.Add(_btnPaneToggle);

        _pane = new Border
        {
            Background = UiKit.White,
            BorderBrush = UiKit.Line,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = paneGrid,
        };

        _workspaceContent = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        var contentBorder = new Border
        {
            Padding = new Thickness(16, 4, 16, 8),
            Child = _workspaceContent,
        };

        _workspaceHost = new Grid();
        _workspaceHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _workspaceHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _workspaceHost.Children.Add(_pane);
        Grid.SetColumn(contentBorder, 1);
        _workspaceHost.Children.Add(contentBorder);

        UpdateWorkspaceTexts();
        SetPaneCollapsed(AppState.Config.NavPaneCollapsed, false);
        UpdateNavSelection();
    }

    private Button MakePaneNavButton(out StackPanel content, out TextBlock label, out Border bar, string glyph, string text)
    {
        bar = new Border
        {
            Width = 3,
            Height = 16,
            CornerRadius = new CornerRadius(2),
            Background = UiKit.Accent,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        label = UiKit.Text(text, 13);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.MaxLines = 1;
        label.VerticalAlignment = VerticalAlignment.Center;
        var icon = new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
        content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(11, 0, 0, 0),
            Children =
            {
                icon,
                label,
            },
        };
        var grid = new Grid();
        grid.Children.Add(bar);
        grid.Children.Add(content);
        var btn = new Button
        {
            Content = grid,
            Height = 40,
            Padding = new Thickness(0),
            Background = UiKit.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(8, 0, 8, 0),
        };
        btn.Resources["ButtonBackgroundPointerOver"] = UiKit.Brush("#EFEFEF");
        btn.Resources["ButtonBackgroundPressed"] = UiKit.Brush("#E5E5E5");
        btn.Resources["ButtonBackground"] = UiKit.Transparent;
        AutomationProperties.SetName(btn, text);
        return btn;
    }

    private void SetPaneCollapsed(bool collapsed, bool save)
    {
        _paneCollapsed = collapsed;
        if (_pane != null) _pane.Width = collapsed ? 48 : 260;
        if (_paneInfo != null) _paneInfo.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        if (_btnPaneBack != null)
        {
            if (collapsed)
            {
                Grid.SetColumnSpan(_btnPaneBack, 2);
                _btnPaneBack.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                Grid.SetColumnSpan(_btnPaneBack, 1);
                _btnPaneBack.HorizontalAlignment = HorizontalAlignment.Left;
            }
        }
        foreach (var (label, content) in new[] { (_navEditorLabel, _navEditorContent), (_navExportLabel, _navExportContent) })
        {
            if (label != null) label.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            if (content != null)
            {
                content.Spacing = collapsed ? 0 : 12;
                content.Padding = collapsed ? new Thickness(0) : new Thickness(11, 0, 0, 0);
                content.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            }
        }
        if (_btnPaneToggle != null)
        {
            _btnPaneToggle.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            _btnPaneToggle.Margin = new Thickness(collapsed ? 0 : 8, 0, 0, collapsed ? 10 : 8);
        }
        UpdatePaneToggleText();
        if (!save) return;
        if (AppState.Config.NavPaneCollapsed == collapsed) return;
        AppState.Config.NavPaneCollapsed = collapsed;
        ConfigService.Save(AppState.Config);
    }

    private void UpdatePaneToggleText()
    {
        if (_btnPaneToggle == null) return;
        string text = _paneCollapsed ? L.T("展开侧栏") : L.T("折叠侧栏");
        UiKit.Tip(_btnPaneToggle, text);
        AutomationProperties.SetName(_btnPaneToggle, text);
    }

    private void UpdateNavSelection()
    {
        if (_pane == null) return;
        bool editor = _page == ShellPage.Editor;
        if (_navEditorBtn != null) _navEditorBtn.Background = editor ? UiKit.Brush("#F3F3F3") : UiKit.Transparent;
        if (_navExportBtn != null) _navExportBtn.Background = editor ? UiKit.Transparent : UiKit.Brush("#F3F3F3");
        if (_navEditorBar != null) _navEditorBar.Visibility = editor ? Visibility.Visible : Visibility.Collapsed;
        if (_navExportBar != null) _navExportBar.Visibility = editor ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateWorkspaceTexts()
    {
        if (_pane == null) return;
        if (_navEditorLabel != null) _navEditorLabel.Text = L.T("编辑界面");
        if (_navExportLabel != null) _navExportLabel.Text = L.T("导出");
        if (_navEditorBtn != null)
        {
            AutomationProperties.SetName(_navEditorBtn, L.T("编辑界面"));
            UiKit.Tip(_navEditorBtn, L.T("编辑界面"));
        }
        if (_navExportBtn != null)
        {
            AutomationProperties.SetName(_navExportBtn, L.T("导出"));
            UiKit.Tip(_navExportBtn, L.T("导出"));
        }
        if (_btnPaneBack != null)
        {
            UiKit.Tip(_btnPaneBack, L.T("返回首页"));
            AutomationProperties.SetName(_btnPaneBack, L.T("返回首页"));
        }
        UpdatePaneToggleText();
        UpdatePaneHeader();
    }

    private void UpdatePaneHeader()
    {
        if (_paneTitle == null) return;
        var p = AppState.Project;
        _paneTitle.Text = p == null ? L.T("当前没有打开的工程") : p.Name;
        UiKit.Tip(_paneTitle, _paneTitle.Text);
        if (p == null)
        {
            _paneVehicle.Text = "";
            return;
        }
        string variant = string.IsNullOrWhiteSpace(p.VariantLabel) ? "" : " · " + p.VariantLabel;
        _paneVehicle.Text = p.VehicleName + variant;
        UiKit.Tip(_paneVehicle, p.VehicleName + "（" + p.VehicleId + "）" + variant);
    }

    private void ShowSimple(UIElement panel)
    {
        if (_bodyHost.Children.Count != 1 || !ReferenceEquals(_bodyHost.Children[0], _simpleFrame))
        {
            _bodyHost.Children.Clear();
            _bodyHost.Children.Add(_simpleFrame);
        }
        _simpleContent.Content = panel;
    }

    private void ShowWorkspace(ShellPage page, UIElement panel)
    {
        EnsureWorkspace();
        if (_bodyHost.Children.Count != 1 || !ReferenceEquals(_bodyHost.Children[0], _workspaceHost))
        {
            _bodyHost.Children.Clear();
            _bodyHost.Children.Add(_workspaceHost);
        }
        _page = page;
        _workspaceContent.Content = panel;
        UpdateNavSelection();
        UpdatePaneHeader();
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

    // ---------- settings dialog ----------

    private async void ShowSettingsDialog()
    {
        if (_dialogOpen) return;

        string page = "path";
        ContentDialog dlg = null;
        StackPanel pagePanel = null;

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

        void BuildPage()
        {
            if (pagePanel == null) return;
            pagePanel.Children.Clear();
            if (page == "path")
            {
                AddHeader(L.T("路径调整"));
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
                var pick = UiKit.Btn(L.T("选择游戏目录…"), false, () =>
                {
                    if (PickAndApplyGameDir()) BuildPage();
                });
                pick.HorizontalAlignment = HorizontalAlignment.Left;
                pagePanel.Children.Add(pick);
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
                AddHeader(L.T("主题"));
                AddParagraph(L.T("主题切换将在后续版本提供。"));
                pagePanel.Children.Add(new RadioButton { Content = L.T("浅色（当前）"), GroupName = "bapsTheme", IsChecked = true });
                pagePanel.Children.Add(new RadioButton { Content = L.T("深色（即将推出）"), GroupName = "bapsTheme", IsEnabled = false });
            }
            else if (page == "shortcuts")
            {
                pagePanel.Children.Add(BuildShortcutsContent());
            }
            else if (page == "opensource")
            {
                AddHeader(L.T("使用的开源项目"));
                pagePanel.Children.Add(BuildOpenSourceContent());
            }
            else
            {
                pagePanel.Children.Add(BuildAboutContent());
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
            AddItem("path", L.T("路径调整"), Symbol.Folder);
            AddItem("lang", L.T("语言"), Symbol.Globe);
            AddItem("theme", L.T("主题"), Symbol.Repair);
            AddItem("shortcuts", L.T("快捷键设置…"), Symbol.Help);
            AddItem("opensource", L.T("使用的开源项目"), Symbol.Document);
            AddItem("about", L.T("关于"), Symbol.Message);

            pagePanel = new StackPanel { Spacing = 10 };
            BuildPage();

            list.SelectionChanged += (_, __) =>
            {
                if (pagePanel == null) return;
                if (list.SelectedItem is ListViewItem li && li.Tag is string key)
                {
                    page = key;
                    BuildPage();
                }
            };
            if (selectRow != null) list.SelectedItem = selectRow;

            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(20, 0, 8, 0),
                Content = pagePanel,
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

        void RebuildDialogTexts()
        {
            if (dlg == null) return;
            dlg.Title = L.T("设置");
            dlg.CloseButtonText = L.T("关闭");
            dlg.Content = BuildRoot();
        }

        dlg = new ContentDialog
        {
            Title = L.T("设置"),
            Content = BuildRoot(),
            CloseButtonText = L.T("关闭"),
            DefaultButton = ContentDialogButton.Close,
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
        finally { _dialogOpen = false; }
    }

    private bool PickAndApplyGameDir()
    {
        string initial = AppState.Config.GameDir ?? "";
        var folder = DialogUtil.PickFolder(this, L.T("选择 BeamNG.drive 安装目录"), initial);
        if (string.IsNullOrWhiteSpace(folder)) return false;
        var lookup = SteamLocator.ValidateManual(folder);
        if (!lookup.Ok)
        {
            UiKit.ShowError(this, L.T("目录校验失败"), lookup.Error);
            return false;
        }
        App.SaveLookup(lookup);
        RefreshHeader();
        if (_page == ShellPage.Setup) _simpleContent.Content = new SetupPanel(this);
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
            XamlRoot = _root.XamlRoot,
            Style = UiKit.AppStyle("DefaultContentDialogStyle"),
        };
        _dialogOpen = true;
        try { await dlg.ShowAsync(); }
        catch { }
        finally { _dialogOpen = false; }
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
            L.T("按住 Shift 拖动右下角手柄：按原比例缩放图层"),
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
        "• 快捷键：Ctrl+S 保存，Ctrl+Z 撤销，Ctrl+Y 或 Ctrl+Shift+Z 重做，Ctrl+D 复制图层，Delete 删除选中图层，Ctrl+E 导出并打包，Ctrl+↑/Ctrl+↓ 调整图层顺序，空格 播放/暂停，Ctrl+←/Ctrl+→ 上一帧/下一帧，Ctrl+0 适应窗口，Ctrl+1 缩放 100%；点击画布后可用方向键微调图层位置、Home/End 跳到时间轴开头/结尾、按住 Shift 拖动右下角手柄按原比例缩放。完整列表按 F1 或“快捷键…”。";

    private StackPanel BuildAboutContent()
    {
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(UiKit.H3("BeamAnimationPaintStudio 0.1.0"));
        var head = UiKit.H3(L.T("关于此版本"));
        head.Margin = new Thickness(0, 8, 0, 2);
        panel.Children.Add(head);
        var note = UiKit.Text(L.T(AboutNoteText), 12, false, UiKit.Muted, true);
        note.LineHeight = 20;
        panel.Children.Add(note);
        return panel;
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
        Entry("FFmpeg", L.T("用于 VP9 WebM 视频编码与视频帧提取；由系统中已安装的 FFmpeg 提供，本软件不随附。"));
        panel.Children.Add(UiKit.Hint(L.T("各项目的完整许可条款与源码请见其官方网站。")));
        return panel;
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
        UpdatePaneHeader();
    }

    // ---------- navigation ----------

    public void ShowStart()
    {
        SaveQuietly();
        RefreshHeader();
        _page = ShellPage.Start;
        ShowSimple(new StartPanel(this));
        SetStatus(L.T("就绪。"));
    }

    public void ShowSetup()
    {
        if (!SaveQuietly()) return;
        RefreshHeader();
        _page = ShellPage.Setup;
        ShowSimple(new SetupPanel(this));
    }

    public void ShowEditor()
    {
        RefreshHeader();
        ShowWorkspace(ShellPage.Editor, new EditorPanel(this));
    }

    public void ShowExport()
    {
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
