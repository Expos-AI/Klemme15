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

namespace Klemme15.Core;

public enum TestSeverity { Ok, Watch, Problem, Unknown }

/// <summary>One conclusion of a guided test, in plain words.</summary>
public sealed record TestFinding(TestSeverity Severity, string Title, string Explanation);

/// <summary>Mixture corrections (short + long term, in percent; + means the engine adds fuel because it runs lean).</summary>
public sealed record TrimSample(double Bank1, double? Bank2);

/// <summary>
/// Turns measured values into diagnoses. The thresholds are Klemme15's own rules of thumb, written down here so anyone
/// can check them: total fuel correction within ±8 % is healthy, beyond ±12 % something is wrong.
/// </summary>
public static class GuidedAnalysis
{
    public const double TrimOk = 8, TrimBad = 12;

    public static IReadOnlyList<TestFinding> FuelTrims(TrimSample idle, TrimSample load)
    {
        static string Pct(double v) => $"{(v >= 0 ? "+" : "")}{v:0.0} %";
        var one = Diagnose(idle.Bank1, load.Bank1);
        if (idle.Bank2 is not { } i2 || load.Bank2 is not { } l2)
            return [new(one.Severity, CoreText.F($"The engine: {one.Diagnosis}"), CoreText.F($"Idle {Pct(idle.Bank1)}, 2,500 rpm {Pct(load.Bank1)}. {one.Advice}"))];

        var two = Diagnose(i2, l2);
        var numbers = CoreText.F($"Bank 1 (cylinders 1-3): idle {Pct(idle.Bank1)}, 2,500 rpm {Pct(load.Bank1)}. Bank 2 (cylinders 4-6): idle {Pct(i2)}, 2,500 rpm {Pct(l2)}.");
        var findings = new List<TestFinding>();
        if (one.Diagnosis == two.Diagnosis)
            findings.Add(new(one.Severity, CoreText.F($"Both banks: {one.Diagnosis}"), $"{numbers} {one.Advice}"));
        else
        {
            findings.Add(new(one.Severity, CoreText.F($"Bank 1 (cylinders 1-3): {one.Diagnosis}"), CoreText.F($"Idle {Pct(idle.Bank1)}, 2,500 rpm {Pct(load.Bank1)}. {one.Advice}")));
            findings.Add(new(two.Severity, CoreText.F($"Bank 2 (cylinders 4-6): {two.Diagnosis}"), CoreText.F($"Idle {Pct(i2)}, 2,500 rpm {Pct(l2)}. {two.Advice}")));
        }
        var d = Math.Abs(idle.Bank1 - i2);
        if (d > TrimOk && Math.Sign(idle.Bank1) != Math.Sign(i2) || d > TrimBad)
            findings.Add(new(TestSeverity.Watch, CoreText.T("The two banks disagree"),
                CoreText.T("Only one side is off. Look at parts that serve one bank only: its injectors, its intake runners and gaskets, its oxygen sensor, and exhaust leaks before that bank's sensor (a leak there makes the sensor read lean).")));
        return findings;
    }

    private static (TestSeverity Severity, string Diagnosis, string Advice) Diagnose(double idle, double load)
    {
        static bool lean(double v) => v > TrimBad;
        static bool rich(double v) => v < -TrimBad;
        static bool ok(double v) => Math.Abs(v) <= TrimOk;

        if (ok(idle) && ok(load))
            return (TestSeverity.Ok, CoreText.T("mixture is healthy"), CoreText.T("The engine computer barely has to correct the mixture."));
        // Lean at idle and clearly better under load is a leak, even when a big leak still leaves the load a little
        // lean (+20 % at idle, +11 % at 2,500 rpm). Only lean at both counts as fuel delivery.
        if (lean(idle) && load < idle - 6 && !lean(load))
            return (TestSeverity.Problem, CoreText.T("lean at idle, fine under load: unmetered air (vacuum leak)"),
                CoreText.T("Extra air that bypasses the air mass meter matters most at idle and gets diluted at higher rpm. Check, in this order: crankcase vent valve (oil filler cap sucks hard or whistles), intake boot between air mass meter and throttle, oil filler cap seal, DISA valve and intake manifold gaskets, brake booster hose, injector seals. A smoke test finds it fastest."));
        if (lean(idle) && lean(load))
            return (TestSeverity.Problem, CoreText.T("lean everywhere: not enough fuel or under-measured air"),
                CoreText.T("Check fuel pressure first (weak pump, clogged filter, failing pressure regulator; on direct injection also the high-pressure pump), then a dirty or failing air mass meter, then exhaust leaks before the oxygen sensors."));
        if (lean(load) && !lean(idle))
            return (TestSeverity.Problem, CoreText.T("lean under load: fuel delivery or air mass meter"),
                CoreText.T("The engine runs short of fuel when it needs more. Usual causes: weak fuel pump or clogged fuel filter, low fuel pressure, or an air mass meter reading too low at higher flow."));
        if (rich(idle) && rich(load))
            return (TestSeverity.Problem, CoreText.T("rich everywhere: too much fuel"),
                CoreText.T("Look for a leaking injector, fuel pressure too high, a purge valve stuck open (worse right after refuelling), or an air mass meter reading too high. Oil diluted with fuel also makes it run rich."));
        if (rich(idle) && !rich(load))
            return (TestSeverity.Problem, CoreText.T("rich at idle: purge valve or a dripping injector"),
                CoreText.T("Fuel vapour or a dripping injector matters most at idle. Test the purge valve (Service > Test the purge valve) and check the injectors."));
        return (TestSeverity.Watch, CoreText.T("slightly off"),
            CoreText.T("Not bad enough to point at one cause. Run the test again after a drive; if it keeps getting worse, look at the most common causes for lean (vacuum leaks) or rich (purge valve, injectors)."));
    }

