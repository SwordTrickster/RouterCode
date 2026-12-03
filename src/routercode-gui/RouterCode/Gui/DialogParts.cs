// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

internal static class DialogParts
{
    public static StackPanel Buttons(params Button[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        foreach (var button in buttons) panel.Children.Add(button);
        return panel;
    }

    public static Button Btn(string label, bool primary = false)
    {
        var button = new Button
        {
            Content = label,
            MinWidth = 92,
            Padding = new Thickness(12, 6),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            FontFamily = Look.Mono,
            FontSize = 12.5,
            Background = primary ? Look.Accent : Look.PanelAlt,
            Foreground = primary ? Look.OnAccent : Look.TextBrush,
            BorderBrush = primary ? Look.Accent : Look.Line
        };
        return button;
    }
}
