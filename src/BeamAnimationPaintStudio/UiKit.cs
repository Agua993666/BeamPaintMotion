using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using WinRT.Interop;

namespace Baps;

/// <summary>Fluent Design 主题与控件工厂。颜色优先取 WinUI 主题资源，取不到时回退到浅色 Fluent 色值。</summary>
public static class UiKit
{
    public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
    public static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

    private static Color SystemAccent()
    {
        // 使用 Fluent 浅色主题的默认强调色（系统可能把强调色设为黑色，浅色界面下不美观）。
        return Color.FromArgb(255, 0x00, 0x5F, 0xB8);
    }

    private static Color Darken(Color c, double factor)
    {
        return Color.FromArgb(c.A,
            (byte)Math.Max(0, Math.Round(c.R * factor)),
            (byte)Math.Max(0, Math.Round(c.G * factor)),
            (byte)Math.Max(0, Math.Round(c.B * factor)));
    }

    // 界面固定为浅色 Fluent 主题：使用明确的浅色色值，避免跟随系统深色主题导致文字不可见。
    private static readonly Color AccentColor = SystemAccent();

    public static readonly Brush Ink = new SolidColorBrush(Color.FromArgb(0xE4, 0, 0, 0));
    public static readonly Brush Muted = new SolidColorBrush(Color.FromArgb(0x9E, 0, 0, 0));
    public static readonly Brush Accent = new SolidColorBrush(AccentColor);
    public static readonly Brush AccentDark = new SolidColorBrush(Darken(AccentColor, 0.85));
    public static readonly Brush Line = new SolidColorBrush(Color.FromArgb(0x1A, 0, 0, 0));
    public static readonly Brush ControlLine = new SolidColorBrush(Color.FromArgb(0x1F, 0, 0, 0));
    public static readonly Brush PanelBg = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255));
    public static readonly Brush CardBg = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255));
    public static readonly Brush LayerBg = new SolidColorBrush(Color.FromArgb(255, 0xFA, 0xFA, 0xFA));
    public static readonly Brush Green = new SolidColorBrush(Color.FromArgb(255, 0x0F, 0x7B, 0x0F));
    public static readonly Brush Red = new SolidColorBrush(Color.FromArgb(255, 0xC4, 0x2B, 0x1C));
    public static readonly Brush Amber = new SolidColorBrush(Color.FromArgb(255, 0x9D, 0x5D, 0x00));
    public static readonly Brush White = new SolidColorBrush(Colors.White);
    public static readonly Brush Transparent = new SolidColorBrush(Colors.Transparent);

    public static SolidColorBrush Brush(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return new SolidColorBrush(Colors.Black);
        string s = hex.Trim().TrimStart('#');
        byte r = 0, g = 0, b = 0;
        if (s.Length >= 6)
        {
            r = Convert.ToByte(s.Substring(0, 2), 16);
            g = Convert.ToByte(s.Substring(2, 2), 16);
            b = Convert.ToByte(s.Substring(4, 2), 16);
        }
        return new SolidColorBrush(Color.FromArgb(255, r, g, b));
    }

    public static SolidColorBrush Copy(SolidColorBrush b) =>
        new SolidColorBrush(b != null ? b.Color : Colors.Black);

    // ---------- window helpers ----------
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public static double GetScale(Window w)
    {
        try
        {
            IntPtr hwnd = WindowNative.GetWindowHandle(w);
            uint dpi = GetDpiForWindow(hwnd);
            if (dpi > 0) return dpi / 96.0;
        }
        catch { }
        return 1.0;
    }

    /// <summary>窗口外观：浅色 Fluent 主题 + 纯白背景；标题栏留白并与白色界面一致。</summary>
    public static void StyleWindow(Window w, string title)
    {
        w.Title = title;
        try { w.SystemBackdrop = null; } catch { }
        try
        {
            var tb = w.AppWindow.TitleBar;
            tb.PreferredTheme = TitleBarTheme.Light;
            tb.BackgroundColor = Color.FromArgb(255, 255, 255, 255);
            tb.ForegroundColor = Color.FromArgb(0xE4, 0, 0, 0);
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = Color.FromArgb(0xE4, 0, 0, 0);
            tb.ButtonInactiveForegroundColor = Color.FromArgb(0x9E, 0, 0, 0);
            tb.ButtonHoverBackgroundColor = Color.FromArgb(0x0F, 0, 0, 0);
            tb.ButtonPressedBackgroundColor = Color.FromArgb(0x1A, 0, 0, 0);
        }
        catch { }
        if (w.Content is FrameworkElement fe)
        {
            fe.RequestedTheme = ElementTheme.Light;
            if (fe is Control c) c.FontFamily = Font;
        }
    }

    /// <summary>把最小尺寸（DIP）按当前窗口 DPI 换算为物理像素设置到 OverlappedPresenter。</summary>
    public static void ApplyMinSize(Window w, double minWidthDip, double minHeightDip)
    {
        try
        {
            double scale = GetScale(w);
            if (w.AppWindow.Presenter is OverlappedPresenter op)
            {
                op.PreferredMinimumWidth = (int)Math.Round(minWidthDip * scale);
                op.PreferredMinimumHeight = (int)Math.Round(minHeightDip * scale);
            }
        }
        catch { }
    }

    /// <summary>以 DIP 为单位设置窗口大小并按当前 DPI 居中，同时设置最小尺寸。</summary>
    public static void SizeWindow(Window w, double width, double height, double minWidth, double minHeight)
    {
        double scale = GetScale(w);
        ApplyMinSize(w, minWidth, minHeight);
        try
        {
            AppWindow aw = w.AppWindow;
            aw.Resize(new SizeInt32((int)Math.Round(width * scale), (int)Math.Round(height * scale)));
        }
        catch { }
        CenterWindow(w);
    }

    public static void CenterWindow(Window w)
    {
        try
        {
            AppWindow aw = w.AppWindow;
            DisplayArea area = DisplayArea.GetFromWindowId(aw.Id, DisplayAreaFallback.Primary);
            RectInt32 wa = area.WorkArea;
            SizeInt32 sz = aw.Size;
            int x = wa.X + Math.Max(0, (wa.Width - sz.Width) / 2);
            int y = wa.Y + Math.Max(0, (wa.Height - sz.Height) / 2);
            aw.Move(new PointInt32(x, y));
        }
        catch { }
    }

    /// <summary>启动时按主显示器工作区的比例设置窗口大小并居中；小于最小尺寸时取最小尺寸，但不超过工作区。</summary>
    public static void SizeWindowProportional(Window w, double ratio, double minWidthDip, double minHeightDip)
    {
        try
        {
            double scale = GetScale(w);
            ApplyMinSize(w, minWidthDip, minHeightDip);
            AppWindow aw = w.AppWindow;
            DisplayArea area = DisplayArea.GetFromWindowId(aw.Id, DisplayAreaFallback.Primary);
            RectInt32 wa = area.WorkArea;
            int minW = (int)Math.Round(minWidthDip * scale);
            int minH = (int)Math.Round(minHeightDip * scale);
            int width = Math.Clamp((int)Math.Round(wa.Width * ratio), Math.Min(minW, wa.Width), wa.Width);
            int height = Math.Clamp((int)Math.Round(wa.Height * ratio), Math.Min(minH, wa.Height), wa.Height);
            int x = wa.X + Math.Max(0, (wa.Width - width) / 2);
            int y = wa.Y + Math.Max(0, (wa.Height - height) / 2);
            aw.MoveAndResize(new RectInt32(x, y, width, height));
        }
        catch { }
    }

    /// <summary>恢复上次保存的窗口物理像素位置与大小；超出显示器工作区或小于最小尺寸时夹回合法范围。</summary>
    public static bool TryRestoreWindow(Window w, int x, int y, int width, int height, double minWidthDip, double minHeightDip)
    {
        if (width <= 0 || height <= 0) return false;
        try
        {
            double scale = GetScale(w);
            ApplyMinSize(w, minWidthDip, minHeightDip);
            AppWindow aw = w.AppWindow;
            DisplayArea area = DisplayArea.GetFromPoint(new PointInt32(x + width / 2, y + height / 2), DisplayAreaFallback.Nearest);
            RectInt32 wa = area.WorkArea;
            int minW = (int)Math.Round(minWidthDip * scale);
            int minH = (int)Math.Round(minHeightDip * scale);
            int wpx = Math.Clamp(width, Math.Min(minW, wa.Width), wa.Width);
            int hpx = Math.Clamp(height, Math.Min(minH, wa.Height), wa.Height);
            int px = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.X + wa.Width - wpx));
            int py = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Y + wa.Height - hpx));
            aw.MoveAndResize(new RectInt32(px, py, wpx, hpx));
            return true;
        }
        catch { return false; }
    }

    // ---------- inputs ----------
    public static bool CtrlDown => IsDown(VirtualKey.Control);
    public static bool ShiftDown => IsDown(VirtualKey.Shift);
    public static bool AltDown => IsDown(VirtualKey.Menu);

    private static bool IsDown(VirtualKey key)
    {
        try
        {
            CoreVirtualKeyStates state = InputKeyboardSource.GetKeyStateForCurrentThread(key);
            return (state & CoreVirtualKeyStates.Down) != 0;
        }
        catch { return false; }
    }

    // ---------- styles ----------
    public static Style AppStyle(string key)
    {
        try
        {
            if (Application.Current != null)
            {
                var r = Application.Current.Resources;
                object v = r[key];
                if (v is Style s) return s;
            }
        }
        catch { }
        return null;
    }

    // ---------- controls ----------
    public static TextBlock Text(string text, double size = 14, bool bold = false, Brush color = null, bool wrap = false)
    {
        return new TextBlock
        {
            Text = text ?? "",
            FontFamily = Font,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = color ?? Ink,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        };
    }

    public static TextBlock H1(string text)
    {
        var t = Text(text, 28, true);
        t.FontWeight = FontWeights.Bold;
        return t;
    }
    public static TextBlock H2(string text) => Text(text, 18, true);
    public static TextBlock H3(string text) => Text(text, 14, true);
    public static TextBlock Hint(string text) => Text(text, 12, false, Muted, true);

    // ---------- unified page chrome: every page is "big title + content" ----------
    public const double PageTopPadding = 12;
    public const double PageContentSpacing = 14;
    /// <summary>工作区外框的统一内边距：上 4、下 8。</summary>
    public const double WorkspaceTopPadding = 4;
    public const double WorkspaceBottomPadding = 8;
    /// <summary>所有页面统一的左右边距：上边距在版式上是 16 DIP，但 28 号标题的行高会在文字上方多出约 9.7 DIP 的视觉留白（视觉约 25.7 DIP），
    /// 因此左右内边距取 40 DIP，加上字形左侧留白后视觉约 43 DIP，明显大于上边距的视觉留白。</summary>
    public const double PageSidePadding = 40;

    /// <summary>统一页面内容容器：与编辑页一样左对齐并占满工作区，统一上/下留白与块间距。</summary>
    public static StackPanel PageStack(double spacing = PageContentSpacing)
    {
        return new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Spacing = spacing,
            Padding = new Thickness(0, PageTopPadding, 0, 16),
        };
    }

    /// <summary>统一页头：大标题（H1）加可选的小问号帮助图标（悬停显示说明）。</summary>
    public static StackPanel PageHeader(string title, string subtitle = null)
    {
        var header = new StackPanel();
        var h1 = H1(title ?? "");
        if (string.IsNullOrWhiteSpace(subtitle))
        {
            header.Children.Add(h1);
            return header;
        }
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        row.Children.Add(h1);
        row.Children.Add(HelpIcon(subtitle));
        header.Children.Add(row);
        return header;
    }

    public static Button Btn(string text, bool primary = false, Action onClick = null)
    {
        var b = new Button
        {
            Content = text ?? "",
            FontFamily = Font,
            FontSize = 13,
            MinHeight = 32,
        };
        if (primary)
        {
            var style = AppStyle("AccentButtonStyle");
            if (style != null)
            {
                b.Style = style;
            }
            else
            {
                b.Background = Accent;
                b.Foreground = White;
                b.BorderBrush = Accent;
            }
        }
        b.Click += (_, __) => onClick?.Invoke();
        return b;
    }

    /// <summary>Fluent 工具栏按钮：图标 + 文本；默认是透明底（subtle）样式，主按钮使用 AccentButtonStyle。</summary>
    public static Button ToolButton(string label, Symbol icon, Action onClick, string tip = null, bool primary = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        Brush fg = primary ? White : Ink;
        sp.Children.Add(new SymbolIcon(icon) { VerticalAlignment = VerticalAlignment.Center, Foreground = fg });
        sp.Children.Add(new TextBlock
        {
            Text = label ?? "",
            FontFamily = Font,
            FontSize = 13,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var b = new Button
        {
            Content = sp,
            FontFamily = Font,
            FontSize = 13,
            MinHeight = 34,
            Padding = new Thickness(10, 5, 12, 5),
        };
        if (primary)
        {
            var style = AppStyle("AccentButtonStyle");
            if (style != null)
            {
                b.Style = style;
            }
            else
            {
                b.Background = Accent;
                b.Foreground = White;
                b.BorderBrush = Accent;
            }
        }
        else
        {
            // 透明底按钮默认几乎看不出边界；悬停/按下时给出明显的浅色底纹与描边。
            b.Background = Transparent;
            b.BorderThickness = new Thickness(1);
            b.BorderBrush = Transparent;
            b.Padding = new Thickness(9, 4, 11, 4);
            b.Resources["ButtonBackground"] = Transparent;
            b.Resources["ButtonBackgroundPointerOver"] = Brush("#E9F0FA");
            b.Resources["ButtonBackgroundPressed"] = Brush("#CFDEF2");
            b.Resources["ButtonBackgroundDisabled"] = Transparent;
            b.Resources["ButtonBorderBrush"] = Transparent;
            b.Resources["ButtonBorderBrushPointerOver"] = Brush("#B9CCE6");
            b.Resources["ButtonBorderBrushPressed"] = Brush("#98B4DA");
            b.Resources["ButtonBorderBrushDisabled"] = Transparent;
        }
        if (!string.IsNullOrEmpty(tip)) Tip(b, tip);
        // 内容用了显式前景色，系统禁用态不会自动变灰，这里统一用透明度表现禁用外观。
        void ApplyDisabledLook()
        {
            sp.Opacity = b.IsEnabled ? 1 : 0.35;
        }
        b.IsEnabledChanged += (_, __) => ApplyDisabledLook();
        b.Loaded += (_, __) => ApplyDisabledLook();
        ApplyDisabledLook();
        b.Click += (_, __) => onClick?.Invoke();
        return b;
    }

    public static Button IconButton(Symbol symbol, string tip, Action onClick)
    {
        var b = new Button
        {
            Content = new SymbolIcon(symbol) { Symbol = symbol },
            MinHeight = 32,
            MinWidth = 36,
            Padding = new Thickness(8, 4, 8, 4),
        };
        if (!string.IsNullOrEmpty(tip)) Tip(b, tip);
        b.Click += (_, __) => onClick?.Invoke();
        return b;
    }

    public static TextBox Input(string text = "", double width = double.NaN)
    {
        var t = new TextBox
        {
            Text = text ?? "",
            FontFamily = Font,
            FontSize = 13,
            MinHeight = 32,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (!double.IsNaN(width) && width > 0) t.Width = width;
        return t;
    }

    private static void CollapseClearButton(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is FrameworkElement fe && (fe.Name == "DeleteButton" || fe.Name == "ClearButton"))
            {
                fe.Visibility = Visibility.Collapsed;
                continue;
            }
            CollapseClearButton(c);
        }
    }

    // WinUI NumberBox 风格：输入框获得焦点时右侧出现上下箭头，点击按步长微调数值。
    public static Grid Numeric(TextBox input, double step, Action onStep = null)
    {
        var root = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(input, 0);
        root.Children.Add(input);

        Button Arrow(string glyph, double delta)
        {
            var b = new Button
            {
                Width = 20,
                Height = 11,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Colors.Transparent),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                IsTabStop = false,
            };
            b.Content = new FontIcon { Glyph = glyph, FontSize = 8, Foreground = Muted };
            b.Click += (_, __) =>
            {
                string s = (input.Text ?? "").Trim();
                double v;
                if (!(double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ||
                      double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out v))) return;
                v += delta;
                if (Math.Abs(v) < 1e-9) v = 0;
                input.Text = v.ToString("0.####", CultureInfo.InvariantCulture);
                onStep?.Invoke();
                input.Focus(FocusState.Programmatic);
            };
            return b;
        }

        var stack = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        stack.Children.Add(Arrow("\uE70E", step));
        stack.Children.Add(Arrow("\uE70D", -step));

        var frame = new Border
        {
            BorderBrush = ControlLine,
            BorderThickness = new Thickness(1, 0, 0, 0),
            Background = CardBg,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 2, 2, 2),
            Visibility = Visibility.Collapsed,
            Child = stack,
        };
        bool pointerInFrame = false;
        bool arrowsShown = false;
        input.Loaded += (_, __) => CollapseClearButton(input);
        void ShowArrows(bool on)
        {
            if (on == arrowsShown) return;
            arrowsShown = on;
            frame.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        frame.PointerEntered += (_, __) => pointerInFrame = true;
        frame.PointerExited += (_, __) =>
        {
            pointerInFrame = false;
            if (input.FocusState == FocusState.Unfocused) ShowArrows(false);
        };
        Grid.SetColumn(frame, 1);
        root.Children.Add(frame);

        input.GotFocus += (_, __) =>
        {
            CollapseClearButton(input);
            input.DispatcherQueue?.TryEnqueue(() => CollapseClearButton(input));
            ShowArrows(true);
        };
        input.TextChanged += (_, __) => CollapseClearButton(input);
        input.LostFocus += (_, __) =>
        {
            if (input.FocusState != FocusState.Unfocused) return;
            if (pointerInFrame) return;
            ShowArrows(false);
        };
        return root;
    }

    public static ComboBox Combo(double width = double.NaN)
    {
        var c = new ComboBox
        {
            MinHeight = 32,
            FontFamily = Font,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (!double.IsNaN(width) && width > 0) c.Width = width;
        return c;
    }

    public static Border Card(UIElement child, double pad = 16, double cornerRadius = 8)
    {
        return new Border
        {
            Background = CardBg,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(cornerRadius),
            Padding = new Thickness(pad),
            Child = child,
        };
    }

    public static Border Divider(double top = 4, double bottom = 4)
    {
        return new Border
        {
            Height = 1,
            Background = Line,
            Margin = new Thickness(0, top, 0, bottom),
        };
    }

    public static StackPanel VStack(params UIElement[] children)
    {
        var sp = new StackPanel { Orientation = Orientation.Vertical };
        foreach (var c in children) if (c != null) sp.Children.Add(c);
        return sp;
    }

    public static StackPanel HStack(double spacing, params UIElement[] children)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) if (c != null) sp.Children.Add(c);
        return sp;
    }

    public static StackPanel HStack(params UIElement[] children) => HStack(8, children);

    public static Grid FormRow(string label, UIElement control, double labelWidth = 118, bool stretch = false, double labelSize = 13, UIElement labelExtra = null)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (labelExtra != null)
        {
            var lblRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            lblRow.Children.Add(Text(label, labelSize));
            lblRow.Children.Add(labelExtra);
            Grid.SetColumn(lblRow, 0);
            g.Children.Add(lblRow);
        }
        else
        {
            var lbl = Text(label, labelSize);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);
        }
        control.SetValue(Grid.ColumnProperty, 1);
        if (control is FrameworkElement fe)
            fe.HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        g.Children.Add(control);
        return g;
    }

    /// <summary>小问号帮助图标（悬停显示说明）。</summary>
    public static Border HelpIcon(string tip)
    {
        var icon = new FontIcon
        {
            Glyph = "\uE897",
            FontSize = 12,
            Foreground = Muted,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var b = new Border
        {
            Background = Transparent,
            Width = 16,
            Height = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon,
        };
        Tip(b, tip);
        return b;
    }

    public static void Tip(DependencyObject el, object tip)
    {
        if (el == null) return;
        ToolTipService.SetToolTip(el, tip);
    }

    // ---------- scrolling helpers ----------
    public static void ScrollToEnd(TextBox tb)
    {
        try
        {
            if (tb == null) return;
            var sv = FindChild<ScrollViewer>(tb);
            if (sv != null) sv.ChangeView(null, sv.ScrollableHeight, null, true);
        }
        catch { }
    }

    public static T FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent == null) return null;
        int n = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(parent, i);
            if (c is T t) return t;
            var r = FindChild<T>(c);
            if (r != null) return r;
        }
        return null;
    }

    // ---------- message boxes ----------
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private static IntPtr HwndOf(Window owner)
    {
        try
        {
            if (owner != null) return WindowNative.GetWindowHandle(owner);
            if (App.MainWindowInstance != null) return WindowNative.GetWindowHandle(App.MainWindowInstance);
        }
        catch { }
        return IntPtr.Zero;
    }

    public static void ShowError(Window owner, string title, string message)
    {
        MessageBoxW(HwndOf(owner), message ?? "", title ?? "", 0x10 /* MB_ICONERROR */ | 0x10000 /* MB_SETFOREGROUND */);
    }

    public static void ShowInfo(Window owner, string title, string message)
    {
        MessageBoxW(HwndOf(owner), message ?? "", title ?? "", 0x40 /* MB_ICONINFORMATION */ | 0x10000);
    }
}