    /// <summary>
    /// No VANOS can turn a camshaft this far (crankshaft degrees). When target and actual are further apart than this,
    /// the two values don't belong together, and nothing can be said about the parts.
    /// </summary>
    public const double ImpossibleVanosDeviation = 90;

    public static bool VanosReadingsFit(IReadOnlyList<(double Target, double Actual)> samples) =>
        samples.Average(s => Math.Abs(s.Target - s.Actual)) <= ImpossibleVanosDeviation;

    /// <param name="samples">Pairs of (target, actual) camshaft angles.</param>
    public static TestFinding Vanos(string cam, IReadOnlyList<(double Target, double Actual)> samples)
    {
        if (samples.Count < 3) return new(TestSeverity.Unknown, CoreText.F($"{cam} VANOS: not enough readings"), CoreText.T("The engine computer didn't report target and actual positions often enough."));
        double target = samples.Average(s => s.Target), actual = samples.Average(s => s.Actual);
        if (!VanosReadingsFit(samples))
            return new(TestSeverity.Unknown, CoreText.F($"{cam} VANOS: the readings don't fit together"),
                CoreText.F($"Target {target:0.0}°, actual {actual:0.0}°. No VANOS can be that far off, so Klemme15 is probably reading the wrong value on this engine computer. This says nothing about your VANOS: don't replace parts because of it. Please open an issue on GitHub and attach a saved log."));
        var errors = samples.Select(s => Math.Abs(s.Target - s.Actual)).ToList();
        var mean = errors.Average();
        var worst = errors.Max();
        var range = samples.Max(s => s.Target) - samples.Min(s => s.Target);
        var nums = CoreText.F($"Average deviation {mean:0.0}°, worst {worst:0.0}°, target moved {range:0.0}° during the test.");
        if (mean <= 3 && worst <= 8)
            return new(TestSeverity.Ok, CoreText.F($"{cam} VANOS follows its target"), nums);
        if (mean <= 6)
            return new(TestSeverity.Watch, CoreText.F($"{cam} VANOS lags a little"),
                CoreText.F($"{nums} Often dirty oil or a sticky solenoid. Change the oil, clean or swap the VANOS solenoids (intake and exhaust are identical on most engines, so swapping them shows whether the fault moves)."));
        return new(TestSeverity.Problem, CoreText.F($"{cam} VANOS doesn't reach its target"),
            CoreText.F($"{nums} Check the solenoid and its connector, the oil level and the solenoid's filter screen. If the solenoids are fine, the VANOS unit or low oil pressure at the cylinder head (worn seals, timing chain stretch) is likely."));
    }

    /// <summary>
    /// Roughness per cylinder (BMW's own units, the average size of each cylinder's readings): the cylinder that stands
    /// out from the others is the weak one.
    /// </summary>
    /// <param name="cylinders">The cylinder number of each value (1, 2, 3... when left out).</param>
    /// <param name="doubtful">Cylinders BMW's table may have mixed up with each other.</param>
    public static IReadOnlyList<TestFinding> Roughness(IReadOnlyList<double> perCylinder, IReadOnlyList<int>? cylinders = null, IReadOnlyCollection<int>? doubtful = null)
    {
        if (perCylinder.Count < 3) return [new(TestSeverity.Unknown, CoreText.T("Not enough cylinders reported"), CoreText.T("The engine computer didn't report the per-cylinder values."))];
        var abs = perCylinder.Select(Math.Abs).ToList();
        var findings = new List<TestFinding>();
        for (var i = 0; i < abs.Count; i++)
        {
            var ratio = RoughnessRatio.Of(abs[i], abs);
            if (ratio >= 3 && abs[i] > 0)
                findings.Add(new(TestSeverity.Problem, CoreText.F($"Cylinder {RoughnessRatio.Which(Number(i), doubtful)} runs much rougher than the others"),
                    CoreText.F($"About {ratio:0}× the typical value. Swap its ignition coil with a neighbouring cylinder and test again: if the problem moves, it's the coil; if not, check the spark plug, then the injector and compression.") + RoughnessRatio.Doubt(Number(i), doubtful)));
            else if (ratio >= 2)
                findings.Add(new(TestSeverity.Watch, CoreText.F($"Cylinder {RoughnessRatio.Which(Number(i), doubtful)} is rougher than the others"),
                    CoreText.F($"About {ratio:0.0}× the typical value. Worth watching: check its spark plug and coil at the next service, or run the cylinder cut-out test.") + RoughnessRatio.Doubt(Number(i), doubtful)));
        }
        if (findings.Count == 0)
            findings.Add(new(TestSeverity.Ok, CoreText.T("All cylinders run evenly"), CoreText.T("No cylinder stands out from the others.")));
        return findings;

        int Number(int i) => cylinders is null ? i + 1 : cylinders[i];
    }
}

/// <summary>How much rougher one cylinder is than the others: its value against the average of the rest.</summary>
public static class RoughnessRatio
{
    /// <summary>
    /// <paramref name="value"/> against the average of the other values in <paramref name="all"/> (which includes it).
    /// Compared with the average rather than the middle value: on a real N52 at idle the middle value sometimes fell
    /// close to zero and made a healthy cylinder look three times rougher.
    /// </summary>
    public static double Of(double value, IReadOnlyList<double> all)
    {
        if (value <= 0 || all.Count < 2) return 0;
        var others = (all.Sum() - value) / (all.Count - 1);
        return value / (Math.Max(others, value * 0.05) + 1e-9);
    }

