// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace RouterCode.Gui;

/// <summary>
/// Claude Code-style extras: the agent's task list, /init, "# note" for AGENTS.md, /export, /permissions,
/// your own slash commands, and a taskbar flash when a reply finishes in the background.
/// </summary>
internal sealed partial class MainWindow
{
    // ---------- task list (update_todos) ----------

    private Border _todoPanel = null!;
    private StackPanel _todoList = null!;
    private TextBlock _todoTitle = null!;

    private Border BuildTodoPanel()
    {
        _todoTitle = new TextBlock { FontSize = 12, FontWeight = FontWeight.DemiBold, Foreground = Look.Muted, VerticalAlignment = VerticalAlignment.Center };
        var hide = Look.SmallButton("✕", () =>
        {
            _active.Todos = Array.Empty<TodoItem>();
            RenderTodos();
        }, L.T("Hide the task list"));
        hide.Padding = new Thickness(6, 0);
        hide.MinHeight = 0;
        hide.Focusable = false;
        Avalonia.Automation.AutomationProperties.SetName(hide, L.T("Hide the task list"));
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(hide, Dock.Right);
        head.Children.Add(hide);
        head.Children.Add(_todoTitle);
        _todoList = new StackPanel { Spacing = 2 };
        _todoPanel = new Border
        {
            Background = Look.Faint,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6),
            Margin = new Thickness(27, 0, 0, 8),
            IsVisible = false,
            Child = new StackPanel
            {
                Children =
                {
                    head,
                    new ScrollViewer { Content = _todoList, MaxHeight = 150, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
                }
            }
        };
        return _todoPanel;
    }

    private void ShowTodos(ChatTab tab, IReadOnlyList<TodoItem> items)
    {
        tab.Todos = items;
        if (tab == _active) RenderTodos();
    }

    private void RenderTodos()
    {
        if (_todoPanel == null || _active == null) return;
        var items = _active.Todos;
        _todoPanel.IsVisible = items.Count > 0;
        _todoList.Children.Clear();
        if (items.Count == 0) return;
        _todoTitle.Text = L.F("Tasks · {0}/{1} done", items.Count(i => i.Status == "completed"), items.Count);
        foreach (var item in items)
        {
            bool done = item.Status == "completed", now = item.Status == "in_progress";
            _todoList.Children.Add(new TextBlock
            {
                Text = (done ? "☑  " : now ? "▶  " : "☐  ") + TextSafety.Clean(item.Text),
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = now ? FontWeight.DemiBold : FontWeight.Normal,
                Foreground = done ? Look.Subtle : now ? Look.Accent : Look.TextBrush,
                TextDecorations = done ? TextDecorations.Strikethrough : null
            });
        }
    }

    // ---------- /init and "# note" ----------

    private const string InitPrompt =
        "Analyze this project and create AGENTS.md in the project root (if it already exists, read it and improve it instead). " +
        "It is a short guide for coding agents working here: what the project is, the important folders and files, the exact commands " +
        "to build, run and test it, coding conventions you can see in the code, and anything surprising or easy to get wrong. " +
        "Look at the code and config files before writing; keep it under about 60 lines and don't invent anything you didn't check.";

    private async Task InitProject()
    {
        ChatTab tab = _active;
        if (tab.Agent is not { } agent) { Notice(L.T("Open a project folder first.")); return; }
        if (tab.Busy || agent.Busy) { Notice(tab, L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning); return; }
        if (tab.ImageMode) { Notice(tab, L.T("/init needs a chat model: choose one in the model list first."), NoticeKind.Warning); return; }
        await SendAgentMessage(tab, agent, InitPrompt);
        await agent.RefreshSystemPromptAsync();
    }

