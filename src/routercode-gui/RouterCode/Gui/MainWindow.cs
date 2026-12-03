// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace RouterCode.Gui;

internal sealed partial class MainWindow : Window, IAgentHost
{
    private sealed class ToolView : IToolView
    {
        private readonly TextBlock _status;
        private readonly TextBlock _summary;
        private readonly Expander _details;
        private readonly SelectableTextBlock _output;
        private readonly Border _card;

        public ToolView(TextBlock status, TextBlock summary, Expander details,
            SelectableTextBlock output, Border card)
        {
            _status = status;
            _summary = summary;
            _details = details;
            _output = output;
            _card = card;
        }

        public void Done(string result, bool error)
        {
            string text = TextSafety.Clean(result);
            _status.Text = error ? "✗" : "✓";
            _status.Foreground = error ? Look.Error : Look.Ok;
            string[] lines = text.Split('\n');
            string first = lines.FirstOrDefault(l => l.Trim().Length > 0) ?? "";
            _summary.Text = "  ⎿  " + (first.Length > 150 ? first[..150] + "…" : first)
                            + (lines.Length > 1 ? L.F("   (+{0} lines)", lines.Length - 1) : "");
            if (error) _summary.Foreground = Look.Error;
            _summary.IsVisible = text.Length > 0;
            _output.Text = text;
            _details.IsVisible = lines.Length > 1 || text.Length > 150;
            if (error) _card.BorderBrush = Look.Error;
        }
    }

    private sealed record SlashCommand(string Name, string Description);

    private readonly Config _config;
    private readonly string[] _args;
    private readonly List<ChatTab> _tabs = new();
    private ChatTab _active = null!;
    private readonly StackPanel _tabBar = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly ContentControl _tabContent = new();

    private readonly TextBox _input;
    private readonly Button _send;
    private readonly Button _folderBtn;
    private readonly Button _modelBtn;
    private readonly Button _menuBtn;
    private readonly Button _themeBtn;
    private readonly TextBlock _keyStatus;
    private readonly TextBlock _creditStatus;
    private readonly Control _creditSeparator;
    private readonly TextBlock _modelStatus;
    private readonly TextBlock _contextStatus;
    private readonly TextBlock _costStatus;
    private readonly TextBlock _modeStatus;
    private readonly TextBlock _endpointStatus;
    private readonly Button _modeBtn;
    private readonly Button _effortBtn;
    /// <summary>Content arrived while the window was in the background (scroll down when it comes back).</summary>
    private bool _newWhileAway;
    private readonly Border _slashPanel;
    private readonly ListBox _slashList;

    private Agent? _agent => _active?.Agent;
    private StackPanel _chat => _active.Chat;
    private ScrollViewer _scroll => _active.Scroll;
    private bool _busy
    {
        get => _active?.Busy ?? false;
        set { if (_active != null) _active.Busy = value; }
    }
    private bool _stickToBottom
    {
        get => _active?.StickToBottom ?? true;
        set { if (_active != null) _active.StickToBottom = value; }
    }
    private StackPanel? _assistant
    {
        get => _active?.Assistant;
        set { if (_active != null) _active.Assistant = value; }
    }
    private Expander? _reasonExpander
    {
        get => _active?.ReasonExpander;
        set { if (_active != null) _active.ReasonExpander = value; }
    }
    private SelectableTextBlock? _reasonText
    {
        get => _active?.ReasonText;
        set { if (_active != null) _active.ReasonText = value; }
    }
    private SelectableTextBlock? _liveText
    {
        get => _active?.LiveText;
        set { if (_active != null) _active.LiveText = value; }
    }
    private StringBuilder _reasonBuf => _active.ReasonBuf;
    private StringBuilder _textBuf => _active.TextBuf;
    private List<string> _history => _active.History;
    private int _historyIndex
    {
        get => _active?.HistoryIndex ?? -1;
        set { if (_active != null) _active.HistoryIndex = value; }
    }
    private string _historyDraft
    {
        get => _active?.HistoryDraft ?? "";
        set { if (_active != null) _active.HistoryDraft = value; }
    }

