// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace RouterCode.Gui;

internal sealed partial class MainWindow
{
    public Task<ApprovalResult> Approve(ApprovalRequest request, CancellationToken token)
        => Approve(_active, request, token);

    private Task<ApprovalResult> Approve(ChatTab tab, ApprovalRequest request, CancellationToken token)
    {
        if (tab != _active) ActivateTab(tab);
        var tcs = new TaskCompletionSource<ApprovalResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Border card = Card(Look.Warn);
        var stack = (StackPanel)card.Child;
        string title = request.Kind switch
        {
            ApprovalKind.Command => L.T("Run this command?"),
            ApprovalKind.Write => request.Overwrite ? L.T("Overwrite this file?") : L.T("Create this file?"),
            ApprovalKind.Edit => L.T("Edit this file?"),
            ApprovalKind.Image => request.Overwrite ? L.T("Generate this image and overwrite the file?") : L.T("Generate this image?"),
            ApprovalKind.Fetch => L.T("Read this web page?"),
            ApprovalKind.Mcp => L.F("Use the MCP tool {0}?", TextSafety.Clean(request.Tool)),
            _ => L.F("Allow {0} here?", TextSafety.Clean(request.Tool))
        };
        stack.Children.Add(Look.Text("! " + title, 14, 1, FontWeight.DemiBold, Look.Warn));
        if (request.Reason != null)
            stack.Children.Add(Look.Text("⚠  " + TextSafety.Clean(request.Reason), 12.5, 1, FontWeight.DemiBold, Look.Warn));
        if (request.Path != null)
            stack.Children.Add(Look.Sel(TextSafety.Clean(request.Path), 12.5, true));
        if (request.Url != null)
        {
            stack.Children.Add(Look.Sel(TextSafety.Clean(request.Url), 12.5, true));
            stack.Children.Add(Look.MutedText(L.T("RouterCode downloads it (public addresses only, never this PC or your local network) and gives the text to the model."), 11.5));
        }
        switch (request.Kind)
        {
            case ApprovalKind.Command:
                stack.Children.Add(LinesBox(request.Command ?? "", "", null, L.T("Command (shown in full)")));
                stack.Children.Add(Look.MutedText(L.F("Runs in {0} with {1}.", TextSafety.Clean(tab.Agent?.Cwd), _config.Shell), 11.5));
                if (request.Background)
                    stack.Children.Add(Look.Text("⚙ " + L.T("Starts in the background and keeps running until it's stopped (/jobs)."), 12, 1, FontWeight.DemiBold, Look.Warn));
                break;
            case ApprovalKind.Mcp:
                stack.Children.Add(LinesBox(request.Command ?? "", "", null, L.T("Arguments")));
                stack.Children.Add(Look.MutedText(L.T("MCP tools come from a program you configured in mcp.json; it decides what the tool does."), 11.5));
                break;
            case ApprovalKind.Write:
                stack.Children.Add(LinesBox(request.Content ?? "", "", Look.AddedBg,
                    L.F("New content · {0:N0} characters", request.Content?.Length ?? 0)));
                break;
            case ApprovalKind.Image:
            {
                stack.Children.Add(LinesBox(request.Prompt ?? "", "", null, L.T("Prompt")));
                string model = request.ImageModel ?? "";
                string aspect = string.IsNullOrWhiteSpace(request.AspectRatio) ? "" : " · " + TextSafety.Clean(request.AspectRatio);
                var priceLine = Look.MutedText(L.F("Model: {0}{1} · price: {2}", TextSafety.Clean(model), aspect, L.T("checking…")), 11.5);
                stack.Children.Add(priceLine);
                if (tab.Agent != null && model.Length > 0) _ = FillImagePrice(tab.Agent, model, aspect, priceLine);
                break;
            }
            case ApprovalKind.Edit:
                stack.Children.Add(LinesBox(request.OldText ?? "", "- ", Look.RemovedBg,
                    request.ReplaceAll ? L.T("Remove (every occurrence)") : L.T("Remove")));
                stack.Children.Add(LinesBox(request.NewText ?? "", "+ ", Look.AddedBg, L.T("Add")));
                break;
        }

        var feedback = new TextBox
        {
            Watermark = L.T("Optional: if you deny, tell the model what to do instead"),
            FontSize = 12.5,
            FontFamily = Look.Mono
        };
        stack.Children.Add(feedback);

        Button yes = PermissionButton(L.T("Yes"), true);
        Button no = PermissionButton(L.T("No"), false);
        Button? always = null;
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 6 };
        buttons.Children.Add(yes);
        if (request.AlwaysLabel != null)
        {
            always = PermissionButton(TextSafety.Clean(request.AlwaysLabel), false);
            AutomationProperties.SetName(always, TextSafety.Clean(request.AlwaysLabel));
            buttons.Children.Add(always);
        }
        Button? project = null;
        if (request.ProjectLabel != null)
        {
            project = PermissionButton(TextSafety.Clean(request.ProjectLabel), false);
            AutomationProperties.SetName(project, TextSafety.Clean(request.ProjectLabel));
            ToolTip.SetTip(project, L.T("Saved in routercode.json for this project folder. /permissions shows and removes saved permissions."));
            buttons.Children.Add(project);
        }
        buttons.Children.Add(no);
        var outcome = Look.Text("", 12.5, 1, FontWeight.DemiBold);
        outcome.IsVisible = false;
        stack.Children.Add(buttons);
        stack.Children.Add(outcome);

