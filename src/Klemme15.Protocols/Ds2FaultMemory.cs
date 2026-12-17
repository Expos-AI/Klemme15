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
/// Reads the fault memory of DS2 modules (E46-era K-line cars) without BMW files, page by page.
/// </summary>
/// <remarks>
/// <para>
/// DS2's fault request takes a page number. Page 0 answers with the number of stored faults in the byte after the
/// status; page 1 answers with that number again, then the entries, each starting with the fault code. Some modules
/// also give each fault on a page of its own from page 2 on. The airbag module refuses the request without a page.
/// </para>
/// <para>
/// Sources. The count on page 0 is the generic fault-count request of DS2PlusPlus (github.com/inferiorhumanorgans/
/// DS2PlusPlus, base.json), and a real 2002 E46 316i answered it that way on its body module (00), immobiliser (44),
/// steering angle sensor (57), climate (5B), cluster (80), airbag (A4) and light module (D0), in the field logs of
/// github.com/mogyiii/bmw-scanner-1.4-webusb. On that car page 1's entries were checked against a shop tool's decoded
/// output: 3 bytes each on the steering angle sensor, 10 on the climate module, 14 on the cluster, and the airbag
/// module's second store answered with one entry, code 06, which the tool and DS2PlusPlus both call the front right
/// side airbag. On other modules the entry size is worked out from the reply, so their codes are marked unconfirmed.
/// </para>
/// <para>
/// Every fault keeps its raw bytes, because what follows the code isn't confirmed. The airbag module's second (shadow)
/// store needs an unlock request first; Klemme15 doesn't send it, because it changes the module's state.
/// </para>
/// </remarks>
public static class Ds2FaultMemory
{
    public const byte Airbag = 0xA4;

    /// <summary>Modules whose page 1 layout was checked against decoded output on a real E46, with what was checked.</summary>
    public static readonly IReadOnlyDictionary<byte, string> ConfirmedLayouts = new Dictionary<byte, string>
    {
        [0x57] = "steering angle sensor, 3 bytes per fault",
        [0x5B] = "climate control, 10 bytes per fault",
        [0x80] = "instrument cluster, 14 bytes per fault",
        [Airbag] = "airbag module",
    };

    /// <summary>More stored faults than this means the reply isn't a count.</summary>
    private const int MaxFaults = 32;

    private const string SourceLogs = "https://github.com/mogyiii/bmw-scanner-1.4-webusb";
    private const string SourceDpp = "https://github.com/inferiorhumanorgans/DS2PlusPlus";

    private const string AirbagSafety =
        "Reading and clearing the fault is safe. Repairs on airbag wiring belong with a qualified mechanic: an airbag can fire during work on its wiring.";

    public const string UnconfirmedNote =
        "The number of faults is certain, but this module's record layout isn't confirmed yet, so the code may be wrong. The raw bytes are kept; EDIABAS mode reads it in full.";

    /// <summary>
    /// Reads the faults. <paramref name="request"/> sends one DS2 request to the module and returns its answer.
    /// Returns null when the module refuses the paged request (most modules then answer the plain one), except for the
    /// airbag module, which only answers paged: its refusal throws with advice instead.
    /// </summary>
    public static IReadOnlyList<Fault>? Read(EcuDefinition ecu, Func<byte[], Ds2Frame?> request)
    {
        var airbag = ecu.Address == Airbag;
        var first = request([Ds2.ReadFaultMemory, 0x00]);
        if (first is null) Ds2Channel.EnsureOk(null, $"Reading the faults in {ecu.Name}");
        if (!IsOk(first))
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable($"refused Klemme15's fault request (it answered {first!.Data.FirstOrDefault():X2})"));
        }
        if (first!.Data.Length < 2)
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable("didn't say how many faults it has"));
        }

        var count = first.Data[1];
        if (count == 0) return [];
        if (count > MaxFaults)
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable($"answered with a count Klemme15 doesn't understand ({count})"));
        }

        // Each page's data after the status and the count byte: the entry, or on page 1 possibly every entry.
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
        {
            var what = $"says it has {count} stored {(count == 1 ? "fault" : "faults")}, but Klemme15 couldn't decode {(count == 1 ? "it" : "them")}";
            throw new NotSupportedException(airbag ? AirbagUnreadable(what) : $"{ecu.Name} {what}. The raw answer is in the traffic log; EDIABAS mode reads it in full.");
        }

        var partial = entries.Count < count ? $"The module says it has {count} faults; Klemme15 decoded {entries.Count}." : null;
        var confirmed = ConfirmedLayouts.ContainsKey(ecu.Address);
        return entries.Select(e => ToFault(ecu, e, partial, confirmed)).DistinctBy(f => f.Code).ToList();
    }

    private static bool IsOk(Ds2Frame? f) => f is { Data.Length: > 0 } && f.Data[0] == Ds2Frame.StatusOk;

    private static string AirbagUnreadable(string what) =>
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

    private static Fault ToFault(EcuDefinition ecu, byte[] entry, string? partial, bool confirmed)
    {
        var details = new Dictionary<string, string> { ["bytes"] = Convert.ToHexString(entry) };
        if (!confirmed) details["layout"] = UnconfirmedNote;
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
            Hint = ecu.Address == Airbag ? AirbagSafety : null,
            Confidence = known is null ? null : "medium",
            Sources = known is null ? [] : [SourceLogs, SourceDpp],
            Details = details,
        };
    }

    /// <summary>
    /// Meanings two sources agree on for this module. Only one so far: anything else gets the general text, because a
    /// wrong meaning sends someone to the wrong part.
    /// </summary>
    private static string? Meaning(EcuDefinition ecu, byte code) => (ecu.Id, code) switch
    {
        ("E46.MRS", 0x06) => "Airbag module reports a fault in the circuit of the front right side airbag (in the front right door).",
        _ => null,
    };
}
