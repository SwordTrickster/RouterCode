// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace RouterCode;

/// <summary>
/// The last downloaded model list, saved as models-cache.json next to the app (public data, only the fields
/// RouterCode uses). Lets the model picker open instantly and work offline, and the status bar show prices.
/// </summary>
public static class ModelCache
{
    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "models-cache.json");
    private static List<ModelInfo>? _models;
    private static Dictionary<string, ModelInfo> _byId = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime? _savedAt;

    /// <summary>When the list was downloaded (UTC), or null if there is no saved list.</summary>
    public static DateTime? SavedAt { get { EnsureLoaded(); return _savedAt; } }

    public static IReadOnlyList<ModelInfo> Models { get { EnsureLoaded(); return _models!; } }

    /// <summary>The model with this id; "vendor/model:online" falls back to "vendor/model".</summary>
    public static ModelInfo? Find(string id)
    {
        EnsureLoaded();
        if (_byId.TryGetValue(id, out var model)) return model;
        int colon = id.IndexOf(':');
        return colon > 0 && _byId.TryGetValue(id[..colon], out model) ? model : null;
    }

    public static void Save(IEnumerable<ModelInfo> models)
    {
        _models = models.ToList();
        _savedAt = DateTime.UtcNow;
        Index();
        try
        {
            var list = new JsonArray(_models.Select(m => (JsonNode)new JsonObject
            {
                ["id"] = m.Id,
                ["name"] = m.Name,
                ["context"] = m.Context,
                ["in"] = m.PriceIn,
                ["out"] = m.PriceOut,
                ["created"] = m.Created,
                ["reasoning"] = m.Reasoning,
                ["images"] = m.Images,
                ["tools"] = m.Tools,
                ["inputs"] = new JsonArray(m.Inputs.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray()),
                ["outputs"] = new JsonArray(m.Outputs.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray())
            }).ToArray());
            var root = new JsonObject
            {
                ["saved"] = _savedAt.Value.ToString("o", CultureInfo.InvariantCulture),
                ["models"] = list
            };
            File.WriteAllText(FilePath, root.ToJsonString());
        }
        catch
        {
            // a cache is a convenience; failing to write it must not break anything
        }
    }

    private static void EnsureLoaded()
    {
        if (_models != null) return;
        _models = new List<ModelInfo>();
        try
        {
            if (File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject root)
            {
                if (DateTime.TryParse(root["saved"]?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var saved))
                    _savedAt = saved;
                if (root["models"] is JsonArray list)
                {
                    foreach (var node in list.OfType<JsonObject>())
                    {
                        string? id = node["id"]?.ToString();
                        if (string.IsNullOrEmpty(id)) continue;
                        _models.Add(new ModelInfo(
                            id,
                            node["name"]?.ToString() ?? id,
                            Long(node["context"]),
                            Double(node["in"]),
                            Double(node["out"]),
                            Long(node["created"]),
                            node["reasoning"] is JsonValue r && r.TryGetValue<bool>(out bool rb) && rb,
                            node["images"] is JsonValue i && i.TryGetValue<bool>(out bool ib) && ib,
                            // lists saved before 1.12 only held tool-capable models
                            node["tools"] is not JsonValue t || !t.TryGetValue<bool>(out bool tb) || tb,
                            Kinds(node["inputs"]),
                            Kinds(node["outputs"])));
                    }
                }
            }
        }
        catch
        {
            _models.Clear();
            _savedAt = null;
        }
        Index();
    }

    private static void Index()
    {
        _byId = new Dictionary<string, ModelInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in _models ?? new List<ModelInfo>()) _byId.TryAdd(m.Id, m);
    }

    private static List<string>? Kinds(JsonNode? n)
        => n is JsonArray a ? a.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList() : null;

    private static long Long(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out long x) ? x : 0;
    private static double? Double(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out double x) ? x : null;
}
