// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

internal static class Look
{
    // Japanese, Chinese and Korean fall back to the Windows fonts for those scripts
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, MS Gothic, Microsoft YaHei, Malgun Gothic, Courier New");
    public static readonly FontFamily Ui = new("Segoe UI, Yu Gothic UI, Microsoft YaHei UI, Malgun Gothic, Arial");

    public static readonly SolidColorBrush Bg = B("#0B0E14");
    public static readonly SolidColorBrush Panel = B("#11151D");
    public static readonly SolidColorBrush PanelAlt = B("#171C26");
    public static readonly SolidColorBrush Faint = B("#1A202B");
    public static readonly SolidColorBrush Line = B("#2A313D");
    public static readonly SolidColorBrush LineBright = B("#3B4656");
    public static readonly SolidColorBrush TextBrush = B("#E6EDF3");
    public static readonly SolidColorBrush Muted = B("#8B949E");
    public static readonly SolidColorBrush Subtle = B("#657080");
    public static readonly SolidColorBrush Accent = B("#C8FF00");
    public static readonly SolidColorBrush AccentBright = B("#DBFF4D");
    public static readonly SolidColorBrush AccentSoft = B("#24C8FF00");
    public static readonly SolidColorBrush UserBubble = B("#16C8FF00");
    public static readonly SolidColorBrush Blue = B("#79B8FF");
    public static readonly SolidColorBrush Warn = B("#E3B341");
    public static readonly SolidColorBrush WarnBg = B("#24E3B341");
    public static readonly SolidColorBrush Error = B("#FF7B72");
    public static readonly SolidColorBrush ErrorBg = B("#24FF7B72");
    public static readonly SolidColorBrush Ok = B("#56D364");
    public static readonly SolidColorBrush OkBg = B("#2056D364");
    public static readonly SolidColorBrush AddedBg = B("#1D56D364");
    public static readonly SolidColorBrush RemovedBg = B("#1DFF7B72");
    public static readonly SolidColorBrush Logo = B("#C8FF00");
    /// <summary>Text drawn on an Accent background (dark on lime, white on purple and orange).</summary>
    public static readonly SolidColorBrush OnAccent = B("#0B0E14");

    public static bool IsLight { get; private set; }

    private static SolidColorBrush B(string color) => new(Color.Parse(color));
    private static void Set(SolidColorBrush brush, string color) => brush.Color = Color.Parse(color);

    /// <summary>
    /// Accent colours. "logo" (Lime / Purple): purple in light mode, lime in dark mode.
    /// "orange" is the optional orange style.
    /// </summary>
    private static (string Accent, string Bright, string Soft, string Bubble, string OnAccent) AccentFor(bool light, string style)
        => (style, light) switch
        {
            ("orange", true) => ("#C85F3D", "#A94B2E", "#1AC85F3D", "#14C85F3D", "#FFFFFF"),
            ("orange", false) => ("#D97757", "#F09A7D", "#2AD97757", "#1FD97757", "#FFFFFF"),
            (_, true) => ("#7624F4", "#5B14C9", "#1A7624F4", "#127624F4", "#FFFFFF"),
            (_, false) => ("#C8FF00", "#DBFF4D", "#24C8FF00", "#16C8FF00", "#0B0E14"),
        };

    /// <summary>Fluent theme accent (toggles, selections, focus rings) to match the chosen style.</summary>
    public static void ApplyFluentAccent(Application app, bool light, string style)
    {
        (string a, string l1, string l2, string d1, string d2) = (style, light) switch
        {
            ("orange", _) => ("#D97757", "#E89070", "#F0AA91", "#B85F43", "#944931"),
            (_, true) => ("#7624F4", "#8F4DF6", "#A877F8", "#5F1CC4", "#481594"),
            (_, false) => ("#C8FF00", "#D4FF33", "#E0FF66", "#A3D100", "#7FA300"),
        };
        app.Resources["SystemAccentColor"] = Color.Parse(a);
        app.Resources["SystemAccentColorLight1"] = Color.Parse(l1);
        app.Resources["SystemAccentColorLight2"] = Color.Parse(l2);
        app.Resources["SystemAccentColorDark1"] = Color.Parse(d1);
        app.Resources["SystemAccentColorDark2"] = Color.Parse(d2);
        // Text on accent-coloured buttons and boxes: dark on lime (white would be unreadable), white on purple/orange
        var on = new SolidColorBrush(Color.Parse(style != "orange" && !light ? "#0B0E14" : "#FFFFFF"));
        foreach (string key in new[]
        {
            "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed",
            "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed",
            "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed"
        })
        {
            app.Resources[key] = on;
        }
    }

