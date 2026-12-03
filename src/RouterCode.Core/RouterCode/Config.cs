// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RouterCode;

public sealed class Config
{
	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RouterCode/api-key/v1");

	public string? ApiKey;

	public string Model = "anthropic/claude-sonnet-5.5";

	public bool SessionAutoApprove;

	public int MaxTokens = 16000;

		public string ProviderSort = "";

		public bool LightMode;

		/// <summary>"logo" (Lime / Purple, default) or "orange".</summary>
		public string AccentStyle = "logo";

		/// <summary>"auto" (Windows display language), "en" or "de".</summary>
		public string Language = "auto";

		/// <summary>Model picker order: "newest", "free", "low" or "high".</summary>
		public string ModelSort = "newest";

		/// <summary>Model for /image and the generate_image tool (OpenRouter Images API).</summary>
		public string ImageModel = "openai/gpt-image-2.6-flare";
		/// <summary>True when the image model is the main model: messages go straight to it (image mode).</summary>
		public bool ImageMain;

		/// <summary>Chat list on the left shown.</summary>
		public bool SidebarOpen = true;

		/// <summary>Reasoning effort sent to OpenRouter: "" (model default), "low", "medium" or "high".</summary>
		public string ReasoningEffort = "";

		/// <summary>Spending limits in USD; 0 = off. Session = this run (all tabs), daily = per calendar day.</summary>
		public double SessionLimit;

		/// <summary>Starred models (in the order they were starred) and the last models switched to.</summary>
		public List<string> FavoriteModels = new List<string>();
		public List<string> RecentModels = new List<string>();
		public List<string> RecentImageModels = new List<string>();

		/// <summary>Permissions saved per project folder (lower-case full path): tool names, "cmd:prefix", "fetch:host".</summary>
		public Dictionary<string, List<string>> ProjectRules = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		/// <summary>Compact the conversation automatically when it gets close to the model's context limit.</summary>
		public bool AutoCompact = true;

		/// <summary>Ask Claude/Gemini models to cache the start of the conversation (cheaper long chats).</summary>
		public bool PromptCaching = true;

		/// <summary>Interface zoom (1 = 100 %).</summary>
		public double UiScale = 1.0;

