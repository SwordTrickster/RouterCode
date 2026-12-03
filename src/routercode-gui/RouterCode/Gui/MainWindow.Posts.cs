// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>One of your messages: an agent message (MessageIndex in the history) or an image prompt (Entry).</summary>
internal sealed record PostRef(ChatTab Tab, string Text, int MessageIndex = -1, JsonObject? Entry = null)
{
    public bool IsImage => Entry != null;
}

/// <summary>Retry · Edit · Copy · Delete under your messages (like OpenRouter's chat).</summary>
internal sealed partial class MainWindow
{
    private Border _editingStrip = null!;

    private Control WithPostActions(Border bubble, PostRef post)
    {
        string note = post.IsImage ? "" : " " + L.T("(files the agent changed since then are restored first)");
        string deleteNote = post.IsImage ? "" : " " + L.T("(file changes already made are not undone)");

        Button Icon(string icon, string tip, Action action)
        {
            var b = Look.SmallButton(icon, action, tip);
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            b.Padding = new Thickness(7, 1);
            b.Focusable = false;
            Avalonia.Automation.AutomationProperties.SetName(b, tip);
            return b;
        }

        var retry = Icon("↻", L.T("Retry") + note, () => _ = RetryPost(post));
        var edit = Icon("✎", L.T("Edit"), () => EditPost(post));
        var copy = Icon("⧉", L.T("Copy"), () => Copy(post.Text));
        var delete = Icon("🗑", L.T("Delete") + deleteNote, () => { });
        var confirm = new MenuItem { Header = L.T("Delete this message and its reply") };
        confirm.Click += (_, _) =>
        {
            if (CanChange(post, needLatest: false)) RemovePost(post);
        };
        var flyout = new MenuFlyout();
        flyout.Items.Add(confirm);
        delete.Flyout = flyout;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 2,
            Opacity = 0.7,
            Margin = new Thickness(0, 2, 0, 0),
            Children = { retry, edit, copy, delete }
        };
        if (!post.IsImage)
        {
            Button? undo = null;
            undo = Icon("↶", L.T("Restore the files the agent changed since this message"), () => OfferRestore(post, undo!));
            row.Children.Insert(2, undo);
        }
        return new StackPanel { Children = { bubble, row } };
    }

    private Border BuildEditingStrip()
    {
        var text = new TextBlock
        {
            Text = L.T("Editing your last message — sending replaces it and its reply. ✕ cancels."),
            FontSize = 12,
            Foreground = Look.Warn,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        var cancel = Look.SmallButton("✕", CancelEditing, L.T("Cancel editing"));
        Avalonia.Automation.AutomationProperties.SetName(cancel, L.T("Cancel editing"));
        var dock = new DockPanel();
        DockPanel.SetDock(cancel, Dock.Right);
        dock.Children.Add(cancel);
        dock.Children.Add(text);
        _editingStrip = new Border
        {
            Background = Look.WarnBg,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6),
            Margin = new Thickness(27, 0, 0, 8),
            Child = dock,
            IsVisible = false
        };
        return _editingStrip;
    }

    private void SyncEditingStrip()
    {
        if (_editingStrip == null || _active == null) return;
        _editingStrip.IsVisible = _active.Editing != null;
        if (_active.Editing != null) _editChip.IsVisible = false;
    }

    /// <summary>Your messages can't change while the tab works; Retry and Edit only apply to the latest one.</summary>
    private bool CanChange(PostRef post, bool needLatest)
    {
        if (post.Tab.Busy || (post.Tab.Agent?.Busy ?? false))
        {
            Notice(post.Tab, L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning);
            return false;
        }
        if (needLatest && !IsLatestPost(post))
        {
            Notice(post.Tab, L.T("Only your latest message can be retried or edited — later messages build on it."), NoticeKind.Info);
            return false;
        }
        return true;
    }

    private static bool IsUser(JsonNode? message) => message?["role"]?.ToString() == "user" && !Agent.IsAutoMessage(message);

    private static bool IsLatestPost(PostRef post)
    {
        var tab = post.Tab;
        var messages = tab.Agent?.Messages;
        if (messages == null) return false;
        if (post.IsImage)
        {
            int index = tab.Extras.FindIndex(e => ReferenceEquals(e.Entry, post.Entry));
            if (index < 0) return false;
            if (tab.Extras.Skip(index + 1).Any(e => e.Entry["kind"]?.ToString() == "user")) return false;
            for (int i = ExtraPosition(post.Entry!); i < messages.Count; i++)
                if (IsUser(messages[i])) return false;
            return true;
        }
        if (post.MessageIndex < 0 || post.MessageIndex >= messages.Count || !IsUser(messages[post.MessageIndex])) return false;
        for (int i = post.MessageIndex + 1; i < messages.Count; i++)
            if (IsUser(messages[i])) return false;
        return !tab.Extras.Any(e => e.Entry["kind"]?.ToString() == "user" && ExtraPosition(e.Entry) > post.MessageIndex);
    }

    private static bool IsAttachment(JsonObject? entry) => entry?["kind"]?.ToString() == "attachment";

    /// <summary>
    /// What an image prompt started from (for Retry/Edit and its thumbnails): the picture it edited, or null,
    /// and the pictures you attached to it.
    /// </summary>
    private static (byte[]? Edit, System.Collections.Generic.List<byte[]> Attachments) ReferencesOf(ChatTab tab, JsonObject entry)
    {
        string? id = entry["id"]?.ToString();
        var attachments = tab.Extras
            .Where(e => e.Image != null && IsAttachment(e.Entry) && id != null && e.Entry["for"]?.ToString() == id)
            .Select(e => e.Image!)
            .ToList();
        byte[]? edit = null;
        if (entry["refs"] is JsonArray refs)
        {
            foreach (var r in refs)
            {
                string? refId = r?.ToString();
                var hit = tab.Extras.FirstOrDefault(e => e.Image != null && !IsAttachment(e.Entry) && e.Entry["id"]?.ToString() == refId);
                if (hit.Image != null)
                {
                    edit = hit.Image;
                    break;
                }
            }
        }
        else if (entry["refImg"] is JsonValue v && v.TryGetValue<int>(out int n))
        {
            // chats saved by 1.10 point at the picture's file number
            edit = tab.Extras.FirstOrDefault(e => e.Entry["img"] is JsonValue iv && iv.TryGetValue<int>(out int m) && m == n).Image;
        }
        return (edit, attachments);
    }

    private static bool WasTransparent(JsonObject entry) => entry["transparent"] is JsonValue tv && tv.TryGetValue<bool>(out bool t) && t;

    private void DeleteExtraPicture(ChatTab tab, JsonObject entry)
    {
        if (tab.Agent != null && entry["img"] is JsonValue v && v.TryGetValue<int>(out int n))
            SessionStore.DeleteImage(tab.Agent.Cwd, tab.Id, n);
    }

    /// <summary>
    /// Removes a message and its reply from the chat and the saved history: for an agent message everything up
    /// to your next message (reply, tool calls, pictures it made); for an image prompt the prompt and its picture.
    /// </summary>
    private void RemovePost(PostRef post)
    {
        var tab = post.Tab;
        var agent = tab.Agent;
        if (agent == null) return;
        if (post.IsImage)
        {
            string? id = post.Entry!["id"]?.ToString();
            foreach (var e in tab.Extras.Where(e => ReferenceEquals(e.Entry, post.Entry) || (id != null && e.Entry["for"]?.ToString() == id)).ToList())
            {
                DeleteExtraPicture(tab, e.Entry);
                tab.Extras.Remove(e);
            }
        }
        else
        {
            var messages = agent.Messages;
            int start = post.MessageIndex;
            int end = start + 1;
            while (end < messages.Count && !IsUser(messages[end])) end++;
            for (int k = end - 1; k >= start; k--) messages.RemoveAt(k);
            int removed = end - start;
            DropCheckpoints(tab, c => c.Message >= start && c.Message < end);
            lock (tab.Checkpoints)
            {
                for (int k = 0; k < tab.Checkpoints.Count; k++)
                    if (tab.Checkpoints[k].Message >= end)
                        tab.Checkpoints[k] = tab.Checkpoints[k] with { Message = tab.Checkpoints[k].Message - removed };
            }
            foreach (var e in tab.Extras.ToList())
            {
                int position = ExtraPosition(e.Entry);
                if (position > start && position < end)
                {
                    DeleteExtraPicture(tab, e.Entry);
                    tab.Extras.Remove(e);
                }
                else if (position >= end)
                {
                    e.Entry["after"] = position - removed;
                }
            }
        }
        if (tab.EditImage != null && !tab.Extras.Any(e => ReferenceEquals(e.Image, tab.EditImage)))
            tab.EditImage = tab.Extras.LastOrDefault(e => e.Image != null && !IsAttachment(e.Entry)).Image;

        if (agent.Messages.Count <= 1 && tab.Extras.Count == 0)
        {
            SessionStore.Delete(agent.Cwd, tab.Id);
            RefreshSidebar();
        }
        else
        {
            SaveTab(tab);
        }
        if (tab == _active) RenderConversation();
        UpdateStatus();
    }

    // ---------- undo: files as they were before a message ----------

    private static void RecordCheckpoint(ChatTab tab, string path, byte[]? original, bool tooLarge)
    {
        lock (tab.Checkpoints)
        {
            int message = tab.TurnMessage;
            if (message < 0) return;
            // the first change in a turn keeps the original; later changes of the same file don't overwrite it
            if (tab.Checkpoints.Any(c => c.Message == message && c.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            tab.Checkpoints.Add(new FileCheckpoint(message, path, original, tooLarge));
        }
    }

    private static int ChangedFilesSince(ChatTab tab, int message)
    {
        lock (tab.Checkpoints)
            return tab.Checkpoints.Where(c => c.Message >= message).Select(c => c.Path.ToLowerInvariant()).Distinct().Count();
    }

    private void OfferRestore(PostRef post, Button anchor)
    {
        if (!CanChange(post, needLatest: false)) return;
        int count = ChangedFilesSince(post.Tab, post.MessageIndex);
        if (count == 0)
        {
            Notice(post.Tab, L.T("No file changes to undo since this message (changes made by commands can't be tracked)."), NoticeKind.Info);
            return;
        }
        var confirm = new MenuItem { Header = L.F("Restore {0} file(s) to how they were before this message — files the agent created are deleted", count) };
        confirm.Click += (_, _) =>
        {
            if (CanChange(post, needLatest: false)) RestoreFiles(post.Tab, post.MessageIndex);
        };
        var flyout = new MenuFlyout();
        flyout.Items.Add(confirm);
        flyout.ShowAt(anchor);
    }

    /// <summary>Puts every file the agent changed at or after this message back as it was before it.</summary>
    private void RestoreFiles(ChatTab tab, int fromMessage)
    {
        System.Collections.Generic.List<FileCheckpoint> points;
        lock (tab.Checkpoints) points = tab.Checkpoints.Where(c => c.Message >= fromMessage).ToList();
        DropCheckpoints(tab, c => c.Message >= fromMessage);
        if (points.Count == 0) return;
        var restored = new System.Collections.Generic.List<string>();
        var failed = new System.Collections.Generic.List<string>();
        string cwd = tab.Agent?.Cwd ?? "";
        foreach (var group in points.GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            string shown = cwd.Length > 0 && first.Path.StartsWith(cwd, StringComparison.OrdinalIgnoreCase)
                ? System.IO.Path.GetRelativePath(cwd, first.Path) : first.Path;
            if (first.TooLarge)
            {
                failed.Add(shown + " " + L.T("(too large to keep a copy)"));
                continue;
            }
            try
            {
                if (first.Original == null)
                {
                    if (System.IO.File.Exists(first.Path)) System.IO.File.Delete(first.Path);
                }
                else
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(first.Path)!);
                    System.IO.File.WriteAllBytes(first.Path, first.Original);
                }
                restored.Add(shown);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                failed.Add(shown + " (" + ex.Message + ")");
            }
        }
        if (restored.Count > 0)
            Notice(tab, L.F("Restored {0} file(s): {1}", restored.Count, string.Join(", ", restored)), NoticeKind.Success);
        if (failed.Count > 0)
            Notice(tab, L.F("Could not restore: {0}", string.Join(", ", failed)), NoticeKind.Warning);
    }

    private async Task RetryPost(PostRef post)
    {
        if (!CanChange(post, needLatest: true) || post.Tab.Agent is not { } agent) return;
        await Resend(post, post.Text, agent, retry: true);
    }

    private void EditPost(PostRef post)
    {
        if (!CanChange(post, needLatest: true)) return;
        if (post.Tab != _active) ActivateTab(post.Tab);
        post.Tab.Editing = post;
        if (!post.IsImage && post.Tab.Agent is { } owner && post.MessageIndex < owner.Messages.Count)
        {
            post.Tab.Attachments.Clear();
            post.Tab.Attachments.AddRange(Agent.ImagesOf(owner.Messages[post.MessageIndex]?["content"]));
        }
        if (post.IsImage)
        {
            // the pictures attached to it come back into the composer, where you can change them
            post.Tab.Attachments.Clear();
            post.Tab.Attachments.AddRange(ReferencesOf(post.Tab, post.Entry!).Attachments);
            post.Tab.Transparent = WasTransparent(post.Entry!);
        }
        _input.Text = post.Text;
        _input.CaretIndex = post.Text.Length;
        UpdateStatus();
        _input.Focus();
    }

    private void CancelEditing()
    {
        if (_active.Editing == null) return;
        _active.Attachments.Clear();
        _active.Editing = null;
        _input.Text = "";
        UpdateStatus();
        _input.Focus();
    }

    /// <summary>Replaces a post with new text (Retry: the same text) and sends it the same way as before.</summary>
    private async Task Resend(PostRef post, string text, Agent agent, bool retry = false)
    {
        var tab = post.Tab;
        if (post.IsImage)
        {
            var (reference, attachments) = ReferencesOf(tab, post.Entry!);
            bool transparent = WasTransparent(post.Entry!);
            RemovePost(post);
            if (text.StartsWith("/image ", StringComparison.OrdinalIgnoreCase))
            {
                await GenerateImageCommand(text["/image ".Length..]);
            }
            else
            {
                tab.EditImage = reference;
                // Retry sends the same pictures again; Edit sends what is in the composer now
                if (retry) await SendImageMessage(tab, agent, text, attachments, transparent);
                else await SendImageMessage(tab, agent, text);
            }
        }
        else
        {
            var pictures = post.MessageIndex >= 0 && post.MessageIndex < agent.Messages.Count
                ? Agent.ImagesOf(agent.Messages[post.MessageIndex]?["content"])
                : new System.Collections.Generic.List<byte[]>();
            RestoreFiles(tab, post.MessageIndex);
            RemovePost(post);
            if (retry || tab.Attachments.Count == 0) { tab.Attachments.Clear(); tab.Attachments.AddRange(pictures); }
            await SendAgentMessage(tab, agent, text);
        }
    }
}
