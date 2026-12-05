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
/// Interface language. English text is the key. German is built in (table below); further languages ship inside
/// the app as lang/xx.json resources, and anyone can add or correct a language with a lang\xx.json file next to
/// RouterCode ({"code", "language", "englishName", "translators", "translations": {English: translation}}).
/// Anything without an entry is shown in English, so a missing translation can never break the app. Text sent to
/// the model (tool results, errors it acts on) stays English on purpose, so the model behaves the same everywhere.
/// </summary>
public static class L
{
    /// <summary>A language RouterCode can show: built in, shipped as a resource, or a file in the lang folder.</summary>
    public sealed record LanguageInfo(string Code, string Name, string EnglishName, string Translators, string Source);

    /// <summary>Current language code, e.g. "en", "de", "fr".</summary>
    public static string Code { get; private set; } = "en";

    /// <summary>Name of the current language in that language, e.g. "Français".</summary>
    public static string NativeName { get; private set; } = "English";

    /// <summary>English name of the current language, e.g. "French" (used to tell the model).</summary>
    public static string EnglishName { get; private set; } = "English";

    /// <summary>True when the interface is German.</summary>
    public static bool German => Code == "de";

    /// <summary>Culture for dates and numbers in the current language.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Where your own language files go: a "lang" folder next to RouterCode.</summary>
    public static string LanguageFolder => Path.Combine(AppContext.BaseDirectory, "lang");

    private static Dictionary<string, string>? _table;

