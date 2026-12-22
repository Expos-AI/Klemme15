// Klemme15: open-source BMW diagnostics
// Copyright (C) 2026 Kindric Castro
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU General
// Public License as published by the Free Software Foundation, either version 3 of the License, or (at your
// option) any later version. This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// General Public License for more details. You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Klemme15.Data;

/// <summary>
/// The module database in the app's language. The database is written in English; a translation is a file per
/// database file under db/&lt;language&gt;/, a flat list of English text to translated text. Which fields get
/// translated is listed in db/translatable.json, so ids, codes, job names and keywords never change. A text that
/// has no translation, or whose English changed since it was translated, shows in English. See docs/TRANSLATING.md.
/// </summary>
public static class DbText
{
    /// <summary>The file with the texts Klemme15's own code puts together (fault fallbacks, "Tip:" and the like).</summary>
    public const string CodeFile = "code.json";

    /// <summary>The file with Klemme15.Core's sentences: guided tests, their results, what the quick test concludes.</summary>
    public const string CoreFile = "core.json";

    private static readonly Lazy<IReadOnlyDictionary<string, string[]>> FieldList = new(LoadFields);
    private static Dictionary<string, string> _table = new(StringComparer.Ordinal);

    /// <summary>The database language in use: "en" (as written) or a language with translation files.</summary>
    public static string Language { get; private set; } = "en";

    /// <summary>Switches the database language. Anything loaded afterwards comes in that language; call it before loading.</summary>
    public static void Use(string? language)
    {
        Language = language is null or "" or "en" || TableFor(language).Count == 0 ? "en" : language;
        _table = Language == "en" ? new(StringComparer.Ordinal) : TableFor(Language);
        // Klemme15.Core sits below this project, so it's handed the lookup for its own sentences.
        Core.CoreText.Lookup = Translated ? text => T(text) : null;
        Core.CoreText.Language = Language;
    }

    /// <summary>True when database texts are shown in a language other than English.</summary>
    public static bool Translated => Language != "en";

    /// <summary>The translation of an English database text, or the English text when there is none.</summary>
    [return: NotNullIfNotNull(nameof(english))]
    public static string? T(string? english) =>
        english is not null && _table.TryGetValue(english, out var text) && text.Length > 0 ? text : english;

    /// <summary>An English format string from Klemme15's code, translated, with {0}, {1}... filled in.</summary>
    public static string F(string englishFormat, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(englishFormat), args);

    /// <summary>The translatable fields per database file, from db/translatable.json.</summary>
    public static IReadOnlyDictionary<string, string[]> Fields => FieldList.Value;

    /// <summary>A database file's JSON with its translatable texts in the current language.</summary>
    public static string Localize(string file, string json)
    {
        if (!Translated || !Fields.TryGetValue(file, out var paths)) return json;
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (root is null) return json;
        foreach (var path in paths) Visit(root, Steps(path), 0, text => T(text));
        return root.ToJsonString();
    }

    /// <summary>A built-in database file (db/&lt;file&gt;) in the current language, or null if it isn't in the build.</summary>
    public static string? ReadBuiltIn(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Klemme15.Data." + file);
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return Localize(file, reader.ReadToEnd());
    }

    /// <summary>A built-in database file parsed, in the current language, or null if it isn't in the build.</summary>
    public static JsonDocument? OpenBuiltIn(string file) => ReadBuiltIn(file) is { } json ? JsonDocument.Parse(json) : null;

    /// <summary>Every translatable text in a database file, in order, without repeats (for tests and tools).</summary>
    public static IReadOnlyList<string> TextsIn(string file, string json)
    {
        var found = new List<string>();
        if (!Fields.TryGetValue(file, out var paths)) return found;
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (root is null) return found;
        foreach (var path in paths)
            Visit(root, Steps(path), 0, text => { if (text.Trim().Length > 0 && !found.Contains(text)) found.Add(text); return text; });
        return found;
    }

    /// <summary>All translations for one language, every file merged (English text to translated text).</summary>
    public static Dictionary<string, string> TableFor(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, file) in FilesFor(language))
            foreach (var (en, text) in file) table.TryAdd(en, text);
        return table;
    }

    /// <summary>Each translation file of a language by database file name, e.g. ("guides.json", {...}).</summary>
    public static IEnumerable<(string File, Dictionary<string, string> Texts)> FilesFor(string language)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var prefix = $"Klemme15.Data.{language}.";
        foreach (var name in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
        {
            var normal = name.Replace('\\', '.').Replace('/', '.');
            if (!normal.StartsWith(prefix, StringComparison.Ordinal)) continue;
            Dictionary<string, string>? texts = null;
            try
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                texts = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            }
            catch (JsonException) { /* a broken file falls back to English; the tests catch it first */ }
            if (texts is not null) yield return (normal[prefix.Length..], texts);
        }
    }

    private static string[] Steps(string path) =>
        path.Replace("[]", ".[]", StringComparison.Ordinal).Split('.', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Walks a path; at its end, every string found is replaced by what <paramref name="change"/> returns.</summary>
    private static void Visit(JsonNode node, string[] steps, int i, Func<string, string> change)
    {
        var step = steps[i];
        var last = i == steps.Length - 1;
        void At(JsonNode? child, Action<JsonNode> set)
        {
            if (child is null) return;
            if (last)
            {
                if (child is JsonValue v && v.TryGetValue<string>(out var s)) set(JsonValue.Create(change(s))!);
            }
            else Visit(child, steps, i + 1, change);
        }

        switch (step)
        {
            case "[]" when node is JsonArray array:
                for (var j = 0; j < array.Count; j++) { var k = j; At(array[k], n => array[k] = n); }
                break;
            case "*" when node is JsonObject all:
                foreach (var key in all.Select(p => p.Key).Where(k => !k.StartsWith('$')).ToList()) At(all[key], n => all[key] = n);
                break;
            default:
                if (node is JsonObject obj && obj.ContainsKey(step)) At(obj[step], n => obj[step] = n);
                break;
        }
    }

    private static IReadOnlyDictionary<string, string[]> LoadFields()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Klemme15.Data.translatable.json")
            ?? throw new InvalidOperationException("db/translatable.json is missing from the build");
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.GetProperty("files").EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(e => e.GetString()!).ToArray(), StringComparer.Ordinal);
    }
}
