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
using Klemme15.Protocols.Transport;
using Xunit;

namespace Klemme15.Tests;

public class DatabaseTests
{
    [Fact]
    public void BuiltInDatabaseLoadsCleanly()
    {
        var db = VehicleDatabase.Load(overrideFolder: Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));
        Assert.Empty(db.LoadWarnings);
        Assert.NotNull(db.FindVehicle("E46"));
        Assert.NotNull(db.FindVehicle("E9x"));
        Assert.All(db.Vehicles, v => Assert.Contains(v.Modules, m => m.IsEngine));
        Assert.All(db.Vehicles, v => Assert.Equal(v.Modules.Count, v.Modules.Select(m => m.Address).Distinct().Count()));
        Assert.StartsWith("System too lean, bank 1", db.DescribeObd("P0171"));
        Assert.Contains("manufacturer-specific", db.DescribeObd("P1523"));
    }

    [Fact]
    public void UserFolderOverridesBuiltInEntries()
    {
        var folder = Directory.CreateTempSubdirectory("klemme15-db").FullName;
        File.WriteAllText(Path.Combine(folder, "bmw-codes.json"),
            """{ "modules": { "E9x.DME": { "2A82": { "text": "Test description" } } } }""");
        var db = VehicleDatabase.Load(folder);
        Assert.Equal("Test description", db.DescribeBmw("E9x.DME", "2A82"));
        Assert.Null(db.DescribeBmw("E9x.DME", "FFFF"));
    }
}

