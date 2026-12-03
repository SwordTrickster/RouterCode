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

/// <summary>
/// One MCP server from an mcp.json file: a local program ({"command", "args", "env"}) or a server on the internet
/// ({"url", "headers"}; Streamable HTTP).
/// </summary>
public sealed record McpServerConfig(string Name, string Command, IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Env, string Source,
	string? Url = null, IReadOnlyDictionary<string, string>? Headers = null);

/// <summary>A tool offered by an MCP server; FullName is what the model sees (mcp__server__tool).</summary>
public sealed record McpTool(string Server, string Name, string FullName, string Description, JsonNode Schema, bool ReadOnly);

/// <summary>
/// The MCP servers of one project folder (Model Context Protocol, stdio transport): started as child processes,
/// spoken to with JSON-RPC, one message per line. Their tools are offered to the agent; every call is approved.
/// </summary>
public sealed class McpHub : IDisposable
{
	private static readonly ConcurrentDictionary<string, McpHub> Hubs = new(StringComparer.OrdinalIgnoreCase);

	private readonly List<McpServer> _servers = new();

	public string Cwd { get; }

	public IReadOnlyList<McpServer> Servers => _servers;

	public IEnumerable<McpTool> Tools => _servers.Where(s => s.Running).SelectMany(s => s.Tools);

	private McpHub(string cwd)
	{
		Cwd = cwd;
	}

	/// <summary>The hub of this folder, or null when it has none.</summary>
	public static McpHub? For(string cwd) => Hubs.TryGetValue(Key(cwd), out var hub) ? hub : null;

	private static string Key(string cwd) => Path.GetFullPath(cwd).TrimEnd('\\');

	/// <summary>The config files that apply to a folder: yours (next to the app) and the project's.</summary>
	public static IEnumerable<(string Path, bool Project)> ConfigFiles(string cwd)
	{
		yield return (Path.Combine(AppContext.BaseDirectory, "mcp.json"), false);
		yield return (Path.Combine(cwd, ".mcp.json"), true);
		yield return (Path.Combine(cwd, ".routercode", "mcp.json"), true);
	}

	public static List<McpServerConfig> Parse(string json, string source)
	{
		var list = new List<McpServerConfig>();
		if (JsonNode.Parse(json)?["mcpServers"] is not JsonObject servers) return list;
		foreach (var (name, node) in servers)
		{
			if (node is not JsonObject s || node["disabled"] is JsonValue d && d.TryGetValue<bool>(out bool off) && off) continue;
			string? command = s["command"]?.ToString();
			string? url = s["url"]?.ToString();
			if (string.IsNullOrWhiteSpace(command) && !string.IsNullOrWhiteSpace(url))
			{
				var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (s["headers"] is JsonObject h)
					foreach (var (k, v) in h) headers[k] = v?.ToString() ?? "";
				list.Add(new McpServerConfig(name, "", new List<string>(), new Dictionary<string, string>(), source, url.Trim(), headers));
				continue;
			}
			if (string.IsNullOrWhiteSpace(command)) continue;
			var args = (s["args"] as JsonArray)?.Select(a => a?.ToString() ?? "").ToList() ?? new List<string>();
			var env = new Dictionary<string, string>();
			if (s["env"] is JsonObject e)
				foreach (var (k, v) in e) env[k] = v?.ToString() ?? "";
			list.Add(new McpServerConfig(name, command, args, env, source));
		}
		return list;
	}

