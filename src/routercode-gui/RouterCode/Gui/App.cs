// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace RouterCode.Gui;

internal sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var config = Config.Load();
        L.Init(config.Language);
        // Accent: lime in dark mode, purple in light mode, unless the orange style is chosen.
        Look.SetTheme(config.LightMode, config.AccentStyle);
        Look.ApplyFluentAccent(this, config.LightMode, config.AccentStyle);
        RequestedThemeVariant = config.LightMode ? ThemeVariant.Light : ThemeVariant.Dark;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(Program.Args);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
