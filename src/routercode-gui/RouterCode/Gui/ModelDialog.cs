// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>What the model picker returns: a chat model for the agent, or an image model.</summary>
internal sealed record ModelChoice(string Id, bool Image);

/// <summary>
/// One list of all OpenRouter models, like OpenRouter's own picker: chat models and image models together,
/// with Input / Output / Provider filters, Free, Reasoning and Hide unavailable, and All / Favourites / Recent.
/// </summary>
internal sealed class ModelDialog : Window
{
    /// <summary>One row: a chat model (Chat) or an image model (Img).</summary>
    private sealed record Entry(string Id, string Name, long Created, ModelInfo? Chat, ImageModel? Img)
    {
        public bool IsImage => Img != null;
        public string Provider => Id.Contains('/') ? Id[..Id.IndexOf('/')] : Id;
        public IReadOnlyList<string> Inputs => Chat?.Inputs ?? (Img!.MaxReferences > 0 ? new[] { "text", "image" } : new[] { "text" });
        public IReadOnlyList<string> Outputs => Chat?.Outputs ?? new[] { "image" };
        /// <summary>Usable here: image models always; chat models only with tool calls (the agent needs them).</summary>
        public bool Usable => Img != null || Chat!.Tools;
        public bool Free => Chat is { PriceIn: 0, PriceOut: 0 };
        public double? TotalPrice => Chat is { PriceIn: >= 0, PriceOut: >= 0 } c ? c.PriceIn + c.PriceOut : null;
    }

    private static readonly (string Key, string Label)[] InputKinds =
        { ("text", L.T("Text")), ("image", L.T("Image")), ("file", L.T("File")), ("audio", L.T("Audio")), ("video", L.T("Video")) };
    private static readonly (string Key, string Label)[] OutputKinds =
        { ("text", L.T("Text")), ("image", L.T("Image")), ("audio", L.T("Audio")), ("video", L.T("Video")) };

    private readonly ListBox _list = new()
    {
        Background = Look.Panel,
        BorderBrush = Look.Line,
        BorderThickness = new Thickness(1),
        Foreground = Look.TextBrush,
        FontFamily = Look.Mono,
        FontSize = 12.5
    };

    private readonly TextBox _filter = new()
    {
        Watermark = L.T("Search models, or type any model id (vendor/model:online)"),
        FontFamily = Look.Mono,
        FontSize = 13
    };