    /// <summary>"3", or "4 or 7" when BMW's table may have mixed those two up.</summary>
    public static string Which(int cylinder, IReadOnlyCollection<int>? doubtful) =>
        doubtful?.Contains(cylinder) == true ? string.Join(CoreText.T(" or "), doubtful.Order()) : cylinder.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>What to add to the advice for such a cylinder (nothing for the others).</summary>
    public static string Doubt(int cylinder, IReadOnlyCollection<int>? doubtful) =>
        doubtful?.Contains(cylinder) == true ? CoreText.T(" BMW's table for this engine computer contradicts itself about which of these cylinders is which, so check them all before you replace anything.") : "";

    /// <summary>The cylinder numbers among a source's doubtful signals ("rough4" is 4).</summary>
    public static IReadOnlyCollection<int> Doubtful(ISignalSource signals) =>
        [.. signals.Doubtful.Where(s => s.StartsWith("rough", StringComparison.Ordinal)).Select(s => int.TryParse(s[5..], out var n) ? n : 0).Where(n => n > 0)];
}

/// <summary>What a running guided test shows: what the user should do now, how far along it is, and the graph so far.</summary>
public sealed record TestProgress(string Instruction, string Status, double Fraction, IReadOnlyList<TestTrace>? Traces = null);

/// <summary>One line on a test's graph: a value over the seconds of the test. Targets are drawn dashed.</summary>
public sealed record TestTrace(string Name, string Unit, IReadOnlyList<double> Seconds, IReadOnlyList<double> Values, bool Target = false);

/// <summary>Collects graph lines while a test runs, in the order they were first added.</summary>
public sealed class TraceRecorder
{
    private readonly List<(string Name, string Unit, bool Target, List<double> T, List<double> V)> _lines = [];

    public void Add(string name, string unit, double seconds, double value, bool target = false)
    {
        var i = _lines.FindIndex(l => l.Name == name);
        if (i < 0) { _lines.Add((name, unit, target, [], [])); i = _lines.Count - 1; }
        _lines[i].T.Add(Math.Round(seconds, 2));
        _lines[i].V.Add(value);
    }

    public void Add(string name, string unit, double seconds, IReadOnlyDictionary<string, double> values, string key, bool target = false)
    {
        if (values.TryGetValue(key, out var v)) Add(name, unit, seconds, v, target);
    }

    public IReadOnlyList<TestTrace> Snapshot() =>
        _lines.Where(l => l.V.Count > 0).Select(l => new TestTrace(l.Name, l.Unit, l.T.ToArray(), l.V.ToArray(), l.Target)).ToList();
}

/// <summary>The outcome of a guided test: findings plus the numbers behind them (for a chart or table).</summary>
public sealed record TestReport(IReadOnlyList<TestFinding> Findings, IReadOnlyList<KeyValuePair<string, double>> Values, string Unit = "")
{
    public static TestReport Stop(string title, string why) => new([new TestFinding(TestSeverity.Unknown, title, why)], []);

    /// <summary>The graph of the whole test, when it records one.</summary>
    public IReadOnlyList<TestTrace> Traces { get; init; } = [];

    /// <summary>The worst finding: Problem over Watch over OK; Unknown only when nothing was measured.</summary>
    public TestSeverity Verdict =>
        Findings.Any(f => f.Severity == TestSeverity.Problem) ? TestSeverity.Problem
        : Findings.Any(f => f.Severity == TestSeverity.Watch) ? TestSeverity.Watch
        : Findings.Any(f => f.Severity == TestSeverity.Ok) ? TestSeverity.Ok
        : TestSeverity.Unknown;
}

/// <param name="DrivesParts">The test switches a part on through the engine computer (not read-only).</param>
public sealed record GuidedTestInfo(string Id, string Title, string Summary, string Requirements, string Duration, bool DrivesParts = false)
{
    /// <summary>
    /// The test reads BMW's own engine values (VANOS positions, per-cylinder roughness, the electric water pump), not
    /// the standard OBD-II ones. On K-line cars (E46, E39, E53, E38, E85, E83, E36) those need EDIABAS mode with your BMW files.
    /// </summary>
    public bool NeedsBmwValues => Id is "vanos" or "roughness" or "water-pump" or "water-pump-sweep" or "cooling-bleed";

    /// <summary>Engines with the electric water pump these tests read (and the bleed routine they walk through).</summary>
    public static readonly IReadOnlyList<string> ElectricWaterPumpEngines = ["N51", "N52", "N53", "N54", "N55"];

    /// <summary>
    /// Why this test doesn't fit the car's engine, or null when it does (or when the engine isn't known). Diesels have
    /// no petrol-style mixture trims or VANOS, and the water pump tests need the electric pump.
    /// </summary>
    public string? NotForEngine(VehicleModel? model)
    {
        if (model?.EngineCode is not { } engine) return null;
        if (model.IsDiesel && Id is "fuel-trims" or "vanos" or "idle-ac")
            return CoreText.T("Not for diesels: they don't correct the mixture or time the camshafts the way this test measures.");
        if (Id is "water-pump" or "water-pump-sweep" or "cooling-bleed" && !ElectricWaterPumpEngines.Any(e => engine.StartsWith(e, StringComparison.OrdinalIgnoreCase)))
            return CoreText.F($"Not for the {engine}: this test is for engines with an electric water pump ({string.Join(", ", ElectricWaterPumpEngines)}).");
        return null;
    }
}

