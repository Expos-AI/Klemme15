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

namespace Klemme15.Protocols;

/// <summary>
/// Live values read from an E46-era engine computer over DS2, for engines that don't answer OBD-II on the K-line.
/// </summary>
/// <remarks>
/// <para>
/// So far only the Siemens MS42 (M52TU engine, part 7500255), whose OBD-II stayed silent on the E46 in issue #40 while
/// it answered DS2. One request, $0B $03, returns its status block; where each value sits and how it's scaled come from
/// DS2PlusPlus (github.com/inferiorhumanorgans/DS2PlusPlus, dpp-json/dme/ms-42.0, whose part list names 7500255).
/// Positions count from the status byte, values are big-endian. None of it is confirmed on a car yet, so the values
/// carry "(DS2)" in their names and the live page says they're experimental.
/// </para>
/// <para>
/// The request only reads. Other engine computers get no DS2 values until their layout is known: a wrong layout would
/// show believable wrong numbers.
/// </para>
/// </remarks>
public static class Ds2EngineValues
{
    public const string Prefix = "ds2:";

    /// <summary>The status request: read-only.</summary>
    public static readonly byte[] Request = [0x0B, 0x03];

    /// <summary>Engine computers whose status layout is known, by part number.</summary>
    public static readonly IReadOnlySet<string> KnownParts = new HashSet<string> { "7500255" };

    private sealed record Value(string Id, string Name, string Unit, int Position, int Length, double Scale, double Offset, double? Min, double? Max);

    private static readonly Value[] Ms42 =
    [
        new("rpm", CoreText.Key("Engine speed (DS2)"), "rpm", 1, 2, 1, 0, 0, 8000),
        new("speed", CoreText.Key("Vehicle speed (DS2)"), "km/h", 3, 1, 1, 0, 0, 260),
        new("iat", CoreText.Key("Intake air temperature (DS2)"), "°C", 8, 1, 0.75, -48, -40, 120),
        new("coolant", CoreText.Key("Coolant temperature (DS2)"), "°C", 9, 1, 0.75, -48, -40, 130),
        new("oil", CoreText.Key("Oil temperature (DS2)"), "°C", 10, 1, 0.7961, -48, -40, 160),
        new("coolant-out", CoreText.Key("Radiator outlet temperature (DS2)"), "°C", 11, 1, 0.75, -48, -40, 130),
        new("timing", CoreText.Key("Ignition timing (DS2)"), "°", 12, 1, 0.375, -60, -20, 60),
        new("voltage", CoreText.Key("Battery voltage (DS2)"), "V", 21, 1, 0.10196, 0, 0, 18),
    ];

    public static IReadOnlyList<LiveParameter> Parameters { get; } = Ms42.Select(v => new LiveParameter
    {
        Id = "ds2-" + v.Id,
        Name = v.Name,
        Unit = v.Unit,
        Source = Prefix + v.Id,
        Min = v.Min,
        Max = v.Max,
    }).ToList();

    public static bool IsDs2(LiveParameter p) => p.Source.StartsWith(Prefix, StringComparison.Ordinal);

    public static string UnknownEngine =>
        CoreText.T("only known for the MS42 engine computer (part 7500255) so far");

    /// <summary>
    /// The value from a status answer (status byte first), or null when the answer is too short or not accepted.
    /// </summary>
    public static double? Decode(LiveParameter p, ReadOnlySpan<byte> data)
    {
        var v = Ms42.FirstOrDefault(x => Prefix + x.Id == p.Source);
        if (v is null || data.Length < v.Position + v.Length || data[0] != 0xA0) return null;
        var raw = 0;
        for (var i = 0; i < v.Length; i++) raw = (raw << 8) | data[v.Position + i];
        return Math.Round(raw * v.Scale + v.Offset, 2);
    }
}
