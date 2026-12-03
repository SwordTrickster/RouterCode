// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace RouterCode.Gui;

internal sealed partial class MainWindow
{
    private void AddToChat(Control control) => AddToChat(_active, control);

    private void AddToChat(ChatTab tab, Control control)
    {
        tab.Chat.Children.Add(control);
        if (!IsActive) _newWhileAway = true;
        if (tab != _active) tab.Unread = true;
        if (tab == _active && tab.StickToBottom)
            Dispatcher.UIThread.Post(() => tab.Scroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private void AddUser(string text, bool shell = false) => AddUser(_active, text, shell);

    private void AddUser(ChatTab tab, string text, bool shell = false, PostRef? post = null, System.Collections.Generic.IReadOnlyList<byte[]>? pictures = null)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(0, 3, 0, 0)
        };
        var prompt = new TextBlock
        {
            Text = shell ? "$" : "›",
            FontFamily = Look.Mono,
            FontSize = shell ? 14 : 20,
            FontWeight = FontWeight.Bold,
            Foreground = shell ? Look.Ok : Look.Accent,
            Margin = new Thickness(0, shell ? 2 : 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        var body = new SelectableTextBlock
        {
            Text = TextSafety.Clean(text),
            FontFamily = Look.Mono,
            FontSize = 13.5,
            Foreground = Look.TextBrush,
            TextWrapping = TextWrapping.Wrap
        };
        Control content = body;
        if (pictures is { Count: > 0 })
        {
            var thumbs = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (byte[] picture in pictures)
            {
                thumbs.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    ClipToBounds = true,
                    Margin = new Thickness(0, 0, 6, 6),
                    Child = Previewable(new Image { Source = TryBitmap(picture), Width = 72, Height = 72, Stretch = Stretch.UniformToFill }, picture, L.T("attachment"), null)
                });
            }
            content = new StackPanel { Children = { body, thumbs } };
        }
        Grid.SetColumn(content, 1);
        grid.Children.Add(prompt);
        grid.Children.Add(content);
        var bubble = new Border
        {
            Background = shell ? Look.Faint : Look.UserBubble,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(12, 9),
            Child = grid
        };
        AddToChat(tab, post == null ? bubble : WithPostActions(bubble, post));
    }

    private static Border Card(IBrush? accent, Control? content = null)
    {
        var stack = new StackPanel { Spacing = 8 };
        if (content != null) stack.Children.Add(content);
        return new Border
        {
            BorderBrush = accent ?? Look.Line,
            BorderThickness = new Thickness(1),
            Background = accent == Look.Warn ? Look.WarnBg : Look.Panel,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(15, 12),
            Child = stack
        };
    }

