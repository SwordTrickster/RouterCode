// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Text;
using System.Text.RegularExpressions;

namespace RouterCode;

public static class TextSafety
{
	private static readonly Regex LongBlanks = new Regex("[ \\t]{40,}", RegexOptions.Compiled);

	public static string Clean(string? P_0)
	{
		if (string.IsNullOrEmpty(P_0))
		{
			return "";
		}
		StringBuilder stringBuilder = null;
		for (int i = 0; i < P_0.Length; i++)
		{
			char c = P_0[i];
			string text = null;
			if (c == '\r')
			{
				text = "";
			}
			else if (c == '\u001b')
			{
				text = "␛";
			}
			else if ((c < ' ' && c != '\n' && c != '\t') || c == '\u007f' || (c >= '\u0080' && c <= '\u009f'))
			{
				text = "\ufffd";
			}
			else if ((c >= '\u202a' && c <= '\u202e') || (c >= '\u2066' && c <= '\u2069') || c == '\u200e' || c == '\u200f' || c == '\u061c')
			{
				text = "\ufffd";
			}
			if (text == null)
			{
				stringBuilder?.Append(c);
				continue;
			}
			if (stringBuilder == null)
			{
				stringBuilder = new StringBuilder(P_0, 0, i, P_0.Length + 16);
			}
			stringBuilder.Append(text);
		}
		return stringBuilder?.ToString() ?? P_0;
	}

	public static string MarkBlanks(string P_0, Func<string, string>? P_1 = null)
	{
		Func<string, string> style = P_1;
		return LongBlanks.Replace(P_0, (Match m) => (style ?? ((Func<string, string>)((string x) => x)))($"⟨{m.Length} blanks⟩"));
	}

	public static string ForApproval(string? P_0)
	{
		return MarkBlanks(Clean(P_0));
	}
}
