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

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Data;

public enum ServiceRisk { Low, Medium, High }

/// <summary>What Klemme15 checks before a service function may run.</summary>
public sealed record ServiceChecks(bool Ignition, bool EngineOff, bool EngineRunning, double? MinVoltage, bool Stationary, IReadOnlyList<string> Confirm);

/// <summary>One BMW job in a procedure. <c>{input}</c> in the job name or arguments is replaced by the user's choice.</summary>
/// <param name="Wait">Seconds to wait after the job (while a part runs or a module learns).</param>
/// <param name="Show">Whether the job's results are shown to the user.</param>
/// <param name="Say">What the user sees while this step runs.</param>
public sealed record ServiceStep(string Job, string Args, double Wait = 0, bool Show = false, string? Say = null);

/// <summary>
/// How to run a function on some module variants: BMW's jobs in order (EDIABAS mode), jobs that always run afterwards
/// to hand the part back to the module (even after a failure or cancel), and/or a documented raw request (native).
/// <paramref name="Map"/> translates a choice into the value these variants expect ("oil" → "Oel").
/// </summary>
public sealed record ServiceImplementation(IReadOnlyList<string> Variants, IReadOnlyList<ServiceStep> Steps, IReadOnlyList<ServiceStep> Stop,
    byte[]? Native, byte[]? Expect, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Map = null,
    IReadOnlyList<NativeStep>? NativeSteps = null, IReadOnlyList<byte[]>? NativeStop = null)
{
    /// <summary>The raw requests Klemme15 sends itself (no BMW files needed), in order. Empty when there are none.</summary>
    public IReadOnlyList<NativeStep> NativeSequence =>
        NativeSteps is { Count: > 0 } steps ? steps : Native is { } one ? [new NativeStep(one, Expect)] : [];

    /// <summary>Requests that always follow the native sequence (even after a failure or cancel) to hand the part back.</summary>
    public IReadOnlyList<byte[]> NativeStopRequests => NativeStop ?? [];

    /// <summary>The main job (first step).</summary>
    public string? Job => Steps.Count > 0 ? Steps[0].Job : null;

    /// <summary>Whether a choice is possible on these variants (a value missing from <see cref="Map"/> isn't).</summary>
    public bool Supports(string input, string value) =>
        Map is null || !Map.TryGetValue(input, out var m) || m.ContainsKey(value);
}

/// <summary>One documented request Klemme15 sends itself. <paramref name="Show"/> shows the reply's data bytes.</summary>
public sealed record NativeStep(byte[] Send, byte[]? Expect, double Wait = 0, bool Show = false, string? Say = null);

public sealed record ServiceChoice(string Value, string Label);

/// <summary>Something the user picks or types before running: which service item, which cylinder, an injector code.</summary>
public sealed record ServiceInput(string Id, string Label, bool IsChoice, IReadOnlyList<ServiceChoice> Choices, string? Pattern, string? Hint);

public sealed record ServiceFunction(
    string Id, string Title, string Category, IReadOnlyList<string> Modules, string Summary, string When, ServiceRisk Risk, bool Verified,
    IReadOnlyList<string> Before, IReadOnlyList<string> After, ServiceChecks Checks, IReadOnlyList<ServiceImplementation> Implementations,
    IReadOnlyList<ServiceInput> Inputs, string? Duration = null, string? Caution = null, IReadOnlyList<string>? ConfirmedOn = null)
{
    /// <summary>Real cars it has been confirmed on so far (e.g. "MSV70 (N52), E90 325i, October 2026").</summary>
    public IReadOnlyList<string> Confirmations => ConfirmedOn ?? [];

    /// <summary>The main module's short name ("DME").</summary>
    public string Module => Modules.Count > 0 ? Modules[0] : "";
}

public enum ServiceMode { Ediabas, Native, Demo }

/// <summary>Whether a function can run on this car right now, and how.</summary>
public sealed record ServiceAvailability(bool Available, string Reason, ServiceImplementation? Implementation = null, ServiceMode Mode = ServiceMode.Ediabas, string? Variant = null);

public enum CheckState { Pass, Fail, Unknown }

/// <summary>One requirement and whether it is met. Unknown measurements must be confirmed by the user instead.</summary>
public sealed record CheckResult(string Text, CheckState State, string? Detail = null);

/// <summary>What Klemme15 could measure about the car just before running a function.</summary>
public sealed record VehicleState(double? Voltage, double? Rpm, double? Speed, bool? Ignition);

