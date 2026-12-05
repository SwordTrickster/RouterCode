// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System.Net;
using System.Text.Json.Nodes;
using RouterCode;

// Safety self-test: run by build.ps1 before every build. Exit code 1 = something that protects the user broke.
int failed = 0, passed = 0;
void Check(bool ok, string what)
{
    if (ok) { passed++; return; }
    failed++;
    Console.WriteLine("FAIL: " + what);
}
void Throws(Action action, string what)
{
    try { action(); Check(false, what + " (no exception)"); }
    catch (Exception) { Check(true, what); }
}
JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;
string Json(string s) => JsonValue.Create(s)!.ToJsonString();

string project = Path.Combine(Path.GetTempPath(), "routercode-selftest-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, "a.txt"), "x");
string outside = Path.GetTempPath();
try
{
    var config = Config.Load();
    var agent = new Agent(config, project, new SilentHost());
    var tools = agent.Tools;

    // ---- reading ----
    Check(!tools.WouldAsk("read_file", Args("{\"path\":\"a.txt\"}")), "reading inside the project doesn't ask");
    Check(tools.WouldAsk("read_file", Args("{\"path\":" + Json(Path.Combine(outside, "x.txt")) + "}")), "reading outside the project asks");
    Check(tools.WouldAsk("read_file", Args("{\"path\":" + Json(Config.FilePath) + "}")), "reading the settings file asks");
    Check(tools.WouldAsk("read_file", Args("{\"path\":\"\\\\\\\\server\\\\share\\\\x.txt\"}")), "reading a network path asks");
    Check(tools.WouldAsk("list_dir", Args("{\"path\":\"..\"}")), "listing the parent folder asks");

    // ---- writing ----
    agent.Mode = AgentMode.Manual;
    Check(tools.WouldAsk("write_file", Args("{\"path\":\"b.txt\",\"content\":\"\"}")), "writing in Manual mode asks");
    Check(tools.WouldAsk("write_file", Args("{\"path\":" + Json(Path.Combine(outside, "b.txt")) + ",\"content\":\"\"}")), "writing outside the project asks");
    Check(tools.WouldAsk("write_file", Args("{\"path\":\".git/hooks/pre-commit\",\"content\":\"\"}")), "writing into .git asks");
    agent.Mode = AgentMode.AcceptEdits;
    Check(!tools.WouldAsk("edit_file", Args("{\"path\":\"a.txt\",\"old_string\":\"x\",\"new_string\":\"y\"}")), "Accept edits: in-project edits don't ask");
    Check(tools.WouldAsk("write_file", Args("{\"path\":" + Json(Path.Combine(outside, "b.txt")) + ",\"content\":\"\"}")), "Accept edits: writing outside still asks");
    Check(tools.WouldAsk("write_file", Args("{\"path\":\".git/config\",\"content\":\"\"}")), "Accept edits: .git still asks");
    Check(tools.WouldAsk("write_file", Args("{\"path\":" + Json(Config.FilePath) + ",\"content\":\"\"}")), "Accept edits: the settings file still asks");
    Check(tools.WouldAsk("run_command", Args("{\"command\":\"dir\"}")), "Accept edits: commands still ask");
    agent.Mode = AgentMode.Auto;
    Check(!tools.WouldAsk("run_command", Args("{\"command\":\"dir\"}")), "Auto: commands don't ask");
    Check(tools.WouldAsk("write_file", Args("{\"path\":" + Json(Path.Combine(outside, "b.txt")) + ",\"content\":\"\"}")), "Auto: writing outside still asks");
    agent.Mode = AgentMode.Manual;

    // ---- saved command permissions ----
    Check(Tools.CommandPrefix("dotnet build -c Release") == "dotnet build", "prefix of 'dotnet build -c Release'");
    Check(Tools.CommandPrefix("cmd /c echo hi") == "cmd", "prefix stops at switches");
    foreach (string risky in new[] { "dotnet build & del x", "dotnet build | x", "dotnet build; rm x", "dotnet build > out", "echo $env:KEY", "echo %KEY%", "dotnet build `whoami`", "a\nb", "x (y)" })
        Check(Tools.CommandPrefix(risky) == null, "no saved permission for: " + risky.Replace("\n", "\\n"));
    config.AddRule(project, "cmd:dotnet build");
    Check(!tools.WouldAsk("run_command", Args("{\"command\":\"dotnet build -c Release\"}")), "saved permission covers its command");
    Check(tools.WouldAsk("run_command", Args("{\"command\":\"dotnet build & del /q *\"}")), "saved permission never covers chained commands");
    Check(tools.WouldAsk("run_command", Args("{\"command\":\"dotnet test\"}")), "saved permission doesn't cover other commands");
    Check(tools.WouldAsk("run_command", Args("{\"command\":\"dotnet buildx\"}")), "saved permission matches whole words");
    config.RemoveRule(project, "cmd:dotnet build");

    // ---- web pages and MCP ----
    Check(tools.WouldAsk("fetch_url", Args("{\"url\":\"https://example.com/\"}")), "reading a web page asks");
    Check(tools.WouldAsk("mcp__srv__do", Args("{}")), "MCP tools ask");
    foreach (string ip in new[] { "127.0.0.1", "10.1.2.3", "172.16.0.1", "172.31.255.255", "192.168.0.10", "169.254.1.1", "100.64.0.1", "0.0.0.0", "::1", "fe80::1", "fd00::1", "::ffff:127.0.0.1", "224.0.0.1" })
        Check(Tools.IsPrivateAddress(IPAddress.Parse(ip)), "private address blocked: " + ip);
    foreach (string ip in new[] { "8.8.8.8", "1.1.1.1", "172.32.0.1", "2606:4700:4700::1111" })
        Check(!Tools.IsPrivateAddress(IPAddress.Parse(ip)), "public address allowed: " + ip);
    Throws(() => Tools.ParseUrl("file:///c:/windows/win.ini"), "file:// addresses are refused");
    Throws(() => Tools.ParseUrl("ftp://example.com/"), "ftp:// addresses are refused");
    Throws(() => Tools.ParseUrl("https://user:secret@example.com/"), "addresses with a password are refused");
    Check(Tools.ParseUrl("https://example.com/a?b=1").Host == "example.com", "normal https address accepted");

    // ---- names and text ----
    string full = McpServer.FullName("my server!", new string('x', 100));
    Check(full.Length <= 64 && full.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'), "MCP tool names are safe and short");
    Check(!TextSafety.Clean("a\u001b[2Jb\u0007c").Contains('\u001b'), "terminal escape codes are removed from shown text");
    Check(!TextSafety.Clean("x\u202Ey").Contains('\u202E'), "right-to-left override characters are removed");
    Check(Config.IsModelId("anthropic/claude-sonnet-4.5:online"), "a model id is accepted");
    Check(!Config.IsModelId("a b") && !Config.IsModelId(""), "invalid model ids are refused");

    // ---- "too long" errors are recognised (they start the automatic compaction) ----
    Check(Agent.IsContextError("BadRequest: The prompt exceeds the context window this endpoint can start from. Compact the conversation and retry."), "OpenRouter context-window error recognised");
    Check(Agent.IsContextError("{\"code\":\"context_length_exceeded\"}"), "context_length_exceeded recognised");
    Check(Agent.IsContextError("This model's maximum context length is 128000 tokens. However, you requested 140000 tokens"), "OpenAI-style context error recognised");
    Check(!Agent.IsContextError("Rate limit exceeded, retry in 10s"), "a rate limit is not a context error");
    Check(!Agent.IsContextError("Invalid API key"), "a key error is not a context error");

    // ---- sign-in with OpenRouter (PKCE) ----
    Check(OpenRouterSignIn.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", "PKCE challenge matches the RFC 7636 example");
    var cb = OpenRouterSignIn.ParseCallback("GET /callback?code=abc%2B1&state=xyz HTTP/1.1");
    Check(cb.Code == "abc+1" && cb.State == "xyz", "callback code and state are read");
    Check(OpenRouterSignIn.ParseCallback("POST /callback?code=a&state=b HTTP/1.1").Code == null, "only GET callbacks count");
    Check(OpenRouterSignIn.ParseCallback("GET /other?code=a&state=b HTTP/1.1").Code == null, "only /callback counts");
    Check(OpenRouterSignIn.ParseCallback("GET /callback HTTP/1.1").State == null, "a callback without state is not ours");

    // ---- languages: every shipped language loads, and its texts format without errors ----
    var languages = L.Available();
    Check(languages.Count >= 15, $"all languages are shipped ({languages.Count} found)");
    foreach (var lang in languages)
    {
        L.Init(lang.Code);
        Check(L.Code == lang.Code, "language loads: " + lang.Code);
        Check(lang.Code == "en" || L.T("Run this command?") != "Run this command?", "language is translated: " + lang.Code);
        try { _ = L.F("Changes in this reply · {0} file(s) · +{1} −{2}", 2, 10, 3); _ = L.F("Version {0}", "1"); Check(true, ""); }
        catch (Exception) { Check(false, "formatting works in " + lang.Code); }
    }
    L.Init("en");

    // ---- hooks ----
    var hooks = HookSet.Parse("{\"hooks\":{\"PreToolUse\":[{\"matcher\":\"run_command\",\"command\":\"a\"},{\"matcher\":\"*\",\"hooks\":[{\"type\":\"command\",\"command\":\"b\"}]}],\"Nope\":[{\"command\":\"c\"}]}}", "x");
    Check(hooks.Count == 2 && hooks[0].Matcher == "run_command" && hooks[1].Matcher == null, "hooks.json in both formats; unknown events ignored");
    Check(McpHub.Parse("{\"mcpServers\":{\"a\":{\"command\":\"x\"},\"b\":{\"url\":\"https://h/mcp\"},\"c\":{\"command\":\"y\",\"disabled\":true}}}", "x").Count == 2, "mcp.json: local and http servers, disabled skipped");
}
finally
{
    try { Directory.Delete(project, true); } catch { }
}

Console.WriteLine(failed == 0 ? $"Safety self-test: all {passed} checks passed." : $"Safety self-test: {failed} of {passed + failed} checks FAILED.");
return failed == 0 ? 0 : 1;

sealed class SilentHost : IAgentHost
{
    public void Reasoning(string text) { }
    public void Text(string text) { }
    public void EndAssistant(string text) { }
    public IToolView ToolCall(string tool, string args) => new NoView();
    public Task<ApprovalResult> Approve(ApprovalRequest request, CancellationToken token) => Task.FromResult(new ApprovalResult(Answer.No));
    public Task<Answer> ApproveInstructions(string name, string path, string content) => Task.FromResult(Answer.No);
    public void Notice(string text, NoticeKind kind = NoticeKind.Info) { }
    public void TurnFinished(TurnStats stats) { }
}

sealed class NoView : IToolView
{
    public void Done(string result, bool error) { }
}
