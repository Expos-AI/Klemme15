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

namespace Klemme15.Core;

/// <summary>
/// Klemme15.Core's own sentences (guided tests, their results, what the quick test concludes) in the app's language.
/// They're written in English here; the database sets <see cref="Lookup"/> when it switches language, and the
/// translations are in Klemme15.Data's db/&lt;language&gt;/core.json, keyed by the English text. See docs/TRANSLATING.md.
/// </summary>
public static class CoreText
{
    /// <summary>English text to the current language, or null while everything is shown in English.</summary>
    public static Func<string, string>? Lookup { get; set; }

    /// <summary>The language <see cref="Lookup"/> gives, for a report's lang attribute and for month names.</summary>
    public static string Language { get; set; } = "en";

    /// <summary>Month and day names in the app's language, whatever the computer's region ("März 2027").</summary>
    public static CultureInfo Dates => Language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(Language);

    /// <summary>True when texts are shown in a language other than English.</summary>
    public static bool Translated => Lookup is not null && !_english;

    /// <summary>The translation of an English text, or the English when there is none.</summary>
    public static string T(string english) => (_english ? null : Lookup?.Invoke(english)) ?? english;

    [ThreadStatic] private static bool _english;

    /// <summary>Runs <paramref name="write"/> with English texts: a data file reads the same whatever language it was saved in.</summary>
    public static T InEnglish<T>(Func<T> write)
    {
        var before = _english;
        _english = true;
        try { return write(); }
        finally { _english = before; }
    }

    /// <summary>
    /// Marks an English text that code compares, saves or keeps in a table, so it stays English there. Whatever shows
    /// it passes it through <see cref="T"/>; the tests find it here and check that it has a translation.
    /// </summary>
    public static string Key(string english) => english;

    /// <summary>A name in the middle of a sentence: lower case in English, as it is in a language that capitalises nouns.</summary>
    public static string Inline(string english) => Translated ? T(english) : english.ToLowerInvariant();

    /// <summary>
    /// The same for a sentence with values in it. $"Coolant is {x:0} V" is looked up as "Coolant is {0:0} V".
    /// </summary>
    public static string F(FormattableString english) =>
        string.Format(CultureInfo.CurrentCulture, T(english.Format), english.GetArguments());
}