    private readonly TextBlock _status = Look.MutedText(L.T("Loading models…"));
    private readonly TextBlock _count = new() { FontSize = 12, Foreground = Look.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
    private List<ModelInfo> _chat = new();
    private List<ImageModel> _images = new();
    private List<Entry> _entries = new();
    private readonly string _current;
    private readonly string _currentImage;
    private readonly Config? _config;
    /// <summary>Shown after the model count, e.g. " · saved list from 02.12. 21:30".</summary>
    private string _sourceNote = "";

    // Sort: value saved in routercode.json, label shown in the dropdown.
    private static readonly string[] SortValues = { "newest", "low", "high", "context" };
    private readonly ComboBox _sort = new()
    {
        ItemsSource = new[] { L.T("Newest"), L.T("Price (low)"), L.T("Price (high)"), L.T("Context (largest)") },
        FontFamily = Look.Mono,
        FontSize = 13,
        MinWidth = 160,
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Stretch
    };

    // Filters (not saved)
    private readonly HashSet<string> _inputs = new();
    private readonly HashSet<string> _outputs = new();
    private string? _provider;
    private readonly Button _inputBtn = FilterButton();
    private readonly Button _outputBtn = FilterButton();
    private readonly Button _providerBtn = FilterButton();
    private readonly ToggleButton _free = Toggle(L.T("Free"), L.T("Only models that cost nothing"));
    private readonly ToggleButton _reasoning = Toggle(L.T("Reasoning"), L.T("Only models that support reasoning (thinking)"));
    private readonly ToggleButton _hideUnavailable = Toggle(L.T("Hide unavailable"),
        L.T("Hide chat models RouterCode can't use as the agent (no tool calling). Image models are always usable."));

    // Tabs
    private string _tab = "all";
    private readonly Button _tabAll = TabButton(L.T("All"));
    private readonly Button _tabFav = TabButton(L.T("★ Favourites"));
    private readonly Button _tabRecent = TabButton(L.T("Recent"));

    private readonly bool _mainIsImage;

    public ModelDialog(Agent? agent, string current, Config? config = null, string? currentImage = null, bool imagesFirst = false, bool mainIsImage = false)
    {
        _mainIsImage = mainIsImage;
        _current = current;
        _currentImage = currentImage ?? "";
        _config = config;
        Look.SoftSelection(_list);
        if (imagesFirst) _outputs.Add("image");
        _hideUnavailable.IsChecked = true;
        _free.IsChecked = config?.ModelSort == "free"; // 1.10 had "Free" as a sort
        _sort.SelectedIndex = Math.Max(0, Array.IndexOf(SortValues, config?.ModelSort ?? "newest"));
        ToolTip.SetTip(_sort, L.T("Price = input + output price per token; unknown prices last"));
        _sort.SelectionChanged += (_, _) =>
        {
            if (_config != null)
            {
                _config.ModelSort = SortValues[Math.Clamp(_sort.SelectedIndex, 0, SortValues.Length - 1)];
                _config.Save();
            }
            Fill();
        };
        foreach (var t in new[] { _free, _reasoning, _hideUnavailable }) t.IsCheckedChanged += (_, _) => { Paint(t); Fill(); };
        _inputBtn.Click += (_, _) => ShowKinds(_inputBtn, InputKinds, _inputs, "input");
        _outputBtn.Click += (_, _) => ShowKinds(_outputBtn, OutputKinds, _outputs, "output");
        _providerBtn.Click += (_, _) => ShowProviders();
        ToolTip.SetTip(_inputBtn, L.T("What the model accepts"));
        ToolTip.SetTip(_outputBtn, L.T("What the model makes — Image shows the image models"));
        SelectTab("all");
        _tabAll.Click += (_, _) => SelectTab("all");
        _tabFav.Click += (_, _) => SelectTab("fav");
        _tabRecent.Click += (_, _) => SelectTab("recent");

        Title = L.T("OpenRouter models");
        Width = 820;
        Height = 700;
        MinWidth = 640;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;

        var use = DialogParts.Btn(L.T("Use model"), true);
        var cancel = DialogParts.Btn(L.T("Cancel"));
        use.Click += (_, _) => Choose();
        cancel.Click += (_, _) => Close(null);
        _list.DoubleTapped += (_, _) => Choose();
        _filter.TextChanged += (_, _) => Fill();
        _filter.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Return) Choose();
            if (e.Key == Key.Escape) Close(null);
        };

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto,Auto"),
            Margin = new Thickness(16)
        };
        void Put(Control c, int row) { Grid.SetRow(c, row); grid.Children.Add(c); }

        Put(Look.Text(L.T("Choose an OpenRouter model"), 18, 1, FontWeight.DemiBold), 0);
        var subtitle = Look.MutedText(L.T("Chat models run the agent; image models are used by image mode, /image and the agent's image tool. Prices are per 1M tokens."));
        subtitle.Margin = new Thickness(0, 3, 0, 10);
        subtitle.TextWrapping = TextWrapping.Wrap;
        Put(subtitle, 1);

        var searchRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetColumn(_count, 1);
        Grid.SetColumn(_sort, 2);
        searchRow.Children.Add(_filter);
        searchRow.Children.Add(_count);
        searchRow.Children.Add(_sort);
        Put(searchRow, 2);

        var separator = new Border { Width = 1, Background = Look.Line, Margin = new Thickness(4, 4) };
        var filterRow = new WrapPanel
        {
            Margin = new Thickness(0, 8, 0, 0),
            Children = { _inputBtn, _outputBtn, _providerBtn, separator, _free, _reasoning, _hideUnavailable }
        };
        Put(filterRow, 3);

        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 10, 0, 0), Children = { _tabAll, _tabFav, _tabRecent } };
        Put(tabRow, 4);
        _status.Margin = new Thickness(2, 6);
        Put(_status, 5);
        Put(_list, 6);
        var hint = Look.MutedText(L.T("Tip: append :online to any chat model id for OpenRouter web search, e.g. anthropic/claude-sonnet-4.5:online"), 11.5);
        hint.Margin = new Thickness(0, 8, 0, 0);
        Put(hint, 7);
        var buttons = DialogParts.Buttons(use, cancel);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Margin = new Thickness(0, 10, 0, 0);
        Put(buttons, 8);
        Content = grid;
        PaintFilters();

        Opened += async (_, _) =>
        {
            _filter.Focus();
            bool cached = ModelCache.Models.Count > 0;
            string savedAt = ModelCache.SavedAt?.ToLocalTime().ToString(L.Code == "en" ? "yyyy-MM-dd HH:mm" : "g", L.Code == "en" ? CultureInfo.InvariantCulture : L.Culture) ?? "";
            if (cached)
            {
                _chat = ModelCache.Models.ToList();
                _sourceNote = L.F(" · saved list from {0}, updating…", savedAt);
                Rebuild();
            }
            if (agent == null)
            {
                if (!cached) _status.Text = L.T("Open a project folder first to load the model list; you can still type a model id.");
                else { _sourceNote = L.F(" · saved list from {0}", savedAt); Fill(); }
                return;
            }
            Task<List<ImageModel>> images = agent.FetchImageModels();
            try
            {
                _chat = await agent.FetchModels();
                _sourceNote = "";
            }
            catch (Exception ex)
            {
                _sourceNote = cached
                    ? L.F(" · couldn't update ({0}); showing the saved list from {1}", TextSafety.Clean(ex.Message), savedAt)
                    : "";
                if (!cached) _status.Text = L.F("Could not load models: {0} — you can still type a model id.", TextSafety.Clean(ex.Message));
            }
            try
            {
                _images = await images;
            }
            catch
            {
                // without the image list only chat models are shown
            }
            Rebuild();
        };
    }

    // ---------- controls ----------

    private static Button FilterButton() => new()
    {
        FontSize = 12.5,
        Padding = new Thickness(10, 4),
        Margin = new Thickness(0, 0, 6, 4),
        Background = Look.Panel,
        BorderBrush = Look.Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(6),
        Foreground = Look.TextBrush
    };

    private static ToggleButton Toggle(string text, string tip)
    {
        var t = new ToggleButton
        {
            Content = text,
            FontSize = 12.5,
            Padding = new Thickness(10, 4),
            Margin = new Thickness(0, 0, 6, 4),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6)
        };
        ToolTip.SetTip(t, tip);
        Paint(t);
        return t;
    }

    private static Button TabButton(string text) => new()
    {
        Content = text,
        FontSize = 13,
        Padding = new Thickness(10, 4),
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0, 0, 0, 2),
        CornerRadius = new CornerRadius(0)
    };

    /// <summary>On: accent background (like OpenRouter's purple pill); off: plain.</summary>
    private static void Paint(ToggleButton t)
    {
        bool on = t.IsChecked == true;
        t.Background = on ? Look.Accent : Look.Panel;
        t.Foreground = on ? Look.OnAccent : Look.TextBrush;
        t.BorderBrush = on ? Look.Accent : Look.Line;
    }

    private void PaintFilters()
    {
        string Names(HashSet<string> set, (string Key, string Label)[] kinds)
            => string.Join(", ", kinds.Where(k => set.Contains(k.Key)).Select(k => k.Label));
        void Set(Button b, string label, string chosen)
        {
            bool on = chosen.Length > 0;
            b.Content = Look.Label(on ? label + ": " + chosen + "  ▾" : label + "  ▾");
            b.Foreground = on ? Look.Accent : Look.TextBrush;
            b.BorderBrush = on ? Look.Accent : Look.Line;
        }
        Set(_inputBtn, L.T("Input"), Names(_inputs, InputKinds));
        Set(_outputBtn, L.T("Output"), Names(_outputs, OutputKinds));
        Set(_providerBtn, L.T("Provider"), _provider ?? "");
        Avalonia.Automation.AutomationProperties.SetName(_inputBtn, L.T("Input"));
        Avalonia.Automation.AutomationProperties.SetName(_outputBtn, L.T("Output"));
        Avalonia.Automation.AutomationProperties.SetName(_providerBtn, L.T("Provider"));
    }

    private void SelectTab(string tab)
    {
        _tab = tab;
        foreach (var (button, key) in new[] { (_tabAll, "all"), (_tabFav, "fav"), (_tabRecent, "recent") })
        {
            bool on = key == tab;
            button.Foreground = on ? Look.Accent : Look.Muted;
            button.BorderBrush = on ? Look.Accent : Brushes.Transparent;
            button.Background = Brushes.Transparent;
        }
        Fill();
    }

    /// <summary>Input/Output menu: tick the kinds a model must support (kinds no model has are greyed out).</summary>
    private void ShowKinds(Button anchor, (string Key, string Label)[] kinds, HashSet<string> chosen, string side)
    {
        var flyout = new MenuFlyout();
        foreach (var (key, label) in kinds)
        {
            bool any = _entries.Any(e => (side == "input" ? e.Inputs : e.Outputs).Contains(key));
            var item = new MenuItem
            {
                Header = label,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = chosen.Contains(key),
                IsEnabled = any || chosen.Contains(key) || _entries.Count == 0
            };
            item.Click += (_, _) =>
            {
                if (!chosen.Remove(key)) chosen.Add(key);
                item.IsChecked = chosen.Contains(key);
                PaintFilters();
                Fill();
            };
            flyout.Items.Add(item);
        }
        if (chosen.Count > 0)
        {
            flyout.Items.Add(new Separator());
            var clear = new MenuItem { Header = L.T("Clear") };
            clear.Click += (_, _) => { chosen.Clear(); PaintFilters(); Fill(); };
            flyout.Items.Add(clear);
        }
        flyout.ShowAt(anchor);
    }

    private void ShowProviders()
    {
        var flyout = new MenuFlyout();
        var all = new MenuItem { Header = L.T("All providers"), ToggleType = MenuItemToggleType.Radio, IsChecked = _provider == null };
        all.Click += (_, _) => { _provider = null; PaintFilters(); Fill(); };
        flyout.Items.Add(all);
        foreach (string p in _entries.Select(e => e.Provider).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var item = new MenuItem { Header = Look.Label(TextSafety.Clean(p)), ToggleType = MenuItemToggleType.Radio, IsChecked = p.Equals(_provider, StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) => { _provider = p; PaintFilters(); Fill(); };
            flyout.Items.Add(item);
        }
        flyout.ShowAt(_providerBtn);
    }

    // ---------- list ----------

    private void Rebuild()
    {
        _entries = _chat.Select(m => new Entry(m.Id, m.Name, m.Created, m, null))
            .Concat(_images.Select(m => new Entry(m.Id, m.Name, m.Created, null, m)))
            .OrderByDescending(e => e.Created)
            .ToList();
        if (_provider != null && !_entries.Any(e => e.Provider.Equals(_provider, StringComparison.OrdinalIgnoreCase))) _provider = null;
        PaintFilters();
        Fill();
    }

    private bool Matches(Entry e, string q)
        => (q.Length == 0 || e.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
           && (_provider == null || e.Provider.Equals(_provider, StringComparison.OrdinalIgnoreCase))
           && _inputs.All(k => e.Inputs.Contains(k))
           && _outputs.All(k => e.Outputs.Contains(k))
           && (_free.IsChecked != true || e.Free)
           && (_reasoning.IsChecked != true || e.Chat?.Reasoning == true)
           && (_hideUnavailable.IsChecked != true || e.Usable);

    private void Fill()
    {
        string q = (_filter.Text ?? "").Trim();
        string sort = SortValues[Math.Clamp(_sort.SelectedIndex, 0, SortValues.Length - 1)];
        _list.Items.Clear();
        _list.SelectedItem = null;

        if (_tab != "all")
        {
            // Favourites / Recent: the saved ids, filtered like the rest
            var ids = _tab == "fav"
                ? (_config?.FavoriteModels ?? new List<string>()).Select(id => (id, image: (bool?)null))
                : (_config?.RecentModels ?? new List<string>()).Select(id => (id, image: (bool?)false))
                    .Concat((_config?.RecentImageModels ?? new List<string>()).Select(id => (id, image: (bool?)true)));
            int shown = 0;
            foreach (var (id, image) in ids)
            {
                Entry? e = _entries.FirstOrDefault(x => x.Id == id && (image == null || x.IsImage == image));
                if (e != null && !Matches(e, q)) continue;
                if (e == null && q.Length > 0 && !id.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                AddRow(e, id, image == true);
                shown++;
            }
            _count.Text = shown == 1 ? L.T("1 model") : L.F("{0} models", shown);
            _status.Text = shown == 0
                ? (_tab == "fav" ? L.T("No favourites yet — click ☆ next to a model to add it.") : L.T("No recently used models yet."))
                : _sourceNote.TrimStart(' ', '·');
            _status.IsVisible = !string.IsNullOrEmpty(_status.Text);
            return;
        }

        IEnumerable<Entry> found = _entries.Where(e => Matches(e, q));
        // _entries is newest first; OrderBy is stable, so ties keep that order.
        var matches = (sort switch
        {
            "low" => found.OrderBy(e => e.TotalPrice == null).ThenBy(e => e.TotalPrice ?? 0),
            "high" => found.OrderBy(e => e.TotalPrice == null).ThenByDescending(e => e.TotalPrice ?? 0),
            "context" => found.OrderByDescending(e => e.Chat?.Context ?? 0),
            _ => found
        }).ToList();
        string? month = null;
        foreach (var e in matches.Take(400))
        {
            if (sort == "newest")
            {
                string m = MonthOf(e.Created);
                if (m != month)
                {
                    AddHeader(m);
                    month = m;
                }
            }
            AddRow(e, e.Id, e.IsImage);
        }
        _count.Text = matches.Count == 1 ? L.T("1 model") : L.F("{0} models", matches.Count);
        _status.Text = _entries.Count == 0 ? _status.Text
            : (matches.Count > 400 ? L.T("Showing 400; type or filter to narrow.") : "")
              + (q.Length > 0 && matches.Count == 0 ? L.T("No match — press Enter to use the typed id.") : "")
              + _sourceNote;
        if (_status.Text.StartsWith(" · ")) _status.Text = _status.Text[3..];
        _status.IsVisible = !string.IsNullOrEmpty(_status.Text);
    }

    private static string MonthOf(long created)
    {
        if (created <= 0) return L.T("Date unknown");
        var culture = L.Code == "en" ? CultureInfo.GetCultureInfo("en-US") : L.Culture;
        return DateTimeOffset.FromUnixTimeSeconds(created).ToLocalTime().ToString("MMMM yyyy", culture);
    }

    private void AddHeader(string text)
    {
        _list.Items.Add(new ListBoxItem
        {
            Content = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeight.DemiBold, Foreground = Look.Muted },
            IsEnabled = false,
            Padding = new Thickness(8, 10, 8, 2)
        });
    }

    /// <summary>One row: star, id and name, details on the right. e is null for ids not in the list.</summary>
    private void AddRow(Entry? e, string id, bool image)
    {
        bool favourite = _config?.FavoriteModels.Contains(id) == true;
        var star = new Button
        {
            Content = favourite ? "★" : "☆",
            Foreground = favourite ? Look.Warn : Look.Subtle,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            FontSize = 15,
            Padding = new Thickness(4, 0),
            Margin = new Thickness(0, 0, 8, 0),
            MinHeight = 0,
            VerticalAlignment = VerticalAlignment.Center,
            Focusable = false,
            IsVisible = _config != null
        };
        ToolTip.SetTip(star, favourite ? L.T("Remove from favourites") : L.T("Add to favourites"));
        Avalonia.Automation.AutomationProperties.SetName(star, (favourite ? "★ " : "☆ ") + id);
        star.Click += (_, _) => ToggleFavourite(id);

        // the main model is highlighted; the other kind's current model only in bold
        bool current = image ? id == _currentImage : id == _current;
        bool main = current && image == _mainIsImage;
        bool usable = e?.Usable ?? true;
        var left = new StackPanel
        {
            Children =
            {
                new TextBlock
                {
                    Text = (image ? "🖼 " : "") + TextSafety.Clean(id),
                    FontWeight = current ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = main ? Look.Accent : usable ? Look.TextBrush : Look.Subtle
                },
                new TextBlock
                {
                    Text = TextSafety.Clean(e?.Name ?? ""),
                    FontSize = 11.5,
                    Foreground = Look.Muted
                }
            }
        };
        string detail;
        if (e == null)
        {
            detail = L.T("not in the current model list");
        }
        else if (e.Img is { } img)
        {
            detail = L.T("image model")
                + (img.MaxReferences > 0 ? " · " + L.F("up to {0} reference pictures", img.MaxReferences) : "")
                + (img.Transparent ? " · " + L.T("transparent") : "")
                + "\n" + e.Provider + (img.AspectRatios.Count > 0 ? " · " + string.Join(" ", img.AspectRatios.Take(5)) : "");
        }
        else
        {
            var m = e.Chat!;
            detail = L.F("{0} in · {1} out per M\n{2} · {3}", ModelInfo.Price(m.PriceIn), ModelInfo.Price(m.PriceOut), Ctx(m.Context), e.Provider)
                + (m.Reasoning ? " · " + L.T("reasoning") : "") + (m.Images ? " · " + L.T("images") : "")
                + (m.Outputs.Any(o => o != "text") ? " · → " + string.Join(", ", OutputKinds.Where(k => k.Key != "text" && m.Outputs.Contains(k.Key)).Select(k => k.Label)) : "")
                + (m.Tools ? "" : " · " + L.T("no tool calls"));
        }
        var price = new TextBlock
        {
            Text = detail,
            FontSize = 11.5,
            Foreground = Look.Muted,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (!usable) ToolTip.SetTip(price, L.T("This model can't call tools, so it can chat but not read or edit files."));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(left, 1);
        Grid.SetColumn(price, 2);
        row.Children.Add(star);
        row.Children.Add(left);
        row.Children.Add(price);
        var listItem = new ListBoxItem { Content = row, Tag = new ModelChoice(id, image), Padding = new Thickness(4, 6, 8, 6) };
        Avalonia.Automation.AutomationProperties.SetName(listItem, (image ? "image " : "") + id);
        _list.Items.Add(listItem);
        if (current && _list.SelectedItem == null && image == _mainIsImage) _list.SelectedItem = listItem;
    }

    private void ToggleFavourite(string id)
    {
        if (_config == null) return;
        if (!_config.FavoriteModels.Remove(id)) _config.FavoriteModels.Add(id);
        _config.Save();
        Fill();
    }

    private static string Ctx(long context)
    {
        if (context <= 0) return "";
        if (context < 1_000_000) return L.F("{0}k context", context / 1000);
        return L.F("{0}M context", ((double)context / 1_000_000).ToString("0.##", CultureInfo.InvariantCulture));
    }

    private void Choose()
    {
        if (_list.SelectedItem is ListBoxItem { Tag: ModelChoice choice })
        {
            Close(choice);
            return;
        }
        string text = (_filter.Text ?? "").Trim();
        if (text.Length > 0 && !text.Any(char.IsWhiteSpace))
            Close(new ModelChoice(text, _outputs.Contains("image") && !_outputs.Contains("text")));
    }
}
