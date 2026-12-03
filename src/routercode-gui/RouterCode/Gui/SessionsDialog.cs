// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

internal sealed class SessionsDialog : Window
{
    private readonly ListBox _list = new()
    {
        Background = Look.Panel,
        BorderBrush = Look.Line,
        BorderThickness = new Thickness(1),
        Foreground = Look.TextBrush,
        FontFamily = Look.Mono,
        FontSize = 12.5
    };

    private readonly List<SessionInfo> _sessions;
    private readonly HashSet<string> _openIds;
    private readonly TextBlock _status = Look.MutedText("");

    public SessionsDialog(List<SessionInfo> sessions, HashSet<string> openIds)
    {
        _sessions = sessions;
        Look.SoftSelection(_list);
        _openIds = openIds;
        Title = L.T("Chats and branches");
        Width = 780;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;

        var open = DialogParts.Btn(L.T("Open"), true);
        var delete = DialogParts.Btn(L.T("Delete"));
        var close = DialogParts.Btn(L.T("Close"));
        open.Click += (_, _) => Choose();
        delete.Click += (_, _) => DeleteSelected();
        close.Click += (_, _) => Close(null);
        _list.DoubleTapped += (_, _) => Choose();
        _list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Return) Choose();
            if (e.Key == Key.Delete) DeleteSelected();
        };

        var title = Look.Text(L.T("Chats and branches"), 18, 1, FontWeight.DemiBold);
        var subtitle = Look.MutedText(L.T("Each tab is a separate session. Branches keep their own history from the branch point."));
        var buttons = DialogParts.Buttons(open, delete, close);
        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto"),
            Margin = new Thickness(16)
        };
        grid.Children.Add(title);
        Grid.SetRow(subtitle, 1);
        subtitle.Margin = new Thickness(0, 3, 0, 10);
        grid.Children.Add(subtitle);
        Grid.SetRow(_list, 2);
        grid.Children.Add(_list);
        Grid.SetRow(_status, 3);
        _status.Margin = new Thickness(2, 7);
        grid.Children.Add(_status);
        Grid.SetRow(buttons, 4);
        grid.Children.Add(buttons);
        Content = grid;

        Fill();
        Opened += (_, _) => _list.Focus();
    }

    private void Fill()
    {
        var titles = _sessions.ToDictionary(s => s.Id, s => s.Title);
        _list.Items.Clear();
        foreach (var session in _sessions)
        {
            string parent = "";
            if (session.ParentId != null)
            {
                string parentTitle = titles.TryGetValue(session.ParentId, out string? t) ? t : L.T("parent chat");
                parent = L.F("  ·  ↳ branch of \"{0}\" at message {1}", parentTitle, session.BranchPoint);
            }
            string open = _openIds.Contains(session.Id) ? L.T("  ·  open") : "";
            var title = new TextBlock
            {
                Text = (session.ParentId != null ? "↳ " : "") + session.Title + open,
                Foreground = _openIds.Contains(session.Id) ? Look.Accent : Look.TextBrush,
                FontWeight = FontWeight.DemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            var detail = new TextBlock
            {
                Text = L.F("{0:yyyy-MM-dd HH:mm}  ·  {1} messages  ·  {2}{3}", session.Updated.ToLocalTime(), session.MessageCount, session.Model, parent),
                FontSize = 11.5,
                Foreground = Look.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            var item = new ListBoxItem
            {
                Content = new StackPanel { Children = { title, detail } },
                Tag = session,
                Padding = new Thickness(9, 7)
            };
            _list.Items.Add(item);
        }
        _status.Text = L.F(_sessions.Count == 1 ? "{0} saved chat · Enter to open · Delete to remove" : "{0} saved chats · Enter to open · Delete to remove", _sessions.Count);
        if (_list.ItemCount > 0) _list.SelectedIndex = 0;
    }

    private void Choose()
    {
        if (_list.SelectedItem is ListBoxItem { Tag: SessionInfo session }) Close(session);
    }

    private void DeleteSelected()
    {
        if (_list.SelectedItem is not ListBoxItem { Tag: SessionInfo session }) return;
        if (_openIds.Contains(session.Id))
        {
            _status.Text = L.T("Close that tab before deleting its saved chat.");
            return;
        }
        SessionStore.Delete(session.Cwd, session.Id);
        _sessions.Remove(session);
        Fill();
        if (_sessions.Count == 0) Close(null);
    }
}
