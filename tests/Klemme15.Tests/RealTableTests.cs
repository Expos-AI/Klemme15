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

using System.Text.RegularExpressions;
using Klemme15.Core;
using Klemme15.Data;
using Xunit;
using Xunit.Abstractions;

namespace Klemme15.Tests;

/// <summary>
/// Looks up every engine value the tests use in the engine readings downloaded on this computer (Add engine readings in
/// the Garage). The tables aren't Klemme15's to publish, so they're never in the repository and GitHub can't run this:
/// without the download the test passes without checking anything. Before a release it runs with
/// KLEMME15_REAL_TABLES=required, which fails when the download is missing (docs/RELEASING.md).
/// </summary>
public class RealTableTests(ITestOutputHelper output)
{
    /// <summary>What BMW's own description has to say about a signal, and must not say, wherever it has a description.</summary>
    private static readonly Dictionary<string, (string Must, string? Not)> Meaning = new()
    {
        ["rpm"] = ("drehzahl", "soll|pumpe"), ["coolant"] = ("temp", "öl|umgebung|ansaug"), ["voltage"] = ("batteriespannung", null),
        ["stft1"] = ("integrator|lam", "bank 2"), ["stft2"] = ("integrator|lam", "bank 1"),
        ["ltft1"] = ("adapt", "bank 2|gruppe 2"), ["ltft2"] = ("adapt", "bank 1|gruppe 1"),
        ["vanos_in_target"] = ("soll.*einlass|einlass.*soll", "ausla(ss|ß)"), ["vanos_in_actual"] = ("(ist|winkel).*einlass", "ausla(ss|ß)|soll"),
        ["vanos_ex_target"] = ("soll.*ausla(ss|ß)|ausla(ss|ß).*soll", "einlass"), ["vanos_ex_actual"] = ("(ist|winkel).*auslass", "einlass|soll"),
        ["pump_speed"] = ("ist.*pumpe|pumpe.*ist", "soll|strom"), ["pump_target"] = ("soll.*pumpe|pumpe.*soll", "strom"), ["pump_current"] = ("strom", "drehzahl"),
        ["idle_target"] = ("leerlauf.*soll", null), ["ac"] = ("klima|kompressor", null), ["ac_compressor"] = ("klima|kompressor", null),
    };

    /// <summary>Contradictions in the tables that Klemme15 knows about and handles, so they don't stop a release.</summary>
    private static bool Known(string table, string signal) =>
        table is "msd85" or "msd85y" && signal is "rough4" or "rough7";

    private static string Folder => Environment.GetEnvironmentVariable("KLEMME15_TABLES_FOLDER")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Klemme15", "bmw-unified-db");

