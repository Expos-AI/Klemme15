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

using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Dashboard;

/// <summary>
/// The phone dashboard's words. The page (web/dashboard/src/main.tsx) has them in English; the server puts the ones for
/// the language it runs in into the page. A test checks that this list and the page say the same.
/// </summary>
public static class PageTexts
{
    public static IReadOnlyList<string> All { get; } =
    [
        CoreText.Key("Live"), CoreText.Key("Faults"), CoreText.Key("Settings"), CoreText.Key("Headless mode"),
        CoreText.Key("Engine speed"), CoreText.Key("Coolant"), CoreText.Key("Speed"), CoreText.Key("Battery"),
        CoreText.Key("Coolant {0}: overheating. Stop safely and let it cool."),
        CoreText.Key("Coolant {0}: hotter than these engines normally run."),
        CoreText.Key("{0} V with the engine running: the alternator may not be charging."),
        CoreText.Key("{0} V: overcharging. Check the alternator regulator."),
        CoreText.Key("Battery at {0} V: charge it before any coding or service work."),
        CoreText.Key("Bank {0} fuel correction {1} %: run the fuel trim test in the app."),
        CoreText.Key("Engine faults"), CoreText.Key("Read faults"), CoreText.Key("Reading..."),
        CoreText.Key("Reads the engine computer's fault memory. Clearing faults is done in the desktop app, which checks the battery first."),
        CoreText.Key("No faults stored."), CoreText.Key("No description"),
        CoreText.Key("Can't reach Klemme15"), CoreText.Key("Waiting for the car..."), CoreText.Key("No fresh data: {0}"),
        CoreText.Key("Live, updated just now"), CoreText.Key("Live, updated {0} s ago"),
        CoreText.Key("No values yet. Is the ignition on and the cable plugged in?"),
        CoreText.Key("°F, mph and psi"), CoreText.Key("Theme:"), CoreText.Key("Automatic"), CoreText.Key("Dark"), CoreText.Key("Light"),
        CoreText.Key("Data:"), CoreText.Key("simple page"), CoreText.Key("Reads: {0}, errors: {1}."),
        CoreText.Key("Tip: on a phone, \"Add to Home Screen\" makes this a full-screen app."),
    ];

    /// <summary>The page with the current language's words in it.</summary>
    public static string Fill(string html)
    {
        if (!CoreText.Translated) return html;
        static string H(string s) => System.Net.WebUtility.HtmlEncode(s);
        // The serializer writes < as \u003C, so no text can end the script element early.
        var words = JsonSerializer.Serialize(All.ToDictionary(t => t, CoreText.T));
        foreach (var text in new[] { CoreText.Key("Loading Klemme15..."), CoreText.Key("This page needs JavaScript. The raw values are here:") })
            html = html.Replace(text, H(CoreText.T(text)), StringComparison.Ordinal);
        return html
            .Replace("<html lang=\"en\">", $"<html lang=\"{CoreText.Language}\">", StringComparison.Ordinal)
            .Replace("<script id=\"texts\" type=\"application/json\">{}</script>", $"<script id=\"texts\" type=\"application/json\">{words}</script>", StringComparison.Ordinal);
    }
}
