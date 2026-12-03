// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

namespace RouterCode;

public sealed class ApprovalRequest
{
	public ApprovalKind Kind { get; set; }

	public string Tool { get; set; } = "";


	public string? Reason { get; set; }

	public string? AlwaysLabel { get; set; }

	public string? Path { get; set; }

	public string? Command { get; set; }

	public string? Content { get; set; }

	public bool Overwrite { get; set; }

	public string? OldText { get; set; }

	public string? NewText { get; set; }

	public bool ReplaceAll { get; set; }

	/// <summary>Image generation: the prompt, model and aspect ratio.</summary>
	public string? Prompt { get; set; }

	public string? ImageModel { get; set; }

	public string? AspectRatio { get; set; }

	/// <summary>fetch_url: the address.</summary>
	public string? Url { get; set; }

	/// <summary>run_command: starts in the background and keeps running.</summary>
	public bool Background { get; set; }

	/// <summary>Label of the "always in this project (saved)" button, or null when that isn't offered.</summary>
	public string? ProjectLabel { get; set; }
}
