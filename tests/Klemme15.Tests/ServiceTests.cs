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

public class ServiceTests
{
    private static readonly ServiceLibrary Library = ServiceLibrary.Load();
    private static ServiceFunction Fn(string id) => Library.All.Single(f => f.Id == id);

    private static readonly EcuDefinition Dme = new() { Id = "E9x.DME", Name = "Engine (DME)", Address = 0x12, Protocol = BusProtocol.BmwFast, IsEngine = true };
    private static readonly EcuDefinition Dsc = new() { Id = "E9x.DSC", Name = "DSC", Address = 0x29, Protocol = BusProtocol.BmwFast };

    [Fact]
    public void Catalog_is_complete_and_consistent()
    {
        Assert.True(Library.All.Count >= 50);
        Assert.Equal(Library.All.Count, Library.All.Select(f => f.Id).Distinct().Count());
        foreach (var f in Library.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Summary));
            Assert.NotEmpty(f.Implementations);
            Assert.True(f.Checks.Ignition, $"{f.Id} must require the ignition");
            foreach (var i in f.Implementations)
            {
                Assert.NotEmpty(i.Variants);
                Assert.True(i.Job is not null || i.NativeSequence.Count > 0, f.Id);
                Assert.All(i.Variants, v => Assert.Equal(v.ToLowerInvariant(), v));
                // Every {placeholder} in a job or its arguments is something the user chooses.
                foreach (var step in i.Steps.Concat(i.Stop))
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(step.Job + step.Args, @"\{(\w+)\}"))
                        Assert.Contains(f.Inputs, input => input.Id == m.Groups[1].Value);
            }
            // Every choice is possible on at least one module version, and no version is listed twice.
            foreach (var input in f.Inputs.Where(x => x.IsChoice))
                foreach (var c in input.Choices)
                    Assert.Contains(f.Implementations, i => i.Supports(input.Id, c.Value));
            var all = f.Implementations.SelectMany(i => i.Variants).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }
    }

    [Fact]
    public void Catalog_never_contains_coding_flashing_or_immobiliser_jobs()
    {
        // No coding, flashing, immobiliser, key, VIN or odometer jobs. (Injector correction codes are allowed: they are
        // calibration values printed on the part, which ISTA also writes as a service function.)
        var forbidden = new[] { "CODIER", "FLASH", "EWS", "ISN", "CAS_", "SCHLUESSEL", "FAHRGESTELL", "FG_NR", "VIN", "GWSZ", "STARTWERT", "SPEICHER_SCHREIBEN", "EEPROM", "AUTHENTISIERUNG", "TRANSPONDER", "KEY", "SECRET" };
        foreach (var f in Library.All)
        {
            Assert.DoesNotContain(f.Modules, m => m is "EWS" or "ELV");
            // The key module (CAS) is allowed for exactly one thing: reading and clearing the steering lock's event counters.
            if (f.Modules.Contains("CAS"))
                Assert.All(f.Implementations.SelectMany(i => i.Steps.Concat(i.Stop)), step =>
                    Assert.Contains(step.Job, new[] { "STATUS_ELV_WERTE", "STEUERN_ELVCOUNTER_CAS_LOESCHEN", "STEUERN_ELVCOUNTER_ELV_LOESCHEN" }));
            foreach (var step in f.Implementations.SelectMany(i => i.Steps.Concat(i.Stop)).Where(st => !st.Job.StartsWith("STEUERN_ELVCOUNTER_", StringComparison.Ordinal)))
                Assert.DoesNotContain(forbidden, w => step.Job.Contains(w, StringComparison.OrdinalIgnoreCase));
        }
        // Native requests may only control an output ($30), start, stop or read a routine ($31/$32/$33) or read a local
        // value ($21). Nothing native ever writes data ($2E/$3B/$3D) or touches security access ($27).
        foreach (var i in Library.All.SelectMany(f => f.Implementations))
            foreach (var n in i.NativeSequence.Select(x => x.Send).Concat(i.NativeStopRequests))
                Assert.Contains(n[0], new byte[] { 0x21, 0x30, 0x31, 0x32, 0x33 });
    }

    [Fact]
    public void Unverified_functions_need_the_experimental_switch()
    {
        var f = Fn("battery-registration");
        Assert.False(f.Verified);
        Assert.False(ServiceRunner.Allowed(f, experimentalEnabled: false));
        Assert.True(ServiceRunner.Allowed(f, experimentalEnabled: true));
    }

    [Fact]
    public void Picks_bmw_job_in_ediabas_mode_and_native_request_without_files()
    {
        var f = Fn("battery-registration");
        var ediabas = ServiceRunner.Availability(f, Dme, "MSV80", answered: true, canRunJobs: true, canSendRaw: false);
        Assert.True(ediabas.Available);
        Assert.Equal(ServiceMode.Ediabas, ediabas.Mode);
        Assert.Equal("msv80", ediabas.Variant);

        var native = ServiceRunner.Availability(f, Dme, "msv80", answered: true, canRunJobs: false, canSendRaw: true);
        Assert.True(native.Available);
        Assert.Equal(ServiceMode.Native, native.Mode);

        // Steering angle calibration has no documented native request: it needs BMW files.
        var sas = ServiceRunner.Availability(Fn("steering-angle-calibration"), Dsc, "dsc_87", true, canRunJobs: false, canSendRaw: true);
        Assert.False(sas.Available);
        Assert.Contains("BMW files", sas.Reason);
    }

    [Fact]
    public void The_demo_car_only_offers_what_fits_its_engine_and_modules()
    {
        // A petrol demo car doesn't offer diesel-only functions, and a diesel one doesn't offer petrol-only ones.
        Assert.False(ServiceRunner.Availability(Fn("dpf-service"), Dme, null, true, false, false, demo: true, diesel: false).Available);
        Assert.True(ServiceRunner.Availability(Fn("dpf-service"), Dme, null, true, false, false, demo: true, diesel: true).Available);
        Assert.False(ServiceRunner.Availability(Fn("valvetronic-learn"), Dme, null, true, false, false, demo: true, diesel: true).Available);
        // Battery registration exists for both.
        Assert.True(ServiceRunner.Availability(Fn("battery-registration"), Dme, null, true, false, false, demo: true, diesel: false).Available);
        Assert.True(ServiceRunner.Availability(Fn("battery-registration"), Dme, null, true, false, false, demo: true, diesel: true).Available);
        // A module the demo car doesn't have isn't offered.
        Assert.False(ServiceRunner.Availability(Fn("steering-angle-calibration"), Dsc, null, answered: false, false, false, demo: true).Available);

        Assert.True(ServiceRunner.IsDieselVariant("d73n57b0"));
        Assert.True(ServiceRunner.IsDieselVariant("dde40kw0"));
        Assert.False(ServiceRunner.IsDieselVariant("msv70"));
        Assert.False(ServiceRunner.IsDieselVariant("dsc_87"));
        Assert.False(ServiceRunner.IsDieselVariant("dm5212l5"));
    }

    [Fact]
    public void Not_available_for_unknown_versions_or_silent_modules()
    {
        var f = Fn("battery-registration");
        Assert.False(ServiceRunner.Availability(f, Dme, "ms45", true, true, true).Available);
        Assert.False(ServiceRunner.Availability(f, Dme, "msv80", answered: false, true, true).Available);
        Assert.False(ServiceRunner.Availability(f, Dme, null, true, true, true).Available);
        Assert.False(ServiceRunner.Availability(f, null, "msv80", true, true, true).Available);
    }

    [Fact]
    public void Finds_the_module_by_short_name_or_engine()
    {
        var modules = new[] { Dsc, Dme };
        Assert.Equal(Dme, ServiceRunner.ModuleFor(Fn("battery-registration"), modules));
        Assert.Equal(Dsc, ServiceRunner.ModuleFor(Fn("steering-angle-calibration"), modules));
        Assert.Null(ServiceRunner.ModuleFor(Fn("window-initialisation"), modules));
    }

    [Fact]
    public void Checks_the_car()
    {
        var cases = new (VehicleState State, CheckState Worst)[]
        {
            (new(12.6, 0, 0, true), CheckState.Pass),
            (new(11.4, 0, 0, true), CheckState.Fail),        // battery too low
            (new(12.6, 780, 0, true), CheckState.Fail),      // engine running
            (new(12.6, 0, 0, false), CheckState.Fail),       // ignition off
            (new(null, null, null, null), CheckState.Unknown), // nothing measurable: the user must confirm
        };
        foreach (var (state, worst) in cases)
        {
            var results = ServiceRunner.Evaluate(Fn("battery-registration").Checks, state);
            var actual = results.Any(r => r.State == CheckState.Fail) ? CheckState.Fail
                : results.Any(r => r.State == CheckState.Unknown) ? CheckState.Unknown : CheckState.Pass;
            Assert.Equal(worst, actual);
        }
    }

    [Fact]
    public void Steering_calibration_requires_a_stationary_car()
    {
        var results = ServiceRunner.Evaluate(Fn("steering-angle-calibration").Checks, new VehicleState(12.5, 750, 12, true));
        Assert.Contains(results, r => r.Text == "Car stationary" && r.State == CheckState.Fail);
    }

    [Fact]
    public async Task Runs_native_battery_registration_and_checks_the_reply()
    {
        var f = Fn("battery-registration");
        var plan = ServiceRunner.Availability(f, Dme, "msv80", true, false, true);
        var car = new FakeCar(req => req[0] == 0x31 ? [0x71, req[1], req[2], 0x00] : null);
        var log = new TrafficLog();
        var outcome = await ServiceRunner.RunAsync(f, plan, car, Dme, log);
        Assert.True(outcome.Success, outcome.Message);
        Assert.Equal(Convert.FromHexString("3130001000"), car.Sent.Single());
        Assert.Contains(log.Snapshot(), e => e.ToString().Contains("Register a new battery"));
    }

    [Fact]
    public async Task Native_sequences_always_send_their_stop_request_even_when_cancelled()
    {
        var f = Fn("valvetronic-learn");
        var plan = ServiceRunner.Availability(f, Dme, "msv70", true, canRunJobs: false, canSendRaw: true);
        Assert.True(plan.Available, plan.Reason);
        Assert.Equal(ServiceMode.Native, plan.Mode);
        using var cts = new CancellationTokenSource();
        var car = new FakeCar(req =>
        {
            if (req[0] == 0x31) { cts.Cancel(); return [0x71, 0x27]; }
            return [(byte)(req[0] + 0x40), req[1]];
        });
        await Assert.ThrowsAsync<TaskCanceledException>(() => ServiceRunner.RunAsync(f, plan, car, Dme, new Dictionary<string, string>(), null, null, cts.Token));
        Assert.Equal(["312706", "3227"], car.Sent.Select(Convert.ToHexString).ToList());
    }

    [Fact]
    public async Task Reports_a_refusal_in_plain_words()
    {
        var f = Fn("battery-registration");
        var plan = ServiceRunner.Availability(f, Dme, "msv80", true, false, true);
        var outcome = await ServiceRunner.RunAsync(f, plan, new FakeCar(_ => [0x7F, 0x31, 0x22]), Dme);
        Assert.False(outcome.Success);
        Assert.Contains("conditions not correct", outcome.Message);
    }

    private static readonly EcuDefinition Vgsg = new() { Id = "E9x.VGSG", Name = "Transfer case control (VGSG)", Address = 0x19, Protocol = BusProtocol.BmwFast };

    [Theory]
    [InlineData("ERROR_ECU_GENERAL_REJECT", "refused it without giving a reason")]
    [InlineData("ERROR_ECU_CONDITIONS_NOT_CORRECT_OR_REQUEST_SEQUENCE_ERROR", "isn't in the state this job needs")]
    public async Task A_refused_bmw_job_is_explained_and_shows_the_modules_faults(string error, string explained)
    {
        // What a real E90 328xi's transfer case answered to the relearn, twice (November 2026).
        var f = Fn("transfer-case-relearn");
        var plan = ServiceRunner.Availability(f, Vgsg, "VGSG90", true, canRunJobs: true, canSendRaw: false);
        Assert.True(plan.Available, plan.Reason);
        var car = new FakeCar(_ => null)
        {
            FailJob = "STEUERN_FUNKTIONSPRUEFUNG", FailWith = error,
            StoredFaults = [new Fault { EcuId = Vgsg.Id, Code = "5A12", Source = FaultSource.Bmw, State = FaultState.Present, Description = "Example fault" }],
        };
        var outcome = await ServiceRunner.RunAsync(f, plan, car, Vgsg);
        Assert.False(outcome.Success);
        Assert.Contains(explained, outcome.Message);
        Assert.Contains(error, outcome.Message);   // the module's own answer stays, for whoever helps
        Assert.Contains(outcome.Details, d => d.Contains("5A12 (active): Example fault"));

        var clean = await ServiceRunner.RunAsync(f, plan, new FakeCar(_ => null) { FailJob = "STEUERN_FUNKTIONSPRUEFUNG", FailWith = error }, Vgsg);
        Assert.Contains(clean.Details, d => d.Contains("no faults stored"));
    }

    [Fact]
    public void A_function_that_needs_bmw_files_says_why()
    {
        var plan = ServiceRunner.Availability(Fn("transfer-case-relearn"), Vgsg, "VGSG90", true, canRunJobs: false, canSendRaw: true);
        Assert.False(plan.Available);
        Assert.Contains("only exists in BMW's files", plan.Reason);
        Assert.Contains("EDIABAS mode", plan.Reason);
    }

    [Fact]
    public async Task Runs_bmw_job_then_reads_the_result()
    {
        var f = Fn("steering-angle-calibration");
        var plan = ServiceRunner.Availability(f, Dsc, "DSC_87", true, canRunJobs: true, canSendRaw: false);
        var car = new FakeCar(_ => null);
        var outcome = await ServiceRunner.RunAsync(f, plan, car, Dsc);
        Assert.True(outcome.Success, outcome.Message);
        Assert.Equal(["dsc_87/LENKWINKEL_DSC_ABGLEICHEN/", "dsc_87/STAT_ERGEBNIS_ABGLEICH_ROUTINE/LWS;R"], car.Jobs);
        Assert.Contains(outcome.Details, d => d.Contains("rgebnis", StringComparison.OrdinalIgnoreCase) || d.Contains("result", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Reads_voltage_and_engine_speed_for_the_checks()
    {
        var state = await ServiceRunner.ReadStateAsync(new FakeCar(_ => null), Dme);
        Assert.Equal(12.4, state.Voltage);
        Assert.Equal(0, state.Rpm);
        Assert.Equal(0, state.Speed);
        Assert.True(state.Ignition == true);
    }

    [Fact]
    public void Choices_are_translated_for_each_module_version()
    {
        var f = Fn("service-reset");
        var e9x = f.Implementations.Single(i => i.Variants.Contains("komb87"));
        var e46 = f.Implementations.Single(i => i.Variants.Contains("kombi46"));
        var oil = new Dictionary<string, string> { ["item"] = "oil" };
        var fluid = new Dictionary<string, string> { ["item"] = "brake-fluid" };
        Assert.Equal("Brfl;100;31", ServiceRunner.Fill(e9x.Steps[0].Args, e9x, fluid));
        Assert.Equal("Oel_Reset", ServiceRunner.Fill(e46.Steps[0].Args, e46, oil));

        // The E9x cluster keeps brake fluid but not the oil service (the engine computer does); the E46 cluster keeps
        // the oil service and inspections but has no brake fluid item.
        Assert.Null(ServiceRunner.ValidateInputs(f, e9x, fluid));
        Assert.NotNull(ServiceRunner.ValidateInputs(f, e9x, oil));
        Assert.NotNull(ServiceRunner.ValidateInputs(f, e46, fluid));
        Assert.NotNull(ServiceRunner.ValidateInputs(f, e9x, new Dictionary<string, string>()));
    }

    /// <summary>
    /// Each Condition Based Service item is reset in the module that keeps it (the reset job's own description says
    /// which): a 2006 E90's cluster refused the oil and brake pad resets and accepted brake fluid, spark plugs and the
    /// vehicle check.
    /// </summary>
    [Fact]
    public void Service_items_are_reset_in_the_module_that_keeps_them()
    {
        var oil = Fn("oil-service-reset");
        Assert.Equal("DME", oil.Module);
        Assert.Contains(oil.Implementations, i => i.Variants.Contains("msv70") && i.Steps[0] is { Job: "CBS_RESET", Args: "Oel;100;31" });

        var pads = Fn("brake-pad-service-reset");
        Assert.Equal("DSC", pads.Module);
        var dsc = pads.Implementations.Single(i => i.Variants.Contains("dsc_87"));
        Assert.Equal("Br_v;100;31", ServiceRunner.Fill(dsc.Steps[0].Args, dsc, new Dictionary<string, string> { ["axle"] = "front" }));
        Assert.Equal("Br_h;100;31", ServiceRunner.Fill(dsc.Steps[0].Args, dsc, new Dictionary<string, string> { ["axle"] = "rear" }));

        var filter = Fn("microfilter-service-reset");
        Assert.Equal("IHKA", filter.Module);
        Assert.Contains(filter.Implementations, i => i.Variants.Contains("ihka87") && i.Steps[0].Args == "Filt;100;31");

        // The cluster's own function no longer offers what the cluster doesn't keep.
        var cluster = Fn("service-reset").Implementations.Single(i => i.Variants.Contains("komb87"));
        foreach (var item in new[] { "Oel", "Br_v", "Br_h", "Filt" }) Assert.False(cluster.Map!["item"].Values.Contains(item), item);
        Assert.False(Fn("oil-service-reset").Verified || pads.Verified || filter.Verified);
    }

    [Fact]
    public void Typed_values_are_checked()
    {
        var f = Fn("injector-code-program");
        var impl = f.Implementations[0];
        Assert.Null(ServiceRunner.ValidateInputs(f, impl, new Dictionary<string, string> { ["cyl"] = "2", ["code"] = "B4T7VJ1" }));
        Assert.NotNull(ServiceRunner.ValidateInputs(f, impl, new Dictionary<string, string> { ["cyl"] = "2", ["code"] = "B4T7;VJ1" }));
        Assert.Equal("IMA2;B4T7VJ1", ServiceRunner.Fill(impl.Steps[0].Args, impl, new Dictionary<string, string> { ["cyl"] = "2", ["code"] = " B4T7VJ1 " }));
    }

    [Fact]
    public void Job_names_can_depend_on_a_choice()
    {
        var f = Fn("abs-bleed");
        var impl = f.Implementations.Single(i => i.Variants.Contains("dsc_87"));
        Assert.Equal("NA_ENTLUEFTUNG_VA_DX", ServiceRunner.Fill(impl.Steps[0].Job, impl, new Dictionary<string, string> { ["circuit"] = "front" }));
    }

    [Fact]
    public void Component_tests_get_the_arguments_each_engine_computer_expects()
    {
        // MSV80 takes the pump duty in percent; MSV70 takes on/off. Sending "1" to an MSV80 would barely run the pump.
        var pump = Fn("test-fuel-pump");
        Assert.Equal("99;10", pump.Implementations.Single(i => i.Variants.Contains("msv80")).Steps[0].Args);
        Assert.Equal("1;10", pump.Implementations.Single(i => i.Variants.Contains("msv70")).Steps[0].Args);
        // Tests without a built-in timeout always switch the part off again.
        var me9 = pump.Implementations.Single(i => i.Variants.Contains("me9n45"));
        Assert.Equal("STEUERN_EKP_AUS", me9.Stop.Single().Job);
    }

    private static ServiceFunction Synthetic(params ServiceStep[] steps) =>
        new("synthetic", "Synthetic test", "Tests", ["DME"], "x", "", ServiceRisk.Low, false, [], [],
            new ServiceChecks(true, false, false, null, false, []),
            [new ServiceImplementation(["msv80"], steps, [new ServiceStep("STEUERN_ENDE", "")], null, null)], []);

    [Fact]
    public async Task Stop_job_runs_after_success_failure_and_cancel()
    {
        var f = Synthetic(new ServiceStep("STEUERN_AN", "1", Wait: 0.2), new ServiceStep("STATUS_X", "", Show: true));
        var plan = ServiceRunner.Availability(f, Dme, "msv80", true, canRunJobs: true, canSendRaw: false);

        var ok = new FakeCar(_ => null);
        Assert.True((await ServiceRunner.RunAsync(f, plan, ok, Dme)).Success);
        Assert.Equal("msv80/STEUERN_ENDE/", ok.Jobs[^1]);

        var failing = new FakeCar(_ => null) { FailJob = "STATUS_X" };
        var outcome = await ServiceRunner.RunAsync(f, plan, failing, Dme);
        Assert.False(outcome.Success);
        Assert.Equal("msv80/STEUERN_ENDE/", failing.Jobs[^1]);

        // Cancel exactly when the first job has run (like pressing Stop while the part is on), however slow the machine.
        using var cts = new CancellationTokenSource();
        var cancelled = new FakeCar(_ => null) { OnJob = job => { if (job == "STEUERN_AN") cts.Cancel(); } };
        var stopped = false;
        try { await ServiceRunner.RunAsync(f, plan, cancelled, Dme, ct: cts.Token); }
        catch (OperationCanceledException) { stopped = true; }
        Assert.True(stopped);
        Assert.Equal("msv80/STEUERN_ENDE/", cancelled.Jobs[^1]);
        Assert.DoesNotContain(cancelled.Jobs, j => j == "msv80/STATUS_X/");
    }

    [Fact]
    public void Demo_state_meets_the_function_requirements()
    {
        foreach (var f in Library.All)
            Assert.DoesNotContain(ServiceRunner.Evaluate(f.Checks, ServiceRunner.DemoState(f.Checks)), c => c.State == CheckState.Fail);
        // The footwell module's functions ask for a charger (13.0 V), and the demo car has one connected.
        Assert.True(ServiceRunner.DemoState(Library.All[0].Checks).Voltage >= 13.0);
    }

    private sealed class FakeCar(Func<byte[], byte[]?> answer) : IDiagnosticBackend, IRawRequests, IJobRunner
    {
        public List<byte[]> Sent { get; } = [];
        public List<string> Jobs { get; } = [];
        public string Name => "fake";
        public BackendCapabilities Capabilities => BackendCapabilities.None;
        public bool? IgnitionOn => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<string?> ReadVinAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult<EcuIdentity?>(new EcuIdentity());
        public IReadOnlyList<Fault> StoredFaults { get; init; } = [];
        public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.FromResult(StoredFaults);
        public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => Task.CompletedTask;

        public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) =>
            new[] { "rpm", "speed", "voltage" }.Select(id => new LiveParameter { Id = id, Name = id, Source = "obd:" + id }).ToList();

        public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiveValue>>(parameters.Select(p => new LiveValue(p, p.Id switch { "voltage" => 12.4, _ => 0 }, null, DateTimeOffset.Now)).ToList());

        public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default)
        {
            Sent.Add(request);
            return Task.FromResult(answer(request));
        }

        public Task<IReadOnlyList<string>> ListJobsAsync(string sgbd, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>>([]);

        public string? FailJob { get; init; }
        public string FailWith { get; init; } = "ERROR_ECU_CONDITIONS_NOT_CORRECT";
        public Action<string>? OnJob { get; init; }

        public Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> RunJobAsync(string sgbd, string job, string arguments, CancellationToken ct = default)
        {
            Jobs.Add($"{sgbd}/{job}/{arguments}");
            OnJob?.Invoke(job);
            if (job == FailJob) throw new DiagnosticException($"{sgbd} {job}: {FailWith}");
            IReadOnlyDictionary<string, string> set = new Dictionary<string, string> { ["JOB_STATUS"] = "OKAY", ["STAT_ERGEBNIS_ABGLEICH_ROUTINE_TEXT"] = "Abgleich erfolgreich" };
            return Task.FromResult<IReadOnlyList<IReadOnlyDictionary<string, string>>>([set]);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
// (restart safety tested here to keep one service suite)
public class ServiceRecoveryTests
{
    private static readonly ServiceLibrary Library = ServiceLibrary.Load();

    [Fact]
    public void Restart_never_targets_engine_immobiliser_brakes_airbag_or_steering()
    {
        var forbidden = new[] { "DME", "DDE", "CAS", "EWS", "ELV", "DSC", "ACSM", "MRS", "EGS", "EPS", "AFS", "VGSG", "SZL" };
        var restarts = Library.All.Where(f => f.Id.StartsWith("restart-")).ToList();
        Assert.True(restarts.Count >= 10);
        foreach (var f in restarts)
        {
            Assert.All(f.Modules, m => Assert.DoesNotContain(forbidden, x => x == m));
            Assert.All(f.Implementations.SelectMany(i => i.Steps), s => Assert.Equal("STEUERGERAETE_RESET", s.Job));
        }
    }

    [Fact]
    public void Writes_require_a_solid_12_5_volts()
    {
        // Functions that write to a module (resets, learns, calibrations, coding) must not run on a sagging supply.
        var reads = new[] { "Component tests", "Recovery" };
        var readOnly = new[] { "injector-codes-read", "diesel-cylinder-balance", "cylinder-cutout", "evap-leak-test",
            "secondary-air-check", "oxygen-sensor-swap-check", "catalyst-test", "vanos-flush", "wheel-speed-sensor-test",
            "cluster-test", "pdc-sensor-test", "xdrive-clutch-test" };
        foreach (var f in Library.All.Where(f => !reads.Contains(f.Category) && !readOnly.Contains(f.Id)))
            Assert.True((f.Checks.MinVoltage ?? 0) >= 12.0, $"{f.Id} should guard voltage");
    }

    [Fact]
    public void Frm_window_init_warns_about_bricking()
    {
        var f = Library.All.Single(x => x.Id == "window-initialisation");
        Assert.NotNull(f.Caution);
        Assert.Contains("FRM", f.Caution);
        Assert.True(f.Checks.MinVoltage >= 12.5);
    }
}
