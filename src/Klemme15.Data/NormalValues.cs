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

using System.Reflection;
using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>What a healthy car shows for one live value, under one condition, from one public source.</summary>
public sealed record NormalValue(string Kind, double Low, double? High, string Unit, string When, string Source)
{
    /// <summary>True when <paramref name="value"/> (in <see cref="Unit"/>) is inside the range.</summary>
    public bool Contains(double value) => value >= Low && (High is not { } high || value <= high);
}

/// <summary>
/// Normal values to show next to live data (db/normal-values.json), so an owner can see whether a reading is what a
/// healthy car shows. Every entry names the condition it holds for (a warm engine at idle, say) and a public source;
/// a value without a source simply gets no range. Ranges are per engine where the engine matters, or for every car
/// (battery voltage).
/// </summary>
public static class NormalValues
{
    // Kept per language: the app can change language while it runs.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<(string[] Engines, NormalValue Value)>> All = new();

    /// <summary>The kind of reading a live value is ("coolant", "rpm", "voltage"...), from where it's read.</summary>
    public static string? KindOf(LiveParameter p) => p.Source switch
    {
        "obd:0C" or "ds2:rpm" => "rpm",
        "obd:05" or "ds2:coolant" => "coolant",
        "obd:5C" or "ds2:oil" => "oil",
        "ds2:coolant-out" => "coolant-out",
        "obd:0E" or "ds2:timing" => "timing",
        "obd:42" or "ds2:voltage" => "voltage",
        "obd:0F" or "ds2:iat" => "iat",
        _ => null,
    };

    /// <summary>Normal values for this live value on this engine, most specific first; empty when none are known.</summary>
    public static IReadOnlyList<NormalValue> For(LiveParameter p, string? engineCode)
    {
        if (KindOf(p) is not { } kind) return [];
        return All.GetOrAdd(DbText.Language, _ => Load())
            .Where(e => e.Value.Kind == kind && (e.Engines.Length == 0 || (engineCode is not null && e.Engines.Contains(engineCode, StringComparer.OrdinalIgnoreCase))))
            .OrderBy(e => e.Engines.Length == 0)
            .Select(e => e.Value)
            .ToList();
    }

    private static IReadOnlyList<(string[], NormalValue)> Load()
    {
        using var doc = DbText.OpenBuiltIn("normal-values.json")
            ?? throw new InvalidOperationException("normal-values.json is missing from the build");
        var list = new List<(string[], NormalValue)>();
        foreach (var e in doc.RootElement.GetProperty("values").EnumerateArray())
        {
            var engines = e.TryGetProperty("engines", out var en) ? en.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
            list.Add((engines, new NormalValue(
                e.GetProperty("kind").GetString()!, e.GetProperty("low").GetDouble(), e.TryGetProperty("high", out var h) ? h.GetDouble() : null,
                e.GetProperty("unit").GetString()!, e.GetProperty("when").GetString()!, e.GetProperty("source").GetString()!)));
        }
        return list;
    }
}
