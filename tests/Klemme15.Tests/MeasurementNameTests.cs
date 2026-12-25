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
using Klemme15.Core;
using Klemme15.Data;
using Klemme15.Protocols;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Issue #50: on an MSD80 the exhaust VANOS target was read from the intake camshaft, and a good VANOS was called faulty.</summary>
public class MeasurementNameTests
{
    private static MeasurementDef Cam(ushort id, string name, string? comment, double mul = -0.375, double add = -40) =>
        new(id, name, comment, "°CRK", "unsigned char", false, mul, 1, add);

    [Theory]
    [InlineData("STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Einlass Sollwert", true)]
    [InlineData("STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Auslass Sollwert", false)]
    [InlineData("STAT_NW_AUSLASS_SOLL_WERT", "gespeicherter Nockenwellensollwinkel Auslaß", false)]
    [InlineData("STAT_NW_EINLASSSPREIZUNG_WERT", "Istwert Auslassspreizung", true)]
    [InlineData("STAT_NW_AUSLASS_SOLL_WERT", "Einlass und Auslass", false)]
    [InlineData("STAT_NW_AUSLASS_SOLL_WERT", null, false)]
    [InlineData("STAT_UBATT_WERT", "Batteriespannung", false)]
    public void Spots_a_name_that_belongs_to_the_other_camshaft(string name, string? comment, bool wrong) =>
        Assert.Equal(wrong, MeasurementNames.NamesOtherCamshaft(name, comment));

    [Fact]
    public void A_wrongly_named_entry_gets_a_neutral_name_and_stays_in_the_list()
    {
        var table = MeasurementNames.Repair([
            Cam(0x581B, "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Einlass Sollwert", 0.375, 60),
            Cam(0x5A94, "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Auslass Sollwert")]);
        Assert.Equal(["STAT_0x581B_WERT", "STAT_NW_AUSLASS_SOLL_WERT"], table.Select(m => m.Result));
        Assert.Equal(0x5A94, table[1].Id);
    }

    [Fact]
    public void A_name_with_no_better_entry_is_left_alone() =>
        Assert.Equal("STAT_NW_AUSLASS_SOLL_WERT", MeasurementNames.Repair([Cam(0x581B, "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Einlass Sollwert")]).Single().Result);

    [Theory]
    [InlineData("KOMMENTAR")]
    [InlineData("INFO")]
    public void With_BMW_files_the_argument_comes_from_the_right_entry(string column)
    {
        Dictionary<string, string> Row(string arg, string name, string comment) => new() { ["ARG"] = arg, ["RESULTNAME"] = name, [column] = comment };
        var args = MeasurementNames.Arguments([
            Row("IN", "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Einlass Sollwert"),
            Row("EX", "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Auslass Sollwert"),
            Row("-", "STAT_OHNE_WERT", "x"),
            Row("ONLY", "STAT_NW_EINLASS_X_WERT", "Auslass")]);
        Assert.Equal("EX", args["stat_nw_auslass_soll_wert"].Arg);
        Assert.Equal("ONLY", args["STAT_NW_EINLASS_X_WERT"].Arg);
        Assert.False(args.ContainsKey("STAT_OHNE_WERT"));
    }

    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast };

    /// <summary>Answers each record with one byte per value, by id.</summary>
    private sealed class Module(Dictionary<ushort, byte> values) : IRawRequests
    {
        private readonly List<ushort> _record = [];
        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] r, CancellationToken ct = default)
        {
            if (r[0] == 0x21) return Task.FromResult<byte[]?>([0x61, 0xF0, .. _record.Select(id => values[id])]);
            _record.Clear();
            for (var i = 2; i + 5 < r.Length; i += 6) _record.Add((ushort)(r[i + 3] << 8 | r[i + 4]));
            return Task.FromResult<byte[]?>([0x6C, 0xF0]);
        }
    }

    [Fact]
    public async Task The_reported_MSD80_reads_the_exhaust_target_from_the_exhaust_camshaft()
    {
        var dir = Directory.CreateTempSubdirectory("k15-names-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "tables"));
            string Entry(string id, string name, string comment, string mul, string add) =>
                $$"""{"id":"{{id}}","result":"{{name}}","comment":"{{comment}}","unit":"°CRK","type":"unsigned char","lh":false,"mul":{{mul}},"div":1,"add":{{add}}}""";
            File.WriteAllText(Path.Combine(dir, "tables", "msd80.json"), "{\"measurements\":[" + string.Join(',',
                Entry("0x4509", "STAT_NW_AUSLASSSPREIZUNG_WERT", "Istwert Auslassspreizung", "-0.375", "-40"),
                Entry("0x581B", "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Einlass Sollwert", "0.375", "60"),
                Entry("0x5A94", "STAT_NW_AUSLASS_SOLL_WERT", "Nockenwelle Auslass Sollwert", "-0.375", "-40")) + "]}");
            // The raw bytes behind the reported angles: actual -121.375, intake target 126, exhaust target -127.375.
            var module = new Module(new() { [0x4509] = 217, [0x581B] = 176, [0x5A94] = 233 });
            var values = await new NativeReadings(module, new MeasurementTables(dir), _ => "msd80")
                .ReadMeasurementsAsync(Dme, [.. EngineSignals.BmwNames["vanos_ex_target"], .. EngineSignals.BmwNames["vanos_ex_actual"]]);
            Assert.Equal(-127.375, values["STAT_NW_AUSLASS_SOLL_WERT"]);
            Assert.Equal(-121.375, values["STAT_NW_AUSLASSSPREIZUNG_WERT"]);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Angles_no_VANOS_can_reach_never_blame_a_part()
    {
        var finding = GuidedAnalysis.Vanos("Exhaust", [(126, -121.375), (126, -121), (125.6, -121.4)]);
        Assert.Equal(TestSeverity.Unknown, finding.Severity);
        Assert.Contains("don't fit together", finding.Title);
        Assert.DoesNotContain("solenoid", finding.Explanation);
        // A VANOS stuck at one end of its travel is still a fault.
        Assert.Equal(TestSeverity.Problem, GuidedAnalysis.Vanos("Intake", [(60, 125), (62, 125), (61, 125)]).Severity);
    }

    private sealed class Mixed : ISignalSource
    {
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double>
            {
                ["rpm"] = 700, ["coolant"] = 90, ["vanos_in_target"] = 120, ["vanos_in_actual"] = 119.25, ["vanos_ex_target"] = 126, ["vanos_ex_actual"] = -121.375,
            });
    }

    [Fact]
    public async Task The_test_still_judges_the_camshaft_whose_readings_fit()
    {
        var report = await GuidedTests.VanosAsync(new Mixed(), null, CancellationToken.None, 1e6);
        Assert.Equal([TestSeverity.Ok, TestSeverity.Unknown], report.Findings.Select(f => f.Severity));
        Assert.Equal(0.75, Assert.Single(report.Values).Value);
    }
}
