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
    public void Ordinary_traffic_is_left_as_it_was()
    {
        const string log = "-> 83 12 F1 22 F4 0C 9C\n<- 85 F1 12 62 F4 0C 0B B8 A3";
        Assert.Equal(log, SnapshotFile.Scrub(log, vin: null));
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
