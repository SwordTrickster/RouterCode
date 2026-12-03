// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Collections.Generic;
using System.Globalization;

namespace RouterCode;

/// <summary>
/// One OpenRouter model. Prices are per token (null = unknown, negative = variable).
/// Reasoning = the model supports the "reasoning" parameter; Images = it accepts image input;
/// Tools = it supports tool calls (the agent needs them); Inputs/Outputs = OpenRouter's modalities (text, image, …).
/// </summary>
public sealed record ModelInfo(string Id, string Name, long Context, double? PriceIn, double? PriceOut, long Created,
    bool Reasoning = false, bool Images = false, bool Tools = true,
    IReadOnlyList<string>? InputKinds = null, IReadOnlyList<string>? OutputKinds = null)
{
    public IReadOnlyList<string> Inputs => InputKinds ?? (Images ? new[] { "text", "image" } : new[] { "text" });
    public IReadOnlyList<string> Outputs => OutputKinds ?? new[] { "text" };

    /// <summary>The part before the slash, e.g. "anthropic".</summary>
    public string Provider => Id.Contains('/') ? Id[..Id.IndexOf('/')] : Id;

    /// <summary>Price per million tokens as text, e.g. "$3", "free", "var" or "?".</summary>
    public static string Price(double? perToken)
    {
        if (!perToken.HasValue) return "?";
        if (perToken < 0.0) return "var";
        if (perToken == 0.0) return L.T("free");
        double perMillion = perToken.Value * 1_000_000.0;
        return "$" + perMillion.ToString(perMillion < 10.0 ? "0.##" : "0.#", CultureInfo.InvariantCulture);
    }
}
