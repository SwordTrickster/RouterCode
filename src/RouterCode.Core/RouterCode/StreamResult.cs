// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Collections.Generic;
using System.Text;
using System.Text.Json.Nodes;

namespace RouterCode;

internal sealed class StreamResult
{
	public StringBuilder Text = new StringBuilder();

	public SortedDictionary<int, (string Id, string Name, StringBuilder Args)> Calls = new SortedDictionary<int, (string, string, StringBuilder)>();

	public SortedDictionary<int, JsonObject> Reasoning = new SortedDictionary<int, JsonObject>();

	public string? Finish;

	public bool Cancelled;
}
