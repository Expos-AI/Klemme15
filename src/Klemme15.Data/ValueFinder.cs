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

using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>A reading that matched a search, with its English title and group.</summary>
public sealed record FoundValue(ModuleReading Reading, string Title, string Group);

/// <summary>
/// Finds a module's readings by what an owner would type ("knock", "vanos intake", "oil temp"). Each word has to
/// appear in the English title, the group, BMW's name or BMW's description; values whose title matches come first,
/// then ones that only match by group (typing "knock" also finds the rest of "Ignition and knock").
/// </summary>
public static class ValueFinder
{
    public static IReadOnlyList<FoundValue> Find(IEnumerable<ModuleReading> readings, string query, int max = 40)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return [];
        return readings
            .DistinctBy(r => r.Job, StringComparer.OrdinalIgnoreCase)
            .Select(r => new FoundValue(r, ReadingLabels.JobTitle(r.Job, r.Comment), ReadingLabels.GroupOf(r.Job, r.Comment)))
            .Select(f => (f, rank: Rank(f, words)))
            .Where(x => x.rank >= 0)
            .OrderBy(x => x.rank)
            .ThenBy(x => x.f.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(max)
            .Select(x => x.f)
            .ToList();
    }

    /// <summary>0 when every word is in the title or BMW's own words for it, 1 when the group is needed too, -1 for no match.</summary>
    private static int Rank(FoundValue f, string[] words)
    {
        var own = $"{f.Title} {f.Reading.Job} {f.Reading.Comment} {(f.Reading.Comment is { } c ? GermanGlossary.Translate(c) : null)}";
        if (words.All(w => own.Contains(w, StringComparison.OrdinalIgnoreCase))) return 0;
        var all = $"{own} {f.Group} {CoreText.T(f.Group)}";
        return words.All(w => all.Contains(w, StringComparison.OrdinalIgnoreCase)) ? 1 : -1;
    }
}