        var all = new List<Button> { yes, no };
        if (always != null) all.Add(always);
        if (project != null) all.Add(project);
        foreach (var b in all)
        {
            b.Focusable = false;
            b.IsEnabled = false;
        }
        DispatcherTimer.RunOnce(() =>
        {
            if (!tcs.Task.IsCompleted)
                foreach (var b in all) b.IsEnabled = true;
        }, TimeSpan.FromMilliseconds(600));

        yes.Click += (_, _) => Finish(Answer.Yes, L.T("✓ Allowed"), Look.Ok, null);
        if (always != null)
            always.Click += (_, _) => Finish(Answer.Always,
                "✓ " + TextSafety.Clean(request.AlwaysLabel), Look.Ok, null);
        if (project != null)
            project.Click += (_, _) => Finish(Answer.AlwaysProject, "✓ " + TextSafety.Clean(request.ProjectLabel), Look.Ok, null);
        no.Click += (_, _) => Finish(Answer.No, L.T("✗ Denied"), Look.Error, feedback.Text);
        var reg = token.Register(() =>
            Dispatcher.UIThread.Post(() => Finish(Answer.No, L.T("✗ Stopped"), Look.Error, null)));
        tcs.Task.ContinueWith(_ => reg.Dispose(), TaskScheduler.Default);
        tab.StickToBottom = true;
        AddToChat(tab, card);
        return tcs.Task;