    private void EnsureAssistant(ChatTab tab)
    {
        if (tab.Assistant != null) return;
        tab.Assistant = new StackPanel { Spacing = 6 };
        var bullet = new TextBlock
        {
            Text = "⏺",
            FontFamily = Look.Mono,
            FontSize = 14,
            Foreground = Look.Accent,
            Margin = new Thickness(1, 3, 11, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(tab.Assistant, 1);
        grid.Children.Add(bullet);
        grid.Children.Add(tab.Assistant);
        AddToChat(tab, grid);
    }

    private void AddStaticAssistant(string text) => AddStaticAssistant(_active, text);

    private void AddStaticAssistant(ChatTab tab, string text)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.Add(Markdown.Render(text, Copy));
        var bullet = new TextBlock
        {
            Text = "⏺",
            FontFamily = Look.Mono,
            FontSize = 14,
            Foreground = Look.Accent,
            Margin = new Thickness(1, 3, 11, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(content, 1);
        grid.Children.Add(bullet);
        grid.Children.Add(content);
        AddToChat(tab, grid);
    }

    public void Reasoning(string text) => Reasoning(_active, text);

    private void Reasoning(ChatTab tab, string text)
    {
        EnsureAssistant(tab);
        if (tab.ReasonExpander == null)
        {
            tab.ReasonText = Look.Sel("", 12.5, true, Look.Muted);
            tab.ReasonText.FontStyle = FontStyle.Italic;
            tab.ReasonExpander = new Expander
            {
                Header = L.T("✻ Thinking…"),
                IsExpanded = false,
                Content = tab.ReasonText,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Foreground = Look.Muted,
                FontFamily = Look.Mono,
                FontSize = 12.5
            };
            tab.Assistant!.Children.Insert(0, tab.ReasonExpander);
        }
        tab.ReasonBuf.Append(text);
        tab.ReasonText!.Text = TextSafety.Clean(tab.ReasonBuf.ToString());
    }

    public void Text(string text) => Text(_active, text);

    private void Text(ChatTab tab, string text)
    {
        EnsureAssistant(tab);
        if (tab.LiveText == null)
        {
            tab.LiveText = Look.Sel("", 13.5, true);
            tab.Assistant!.Children.Add(tab.LiveText);
        }
        tab.TextBuf.Append(text);
        if (!IsActive) _newWhileAway = true;
        tab.LiveText.Text = TextSafety.Clean(tab.TextBuf.ToString());
        if (tab == _active && tab.StickToBottom)
            Dispatcher.UIThread.Post(() => tab.Scroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    public void EndAssistant(string fullText) => EndAssistant(_active, fullText);

    private void EndAssistant(ChatTab tab, string fullText)
    {
        if (tab.Assistant != null)
        {
            if (tab.ReasonExpander != null) tab.ReasonExpander.Header = L.T("✻ Thought process");
            if (tab.LiveText != null)
            {
                int index = tab.Assistant.Children.IndexOf(tab.LiveText);
                tab.Assistant.Children[index] = Markdown.Render(fullText, Copy);
                tab.Assistant.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Opacity = 0.75,
                    Children = { Look.SmallButton(L.T("Copy"), () => Copy(fullText), L.T("Copy this reply as Markdown")) }
                });
            }
        }
        tab.Assistant = null;
        tab.ReasonExpander = null;
        tab.ReasonText = null;
        tab.LiveText = null;
        tab.ReasonBuf.Clear();
        tab.TextBuf.Clear();
    }

    public IToolView ToolCall(string tool, string args) => ToolCall(_active, tool, args);

    private IToolView ToolCall(ChatTab tab, string tool, string args)
    {
        var status = new TextBlock
        {
            Text = "●",
            Width = 20,
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = Look.Warn,
            VerticalAlignment = VerticalAlignment.Center
        };
        var name = new TextBlock
        {
            Text = TextSafety.Clean(tool),
            FontFamily = Look.Mono,
            FontWeight = FontWeight.DemiBold,
            FontSize = 12.5,
            Foreground = Look.Blue,
            Margin = new Thickness(0, 0, 9, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var arg = new TextBlock
        {
            Text = TextSafety.Clean(args),
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = Look.Muted,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(arg, TextSafety.Clean(args));
        var header = new DockPanel();
        DockPanel.SetDock(status, Dock.Left);
        DockPanel.SetDock(name, Dock.Left);
        header.Children.Add(status);
        header.Children.Add(name);
        header.Children.Add(arg);

        var summary = new TextBlock
        {
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = Look.Muted,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false,
            Margin = new Thickness(20, 3, 0, 0)
        };
        var output = Look.Sel("", 12, true, Look.Muted);
        var details = new Expander
        {
            Header = L.T("  ⎿  output"),
            IsExpanded = false,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(16, 3, 0, 0),
            Content = Look.Box(output, null, 380),
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = Look.Muted
        };
        var card = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(11, 7),
            Child = new StackPanel { Children = { header, summary, details } }
        };
        AddToChat(tab, card);
        return new ToolView(status, summary, details, output, card);
    }

    private static Control LinesBox(string text, string prefix, IBrush? background, string label)
    {
        string clean = TextSafety.ForApproval(text);
        if (clean.Length > 1 && clean.EndsWith('\n')) clean = clean[..^1];
        string[] lines = clean.Split('\n');
        var stack = new StackPanel();
        foreach (string line in lines)
        {
            stack.Children.Add(new Border
            {
                Background = background,
                Padding = new Thickness(4, 1),
                Child = new SelectableTextBlock
                {
                    Text = prefix + line,
                    FontFamily = Look.Mono,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Look.MutedText(L.F(lines.Length == 1 ? "{0} · {1} line" : "{0} · {1} lines", label, lines.Length), 11.5),
                Look.Box(stack, null, 380)
            }
        };
    }
}
