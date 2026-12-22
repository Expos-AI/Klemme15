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
using Klemme15.Core.Coding;

namespace Klemme15.Data;

/// <summary>
/// Downloaded community coding maps, compared with the ones already in use, so the owner sees what's new or changed
/// before anything is used. A changed map is one for the same module, part number and coding index whose options now
/// write something different.
/// </summary>
public sealed record CommunityMapsUpdate(string Release, IReadOnlyList<VerifiedCoding> Maps,
    IReadOnlyList<VerifiedCoding> Added, IReadOnlyList<VerifiedCoding> Changed, IReadOnlyList<VerifiedCoding> Removed)
{
    public bool HasChanges => Added.Count + Changed.Count + Removed.Count > 0;

    public static CommunityMapsUpdate Compare(string release, IReadOnlyList<VerifiedCoding> incoming, IReadOnlyList<VerifiedCoding> current)
    {
        var now = current.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var next = incoming.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        var added = next.Where(kv => !now.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
        var changed = next.Where(kv => now.TryGetValue(kv.Key, out var old) && Toggles(old) != Toggles(kv.Value)).Select(kv => kv.Value).ToList();
        var removed = now.Where(kv => !next.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();
        return new CommunityMapsUpdate(release, incoming, added, changed, removed);
    }

    /// <summary>What the owner reads before agreeing: one line per map, in plain words.</summary>
    public string Describe()
    {
        if (!HasChanges) return CoreText.F($"The community maps in {Release} are the same as the ones you have. Nothing changes.");
        var lines = new List<string> { CoreText.F($"Community maps from Klemme15 {Release}:") };
        void List(string heading, IReadOnlyList<VerifiedCoding> maps)
        {
            if (maps.Count == 0) return;
            lines.Add("");
            lines.Add(heading);
            lines.AddRange(maps.Take(20).Select(m => CoreText.F($"  {m.Chassis} {m.Module}, part {m.PartNumber}, coding index {m.CodingIndex}: {string.Join(", ", m.Toggles.Keys.Order())}")));
            if (maps.Count > 20) lines.Add(CoreText.F($"  and {maps.Count - 20} more"));
        }
        List(CoreText.T("New:"), Added);
        List(CoreText.T("Changed (these options now write something different):"), Changed);
        List(CoreText.T("No longer included:"), Removed);
        lines.Add("");
        lines.Add(CoreText.T("Klemme15 backs up a module before using any map and puts the original back if anything reads back wrong. Maps can only change the comfort modules Klemme15 is allowed to code."));
        return string.Join("\n", lines);
    }

    private static string Key(VerifiedCoding m) => $"{m.Chassis}|{m.Module}|{m.PartNumber}|{m.CodingIndex}".ToUpperInvariant();

    private static string Toggles(VerifiedCoding m) =>
        JsonSerializer.Serialize(m.Toggles.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value));
}
