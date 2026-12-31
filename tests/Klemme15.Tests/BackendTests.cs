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

using Klemme15.Protocols.Channels;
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
        // From then on it isn't offered either, so it can't sit empty in the list.
        Assert.DoesNotContain(backend.GetLiveParameters(dme), p => p.Id == "oiltemp");
        Assert.Contains(backend.GetLiveParameters(dme), p => p.Id == "voltage");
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
    public void Modules_that_did_not_answer_are_explained_when_they_are_extras()
    {
        // The quick test on the E46 in issue #40: 12 of 23 answered. Park distance control, the steering wheel buttons
        // and eight more are extras; the ABS module isn't.
        var e46 = Db.FindVehicle("E46")!.Modules;
        var answered = new HashSet<string> { "E46.DME", "E46.EGS", "E46.MRS", "E46.IKE", "E46.GM5", "E46.LCM", "E46.IHKA", "E46.EWS", "E46.RAD", "E46.RLS", "E46.SHD", "E46.BMBT" };
        VehicleScanResult Scan(Func<EcuDefinition, bool> silent) => new()
        {
            Started = DateTimeOffset.UnixEpoch, Backend = "native",
            Ecus = e46.Select(m => new EcuScanResult { Ecu = m, Status = silent(m) ? EcuScanStatus.NoResponse : EcuScanStatus.Ok }).ToList(),
        };

        var issue40 = Scan(m => !answered.Contains(m.Id));
        Assert.Equal(12, issue40.RespondingEcus);
        Assert.Equal("10 of the 11 that didn't answer are extras not every car has; the other is ABS / ASC / DSC.", issue40.SilentExtrasNote);

        Assert.Equal("The one that didn't answer is an extra not every car has.", Scan(m => m.Id == "E46.NAV").SilentExtrasNote);
        Assert.Null(Scan(m => m.Id == "E46.DSC").SilentExtrasNote);
        Assert.Null(Scan(_ => false).SilentExtrasNote);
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

    [Fact]
    public async Task The_issue_40_cars_fault_pages_decode_to_the_right_codes()
    {
        // Exactly what the E46 in issue #40 answered (traffic log of 2026-12-18), one module at a time.
        static async Task<IReadOnlyList<Fault>> Read(byte address, string id, Dictionary<string, byte[]> replies)
        {
            var car = new VirtualCar("E46 in #40", [new VirtualEcu { Address = address, Ident = "1234567 TEST", Ds2Replies = replies }]);
            await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
            await backend.ConnectAsync();
            return await backend.ReadFaultsAsync(Module(id));
        }

        // Airbag: four faults, one per page, nine bytes each. 05 is the driver's door side airbag the owner knew about.
        var airbag = await Read(0xA4, "E46.MRS", new()
        {
            ["0400"] = Convert.FromHexString("A004"),
            ["0401"] = Convert.FromHexString("A00411A00177432082 1E2C".Replace(" ", "")),
            ["0402"] = Convert.FromHexString("A00412880182025082 02FC".Replace(" ", "")),
            ["0403"] = Convert.FromHexString("A00405C004856E6A85 71DE".Replace(" ", "")),
            ["0404"] = Convert.FromHexString("A0041AA01C8A1D5C8B 6003".Replace(" ", "")),
        });
        Assert.Equal(["11", "12", "05", "1A"], airbag.Select(f => f.Code).ToArray());
        Assert.Contains("front left side airbag", airbag.Single(f => f.Code == "05").Description);
        Assert.Contains("issues/40", string.Join(" ", airbag.Single(f => f.Code == "05").Sources));
        Assert.Equal("05C004856E6A8571DE", airbag.Single(f => f.Code == "05").Details["bytes"]);

        // Immobiliser: page 1 lists all three, two bytes each, and pages 2 and 3 repeat it.
        var page = Convert.FromHexString("A00313020305 0F3F".Replace(" ", ""));
        var ews = await Read(0x44, "E46.EWS", new() { ["0400"] = Convert.FromHexString("A003"), ["0401"] = page, ["0402"] = page, ["0403"] = page });
        Assert.Equal(["13", "03", "0F"], ews.Select(f => f.Code).ToArray());

        // Body module: page 1 is empty, the two faults are on page 0.
        var gm5 = await Read(0x00, "E46.GM5", new() { ["0400"] = Convert.FromHexString("A00200003D093001"), ["0401"] = [0xA0] });
        Assert.Equal(["3D", "30"], gm5.Select(f => f.Code).ToArray());
        Assert.All(gm5, f => Assert.False(f.Details.ContainsKey("layout")));

        // Climate: one ten-byte fault.
        var ihka = await Read(0x5B, "E46.IHKA", new() { ["0400"] = Convert.FromHexString("A001"), ["0401"] = Convert.FromHexString("A0011C04033C0096081103 87".Replace(" ", "")) });
        Assert.Equal("1C", Assert.Single(ihka).Code);
    }

    [Fact]
    public async Task The_issue_40_airbag_module_is_an_MRS3_and_its_codes_get_the_MRS3_meanings()
    {
        // The car's real ident (traffic log of 2026-12-19): packed digits 86 90 54 91, part 6905491, an MRS3.
        static VirtualCar Car(string identHex) => new("E46 in #40", [new VirtualEcu
        {
            Address = 0xA4,
            Ident = "",
            Ds2Replies = new()
            {
                ["00"] = Convert.FromHexString(identHex),
                ["0400"] = Convert.FromHexString("A004"),
                ["0401"] = Convert.FromHexString("A004" + "11A001774320821E2C"),
                ["0402"] = Convert.FromHexString("A004" + "1288018202508202FC"),
                ["0403"] = Convert.FromHexString("A004" + "05C004856E6A8571DE"),
                ["0404"] = Convert.FromHexString("A004" + "1AA01C8A1D5C8B6003"),
            },
        }]);

        await using var backend = new NativeBackend(Car("A0869054910131080032990804"), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var airbag = Module("E46.MRS");
        Assert.Equal("6905491", (await backend.IdentifyAsync(airbag))!.PartNumber);

        // Faults read straight away, without the quick test's ident first: the module is asked who it is.
        var faults = await backend.ReadFaultsAsync(airbag);
        string Text(string code) => faults.Single(f => f.Code == code).Description!;
        Assert.Contains("supply voltage", Text("11"));
        Assert.Contains("warning light", Text("12"));
        Assert.Contains("seat occupancy", Text("1A"));
        Assert.Contains("front left side airbag", Text("05"));
        Assert.All(faults, f => Assert.Equal("MRS3", f.Details["variant"]));

        // An MRS4 numbers 11 onwards differently, so those codes get no meaning there; 05 is the same on both.
        await using var mrs4 = new NativeBackend(Car("A0869127550337"), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await mrs4.ConnectAsync();
        var other = await mrs4.ReadFaultsAsync(airbag);
        Assert.Null(other.Single(f => f.Code == "11").Description);
        Assert.Null(other.Single(f => f.Code == "1A").Description);
        Assert.NotNull(other.Single(f => f.Code == "05").Description);
    }

    [Fact]
    public async Task The_MRS3s_circuit_status_says_whether_a_stored_circuit_fault_is_active_now()
    {
        // The #40 car's real fault pages, plus a circuit status in DS2PlusPlus's layout (not yet seen on a car): every
        // circuit OK except ZK4, the front left side airbag (code 05).
        static async Task<(IReadOnlyList<Fault> Faults, TrafficLog Log)> Read(string? status)
        {
            var replies = new Dictionary<string, byte[]>
            {
                ["00"] = Convert.FromHexString("A0869054910131080032990804"),
                ["0400"] = Convert.FromHexString("A003"),
                ["0401"] = Convert.FromHexString("A003" + "11A001774320821E2C"),
                ["0402"] = Convert.FromHexString("A003" + "05C004856E6A8571DE"),
                ["0403"] = Convert.FromHexString("A003" + "06A01C8A1D5C8B6003"),
            };
            if (status is not null) replies["0B"] = Convert.FromHexString(status);
            var log = new TrafficLog();
            var car = new VirtualCar("E46 in #40", [new VirtualEcu { Address = 0xA4, Ident = "", Ds2Replies = replies }]);
            await using var backend = new NativeBackend(new LoggingTransport(car, log), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
            await backend.ConnectAsync();
            return (await backend.ReadFaultsAsync(Module("E46.MRS")), log);
        }

        var (faults, _) = await Read("A0EFFF00");
        Assert.Equal(FaultState.Present, faults.Single(f => f.Code == "05").State);
        Assert.Equal(FaultState.Stored, faults.Single(f => f.Code == "06").State);
        Assert.Equal(FaultState.Unknown, faults.Single(f => f.Code == "11").State);   // not a circuit: no bit for it
        Assert.Equal(Ds2FaultMemory.CircuitStateNote, faults.Single(f => f.Code == "05").Details["state"]);
        Assert.False(faults.Single(f => f.Code == "11").Details.ContainsKey("state"));

        // A module that refuses the status request leaves every state unknown.
        var (refused, _) = await Read(null);
        Assert.All(refused, f => Assert.Equal(FaultState.Unknown, f.State));
    }

    [Fact]
    public void A_connection_that_loses_rushed_requests_learns_to_pause_and_a_healthy_one_stays_fast()
    {
        // As on the E91 318i in issue #41: a request sent right after an answer gets lost.
        static (int Lost, TimeSpan Pause) Run(TimeSpan loses)
        {
            var car = VirtualCar.E90_325i();
            car.LosesRequestsWithin = loses;
            var channel = new BmwFastChannel(car);
            channel.Open();
            var lost = 0;
            for (var i = 0; i < 24; i++)
            {
                if (channel.Request(0x12, [0x01, 0x05], TimeSpan.FromMilliseconds(100)) is null && i >= 12) lost++;
                channel.Request(0x7A, [0x1A, 0x80], TimeSpan.FromMilliseconds(5));   // no such module: teaches nothing
            }
            for (var i = 0; i < 12; i++)
                if (channel.Request(0x12, [0x01, 0x05], TimeSpan.FromMilliseconds(100)) is null && i >= 8) lost++;
            return (lost, channel.Pause);
        }

        var car41 = Run(TimeSpan.FromMilliseconds(25));
        Assert.Equal(0, car41.Lost);
        Assert.InRange(car41.Pause.TotalMilliseconds, 25, 60);
        Assert.Equal(TimeSpan.Zero, Run(TimeSpan.Zero).Pause);
    }

    [Fact]
    public async Task The_issue_40_engines_real_status_replies_decode_to_believable_values()
    {
        // Two replies the MS42 in issue #40 gave (traffic log of 2026-12-19): just after a cold start and at warm idle
        // three minutes later. Over the whole log the speed falls from about 1,030 to 760 rpm while the coolant climbs
        // steadily, and the voltage reads about 14.2 V running and 12.7 to 12.9 V with the engine off.
        static async Task<Dictionary<string, double?>> Values(string status)
        {
            var car = new VirtualCar("E46 in #40", [new VirtualEcu
            {
                Address = 0x12, IsEngine = true, AnswersObd = false, Ident = "7500255 MS42",
                Ds2Replies = new() { ["0B03"] = Convert.FromHexString(status) },
            }]);
            await using var backend = new NativeBackend(car, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
            await backend.ConnectAsync();
            var dme = Module("E46.DME");
            await backend.IdentifyAsync(dme);
            var ds2 = backend.GetLiveParameters(dme).Where(Ds2EngineValues.IsDs2).ToList();
            return (await backend.ReadLiveAsync(dme, ds2)).ToDictionary(v => v.Parameter.Id, v => v.Value);
        }

        var cold = await Values("A0040700000000A05D5C5553D605D80A1EA9A178568B8000800099990000" + "27BA050500");
        Assert.Equal(1031, cold["ds2-rpm"]);
        Assert.Equal(21, cold["ds2-coolant"]);
        Assert.Equal(14.17, cold["ds2-voltage"]);

        var warm = await Values("A00309000000003D5A795E53B70292F7406099867A8C86118701FEFE33331419050500");
        Assert.Equal(777, warm["ds2-rpm"]);
        Assert.Equal(0, warm["ds2-speed"]);
        Assert.Equal(42.75, warm["ds2-coolant"]);
        Assert.Equal(14.27, warm["ds2-voltage"]);
    }

    /// <summary>An MS42 engine computer like the one in issue #40: answers DS2, never OBD-II.</summary>
    private static VirtualCar Ms42Car() => new("E46 with MS42", [new VirtualEcu
    {
        Address = 0x12,
        IsEngine = true,
        AnswersObd = false,
        Ident = "7500255 MS42",
        Ds2Replies = new()
        {
            ["0400"] = Convert.FromHexString("A001"),
            ["0401"] = Convert.FromHexString("A00127A00301000000FFF0"),
            // Status block in DS2PlusPlus's layout: 800 rpm, 0 km/h, intake 24 °C, coolant 71.25 °C, 14.07 V.
            ["0B03"] = Convert.FromHexString("A003200000000000609FA0A0A000000000000000008A"),
        },
    }]);

    [Fact]
    public async Task An_engine_computer_that_only_speaks_ds2_gives_its_faults_and_values_over_ds2()
    {
        await using var backend = new NativeBackend(Ms42Car(), new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await backend.ConnectAsync();
        var dme = Module("E46.DME");

        // OBD-II gets no answer, so the engine's own fault memory is read over DS2 instead of failing.
        var fault = Assert.Single(await backend.ReadFaultsAsync(dme));
        Assert.Equal("27", fault.Code);
        // Its part number says it's an MS42, so the MS42's meaning applies.
        Assert.Equal("MS420DS0", fault.ProvenVariant);
        var db = Klemme15.Data.VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "k15-none"));
        Assert.Contains("brake light switch", db.Describe(fault, dme, null).Description);
        Assert.Equal(FaultSource.Bmw, fault.Source);

        Assert.NotNull(await backend.IdentifyAsync(dme));
        var parameters = backend.GetLiveParameters(dme);
        var ds2 = parameters.Where(p => p.Source.StartsWith("ds2:")).ToList();
        Assert.Equal(8, ds2.Count);
        var values = await backend.ReadLiveAsync(dme, [.. ds2, parameters.First(p => p.Id == "rpm")]);
        double? Value(string id) => values.Single(v => v.Parameter.Id == id).Value;
        Assert.Equal(800, Value("ds2-rpm"));
        Assert.Equal(24, Value("ds2-iat"));
        Assert.Equal(71.25, Value("ds2-coolant"));
        Assert.Equal(14.07, Value("ds2-voltage"));
        Assert.Contains("OBD-II", values.Single(v => v.Parameter.Id == "rpm").Text);

        // A different engine computer: no DS2 values offered, since its layout isn't known.
        var other = new VirtualCar("E46 MS43", [new VirtualEcu { Address = 0x12, IsEngine = true, Ident = "7519308 MS43" }]);
        await using var ms43 = new NativeBackend(other, new NativeBackendOptions { Mode = CableMode.KLine, ProbeTimeout = TimeSpan.FromMilliseconds(80) });
        await ms43.ConnectAsync();
        await ms43.IdentifyAsync(dme);
        Assert.DoesNotContain(ms43.GetLiveParameters(dme), p => p.Source.StartsWith("ds2:"));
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
