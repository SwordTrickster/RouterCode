// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using RouterCode;

namespace RouterCode.Gui;

internal sealed partial class MainWindow
{
    private sealed class SessionHost : IAgentHost, IImageHost, IFileWatchHost, ITodoHost, ICompactHost
    {
        private readonly MainWindow _window;
        private readonly ChatTab _tab;

        public SessionHost(MainWindow window, ChatTab tab)
        {
            _window = window;
            _tab = tab;
        }

        public void Reasoning(string text) => _window.Reasoning(_tab, text);
        public void Text(string text) => _window.Text(_tab, text);
        public void EndAssistant(string text) => _window.EndAssistant(_tab, text);
        public IToolView ToolCall(string tool, string args) => _window.ToolCall(_tab, tool, args);
        public Task<ApprovalResult> Approve(ApprovalRequest request, CancellationToken token)
            => _window.Approve(_tab, request, token);
        public Task<Answer> ApproveInstructions(string name, string path, string content)
            => _window.ApproveInstructions(_tab, name, path, content);
        public void Notice(string text, NoticeKind kind = NoticeKind.Info) => _window.Notice(_tab, text, kind);
        public void TurnFinished(TurnStats stats) => _window.TurnFinished(_tab, stats);
        public void ShowImage(byte[] image, string caption)
            => _window.ShowImage(_tab, image, caption, System.IO.Path.GetFileName(caption));
        public void BeforeFileChange(string path, byte[]? original, bool tooLarge)
            => RecordCheckpoint(_tab, path, original, tooLarge);
        public void Todos(System.Collections.Generic.IReadOnlyList<TodoItem> items)
            => Dispatcher.UIThread.Post(() => _window.ShowTodos(_tab, items));
        public void Compacted(System.Text.Json.Nodes.JsonArray before, int currentMessage)
            => _window.OnCompacted(_tab, before, currentMessage);
    }

    private int _tabCounter;

    private void EnsureInitialTab()
    {
        if (_tabs.Count > 0) return;
        var tab = AddTab(L.T("New chat"));
        _active = tab;
        _tabContent.Content = tab.Scroll;
    }

    private ChatTab AddTab(string title, string? parentId = null, int branchPoint = 0, string? id = null)
    {
        var tab = new ChatTab(title, parentId, branchPoint, id);
        tab.Scroll.ScrollChanged += (_, e) =>
        {
            if (e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0)
                tab.StickToBottom = tab.Scroll.Offset.Y + tab.Scroll.Viewport.Height >= tab.Scroll.Extent.Height - 70;
        };
        _tabs.Add(tab);
        return tab;
    }

    private async Task NewTab(string? folder = null)
    {
        folder ??= _agent?.Cwd ?? _config.LastFolder;
        if (folder == null || !Directory.Exists(folder))
        {
            Notice(L.T("Choose a project folder first."), NoticeKind.Warning);
            await PickFolder();
            return;
        }
        var empty = _tabs.FirstOrDefault(t => IsEmpty(t) && !t.Busy && t.Agent?.Cwd == folder);
        if (empty != null)
        {
            ActivateTab(empty);
            return;
        }
        _tabCounter++;
        var tab = AddTab(L.T("New chat"));
        tab.Agent = new Agent(_config, folder, new SessionHost(this, tab));
        await tab.Agent.ResetAsync();
        ActivateTab(tab);
        Welcome();
        ShowEndpointWarning(tab);
        SetBusy(tab, false);
        _input.Focus();
    }

    private void ActivateTab(ChatTab tab)
    {
        if (_active != null && _active != tab)
            _active.Draft = _input.Text ?? "";
        _active = tab;
        _active.Unread = false;
        _tabContent.Content = tab.Scroll;
        _input.Text = tab.Draft;
        _input.CaretIndex = _input.Text.Length;
        SyncActiveTab();
        RebuildTabBar();
        RefreshSidebar();
        RenderTodos();
        _input.Focus();
    }

    private void SyncActiveTab()
    {
        bool hasAgent = _agent != null;
        _send.IsEnabled = hasAgent;
        _input.IsEnabled = hasAgent;
        _folderBtn.IsEnabled = !_busy;
        _send.Content = _busy ? L.T("Stop") : L.T("Send");
        _send.Background = _busy ? Look.Error : Look.Accent;
        _send.BorderBrush = _busy ? Look.Error : Look.Accent;
        UpdateStatus();
    }

