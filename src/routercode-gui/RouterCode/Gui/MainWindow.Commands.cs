// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;

namespace RouterCode.Gui;

internal sealed partial class MainWindow
{
    private async Task Startup()
    {
        Welcome();
        string? endpointProblem = Agent.EndpointProblem();
        if (endpointProblem != null)
        {
            Notice(endpointProblem, NoticeKind.Error);
            return;
        }
        if (Agent.Endpoint != "https://openrouter.ai/api/v1")
            Notice(L.F("Using API address {0} (from ROUTERCODE_BASE_URL) — your key is sent there.", Agent.Endpoint), NoticeKind.Warning);
        if (Config.LastError != null)
            Notice(Config.LastError, NoticeKind.Error);
        _ = RefreshKeyInfo(force: true); // status bar, also before a folder is open
        if (_config.EffectiveKey == null)
        {
            await AskKey(_config.KeyUnreadable
                ? L.T("The saved API key can't be decrypted. Please enter it again.")
                : L.T("Welcome! Paste your OpenRouter API key to get started."));
        }

        string? folder = _args.FirstOrDefault(Directory.Exists);
        if (folder == null && _config.LastFolder != null && Directory.Exists(_config.LastFolder))
            folder = _config.LastFolder;
        if (folder != null)
        {
            await OpenFolder(Path.GetFullPath(folder));
            return;
        }

        var choose = new Button
        {
            Content = L.T("Choose project folder…"),
            Classes = { "accent" },
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 7)
        };
        choose.Click += async (_, _) => await PickFolder();
        var body = new StackPanel { Spacing = 9 };
        body.Children.Add(Look.Text(L.T("Choose the project folder RouterCode should work in."), 14, 1, FontWeight.DemiBold));
        body.Children.Add(Look.MutedText(L.T("It can read, edit and run commands there. Access outside the folder asks first.")));
        body.Children.Add(choose);
        AddToChat(Card(null, body));
    }

    private void Welcome()
    {
        var info = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            Margin = new Thickness(0, 7, 0, 0)
        };
        AddInfoRow(info, 0, L.T("cwd"), _agent?.Cwd ?? L.T("no project folder selected"));
        var model = AddInfoRow(info, 1, L.T("model"), "");
        var mode = AddInfoRow(info, 2, L.T("mode"), "");
        _welcomeLines.RemoveAll(w => !_tabs.Contains(w.Tab));
        _welcomeLines.Add((_active, model, mode));
        FillWelcome(_active, model, mode);

        var content = new StackPanel { Spacing = 4 };
        content.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                Look.AppLogo(30),
                Look.Text(L.T("Welcome to RouterCode"), 21, 1, FontWeight.DemiBold)
            }
        });
        content.Children.Add(Look.MutedText(L.T("A Claude Code-style coding agent, powered entirely by OpenRouter.")));
        content.Children.Add(info);
        content.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 6) });
        content.Children.Add(Look.MutedText(L.T("Type /help for commands · ! for shell · Shift+Enter for a newline")));
        AddToChat(new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Accent,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(18, 15),
            Child = content
        });
    }

    private readonly System.Collections.Generic.List<(ChatTab Tab, SelectableTextBlock Model, SelectableTextBlock Mode)> _welcomeLines = new();

    /// <summary>The welcome card shows the current main model and mode, and follows changes.</summary>
    private void FillWelcome(ChatTab tab, SelectableTextBlock model, SelectableTextBlock mode)
    {
        model.Text = ChatTab.ImageMain
            ? TextSafety.Clean(_config.ImageModel) + "  " + L.T("(image model)")
            : TextSafety.Clean(_config.Model);
        mode.Text = ChatTab.ImageMain
            ? L.T("Image mode: messages go straight to the image model")
            : ModeDescription(tab.Agent?.Mode ?? AgentMode.Manual);
    }

    private static SelectableTextBlock AddInfoRow(Grid grid, int row, string label, string value)
    {
        var l = new TextBlock
        {
            Text = label,
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = Look.Subtle,
            Margin = new Thickness(0, 2, 16, 2)
        };
        var v = new SelectableTextBlock
        {
            Text = TextSafety.Clean(value),
            FontFamily = Look.Mono,
            FontSize = 12.5,
            Foreground = Look.Muted,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(l, row);
        Grid.SetRow(v, row);
        Grid.SetColumn(v, 1);
        grid.Children.Add(l);
        grid.Children.Add(v);
        return v;
    }

    private async Task PickFolder()
    {
        if (_agent?.Busy ?? false)
        {
            Notice(L.T("Stop the current task before changing folder."), NoticeKind.Warning);
            return;
        }
        string? folder = (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = L.T("Choose the project folder"),
            AllowMultiple = false
        })).FirstOrDefault()?.TryGetLocalPath();
        if (folder != null) await OpenFolder(Path.GetFullPath(folder));
    }

    private async Task OpenFolder(string folder)
    {
        // Encrypt plain-text chats from 1.3 first, before anything waits on the user (e.g. the AGENTS.md question).
        int migrated = SessionStore.MigrateAll();
        foreach (var old in _tabs)
        {
            old.Agent?.Cancel();
            if (old.Agent != null) SaveTab(old);
        }
        _tabs.Clear();
        _tabCounter = 0;
        var tab = AddTab(L.T("New chat"));
        _active = tab;
        _tabContent.Content = tab.Scroll;

        _config.LastFolder = folder;
        _config.Save();
        _folderBtn.Content = "dir: " + ShortPath(folder);
        ToolTip.SetTip(_folderBtn, folder + L.T("\n(click to change)"));
        Title = "RouterCode — " + folder;
        Environment.CurrentDirectory = folder;
        tab.Agent = new Agent(_config, folder, new SessionHost(this, tab));
        await tab.Agent.ResetAsync();
        ActivateTab(tab);
        Welcome();
        Notice(L.F("Project folder: {0}", folder));
        RefreshSidebar();
        ShowEndpointWarning(tab);
        if (migrated > 0)
            Notice(L.F(migrated == 1 ? "Encrypted {0} saved chat file from an older version (it was stored as plain text)." : "Encrypted {0} saved chat files from an older version (they were stored as plain text).", migrated), NoticeKind.Success);
        SetBusy(tab, false);
        _ = RefreshModelCacheIfOld();
        _ = RefreshKeyInfo(force: true);
        if (ChatTab.ImageMain) _ = EnsureImageModels();
        _ = StartProjectExtras(tab);
        if (SessionStore.List(folder).Count > 0)
            Notice(L.T("Saved chats of this project are listed on the left (Ctrl+B shows the list) — click one to reopen it."));
        _input.Focus();
    }

    /// <summary>
    /// Warns in the given tab when the API address isn't OpenRouter's. Shown in every new tab, because the
    /// startup notice lives in a tab that is replaced as soon as a folder opens.
    /// </summary>
    private void ShowEndpointWarning(ChatTab tab)
    {
        if (Agent.Endpoint != "https://openrouter.ai/api/v1")
            Notice(tab, L.F("Using API address {0} (from ROUTERCODE_BASE_URL) — your key is sent there, not to OpenRouter.", Agent.Endpoint), NoticeKind.Warning);
    }

    private static string ShortPath(string path)
    {
        string trimmed = path.TrimEnd('\\');
        string name = Path.GetFileName(trimmed);
        if (name.Length == 0) return path;
        string? parent = Path.GetDirectoryName(trimmed);
        return parent == null ? name : Path.GetFileName(parent) + "\\" + name;
    }

    private static string ShortModel(string model)
        => model.Length > 46 ? model[..45] + "…" : model;

    private async Task AskKey(string message)
    {
        string? key = await new KeyDialog(message).ShowDialog<string?>(this);
        if (key == null)
        {
            if (_config.EffectiveKey == null) Notice(L.T("No API key yet — use /key to set one."), NoticeKind.Warning);
            return;
        }
        _config.ApiKey = key;
        _config.Save();
        if (Config.LastError != null)
        {
            Notice(Config.LastError, NoticeKind.Error);
            return;
        }
        Notice(L.T("API key saved (encrypted for this Windows account on this PC)."), NoticeKind.Success);
        if (Config.KeyFromEnvironment)
            Notice(L.T("OPENROUTER_API_KEY is set and takes priority over the saved key."), NoticeKind.Warning);
        await CheckKey();
        await RefreshKeyInfo(force: true);
        UpdateStatus();
    }

    /// <summary>Asks OpenRouter about the key (works without a project folder) and shows spending, limit and expiry.</summary>
    private async Task CheckKey()
    {
        if (_config.EffectiveKey == null)
        {
            Notice(L.T("No API key yet — use /key to set one."), NoticeKind.Warning);
            return;
        }
        Notice(L.T("Checking the key with OpenRouter…"));
        Agent agent = KeyAgent();
        KeyInfo? info = await agent.KeyInfoAsync();
        if (info == null)
        {
            var (ok, text) = await agent.CheckKey(); // gives the error message
            Notice(text, ok ? NoticeKind.Success : NoticeKind.Error);
        }
        else
        {
            Notice(L.T("Key OK.") + "\n" + KeyInfoText(info), NoticeKind.Success);
            _keyInfo = info;
            _keyInfoAt = DateTime.UtcNow;
            ShowKeyInfo();
        }
        UpdateStatus();
    }

    /// <summary>The model picker (chat and image models in one list); images = start with Output: Image.</summary>
    private async Task ChooseModel(bool images = false)
    {
        var choice = await new ModelDialog(_agent, _config.Model, _config, _config.ImageModel, images, ChatTab.ImageMain).ShowDialog<ModelChoice?>(this);
        if (choice == null) return;
        if (choice.Image)
        {
            SetImageModel(choice.Id);
            return;
        }
        SetModel(choice.Id);
        SetImageMain(false);
        Notice(L.F("Model: {0}", choice.Id), NoticeKind.Success);
        if (ModelCache.Find(choice.Id) is { Tools: false })
            Notice(L.F("{0} can't call tools, so it can chat but not read or edit files.", choice.Id), NoticeKind.Warning);
    }

    private void SetImageModel(string id)
    {
        _config.ImageModel = id;
        _config.RecentImageModels.Remove(id);
        _config.RecentImageModels.Insert(0, id);
        if (_config.RecentImageModels.Count > 5) _config.RecentImageModels.RemoveRange(5, _config.RecentImageModels.Count - 5);
        _config.Save();
        SetImageMain(true);
    }

    /// <summary>Makes the image model (true) or the chat model (false) the main one, for every tab.</summary>
    private void SetImageMain(bool image)
    {
        bool changed = ChatTab.ImageMain != image;
        ChatTab.ImageMain = image;
        _config.ImageMain = image;
        _config.Save();
        if (image)
        {
            Notice(L.F("Main model: {0} (image model). Your messages go straight to it, with no agent in between; each one makes a picture and costs money, and follow-ups edit the last picture. Choose a chat model to go back to the agent.", _config.ImageModel), NoticeKind.Info);
            _ = EnsureImageModels();
        }
        else if (changed)
        {
            Notice(L.F("Main model: {0} — your messages go to the coding agent again.", _config.Model), NoticeKind.Info);
        }
        RebuildTabBar();
        UpdateStatus();
    }

    private string MainModelLabel()
        => ChatTab.ImageMain ? "🖼 " + TextSafety.Clean(_config.ImageModel) : "◆ " + TextSafety.Clean(_config.Model);

    private void SetModel(string model)
    {
        _config.Model = model;
        _config.RecentModels.Remove(model);
        _config.RecentModels.Insert(0, model);
        if (_config.RecentModels.Count > 5) _config.RecentModels.RemoveRange(5, _config.RecentModels.Count - 5);
        _config.Save();
        UpdateStatus();
    }

    private void ToggleWeb()
    {
        const string suffix = ":online";
        string model = _config.Model.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? _config.Model[..^suffix.Length]
            : _config.Model + suffix;
        SetModel(model);
        Notice(model.EndsWith(suffix)
            ? L.T("OpenRouter web search enabled (:online).")
            : L.T("OpenRouter web search disabled."), NoticeKind.Success);
    }

    /// <summary>
    /// The mode belongs to the current tab only: other tabs (including ones working in the background) keep
    /// their own. It is never saved; new tabs start in Manual.
    /// </summary>
    private void SetMode(AgentMode mode)
    {
        if (_agent == null || _agent.Mode == mode) return;
        _agent.Mode = mode;
        Notice(mode switch
        {
            AgentMode.Auto => L.T("Auto mode for this tab: edits and commands inside the project run without asking. Other tabs keep their mode. Shift+Tab or /manual goes back to Manual."),
            AgentMode.AcceptEdits => L.T("Accept edits for this tab: file changes inside the project are applied without asking; commands still ask. Shift+Tab goes back to Manual."),
            AgentMode.Plan => L.T("Plan mode for this tab: the agent only reads and writes a plan — edits and commands are blocked. Shift+Tab goes back to Manual."),
            _ => L.T("Manual mode for this tab: you'll be asked before edits and commands.")
        }, mode is AgentMode.Auto or AgentMode.AcceptEdits ? NoticeKind.Warning : NoticeKind.Info);
        RebuildTabBar();
        UpdateStatus();
    }

    /// <summary>Kept for /auto and /manual style callers.</summary>
    private void SetAuto(bool auto) => SetMode(auto ? AgentMode.Auto : AgentMode.Manual);

    private static string ModeName(AgentMode mode) => mode switch
    {
        AgentMode.Auto => L.T("Auto"),
        AgentMode.AcceptEdits => L.T("Accept edits"),
        AgentMode.Plan => L.T("Plan"),
        _ => L.T("Manual")
    };

    private static string ModeDescription(AgentMode mode) => mode switch
    {
        AgentMode.Auto => L.T("Edits and commands inside the project run without asking"),
        AgentMode.AcceptEdits => L.T("File changes in the project are applied automatically; commands still ask"),
        AgentMode.Plan => L.T("Read-only: investigate and make a plan, no changes"),
        _ => L.T("Always ask before edits and commands")
    };

    private static string ModeMarker(AgentMode mode) => mode switch
    {
        AgentMode.Auto => "⚡ ",
        AgentMode.AcceptEdits => "✎ ",
        AgentMode.Plan => "⌕ ",
        _ => ""
    };

    private static IBrush ModeBrush(AgentMode mode, IBrush normal) => mode switch
    {
        AgentMode.Auto or AgentMode.AcceptEdits => Look.Warn,
        AgentMode.Plan => Look.Blue,
        _ => normal
    };

    private void ShowModeMenu()
    {
        if (_agent == null) return;
        var menu = new MenuFlyout();
        foreach (var mode in new[] { AgentMode.Manual, AgentMode.AcceptEdits, AgentMode.Auto, AgentMode.Plan })
        {
            var captured = mode;
            var header = new StackPanel
            {
                MinWidth = 300,
                Children =
                {
                    new TextBlock
                    {
                        Text = (_agent.Mode == mode ? "✓ " : "   ") + ModeMarker(mode) + ModeName(mode)
                               + (mode == AgentMode.Manual ? "  · " + L.T("default") : ""),
                        FontWeight = FontWeight.DemiBold,
                        Foreground = ModeBrush(mode, Look.TextBrush)
                    },
                    new TextBlock
                    {
                        Text = "   " + ModeDescription(mode),
                        FontSize = 11.5,
                        Foreground = Look.Muted,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 340
                    }
                }
            };
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => SetMode(captured);
            menu.Items.Add(item);
        }
        menu.ShowAt(_modeBtn);
    }

    private static string EffortName(string effort) => effort switch
    {
        "low" => L.T("low"),
        "medium" => L.T("medium"),
        "high" => L.T("high"),
        _ => L.T("default")
    };

    private void SetEffort(string effort)
    {
        _config.ReasoningEffort = effort;
        _config.Save();
        Notice(L.F("Reasoning effort: {0}. It applies to models that support reasoning.", EffortName(effort)), NoticeKind.Success);
        UpdateStatus();
    }

    private void ShowEffortMenu()
    {
        var menu = new MenuFlyout();
        foreach (var (value, description) in new[]
                 {
                     ("", L.T("Whatever the model does by default")),
                     ("low", L.T("Faster and cheaper, less thinking")),
                     ("medium", L.T("Balanced")),
                     ("high", L.T("More thinking for hard problems; slower and costs more"))
                 })
        {
            string captured = value;
            var item = new MenuItem
            {
                Header = new StackPanel
                {
                    MinWidth = 260,
                    Children =
                    {
                        new TextBlock { Text = (_config.ReasoningEffort == value ? "✓ " : "   ") + EffortName(value), FontWeight = FontWeight.DemiBold },
                        new TextBlock { Text = "   " + description, FontSize = 11.5, Foreground = Look.Muted }
                    }
                }
            };
            item.Click += (_, _) => SetEffort(captured);
            menu.Items.Add(item);
        }
        menu.ShowAt(_effortBtn);
    }

    /// <summary>Downloads the model list in the background when the saved copy is missing or over a day old.</summary>
    private async Task RefreshModelCacheIfOld()
    {
        if (_agent == null || _config.EffectiveKey == null) return;
        if (ModelCache.SavedAt is { } saved && DateTime.UtcNow - saved < TimeSpan.FromHours(24)) return;
        try { await _agent.FetchModels(); }
        catch { return; }
        UpdateStatus();
    }

    /// <summary>/fallback · /fallback add id · /fallback remove id · /fallback clear</summary>
    private void SetFallbacks(string arg)
    {
        string[] parts = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        string action = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";
        string id = parts.Length > 1 ? parts[1].Trim() : "";
        if (action is "clear" or "off")
        {
            _config.FallbackModels.Clear();
        }
        else if (action == "add" && id.Length > 0 && !id.Any(char.IsWhiteSpace))
        {
            if (_config.FallbackModels.Count >= Config.MaxFallbacks)
            {
                Notice(L.F("You can have up to {0} fallback models. Remove one first.", Config.MaxFallbacks), NoticeKind.Warning);
                return;
            }
            if (!_config.FallbackModels.Contains(id, StringComparer.OrdinalIgnoreCase)) _config.FallbackModels.Add(id);
        }
        else if (action == "remove" && id.Length > 0)
        {
            _config.FallbackModels.RemoveAll(f => f.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
        else if (action.Length > 0)
        {
            Notice(L.T("Use /fallback add vendor/model, /fallback remove vendor/model or /fallback clear."), NoticeKind.Warning);
            return;
        }
        if (action.Length > 0) _config.Save();
        Notice(_config.FallbackModels.Count == 0
            ? L.T("No fallback models. Add one with /fallback add vendor/model.")
            : L.F("Fallback models, tried in order if {0} fails: {1}", _config.Model, string.Join(" → ", _config.FallbackModels)),
            action.Length > 0 ? NoticeKind.Success : NoticeKind.Info);
    }

    /// <summary>/limit · /limit session 2 · /limit day 5 · /limit off</summary>
    private void SetLimit(string arg)
    {
        string[] parts = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && parts[0].Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            _config.SessionLimit = 0;
            _config.DailyLimit = 0;
        }
        else if (parts.Length == 2 && double.TryParse(parts[1].TrimStart('$').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 0)
        {
            string which = parts[0].ToLowerInvariant();
            if (which is "session" or "sitzung") _config.SessionLimit = value;
            else if (which is "day" or "daily" or "tag") _config.DailyLimit = value;
            else { Notice(L.T("Use /limit session 2, /limit day 5 or /limit off."), NoticeKind.Warning); return; }
        }
        else if (parts.Length > 0)
        {
            Notice(L.T("Use /limit session 2, /limit day 5 or /limit off."), NoticeKind.Warning);
            return;
        }
        if (parts.Length > 0)
        {
            _config.Save();
            SpendGuard.LimitsChanged();
        }
        string session = _config.SessionLimit > 0 ? SpendGuard.Money(_config.SessionLimit) : L.T("off");
        string daily = _config.DailyLimit > 0 ? SpendGuard.Money(_config.DailyLimit) : L.T("off");
        Notice(L.F("Spending limits — session: {0} (spent {1}) · per day: {2} (spent {3} today)",
            session, SpendGuard.Money(SpendGuard.SessionSpent), daily, SpendGuard.Money(SpendGuard.DaySpent(_config))),
            parts.Length > 0 ? NoticeKind.Success : NoticeKind.Info);
        UpdateStatus();
    }

    private static string LanguageName(string language)
        => language == "auto" ? L.T("Automatic (Windows language)")
           : L.Available().FirstOrDefault(l => l.Code == language)?.Name ?? language;

    /// <summary>/lang · /lang fr · /lang list · /lang template</summary>
    private void LanguageCommand(string arg)
    {
        string a = arg.Trim().ToLowerInvariant();
        var available = L.Available();
        if (a == "template")
        {
            try
            {
                string path = L.WriteTemplate();
                Notice(L.F("Written: {0} — translate the values, save it as lang\\xx.json (your language code) and choose it in Settings.", path), NoticeKind.Success);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Notice(L.F("Could not write the template: {0}", ex.Message), NoticeKind.Error);
            }
            return;
        }
        var match = a.Length == 0 ? null
            : a == "auto" ? new L.LanguageInfo("auto", "", "", "", "")
            : available.FirstOrDefault(l => l.Code == a || l.Name.Equals(arg.Trim(), StringComparison.OrdinalIgnoreCase) || l.EnglishName.Equals(arg.Trim(), StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            SetLanguage(match.Code);
            return;
        }
        string list = string.Join("\n", available.Select(l => $"- `/lang {l.Code}` — {l.Name}" + (l.Name != l.EnglishName ? $" ({l.EnglishName})" : "")));
        AddToChat(Card(null, Markdown.Render(L.T("### Languages") + "\n" + list + "\n- `/lang auto` — " + L.T("Automatic (Windows language)")
            + "\n\n" + L.T("`/lang template` writes a file to translate RouterCode into another language (see About)."), Copy)));
    }

    /// <summary>Saves the language and restarts RouterCode in it (open chats are saved on close).</summary>
    private void SetLanguage(string language)
    {
        if (_config.Language == language)
        {
            Notice(L.F("Language is already {0}.", LanguageName(language)));
            return;
        }
        if (_tabs.Any(t => t.Busy || (t.Agent?.Busy ?? false)))
        {
            Notice(L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning);
            return;
        }
        _config.Language = language;
        _config.Save();
        Notice(L.F("Language: {0}. RouterCode restarts to switch…", LanguageName(language)), NoticeKind.Success);
        string? exe = Environment.ProcessPath;
        if (exe == null) return;
        var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
        if (_agent?.Cwd is { } cwd) psi.ArgumentList.Add(cwd);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Close();
            System.Diagnostics.Process.Start(psi);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void ToggleTheme() => SetLightMode(!_config.LightMode);

    private void SetLightMode(bool light)
    {
        if (_config.LightMode == light) return;
        _config.LightMode = light;
        _config.Save();
        Look.SetTheme(light, _config.AccentStyle);
        if (Application.Current != null)
        {
            Application.Current.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
            Look.ApplyFluentAccent(Application.Current, light, _config.AccentStyle);
        }
        UpdateThemeButton();
        Notice(light ? L.T("Light mode on.") : L.T("Dark mode on."), NoticeKind.Success);
    }

    /// <summary>"logo" = Lime / Purple (lime in dark mode, purple in light mode); "orange" = the orange style.</summary>
    private void SetAccent(string style)
    {
        style = style == "orange" ? "orange" : "logo";
        if (_config.AccentStyle == style) return;
        _config.AccentStyle = style;
        _config.Save();
        Look.SetTheme(_config.LightMode, style);
        if (Application.Current != null) Look.ApplyFluentAccent(Application.Current, _config.LightMode, style);
        SyncActiveTab();
        RebuildTabBar();
        Notice(style == "orange" ? L.T("Accent: orange.") : L.T("Accent: Lime / Purple."), NoticeKind.Success);
    }

    private void UpdateThemeButton()
    {
        _themeBtn.Content = _config.LightMode ? "☾" : "☀";
        ToolTip.SetTip(_themeBtn, _config.LightMode ? L.T("Switch to dark mode") : L.T("Switch to light mode"));
    }

    private MenuFlyout BuildMenu()
    {
        return new MenuFlyout
        {
            Items =
            {
                Item(L.T("New conversation"), async () => await NewConversation()),
                Item(L.T("Compact conversation"), async () => await CompactActive()),
                new Separator(),
                Item(L.T("Change project folder…"), async () => await PickFolder()),
                Item(L.T("Choose model…"), async () => await ChooseModel(), false),
                Item(L.T("Settings…"), async () => await ShowSettings(), false),
                Item(L.T("Toggle light/dark mode"), async () => { ToggleTheme(); await Task.CompletedTask; }, false),
                Item(L.T("About RouterCode"), async () => await new AboutDialog().ShowDialog(this), false),
                new Separator(),
                Item(L.T("Set API key…"), async () => await AskKey(L.T("Paste your OpenRouter API key.")), false),
                Item(L.T("Sign in with OpenRouter…"), async () => await AskKey(L.T("Paste an API key, or sign in with OpenRouter below.")), false),
                Item(L.T("Check key and credit"), async () => await CheckKey(), false),
                Item(L.T("Forget saved key"), async () =>
                {
                    _config.ApiKey = null;
                    _config.KeyUnreadable = false;
                    _config.Save();
                    Notice(L.T("Saved key removed for this PC and Windows account."), NoticeKind.Success);
                    UpdateStatus();
                    await Task.CompletedTask;
                }),
                Item(L.T("Forget trusted instruction files"), async () =>
                {
                    _agent?.UntrustAll();
                    if (_agent == null)
                    {
                        _config.TrustedInstructions.Clear();
                        _config.Save();
                    }
                    Notice(L.T("Forgot all \"always load\" answers for AGENTS.md / CLAUDE.md. Start a new conversation to reload without them."), NoticeKind.Success);
                    await Task.CompletedTask;
                }),
                new Separator(),
                Item(L.T("Help"), async () => { Help(); await Task.CompletedTask; }, false)
            }
        };

        MenuItem Item(string header, Func<Task> action, bool waitForIdle = true)
        {
            var item = new MenuItem { Header = header };
            item.Click += async (_, _) =>
            {
                if (waitForIdle && (_agent?.Busy ?? false))
                {
                    Notice(L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning);
                    return;
                }
                await action();
            };
            return item;
        }
    }

    private async Task ShowSettings()
    {
        string styleBefore = _config.AccentStyle;
        string languageBefore = _config.Language;
        if (await new SettingsDialog(_config).ShowDialog<bool>(this))
        {
            if (_config.Language != languageBefore)
            {
                string chosenLanguage = _config.Language;
                _config.Language = languageBefore;
                SetLanguage(chosenLanguage);
                return;
            }
            if (_config.AccentStyle != styleBefore)
            {
                string chosen = _config.AccentStyle;
                _config.AccentStyle = styleBefore;
                SetAccent(chosen);
            }
            if (_agent != null) await _agent.RefreshSystemPromptAsync();
            Notice(L.F("Settings saved: {0}, max {1:N0} tokens per reply.", _config.Shell, _config.MaxTokens), NoticeKind.Success);
            UpdateStatus();
        }
    }

    private void Help()
    {
        var commands = string.Join("\n", _commands.Select(c => $"- `{c.Name}` — {c.Description}"));
        var own = CustomCommands();
        if (own.Count > 0)
            commands += "\n\n" + L.T("**Your own commands** (from .routercode\\commands):") + "\n"
                + string.Join("\n", own.Select(c => $"- `{c.Name}` — {c.Description}"));
        string[] keyboard =
        {
            "- **Enter** sends · **Shift+Enter** adds a line · **Esc** interrupts",
            "- `/auto` turns auto-accept on **for this tab only** · **Shift+Tab** or `/manual` turns it off · **Ctrl+L** new conversation",
            "- **Ctrl+T** new tab · **Ctrl+W** close tab · **Ctrl+Tab** next tab",
            "- **Ctrl+Shift+B** branches the current chat into a new tab",
            "- **Ctrl+K** model picker · **Ctrl+,** settings · **Ctrl+Shift+L** light/dark",
            "- **↑/↓** recalls previous prompts when the input is empty",
            "- Start with `!` to run a shell command yourself; it is not sent to the model",
            "- Drop files or folders into the window to insert an `@path` mention",
            "- **Ctrl+V** with a picture on the clipboard attaches it, for models that can see images",
            "- Start with `# ` to add a note to `AGENTS.md` (project instructions for the agent)",
            "- **↶** under your message restores the files the agent changed since then",
        };
        string[] openRouter =
        {
            "- `/model` lists tool-capable models with context and per-million-token pricing",
            "- `/web` toggles the `:online` web-search variant",
            "- `/status` shows endpoint, key source, folder and session spend",
            "- `AGENTS.md`, `CLAUDE.md` and `ROUTERCODE.md` are loaded only after you approve them",
        };
        AddToChat(Card(null, Markdown.Render(
            L.T("### RouterCode commands") + "\n" + commands
            + "\n\n" + L.T("### Keyboard") + "\n" + string.Join("\n", keyboard.Select(L.T))
            + "\n\n" + L.T("### OpenRouter") + "\n" + string.Join("\n", openRouter.Select(L.T)),
            Copy)));
    }

    private void OnInputKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            if (_slashPanel.IsVisible) AcceptSlash();
            else _ = SafeSend();
        }
        else if (e.Key == Key.Tab && _slashPanel.IsVisible)
        {
            e.Handled = true;
            AcceptSlash();
        }
        else if (e.Key == Key.Up && _slashPanel.IsVisible)
        {
            e.Handled = true;
            MoveSlash(-1);
        }
        else if (e.Key == Key.Down && _slashPanel.IsVisible)
        {
            e.Handled = true;
            MoveSlash(1);
        }
        else if (e.Key == Key.Up && e.KeyModifiers == KeyModifiers.None
                 && (_historyIndex >= 0 || string.IsNullOrEmpty(_input.Text)))
        {
            e.Handled = true;
            History(-1);
        }
        else if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.None && _historyIndex >= 0)
        {
            e.Handled = true;
            History(1);
        }
        else if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
        {
            // text pastes normally; a picture (or copied picture files) is attached
            _ = PastePictures();
        }
        else if (e.Key == Key.Escape && _slashPanel.IsVisible)
        {
            _slashPanel.IsVisible = false;
            e.Handled = true;
        }
    }

    private void UpdateSlashSuggestions()
    {
        string text = _input.Text ?? "";
        if (!text.StartsWith('/') || text.Contains(' ') || text.Length == 0)
        {
            _slashPanel.IsVisible = false;
            return;
        }
        var matches = _commands
            .Concat(CustomCommands().Select(c => new SlashCommand(c.Name, c.Description)))
            .Where(c => c.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0 || (matches.Count == 1
            && matches[0].Name.Equals(text, StringComparison.OrdinalIgnoreCase)))
        {
            _slashPanel.IsVisible = false;
            return;
        }
        _slashList.Items.Clear();
        foreach (var command in matches)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("120,*") };
            grid.Children.Add(new TextBlock
            {
                Text = command.Name,
                Foreground = Look.Accent,
                FontFamily = Look.Mono,
                FontWeight = FontWeight.DemiBold
            });
            var desc = new TextBlock
            {
                Text = command.Description,
                Foreground = Look.Muted,
                FontFamily = Look.Mono,
                FontSize = 12
            };
            Grid.SetColumn(desc, 1);
            grid.Children.Add(desc);
            _slashList.Items.Add(new ListBoxItem { Content = grid, Tag = command });
        }
        _slashList.SelectedIndex = 0;
        _slashPanel.IsVisible = true;
    }

    private void MoveSlash(int delta)
    {
        if (_slashList.ItemCount == 0) return;
        int index = _slashList.SelectedIndex + delta;
        if (index < 0) index = _slashList.ItemCount - 1;
        if (index >= _slashList.ItemCount) index = 0;
        _slashList.SelectedIndex = index;
    }

    private void AcceptSlash()
    {
        if (_slashList.SelectedItem is not ListBoxItem { Tag: SlashCommand command }) return;
        _input.Text = command.Name + " ";
        _input.CaretIndex = _input.Text.Length;
        _slashPanel.IsVisible = false;
        _input.Focus();
    }

    private void History(int delta)
    {
        if (_history.Count == 0) return;
        if (_historyIndex < 0)
        {
            _historyDraft = _input.Text ?? "";
            _historyIndex = _history.Count;
        }
        _historyIndex = Math.Clamp(_historyIndex + delta, 0, _history.Count);
        _input.Text = _historyIndex == _history.Count ? _historyDraft : _history[_historyIndex];
        _input.CaretIndex = _input.Text.Length;
    }

    /// <summary>OnSend for the Enter key: errors become a notice instead of disappearing silently.</summary>
    private async Task SafeSend()
    {
        try { await OnSend(); }
        catch (Exception ex) { Notice(L.F("Unexpected error: {0}", ex.Message), NoticeKind.Error); }
    }

    private async Task OnSend()
    {
        // Capture the tab: the user may switch tabs while this one works, and the busy flag, output and
        // "done" state must go back to the tab that started the work.
        ChatTab tab = _active;
        Agent? agent = tab.Agent;
        string text = (_input.Text ?? "").Trim();
        if (text.Length == 0) return;
        if (tab.Busy || (agent?.Busy ?? false))
        {
            // While the agent works, commands and options still work; a new message waits in the box.
            if (text.StartsWith('/'))
            {
                _history.Add(text);
                _input.Text = "";
                _slashPanel.IsVisible = false;
                await ExecuteSlash(text);
            }
            else
            {
                Notice(tab, L.T("Still working — your message stays in the box. Send it when this reply is done, or press Stop / Esc to interrupt."), NoticeKind.Info);
            }
            return;
        }

        _history.Add(text);
        _historyIndex = -1;
        _historyDraft = "";
        _input.Text = "";
        _slashPanel.IsVisible = false;

        if (text.StartsWith('/'))
        {
            await ExecuteSlash(text);
            return;
        }
        if (agent == null) return;

        if (text.StartsWith("# ") && !tab.ImageMode && tab.Editing == null)
        {
            await AddNote(agent, text[2..].Trim());
            return;
        }

        if (_config.EffectiveKey == null && !text.StartsWith('!'))
        {
            await AskKey(L.T("Paste your OpenRouter API key to start chatting."));
            if (_config.EffectiveKey == null) return;
        }

        if (tab.Editing is { } editing)
        {
            tab.Editing = null;
            UpdateStatus();
            if (!text.StartsWith('!'))
            {
                await Resend(editing, text, agent);
                return;
            }
        }
        tab.StickToBottom = true;
        if (text.StartsWith('!'))
        {
            string command = text[1..].Trim();
            if (command.Length == 0) return;
            AddUser(tab, "$ " + command, true);
            MaybeSetTitle(tab, "$ " + command);
            SetBusy(tab, true);
            try
            {
                string output = await agent.RunUserCommand(command);
                AddToChat(tab, Look.Box(Look.Sel(TextSafety.Clean(output), 12.5, true), null, 420));
            }
            finally
            {
                SetBusy(tab, false);
            }
            return;
        }

        if (tab.ImageMode)
        {
            await SendImageMessage(tab, agent, text);
            return;
        }

        await SendAgentMessage(tab, agent, text);
    }

    private async Task SendAgentMessage(ChatTab tab, Agent agent, string text)
    {
        tab.StickToBottom = true;
        var pictures = tab.Attachments.ToList();
        tab.Attachments.Clear();
        if (pictures.Count > 0 && ModelCache.Find(_config.Model) is { Images: false })
        {
            Notice(tab, L.F("{0} can't see pictures, so the attached pictures were not sent. Choose a model with image input.", _config.Model), NoticeKind.Warning);
            pictures.Clear();
        }
        if (tab.Todos.Count > 0 && tab.Todos.All(t => t.Status == "completed"))
        {
            tab.Todos = Array.Empty<TodoItem>();
            if (tab == _active) RenderTodos();
        }
        await AutoCompactIfNeeded(tab, agent);
        int index = agent.Messages.Count == 0 ? 1 : agent.Messages.Count;
        tab.TurnMessage = index;
        AddUser(tab, text, post: new PostRef(tab, text, index), pictures: pictures);
        MaybeSetTitle(tab, text);
        SetBusy(tab, true);
        try
        {
            await agent.RunTurn(text, pictures);
        }
        catch (Exception ex)
        {
            Notice(tab, L.F("Unexpected error: {0}", ex.Message), NoticeKind.Error);
        }
        finally
        {
            SetBusy(tab, false);
        }
    }

    private async Task CompactActive()
    {
        ChatTab tab = _active;
        Agent? agent = tab.Agent;
        if (agent == null) { Notice(L.T("Open a project folder first.")); return; }
        if (tab.Busy || agent.Busy) { Notice(L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning); return; }
        SetBusy(tab, true);
        try { await agent.Compact(); }
        finally { SetBusy(tab, false); }
        DropCheckpoints(tab, _ => true); // message numbers changed
    }

    /// <summary>The model's context size in tokens, or 0 when unknown.</summary>
    private long ContextSize() => ModelCache.Find(_config.Model)?.Context ?? 0;

    /// <summary>Compacts first when the last request used 80 % or more of the model's context.</summary>
    private async Task AutoCompactIfNeeded(ChatTab tab, Agent agent)
    {
        long size = ContextSize();
        if (!_config.AutoCompact || size <= 0 || agent.LastPrompt < size * 0.8 || agent.Messages.Count <= 3) return;
        Notice(tab, L.F("This chat uses {0}% of the model's context — compacting it before your message (/compact auto off turns this off).",
            Math.Round(100.0 * agent.LastPrompt / size)), NoticeKind.Info);
        SetBusy(tab, true);
        try { await agent.Compact(); }
        finally { SetBusy(tab, false); }
        DropCheckpoints(tab, _ => true);
    }

    private async Task ExecuteSlash(string text)
    {
        string[] parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        string command = parts[0].ToLowerInvariant();
        string arg = parts.Length > 1 ? parts[1].Trim() : "";
        switch (command)
        {
            case "/help":
            case "/?":
                Help();
                break;
            case "/new":
            case "/clear":
                await NewConversation();
                break;
            case "/resume":
                await ShowSessions();
                break;
            case "/branch":
                await BranchActive();
                break;
            case "/branches":
                await ShowSessions();
                break;
            case "/tab":
                if (arg.Equals("close", StringComparison.OrdinalIgnoreCase)) await CloseTab(_active);
                else await NewTab();
                break;
            case "/compact":
                if (arg.StartsWith("auto", StringComparison.OrdinalIgnoreCase))
                {
                    _config.AutoCompact = !arg.EndsWith("off", StringComparison.OrdinalIgnoreCase);
                    _config.Save();
                    Notice(_config.AutoCompact ? L.T("Automatic compaction is on (at 80 % of the context).") : L.T("Automatic compaction is off."), NoticeKind.Success);
                }
                else await CompactActive();
                break;
            case "/init":
                await InitProject();
                break;
            case "/export":
                await ExportChat();
                break;
            case "/permissions":
                ShowPermissions(arg);
                break;
            case "/hooks":
                if (arg.Equals("reload", StringComparison.OrdinalIgnoreCase)) await StartHooks(_active);
                else ShowHooks();
                break;
            case "/about":
                await new AboutDialog().ShowDialog(this);
                break;
            case "/jobs":
                ShowJobs(arg);
                break;
            case "/usage":
                ShowUsage();
                break;
            case "/zoom":
                if (double.TryParse(arg.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out double percent)) SetZoom(percent / 100);
                else Notice(L.F("Zoom: {0} % — /zoom 125 sets it, Ctrl + / Ctrl − / Ctrl+0 change it.", Math.Round(_config.UiScale * 100)), NoticeKind.Info);
                break;
            case "/mcp":
                if (arg.Equals("reload", StringComparison.OrdinalIgnoreCase) || arg.Equals("restart", StringComparison.OrdinalIgnoreCase)) await StartMcp(_active);
                else ShowMcp();
                break;
            case "/model":
                if (arg.Length > 0 && !arg.Any(char.IsWhiteSpace))
                {
                    SetModel(arg);
                    SetImageMain(false);
                }
                else await ChooseModel();
                break;
            case "/login":
            case "/key":
                await AskKey(L.T("Paste your OpenRouter API key."));
                break;
            case "/logout":
                _config.ApiKey = null;
                _config.KeyUnreadable = false;
                _config.Save();
                Notice(L.T("Saved key removed for this PC and Windows account."), NoticeKind.Success);
                break;
            case "/status":
                Notice(L.F("endpoint  {0}\nmodel     {1}\nfolder    {2}\nkey       {3}\nmode      {4}\nstyle     {5}\nlanguage  {6}",
                    Agent.Endpoint, _config.Model, _agent?.Cwd ?? L.T("none"),
                    L.T(Config.KeyFromEnvironment ? "environment" : _config.ApiKey != null ? "saved" : "missing"),
                    ModeName(_agent?.Mode ?? AgentMode.Manual),
                    L.T(_config.AccentStyle == "orange" ? "orange" : "Lime / Purple"),
                    LanguageName(_config.Language) + (_config.Language == "auto" ? " → " + L.NativeName : "")));
                break;
            case "/cost":
                if (_agent == null) Notice(L.T("No session yet."));
                else Notice(L.F("{0:N0} input tokens · {1:N0} output tokens · ${2} total", _agent.TotalIn, _agent.TotalOut, _agent.TotalCost.ToString("0.0000", CultureInfo.InvariantCulture)));
                break;
            case "/folder":
                await PickFolder();
                break;
            case "/auto":
                SetMode(AgentMode.Auto);
                break;
            case "/manual":
                SetMode(AgentMode.Manual);
                break;
            case "/edits":
                SetMode(AgentMode.AcceptEdits);
                break;
            case "/plan":
                SetMode(_agent?.Mode == AgentMode.Plan ? AgentMode.Manual : AgentMode.Plan);
                break;
            case "/mode":
                ShowModeMenu();
                break;
            case "/effort":
                SetEffort(arg.ToLowerInvariant() switch { "low" or "niedrig" => "low", "medium" or "mittel" => "medium", "high" or "hoch" => "high", _ => "" });
                break;
            case "/web":
                ToggleWeb();
                break;
            case "/check":
                await CheckKey();
                break;
            case "/settings":
            case "/config":
                await ShowSettings();
                break;
            case "/theme":
            case "/light":
            case "/dark":
                bool target = command == "/light" || (command == "/theme"
                    && (arg.Equals("light", StringComparison.OrdinalIgnoreCase)
                        || (arg.Length == 0 && !_config.LightMode)));
                if (command == "/dark" || arg.Equals("dark", StringComparison.OrdinalIgnoreCase)) target = false;
                SetLightMode(target);
                break;
            case "/fallback":
            case "/fallbacks":
                SetFallbacks(arg);
                break;
            case "/image":
            case "/img":
                await GenerateImageCommand(arg);
                break;
            case "/image-model":
                await ChooseImageModel();
                break;
            case "/limit":
            case "/budget":
                SetLimit(arg);
                break;
            case "/lang":
            case "/language":
                LanguageCommand(arg);
                break;
            case "/accent":
                if (arg.Equals("orange", StringComparison.OrdinalIgnoreCase)) SetAccent("orange");
                else if (arg.Equals("lime", StringComparison.OrdinalIgnoreCase) || arg.Equals("purple", StringComparison.OrdinalIgnoreCase) || arg.Equals("logo", StringComparison.OrdinalIgnoreCase)) SetAccent("logo");
                else SetAccent(_config.AccentStyle == "orange" ? "logo" : "orange");
                break;
            case "/exit":
            case "/quit":
                Close();
                break;
            default:
                if (FindCustomCommand(command) is { } custom) await RunCustomCommand(custom, arg);
                else Notice(L.F("Unknown command {0}. Type /help for the list.", command), NoticeKind.Warning);
                break;
        }
        UpdateStatus();
    }

    private async Task NewConversation()
    {
        if (_busy || (_agent?.Busy ?? false))
        {
            Notice(L.T("Stop the current task first."), NoticeKind.Warning);
            return;
        }
        _chat.Children.Clear();
        Welcome();
        if (_agent != null)
        {
            SessionStore.Delete(_agent.Cwd, _active.Id);
            _active.Extras.Clear();
            _active.NextImageIndex = 0;
            _active.EditImage = null;
            RefreshSidebar();
            await _agent.ResetAsync();
            _active.Title = L.T("New chat");
            _active.Titled = false;
            DropCheckpoints(_active, _ => true);
            _active.Todos = Array.Empty<TodoItem>();
            RenderTodos();
            RebuildTabBar();
            Notice(L.T("New conversation in this tab."), NoticeKind.Success);
        }
    }

    private void SetBusy(ChatTab tab, bool busy)
    {
        bool changed = tab.Busy != busy;
        tab.Busy = busy;
        if (changed) RefreshSidebar(); // "working…" in the chat list
        if (tab != _active) return;
        _send.Content = busy ? L.T("Stop") : L.T("Send");
        _send.Background = busy ? Look.Error : Look.Accent;
        _send.BorderBrush = busy ? Look.Error : Look.Accent;
        _send.IsEnabled = tab.Agent != null;
        _input.IsEnabled = tab.Agent != null;
        _folderBtn.IsEnabled = !busy;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        _keyStatus.Text = L.T(Config.KeyFromEnvironment ? "key: env" : _config.ApiKey != null ? "key: saved" : "key: missing");
        _keyStatus.Foreground = _config.EffectiveKey == null ? Look.Error : Look.Ok;
        _modelStatus.Text = ChatTab.ImageMain ? ShortModel(_config.ImageModel) : ShortModel(_config.Model)
            + (ModelCache.Find(_config.Model) is { } info
                ? $" · {ModelInfo.Price(info.PriceIn)}/{ModelInfo.Price(info.PriceOut)}"
                : "");
        ToolTip.SetTip(_modelStatus, ModelCache.Find(_config.Model) is { } tip
            ? L.F("{0}: {1} input · {2} output per million tokens", _config.Model, ModelInfo.Price(tip.PriceIn), ModelInfo.Price(tip.PriceOut))
            : null);
        _modelStatus.Foreground = Look.Muted;
        long contextSize = ContextSize();
        double used = _agent == null ? 0.0 : _agent.LastPrompt;
        _contextStatus.Text = contextSize > 0 && !ChatTab.ImageMain
            ? L.F("{0:0.#}k / {1:0}k ctx · {2:0}%", used / 1000.0, contextSize / 1000.0, 100.0 * used / contextSize)
            : L.F("{0:0.#}k ctx", used / 1000.0);
        _contextStatus.Foreground = contextSize > 0 && used >= contextSize * 0.8 ? Look.Warn : Look.Muted;
        string cost = "$" + (_agent?.TotalCost ?? 0).ToString("0.0000", CultureInfo.InvariantCulture);
        if (_config.SessionLimit > 0)
            cost += L.F(" · session {0}/{1}", SpendGuard.Money(SpendGuard.SessionSpent), SpendGuard.Money(_config.SessionLimit));
        if (_config.DailyLimit > 0)
            cost += L.F(" · today {0}/{1}", SpendGuard.Money(SpendGuard.DaySpent(_config)), SpendGuard.Money(_config.DailyLimit));
        _costStatus.Text = cost;
        _costStatus.Foreground = SpendGuard.Blocked(_config) != null ? Look.Error : Look.Muted;
        AgentMode mode = _agent?.Mode ?? AgentMode.Manual;
        _modeStatus.Text = ModeMarker(mode) + ModeName(mode);
        _modeStatus.Foreground = ModeBrush(mode, Look.Muted);
        _modeBtn.Content = ModeMarker(mode) + ModeName(mode) + " ▾";
        _modeBtn.Foreground = ModeBrush(mode, Look.Muted);
        _effortBtn.Content = L.F("effort: {0} ▾", EffortName(_config.ReasoningEffort));
        _effortBtn.IsVisible = ModelCache.Find(_config.Model)?.Reasoning != false;
        int running = Tools.Jobs.Count(j => j.Running);
        if (running > 0)
        {
            _modeStatus.Text += "  ·  " + L.F("⚙ {0} running (/jobs)", running);
        }
        bool customEndpoint = Agent.Endpoint != "https://openrouter.ai/api/v1";
        _endpointStatus.Text = customEndpoint ? "API: " + Agent.Endpoint : "OpenRouter · /help";
        _endpointStatus.Foreground = customEndpoint ? Look.Warn : Look.Muted;
        _modelBtn.Content = Look.Label(MainModelLabel());
        foreach (var w in _welcomeLines) FillWelcome(w.Tab, w.Model, w.Mode);
        SyncImageComposer();
    }

    private async void Copy(string text)
    {
        try
        {
            if (Clipboard != null)
            {
                await Clipboard.SetTextAsync(text);
                Notice(L.T("Copied to clipboard."), NoticeKind.Success);
            }
        }
        catch
        {
            // clipboard may be unavailable
        }
    }
}
