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
using Klemme15.Protocols;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Readings that are in the wrong unit, belong to another part or can't be real must never end up blaming a part.</summary>
public class ReadingSanityTests
{
    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast };

    private sealed class Table(params MeasurementDef[] entries) : IMeasurementTables
    {
        public bool Has(string variant) => true;
        public IReadOnlyList<MeasurementDef> MeasurementsOf(string variant) => entries;
    }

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

    private static MeasurementDef Def(ushort id, string name, string? comment, string? unit, double mul = 1, double add = 0) =>
        new(id, name, comment, unit, "unsigned char", false, mul, 1, add);

    [Theory]
    [InlineData("%", 1.2, 1.2)]
    [InlineData("%", 0.6, 0.6)]
    [InlineData("%", -14, -14)]
    [InlineData(null, 1.2, 20)]
    [InlineData("-", 0.94, -6)]
    public void A_fuel_trim_is_converted_by_its_unit_not_by_its_size(string? unit, double read, double percent)
    {
        Assert.Equal(percent, MeasurementNames.InPercent("STAT_ADAPTION_MULTIPLIKATIV_BANK1_WERT", unit, read), 6);
        Assert.Equal(percent, MeasurementNames.InPercent("STAT_LAMBDA_ADAPTION_MULTIPLIKATIV_GRUPPE1_WERT", unit, read), 6);
        Assert.Equal(read, MeasurementNames.InPercent("STAT_UBATT_WERT", unit, read));
    }

    [Fact]
    public async Task A_trim_already_in_percent_stays_as_it_is_when_read_from_the_car()
    {
        var table = new Table(Def(0x5A81, "STAT_INTEGRATOR_BANK1_WERT", "Integrator Bank 1", "%", 0.1), Def(0x5A85, "STAT_ADAPTION_MULTIPLIKATIV_BANK1_WERT", null, null, 0.01));
        var read = await new NativeReadings(new Module(new() { [0x5A81] = 12, [0x5A85] = 105 }), table, _ => "x")
            .ReadMeasurementsAsync(Dme, ["STAT_INTEGRATOR_BANK1_WERT", "STAT_ADAPTION_MULTIPLIKATIV_BANK1_WERT"]);
        Assert.Equal(1.2, read["STAT_INTEGRATOR_BANK1_WERT"], 6);
        Assert.Equal(5, read["STAT_ADAPTION_MULTIPLIKATIV_BANK1_WERT"], 6);
    }

    [Fact]
    public async Task The_same_number_is_only_a_camshaft_where_BMW_says_so()
    {
        var names = EngineSignals.BmwNames["vanos_ex_target"];
        var msd85 = new Table(Def(0x581D, "STAT_0x581D_WERT", "Wasserpumpe Strom CWP_2_1", "A", 0.2));
        Assert.Empty(await new NativeReadings(new Module(new() { [0x581D] = 40 }), msd85, _ => "x").ReadMeasurementsAsync(Dme, names));
        var mevd17 = new Table(Def(0x581D, "STAT_0x581D_WERT", "Sollwinkel Nockenwelle Auslass schließt", "Grad KW"));
        Assert.Equal(40, (await new NativeReadings(new Module(new() { [0x581D] = 40 }), mevd17, _ => "x").ReadMeasurementsAsync(Dme, names)).Single().Value);

        Dictionary<string, string> Row(string arg, string comment) => new() { ["ARG"] = arg, ["RESULTNAME"] = "STAT_0x581D_WERT", ["INFO"] = comment, ["EINHEIT"] = "A" };
        Assert.Empty(MeasurementNames.Arguments([Row("X", "Wasserpumpe Strom CWP_2_1")]));
        Assert.Single(MeasurementNames.Arguments([Row("X", "Sollwinkel Nockenwelle Auslass schließt")]));
    }

    private sealed class Engine(Dictionary<string, double> values, params string[] doubtful) : ISignalSource
    {
        public IReadOnlyCollection<string> Doubtful => doubtful;
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(values.Where(kv => signals.Contains(kv.Key)).ToDictionary());
    }

    private static Dictionary<string, double> Warm(params (string, double)[] more)
    {
        var v = new Dictionary<string, double> { ["rpm"] = 700, ["coolant"] = 90 };
        foreach (var (k, d) in more) v[k] = d;
        return v;
    }

    private static Dictionary<string, double> V8(int rough) => Warm([.. Enumerable.Range(1, 8).Select(n => ($"rough{n}", n == rough ? 40.0 : 5.0))]);

    [Fact]
    public async Task On_an_MSD85_cylinders_4_and_7_are_named_together()
    {
        Assert.True(MeasurementNames.NamesOtherCylinder("STAT_LAUFUNRUHE_ZYL7_WERT", "Laufunruhe Zylinder 4"));
        Assert.False(MeasurementNames.NamesOtherCylinder("STAT_LAUFUNRUHE_ZYL4_WERT", "[5] Laufunruhe Zylinder 4"));
        Assert.False(MeasurementNames.NamesOtherCylinder("STAT_LAUFUNRUHE_ZYL4_WERT", null));

        var four = await GuidedTests.RunAsync("roughness", new Engine(V8(4), "rough4", "rough7"), null, CancellationToken.None, 1e6);
        var finding = Assert.Single(four.Findings);
        Assert.Contains("Cylinder 4 or 7", finding.Title);
        Assert.Contains("contradicts itself", finding.Explanation);

        var two = Assert.Single((await GuidedTests.RunAsync("roughness", new Engine(V8(2), "rough4", "rough7"), null, CancellationToken.None, 1e6)).Findings);
        Assert.Contains("Cylinder 2 runs", two.Title);
        Assert.DoesNotContain("contradicts", two.Explanation);

        var idle = await GuidedTests.RunAsync("idle-ac", new Engine(V8(7), "rough4", "rough7"), null, CancellationToken.None, 1e6);
        Assert.Contains(idle.Findings, f => f.Title.Contains("Cylinder 4 or 7"));
    }

    [Fact]
    public async Task The_table_itself_marks_those_cylinders()
    {
        var table = new Table(Def(0x5A45, "STAT_LAUFUNRUHE_ZYL4_WERT", "Laufunruhe Zylinder 7", "µs"), Def(0x5A32, "STAT_LAUFUNRUHE_ZYL7_WERT", "Laufunruhe Zylinder 4", "µs"),
            Def(0x5A30, "STAT_LAUFUNRUHE_ZYL1_WERT", "Laufunruhe Zylinder 1", "µs"));
        var reader = new NativeReadings(new Module([]), table, _ => "msd85");
        Assert.Equal(["STAT_LAUFUNRUHE_ZYL4_WERT", "STAT_LAUFUNRUHE_ZYL7_WERT"], reader.DoubtfulNames(Dme).Order());
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_missing_cylinder_doesnt_make_the_others_look_rough()
    {
        // A four-cylinder whose table lists six: 5 and 6 are zero every time.
        var four = Warm(("rough1", 6), ("rough2", 9), ("rough3", 6), ("rough4", 6), ("rough5", 0), ("rough6", 0));
        var report = await GuidedTests.RunAsync("roughness", new Engine(four), null, CancellationToken.None, 1e6);
        Assert.Equal(TestSeverity.Ok, report.Verdict);
        Assert.Equal(4, report.Values.Count);
        // The number stays the cylinder's own when an earlier one doesn't report.
        var gap = Warm(("rough1", 5), ("rough3", 5), ("rough4", 5), ("rough5", 50), ("rough6", 5));
        Assert.Contains("Cylinder 5 runs", (await GuidedTests.RunAsync("roughness", new Engine(gap), null, CancellationToken.None, 1e6)).Findings[0].Title);
    }

    [Theory]
    [InlineData("fuel-trims", "stft1", -100)]
    [InlineData("vanos", "vanos_ex_target", 900)]
    [InlineData("water-pump", "pump_target", 65535)]
    [InlineData("roughness", "coolant", 4000)]
    [InlineData("idle-ac", "idle_target", 60000)]
    public async Task An_impossible_value_is_reported_and_no_part_is_blamed(string test, string signal, double value)
    {
        var values = Warm(("stft1", 2), ("ltft1", 2), ("vanos_ex_target", -120), ("vanos_ex_actual", -120), ("pump_target", 50), ("pump_speed", 50), ("idle_target", 700),
            ("rough1", 5), ("rough2", 5), ("rough3", 5), ("rough4", 5));
        values[signal] = value;
        var finding = Assert.Single((await GuidedTests.RunAsync(test, new Engine(values), null, CancellationToken.None, 1e6)).Findings);
        Assert.Equal(TestSeverity.Unknown, finding.Severity);
        Assert.Equal("The readings can't be right", finding.Title);
        Assert.Contains(value.ToString("0.#", CultureInfo.CurrentCulture), finding.Explanation);
    }

    [Fact]
    public async Task One_glitch_doesnt_spoil_a_test()
    {
        var n = 0;
        var source = new Glitch(() => n++ == 10 ? 40000 : 700);
        var report = await GuidedTests.RunAsync("roughness", source, null, CancellationToken.None, 1e6);
        Assert.Equal(TestSeverity.Ok, report.Verdict);
    }

    private sealed class Glitch(Func<double> rpm) : ISignalSource
    {
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default)
        {
            var v = Warm(("rough1", 5), ("rough2", 5), ("rough3", 5), ("rough4", 5));
            v["rpm"] = rpm();
            return Task.FromResult<IReadOnlyDictionary<string, double>>(v.Where(kv => signals.Contains(kv.Key)).ToDictionary());
        }
    }

    [Fact]
    public void A_pump_can_be_slow_but_not_twice_as_fast_as_asked()
    {
        Assert.Equal(TestSeverity.Unknown, PumpAnalysis.Tracking([.. Enumerable.Repeat((50.0, 200.0), 10)]).Severity);
        Assert.Equal(TestSeverity.Problem, PumpAnalysis.Tracking([.. Enumerable.Repeat((80.0, 2.0), 10)]).Severity);
        // A stopped pump is still called out when speeds are in rpm: that one can cost an engine.
        Assert.Contains("isn't turning", PumpAnalysis.Tracking([.. Enumerable.Repeat((3000.0, 100.0), 10)]).Title);
    }

    [Fact]
    public void Proof_is_only_claimed_for_the_car_it_was_seen_on()
    {
        Assert.StartsWith("Confirmed on a real car with this engine computer (MSV70", GuidedTests.Proof("fuel-trims", "msv70"));
        Assert.Contains("another engine computer", GuidedTests.Proof("fuel-trims", "msd80"));
        Assert.Contains("another engine computer", GuidedTests.Proof("fuel-trims", null));
        Assert.StartsWith("Not confirmed", GuidedTests.Proof("vanos", "msv70"));
        Assert.All(GuidedTests.Confirmed, c => Assert.Contains(GuidedTests.All, t => t.Id == c.Test));
    }
}