/// <param name="CutOff">The cable or the computer stopped mid-job (as opposed to the module answering "no").</param>
public sealed record ServiceOutcome(bool Success, string Message, IReadOnlyList<string> Details, bool CutOff = false)
{
    /// <summary>In EDIABAS mode, what BMW's jobs sent to the module and what it answered, ready to share (VIN removed).</summary>
    public ServiceCapture? Capture { get; init; }

    /// <summary>Whether an exception means the connection itself went away: the cable, the port, or no answer at all.</summary>
    public static bool IsCutOff(Exception e) => e is TimeoutException
        || e.InnerException is IOException or TimeoutException or UnauthorizedAccessException or InvalidOperationException;
}

/// <summary>Klemme15's catalog of service functions (db/service.json).</summary>
public sealed class ServiceLibrary
{
    public IReadOnlyList<ServiceFunction> All { get; }

    private ServiceLibrary(IReadOnlyList<ServiceFunction> all) => All = all;

    public static ServiceLibrary Load()
    {
        using var doc = DbText.OpenBuiltIn("service.json");
        if (doc is null) return new ServiceLibrary([]);
        static IReadOnlyList<string> List(JsonElement e, string name) =>
            e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
        static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;
        static byte[]? Hex(string? s) => string.IsNullOrWhiteSpace(s) ? null : Convert.FromHexString(s.Replace(" ", ""));
        static ServiceStep Step(JsonElement e) => new(Str(e, "job")!, Str(e, "args") ?? "",
            e.TryGetProperty("wait", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : 0, Bool(e, "show"), Str(e, "say"));

        var list = new List<ServiceFunction>();
        foreach (var f in doc.RootElement.GetProperty("functions").EnumerateArray())
        {
            var c = f.GetProperty("checks");
            var checks = new ServiceChecks(Bool(c, "ignition"), Bool(c, "engineOff"), Bool(c, "engineRunning"),
                c.TryGetProperty("minVoltage", out var mv) && mv.ValueKind == JsonValueKind.Number ? mv.GetDouble() : null,
                Bool(c, "stationary"), List(c, "confirm"));
            var impls = f.GetProperty("implementations").EnumerateArray().Select(i =>
            {
                var steps = new List<ServiceStep>();
                if (Str(i, "job") is { } job) steps.Add(new ServiceStep(job, Str(i, "args") ?? "", Show: Str(i, "resultJob") is null));
                if (Str(i, "resultJob") is { } rj) steps.Add(new ServiceStep(rj, Str(i, "resultArgs") ?? "", Show: true));
                if (i.TryGetProperty("steps", out var st)) steps.AddRange(st.EnumerateArray().Select(Step));
                var stop = i.TryGetProperty("stop", out var sp) ? sp.EnumerateArray().Select(Step).ToList() : [];
                Dictionary<string, IReadOnlyDictionary<string, string>>? map = null;
                if (i.TryGetProperty("map", out var mp))
                    map = mp.EnumerateObject().ToDictionary(p => p.Name,
                        p => (IReadOnlyDictionary<string, string>)p.Value.EnumerateObject().ToDictionary(q => q.Name, q => q.Value.GetString()!));
                var nativeSteps = i.TryGetProperty("nativeSteps", out var ns)
                    ? ns.EnumerateArray().Select(x => new NativeStep(Hex(Str(x, "send"))!, Hex(Str(x, "expect")),
                        x.TryGetProperty("wait", out var nw) && nw.ValueKind == JsonValueKind.Number ? nw.GetDouble() : 0, Bool(x, "show"), Str(x, "say"))).ToList()
                    : null;
                var nativeStop = i.TryGetProperty("nativeStop", out var nst) ? nst.EnumerateArray().Select(x => Hex(x.GetString())!).ToList() : null;
                return new ServiceImplementation(List(i, "variants").Select(v => v.ToLowerInvariant()).ToList(), steps, stop,
                    Hex(Str(i, "native")), Hex(Str(i, "expect")), map, nativeSteps, nativeStop);
            }).ToList();
            var modules = f.GetProperty("module") is { ValueKind: JsonValueKind.Array } ma
                ? ma.EnumerateArray().Select(x => x.GetString()!).ToList()
                : [f.GetProperty("module").GetString()!];
            var inputs = f.TryGetProperty("inputs", out var ins)
                ? ins.EnumerateArray().Select(x => new ServiceInput(Str(x, "id")!, Str(x, "label")!, Str(x, "type") != "text",
                    x.TryGetProperty("choices", out var ch) ? ch.EnumerateArray().Select(c => new ServiceChoice(Str(c, "value")!, Str(c, "label")!)).ToList() : [],
                    Str(x, "pattern"), Str(x, "hint"))).ToList()
                : [];
            list.Add(new ServiceFunction(
                Str(f, "id")!, Str(f, "title")!, Str(f, "category") ?? "Other", modules, Str(f, "summary")!, Str(f, "when") ?? "",
                Enum.Parse<ServiceRisk>(Str(f, "risk") ?? "high", ignoreCase: true), Bool(f, "verified"),
                List(f, "before"), List(f, "after"), checks, impls, inputs, Str(f, "duration"), Str(f, "caution"), List(f, "confirmedOn")));
        }
        return new ServiceLibrary(list);
    }
}

/// <summary>Decides whether a function may run, checks the car, runs it and reports what happened.</summary>
public static class ServiceRunner
{
    /// <summary>The car's module a function talks to ("DME" → "E9x.DME"; the engine computer for DME/DDE).</summary>
    public static EcuDefinition? ModuleFor(ServiceFunction f, IEnumerable<EcuDefinition> modules)
    {
        var list = modules.ToList();
        foreach (var name in f.Modules)
            if (list.FirstOrDefault(m => m.Id.Equals(name, StringComparison.OrdinalIgnoreCase)
                                         || m.Id.EndsWith("." + name, StringComparison.OrdinalIgnoreCase)) is { } found)
                return found;
        return f.Modules.Any(n => n is "DME" or "DDE") ? list.FirstOrDefault(m => m.IsEngine) : null;
    }

