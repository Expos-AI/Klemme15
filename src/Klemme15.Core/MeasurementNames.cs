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
using System.Text.RegularExpressions;

namespace Klemme15.Core;

/// <param name="Doubtful">The table contradicts itself about which cylinder this is.</param>
public sealed record MeasurementArgument(string Arg, string? Unit, bool Doubtful);

/// <summary>
/// Repairs value names in BMW's measurement tables. In the tables for MSD80 (N54, N43) and ME17 (N45) the target of the
/// intake camshaft (0x581B) carries the name of the exhaust camshaft's target (0x5A94), so looking the name up finds the
/// wrong camshaft. The entry's own description says which one it really is.
/// </summary>
public static partial class MeasurementNames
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

    /// <summary>
    /// True when the name says one cylinder and the description another: MSD85 calls 0x5A32 "ZYL7" and describes it as
    /// cylinder 4, and 0x5A45 the other way round. Nothing in the table says which is right, so nobody should be told
    /// to replace a part on one of them.
    /// </summary>
    public static bool NamesOtherCylinder(string name, string? description) =>
        CylinderInName().Match(name) is { Success: true } n && CylinderInText().Match(description ?? "") is { Success: true } d && n.Groups[1].Value != d.Groups[1].Value;

    /// <summary>
    /// True when a value named only by its number isn't the camshaft target Klemme15 wants it for. The same number means
    /// different things in different tables: 0x581D is the exhaust camshaft's target angle on MEVD17 and the water
    /// pump's current on MSD85.
    /// </summary>
    public static bool IsSomethingElse(string name, string? description) =>
        name.Equals("STAT_0x581B_WERT", StringComparison.OrdinalIgnoreCase) ? !IntakeOpens().IsMatch(description ?? "")
        : name.Equals("STAT_0x581D_WERT", StringComparison.OrdinalIgnoreCase) && !ExhaustCloses().IsMatch(description ?? "");

    [GeneratedRegex(@"Sollwinkel Nockenwelle Einlass (öffnet|oeffnet)", RegexOptions.IgnoreCase)] private static partial Regex IntakeOpens();
    [GeneratedRegex(@"Sollwinkel Nockenwelle Auslass (schließt|schliesst)", RegexOptions.IgnoreCase)] private static partial Regex ExhaustCloses();
    [GeneratedRegex(@"_ZYL(\d+)_", RegexOptions.IgnoreCase)] private static partial Regex CylinderInName();
    [GeneratedRegex(@"Zylinder (\d+)", RegexOptions.IgnoreCase)] private static partial Regex CylinderInText();

    /// <summary>
    /// Mixture corrections in percent. Some tables give them in percent already, others as a factor around 1 (1.05 is
    /// +5 %). The table's unit says which; guessing from the size turned a healthy +1.4 % into +40 %.
    /// </summary>
    public static double InPercent(string name, string? unit, double value) =>
        IsMixtureCorrection(name) && unit?.Contains('%') != true && value is >= 0 and <= 2 ? (value - 1) * 100 : value;

    public static bool IsMixtureCorrection(string name) =>
        name.StartsWith("STAT_INTEGRATOR_BANK", StringComparison.OrdinalIgnoreCase) || name.StartsWith("STAT_LAMBDA_INTEGRATOR_GRUPPE", StringComparison.OrdinalIgnoreCase)
        || name.Contains("ADAPTION_MULTIPLIKATIV_", StringComparison.OrdinalIgnoreCase);

    /// <summary>The entry that reads each value, from the rows of a MESSWERTETAB table: the first one whose description fits the name.</summary>
    public static Dictionary<string, MeasurementArgument> Arguments(IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        var args = new Dictionary<string, MeasurementArgument>(StringComparer.OrdinalIgnoreCase);
        var doubtful = new List<(string Name, MeasurementArgument Arg)>();
        foreach (var row in rows)
        {
            string? Column(params string[] names) => names
                .Select(n => row.FirstOrDefault(kv => kv.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
            if (Column("ARG") is not { } arg || arg == "-" || Column("RESULTNAME") is not { } name) continue;
            var about = Column("KOMMENTAR", "INFO");
            if (IsSomethingElse(name, about)) continue;
            var entry = new MeasurementArgument(arg, Column("EINHEIT"), NamesOtherCylinder(name, about));
            if (NamesOtherCamshaft(name, about)) doubtful.Add((name, entry));
            else args.TryAdd(name, entry);
        }
        foreach (var (name, arg) in doubtful) args.TryAdd(name, arg);
        return args;
    }
}
