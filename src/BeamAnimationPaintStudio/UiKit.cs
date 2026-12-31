using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using WinRT.Interop;

namespace Baps;

/// <summary>Fluent Design 主题与控件工厂。支持浅色 / 深色两套 Fluent 色值；色板是可变的 SolidColorBrush 实例，
/// 切换主题时原地改色，所有引用这些笔刷的界面元素会同步更新。</summary>
public static class UiKit
{
    public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI");
    public static readonly FontFamily MonoFont = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI");

    private static bool _dark;
    private static bool _themeApplied;
    private static bool? _micaSupported;

    /// <summary>当前系统是否支持 Mica 材质（Windows 11 22000+）。</summary>
    public static bool MicaSupported
    {
        get
        {
            if (_micaSupported.HasValue) return _micaSupported.Value;
            try
            {
                _micaSupported = Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported();
            }
            catch { _micaSupported = false; }
            return _micaSupported.Value;
        }
    }

    /// <summary>当前是否使用深色主题。</summary>
    public static bool IsDark => _dark;

    /// <summary>当前窗口/弹出层应使用的 ElementTheme。</summary>
    public static ElementTheme CurrentTheme => _dark ? ElementTheme.Dark : ElementTheme.Light;

    /// <summary>主题切换后触发（窗口刷新标题栏与根元素主题、弹出层同步）。</summary>
    public static event Action ThemeChanged;

    private static Color Darken(Color c, double factor)
    {
        return Color.FromArgb(c.A,
            (byte)Math.Max(0, Math.Round(c.R * factor)),
            (byte)Math.Max(0, Math.Round(c.G * factor)),
            (byte)Math.Max(0, Math.Round(c.B * factor)));
    }

    private static void Set(SolidColorBrush b, Color c)
    {
        if (b != null) b.Color = c;
    }

    // 浅色 Fluent 基础色板（初始值）；应用启动时由 ApplyTheme 按配置切换。
    public static readonly SolidColorBrush Ink = new(Color.FromArgb(0xE4, 0, 0, 0));
    public static readonly SolidColorBrush Muted = new(Color.FromArgb(0x9E, 0, 0, 0));
    public static readonly SolidColorBrush Accent = new(Color.FromArgb(255, 0x00, 0x5F, 0xB8));
    public static readonly SolidColorBrush AccentDark = new(Color.FromArgb(255, 0x00, 0x51, 0xA3));
    public static readonly SolidColorBrush AccentHover = new(Color.FromArgb(255, 0x1A, 0x6F, 0xC6));
    public static readonly SolidColorBrush AccentPressed = new(Color.FromArgb(255, 0x00, 0x51, 0xA3));
    public static readonly SolidColorBrush OnAccent = new(Colors.White);
    public static readonly SolidColorBrush Line = new(Color.FromArgb(0x1A, 0, 0, 0));
    public static readonly SolidColorBrush ControlLine = new(Color.FromArgb(0x1F, 0, 0, 0));
    public static readonly SolidColorBrush PanelBg = new(Color.FromArgb(255, 255, 255, 255));
    /// <summary>窗口根背景：Mica 可用时为透明（透出材质），否则为当前主题的实色页面底色。</summary>
    public static readonly SolidColorBrush WindowSurface = new(Color.FromArgb(255, 255, 255, 255));
    public static readonly SolidColorBrush CardBg = new(Color.FromArgb(255, 255, 255, 255));
    public static readonly SolidColorBrush LayerBg = new(Color.FromArgb(255, 0xFA, 0xFA, 0xFA));
    public static readonly SolidColorBrush Green = new(Color.FromArgb(255, 0x0F, 0x7B, 0x0F));
    public static readonly SolidColorBrush Red = new(Color.FromArgb(255, 0xC4, 0x2B, 0x1C));
    public static readonly SolidColorBrush Amber = new(Color.FromArgb(255, 0x9D, 0x5D, 0x00));
    public static readonly SolidColorBrush White = new(Colors.White);
    public static readonly SolidColorBrush Transparent = new(Colors.Transparent);

