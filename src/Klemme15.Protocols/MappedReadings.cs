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
using Klemme15.Core;
using Klemme15.Protocols.Channels;

namespace Klemme15.Protocols;

/// <summary>
/// Module readings with the reading maps that ship with Klemme15 added: values worked out on owners' cars, read with
/// plain read requests. A map is used only for the module version it was made for, and only when the module itself
/// settled that version (<paramref name="settled"/> gives null otherwise). Values from BMW's measurement tables, when
/// the owner downloaded them, are listed as before.
/// </summary>
public sealed class MappedReadings(IRawRequests raw, IReadOnlyList<ReadingMap> maps, Func<EcuDefinition, string?> settled, Func<IModuleReadings?> tables)
    : IModuleReadings, IBatchReadings
{
    public const string PinPrefix = "map:";

    /// <summary>Requests a map holds go to the module as they are, so only modules that speak KWP2000 on D-CAN can have one.</summary>
    private IReadOnlyList<ReadingMap> MapsFor(EcuDefinition ecu) =>
        ecu.Protocol == BusProtocol.BmwFast ? ReadingMaps.For(maps, ecu.Id, settled(ecu)) : [];

    private IEnumerable<(string Job, ReadingMap Map, MapField Field)> FieldsOf(EcuDefinition ecu) =>
        MapsFor(ecu).SelectMany(m => m.Fields.Select(f => (ReadingMaps.IdOf(m, f), m, f)));

    public bool HasMap(EcuDefinition ecu) => MapsFor(ecu).Count > 0;

    /// <summary>There is a measurement table for this module's version, so BMW's own values are listed too.</summary>
    public bool HasTable(EcuDefinition ecu) => tables()?.Supports(ecu) == true;

    public bool Supports(EcuDefinition ecu) => HasTable(ecu) || HasMap(ecu);

    public string? VariantOf(EcuDefinition ecu) =>
        tables()?.VariantOf(ecu) ?? (HasMap(ecu) ? settled(ecu)?.ToUpperInvariant() : null);

    public async Task<IReadOnlyList<ModuleReading>> ListReadingsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
    [
        .. FieldsOf(ecu).Select(x => new ModuleReading(x.Job, null) { Map = x.Field }),
        .. tables() is { } t ? await t.ListReadingsAsync(ecu, ct) : [],
    ];

    public async Task<IReadOnlyList<ReadingValue>> ReadAsync(EcuDefinition ecu, string job, CancellationToken ct = default)
    {
        if (FieldsOf(ecu).FirstOrDefault(x => x.Job.Equals(job, StringComparison.OrdinalIgnoreCase)) is { Map: { } map } found)
            return Value(found.Job, found.Field, await AskAsync(ecu, map, ct));
        return tables() is { } t ? await t.ReadAsync(ecu, job, ct)
            : throw new DiagnosticException(CoreText.T("not reported by this module"));
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<ReadingValue>>> ReadManyAsync(EcuDefinition ecu, IReadOnlyList<string> jobs, CancellationToken ct = default)
    {
        var result = new Dictionary<string, IReadOnlyList<ReadingValue>>(StringComparer.OrdinalIgnoreCase);
        var wanted = new HashSet<string>(jobs, StringComparer.OrdinalIgnoreCase);
        // Values in the same reply are read once, so they belong to the same moment.
        foreach (var reply in FieldsOf(ecu).Where(x => wanted.Contains(x.Job)).ToList().GroupBy(x => x.Map))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var data = await AskAsync(ecu, reply.Key, ct);
                foreach (var x in reply) if (Value(x.Job, x.Field, data) is { Count: > 0 } value) result[x.Job] = value;
            }
            catch (DiagnosticException) { /* left out: this one isn't available right now */ }
            wanted.ExceptWith(reply.Select(x => x.Job));
        }
        if (wanted.Count == 0 || tables() is not { } t) return result;
        var rest = jobs.Where(wanted.Contains).ToList();
        if (t is IBatchReadings batch)
            foreach (var (job, value) in await batch.ReadManyAsync(ecu, rest, ct)) result[job] = value;
        else
            foreach (var job in rest)
                try { result[job] = await t.ReadAsync(ecu, job, ct); }
                catch (DiagnosticException) { }
        return result;
    }

    public string PinSource(EcuDefinition ecu, string job, string result) =>
        maps.Any(m => m.Fields.Any(f => ReadingMaps.IdOf(m, f).Equals(job, StringComparison.OrdinalIgnoreCase))) || tables() is not { } t
            ? $"{PinPrefix}{ecu.Id}/{job}"
            : t.PinSource(ecu, job, result);

    private async Task<byte[]> AskAsync(EcuDefinition ecu, ReadingMap map, CancellationToken ct)
    {
        var reply = await raw.RequestAsync(ecu, map.RequestBytes, ct) ?? throw new DiagnosticException(CoreText.T("No reply from the module."));
        if (reply.AsSpan().StartsWith(map.ReplyPrefixBytes)) return reply;
        throw new DiagnosticException(reply.Length > 2 && reply[0] == 0x7F
            ? CoreText.F($"The module declined the reading ({Kwp2000.NegativeResponseText(reply[2])}).")
            : CoreText.F($"Unexpected reply {Convert.ToHexString(reply)}."));
    }

    private static IReadOnlyList<ReadingValue> Value(string job, MapField field, byte[] reply) =>
        ReadingMaps.TryDecode(reply, field, out var number)
            ? [new ReadingValue(job, number.ToString("0.###", CultureInfo.InvariantCulture), number, field.Unit, null) { Map = field }]
            : [];
}