	/// <summary>
	/// Starts the servers of a folder (stopping the old ones). Project files are only used after approve says yes.
	/// </summary>
	public static async Task<McpHub?> StartAsync(string cwd, Func<string, string, Task<bool>> approve, Action<string, NoticeKind> notice)
	{
		if (Hubs.TryRemove(Key(cwd), out var old)) old.Dispose();
		var configs = new List<McpServerConfig>();
		foreach (var (path, project) in ConfigFiles(cwd))
		{
			if (!File.Exists(path)) continue;
			string text;
			try { text = await File.ReadAllTextAsync(path); }
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
			List<McpServerConfig> found;
			try { found = Parse(text, path); }
			catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
			{
				notice(L.F("MCP: {0} is not valid JSON ({1}).", path, ex.Message), NoticeKind.Warning);
				continue;
			}
			if (found.Count == 0) continue;
			if (project && !await approve(path, text)) continue;
			foreach (var c in found)
				if (!configs.Any(x => x.Name.Equals(c.Name, StringComparison.OrdinalIgnoreCase))) configs.Add(c);
		}
		if (configs.Count == 0) return null;
		var hub = new McpHub(cwd);
		Hubs[Key(cwd)] = hub;
		foreach (var config in configs)
		{
			var server = new McpServer(config, cwd);
			hub._servers.Add(server);
			try
			{
				await server.StartAsync();
				notice(L.F("MCP: {0} started ({1} tools).", config.Name, server.Tools.Count), NoticeKind.Success);
			}
			catch (Exception ex)
			{
				server.Error = ex.Message;
				server.Dispose();
				notice(L.F("MCP: {0} could not start: {1}", config.Name, ex.Message), NoticeKind.Warning);
			}
		}
		return hub;
	}

	public static void StopAll()
	{
		foreach (var key in Hubs.Keys.ToList())
			if (Hubs.TryRemove(key, out var hub)) hub.Dispose();
	}

	public McpTool? Find(string fullName) => Tools.FirstOrDefault(t => t.FullName == fullName);

	public async Task<string> Call(McpTool tool, JsonObject arguments, CancellationToken ct)
	{
		var server = _servers.FirstOrDefault(s => s.Config.Name == tool.Server && s.Running)
			?? throw new IOException(L.F("The MCP server {0} is not running.", tool.Server));
		return await server.CallTool(tool.Name, arguments, ct);
	}

	public void Dispose()
	{
		foreach (var s in _servers) s.Dispose();
		Hubs.TryRemove(new KeyValuePair<string, McpHub>(Key(Cwd), this));
	}
}

/// <summary>One running MCP server process.</summary>
public sealed class McpServer : IDisposable
{
	private Process? _process;
	private readonly string _cwd;
	private int _nextId;
	private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode>> _pending = new();
	private readonly SemaphoreSlim _write = new(1, 1);
	private readonly StringBuilder _stderr = new();

	public McpServerConfig Config { get; }

	public List<McpTool> Tools { get; } = new();

	public string? Error { get; set; }

	public bool Running => Error == null && (_http != null || _process is { HasExited: false });

	// ---------- Streamable HTTP ----------
	private System.Net.Http.HttpClient? _http;
	private string? _sessionId;
	private bool _initialized;

	/// <summary>%VAR% and ${VAR} in mcp.json values are taken from the environment (keep tokens out of the file).</summary>
	private static string Expand(string value)
		=> Regex.Replace(Environment.ExpandEnvironmentVariables(value), @"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", m => Environment.GetEnvironmentVariable(m.Groups[1].Value) ?? "");