    // 自绘控件专用的主题色（浅色初值，深色在 ApplyTheme 中切换）。
    public static readonly SolidColorBrush ButtonHoverBg = new(Color.FromArgb(255, 0xE9, 0xF0, 0xFA));
    public static readonly SolidColorBrush ButtonPressedBg = new(Color.FromArgb(255, 0xCF, 0xDE, 0xF2));
    public static readonly SolidColorBrush ButtonHoverBorder = new(Color.FromArgb(255, 0xB9, 0xCC, 0xE6));
    public static readonly SolidColorBrush ButtonPressedBorder = new(Color.FromArgb(255, 0x98, 0xB4, 0xDA));
    public static readonly SolidColorBrush HeroHover = new(Color.FromArgb(255, 0xF7, 0xF7, 0xF7));
    public static readonly SolidColorBrush HeroPressed = new(Color.FromArgb(255, 0xF0, 0xF0, 0xF0));
    public static readonly SolidColorBrush HeroBorder = new(Color.FromArgb(255, 0xE5, 0xE5, 0xE5));
    public static readonly SolidColorBrush SurfaceHover = new(Color.FromArgb(255, 0xF7, 0xF9, 0xFC));
    public static readonly SolidColorBrush SurfacePressed = new(Color.FromArgb(255, 0xED, 0xF2, 0xF9));
    public static readonly SolidColorBrush CardBorder = new(Color.FromArgb(255, 0xE3, 0xE3, 0xE3));
    public static readonly SolidColorBrush EmptyBg = new(Color.FromArgb(255, 0xFA, 0xFA, 0xFA));
    public static readonly SolidColorBrush EmptyBorder = new(Color.FromArgb(255, 0xE5, 0xE5, 0xE5));
    public static readonly SolidColorBrush DeleteBg = new(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF));
    public static readonly SolidColorBrush DeleteHover = new(Colors.White);
    public static readonly SolidColorBrush DeletePressed = new(Color.FromArgb(255, 0xE6, 0xE6, 0xE6));
    public static readonly SolidColorBrush ThumbnailBg = new(Color.FromArgb(255, 0x0E, 0x0F, 0x11));
    public static readonly SolidColorBrush ThumbnailPlaceholder = new(Color.FromArgb(255, 0x6B, 0x70, 0x79));
    public static readonly SolidColorBrush ThumbnailFrameBorder = new(Color.FromArgb(255, 0xDE, 0xDE, 0xDE));
    public static readonly SolidColorBrush CanvasHostBg = new(Color.FromArgb(255, 0x2B, 0x2F, 0x36));
    public static readonly SolidColorBrush LayerSelectedBg = new(Color.FromArgb(255, 0xE6, 0xEB, 0xF2));
    public static readonly SolidColorBrush LayerHoverBg = new(Color.FromArgb(255, 0xF1, 0xF4, 0xF8));
    public static readonly SolidColorBrush LayerPressedBg = new(Color.FromArgb(255, 0xDF, 0xE2, 0xE6));
    public static readonly SolidColorBrush TimelineBarBg = new(Color.FromArgb(255, 0xDC, 0xE4, 0xF3));
    public static readonly SolidColorBrush TimelineBarSelectedBg = new(Color.FromArgb(255, 0x9D, 0xB8, 0xF0));
    public static readonly SolidColorBrush TimelineHandleBorder = new(Color.FromArgb(255, 0x8E, 0xA6, 0xCC));
    public static readonly SolidColorBrush Playhead = new(Color.FromArgb(255, 0xFF, 0x6A, 0x00));

    private static Windows.UI.ViewManagement.UISettings _systemSettings;
    private static Microsoft.UI.Dispatching.DispatcherQueue _systemQueue;

    /// <summary>读取 Windows 当前的应用模式：系统深色时背景色偏黑，浅色时偏白。</summary>
    public static bool SystemPrefersDark()
    {
        try
        {
            _systemSettings ??= new Windows.UI.ViewManagement.UISettings();
            var c = _systemSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);
            double luminance = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
            return luminance < 128;
        }
        catch { return false; }
    }

    /// <summary>主题设为“跟随系统”时监听系统明暗切换并自动应用（在 UI 线程排队执行）。</summary>
    public static void EnableSystemThemeWatcher()
    {
        try
        {
            if (_systemQueue != null) return;
            _systemSettings ??= new Windows.UI.ViewManagement.UISettings();
            _systemQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            _systemSettings.ColorValuesChanged += (_, __) =>
            {
                _systemQueue?.TryEnqueue(() =>
                {
                    try
                    {
                        if ((AppState.Config?.Theme ?? "system") == "system")
                        {
                            ApplyTheme(SystemPrefersDark());
                        }
                    }
                    catch { }
                });
            };
        }
        catch { }
    }

    /// <summary>切换浅色/深色主题：更新全部色板笔刷并通知窗口刷新。</summary>
    public static void ApplyTheme(bool dark)
    {
        if (_themeApplied && _dark == dark) return;
        _dark = dark;
        _themeApplied = true;
        bool d = dark;

        Set(Ink, d ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xE4, 0, 0, 0));
        Set(Muted, d ? Color.FromArgb(0xC5, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x9E, 0, 0, 0));

        Color accent = d ? Color.FromArgb(0xFF, 0x60, 0xCD, 0xFF) : Color.FromArgb(0xFF, 0x00, 0x5F, 0xB8);
        Set(Accent, accent);
        Set(AccentDark, Darken(accent, 0.85));
        Set(AccentHover, d ? Color.FromArgb(0xFF, 0x7A, 0xD5, 0xFF) : Color.FromArgb(0xFF, 0x1A, 0x6F, 0xC6));
        Set(AccentPressed, d ? Color.FromArgb(0xFF, 0x4F, 0xB8, 0xE8) : Color.FromArgb(0xFF, 0x00, 0x51, 0xA3));
        Set(OnAccent, d ? Colors.Black : Colors.White);

        Set(Line, d ? Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1A, 0, 0, 0));
        Set(ControlLine, d ? Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1F, 0, 0, 0));
        Set(PanelBg, d ? Color.FromArgb(0xFF, 0x20, 0x20, 0x20) : Colors.White);

        bool mica = MicaSupported;
        Set(WindowSurface, mica ? Colors.Transparent : (d ? Color.FromArgb(0xFF, 0x20, 0x20, 0x20) : Colors.White));
        // 卡片/面板使用 Fluent 半透明填充，让 Mica 糊化背景透出来；不支持 Mica 时退回实色。
        Set(CardBg, mica
            ? (d ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x2B, 0x2B, 0x2B) : Colors.White));
        Set(LayerBg, mica
            ? (d ? Color.FromArgb(0x4C, 0x3A, 0x3A, 0x3A) : Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x25, 0x25, 0x25) : Color.FromArgb(0xFF, 0xFA, 0xFA, 0xFA)));
        Set(Green, d ? Color.FromArgb(0xFF, 0x6C, 0xCB, 0x5F) : Color.FromArgb(0xFF, 0x0F, 0x7B, 0x0F));
        Set(Red, d ? Color.FromArgb(0xFF, 0xFF, 0x99, 0xA4) : Color.FromArgb(0xFF, 0xC4, 0x2B, 0x1C));
        Set(Amber, d ? Color.FromArgb(0xFF, 0xFC, 0xE1, 0x00) : Color.FromArgb(0xFF, 0x9D, 0x5D, 0x00));

        Set(ButtonHoverBg, mica
            ? (d ? Color.FromArgb(0xCC, 0x2D, 0x38, 0x46) : Color.FromArgb(0xCC, 0xE9, 0xF0, 0xFA))
            : (d ? Color.FromArgb(0xFF, 0x2D, 0x38, 0x46) : Color.FromArgb(0xFF, 0xE9, 0xF0, 0xFA)));
        Set(ButtonPressedBg, mica
            ? (d ? Color.FromArgb(0xE6, 0x24, 0x30, 0x3F) : Color.FromArgb(0xE6, 0xCF, 0xDE, 0xF2))
            : (d ? Color.FromArgb(0xFF, 0x24, 0x30, 0x3F) : Color.FromArgb(0xFF, 0xCF, 0xDE, 0xF2)));
        Set(ButtonHoverBorder, d ? Color.FromArgb(0xFF, 0x3F, 0x52, 0x66) : Color.FromArgb(0xFF, 0xB9, 0xCC, 0xE6));
        Set(ButtonPressedBorder, d ? Color.FromArgb(0xFF, 0x4C, 0x68, 0x88) : Color.FromArgb(0xFF, 0x98, 0xB4, 0xDA));
        Set(HeroHover, mica
            ? (d ? Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x32, 0x32, 0x32) : Color.FromArgb(0xFF, 0xF7, 0xF7, 0xF7)));
        Set(HeroPressed, mica
            ? (d ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x29, 0x29, 0x29) : Color.FromArgb(0xFF, 0xF0, 0xF0, 0xF0)));
        Set(HeroBorder, mica
            ? (d ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0, 0, 0))
            : (d ? Color.FromArgb(0xFF, 0x3A, 0x3A, 0x3A) : Color.FromArgb(0xFF, 0xE5, 0xE5, 0xE5)));
        Set(SurfaceHover, mica
            ? (d ? Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x33, 0x37, 0x3D) : Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC)));
        Set(SurfacePressed, mica
            ? (d ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x2A, 0x2D, 0x32) : Color.FromArgb(0xFF, 0xED, 0xF2, 0xF9)));
        Set(CardBorder, mica
            ? (d ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0, 0, 0))
            : (d ? Color.FromArgb(0xFF, 0x3A, 0x3A, 0x3A) : Color.FromArgb(0xFF, 0xE3, 0xE3, 0xE3)));
        Set(EmptyBg, mica
            ? (d ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF))
            : (d ? Color.FromArgb(0xFF, 0x24, 0x24, 0x24) : Color.FromArgb(0xFF, 0xFA, 0xFA, 0xFA)));
        Set(EmptyBorder, mica
            ? (d ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0, 0, 0))
            : (d ? Color.FromArgb(0xFF, 0x33, 0x33, 0x33) : Color.FromArgb(0xFF, 0xE5, 0xE5, 0xE5)));
        Set(DeleteBg, d ? Color.FromArgb(0xFF, 0x3A, 0x3A, 0x3A) : Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF));
        Set(DeleteHover, d ? Color.FromArgb(0xFF, 0x45, 0x45, 0x45) : Colors.White);
        Set(DeletePressed, d ? Color.FromArgb(0xFF, 0x30, 0x30, 0x30) : Color.FromArgb(0xFF, 0xE6, 0xE6, 0xE6));
        Set(ThumbnailBg, Color.FromArgb(0xFF, 0x0E, 0x0F, 0x11));
        Set(ThumbnailPlaceholder, Color.FromArgb(0xFF, 0x6B, 0x70, 0x79));
        Set(ThumbnailFrameBorder, d ? Color.FromArgb(0xFF, 0x3D, 0x3D, 0x3D) : Color.FromArgb(0xFF, 0xDE, 0xDE, 0xDE));
        Set(CanvasHostBg, d ? Color.FromArgb(0xFF, 0x16, 0x18, 0x1C) : Color.FromArgb(0xFF, 0x2B, 0x2F, 0x36));
        Set(LayerSelectedBg, d ? Color.FromArgb(0xFF, 0x2D, 0x3A, 0x4B) : Color.FromArgb(0xFF, 0xE6, 0xEB, 0xF2));
        Set(LayerHoverBg, d ? Color.FromArgb(0xFF, 0x2E, 0x32, 0x39) : Color.FromArgb(0xFF, 0xF1, 0xF4, 0xF8));
        Set(LayerPressedBg, d ? Color.FromArgb(0xFF, 0x26, 0x2A, 0x30) : Color.FromArgb(0xFF, 0xDF, 0xE2, 0xE6));
        Set(TimelineBarBg, d ? Color.FromArgb(0xFF, 0x3A, 0x42, 0x52) : Color.FromArgb(0xFF, 0xDC, 0xE4, 0xF3));
        Set(TimelineBarSelectedBg, d ? Color.FromArgb(0xFF, 0x5B, 0xA7, 0xE8) : Color.FromArgb(0xFF, 0x9D, 0xB8, 0xF0));
        Set(TimelineHandleBorder, d ? Color.FromArgb(0xFF, 0x6B, 0x92, 0xC4) : Color.FromArgb(0xFF, 0x8E, 0xA6, 0xCC));
        Set(Playhead, Color.FromArgb(0xFF, 0xFF, 0x6A, 0x00));

        try { ThemeChanged?.Invoke(); } catch { }
    }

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

    /// <summary>窗口外观：按当前浅色/深色主题设置标题栏与根元素主题（支持 Mica 时为窗口启用材质背景）。</summary>
    public static void StyleWindow(Window w, string title)
    {
        w.Title = title;
        ApplyWindowTheme(w);
        ApplyAppIcon(w);
    }

    /// <summary>把随程序发布的图标应用到窗口（任务栏与 Alt+Tab 使用 AppWindow 图标）。</summary>
    public static void ApplyAppIcon(Window w)
    {
        if (w == null) return;
        try
        {
            string ico = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(ico))
            {
                w.AppWindow?.SetIcon(ico);
            }
        }
        catch { }
    }

    /// <summary>把当前主题应用到指定窗口：Mica 材质背景、系统标题栏配色、根元素 RequestedTheme 与字体。</summary>
    public static void ApplyWindowTheme(Window w)
    {
        if (w == null) return;
        bool dark = _dark;
        bool mica = MicaSupported;
        try
        {
            if (mica) w.SystemBackdrop = new MicaBackdrop();
            else w.SystemBackdrop = null;
        }
        catch
        {
            try { w.SystemBackdrop = null; } catch { }
        }
        try
        {
            var tb = w.AppWindow.TitleBar;
            tb.PreferredTheme = dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            tb.BackgroundColor = mica
                ? Colors.Transparent
                : (dark ? Color.FromArgb(255, 0x20, 0x20, 0x20) : Color.FromArgb(255, 255, 255, 255));
            tb.ForegroundColor = dark ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(0xE4, 0, 0, 0);
            tb.ButtonBackgroundColor = Colors.Transparent;
            tb.ButtonInactiveBackgroundColor = Colors.Transparent;
            tb.ButtonForegroundColor = dark ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(0xE4, 0, 0, 0);
            tb.ButtonInactiveForegroundColor = dark ? Color.FromArgb(0xC5, 255, 255, 255) : Color.FromArgb(0x9E, 0, 0, 0);
            tb.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x1A, 255, 255, 255) : Color.FromArgb(0x0F, 0, 0, 0);
            tb.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x33, 255, 255, 255) : Color.FromArgb(0x1A, 0, 0, 0);
        }
        catch { }
        if (w.Content is FrameworkElement fe)
        {
            fe.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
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

    /// <summary>主按钮：使用 AccentButtonStyle 模板，并用主题色笔刷覆盖强调色资源，浅/深色主题下保持一致。</summary>
    private static void ApplyPrimaryResources(Button b)
    {
        b.Resources["AccentButtonBackground"] = Accent;
        b.Resources["AccentButtonBackgroundPointerOver"] = AccentHover;
        b.Resources["AccentButtonBackgroundPressed"] = AccentPressed;
        b.Resources["AccentButtonBorderBrush"] = Accent;
        b.Resources["AccentButtonBorderBrushPointerOver"] = AccentHover;
        b.Resources["AccentButtonBorderBrushPressed"] = AccentPressed;
        b.Resources["AccentButtonForeground"] = OnAccent;
        b.Resources["AccentButtonForegroundPointerOver"] = OnAccent;
        b.Resources["AccentButtonForegroundPressed"] = OnAccent;
        b.Resources["AccentButtonForegroundDisabled"] = OnAccent;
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
                try { ApplyPrimaryResources(b); } catch { }
            }
            else
            {
                b.Background = Accent;
                b.Foreground = OnAccent;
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
        Brush fg = primary ? OnAccent : Ink;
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
                try { ApplyPrimaryResources(b); } catch { }
            }
            else
            {
                b.Background = Accent;
                b.Foreground = OnAccent;
                b.BorderBrush = Accent;
            }
        }
        else
        {
            // 透明底按钮默认几乎看不出边界；悬停/按下时给出明显的浅色底纹与描边（颜色随主题切换）。
            b.Background = Transparent;
            b.BorderThickness = new Thickness(1);
            b.BorderBrush = Transparent;
            b.Padding = new Thickness(9, 4, 11, 4);
            b.Resources["ButtonBackground"] = Transparent;
            b.Resources["ButtonBackgroundPointerOver"] = ButtonHoverBg;
            b.Resources["ButtonBackgroundPressed"] = ButtonPressedBg;
            b.Resources["ButtonBackgroundDisabled"] = Transparent;
            b.Resources["ButtonBorderBrush"] = Transparent;
            b.Resources["ButtonBorderBrushPointerOver"] = ButtonHoverBorder;
            b.Resources["ButtonBorderBrushPressed"] = ButtonPressedBorder;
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

    public static Grid FormRow(string label, UIElement control, double labelWidth = 118, bool stretch = false, double labelSize = 13, UIElement labelExtra = null, bool required = false)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (labelExtra != null || required)
        {
            var lblRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            var lblText = Text(label, labelSize);
            lblText.VerticalAlignment = VerticalAlignment.Center;
            lblRow.Children.Add(lblText);
            if (required)
            {
                var mark = Text("*", labelSize, true, Red);
                mark.VerticalAlignment = VerticalAlignment.Center;
                lblRow.Children.Add(mark);
            }
            if (labelExtra != null) lblRow.Children.Add(labelExtra);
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

    // ---------- 点击空白处让输入框失焦 ----------

    /// <summary>点击根面板内的非交互空白区域时，如果当前焦点在输入框上，就让输入框失焦。
    /// 主窗口在其根面板上调用一次；弹出对话框使用自己的视觉树，传入包含输入框的内容面板
    /// 与对话框的顶层事件接收元素即可覆盖标题和内边距。输入框、按钮、滑块、滚动条、
    /// 画布等交互元素上的点击保持原有行为。</summary>
    public static void EnableBlankClickBlur(Panel root, UIElement handlerRoot = null)
    {
        if (root == null) return;

        // 不可见、不可命中的焦点接收元素：点击空白后把键盘焦点移到这里，使输入框失焦，
        // 同时不打断页面中的其他控件。Tab 键经过它时继续按正常顺序移动焦点。
        var sink = new ContentControl
        {
            Width = 1,
            Height = 1,
            Opacity = 0,
            IsHitTestVisible = false,
            IsTabStop = true,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        sink.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Tab) return;
            var dir = ShiftDown ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next;
            if (FocusManager.TryMoveFocus(dir)) e.Handled = true;
        };
        root.Children.Add(sink);

        var target = handlerRoot ?? root;

        // 点击空白后，WinUI 在页面内还会把焦点回退到该区域第一个可聚焦控件或原输入框，
        // 因此在指针抬起后以及消息队列空闲时再确认一次。
        void FocusSinkIfTextFocused()
        {
            var xr0 = root.XamlRoot;
            if (xr0 == null) return;
            if (FocusManager.GetFocusedElement(xr0) is TextBox) sink.Focus(FocusState.Programmatic);
        }
        bool pendingBlur = false;

        target.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (e.OriginalSource is not DependencyObject source) return;
            if (!IsBlankClick(source, root)) return;
            var xr = root.XamlRoot;
            if (xr == null) return;
            if (FocusManager.GetFocusedElement(xr) is not TextBox) return;
            pendingBlur = true;
            bool ok = sink.Focus(FocusState.Programmatic);
            if (ok) e.Handled = true;
            root.DispatcherQueue.TryEnqueue(() => { if (pendingBlur) FocusSinkIfTextFocused(); });
        }), true);

        target.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            if (!pendingBlur) return;
            pendingBlur = false;
            FocusSinkIfTextFocused();
            e.Handled = true;
            root.DispatcherQueue.TryEnqueue(FocusSinkIfTextFocused);
        }), true);
    }

    private static bool IsBlankClick(DependencyObject source, DependencyObject root)
    {
        for (var d = source; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TextBox) return false;
            if (d is UIElement ue && ue.IsTabStop) return false;
            if (d is ButtonBase || d is ScrollBar || d is Thumb) return false;
            if (ReferenceEquals(d, root)) break;
        }
        return true;
    }

    // ---------- message dialogs (WinUI ContentDialog) ----------

    /// <summary>用 WinUI ContentDialog 显示提示/错误信息。WinUI 同一 XamlRoot 同时只允许一个 ContentDialog，
    /// 如果当前已有对话框打开，则短暂等待其关闭后再显示。</summary>
    public static async Task ShowMessageAsync(Window owner, string title, string message, bool error)
    {
        try
        {
            var win = owner ?? App.MainWindowInstance ?? App.ActiveWindow;
            if (win == null) return;
            if (!win.DispatcherQueue.HasThreadAccess)
            {
                win.DispatcherQueue.TryEnqueue(() => { _ = ShowMessageAsync(win, title, message, error); });
                return;
            }
            var fe = win.Content as FrameworkElement;
            if (fe == null) return;
            var xroot = fe.XamlRoot;
            if (xroot == null) return;

            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(new FontIcon
            {
                Glyph = error ? "\uE783" : "\uE946",
                FontSize = 18,
                Foreground = error ? Red : Accent,
                VerticalAlignment = VerticalAlignment.Center,
            });
            header.Children.Add(new TextBlock
            {
                Text = title ?? "",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
            });
            var body = new TextBlock
            {
                Text = message ?? "",
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 460,
                IsTextSelectionEnabled = true,
            };
            var content = new ScrollViewer
            {
                MaxHeight = 380,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = body,
            };
            var dlg = new ContentDialog
            {
                Title = header,
                Content = content,
                CloseButtonText = L.T("确定"),
                DefaultButton = ContentDialogButton.Close,
                RequestedTheme = CurrentTheme,
                XamlRoot = xroot,
                Style = AppStyle("DefaultContentDialogStyle"),
            };
            for (int attempt = 0; attempt < 200; attempt++)
            {
                try
                {
                    await dlg.ShowAsync();
                    return;
                }
                catch
                {
                    if (fe.XamlRoot == null) return;
                    await Task.Delay(150);
                }
            }
        }
        catch { }
    }

    public static void ShowError(Window owner, string title, string message)
    {
        _ = ShowMessageAsync(owner, title, message, true);
    }

    public static void ShowInfo(Window owner, string title, string message)
    {
        _ = ShowMessageAsync(owner, title, message, false);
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
