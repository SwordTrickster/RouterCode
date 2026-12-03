// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace RouterCode;

public sealed class TurnStats : IEquatable<TurnStats>
{
	[CompilerGenerated]
	private Type EqualityContract
	{
		[CompilerGenerated]
		get
		{
			return typeof(TurnStats);
		}
	}

	public double Seconds { get; }

	public long In { get; }

	public long Out { get; }

	public double Cost { get; }

	public long Context { get; }

	/// <summary>Prompt tokens served from the provider's cache this turn.</summary>
	public long Cached { get; set; }

	public TurnStats(double P_0, long P_1, long P_2, double P_3, long P_4)
	{
		Seconds = P_0;
		In = P_1;
		Out = P_2;
		Cost = P_3;
		Context = P_4;
		// base constructor
	}

	[CompilerGenerated]
	public override string ToString()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("TurnStats");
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
		P_0.Append("Seconds = ");
		P_0.Append(Seconds.ToString());
		P_0.Append(", In = ");
		P_0.Append(In.ToString());
		P_0.Append(", Out = ");
		P_0.Append(Out.ToString());
		P_0.Append(", Cost = ");
		P_0.Append(Cost.ToString());
		P_0.Append(", Context = ");
		P_0.Append(Context.ToString());
		return true;
	}

	[CompilerGenerated]
	public static bool operator !=(TurnStats? P_0, TurnStats? P_1)
	{
		return !(P_0 == P_1);
	}

	[CompilerGenerated]
	public static bool operator ==(TurnStats? P_0, TurnStats? P_1)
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
		return ((((EqualityComparer<Type>.Default.GetHashCode(EqualityContract) * -1521134295 + EqualityComparer<double>.Default.GetHashCode(Seconds)) * -1521134295 + EqualityComparer<long>.Default.GetHashCode(In)) * -1521134295 + EqualityComparer<long>.Default.GetHashCode(Out)) * -1521134295 + EqualityComparer<double>.Default.GetHashCode(Cost)) * -1521134295 + EqualityComparer<long>.Default.GetHashCode(Context);
	}

	[CompilerGenerated]
	public override bool Equals(object? P_0)
	{
		return Equals(P_0 as TurnStats);
	}

	[CompilerGenerated]
	public bool Equals(TurnStats? P_0)
	{
		if ((object)this != P_0)
		{
			if ((object)P_0 != null && EqualityContract == P_0.EqualityContract && EqualityComparer<double>.Default.Equals(Seconds, P_0.Seconds) && EqualityComparer<long>.Default.Equals(In, P_0.In) && EqualityComparer<long>.Default.Equals(Out, P_0.Out) && EqualityComparer<double>.Default.Equals(Cost, P_0.Cost))
			{
				return EqualityComparer<long>.Default.Equals(Context, P_0.Context);
			}
			return false;
		}
		return true;
	}
}