/// <summary>极简的水平换行面板（WinUI 没有 WPF 的 WrapPanel）。</summary>
public class WrapPanel : Panel
{
    public double ItemSpacing { get; set; } = 0;
    public double LineSpacing { get; set; } = 0;

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        double maxWidth = double.IsInfinity(availableSize.Width) ? 100000 : availableSize.Width;
        double x = 0, y = 0, lineH = 0, maxX = 0;
        foreach (UIElement child in Children)
        {
            child.Measure(new Windows.Foundation.Size(maxWidth, double.PositiveInfinity));
            double cw = child.DesiredSize.Width;
            double ch = child.DesiredSize.Height;
            if (x > 0 && x + cw > maxWidth)
            {
                y += lineH + LineSpacing;
                x = 0;
                lineH = 0;
            }
            x += cw + ItemSpacing;
            maxX = Math.Max(maxX, x);
            lineH = Math.Max(lineH, ch);
        }
        if (x > 0) maxX -= ItemSpacing;
        return new Windows.Foundation.Size(Math.Max(0, maxX), y + lineH);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        double maxWidth = finalSize.Width;
        double x = 0, y = 0, lineH = 0;
        foreach (UIElement child in Children)
        {
            double cw = child.DesiredSize.Width;
            double ch = child.DesiredSize.Height;
            if (x > 0 && x + cw > maxWidth)
            {
                y += lineH + LineSpacing;
                x = 0;
                lineH = 0;
            }
            child.Arrange(new Windows.Foundation.Rect(x, y, cw, ch));
            x += cw + ItemSpacing;
            lineH = Math.Max(lineH, ch);
        }
        return finalSize;
    }
}
