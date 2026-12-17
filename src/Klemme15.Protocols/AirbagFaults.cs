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
using Klemme15.Protocols.Channels;
using Klemme15.Protocols.Framing;

namespace Klemme15.Protocols;

/// <summary>
/// Reads the fault memory of the DS2 airbag module (MRS, address A4) on E36, E39, E46 and E53 cars.
/// </summary>
/// <remarks>
/// <para>
/// The airbag module keeps its faults in pages. It refuses the plain fault request (<c>$04</c>) that other DS2 modules
/// accept, which is why it showed as "answered, faults not read" before. It answers <c>$04</c> with a page number:
/// page 0 gives the number of stored faults, page 1 gives that number again followed by the entries, and each entry
/// starts with the fault code. Further pages hold one fault each.
/// </para>
/// <para>
/// Sources. A 2002 E46 316i's airbag module (part 6912755, an MRS 4) answering page 0 with "no faults", and the same
/// module's second (shadow) store answering page 1 with one entry, code 06, which the shop tool on that car reported as
/// the front right side airbag: the field logs of github.com/mogyiii/bmw-scanner-1.4-webusb, which also describe the
/// paging and how entry sizes differ between modules. DS2PlusPlus (github.com/inferiorhumanorgans/DS2PlusPlus) reads
/// the earlier MRS 3 the same way, one page per fault, code in the byte after the count, and lists code 06 as the
/// front right side airbag too.
/// </para>
/// <para>
/// What the bytes after the code mean isn't confirmed, so every fault keeps its raw bytes. The shadow store needs an
/// unlock request first; Klemme15 doesn't send it, because it changes the module's state.
/// </para>
/// </remarks>
public static class AirbagFaults
{
    public const byte Address = 0xA4;

    /// <summary>More stored faults than this means the reply isn't a count.</summary>
    private const int MaxFaults = 32;

    private const string SafetyHint =
        "Reading and clearing the fault is safe. Repairs on airbag wiring belong with a qualified mechanic: an airbag can fire during work on its wiring.";

    private const string Sources1 = "https://github.com/mogyiii/bmw-scanner-1.4-webusb";
    private const string Sources2 = "https://github.com/inferiorhumanorgans/DS2PlusPlus";

    public static bool Applies(EcuDefinition ecu) => ecu.Protocol == BusProtocol.Ds2 && ecu.Address == Address;

    /// <summary>Reads the faults. <paramref name="request"/> sends one DS2 request to the module and returns its answer.</summary>
    public static IReadOnlyList<Fault> Read(EcuDefinition ecu, Func<byte[], Ds2Frame?> request)
    {
        var first = request([Ds2.ReadFaultMemory, 0x00]);
        if (first is null) Ds2Channel.EnsureOk(null, "Reading the airbag module's faults");
        if (!IsOk(first))
            throw new NotSupportedException(Unreadable($"refused Klemme15's fault request (it answered {first!.Data.FirstOrDefault():X2})"));
        if (first!.Data.Length < 2)
            throw new NotSupportedException(Unreadable("didn't say how many faults it has"));

        var count = first.Data[1];
        if (count == 0) return [];
        if (count > MaxFaults)
            throw new NotSupportedException(Unreadable($"answered with a count Klemme15 doesn't understand ({count})"));

        // Each page's data after the status: a count or index byte, then the entry (or, on page 1, possibly every entry).
        var pages = new List<byte[]>();
        for (var page = 1; page <= count; page++)
        {
            var r = request([Ds2.ReadFaultMemory, (byte)page]);
            if (!IsOk(r) || r!.Data.Length <= 2) break;
            pages.Add(Trim(r.Data[2..]));
        }

        List<byte[]> entries;
        if (pages.Count <= 1)
            entries = pages.Count == 0 ? [] : Split(pages[0], count);   // everything on page 1
        else
        {
            // One fault per page. Page 1 may list them all, so it is cut to the size the later pages show.
            var size = pages.Skip(1).Max(p => p.Length);
            entries = pages.Select(p => p.Length > size ? p[..size] : p).ToList();
        }

        if (entries.Count == 0)
            throw new NotSupportedException(Unreadable($"says it has {count} stored {(count == 1 ? "fault" : "faults")}, but Klemme15 couldn't decode {(count == 1 ? "it" : "them")}"));

        var partial = entries.Count < count ? $"The module says it has {count} faults; Klemme15 decoded {entries.Count}." : null;
        return entries.Select(e => ToFault(ecu, e, partial)).DistinctBy(f => f.Code).ToList();
    }

    private static bool IsOk(Ds2Frame? f) => f is { Data.Length: > 0 } && f.Data[0] == Ds2Frame.StatusOk;

    private static string Unreadable(string what) =>
        $"The airbag module {what}. The raw answer is in the traffic log. Have the airbag faults read with a tool that supports this module before trusting the airbag light.";

    /// <summary>
    /// Splits page data into <paramref name="count"/> equal entries. Trailing zeros are padding on some modules, so they
    /// are dropped before working out the entry size.
    /// </summary>
    public static List<byte[]> Split(ReadOnlySpan<byte> data, int count)
    {
        var end = Trim(data).Length;
        if (count <= 0 || end == 0) return [];
        var size = end / count;
        if (size < 1) return [];
        var list = new List<byte[]>();
        for (var i = 0; i < count && (i + 1) * size <= end; i++) list.Add(data.Slice(i * size, size).ToArray());
        return list;
    }

    /// <summary>Drops trailing zero padding, keeping at least the first byte.</summary>
    private static byte[] Trim(ReadOnlySpan<byte> data)
    {
        var end = data.Length;
        while (end > 1 && data[end - 1] == 0) end--;
        return data[..end].ToArray();
    }

    private static Fault ToFault(EcuDefinition ecu, byte[] entry, string? partial)
    {
        var details = new Dictionary<string, string> { ["bytes"] = Convert.ToHexString(entry) };
        if (partial is not null) details["note"] = partial;
        var code = entry[0];
        var known = Meaning(ecu, code);
        return new Fault
        {
            EcuId = ecu.Id,
            Code = $"{code:X2}",
            Source = FaultSource.Bmw,
            Description = known,
            DescriptionOrigin = known is null ? null : "community",
            Hint = known is null ? null : SafetyHint,
            Confidence = known is null ? null : "medium",
            Sources = known is null ? [] : [Sources1, Sources2],
            Details = details,
        };
    }

    /// <summary>
    /// Meanings confirmed by two sources for this module. Only code 06 so far: anything else gets the general text,
    /// because a wrong meaning on an airbag fault sends someone to the wrong part.
    /// </summary>
    private static string? Meaning(EcuDefinition ecu, byte code) => (ecu.Id, code) switch
    {
        ("E46.MRS", 0x06) => "Airbag module reports a fault in the circuit of the front right side airbag (in the front right door).",
        _ => null,
    };
}
