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

/// <summary>Where an added live value comes from: a module, one of its readings, and the value in that reading's answer.</summary>
public readonly record struct PinnedSource(string Ecu, string Job, string Result);

/// <summary>
/// Values an owner added to the Live data page from a module's readings ("native:E9x.DME/STAT_..." without BMW files,
/// "map:..." from a reading map, "demo:..." on a demo car). The connection's own live values (OBD-II, or "ediabas:" jobs) are read by the backend;
/// these are read through the module readings, so anything the Readings page can show can also be watched and recorded.
/// Read-only, like the readings themselves.
/// </summary>
public static class PinnedReadings
{
    private static readonly string[] Prefixes = ["native:", "demo:", "map:"];

    /// <summary>True for sources read here rather than by the backend.</summary>
    public static bool IsReadingSource(string source) =>
        Prefixes.Any(p => source.StartsWith(p, StringComparison.Ordinal));

    /// <summary>"native:E9x.DME/STAT_X_WERT" or "demo:E9x.DME/STATUS_VANOS/STAT_VANOS_EINLASS_WERT"; null for anything else.</summary>
    public static PinnedSource? Parse(string source)
    {
        if (!IsReadingSource(source)) return null;
        var parts = source[(source.IndexOf(':') + 1)..].Split('/');
        if (parts.Length is < 2 or > 3 || parts.Any(string.IsNullOrWhiteSpace)) return null;
        // Without BMW files each reading holds one value, named like the reading itself.
        return new PinnedSource(parts[0], parts[1], parts.Length == 3 ? parts[2] : parts[1]);
    }

    /// <summary>Reads the added values, many per request where the readings allow it. Values that can't be read get a note instead of a number.</summary>
    public static async Task<IReadOnlyList<LiveValue>> ReadAsync(IModuleReadings readings, IReadOnlyList<EcuDefinition> modules,
        IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default)
    {
        var values = new List<LiveValue>(parameters.Count);
        var parsed = parameters.Select(p => (p, at: Parse(p.Source))).ToList();
        foreach (var (p, _) in parsed.Where(x => x.at is null))
            values.Add(new LiveValue(p, null, CoreText.T("not a module reading"), DateTimeOffset.Now));

        foreach (var forModule in parsed.Where(x => x.at is not null).GroupBy(x => x.at!.Value.Ecu, StringComparer.OrdinalIgnoreCase))
        {
            var ecu = modules.FirstOrDefault(m => m.Id.Equals(forModule.Key, StringComparison.OrdinalIgnoreCase));
            if (ecu is null)
            {
                values.AddRange(forModule.Select(x => new LiveValue(x.p, null, CoreText.T("this car doesn't have that module"), DateTimeOffset.Now)));
                continue;
            }
            var jobs = forModule.Select(x => x.at!.Value.Job).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var answers = new Dictionary<string, IReadOnlyList<ReadingValue>>(StringComparer.OrdinalIgnoreCase);
            string? problem = null;
            try
            {
                if (readings is IBatchReadings batch)
                    foreach (var (job, list) in await batch.ReadManyAsync(ecu, jobs, ct)) answers[job] = list;
                else
                    foreach (var job in jobs)
                        try { answers[job] = await readings.ReadAsync(ecu, job, ct); }
                        catch (DiagnosticException) { /* this reading isn't available right now */ }
            }
            catch (Exception e) when (e is DiagnosticException or NotSupportedException) { problem = e.Message; }

            foreach (var (p, at) in forModule)
            {
                var (_, job, result) = at!.Value;
                var value = answers.TryGetValue(job, out var list)
                    ? list.FirstOrDefault(v => v.Name.Equals(result, StringComparison.OrdinalIgnoreCase)) ?? (list.Count == 1 ? list[0] : null)
                    : null;
                values.Add(value is null
                    ? new LiveValue(p, null, problem ?? CoreText.T("not reported by this module"), DateTimeOffset.Now)
                    : new LiveValue(p, value.Number, value.Number is null ? value.Text : null, DateTimeOffset.Now));
            }
        }
        return values;
    }
}