    public static void SetTheme(bool light, string style = "logo")
    {
        IsLight = light;
        var accent = AccentFor(light, style);
        ApplyBase(light);
        Set(Accent, accent.Accent);
        Set(AccentBright, accent.Bright);
        Set(AccentSoft, accent.Soft);
        Set(UserBubble, accent.Bubble);
        Set(OnAccent, accent.OnAccent);
    }

    private static void ApplyBase(bool light)
    {
        if (light)
        {
            Set(Bg, "#F5F7FA");
            Set(Panel, "#FFFFFF");
            Set(PanelAlt, "#EEF1F5");
            Set(Faint, "#E9EDF2");
            Set(Line, "#D3DAE2");
            Set(LineBright, "#B7C2CD");
            Set(TextBrush, "#1F2328");
            Set(Muted, "#57606A");
            Set(Subtle, "#7A8694");
            Set(Blue, "#0969DA");
            Set(Warn, "#9A6700");
            Set(WarnBg, "#1FE3B341");
            Set(Error, "#CF222E");
            Set(ErrorBg, "#1ACF222E");
            Set(Ok, "#1A7F37");
            Set(OkBg, "#1A1A7F37");
            Set(AddedBg, "#1A1A7F37");
            Set(RemovedBg, "#1ACF222E");
            Set(Logo, "#7624F4");
        }
        else
        {
            Set(Bg, "#0B0E14");
            Set(Panel, "#11151D");
            Set(PanelAlt, "#171C26");
            Set(Faint, "#1A202B");
            Set(Line, "#2A313D");
            Set(LineBright, "#3B4656");
            Set(TextBrush, "#E6EDF3");
            Set(Muted, "#8B949E");
            Set(Subtle, "#657080");
            Set(Blue, "#79B8FF");
            Set(Warn, "#E3B341");
            Set(WarnBg, "#24E3B341");
            Set(Error, "#FF7B72");
            Set(ErrorBg, "#24FF7B72");
            Set(Ok, "#56D364");
            Set(OkBg, "#2056D364");
            Set(AddedBg, "#1D56D364");
            Set(RemovedBg, "#1DFF7B72");
            Set(Logo, "#C8FF00");
        }
    }