        void Finish(Answer answer, string label, IBrush brush, string? note)
        {
            if (tcs.Task.IsCompleted) return;
            foreach (var b in all) b.IsVisible = false;
            feedback.IsEnabled = false;
            if (answer != Answer.No || string.IsNullOrWhiteSpace(feedback.Text))
                feedback.IsVisible = false;
            outcome.Text = label;
            outcome.Foreground = brush;
            outcome.IsVisible = true;
            card.BorderBrush = brush;
            card.Background = Look.Panel;
            tcs.TrySetResult(new ApprovalResult(answer, note));
        }
    }

    private static Button PermissionButton(string label, bool primary)
    {
        return new Button
        {
            Content = Look.Label(label),
            MinWidth = 80,
            Padding = new Thickness(10, 5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            FontFamily = Look.Mono,
            FontSize = 12,
            Background = primary ? Look.Accent : Look.PanelAlt,
            Foreground = primary ? Look.OnAccent : Look.TextBrush,
            BorderBrush = primary ? Look.Accent : Look.Line
        };
    }

    public Task<Answer> ApproveInstructions(string name, string path, string content)
        => ApproveInstructions(_active, name, path, content);

    private Task<Answer> ApproveInstructions(ChatTab tab, string name, string path, string content)
    {
        if (tab != _active) ActivateTab(tab);
        var tcs = new TaskCompletionSource<Answer>(TaskCreationOptions.RunContinuationsAsynchronously);
        Border card = Card(Look.Warn);
        var stack = (StackPanel)card.Child;
        string cleanName = TextSafety.Clean(name);
        bool mcp = name.Equals("mcp.json", StringComparison.OrdinalIgnoreCase) || name.Equals(".mcp.json", StringComparison.OrdinalIgnoreCase);
        bool hooks = name.Equals("hooks.json", StringComparison.OrdinalIgnoreCase);
        stack.Children.Add(Look.Text(mcp ? L.T("Start the MCP servers of this project?")
            : hooks ? L.T("Use the hooks of this project?")
            : L.F("Use {0} from this project?", cleanName), 14, 1, FontWeight.DemiBold, Look.Warn));
        stack.Children.Add(Look.MutedText(mcp
            ? L.T("This file starts programs on your PC (MCP servers) and offers their tools to the agent. Each tool call still asks first. Only allow it if you trust this project.")
            : hooks
            ? L.T("This file runs commands on your PC automatically, before and after the agent's tools and your messages. Only allow it if you trust this project.")
            : L.T("If loaded, this file becomes part of the model's instructions. Only load it if you trust this project.")));
        stack.Children.Add(LinesBox(content, "", null, TextSafety.Clean(path)));

        var load = PermissionButton(mcp || hooks ? L.T("Allow") : L.T("Load"), true);
        var always = PermissionButton(mcp || hooks ? L.T("Always allow this file (until it changes)") : L.T("Always load this file (until it changes)"), false);
        var no = PermissionButton(mcp || hooks ? L.T("Don't allow") : L.T("Don't load"), false);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { load, always, no }
        };
        var outcome = Look.Text("", 12.5, 1, FontWeight.DemiBold);
        outcome.IsVisible = false;
        stack.Children.Add(buttons);
        stack.Children.Add(outcome);

        var all = new[] { load, always, no };
        foreach (var b in all)
        {
            b.Focusable = false;
            b.IsEnabled = false;
        }
        DispatcherTimer.RunOnce(() =>
        {
            foreach (var b in all) b.IsEnabled = true;
        }, TimeSpan.FromMilliseconds(600));

        load.Click += (_, _) => Finish(Answer.Yes, L.F("✓ {0} loaded for this session", cleanName), Look.Ok);
        always.Click += (_, _) => Finish(Answer.Always,
            L.F("✓ {0} will always be loaded (until it changes)", cleanName), Look.Ok);
        no.Click += (_, _) => Finish(Answer.No, L.F("✗ {0} not loaded", cleanName), Look.Muted);
        tab.StickToBottom = true;
        AddToChat(tab, card);
        return tcs.Task;

        void Finish(Answer answer, string label, IBrush brush)
        {
            if (tcs.Task.IsCompleted) return;
            buttons.IsVisible = false;
            outcome.Text = label;
            outcome.Foreground = brush;
            outcome.IsVisible = true;
            card.BorderBrush = brush;
            card.Background = Look.Panel;
            tcs.TrySetResult(answer);
        }
    }

    public void Notice(string text, NoticeKind kind = NoticeKind.Info) => Notice(_active, text, kind);

    private void Notice(ChatTab tab, string text, NoticeKind kind)
    {
        string clean = TextSafety.Clean(text);
        IBrush? brush = kind switch
        {
            NoticeKind.Error => Look.Error,
            NoticeKind.Warning => Look.Warn,
            NoticeKind.Success => Look.Ok,
            _ => null
        };
        string prefix = kind switch
        {
            NoticeKind.Error => "✗ ",
            NoticeKind.Warning => "⚠ ",
            NoticeKind.Success => "✓ ",
            _ => "  "
        };
        var block = new SelectableTextBlock
        {
            Text = prefix + clean,
            FontFamily = Look.Mono,
            FontSize = 12,
            Foreground = brush ?? Look.Muted,
            TextWrapping = TextWrapping.Wrap,
            Opacity = kind == NoticeKind.Info ? 0.85 : 1
        };
        if (kind == NoticeKind.Error)
        {
            AddToChat(tab, new Border
            {
                Background = Look.ErrorBg,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 6),
                Child = block
            });
        }
        else
        {
            AddToChat(tab, block);
        }
        if (tab != _active)
        {
            tab.Unread = true;
            RebuildTabBar();
        }
    }

    public void TurnFinished(TurnStats stats) => TurnFinished(_active, stats);

    private void TurnFinished(ChatTab tab, TurnStats stats)
    {
        if (tab.Assistant != null) EndAssistant(tab, tab.TextBuf.ToString());
        ShowChanges(tab, tab.TurnMessage);
        string text = L.F("{0:0.0}s · {1:N0} in / {2:N0} out", stats.Seconds, stats.In, stats.Out)
                      + (stats.Cached > 0 ? " · " + L.F("{0:N0} from cache", stats.Cached) : "")
                      + (stats.Cost > 0
                          ? " · $" + stats.Cost.ToString("0.0000", CultureInfo.InvariantCulture)
                          : "");
        AddToChat(tab, new TextBlock
        {
            Text = text,
            FontFamily = Look.Mono,
            FontSize = 11,
            Foreground = Look.Subtle,
            HorizontalAlignment = HorizontalAlignment.Right
        });
        SaveTab(tab);
        Attention();
        _ = RefreshKeyInfo();
        if (tab == _active) UpdateStatus();
        else
        {
            tab.Unread = true;
            RebuildTabBar();
        }
    }
}
