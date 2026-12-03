// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace RouterCode;

public sealed class SessionInfo
{
    public string Id { get; }
    public string Cwd { get; }
    public string Title { get; }
    public string Model { get; }
    public string? ParentId { get; }
    public int BranchPoint { get; }
    public DateTime Updated { get; }
    public int MessageCount { get; }

    internal SessionInfo(string id, string cwd, string title, string model, string? parentId,
        int branchPoint, DateTime updated, int messageCount)
    {
        Id = id;
        Cwd = cwd;
        Title = title;
        Model = model;
        ParentId = parentId;
        BranchPoint = branchPoint;
        Updated = updated;
        MessageCount = messageCount;
    }
}

public sealed class SessionData
{
    public string Id { get; }
    public string Cwd { get; }
    public string Model { get; }
    public string Title { get; }
    public string? ParentId { get; }
    public int BranchPoint { get; }
    public DateTime Updated { get; }
    public JsonArray Messages { get; }
    public long TotalIn { get; }
    public long TotalOut { get; }
    public double TotalCost { get; }
    public long LastPrompt { get; }
    /// <summary>Image prompts and pictures shown in the chat, with their position ("after" = message count).</summary>
    public JsonArray Extras { get; }
    public bool ImageMode { get; }
    /// <summary>Undo data: which files were changed by which message (the old contents are stored like pictures).</summary>
    public JsonArray Checkpoints { get; }

    public SessionData(string id, string cwd, string model, string title, string? parentId,
        int branchPoint, JsonArray messages, long totalIn, long totalOut, double totalCost,
        long lastPrompt, DateTime? updated = null, JsonArray? extras = null, bool imageMode = false, JsonArray? checkpoints = null)
    {
        Checkpoints = checkpoints ?? new JsonArray();
        Id = id;
        Cwd = cwd;
        Model = model;
        Title = title;
        ParentId = parentId;
        BranchPoint = branchPoint;
        Messages = messages;
        TotalIn = totalIn;
        TotalOut = totalOut;
        TotalCost = totalCost;
        LastPrompt = lastPrompt;
        Updated = updated ?? DateTime.UtcNow;
        Extras = extras ?? new JsonArray();
        ImageMode = imageMode;
    }
}