public class NativeBackendTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));

    private static EcuDefinition Module(string id) => Db.Modules.Single(m => m.Id == id);

    [Fact]
    public async Task E90ScanFindsModulesFaultsAndVin()
    {
        var car = VirtualCar.E90_325i();
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.DCan, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();

        var family = Db.FindVehicle("E9x")!;
        var scan = await new VehicleScanner(backend, Db).ScanAsync(family.Modules, "E90 325i");

        Assert.Equal(VirtualCar.Vin, scan.Vin);
        Assert.Equal(car.Ecus.Count, scan.RespondingEcus);
        Assert.All(scan.Ecus.Where(e => e.Status == EcuScanStatus.NoResponse), e => Assert.DoesNotContain(car.Ecus, v => v.Address == e.Ecu.Address));

        var dme = scan.Ecus.Single(e => e.Ecu.Id == "E9x.DME");
        Assert.Equal("7562350", dme.Identity!.PartNumber);
        Assert.Contains(dme.Faults, f => f.Code == "2A82" && f.State == FaultState.Present && f.Source == FaultSource.Bmw);
        Assert.Contains(dme.Faults, f => f.Code == "2C2E" && f.State == FaultState.Stored);
        var lean = Assert.Single(dme.Faults, f => f.Code == "P0171");
        Assert.StartsWith("System too lean", lean.Description);

        Assert.Equal(6, scan.TotalFaults);
        Assert.Contains("P0171", ReportWriter.ToHtml(scan));
        Assert.Contains("| Engine (DME) | 0x12 | Faults | 4 |", ReportWriter.ToMarkdown(scan));
        Assert.Contains("\"Vin\": \"" + VirtualCar.Vin + "\"", ReportWriter.ToJson(scan));
    }

    [Fact]
    public async Task E90ClearFaultsEmptiesMemory()
    {
        var car = VirtualCar.E90_325i();
        await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.DCan });
        await backend.ConnectAsync();
        var dme = Module("E9x.DME");
        Assert.NotEmpty(await backend.ReadFaultsAsync(dme));
        await backend.ClearFaultsAsync(dme);
        Assert.Empty(await backend.ReadFaultsAsync(dme));
    }

    [Fact]
    public async Task E90LiveDataDecodes()
    {
        await using var backend = new NativeBackend(VirtualCar.E90_325i(), new NativeBackendOptions { Mode = CableMode.DCan });
        await backend.ConnectAsync();
        var dme = Module("E9x.DME");
        var parameters = backend.GetLiveParameters(dme).Where(p => p.Id is "rpm" or "coolant" or "voltage").ToList();
        var values = await backend.ReadLiveAsync(dme, parameters);
        Assert.InRange(values.Single(v => v.Parameter.Id == "rpm").Value!.Value, 600, 2500);
        Assert.InRange(values.Single(v => v.Parameter.Id == "coolant").Value!.Value, 20, 95);
        Assert.Equal(14.1, values.Single(v => v.Parameter.Id == "voltage").Value);
        Assert.Empty(backend.GetLiveParameters(Module("E9x.KOMBI")));
    }

    [Fact]
    public async Task E46UsesDs2ForIdentAndObdForEngineFaults()
    {
        var car = VirtualCar.E46_325i();
        var log = new TrafficLog();
        await using var backend = new NativeBackend(new LoggingTransport(car, log), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();

        var dme = Module("E46.DME");
        var ident = await backend.IdentifyAsync(dme);
        Assert.Equal("7519308", ident!.PartNumber);
        Assert.Null(await backend.IdentifyAsync(Module("E46.MRS")));   // not fitted in the virtual car

        var faults = await backend.ReadFaultsAsync(dme);
        Assert.Equal(["P0171", "P0174", "P0411"], faults.Select(f => f.Code).Order().ToArray());
        Assert.Equal(VirtualCar.Vin, await backend.ReadVinAsync());

        var rpm = (await backend.ReadLiveAsync(dme, [Obd2.AllParameters.Single(p => p.Id == "rpm")])).Single();
        Assert.NotNull(rpm.Value);

        // Switching back to DS2 after OBD must still work.
        Assert.NotNull(await backend.IdentifyAsync(Module("E46.IKE")));
        Assert.Contains(log.Snapshot(), e => e.Note?.Contains("9600") == true);
        Assert.Contains(log.Snapshot(), e => e.Note?.Contains("10400") == true);
    }

    [Fact]
    public async Task OnlyValuesTheEngineComputerSupportsAreAskedFor()
    {
        await using var backend = new NativeBackend(VirtualCar.E46_325i(), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var dme = Module("E46.DME");
        var wanted = Obd2.AllParameters.Where(p => p.Id is "rpm" or "voltage" or "oiltemp").ToList();
        var values = await backend.ReadLiveAsync(dme, wanted);
        Assert.NotNull(values.Single(v => v.Parameter.Id == "rpm").Value);
        Assert.Equal(14.1, values.Single(v => v.Parameter.Id == "voltage").Value);
        // Oil temperature (PID 5C) isn't in this engine computer's "supported PIDs" list: not asked, and said so.
        var oil = values.Single(v => v.Parameter.Id == "oiltemp");
        Assert.Null(oil.Value);
        Assert.Equal("not reported by this engine computer", oil.Text);
    }

    [Fact]
    public async Task E46ScanReportsDs2FaultLimitationAsNote()
    {
        await using var backend = new NativeBackend(VirtualCar.E46_325i(), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var scan = await new VehicleScanner(backend, Db).ScanAsync(Db.FindVehicle("E46")!.Modules, "E46 325i");
        Assert.Equal(6, scan.RespondingEcus);
        // The cluster, body module and light module take the paged request: read, no faults stored.
        var ike = scan.Ecus.Single(e => e.Ecu.Id == "E46.IKE");
        Assert.Equal(EcuScanStatus.Ok, ike.Status);
        Assert.False(ike.FaultsUnread);
        Assert.Equal(EcuScanStatus.Faults, scan.Ecus.Single(e => e.Ecu.Id == "E46.DME").Status);

        // Issue #40: an answering module whose faults weren't read must never read as "no faults".
        var dsc = scan.Ecus.Single(e => e.Ecu.Id == "E46.DSC");
        Assert.Equal(EcuScanStatus.Ok, dsc.Status);
        Assert.True(dsc.FaultsUnread);
        Assert.Contains("EDIABAS", dsc.Note);
        Assert.False(scan.Ecus.Single(e => e.Ecu.Id == "E46.DME").FaultsUnread);
        Assert.Equal(2, scan.UnreadEcus);
        Assert.Contains("couldn't be read", scan.UnreadNote);
        var report = ReportWriter.ToMarkdown(scan);
        Assert.Contains("Answered, faults not read", report);
        Assert.Contains("A warning light for one of them can still mean a stored fault", report);
        Assert.Contains("A warning light for one of them can still mean a stored fault", ReportWriter.ToForumPost(scan));
        Assert.Contains("faults not read", ReportWriter.ToHtml(scan));
    }

    [Fact]
    public void A_scan_where_every_module_was_read_has_no_unread_note()
    {
        var scan = new VehicleScanResult
        {
            Started = DateTimeOffset.UnixEpoch, Backend = "demo",
            Ecus = [new EcuScanResult { Ecu = Db.FindVehicle("E9x")!.Modules[0], Status = EcuScanStatus.Ok }],
        };
        Assert.Equal(0, scan.UnreadEcus);
        Assert.Null(scan.UnreadNote);
    }

    [Fact]
    public async Task IgnitionOffGivesClearError()
    {
        var car = VirtualCar.E90_325i();
        car.IgnitionOn = false;
        await using var backend = new NativeBackend(car, new NativeBackendOptions { RequireIgnition = true });
        var e = await Assert.ThrowsAsync<DiagnosticException>(() => backend.ConnectAsync());
        Assert.Contains("Ignition", e.Message);
    }

    [Fact]
    public async Task ScanCanBeCancelled()
    {
        await using var backend = new NativeBackend(VirtualCar.E90_325i(), new NativeBackendOptions { ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var scan = await new VehicleScanner(backend, Db).ScanAsync(Db.FindVehicle("E9x")!.Modules, null, ct: cts.Token);
        Assert.True(scan.Cancelled);
        Assert.Empty(scan.Ecus);
    }

    // Issue #40: the E46's engine computer answered, but reading its faults failed (macOS refused the K-line OBD-II
    // speed). It showed yellow like a module with stored faults; it must say its faults weren't read.
    [Fact]
    public async Task A_module_that_answers_but_whose_fault_read_fails_is_unread_not_an_error()
    {
        var dme = Db.FindVehicle("E46")!.Modules.Single(m => m.Id == "E46.DME");
        await using var backend = new FailingFaults();
        var result = await new VehicleScanner(backend, Db).ScanEcuAsync(dme);
        Assert.Equal(EcuScanStatus.Ok, result.Status);
        Assert.True(result.FaultsUnread);
        Assert.NotNull(result.Identity);
        Assert.Contains("couldn't be read", result.Note);
        Assert.Contains("refused", result.Note);
    }

    [Fact]
    public async Task Real_E46_fault_pages_are_split_into_the_right_codes()
    {
        // Replies a 2002 E46 316i's modules gave (bmw-scanner-1.4-webusb field logs), with the codes a shop tool decoded.
        static async Task<IReadOnlyList<Fault>> Read(byte address, string id, byte[] page0, byte[] page1)
        {
            var car = new VirtualCar("E46 316i", [new VirtualEcu { Address = address, Ident = "1234567 TEST", Ds2Replies = new() { ["0400"] = page0, ["0401"] = page1 } }]);
            await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
            await backend.ConnectAsync();
            return await backend.ReadFaultsAsync(Module(id));
        }

        var climate = await Read(0x5B, "E46.IHKA", [0xA0, 0x02], Convert.FromHexString("A002" + "1C041054529F08110389" + "1E420A54529F08110389"));
        Assert.Equal(["1C", "1E"], climate.Select(f => f.Code).ToArray());
        Assert.All(climate, f => Assert.False(f.Details.ContainsKey("layout")));   // checked layout: no warning

        var cluster = await Read(0x80, "E46.IKE", [0xA0, 0x01], Convert.FromHexString("A001BE4828008000008000008000008000"));
        Assert.Equal("BE", Assert.Single(cluster).Code);

        var steering = await Read(0x57, "E46.LWS", [0xA0, 0x03], Convert.FromHexString("A0030B00AF090097040017000000000000"));
        Assert.Equal(["0B", "09", "04"], steering.Select(f => f.Code).ToArray());

        // The body module's "no faults" answer carries two extra bytes; the count still decides.
        Assert.Empty(await Read(0x00, "E46.GM5", [0xA0, 0x00, 0x00, 0x00], [0xA2]));

        // A module whose layout isn't checked yet: the code comes with a warning and the raw bytes.
        var unchecked_ = Assert.Single(await Read(0xD0, "E46.LCM", [0xA0, 0x01], [0xA0, 0x01, 0x21, 0x05]));
        Assert.Equal("21", unchecked_.Code);
        Assert.Equal(Ds2FaultMemory.UnconfirmedNote, unchecked_.Details["layout"]);
        Assert.Equal("2105", unchecked_.Details["bytes"]);
    }

    /// <summary>An E46 airbag module that refuses the plain $04 (as on the car in issue #40) and answers the paged one.</summary>
    private static async Task<(NativeBackend Backend, TrafficLog Log)> Airbag(Dictionary<string, byte[]> replies)
    {
        replies.TryAdd("04", [0xB0]);
        var car = new VirtualCar("E46 with airbag", [new VirtualEcu { Address = 0xA4, Ident = "6912755 MRS4", Ds2Replies = replies }]);
        var log = new TrafficLog();
        var backend = new NativeBackend(new LoggingTransport(car, log), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        return (backend, log);
    }

    [Fact]
    public async Task The_E46_airbag_module_is_read_page_by_page()
    {
        // Page 0 answering "no faults" is what a real 2002 E46 MRS 4 (part 6912755) sends: A4 05 A0 00 01.
        var (clean, log) = await Airbag(new() { ["0400"] = [0xA0, 0x00] });
        await using (clean)
        {
            Assert.Empty(await clean.ReadFaultsAsync(Module("E46.MRS")));
            Assert.Contains(log.Snapshot(), e => e.Direction == TrafficDirection.Tx && Convert.ToHexString(e.Data) == "A4050400A5");
            var scan = await new VehicleScanner(clean, Db).ScanEcuAsync(Module("E46.MRS"));
            Assert.Equal(EcuScanStatus.Ok, scan.Status);
            Assert.False(scan.FaultsUnread);
        }

        // One fault, laid out like the same module's shadow store answered on that car (count, then 06 20).
        var (one, _) = await Airbag(new() { ["0400"] = [0xA0, 0x01], ["0401"] = [0xA0, 0x01, 0x06, 0x20] });
        await using (one)
        {
            var f = Assert.Single(await one.ReadFaultsAsync(Module("E46.MRS")));
            Assert.Equal("06", f.Code);
            Assert.Equal("0620", f.Details["bytes"]);
            Assert.Contains("front right side airbag", f.Description);
            Assert.Equal(2, f.Sources.Count);
        }

        // Two faults, all on page 1, later pages refused.
        var (both, _) = await Airbag(new() { ["0400"] = [0xA0, 0x02], ["0401"] = [0xA0, 0x02, 0x06, 0x20, 0x0B, 0x05, 0x00, 0x00] });
        await using (both)
            Assert.Equal(["06", "0B"], (await both.ReadFaultsAsync(Module("E46.MRS"))).Select(f => f.Code).ToArray());

        // Two faults, one per page (the earlier MRS 3's layout): page 1 lists both, page 2 holds the second on its own.
        var (paged, _) = await Airbag(new()
        {
            ["0400"] = [0xA0, 0x02],
            ["0401"] = [0xA0, 0x02, 0x06, 0x20, 0x03, 0x11, 0x00, 0x02],
            ["0402"] = [0xA0, 0x02, 0x11, 0x00, 0x02],
        });
        await using (paged)
        {
            var faults = await paged.ReadFaultsAsync(Module("E46.MRS"));
            Assert.Equal(["06", "11"], faults.Select(f => f.Code).ToArray());
            Assert.Null(faults[1].Description);   // only 06 has a confirmed meaning
        }
    }

    [Fact]
    public async Task An_airbag_module_that_refuses_the_paged_read_stays_unread_with_advice()
    {
        var (backend, _) = await Airbag(new() { ["0400"] = [0xA2] });
        await using (backend)
        {
            var ex = await Assert.ThrowsAsync<NotSupportedException>(() => backend.ReadFaultsAsync(Module("E46.MRS")));
            Assert.Contains("refused", ex.Message);
            var scan = await new VehicleScanner(backend, Db).ScanEcuAsync(Module("E46.MRS"));
            Assert.True(scan.FaultsUnread);
            Assert.Contains("airbag light", scan.Note);
        }

        // It says it has a fault but no page can be read: never shown as clean.
        var (silent, _) = await Airbag(new() { ["0400"] = [0xA0, 0x01] });
        await using (silent)
            Assert.Contains("couldn't decode it", (await Assert.ThrowsAsync<NotSupportedException>(() => silent.ReadFaultsAsync(Module("E46.MRS")))).Message);
    }

    private sealed class FailingFaults : IDiagnosticBackend
    {
        public string Name => "failing faults";
        public BackendCapabilities Capabilities => BackendCapabilities.ReadFaults;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(new EcuIdentity { PartNumber = "7500255" });
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
            throw new DiagnosticException("the serial driver refused the speed");
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) => [];
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>([]);
    }
}
