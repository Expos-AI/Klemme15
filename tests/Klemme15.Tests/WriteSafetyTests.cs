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
using Klemme15.Core.Coding;
using Klemme15.Data;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Attempts to get past the safety promises (docs/LEGAL.md): each test is a hole that was open once.</summary>
public class WriteSafetyTests
{
    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast, IsEngine = true, Sgbd = ["D_0012"] };
    private static readonly EcuDefinition Kombi = new() { Id = "E9x.KOMBI", Name = "Instrument cluster (KOMBI)", Address = 0x60, Protocol = BusProtocol.BmwFast };
    private static readonly EcuIdentity KombiIdentity = new() { PartNumber = "9110199", CodingIndex = "06" };

    // ---- forbidden jobs

    [Theory]
    [InlineData("D_CAS", "STEUERN_ZV")]                      // the key module's second group file
    [InlineData("d_cas", "CODIERUNG_SCHREIBEN")]
    [InlineData("cas.prg", "STEUERN_ZV")]
    [InlineData("D_0040.grp", "STEUERN_ZV")]
    [InlineData("..\\Ecu\\D_0040", "STEUERN_ZV")]
    [InlineData("C:/EDIABAS/Ecu/cas.prg", "STEUERN_ZV")]
    [InlineData("ews3", "STEUERN_FREIGABE")]                 // older cars: the immobiliser is a module of its own
    [InlineData("D_EWS", "INITIALWERT_SCHREIBEN")]
    [InlineData("komb87", "GWSZ_SCHREIBEN")]                 // GWSZ: BMW's word for the total distance counter
    [InlineData("komb87", "STEUERN_GWSZ_RUECKSETZEN")]
    [InlineData("msv70", "STARTWERT_SCHREIBEN")]
    [InlineData("msv70", "SPEICHER_SCHREIBEN")]
    [InlineData("msv70", "EEPROM_SCHREIBEN")]
    [InlineData("msv70", "AUTHENTISIERUNG_START")]
    [InlineData("msv70", "AIF_SCHREIBEN")]
    [InlineData("msv70", " flash_schreiben ")]
    [InlineData("msv70", "SCHLU\u0308SSEL_LESEN")]           // u + combining dots
    public void No_spelling_of_a_forbidden_job_gets_through(string sgbd, string job) => Assert.NotNull(JobPolicy.Refusal(sgbd, job));

    [Fact]
    public void A_job_that_clears_with_an_umlaut_isnt_a_read() => Assert.False(JobPolicy.IsRead("STATUS_L\u00D6SCHEN"));

    [Theory]
    [InlineData("D_CAS", "FS_LOESCHEN")]
    [InlineData("D_CAS", "STEUERN_ELVCOUNTER_CAS_LOESCHEN")]
    [InlineData("ews3", "FS_LESEN")]
    [InlineData("ews3", "FS_LOESCHEN")]
    [InlineData("D_0044", "STEUERN_NORMIERUNG")]             // address 44 is the sunroof on newer cars
    [InlineData("msv70", "AIF_LESEN")]
    [InlineData("komb87", "STATUS_GWSZ_LESEN")]
    public void Legitimate_jobs_still_run(string sgbd, string job) => Assert.Null(JobPolicy.Refusal(sgbd, job));

    [Theory]
    [InlineData("msd80", "STEUERN", "ARG;KM_STAND;STR")]
    [InlineData("msd80", "STATUS_LESEN", "ARG;STATUS_ISN")]
    [InlineData("msd80", "STEUERN_ROUTINE", "arg;flash_loeschen")]
    public void A_general_job_cant_be_told_to_do_a_forbidden_thing(string sgbd, string job, string args) => Assert.NotNull(JobPolicy.Refusal(sgbd, job, args));

    [Theory]
    [InlineData("msd80", "_ARGUMENTS", "STATUS_ISN")]                       // looks in the file, sends nothing
    [InlineData("d62m57a0", "ABGLEICH_PROGRAMMIEREN_IMA_ZYL", "IMA1;7ISNKEY")] // an injector code can contain any letters
    [InlineData("komb87", "STATUS_LESEN", "ARG;STATUS_GWSZ")]
    public void Harmless_arguments_pass(string sgbd, string job, string args) => Assert.Null(JobPolicy.Refusal(sgbd, job, args));

    private static EcuDefinition Ecu(string id, byte address) => new() { Id = id, Name = id, Address = address, Protocol = BusProtocol.BmwFast };

    [Theory]
    [InlineData("E9x.DME", "2701")]           // security access
    [InlineData("E9x.DME", "1085")]           // programming session
    [InlineData("E9x.FRM", "3400000000")]     // download
    [InlineData("E9x.FRM", "3601FF")]
    [InlineData("E9x.KOMBI", "3D00000001FF")] // write memory
    [InlineData("E9x.KOMBI", "3B0100")]
    [InlineData("E9x.KOMBI", "2E3F0000")]     // the vehicle order, outside the coding blocks
    [InlineData("E9x.KOMBI", "2E300F")]       // a write with no data
    [InlineData("E9x.DME", "2E300001")]
    [InlineData("E9x.CAS", "2E300001")]
    [InlineData("E9x.CAS", "300107")]
    [InlineData("E9x.CAS", "3101")]
    [InlineData("E9x.DME", "")]
    public void A_forbidden_raw_request_is_refused(string id, string hex) => Assert.NotNull(JobPolicy.RequestRefusal(Ecu(id, 0x12), Convert.FromHexString(hex)));

    [Theory]
    [InlineData("E9x.CAS", "221000")]
    [InlineData("E9x.CAS", "1A80")]
    [InlineData("E9x.FRM", "2E30000102")]
    [InlineData("E9x.DME", "2CF004")]         // Klemme15's own way of reading several values at once
    public void An_ordinary_raw_request_passes(string id, string hex) => Assert.Null(JobPolicy.RequestRefusal(Ecu(id, 0x12), Convert.FromHexString(hex)));

    [Fact]
    public void Every_service_function_passes_the_last_check()
    {
        foreach (var f in ServiceLibrary.Load().All)
            foreach (var i in f.Implementations)
            {
                foreach (var step in i.Steps.Concat(i.Stop))
                    foreach (var v in i.Variants)
                        Assert.True(JobPolicy.Refusal(v, step.Job, step.Args) is null, $"{f.Id}: {v} {step.Job} {step.Args}");
                foreach (var request in i.NativeSequence.Select(s => s.Send).Concat(i.NativeStopRequests))
                    Assert.Null(JobPolicy.RequestRefusal(Ecu("E9x." + f.Module, 0x12), request));
            }
    }

    [Fact]
    public async Task The_native_connection_never_sends_a_forbidden_request()
    {
        await using var car = new Klemme15.Protocols.NativeBackend(Klemme15.Protocols.Simulation.VirtualCar.E90_325i(), new Klemme15.Protocols.NativeBackendOptions { Mode = Klemme15.Protocols.CableMode.DCan });
        await car.ConnectAsync();
        var e = await Assert.ThrowsAsync<DiagnosticException>(() => car.RequestAsync(Ecu("E9x.CAS", 0x40), [0x31, 0x01]));
        Assert.Contains("only reads the key module", e.Message);
    }

    [Theory]
    [InlineData("STEUERN_EWAP", false)]
    [InlineData("FS_LOESCHEN", false)]
    [InlineData("MESSWERTE_LESEN", true)]
    [InlineData("STATUS_UBATT", true)]
    public void Only_reading_jobs_run_as_live_values(string job, bool allowed) => Assert.Equal(allowed, JobPolicy.CanRepeat(job));

    // ---- contributed and saved files

    [Fact]
    public void A_backup_is_complete_on_the_disk_and_never_replaces_another()
    {
        var folder = Path.Combine(Path.GetTempPath(), "k15-backup-" + Guid.NewGuid().ToString("N"));
        try
        {
            var taken = DateTimeOffset.Now;
            CodingBackup Of(byte value) => new() { ModuleId = Kombi.Id, ModuleName = Kombi.Name, Taken = taken, Blocks = [new(0x3000, [value])] };
            var first = Of(1).Save(folder);
            var second = Of(2).Save(folder);   // the same module within the same second
            Assert.NotEqual(first, second);
            Assert.Equal(1, CodingBackup.FromJson(File.ReadAllText(first)).Blocks[0].Data[0]);
            Assert.Equal(2, CodingBackup.FromJson(File.ReadAllText(second)).Blocks[0].Data[0]);
            Assert.Equal(2, Directory.GetFiles(folder).Length);   // no temporary files left behind
            Assert.All(Directory.GetFiles(folder), f => Assert.EndsWith(".k15coding.json", f));
            Assert.Throws<DiagnosticException>(() => Of(3).Save(first));   // a file where the folder should be
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_module_swapped_since_the_quick_test_isnt_written_to()
    {
        Assert.Null(CodingProtocol.Changed(Kombi, KombiIdentity, KombiIdentity with { SoftwareVersion = "other" }));
        Assert.NotNull(CodingProtocol.Changed(Kombi, KombiIdentity, null));
        Assert.NotNull(CodingProtocol.Changed(Kombi, KombiIdentity, KombiIdentity with { PartNumber = "9110200" }));
        Assert.NotNull(CodingProtocol.Changed(Kombi, KombiIdentity, KombiIdentity with { CodingIndex = "07" }));
    }

    [Fact]
    public void A_cleared_module_that_didnt_answer_again_isnt_called_clean()
    {
        var after = new VehicleScanResult { Started = DateTimeOffset.Now, Backend = "test", Ecus = [new() { Ecu = Dme, Status = EcuScanStatus.Ok }, new() { Ecu = Kombi, Status = EcuScanStatus.NoResponse }] };
        Assert.Equal(Kombi.Id, Assert.Single(ClearCheck.NotReadAgain([Dme, Kombi], after)).Id);
    }

    [Theory]
    [InlineData("""{"chassis":"E9x","module":"KOMBI","partNumber":"1","codingIndex":"06","toggles":null}""")]
    [InlineData("""{"chassis":"E9x","module":"KOMBI","partNumber":"1","codingIndex":"06","toggles":{"digital-speed":null}}""")]
    [InlineData("""{"chassis":"E9x","module":"KOMBI","partNumber":"1","codingIndex":"06","toggles":{"digital-speed":[null]}}""")]
    [InlineData("""{"chassis":"E9x","module":null,"partNumber":"1","codingIndex":"06","toggles":{}}""")]
    public void A_contributed_map_with_missing_parts_is_skipped(string entry)
    {
        var json = entry.Replace("chassis", "Chassis").Replace("\"module", "\"Module").Replace("partNumber", "PartNumber").Replace("codingIndex", "CodingIndex").Replace("toggles", "Toggles");
        Assert.Empty(VerifiedCodingLibrary.Load($"[{json}]").Entries);
    }

    [Theory]
    [InlineData("""{"ModuleId":"E9x.KOMBI","ModuleName":"x","Taken":"2026-12-01T10:00:00+00:00","Blocks":null}""")]
    [InlineData("""{"ModuleId":null,"ModuleName":"x","Taken":"2026-12-01T10:00:00+00:00","Blocks":[]}""")]
    [InlineData("""{"ModuleId":"E9x.KOMBI","ModuleName":"x","Taken":"2026-12-01T10:00:00+00:00","Blocks":[{"id":"3000"}]}""")]
    [InlineData("""{"ModuleId":"E9x.KOMBI","ModuleName":"x","Taken":"2026-12-01T10:00:00+00:00","Blocks":[{"id":"3000","data":null}]}""")]
    [InlineData("""{"ModuleId":"E9x.KOMBI","ModuleName":"x","Taken":"2026-12-01T10:00:00+00:00","Blocks":[{"id":"3000","data":"01"},{"id":"3000","data":"02"}]}""")]
    public void A_damaged_backup_is_refused_in_one_way(string json) => Assert.Throws<InvalidDataException>(() => CodingBackup.FromJson(json));

    // ---- a write that's cut off

    private sealed class Module : IRawRequests
    {
        public Dictionary<ushort, byte[]> Blocks { get; } = new() { [0x3000] = new byte[4] };
        public bool Unplugged { get; private set; }
        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default)
        {
            if (Unplugged) return Task.FromResult<byte[]?>(null);
            var id = (ushort)(request[1] << 8 | request[2]);
            if (request[0] == 0x22) return Task.FromResult<byte[]?>(Blocks.TryGetValue(id, out var d) ? [0x62, request[1], request[2], .. d] : [0x7F, 0x22, 0x31]);
            Blocks[id] = request[3..];
            Unplugged = true;      // the write arrives, the confirmation never does
            return Task.FromResult<byte[]?>(null);
        }
    }

    [Fact]
    public async Task A_shared_map_write_cut_off_by_the_cable_says_the_module_is_half_written()
    {
        var car = new Module();
        var map = new VerifiedCoding
        {
            Chassis = "E9x", Module = "KOMBI", PartNumber = "9110199", CodingIndex = "06",
            Toggles = new Dictionary<string, IReadOnlyList<CodingOp>> { ["digital-speed"] = [new(0x3000, 1, 0x01, 0x01, 0x00)] },
        };
        var backup = new CodingBackup { ModuleId = Kombi.Id, ModuleName = Kombi.Name, Taken = DateTimeOffset.Now, Blocks = [new(0x3000, new byte[4])] };
        var result = await VerifiedWriter.ApplyAsync(car, Kombi, KombiIdentity, map, "digital-speed", true, backup);
        Assert.False(result.Success);
        Assert.False(result.Restored);
        Assert.NotEmpty(result.Written);   // what the Coding page goes by to keep the "restore your backup" note
    }

    [Fact]
    public void A_cut_off_note_that_cant_be_moved_is_never_thrown_away()
    {
        var dir = Directory.CreateTempSubdirectory("k15-journal").FullName;
        try
        {
            var journal = new OperationJournal(Path.Combine(dir, "op.json"));
            journal.Begin(new RunningOperation { Kind = OperationKind.CodingWrite, Title = "Digital speed", ModuleId = "E9x.KOMBI", ModuleName = "KOMBI", Started = DateTimeOffset.Now });
            Directory.CreateDirectory(journal.InterruptedPath);   // something is in the way: the copy can't be written
            Assert.NotNull(journal.CutOff());
            Assert.NotNull(new OperationJournal(journal.Path).Pending());
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- the car's state

    private sealed class Car : IDiagnosticBackend, IRawRequests, IJobRunner
    {
        public double? Voltage = 13.8, Rpm = 0, Speed = 0;
        public List<string> Sent { get; } = [];
        public Func<byte[], byte[]?> Answer { get; init; } = r => [(byte)(r[0] + 0x40), .. r[1..]];
        public Func<string, string?> JobError { get; init; } = _ => null;
        public string Name => "fake";
        public BackendCapabilities Capabilities => BackendCapabilities.None;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(new EcuIdentity());
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Fault>>([]);
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;
        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) =>
            new[] { "rpm", "speed", "voltage" }.Select(id => new LiveParameter { Id = id, Name = id, Source = "obd:" + id }).ToList();
        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>(parameters.Select(p => new LiveValue(p, p.Id switch { "voltage" => Voltage, "rpm" => Rpm, _ => Speed }, null, DateTimeOffset.Now)).ToList());
        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default) { Sent.Add(Convert.ToHexString(request)); return Task.FromResult(Answer(request)); }
        public Task<IReadOnlyList<string>> ListJobsAsync(string sgbd, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> RunJobAsync(string sgbd, string job, string arguments, CancellationToken ct = default)
        {
            Sent.Add(job);
            if (JobError(job) is { } error) throw new DiagnosticException(error);
            return Task.FromResult<IReadOnlyList<IReadOnlyDictionary<string, string>>>([]);
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(800d, 0d)]
    [InlineData(null, 40d)]
    public async Task Coding_is_refused_while_the_engine_runs_or_the_car_moves(double? rpm, double? speed)
    {
        var check = await WriteGuard.CheckAsync(new Car { Rpm = rpm, Speed = speed }, Kombi, KombiIdentity, WriteKind.Coding, Dme);
        Assert.False(check.Allowed);
        Assert.NotNull(check.Reason);
    }

    [Fact]
    public async Task Coding_is_allowed_on_a_parked_car_with_a_charger() =>
        Assert.True((await WriteGuard.CheckAsync(new Car(), Kombi, KombiIdentity, WriteKind.Coding, Dme)).Allowed);

    [Fact]
    public void A_check_from_before_the_engine_was_started_doesnt_count()
    {
        var checks = new ServiceChecks(true, true, false, 12.5, false, []);
        IReadOnlyList<CheckResult> At(double? volts, double? rpm) => ServiceRunner.Evaluate(checks, new VehicleState(volts, rpm, 0, true));
        var none = new HashSet<string>();
        Assert.Null(ServiceRunner.NoLongerReady(At(12.8, 0), none));
        Assert.NotNull(ServiceRunner.NoLongerReady(At(13.9, 780), none));
        Assert.NotNull(ServiceRunner.NoLongerReady(At(11.9, 0), none));
        // Measured at the check, unreadable now: check again. Never readable and confirmed by hand: fine.
        Assert.NotNull(ServiceRunner.NoLongerReady(At(null, 0), none));
        Assert.Null(ServiceRunner.NoLongerReady(At(null, 0), At(null, 0).Where(c => c.State == CheckState.Unknown).Select(c => c.Text).ToHashSet()));
    }

    // ---- a driven part is switched off again

    private static readonly ServiceFunction Pump = new("pump", "Pump", "x", ["DME"], "", "", ServiceRisk.Low, true, [], [],
        new ServiceChecks(true, true, false, 12.0, false, []), [new(["msv70"], [new("STEUERN_PUMPE", "")], [new("STEUERN_PUMPE_ENDE", "")], null, null)], []);

    [Fact]
    public async Task A_switch_off_that_got_no_answer_is_sent_again_and_reported()
    {
        var car = new Car { JobError = j => j.EndsWith("_ENDE", StringComparison.Ordinal) ? "EDIABAS_IFH_0009 NO RESPONSE" : null };
        var outcome = await ServiceRunner.RunAsync(Pump, new ServiceAvailability(true, "", Pump.Implementations[0], ServiceMode.Ediabas, "msv70"), car, Dme);
        Assert.Equal(2, car.Sent.Count(j => j == "STEUERN_PUMPE_ENDE"));
        Assert.Contains("ignition off", outcome.Message);
    }

    [Fact]
    public async Task Stopping_a_part_that_wont_confirm_the_switch_off_says_so()
    {
        using var stop = new CancellationTokenSource();
        var car = new Car { JobError = j => { if (j == "STEUERN_PUMPE") { stop.Cancel(); return null; } return "ERROR_ECU_GENERAL_REJECT"; } };
        var outcome = await ServiceRunner.RunAsync(Pump, new ServiceAvailability(true, "", Pump.Implementations[0], ServiceMode.Ediabas, "msv70"), car, Dme, ct: stop.Token);
        Assert.False(outcome.Success);
        Assert.Contains("ignition off", outcome.Message);
    }

    private sealed class StuckPump : IActuator
    {
        public Task SetAsync(double fraction, int seconds, CancellationToken ct) => Task.CompletedTask;
        public Task StopAsync(CancellationToken ct) => throw new DiagnosticException("no such job");
    }

    private sealed class Still : ISignalSource
    {
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double> { ["rpm"] = 0, ["pump_speed"] = 1000 });
    }

    private sealed class Lines : IProgress<TestProgress> { public List<string> All { get; } = []; public void Report(TestProgress value) => All.Add(value.Instruction); }

    [Fact]
    public async Task The_pump_sweep_only_claims_the_pump_is_off_when_the_engine_computer_said_so()
    {
        var lines = new Lines();
        await GuidedTests.WaterPumpSweepAsync(new Still(), new StuckPump(), lines, CancellationToken.None, speed: 500);
        Assert.DoesNotContain("switched off", lines.All[^1]);
    }
}
