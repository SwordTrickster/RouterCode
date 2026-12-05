// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>
/// The "Changes" card after a reply (every file the agent changed, with a diff), undo data saved with the chat,
/// background commands (/jobs), the cost overview (/usage) and interface zoom.
/// </summary>
internal sealed partial class MainWindow
{
    // ---------- changes card ----------

    /// <summary>Shows what the turn of this message changed: one expandable diff per file.</summary>
    private void ShowChanges(ChatTab tab, int message)
    {
        List<FileCheckpoint> points;
        lock (tab.Checkpoints) points = tab.Checkpoints.Where(c => c.Message == message).ToList();
        if (points.Count == 0) return;
        string cwd = tab.Agent?.Cwd ?? "";
        var files = new StackPanel { Spacing = 4 };
        int totalAdded = 0, totalRemoved = 0;
        foreach (var point in points)
        {
            string shown = cwd.Length > 0 && point.Path.StartsWith(cwd, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(cwd, point.Path) : point.Path;
            byte[]? now = null;
            try { if (File.Exists(point.Path)) now = File.ReadAllBytes(point.Path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            string summary;
            Control? body = null;
            if (point.TooLarge)
            {
                summary = L.T("changed (too large to compare)");
            }
            else if (IsBinary(point.Original) || IsBinary(now))
            {
                summary = point.Original == null ? L.T("created (binary file)") : now == null ? L.T("deleted") : L.T("changed (binary file)");
            }
            else
            {
                string before = point.Original == null ? "" : Encoding.UTF8.GetString(point.Original);
                string after = now == null ? "" : Encoding.UTF8.GetString(now);
                var lines = Diff(Split(before), Split(after), out int added, out int removed);
                totalAdded += added;
                totalRemoved += removed;
                summary = (point.Original == null ? L.T("created") + " · " : now == null ? L.T("deleted") + " · " : "") + $"+{added} −{removed}";
                body = DiffView(lines);
            }
            var header = new TextBlock { Text = TextSafety.Clean(shown) + "   " + summary, FontFamily = Look.Mono, FontSize = 12.5 };
            if (body == null) files.Children.Add(new Border { Padding = new Thickness(8, 4), Child = header });
            else files.Children.Add(new Expander { Header = header, Content = body, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6) });
        }
        var title = Look.Text(L.F("Changes in this reply · {0} file(s) · +{1} −{2}", points.Count, totalAdded, totalRemoved), 13, 1, FontWeight.DemiBold);
        var note = Look.MutedText(L.T("↶ under your message puts these files back as they were."), 11.5);
        AddToChat(tab, Card(Look.Line, new StackPanel { Spacing = 6, Children = { title, files, note } }));
    }

    private static bool IsBinary(byte[]? data) => data != null && Array.IndexOf(data, (byte)0, 0, Math.Min(data.Length, 8000)) >= 0;

    private static string[] Split(string text) => text.Length == 0 ? Array.Empty<string>() : text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

    /// <summary>A line diff: common start and end are skipped, the middle compared with LCS (up to ~4 M cells).</summary>
    private static List<(char Kind, string Text)> Diff(string[] a, string[] b, out int added, out int removed)
    {
        int start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        int endA = a.Length, endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1]) { endA--; endB--; }
        int n = endA - start, m = endB - start;
        var middle = new List<(char, string)>();
        if ((long)n * m <= 4_000_000)
        {
            var lcs = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
                for (int j = m - 1; j >= 0; j--)
                    lcs[i, j] = a[start + i] == b[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            int x = 0, y = 0;
            while (x < n || y < m)
            {
                if (x < n && y < m && a[start + x] == b[start + y]) { middle.Add((' ', a[start + x])); x++; y++; }
                else if (y < m && (x == n || lcs[x, y + 1] >= lcs[x + 1, y])) { middle.Add(('+', b[start + y])); y++; }
                else { middle.Add(('-', a[start + x])); x++; }
            }
        }
        else
        {
            for (int i = 0; i < n; i++) middle.Add(('-', a[start + i]));
            for (int j = 0; j < m; j++) middle.Add(('+', b[start + j]));
        }
        added = middle.Count(l => l.Item1 == '+');
        removed = middle.Count(l => l.Item1 == '-');
        // keep 2 lines of context around changes
        var all = new List<(char Kind, string Text)>();
        for (int i = Math.Max(0, start - 2); i < start; i++) all.Add((' ', a[i]));
        all.AddRange(middle);
        for (int i = endA; i < Math.Min(a.Length, endA + 2); i++) all.Add((' ', a[i]));
        var keep = new bool[all.Count];
        for (int i = 0; i < all.Count; i++)
            if (all[i].Kind != ' ')
                for (int k = Math.Max(0, i - 2); k <= Math.Min(all.Count - 1, i + 2); k++) keep[k] = true;
        var result = new List<(char, string)>();
        bool gap = false;
        for (int i = 0; i < all.Count; i++)
        {
            if (keep[i]) { result.Add(all[i]); gap = false; }
            else if (!gap) { result.Add(('…', "")); gap = true; }
        }
        return result;
    }

    private static Control DiffView(List<(char Kind, string Text)> lines)
    {
        var panel = new StackPanel();
        foreach (var (kind, text) in lines.Take(400))
        {
            panel.Children.Add(new Border
            {
                Background = kind == '+' ? Look.AddedBg : kind == '-' ? Look.RemovedBg : Brushes.Transparent,
                Child = new SelectableTextBlock
                {
                    Text = kind == '…' ? "  ⋯" : kind + " " + TextSafety.Clean(text.Length > 400 ? text[..400] + "…" : text),
                    FontFamily = Look.Mono,
                    FontSize = 12,
                    Foreground = kind == '…' ? Look.Subtle : Look.TextBrush,
                    TextWrapping = TextWrapping.NoWrap
                }
            });
        }
        if (lines.Count > 400) panel.Children.Add(Look.MutedText(L.F("… {0} more lines", lines.Count - 400), 11.5));
        return new ScrollViewer { Content = panel, MaxHeight = 420, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    // ---------- undo data saved with the chat ----------

    private const int CheckpointFileBase = 1_000_000; // stored like pictures, numbered from here
    private const long CheckpointLimit = 100_000_000; // per chat

    /// <summary>Writes new undo copies (encrypted, like pictures) and returns the list for the session file.</summary>
    private JsonArray SaveCheckpoints(ChatTab tab)
    {
        var list = new JsonArray();
        if (tab.Agent == null) return list;
        lock (tab.Checkpoints)
        {
            long total = tab.Checkpoints.Sum(c => (long)(c.Original?.Length ?? 0));
            for (int i = 0; i < tab.Checkpoints.Count; i++)
            {
                var c = tab.Checkpoints[i];
                if (c.Original != null && c.Stored < 0)
                {
                    if (total > CheckpointLimit) continue; // too much: this one stays in memory only
                    int n = CheckpointFileBase + tab.NextCheckpointIndex++;
                    SessionStore.SaveImage(tab.Agent.Cwd, tab.Id, n, c.Original);
                    tab.Checkpoints[i] = c = c with { Stored = n };
                }
                if (c.Original != null && c.Stored < 0) continue;
                list.Add(new JsonObject { ["m"] = c.Message, ["path"] = c.Path, ["n"] = c.Original == null ? null : c.Stored, ["big"] = c.TooLarge });
            }
        }
        return list;
    }

    private static void LoadCheckpoints(ChatTab tab, JsonArray? saved, string cwd)
    {
        if (saved == null) return;
        int highest = -1;
        lock (tab.Checkpoints)
        {
            foreach (JsonObject o in saved.OfType<JsonObject>())
            {
                string path = o["path"]?.ToString() ?? "";
                if (path.Length == 0 || o["m"] is not JsonValue mv || !mv.TryGetValue<int>(out int m)) continue;
                bool big = o["big"] is JsonValue bv && bv.TryGetValue<bool>(out bool b) && b;
                byte[]? original = null;
                int stored = -1;
                if (o["n"] is JsonValue nv && nv.TryGetValue<int>(out int n))
                {
                    original = SessionStore.LoadImage(cwd, tab.Id, n);
                    if (original == null) continue; // copy missing (other PC/account): can't undo this file
                    stored = n;
                    highest = Math.Max(highest, n - CheckpointFileBase);
                }
                tab.Checkpoints.Add(new FileCheckpoint(m, path, original, big, stored));
            }
        }
        tab.NextCheckpointIndex = highest + 1;
    }

    /// <summary>Removes undo data (and its saved copies) that no longer applies.</summary>
    private static void DropCheckpoints(ChatTab tab, Predicate<FileCheckpoint> which)
    {
        List<FileCheckpoint> gone;
        lock (tab.Checkpoints)
        {
            gone = tab.Checkpoints.Where(c => which(c)).ToList();
            tab.Checkpoints.RemoveAll(which);
        }
        if (tab.Agent == null) return;
        foreach (var c in gone.Where(c => c.Stored >= 0)) SessionStore.DeleteImage(tab.Agent.Cwd, tab.Id, c.Stored);
    }

    // ---------- after compaction: keep the full chat as a copy ----------

    /// <summary>
    /// Saves the uncompacted conversation as its own chat ("↳ title · before compaction"), so nothing that was in
    /// it is lost, and keeps undo data only for the message that is still running.
    /// </summary>
    private void OnCompacted(ChatTab tab, JsonArray before, int currentMessage)
    {
        if (tab.Agent is { } agent && before.Count > 1)
        {
            try
            {
                string id = Guid.NewGuid().ToString("N");
                var extras = new JsonArray();
                int n = 0;
                foreach (var (entry, image) in tab.Extras)
                {
                    var copy = (JsonObject)entry.DeepClone();
                    copy.Remove("img");
                    if (image != null)
                    {
                        copy["img"] = n;
                        SessionStore.SaveImage(agent.Cwd, id, n++, image);
                    }
                    extras.Add(copy);
                }
                string title = tab.Title + " · " + L.T("before compaction");
                SessionStore.Save(new SessionData(id, agent.Cwd, _config.Model, title, tab.Id, 0, (JsonArray)before.DeepClone(),
                    agent.TotalIn, agent.TotalOut, agent.TotalCost, 0, extras: extras));
                Notice(tab, L.F("The full chat before compaction is kept as \"{0}\" in the chat list.", title), NoticeKind.Info);
                RefreshSidebar();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Notice(tab, L.F("Could not keep a copy of the full chat: {0}", ex.Message), NoticeKind.Warning);
            }
        }
        // file changes of the running message stay undoable; older ones refer to messages that are gone now
        int running = tab.TurnMessage;
        DropCheckpoints(tab, c => currentMessage < 0 || c.Message != running);
        if (currentMessage >= 0)
        {
            lock (tab.Checkpoints)
                for (int i = 0; i < tab.Checkpoints.Count; i++)
                    tab.Checkpoints[i] = tab.Checkpoints[i] with { Message = currentMessage };
            tab.TurnMessage = currentMessage;
        }
        SaveTab(tab);
        UpdateStatus();
    }

    // ---------- background commands ----------

    private void ShowJobs(string arg)
    {
        string[] parts = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && parts[0].Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            if (parts[1].Equals("all", StringComparison.OrdinalIgnoreCase)) { Tools.StopAllJobs(); Notice(L.T("All background commands stopped."), NoticeKind.Success); }
            else if (int.TryParse(parts[1].TrimStart('#'), out int id) && Tools.StopJob(id)) Notice(L.F("Background command #{0} stopped.", id), NoticeKind.Success);
            else Notice(L.T("Use /jobs stop followed by a number from the list, or /jobs stop all."), NoticeKind.Warning);
            UpdateStatus();
            return;
        }
        var jobs = Tools.Jobs;
        string body = jobs.Count == 0
            ? L.T("No background commands. The agent starts them with run_command background=true (dev servers, watchers).")
            : string.Join("\n", jobs.Select(j => $"- **#{j.Id}** `{j.Command.Replace("`", "'")}` — "
                + (j.Running ? L.F("running since {0}", j.Started.ToString("HH:mm")) : L.F("finished (exit code {0})", j.ExitCode?.ToString() ?? "?"))))
              + "\n\n" + L.T("`/jobs stop 2` stops one, `/jobs stop all` stops all. They also stop when RouterCode closes.");
        AddToChat(Card(null, Markdown.Render(L.T("### Background commands") + "\n" + body, Copy)));
    }

    // ---------- /usage ----------

    private void ShowUsage()
    {
        var usage = _config.Usage;
        var today = DateTime.Now.Date;
        string Day(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        double Sum(Func<string, bool> days) => usage.Where(d => days(d.Key)).Sum(d => d.Value.Values.Sum());
        var sb = new StringBuilder(L.T("### Spending")).Append('\n');
        sb.Append(L.F("Today **{0}** · last 7 days **{1}** · last 30 days **{2}**",
            SpendGuard.Money(Sum(d => d == Day(today))),
            SpendGuard.Money(Sum(d => string.CompareOrdinal(d, Day(today.AddDays(-6))) >= 0)),
            SpendGuard.Money(Sum(d => string.CompareOrdinal(d, Day(today.AddDays(-29))) >= 0)))).Append("\n\n");
        sb.Append("| ").Append(L.T("Day")).Append(" | ").Append(L.T("Cost")).Append(" |\n|---|---:|\n");
        for (int i = 0; i < 7; i++)
        {
            var d = today.AddDays(-i);
            double cost = usage.TryGetValue(Day(d), out var m) ? m.Values.Sum() : 0;
            sb.Append("| ").Append((d.ToString("ddd", L.Culture) + " " + d.ToString("M", L.Code == "en" ? CultureInfo.GetCultureInfo("en-US") : L.Culture))).Append(" | ").Append(SpendGuard.Money(cost)).Append(" |\n");
        }
        var models = usage.Where(d => string.CompareOrdinal(d.Key, Day(today.AddDays(-29))) >= 0)
            .SelectMany(d => d.Value).GroupBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Model: g.Key, Cost: g.Sum(kv => kv.Value))).OrderByDescending(x => x.Cost).Take(15).ToList();
        if (models.Count > 0)
        {
            sb.Append("\n").Append(L.T("**By model** (last 30 days)")).Append("\n\n| ").Append(L.T("Model")).Append(" | ").Append(L.T("Cost")).Append(" |\n|---|---:|\n");
            foreach (var (model, cost) in models) sb.Append("| `").Append(model).Append("` | ").Append(SpendGuard.Money(cost)).Append(" |\n");
        }
        sb.Append('\n').Append(L.T("Costs as reported by OpenRouter, recorded on this PC since version 1.18."));
        AddToChat(Card(null, Markdown.Render(sb.ToString(), Copy)));
    }

    // ---------- zoom ----------

    private LayoutTransformControl _zoomHost = null!;

    private void SetZoom(double scale, bool announce = true)
    {
        scale = Math.Round(Math.Clamp(scale, 0.7, 2.0), 2);
        _config.UiScale = scale;
        _config.Save();
        _zoomHost.LayoutTransform = new ScaleTransform(scale, scale);
        if (announce) Notice(L.F("Zoom: {0} % (Ctrl+0 resets)", Math.Round(scale * 100)), NoticeKind.Info);
    }
}