/// <summary>
/// Switches a part on through the engine computer's own test job, for the tests that drive a part. Supplied by the app
/// only for connections and module versions that have the job.
/// </summary>
public interface IActuator
{
    /// <param name="fraction">0 to 1 of the part's range.</param>
    Task SetAsync(double fraction, int seconds, CancellationToken ct);
    Task StopAsync(CancellationToken ct);
}

/// <summary>
/// Guided tests that measure the engine and explain the result: fuel trims at idle and 2,500 rpm, VANOS target vs
/// actual, cylinder-by-cylinder roughness, the water pump. They only read values, except the tests marked DrivesParts.
/// </summary>
public static partial class GuidedTests
{
    /// <summary>The built-in tests, in the current language.</summary>
    public static IReadOnlyList<GuidedTestInfo> All =>
    [
        new("fuel-trims", CoreText.T("Fuel trim test (lean / rich diagnosis)"),
            CoreText.T("Measures how much the engine computer corrects the mixture at idle and at 2,500 rpm, and tells you what the pattern points to: vacuum leak, fuel delivery, air mass meter, leaking injector or purge valve."),
            CoreText.T("Warm engine (coolant above 70 °C / 160 °F), idling, in P or neutral, handbrake on. You'll be asked to hold 2,500 rpm for about 15 seconds."),
            CoreText.T("About 1 minute")),
        new("vanos", CoreText.T("VANOS test (target vs actual)"),
            CoreText.T("Compares where the engine computer wants each camshaft with where it actually is, while you blip the throttle. A VANOS that lags or never reaches its target shows up here before it sets a fault."),
            CoreText.T("Warm engine, idling, in P or neutral, handbrake on. You'll be asked to blip the throttle a few times."),
            CoreText.T("30 seconds")),
        new("roughness", CoreText.T("Cylinder roughness comparison"),
            CoreText.T("Reads how smoothly each cylinder fires at idle and shows them side by side, so a weak cylinder stands out before it sets a misfire fault."),
            CoreText.T("Warm engine, idling, in P or neutral, all consumers (air conditioning, lights) off."),
            CoreText.T("20 seconds")),
        new("idle-ac", CoreText.T("Rough idle and air conditioning check"),
            CoreText.T("For an idle that's rough, hunts or chugs when the air conditioning kicks in. Watches the idle with the air conditioning off, then on: how steady engine speed is against the speed the engine computer aims for, the dip when the compressor engages, each cylinder, and the mixture. Tells you whether it's the engine, and where to look."),
            CoreText.T("Warm engine (coolant above 70 °C / 160 °F), idling, car stopped, in P or neutral, handbrake on, air conditioning off to start. You'll be asked to switch the air conditioning on (coldest, fan on)."),
            CoreText.T("About 1 minute")),
        new("no-start", CoreText.T("Why won't it start? (read-only check)"),
            CoreText.T("For a car that cranks but won't fire, or won't crank. Klemme15 checks what it can see over the cable (battery voltage, whether the engine is actually turning, and the faults the modules logged during the failed start) and tells you what to check next. It never touches the immobiliser or keys."),
            CoreText.T("Ignition on. To check cranking too, turn the key to start (or press start with the brake) while this runs."),
            CoreText.T("20 seconds")),
        new("cooling-bleed", CoreText.T("Cooling system bleed assistant (electric water pump)"),
            CoreText.T("Walks you through BMW's own bleed routine on engines with an electric water pump (N51, N52, N53, N54, N55): with the engine off you hold the accelerator to the floor, and the engine computer runs the pump through its 12-minute bleed cycle by itself. Klemme15 watches the pump speed, coolant temperature and battery voltage and tells you whether the cycle ran. It only reads values."),
            CoreText.T("Engine OFF, ignition ON, battery charger connected, expansion tank filled to MAX, heater set to maximum temperature with the blower on its lowest setting. Never open the cap on a hot engine."),
            CoreText.T("About 13 minutes")),
        new("water-pump", CoreText.T("Water pump health (requested vs actual speed)"),
            CoreText.T("Graphs the speed the engine computer asks of the electric water pump against the speed the pump reports, at idle and at 3,000 rpm. A pump that can't keep up (worn bearing, failing electronics) shows up here before it overheats the engine. Read-only."),
            CoreText.T("Warm engine (coolant above 70 °C / 160 °F), idling, in P or neutral, handbrake on. You'll be asked to hold 3,000 rpm for about 15 seconds."),
            CoreText.T("40 seconds")),
        new("water-pump-sweep", CoreText.T("Water pump sweep (drives the pump)"),
            CoreText.T("Klemme15 asks the engine computer to run the electric water pump at 30, 60 and 90 % and graphs what the pump actually does at each step. A healthy pump speeds up step by step. Experimental: drives the pump through BMW's own test job and needs your BMW files."),
            CoreText.T("Engine off, ignition on, cooling system full (never run the pump dry), battery charger connected if you can."),
            CoreText.T("30 seconds"), DrivesParts: true),
    ];

    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Where a test's result has been confirmed on a real car: the test, the engine computer and the car. Add a line only
    /// when an owner has run it on that engine computer and what it said matched the car.
    /// </summary>
    public static readonly IReadOnlyList<(string Test, string EngineComputer, string Car)> Confirmed =
    [
        ("fuel-trims", "MSV70", "2006 E90 325i"),
    ];

