// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Linq;
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

internal sealed class SettingsDialog : Window
{
    private static Control WithColumn(Control c, int column)
    {
        Grid.SetColumn(c, column);
        return c;
    }

    public SettingsDialog(Config config)
    {
        Title = L.T("RouterCode settings");
        Width = 500;
        // Taller than some screens now: fixed height that fits, scrollable, and resizable.
        Height = 720;
        MinHeight = 360;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;

        var shell = new ComboBox
        {
            ItemsSource = new[] { "powershell", "pwsh", "cmd" },
            SelectedItem = config.Shell,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontFamily = Look.Mono
        };
        var max = new NumericUpDown
        {
            Minimum = 256m,
            Maximum = 1000000m,
            Increment = 1000m,
            Value = config.MaxTokens,
            FormatString = "0",
            FontFamily = Look.Mono
        };
        var routing = new ComboBox
        {
            ItemsSource = new[] { "default", "price", "throughput", "latency" },
            SelectedItem = config.ProviderSort.Length == 0 ? "default" : config.ProviderSort,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontFamily = Look.Mono
        };
        var accent = new ComboBox
        {
            ItemsSource = new[] { L.T("Lime / Purple"), "Orange" },
            SelectedItem = config.AccentStyle == "orange" ? "Orange" : L.T("Lime / Purple"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontFamily = Look.Mono
        };
        var sessionLimit = new NumericUpDown { Minimum = 0m, Maximum = 10000m, Increment = 0.5m, Value = (decimal)config.SessionLimit, FormatString = "0.00", FontFamily = Look.Mono };
        var dailyLimit = new NumericUpDown { Minimum = 0m, Maximum = 10000m, Increment = 0.5m, Value = (decimal)config.DailyLimit, FormatString = "0.00", FontFamily = Look.Mono };
        var fallbacks = new TextBox { Text = string.Join(", ", config.FallbackModels), FontFamily = Look.Mono, FontSize = 12.5, Watermark = "openai/gpt-6.2-sol, deepseek/deepseek-v4.1-flash" };
        var languages = L.Available();
        string[] languageValues = new[] { "auto" }.Concat(languages.Select(l => l.Code)).ToArray();
        var language = new ComboBox
        {
            ItemsSource = new[] { L.T("Automatic (Windows language)") }.Concat(languages.Select(l => l.Name == l.EnglishName ? l.Name : $"{l.Name} ({l.EnglishName})")).ToArray(),
            SelectedIndex = Math.Max(0, Array.IndexOf(languageValues, config.Language)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontFamily = Look.Mono
        };
        var save = DialogParts.Btn(L.T("Save"), true);
        var cancel = DialogParts.Btn(L.T("Cancel"));
        save.Click += (_, _) =>
        {
            config.Shell = shell.SelectedItem as string ?? "powershell";
            config.MaxTokens = (int)(max.Value ?? 16000m);
            string sort = routing.SelectedItem as string ?? "default";
            config.ProviderSort = sort == "default" ? "" : sort;
            config.AccentStyle = accent.SelectedItem as string == "Orange" ? "orange" : "logo";
            config.Language = languageValues[Math.Clamp(language.SelectedIndex, 0, languageValues.Length - 1)];
            config.SessionLimit = (double)(sessionLimit.Value ?? 0m);
            config.DailyLimit = (double)(dailyLimit.Value ?? 0m);
            SpendGuard.LimitsChanged();
            config.FallbackModels = (fallbacks.Text ?? "").Split(new[] { ',', ';', ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(f => f.Trim()).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(Config.MaxFallbacks).ToList();
            config.Save();
            Close(true);
        };
        cancel.Click += (_, _) => Close(false);

        Content = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 9,
            Children =
            {
                Look.Text("OpenRouter", 13, 1, FontWeight.DemiBold, Look.Accent),
                Look.MutedText(L.F("Endpoint: {0}", Agent.Endpoint)),
                Look.Text(L.T("Fallback models"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("Up to 3 model ids, comma-separated. If your model is down, rate-limited or refuses, OpenRouter tries these in order. Billing follows the model that answers.")),
                fallbacks,
                Look.Text(L.T("Provider routing"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("default = OpenRouter's load balancing · price = cheapest · throughput = fastest · latency = lowest delay")),
                routing,
                new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 5) },
                Look.Text(L.T("Shell for commands"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("powershell = Windows PowerShell 5.1 · pwsh = PowerShell 7 · cmd = Command Prompt")),
                shell,
                Look.Text(L.T("Max output tokens per reply"), 13, 1, FontWeight.DemiBold),
                max,
                new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 5) },
                Look.Text(L.T("Spending limits (USD, 0 = off)"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("Session covers all tabs until RouterCode closes; daily resets at midnight. You are warned at 80 %, and no new request is sent once a limit is reached.")),
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*"),
                    Children =
                    {
                        new TextBlock { Text = L.T("Session"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Foreground = Look.Muted },
                        WithColumn(sessionLimit, 1),
                        WithColumn(new TextBlock { Text = L.T("Per day"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 8, 0), Foreground = Look.Muted }, 2),
                        WithColumn(dailyLimit, 3)
                    }
                },
                new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 5) },
                Look.Text(L.T("Accent colour"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("Lime / Purple = lime in dark mode, purple in light mode · Orange = the orange style")),
                accent,
                new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 5) },
                Look.Text(L.T("Language"), 13, 1, FontWeight.DemiBold),
                Look.MutedText(L.T("Changing the language restarts RouterCode; open chats are saved first.")),
                language,
                DialogParts.Buttons(save, cancel)
            }
        }
        };

        // Save / Cancel stay visible below the scrolling area.
        var scroller = (ScrollViewer)Content;
        Content = null;   // detach first: a control can only have one parent
        var stack = (StackPanel)scroller.Content!;
        var buttons = (Control)stack.Children[^1];
        stack.Children.Remove(buttons);
        buttons.Margin = new Thickness(20, 8, 20, 16);
        var dock = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        dock.Children.Add(scroller);
        Content = dock;
    }
}