    /// <param name="variant">The module's variant: the name the module reported (EDIABAS mode) or the most likely one (native).</param>
    /// <param name="answered">Whether the module answered the last quick test.</param>
    /// <param name="diesel">The car's engine is a diesel (null when unknown): the demo car hides engine functions for the other fuel.</param>
    public static ServiceAvailability Availability(ServiceFunction f, EcuDefinition? ecu, string? variant, bool answered,
        bool canRunJobs, bool canSendRaw, bool demo = false, bool? diesel = null)
    {
        if (demo && ecu is not null && f.Implementations.Count > 0)
        {
            if (!answered) return new(false, DbText.F("The demo car has no {0}.", ecu.Name));
            if (diesel is { } d && ecu.IsEngine && !f.Implementations.SelectMany(i => i.Variants).Any(v => IsDieselVariant(v) == d))
                return new(false, d ? DbText.T("Only for petrol engines.") : DbText.T("Only for diesel engines."));
            var first = f.Implementations[0];
            return new(true, DbText.T("Demo car: nothing is sent, the result is made up."), first, ServiceMode.Demo, variant?.ToLowerInvariant() ?? first.Variants.FirstOrDefault() ?? "demo");
        }
        if (ecu is null) return new(false, DbText.F("This car family has no {0} module in Klemme15's list.", f.Module));
        if (!answered) return new(false, DbText.F("Run the quick test first: {0} has to answer.", ecu.Name));
        if (variant is null) return new(false, $"{ecu.Name}'s version isn't known yet. Run the quick test (and download the fault database) first.");
        var v = variant.ToLowerInvariant();
        var impl = f.Implementations.FirstOrDefault(i => i.Variants.Contains(v));
        if (impl is null) return new(false, DbText.F("Not available for {0} version {1} yet.", ecu.Name, variant.ToUpperInvariant()));
        if (canRunJobs && impl.Job is not null) return new(true, DbText.F("Runs BMW's own procedure for {0} from your BMW files.", variant.ToUpperInvariant()), impl, ServiceMode.Ediabas, v);
        if (canSendRaw && impl.NativeSequence.Count > 0) return new(true, DbText.T("Runs without BMW files (Klemme15 sends the documented request itself)."), impl, ServiceMode.Native, v);
        return new(false, impl.Job is not null
            ? DbText.T("This one is BMW's own procedure, which only exists in BMW's files, so it needs EDIABAS mode: tick \"Use my own BMW files (EDIABAS mode)\" in the Garage and connect again.")
            : DbText.T("Not available with this connection."));
    }

