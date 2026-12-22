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

/// <summary>The misfire, boost, catalytic converter and crankcase vent chains, on made-up healthy and faulty cars.</summary>
public class ChainTriageTests
{
    private static readonly VehicleDatabase Db = VehicleDatabase.Load(Path.Combine(Path.GetTempPath(), "klemme15-no-overrides"));
    private static DiagnosticChain Chain(string id) => Db.Chains.Single(c => c.Id == id);
    private static VehicleModel Model(string engine) => new() { Id = "x", FamilyId = "E9x", Name = "x", Engine = engine };

    /// <summary>A driver who does what each step asks: the car's values depend on which step is waiting.</summary>
    private sealed class Driver(DiagnosticChain chain, Func<string, int, Dictionary<string, double>> values) : ISignalSource, IProgress<TestProgress>
    {
        private string _step = "";
        private int _n;
        public void Report(TestProgress p)
        {
            var step = chain.Steps.FirstOrDefault(s => s.Type == "measure" && s.Say == p.Instruction)?.Id ?? "";
            if (step.Length > 0) _step = step;
        }
        public Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<string, double>>(values(_step, _n++).Where(kv => signals.Contains(kv.Key)).ToDictionary());
    }

    /// <summary>Answers by the first word pair it recognises: "question id=answer".</summary>
    private sealed class Answers(DiagnosticChain chain, IReadOnlyDictionary<string, string> answers) : IChainPrompt
    {
        public List<string> Asked { get; } = [];
        public Task<string> AskAsync(string question, IReadOnlyList<ChainChoice> choices, CancellationToken ct)
        {
            var id = chain.Steps.Single(s => s.Type == "ask" && s.Say == question).Id!;
            Asked.Add(id);
            Assert.Contains(choices, c => c.Value == answers[id]);
            return Task.FromResult(answers[id]);
        }
    }