    /// <summary>One line on how far to trust a test on this car: confirmed with its engine computer, with another one, or not yet.</summary>
    /// <param name="engineComputer">The connected car's engine computer ("MSV70"), or null when it isn't known.</param>
    public static string Proof(string testId, string? engineComputer)
    {
        var confirmed = Confirmed.Where(c => c.Test == testId).ToList();
        if (confirmed.FirstOrDefault(c => c.EngineComputer.Equals(engineComputer, StringComparison.OrdinalIgnoreCase)) is { Car: not null } here)
            return CoreText.F($"Confirmed on a real car with this engine computer ({here.EngineComputer}, {here.Car}).");
        if (confirmed.Count > 0)
            return CoreText.F($"Confirmed on a real car with another engine computer ({string.Join("; ", confirmed.Select(c => $"{c.EngineComputer}, {c.Car}"))}), not with every one. If it points to a part, check another way before you buy it.");
        return CoreText.T("Not confirmed on a real car yet. If it points to a part, check another way before you buy it.");
    }

    /// <param name="faults">Optional: reads the start-chain modules' fault memories, for the no-start triage.</param>
    public static async Task<TestReport> RunAsync(string id, ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1,
        Func<CancellationToken, Task<IReadOnlyList<NoStartTriage.ModuleFault>>>? faults = null, IActuator? actuator = null)
    {
        var watched = new CheckedSignals(signals);
        return watched.Judge(await StartAsync(id, watched, progress, ct, speed, faults, actuator));
    }

    private static Task<TestReport> StartAsync(string id, ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1,
        Func<CancellationToken, Task<IReadOnlyList<NoStartTriage.ModuleFault>>>? faults = null, IActuator? actuator = null) => id switch
    {
        "water-pump" => WaterPumpAsync(signals, progress, ct, speed),
        "water-pump-sweep" => WaterPumpSweepAsync(signals, actuator, progress, ct, speed),
        "fuel-trims" => FuelTrimsAsync(signals, progress, ct, speed),
        "vanos" => VanosAsync(signals, progress, ct, speed),
        "roughness" => RoughnessAsync(signals, progress, ct, speed),
        "idle-ac" => IdleAcAsync(signals, progress, ct, speed),
        "no-start" => NoStartAsync(signals, progress, ct, speed, faults),
        "cooling-bleed" => CoolingBleedAsync(signals, progress, ct, speed),
        _ => throw new ArgumentException($"Unknown test {id}"),
    };

    private static Task Wait(double speed, CancellationToken ct) => Task.Delay(TimeSpan.FromMilliseconds(Tick.TotalMilliseconds / speed), ct);

    private static async Task<TestReport?> Ready(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct)
    {
        progress?.Report(new(CoreText.T("Checking the engine..."), "", 0));
        var now = await signals.ReadAsync(["rpm", "coolant"], ct);
        if (!now.TryGetValue("rpm", out var rpm)) return TestReport.Stop(CoreText.T("Engine speed can't be read"), CoreText.T("This test needs the engine computer's live values. Connect again, and run the quick test first."));
        if (rpm < 400) return TestReport.Stop(CoreText.T("Start the engine first"), CoreText.T("The engine isn't running. Start it, let it warm up and run the test again."));
        if (now.TryGetValue("coolant", out var coolant) && coolant < 70)
            return TestReport.Stop(CoreText.T("Warm the engine up first"), CoreText.F($"Coolant is {DisplayUnits.Temperature(coolant)}. Mixture and VANOS behave differently on a cold engine; drive 10 minutes and test again."));
        return null;
    }

    public static async Task<TestReport> FuelTrimsAsync(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1)
    {
        if (await Ready(signals, progress, ct) is { } stop) return stop;
        string[] wanted = ["rpm", "stft1", "ltft1", "stft2", "ltft2"];
        var graph = new TraceRecorder();
        var clock = 0;

        async Task<TrimSample?> Phase(string instruction, double minRpm, double maxRpm, int needed, int timeoutTicks, double start, double share)
        {
            var b1 = new List<double>(); var b2 = new List<double>();
            for (var tick = 0; tick < timeoutTicks && b1.Count < needed; tick++)
            {
                var v = await signals.ReadAsync(wanted, ct);
                var rpm = v.GetValueOrDefault("rpm");
                var inBand = rpm >= minRpm && rpm <= maxRpm;
                var sec = clock++ * Tick.TotalSeconds;
                if (v.TryGetValue("stft1", out var gs1) && v.TryGetValue("ltft1", out var gl1)) graph.Add(CoreText.T("Bank 1 total trim"), "%", sec, gs1 + gl1);
                if (v.TryGetValue("stft2", out var gs2) && v.TryGetValue("ltft2", out var gl2)) graph.Add(CoreText.T("Bank 2 total trim"), "%", sec, gs2 + gl2);
                graph.Add(CoreText.T("Engine speed"), "rpm", sec, v, "rpm");
                if (inBand && v.TryGetValue("stft1", out var s1) && v.TryGetValue("ltft1", out var l1))
                {
                    b1.Add(s1 + l1);
                    if (v.TryGetValue("stft2", out var s2) && v.TryGetValue("ltft2", out var l2)) b2.Add(s2 + l2);
                }
                progress?.Report(new(instruction, inBand ? CoreText.F($"{rpm:0} rpm: measuring ({b1.Count}/{needed})") : CoreText.F($"{rpm:0} rpm: waiting for {minRpm:0}-{maxRpm:0} rpm"),
                    start + share * b1.Count / needed, graph.Snapshot()));
                await Wait(speed, ct);
            }
            if (b1.Count < needed / 2) return null;
            return new TrimSample(b1.Average(), b2.Count >= b1.Count / 2 && b2.Count > 0 ? b2.Average() : null);
        }

        var idle = await Phase(CoreText.T("Let the engine idle. Don't touch the pedal."), 500, 1100, 30, 80, 0, 0.5);
        if (idle is null) return TestReport.Stop(CoreText.T("No steady idle reading"), CoreText.T("The fuel trims or a steady idle couldn't be read. Make sure the engine idles normally and try again."));
        var load = await Phase(CoreText.T("Now hold the engine at 2,500 rpm with the pedal, steady."), 2200, 2900, 25, 240, 0.5, 0.5);
        if (load is null) return TestReport.Stop(CoreText.T("2,500 rpm wasn't held long enough"), CoreText.T("Hold the engine steadily between 2,200 and 2,900 rpm until the test says it's done."));
        progress?.Report(new(CoreText.T("Done. Let the engine idle."), "", 1));

        var values = new List<KeyValuePair<string, double>> { new(CoreText.T("Bank 1 at idle"), idle.Bank1), new(CoreText.T("Bank 1 at 2,500 rpm"), load.Bank1) };
        if (idle.Bank2 is { } i2 && load.Bank2 is { } l2) { values.Add(new(CoreText.T("Bank 2 at idle"), i2)); values.Add(new(CoreText.T("Bank 2 at 2,500 rpm"), l2)); }
        return new TestReport(GuidedAnalysis.FuelTrims(idle, load), values, "%") { Traces = graph.Snapshot() };
    }

