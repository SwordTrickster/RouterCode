// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace RouterCode.Gui;

/// <summary>A file as it was before a change during the turn of user message Message (Original null = it didn't exist).</summary>
internal sealed record FileCheckpoint(int Message, string Path, byte[]? Original, bool TooLarge, int Stored = -1);

internal sealed class ChatTab
{
    public string Id { get; }
    public string Title { get; set; }
    public string? ParentId { get; set; }
    public int BranchPoint { get; set; }
    public Agent? Agent { get; set; }
    public StackPanel Chat { get; }
    public ScrollViewer Scroll { get; }

    public bool Busy { get; set; }
    public bool Unread { get; set; }
    public bool StickToBottom { get; set; } = true;
    public StackPanel? Assistant { get; set; }
    public Expander? ReasonExpander { get; set; }
    public SelectableTextBlock? ReasonText { get; set; }
    public SelectableTextBlock? LiveText { get; set; }
    public StringBuilder ReasonBuf { get; } = new();
    public StringBuilder TextBuf { get; } = new();

    public List<string> History { get; } = new();
    public int HistoryIndex { get; set; } = -1;
    public string HistoryDraft { get; set; } = "";
    public string Draft { get; set; }

    /// <summary>Image mode: messages go straight to the image model (no agent). Not saved.</summary>
    public bool ImageMode => ImageMain;
    /// <summary>The main model is an image model (set from the model picker; same for every tab).</summary>
    public static bool ImageMain { get; set; }
    /// <summary>The image the next image-mode message edits (null = make a new one).</summary>
    public byte[]? EditImage { get; set; }
    public System.Threading.CancellationTokenSource? ImageCts { get; set; }
    /// <summary>Image prompts and pictures shown in this chat (saved with it), in order.</summary>
    public List<(System.Text.Json.Nodes.JsonObject Entry, byte[]? Image)> Extras { get; } = new();
    public int NextImageIndex { get; set; }
    /// <summary>Pictures attached for the next image-mode message (sent as references).</summary>
    public List<byte[]> Attachments { get; } = new();
    /// <summary>Image mode: ask for a transparent background.</summary>
    public bool Transparent { get; set; }
    /// <summary>The message being edited (sending replaces it and its reply), or null.</summary>
    public PostRef? Editing { get; set; }
    /// <summary>The title came from the first message (or a saved chat); it is not changed again.</summary>
    public bool Titled { get; set; }
    /// <summary>File contents before the agent changed them, per message (for undo). Kept in memory only.</summary>
    public List<FileCheckpoint> Checkpoints { get; } = new();
    /// <summary>Index of the user message whose turn is running (file changes are filed under it).</summary>
    public int TurnMessage { get; set; } = -1;
    public int NextCheckpointIndex { get; set; }
    /// <summary>The agent's task list (update_todos).</summary>
    public IReadOnlyList<RouterCode.TodoItem> Todos { get; set; } = Array.Empty<RouterCode.TodoItem>();

    public ChatTab(string title, string? parentId = null, int branchPoint = 0, string? id = null)
    {
        Id = id ?? Guid.NewGuid().ToString("N");
        Title = title;
        ParentId = parentId;
        BranchPoint = branchPoint;
        Chat = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(24, 18, 24, 28),
            MaxWidth = 1040
        };
        Scroll = new ScrollViewer
        {
            Content = Chat,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Draft = "";
    }
}
