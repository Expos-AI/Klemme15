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

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Avalonia.Markup.Xaml;

namespace Klemme15.App.Services;

/// <summary>
/// The app's own words, looked up by key in the string tables under src/Klemme15.App/Strings (one folder per
/// language, one JSON file per page). English is complete and is the fallback for anything a language hasn't
/// translated yet. See docs/TRANSLATING.md.
/// </summary>
public static class Tr
{
    /// <summary>Languages the app ships, as (code, name in that language). English first.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = [("en", "English"), ("de", "Deutsch"), ("bg", "Български, бета"), ("ru", "Русский, бета")];

    private static Dictionary<string, string> _english = Load("en");
    private static Dictionary<string, string> _current = _english;

    /// <summary>The language in use: "en", "de", "bg" or "ru".</summary>
    public static string Language { get; private set; } = "en";

    /// <summary>The language the computer asks for, if Klemme15 has it; English otherwise.</summary>
    public static string SystemLanguage => Pick(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

    /// <summary>Switches to a language. Null or "auto" follows the computer's language.</summary>
    public static void Use(string? language)
    {
        Language = language is null or "" or "auto" ? SystemLanguage : Pick(language);
        _current = Language == "en" ? _english : Load(Language);
        CultureInfo.DefaultThreadCurrentCulture = CultureFor(Language);
    }

    // Read before Use changes anything: these stay the computer's own, whatever language the app is in.
    private static readonly CultureInfo ComputerCulture = CultureInfo.CurrentCulture;

    /// <summary>The country the computer is set to ("US"), which decides between km and miles.</summary>
    public static string ComputerRegion { get; } = RegionInfo.CurrentRegion.TwoLetterISORegionName;

    /// <summary>
    /// Bulgarian and Russian draw some letters differently (д, л, т, в), and the text engine picks the shapes by the
    /// current culture. So the culture follows the app's language there, with the computer's own number and date formats.
    /// Null leaves the computer's culture as it is.
    /// </summary>
    private static CultureInfo? CultureFor(string language)
    {
        if (language is not ("bg" or "ru")) return null;
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(language == "bg" ? "bg-BG" : "ru-RU").Clone();
        culture.NumberFormat = ComputerCulture.NumberFormat;
        culture.DateTimeFormat = ComputerCulture.DateTimeFormat;
        return culture;
    }

    private static string Pick(string code) => Languages.Any(l => l.Code == code) ? code : "en";

    /// <summary>The text for a key in the current language, English if it isn't translated, the key itself if unknown.</summary>
    public static string Get(string key) =>
        _current.TryGetValue(key, out var text) || _english.TryGetValue(key, out text) ? text : key;

    /// <summary>A text with {0}, {1}... filled in.</summary>
    public static string F(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Every file under Strings/{language}/ merged into one table.</summary>
    private static Dictionary<string, string> Load(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        var assembly = Assembly.GetExecutingAssembly();
        var prefix = $"Klemme15.Strings.{language}.";
        foreach (var name in assembly.GetManifestResourceNames()
                     .Where(n => n.Replace('\\', '.').Replace('/', '.').StartsWith(prefix, StringComparison.Ordinal)))
        {
            try
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [])
                    table[key] = value;
            }
            catch (JsonException) { /* a broken table falls back to English; the tests catch it first */ }
        }
        return table;
    }
}

/// <summary>Looks a text up in XAML: <c>Text="{l:T garage.language}"</c>.</summary>
public sealed class TExtension(string key) : MarkupExtension
{
    public string Key { get; } = key;
    public override object ProvideValue(IServiceProvider serviceProvider) => Tr.Get(Key);
}