    public static async Task<TestReport> VanosAsync(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1)
    {
        if (await Ready(signals, progress, ct) is { } stop) return stop;
        string[] wanted = ["rpm", "vanos_in_target", "vanos_in_actual", "vanos_ex_target", "vanos_ex_actual"];
        var intake = new List<(double, double)>(); var exhaust = new List<(double, double)>();
        var graph = new TraceRecorder();
        const int ticks = 60;
        for (var tick = 0; tick < ticks; tick++)
        {
            var v = await signals.ReadAsync(wanted, ct);
            var sec = tick * Tick.TotalSeconds;
            graph.Add(CoreText.T("Intake target"), "°", sec, v, "vanos_in_target", target: true);
            graph.Add(CoreText.T("Intake actual"), "°", sec, v, "vanos_in_actual");
            graph.Add(CoreText.T("Exhaust target"), "°", sec, v, "vanos_ex_target", target: true);
            graph.Add(CoreText.T("Exhaust actual"), "°", sec, v, "vanos_ex_actual");
            if (v.TryGetValue("vanos_in_target", out var it) && v.TryGetValue("vanos_in_actual", out var ia)) intake.Add((it, ia));
            if (v.TryGetValue("vanos_ex_target", out var et) && v.TryGetValue("vanos_ex_actual", out var ea)) exhaust.Add((et, ea));
            var instruction = tick < 16 ? CoreText.T("Let the engine idle.") : CoreText.T("Blip the throttle to about 3,000 rpm and let it drop, a few times.");
            progress?.Report(new(instruction, CoreText.F($"{v.GetValueOrDefault("rpm"):0} rpm"), (double)tick / ticks, graph.Snapshot()));
            await Wait(speed, ct);
        }
        if (intake.Count == 0 && exhaust.Count == 0)
            return TestReport.Stop(CoreText.T("VANOS positions aren't available"), CoreText.T("This engine computer didn't report camshaft target and actual positions with this connection. They need BMW's measurement values: download the engine readings in the Garage, or connect with your BMW files."));
        var findings = new List<TestFinding>();
        if (intake.Count > 0) findings.Add(GuidedAnalysis.Vanos(CoreText.T("Intake"), intake));
        if (exhaust.Count > 0) findings.Add(GuidedAnalysis.Vanos(CoreText.T("Exhaust"), exhaust));
        var values = new List<KeyValuePair<string, double>>();
        if (intake.Count > 0 && GuidedAnalysis.VanosReadingsFit(intake)) values.Add(new(CoreText.T("Intake average deviation"), intake.Average(s => Math.Abs(s.Item1 - s.Item2))));
        if (exhaust.Count > 0 && GuidedAnalysis.VanosReadingsFit(exhaust)) values.Add(new(CoreText.T("Exhaust average deviation"), exhaust.Average(s => Math.Abs(s.Item1 - s.Item2))));
        return new TestReport(findings, values, "°") { Traces = graph.Snapshot() };
    }