    /// <summary>"# text" adds a line to AGENTS.md, which the agent reads as project instructions.</summary>
    private async Task AddNote(Agent agent, string note)
    {
        if (note.Length == 0) return;
        string path = Path.Combine(agent.Cwd, "AGENTS.md");
        try
        {
            string old = File.Exists(path) ? await File.ReadAllTextAsync(path) : "";
            int trust = old.Length == 0 && !File.Exists(path) ? 2 : agent.TrustLevel(path, old);
            string text = old.Length == 0 ? "# Notes for coding agents\n\n" : old.EndsWith('\n') ? old : old + "\n";
            text += "- " + note.Replace("\r", " ").Replace("\n", " ") + "\n";
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
            // you wrote this line yourself: keep the file trusted if it was (a new file counts as yours)
            if (trust > 0) agent.Trust(path, text, trust == 2);
            await agent.RefreshSystemPromptAsync();
            Notice(_active, L.F("Noted in AGENTS.md: {0}", note), NoticeKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice(_active, L.F("Could not write AGENTS.md: {0}", ex.Message), NoticeKind.Error);
        }
    }

    // ---------- /export ----------

    private async Task ExportChat()
    {
        ChatTab tab = _active;
        if (tab.Agent is not { } agent || IsEmpty(tab)) { Notice(L.T("There is nothing to export in this chat yet."), NoticeKind.Info); return; }
        var md = new StringBuilder();
        md.Append("# ").Append(tab.Title).Append("\n\n");
        md.Append("*").Append(L.F("Exported from RouterCode on {0}", DateTime.Now.ToString("yyyy-MM-dd HH:mm"))).Append("*\n\n");
        void Extras(int after, bool orLater)
        {
            foreach (var (entry, _) in tab.Extras)
            {
                int position = ExtraPosition(entry);
                if (!(position == after || (orLater && position > after))) continue;
                string kind = entry["kind"]?.ToString() ?? "";
                if (kind == "user") md.Append("## ").Append(L.T("You (image)")).Append("\n\n").Append(entry["text"]).Append("\n\n");
                else if (kind == "image") md.Append("*[").Append(L.T("picture")).Append(": ").Append(entry["name"]).Append(" · ").Append(entry["caption"]).Append("]*\n\n");
                else if (kind == "attachment") md.Append("*[").Append(L.T("attached picture")).Append("]*\n\n");
            }
        }
        Extras(0, false);
        var messages = agent.Messages;
        for (int i = 0; i < messages.Count; i++)
        {
            if (messages[i] is JsonObject m)
            {
                string role = m["role"]?.ToString() ?? "";
                string text = Agent.TextOf(m["content"]);
                if (Agent.IsAutoMessage(m))
                {
                    md.Append("*[").Append(L.T("pictures the agent opened")).Append("]*\n\n");
                }
                else if (role == "user")
                {
                    md.Append("## ").Append(L.T("You")).Append("\n\n").Append(text).Append("\n\n");
                    int pictures = Agent.ImagesOf(m["content"]).Count;
                    if (pictures > 0) md.Append("*[").Append(L.F("{0} attached picture(s)", pictures)).Append("]*\n\n");
                }
                else if (role == "assistant")
                {
                    if (text.Length > 0) md.Append("## RouterCode\n\n").Append(text).Append("\n\n");
                    if (m["tool_calls"] is JsonArray calls)
                    {
                        foreach (var call in calls.OfType<JsonObject>())
                        {
                            string args = call["function"]?["arguments"]?.ToString() ?? "";
                            if (args.Length > 200) args = args[..200] + "…";
                            md.Append("> 🔧 `").Append(call["function"]?["name"]).Append("` ").Append(args.Replace("\n", " ")).Append("\n\n");
                        }
                    }
                }
            }
            Extras(i + 1, i == messages.Count - 1);
        }
        IStorageFolder? start = await StorageProvider.TryGetFolderFromPathAsync(agent.Cwd);
        string name = Regex.Replace(tab.Title, @"[^\p{L}\p{Nd} _-]+", "").Trim();
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = L.T("Export chat"),
            SuggestedFileName = (name.Length > 0 ? name : "chat") + ".md",
            SuggestedStartLocation = start,
            DefaultExtension = "md"
        });
        if (file == null) return;
        try
        {
            await using Stream output = await file.OpenWriteAsync();
            byte[] bytes = new UTF8Encoding(false).GetBytes(md.ToString());
            await output.WriteAsync(bytes);
            Notice(L.F("Chat exported: {0}", file.TryGetLocalPath() ?? file.Name), NoticeKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice(L.F("Could not export the chat: {0}", ex.Message), NoticeKind.Error);
        }
    }

    // ---------- /permissions ----------

