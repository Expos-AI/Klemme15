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
        var ike = scan.Ecus.Single(e => e.Ecu.Id == "E46.IKE");
        Assert.Equal(EcuScanStatus.Ok, ike.Status);
        Assert.Contains("EDIABAS", ike.Note);
        Assert.Equal(EcuScanStatus.Faults, scan.Ecus.Single(e => e.Ecu.Id == "E46.DME").Status);

        // Issue #40: an answering module whose faults weren't read must never read as "no faults".
        Assert.True(ike.FaultsUnread);
        Assert.False(scan.Ecus.Single(e => e.Ecu.Id == "E46.DME").FaultsUnread);
        Assert.Equal(5, scan.UnreadEcus);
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