    /// <summary>"auto" follows the Windows display language; a code ("de", "fr" …) forces a language.</summary>
    public static void Init(string? setting)
    {
        var available = Available();
        string wanted = string.IsNullOrEmpty(setting) || setting == "auto" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : setting;
        var language = available.FirstOrDefault(l => l.Code.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                       // Croatian, Serbian and Bosnian Windows use Serbo-Croatian (sh) when there is no file of their own
                       ?? (wanted is "hr" or "sr" or "bs" ? available.FirstOrDefault(l => l.Code == "sh") : null)
                       ?? available.First(l => l.Code == "en");
        Code = language.Code;
        NativeName = language.Name;
        EnglishName = language.EnglishName;
        try { Culture = CultureInfo.CreateSpecificCulture(Code == "sh" ? "sr-Latn" : Code); }
        catch (CultureNotFoundException) { Culture = CultureInfo.InvariantCulture; }
        _table = null;
        if (Code == "en") return;
        var table = Code == "de" ? new Dictionary<string, string>(De, StringComparer.Ordinal) : new Dictionary<string, string>(StringComparer.Ordinal);
        if (ReadResource(Code) is { } shipped) Merge(table, shipped);
        string own = Path.Combine(LanguageFolder, Code + ".json");
        if (File.Exists(own) && ReadFile(own) is { } file) Merge(table, file);
        _table = table;
    }

    public static string T(string english)
        => _table != null && _table.TryGetValue(english, out string? text) && text.Length > 0 ? text : english;

    public static string F(string englishTemplate, params object?[] args)
    {
        string template = T(englishTemplate);
        try
        {
            return string.Format(Code == "en" ? CultureInfo.InvariantCulture : Culture, template, args);
        }
        catch (FormatException)
        {
            // a broken translation (e.g. a wrong {placeholder}) falls back to English instead of failing
            return string.Format(CultureInfo.InvariantCulture, englishTemplate, args);
        }
    }

    /// <summary>English, German, the shipped languages and the files in the lang folder (a file overrides a shipped one).</summary>
    public static IReadOnlyList<LanguageInfo> Available()
    {
        var list = new List<LanguageInfo>
        {
            new("en", "English", "English", "", "built-in"),
            new("de", "Deutsch", "German", "", "built-in")
        };
        foreach (string name in typeof(L).Assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith("RouterCode.lang.") || !name.EndsWith(".json")) continue;
            string code = name["RouterCode.lang.".Length..^".json".Length];
            if (Header(ReadResource(code), code, "built-in") is { } info) Add(info);
        }
        try
        {
            if (Directory.Exists(LanguageFolder))
                foreach (string path in Directory.EnumerateFiles(LanguageFolder, "*.json"))
                {
                    string code = Path.GetFileNameWithoutExtension(path);
                    if (code.StartsWith('_') || code.Equals("template", StringComparison.OrdinalIgnoreCase) || !IsCode(code)) continue;
                    if (Header(ReadFile(path), code, path) is { } info) Add(info);
                }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return list;

        void Add(LanguageInfo info)
        {
            int i = list.FindIndex(l => l.Code.Equals(info.Code, StringComparison.OrdinalIgnoreCase));
            if (i < 0) list.Add(info);
            else if (info.Source != "built-in") list[i] = list[i] with { Source = info.Source, Translators = info.Translators.Length > 0 ? info.Translators : list[i].Translators };
        }
    }

    public static bool IsCode(string code) => code.Length is >= 2 and <= 10 && code.All(c => char.IsAsciiLetterLower(c) || c == '-');

    /// <summary>Writes lang\template.json: every English text with an empty translation, ready to fill in.</summary>
    public static string WriteTemplate()
    {
        Directory.CreateDirectory(LanguageFolder);
        string path = Path.Combine(LanguageFolder, "template.json");
        var translations = new JsonObject();
        foreach (string key in De.Keys.OrderBy(k => k, StringComparer.Ordinal)) translations[key] = "";
        var root = new JsonObject
        {
            ["code"] = "xx",
            ["language"] = "Name of the language in that language",
            ["englishName"] = "Name of the language in English",
            ["translators"] = "Your name",
            ["translations"] = translations
        };
        File.WriteAllText(path, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        return path;
    }

    private static JsonObject? ReadResource(string code)
    {
        try
        {
            using var stream = typeof(L).Assembly.GetManifestResourceStream("RouterCode.lang." + code + ".json");
            return stream == null ? null : JsonNode.Parse(stream) as JsonObject;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static JsonObject? ReadFile(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 3_000_000) return null;
            return JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception)
        {
            return null; // a broken file is simply not offered
        }
    }

    private static LanguageInfo? Header(JsonObject? json, string code, string source)
    {
        if (json == null || json["translations"] is not JsonObject) return null;
        string name = json["language"]?.ToString() is { Length: > 0 and < 60 } n ? n : code;
        string english = json["englishName"]?.ToString() is { Length: > 0 and < 60 } e ? e : name;
        string translators = json["translators"]?.ToString() is { Length: < 200 } t ? t : "";
        return new LanguageInfo(code, name, english, translators, source);
    }

    private static void Merge(Dictionary<string, string> table, JsonObject json)
    {
        if (json["translations"] is not JsonObject translations) return;
        foreach (var (key, value) in translations)
            if (value is JsonValue v && v.TryGetValue<string>(out string? text) && !string.IsNullOrEmpty(text) && text.Length < 5000)
                table[key] = text;
    }

    /// <summary>The built-in German texts (and the list of all interface texts for the template).</summary>
    private static readonly Dictionary<string, string> De = new(StringComparer.Ordinal)
    {
        // ---------- approval cards ----------
        ["Run this command?"] = "Diesen Befehl ausführen?",
        ["Overwrite this file?"] = "Diese Datei überschreiben?",
        ["Create this file?"] = "Diese Datei erstellen?",
        ["Edit this file?"] = "Diese Datei bearbeiten?",
        ["Allow {0} here?"] = "{0} hier erlauben?",
        ["Command (shown in full)"] = "Befehl (vollständig angezeigt)",
        ["Runs in {0} with {1}."] = "Läuft in {0} mit {1}.",
        ["New content · {0:N0} characters"] = "Neuer Inhalt · {0:N0} Zeichen",
        ["Remove (every occurrence)"] = "Entfernen (jedes Vorkommen)",
        ["Remove"] = "Entfernen",
        ["Add"] = "Hinzufügen",
        ["Optional: if you deny, tell the model what to do instead"] = "Optional: Wenn du ablehnst, sag dem Modell, was es stattdessen tun soll",
        ["Yes"] = "Ja",
        ["No"] = "Nein",
        ["✓ Allowed"] = "✓ Erlaubt",
        ["✗ Denied"] = "✗ Abgelehnt",
        ["✗ Stopped"] = "✗ Gestoppt",
        ["Use {0} from this project?"] = "{0} aus diesem Projekt verwenden?",
        ["If loaded, this file becomes part of the model's instructions. Only load it if you trust this project."] =
            "Wenn sie geladen wird, wird diese Datei Teil der Anweisungen an das Modell. Lade sie nur, wenn du diesem Projekt vertraust.",
        ["Load"] = "Laden",
        ["Always load this file (until it changes)"] = "Diese Datei immer laden (bis sie sich ändert)",
        ["Don't load"] = "Nicht laden",
        ["✓ {0} loaded for this session"] = "✓ {0} für diese Sitzung geladen",
        ["✓ {0} will always be loaded (until it changes)"] = "✓ {0} wird immer geladen (bis sie sich ändert)",
        ["✗ {0} not loaded"] = "✗ {0} nicht geladen",
        ["{0:0.0}s · {1:N0} in / {2:N0} out"] = "{0:0.0} s · {1:N0} ein / {2:N0} aus",

        // ---------- reasons and "always" labels (from the safety checks) ----------
        ["This is a network or device path. Opening it can send your Windows sign-in credentials to that computer."] =
            "Das ist ein Netzwerk- oder Gerätepfad. Beim Öffnen können deine Windows-Anmeldedaten an diesen Computer gesendet werden.",
        ["This is RouterCode's settings file, which holds your encrypted API key."] =
            "Das ist die Einstellungsdatei von RouterCode, sie enthält deinen verschlüsselten API-Schlüssel.",
        ["This is a link to a network path ({0}). Opening it can send your Windows sign-in credentials to that computer."] =
            "Das ist eine Verknüpfung zu einem Netzwerkpfad ({0}). Beim Öffnen können deine Windows-Anmeldedaten an diesen Computer gesendet werden.",
        ["This is outside the project folder ({0})."] = "Das liegt außerhalb des Projektordners ({0}).",
        ["Always allow reading {0} this session"] = "Lesen von {0} in dieser Sitzung immer erlauben",
        ["This writes to a network or device path. Opening it can send your Windows sign-in credentials to that computer."] =
            "Das schreibt auf einen Netzwerk- oder Gerätepfad. Beim Öffnen können deine Windows-Anmeldedaten an diesen Computer gesendet werden.",
        ["This changes RouterCode's own settings file."] = "Das ändert die Einstellungsdatei von RouterCode selbst.",
        ["This writes through a link to a network path ({0})."] = "Das schreibt über eine Verknüpfung auf einen Netzwerkpfad ({0}).",
        ["This writes OUTSIDE the project folder ({0})."] = "Das schreibt AUSSERHALB des Projektordners ({0}).",
        ["This writes inside .git, where hooks and config can run commands."] =
            "Das schreibt in .git, wo Hooks und Konfiguration Befehle ausführen können.",
        ["Always allow {0} in the project folder this session"] = "{0} im Projektordner in dieser Sitzung immer erlauben",
        ["Always allow commands this session"] = "Befehle in dieser Sitzung immer erlauben",
        ["Denied"] = "Abgelehnt",
        ["Cancelled"] = "Abgebrochen",
        ["{0} lines read"] = "{0} Zeilen gelesen",

        // ---------- agent notices ----------
        ["Still working on the previous request."] = "Die vorige Anfrage läuft noch.",
        ["No API key set."] = "Kein API-Schlüssel gesetzt.",
        ["API error {0}"] = "API-Fehler {0}",
        ["Network error: {0}"] = "Netzwerkfehler: {0}",
        ["Stopped after {0} steps."] = "Nach {0} Schritten angehalten.",
        ["Stopped: the reply hit the max-tokens limit. Say \"continue\" or raise the limit in settings."] =
            "Angehalten: Die Antwort hat das Token-Limit erreicht. Schreib „weiter“ oder erhöhe das Limit in den Einstellungen.",
        ["Interrupted — what should I do instead?"] = "Unterbrochen — was soll ich stattdessen tun?",
        ["Nothing to compact."] = "Nichts zu verdichten.",
        ["Compacting the conversation…"] = "Unterhaltung wird verdichtet…",
        ["Compaction cancelled."] = "Verdichten abgebrochen.",
        ["Conversation compacted."] = "Unterhaltung verdichtet.",
        ["Compaction failed: {0}"] = "Verdichten fehlgeschlagen: {0}",
        ["{0} — retrying in {1}s"] = "{0} — neuer Versuch in {1} s",
        ["Key OK · spent ${0}"] = "Schlüssel OK · verbraucht ${0}",
        [" of ${0} limit"] = " von ${0} Limit",
        ["Could not check key: {0}"] = "Schlüssel konnte nicht geprüft werden: {0}",
        ["free"] = "kostenlos",
        ["Spending limit reached: {0} of {1} in this session. Raise it in Settings or with /limit."] =
            "Ausgabenlimit erreicht: {0} von {1} in dieser Sitzung. Erhöhe es in den Einstellungen oder mit /limit.",
        ["Daily spending limit reached: {0} of {1} today. Raise it in Settings or with /limit."] =
            "Tageslimit erreicht: {0} von {1} heute. Erhöhe es in den Einstellungen oder mit /limit.",
        ["Spending: {0} of your {1} session limit used."] = "Ausgaben: {0} von deinem Sitzungslimit ({1}) verbraucht.",
        ["Spending: {0} of your {1} daily limit used today."] = "Ausgaben: {0} von deinem Tageslimit ({1}) heute verbraucht.",
        ["Spending limits (USD, 0 = off)"] = "Ausgabenlimits (USD, 0 = aus)",
        ["Session covers all tabs until RouterCode closes; daily resets at midnight. You are warned at 80 %, and no new request is sent once a limit is reached."] =
            "Die Sitzung umfasst alle Tabs bis RouterCode geschlossen wird; das Tageslimit beginnt um Mitternacht neu. Bei 80 % wirst du gewarnt, und ist ein Limit erreicht, wird keine neue Anfrage gesendet.",
        ["Session"] = "Sitzung",
        ["Agent: messages go to the coding agent · Image: messages go straight to your image model (this tab)"] =
            "Agent: Nachrichten gehen an den Coding-Agenten · Bild: Nachrichten gehen direkt an dein Bildmodell (dieser Tab)",
        ["Start a new image instead"] = "Stattdessen ein neues Bild beginnen",
        ["Image mode for this tab: your messages go straight to {0}, with no agent in between. Each message makes an image and costs money; follow-ups edit the last image. The Agent button or /image-mode switches back."] =
            "Bildmodus für diesen Tab: Deine Nachrichten gehen direkt an {0}, ohne Agent dazwischen. Jede Nachricht erzeugt ein Bild und kostet Geld; weitere Nachrichten bearbeiten das letzte Bild. Der Agent-Knopf oder /image-mode wechselt zurück.",
        ["Agent mode for this tab: messages go to the coding agent again."] = "Agent-Modus für diesen Tab: Nachrichten gehen wieder an den Coding-Agenten.",
        ["Image"] = "Bild",
        ["Agent"] = "Agent",
        ["Describe an image for {0}…  (sent directly, no agent)"] = "Beschreibe ein Bild für {0}…  (direkt gesendet, ohne Agent)",
        ["Image: {0}"] = "Bild: {0}",
        ["Your next message edits this image. ✕ starts a new one."] = "Deine nächste Nachricht bearbeitet dieses Bild. ✕ beginnt ein neues.",
        ["Editing the image with {0}…"] = "Bild wird mit {0} bearbeitet…",
        ["{0} can't edit images, so each message makes a new one."] = "{0} kann keine Bilder bearbeiten, daher erzeugt jede Nachricht ein neues.",
        ["Stopped."] = "Gestoppt.",
        ["The conversation is getting close to the model's context limit — compacting it before the next step…"] = "Die Unterhaltung nähert sich dem Kontextlimit des Modells — sie wird vor dem nächsten Schritt zusammengefasst…",
        ["The conversation is too long for this model — compacting it and trying again…"] = "Die Unterhaltung ist zu lang für dieses Modell — sie wird zusammengefasst und erneut versucht…",
        ["Conversation compacted ({0} messages → summary)."] = "Unterhaltung zusammengefasst ({0} Nachrichten → Zusammenfassung).",
        ["Summarising part {0} of {1}…"] = "Fasse Teil {0} von {1} zusammen…",
        ["before compaction"] = "vor dem Zusammenfassen",
        ["The full chat before compaction is kept as \"{0}\" in the chat list."] = "Der vollständige Chat vor dem Zusammenfassen bleibt als „{0}“ in der Chatliste erhalten.",
        ["Could not keep a copy of the full chat: {0}"] = "Es konnte keine Kopie des vollständigen Chats behalten werden: {0}",
        ["Key limit {0}, {1} left — this is the key's own limit, not your account balance"] = "Schlüssellimit {0}, noch {1} übrig — das ist das Limit des Schlüssels, nicht dein Kontoguthaben",
        ["{0} of {1} key limit left"] = "{0} von {1} Schlüssellimit übrig",
        ["Your actual account balance (it can be lower): openrouter.ai/settings/credits"] = "Dein tatsächliches Kontoguthaben (kann niedriger sein): openrouter.ai/settings/credits",
        ["Checking the key with OpenRouter…"] = "Prüfe den Schlüssel bei OpenRouter…",
        ["Key OK."] = "Schlüssel OK.",
        ["Lime / Purple"] = "Limette / Lila",
        ["Lime / Purple = lime in dark mode, purple in light mode · Orange = the orange style"] = "Limette / Lila = Limette im dunklen, Lila im hellen Modus · Orange = der orange Stil",
        ["Accent: Lime / Purple."] = "Akzent: Limette / Lila.",
        ["Accent colour: /accent lime (lime / purple) or /accent orange"] = "Akzentfarbe: /accent lime (Limette / Lila) oder /accent orange",
        ["License"] = "Lizenz",
        ["RouterCode is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License, version 3. It comes with ABSOLUTELY NO WARRANTY."] = "RouterCode ist freie Software: Du kannst sie unter den Bedingungen der GNU General Public License, Version 3, weitergeben und/oder verändern. Sie wird OHNE JEDE GEWÄHRLEISTUNG bereitgestellt.",
        ["Source code"] = "Quellcode",
        ["1 day"] = "1 Tag",
        ["1 year"] = "1 Jahr",
        ["180 days"] = "180 Tage",
        ["30 days"] = "30 Tage",
        ["7 days"] = "7 Tage",
        ["90 days"] = "90 Tage",
        ["never"] = "nie",
        ["Free tier: no credits bought yet."] = "Kostenlose Stufe: noch kein Guthaben gekauft.",
        ["If no browser opened, open this address yourself:"] = "Falls sich kein Browser geöffnet hat, öffne diese Adresse selbst:",
        ["Key expires after"] = "Schlüssel läuft ab nach",
        ["Key expires on {0}"] = "Schlüssel läuft am {0} ab",
        ["No answer from the browser within 10 minutes. Please try again."] = "Keine Antwort vom Browser innerhalb von 10 Minuten. Bitte versuche es erneut.",
        ["OpenRouter refused the sign-in ({0}): {1}"] = "OpenRouter hat die Anmeldung abgelehnt ({0}): {1}",
        ["OpenRouter's answer contained no API key."] = "Die Antwort von OpenRouter enthielt keinen API-Schlüssel.",
        ["Optional. Opens openrouter.ai in your browser; after you confirm, OpenRouter creates a key named \"RouterCode\" and hands it to this app. RouterCode never sees your password. You can delete the key on openrouter.ai at any time."] = "Optional. Öffnet openrouter.ai in deinem Browser; nach deiner Bestätigung erstellt OpenRouter einen Schlüssel namens „RouterCode“ und übergibt ihn an diese App. RouterCode sieht dein Passwort nie. Du kannst den Schlüssel jederzeit auf openrouter.ai löschen.",
        ["Or sign in with OpenRouter"] = "Oder mit OpenRouter anmelden",
        ["Paste an API key, or sign in with OpenRouter below."] = "Füge einen API-Schlüssel ein oder melde dich unten mit OpenRouter an.",
        ["Sign in with OpenRouter (creates a key for RouterCode) or paste a key"] = "Mit OpenRouter anmelden (erstellt einen Schlüssel für RouterCode) oder einen Schlüssel einfügen",
        ["Sign in with OpenRouter…"] = "Mit OpenRouter anmelden…",
        ["Sign-in failed: {0}"] = "Anmeldung fehlgeschlagen: {0}",
        ["Sign-in stopped."] = "Anmeldung abgebrochen.",
        ["Signed in. You can close this tab and go back to RouterCode."] = "Angemeldet. Du kannst diesen Tab schließen und zu RouterCode zurückkehren.",
        ["Spending limit for the new key (USD, 0 = none)"] = "Ausgabenlimit für den neuen Schlüssel (USD, 0 = keins)",
        ["Stop sign-in"] = "Anmeldung abbrechen",
        ["Stop waiting for the browser"] = "Nicht länger auf den Browser warten",
        ["The sign-in was cancelled in the browser."] = "Die Anmeldung wurde im Browser abgebrochen.",
        ["This key has no spending limit. Sign in with OpenRouter (⋯ menu) to get a key with one."] = "Dieser Schlüssel hat kein Ausgabenlimit. Melde dich mit OpenRouter an (⋯-Menü), um einen Schlüssel mit Limit zu bekommen.",
        ["This key{0}: {1} today · {2} this month · {3} in total"] = "Dieser Schlüssel{0}: {1} heute · {2} diesen Monat · {3} insgesamt",
        ["This sign-in link is not valid. Please start the sign-in again in RouterCode."] = "Dieser Anmeldelink ist ungültig. Bitte starte die Anmeldung in RouterCode erneut.",
        ["Your browser opens openrouter.ai — sign in there and confirm. RouterCode waits here (up to 10 minutes). Only continue if the address in the browser is openrouter.ai."] = "Dein Browser öffnet openrouter.ai — melde dich dort an und bestätige. RouterCode wartet hier (bis zu 10 Minuten). Mach nur weiter, wenn im Browser die Adresse openrouter.ai steht.",
        ["resets: {0}"] = "wird zurückgesetzt: {0}",
        ["{0} this month"] = "{0} diesen Monat",
        ["### Languages"] = "### Sprachen",
        ["A Claude Code-style coding agent for every model on OpenRouter — portable, for Windows."] = "Ein Coding-Agent im Stil von Claude Code für jedes Modell auf OpenRouter — portabel, für Windows.",
        ["AI models are reached through OpenRouter (openrouter.ai) with your own API key. RouterCode is an independent project and not affiliated with OpenRouter, Anthropic or any model provider."] = "KI-Modelle werden über OpenRouter (openrouter.ai) mit deinem eigenen API-Schlüssel erreicht. RouterCode ist ein unabhängiges Projekt und gehört weder zu OpenRouter noch zu Anthropic oder einem anderen Modellanbieter.",
        ["About RouterCode"] = "Über RouterCode",
        ["About RouterCode: version, credits, languages"] = "Über RouterCode: Version, Mitwirkende, Sprachen",
        ["Add or improve a language: /lang template writes lang\\template.json next to RouterCode with every text in English. Translate the values, save it as lang\\xx.json (xx = language code, e.g. sv or uk), and pick it in Settings. A file for a shipped language (e.g. lang\\fr.json) corrects it. Missing entries stay English."] = "Eine Sprache hinzufügen oder verbessern: /lang template schreibt lang\\template.json neben RouterCode, mit jedem Text auf Englisch. Übersetze die Werte, speichere die Datei als lang\\xx.json (xx = Sprachcode, z. B. sv oder uk) und wähle sie in den Einstellungen. Eine Datei für eine mitgelieferte Sprache (z. B. lang\\fr.json) korrigiert diese. Fehlende Einträge bleiben Englisch.",
        ["Built with"] = "Erstellt mit",
        ["Could not write the template: {0}"] = "Die Vorlage konnte nicht geschrieben werden: {0}",
        ["Created by"] = "Entwickelt von",
        ["Developed with the help of {0} and {1}."] = "Entwickelt mit Unterstützung von {0} und {1}.",
        ["Interface language: /lang fr, /lang auto, /lang list, /lang template"] = "Sprache der Oberfläche: /lang fr, /lang auto, /lang list, /lang template",
        ["Languages"] = "Sprachen",
        ["Open language folder"] = "Sprachordner öffnen",
        ["Version {0}"] = "Version {0}",
        ["Written: {0} — translate the values, save it as lang\\xx.json (your language code) and choose it in Settings."] = "Geschrieben: {0} — übersetze die Werte, speichere die Datei als lang\\xx.json (dein Sprachcode) und wähle sie in den Einstellungen.",
        ["`/lang template` writes a file to translate RouterCode into another language (see About)."] = "`/lang template` schreibt eine Datei, um RouterCode in eine weitere Sprache zu übersetzen (siehe „Über RouterCode“).",
        ["machine-translated, corrections welcome"] = "maschinell übersetzt, Korrekturen willkommen",
        ["your file"] = "deine Datei",
        ["### Background commands"] = "### Hintergrundbefehle",
        ["### Spending"] = "### Ausgaben",
        ["**By model** (last 30 days)"] = "**Nach Modell** (letzte 30 Tage)",
        ["All background commands stopped."] = "Alle Hintergrundbefehle wurden beendet.",
        ["Background command #{0} stopped."] = "Hintergrundbefehl #{0} wurde beendet.",
        ["Background commands the agent started; /jobs stop 2"] = "Hintergrundbefehle, die der Agent gestartet hat; /jobs stop 2",
        ["Changes in this reply · {0} file(s) · +{1} −{2}"] = "Änderungen in dieser Antwort · {0} Datei(en) · +{1} −{2}",
        ["Cost"] = "Kosten",
        ["Costs as reported by OpenRouter, recorded on this PC since version 1.18."] = "Kosten laut OpenRouter, auf diesem PC erfasst seit Version 1.18.",
        ["Day"] = "Tag",
        ["Interface size: /zoom 125 (also Ctrl + / Ctrl − / Ctrl+0)"] = "Größe der Oberfläche: /zoom 125 (auch Strg + / Strg − / Strg+0)",
        ["Model"] = "Modell",
        ["No background commands. The agent starts them with run_command background=true (dev servers, watchers)."] = "Keine Hintergrundbefehle. Der Agent startet sie mit run_command background=true (Dev-Server, Watcher).",
        ["Spending per day and model"] = "Ausgaben pro Tag und Modell",
        ["Starts in the background and keeps running until it's stopped (/jobs)."] = "Startet im Hintergrund und läuft weiter, bis er beendet wird (/jobs).",
        ["Today **{0}** · last 7 days **{1}** · last 30 days **{2}**"] = "Heute **{0}** · letzte 7 Tage **{1}** · letzte 30 Tage **{2}**",
        ["Use /jobs stop followed by a number from the list, or /jobs stop all."] = "Verwende /jobs stop mit einer Nummer aus der Liste oder /jobs stop all.",
        ["Zoom: {0} % (Ctrl+0 resets)"] = "Zoom: {0} % (Strg+0 setzt zurück)",
        ["Zoom: {0} % — /zoom 125 sets it, Ctrl + / Ctrl − / Ctrl+0 change it."] = "Zoom: {0} % — /zoom 125 stellt ihn ein, Strg + / Strg − / Strg+0 ändern ihn.",
        ["`/jobs stop 2` stops one, `/jobs stop all` stops all. They also stop when RouterCode closes."] = "`/jobs stop 2` beendet einen, `/jobs stop all` alle. Sie enden auch, wenn RouterCode geschlossen wird.",
        ["changed (binary file)"] = "geändert (Binärdatei)",
        ["changed (too large to compare)"] = "geändert (zu groß zum Vergleichen)",
        ["created"] = "erstellt",
        ["created (binary file)"] = "erstellt (Binärdatei)",
        ["deleted"] = "gelöscht",
        ["finished (exit code {0})"] = "beendet (Exit-Code {0})",
        ["pictures the agent opened"] = "Bilder, die der Agent geöffnet hat",
        ["running since {0}"] = "läuft seit {0}",
        ["the server wants a sign-in (HTTP 401). Put a token into \"headers\" in mcp.json, e.g. \"Authorization\": \"Bearer ${MY_TOKEN}\"."] = "der Server verlangt eine Anmeldung (HTTP 401). Trage ein Token unter \"headers\" in mcp.json ein, z. B. \"Authorization\": \"Bearer ${MY_TOKEN}\".",
        ["the url must start with https:// (http:// only for localhost)."] = "die URL muss mit https:// beginnen (http:// nur für localhost).",
        ["{0:N0} from cache"] = "{0:N0} aus dem Cache",
        ["… {0} more lines"] = "… {0} weitere Zeilen",
        ["↶ under your message puts these files back as they were."] = "↶ unter deiner Nachricht stellt diese Dateien wieder her.",
        ["⚙ {0} running (/jobs)"] = "⚙ {0} laufen (/jobs)",
        ["### Hooks"] = "### Hooks",
        ["### MCP servers"] = "### MCP-Server",
        ["(read-only)"] = "(nur lesend)",
        ["(the hook gave no reason)"] = "(der Hook nannte keinen Grund)",
        ["A hook added context: {0}"] = "Ein Hook hat Kontext ergänzt: {0}",
        ["A hook blocked this message: {0}"] = "Ein Hook hat diese Nachricht blockiert: {0}",
        ["Allow"] = "Erlauben",
        ["Always allow this file (until it changes)"] = "Diese Datei immer erlauben (bis sie sich ändert)",
        ["Arguments"] = "Argumente",
        ["Blocked by a hook: {0}"] = "Von einem Hook blockiert: {0}",
        ["Don't allow"] = "Nicht erlauben",
        ["Events: PreToolUse, PostToolUse, UserPromptSubmit, Stop. `/hooks reload` reads the files again."] = "Ereignisse: PreToolUse, PostToolUse, UserPromptSubmit, Stop. `/hooks reload` liest die Dateien neu ein.",
        ["Hooks active: {0}"] = "Hooks aktiv: {0}",
        ["Hooks are commands (run with cmd.exe) in **hooks.json** next to RouterCode (yours) or **.routercode\\hooks.json** in the project (asks first). They get the event as JSON on stdin. Exit code 2 blocks the tool call or message (stderr is the reason); what a PostToolUse hook prints goes to the model with the result."] = "Hooks sind Befehle (ausgeführt mit cmd.exe) in **hooks.json** neben RouterCode (deine) oder **.routercode\\hooks.json** im Projekt (fragt zuerst). Sie bekommen das Ereignis als JSON über stdin. Exit-Code 2 blockiert den Tool-Aufruf oder die Nachricht (stderr ist der Grund); was ein PostToolUse-Hook ausgibt, geht mit dem Ergebnis an das Modell.",
        ["Hooks: commands that run before/after tools and messages; /hooks reload"] = "Hooks: Befehle vor/nach Tools und Nachrichten; /hooks reload",
        ["Hooks: {0}"] = "Hooks: {0}",
        ["Hooks: {0} could not be read ({1})."] = "Hooks: {0} konnte nicht gelesen werden ({1}).",
        ["MCP servers and their tools; /mcp reload restarts them"] = "MCP-Server und ihre Tools; /mcp reload startet sie neu",
        ["MCP tools come from a program you configured in mcp.json; it decides what the tool does."] = "MCP-Tools stammen von einem Programm, das du in mcp.json eingetragen hast; es bestimmt, was das Tool tut.",
        ["MCP: {0}"] = "MCP: {0}",
        ["MCP: {0} could not start: {1}"] = "MCP: {0} konnte nicht starten: {1}",
        ["MCP: {0} is not valid JSON ({1})."] = "MCP: {0} ist kein gültiges JSON ({1}).",
        ["MCP: {0} started ({1} tools)."] = "MCP: {0} gestartet ({1} Tools).",
        ["No MCP servers are running for this project."] = "Für dieses Projekt laufen keine MCP-Server.",
        ["No hooks are active for this project."] = "Für dieses Projekt sind keine Hooks aktiv.",
        ["Servers are defined in **mcp.json** next to RouterCode (yours, always used) or in the project's **.mcp.json** / **.routercode\\mcp.json** (asks first), in the same format as Claude Code:"] = "Server stehen in **mcp.json** neben RouterCode (deine, immer genutzt) oder in **.mcp.json** / **.routercode\\mcp.json** des Projekts (fragt zuerst), im selben Format wie bei Claude Code:",
        ["Start the MCP servers of this project?"] = "Die MCP-Server dieses Projekts starten?",
        ["The MCP server stopped. {0}"] = "Der MCP-Server wurde beendet. {0}",
        ["The MCP server {0} is not running."] = "Der MCP-Server {0} läuft nicht.",
        ["The hook took longer than 60 seconds and was stopped."] = "Der Hook brauchte länger als 60 Sekunden und wurde beendet.",
        ["This file runs commands on your PC automatically, before and after the agent's tools and your messages. Only allow it if you trust this project."] = "Diese Datei führt automatisch Befehle auf deinem PC aus, vor und nach den Tools des Agenten und deinen Nachrichten. Erlaube sie nur, wenn du diesem Projekt vertraust.",
        ["This file starts programs on your PC (MCP servers) and offers their tools to the agent. Each tool call still asks first. Only allow it if you trust this project."] = "Diese Datei startet Programme auf deinem PC (MCP-Server) und gibt ihre Tools an den Agenten. Jeder Tool-Aufruf fragt trotzdem zuerst. Erlaube sie nur, wenn du diesem Projekt vertraust.",
        ["Unknown MCP tool"] = "Unbekanntes MCP-Tool",
        ["Use the MCP tool {0}?"] = "Das MCP-Tool {0} verwenden?",
        ["Use the hooks of this project?"] = "Die Hooks dieses Projekts verwenden?",
        ["`/mcp reload` restarts them after a change. Every MCP tool call asks first (with *always* options)."] = "`/mcp reload` startet sie nach einer Änderung neu. Jeder MCP-Tool-Aufruf fragt zuerst (mit *immer*-Optionen).",
        ["not running: {0}"] = "läuft nicht: {0}",
        ["running, {0} tools"] = "läuft, {0} Tools",
        ["stopped"] = "beendet",
        ["{0} was not found (is it installed and on PATH?)"] = "{0} wurde nicht gefunden (installiert und im PATH?)",
        ["- **Ctrl+V** with a picture on the clipboard attaches it, for models that can see images"] = "- **Strg+V** mit einem Bild in der Zwischenablage hängt es an, für Modelle, die Bilder sehen",
        ["- Start with `# ` to add a note to `AGENTS.md` (project instructions for the agent)"] = "- Beginne mit `# `, um eine Notiz in `AGENTS.md` einzutragen (Projektanweisungen für den Agenten)",
        ["- **↶** under your message restores the files the agent changed since then"] = "- **↶** unter deiner Nachricht stellt die Dateien wieder her, die der Agent seitdem geändert hat",
        ["### Saved permissions for {0}"] = "### Gespeicherte Berechtigungen für {0}",
        ["(files the agent changed since then are restored first)"] = "(Dateien, die der Agent seitdem geändert hat, werden vorher wiederhergestellt)",
        ["(too large to keep a copy)"] = "(zu groß für eine Sicherungskopie)",
        ["**Your own commands** (from .routercode\\commands):"] = "**Deine eigenen Befehle** (aus .routercode\\commands):",
        ["/init needs a chat model: choose one in the model list first."] = "/init braucht ein Chatmodell: Wähle zuerst eines in der Modellliste.",
        ["All saved permissions for this project were removed."] = "Alle gespeicherten Berechtigungen dieses Projekts wurden entfernt.",
        ["Always allow \"{0} …\" in this project (saved)"] = "„{0} …“ in diesem Projekt immer erlauben (gespeichert)",
        ["Always allow {0} in this project (saved)"] = "{0} in diesem Projekt immer erlauben (gespeichert)",
        ["Always allow {0} this session"] = "{0} in dieser Sitzung immer erlauben",
        ["Attach pictures (or drop image files here, or paste a screenshot with Ctrl+V)"] = "Bilder anhängen (oder Bilddateien hierher ziehen oder einen Screenshot mit Strg+V einfügen)",
        ["Attached: {0} — the model sees them with your next message."] = "Angehängt: {0} — das Modell sieht sie mit deiner nächsten Nachricht.",
        ["Automatic compaction is off."] = "Automatisches Zusammenfassen ist aus.",
        ["Automatic compaction is on (at 80 % of the context)."] = "Automatisches Zusammenfassen ist an (bei 80 % des Kontexts).",
        ["Chat exported: {0}"] = "Chat exportiert: {0}",
        ["Could not export the chat: {0}"] = "Der Chat konnte nicht exportiert werden: {0}",
        ["Could not paste the picture: {0}"] = "Das Bild konnte nicht eingefügt werden: {0}",
        ["Could not restore: {0}"] = "Nicht wiederhergestellt: {0}",
        ["Could not write AGENTS.md: {0}"] = "AGENTS.md konnte nicht geschrieben werden: {0}",
        ["Create and overwrite files in the project"] = "Dateien im Projekt erstellen und überschreiben",
        ["Edit files in the project"] = "Dateien im Projekt bearbeiten",
        ["Export chat"] = "Chat exportieren",
        ["Exported from RouterCode on {0}"] = "Aus RouterCode exportiert am {0}",
        ["Generate images into the project (costs money)"] = "Bilder ins Projekt erzeugen (kostet Geld)",
        ["Hide the task list"] = "Aufgabenliste ausblenden",
        ["Let the agent write AGENTS.md: a guide to this project for coding agents"] = "Den Agenten AGENTS.md schreiben lassen: eine Anleitung zu diesem Projekt für Coding-Agenten",
        ["No file changes to undo since this message (changes made by commands can't be tracked)."] = "Seit dieser Nachricht gibt es keine Dateiänderungen zum Rückgängigmachen (Änderungen durch Befehle werden nicht erfasst).",
        ["No saved permissions for this project. When the agent asks, *Always … in this project (saved)* adds one."] = "Keine gespeicherten Berechtigungen für dieses Projekt. Wenn der Agent fragt, fügt *… in diesem Projekt immer erlauben (gespeichert)* eine hinzu.",
        ["Noted in AGENTS.md: {0}"] = "In AGENTS.md notiert: {0}",
        ["Outside the project folder, in .git and for the settings file RouterCode always asks."] = "Außerhalb des Projektordners, in .git und für die Einstellungsdatei fragt RouterCode immer.",
        ["Read this web page?"] = "Diese Webseite lesen?",
        ["Read web pages from {0}"] = "Webseiten von {0} lesen",
        ["Removed: {0}"] = "Entfernt: {0}",
        ["Restore the files the agent changed since this message"] = "Die Dateien wiederherstellen, die der Agent seit dieser Nachricht geändert hat",
        ["Restore {0} file(s) to how they were before this message — files the agent created are deleted"] = "{0} Datei(en) auf den Stand vor dieser Nachricht zurücksetzen — vom Agenten neu erstellte Dateien werden gelöscht",
        ["Restored {0} file(s): {1}"] = "{0} Datei(en) wiederhergestellt: {1}",
        ["RouterCode downloads it (public addresses only, never this PC or your local network) and gives the text to the model."] = "RouterCode lädt sie herunter (nur öffentliche Adressen, nie dieser PC oder dein lokales Netzwerk) und gibt den Text an das Modell.",
        ["Run commands starting with `{0}`"] = "Befehle ausführen, die mit `{0}` beginnen",
        ["Save this chat as a Markdown file"] = "Diesen Chat als Markdown-Datei speichern",
        ["Saved in routercode.json for this project folder. /permissions shows and removes saved permissions."] = "Wird in routercode.json für diesen Projektordner gespeichert. /permissions zeigt und entfernt gespeicherte Berechtigungen.",
        ["Saved permissions for this project: /permissions remove 2, /permissions clear"] = "Gespeicherte Berechtigungen dieses Projekts: /permissions remove 2, /permissions clear",
        ["Summarize the conversation to free context; /compact auto on|off"] = "Die Unterhaltung zusammenfassen, um Kontext freizumachen; /compact auto on|off",
        ["Tasks · {0}/{1} done"] = "Aufgaben · {0}/{1} erledigt",
        ["There is nothing to export in this chat yet."] = "In diesem Chat gibt es noch nichts zu exportieren.",
        ["This chat uses {0}% of the model's context — compacting it before your message (/compact auto off turns this off)."] = "Dieser Chat nutzt {0} % des Modellkontexts — er wird vor deiner Nachricht zusammengefasst (/compact auto off schaltet das ab).",
        ["Up to {0} pictures can be attached here; {1} was not attached."] = "Hier können bis zu {0} Bilder angehängt werden; {1} wurde nicht angehängt.",
        ["Use /permissions remove followed by a number from the list."] = "Verwende /permissions remove und eine Nummer aus der Liste.",
        ["You"] = "Du",
        ["You (image)"] = "Du (Bild)",
        ["`/permissions remove 2` removes one, `/permissions clear` removes all."] = "`/permissions remove 2` entfernt eine, `/permissions clear` alle.",
        ["attached picture"] = "angehängtes Bild",
        ["pasted picture"] = "eingefügtes Bild",
        ["picture"] = "Bild",
        ["project"] = "Projekt",
        ["yours"] = "deine",
        ["{0:0.#}k / {1:0}k ctx · {2:0}%"] = "{0:0.#}k / {1:0}k Kontext · {2:0} %",
        ["{0} attached picture(s)"] = "{0} angehängte(s) Bild(er)",
        ["{0} can't see pictures, so the attached pictures were not sent. Choose a model with image input."] = "{0} kann keine Bilder sehen, daher wurden die angehängten Bilder nicht gesendet. Wähle ein Modell mit Bildeingabe.",
        ["{0} can't see pictures. Choose a model with image input (Input: Image in the model list)."] = "{0} kann keine Bilder sehen. Wähle ein Modell mit Bildeingabe (Eingabe: Bild in der Modellliste).",
        ["New chat (Ctrl+T)"] = "Neuer Chat (Strg+T)",
        ["working…"] = "arbeitet…",
        ["not saved yet"] = "noch nicht gespeichert",
        ["new reply"] = "neue Antwort",
        ["Branch this chat"] = "Diesen Chat verzweigen",
        ["Close (stays saved)"] = "Schließen (bleibt gespeichert)",
        ["(image model)"] = "(Bildmodell)",
        ["Image mode: messages go straight to the image model"] = "Bildmodus: Nachrichten gehen direkt an das Bildmodell",
        ["Image mode"] = "Bildmodus",
        ["attachment"] = "Anhang",
        ["Click to view at full size"] = "Klicken für die volle Größe",
        ["Preview — {0} · {1} × {2} px"] = "Vorschau — {0} · {1} × {2} px",
        ["Fit"] = "Einpassen",
        ["Fit to window (F)"] = "An Fenster anpassen (F)",
        ["Actual pixels (1)"] = "Originalpixel (1)",
        ["Zoom out (−)"] = "Verkleinern (−)",
        ["Zoom in (+)"] = "Vergrößern (+)",
        ["{0} × {1} px"] = "{0} × {1} px",
        ["Ctrl+wheel zooms · drag to move"] = "Strg+Mausrad zoomt · ziehen zum Verschieben",
        ["Close (Esc)"] = "Schließen (Esc)",
        ["Main model: {0} (image model). Your messages go straight to it, with no agent in between; each one makes a picture and costs money, and follow-ups edit the last picture. Choose a chat model to go back to the agent."] = "Hauptmodell: {0} (Bildmodell). Deine Nachrichten gehen direkt daran, ohne Agent dazwischen; jede erzeugt ein Bild und kostet Geld, weitere Nachrichten bearbeiten das letzte Bild. Wähle ein Chatmodell, um zum Agenten zurückzukehren.",
        ["Main model: {0} — your messages go to the coding agent again."] = "Hauptmodell: {0} — deine Nachrichten gehen wieder an den Coding-Agenten.",
        ["Text"] = "Text",
        ["File"] = "Datei",
        ["Audio"] = "Audio",
        ["Video"] = "Video",
        ["Search models, or type any model id (vendor/model:online)"] = "Modelle suchen oder eine Modell-ID eingeben (anbieter/modell:online)",
        ["Price = input + output price per token; unknown prices last"] = "Preis = Eingabe- + Ausgabepreis pro Token; unbekannte Preise zuletzt",
        ["Only models that cost nothing"] = "Nur kostenlose Modelle",
        ["Hide unavailable"] = "Nicht nutzbare ausblenden",
        ["Hide chat models RouterCode can't use as the agent (no tool calling). Image models are always usable."] = "Chatmodelle ausblenden, die RouterCode nicht als Agent nutzen kann (keine Tool-Aufrufe). Bildmodelle sind immer nutzbar.",
        ["All"] = "Alle",
        ["Recent"] = "Zuletzt",
        ["What the model accepts"] = "Was das Modell annimmt",
        ["What the model makes — Image shows the image models"] = "Was das Modell erzeugt — Bild zeigt die Bildmodelle",
        ["Chat models run the agent; image models are used by image mode, /image and the agent's image tool. Prices are per 1M tokens."] = "Chatmodelle steuern den Agenten; Bildmodelle nutzen der Bildmodus, /image und das Bild-Tool des Agenten. Preise pro 1 Mio. Tokens.",
        ["Input"] = "Eingabe",
        ["Output"] = "Ausgabe",
        ["Provider"] = "Anbieter",
        ["Clear"] = "Zurücksetzen",
        ["{0} models"] = "{0} Modelle",
        ["1 model"] = "1 Modell",
        ["No favourites yet — click ☆ next to a model to add it."] = "Noch keine Favoriten — klicke ☆ neben einem Modell, um es hinzuzufügen.",
        ["No recently used models yet."] = "Noch keine zuletzt genutzten Modelle.",
        ["Showing 400; type or filter to narrow."] = "Zeige 400; tippen oder filtern, um einzugrenzen.",
        ["No match — press Enter to use the typed id."] = "Kein Treffer — Enter verwendet die eingegebene ID.",
        ["Date unknown"] = "Datum unbekannt",
        ["image model"] = "Bildmodell",
        ["up to {0} reference pictures"] = "bis zu {0} Vorlagenbilder",
        ["transparent"] = "transparent",
        ["no tool calls"] = "keine Tool-Aufrufe",
        ["This model can't call tools, so it can chat but not read or edit files."] = "Dieses Modell kann keine Tools aufrufen: Es kann chatten, aber keine Dateien lesen oder bearbeiten.",
        ["Tip: append :online to any chat model id for OpenRouter web search, e.g. anthropic/claude-sonnet-4.5:online"] = "Tipp: :online an eine Chatmodell-ID anhängen für OpenRouters Websuche, z. B. anthropic/claude-sonnet-4.5:online",
        ["{0} can't call tools, so it can chat but not read or edit files."] = "{0} kann keine Tools aufrufen: Es kann chatten, aber keine Dateien lesen oder bearbeiten.",
        ["Attach pictures as references (or drop image files here)"] = "Bilder als Vorlagen anhängen (oder Bilddateien hierher ziehen)",
        ["Attach pictures"] = "Bilder anhängen",
        ["Attach"] = "Anhängen",
        ["Transparent background"] = "Transparenter Hintergrund",
        ["Ask the model for a PNG with an alpha-transparent background (this tab)"] = "Das Modell um ein PNG mit transparentem (Alpha-)Hintergrund bitten (dieser Tab)",
        ["Remove this picture"] = "Dieses Bild entfernen",
        ["Attached: {0} — sent with your next message as reference pictures."] = "Angehängt: {0} — werden mit deiner nächsten Nachricht als Vorlagen gesendet.",
        ["{0} can't use reference pictures. Choose another image model (/image-model) to attach pictures."] = "{0} kann keine Vorlagenbilder verwenden. Wähle ein anderes Bildmodell (/image-model), um Bilder anzuhängen.",
        ["{0} takes up to {1} reference pictures; {2} was not attached."] = "{0} nimmt höchstens {1} Vorlagenbilder; {2} wurde nicht angehängt.",
        ["{0} is larger than 20 MB and was not attached."] = "{0} ist größer als 20 MB und wurde nicht angehängt.",
        ["{0} is not a PNG, JPEG, WebP or GIF picture and was not attached."] = "{0} ist kein PNG-, JPEG-, WebP- oder GIF-Bild und wurde nicht angehängt.",
        ["Could not read {0}: {1}"] = "{0} konnte nicht gelesen werden: {1}",
        ["{0} can't use reference pictures, so the attached pictures were not sent."] = "{0} kann keine Vorlagenbilder verwenden, daher wurden die angehängten Bilder nicht gesendet.",
        ["{0} takes up to {1} reference pictures; only the first {1} were sent."] = "{0} nimmt höchstens {1} Vorlagenbilder; nur die ersten {1} wurden gesendet.",
        ["Generating an image from {0} attached pictures with {1}…"] = "Erzeuge ein Bild aus {0} angehängten Bildern mit {1}…",
        ["(file changes already made are not undone)"] = "(bereits gemachte Dateiänderungen werden nicht rückgängig gemacht)",
        ["Retry"] = "Erneut versuchen",
        ["Edit"] = "Bearbeiten",
        ["Delete this message and its reply"] = "Diese Nachricht und ihre Antwort löschen",
        ["Editing your last message — sending replaces it and its reply. ✕ cancels."] = "Du bearbeitest deine letzte Nachricht — Senden ersetzt sie und ihre Antwort. ✕ bricht ab.",
        ["Cancel editing"] = "Bearbeiten abbrechen",
        ["Only your latest message can be retried or edited — later messages build on it."] = "Nur deine letzte Nachricht kann wiederholt oder bearbeitet werden — spätere Nachrichten bauen darauf auf.",
        ["(A picture of this chat isn't available on this PC.)"] = "(Ein Bild dieses Chats ist auf diesem PC nicht verfügbar.)",
        ["Edit this image"] = "Dieses Bild bearbeiten",
        ["Your next message in image mode changes this image"] = "Deine nächste Nachricht im Bildmodus verändert dieses Bild",
        ["Switch this tab between the agent and direct image generation"] = "Diesen Tab zwischen Agent und direkter Bilderzeugung umschalten",
        ["{0} per image"] = "{0} pro Bild",
        ["{0} per million output tokens (the actual cost is shown afterwards)"] = "{0} pro Million Ausgabe-Tokens (die tatsächlichen Kosten werden danach angezeigt)",
        ["The returned image is too large."] = "Das gelieferte Bild ist zu groß.",
        ["The image service returned no image."] = "Der Bilddienst hat kein Bild geliefert.",
        ["The returned data is not a PNG, JPEG, WebP or GIF image."] = "Die gelieferten Daten sind kein PNG-, JPEG-, WebP- oder GIF-Bild.",
        ["Usage: /image a red fox in the snow — optionally with an aspect ratio first: /image 16:9 …"] = "Verwendung: /image ein roter Fuchs im Schnee — optional mit Seitenverhältnis vorne: /image 16:9 …",
        ["Generating an image with {0}…"] = "Bild wird mit {0} erzeugt…",
        ["{0} · {1}"] = "{0} · {1}",
        ["cost not reported"] = "Kosten nicht gemeldet",
        ["Image generation failed: {0}"] = "Bilderzeugung fehlgeschlagen: {0}",
        ["Image model: {0}"] = "Bildmodell: {0}",
        ["The image could not be displayed."] = "Das Bild konnte nicht angezeigt werden.",
        ["Save as…"] = "Speichern unter…",
        ["Save this image to a file"] = "Dieses Bild als Datei speichern",
        ["Save image"] = "Bild speichern",
        ["Image saved: {0}"] = "Bild gespeichert: {0}",
        ["Could not save the image: {0}"] = "Das Bild konnte nicht gespeichert werden: {0}",
        ["Model: {0}{1} · price: {2}"] = "Modell: {0}{1} · Preis: {2}",
        ["unknown — the actual cost is shown afterwards"] = "unbekannt — die tatsächlichen Kosten werden danach angezeigt",
        ["checking…"] = "wird geprüft…",
        ["Search, or type any image model id"] = "Suchen oder beliebige Bildmodell-ID eingeben",
        ["Loading image models…"] = "Bildmodelle werden geladen…",
        ["Image models"] = "Bildmodelle",
        ["Choose an image model"] = "Bildmodell wählen",
        ["Used by /image and by the agent's generate_image tool. Prices differ per model; the approval card shows it before anything is generated."] =
            "Wird von /image und vom Werkzeug generate_image des Agenten genutzt. Die Preise unterscheiden sich je Modell; die Bestätigungskarte zeigt den Preis, bevor etwas erzeugt wird.",
        ["{0} image models"] = "{0} Bildmodelle",
        ["Generate this image and overwrite the file?"] = "Dieses Bild erzeugen und die Datei überschreiben?",
        ["Generate this image?"] = "Dieses Bild erzeugen?",
        ["Prompt"] = "Beschreibung",
        ["Choose image model…"] = "Bildmodell wählen…",
        ["Generate an image: /image a red fox, or /image 16:9 a lighthouse"] = "Bild erzeugen: /image ein roter Fuchs, oder /image 16:9 ein Leuchtturm",
        ["Choose the image model (GPT Image, FLUX, Seedream …)"] = "Bildmodell wählen (GPT Image, FLUX, Seedream …)",
        ["New chat"] = "Neuer Chat",
        ["Search chats"] = "Chats durchsuchen",
        ["Chats"] = "Chats",
        ["Chats in {0}"] = "Chats in {0}",
        ["open"] = "geöffnet",
        ["Delete chat"] = "Chat löschen",
        ["No chats match."] = "Keine passenden Chats.",
        ["No saved chats yet. A chat is saved after its first reply."] = "Noch keine gespeicherten Chats. Ein Chat wird nach seiner ersten Antwort gespeichert.",
        ["just now"] = "gerade eben",
        ["{0} min ago"] = "vor {0} Min.",
        ["{0} h ago"] = "vor {0} Std.",
        ["{0} day ago"] = "vor {0} Tag",
        ["{0} days ago"] = "vor {0} Tagen",
        ["Show or hide the chat list (Ctrl+B)"] = "Chatliste ein- oder ausblenden (Strg+B)",
        ["Blocked: plan mode is read-only"] = "Blockiert: Der Planmodus ist schreibgeschützt",
        ["How much the agent may do without asking (this tab)"] = "Wie viel der Agent ohne Nachfrage tun darf (dieser Tab)",
        ["Reasoning effort, for models that support reasoning"] = "Denkaufwand, für Modelle mit Reasoning",
        ["Accept file edits in the project automatically; commands still ask"] = "Dateiänderungen im Projekt automatisch annehmen; Befehle fragen weiterhin",
        ["Plan mode: read-only, the agent makes a plan first"] = "Planmodus: schreibgeschützt, der Agent erstellt zuerst einen Plan",
        ["Reasoning effort: /effort low, medium, high or default"] = "Denkaufwand: /effort low, medium, high oder default",
        ["Still working — your message stays in the box. Send it when this reply is done, or press Stop / Esc to interrupt."] =
            "Arbeitet noch — deine Nachricht bleibt im Eingabefeld. Sende sie, wenn diese Antwort fertig ist, oder drücke Stopp / Esc zum Unterbrechen.",
        ["Auto mode for this tab: edits and commands inside the project run without asking. Other tabs keep their mode. Shift+Tab or /manual goes back to Manual."] =
            "Auto-Modus für diesen Tab: Änderungen und Befehle im Projekt laufen ohne Nachfrage. Andere Tabs behalten ihren Modus. Umschalt+Tab oder /manual wechselt zurück zu Manuell.",
        ["Accept edits for this tab: file changes inside the project are applied without asking; commands still ask. Shift+Tab goes back to Manual."] =
            "Änderungen annehmen für diesen Tab: Dateiänderungen im Projekt werden ohne Nachfrage übernommen; Befehle fragen weiterhin. Umschalt+Tab wechselt zurück zu Manuell.",
        ["Plan mode for this tab: the agent only reads and writes a plan — edits and commands are blocked. Shift+Tab goes back to Manual."] =
            "Planmodus für diesen Tab: Der Agent liest nur und erstellt einen Plan — Änderungen und Befehle sind blockiert. Umschalt+Tab wechselt zurück zu Manuell.",
        ["Manual mode for this tab: you'll be asked before edits and commands."] = "Manueller Modus für diesen Tab: Vor Änderungen und Befehlen wirst du gefragt.",
        ["Auto"] = "Auto",
        ["Accept edits"] = "Änderungen annehmen",
        ["Plan"] = "Plan",
        ["Manual"] = "Manuell",
        ["Edits and commands inside the project run without asking"] = "Änderungen und Befehle im Projekt laufen ohne Nachfrage",
        ["File changes in the project are applied automatically; commands still ask"] = "Dateiänderungen im Projekt werden automatisch übernommen; Befehle fragen weiterhin",
        ["Read-only: investigate and make a plan, no changes"] = "Schreibgeschützt: untersuchen und planen, keine Änderungen",
        ["Always ask before edits and commands"] = "Immer fragen, bevor Änderungen oder Befehle ausgeführt werden",
        ["default"] = "Standard",
        ["low"] = "niedrig",
        ["medium"] = "mittel",
        ["high"] = "hoch",
        ["effort: {0} ▾"] = "Aufwand: {0} ▾",
        ["Reasoning effort: {0}. It applies to models that support reasoning."] = "Denkaufwand: {0}. Gilt für Modelle mit Reasoning.",
        ["Whatever the model does by default"] = "Was das Modell standardmäßig tut",
        ["Faster and cheaper, less thinking"] = "Schneller und günstiger, weniger Nachdenken",
        ["Balanced"] = "Ausgewogen",
        ["More thinking for hard problems; slower and costs more"] = "Mehr Nachdenken für schwierige Aufgaben; langsamer und teurer",
        ["This reply came from fallback model {0} — {1} was unavailable."] = "Diese Antwort kam vom Ersatzmodell {0} — {1} war nicht verfügbar.",
        ["Fallback models"] = "Ersatzmodelle",
        [" · saved list from {0}, updating…"] = " · gespeicherte Liste vom {0}, wird aktualisiert…",
        [" · saved list from {0}"] = " · gespeicherte Liste vom {0}",
        [" · couldn't update ({0}); showing the saved list from {1}"] = " · Aktualisierung fehlgeschlagen ({0}); gespeicherte Liste vom {1}",
        ["{0}: {1} input · {2} output per million tokens"] = "{0}: {1} Eingabe · {2} Ausgabe pro Million Tokens",
        ["Up to 3 model ids, comma-separated. If your model is down, rate-limited or refuses, OpenRouter tries these in order. Billing follows the model that answers."] =
            "Bis zu 3 Modell-IDs, durch Komma getrennt. Ist dein Modell nicht erreichbar, ausgelastet oder lehnt ab, probiert OpenRouter diese der Reihe nach. Abgerechnet wird das Modell, das antwortet.",
        ["You can have up to {0} fallback models. Remove one first."] = "Du kannst bis zu {0} Ersatzmodelle haben. Entferne zuerst eines.",
        ["Use /fallback add vendor/model, /fallback remove vendor/model or /fallback clear."] = "Nutze /fallback add anbieter/modell, /fallback remove anbieter/modell oder /fallback clear.",
        ["No fallback models. Add one with /fallback add vendor/model."] = "Keine Ersatzmodelle. Füge eines mit /fallback add anbieter/modell hinzu.",
        ["Fallback models, tried in order if {0} fails: {1}"] = "Ersatzmodelle, der Reihe nach versucht, falls {0} ausfällt: {1}",
        ["Fallback models: /fallback add vendor/model, /fallback clear"] = "Ersatzmodelle: /fallback add anbieter/modell, /fallback clear",
        ["Per day"] = "Pro Tag",
        ["Use /limit session 2, /limit day 5 or /limit off."] = "Nutze /limit session 2, /limit day 5 oder /limit off.",
        ["off"] = "aus",
        ["Spending limits — session: {0} (spent {1}) · per day: {2} (spent {3} today)"] =
            "Ausgabenlimits — Sitzung: {0} (verbraucht {1}) · pro Tag: {2} (heute verbraucht {3})",
        [" · session {0}/{1}"] = " · Sitzung {0}/{1}",
        [" · today {0}/{1}"] = " · heute {0}/{1}",
        ["Spending limits: /limit session 2, /limit day 5, /limit off"] = "Ausgabenlimits: /limit session 2, /limit day 5, /limit off",

        // ---------- main window ----------
        ["Show commands and keyboard shortcuts"] = "Befehle und Tastenkürzel anzeigen",
        ["Choose an OpenRouter model, or /model vendor/model"] = "OpenRouter-Modell wählen, oder /model anbieter/modell",
        ["Set or replace your OpenRouter API key"] = "OpenRouter-API-Schlüssel setzen oder ersetzen",
        ["Show connection, model, folder and session status"] = "Verbindung, Modell, Ordner und Sitzungsstatus anzeigen",
        ["Show tokens and spend for this session"] = "Tokens und Kosten dieser Sitzung anzeigen",
        ["Summarize the conversation to free context"] = "Unterhaltung zusammenfassen, um Kontext freizugeben",
        ["Start a fresh conversation in this chat"] = "Neue Unterhaltung in diesem Chat beginnen",
        ["List and reopen saved conversations for this project"] = "Gespeicherte Unterhaltungen dieses Projekts anzeigen und öffnen",
        ["Branch this conversation into a new chat"] = "Diese Unterhaltung in einen neuen Chat abzweigen",
        ["List all chats and branches for this project"] = "Alle Chats und Abzweigungen dieses Projekts anzeigen",
        ["Open a new chat, or /tab close to close this one"] = "Neuen Chat öffnen, oder /tab close schließt diesen",
        ["Change the project folder"] = "Projektordner wechseln",
        ["Auto-approve in-project edits and commands in this tab only"] = "Änderungen und Befehle im Projekt nur in diesem Tab automatisch erlauben",
        ["Ask before edits and commands"] = "Vor Änderungen und Befehlen fragen",
        ["Toggle OpenRouter web search (:online) for this model"] = "OpenRouter-Websuche (:online) für dieses Modell ein-/ausschalten",
        ["Check your OpenRouter key and credit"] = "OpenRouter-Schlüssel und Guthaben prüfen",
        ["Shell, token limit and provider routing"] = "Shell, Token-Limit und Anbieter-Routing",
        ["Switch between dark and light mode"] = "Zwischen dunklem und hellem Modus wechseln",
        ["Interface language: /lang de, /lang en or /lang auto"] = "Sprache der Oberfläche: /lang de, /lang en oder /lang auto",
        ["Forget the saved API key on this PC"] = "Gespeicherten API-Schlüssel auf diesem PC vergessen",
        ["Close RouterCode"] = "RouterCode schließen",
        ["choose folder…"] = "Ordner wählen…",
        ["Choose the project folder"] = "Projektordner wählen",
        ["Choose an OpenRouter model"] = "OpenRouter-Modell wählen",
        ["Menu"] = "Menü",
        ["Switch to dark mode"] = "Zum dunklen Modus wechseln",
        ["Switch to light mode"] = "Zum hellen Modus wechseln",
        ["Message RouterCode…  (drop files here to @mention them)"] = "Nachricht an RouterCode…  (Dateien hier ablegen, um sie zu @erwähnen)",
        ["Send"] = "Senden",
        ["Stop"] = "Stopp",
        ["Enter send · Shift+Enter newline · ! shell · / commands · @file · drop files · Ctrl+T new chat · Ctrl+Shift+B branch"] =
            "Enter senden · Umschalt+Enter neue Zeile · ! Shell · / Befehle · @Datei · Dateien ablegen · Strg+T neuer Chat · Strg+Umschalt+B abzweigen",
        ["key: …"] = "Schlüssel: …",
        ["   (+{0} lines)"] = "   (+{0} Zeilen)",

        // ---------- startup, folder, key, model ----------
        ["Using API address {0} (from ROUTERCODE_BASE_URL) — your key is sent there."] =
            "API-Adresse {0} (aus ROUTERCODE_BASE_URL) — dein Schlüssel wird dorthin gesendet.",
        ["Using API address {0} (from ROUTERCODE_BASE_URL) — your key is sent there, not to OpenRouter."] =
            "API-Adresse {0} (aus ROUTERCODE_BASE_URL) — dein Schlüssel wird dorthin gesendet, nicht an OpenRouter.",
        ["The saved API key can't be decrypted. Please enter it again."] = "Der gespeicherte API-Schlüssel kann nicht entschlüsselt werden. Bitte gib ihn erneut ein.",
        ["Welcome! Paste your OpenRouter API key to get started."] = "Willkommen! Füge deinen OpenRouter-API-Schlüssel ein, um loszulegen.",
        ["Choose project folder…"] = "Projektordner wählen…",
        ["Choose the project folder RouterCode should work in."] = "Wähle den Projektordner, in dem RouterCode arbeiten soll.",
        ["It can read, edit and run commands there. Access outside the folder asks first."] =
            "Dort kann es lesen, bearbeiten und Befehle ausführen. Zugriffe außerhalb des Ordners werden vorher erfragt.",
        ["cwd"] = "Ordner",
        ["model"] = "Modell",
        ["mode"] = "Modus",
        ["no project folder selected"] = "kein Projektordner gewählt",
        ["auto-accept edits and commands in the project (this tab)"] = "Änderungen und Befehle im Projekt automatisch annehmen (dieser Tab)",
        ["ask before edits and commands"] = "vor Änderungen und Befehlen fragen",
        ["Welcome to RouterCode"] = "Willkommen bei RouterCode",
        ["A Claude Code-style coding agent, powered entirely by OpenRouter."] = "Ein Coding-Agent im Stil von Claude Code, komplett über OpenRouter.",
        ["Type /help for commands · ! for shell · Shift+Enter for a newline"] = "/help für Befehle · ! für die Shell · Umschalt+Enter für eine neue Zeile",
        ["Stop the current task before changing folder."] = "Stoppe die laufende Aufgabe, bevor du den Ordner wechselst.",
        ["\n(click to change)"] = "\n(klicken zum Wechseln)",
        ["Project folder: {0}"] = "Projektordner: {0}",
        ["Encrypted {0} saved chat file from an older version (it was stored as plain text)."] =
            "{0} gespeicherte Chat-Datei aus einer älteren Version verschlüsselt (sie lag als Klartext vor).",
        ["Encrypted {0} saved chat files from an older version (they were stored as plain text)."] =
            "{0} gespeicherte Chat-Dateien aus einer älteren Version verschlüsselt (sie lagen als Klartext vor).",
        ["Saved chats of this project are listed on the left (Ctrl+B shows the list) — click one to reopen it."] =
            "Gespeicherte Chats dieses Projekts stehen links in der Liste (Strg+B blendet sie ein) — klicke einen an, um ihn zu öffnen.",
        ["No API key yet — use /key to set one."] = "Noch kein API-Schlüssel — setze ihn mit /key.",
        ["API key saved (encrypted for this Windows account on this PC)."] = "API-Schlüssel gespeichert (verschlüsselt für dieses Windows-Konto auf diesem PC).",
        ["OPENROUTER_API_KEY is set and takes priority over the saved key."] = "OPENROUTER_API_KEY ist gesetzt und hat Vorrang vor dem gespeicherten Schlüssel.",
        ["Model: {0}"] = "Modell: {0}",
        ["OpenRouter web search enabled (:online)."] = "OpenRouter-Websuche eingeschaltet (:online).",
        ["OpenRouter web search disabled."] = "OpenRouter-Websuche ausgeschaltet.",
        ["Auto-accept is ON for this tab: edits and commands inside the project run without asking. Other tabs still ask. Shift+Tab or /manual turns it off."] =
            "Automatisch annehmen ist für diesen Tab AN: Änderungen und Befehle im Projekt laufen ohne Nachfrage. Andere Tabs fragen weiterhin. Umschalt+Tab oder /manual schaltet es aus.",
        ["Auto-accept is off for this tab: you'll be asked before edits and commands."] =
            "Automatisch annehmen ist für diesen Tab aus: Vor Änderungen und Befehlen wirst du gefragt.",
        ["Light mode on."] = "Heller Modus an.",
        ["Dark mode on."] = "Dunkler Modus an.",
        ["Accent: orange."] = "Akzent: Orange.",
        ["New conversation"] = "Neue Unterhaltung",
        ["Compact conversation"] = "Unterhaltung verdichten",
        ["Change project folder…"] = "Projektordner wechseln…",
        ["Choose model…"] = "Modell wählen…",
        ["Settings…"] = "Einstellungen…",
        ["Toggle light/dark mode"] = "Hell/Dunkel umschalten",
        ["Set API key…"] = "API-Schlüssel setzen…",
        ["Paste your OpenRouter API key."] = "Füge deinen OpenRouter-API-Schlüssel ein.",
        ["Check key and credit"] = "Schlüssel und Guthaben prüfen",
        ["Forget saved key"] = "Gespeicherten Schlüssel vergessen",
        ["Saved key removed for this PC and Windows account."] = "Gespeicherter Schlüssel für diesen PC und dieses Windows-Konto entfernt.",
        ["Forget trusted instruction files"] = "Vertrauenswürdige Anweisungsdateien vergessen",
        ["Forgot all \"always load\" answers for AGENTS.md / CLAUDE.md. Start a new conversation to reload without them."] =
            "Alle „immer laden“-Antworten für AGENTS.md / CLAUDE.md vergessen. Starte eine neue Unterhaltung, um ohne sie neu zu laden.",
        ["Help"] = "Hilfe",
        ["Wait for the current task to finish, or press Stop."] = "Warte, bis die laufende Aufgabe fertig ist, oder drücke Stopp.",
        ["Settings saved: {0}, max {1:N0} tokens per reply."] = "Einstellungen gespeichert: {0}, max. {1:N0} Tokens pro Antwort.",
        ["### RouterCode commands"] = "### RouterCode-Befehle",
        ["### Keyboard"] = "### Tastatur",
        ["- **Enter** sends · **Shift+Enter** adds a line · **Esc** interrupts"] = "- **Enter** sendet · **Umschalt+Enter** fügt eine Zeile hinzu · **Esc** unterbricht",
        ["- `/auto` turns auto-accept on **for this tab only** · **Shift+Tab** or `/manual` turns it off · **Ctrl+L** new conversation"] =
            "- `/auto` schaltet automatisches Annehmen **nur für diesen Tab** ein · **Umschalt+Tab** oder `/manual` schaltet es aus · **Strg+L** neue Unterhaltung",
        ["- **Ctrl+T** new tab · **Ctrl+W** close tab · **Ctrl+Tab** next tab"] = "- **Strg+T** neuer Tab · **Strg+W** Tab schließen · **Strg+Tab** nächster Tab",
        ["- **Ctrl+Shift+B** branches the current chat into a new tab"] = "- **Strg+Umschalt+B** zweigt den aktuellen Chat in einen neuen Tab ab",
        ["- **Ctrl+K** model picker · **Ctrl+,** settings · **Ctrl+Shift+L** light/dark"] = "- **Strg+K** Modellauswahl · **Strg+,** Einstellungen · **Strg+Umschalt+L** hell/dunkel",
        ["- **↑/↓** recalls previous prompts when the input is empty"] = "- **↑/↓** holt frühere Eingaben zurück, wenn das Eingabefeld leer ist",
        ["- Start with `!` to run a shell command yourself; it is not sent to the model"] = "- Mit `!` am Anfang führst du selbst einen Shell-Befehl aus; er wird nicht an das Modell gesendet",
        ["- Drop files or folders into the window to insert an `@path` mention"] = "- Lege Dateien oder Ordner im Fenster ab, um eine `@pfad`-Erwähnung einzufügen",
        ["### OpenRouter"] = "### OpenRouter",
        ["- `/model` lists tool-capable models with context and per-million-token pricing"] = "- `/model` zeigt Modelle mit Tool-Unterstützung samt Kontextgröße und Preis pro Million Tokens",
        ["- `/web` toggles the `:online` web-search variant"] = "- `/web` schaltet die Websuch-Variante `:online` ein und aus",
        ["- `/status` shows endpoint, key source, folder and session spend"] = "- `/status` zeigt Endpunkt, Schlüsselquelle, Ordner und Kosten der Sitzung",
        ["- `AGENTS.md`, `CLAUDE.md` and `ROUTERCODE.md` are loaded only after you approve them"] = "- `AGENTS.md`, `CLAUDE.md` und `ROUTERCODE.md` werden nur nach deiner Zustimmung geladen",
        ["Paste your OpenRouter API key to start chatting."] = "Füge deinen OpenRouter-API-Schlüssel ein, um loszuchatten.",
        ["Unexpected error: {0}"] = "Unerwarteter Fehler: {0}",
        ["Open a project folder first."] = "Öffne zuerst einen Projektordner.",
        ["endpoint  {0}\nmodel     {1}\nfolder    {2}\nkey       {3}\nmode      {4}\nstyle     {5}\nlanguage  {6}"] =
            "Endpunkt  {0}\nModell    {1}\nOrdner    {2}\nSchlüssel {3}\nModus     {4}\nStil      {5}\nSprache   {6}",
        ["none"] = "keiner",
        ["environment"] = "Umgebungsvariable",
        ["saved"] = "gespeichert",
        ["missing"] = "fehlt",
        ["auto-accept (this tab)"] = "automatisch (dieser Tab)",
        ["manual"] = "manuell",
        ["orange"] = "Orange",
        ["No session yet."] = "Noch keine Sitzung.",
        ["{0:N0} input tokens · {1:N0} output tokens · ${2} total"] = "{0:N0} Eingabe-Tokens · {1:N0} Ausgabe-Tokens · insgesamt ${2}",
        ["Unknown command {0}. Type /help for the list."] = "Unbekannter Befehl {0}. /help zeigt die Liste.",
        ["Stop the current task first."] = "Stoppe zuerst die laufende Aufgabe.",
        ["New conversation in this tab."] = "Neue Unterhaltung in diesem Tab.",
        ["key: env"] = "Schlüssel: Umgebung",
        ["key: saved"] = "Schlüssel: gespeichert",
        ["key: missing"] = "Schlüssel: fehlt",
        ["{0:0.#}k ctx"] = "{0:0.#}k Kontext",
        ["Copied to clipboard."] = "In die Zwischenablage kopiert.",
        ["Language: {0}. RouterCode restarts to switch…"] = "Sprache: {0}. RouterCode startet neu, um zu wechseln…",
        ["Language is already {0}."] = "Die Sprache ist bereits {0}.",
        ["English"] = "Englisch",
        ["German"] = "Deutsch",
        ["Automatic (Windows language)"] = "Automatisch (Windows-Sprache)",

        // ---------- tabs and sessions ----------
        ["Choose a project folder first."] = "Wähle zuerst einen Projektordner.",
        ["Auto-accept is on in this tab"] = "Automatisch annehmen ist in diesem Tab an",
        ["New chat tab (Ctrl+T)"] = "Neuer Chat-Tab (Strg+T)",
        ["Branch this chat (Ctrl+Shift+B)"] = "Diesen Chat abzweigen (Strg+Umschalt+B)",
        ["List chats and branches"] = "Chats und Abzweigungen anzeigen",
        ["Stop this tab's task before closing it."] = "Stoppe die Aufgabe dieses Tabs, bevor du ihn schließt.",
        ["Stop the current task before branching."] = "Stoppe die laufende Aufgabe, bevor du abzweigst.",
        ["Branched from \"{0}\" at message {1}. This chat now has its own history."] =
            "Abgezweigt von „{0}“ bei Nachricht {1}. Dieser Chat hat jetzt einen eigenen Verlauf.",
        ["No saved chats for this project yet."] = "Für dieses Projekt gibt es noch keine gespeicherten Chats.",
        ["Could not load that conversation."] = "Diese Unterhaltung konnte nicht geladen werden.",
        ["This chat was using {0}; it continues with your current model {1}. Use /model to switch."] =
            "Dieser Chat nutzte {0}; er läuft mit deinem aktuellen Modell {1} weiter. Mit /model wechselst du.",

        // ---------- transcript ----------
        ["✻ Thinking…"] = "✻ Denkt nach…",
        ["✻ Thought process"] = "✻ Gedankengang",
        ["Copy"] = "Kopieren",
        ["Copy this reply as Markdown"] = "Diese Antwort als Markdown kopieren",
        ["  ⎿  output"] = "  ⎿  Ausgabe",
        ["{0} · {1} line"] = "{0} · {1} Zeile",
        ["{0} · {1} lines"] = "{0} · {1} Zeilen",
        ["Copy this code"] = "Diesen Code kopieren",
        ["code"] = "Code",

        // ---------- dialogs ----------
        ["OpenRouter API key"] = "OpenRouter-API-Schlüssel",
        ["Save"] = "Speichern",
        ["Cancel"] = "Abbrechen",
        ["That doesn't look like an API key: keys are letters, digits and symbols with no spaces."] =
            "Das sieht nicht nach einem API-Schlüssel aus: Schlüssel bestehen aus Buchstaben, Ziffern und Zeichen ohne Leerzeichen.",
        ["Connect to OpenRouter"] = "Mit OpenRouter verbinden",
        ["Create a key at https://openrouter.ai/keys"] = "Einen Schlüssel erstellst du unter https://openrouter.ai/keys",
        ["Saved in routercode.json next to the app, encrypted for your Windows account. The OPENROUTER_API_KEY environment variable takes priority."] =
            "Wird in routercode.json neben der App gespeichert, verschlüsselt für dein Windows-Konto. Die Umgebungsvariable OPENROUTER_API_KEY hat Vorrang.",
        ["Search, or type any model id (vendor/model:online)"] = "Suchen oder beliebige Modell-ID eingeben (anbieter/modell:online)",
        ["Loading models…"] = "Modelle werden geladen…",
        ["OpenRouter models"] = "OpenRouter-Modelle",
        ["Use model"] = "Modell verwenden",
        ["Tool-capable models · prices are per 1M tokens · context is the model's maximum"] =
            "Modelle mit Tool-Unterstützung · Preise pro 1 Mio. Tokens · Kontext ist das Maximum des Modells",
        ["Tip: append :online to any model id for OpenRouter web search, e.g. anthropic/claude-sonnet-4.5:online"] =
            "Tipp: Häng :online an eine Modell-ID für die OpenRouter-Websuche an, z. B. anthropic/claude-sonnet-4.5:online",
        ["Open a project folder first to load the model list; you can still type a model id."] =
            "Öffne zuerst einen Projektordner, um die Modellliste zu laden; eine Modell-ID kannst du trotzdem eingeben.",
        ["Could not load models: {0} — you can still type a model id."] =
            "Modelle konnten nicht geladen werden: {0} — eine Modell-ID kannst du trotzdem eingeben.",
        ["{0} in · {1} out per M\n{2} · {3}"] = "{0} ein · {1} aus pro Mio.\n{2} · {3}",
        ["{0} tool-capable models"] = "{0} Modelle mit Tool-Unterstützung",
        ["{0} free tool-capable models"] = "{0} kostenlose Modelle mit Tool-Unterstützung",
        ["Newest"] = "Neueste",
        ["Context (largest)"] = "Kontext (größter)",
        ["All providers"] = "Alle Anbieter",
        ["Reasoning"] = "Reasoning",
        ["Images"] = "Bilder",
        ["reasoning"] = "Reasoning",
        ["images"] = "Bilder",
        ["Only models that support reasoning (thinking)"] = "Nur Modelle, die Reasoning (Nachdenken) unterstützen",
        ["Only models that accept images as input"] = "Nur Modelle, die Bilder als Eingabe annehmen",
        ["★ Favourites"] = "★ Favoriten",
        ["Recently used"] = "Zuletzt verwendet",
        ["All models"] = "Alle Modelle",
        ["Add to favourites"] = "Zu Favoriten hinzufügen",
        ["Remove from favourites"] = "Aus Favoriten entfernen",
        ["not in the current model list"] = "nicht in der aktuellen Modellliste",
        ["Free"] = "Kostenlos",
        ["Price (low)"] = "Preis (niedrig)",
        ["Price (high)"] = "Preis (hoch)",
        ["Free = only models that cost nothing · Price = input + output price per token; unknown prices last"] =
            "Kostenlos = nur Modelle ohne Kosten · Preis = Eingabe- + Ausgabepreis pro Token; unbekannte Preise zuletzt",
        [" (showing 300; type to narrow)"] = " (300 angezeigt; tippe zum Eingrenzen)",
        [" — press Enter to use the typed id"] = " — Enter übernimmt die eingegebene ID",
        ["{0}k context"] = "{0}k Kontext",
        ["{0}M context"] = "{0} Mio. Kontext",
        ["Chats and branches"] = "Chats und Abzweigungen",
        ["Open"] = "Öffnen",
        ["Delete"] = "Löschen",
        ["Close"] = "Schließen",
        ["Each tab is a separate session. Branches keep their own history from the branch point."] =
            "Jeder Tab ist eine eigene Sitzung. Abzweigungen behalten ab dem Abzweigpunkt ihren eigenen Verlauf.",
        ["parent chat"] = "Ursprungs-Chat",
        ["  ·  ↳ branch of \"{0}\" at message {1}"] = "  ·  ↳ Abzweigung von „{0}“ bei Nachricht {1}",
        ["  ·  open"] = "  ·  geöffnet",
        ["{0:yyyy-MM-dd HH:mm}  ·  {1} messages  ·  {2}{3}"] = "{0:dd.MM.yyyy HH:mm}  ·  {1} Nachrichten  ·  {2}{3}",
        ["{0} saved chat · Enter to open · Delete to remove"] = "{0} gespeicherter Chat · Enter öffnet · Entf löscht",
        ["{0} saved chats · Enter to open · Delete to remove"] = "{0} gespeicherte Chats · Enter öffnet · Entf löscht",
        ["Close that tab before deleting its saved chat."] = "Schließe diesen Tab, bevor du seinen gespeicherten Chat löschst.",
        ["RouterCode settings"] = "RouterCode-Einstellungen",
        ["Endpoint: {0}"] = "Endpunkt: {0}",
        ["Provider routing"] = "Anbieter-Routing",
        ["default = OpenRouter's load balancing · price = cheapest · throughput = fastest · latency = lowest delay"] =
            "default = Lastverteilung von OpenRouter · price = am günstigsten · throughput = am schnellsten · latency = geringste Verzögerung",
        ["Shell for commands"] = "Shell für Befehle",
        ["powershell = Windows PowerShell 5.1 · pwsh = PowerShell 7 · cmd = Command Prompt"] =
            "powershell = Windows PowerShell 5.1 · pwsh = PowerShell 7 · cmd = Eingabeaufforderung",
        ["Max output tokens per reply"] = "Max. Ausgabe-Tokens pro Antwort",
        ["Accent colour"] = "Akzentfarbe",
        ["Language"] = "Sprache",
        ["Changing the language restarts RouterCode; open chats are saved first."] =
            "Ein Sprachwechsel startet RouterCode neu; offene Chats werden vorher gespeichert.",
    };
}