    /// <summary>Reads a short "does the start chain work?" picture, then routes the stored faults. The immobiliser is never queried.</summary>
    public static async Task<TestReport> NoStartAsync(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1,
        Func<CancellationToken, Task<IReadOnlyList<NoStartTriage.ModuleFault>>>? faultProvider = null)
    {
        double minV = 99, maxRpm = 0; var ticks = 40;
        var graph = new TraceRecorder();
        for (var tick = 0; tick < ticks; tick++)
        {
            var v = await signals.ReadAsync(["voltage", "rpm"], ct);
            graph.Add(CoreText.T("Battery voltage"), "V", tick * Tick.TotalSeconds, v, "voltage");
            graph.Add(CoreText.T("Engine speed"), "rpm", tick * Tick.TotalSeconds, v, "rpm");
            if (v.TryGetValue("voltage", out var volt) && volt > 1) minV = Math.Min(minV, volt);
            if (v.TryGetValue("rpm", out var rpm)) maxRpm = Math.Max(maxRpm, rpm);
            progress?.Report(new(CoreText.T("Turn the key to start now (crank it) if you can, while this runs."), CoreText.F($"lowest voltage {(minV < 99 ? minV.ToString("0.0") : "?")} V, highest rpm {maxRpm:0}"), (double)tick / ticks, graph.Snapshot()));
            await Wait(speed, ct);
        }

        var values = new List<KeyValuePair<string, double>>();
        if (minV < 99) values.Add(new(CoreText.T("Lowest voltage seen"), minV));
        values.Add(new(CoreText.T("Highest engine speed seen"), maxRpm));

        IReadOnlyList<NoStartTriage.ModuleFault> faults = [];
        if (faultProvider is not null)
        {
            progress?.Report(new(CoreText.T("Reading the start-chain fault memories..."), "", 1));
            try { faults = await faultProvider(ct); }
            catch (Exception e) when (e is DiagnosticException or TimeoutException or NotSupportedException) { }
        }
        bool? cranked = maxRpm > 200 ? true : maxRpm > 0 ? false : null;
        var findings = NoStartTriage.Assess(minV < 99 ? minV : null, cranked, faults).ToList();
        return new TestReport(findings, values, "") { Traces = graph.Snapshot() };
    }

    /// <summary>Seconds the engine computer's bleed routine runs (BMW's documented cycle is about 12 minutes).</summary>
    public const int BleedSeconds = 12 * 60;

    /// <summary>
    /// Watches the engine computer's own bleed routine, which the driver starts with the accelerator (engine off,
    /// pedal to the floor for about 10 seconds). Klemme15 sends nothing to the car: the pump is driven by the engine computer.
    /// </summary>
    public static async Task<TestReport> CoolingBleedAsync(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1)
    {
        string[] wanted = ["rpm", "pump_speed", "pump_target", "coolant", "voltage"];
        progress?.Report(new(CoreText.T("Checking the car..."), "", 0));
        var first = await signals.ReadAsync(wanted, ct);
        if (first.TryGetValue("rpm", out var rpm0) && rpm0 > 300)
            return TestReport.Stop(CoreText.T("Switch the engine off first"), CoreText.T("The bleed routine runs with the engine off and the ignition on. Switch the engine off, turn the ignition back on (without starting) and run this again."));
        if (first.TryGetValue("coolant", out var hot) && hot > 60)
            return TestReport.Stop(CoreText.T("Let the engine cool down first"), CoreText.F($"Coolant is {DisplayUnits.Temperature(hot)}. Bleed a cool engine: the cap must never be opened hot, and the routine is meant for a cold system."));
        var canSeePump = first.ContainsKey("pump_speed") || first.ContainsKey("pump_target");

        bool Running(IReadOnlyDictionary<string, double> v) =>
            v.TryGetValue("pump_speed", out var s) && s > 5 || v.TryGetValue("pump_target", out var t) && t > 5;

        // Phase 1: the driver starts the routine with the pedal.
        var ticksPerSecond = 1000 / Tick.TotalMilliseconds;
        var startTicks = (int)(90 * ticksPerSecond);
        var started = false;
        var minVolt = first.TryGetValue("voltage", out var v0) ? v0 : 99;
        for (var tick = 0; tick < startTicks && !started; tick++)
        {
            var v = await signals.ReadAsync(wanted, ct);
            if (v.TryGetValue("voltage", out var volt) && volt > 1) minVolt = Math.Min(minVolt, volt);
            if (v.TryGetValue("rpm", out var rpm) && rpm > 300)
                return TestReport.Stop(CoreText.T("The engine was started"), CoreText.T("The bleed routine only runs with the engine off. Switch it off, ignition on, and start again."));
            started = canSeePump ? Running(v) : tick >= 15 * ticksPerSecond;
            progress?.Report(new(CoreText.T("Press the accelerator pedal fully to the floor and hold it for 10 seconds, then let go."),
                canSeePump ? CoreText.F($"Waiting for the pump to start... ({(int)(tick / ticksPerSecond)} s)") : CoreText.T("Klemme15 can't see the pump on this connection: listen for it at the front of the engine."),
                0.05 * tick / startTicks));
            await Wait(speed, ct);
        }
        if (!started)
            return new TestReport([new(TestSeverity.Problem, CoreText.T("The bleed routine didn't start"),
                CoreText.T("The pump never started. Check: engine off but ignition really on (dashboard lit), pedal held fully down for 10 seconds, no fault stored for the water pump. Switch the ignition off for a minute and try again; if it never starts, test the pump itself (Service > Test the electric water pump) and check its connector."))], []);

        // Phase 2: the routine runs on its own for about 12 minutes.
        var total = (int)(BleedSeconds * ticksPerSecond);
        var runningTicks = 0; var stoppedFor = 0; double sumSpeed = 0; var speedSamples = 0;
        double maxCoolant = first.GetValueOrDefault("coolant");
        var tickDone = 0;
        var graph = new TraceRecorder();
        for (; tickDone < total; tickDone++)
        {
            var v = await signals.ReadAsync(wanted, ct);
            var sec = tickDone * Tick.TotalSeconds;
            graph.Add(CoreText.T("Pump requested"), "pump", sec, v, "pump_target", target: true);
            graph.Add(CoreText.T("Pump actual"), "pump", sec, v, "pump_speed");
            graph.Add(CoreText.T("Battery voltage"), "V", sec, v, "voltage");
            if (v.TryGetValue("voltage", out var volt) && volt > 1) minVolt = Math.Min(minVolt, volt);
            if (v.TryGetValue("coolant", out var c)) maxCoolant = Math.Max(maxCoolant, c);
            if (v.TryGetValue("pump_speed", out var ps)) { sumSpeed += ps; speedSamples++; }
            var on = !canSeePump || Running(v);
            if (on) { runningTicks++; stoppedFor = 0; } else stoppedFor++;
            if (canSeePump && stoppedFor > 30 * ticksPerSecond) break; // the routine ended by itself
            var left = (int)((total - tickDone) / ticksPerSecond);
            progress?.Report(new(CoreText.T("Leave the ignition on. Top up the expansion tank if the level drops; don't start the engine."),
                CoreText.F($"{left / 60}:{left % 60:00} left") + (v.TryGetValue("pump_speed", out var sp) ? CoreText.F($", pump {sp:0}") : "") + (v.TryGetValue("voltage", out var vv) ? $", {vv:0.0} V" : ""),
                0.05 + 0.95 * tickDone / total, tickDone % 4 == 0 ? graph.Snapshot() : null));
            await Wait(speed, ct);
        }
        progress?.Report(new(CoreText.T("Done. Check the coolant level."), "", 1));

        var minutes = runningTicks / ticksPerSecond / 60;
        var findings = new List<TestFinding>();
        if (!canSeePump)
            findings.Add(new(TestSeverity.Unknown, CoreText.T("The 12-minute cycle is over"),
                CoreText.T("Klemme15 couldn't read the pump speed on this connection (download the engine readings in the Garage to see it next time). If you heard the pump run the whole time, the cycle worked.")));
        else if (minutes >= 10)
            findings.Add(new(TestSeverity.Ok, CoreText.F($"The pump ran the bleed cycle ({minutes:0} minutes)"), CoreText.T("The engine computer completed its bleed routine.")));
        else
            findings.Add(new(TestSeverity.Watch, CoreText.F($"The pump only ran {minutes:0.0} minutes"),
                CoreText.T("The routine ended early. Usually the ignition went off, the voltage dropped or the routine was interrupted. Wait 5 minutes with the ignition off, top up, and run it again.")));
        if (minVolt < 12.0)
            findings.Add(new(TestSeverity.Watch, CoreText.F($"The battery dropped to {minVolt:0.0} V"), CoreText.T("Twelve minutes with the ignition on drains the battery. Connect a charger before repeating the cycle.")));
        findings.Add(new(TestSeverity.Unknown, CoreText.T("Finish the job"),
            CoreText.T("Top up the expansion tank to the MAX mark. If you still hear gurgling behind the dashboard, or the level kept dropping, wait 5 minutes with the ignition off and run the cycle again. Then start the engine, let it warm up with the heater on, and check for leaks and the level once it has cooled.")));
        var values = new List<KeyValuePair<string, double>> { new(CoreText.T("Minutes the pump ran"), Math.Round(minutes, 1)) };
        if (speedSamples > 0) values.Add(new(CoreText.T("Average pump speed"), Math.Round(sumSpeed / speedSamples, 0)));
        if (minVolt < 99) values.Add(new(CoreText.T("Lowest battery voltage"), Math.Round(minVolt, 1)));
        return new TestReport(findings, values) { Traces = graph.Snapshot() };
    }