		/// <summary>Spend per day ("yyyy-MM-dd") and model, for /usage. Kept for 120 days.</summary>
		public SortedDictionary<string, Dictionary<string, double>> Usage = new SortedDictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);

		public void AddUsage(string model, double cost)
		{
			if (cost <= 0) return;
			string day = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
			if (!Usage.TryGetValue(day, out var models)) Usage[day] = models = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			models[model] = models.GetValueOrDefault(model) + cost;
			while (Usage.Count > 120) Usage.Remove(Usage.Keys.First());
		}

		private static string ProjectKey(string cwd) => Path.GetFullPath(cwd).TrimEnd('\\').ToLowerInvariant();

		public IReadOnlyList<string> RulesFor(string cwd)
			=> ProjectRules.TryGetValue(ProjectKey(cwd), out var list) ? list : new List<string>();

		public bool HasRule(string cwd, string rule) => RulesFor(cwd).Contains(rule, StringComparer.OrdinalIgnoreCase);

		public void AddRule(string cwd, string rule)
		{
			string key = ProjectKey(cwd);
			if (!ProjectRules.TryGetValue(key, out var list)) ProjectRules[key] = list = new List<string>();
			if (!list.Contains(rule, StringComparer.OrdinalIgnoreCase)) list.Add(rule);
		}

		public bool RemoveRule(string cwd, string rule)
		{
			string key = ProjectKey(cwd);
			if (!ProjectRules.TryGetValue(key, out var list)) return false;
			bool removed = list.RemoveAll(r => r.Equals(rule, StringComparison.OrdinalIgnoreCase)) > 0;
			if (list.Count == 0) ProjectRules.Remove(key);
			return removed;
		}

		/// <summary>Up to 3 models OpenRouter tries, in order, if the main model fails (down, rate-limited, refused).</summary>
		public List<string> FallbackModels = new List<string>();
		public const int MaxFallbacks = 3;
		public double DailyLimit;
		/// <summary>Spend so far on SpendDate (yyyy-MM-dd), for the daily limit.</summary>
		public string SpendDate = "";
		public double SpentToday;

	public string Shell = "powershell";

	public string? LastFolder;

	public HashSet<string> TrustedInstructions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public bool KeyUnreadable;

	public static string? LastError;

	private JsonObject _keys = new JsonObject();

	public bool Auto => SessionAutoApprove;

	public static string FilePath => Path.Combine(AppContext.BaseDirectory, "routercode.json");

	private static string Slot => Environment.MachineName + "\\" + Environment.UserName;

	public string? EffectiveKey
	{
		get
		{
			string environmentVariable = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
			if (environmentVariable == null || environmentVariable.Length <= 0)
			{
				return ApiKey;
			}
			return environmentVariable;
		}
	}

	public static bool KeyFromEnvironment
	{
		get
		{
			string environmentVariable = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
			if (environmentVariable != null)
			{
				return environmentVariable.Length > 0;
			}
			return false;
		}
	}

	public static bool IsPlausibleKey(string P_0)
	{
		if (P_0.Length >= 8 && !P_0.StartsWith('/'))
		{
			return P_0.All((char c) => c >= '!' && c <= '~');
		}
		return false;
	}

	/// <summary>Model ids are vendor/name with letters, digits and . _ - : only (they end up in request URLs).</summary>
	public static bool IsModelId(string id)
		=> id.Length is > 2 and < 200 && id.Contains('/') && id.All(c => char.IsLetterOrDigit(c) || c is '/' or '.' or '_' or '-' or ':');

	public static Config Load()
	{
		Config config = new Config();
		try
		{
			if (!File.Exists(FilePath))
			{
				return config;
			}
			if (!(JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject jsonObject))
			{
				return config;
			}
			string text = jsonObject["model"]?.ToString();
			if (text != null && text.Length > 0)
			{
				config.Model = text;
			}
			if (jsonObject["maxTokens"] is JsonValue jsonValue && jsonValue.TryGetValue<int>(out var num) && num > 0)
			{
				config.MaxTokens = num;
			}
			switch (jsonObject["providerSort"]?.ToString())
			{
			case "price":
			case "throughput":
			case "latency":
				config.ProviderSort = jsonObject["providerSort"].ToString();
				break;
			}
			if (jsonObject["lightMode"] is JsonValue lightValue && lightValue.TryGetValue<bool>(out var light))
			{
				config.LightMode = light;
			}
			if (jsonObject["language"]?.ToString() is { } lang && (lang == "auto" || L.IsCode(lang)))
			{
				config.Language = jsonObject["language"]!.ToString();
			}
			if (jsonObject["favoriteModels"] is JsonArray favs)
				foreach (JsonNode? f in favs) { string? v = f?.ToString(); if (!string.IsNullOrWhiteSpace(v) && !config.FavoriteModels.Contains(v)) config.FavoriteModels.Add(v); }
			if (jsonObject["recentModels"] is JsonArray recents)
				foreach (JsonNode? r in recents) { string? v = r?.ToString(); if (!string.IsNullOrWhiteSpace(v) && !config.RecentModels.Contains(v) && config.RecentModels.Count < 5) config.RecentModels.Add(v); }
			if (jsonObject["recentImageModels"] is JsonArray recentImages)
				foreach (JsonNode? r in recentImages) { string? v = r?.ToString(); if (!string.IsNullOrWhiteSpace(v) && IsModelId(v) && !config.RecentImageModels.Contains(v) && config.RecentImageModels.Count < 5) config.RecentImageModels.Add(v); }
			if (jsonObject["fallbackModels"] is JsonArray fbs)
				foreach (JsonNode? f in fbs) { string? v = f?.ToString()?.Trim(); if (!string.IsNullOrEmpty(v) && !v.Any(char.IsWhiteSpace) && !config.FallbackModels.Contains(v) && config.FallbackModels.Count < MaxFallbacks) config.FallbackModels.Add(v); }
			if (jsonObject["sessionLimit"] is JsonValue sl && sl.TryGetValue<double>(out var slv) && slv >= 0) config.SessionLimit = slv;
			if (jsonObject["dailyLimit"] is JsonValue dl && dl.TryGetValue<double>(out var dlv) && dlv >= 0) config.DailyLimit = dlv;
			if (jsonObject["spendDate"]?.ToString() is { Length: 10 } sd) config.SpendDate = sd;
			if (jsonObject["spentToday"] is JsonValue st && st.TryGetValue<double>(out var stv) && stv >= 0) config.SpentToday = stv;
			if (jsonObject["reasoningEffort"]?.ToString() is "low" or "medium" or "high")
			{
				config.ReasoningEffort = jsonObject["reasoningEffort"]!.ToString();
			}
			if (jsonObject["sidebarOpen"] is JsonValue sbo && sbo.TryGetValue<bool>(out bool sbv))
			{
				config.SidebarOpen = sbv;
			}
			if (jsonObject["imageModel"]?.ToString() is { Length: > 0 } im && IsModelId(im))
			{
				config.ImageModel = im;
			}
			if (jsonObject["promptCaching"] is JsonValue pcv && pcv.TryGetValue<bool>(out bool pcb))
			{
				config.PromptCaching = pcb;
			}
			if (jsonObject["uiScale"] is JsonValue usv && usv.TryGetValue<double>(out double usd) && usd >= 0.7 && usd <= 2.0)
			{
				config.UiScale = usd;
			}
			if (jsonObject["usage"] is JsonObject usage)
			{
				foreach (var (day, models) in usage)
				{
					if (models is not JsonObject m || day.Length != 10) continue;
					var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
					foreach (var (model, value) in m)
						if (value is JsonValue v && v.TryGetValue<double>(out double cost) && cost > 0 && model.Length < 200) dict[model] = cost;
					if (dict.Count > 0) config.Usage[day] = dict;
				}
				while (config.Usage.Count > 120) config.Usage.Remove(config.Usage.Keys.First());
			}
			if (jsonObject["autoCompact"] is JsonValue acv && acv.TryGetValue<bool>(out bool acb))
			{
				config.AutoCompact = acb;
			}
			if (jsonObject["projectRules"] is JsonObject rules)
			{
				foreach (var (project, value) in rules)
				{
					if (value is not JsonArray arr) continue;
					var list = arr.Select(x => x?.ToString() ?? "").Where(x => x.Length is > 0 and < 300).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
					if (list.Count > 0) config.ProjectRules[project] = list;
				}
			}
			if (jsonObject["imageMain"] is JsonValue imv && imv.TryGetValue<bool>(out bool imb))
			{
				config.ImageMain = imb;
			}
			if (jsonObject["modelSort"]?.ToString() is "newest" or "free" or "low" or "high")
			{
				config.ModelSort = jsonObject["modelSort"]!.ToString();
			}
			if (jsonObject["accentStyle"]?.ToString() == "orange")
			{
				config.AccentStyle = "orange";
			}
			bool flag;
			switch (jsonObject["shell"]?.ToString())
			{
			case "powershell":
			case "pwsh":
			case "cmd":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				config.Shell = jsonObject["shell"].ToString();
			}
			string text2 = jsonObject["lastFolder"]?.ToString();
			if (text2 != null && text2.Length > 0)
			{
				config.LastFolder = text2;
			}
			if (jsonObject["trustedInstructions"] is JsonArray jsonArray)
			{
				foreach (JsonNode item in jsonArray)
				{
					string text3 = item?.ToString();
					if (text3 != null && text3.Length > 0)
					{
						config.TrustedInstructions.Add(text3);
					}
				}
			}
			if (jsonObject["apiKeys"] is JsonObject jsonObject2)
			{
				config._keys = (JsonObject)jsonObject2.DeepClone();
				string text4 = config._keys[Slot]?.ToString();
				if (text4 != null && text4.Length > 0)
				{
					try
					{
						config.ApiKey = Unprotect(text4);
					}
					catch (Exception ex) when (((ex is CryptographicException || ex is FormatException) ? 1 : 0) != 0)
					{
						config.KeyUnreadable = true;
					}
				}
			}
			bool flag2 = false;
			string text5 = jsonObject["apiKey"]?.ToString();
			if (text5 != null && text5.Length > 0)
			{
				Config config2 = config;
				if (config2.ApiKey == null)
				{
					config2.ApiKey = text5;
				}
				flag2 = true;
			}
			if (jsonObject.ContainsKey("autoApprove"))
			{
				flag2 = true;
			}
			if (flag2)
			{
				config.Save();
			}
		}
		catch (Exception ex2)
		{
			LastError = "Could not read " + FilePath + ": " + ex2.Message;
		}
		return config;
	}

	private static string Protect(string P_0)
	{
		return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(P_0), Entropy, DataProtectionScope.CurrentUser));
	}

	private static string Unprotect(string P_0)
	{
		return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(P_0), Entropy, DataProtectionScope.CurrentUser));
	}

	public void Save()
	{
		string apiKey = ApiKey;
		if (apiKey != null && apiKey.Length > 0)
		{
			_keys[Slot] = Protect(ApiKey);
			KeyUnreadable = false;
		}
		else if (!KeyUnreadable)
		{
			_keys.Remove(Slot);
		}
		JsonObject jsonObject = new JsonObject
		{
			["model"] = Model,
			["maxTokens"] = MaxTokens,
			["providerSort"] = ProviderSort,
			["lightMode"] = LightMode,
			["accentStyle"] = AccentStyle,
			["language"] = Language,
			["modelSort"] = ModelSort,
			["imageModel"] = ImageModel,
			["imageMain"] = ImageMain,
			["autoCompact"] = AutoCompact,
			["promptCaching"] = PromptCaching,
			["uiScale"] = UiScale,
			["usage"] = new JsonObject(Usage.Select(d => new KeyValuePair<string, JsonNode?>(d.Key, new JsonObject(d.Value.Select(m => new KeyValuePair<string, JsonNode?>(m.Key, JsonValue.Create(Math.Round(m.Value, 6)))))))),
			["projectRules"] = new JsonObject(ProjectRules.Select(p => new KeyValuePair<string, JsonNode?>(p.Key, new JsonArray(p.Value.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray())))),
			["sidebarOpen"] = SidebarOpen,
			["reasoningEffort"] = ReasoningEffort,
			["favoriteModels"] = new JsonArray(FavoriteModels.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
			["recentModels"] = new JsonArray(RecentModels.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
			["recentImageModels"] = new JsonArray(RecentImageModels.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
			["fallbackModels"] = new JsonArray(FallbackModels.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()),
			["sessionLimit"] = SessionLimit,
			["dailyLimit"] = DailyLimit,
			["spendDate"] = SpendDate,
			["spentToday"] = SpentToday,
			["shell"] = Shell,
			["lastFolder"] = LastFolder,
			["trustedInstructions"] = new JsonArray(((IEnumerable<string>)TrustedInstructions.Order()).Select((Func<string, JsonNode>)((string s) => JsonValue.Create(s))).ToArray()),
			["apiKeys"] = _keys.DeepClone()
		};
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			using (Utf8JsonWriter utf8JsonWriter = new Utf8JsonWriter((Stream)memoryStream, new JsonWriterOptions
			{
				Indented = true
			}))
			{
				jsonObject.WriteTo(utf8JsonWriter);
			}
			File.WriteAllText(FilePath, Encoding.UTF8.GetString(memoryStream.ToArray()));
			LastError = null;
		}
		catch (Exception ex)
		{
			LastError = "Could not save " + FilePath + ": " + ex.Message;
		}
	}
}
