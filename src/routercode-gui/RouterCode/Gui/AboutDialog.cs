// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>About RouterCode: version, credits, languages (and how to add one), open-source parts.</summary>
internal sealed class AboutDialog : Window
{
    private const string GitHub = "https://github.com/SwordTrickster";
    private const string Repository = "https://github.com/SwordTrickster/RouterCode";
    private const string License = "https://www.gnu.org/licenses/gpl-3.0.html";

    public AboutDialog()
    {
        Title = L.T("About RouterCode");
        Width = 620;
        Height = 700;
        MinWidth = 480;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;

        string version = typeof(AboutDialog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        int plus = version.IndexOf('+');
        if (plus > 0) version = version[..plus];

        var content = new StackPanel { Spacing = 14, Margin = new Thickness(24, 20) };
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                Look.AppLogo(42),
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "RouterCode", FontSize = 24, FontWeight = FontWeight.DemiBold },
                        new TextBlock { Text = L.F("Version {0}", version), FontFamily = Look.Mono, FontSize = 12, Foreground = Look.Muted }
                    }
                }
            }
        });
        content.Children.Add(Look.MutedText(L.T("A Claude Code-style coding agent for every model on OpenRouter — portable, for Windows.")));

        content.Children.Add(Section(L.T("Created by")));
        var author = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        author.Children.Add(new TextBlock { Text = "SwordTrickster", FontSize = 16, FontWeight = FontWeight.DemiBold, Foreground = Look.Accent, VerticalAlignment = VerticalAlignment.Center });
        author.Children.Add(Link("github.com/SwordTrickster", GitHub));
        content.Children.Add(author);
        content.Children.Add(Look.MutedText(L.F("Developed with the help of {0} and {1}.", "Claude (Anthropic)", "Ergo (Amazon)"), 12));

        content.Children.Add(Section(L.T("License")));
        content.Children.Add(new TextBlock { Text = "Copyright © 2026 SwordTrickster", FontSize = 12.5 });
        var gpl = Look.MutedText(L.T("RouterCode is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License, version 3. It comes with ABSOLUTELY NO WARRANTY."), 12);
        gpl.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(gpl);
        var licenseLinks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        licenseLinks.Children.Add(Link("GNU GPL v3", License));
        licenseLinks.Children.Add(Link(L.T("Source code") + ": github.com/SwordTrickster/RouterCode", Repository));
        content.Children.Add(licenseLinks);

        content.Children.Add(Section(L.T("Languages")));
        var languages = L.Available();
        var langList = new StackPanel { Spacing = 2 };
        foreach (var lang in languages)
        {
            string who = lang.Translators.Length > 0 ? " — " + TextSafety.Clean(lang.Translators)
                : lang.Code is "en" or "de" ? "" : " — " + L.T("machine-translated, corrections welcome");
            string where = lang.Source == "built-in" ? "" : "  (" + L.T("your file") + ")";
            langList.Children.Add(new TextBlock
            {
                Text = $"{TextSafety.Clean(lang.Name)}  ·  {lang.Code}{who}{where}",
                FontSize = 12.5,
                Foreground = lang.Code == L.Code ? Look.Accent : Look.TextBrush,
                TextWrapping = TextWrapping.Wrap
            });
        }
        content.Children.Add(langList);
        var addLanguage = Look.MutedText(L.T("Add or improve a language: /lang template writes lang\\template.json next to RouterCode with every text in English. Translate the values, save it as lang\\xx.json (xx = language code, e.g. sv or uk), and pick it in Settings. A file for a shipped language (e.g. lang\\fr.json) corrects it. Missing entries stay English."), 12);
        addLanguage.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(addLanguage);
        var folderButton = Look.SmallButton(L.T("Open language folder"), () =>
        {
            try
            {
                Directory.CreateDirectory(L.LanguageFolder);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + L.LanguageFolder + "\"") { UseShellExecute = false });
            }
            catch (Exception)
            {
            }
        }, L.LanguageFolder);
        folderButton.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(folderButton);

        content.Children.Add(Section(L.T("Built with")));
        foreach (var (name, license, url) in new[]
        {
            ("Avalonia UI", "MIT", "https://avaloniaui.net"),
            (".NET 8", "MIT", "https://dot.net"),
            ("SkiaSharp · HarfBuzzSharp", "MIT", "https://github.com/mono/SkiaSharp"),
            ("Model Context Protocol (MCP)", "MIT", "https://modelcontextprotocol.io")
        })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock { Text = name, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = license, FontSize = 11, Foreground = Look.Muted, FontFamily = Look.Mono, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(Link(url.Replace("https://", ""), url));
            content.Children.Add(row);
        }
        var models = Look.MutedText(L.T("AI models are reached through OpenRouter (openrouter.ai) with your own API key. RouterCode is an independent project and not affiliated with OpenRouter, Anthropic or any model provider."), 12);
        models.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(models);

        var close = DialogParts.Btn(L.T("Close"), true);
        close.Click += (_, _) => Close();
        var buttons = DialogParts.Buttons(close);
        buttons.Margin = new Thickness(24, 0, 24, 16);
        var dock = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        dock.Children.Add(new ScrollViewer { Content = content });
        Content = dock;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    private static TextBlock Section(string text) => new()
    {
        Text = text.ToUpper(L.Culture),
        FontSize = 11.5,
        FontWeight = FontWeight.DemiBold,
        Foreground = Look.Muted,
        Margin = new Thickness(0, 8, 0, -6)
    };

    /// <summary>A link that opens in the browser.</summary>
    private static Control Link(string text, string url)
    {
        var link = new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            Foreground = Look.Accent,
            TextDecorations = TextDecorations.Underline,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(link, url);
        link.PointerPressed += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }
        };
        return link;
    }
}
