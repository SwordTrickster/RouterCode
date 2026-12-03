// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Threading;
using System.Threading.Tasks;

namespace RouterCode;

/// <summary>
/// Host of a sub-agent: its tool calls and approvals appear in the parent's chat (marked ⑂), its streamed text
/// does not — only its final report goes back to the main agent. File changes stay undoable.
/// </summary>
internal sealed class SubagentHost : IAgentHost, IImageHost, IFileWatchHost
{
	private readonly IAgentHost _parent;

	public SubagentHost(IAgentHost parent)
	{
		_parent = parent;
	}

	public void Reasoning(string text) { }

	public void Text(string text) { }

	public void EndAssistant(string text) { }

	public IToolView ToolCall(string tool, string args) => _parent.ToolCall("⑂ " + tool, args);

	public Task<ApprovalResult> Approve(ApprovalRequest request, CancellationToken token) => _parent.Approve(request, token);

	public Task<Answer> ApproveInstructions(string name, string path, string content) => _parent.ApproveInstructions(name, path, content);

	public void Notice(string text, NoticeKind kind = NoticeKind.Info) => _parent.Notice("⑂ " + text, kind);

	public void TurnFinished(TurnStats stats) { }

	public void ShowImage(byte[] image, string caption)
	{
		if (_parent is IImageHost images) images.ShowImage(image, caption);
	}

	public void BeforeFileChange(string path, byte[]? original, bool tooLarge)
	{
		if (_parent is IFileWatchHost watch) watch.BeforeFileChange(path, original, tooLarge);
	}
}
