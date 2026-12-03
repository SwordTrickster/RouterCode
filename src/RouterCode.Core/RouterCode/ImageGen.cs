// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Collections.Generic;

namespace RouterCode;

/// <summary>A model from OpenRouter's Images API (/api/v1/images/models).</summary>
/// <remarks>MaxReferences: how many input images the model accepts for edits (0 = it can't edit images).</remarks>
public sealed record ImageModel(string Id, string Name, long Created, IReadOnlyList<string> AspectRatios, string Description, int MaxReferences = 0, bool Transparent = false);

/// <summary>A generated image: verified bytes, its real format, what it cost and which model made it.</summary>
public sealed record GeneratedImage(byte[] Bytes, string MediaType, double Cost, string Model)
{
    public string Extension => MediaType switch
    {
        "image/jpeg" => ".jpg",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        _ => ".png"
    };
}

/// <summary>Front ends that can show images in the chat (the desktop app).</summary>
public interface IImageHost
{
    void ShowImage(byte[] image, string caption);
}