	private async Task<JsonNode?> HttpPost(JsonObject message, int? id, CancellationToken ct)
	{
		var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, Config.Url)
		{
			Content = new System.Net.Http.StringContent(message.ToJsonString(), Encoding.UTF8, "application/json")
		};
		request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
		foreach (var (k, v) in Config.Headers ?? new Dictionary<string, string>()) request.Headers.TryAddWithoutValidation(k, Expand(v));
		if (_sessionId != null) request.Headers.TryAddWithoutValidation("Mcp-Session-Id", _sessionId);
		if (_initialized) request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "2025-06-18");
		using var response = await _http!.SendAsync(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, ct);
		if (response.Headers.TryGetValues("Mcp-Session-Id", out var sid)) _sessionId = sid.FirstOrDefault();
		if (!response.IsSuccessStatusCode)
		{
			string body = await response.Content.ReadAsStringAsync(ct);
			if ((int)response.StatusCode == 401)
				throw new IOException(L.T("the server wants a sign-in (HTTP 401). Put a token into \"headers\" in mcp.json, e.g. \"Authorization\": \"Bearer ${MY_TOKEN}\"."));
			throw new IOException($"HTTP {(int)response.StatusCode}: {(body.Length > 300 ? body[..300] : body)}");
		}
		if (id == null) return null;
		string type = response.Content.Headers.ContentType?.MediaType ?? "";
		if (type == "text/event-stream")
		{
			using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
			var data = new StringBuilder();
			string? line;
			while ((line = await reader.ReadLineAsync(ct)) != null)
			{
				if (line.StartsWith("data:")) { data.Append(line[5..].TrimStart()); continue; }
				if (line.Length > 0 || data.Length == 0) continue;
				JsonNode? node = null;
				try { node = JsonNode.Parse(data.ToString()); } catch (System.Text.Json.JsonException) { }
				data.Clear();
				if (node is JsonObject o && Answer(o, id.Value) is { } answer) return answer;
			}
			throw new IOException("the server closed the stream without an answer");
		}
		JsonNode? reply = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
		foreach (JsonObject o in reply is JsonArray batch ? batch.OfType<JsonObject>() : reply is JsonObject single ? new[] { single } : Array.Empty<JsonObject>())
			if (Answer(o, id.Value) is { } answer) return answer;
		throw new IOException("the server sent no answer");
	}

	/// <summary>The result of our request id, an exception for an error, or null for other messages.</summary>
	private static JsonNode? Answer(JsonObject o, int id)
	{
		if (o["method"] != null || o["id"] is not JsonValue v || !v.TryGetValue<int>(out int got) || got != id) return null;
		if (o["error"] is JsonNode error) throw new IOException(error["message"]?.ToString() ?? error.ToJsonString());
		return o["result"] ?? new JsonObject();
	}

	public string ServerInfo { get; private set; } = "";

	public McpServer(McpServerConfig config, string cwd)
	{
		Config = config;
		_cwd = cwd;
	}

	public async Task StartAsync()
	{
		if (Config.Url != null)
		{
			if (!Uri.TryCreate(Config.Url, UriKind.Absolute, out Uri? uri) || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
				throw new IOException(L.T("the url must start with https:// (http:// only for localhost)."));
			_http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(5) };
			_http.DefaultRequestHeaders.UserAgent.ParseAdd("RouterCode");
			await HandshakeAsync();
			return;
		}
		var (file, prefixArgs) = Resolve(Environment.ExpandEnvironmentVariables(Config.Command));
		var info = new ProcessStartInfo(file)
		{
			WorkingDirectory = _cwd,
			UseShellExecute = false,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
			StandardOutputEncoding = new UTF8Encoding(false),
			StandardErrorEncoding = new UTF8Encoding(false)
		};
		foreach (string a in prefixArgs) info.ArgumentList.Add(a);
		foreach (string a in Config.Args) info.ArgumentList.Add(Environment.ExpandEnvironmentVariables(a));
		foreach (var (k, v) in Config.Env) info.Environment[k] = Environment.ExpandEnvironmentVariables(v);
		_process = Process.Start(info) ?? throw new IOException("the process did not start");
		_process.StandardInput.AutoFlush = true;
		_ = Task.Run(ReadLoop);
		_ = Task.Run(async () =>
		{
			try
			{
				string? line;
				while ((line = await _process.StandardError.ReadLineAsync()) != null)
					lock (_stderr) { if (_stderr.Length < 4000) _stderr.AppendLine(line); }
			}
			catch { }
		});

		await HandshakeAsync();
	}

	private async Task HandshakeAsync()
	{
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
		JsonNode init = await Request("initialize", new JsonObject
		{
			["protocolVersion"] = "2025-06-18",
			["capabilities"] = new JsonObject { ["roots"] = new JsonObject { ["listChanged"] = false } },
			["clientInfo"] = new JsonObject { ["name"] = "RouterCode", ["version"] = typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "1" }
		}, timeout.Token);
		ServerInfo = (init["serverInfo"]?["name"]?.ToString() ?? "") + " " + (init["serverInfo"]?["version"]?.ToString() ?? "");
		await Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
		_initialized = true;

		string? cursor = null;
		do
		{
			var p = new JsonObject();
			if (cursor != null) p["cursor"] = cursor;
			JsonNode list = await Request("tools/list", p, timeout.Token);
			foreach (JsonObject t in (list["tools"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
			{
				string name = t["name"]?.ToString() ?? "";
				if (name.Length == 0 || Tools.Count >= 100) continue;
				string full = FullName(Config.Name, name);
				if (Tools.Any(x => x.FullName == full)) continue;
				string description = t["description"]?.ToString() ?? "";
				if (description.Length > 1500) description = description[..1500] + "…";
				JsonNode schema = t["inputSchema"]?.DeepClone() ?? new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
				bool readOnly = t["annotations"]?["readOnlyHint"] is JsonValue r && r.TryGetValue<bool>(out bool ro) && ro;
				Tools.Add(new McpTool(Config.Name, name, full, $"[MCP server {Config.Name}] {description}", schema, readOnly));
			}
			cursor = list["nextCursor"]?.ToString();
		} while (!string.IsNullOrEmpty(cursor));
	}

	/// <summary>mcp__server__tool, limited to the characters and length the APIs accept.</summary>
	public static string FullName(string server, string tool)
	{
		static string Clean(string s) => Regex.Replace(s, "[^A-Za-z0-9_-]", "_");
		string full = "mcp__" + Clean(server) + "__" + Clean(tool);
		return full.Length <= 64 ? full : full[..64];
	}

	/// <summary>Finds the program on PATH; .cmd/.bat (e.g. npx) run through cmd.exe.</summary>
	private static (string File, string[] Prefix) Resolve(string command)
	{
		string? found = null;
		if (Path.IsPathRooted(command) || command.Contains('\\') || command.Contains('/'))
		{
			found = File.Exists(command) ? command : null;
		}
		else
		{
			var exts = Path.HasExtension(command)
				? new[] { "" }
				: (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';', StringSplitOptions.RemoveEmptyEntries);
			foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				foreach (string ext in exts)
				{
					string candidate = Path.Combine(dir.Trim('"'), command + ext);
					if (File.Exists(candidate)) { found = candidate; break; }
				}
				if (found != null) break;
			}
		}
		if (found == null) throw new FileNotFoundException(L.F("{0} was not found (is it installed and on PATH?)", command));
		string e = Path.GetExtension(found).ToLowerInvariant();
		if (e is ".cmd" or ".bat")
			return (Path.Combine(Environment.SystemDirectory, "cmd.exe"), new[] { "/d", "/s", "/c", found });
		return (found, Array.Empty<string>());
	}

	public async Task<string> CallTool(string name, JsonObject arguments, CancellationToken ct)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
		timeout.CancelAfter(TimeSpan.FromMinutes(5));
		JsonNode result = await Request("tools/call", new JsonObject { ["name"] = name, ["arguments"] = arguments.DeepClone() }, timeout.Token);
		var sb = new StringBuilder();
		foreach (JsonObject item in (result["content"] as JsonArray)?.OfType<JsonObject>() ?? Enumerable.Empty<JsonObject>())
		{
			switch (item["type"]?.ToString())
			{
				case "text": sb.AppendLine(item["text"]?.ToString()); break;
				case "image": sb.AppendLine("[image: " + item["mimeType"] + "]"); break;
				case "resource": sb.AppendLine(item["resource"]?["text"]?.ToString() ?? "[resource " + item["resource"]?["uri"] + "]"); break;
				default: sb.AppendLine(item.ToJsonString()); break;
			}
		}
		if (sb.Length == 0 && result["structuredContent"] is JsonNode structured) sb.Append(structured.ToJsonString());
		bool isError = result["isError"] is JsonValue v && v.TryGetValue<bool>(out bool err) && err;
		string text = sb.ToString().TrimEnd();
		return isError ? "Error: " + text : text.Length == 0 ? "(no output)" : text;
	}

	private async Task<JsonNode> Request(string method, JsonObject parameters, CancellationToken ct)
	{
		int id = Interlocked.Increment(ref _nextId);
		if (_http != null)
			return await HttpPost(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters }, id, ct) ?? new JsonObject();
		var tcs = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
		_pending[id] = tcs;
		try
		{
			await Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = parameters });
			using (ct.Register(() =>
			{
				tcs.TrySetCanceled();
				_ = Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/cancelled", ["params"] = new JsonObject { ["requestId"] = id } });
			}))
			{
				return await tcs.Task;
			}
		}
		finally
		{
			_pending.TryRemove(id, out _);
		}
	}

	private async Task Send(JsonObject message)
	{
		if (_http != null)
		{
			try { await HttpPost(message, null, CancellationToken.None); } catch (IOException) { } catch (System.Net.Http.HttpRequestException) { }
			return;
		}
		if (_process == null || _process.HasExited) throw new IOException(L.F("The MCP server stopped. {0}", LastError()));
		await _write.WaitAsync();
		try { await _process.StandardInput.WriteLineAsync(message.ToJsonString()); }
		finally { _write.Release(); }
	}

	private string LastError()
	{
		lock (_stderr) return _stderr.Length == 0 ? "" : "stderr: " + _stderr.ToString().Trim().Split('\n').Last().Trim();
	}

	private async Task ReadLoop()
	{
		try
		{
			string? line;
			while (_process != null && (line = await _process.StandardOutput.ReadLineAsync()) != null)
			{
				if (line.Length == 0 || line.Length > 50_000_000) continue;
				JsonNode? msg;
				try { msg = JsonNode.Parse(line); }
				catch (System.Text.Json.JsonException) { continue; }
				if (msg is not JsonObject o) continue;
				bool hasMethod = o["method"] != null;
				if (!hasMethod && o["id"] is JsonValue idv && idv.TryGetValue<int>(out int id) && _pending.TryRemove(id, out var tcs))
				{
					if (o["error"] is JsonNode error)
						tcs.TrySetException(new IOException(error["message"]?.ToString() ?? error.ToJsonString()));
					else
						tcs.TrySetResult(o["result"] ?? new JsonObject());
				}
				else if (hasMethod && o["id"] != null)
				{
					// requests from the server: answer the harmless ones, refuse the rest
					string method = o["method"]!.ToString();
					JsonObject reply = new() { ["jsonrpc"] = "2.0", ["id"] = o["id"]!.DeepClone() };
					if (method == "ping") reply["result"] = new JsonObject();
					else if (method == "roots/list")
						reply["result"] = new JsonObject { ["roots"] = new JsonArray(new JsonObject { ["uri"] = new Uri(_cwd + "\\").AbsoluteUri, ["name"] = Path.GetFileName(_cwd) }) };
					else reply["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Not supported by RouterCode" };
					try { await Send(reply); } catch { }
				}
			}
		}
		catch
		{
		}
		foreach (var (_, tcs) in _pending) tcs.TrySetException(new IOException(L.F("The MCP server stopped. {0}", LastError())));
	}

	public void Dispose()
	{
		_http?.Dispose();
		_http = null;
		try
		{
			if (_process is { HasExited: false }) _process.Kill(entireProcessTree: true);
		}
		catch { }
		_process?.Dispose();
		_process = null;
	}
}