    public static async Task<TestReport> RoughnessAsync(ISignalSource signals, IProgress<TestProgress>? progress, CancellationToken ct, double speed = 1)
    {
        if (await Ready(signals, progress, ct) is { } stop) return stop;
        const int most = EngineSignals.MostCylinders;
        var names = Enumerable.Range(1, most).Select(n => $"rough{n}").ToArray();
        var sums = new double[most]; var counts = new int[most];
        const int ticks = 40;
        for (var tick = 0; tick < ticks; tick++)
        {
            var v = await signals.ReadAsync(["rpm", .. names], ct);
            // The size of each reading, not its sign: readings swing either side of zero on a healthy engine, so a signed
            // average lands near zero for some cylinders and makes the others look rough by comparison.
            for (var i = 0; i < most; i++)
                if (v.TryGetValue(names[i], out var d)) { sums[i] += Math.Abs(d); counts[i]++; }
            progress?.Report(new(CoreText.T("Let the engine idle. Don't touch the pedal."), CoreText.F($"{v.GetValueOrDefault("rpm"):0} rpm"), (double)tick / ticks));
            await Wait(speed, ct);
        }
        // Cylinders the engine doesn't have report nothing, or zero every time (a four-cylinder's table lists six). Left
        // in, those zeros would make the real cylinders look rougher than they are.
        var cylinders = Enumerable.Range(0, most).Where(i => sums[i] > 0).ToList();
        if (cylinders.Count < 3)
            return TestReport.Stop(CoreText.T("Per-cylinder values aren't available"), CoreText.T("This engine computer didn't report per-cylinder roughness with this connection. It needs BMW's measurement values: download the engine readings in the Garage, or connect with your BMW files."));
        var doubtful = RoughnessRatio.Doubtful(signals);
        var averages = cylinders.Select(i => sums[i] / counts[i]).ToList();
        var values = cylinders.Select((c, k) => new KeyValuePair<string, double>(CoreText.F($"Cylinder {(doubtful.Contains(c + 1) ? $"{c + 1}?" : $"{c + 1}")}"), averages[k])).ToList();
        return new TestReport(GuidedAnalysis.Roughness(averages, [.. cylinders.Select(c => c + 1)], doubtful), values);
    }
}
