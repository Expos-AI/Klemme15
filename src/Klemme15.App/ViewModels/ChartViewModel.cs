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

using Klemme15.App.Services;
using Klemme15.Core;

namespace Klemme15.App.ViewModels;

/// <summary>One graph on the Tests page: every line that shares a unit.</summary>
public sealed class ChartViewModel(string unit, IReadOnlyList<TestTrace> traces)
{
    public string Unit { get; } = unit;
    public IReadOnlyList<TestTrace> Traces { get; } = traces;

    public string Title => Unit switch
    {
        "rpm" => Tr.Get("tests.chart.rpm"),
        "%" => Traces.Any(IsTrim) ? Tr.Get("tests.chart.trim") : Tr.Get("tests.chart.command"),
        "°" => Tr.Get("tests.chart.cam"),
        "V" => Tr.Get("tests.chart.voltage"),
        "pump" => Tr.Get("tests.chart.pump"),
        "g/s" => Tr.Get("tests.chart.air"),
        "kPa" => Tr.Get("tests.chart.pressure"),
        "°C" => Tr.Get("tests.chart.temp"),
        _ => Unit,
    };

    // The test names its lines in the app's language, and a snapshot keeps the language it was saved in.
    private static bool IsTrim(TestTrace t) =>
        t.Name.Contains("trim", StringComparison.OrdinalIgnoreCase) || t.Name.Contains("adaption", StringComparison.OrdinalIgnoreCase)
        || t.Name == Klemme15.Core.CoreText.T("Bank 1 total trim") || t.Name == Klemme15.Core.CoreText.T("Bank 2 total trim");

    public static IReadOnlyList<ChartViewModel> From(IReadOnlyList<TestTrace>? traces) =>
        traces is null ? [] : traces.GroupBy(t => t.Unit).Select(g => new ChartViewModel(g.Key, g.ToList())).ToList();
}
