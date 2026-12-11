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
using Xunit;

namespace Klemme15.Tests;

/// <summary>Formula values and the wideband reader on the Live data page.</summary>
public class LoggingToolsTests
{
    private static double? Eval(string formula, params (string Name, double? Value)[] values) =>
        Formula.Parse(formula).Evaluate(n => values.FirstOrDefault(v => v.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).Value);

    [Fact]
    public void Formulas_do_arithmetic_with_other_values()
    {
        Assert.InRange(Eval("{Wideband lambda} * 14.7", ("Wideband lambda", 1.0))!.Value, 14.6999, 14.7001);
        Assert.Equal(48.0, Eval("{Intake manifold pressure} - {Barometric pressure}", ("Intake manifold pressure", 149), ("barometric pressure", 101)));
        Assert.Equal(7.0, Eval("1 + 2 * 3"));
        Assert.Equal(9.0, Eval("(1 + 2) * 3"));
        Assert.Equal(512.0, Eval("2 ^ 3 ^ 2"));   // right to left, like maths
        Assert.Equal(-4.0, Eval("-2 * 2"));
        Assert.Equal(3.0, Eval("max(1, 3, 2)"));
        Assert.Equal(2.0, Eval("avg(1, 3)"));
        Assert.Equal(1.23, Eval("round(1.2345, 2)"));
        Assert.Equal(5.0, Eval("abs(-5)"));
    }

    [Fact]
    public void A_missing_value_or_a_division_by_zero_gives_no_number()
    {
        Assert.Null(Eval("{Engine speed} / 2"));
        Assert.Null(Eval("{A} / {B}", ("A", 1), ("B", 0)));
        Assert.Null(Eval("sqrt(-1)"));
    }

    [Fact]
    public void A_formula_lists_the_values_it_reads()
    {
        var f = Formula.Parse("{A} + {a} * {B}");
        Assert.Equal(2, f.References.Count);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{Engine speed} +", "ends too early")]
    [InlineData("(1 + 2", "closing bracket")]
    [InlineData("{Engine speed", "closing brace")]
    [InlineData("rpm * 2", "isn't something a formula can use")]
    [InlineData("System.IO.File(1)", "isn't something a formula can use")]
    [InlineData("abs(1, 2)", "takes 1 value")]
    [InlineData("1 # 2", "didn't understand")]
    [InlineData("{}", "empty {}")]
    public void A_wrong_formula_says_what_is_wrong(string text, string said) =>
        Assert.Contains(said, Assert.Throws<FormatException>(() => Formula.Parse(text)).Message);

    [Fact]
    public void Deeply_nested_brackets_are_refused_not_crashed_on() =>
        Assert.Throws<FormatException>(() => Formula.Parse(new string('(', 200) + "1" + new string(')', 200)));

    private static readonly WidebandSetup Aem = new() { Port = "COM9" };
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("14.7", 1.0, 14.7)]                                      // AEM X-Series in AFR mode
    [InlineData("1.02", 1.02, 14.994)]                                   // AEM X-Series in lambda mode
    [InlineData("AFR = 12.5, Sensor Temperature = 780[C]", 0.8503, 12.5)] // 14Point7 Spartan 3 after G
    [InlineData("Lambda: 0.85", 0.85, 12.495)]
    [InlineData("11,9", 0.8095, 11.9)]                                   // a decimal comma
    public void Wideband_lines_are_read(string line, double lambda, double afr)
    {
        Assert.True(WidebandLine.TryParse(line, Aem, Now, out var r));
        Assert.InRange(r.Lambda, lambda - 0.001, lambda + 0.001);
        Assert.InRange(r.AirFuelRatio, afr - 0.01, afr + 0.01);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Sensor warming up")]
    [InlineData("AFR = 50.0, Sensor Temperature = 20[C]")]   // a placeholder while the sensor heats
    [InlineData("0.1")]
    public void Lines_without_a_real_reading_are_skipped(string line) =>
        Assert.False(WidebandLine.TryParse(line, Aem, Now, out _));

    [Fact]
    public void The_chosen_mode_and_fuel_are_used()
    {
        var diesel = Aem with { Shows = WidebandShows.AirFuelRatio, Stoichiometric = 14.5 };
        Assert.True(WidebandLine.TryParse("29.0", diesel, Now, out var r));
        Assert.InRange(r.Lambda, 1.999, 2.001);
        var lambda = Aem with { Shows = WidebandShows.Lambda };
        Assert.True(WidebandLine.TryParse("2.5", lambda, Now, out var lean));
        Assert.InRange(lean.AirFuelRatio, 36.74, 36.76);
    }
}
