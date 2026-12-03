// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Collections.Generic;

namespace RouterCode;

/// <summary>Optional: told before a tool changes a file, with its old content (null = it didn't exist), so it can be undone.</summary>
public interface IFileWatchHost
{
	void BeforeFileChange(string path, byte[]? original, bool tooLarge);
}

/// <summary>Optional: shows the agent's task list (update_todos).</summary>
public interface ITodoHost
{
	void Todos(IReadOnlyList<TodoItem> items);
}

/// <summary>One task: Status is pending, in_progress or completed.</summary>
public sealed record TodoItem(string Text, string Status);