    private void ShowPermissions(string arg)
    {
        if (_agent == null) { Notice(L.T("Open a project folder first.")); return; }
        string cwd = _agent.Cwd;
        var rules = _config.RulesFor(cwd).ToList();
        string[] parts = arg.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 0 && parts[0].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string r in rules) _config.RemoveRule(cwd, r);
            _config.Save();
            Notice(L.T("All saved permissions for this project were removed."), NoticeKind.Success);
            return;
        }
        if (parts.Length > 1 && parts[0].Equals("remove", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(parts[1], out int n) && n >= 1 && n <= rules.Count)
            {
                _config.RemoveRule(cwd, rules[n - 1]);
                _config.Save();
                Notice(L.F("Removed: {0}", DescribeRule(rules[n - 1])), NoticeKind.Success);
            }
            else Notice(L.T("Use /permissions remove followed by a number from the list."), NoticeKind.Warning);
            return;
        }
        string body = rules.Count == 0
            ? L.T("No saved permissions for this project. When the agent asks, *Always … in this project (saved)* adds one.")
            : string.Join("\n", rules.Select((r, i) => $"{i + 1}. {DescribeRule(r)}"))
              + "\n\n" + L.T("`/permissions remove 2` removes one, `/permissions clear` removes all.");
        AddToChat(Card(null, Markdown.Render(L.F("### Saved permissions for {0}", Path.GetFileName(cwd.TrimEnd('\\')))
            + "\n" + body + "\n\n" + L.T("Outside the project folder, in .git and for the settings file RouterCode always asks."), Copy)));
    }

    private static string DescribeRule(string rule) => rule switch
    {
        _ when rule.StartsWith("cmd:") => L.F("Run commands starting with `{0}`", rule[4..]),
        _ when rule.StartsWith("fetch:") => L.F("Read web pages from {0}", rule[6..]),
        "write_file" => L.T("Create and overwrite files in the project"),
        "edit_file" => L.T("Edit files in the project"),
        "generate_image" => L.T("Generate images into the project (costs money)"),
        _ => rule
    };

    // ---------- your own slash commands ----------

    private sealed record CustomCommand(string Name, string Description, string Path);

    /// <summary>
    /// Markdown files in the project's .routercode\commands folder (and in "commands" next to the app) become
    /// commands: /name runs the file's text as your message; $ARGUMENTS is replaced by what you type after it.
    /// </summary>
    private List<CustomCommand> CustomCommands()
    {
        var list = new List<CustomCommand>();
        var dirs = new List<(string Dir, string Where)>();
        if (_agent != null) dirs.Add((Path.Combine(_agent.Cwd, ".routercode", "commands"), L.T("project")));
        dirs.Add((Path.Combine(AppContext.BaseDirectory, "commands"), L.T("yours")));
        foreach (var (dir, where) in dirs)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string file in Directory.EnumerateFiles(dir, "*.md").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(100))
                {
                    string name = "/" + Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (!Regex.IsMatch(name, "^/[a-z0-9][a-z0-9_-]{0,30}$")) continue;
                    if (_commands.Any(c => c.Name == name) || list.Any(c => c.Name == name)) continue;
                    if (new FileInfo(file).Length > 100_000) continue;
                    string first = File.ReadLines(file).Select(l => l.Trim().TrimStart('#').Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
                    if (first.Length > 70) first = first[..70] + "…";
                    list.Add(new CustomCommand(name, $"({where}) {TextSafety.Clean(first)}", file));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // a folder that can't be read just adds no commands
            }
        }
        return list;
    }

    private CustomCommand? FindCustomCommand(string name) => CustomCommands().FirstOrDefault(c => c.Name == name);

    private async Task RunCustomCommand(CustomCommand command, string arg)
    {
        ChatTab tab = _active;
        if (tab.Agent is not { } agent) return;
        if (tab.Busy || agent.Busy) { Notice(tab, L.T("Wait for the current task to finish, or press Stop."), NoticeKind.Warning); return; }
        string prompt;
        try { prompt = (await File.ReadAllTextAsync(command.Path)).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice(tab, L.F("Could not read {0}: {1}", command.Path, ex.Message), NoticeKind.Error);
            return;
        }
        prompt = prompt.Contains("$ARGUMENTS") ? prompt.Replace("$ARGUMENTS", arg) : arg.Length > 0 ? prompt + "\n\n" + arg : prompt;
        if (prompt.Length == 0) return;
        if (_config.EffectiveKey == null)
        {
            await AskKey(L.T("Paste your OpenRouter API key to start chatting."));
            if (_config.EffectiveKey == null) return;
        }
        if (tab.ImageMode) await SendImageMessage(tab, agent, prompt);
        else await SendAgentMessage(tab, agent, prompt);
    }

    // ---------- MCP servers ----------

    /// <summary>Starts the MCP servers of the tab's folder (project files ask first). Runs in the background.</summary>
    private async Task StartMcp(ChatTab tab)
    {
        if (tab.Agent is not { } agent) return;
        bool any = McpHub.ConfigFiles(agent.Cwd).Any(f => File.Exists(f.Path));
        if (!any)
        {
            McpHub.For(agent.Cwd)?.Dispose();
            return;
        }
        try
        {
            await McpHub.StartAsync(agent.Cwd, agent.ApproveProjectFile, (text, kind) => Notice(tab, text, kind));
        }
        catch (Exception ex)
        {
            Notice(tab, L.F("MCP: {0}", ex.Message), NoticeKind.Warning);
        }
        UpdateStatus();
    }

    /// <summary>MCP servers and hooks of a newly opened folder (project files ask first, one after the other).</summary>
    private async Task StartProjectExtras(ChatTab tab)
    {
        await StartHooks(tab);
        await StartMcp(tab);
    }

    private async Task StartHooks(ChatTab tab)
    {
        if (tab.Agent is not { } agent) return;
        try
        {
            await HookSet.LoadAsync(agent.Cwd, agent.ApproveProjectFile, (text, kind) => Notice(tab, text, kind));
        }
        catch (Exception ex)
        {
            Notice(tab, L.F("Hooks: {0}", ex.Message), NoticeKind.Warning);
        }
    }

    private void ShowHooks()
    {
        if (_agent == null) { Notice(L.T("Open a project folder first.")); return; }
        var sb = new StringBuilder(L.T("### Hooks")).Append('\n');
        var set = HookSet.For(_agent.Cwd);
        if (set == null) sb.Append(L.T("No hooks are active for this project.")).Append("\n\n");
        else
        {
            foreach (var h in set.Hooks)
                sb.Append("- **").Append(h.Event).Append("**").Append(h.Matcher != null ? " (" + h.Matcher + ")" : "")
                  .Append(": `").Append(h.Command.Replace("`", "'")).Append("` · ").Append(Path.GetFileName(h.Source)).Append('\n');
            sb.Append('\n');
        }
        sb.Append(L.T("Hooks are commands (run with cmd.exe) in **hooks.json** next to RouterCode (yours) or **.routercode\\hooks.json** in the project (asks first). They get the event as JSON on stdin. Exit code 2 blocks the tool call or message (stderr is the reason); what a PostToolUse hook prints goes to the model with the result."))
          .Append("\n\n```json\n{\n  \"hooks\": {\n    \"PostToolUse\": [ { \"matcher\": \"write_file|edit_file\", \"command\": \"dotnet format --verify-no-changes\" } ],\n    \"Stop\": [ { \"command\": \"echo done\" } ]\n  }\n}\n```\n")
          .Append(L.T("Events: PreToolUse, PostToolUse, UserPromptSubmit, Stop. `/hooks reload` reads the files again."));
        AddToChat(Card(null, Markdown.Render(sb.ToString(), Copy)));
    }

    private void ShowMcp()
    {
        if (_agent == null) { Notice(L.T("Open a project folder first.")); return; }
        var sb = new StringBuilder();
        sb.Append(L.T("### MCP servers")).Append('\n');
        var hub = McpHub.For(_agent.Cwd);
        if (hub == null || hub.Servers.Count == 0)
        {
            sb.Append(L.T("No MCP servers are running for this project.")).Append("\n\n");
        }
        else
        {
            foreach (var s in hub.Servers)
            {
                sb.Append("- **").Append(s.Config.Name).Append("** — ")
                  .Append(s.Running ? L.F("running, {0} tools", s.Tools.Count) : L.F("not running: {0}", s.Error ?? L.T("stopped")))
                  .Append(" · `").Append(Path.GetFileName(s.Config.Source)).Append("`\n");
                foreach (var t in s.Tools.Take(40))
                    sb.Append("  - `").Append(t.Name).Append('`').Append(t.ReadOnly ? " " + L.T("(read-only)") : "").Append('\n');
            }
            sb.Append('\n');
        }
        sb.Append(L.T("Servers are defined in **mcp.json** next to RouterCode (yours, always used) or in the project's **.mcp.json** / **.routercode\\mcp.json** (asks first), in the same format as Claude Code:"))
          .Append("\n\n```json\n{\n  \"mcpServers\": {\n    \"files\": { \"command\": \"npx\", \"args\": [\"-y\", \"@modelcontextprotocol/server-filesystem\", \".\"] }\n  }\n}\n```\n")
          .Append(L.T("`/mcp reload` restarts them after a change. Every MCP tool call asks first (with *always* options)."));
        AddToChat(Card(null, Markdown.Render(sb.ToString(), Copy)));
    }

    // ---------- the key's spending and remaining limit (status bar) ----------

    private KeyInfo? _keyInfo;
    private DateTime _keyInfoAt;

    /// <summary>Asks OpenRouter what the key has spent (at most every 20 s unless forced) and shows it.</summary>
    /// <summary>The agent of the open folder, or a temporary one (no folder needed to ask OpenRouter about the key).</summary>
    private Agent KeyAgent() => _agent ?? new Agent(_config, AppContext.BaseDirectory, new SessionHost(this, _active));

    private async Task RefreshKeyInfo(bool force = false)
    {
        if (_config.EffectiveKey == null)
        {
            _keyInfo = null;
            ShowKeyInfo();
            return;
        }
        if (!force && DateTime.UtcNow - _keyInfoAt < TimeSpan.FromSeconds(20)) return;
        _keyInfoAt = DateTime.UtcNow;
        _keyInfo = await KeyAgent().KeyInfoAsync();
        ShowKeyInfo();
    }

    /// <summary>Spending, limit and expiry of the key as lines of text (status-bar tooltip and the key check).</summary>
    private static string KeyInfoText(KeyInfo k)
    {
        bool limited = k.Limit is > 0 && k.Remaining is not null;
        var tip = new StringBuilder();
        tip.Append(L.F("This key{0}: {1} today · {2} this month · {3} in total",
            k.Label.Length > 0 ? " (" + TextSafety.Clean(k.Label) + ")" : "",
            SpendGuard.Money(k.UsageDaily), SpendGuard.Money(k.UsageMonthly), SpendGuard.Money(k.Usage)));
        if (limited)
            tip.Append('\n').Append(L.F("Key limit {0}, {1} left — this is the key's own limit, not your account balance", SpendGuard.Money(k.Limit ?? 0), SpendGuard.Money(k.Remaining ?? 0)))
               .Append(k.LimitReset is { Length: > 0 } reset ? " · " + L.F("resets: {0}", reset) : "");
        else
            tip.Append('\n').Append(L.T("This key has no spending limit. Sign in with OpenRouter (⋯ menu) to get a key with one."));
        if (k.ExpiresAt is { } exp)
            tip.Append('\n').Append(L.F("Key expires on {0}", exp.ToLocalTime().ToString("g", L.Code == "en" ? System.Globalization.CultureInfo.InvariantCulture : L.Culture)));
        if (k.FreeTier) tip.Append('\n').Append(L.T("Free tier: no credits bought yet."));
        tip.Append('\n').Append(L.T("Your actual account balance (it can be lower): openrouter.ai/settings/credits"));
        return tip.ToString();
    }

    private void ShowKeyInfo()
    {
        if (_keyInfo is not { } k)
        {
            _creditStatus.IsVisible = _creditSeparator.IsVisible = false;
            return;
        }
        bool limited = k.Limit is > 0 && k.Remaining is not null;
        double remaining = k.Remaining ?? 0, limit = k.Limit ?? 0;
        _creditStatus.Text = limited
            ? L.F("{0} of {1} key limit left", SpendGuard.Money(remaining), SpendGuard.Money(limit))
            : L.F("{0} this month", SpendGuard.Money(k.UsageMonthly));
        _creditStatus.Foreground = limited && (remaining < 1 || remaining < limit * 0.1) ? Look.Warn : Look.Muted;
        ToolTip.SetTip(_creditStatus, KeyInfoText(k));
        _creditStatus.IsVisible = _creditSeparator.IsVisible = true;
    }

    // ---------- taskbar flash when a reply finishes in the background ----------

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    /// <summary>Flashes the taskbar button until you come back, if RouterCode isn't the active window.</summary>
    private void Attention()
    {
        if (IsActive || !OperatingSystem.IsWindows()) return;
        try
        {
            if (TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero) return;
            var info = new FlashInfo { Size = (uint)Marshal.SizeOf<FlashInfo>(), Window = handle, Flags = 3 | 12, Count = 0, Timeout = 0 };
            FlashWindowEx(ref info);
        }
        catch
        {
            // only a hint
        }
    }
}
