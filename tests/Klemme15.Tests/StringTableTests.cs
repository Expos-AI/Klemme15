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

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// The app's words live in src/Klemme15.App/Strings/{language}/{table}.json (docs/TRANSLATING.md). Every key the
/// app looks up must have English, English must have no leftovers, and every other language must have exactly the
/// English keys with the same {0} placeholders, so no screen shows a raw key or a half-filled sentence.
/// </summary>
public class StringTableTests
{
    private static string App([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Klemme15.App"));

    private static readonly string[] Translations = ["de", "bg", "ru"];

    /// <summary>
    /// Languages still being translated: a missing text shows in English and doesn't fail the tests. Everything that is
    /// translated is checked like any other language. Take a language off this list once it's complete.
    /// </summary>
    internal static readonly string[] Unfinished = [];

    private static Dictionary<string, string> Table(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(Path.Combine(App(), "Strings", language), "*.json").Order())
        {
            var name = Path.GetFileNameWithoutExtension(file);
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!)
            {
                Assert.True(key.StartsWith(name + ".", StringComparison.Ordinal), $"{language}/{name}.json: {key} should start with \"{name}.\"");
                Assert.True(table.TryAdd(key, value), $"{language}: {key} is in two files");
            }
        }
        return table;
    }

    /// <summary>Keys the source looks up: {l:T key} in XAML, Tr.Get("key") and Tr.F("key", ...) in C#.</summary>
    private static Dictionary<string, string> UsedKeys()
    {
        var used = new Dictionary<string, string>(StringComparer.Ordinal);
        var sep = Path.DirectorySeparatorChar;
        foreach (var file in Directory.EnumerateFiles(App(), "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".axaml") || f.EndsWith(".cs"))
                     .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{l:T\s+([A-Za-z0-9.]+)\s*\}|\bTr\.(?:Get|F)\(\s*""([^""]+)"""))
                used.TryAdd(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, Path.GetFileName(file));
        }
        return used;
    }

    /// <summary>The argument numbers a text uses: "{0}", "{1:0.0}" and "{0:d MMM yyyy}" give "0,1".</summary>
    private static string Placeholders(string text) =>
        string.Join(",", Regex.Matches(text, @"(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}").Select(m => m.Groups[1].Value).Distinct().Order());

    /// <summary>Keys the source fills in with Tr.F: their texts go through string.Format.</summary>
    private static HashSet<string> FormattedKeys()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(App(), "*.cs", SearchOption.AllDirectories))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\bTr\.F\(\s*""([^""]+)"""))
                keys.Add(m.Groups[1].Value);
        return keys;
    }

    [Theory]
    [InlineData("en")]
    [MemberData(nameof(Languages))]
    public void Every_text_with_blanks_fills_in_without_an_error(string language)
    {
        // A stray { or a {2} where the code passes two values would throw when the screen is drawn.
        var table = Table(language);
        foreach (var key in FormattedKeys().Where(table.ContainsKey))
        {
            var args = Enumerable.Range(0, 8).Select(i => SampleFor(table[key], i)).ToArray();
            var ex = Record.Exception(() => string.Format(System.Globalization.CultureInfo.InvariantCulture, table[key], args));
            Assert.True(ex is null, $"{language}: {key} doesn't format: {ex?.Message}");
        }
        foreach (var (key, text) in table.Where(t => !FormattedKeys().Contains(t.Key)))
            Assert.False(Regex.IsMatch(text, @"\{\d+[,:}]"), $"{language}: {key} has a {{0}} blank but the app uses Tr.Get, so it would show as is");
    }

    [Fact]
    public void Every_key_the_app_uses_has_English()
    {
        var english = Table("en");
        var missing = UsedKeys().Where(u => !english.ContainsKey(u.Key)).Select(u => $"{u.Key} ({u.Value})").ToList();
        Assert.True(missing.Count == 0, "No English text for: " + string.Join(", ", missing));
    }

    [Fact]
    public void English_has_no_unused_keys()
    {
        var used = UsedKeys();
        var unused = Table("en").Keys.Where(k => !used.ContainsKey(k)).ToList();
        Assert.True(unused.Count == 0, "Not used anywhere: " + string.Join(", ", unused));
    }

    [Fact]
    public void The_app_uses_a_good_number_of_texts()
    {
        // Guards against the scan silently finding nothing (a renamed helper would make the other tests pass).
        Assert.True(UsedKeys().Count > 100);
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Each_translation_has_every_English_key_and_nothing_else(string language)
    {
        var english = Table("en");
        var other = Table(language);
        var missing = english.Keys.Where(k => !other.ContainsKey(k)).ToList();
        var extra = other.Keys.Where(k => !english.ContainsKey(k)).ToList();
        Assert.True(missing.Count == 0 || Unfinished.Contains(language), $"{language} is missing: " + string.Join(", ", missing));
        Assert.True(extra.Count == 0, $"{language} has keys English doesn't: " + string.Join(", ", extra));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Each_translation_keeps_the_placeholders(string language)
    {
        var english = Table("en");
        var wrong = Table(language).Where(t => english.TryGetValue(t.Key, out var en) && Placeholders(en) != Placeholders(t.Value))
            .Select(t => t.Key).ToList();
        Assert.True(wrong.Count == 0, $"{language} has different {{0}} placeholders in: " + string.Join(", ", wrong));
        foreach (var (key, text) in Table(language))
            Assert.False(string.IsNullOrWhiteSpace(text), $"{language}: {key} is empty");
    }

    [Fact]
    public void The_app_lists_every_language_that_has_a_folder()
    {
        var folders = Directory.GetDirectories(Path.Combine(App(), "Strings")).Select(f => Path.GetFileName(f)!).Order().ToList();
        Assert.Equal(new[] { "en" }.Concat(Translations).Order().ToList(), folders);
        var strings = File.ReadAllText(Path.Combine(App(), "Services", "Strings.cs"));
        foreach (var language in Translations)
            Assert.Contains($"(\"{language}\",", strings);
    }

    /// <summary>A value that suits blank number i: a date for {0:t} or {0:d MMM}, a number for {0:0.0}, otherwise text.</summary>
    private static object SampleFor(string text, int i)
    {
        var spec = Regex.Match(text, $@"\{{{i}:([^{{}}]*)\}}").Groups[1].Value;
        if (spec.Contains(@"\:") || spec.Contains("hh") || spec.StartsWith('c')) return TimeSpan.FromSeconds(4000);
        if (Regex.IsMatch(spec, "[dMyHhmstfgGrRoOuU]")) return DateTime.Now;
        return spec.Length > 0 ? 2.5 : "x";
    }

    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var l in Translations) data.Add(l);
        return data;
    }
}
