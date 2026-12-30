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
using System.Text;

namespace Klemme15.Core;

/// <summary>
/// "Tell us how it went": the test report form on GitHub with what Klemme15 already knows filled in. Only which modules
/// answered, how many faults each has, the engine computer's part number and the verdicts of finished tests go in: no VIN,
/// no fault codes, no mileage. The owner sees it all in the form and sends it themselves. Always in English, like the form.
/// </summary>
public static class CarReport
{
    /// <summary>GitHub refuses very long addresses, so the module list is cut before that.</summary>
    private const int MaxSummary = 1800;

    public static string Url(VehicleScanResult scan, string car, string version, string computer, bool ediabas, IEnumerable<SnapshotTest> tests) =>
        "https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml" +
        "&title=" + Uri.EscapeDataString("Test: " + car) +
        "&car=" + Uri.EscapeDataString(car) +
        "&version=" + Uri.EscapeDataString(version) +
        "&cable=" + Uri.EscapeDataString($"{computer}, EDIABAS mode {(ediabas ? "on" : "off")}, cable: ") +
        "&saw=" + Uri.EscapeDataString(Summary(scan, tests));

    public static string Summary(VehicleScanResult scan, IEnumerable<SnapshotTest> tests)
    {
        var answered = scan.Ecus.Where(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults).ToList();
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{answered.Count} of {scan.Ecus.Count} modules answered in {scan.Elapsed.TotalSeconds:0} s.\n");
        if (answered.Count > 0) sb.Append("Answered: ").AppendJoin(", ", answered.Select(e => e.Ecu.Name)).Append('\n');
        if (answered.Where(e => e.Faults.Count > 0).ToList() is { Count: > 0 } faults)
            sb.Append("Entries stored: ").AppendJoin(", ", faults.Select(e => $"{e.Ecu.Name} {e.Faults.Count}")).Append('\n');
        if (answered.Where(e => e.FaultsUnread).ToList() is { Count: > 0 } unread)
            sb.Append("Fault memory not readable: ").AppendJoin(", ", unread.Select(e => e.Ecu.Name)).Append('\n');
        if (answered.FirstOrDefault(e => e.Ecu.IsEngine)?.Identity is { } engine)
        {
            var known = string.Join(", ", new[] { engine.Variant, engine.PartNumber is { Length: > 0 } p ? $"part {p}" : null }.Where(s => !string.IsNullOrEmpty(s)));
            if (known.Length > 0) sb.Append("Engine computer: ").Append(known).Append('\n');
        }
        foreach (var t in tests.GroupBy(t => t.TestId).Select(g => g.Last()))
            sb.Append("Guided test ").Append(t.TestId).Append(": ").Append(t.Report.Verdict).Append('\n');
        var text = sb.ToString().TrimEnd();
        return text.Length <= MaxSummary ? text : text[..MaxSummary] + "...";
    }
}
