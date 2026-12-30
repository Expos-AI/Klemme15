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

public class ChainTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));
    private static DiagnosticChain Chain(string id) => Db.Chains.Single(c => c.Id == id);

    /// <summary>A car whose values depend on how many readings have been taken (idle first, then the "driver" revs it).</summary>
    private sealed class Car(Func<int, Dictionary<string, double>> at) : ISignalSource
    {
        private int _n;
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(at(_n++).Where(kv => signals.Contains(kv.Key)).ToDictionary());
    }

    private sealed class Answer(string value) : IChainPrompt
    {
        public string? Asked;
        public Task<string> AskAsync(string question, IReadOnlyList<ChainChoice> choices, CancellationToken ct) { Asked = question; return Task.FromResult(value); }
    }

    [Fact]
    public void ShippedChainsAllValidate()
    {
        Assert.True(Db.Chains.Count >= 2);
        Assert.DoesNotContain(Db.LoadWarnings, w => w.StartsWith("chains.json"));
        Assert.Contains(Db.ChainsFor("29E0"), c => c.Id == "vacuum-leak-hunter");
    }

    [Fact]
    public void ExpressionsAreSafeArithmeticOnly()
    {
        var vars = new Dictionary<string, double> { ["a.x"] = 12, ["b"] = 3 };
        Assert.True(ChainExpression.Parse("a.x > 10 and b < 4").IsTrue(vars));
        Assert.Equal(15, ChainExpression.Parse("a.x + b").Evaluate(vars));
        Assert.Equal(12, ChainExpression.Parse("max(a.x, missing)").Evaluate(vars));
        Assert.False(ChainExpression.Parse("missing > 0").IsTrue(vars));
        Assert.True(ChainExpression.Parse("not (b > 5)").IsTrue(vars));
        Assert.Throws<ChainExpressionException>(() => ChainExpression.Parse("System.IO.File.Delete(x)"));
        Assert.Throws<ChainExpressionException>(() => ChainExpression.Parse("a.x >"));
        Assert.Throws<ChainExpressionException>(() => ChainExpression.Parse("exec(1)"));
    }

    [Fact]
    public void BrokenChainsAreRefusedWithAReason()
    {
        var (chains, problems) = ChainLoader.Load("""
            { "chains": [ { "id": "bad", "title": "t", "summary": "s",
              "steps": [ { "type": "launch-rockets" } ],
              "verdicts": [ { "when": "nothing.measured > 1", "title": "x", "text": "y" } ] } ] }
            """);
        Assert.Empty(chains);
        Assert.Contains(problems, p => p.Contains("unknown type"));
        Assert.Contains(problems, p => p.Contains("isn't measured"));
    }

    private sealed class NoMeasurements : IMeasurementReader
    {
        public Task<IReadOnlyDictionary<string, double>> ReadMeasurementsAsync(EcuDefinition ecu, IReadOnlyList<string> resultNames, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double>());
    }

    private sealed class PickFirst(int index) : IChainPrompt
    {
        public Task<string> AskAsync(string question, IReadOnlyList<ChainChoice> choices, CancellationToken ct) => Task.FromResult(choices[Math.Min(index, choices.Count - 1)].Value);
    }

    private static Klemme15.Protocols.Simulation.DemoSignals DemoCar(bool bleeding = false) =>
        new(new NoMeasurements(), Db.Vehicles.SelectMany(v => v.Modules).First(m => m.IsEngine)) { ReadTime = TimeSpan.Zero, Bleeding = bleeding };

    [Fact]
    public async Task EveryChainReachesAVerdictOnADemoCar()
    {
        // The demo driver used to idle or hold 2,500 rpm only, so a chain that wants the engine off, 2,000 rpm or a hard
        // pull gave up with "Not enough steady readings".
        foreach (var chain in Db.Chains)
            for (var answer = 0; answer < 3; answer++)
            {
                var report = await ChainRunner.RunAsync(chain, DemoCar(), new PickFirst(answer), null, CancellationToken.None, speed: 100000, displacement: 3.0);
                Assert.DoesNotContain(report.Findings, f => f.Title.Contains("steady readings") || f.Title.Contains("can't be read") || f.Title.Contains("didn't report"));
                Assert.Contains(report.Findings, f => f.Severity != TestSeverity.Unknown);
            }
    }

    [Fact]
    public async Task TheBleedAssistantRunsOnADemoCar()
    {
        var report = await GuidedTests.RunAsync("cooling-bleed", DemoCar(bleeding: true), null, CancellationToken.None, 100000);
        Assert.Equal(TestSeverity.Ok, report.Findings[0].Severity);
        Assert.DoesNotContain(report.Findings, f => f.Title.Contains("battery dropped"));
    }

    [Fact]
    public async Task VacuumLeakIsFoundAndTheCrankcaseValveNamed()
    {
        // Warm, lean at idle (+15 %), fine at 2,500 rpm (+2 %).
        var car = new Car(n => n < 25
            ? new() { ["rpm"] = 750, ["coolant"] = 90, ["stft1"] = 5, ["ltft1"] = 10, ["maf"] = 3.4 }
            : new() { ["rpm"] = 2500, ["coolant"] = 90, ["stft1"] = 1, ["ltft1"] = 1, ["maf"] = 12 });
        var prompt = new Answer("suction");
        var report = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), car, prompt, null, CancellationToken.None, speed: 1000, displacement: 3.0);
        Assert.NotNull(prompt.Asked);
        Assert.Equal("Points to the crankcase vent valve", report.Findings[0].Title);
        Assert.Contains("+15.0 %", report.Findings[0].Explanation);
        Assert.Contains(report.Traces, t => t.Name == "Bank 1 total trim");
    }

    [Fact]
    public async Task ALeakOnBank2IsFoundToo()
    {
        // Issue #33: bank 1 healthy, bank 2 lean at idle (+15 %) and fine at 2,500 rpm (+4 %). Bank 1 alone said
        // "no vacuum leak found".
        var car = new Car(n => n < 25
            ? new() { ["rpm"] = 750, ["coolant"] = 90, ["stft1"] = 1, ["ltft1"] = 1, ["stft2"] = 5, ["ltft2"] = 10, ["maf"] = 3.4 }
            : new() { ["rpm"] = 2500, ["coolant"] = 90, ["stft1"] = 0, ["ltft1"] = 1, ["stft2"] = 2, ["ltft2"] = 2, ["maf"] = 12 });
        var report = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), car, new Answer("normal"), null, CancellationToken.None, speed: 1000, displacement: 3.0);
        Assert.Equal("Points to a vacuum leak", report.Findings[0].Title);
        Assert.Contains("Bank 2", report.Findings[0].Explanation);
        Assert.Contains("+15.0 %", report.Findings[0].Explanation);
        Assert.DoesNotContain(report.Findings, f => f.Title == "No vacuum leak found right now");
    }

    [Fact]
    public async Task BothBanksMustBeHealthyForTheAllClear()
    {
        // Bank 2 lean everywhere (+16 % / +15 %) while bank 1 is fine.
        var car = new Car(n => n < 25
            ? new() { ["rpm"] = 750, ["coolant"] = 90, ["stft1"] = 1, ["ltft1"] = 1, ["stft2"] = 6, ["ltft2"] = 10, ["maf"] = 3.4 }
            : new() { ["rpm"] = 2500, ["coolant"] = 90, ["stft1"] = 0, ["ltft1"] = 1, ["stft2"] = 5, ["ltft2"] = 10, ["maf"] = 12 });
        var report = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), car, new Answer("normal"), null, CancellationToken.None, speed: 1000, displacement: 3.0);
        Assert.Contains(report.Findings, f => f.Title == "Lean everywhere: fuel delivery or air mass meter" && f.Explanation.Contains("Bank 2"));
        Assert.DoesNotContain(report.Findings, f => f.Title == "No vacuum leak found right now");

        // A four-cylinder with one bank still gets the all-clear.
        var single = new Car(n => n < 25
            ? new() { ["rpm"] = 750, ["coolant"] = 90, ["stft1"] = 1, ["ltft1"] = 2, ["maf"] = 2.2 }
            : new() { ["rpm"] = 2500, ["coolant"] = 90, ["stft1"] = 0, ["ltft1"] = 2, ["maf"] = 8 });
        var fine = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), single, new Answer("skip"), null, CancellationToken.None, speed: 1000, displacement: 2.0);
        Assert.Equal("No vacuum leak found right now", fine.Findings[0].Title);
    }

    [Fact]
    public async Task UnderReadingAirMassMeterIsFlagged()
    {
        var car = new Car(n => n < 25
            ? new() { ["rpm"] = 750, ["coolant"] = 90, ["stft1"] = 6, ["ltft1"] = 8, ["maf"] = 1.2 }
            : new() { ["rpm"] = 2500, ["coolant"] = 90, ["stft1"] = 5, ["ltft1"] = 8, ["maf"] = 6 });
        var report = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), car, new Answer("normal"), null, CancellationToken.None, speed: 1000, displacement: 3.0);
        Assert.Contains(report.Findings, f => f.Title == "The air mass reading looks low");
        Assert.Contains(report.Findings, f => f.Title == "Lean everywhere: fuel delivery or air mass meter");
    }

    [Fact]
    public async Task ColdEngineStopsTheChain()
    {
        var car = new Car(_ => new() { ["rpm"] = 750, ["coolant"] = 30 });
        var report = await ChainRunner.RunAsync(Chain("vacuum-leak-hunter"), car, new Answer("skip"), null, CancellationToken.None, speed: 1000);
        Assert.Equal(TestSeverity.Unknown, report.Verdict);
        Assert.StartsWith("Warm the engine up first", report.Findings[0].Title);
    }

    [Fact]
    public async Task WeakAlternatorIsCaught()
    {
        // Rest 12.5 V; idle 13.9 V; under load it sags to 13.1 V.
        var car = new Car(n => n < 7 ? new() { ["rpm"] = 0, ["voltage"] = 12.5 }
            : n < 23 ? new() { ["rpm"] = 760, ["voltage"] = 13.9 }
            : new() { ["rpm"] = 2000, ["voltage"] = 13.1 });
        var report = await ChainRunner.RunAsync(Chain("charging-check"), car, null, null, CancellationToken.None, speed: 1000);
        Assert.Equal("The alternator can't keep up under load", report.Findings[0].Title);
        Assert.Equal(TestSeverity.Problem, report.Verdict);
    }

    [Fact]
    public async Task HealthyChargingSaysSo()
    {
        var car = new Car(n => n < 7 ? new() { ["rpm"] = 0, ["voltage"] = 12.6 }
            : n < 23 ? new() { ["rpm"] = 760, ["voltage"] = 14.2 }
            : new() { ["rpm"] = 2000, ["voltage"] = 14.0 });
        var report = await ChainRunner.RunAsync(Chain("charging-check"), car, null, null, CancellationToken.None, speed: 1000);
        Assert.Equal("Charging system healthy", report.Findings[0].Title);
    }

    [Fact]
    public async Task AThermostatStuckOpenIsCaughtAfterADrive()
    {
        var cold = new Car(n => n < 12 ? new() { ["rpm"] = 750, ["coolant"] = 62 } : new() { ["rpm"] = 2000, ["coolant"] = 66 });
        var report = await ChainRunner.RunAsync(Chain("warm-up-check"), cold, new Answer("long"), null, CancellationToken.None, speed: 1000);
        Assert.Equal("The engine isn't reaching temperature", report.Findings[0].Title);
        Assert.Equal(TestSeverity.Problem, report.Verdict);

        var healthy = new Car(n => n < 12 ? new() { ["rpm"] = 750, ["coolant"] = 96 } : new() { ["rpm"] = 2000, ["coolant"] = 98 });
        report = await ChainRunner.RunAsync(Chain("warm-up-check"), healthy, new Answer("long"), null, CancellationToken.None, speed: 1000);
        Assert.Equal("The engine reaches its normal temperature", report.Findings[0].Title);

        var notYet = new Car(n => n < 12 ? new() { ["rpm"] = 750, ["coolant"] = 62 } : new() { ["rpm"] = 2000, ["coolant"] = 66 });
        report = await ChainRunner.RunAsync(Chain("warm-up-check"), notYet, new Answer("short"), null, CancellationToken.None, speed: 1000);
        Assert.Equal("Too early to tell", report.Findings[0].Title);
    }
}