    private void RebuildTabBar()
    {
        RefreshSidebar();
        _tabBar.Children.Clear();
        foreach (var tab in _tabs)
        {
            bool selected = tab == _active;
            AgentMode mode = tab.Agent?.Mode ?? AgentMode.Manual;
            bool auto = mode != AgentMode.Manual;
            string title = (tab.Unread ? "● " : "") + (tab.ImageMode ? "" : ModeMarker(mode)) + (tab.ParentId != null ? "↳ " : "") + tab.Title;
            var label = new TextBlock
            {
                Text = title,
                FontFamily = Look.Mono,
                FontSize = 11.5,
                Foreground = auto ? ModeBrush(mode, Look.Muted) : selected ? Look.TextBrush : Look.Muted,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 190,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var close = new Button
            {
                Content = "×",
                FontSize = 12,
                Padding = new Thickness(4, 0),
                Margin = new Thickness(7, 0, 0, 0),
                MinHeight = 0,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                Foreground = Look.Subtle,
                VerticalAlignment = VerticalAlignment.Center
            };
            var captured = tab;
            close.Click += async (_, _) => await CloseTab(captured);
            var header = new Border
            {
                Background = selected ? Look.AccentSoft : Look.PanelAlt,
                BorderBrush = selected ? Look.Accent : Look.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(10, 5, 7, 5),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { label, close }
                }
            };
            if (auto) ToolTip.SetTip(header, ModeName(mode) + ": " + ModeDescription(mode));
            header.PointerPressed += (_, _) => ActivateTab(captured);
            _tabBar.Children.Add(header);
        }

        var add = Look.SmallButton("+", async () => await NewTab(), L.T("New chat (Ctrl+T)"));
        add.FontSize = 15;
        add.Padding = new Thickness(9, 3);
        var branch = Look.SmallButton("⑂", async () => await BranchActive(), L.T("Branch this chat (Ctrl+Shift+B)"));
        branch.FontSize = 14;
        branch.Padding = new Thickness(8, 3);
        var list = Look.SmallButton("☰", async () => await ShowSessions(), L.T("List chats and branches"));
        list.FontSize = 13;
        list.Padding = new Thickness(8, 3);
        _tabBar.Children.Add(add);
        _tabBar.Children.Add(branch);
        _tabBar.Children.Add(list);
    }

    private async Task CloseTab(ChatTab? tab)
    {
        if (tab == null || !_tabs.Contains(tab)) return;
        if (tab.Busy)
        {
            ActivateTab(tab);
            Notice(tab, L.T("Stop this tab's task before closing it."), NoticeKind.Warning);
            return;
        }
        tab.Agent?.Cancel();
        if (tab.Agent != null) SaveTab(tab);
        int index = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        if (_tabs.Count == 0)
        {
            // the last chat was closed: start a fresh one in the same folder
            if (tab.Agent?.Cwd is { } folder && Directory.Exists(folder)) await NewTab(folder);
            else EnsureInitialTab();
            return;
        }
        else if (_active == tab)
        {
            _active = _tabs[Math.Clamp(index - 1, 0, _tabs.Count - 1)];
            _tabContent.Content = _active.Scroll;
            _input.Text = _active.Draft;
        }
        RebuildTabBar();
        SyncActiveTab();
        RefreshSidebar();
        await Task.CompletedTask;
    }

    private void NextTab()
    {
        if (_tabs.Count < 2) return;
        int next = (_tabs.IndexOf(_active) + 1) % _tabs.Count;
        ActivateTab(_tabs[next]);
    }

    private static bool IsEmpty(ChatTab tab) => tab.Agent == null || (tab.Agent.Messages.Count <= 1 && tab.Extras.Count == 0);

