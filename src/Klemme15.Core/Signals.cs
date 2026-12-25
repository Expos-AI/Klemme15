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
using Klemme15.Core.GhostHunter;

namespace Klemme15.Core;

/// <summary>Reads BMW measurement values by result name ("STAT_LAUFUNRUHE_ZYL1_WERT"). Missing ones are left out.</summary>
public interface IMeasurementReader
{
    Task<IReadOnlyDictionary<string, double>> ReadMeasurementsAsync(EcuDefinition ecu, IReadOnlyList<string> resultNames, CancellationToken ct = default);

    /// <summary>Names whose table entry contradicts itself about which cylinder it is (known once values have been read).</summary>
    IReadOnlyCollection<string> DoubtfulNames(EcuDefinition ecu) => [];
}

/// <summary>
/// Named engine signals for guided tests ("rpm", "stft1", "rough3", "vanos_in_actual"), from whatever the connection
/// offers: the standard OBD values the engine computer reports, and BMW's own measurement values.
/// </summary>
public interface ISignalSource
{
    Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default);

    /// <summary>Signals that may belong to another cylinder than their name says ("rough4"), because BMW's table contradicts itself.</summary>
    IReadOnlyCollection<string> Doubtful => [];
}

public sealed class EngineSignals(IDiagnosticBackend backend, EcuDefinition engine, IMeasurementReader? measurements) : ISignalSource
{
    /// <summary>The most cylinders any of these cars has (the V10).</summary>
    public const int MostCylinders = 10;

    /// <summary>
    /// BMW result names that carry each signal on E90-family engine computers, in order of preference. RealTableTests
    /// checks every one against the downloaded tables before a release. 0x581B and 0x581D only count where BMW describes
    /// them as valve opening and closing angles (<see cref="MeasurementNames.IsSomethingElse"/>): on MEVD17 those are the
    /// targets given the same way as the actual angles, while on MSD85 the same numbers are a voltage and a current.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> BmwNames = new Dictionary<string, string[]>
    {
        ["rpm"] = ["STAT_MOTORDREHZAHL_WERT"],
        ["coolant"] = ["STAT_KUEHLMITTELTEMPERATUR_WERT", "STAT_MOTORTEMPERATUR_WERT"],
        ["voltage"] = ["STAT_UBATT_WERT"],
        ["stft1"] = ["STAT_INTEGRATOR_BANK1_WERT", "STAT_LAMBDA_INTEGRATOR_GRUPPE1_WERT"],
        ["stft2"] = ["STAT_INTEGRATOR_BANK2_WERT", "STAT_LAMBDA_INTEGRATOR_GRUPPE2_WERT"],
        ["ltft1"] = ["STAT_ADAPTION_MULTIPLIKATIV_BANK1_WERT", "STAT_LAMBDA_ADAPTION_MULTIPLIKATIV_GRUPPE1_WERT"],
        ["ltft2"] = ["STAT_ADAPTION_MULTIPLIKATIV_BANK2_WERT", "STAT_LAMBDA_ADAPTION_MULTIPLIKATIV_GRUPPE2_WERT"],
        ["vanos_in_target"] = ["STAT_VVT_EINLASSSPREIZUNG_SOLL_WERT", "STAT_0x581B_WERT", "STAT_NW_EINLASSSPREIZUNG_SOLL_WERT", "STAT_VANOS_SOLLPOSITION_EINLASS_B1_WERT"],
        ["vanos_in_actual"] = ["STAT_NW_EINLASSSPREIZUNG_WERT", "STAT_VANOS_ISTPOSITION_EINLASS_B1_WERT"],
        ["vanos_ex_target"] = ["STAT_0x581D_WERT", "STAT_NW_AUSLASS_SOLL_WERT", "STAT_VANOS_SOLLPOSITION_AUSLASS_B1_WERT"],
        ["vanos_ex_actual"] = ["STAT_NW_AUSLASSSPREIZUNG_WERT", "STAT_VANOS_ISTPOSITION_AUSLASS_B1_WERT"],
        ["rough1"] = ["STAT_LAUFUNRUHE_ZYL1_WERT"], ["rough2"] = ["STAT_LAUFUNRUHE_ZYL2_WERT"],
        ["rough3"] = ["STAT_LAUFUNRUHE_ZYL3_WERT"], ["rough4"] = ["STAT_LAUFUNRUHE_ZYL4_WERT"],
        ["rough5"] = ["STAT_LAUFUNRUHE_ZYL5_WERT"], ["rough6"] = ["STAT_LAUFUNRUHE_ZYL6_WERT"],
        ["rough7"] = ["STAT_LAUFUNRUHE_ZYL7_WERT"], ["rough8"] = ["STAT_LAUFUNRUHE_ZYL8_WERT"],
        ["rough9"] = ["STAT_LAUFUNRUHE_ZYL9_WERT"], ["rough10"] = ["STAT_LAUFUNRUHE_ZYL10_WERT"],
        // Electric water pump (N51/N52/N53/N54/N55): actual and requested speed, and its current.
        ["pump_speed"] = ["STAT_WASSERPUMPE_DREHZAHL_WERT", "STAT_EWAP_DREHZAHL_WERT"],
        ["pump_target"] = ["STAT_WASSERPUMPE_DREHZAHL_SOLL_WERT", "STAT_EWAP_DREHZAHL_SOLL_WERT"],
        ["pump_current"] = ["STAT_WASSERPUMPE_STROM_WERT"],
        // Idle and air conditioning (names from the MSV70 measurement table): the idle speed the engine computer aims
        // for, whether the air conditioning is on, and whether the compressor's relay is closed.
        ["idle_target"] = ["STAT_LEERLAUFDREHZAHL_SOLL_WERT"],
        ["ac"] = ["STAT_KLIMA_EIN"],
        ["ac_compressor"] = ["STAT_KLIMAKOMPRESSORRELAIS_EIN"],
    };

