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
using System.Text.RegularExpressions;

namespace Klemme15.Core;

/// <summary>What a wideband controller's serial output shows.</summary>
public enum WidebandShows
{
    /// <summary>Decide from the line: "lambda" in it, or a value below 2, is lambda; anything else is an air-fuel ratio.</summary>
    Detect,
    AirFuelRatio,
    Lambda,
}

/// <summary>One reading from a wideband: lambda and the air-fuel ratio for the fuel it was set up with.</summary>
public readonly record struct WidebandReading(double Lambda, double AirFuelRatio, DateTimeOffset At);

/// <summary>
/// Settings for a wideband controller that prints its reading as text over USB or serial, one reading per line. AEM's
/// X-Series gauges print the value and a line break ("14.7", 9600 baud, per AEM's 30-0300 manual); 14Point7's
/// Spartan 3 answers "AFR = 14.7, ..." when sent G (per 14Point7's forum). Binary protocols (Innovate MTS, PLX) aren't
/// read yet.
/// </summary>
public sealed record WidebandSetup
{
    public required string Port { get; init; }
    public int BaudRate { get; init; } = 9600;
    public WidebandShows Shows { get; init; } = WidebandShows.Detect;

    /// <summary>Text sent before each reading, for controllers that answer on request (G for a Spartan 3). Empty: just listen.</summary>
    public string Poll { get; init; } = "";

    /// <summary>The stoichiometric ratio of the fuel: 14.7 for petrol, 14.5 for diesel.</summary>
    public double Stoichiometric { get; init; } = 14.7;
}

/// <summary>Turns one line from a wideband into a reading.</summary>
public static partial class WidebandLine
{
    [GeneratedRegex(@"[-+]?\d+(?:[.,]\d+)?")]
    private static partial Regex NumberPattern();

    /// <summary>
    /// The first number in the line, as lambda and AFR. False for a line without a number, or one outside what a
    /// wideband can show (lambda 0.5 to 3, which also drops a sensor still warming up and reporting a placeholder).
    /// </summary>
    public static bool TryParse(string line, WidebandSetup setup, DateTimeOffset at, out WidebandReading reading)
    {
        reading = default;
        if (string.IsNullOrWhiteSpace(line) || line.Length > 200) return false;
        var match = NumberPattern().Match(line);
        if (!match.Success || !double.TryParse(match.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return false;
        var isLambda = setup.Shows switch
        {
            WidebandShows.Lambda => true,
            WidebandShows.AirFuelRatio => false,
            _ => line.Contains("lambda", StringComparison.OrdinalIgnoreCase) || (!line.Contains("afr", StringComparison.OrdinalIgnoreCase) && value < 2),
        };
        var lambda = isLambda ? value : value / setup.Stoichiometric;
        if (lambda is < 0.5 or > 3) return false;
        reading = new WidebandReading(lambda, lambda * setup.Stoichiometric, at);
        return true;
    }

    /// <summary>The two values a wideband adds to the Live data page.</summary>
    public static readonly LiveParameter LambdaParameter = new() { Id = "wideband:lambda", Name = CoreText.Key("Wideband lambda"), Unit = "λ", Source = "wideband:lambda" };
    public static readonly LiveParameter AfrParameter = new() { Id = "wideband:afr", Name = CoreText.Key("Wideband AFR"), Unit = ":1", Source = "wideband:afr" };

    public static bool IsWidebandSource(string source) => source.StartsWith("wideband:", StringComparison.Ordinal);
}
