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

namespace Klemme15.Protocols.Simulation;

/// <summary>
/// Engine signals for the demo car's guided tests. It plays a driver who holds 2,500 rpm when asked, and an engine with
/// a small vacuum leak (lean at idle, fine under load), a slightly rough cylinder 3 and healthy VANOS. Made up.
/// </summary>
public sealed class DemoSignals(IMeasurementReader measurements, EcuDefinition engine) : ISignalSource, IDemoDriver
{
    private readonly Random _random = new(7);
    private int _reads;

    /// <summary>
    /// The rough idle and air conditioning check is running: the driver stays off the pedal, switches the air
    /// conditioning on partway through, and the engine dips a little as the compressor engages.
    /// </summary>
    public bool IdleCheck { get; init; }

    /// <summary>What the demo "actuator" last asked the pump for (0-1), or null when the engine computer drives it.</summary>
    public double? PumpCommand { get; set; }

    /// <summary>The bleed assistant is running: engine off and cool, and the pump starts once the pedal has been held down.</summary>
    public bool Bleeding { get; init; }

    /// <summary>How long one reading takes, like on a real car.</summary>
    public TimeSpan ReadTime { get; init; } = TimeSpan.FromMilliseconds(30);

    private double? _aim;
    private double _before = 760;
    private int _aimedAt;

    /// <summary>The driver does what a diagnostic chain asks, a few readings later.</summary>
    public void Aim(double? minRpm, double? maxRpm)
    {
        _before = Aimed;
        _aimedAt = _aim is null ? _reads - 10 : _reads;   // the first request is how the car already stands
        _aim = maxRpm is <= 300 ? 0 : (minRpm, maxRpm) switch
        {
            ( <= 700, _) => 760,
            ({ } lo, { } hi) => (lo + hi) / 2,
            ({ } lo, null) => lo + 200,
            _ => 760,
        };
    }

    private double Aimed => _aim is not { } aim ? 760 : _reads - _aimedAt > 4 ? aim : _before;

    private double J(double centre, double spread) => centre + (_random.NextDouble() - 0.5) * 2 * spread;

    public async Task<IReadOnlyDictionary<string, double>> ReadAsync(IReadOnlyCollection<string> signals, CancellationToken ct = default)
    {
        _reads++;
        // Idle for the first readings of a test, then the "driver" holds 2,500 rpm for a while, then idles again.
        var idleCheck = IdleCheck;
        var loaded = !idleCheck && _reads % 90 is > 34 and < 75;
        var rpm = loaded ? J(2500, 60) : J(760, 15);
        if (_aim is not null)
        {
            loaded = Aimed > 1500;
            rpm = Aimed == 0 ? 0 : J(Aimed, loaded ? 60 : 15);
        }
        if (Bleeding) (rpm, loaded) = (0, false);
        var off = rpm == 0;
        if (idleCheck && _reads is >= 50 and < 53) rpm = J(655, 10);
        var values = new Dictionary<string, double>
        {
            ["rpm"] = rpm, ["coolant"] = Bleeding ? 24 : 92, ["voltage"] = Bleeding ? J(13.4, 0.05) : off ? J(12.5, 0.02) : J(14.1, 0.04),
            // Manifold pressure in kPa: outside air with the engine off, and a turbo that falls a little short on a full pull.
            ["baro"] = 100, ["map"] = off ? 100 : rpm > 3500 ? J(138, 2) : loaded ? J(45, 2) : J(33, 1), ["o2b1s2"] = J(0.72, 0.02),
            ["maf"] = off ? 0 : loaded ? J(11.5, 0.4) : J(3.6, 0.15), ["load"] = loaded ? J(24, 1) : J(18, 1),
            ["stft1"] = loaded ? J(1, 2) : J(4, 2), ["ltft1"] = loaded ? J(2, 0.5) : J(10, 0.5),
            ["stft2"] = loaded ? J(0, 2) : J(3, 2), ["ltft2"] = loaded ? J(1, 0.5) : J(9, 0.5),
        };
        if (idleCheck)
        {
            values["idle_target"] = 760;
            values["ac"] = _reads >= 48 ? 1 : 0;
            values["ac_compressor"] = _reads >= 50 ? 1 : 0;
        }
        // A slightly tired electric water pump: it reaches about 90 % of what's asked, a bit less at high demand.
        if (PumpCommand is { } cmd)
        {
            values["rpm"] = 0;
            values["voltage"] = 12.5;
            values["coolant"] = 24;
            values["pump_target"] = cmd * 100;
            values["pump_speed"] = Math.Max(0, cmd * 100 * (cmd > 0.7 ? 0.82 : 0.92) + J(0, 1.5));
        }
        else if (Bleeding)
        {
            // The driver holds the pedal down for 10 seconds, then the engine computer runs the pump by itself.
            var on = _reads > 20;
            values["pump_target"] = on ? 90 : 0;
            values["pump_speed"] = on ? J(84, 1.5) : 0;
        }
        else
        {
            var target = loaded ? 72 : 38;
            values["pump_target"] = target;
            values["pump_speed"] = target * (loaded ? 0.86 : 0.93) + J(0, 1.2);
        }
        var bmw = signals.Where(s => !values.ContainsKey(s) && EngineSignals.BmwNames.ContainsKey(s)).ToList();
        if (bmw.Count > 0)
        {
            var read = await measurements.ReadMeasurementsAsync(engine, bmw.SelectMany(s => EngineSignals.BmwNames[s]).ToList(), ct);
            foreach (var s in bmw)
                if (EngineSignals.BmwNames[s].Where(read.ContainsKey).Select(n => read[n]).Cast<double?>().FirstOrDefault() is { } d)
                    values[s] = d;
        }
        else if (ReadTime > TimeSpan.Zero) await Task.Delay(ReadTime, ct);
        return values.Where(kv => signals.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}
