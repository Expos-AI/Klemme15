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
/// status. Then modules differ, in three ways seen on real cars:
/// </para>
/// <list type="bullet">
/// <item>Page 1 holds the count again and every entry; later pages repeat it (immobiliser) or hold fewer (climate
/// control, and the engine computer per DS2PlusPlus).</item>
/// <item>Every page holds one fault, all the same size (the airbag module, which also refuses the request without a page).</item>
/// <item>Page 1 is empty and page 0 carries the entries, two bytes each from the fourth byte after the status (the
/// body module, GM5).</item>
/// </list>
/// <para>
/// <para>
/// Sources. The count on page 0 is the generic fault-count request of DS2PlusPlus (github.com/inferiorhumanorgans/
/// DS2PlusPlus, base.json), and a real 2002 E46 316i answered it that way on its body module (00), immobiliser (44),
/// steering angle sensor (57), climate (5B), cluster (80), airbag (A4) and light module (D0), in the field logs of
/// github.com/mogyiii/bmw-scanner-1.4-webusb. On that car page 1's entries were checked against a shop tool's decoded
/// output: 3 bytes each on the steering angle sensor, 10 on the climate module, 14 on the cluster, and the airbag
/// module's second store answered with one entry, code 06, which the tool and DS2PlusPlus both call the front right
/// side airbag. An E46 with an MS42 engine in issue #40 then showed the airbag module's one-per-page layout (four
/// faults, nine bytes each), the immobiliser's repeating page 1 and the body module's faults on page 0, each matching
/// the layouts DS2PlusPlus gives for those modules. On other modules the entry size is worked out from the reply, so
/// their codes are marked unconfirmed.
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
        [Airbag] = "airbag module, one fault per page",
        [0x00] = "body module (GM5), faults on page 0, 2 bytes each (DS2PlusPlus; fits a real E46 in issue #40)",
        [0x44] = "immobiliser, 2 bytes per fault (DS2PlusPlus; fits a real E46 in issue #40)",
    };

    /// <summary>
    /// The size of one fault on page 1, where it's known: the E46 modules in <see cref="ConfirmedLayouts"/>, and the MS42,
    /// whose DS2PlusPlus list (dpp-json/dme/ms-42.0) puts its faults ten bytes apart. Null where it has to be worked out.
    /// </summary>
    private static int? RecordSize(EcuDefinition ecu, string? variant) => (ecu.Address, ecu.Id.StartsWith("E46.", StringComparison.Ordinal)) switch
    {
        (0x57, true) => 3,
        (0x5B, true) => 10,
        (0x80, true) => 14,
        (0x44, true) => 2,
        (0x12, _) when IsMs42(variant) => 10,
        _ => null,
    };

    private static bool IsMs42(string? variant) => variant?.StartsWith("ms42", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// The E38, E39 and E53 body module (GM3) answers page 1 without the count in front, so its first fault comes right
    /// after the status (DS2PlusPlus, dpp-json/zke/zke3-gm1).
    /// </summary>
    private static bool NoCountOnPage1(EcuDefinition ecu) => ecu.Address == 0x00
        && (ecu.Id.StartsWith("E38.", StringComparison.Ordinal) || ecu.Id.StartsWith("E39.", StringComparison.Ordinal) || ecu.Id.StartsWith("E53.", StringComparison.Ordinal));

    /// <summary>More stored faults than this means the reply isn't a count.</summary>
    private const int MaxFaults = 32;

    private const string SourceLogs = "https://github.com/mogyiii/bmw-scanner-1.4-webusb";
    private const string SourceDpp = "https://github.com/inferiorhumanorgans/DS2PlusPlus";
    private const string SourceIssue40 = "https://github.com/Expos-AI/Klemme15/issues/40";

    private const string AirbagSafety =
        "Reading and clearing the fault is safe. Repairs on airbag wiring belong with a qualified mechanic: an airbag can fire during work on its wiring.";

    public const string UnconfirmedNote =
        "The number of faults is certain, but this module's record layout isn't confirmed yet, so the code may be wrong. The raw bytes are kept; EDIABAS mode reads it in full.";

    /// <summary>
    /// Reads the faults. <paramref name="request"/> sends one DS2 request to the module and returns its answer.
    /// Returns null when the module refuses the paged request (most modules then answer the plain one), except for the
    /// airbag module, which only answers paged: its refusal throws with advice instead.
    /// </summary>
    /// <param name="part">The module's part number from its ident, which decides the airbag module's variant.</param>
    public static IReadOnlyList<Fault>? Read(EcuDefinition ecu, Func<byte[], Ds2Frame?> request, string? part = null)
    {
        var airbag = ecu.Address == Airbag;
        var first = request([Ds2.ReadFaultMemory, 0x00]);
        if (first is null || first.Data.FirstOrDefault() == Ds2Frame.StatusBusy) Ds2Channel.EnsureOk(first, CoreText.F($"Reading the faults in {ecu.Name}"));
        if (!IsOk(first))
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable(CoreText.F($"refused Klemme15's fault request (it answered {first!.Data.FirstOrDefault():X2})")));
        }
        if (first!.Data.Length < 2)
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable(CoreText.T("didn't say how many faults it has")));
        }

        var count = first.Data[1];
        if (count == 0) return [];
        if (count > MaxFaults)
        {
            if (!airbag) return null;
            throw new NotSupportedException(AirbagUnreadable(CoreText.F($"answered with a count Klemme15 doesn't understand ({count})")));
        }

        // Data after the status and the count byte.
        var skip = NoCountOnPage1(ecu) ? 1 : 2;
        byte[]? After(Ds2Frame? f) => IsOk(f) && f!.Data.Length > skip ? f.Data[skip..] : null;
        var variant = ecu.VariantOfPart(part);
        var size = NoCountOnPage1(ecu) ? 2 : RecordSize(ecu, variant);
        var p1 = After(request([Ds2.ReadFaultMemory, 0x01]));
        List<byte[]> entries = [];
        if (p1 is not null && size is { } known && p1.Length >= known * (IsMs42(variant) ? Math.Min((int)count, 8) : count))
        {
            entries = Records(p1, known, count);
            // The MS42 keeps eight faults on page 1 and the rest from page 9 on (DS2PlusPlus).
            if (entries.Count < count && IsMs42(variant) && After(request([Ds2.ReadFaultMemory, 0x09])) is { } rest)
                entries.AddRange(Records(rest, known, count - entries.Count));
        }
        else if (p1 is not null)
        {
            var p2 = count > 1 ? After(request([Ds2.ReadFaultMemory, 0x02])) : null;
            if (p2 is not null && p2.Length == p1.Length && !p2.AsSpan().SequenceEqual(p1))
            {
                // One fault per page, every page the same size.
                entries = [Trim(p1), Trim(p2)];
                for (var page = 3; page <= count; page++)
                {
                    if (After(request([Ds2.ReadFaultMemory, (byte)page])) is not { } p) break;
                    entries.Add(Trim(p));
                }
            }
            else entries = Split(p1, count);   // every fault on page 1; later pages repeat it or hold fewer
        }
        else if (first.Data is var page0 && page0.Length >= 4 + 2 * count)
        {
            // Page 1 is empty but page 0 carried more than the count: the entries are there, two bytes each.
            for (var i = 0; i < count; i++) entries.Add(page0[(4 + 2 * i)..(6 + 2 * i)]);
        }

        if (entries.Count == 0)
        {
            var what = count == 1 ? CoreText.T("says it has 1 stored fault, but Klemme15 couldn't decode it") : CoreText.F($"says it has {count} stored faults, but Klemme15 couldn't decode them");
            throw new NotSupportedException(airbag ? AirbagUnreadable(what) : CoreText.F($"{ecu.Name} {what}. The raw answer is in the traffic log; EDIABAS mode reads it in full."));
        }

        var partial = entries.Count < count ? CoreText.F($"The module says it has {count} faults; Klemme15 decoded {entries.Count}.") : null;
        // The layouts were checked on an E46; other cars have other modules at the same addresses.
        // The MS42's was seen on the E46 in issue #40: one fault, ten bytes, as DS2PlusPlus has it.
        var confirmed = ConfirmedLayouts.ContainsKey(ecu.Address) && ecu.Id.StartsWith("E46.", StringComparison.Ordinal)
                        || IsMs42(variant) && entries.All(e => e.Length == size);
        var circuits = airbag && variant == "mrs3" && entries.Any(e => IsCircuitCode(e[0])) ? Circuits(request) : null;
        return entries.Select(e => ToFault(ecu, e, partial, confirmed, variant, circuits)).DistinctBy(f => f.Code).ToList();
    }

    /// <summary>MRS3 codes 01 to 10 are the ignition circuits ZK0 to ZK15, the ones its status request reports on.</summary>
    private static bool IsCircuitCode(byte code) => code is >= 0x01 and <= 0x10;

    /// <summary>
    /// The MRS3's circuit status: request $0B, read-only. Per DS2PlusPlus (dpp-json/mrs/mrs-3, "status") the two bytes
    /// after the status byte hold one bit per ignition circuit, ZK0 to ZK7 then ZK8 to ZK15, set when the circuit is OK
    /// and clear when it has a fault. Not yet seen on a car, so what it gives is marked unconfirmed.
    /// </summary>
    private static byte[]? Circuits(Func<byte[], Ds2Frame?> request)
    {
        var reply = request([Ds2.ReadStatus]);
        return IsOk(reply) && reply!.Data.Length >= 3 ? reply.Data[1..3] : null;
    }

    public static readonly string CircuitStateNote =
        CoreText.Key("Whether this circuit has a fault right now comes from the airbag module's circuit status, read the way DS2PlusPlus describes it for the MRS3. That isn't confirmed on a car yet.");

    private static bool IsOk(Ds2Frame? f) => f is { Data.Length: > 0 } && f.Data[0] == Ds2Frame.StatusOk;

    private static string AirbagUnreadable(string what) =>
        CoreText.F($"The airbag module {what}. The raw answer is in the traffic log. Have the airbag faults read with a tool that supports this module before trusting the airbag light.");

    /// <summary>
    /// Splits page data into <paramref name="count"/> equal entries. Trailing zeros are padding on some modules, so they
    /// are dropped before working out the size, which is rounded up because the last entry may end in a zero of its own.
    /// </summary>
    public static List<byte[]> Split(ReadOnlySpan<byte> data, int count)
    {
        var end = Trim(data).Length;
        if (count <= 0 || end == 0) return [];
        if (end < count) return [];
        var size = (end + count - 1) / count;
        if (size * count > data.Length) size = end / count;
        return Records(data, size, count);
    }

    /// <summary>The first <paramref name="count"/> whole entries of a known size.</summary>
    private static List<byte[]> Records(ReadOnlySpan<byte> data, int size, int count)
    {
        var list = new List<byte[]>();
        for (var i = 0; i < count && (i + 1) * size <= data.Length; i++) list.Add(data.Slice(i * size, size).ToArray());
        return list;
    }

    /// <summary>Drops trailing zero padding, keeping at least the first byte.</summary>
    private static byte[] Trim(ReadOnlySpan<byte> data)
    {
        var end = data.Length;
        while (end > 1 && data[end - 1] == 0) end--;
        return data[..end].ToArray();
    }

    private static Fault ToFault(EcuDefinition ecu, byte[] entry, string? partial, bool confirmed, string? variant, byte[]? circuits)
    {
        var details = new Dictionary<string, string> { ["bytes"] = Convert.ToHexString(entry) };
        if (!confirmed) details["layout"] = UnconfirmedNote;
        if (partial is not null) details["note"] = partial;
        if (variant is not null) details["variant"] = variant.ToUpperInvariant();
        var code = entry[0];
        var (known, sources) = Meaning(ecu, code, variant);
        var state = FaultState.Unknown;
        if (circuits is not null && IsCircuitCode(code))
        {
            var bit = code - 1;
            var ok = (circuits[bit / 8] & (1 << (bit % 8))) != 0;
            state = ok ? FaultState.Stored : FaultState.Present;
            details["state"] = CircuitStateNote;
        }
        return new Fault
        {
            EcuId = ecu.Id,
            Code = $"{code:X2}",
            State = state,
            Source = FaultSource.Bmw,
            Description = known,
            DescriptionOrigin = known is null ? null : "community",
            Hint = ecu.Address == Airbag ? AirbagSafety : null,
            Confidence = known is null ? null : "medium",
            Sources = sources,
            Details = details,
        };
    }

    /// <summary>
    /// Meanings two sources agree on for this module: anything else gets the general text, because a wrong meaning sends
    /// someone to the wrong part. 06: DS2PlusPlus's list and a shop tool on a real E46. 05: DS2PlusPlus's list and the
    /// car in issue #40, whose owner knew of a fault on the driver's (left) door side airbag before reading it; a shop
    /// report for that car agrees.
    /// </summary>
    /// <remarks>
    /// The E46's two airbag modules number their faults differently from 11 on: on the MRS3 11 is the supply voltage,
    /// on the MRS4 a rear belt tensioner (bmw-unified-db's MRS4 table). Those codes only get a meaning when the module's part number says which one it
    /// is. The MRS3 meanings of 11, 12 and 1A are DS2PlusPlus's MRS3 list (dpp-json/mrs/mrs-3, which names part 6905491)
    /// and a shop's report for the MRS3 car in issue #40, which gave the same three.
    /// </remarks>
    private static (string? Text, IReadOnlyList<string> Sources) Meaning(EcuDefinition ecu, byte code, string? variant) => (ecu.Id, variant, code) switch
    {
        ("E46.MRS", _, 0x05) => ("Airbag module reports a fault in the circuit of the front left side airbag (in the front left door).", [SourceDpp, SourceIssue40]),
        ("E46.MRS", _, 0x06) => ("Airbag module reports a fault in the circuit of the front right side airbag (in the front right door).", [SourceLogs, SourceDpp]),
        ("E46.MRS", "mrs3", 0x11) => ("Airbag module reports a problem with its own supply voltage. Check the battery and charging first, then the module's power and ground.", [SourceDpp, SourceIssue40]),
        ("E46.MRS", "mrs3", 0x12) => ("Airbag module reports a fault in the circuit of the airbag warning light in the instrument cluster.", [SourceDpp, SourceIssue40]),
        ("E46.MRS", "mrs3", 0x1A) => ("Airbag module reports a fault with seat occupancy detection, sensor 1 (SBE 1, the seat's occupancy mat).", [SourceDpp, SourceIssue40]),
        _ => (null, []),
    };
}
