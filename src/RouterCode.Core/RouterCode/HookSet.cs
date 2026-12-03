// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RouterCode;

/// <summary>One hook: a shell command for an event; Matcher (a regex on the tool name) only for tool events.</summary>
public sealed record Hook(string Event, string? Matcher, string Command, string Source);

/// <summary>What a hook run decided: Block = exit code 2 (Reason from stderr); Output = what it printed.</summary>
public sealed record HookResult(bool Block, string Reason, string Output);

/// <summary>
/// Hooks of one project folder (like Claude Code's): shell commands that run on PreToolUse, PostToolUse,
/// UserPromptSubmit and Stop, through cmd.exe. They get the event as JSON on stdin. Exit code 2 blocks (tool call or message),
/// with stderr as the reason. Defined in hooks.json next to the app (yours) or .routercode\hooks.json (asks first).
/// </summary>
public sealed class HookSet
{
	public static readonly string[] Events = { "PreToolUse", "PostToolUse", "UserPromptSubmit", "Stop" };

	private static readonly ConcurrentDictionary<string, HookSet> Sets = new(StringComparer.OrdinalIgnoreCase);

	public string Cwd { get; }

	public List<Hook> Hooks { get; } = new();

	private HookSet(string cwd)
	{
		Cwd = cwd;
	}

	private static string Key(string cwd) => Path.GetFullPath(cwd).TrimEnd('\\');

	public static HookSet? For(string cwd) => Sets.TryGetValue(Key(cwd), out var set) ? set : null;

	public static IEnumerable<(string Path, bool Project)> ConfigFiles(string cwd)
	{
		yield return (Path.Combine(AppContext.BaseDirectory, "hooks.json"), false);
		yield return (Path.Combine(cwd, ".routercode", "hooks.json"), true);
	}

	/// <summary>Reads {"hooks": {"PreToolUse": [{"matcher": "...", "command": "..."} or {"matcher", "hooks": [{"type": "command", "command"}]}]}}.</summary>
	public static List<Hook> Parse(string json, string source)
	{
		var list = new List<Hook>();
		if (JsonNode.Parse(json)?["hooks"] is not JsonObject events) return list;
		foreach (var (name, node) in events)
		{
			string? ev = Events.FirstOrDefault(e => e.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (ev == null || node is not JsonArray entries) continue;
			foreach (JsonObject entry in entries.OfType<JsonObject>())
			{
				string? matcher = entry["matcher"]?.ToString();
				if (string.IsNullOrWhiteSpace(matcher) || matcher == "*") matcher = null;
				if (entry["command"]?.ToString() is { Length: > 0 } direct) list.Add(new Hook(ev, matcher, direct, source));
				foreach (JsonObject h in (entry["hooks"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
					if (h["command"]?.ToString() is { Length: > 0 } command) list.Add(new Hook(ev, matcher, command, source));
			}
		}
		return list;
	}

	public static async Task<HookSet?> LoadAsync(string cwd, Func<string, string, Task<bool>> approve, Action<string, NoticeKind> notice)
	{
		Sets.TryRemove(Key(cwd), out _);
		var set = new HookSet(cwd);
		foreach (var (path, project) in ConfigFiles(cwd))
		{
			if (!File.Exists(path)) continue;
			try
			{
				string text = await File.ReadAllTextAsync(path);
				var found = Parse(text, path);
				if (found.Count == 0) continue;
				if (project && !await approve(path, text)) continue;
				set.Hooks.AddRange(found);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
			{
				notice(L.F("Hooks: {0} could not be read ({1}).", path, ex.Message), NoticeKind.Warning);
			}
		}
		if (set.Hooks.Count == 0) return null;
		Sets[Key(cwd)] = set;
		notice(L.F("Hooks active: {0}", string.Join(", ", set.Hooks.GroupBy(h => h.Event).Select(g => $"{g.Key} ×{g.Count()}"))), NoticeKind.Info);
		return set;
	}

	private static bool Matches(Hook hook, string? tool)
	{
		if (hook.Matcher == null || tool == null) return true;
		try { return Regex.IsMatch(tool, "^(?:" + hook.Matcher + ")$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)); }
		catch (ArgumentException) { return hook.Matcher.Equals(tool, StringComparison.OrdinalIgnoreCase); }
	}

	/// <summary>Runs the hooks of an event one after another; the first that blocks stops the rest.</summary>
	public async Task<HookResult> Run(string ev, string? tool, JsonObject payload, string shell, CancellationToken ct)
	{
		var output = new StringBuilder();
		payload["hook_event_name"] = ev;
		payload["cwd"] = Cwd;
		foreach (var hook in Hooks.Where(h => h.Event == ev && Matches(h, tool)))
		{
			var (code, stdout, stderr) = await Execute(hook.Command, payload.ToJsonString(), shell, ct);
			if (code == 2) return new HookResult(true, stderr.Trim().Length > 0 ? stderr.Trim() : L.T("(the hook gave no reason)"), output.ToString().Trim());
			if (stdout.Trim().Length > 0) output.AppendLine(stdout.Trim());
			if (code != 0 && stderr.Trim().Length > 0) output.AppendLine($"[hook exit {code}] " + stderr.Trim());
		}
		return new HookResult(false, "", output.ToString().Trim());
	}

	private async Task<(int Code, string Out, string Err)> Execute(string command, string stdin, string shell, CancellationToken ct)
	{
		// Always cmd.exe: it passes stdin on to the program unchanged (PowerShell reads it itself, so a script would
		// get nothing). PowerShell hooks: "powershell -NoProfile -File check.ps1" (read stdin with [Console]::In).
		var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"));
		info.Arguments = "/d /s /c \"" + command + "\"";
		info.WorkingDirectory = Cwd;
		info.UseShellExecute = false;
		info.RedirectStandardInput = true;
		info.RedirectStandardOutput = true;
		info.RedirectStandardError = true;
		info.CreateNoWindow = true;
		info.StandardOutputEncoding = Encoding.UTF8;
		info.StandardErrorEncoding = Encoding.UTF8;
		info.Environment["ROUTERCODE_PROJECT_DIR"] = Cwd;
		using var process = Process.Start(info) ?? throw new IOException("hook did not start");
		var stdoutTask = process.StandardOutput.ReadToEndAsync();
		var stderrTask = process.StandardError.ReadToEndAsync();
		try
		{
			await process.StandardInput.WriteAsync(stdin);
			process.StandardInput.Close();
		}
		catch (IOException)
		{
			// the hook doesn't read stdin
		}
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromSeconds(60));
		try
		{
			await process.WaitForExitAsync(timeout.Token);
		}
		catch (OperationCanceledException)
		{
			try { process.Kill(entireProcessTree: true); } catch { }
			return (1, "", L.T("The hook took longer than 60 seconds and was stopped."));
		}
		string so = await stdoutTask, se = await stderrTask;
		if (so.Length > 20000) so = so[..20000] + "…";
		if (se.Length > 4000) se = se[..4000] + "…";
		return (process.ExitCode, so, se);
	}
}