    private async Task BranchActive()
    {
        if (_agent == null)
        {
            Notice(L.T("Open a project folder first."), NoticeKind.Warning);
            return;
        }
        if (_busy || _agent.Busy)
        {
            Notice(L.T("Stop the current task before branching."), NoticeKind.Warning);
            return;
        }
        var parent = _active;
        int point = parent.Agent!.Messages.Count;
        _tabCounter++;
        var tab = AddTab(parent.Title.StartsWith("↳ ") ? parent.Title[2..] : parent.Title, parent.Id, point);
        tab.Agent = new Agent(_config, parent.Agent.Cwd, new SessionHost(this, tab));
        tab.Agent.Messages = (System.Text.Json.Nodes.JsonArray)parent.Agent.Messages.DeepClone();
        tab.Agent.TotalIn = parent.Agent.TotalIn;
        tab.Agent.TotalOut = parent.Agent.TotalOut;
        tab.Agent.TotalCost = parent.Agent.TotalCost;
        tab.Agent.LastPrompt = parent.Agent.LastPrompt;
        foreach (var (entry, image) in parent.Extras)
        {
            var copy = (System.Text.Json.Nodes.JsonObject)entry.DeepClone();
            copy.Remove("img");
            if (image != null)
            {
                int n = tab.NextImageIndex++;
                copy["img"] = n;
                SessionStore.SaveImage(tab.Agent.Cwd, tab.Id, n, image);
            }
            tab.Extras.Add((copy, image));
        }
        tab.EditImage = parent.EditImage;
        ActivateTab(tab);
        RenderConversation();
        Notice(L.F("Branched from \"{0}\" at message {1}. This chat now has its own history.", parent.Title, point), NoticeKind.Success);
        SaveTab(parent);
        SaveTab(tab);
        SetBusy(tab, false);
        await Task.CompletedTask;
    }

    private void SaveTab(ChatTab tab)
    {
        if (tab.Agent == null || (tab.Agent.Messages.Count <= 1 && tab.Extras.Count == 0)) return;
        SessionStore.Save(new SessionData(
            tab.Id,
            tab.Agent.Cwd,
            _config.Model,
            tab.Title,
            tab.ParentId,
            tab.BranchPoint,
            (System.Text.Json.Nodes.JsonArray)tab.Agent.Messages.DeepClone(),
            tab.Agent.TotalIn,
            tab.Agent.TotalOut,
            tab.Agent.TotalCost,
            tab.Agent.LastPrompt,
            extras: new System.Text.Json.Nodes.JsonArray(tab.Extras.Select(e => (System.Text.Json.Nodes.JsonNode)e.Entry.DeepClone()).ToArray()),
            imageMode: tab.ImageMode,
            checkpoints: SaveCheckpoints(tab)));
        RefreshSidebar();
    }

    private async Task ShowSessions()
    {
        string? cwd = _agent?.Cwd;
        if (cwd == null)
        {
            Notice(L.T("Open a project folder first."), NoticeKind.Warning);
            return;
        }
        var sessions = SessionStore.List(cwd);
        if (sessions.Count == 0)
        {
            Notice(L.T("No saved chats for this project yet."));
            return;
        }
        var dialog = new SessionsDialog(sessions, _tabs.Select(t => t.Id).ToHashSet());
        var result = await dialog.ShowDialog<SessionInfo?>(this);
        if (result != null) await OpenSession(result);
        RefreshSidebar();
    }