    public static TextBlock Text(string text, double size = 13.0, double opacity = 1.0,
        FontWeight weight = FontWeight.Normal, IBrush? brush = null)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = size,
            Opacity = opacity,
            FontWeight = weight,
            TextWrapping = TextWrapping.Wrap,
            Foreground = brush ?? TextBrush
        };
    }

    public static TextBlock MutedText(string text, double size = 12.0)
        => Text(text, size, 1.0, FontWeight.Normal, Muted);

    public static SelectableTextBlock Sel(string text, double size = 13.0, bool mono = false,
        IBrush? brush = null, bool wrap = true)
    {
        var block = new SelectableTextBlock
        {
            Text = text,
            FontSize = size,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Foreground = brush ?? TextBrush
        };
        if (mono) block.FontFamily = Mono;
        return block;
    }

    public static Button SmallButton(string label, Action onClick, string? tip = null)
    {
        var button = new Button
        {
            Content = label,
            FontSize = 11.5,
            Padding = new Thickness(8, 3),
            MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Background = PanelAlt,
            BorderBrush = Line,
            Foreground = Muted
        };
        button.Click += (_, _) => onClick();
        if (tip != null) ToolTip.SetTip(button, tip);
        return button;
    }

    public static string Label(string? text) => (text ?? "").Replace("_", "__");

    /// <summary>
    /// Gives a list a soft, translucent selection highlight. The default highlight uses the accent colour itself,
    /// which makes accent-coloured text (and lime in dark mode) unreadable on the selected row.
    /// </summary>
    public static T SoftSelection<T>(T list) where T : ListBox
    {
        foreach (string key in new[] { "ListBoxItemBackgroundSelected", "ListBoxItemBackgroundSelectedPointerOver", "ListBoxItemBackgroundSelectedPressed" })
            list.Resources[key] = AccentSoft;
        foreach (string key in new[] { "ListBoxItemForegroundSelected", "ListBoxItemForegroundSelectedPointerOver", "ListBoxItemForegroundSelectedPressed" })
            list.Resources[key] = TextBrush;
        list.Resources["ListBoxItemBackgroundPointerOver"] = Faint;
        // Avalonia 11 Fluent draws the selected row with these brushes
        list.Resources["SystemControlHighlightListAccentLowBrush"] = AccentSoft;
        list.Resources["SystemControlHighlightListAccentMediumBrush"] = AccentSoft;
        list.Resources["SystemControlHighlightListAccentHighBrush"] = AccentSoft;
        list.Resources["SystemControlHighlightListLowBrush"] = Faint;
        list.Resources["SystemControlHighlightListMediumBrush"] = Faint;
        return list;
    }

    public static Border Box(Control child, IBrush? background = null, double maxHeight = double.PositiveInfinity)
    {
        return new Border
        {
            Background = background ?? Faint,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 9),
            Child = double.IsPositiveInfinity(maxHeight) ? child : new ScrollViewer
            {
                MaxHeight = maxHeight,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = child
            }
        };
    }

    public static Border Badge(string text, IBrush? foreground = null, IBrush? background = null)
    {
        return new Border
        {
            Background = background ?? Faint,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 3),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontFamily = Mono,
                FontSize = 11,
                Foreground = foreground ?? Muted,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            }
        };
    }

    public static Button TopButton(string text)
    {
        return new Button
        {
            Content = text,
            FontFamily = Mono,
            FontSize = 12,
            Padding = new Thickness(9, 5),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    public static Control Separator() => new Border
    {
        Width = 1,
        Height = 16,
        Background = Line,
        Margin = new Thickness(4, 0)
    };

    /// <summary>
    /// RouterCode's own mark: a prompt chevron whose ends are route nodes, and a cursor underscore
    /// (drawn in the accent colour; the same shape as Assets\routercode.ico).
    /// </summary>
    public static Control AppLogo(double width = 30)
    {
        var canvas = new Canvas { Width = 65, Height = 66 };
        canvas.Children.Add(new Path
        {
            Data = StreamGeometry.Parse("M16.57,15.39 L38,33 L16.57,50.61"),
            Stroke = Logo,
            StrokeThickness = 11,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Flat
        });
        canvas.Children.Add(new Path
        {
            // two route nodes (rings) and the cursor
            Data = StreamGeometry.Parse(
                "F0 M1.5,10 A8.5,8.5 0 1 0 18.5,10 A8.5,8.5 0 1 0 1.5,10 Z M6.4,10 A3.6,3.6 0 1 0 13.6,10 A3.6,3.6 0 1 0 6.4,10 Z " +
                "M1.5,56 A8.5,8.5 0 1 0 18.5,56 A8.5,8.5 0 1 0 1.5,56 Z M6.4,56 A3.6,3.6 0 1 0 13.6,56 A3.6,3.6 0 1 0 6.4,56 Z " +
                "M47,49.5 H59 A4,4 0 0 1 63,53.5 V56 A4,4 0 0 1 59,60 H47 A4,4 0 0 1 43,56 V53.5 A4,4 0 0 1 47,49.5 Z"),
            Fill = Logo
        });
        return new Viewbox { Width = width, Height = width, Child = canvas };
    }
}
