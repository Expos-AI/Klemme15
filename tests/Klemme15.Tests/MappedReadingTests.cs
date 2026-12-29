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
using Xunit;

namespace Klemme15.Tests;

/// <summary>Reading maps that ship with Klemme15, shown next to BMW's own readings, and the recorder that finds new ones.</summary>
public class MappedReadingTests
{
    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast, IsEngine = true };

    private sealed class Module(Func<byte[], byte[]?> answer) : IRawRequests
    {
        public List<string> Sent { get; } = [];
        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default)
        {
            Sent.Add(Convert.ToHexString(request));
            return Task.FromResult(answer(request));
        }
    }

    /// <summary>What the E91 318i of issue #41 answered at the start of a cold start.</summary>
    private static byte[]? Mev9(byte[] r) => Convert.ToHexString(r) switch
    {
        "2155" => [0x61, 0x55, 0x55],
        "2150" => [0x61, 0x50, 0x10, 0xF7],
        "2151" => [0x61, 0x51, 0x6D],
        _ => [0x7F, r[0], 0x12],
    };

    private static readonly IReadOnlyList<ReadingMap> Shipped = VehicleDatabase.Load().ReadingMaps;

    private sealed class Tables : IModuleReadings
    {
        public string? VariantOf(EcuDefinition ecu) => "MEV9N46L";
        public Task<IReadOnlyList<ModuleReading>> ListReadingsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ModuleReading>>([new("STAT_X_WERT", "X")]);
        public Task<IReadOnlyList<ReadingValue>> ReadAsync(EcuDefinition ecu, string job, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ReadingValue>>([new(job, "5", 5, "V", "X")]);
        public string PinSource(EcuDefinition ecu, string job, string result) => $"native:{ecu.Id}/{job}";
    }

    [Fact]
    public async Task ShippedMapsShowTheirValuesWithoutBmwFiles()
    {
        var module = new Module(Mev9);
        var readings = new MappedReadings(module, Shipped, _ => "MEV9N46L", () => null);
        Assert.True(readings.Supports(Dme));
        Assert.False(readings.HasTable(Dme));
        Assert.Equal("MEV9N46L", readings.VariantOf(Dme));

        var list = await readings.ListReadingsAsync(Dme);
        var coolant = list.Single(r => ReadingLabels.JobTitle(r) == "Coolant temperature");
        Assert.Equal("MEV9N46L 21 55 byte 2", coolant.Job);
        Assert.Equal(ReadingLabels.MapGroup, ReadingLabels.GroupOf(coolant));
        Assert.Contains("E91 318i", ReadingLabels.MapNote(coolant.Map));

        var value = Assert.Single(await readings.ReadAsync(Dme, coolant.Job));
        Assert.Equal(15.75, value.Number);
        Assert.Equal("°C", value.Unit);
        Assert.Equal("Coolant temperature", ReadingLabels.ResultLabel(value));
        Assert.Equal("map:E9x.DME/MEV9N46L 21 55 byte 2", readings.PinSource(Dme, coolant.Job, value.Name));

        var all = await readings.ReadManyAsync(Dme, list.Select(r => r.Job).ToList());
        Assert.Equal([15.75, 1085.75, 1090.0], all.Values.Select(v => v[0].Number!.Value).Order());
        Assert.All(module.Sent, s => Assert.StartsWith("21", s));
    }

    [Theory]
    [InlineData(null)]          // not settled: the likeliest version isn't enough
    [InlineData("MEV17N46")]    // another engine computer in the same cars
    public async Task AMapIsNeverUsedOnAnotherVersion(string? settled)
    {
        var module = new Module(Mev9);
        var readings = new MappedReadings(module, Shipped, _ => settled, () => null);
        Assert.False(readings.Supports(Dme));
        Assert.Null(readings.VariantOf(Dme));
        Assert.Empty(await readings.ListReadingsAsync(Dme));

        // A value saved on the live page from the right car isn't read from this one either.
        var pinned = new LiveParameter { Id = "x", Name = "Coolant", Unit = "°C", Source = "map:E9x.DME/MEV9N46L 21 55 byte 2" };
        var live = Assert.Single(await PinnedReadings.ReadAsync(readings, [Dme], [pinned]));
        Assert.Null(live.Value);
        Assert.Empty(module.Sent);
    }

    [Fact]
    public async Task AMappedValueCanBeWatchedLive()
    {
        var readings = new MappedReadings(new Module(Mev9), Shipped, _ => "MEV9N46L", () => null);
        var pinned = new LiveParameter { Id = "x", Name = "Coolant", Unit = "°C", Source = "map:E9x.DME/MEV9N46L 21 55 byte 2" };
        Assert.Equal(15.75, Assert.Single(await PinnedReadings.ReadAsync(readings, [Dme], [pinned])).Value);
    }

    [Fact]
    public async Task MapsAndTablesAreListedTogetherAndEachReadsItsOwn()
    {
        var readings = new MappedReadings(new Module(Mev9), Shipped, _ => "MEV9N46L", () => new Tables());
        Assert.True(readings.HasTable(Dme));
        var list = await readings.ListReadingsAsync(Dme);
        Assert.Contains(list, r => r.Job == "STAT_X_WERT" && r.Map is null);
        var all = await readings.ReadManyAsync(Dme, list.Select(r => r.Job).ToList());
        Assert.Equal(list.Count, all.Count);
        Assert.Equal(5, all["STAT_X_WERT"][0].Number);
        Assert.Equal("native:E9x.DME/STAT_X_WERT", readings.PinSource(Dme, "STAT_X_WERT", "STAT_X_WERT"));
    }

    [Fact]
    public async Task ARefusalOrSilenceIsSaidPlainly()
    {
        var refused = new MappedReadings(new Module(_ => [0x7F, 0x21, 0x12]), Shipped, _ => "MEV9N46L", () => null);
        await Assert.ThrowsAsync<DiagnosticException>(() => refused.ReadAsync(Dme, "MEV9N46L 21 55 byte 2"));
        Assert.Empty(await refused.ReadManyAsync(Dme, ["MEV9N46L 21 55 byte 2"]));
        var silent = new MappedReadings(new Module(_ => null), Shipped, _ => "MEV9N46L", () => null);
        await Assert.ThrowsAsync<DiagnosticException>(() => silent.ReadAsync(Dme, "MEV9N46L 21 55 byte 2"));
    }

    [Fact]
    public void ShippedMapsAreForOneVersionAndTheirNamesAreTranslated()
    {
        Assert.NotEmpty(Shipped);
        var ids = VehicleDatabase.Load().Vehicles.SelectMany(v => v.Modules).Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A map named after a module ("E9x.DME") would be shown on every car of that family.
        Assert.All(Shipped, m => Assert.DoesNotContain(m.Module, ids));
        Assert.All(Shipped.SelectMany(m => m.Fields), f => Assert.Contains(f.Name, ReadingLabels.MapNames));
        var places = Shipped.SelectMany(m => m.Fields.Select(f => ReadingMaps.IdOf(m, f))).ToList();
        Assert.Equal(places.Count, places.Distinct().Count());
    }

    // ---------------------------------------------------------------- recording

    private static Func<CancellationToken, Task<IReadOnlyDictionary<string, double>>> Known(double coolant = 20) =>
        _ => Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double> { ["coolant"] = coolant, ["rpm"] = 700 });

    private static ExploreRun Run(Func<byte[], byte[]?> answer, string? vin = null) =>
        new((r, _) => Task.FromResult(answer(r)), Known(), vin) { Pause = TimeSpan.Zero };

    [Fact]
    public async Task ARecordingFindsWhatAnswersAndSendsOnlyReads()
    {
        var sent = new List<byte[]>();
        var run = Run(r => { sent.Add(r); return Mev9(r); });
        await run.FindAsync();
        Assert.True(run.AskedAll);
        Assert.Equal([0x50, 0x51, 0x55], run.Identifiers);
        using var stop = new CancellationTokenSource();
        await run.RecordAsync(TimeSpan.FromMinutes(1), _ => { if (run.Samples.Count == 3) stop.Cancel(); }, stop.Token);

        Assert.Equal(3, run.Samples.Count);   // stopping keeps what was recorded
        Assert.Null(run.Problem);
        Assert.Equal(0, run.Missing);
        Assert.All(sent, r => Assert.True(r.Length == 2 && r[0] == 0x21));
        var lines = run.ToCsv("Klemme15 1.2.3, E9x 318i").Split('\n', StringSplitOptions.TrimEntries);
        Assert.Equal("# Klemme15 1.2.3, E9x 318i", lines[0]);
        Assert.Equal("seconds,coolant,rpm,21 50,21 51,21 55", lines[1]);
    }

    [Fact]
    public async Task APulledCableKeepsWhatWasRecorded()
    {
        var passes = 0;
        var run = Run(r =>
        {
            if (r[1] == 0x50 && ++passes > 3) throw new DiagnosticException("The cable was unplugged");
            return Mev9(r);
        });
        await run.FindAsync();
        await run.RecordAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(2, run.Samples.Count);
        Assert.Equal("The cable was unplugged", run.Problem);
    }

    [Fact]
    public async Task CrankingTheEngineDoesntEndTheRecording()
    {
        var asked = 0;
        using var stop = new CancellationTokenSource();
        // Silent for a few passes after the first one, as while the starter turns.
        var run = Run(r => ++asked is > 260 and < 280 ? null : Mev9(r));
        await run.FindAsync();
        await run.RecordAsync(TimeSpan.FromMinutes(1), _ => { if (run.Samples.Count == 6) stop.Cancel(); }, stop.Token);
        Assert.Equal(6, run.Samples.Count);
        Assert.Null(run.Problem);
    }

    [Fact]
    public async Task AnAnswerWithTheVinNeverReachesTheFile()
    {
        const string vin = "WBAVB13506PT00001";
        var run = Run(r => r[1] switch
        {
            0x20 => [0x61, 0x20, .. System.Text.Encoding.ASCII.GetBytes(vin)],
            0x21 => [0x61, 0x21, .. System.Text.Encoding.ASCII.GetBytes(vin[^7..])],
            _ => Mev9(r),
        }, vin);
        await run.FindAsync();
        Assert.Equal([0x50, 0x51, 0x55], run.Identifiers);

        Assert.True(ValueExplorer.HoldsVin([0x61, 0x20, .. System.Text.Encoding.ASCII.GetBytes(vin)]));   // without knowing the car's
        Assert.False(ValueExplorer.HoldsVin([0x61, 0x55, 0x55], vin));
        Assert.False(ValueExplorer.HoldsVin(null, vin));
    }

    [Fact]
    public void TheFileSaysWhichCarButNotWhose()
    {
        var identity = new EcuIdentity { PartNumber = "7565300", Raw = new Dictionary<string, string> { ["variantIndex"] = "11", ["vin"] = "WBAVB13506PT00001" } };
        var about = ExploreRun.About("0.1.2", "E9x", "318i", Dme, "MEV9N46L", identity, demo: false);
        Assert.Equal("Klemme15 0.1.2, E9x 318i, E9x.DME, version MEV9N46L, part 7565300, variant index 11", about);
        Assert.StartsWith("DEMO CAR", ExploreRun.About("0.1.2", "E9x", null, Dme, null, null, demo: true));
    }
}