/// <summary>
/// Per-project conversation store. Each tab (and each branch) is a separate
/// session file, so branches can be listed and reopened independently.
/// </summary>
public static class SessionStore
{
    private static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "sessions");

    // Saved chats contain everything the model saw (file contents, command output, prompts), so they are
    // encrypted like the API key: with Windows DPAPI for the current user. A copied sessions folder
    // (USB stick, sync folder, git) can't be read by anyone else or on another PC.
    private const string Prefix = "RCSESSION1:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RouterCode/session/v1");

    private static string Protect(string json)
        => Prefix + Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Entropy, DataProtectionScope.CurrentUser));

    /// <summary>
    /// Reads a session file and returns its JSON, or null if it can't be decrypted (another PC or account).
    /// Plain-text files written by 1.3 are encrypted in place the first time they are read.
    /// </summary>
    private static string? ReadJson(string path)
    {
        string text = File.ReadAllText(path);
        if (text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(text[Prefix.Length..]), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return null;
            }
        }
        try
        {
            if (JsonNode.Parse(text) is JsonObject) File.WriteAllText(path, Protect(text));
        }
        catch
        {
            // leave unreadable legacy files alone
        }
        return text;
    }

    // Pictures are stored once each, as separate encrypted files, so chat files stay small and listing chats
    // never has to decrypt images.
    private static readonly byte[] ImageEntropy = Encoding.UTF8.GetBytes("RouterCode/session-image/v1");

    private static string ImagePath(string cwd, string id, int n)
        => Path.Combine(DirectoryPath, Hash(cwd) + "-" + Safe(id) + "-img-" + n + ".bin");

    public static void SaveImage(string cwd, string id, int n, byte[] image)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllBytes(ImagePath(cwd, id, n), ProtectedData.Protect(image, ImageEntropy, DataProtectionScope.CurrentUser));
        }
        catch
        {
            // a saved picture is a convenience; failing must not break anything
        }
    }

    public static void DeleteImage(string cwd, string id, int n)
    {
        try
        {
            string path = ImagePath(cwd, id, n);
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>The picture, or null if it is missing or belongs to another PC/account.</summary>
    public static byte[]? LoadImage(string cwd, string id, int n)
    {
        try
        {
            string path = ImagePath(cwd, id, n);
            return File.Exists(path)
                ? ProtectedData.Unprotect(File.ReadAllBytes(path), ImageEntropy, DataProtectionScope.CurrentUser)
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Encrypts any plain-text session files left by version 1.3.</summary>
    public static int MigrateAll()
    {
        int migrated = 0;
        try
        {
            if (!Directory.Exists(DirectoryPath)) return 0;
            foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
            {
                try
                {
                    if (File.ReadAllText(file).StartsWith(Prefix, StringComparison.Ordinal)) continue;
                    ReadJson(file);
                    if (File.ReadAllText(file).StartsWith(Prefix, StringComparison.Ordinal)) migrated++;
                }
                catch
                {
                    // skip
                }
            }
        }
        catch
        {
            // ignore
        }
        return migrated;
    }

    private static string Hash(string cwd)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cwd.ToUpperInvariant())))[..24];

    private static string LegacyPath(string cwd) => Path.Combine(DirectoryPath, Hash(cwd) + ".json");

    private static string PathFor(string cwd, string id)
        => Path.Combine(DirectoryPath, Hash(cwd) + "-" + Safe(id) + ".json");

    private static string Safe(string id)
    {
        var sb = new StringBuilder();
        foreach (char c in id)
            sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        return sb.Length == 0 ? "default" : sb.ToString();
    }

    public static void Save(SessionData session)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var obj = new JsonObject
            {
                ["id"] = session.Id,
                ["cwd"] = session.Cwd,
                ["model"] = session.Model,
                ["title"] = session.Title,
                ["parentId"] = session.ParentId,
                ["branchPoint"] = session.BranchPoint,
                ["updated"] = session.Updated.ToString("o"),
                ["totalIn"] = session.TotalIn,
                ["totalOut"] = session.TotalOut,
                ["totalCost"] = session.TotalCost,
                ["lastPrompt"] = session.LastPrompt,
                ["messages"] = session.Messages.DeepClone(),
                ["extras"] = session.Extras.DeepClone(),
                ["imageMode"] = session.ImageMode,
                ["checkpoints"] = session.Checkpoints.DeepClone()
            };
            string path = session.Id == "legacy" ? LegacyPath(session.Cwd) : PathFor(session.Cwd, session.Id);
            File.WriteAllText(path, Protect(obj.ToJsonString()));
        }
        catch
        {
            // A session is a convenience; failure to save must not break a turn.
        }
    }

    public static SessionData? Load(string cwd, string id)
    {
        try
        {
            string path = id == "legacy" ? LegacyPath(cwd) : PathFor(cwd, id);
            if (!File.Exists(path)) return null;
            string? json = ReadJson(path);
            return json == null ? null : Parse(json, cwd, id);
        }
        catch
        {
            return null;
        }
    }

    public static SessionData? Load(string cwd)
    {
        SessionInfo? latest = List(cwd).FirstOrDefault();
        return latest == null ? null : Load(cwd, latest.Id);
    }

    public static List<SessionInfo> List(string cwd)
    {
        var result = new List<SessionInfo>();
        try
        {
            if (!Directory.Exists(DirectoryPath)) return result;
            string prefix = Hash(cwd);
            foreach (string file in Directory.EnumerateFiles(DirectoryPath, prefix + "*.json"))
            {
                try
                {
                    string? json = ReadJson(file);
                    if (json == null || JsonNode.Parse(json) is not JsonObject obj) continue;
                    if (!string.Equals(obj["cwd"]?.ToString(), cwd, StringComparison.OrdinalIgnoreCase)) continue;
                    string id = obj["id"]?.ToString() ?? "legacy";
                    string title = obj["title"]?.ToString() ?? "";
                    if (title.Length == 0) title = FirstUserText(obj["messages"] as JsonArray) ?? "conversation";
                    DateTime updated = DateTime.TryParse(obj["updated"]?.ToString(), out DateTime parsed)
                        ? parsed : File.GetLastWriteTimeUtc(file);
                    int count = (obj["messages"] as JsonArray)?.Count ?? 0;
                    result.Add(new SessionInfo(id, cwd, title, obj["model"]?.ToString() ?? "",
                        obj["parentId"]?.ToString(), Int(obj["branchPoint"]), updated, count));
                }
                catch
                {
                    // skip unreadable session
                }
            }
        }
        catch
        {
            // ignore
        }
        return result.OrderByDescending(s => s.Updated).ToList();
    }

    public static void Delete(string cwd, string id)
    {
        try
        {
            string path = id == "legacy" ? LegacyPath(cwd) : PathFor(cwd, id);
            if (File.Exists(path)) File.Delete(path);
            foreach (string image in Directory.EnumerateFiles(DirectoryPath, Hash(cwd) + "-" + Safe(id) + "-img-*.bin"))
                File.Delete(image);
        }
        catch
        {
            // ignore
        }
    }

    public static void Delete(string cwd)
    {
        try
        {
            if (!Directory.Exists(DirectoryPath)) return;
            string prefix = Hash(cwd);
            foreach (string file in Directory.EnumerateFiles(DirectoryPath, prefix + "*.json")
                         .Concat(Directory.EnumerateFiles(DirectoryPath, prefix + "*.bin")))
                File.Delete(file);
        }
        catch
        {
            // ignore
        }
    }

    private static SessionData? Parse(string json, string cwd, string id)
    {
        if (JsonNode.Parse(json) is not JsonObject obj) return null;
        if (!string.Equals(obj["cwd"]?.ToString(), cwd, StringComparison.OrdinalIgnoreCase)) return null;
        if (obj["messages"] is not JsonArray messages) return null;
        string title = obj["title"]?.ToString() ?? "";
        if (title.Length == 0) title = FirstUserText(messages) ?? "conversation";
        DateTime updated = DateTime.TryParse(obj["updated"]?.ToString(), out DateTime parsed)
            ? parsed : DateTime.UtcNow;
        return new SessionData(
            obj["id"]?.ToString() ?? id,
            cwd,
            obj["model"]?.ToString() ?? "",
            title,
            obj["parentId"]?.ToString(),
            Int(obj["branchPoint"]),
            (JsonArray)messages.DeepClone(),
            Long(obj["totalIn"]),
            Long(obj["totalOut"]),
            Double(obj["totalCost"]),
            Long(obj["lastPrompt"]),
            updated,
            obj["extras"] is JsonArray extras ? (JsonArray)extras.DeepClone() : new JsonArray(),
            obj["imageMode"] is JsonValue im && im.TryGetValue<bool>(out bool imageMode) && imageMode,
            obj["checkpoints"] is JsonArray checkpoints ? (JsonArray)checkpoints.DeepClone() : null);
    }

    private static string? FirstUserText(JsonArray? messages)
    {
        if (messages == null) return null;
        foreach (var node in messages)
        {
            if (node is not JsonObject m) continue;
            if (m["role"]?.ToString() != "user") continue;
            string text = m["content"]?.ToString() ?? "";
            if (text.Length == 0) continue;
            text = text.Replace('\r', ' ').Replace('\n', ' ');
            return text.Length > 60 ? text[..60] + "…" : text;
        }
        return null;
    }

    private static int Int(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<int>(out int n) ? n : 0;

    private static long Long(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<long>(out long n) ? n : 0;

    private static double Double(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<double>(out double n) ? n : 0;
}
