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
using Xunit;

namespace Klemme15.Tests;

public class ClearCheckTests
{
    private static Fault F(string code, bool info = false) => new() { EcuId = "E46.MRS", Code = code, Source = FaultSource.Bmw, IsInfo = info };

    [Fact]
    public void A_fault_that_comes_straight_back_after_clearing_is_active_now()
    {
        var after = ClearCheck.Mark([F("11"), F("1A"), F("7F", info: true)], ["11", "12", "1A", "7F"]);

        Assert.All(after.Where(f => f.Code is "11" or "1A"), f =>
        {
            Assert.Equal(FaultState.Present, f.State);
            Assert.True(f.Details.ContainsKey(ClearCheck.CameBack));
        });
        // A background entry isn't a fault that's active, and one that wasn't there before isn't "back".
        Assert.Equal(FaultState.Unknown, after.Single(f => f.Code == "7F").State);
        Assert.Equal(FaultState.Unknown, ClearCheck.Mark([F("30")], ["11"]).Single().State);
    }

    [Fact]
    public void Clear_all_marks_faults_only_on_the_module_they_were_on()
    {
        var ecu = new EcuDefinition { Id = "E46.GM5", Name = "Body module", Address = 0x00, Protocol = BusProtocol.Ds2 };
        var other = new EcuDefinition { Id = "E46.MRS", Name = "Airbag", Address = 0xA4, Protocol = BusProtocol.Ds2 };
        var scan = new VehicleScanResult
        {
            Started = DateTimeOffset.Now, Backend = "test",
            Ecus =
            [
                new EcuScanResult { Ecu = ecu, Status = EcuScanStatus.Faults, Faults = [new Fault { EcuId = ecu.Id, Code = "30", Source = FaultSource.Bmw }] },
                new EcuScanResult { Ecu = other, Status = EcuScanStatus.Faults, Faults = [new Fault { EcuId = other.Id, Code = "30", Source = FaultSource.Bmw }] },
            ],
        };

        var marked = ClearCheck.Mark(scan, new HashSet<(string, string)> { ("E46.GM5", "30") });

        Assert.Equal(FaultState.Present, marked.Ecus[0].Faults[0].State);
        Assert.Equal(FaultState.Unknown, marked.Ecus[1].Faults[0].State);
    }

    [Fact]
    public void Every_normal_value_names_its_condition_and_a_source()
    {
        var all = new[] { "obd:0C", "obd:05", "obd:5C", "obd:0E", "obd:42", "obd:0F", "ds2:rpm", "ds2:coolant", "ds2:oil", "ds2:coolant-out", "ds2:timing", "ds2:voltage", "ds2:iat" }
            .SelectMany(s => new[] { null, "M52TU", "N52", "M54" }.SelectMany(e => NormalValues.For(new LiveParameter { Id = s, Name = s, Source = s }, e)));
        Assert.All(all, n =>
        {
            Assert.True(n.High is null || n.Low <= n.High);
            Assert.False(string.IsNullOrWhiteSpace(n.When));
            Assert.StartsWith("https://", n.Source);
        });
    }

    [Fact]
    public void Jakobs_M52TU_gets_the_sourced_coolant_and_battery_ranges_and_nothing_made_up()
    {
        LiveParameter P(string source) => new() { Id = source, Name = source, Source = source };

        var coolant = Assert.Single(NormalValues.For(P("ds2:coolant"), "M52TU"));
        Assert.Equal((103, 113), (coolant.Low, coolant.High));
        Assert.Equal(12.45, Assert.Single(NormalValues.For(P("ds2:voltage"), "M52TU")).Low);
        // No published BMW figure for these, so no range.
        Assert.Empty(NormalValues.For(P("ds2:rpm"), "M52TU"));
        Assert.Empty(NormalValues.For(P("ds2:timing"), "M52TU"));
        Assert.Empty(NormalValues.For(P("ds2:oil"), "M52TU"));
        // The M52TU's coolant range isn't another engine's.
        Assert.Empty(NormalValues.For(P("obd:05"), "N54"));
        Assert.Equal((80, 112), Range("N52"));
        Assert.Equal((90, 108), Range("N55"));
        Assert.Equal((103, 113), Range("M54"));   // the MS43 has the same heated thermostat

        (double, double?) Range(string engine) { var v = Assert.Single(NormalValues.For(P("obd:05"), engine)); return (v.Low, v.High); }
    }
}
