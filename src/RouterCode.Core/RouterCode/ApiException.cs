// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;

namespace RouterCode;

public sealed class ApiException : Exception
{
	public ApiException(string P_0)
		: base(P_0)
	{
	}
}