    private readonly List<SlashCommand> _commands = new()
    {
        new("/help", L.T("Show commands and keyboard shortcuts")),
        new("/model", L.T("Choose an OpenRouter model, or /model vendor/model")),
        new("/key", L.T("Set or replace your OpenRouter API key")),
        new("/login", L.T("Sign in with OpenRouter (creates a key for RouterCode) or paste a key")),
        new("/status", L.T("Show connection, model, folder and session status")),
        new("/cost", L.T("Show tokens and spend for this session")),
        new("/image", L.T("Generate an image: /image a red fox, or /image 16:9 a lighthouse")),
        new("/image-model", L.T("Choose the image model (GPT Image, FLUX, Seedream …)")),
        new("/limit", L.T("Spending limits: /limit session 2, /limit day 5, /limit off")),
        new("/fallback", L.T("Fallback models: /fallback add vendor/model, /fallback clear")),
        new("/compact", L.T("Summarize the conversation to free context; /compact auto on|off")),
        new("/init", L.T("Let the agent write AGENTS.md: a guide to this project for coding agents")),
        new("/export", L.T("Save this chat as a Markdown file")),
        new("/permissions", L.T("Saved permissions for this project: /permissions remove 2, /permissions clear")),
        new("/mcp", L.T("MCP servers and their tools; /mcp reload restarts them")),
        new("/about", L.T("About RouterCode: version, credits, languages")),
        new("/jobs", L.T("Background commands the agent started; /jobs stop 2")),
        new("/usage", L.T("Spending per day and model")),
        new("/zoom", L.T("Interface size: /zoom 125 (also Ctrl + / Ctrl − / Ctrl+0)")),
        new("/hooks", L.T("Hooks: commands that run before/after tools and messages; /hooks reload")),
        new("/new", L.T("Start a fresh conversation in this chat")),
        new("/resume", L.T("List and reopen saved conversations for this project")),
        new("/branch", L.T("Branch this conversation into a new chat")),
        new("/branches", L.T("List all chats and branches for this project")),
        new("/tab", L.T("Open a new chat, or /tab close to close this one")),
        new("/folder", L.T("Change the project folder")),
        new("/auto", L.T("Auto-approve in-project edits and commands in this tab only")),
        new("/manual", L.T("Ask before edits and commands")),
        new("/edits", L.T("Accept file edits in the project automatically; commands still ask")),
        new("/plan", L.T("Plan mode: read-only, the agent makes a plan first")),
        new("/effort", L.T("Reasoning effort: /effort low, medium, high or default")),
        new("/web", L.T("Toggle OpenRouter web search (:online) for this model")),
        new("/check", L.T("Check your OpenRouter key and credit")),
        new("/settings", L.T("Shell, token limit and provider routing")),
        new("/theme", L.T("Switch between dark and light mode")),
        new("/accent", L.T("Accent colour: /accent lime (lime / purple) or /accent orange")),
        new("/lang", L.T("Interface language: /lang fr, /lang auto, /lang list, /lang template")),
        new("/logout", L.T("Forget the saved API key on this PC")),
        new("/exit", L.T("Close RouterCode"))
    };

