using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Baps;

public static class UiKit
{
    public static readonly FontFamily Font = new("Microsoft YaHei UI, Segoe UI");
    public static readonly SolidColorBrush Ink = Brush("#1F2430");
    public static readonly SolidColorBrush Muted = Brush("#6B7280");
    public static readonly SolidColorBrush Accent = Brush("#2F6FED");
    public static readonly SolidColorBrush AccentDark = Brush("#1F55C7");
    public static readonly SolidColorBrush Line = Brush("#D9DDE4");
    public static readonly SolidColorBrush PanelBg = Brush("#F4F6FA");
    public static readonly SolidColorBrush CardBg = Brush("#FFFFFF");
    public static readonly SolidColorBrush Green = Brush("#1E9E5A");
    public static readonly SolidColorBrush Red = Brush("#D14343");
    public static readonly SolidColorBrush Amber = Brush("#B7791F");

    public static SolidColorBrush Brush(string hex)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    public static void StyleWindow(Window w, string title)
    {
        w.Title = title;
        w.FontFamily = Font;
        w.Background = PanelBg;
        w.Foreground = Ink;
        w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public static TextBlock Text(string text, double size = 13, bool bold = false, Brush color = null, bool wrap = false)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = color ?? Ink,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        };
    }

    public static TextBlock H1(string text) => Text(text, 22, true);
    public static TextBlock H2(string text) => Text(text, 15, true);
    public static TextBlock Hint(string text) => Text(text, 12, false, Muted, true);

    public static Button Btn(string text, bool primary = false, Action onClick = null)
    {
        var b = new Button
        {
            Content = text,
            FontSize = 13,
            Padding = new Thickness(14, 6, 14, 6),
            MinHeight = 32,
            Cursor = Cursors.Hand,
            BorderThickness = new Thickness(1),
            Background = primary ? Accent : CardBg,
            Foreground = primary ? Brushes.White : Ink,
            BorderBrush = primary ? Accent : Line,
        };
        if (onClick != null) b.Click += (_, __) => onClick();
        return b;
    }

    public static TextBox Input(string text = "", double width = double.NaN)
    {
        var tb = new TextBox
        {
            Text = text ?? "",
            FontSize = 13,
            Padding = new Thickness(6, 4, 6, 4),
            MinHeight = 30,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (!double.IsNaN(width)) tb.Width = width;
        return tb;
    }

    public static ComboBox Combo(double width = 280)
    {
        return new ComboBox
        {
            Width = width,
            MinHeight = 30,
            FontSize = 13,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
    }

    public static Border Card(UIElement child, double pad = 16)
    {
        return new Border
        {
            Background = CardBg,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(pad),
            Child = child,
        };
    }

    public static StackPanel VStack(params UIElement[] children)
    {
        var sp = new StackPanel { Orientation = Orientation.Vertical };
        foreach (var c in children) sp.Children.Add(c);
        return sp;
    }

    public static StackPanel HStack(params UIElement[] children)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var c in children) sp.Children.Add(c);
        return sp;
    }

    public static FrameworkElement FormRow(string label, UIElement control, double labelWidth = 118)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var lbl = Text(label, 13, false, Ink);
        lbl.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(lbl, 0);
        g.Children.Add(lbl);
        if (control is FrameworkElement fe) fe.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return g;
    }

    public static void ShowError(Window owner, string title, string message)
    {
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public static void ShowInfo(Window owner, string title, string message)
    {
        MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