    [Fact]
    public void Every_value_the_tests_use_is_what_its_name_says()
    {
        var tables = new MeasurementTables(Folder);
        if (tables.Count == 0)
        {
            Assert.False(Environment.GetEnvironmentVariable("KLEMME15_REAL_TABLES") == "required", $"No engine readings in {Folder}: nothing was checked.");
            output.WriteLine("No downloaded engine readings on this computer: nothing was checked.");
            return;
        }
        var problems = new List<string>();
        var checkedValues = 0;
        foreach (var variant in Directory.EnumerateFiles(Path.Combine(Folder, "tables"), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).Order())
        {
            var table = tables.MeasurementsOf(variant);
            var used = new Dictionary<string, MeasurementDef>();
            foreach (var (signal, names) in EngineSignals.BmwNames)
            {
                // The entry the app would read: the first of the names this table has.
                var hits = names.Select(n => table.Where(m => m.Result.Equals(n, StringComparison.OrdinalIgnoreCase) && !MeasurementNames.IsSomethingElse(m.Result, m.Comment)).ToList())
                    .FirstOrDefault(h => h.Count > 0);
                if (hits is null) continue;
                checkedValues++;
                var entry = used[signal] = hits[0];
                var where = $"{variant} {signal}: {entry.Result} (0x{entry.Id:X4}, \"{entry.Comment}\", {entry.Unit})";
                foreach (var twin in hits.Skip(1).Where(t => (t.Mul, t.Div, t.Add, Unit(t)) != (entry.Mul, entry.Div, entry.Add, Unit(entry)) && !SameValue(entry, t)))
                    problems.Add($"{where} is listed again as 0x{twin.Id:X4}, \"{twin.Comment}\", with another scale");
                if (string.IsNullOrWhiteSpace(entry.Comment)) continue;
                if (signal.StartsWith("rough", StringComparison.Ordinal))
                {
                    if (!Regex.IsMatch(entry.Comment, $@"Laufunruhe Zylinder {signal[5..]}\b") && !(Known(variant, signal) && MeasurementNames.NamesOtherCylinder(entry.Result, entry.Comment)))
                        problems.Add($"{where} isn't described as cylinder {signal[5..]}");
                    continue;
                }
                var (must, not) = Meaning[signal];
                if (!Regex.IsMatch(entry.Comment, must, RegexOptions.IgnoreCase)) problems.Add($"{where} isn't described as expected ({must})");
                if (not is not null && Regex.IsMatch(entry.Comment, not, RegexOptions.IgnoreCase)) problems.Add($"{where} is described as something else ({not})");
            }
            foreach (var (signal, entry) in used)
            {
                var (low, high) = Range(entry);
                if (signal[..^1] is "stft" or "ltft")
                {
                    // A correction in percent is left alone, and a factor of 1 is no correction.
                    var percent = entry.Unit?.Contains('%') == true;
                    if (Math.Abs(MeasurementNames.InPercent(entry.Result, entry.Unit, percent ? 1.2 : 1) - (percent ? 1.2 : 0)) > 1e-9)
                        problems.Add($"{variant} {signal}: {entry.Unit} is converted wrongly");
                    // Zero correction has to be inside the range once it's in percent, and the ends have to make sense.
                    low = MeasurementNames.InPercent(entry.Result, entry.Unit, low);
                    if (entry.Unit?.Contains('%') != true) high = Math.Min(high, 2);
                    high = MeasurementNames.InPercent(entry.Result, entry.Unit, high);
                    if (low is > -15 or < -101 || high is < 15 or > 101) problems.Add($"{variant} {signal}: {low:0.#} to {high:0.#} % isn't a fuel trim ({entry.Unit})");
                }
                else if (Usual.TryGetValue(signal, out var usual) && (low > usual.Low || high < usual.High))
                    problems.Add($"{variant} {signal}: can only read {low:0.#} to {high:0.#} {entry.Unit}, but {usual.Low} to {usual.High} is normal");
            }
            foreach (var (target, actual) in new[] { ("vanos_in_target", "vanos_in_actual"), ("vanos_ex_target", "vanos_ex_actual"), ("pump_target", "pump_speed") })
                if (used.TryGetValue(target, out var t) && used.TryGetValue(actual, out var a) && Math.Sign(t.Mul) != Math.Sign(a.Mul))
                    problems.Add($"{variant} {target} and {actual} count in opposite directions");
        }
        output.WriteLine($"{tables.Count} tables, {checkedValues} values checked.");
        Assert.True(checkedValues > 200, $"Only {checkedValues} values were found in {tables.Count} tables.");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>What a healthy car shows, so a wrong scale stands out (a coolant sensor that could only read up to 25 °C).</summary>
    private static readonly Dictionary<string, (double Low, double High)> Usual = new()
    {
        ["rpm"] = (0, 6000), ["coolant"] = (-20, 115), ["voltage"] = (9, 15), ["idle_target"] = (500, 1200), ["pump_speed"] = (0, 100), ["pump_target"] = (0, 100),
    };

    /// <summary>The lowest and highest value an entry can report, from its size, sign and scale.</summary>
    private static (double Low, double High) Range(MeasurementDef m)
    {
        var signed = m.DataType.StartsWith("signed", StringComparison.OrdinalIgnoreCase);
        double full = m.DataType.Contains("char", StringComparison.OrdinalIgnoreCase) ? 256 : m.DataType.Contains("long", StringComparison.OrdinalIgnoreCase) ? 4294967296 : 65536;
        double a = signed ? -full / 2 : 0, b = signed ? full / 2 - 1 : full - 1;
        double x = a * m.Mul / m.Div + m.Add, y = b * m.Mul / m.Div + m.Add;
        return (Math.Min(x, y), Math.Max(x, y));
    }

    /// <summary>The unit, with BMW's spellings of rpm as one.</summary>
    private static string? Unit(MeasurementDef m) => m.Unit is "U/min" or "1/min" ? "rpm" : m.Unit;

    /// <summary>Two entries for the same thing in different sizes (engine speed as a byte and as a word on some diesels).</summary>
    private static bool SameValue(MeasurementDef a, MeasurementDef b) => a.Unit == b.Unit && a.Comment == b.Comment;
}
