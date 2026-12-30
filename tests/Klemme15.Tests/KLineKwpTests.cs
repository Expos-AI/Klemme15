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
using Klemme15.Protocols.Framing;
using Klemme15.Protocols.Simulation;
using Xunit;

namespace Klemme15.Tests;

/// <summary>
/// The E46's later engine computer (MS45) and brake computer (MK60) speak KWP2000 on the DS2 line and don't answer DS2
/// (issue #52). The answers here are what those modules sent on a real E46, as published by open-source projects
/// (dader34/BMWeb and estridell/felkod on GitHub).
/// </summary>
public class KLineKwpTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
    private static EcuDefinition Module(string id) => Db.Vehicles.SelectMany(v => v.Modules).First(m => m.Id == id);

    private static VirtualEcu Ms45(bool obd = true) => new()
    {
        Address = 0x12, IsEngine = true, AnswersObd = obd, KwpOnKLine = true, Ident = "7561382 MS45", ObdCodes = [0x0171],
        KwpReplies = { ["1A80"] = "5A800000075613820000001131432005012704000D91FFFFFF020301FFFFFF", ["1802FFFF"] = "5802299AE827C341" },
    };

    private static VirtualEcu Mk60() => new()
    {
        Address = 0x29, KwpOnKLine = true, Ident = "6765452 MK60",
        KwpReplies = { ["1A80"] = "5A800000067654520112000600062004072124000000000070000000000000", ["1802FFFF"] = "58035E15205E14E05E19E0" },
    };

    private static NativeBackend Connect(params VirtualEcu[] ecus) =>
        new(new VirtualCar("test", ecus), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });

    [Theory]
    [InlineData("B829F1021A80F8")]
    [InlineData("B829F1041802FFFF7E")]
    [InlineData("B8F1291158055E19A05E14A05E1FA05E16205DF5A0A0")]   // five faults
    [InlineData("B8F1121F5A800000075613820000001131432005012704000D91FFFFFF020301FFFFFFA6")]
    [InlineData("B8F1291F5A80000006765452011200060006200407212400000000007000000000000096")]
    [InlineData("B8F1290258003A")]                                 // none, after clearing
    [InlineData("B8F112085802299AE827C341F7")]
    public void The_frames_match_real_ones_byte_for_byte(string hex)
    {
        var real = Convert.FromHexString(hex);
        var i = 0;
        var data = KwpStarFrame.Find(real, real[2], real[1], ref i);
        Assert.NotNull(data);
        Assert.Equal(real.Length, i);
        Assert.Equal(real, KwpStarFrame.Build(real[1], real[2], data));
        // One wrong bit anywhere and it isn't taken for an answer.
        for (var b = 0; b < real.Length; b++)
        {
            var damaged = (byte[])real.Clone();
            damaged[b] ^= 0x10;
            i = 0;
            Assert.Null(KwpStarFrame.Find(damaged, real[2], real[1], ref i));
        }
    }

    [Fact]
    public async Task The_MS45_gives_its_part_number_and_its_own_faults_next_to_the_standard_codes()
    {
        await using var backend = Connect(Ms45());
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        var identity = await backend.IdentifyAsync(dme);
        Assert.Equal("7561382", identity!.PartNumber);
        Assert.Equal("2005-01-27", identity.ProductionDate);
        var faults = await backend.ReadFaultsAsync(dme);
        Assert.Equal(["299A", "27C3", "P0171"], faults.Select(f => f.Code));
        Assert.Equal([FaultState.Present, FaultState.Intermittent], faults.Take(2).Select(f => f.State));
    }

    [Fact]
    public async Task The_MK60_is_found_where_the_older_brake_computer_would_be()
    {
        await using var backend = Connect(Mk60());
        await backend.ConnectAsync();
        var dsc = Module("E46.DSC");
        Assert.Equal("6765452", (await backend.IdentifyAsync(dsc))!.PartNumber);
        Assert.Equal(["5E15", "5E14", "5E19"], (await backend.ReadFaultsAsync(dsc)).Select(f => f.Code));
    }

    [Fact]
    public async Task Faults_are_read_and_cleared_without_a_quick_test_first()
    {
        var car = new VirtualEcu { Address = 0x29, KwpOnKLine = true, Ident = "6765452 MK60", Faults = [(0x5E15, 0x20)] };
        await using var backend = Connect(car);
        await backend.ConnectAsync();
        var dsc = Module("E46.DSC");
        Assert.Single(await backend.ReadFaultsAsync(dsc));
        await backend.ClearFaultsAsync(dsc);
        Assert.Empty(await backend.ReadFaultsAsync(dsc));
    }

    [Fact]
    public async Task A_quick_test_shows_both_and_leaves_the_older_modules_as_they_were()
    {
        await using (var backend = Connect(Ms45(), Mk60(), new VirtualEcu { Address = 0x80, Ident = "6942171 IKE" }))
        {
            await backend.ConnectAsync();
            foreach (var id in new[] { "E46.DME", "E46.DSC", "E46.IKE" }) Assert.NotNull(await backend.IdentifyAsync(Module(id)));
            Assert.Null(await backend.IdentifyAsync(Module("E46.EGS")));
        }
        await using var older = new NativeBackend(VirtualCar.E46_325i(), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await older.ConnectAsync();
        foreach (var id in new[] { "E46.DME", "E46.DSC" })
        {
            var identity = await older.IdentifyAsync(Module(id));
            Assert.False(identity!.Raw.ContainsKey(EcuIdentity.KwpOnKLine));
        }
    }

    [Fact]
    public async Task An_engine_computer_without_standard_codes_still_gives_its_own()
    {
        await using var backend = Connect(Ms45(obd: false));
        await backend.ConnectAsync();
        Assert.Equal(["299A", "27C3"], (await backend.ReadFaultsAsync(Module("E46.DME"))).Select(f => f.Code));
    }

    [Fact]
    public async Task A_refusal_is_reported_and_never_shown_as_no_faults()
    {
        await using var backend = Connect(new VirtualEcu { Address = 0x29, KwpOnKLine = true, Ident = "6765452 MK60", KwpReplies = { ["1802FFFF"] = "7F1811" } });
        await backend.ConnectAsync();
        await Assert.ThrowsAsync<DiagnosticException>(() => backend.ReadFaultsAsync(Module("E46.DSC")));
    }

    /// <summary>Notes the order in which the scanner asks, and lets the engine answer only after the OBD-II wake-up.</summary>
    private sealed class Order : IDiagnosticBackend
    {
        public List<string> Asked { get; } = [];
        public string Name => "order";
        public BackendCapabilities Capabilities => BackendCapabilities.Identify | BackendCapabilities.ReadVin;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) { Asked.Add("VIN"); return Task.FromResult<string?>(null); }
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default)
        {
            Asked.Add(ecu.Id);
            return Task.FromResult(ecu.IsEngine && !Asked.Contains("VIN") ? null : new EcuIdentity());
        }
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Fault>>([]);
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) => [];
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LiveValue>>([]);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_engine_is_asked_before_the_OBD_wake_up_and_once_more_after_it()
    {
        var order = new Order();
        var scan = await new VehicleScanner(order).ScanAsync([Module("E46.DME"), Module("E46.IKE")], "E46");
        Assert.Equal(["E46.DME", "E46.IKE", "VIN", "E46.DME"], order.Asked);
        Assert.Equal(2, scan.RespondingEcus);
    }

    [Fact]
    public async Task An_engine_computer_that_only_speaks_OBD_is_still_found()
    {
        await using var backend = Connect(new VirtualEcu { Address = 0x12, IsEngine = true, AnswersObd = true, KwpOnKLine = true, Ident = "x", ObdCodes = [0x0171], KwpReplies = { ["1A80"] = "" } });
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        Assert.Null(await backend.IdentifyAsync(dme));
        await backend.ReadVinAsync();
        Assert.Equal("OBD-II", (await backend.IdentifyAsync(dme))!.Variant);
        Assert.Equal(["P0171"], (await backend.ReadFaultsAsync(dme)).Select(f => f.Code));
    }

    private sealed class Texts(params string[] variants) : IOfficialFaultSource
    {
        public string Name => "test";
        public bool HasVariant(string variant) => variants.Contains(variant);
        public OfficialEntry? Lookup(string variant, int code) => null;
        public IReadOnlyCollection<string> EnginesOf(string variant) => variant is "ms430ds0" or "ms450ds0" ? ["M54"] : ["N46"];
        public IReadOnlyCollection<string> PartNumbersOf(string variant) => [];
        public IReadOnlyCollection<int> IndexesOf(string variant) => variant == "mev9n46" ? [0x11] : [1];
    }

    [Fact]
    public async Task An_MS45_is_never_taken_for_an_MS43_or_a_four_cylinder_computer()
    {
        await using var backend = Connect(Ms45());
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        var identity = await backend.IdentifyAsync(dme);
        // Its variant index is 11, which on the E90 family means an MEV9.
        var (candidates, _) = OfficialLookup.Candidates([new Texts("ms430ds0", "ms450ds0", "mev9n46")], dme, identity, "M54");
        Assert.Equal(["ms450ds0"], candidates);
        // Klemme15's own meanings are for the MS42, MS43 and MSS54, so none is shown.
        foreach (var f in await backend.ReadFaultsAsync(dme))
            if (f.Source == FaultSource.Bmw) Assert.NotEqual("community", Db.Describe(f, dme, identity, "M54").DescriptionOrigin);
    }
}
