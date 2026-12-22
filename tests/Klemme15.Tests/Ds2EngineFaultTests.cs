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

/// <summary>DS2 fault records are cut in the right places, and an engine computer's own faults are read next to OBD-II.</summary>
public class Ds2EngineFaultTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));

    private static EcuDefinition Module(string id) => Db.Vehicles.SelectMany(v => v.Modules).First(m => m.Id == id);

    private static async Task<IReadOnlyList<Fault>> Read(string id, string ident, Dictionary<string, string> replies, bool obd = false, bool clear = false)
    {
        var ecu = Module(id);
        var car = new VirtualCar("test", [new VirtualEcu
        {
            Address = ecu.Address, IsEngine = ecu.IsEngine, AnswersObd = obd, Ident = ident,
            Ds2Replies = replies.ToDictionary(r => r.Key, r => Convert.FromHexString(r.Value)),
        }]);
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var faults = await backend.ReadFaultsAsync(ecu);
        if (clear) await backend.ClearFaultsAsync(ecu);
        return faults;
    }

    [Theory]
    [InlineData("100020003000", 3, "10,20,30")]          // the last record ends in a zero of its own
    [InlineData("1001200130010000", 3, "10,20,30")]      // padding behind the last record
    [InlineData("10010220010230010000000000", 3, "10,20,30")]
    [InlineData("1003", 1, "10")]
    [InlineData("0000", 2, "")]
    public void Records_are_cut_in_the_right_places(string data, int count, string codes) =>
        Assert.Equal(codes, string.Join(",", Ds2FaultMemory.Split(Convert.FromHexString(data), count).Select(r => $"{r[0]:X2}")));

    [Fact]
    public async Task The_real_MS42_answer_from_issue_40_is_read_as_one_confirmed_fault()
    {
        var fault = Assert.Single(await Read("E46.DME", "7500255 MS42", new() { ["0400"] = "A00144127D22", ["0401"] = "A0017DA103221915" + "7C817CEB" }));
        Assert.Equal("7D", fault.Code);
        Assert.Equal("7DA1032219157C817CEB", fault.Details["bytes"]);
        Assert.False(fault.Details.ContainsKey("layout"));
    }

    [Fact]
    public async Task An_MS42_with_more_than_eight_faults_gives_them_all()
    {
        static string Record(int code) => $"{code:X2}A1000000000000" + "0000";
        var first = string.Concat(Enumerable.Range(0x21, 8).Select(Record));
        var faults = await Read("E46.DME", "7500255 MS42", new() { ["0400"] = "A00A", ["0401"] = "A00A" + first, ["0409"] = "A00A" + Record(0x31) + Record(0x32) });
        Assert.Equal(["21", "22", "23", "24", "25", "26", "27", "28", "31", "32"], faults.Select(f => f.Code));
    }

    [Fact]
    public async Task The_E39_body_module_keeps_its_first_fault()
    {
        var gm3 = Db.Vehicles.SelectMany(v => v.Modules).First(m => m.Id.StartsWith("E39.", StringComparison.Ordinal) && m.Address == 0x00);
        var faults = await Read(gm3.Id, "8387000 GM3", new() { ["0400"] = "A002", ["0401"] = "A03D094130" });
        Assert.Equal(["3D", "41"], faults.Select(f => f.Code));
        Assert.All(faults, f => Assert.True(f.Details.ContainsKey("layout")));   // not seen on a car yet
    }

    [Fact]
    public async Task An_MS43_that_answers_OBD_gives_its_own_faults_too_and_both_are_cleared()
    {
        var part = Module("E46.DME").VariantParts.First(v => v.Key.StartsWith("ms43", StringComparison.OrdinalIgnoreCase)).Value[0];
        var faults = await Read("E46.DME", $"{part} MS43", new() { ["0400"] = "A001", ["0401"] = "A00127A1032219157C817CEB" }, obd: true, clear: true);
        var own = Assert.Single(faults, f => f.Source == FaultSource.Bmw);
        Assert.Equal("MS430DS0", own.ProvenVariant);
        Assert.Contains("brake light switch", Db.Describe(own, Module("E46.DME"), null).Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_unknown_engine_computer_gets_OBD_codes_only()
    {
        var faults = await Read("E46.DME", "1234567 ???", new() { ["0400"] = "A001", ["0401"] = "A00127A1032219157C817CEB" }, obd: true);
        Assert.DoesNotContain(faults, f => f.Source == FaultSource.Bmw);
    }

    [Fact]
    public void Guides_find_a_fault_written_with_four_digits_in_EDIABAS_mode()
    {
        var ecu = Module("E46.GM5");
        var two = new Fault { EcuId = ecu.Id, Code = "3D", Source = FaultSource.Bmw };
        var guide = Db.Guides.For(two, ecu);
        Assert.NotNull(guide);
        Assert.Equal(guide.Id, Db.Guides.For(two with { Code = "003D" }, ecu)?.Id);
    }
}
