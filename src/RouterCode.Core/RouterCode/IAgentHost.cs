// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Threading;
using System.Threading.Tasks;

namespace RouterCode;

public interface IAgentHost
{
	void Reasoning(string P_0);

	void Text(string P_0);

	void EndAssistant(string P_0);

	IToolView ToolCall(string P_0, string P_1);

	Task<ApprovalResult> Approve(ApprovalRequest P_0, CancellationToken P_1);

	Task<Answer> ApproveInstructions(string P_0, string P_1, string P_2);

	void Notice(string P_0, NoticeKind P_1 = NoticeKind.Info);

	void TurnFinished(TurnStats P_0);
}
