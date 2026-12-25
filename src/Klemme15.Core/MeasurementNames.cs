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
/// Repairs value names in BMW's measurement tables. In the tables for MSD80 (N54, N43) and ME17 (N45) the target of the
/// intake camshaft (0x581B) carries the name of the exhaust camshaft's target (0x5A94), so looking the name up finds the
/// wrong camshaft. The entry's own description says which one it really is.
/// </summary>
public static class MeasurementNames
{
    /// <summary>True when the name says one camshaft (EINLASS, intake, or AUSLASS, exhaust) and the description only the other.</summary>
    public static bool NamesOtherCamshaft(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return false;
        bool nameIn = Says(name, "einlass"), nameEx = Says(name, "auslass");
        bool textIn = Says(description, "einlass"), textEx = Says(description, "auslass");
        return nameIn != nameEx && textIn != textEx && nameIn != textIn;
    }

    private static bool Says(string text, string word) => text.Replace("ß", "ss").Contains(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives a wrongly named entry the neutral name BMW's tables use for unnamed values ("STAT_0x581B_WERT"), but only
    /// when another entry carries the name rightly. Nothing is dropped and the order stays.
    /// </summary>
    public static IReadOnlyList<MeasurementDef> Repair(IReadOnlyList<MeasurementDef> table)
    {
        var right = table.Where(m => !NamesOtherCamshaft(m.Result, m.Comment)).Select(m => m.Result).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. table.Select(m => NamesOtherCamshaft(m.Result, m.Comment) && right.Contains(m.Result) ? m with { Result = $"STAT_0x{m.Id:X4}_WERT" } : m)];
    }

    /// <summary>The argument that reads each value, from the rows of a MESSWERTETAB table: the first one whose description fits the name.</summary>
    public static Dictionary<string, string> Arguments(IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        var args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var doubtful = new List<(string Name, string Arg)>();
        foreach (var row in rows)
        {
            string? Column(params string[] names) => names
                .Select(n => row.FirstOrDefault(kv => kv.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
            if (Column("ARG") is not { } arg || arg == "-" || Column("RESULTNAME") is not { } name) continue;
            if (NamesOtherCamshaft(name, Column("KOMMENTAR", "INFO"))) doubtful.Add((name, arg));
            else args.TryAdd(name, arg);
        }
        foreach (var (name, arg) in doubtful) args.TryAdd(name, arg);
        return args;
    }
}