    private async Task OpenSession(SessionInfo info)
    {
        var existing = _tabs.FirstOrDefault(t => t.Id == info.Id);
        if (existing != null)
        {
            ActivateTab(existing);
            return;
        }
        string? cwd = _agent?.Cwd ?? _config.LastFolder;
        if (cwd == null) return;
        SessionData? data = SessionStore.Load(cwd, info.Id);
        if (data == null)
        {
            Notice(L.T("Could not load that conversation."), NoticeKind.Error);
            return;
        }
        var tab = AddTab(data.Title, data.ParentId, data.BranchPoint, data.Id);
        tab.Titled = true;
        tab.Agent = new Agent(_config, cwd, new SessionHost(this, tab));
        tab.Agent.Messages = data.Messages;
        tab.Agent.TotalIn = data.TotalIn;
        tab.Agent.TotalOut = data.TotalOut;
        tab.Agent.TotalCost = data.TotalCost;
        tab.Agent.LastPrompt = data.LastPrompt;
        int lastIndex = -1;
        foreach (var node in data.Extras.OfType<System.Text.Json.Nodes.JsonObject>())
        {
            byte[]? picture = null;
            if (node["img"] is System.Text.Json.Nodes.JsonValue iv && iv.TryGetValue<int>(out int n))
            {
                picture = SessionStore.LoadImage(cwd, data.Id, n);
                lastIndex = Math.Max(lastIndex, n);
            }
            tab.Extras.Add(((System.Text.Json.Nodes.JsonObject)node.DeepClone(), picture));
        }
        tab.NextImageIndex = lastIndex + 1;
        LoadCheckpoints(tab, data.Checkpoints, cwd);
        tab.EditImage = tab.Extras.LastOrDefault(e => e.Image != null && !IsAttachment(e.Entry)).Image;
        if (tab.ImageMode) _ = EnsureImageModels();
        ActivateTab(tab);
        RenderTodos();
        RenderConversation();
        // The saved system prompt may contain project instructions (AGENTS.md…) that were only approved for
        // that earlier session. Rebuild it now, so they are asked about again under the normal rules.
        await tab.Agent.RefreshSystemPromptAsync();
        // Don't silently change the saved model setting to whatever this chat used.
        if (data.Model.Length > 0 && !data.Model.Equals(_config.Model, StringComparison.Ordinal))
            Notice(tab, L.F("This chat was using {0}; it continues with your current model {1}. Use /model to switch.", data.Model, _config.Model), NoticeKind.Info);
        UpdateStatus();
    }

    private void RenderConversation()
    {
        _chat.Children.Clear();
        Welcome();
        if (_agent == null) return;
        ChatTab tab = _active;
        var messages = _agent.Messages;
        void Extras(int after, bool orLater = false)
        {
            foreach (var (entry, image) in tab.Extras)
            {
                int position = ExtraPosition(entry);
                if (position == after || (orLater && position > after)) RenderExtra(tab, entry, image);
            }
        }
        Extras(0);
        for (int i = 0; i < messages.Count; i++)
        {
            if (messages[i] is System.Text.Json.Nodes.JsonObject message)
            {
                string role = message["role"]?.ToString() ?? "";
                string content = Agent.TextOf(message["content"]);
                if (Agent.IsAutoMessage(message)) { }
                else if (content.Length > 0 && role == "user")
                    AddUser(tab, content, post: new PostRef(tab, content, i), pictures: Agent.ImagesOf(message["content"]));
                else if (content.Length > 0 && role == "assistant") AddStaticAssistant(content);
            }
            Extras(i + 1, orLater: i == messages.Count - 1);
        }
    }

    private void MaybeSetTitle(ChatTab tab, string text)
    {
        if (tab.Titled) return;
        string clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (clean.Length == 0) return;
        tab.Title = clean.Length > 26 ? clean[..26] + "…" : clean;
        tab.Titled = true;
        RebuildTabBar();
    }

    private void OnFileDragOver(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File)) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnFilesDropped(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files == null) return;
        var paths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrEmpty(p))
            .Select(p => p!)
            .ToList();
        if (CanAttach(_active))
        {
            var pictures = paths.Where(IsPictureFile).ToList();
            if (pictures.Count > 0)
            {
                AttachFiles(_active, pictures);
                // image mode: pictures only; agent mode: also mention them, so the agent knows where they are
                if (_active.ImageMode) paths = paths.Except(pictures).ToList();
                e.Handled = true;
            }
        }
        var mentions = paths.Select(Mention).ToList();
        if (mentions.Count == 0) return;
        string insert = string.Join(" ", mentions) + " ";
        string text = _input.Text ?? "";
        int caret = Math.Clamp(_input.CaretIndex, 0, text.Length);
        _input.Text = text[..caret] + insert + text[caret..];
        _input.CaretIndex = caret + insert.Length;
        _input.Focus();
        e.Handled = true;
    }

    private string Mention(string path)
    {
        string display = path;
        string? cwd = _agent?.Cwd;
        if (cwd != null)
        {
            string full = Path.GetFullPath(path);
            string relative = Path.GetRelativePath(cwd, full);
            if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                display = relative;
        }
        if (Directory.Exists(path) && !display.EndsWith('/') && !display.EndsWith('\\')) display += "/";
        if (display.Contains(' ')) display = "\"" + display + "\"";
        return "@" + display;
    }
}
