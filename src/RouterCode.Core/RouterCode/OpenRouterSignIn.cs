// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace RouterCode;

/// <summary>
/// "Sign in with OpenRouter" (OAuth PKCE): opens openrouter.ai in your browser; after you confirm, OpenRouter
/// sends a one-time code to a listener on this PC (127.0.0.1 / ::1, random port, one request, a few minutes),
/// and RouterCode exchanges it — together with a secret that never left this program — for a normal API key.
/// RouterCode never sees your password. The exchange always goes to openrouter.ai over HTTPS (only a local
/// test server on this PC, set with ROUTERCODE_BASE_URL, is used instead).
/// </summary>
public static class OpenRouterSignIn
{
	public static readonly string[] Expirations = { "never", "1-day", "7-days", "30-days", "90-days", "180-days", "1-year" };

	/// <summary>The site that signs you in: openrouter.ai, or a test server on this PC.</summary>
	private static (string AuthPage, string Exchange) Site()
	{
		if (Uri.TryCreate(Agent.Endpoint, UriKind.Absolute, out Uri? endpoint) && endpoint.IsLoopback)
			return (endpoint.GetLeftPart(UriPartial.Authority) + "/auth", Agent.Endpoint.TrimEnd('/') + "/auth/keys");
		return ("https://openrouter.ai/auth", "https://openrouter.ai/api/v1/auth/keys");
	}

	/// <summary>base64url without padding (RFC 7636).</summary>
	internal static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

	/// <summary>The S256 code challenge for a verifier.</summary>
	internal static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

	/// <summary>Reads code and state from the callback's request line ("GET /callback?code=…&amp;state=… HTTP/1.1").</summary>
	internal static (string? Code, string? State) ParseCallback(string requestLine)
	{
		string[] parts = requestLine.Split(' ');
		if (parts.Length < 2 || parts[0] != "GET") return (null, null);
		string target = parts[1];
		int q = target.IndexOf('?');
		if (!target.StartsWith("/callback") || q < 0) return (null, null);
		string? code = null, state = null;
		foreach (string pair in target[(q + 1)..].Split('&'))
		{
			int eq = pair.IndexOf('=');
			if (eq <= 0) continue;
			string key = pair[..eq], value = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
			if (key == "code") code = value;
			else if (key == "state") state = value;
		}
		return (code, state);
	}

	/// <summary>
	/// Runs the sign-in. showLink gets the address to open (it is opened in the browser by the caller as well).
	/// Returns the new API key. limitUsd = 0 means no limit; expiration is one of <see cref="Expirations"/>.
	/// </summary>
	public static async Task<string> SignInAsync(double limitUsd, string expiration, Action<string> showLink, CancellationToken ct)
	{
		string verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
		string state = Base64Url(RandomNumberGenerator.GetBytes(24));
		var listeners = new List<TcpListener>();
		var v4 = new TcpListener(IPAddress.Loopback, 0);
		v4.Start();
		listeners.Add(v4);
		int port = ((IPEndPoint)v4.LocalEndpoint).Port;
		try
		{
			// browsers may try ::1 for "localhost" first
			var v6 = new TcpListener(IPAddress.IPv6Loopback, port);
			v6.Start();
			listeners.Add(v6);
		}
		catch (SocketException)
		{
		}
		try
		{
			var (authPage, exchange) = Site();
			string callback = $"http://localhost:{port}/callback";
			var query = new List<string>
			{
				"callback_url=" + Uri.EscapeDataString(callback),
				"code_challenge=" + Challenge(verifier),
				"code_challenge_method=S256",
				"state=" + state,
				// no PC or user name in the label: only the date, to tell keys apart
				"key_label=" + Uri.EscapeDataString("RouterCode (" + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ")")
			};
			if (limitUsd > 0) query.Add("limit=" + limitUsd.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
			if (Expirations.Contains(expiration) && expiration != "never") query.Add("expiration=" + expiration);
			showLink(authPage + "?" + string.Join("&", query));

			using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeout.CancelAfter(TimeSpan.FromMinutes(10));
			string code = await WaitForCallback(listeners, state, timeout.Token);

			using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
			var body = new JsonObject { ["code"] = code, ["code_verifier"] = verifier, ["code_challenge_method"] = "S256" };
			using var response = await http.PostAsync(exchange, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), ct);
			string text = await response.Content.ReadAsStringAsync(ct);
			if (!response.IsSuccessStatusCode)
				throw new IOException(L.F("OpenRouter refused the sign-in ({0}): {1}", (int)response.StatusCode, text.Length > 200 ? text[..200] : text));
			string? key = JsonNode.Parse(text)?["key"]?.ToString();
			if (key == null || !Config.IsPlausibleKey(key)) throw new IOException(L.T("OpenRouter's answer contained no API key."));
			return key;
		}
		finally
		{
			foreach (var l in listeners) l.Stop();
		}
	}

	/// <summary>Accepts connections on this PC until one brings our state and a code; answers each with a short page.</summary>
	private static async Task<string> WaitForCallback(List<TcpListener> listeners, string state, CancellationToken ct)
	{
		var pending = listeners.Select(l => l.AcceptTcpClientAsync(ct).AsTask()).ToList();
		while (true)
		{
			Task<TcpClient> done = await Task.WhenAny(pending);
			int index = pending.IndexOf(done);
			using TcpClient client = await done; // throws when cancelled
			pending[index] = listeners[index].AcceptTcpClientAsync(ct).AsTask();
			client.ReceiveTimeout = 5000;
			using var stream = client.GetStream();
			using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, leaveOpen: true);
			string requestLine = await reader.ReadLineAsync(ct) ?? "";
			var (code, gotState) = ParseCallback(requestLine);
			bool ours = gotState != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(gotState), Encoding.UTF8.GetBytes(state));
			string page = ours && code != null
				? L.T("Signed in. You can close this tab and go back to RouterCode.")
				: L.T("This sign-in link is not valid. Please start the sign-in again in RouterCode.");
			byte[] html = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>RouterCode</title><body style=\"font-family:Segoe UI,sans-serif;margin:3em\"><h2>RouterCode</h2><p>"
				+ WebUtility.HtmlEncode(page) + "</p></body>");
			byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {html.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
			try
			{
				await stream.WriteAsync(head, ct);
				await stream.WriteAsync(html, ct);
			}
			catch (IOException)
			{
			}
			if (ours && code != null) return code;
			if (ours) throw new OperationCanceledException(L.T("The sign-in was cancelled in the browser."));
			// anything else (a wrong state, a favicon request …) is ignored and we keep waiting
		}
	}
}

/// <summary>What OpenRouter reports about the key in use (GET /key).</summary>
public sealed record KeyInfo(double Usage, double UsageDaily, double UsageMonthly, double? Limit, double? Remaining, string? LimitReset, DateTime? ExpiresAt, bool FreeTier, string Label);