    private static async Task<(TestReport Report, List<string> Asked)> Run(string id, Func<string, int, Dictionary<string, double>> car, string answers)
    {
        var chain = Chain(id);
        // A step's instruction is only shown once it has read something, so the very first reads of a step still see
        // the step before it: start each step in the state its band needs.
        var driver = new Driver(chain, (step, n) => car(step, n));
        var prompt = new Answers(chain, answers.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]));
        var report = await ChainRunner.RunAsync(chain, driver, prompt, driver, CancellationToken.None, speed: 100_000, displacement: 3.0);
        Assert.All(report.Findings, f => { Assert.DoesNotContain("{", f.Title + f.Explanation); Assert.DoesNotContain("NaN", f.Title + f.Explanation); });
        return (report, prompt.Asked);
    }

    // ---------------------------------------------------------------- misfires

    private static Func<string, int, Dictionary<string, double>> Trims(double? idle, double? high) => (step, _) =>
    {
        var v = new Dictionary<string, double> { ["coolant"] = 90, ["rpm"] = step == "high" ? 2500 : 750 };
        if ((step == "high" ? high : idle) is { } t) { v["stft1"] = 0; v["ltft1"] = t; }
        return v;
    };

    [Theory]
    [InlineData("flashing=no which=one coil=moved", "Points to the ignition coil")]
    [InlineData("flashing=no which=one coil=notyet", "One cylinder: swap its coil first")]
    [InlineData("flashing=no which=one coil=stayed plug=notyet", "Coil ruled out: the plug is next")]
    [InlineData("flashing=no which=one coil=stayed plug=fixed", "Points to the spark plug")]
    [InlineData("flashing=no which=one coil=stayed plug=stayed comp=notyet", "Coil and plug ruled out: measure the compression")]
    [InlineData("flashing=no which=one coil=stayed plug=stayed comp=low", "Points to a mechanical fault")]
    [InlineData("flashing=no which=one coil=stayed plug=stayed comp=even", "Points to that cylinder's injector")]
    [InlineData("flashing=no which=pair comp=notyet", "Two neighbours: measure the compression")]
    [InlineData("flashing=no which=pair comp=low", "Points to a mechanical fault")]
    [InlineData("flashing=no which=many", "Several cylinders, and the mixture looks fine")]
    public async Task AMisfireFollowsWhatWasSwapped(string answers, string expected)
    {
        var (report, _) = await Run("misfire-triage", Trims(1, 2), answers);
        Assert.Equal(expected, report.Findings[0].Title);
        // The same car without fuel trims gives the same answer, except where the mixture is what's in question.
        (report, _) = await Run("misfire-triage", Trims(null, null), answers);
        Assert.Equal(answers.EndsWith("many") ? "Several cylinders, and this engine didn't report its fuel trims" : expected, report.Findings[0].Title);
    }

    [Fact]
    public async Task AFlashingLightStopsTheTriageAtOnce()
    {
        var (report, asked) = await Run("misfire-triage", Trims(15, 2), "flashing=yes");
        Assert.Equal(["flashing"], asked);
        Assert.Equal("Stop driving until this is fixed", Assert.Single(report.Findings).Title);
    }

    [Theory]
    [InlineData(16, 3, "The mixture points to a vacuum leak")]
    [InlineData(14, 13, "Lean at 2,500 rpm: check the fuel supply")]
    [InlineData(2, 14, "Lean at 2,500 rpm: check the fuel supply")]
    [InlineData(-15, -14, "Rich: too much fuel")]
    [InlineData(12, 8, "The mixture is off, without a clear pattern")]
    public async Task SeveralCylindersWithTheMixtureOffPointToTheMixture(double idle, double high, string expected)
    {
        var (report, _) = await Run("misfire-triage", Trims(idle, high), "flashing=no which=many");
        Assert.Equal(expected, report.Findings[0].Title);
        Assert.DoesNotContain(report.Findings, f => f.Title.Contains("looks fine"));
    }

    // ---------------------------------------------------------------- boost

    private static Func<string, int, Dictionary<string, double>> Turbo(double? outside, double peak, bool baroOnly = false) => (step, n) =>
    {
        var v = new Dictionary<string, double> { ["coolant"] = 92, ["rpm"] = step == "pull" ? 3500 : 0 };
        if (outside is { } o)
        {
            v["baro"] = o;
            if (!baroOnly || step == "pull") v["map"] = step == "pull" ? (n % 2 == 0 ? peak : peak - 15) : o;
        }
        return v;
    };

    [Theory]
    [InlineData(100, 172, "others=no hoses=no noise=none", "Boost built up this time")]
    [InlineData(100, 130, "others=no hoses=no noise=none", "Boost is lower than expected")]
    [InlineData(100, 130, "others=no hoses=no noise=hiss", "Points to a boost leak")]
    [InlineData(100, 130, "others=no hoses=skip noise=clank", "Points to worn wastegates")]
    [InlineData(100, 99, "others=no hoses=no noise=none", "The engine isn't making boost")]
    [InlineData(100, 99, "others=yes hoses=no noise=none", "Fix those other faults first")]
    [InlineData(100, 130, "others=no hoses=yes noise=none", "Points to the loose or split hose you found")]
    // In the mountains the same boost is a lower absolute pressure: it's compared with the outside air, not sea level.
    [InlineData(80, 145, "others=no hoses=no noise=none", "Boost built up this time")]
    public async Task BoostIsMeasuredAgainstTheOutsideAir(double outside, double peak, string answers, string expected)
    {
        foreach (var baroOnly in new[] { false, true })
        {
            var (report, _) = await Run("boost-check", Turbo(outside, peak, baroOnly), answers);
            Assert.Equal(expected, report.Findings[0].Title);
        }
    }

    [Fact]
    public async Task WithoutManifoldPressureTheBoostCheckSaysSo()
    {
        var (report, _) = await Run("boost-check", Turbo(null, 0), "others=no hoses=no noise=hiss");
        Assert.Equal("This engine computer didn't report its manifold pressure", report.Findings[0].Title);
        Assert.DoesNotContain(report.Findings, f => f.Severity is TestSeverity.Problem or TestSeverity.Ok);
    }

    // ---------------------------------------------------------------- catalytic converter

    private static Func<string, int, Dictionary<string, double>> Rear(double? low, double high, double trim = 1) => (step, n) =>
    {
        var v = new Dictionary<string, double> { ["coolant"] = 95, ["rpm"] = step.Length > 0 || n > 3 ? 2500 : 750, ["stft1"] = 0, ["ltft1"] = trim };
        if (low is { } l) v["o2b1s2"] = n % 2 == 0 ? l : high;
        return v;
    };

    [Theory]
    [InlineData(0.72, 0.76, 1, "misfire=no leak=no", "The rear sensor is steady: don't buy a converter yet")]
    [InlineData(0.15, 0.80, 1, "misfire=no leak=no", "Points to a worn converter")]
    [InlineData(0.08, 0.12, 1, "misfire=no leak=no", "The rear sensor stays low")]
    [InlineData(0.42, 0.66, 1, "misfire=no leak=no", "In between: no clear answer")]
    [InlineData(0.15, 0.80, 1, "misfire=yes leak=no", "Fix the misfire first")]
    [InlineData(0.15, 0.80, 1, "misfire=no leak=yes", "Fix the exhaust leak first")]
    [InlineData(0.15, 0.80, 14, "misfire=no leak=no", "Sort the mixture out first")]
    public async Task TheRearSensorIsJudgedOnlyAfterTheCheaperCauses(double low, double high, double trim, string answers, string expected)
    {
        var (report, _) = await Run("catalyst-check", Rear(low, high, trim), answers);
        Assert.Equal(expected, report.Findings[0].Title);
    }

    [Fact]
    public async Task WithoutARearSensorTheConverterIsNotJudged()
    {
        var (report, _) = await Run("catalyst-check", Rear(null, 0), "misfire=no leak=no");
        Assert.Equal("This engine computer didn't report the rear sensor", Assert.Single(report.Findings).Title);
    }

    // ---------------------------------------------------------------- crankcase vent

    [Theory]
    [InlineData("cap=hard gauge=none", "Too much vacuum: points to the crankcase vent valve")]
    [InlineData("cap=slight gauge=high", "Too much vacuum: points to the crankcase vent valve")]
    [InlineData("cap=push gauge=none", "Pressure in the crankcase: points to a blocked vent or a worn engine")]
    [InlineData("cap=slight gauge=none", "No sign of a vent fault right now")]
    [InlineData("cap=hard gauge=near", "The crankcase vacuum matches BMW's figure")]   // the gauge beats the hand
    [InlineData("cap=skip gauge=none", "Not enough to judge the vent valve")]
    public async Task TheVentValveIsJudgedByGaugeFirstThenByHand(string answers, string expected)
    {
        foreach (var trim in new double?[] { 1, null })
        {
            var (report, _) = await Run("crankcase-vent-check", Trims(trim, trim), answers);
            Assert.Equal(expected, report.Findings[0].Title);
        }
        var (lean, _) = await Run("crankcase-vent-check", Trims(15, 15), answers);
        Assert.Contains(lean.Findings, f => f.Title == "The mixture is lean at idle");
    }

    // ---------------------------------------------------------------- which car gets which chain

    [Fact]
    public void ChainsAreOnlyOfferedToEnginesTheyFit()
    {
        string[] For(string code, string? engine) => Db.ChainsFor(code, engine is null ? null : Model(engine)).Select(c => c.Id).ToArray();
        Assert.Equal(["boost-check"], For("P0299", "N54 3.0 L twin-turbo inline-6 (N55 from 2011)"));
        Assert.Equal(["boost-check"], For("30FF", "N55 3.0 L turbo inline-6"));
        Assert.Empty(For("P0299", "N20 2.0 L turbo inline-4"));
        Assert.Empty(For("P0299", "M57 3.0 L diesel inline-6"));
        Assert.Equal(["boost-check"], For("P0299", null));   // an unknown engine isn't refused
        Assert.Equal(["crankcase-vent-check"], For("P0172", "M52TU 2.5 L inline-6"));
        Assert.Empty(For("P0172", "N54 3.0 L twin-turbo inline-6"));
        Assert.Equal(["misfire-triage"], For("29CD", "N52 3.0 L inline-6"));
        Assert.Empty(For("P0300", "N47 2.0 L diesel inline-4"));
        Assert.Equal(["vacuum-leak-hunter"], For("P0171", "M54 3.0 L inline-6"));

        Assert.Contains("N54", Chain("boost-check").NotForEngine(Model("N52 3.0 L inline-6")));
        Assert.Null(Chain("charging-check").NotForEngine(Model("M57 3.0 L diesel inline-6")));
    }

    [Fact]
    public void EveryFaultAChainIsOfferedForIsInTheDatabase()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Klemme15.slnx")) && !Directory.Exists(Path.Combine(root, "src", "Klemme15.Data"))) root = Path.GetDirectoryName(root)!;
        var db = Path.Combine(root, "src", "Klemme15.Data", "db");
        HashSet<string> Codes(string file) => System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(db, file))).RootElement.GetProperty("codes").EnumerateObject().Select(p => p.Name).ToHashSet();
        var known = Codes("obd-codes.json").Union(Codes("obd-generic.json"))
            .Union(System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(db, "bmw-codes.json"))).RootElement.GetProperty("modules")
                .EnumerateObject().Where(m => m.Name.EndsWith(".DME")).SelectMany(m => m.Value.EnumerateObject()).Select(p => p.Name)).ToHashSet();
        Assert.All(Db.Chains.SelectMany(c => c.Faults), f => Assert.Contains(f, known));
    }

    [Fact]
    public void ATextThatUsesAnUnmeasuredValueOrABadEngineCodeIsRefused()
    {
        var (chains, problems) = ChainLoader.Load("""
            { "chains": [ { "id": "bad", "title": "t", "summary": "s", "engines": ["the 335i"],
              "steps": [ { "type": "measure", "id": "idle", "signals": ["rpm"] } ],
              "verdicts": [ { "when": "idle.rpm > 1", "title": "x", "text": "{idle.rpm:0} rpm, {idle.boost:0} kPa" } ] } ] }
            """);
        Assert.Empty(chains);
        Assert.Contains(problems, p => p.Contains("idle.boost"));
        Assert.DoesNotContain(problems, p => p.Contains("'idle.rpm'"));
        Assert.Contains(problems, p => p.Contains("the 335i"));
    }
}
