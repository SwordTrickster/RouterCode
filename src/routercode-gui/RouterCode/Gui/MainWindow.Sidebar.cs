// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>
/// The chat list on the left (like the Claude app): every saved chat of the project, newest first.
/// Chats are saved when a reply finishes and when a tab closes, so closing a tab never loses it.
/// </summary>
internal sealed partial class MainWindow
{
    private Border _sidebar = null!;
    private ListBox _chatList = null!;
    private TextBox _chatSearch = null!;
    private TextBlock _sidebarTitle = null!;

    private Control BuildSidebar()
    {
        var newChat = new Button
        {
            Content = "＋  " + L.T("New chat"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Look.TextBrush,
            Padding = new Thickness(10, 7),
            FontSize = 13
        };
        newChat.Click += async (_, _) => await NewTab();
        ToolTip.SetTip(newChat, L.T("New chat (Ctrl+T)"));

        _chatSearch = new TextBox
        {
            Watermark = L.T("Search chats"),
            FontSize = 12.5,
            Margin = new Thickness(2, 4, 2, 4),
            Padding = new Thickness(8, 5)
        };
        _chatSearch.TextChanged += (_, _) => RefreshSidebar();

        _sidebarTitle = new TextBlock
        {
            FontSize = 11.5,
            FontWeight = FontWeight.DemiBold,
            Foreground = Look.Muted,
            Margin = new Thickness(8, 12, 8, 4),
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        _chatList = Look.SoftSelection(new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 12.5
        });

        var top = new StackPanel { Children = { newChat, _chatSearch, _sidebarTitle } };
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        dock.Children.Add(top);
        dock.Children.Add(_chatList);

        _sidebar = new Border
        {
            Width = 250,
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(6, 8),
            Child = dock,
            IsVisible = _config.SidebarOpen
        };
        return _sidebar;
    }

    private void ToggleSidebar()
    {
        _config.SidebarOpen = !_config.SidebarOpen;
        _config.Save();
        _sidebar.IsVisible = _config.SidebarOpen;
        if (_config.SidebarOpen) RefreshSidebar();
    }

    /// <summary>Rebuilds the chat list (after a save, a tab switch, a folder change or a delete).</summary>
    private void RefreshSidebar()
    {
        if (_chatList == null || !_sidebar.IsVisible) return;
        string? cwd = _agent?.Cwd ?? _config.LastFolder;
        _sidebarTitle.Text = cwd == null
            ? L.T("Chats")
            : L.F("Chats in {0}", Path.GetFileName(cwd.TrimEnd('\\')) is { Length: > 0 } name ? name : cwd);
        _chatList.Items.Clear();
        if (cwd == null) return;

        string q = (_chatSearch.Text ?? "").Trim();
        bool Match(string title) => q.Length == 0 || title.Contains(q, StringComparison.OrdinalIgnoreCase);
        var saved = SessionStore.List(cwd);
        var savedIds = saved.Select(s => s.Id).ToHashSet();
        // chats open in this window but not saved yet (a new chat before its first message)
        foreach (var tab in _tabs.Where(t => t.Agent?.Cwd == cwd && !savedIds.Contains(t.Id) && Match(t.Title)))
            AddChatItem(tab.Id, tab.Title, tab.ParentId != null, tab.Busy ? L.T("working…") : L.T("not saved yet"), null, tab);
        foreach (var session in saved.Where(s => Match(s.Title)))
        {
            var tab = _tabs.FirstOrDefault(t => t.Id == session.Id);
            AddChatItem(session.Id, session.Title, session.ParentId != null, RelativeTime(session.Updated), session, tab);
        }
        if (_chatList.ItemCount == 0)
        {
            _chatList.Items.Add(new ListBoxItem
            {
                IsEnabled = false,
                Content = new TextBlock
                {
                    Text = q.Length > 0 ? L.T("No chats match.") : L.T("No saved chats yet. A chat is saved after its first reply."),
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 11.5,
                    Foreground = Look.Muted
                }
            });
        }
    }

    /// <summary>
    /// One chat in the list. Open chats show whether they are working or have a new reply; the active one has a
    /// ⑂ branch button. Right-click: Branch, Close, Delete.
    /// </summary>
    private void AddChatItem(string id, string titleText, bool isBranch, string when, SessionInfo? session, ChatTab? tab)
    {
        bool active = id == _active?.Id;
        string state = tab == null ? "" : tab.Busy ? L.T("working…") : tab.Unread ? L.T("new reply") : "";
        var title = new TextBlock
        {
            Text = (tab?.Unread == true ? "● " : "") + (isBranch ? "↳ " : "") + TextSafety.Clean(titleText.StartsWith("↳ ") ? titleText[2..] : titleText),
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = active ? FontWeight.DemiBold : FontWeight.Normal,
            Foreground = Look.TextBrush
        };
        var detail = new TextBlock
        {
            Text = when + (state.Length > 0 && state != when ? "  ·  " + state : ""),
            FontSize = 11,
            Foreground = state.Length > 0 ? Look.Accent : Look.Muted
        };
        var text = new StackPanel { Children = { title, detail } };
        var row = new DockPanel();
        if (active)
        {
            var branch = Look.SmallButton("⑂", async () => await BranchActive(), L.T("Branch this chat (Ctrl+Shift+B)"));
            branch.Padding = new Thickness(6, 0);
            branch.MinHeight = 0;
            branch.Focusable = false;
            branch.VerticalAlignment = VerticalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(branch, L.T("Branch this chat"));
            DockPanel.SetDock(branch, Dock.Right);
            row.Children.Add(branch);
        }
        row.Children.Add(text);
        var item = new ListBoxItem { Content = row, Tag = id, Padding = new Thickness(8, 5) };
        ToolTip.SetTip(item, TextSafety.Clean(titleText));
        Avalonia.Automation.AutomationProperties.SetName(item, TextSafety.Clean(titleText));
        item.Tapped += async (_, e) =>
        {
            if (e.Source is Avalonia.Visual v && v.FindAncestorOfType<Button>(true) != null) return;
            await OpenChat(id, session, tab);
        };

        var menu = new ContextMenu();
        var branchItem = new MenuItem { Header = L.T("Branch this chat") };
        branchItem.Click += async (_, _) =>
        {
            await OpenChat(id, session, tab);
            if (_active?.Id == id) await BranchActive();
        };
        menu.Items.Add(branchItem);
        if (tab != null)
        {
            var close = new MenuItem { Header = L.T("Close (stays saved)"), IsEnabled = !tab.Busy && session != null };
            close.Click += async (_, _) => await CloseTab(tab);
            menu.Items.Add(close);
        }
        var delete = new MenuItem { Header = L.T("Delete chat"), IsEnabled = tab?.Busy != true };
        delete.Click += async (_, _) =>
        {
            if (tab != null)
            {
                if (tab.Busy) return;
                await CloseTab(tab);
            }
            if (session != null) SessionStore.Delete(session.Cwd, session.Id);
            RefreshSidebar();
        };
        menu.Items.Add(delete);
        item.ContextMenu = menu;

        _chatList.Items.Add(item);
        if (active) _chatList.SelectedItem = item;
    }

    private async Task OpenChat(string id, SessionInfo? session, ChatTab? tab)
    {
        var open = tab ?? _tabs.FirstOrDefault(t => t.Id == id);
        if (open != null) ActivateTab(open);
        else if (session != null) await OpenSession(session);
    }

    private static string RelativeTime(DateTime when)
    {
        TimeSpan age = DateTime.UtcNow - when.ToUniversalTime();
        if (age.TotalMinutes < 1) return L.T("just now");
        if (age.TotalHours < 1) return L.F("{0} min ago", (int)age.TotalMinutes);
        if (age.TotalDays < 1) return L.F("{0} h ago", (int)age.TotalHours);
        if (age.TotalDays < 7) return L.F((int)age.TotalDays == 1 ? "{0} day ago" : "{0} days ago", (int)age.TotalDays);
        return when.ToLocalTime().ToString("d", L.Code == "en" ? CultureInfo.InvariantCulture : L.Culture);
    }
}