    public MainWindow(string[] args)
    {
        _args = args;
        _config = Config.Load();
        Look.SetTheme(_config.LightMode, _config.AccentStyle);

        Title = "RouterCode";
        Width = 1180;
        Height = 850;
        MinWidth = 720;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;
        FontSize = 13;

        _folderBtn = Look.TopButton(L.T("choose folder…"));
        _folderBtn.Click += async (_, _) => await PickFolder();
        ToolTip.SetTip(_folderBtn, L.T("Choose the project folder"));

        ChatTab.ImageMain = _config.ImageMain;
        _modelBtn = Look.TopButton(MainModelLabel());
        _modelBtn.Foreground = Look.TextBrush;
        _modelBtn.Click += async (_, _) => await ChooseModel();
        ToolTip.SetTip(_modelBtn, L.T("Choose an OpenRouter model"));

        _menuBtn = Look.TopButton("⋯");
        _menuBtn.FontSize = 17;
        _menuBtn.Flyout = BuildMenu();
        ToolTip.SetTip(_menuBtn, L.T("Menu"));

        _themeBtn = Look.TopButton(_config.LightMode ? "☾" : "☀");
        _themeBtn.Click += (_, _) => ToggleTheme();
        ToolTip.SetTip(_themeBtn, _config.LightMode ? L.T("Switch to dark mode") : L.T("Switch to light mode"));

        var sidebarToggle = Look.TopButton("◧");
        sidebarToggle.FontSize = 16;
        sidebarToggle.Click += (_, _) => ToggleSidebar();
        ToolTip.SetTip(sidebarToggle, L.T("Show or hide the chat list (Ctrl+B)"));
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                sidebarToggle,
                Look.AppLogo(30),
                new TextBlock { Text = "routercode", FontFamily = Look.Mono, FontSize = 16,
                    FontWeight = FontWeight.DemiBold, Foreground = Look.TextBrush,
                    VerticalAlignment = VerticalAlignment.Center },
                Look.Badge("OpenRouter", Look.Accent, Look.AccentSoft),
                Look.Separator(),
                _folderBtn
            }
        };
        var rightHeader = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _themeBtn, _modelBtn, _menuBtn }
        };
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(rightHeader, 1);
        headerGrid.Children.Add(brand);
        headerGrid.Children.Add(rightHeader);
        var header = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 9),
            Child = headerGrid
        };

        var tabScroll = new ScrollViewer
        {
            Content = _tabBar,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var tabBarHost = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(10, 5),
            Child = tabScroll
        };

        _input = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 48,
            MaxHeight = 210,
            FontSize = 14,
            FontFamily = Look.Mono,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Look.TextBrush,
            CaretBrush = Look.Accent,
            Watermark = L.T("Message RouterCode…  (drop files here to @mention them)"),
            IsEnabled = false,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(10, 6, 10, 6)
        };
        _input.AddHandler(InputElement.KeyDownEvent, OnInputKey, RoutingStrategies.Tunnel);
        _input.TextChanged += (_, _) =>
        {
            if (_active != null) _active.Draft = _input.Text ?? "";
            UpdateSlashSuggestions();
        };

        _send = new Button
        {
            Content = L.T("Send"),
            MinWidth = 82,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Look.Accent,
            Foreground = Look.OnAccent,
            BorderBrush = Look.Accent,
            FontWeight = FontWeight.DemiBold,
            IsEnabled = false
        };
        _send.Click += async (_, _) =>
        {
            if (_active.Busy || (_agent?.Busy ?? false))
            {
                _agent?.Cancel();
                _active.ImageCts?.Cancel();
            }
            else await OnSend();
        };

        var composerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var prompt = new TextBlock
        {
            Text = "›",
            FontFamily = Look.Mono,
            FontSize = 24,
            FontWeight = FontWeight.Bold,
            Foreground = Look.Accent,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(_input, 1);
        Grid.SetColumn(_send, 2);
        composerGrid.Children.Add(prompt);
        composerGrid.Children.Add(_input);
        composerGrid.Children.Add(_send);

        _modeBtn = Look.TopButton("");
        _modeBtn.FontSize = 11.5;
        _modeBtn.Padding = new Thickness(8, 2);
        _modeBtn.Click += (_, _) => ShowModeMenu();
        ToolTip.SetTip(_modeBtn, L.T("How much the agent may do without asking (this tab)"));
        _effortBtn = Look.TopButton("");
        _effortBtn.FontSize = 11.5;
        _effortBtn.Padding = new Thickness(8, 2);
        _effortBtn.Click += (_, _) => ShowEffortMenu();
        ToolTip.SetTip(_effortBtn, L.T("Reasoning effort, for models that support reasoning"));
        var composerHint = new TextBlock
        {
            Text = L.T("Enter send · Shift+Enter newline · ! shell · / commands · @file · drop files · Ctrl+T new chat · Ctrl+Shift+B branch"),
            FontFamily = Look.Mono,
            FontSize = 11,
            Foreground = Look.Subtle,
            Margin = new Thickness(27, 7, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var composer = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.LineBright,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(13, 8, 9, 8),
            Child = new StackPanel { Children = { BuildTodoPanel(), BuildEditingStrip(), BuildEditChip(), BuildAttachStrip(), composerGrid, BottomRow(composerHint, _attachBtn = BuildAttachButton(), _transparentBox = BuildTransparentBox(), _effortBtn, _modeBtn) } }
        };
        var composerHost = new Border
        {
            Padding = new Thickness(20, 8, 20, 12),
            Child = composer
        };

        _slashList = new ListBox
        {
            MaxHeight = 250,
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(1),
            Foreground = Look.TextBrush,
            FontFamily = Look.Mono,
            FontSize = 12.5
        };
        Look.SoftSelection(_slashList);
        _slashList.DoubleTapped += (_, _) => AcceptSlash();
        _slashPanel = new Border
        {
            Margin = new Thickness(20, 0, 20, 2),
            Child = _slashList,
            IsVisible = false
        };

        _keyStatus = StatusText(L.T("key: …"));
        _creditStatus = StatusText("");
        _creditStatus.IsVisible = false;
        _creditSeparator = Look.Separator();
        _creditSeparator.IsVisible = false;
        _modelStatus = StatusText("");
        _contextStatus = StatusText("");
        _costStatus = StatusText("");
        _modeStatus = StatusText("");
        // Clipped, so a long model name never runs under the right-hand text
        var statusLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9,
            ClipToBounds = true,
            Children =
            {
                new TextBlock { Text = "●", Foreground = Look.Ok, FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center },
                _keyStatus, _creditSeparator, _creditStatus, Look.Separator(), _modelStatus, Look.Separator(),
                _contextStatus, Look.Separator(), _costStatus, Look.Separator(), _modeStatus
            }
        };
        var statusRight = _endpointStatus = StatusText("OpenRouter · /help");
        var statusGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(statusRight, 1);
        statusRight.Margin = new Thickness(16, 0, 0, 0);
        statusGrid.Children.Add(new Border { ClipToBounds = true, Child = statusLeft });
        statusGrid.Children.Add(statusRight);
        var statusBar = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(15, 5),
            Child = statusGrid
        };

        // Header on top; below it the chat sidebar (left) and the chat area (right).
        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto") };
        Grid.SetRow(_tabContent, 1);
        Grid.SetRow(_slashPanel, 2);
        Grid.SetRow(composerHost, 3);
        Grid.SetRow(statusBar, 4);
        main.Children.Add(tabBarHost);
        main.Children.Add(_tabContent);
        main.Children.Add(_slashPanel);
        main.Children.Add(composerHost);
        main.Children.Add(statusBar);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(main, 1);
        body.Children.Add(BuildSidebar());
        body.Children.Add(main);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(body, 1);
        root.Children.Add(header);
        root.Children.Add(body);
        _zoomHost = new LayoutTransformControl { Child = root };
        Content = _zoomHost;
        if (Math.Abs(_config.UiScale - 1.0) > 0.001) SetZoom(_config.UiScale, announce: false);

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnFileDragOver, RoutingStrategies.Bubble, true);
        AddHandler(DragDrop.DropEvent, OnFilesDropped, RoutingStrategies.Bubble, true);

        AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift && _agent != null)
            {
                // Shift+Tab only ever moves towards safer modes: Auto/Accept edits -> Manual, Manual <-> Plan.
                SetMode(_agent.Mode switch
                {
                    AgentMode.Manual => AgentMode.Plan,
                    _ => AgentMode.Manual
                });
                e.Handled = true;
            }
            else if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control)
            {
                // handled here because focus navigation would otherwise consume Ctrl+Tab
                NextTab();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        KeyDown += async (_, e) => await OnWindowKey(e);
        Closing += (_, _) =>
        {
            McpHub.StopAll();
            Tools.StopAllJobs();
            foreach (var tab in _tabs)
            {
                tab.Agent?.Cancel();
                if (tab.Agent != null && !tab.Busy) SaveTab(tab);
            }
        };
        Opened += async (_, _) => await Startup();
        Activated += (_, _) =>
        {
            if (_active == null) return;
            if (_newWhileAway || _active.StickToBottom)
            {
                _active.StickToBottom = true;
                var scroll = _active.Scroll;
                Dispatcher.UIThread.Post(() => scroll.ScrollToEnd(), DispatcherPriority.Background);
                DispatcherTimer.RunOnce(() => scroll.ScrollToEnd(), TimeSpan.FromMilliseconds(150));
            }
            _newWhileAway = false;
        };

        EnsureInitialTab();
        RebuildTabBar();
        UpdateStatus();
    }

    private static Grid BottomRow(Control hint, params Control[] right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var c in right) buttons.Children.Add(c);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(hint);
        grid.Children.Add(buttons);
        return grid;
    }

    private static TextBlock StatusText(string text) => new()
    {
        Text = text,
        FontFamily = Look.Mono,
        FontSize = 11,
        Foreground = Look.Muted,
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private async Task OnWindowKey(KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.Key == Key.Escape && ((_agent?.Busy ?? false) || _active.ImageCts != null))
        {
            _agent?.Cancel();
            _active.ImageCts?.Cancel();
            e.Handled = true;
        }
        else if (ctrl && e.Key is Key.OemPlus or Key.Add)
        {
            SetZoom(_config.UiScale + 0.1);
            e.Handled = true;
        }
        else if (ctrl && e.Key is Key.OemMinus or Key.Subtract)
        {
            SetZoom(_config.UiScale - 0.1);
            e.Handled = true;
        }
        else if (ctrl && e.Key is Key.D0 or Key.NumPad0)
        {
            SetZoom(1.0);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.T)
        {
            await NewTab();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.W)
        {
            await CloseTab(_active);
            e.Handled = true;
        }
        else if (ctrl && shift && e.Key == Key.B)
        {
            await BranchActive();
            e.Handled = true;
        }
        else if (ctrl && !shift && e.Key == Key.B)
        {
            ToggleSidebar();
            e.Handled = true;
        }
        else if (ctrl && shift && e.Key == Key.L)
        {
            ToggleTheme();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.L)
        {
            await NewConversation();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.K)
        {
            await ChooseModel();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.OemComma)
        {
            await ShowSettings();
            e.Handled = true;
        }
    }
}