    /// <summary>BMW's diesel engine computer variants start with "d" and a digit (D50M57A0, D73N57B0) or "dde".</summary>
    public static bool IsDieselVariant(string variant) =>
        variant.Length > 1 && (variant[0] is 'd' or 'D') && (char.IsDigit(variant[1]) || variant.StartsWith("dde", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Reads voltage, engine speed and road speed where the connection allows: the standard OBD values, then BMW's own
    /// measurement values (many BMW engine computers don't answer the OBD voltage request), then BMW's status jobs in
    /// EDIABAS mode. Unknown values stay null and must be confirmed by the user.
    /// </summary>
    public static async Task<VehicleState> ReadStateAsync(IDiagnosticBackend backend, EcuDefinition? engine,
        IMeasurementReader? measurements = null, CancellationToken ct = default)
    {
        double? voltage = null, rpm = null, speed = null;
        if (engine is not null)
        {
            try
            {
                var read = await new EngineSignals(backend, engine, measurements).ReadAsync(["voltage", "rpm", "speed"], ct);
                if (read.TryGetValue("voltage", out var v)) voltage = v;
                if (read.TryGetValue("rpm", out var r)) rpm = r;
                if (read.TryGetValue("speed", out var sp)) speed = sp;
            }
            catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException) { }

            // EDIABAS mode: the engine computer's own jobs, where it has them.
            if (backend is IJobRunner jobs)
            {
                voltage ??= await JobNumber(jobs, engine, "STATUS_UBATT", ct);
                rpm ??= await JobNumber(jobs, engine, "STATUS_MOTORDREHZAHL", ct);
            }
        }
        // A voltage that can't be a car battery's (a damaged answer, a sensor fault) counts as "couldn't be read".
        return new VehicleState(WriteGuard.Plausible(voltage), rpm, speed, backend.IgnitionOn);
    }

    private static async Task<double?> JobNumber(IJobRunner jobs, EcuDefinition engine, string job, CancellationToken ct)
    {
        try
        {
            var sgbd = engine.Sgbd.FirstOrDefault() ?? $"D_{engine.Address:X4}";
            foreach (var set in await jobs.RunJobAsync(sgbd, job, "", ct))
                foreach (var (k, v) in set)
                    if (k.EndsWith("_WERT", StringComparison.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        return d;
        }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException) { }
        return null;
    }

    /// <summary>A made-up car state for the demo car that meets the function's requirements.</summary>
    public static VehicleState DemoState(ServiceChecks checks) => new(12.6, checks.EngineRunning ? 760 : 0, 0, true);

    /// <summary>Evaluates the measurable requirements. Unknown means the user has to confirm it by hand.</summary>
    public static IReadOnlyList<CheckResult> Evaluate(ServiceChecks checks, VehicleState s)
    {
        var list = new List<CheckResult>();
        if (checks.Ignition)
            list.Add(s.Ignition switch
            {
                true => new(DbText.T("Ignition on"), CheckState.Pass),
                false => new(DbText.T("Ignition on"), CheckState.Fail, DbText.T("The cable reports the ignition is off.")),
                _ => new(DbText.T("Ignition on"), CheckState.Unknown, DbText.T("Klemme15 can't see this with your cable: confirm it.")),
            });
        if (checks.EngineOff)
            list.Add(s.Rpm switch
            {
                null => new(DbText.T("Engine off"), CheckState.Unknown, DbText.T("Engine speed couldn't be read: confirm the engine is off.")),
                0 => new(DbText.T("Engine off"), CheckState.Pass),
                var r => new(DbText.T("Engine off"), CheckState.Fail, DbText.F("The engine is running ({0:0} rpm).", r)),
            });
        if (checks.EngineRunning)
            list.Add(s.Rpm switch
            {
                null => new(DbText.T("Engine running"), CheckState.Unknown, DbText.T("Engine speed couldn't be read: confirm the engine is running.")),
                > 300 => new(DbText.T("Engine running"), CheckState.Pass),
                _ => new(DbText.T("Engine running"), CheckState.Fail, DbText.T("Start the engine first.")),
            });
        if (checks.MinVoltage is { } min)
            list.Add(s.Voltage switch
            {
                null => new(DbText.F("Battery at least {0:0.0} V", min), CheckState.Unknown, DbText.T("Voltage couldn't be read: check it with a meter or connect a charger.")),
                var v when v >= min => new(DbText.F("Battery at least {0:0.0} V", min), CheckState.Pass, DbText.F("{0:0.0} V", v)),
                var v => new(DbText.F("Battery at least {0:0.0} V", min), CheckState.Fail, DbText.F("{0:0.0} V: charge the battery or connect a charger.", v)),
            });
        if (checks.Stationary)
            list.Add(s.Speed switch
            {
                null => new(DbText.T("Car stationary"), CheckState.Unknown, DbText.T("Road speed couldn't be read: confirm the car is parked.")),
                0 => new(DbText.T("Car stationary"), CheckState.Pass),
                _ => new(DbText.T("Car stationary"), CheckState.Fail, DbText.T("The car is moving.")),
            });
        return list;
    }

    /// <summary>
    /// Whether the car still meets the requirements at the moment a function starts; the reason when it doesn't. Between
    /// the check and the start someone may have started the engine, or the battery may have dropped.
    /// </summary>
    /// <param name="now">The requirements evaluated again just before starting.</param>
    /// <param name="confirmed">The requirements Klemme15 couldn't measure and the owner confirmed by hand.</param>
    public static string? NoLongerReady(IEnumerable<CheckResult> now, IReadOnlySet<string> confirmed)
    {
        foreach (var c in now)
        {
            if (c.State == CheckState.Fail) return c.Detail is null ? DbText.F("{0}: this has changed since the check. Check the car again.", c.Text) : $"{c.Text}: {c.Detail}";
            if (c.State == CheckState.Unknown && !confirmed.Contains(c.Text)) return DbText.F("{0}: this has changed since the check. Check the car again.", c.Text);
        }
        return null;
    }

    /// <summary>Unverified functions run only when the user has switched on experimental service functions.</summary>
    public static bool Allowed(ServiceFunction f, bool experimentalEnabled) => f.Verified || experimentalEnabled;

    /// <summary>Checks the user's choices and typed values; null when they're fine for this implementation.</summary>
    public static string? ValidateInputs(ServiceFunction f, ServiceImplementation? impl, IReadOnlyDictionary<string, string> values)
    {
        foreach (var input in f.Inputs)
        {
            if (!values.TryGetValue(input.Id, out var v) || string.IsNullOrWhiteSpace(v)) return DbText.F("Choose or enter: {0}.", input.Label);
            if (input.IsChoice && input.Choices.All(c => c.Value != v)) return CoreText.F($"'{v}' isn't one of the choices for {input.Label}.");
            if (!input.IsChoice && input.Pattern is { } pattern && !System.Text.RegularExpressions.Regex.IsMatch(v.Trim(), pattern))
                return (input.Hint is null ? DbText.F("That doesn't look right for {0}.", input.Label) : DbText.F("That doesn't look right for {0}: {1}", input.Label, input.Hint));
            if (impl is not null && !impl.Supports(input.Id, v))
                return CoreText.F($"'{input.Choices.FirstOrDefault(c => c.Value == v)?.Label ?? v}' isn't available on this module version.");
        }
        return null;
    }

    /// <summary>Replaces {input} placeholders with the user's values, translated through the implementation's map.</summary>
    public static string Fill(string template, ServiceImplementation impl, IReadOnlyDictionary<string, string> values) =>
        System.Text.RegularExpressions.Regex.Replace(template, @"\{(\w+)\}", m =>
        {
            var id = m.Groups[1].Value;
            if (!values.TryGetValue(id, out var v)) return m.Value;
            v = v.Trim();
            return impl.Map is not null && impl.Map.TryGetValue(id, out var map) && map.TryGetValue(v, out var mapped) ? mapped : v;
        });

    /// <summary>Results not worth showing: protocol bytes, addresses and status flags.</summary>
    private static bool Hidden(string key) =>
        key.StartsWith('_') || key is "VARIANTE" or "JOB_STATUS" or "RESP_CODE" or "ID_SG_ADR" or "STAT_ID_SG_ADR" or "TELEGRAMM" or "TELEGRAMM_ANF" or "TELEGRAMM_ANT"
        || key.StartsWith("ECU_ADR", StringComparison.Ordinal) || key.EndsWith("_EINH", StringComparison.Ordinal);

    /// <summary>Runs the function once. Every request and reply also goes to the traffic log.</summary>
    public static Task<ServiceOutcome> RunAsync(ServiceFunction f, ServiceAvailability plan, IDiagnosticBackend backend, EcuDefinition ecu,
        TrafficLog? log = null, CancellationToken ct = default) =>
        RunAsync(f, plan, backend, ecu, new Dictionary<string, string>(), null, log, ct);

    /// <summary>
    /// Runs the function once with the user's choices; <paramref name="progress"/> gets what's happening now. In EDIABAS
    /// mode the telegrams BMW's jobs send are recorded too, so the owner can share them (see docs/CAPTURES.md).
    /// </summary>
    public static async Task<ServiceOutcome> RunAsync(ServiceFunction f, ServiceAvailability plan, IDiagnosticBackend backend, EcuDefinition ecu,
        IReadOnlyDictionary<string, string> inputs, IProgress<string>? progress, TrafficLog? log = null, CancellationToken ct = default)
    {
        if (plan.Mode != ServiceMode.Ediabas || backend is not IRequestCapture recorder || plan.Implementation is not { } impl || plan.Variant is null)
            return await RunCoreAsync(f, plan, backend, ecu, inputs, progress, log, ct);
        ServiceOutcome outcome;
        IReadOnlyList<CapturedExchange> exchanges;
        using (var capture = recorder.StartCapture())
        {
            outcome = await RunCoreAsync(f, plan, backend, ecu, inputs, progress, log, ct);
            exchanges = capture.Exchanges;
        }
        if (exchanges.Count == 0) return outcome;
        var jobs = impl.Steps.Concat(impl.Stop).Select(s => $"{Fill(s.Job, impl, inputs)} {Fill(s.Args, impl, inputs)}".Trim()).ToList();
        var version = typeof(ServiceRunner).Assembly.GetName().Version?.ToString(3) ?? "";
        var shared = ServiceCapture.From(f, plan.Variant, ecu, jobs, inputs, outcome, exchanges, version);
        log?.Note($"  -> captured {shared.Requests.Count} request(s) to {ecu.Name}");
        return outcome with { Capture = shared };
    }

    /// <summary>Whether the requests that switch a part off and hand it back were confirmed.</summary>
    private sealed class HandBack { public bool Unconfirmed, CutOff; }

    private static async Task<ServiceOutcome> RunCoreAsync(ServiceFunction f, ServiceAvailability plan, IDiagnosticBackend backend, EcuDefinition ecu,
        IReadOnlyDictionary<string, string> inputs, IProgress<string>? progress, TrafficLog? log, CancellationToken ct)
    {
        var end = new HandBack();
        var warning = DbText.T("The module didn't confirm the last step, which switches the part off and hands it back. If something is still running, switch the ignition off.");
        try
        {
            var outcome = await RunStepsAsync(f, plan, backend, ecu, inputs, progress, log, end, ct);
            return end.Unconfirmed ? outcome with { Message = $"{outcome.Message} {warning}", CutOff = outcome.CutOff || end.CutOff } : outcome;
        }
        catch (OperationCanceledException) when (end.Unconfirmed)
        {
            return new(false, $"{DbText.T("Stopped.")} {warning}", [], end.CutOff);
        }
    }

    private static async Task<ServiceOutcome> RunStepsAsync(ServiceFunction f, ServiceAvailability plan, IDiagnosticBackend backend, EcuDefinition ecu,
        IReadOnlyDictionary<string, string> inputs, IProgress<string>? progress, TrafficLog? log, HandBack end, CancellationToken ct)
    {
        if (!plan.Available || plan.Implementation is not { } impl || plan.Variant is null)
            return new(false, plan.Reason, []);
        if (ValidateInputs(f, plan.Mode == ServiceMode.Demo ? null : impl, inputs) is { } problem)
            return new(false, problem, []);
        log?.Note($"Service function '{f.Title}' on {ecu.Name} ({plan.Variant.ToUpperInvariant()}, {plan.Mode})"
                  + (inputs.Count > 0 ? $" with {string.Join(", ", inputs.Select(kv => $"{kv.Key}={kv.Value}"))}" : ""));
        var details = new List<string>();
        var jobs = backend as IJobRunner;
        var started = false;
        try
        {
            if (plan.Mode == ServiceMode.Demo)
            {
                foreach (var step in impl.Steps)
                {
                    progress?.Report(step.Say ?? DbText.F("Running {0}...", step.Job));
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(step.Wait, 0.5, 2)), ct);
                }
            }
            else if (plan.Mode == ServiceMode.Ediabas)
            {
                if (jobs is null) throw new DiagnosticException(DbText.T("This connection can't run BMW's jobs."));
                for (var i = 0; i < impl.Steps.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var step = impl.Steps[i];
                    var job = Fill(step.Job, impl, inputs);
                    var args = Fill(step.Args, impl, inputs);
                    progress?.Report(step.Say ?? (impl.Steps.Count > 1 ? DbText.F("Step {0} of {1}: {2}", i + 1, impl.Steps.Count, job) : DbText.F("Running {0}...", job)));
                    started = true;
                    var sets = await jobs.RunJobAsync(plan.Variant, job, args, ct);
                    var show = step.Show || (i == impl.Steps.Count - 1 && !impl.Steps.Any(s => s.Show));
                    if (show)
                    {
                        var shown = 0;
                        foreach (var set in sets)
                            foreach (var (k, v) in set)
                                if (!Hidden(k) && !string.IsNullOrWhiteSpace(v))
                                {
                                    details.Add($"{ReadingLabels.ResultLabel(k, null)}: {ReadingLabels.ValueText(v)}");
                                    shown++;
                                }
                        if (shown == 0) details.Add($"{job}: OKAY");
                    }
                    else details.Add($"{job}: OKAY");
                    ct.ThrowIfCancellationRequested();
                    if (step.Wait > 0)
                    {
                        var until = DateTime.UtcNow.AddSeconds(step.Wait);
                        while (DateTime.UtcNow < until)
                        {
                            var left = (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds);
                            progress?.Report(CoreText.F($"{step.Say ?? CoreText.T("Running")} ({left} s left)"));
                            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, Math.Max(50, (until - DateTime.UtcNow).TotalMilliseconds))), ct);
                        }
                    }
                }
            }
            else
            {
                var raw = backend as IRawRequests ?? throw new DiagnosticException(DbText.T("This connection can't send the request."));
                var sequence = impl.NativeSequence;
                for (var i = 0; i < sequence.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var step = sequence[i];
                    progress?.Report(step.Say ?? (sequence.Count > 1 ? DbText.F("Step {0} of {1}", i + 1, sequence.Count) : DbText.T("Sending the request...")));
                    started = true;
                    var reply = await raw.RequestAsync(ecu, step.Send, ct) ?? throw new DiagnosticException(DbText.T("No reply from the module."));
                    details.Add(CoreText.F($"Sent {Convert.ToHexString(step.Send)}, reply {Convert.ToHexString(reply)}"));
                    if (reply.Length >= 3 && reply[0] == 0x7F)
                        throw new RefusedException(ModuleRefusals.FromCode(reply[2]), DbText.F("The module refused ({0}).", NegativeResponse(reply[2])));
                    if (step.Expect is { } expect && !reply.AsSpan().StartsWith(expect))
                        throw new DiagnosticException(DbText.T("The module's reply wasn't the expected confirmation."));
                    if (step.Show && reply.Length > step.Send.Length)
                        details.Add(CoreText.F($"Module reports: {Convert.ToHexString(reply.AsSpan(Math.Min(reply.Length, step.Send.Length)))}"));
                    if (step.Wait > 0)
                    {
                        var until = DateTime.UtcNow.AddSeconds(step.Wait);
                        while (DateTime.UtcNow < until)
                        {
                            var left = (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds);
                            progress?.Report(CoreText.F($"{step.Say ?? CoreText.T("Running")} ({left} s left)"));
                            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, Math.Max(50, (until - DateTime.UtcNow).TotalMilliseconds))), ct);
                        }
                    }
                }
            }
            log?.Note($"  -> done: {string.Join("; ", details)}");
            return new(true, plan.Mode == ServiceMode.Demo ? DbText.T("Done.") : DbText.T("Done. The module confirmed every step."), details);
        }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
        {
            log?.Note($"  -> failed: {e.Message}");
            var kind = e is RefusedException refused ? refused.Kind : ModuleRefusals.Classify(e.Message);
            var message = ModuleRefusals.Explain(kind, ecu.Name) is { } plain ? DbText.F("{0} (The module's answer: {1})", plain, e.Message) : e.Message;
            // When the car's state is the likely reason, show what the module has stored: it is often the answer.
            if (ModuleRefusals.StateRelated(kind) && !ct.IsCancellationRequested)
                details.AddRange(await StoredFaultsAsync(backend, ecu, log));
            return new(false, message, details, ServiceOutcome.IsCutOff(e));
        }
        finally
        {
            // Always hand the part back to the module, even after a failure or when the user stopped the test.
            if (started && plan.Mode == ServiceMode.Native && backend is IRawRequests stopRaw)
                foreach (var stop in impl.NativeStopRequests)
                    await SendStopAsync(Convert.ToHexString(stop), async () =>
                    {
                        var reply = await stopRaw.RequestAsync(ecu, stop, CancellationToken.None);
                        log?.Note($"  -> ended with {Convert.ToHexString(stop)} (reply {(reply is null ? "none" : Convert.ToHexString(reply))})");
                        return reply is null ? RefusalKind.NoAnswer : reply.Length >= 3 && reply[0] == 0x7F ? RefusalKind.GeneralReject : RefusalKind.None;
                    }, end, log, ct.IsCancellationRequested);
            if (started && jobs is not null && plan.Mode == ServiceMode.Ediabas)
                foreach (var stop in impl.Stop)
                    await SendStopAsync(stop.Job, async () =>
                    {
                        await jobs.RunJobAsync(plan.Variant, Fill(stop.Job, impl, inputs), Fill(stop.Args, impl, inputs), CancellationToken.None);
                        log?.Note($"  -> ended with {stop.Job}");
                        return RefusalKind.None;
                    }, end, log, ct.IsCancellationRequested);
        }
    }

    /// <summary>
    /// Sends one switch-off, a second time when nothing came back. Notes when it wasn't confirmed: always when there was
    /// no answer, and after Stop also when the module refused. (A module that refuses it after the job ended normally, or
    /// never started, has nothing left to switch off.)
    /// </summary>
    private static async Task SendStopAsync(string name, Func<Task<RefusalKind>> send, HandBack end, TrafficLog? log, bool stopped)
    {
        for (var attempt = 1; ; attempt++)
        {
            RefusalKind answer;
            var cutOff = false;
            try { answer = await send(); }
            catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
            {
                log?.Note($"  -> {name} failed: {e.Message}");
                cutOff = ServiceOutcome.IsCutOff(e);
                answer = cutOff ? RefusalKind.NoAnswer : ModuleRefusals.Classify(e.Message) is var kind and not RefusalKind.None ? kind : RefusalKind.GeneralReject;
            }
            if (answer == RefusalKind.None) return;
            if (answer == RefusalKind.NoAnswer && attempt == 1) continue;
            end.Unconfirmed |= stopped || answer == RefusalKind.NoAnswer;
            end.CutOff |= cutOff;
            return;
        }
    }

    private sealed class RefusedException(RefusalKind kind, string message) : DiagnosticException(message)
    {
        public RefusalKind Kind { get; } = kind;
    }

    /// <summary>The module's stored faults as lines for the result, or a line saying it couldn't be read. Never throws.</summary>
    private static async Task<IReadOnlyList<string>> StoredFaultsAsync(IDiagnosticBackend backend, EcuDefinition ecu, TrafficLog? log)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var faults = (await backend.ReadFaultsAsync(ecu, cts.Token)).Where(f => !f.IsInfo).ToList();
            log?.Note($"  -> {ecu.Name} has {faults.Count} stored fault(s)");
            if (faults.Count == 0) return [DbText.F("The {0} has no faults stored, so check the conditions under 'Before you start'.", ecu.Name)];
            var lines = new List<string> { DbText.F("Faults stored in the {0} (deal with these first; the Faults page explains them):", ecu.Name) };
            lines.AddRange(faults.Take(8).Select(f => $"  {f.Code}{(f.State == FaultState.Present ? DbText.T(" (active)") : "")}{(f.Description is { Length: > 0 } d ? ": " + d : "")}"));
            if (faults.Count > 8) lines.Add(DbText.F("  ...and {0} more on the Faults page.", faults.Count - 8));
            return lines;
        }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException or OperationCanceledException)
        {
            return [DbText.F("Klemme15 couldn't read the {0}'s faults ({1}). Run the quick test and look at this module on the Faults page.", ecu.Name, e.Message)];
        }
    }

    internal static string NegativeResponse(byte code) => code switch
    {
        0x10 => CoreText.T("general reject"),
        0x11 => CoreText.T("service not supported"),
        0x12 => CoreText.T("not supported in this form"),
        0x22 => CoreText.T("conditions not correct (check ignition, engine, voltage)"),
        0x31 => CoreText.T("request out of range"),
        0x33 => CoreText.T("security access denied"),
        0x78 => CoreText.T("still busy"),
        _ => CoreText.F($"code 0x{code:X2}"),
    };
}
