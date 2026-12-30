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

using System.Text;
using Klemme15.Core;
using Xunit;

namespace Klemme15.Tests;

/// <summary>Fixes from the December 2026 security review.</summary>
public class SecurityTests
{
    // A made-up VIN, spelled as the raw bytes a module could answer with.
    private const string Vin = "WBAVB13586PT99999";
    private static string Spaced(string s) => string.Join(" ", Convert.ToHexString(Encoding.ASCII.GetBytes(s)).Chunk(2).Select(c => new string(c)));

    [Fact]
    public void A_vin_in_raw_traffic_is_removed_even_when_the_cars_vin_was_never_read()
    {
        var log = $"<- 12 1A 00 {Spaced(Vin)} 0D";
        var scrubbed = SnapshotFile.Scrub(log, vin: null);
        Assert.DoesNotContain(Spaced(Vin), scrubbed);
        Assert.Contains("12 1A 00", scrubbed);

        var plain = $"<- 121A00{Convert.ToHexString(Encoding.ASCII.GetBytes(Vin))}0D";
        Assert.DoesNotContain(Convert.ToHexString(Encoding.ASCII.GetBytes(Vin)), SnapshotFile.Scrub(plain, vin: null));
    }

    [Fact]
    public void A_vin_split_across_messages_and_lines_is_removed()
    {
        // How some E46 engine computers send it: four characters per OBD-II message, and the
        // cable hands each message over in pieces.
        var padded = "\0\0\0" + Vin;
        var log = new StringBuilder("08:29:35.126 TX 68 6A F1 09 02 CE\n08:29:35.128 RX 68\n08:29:35.144 RX 6A F1 09 02 CE\n");
        for (var n = 1; n <= 5; n++)
        {
            byte[] message = [0x48, 0x6B, 0x12, 0x49, 0x02, (byte)n, .. Encoding.ASCII.GetBytes(padded.Substring((n - 1) * 4, 4))];
            message = [.. message, (byte)message.Sum(b => b)];
            var cut = 6 + n % 4;
            foreach (var part in new[] { message[..cut], message[cut..] })
                log.Append($"08:29:35.{200 + n} RX {string.Join(" ", part.Select(b => b.ToString("X2")))}\r\n");
        }
        log.Append("08:30:01.700 -- Line 10400 baud, parity None");
        var scrubbed = SnapshotFile.Scrub(log.ToString(), vin: null);

        var left = string.Concat(scrubbed.Split('\n').Where(l => l.Contains(" RX ")).SelectMany(l => l.TrimEnd().Split(' ').Skip(2)).Select(h => (char)Convert.ToByte(h, 16)));
        foreach (var piece in Enumerable.Range(0, 5).Select(i => padded.Substring(i * 4, 4))) Assert.DoesNotContain(piece, left);
        Assert.Equal(log.ToString().Length, scrubbed.Length);   // only blanked: the shape of the answer still shows
        Assert.Contains("TX 68 6A F1 09 02 CE", scrubbed);
        Assert.EndsWith("Line 10400 baud, parity None", scrubbed);
    }

    [Fact]
    public void A_vin_in_one_answer_that_arrived_in_pieces_is_removed()
    {
        var log = $"08:29:35.1 RX 12 1A 00 {Spaced(Vin[..9])}\n08:29:35.2 RX {Spaced(Vin[9..])} 0D";
        var scrubbed = SnapshotFile.Scrub(log, vin: null);
        Assert.DoesNotContain(Spaced(Vin[..4]), scrubbed);
        Assert.DoesNotContain(Spaced(Vin[^4..]), scrubbed);
    }

    [Theory]
    [InlineData("PT99999", "E2")]
    [InlineData("A999999", "E2")]   // one letter and six digits, as an early E60's engine computer answers
    [InlineData("A999999", "41")]   // a checksum that looks like one more letter
    [InlineData(Vin, "41")]
    public void The_answer_to_read_the_vin_is_removed(string vin, string checksum)
    {
        var all = $"82 12 F1 1A 90 2F 89 F1 12 5A 90 {Spaced(vin)} {checksum}";
        foreach (var cut in new[] { all.Length, 17, 41 })   // in one piece, and handed over in two
        {
            var log = cut == all.Length ? $"17:14:10.496 RX {all}" : $"17:14:10.496 RX {all[..cut]}\n17:14:10.497 RX {all[(cut + 1)..]}";
            var scrubbed = SnapshotFile.Scrub(log, vin: null);
            var left = string.Concat(scrubbed.Split('\n').SelectMany(l => l.Split(' ').Skip(2)).Select(h => (char)Convert.ToByte(h, 16)));
            Assert.DoesNotContain(vin[^4..], left);
            Assert.DoesNotContain(vin[..4], left);
            Assert.Contains("RX 82 12 F1 1A 90", scrubbed);
        }
        Assert.DoesNotContain(vin, SnapshotFile.Scrub($"chassis {vin} read", vin: null));
        Assert.DoesNotContain(vin, ReportWriter.Scrub($"chassis {vin} read"));
    }

    [Fact]
    public void Ordinary_traffic_is_left_as_it_was()
    {
        const string log = "-> 83 12 F1 22 F4 0C 9C\n<- 85 F1 12 62 F4 0C 0B B8 A3";
        Assert.Equal(log, SnapshotFile.Scrub(log, vin: null));
        const string received = "08:29:07.807 RX B8 F1 12 1F 5A 80 00 00\r\n08:29:07.823 RX 07 56 13 82 00 00 00 11 31 43 20 04 12\r\n08:29:08.1 TX 12 04 00 16\r\n";
        Assert.Equal(received, SnapshotFile.Scrub(received, vin: null));
    }
}

/// <summary>Community coding maps are shown to the owner, changes and all, before they're used.</summary>
public class CommunityMapsUpdateTests
{
    private static Klemme15.Core.Coding.VerifiedCoding Map(string part, byte on) => new()
    {
        Chassis = "E90", Module = "FRM", PartNumber = part, CodingIndex = "0A",
        Toggles = new Dictionary<string, IReadOnlyList<Klemme15.Core.Coding.CodingOp>> { ["mirror-fold"] = [new(0x3000, 4, 0x01, on, 0x00)] },
    };

    [Fact]
    public void New_changed_and_removed_maps_are_listed()
    {
        var update = Klemme15.Data.CommunityMapsUpdate.Compare("v0.99.54",
            incoming: [Map("1111111", 0x01), Map("2222222", 0x01)],
            current: [Map("1111111", 0x00), Map("3333333", 0x01)]);
        Assert.Equal("2222222", Assert.Single(update.Added).PartNumber);
        Assert.Equal("1111111", Assert.Single(update.Changed).PartNumber);
        Assert.Equal("3333333", Assert.Single(update.Removed).PartNumber);
        var text = update.Describe();
        Assert.Contains("New:", text);
        Assert.Contains("Changed", text);
        Assert.Contains("No longer included:", text);
    }

    [Fact]
    public void The_same_maps_change_nothing()
    {
        var update = Klemme15.Data.CommunityMapsUpdate.Compare("v0.99.54", [Map("1111111", 0x01)], [Map("1111111", 0x01)]);
        Assert.False(update.HasChanges);
        Assert.Contains("Nothing changes", update.Describe());
    }
}
