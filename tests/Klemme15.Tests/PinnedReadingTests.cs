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
using Klemme15.Data;
using Klemme15.Protocols;
using Klemme15.Protocols.Simulation;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Values owners add to the Live data page from a module's readings, and the search that finds them.</summary>
public class PinnedReadingTests
{
    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast };
    private static readonly EcuDefinition Dsc = new() { Id = "E9x.DSC", Name = "Stability control (DSC)", Address = 0x29, Protocol = BusProtocol.BmwFast };

    private static LiveParameter P(string source, string name = "x") => new() { Id = source, Name = name, Source = source };

    [Theory]
    [InlineData("native:E9x.DME/STAT_A_WERT", "E9x.DME", "STAT_A_WERT", "STAT_A_WERT")]
    [InlineData("demo:E9x.DME/STATUS_VANOS/STAT_VANOS_EINLASS_WERT", "E9x.DME", "STATUS_VANOS", "STAT_VANOS_EINLASS_WERT")]
    public void Sources_are_parsed(string source, string ecu, string job, string result) =>
        Assert.Equal(new PinnedSource(ecu, job, result), PinnedReadings.Parse(source));

    [Theory]
    [InlineData("obd:0C")]
    [InlineData("ediabas:D_MOTOR/STATUS_X/STAT_X_WERT")]
    [InlineData("native:E9x.DME")]
    [InlineData("native:E9x.DME//")]
    public void Other_sources_are_left_to_the_backend(string source)
    {
        Assert.Null(PinnedReadings.Parse(source));
        if (!source.StartsWith("native:", StringComparison.Ordinal)) Assert.False(PinnedReadings.IsReadingSource(source));
    }

    [Fact]
    public async Task Demo_values_are_read_by_name_from_their_reading()
    {
        var readings = new DemoReadings(null);
        var intake = P(readings.PinSource(Dme, "STATUS_VANOS", "STAT_VANOS_EINLASS_WERT"));
        var exhaust = P(readings.PinSource(Dme, "STATUS_VANOS", "STAT_VANOS_AUSLASS_WERT"));
        var values = await PinnedReadings.ReadAsync(readings, [Dme, Dsc], [intake, exhaust]);
        Assert.InRange(values.Single(v => v.Parameter == intake).Value!.Value, 85, 100);
        Assert.InRange(values.Single(v => v.Parameter == exhaust).Value!.Value, -95, -80);
    }

    [Fact]
    public async Task A_module_the_car_lacks_gets_a_note_not_a_crash()
    {
        var p = P("demo:E9x.EGS/STATUS_X/STAT_X_WERT");
        var value = Assert.Single(await PinnedReadings.ReadAsync(new DemoReadings(null), [Dme], [p]));
        Assert.Null(value.Value);
        Assert.Contains("module", value.Text);
    }

    [Fact]
    public async Task A_value_the_module_doesnt_report_gets_a_note()
    {
        var p = P("demo:E9x.DME/STATUS_NOT_THERE/STAT_NOT_THERE_WERT");
        var value = Assert.Single(await PinnedReadings.ReadAsync(new DemoReadings(null), [Dme], [p]));
        Assert.Null(value.Value);
        Assert.Equal("not reported by this module", value.Text);
    }

    private sealed class Tables : IMeasurementTables
    {
        public bool Has(string variant) => true;
        public IReadOnlyList<MeasurementDef> MeasurementsOf(string variant) =>
        [
            new(0x4200, "STAT_A_WERT", "a", "°C", "unsigned char", false, 0.75, 1, -48),
            new(0x5A85, "STAT_B_WERT", "b", "rpm", "unsigned integer", false, 1, 1, 0),
        ];
    }

    /// <summary>A module that answers a measurement record ($2C F0, then $21 F0) with fixed bytes.</summary>
    private sealed class Module(Dictionary<ushort, byte[]> values) : IRawRequests
    {
        private readonly List<ushort> _defined = [];
        public int Requests { get; private set; }

        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] r, CancellationToken ct = default)
        {
            Requests++;
            byte[]? reply = r[0] switch
            {
                0x2C when r.Length == 3 => Clear(),
                0x2C => Define(r),
                0x21 => [0x61, 0xF0, .. _defined.SelectMany(id => values[id])],
                _ => [0x7F, r[0], 0x11],
            };
            return Task.FromResult(reply);
        }

        private byte[] Clear() { _defined.Clear(); return [0x6C, 0xF0]; }

        private byte[] Define(byte[] r)
        {
            for (var i = 2; i + 5 < r.Length; i += 6) _defined.Add((ushort)(r[i + 3] << 8 | r[i + 4]));
            return [0x6C, 0xF0];
        }
    }

    [Fact]
    public async Task Added_values_without_bmw_files_are_read_together_in_one_record()
    {
        var module = new Module(new() { [0x4200] = [0x50], [0x5A85] = [0x02, 0xEE] });
        var readings = new NativeReadings(module, new Tables(), _ => "msv70");
        var a = P(readings.PinSource(Dme, "STAT_A_WERT", "STAT_A_WERT"));
        var b = P(readings.PinSource(Dme, "STAT_B_WERT", "STAT_B_WERT"));
        var values = await PinnedReadings.ReadAsync(readings, [Dme], [a, b]);
        Assert.Equal(12.0, values.Single(v => v.Parameter == a).Value);
        Assert.Equal(750.0, values.Single(v => v.Parameter == b).Value);
        Assert.Equal(3, module.Requests);   // clear, define both, read once
    }

    // Made-up readings in BMW's naming style; the search goes by the English title, the group and BMW's own words.
    private static readonly ModuleReading[] Engine =
    [
        new("STAT_KLOPF_TEST_WERT", null),
        new("STAT_NW_EINLASSSPREIZUNG_SOLL_WERT", null),
        new("STAT_ZUENDWINKEL_TEST_WERT", null),
        new("STAT_UBATT_TEST_WERT", null),
    ];

    [Fact]
    public void Knock_finds_the_knock_values()
    {
        var found = ValueFinder.Find(Engine, "knock");
        Assert.Contains(found, f => f.Reading.Job == "STAT_KLOPF_TEST_WERT");
        Assert.DoesNotContain(found, f => f.Reading.Job == "STAT_UBATT_TEST_WERT");
    }

    [Fact]
    public void Vanos_finds_the_camshaft_values() =>
        Assert.Equal("STAT_NW_EINLASSSPREIZUNG_SOLL_WERT", Assert.Single(ValueFinder.Find(Engine, "vanos")).Reading.Job);

    [Fact]
    public void Bmw_names_work_too_and_every_word_must_match()
    {
        Assert.Single(ValueFinder.Find(Engine, "einlassspreizung"));
        Assert.Empty(ValueFinder.Find(Engine, "vanos battery"));
        Assert.Empty(ValueFinder.Find(Engine, "  "));
    }
}