    private static readonly HashSet<string> ObdIds = ["rpm", "coolant", "voltage", "stft1", "stft2", "ltft1", "ltft2", "speed", "maf", "load", "iat", "map", "throttle", "timing", "baro", "o2b1s1", "o2b1s2", "oiltemp", "ambient"];

    public IReadOnlyCollection<string> Doubtful =>
        measurements?.DoubtfulNames(engine) is { Count: > 0 } names ? [.. BmwNames.Where(kv => kv.Value.Any(n => names.Contains(n, StringComparer.OrdinalIgnoreCase))).Select(kv => kv.Key)] : [];

    /// <summary>Reads the signals it can. Fuel trims are in percent whichever way the engine computer gives them.</summary>
    public async Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default)
    {
        var values = new Dictionary<string, double>();
        var obd = backend.GetLiveParameters(engine).Where(p => ObdIds.Contains(p.Id) && signals.Contains(p.Id)).ToList();
        if (obd.Count > 0)
        {
            try
            {
                foreach (var v in await backend.ReadLiveAsync(engine, obd, ct))
                    if (v.Value is { } d) values[v.Parameter.Id] = d;
            }
            catch (Exception e) when (e is DiagnosticException or TimeoutException or NotSupportedException) { }
        }

        var missing = signals.Where(s => !values.ContainsKey(s) && BmwNames.ContainsKey(s)).ToList();
        if (missing.Count > 0 && measurements is not null)
        {
            var names = missing.SelectMany(s => BmwNames[s]).Distinct().ToList();
            IReadOnlyDictionary<string, double> read;
            try { read = await measurements.ReadMeasurementsAsync(engine, names, ct); }
            catch (Exception e) when (e is DiagnosticException or TimeoutException or NotSupportedException) { read = new Dictionary<string, double>(); }
            foreach (var s in missing)
                if (BmwNames[s].Select(n => read.TryGetValue(n, out var d) ? d : (double?)null).FirstOrDefault(d => d is not null) is { } value)
                    values[s] = value;
        }
        return values;
    }

    public static string Format(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// Stands between the car and a test, and keeps back values that can't be real (a fuel trim of -100 %, an engine at
/// 40,000 rpm). A single one is a glitch and is skipped. When they keep coming, Klemme15 is reading the wrong thing,
/// and <see cref="Judge"/> says so instead of letting the test blame a part.
/// </summary>
public sealed class CheckedSignals(ISignalSource inner) : ISignalSource
{
    /// <summary>What each value can be on any of these cars, with room to spare.</summary>
    public static readonly IReadOnlyDictionary<string, (double Min, double Max)> Limits = new Dictionary<string, (double, double)>
    {
        ["rpm"] = (0, 10000), ["idle_target"] = (0, 3000), ["speed"] = (0, 400), ["coolant"] = (-60, 160), ["voltage"] = (0, 25),
        ["stft1"] = (-60, 60), ["stft2"] = (-60, 60), ["ltft1"] = (-60, 60), ["ltft2"] = (-60, 60),
        ["vanos_in_target"] = (-300, 300), ["vanos_in_actual"] = (-300, 300), ["vanos_ex_target"] = (-300, 300), ["vanos_ex_actual"] = (-300, 300),
        ["pump_speed"] = (0, 10000), ["pump_target"] = (0, 10000), ["pump_current"] = (0, 200), ["oiltemp"] = (-60, 210), ["maf"] = (0, 700),
    };

    private readonly Dictionary<string, (int Seen, int Impossible, double Example)> _seen = [];

    public IReadOnlyCollection<string> Doubtful => inner.Doubtful;

    public async Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default)
    {
        var read = await inner.ReadAsync(signals, ct);
        var kept = new Dictionary<string, double>();
        foreach (var (id, value) in read)
        {
            var bad = !double.IsFinite(value) || Limits.TryGetValue(id, out var l) && (value < l.Min || value > l.Max);
            var (seen, impossible, example) = _seen.GetValueOrDefault(id);
            _seen[id] = (seen + 1, impossible + (bad ? 1 : 0), bad ? value : example);
            if (!bad) kept[id] = value;
        }
        return kept;
    }

    private static string Label(string id) => id switch
    {
        "vanos_in_target" => CoreText.T("Intake target"), "vanos_in_actual" => CoreText.T("Intake actual"),
        "vanos_ex_target" => CoreText.T("Exhaust target"), "vanos_ex_actual" => CoreText.T("Exhaust actual"),
        "pump_target" => CoreText.T("Pump requested"), "pump_speed" => CoreText.T("Pump actual"),
        _ => SignalLabels.Shown(id),
    };

    /// <summary>The test's own result, or, when a value it used kept being impossible, a result that says so and names no part.</summary>
    public TestReport Judge(TestReport report)
    {
        var wrong = _seen.Where(kv => kv.Value.Impossible >= 3 && kv.Value.Impossible * 5 >= kv.Value.Seen || kv.Value.Impossible > 0 && kv.Value.Impossible == kv.Value.Seen)
            .Select(kv => (kv.Key, kv.Value.Example)).ToList();
        if (wrong.Count == 0) return report;
        var list = string.Join(", ", wrong.Select(w => $"{Label(w.Key)} {w.Example.ToString("0.#", CultureInfo.CurrentCulture)} {SignalLabels.Unit(w.Key)}".TrimEnd()));
        return TestReport.Stop(CoreText.T("The readings can't be right"),
            CoreText.F($"Klemme15 read values no working or broken part can cause: {list}. It's probably reading them the wrong way on this engine computer. This says nothing about your car: don't replace parts because of it. Please open an issue on GitHub and attach a saved log.")) with { Traces = report.Traces };
    }
}
