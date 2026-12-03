// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace RouterCode;

public sealed class ApprovalResult : IEquatable<ApprovalResult>
{
	[CompilerGenerated]
	private Type EqualityContract
	{
		[CompilerGenerated]
		get
		{
			return typeof(ApprovalResult);
		}
	}

	public Answer Answer { get; }

	public string? Feedback { get; }

	public ApprovalResult(Answer P_0, string? P_1 = null)
	{
		Answer = P_0;
		Feedback = P_1;
		// base constructor
	}

	[CompilerGenerated]
	public override string ToString()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("ApprovalResult");
		stringBuilder.Append(" { ");
		if (PrintMembers(stringBuilder))
		{
			stringBuilder.Append(' ');
		}
		stringBuilder.Append('}');
		return stringBuilder.ToString();
	}

	[CompilerGenerated]
	private bool PrintMembers(StringBuilder P_0)
	{
		RuntimeHelpers.EnsureSufficientExecutionStack();
		P_0.Append("Answer = ");
		P_0.Append(Answer.ToString());
		P_0.Append(", Feedback = ");
		P_0.Append((object?)Feedback);
		return true;
	}

	[CompilerGenerated]
	public static bool operator !=(ApprovalResult? P_0, ApprovalResult? P_1)
	{
		return !(P_0 == P_1);
	}

	[CompilerGenerated]
	public static bool operator ==(ApprovalResult? P_0, ApprovalResult? P_1)
	{
		if ((object)P_0 != P_1)
		{
			return P_0?.Equals(P_1) ?? false;
		}
		return true;
	}

	[CompilerGenerated]
	public override int GetHashCode()
	{
		return (EqualityComparer<Type>.Default.GetHashCode(EqualityContract) * -1521134295 + EqualityComparer<Answer>.Default.GetHashCode(Answer)) * -1521134295 + EqualityComparer<string>.Default.GetHashCode(Feedback);
	}

	[CompilerGenerated]
	public override bool Equals(object? P_0)
	{
		return Equals(P_0 as ApprovalResult);
	}

	[CompilerGenerated]
	public bool Equals(ApprovalResult? P_0)
	{
		if ((object)this != P_0)
		{
			if ((object)P_0 != null && EqualityContract == P_0.EqualityContract && EqualityComparer<Answer>.Default.Equals(Answer, P_0.Answer))
			{
				return EqualityComparer<string>.Default.Equals(Feedback, P_0.Feedback);
			}
			return false;
		}
		return true;
	}
}
