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

public class ValueExplorerTests
{
    // A made-up module: byte 2 never moves, byte 3 is coolant as raw x 0.75 - 48, byte 4 is noise,
    // bytes 5-6 are engine speed x 4 (big-endian) and byte 7 is a flag that flips.
    private static List<ExploreSample> WarmUp(int count = 40)
    {
        var samples = new List<ExploreSample>();
        var seed = 7L;
        for (var i = 0; i < count; i++)
        {
            var coolant = 20 + i * 1.75;
            var rpm = 800 + i % 5 * 400;
            seed = (seed * 1103515245 + 12345) % (1L << 31);
            var noise = (byte)((seed >> 16) & 0xFF);
            var raw = rpm * 4;
            byte[] reply = [0x61, 0x05, 0x12, (byte)Math.Round((coolant + 48) / 0.75, MidpointRounding.AwayFromZero), noise, (byte)(raw >> 8), (byte)raw, (byte)(i % 2)];
            samples.Add(new ExploreSample(i, new Dictionary<string, double> { ["coolant"] = coolant, ["rpm"] = rpm }, new Dictionary<byte, byte[]> { [0x05] = reply }));
        }
        return samples;
    }

    [Fact]
    public void A_byte_that_follows_the_coolant_is_found_with_its_scale()
    {
        var found = ValueExplorer.Analyse(WarmUp(), "coolant");

        var best = found[0];
        Assert.Equal("21 05", best.Request);
        Assert.Equal(3, best.Byte);
        Assert.Equal(8, best.Bits);
        Assert.True(best.Correlation > 0.999);
        Assert.InRange(best.Factor, 0.74, 0.76);
        Assert.InRange(best.Offset, -49, -47);
        Assert.DoesNotContain(found, c => c.Byte == 4);                 // the noise
        Assert.DoesNotContain(found, c => c.Byte == 7);                 // the flag
        Assert.DoesNotContain(found, c => c.Byte == 2);                 // the still byte paired with the coolant says nothing new
    }

    [Fact]
    public void Engine_speed_in_two_bytes_is_found_as_one_16_bit_value()
    {
        var best = ValueExplorer.Analyse(WarmUp(), "rpm")[0];

        Assert.Equal(5, best.Byte);
        Assert.Equal(16, best.Bits);
        Assert.InRange(best.Factor, 0.2499, 0.2501);
        Assert.InRange(best.Offset, -0.5, 0.5);
    }

    [Fact]
    public void Too_short_a_recording_gives_no_candidates()
    {
        Assert.Empty(ValueExplorer.Analyse(WarmUp(5), "coolant"));
        Assert.Empty(ValueExplorer.Analyse(WarmUp(), "oil"));
    }

    [Fact]
    public void Only_a_positive_answer_with_data_to_the_same_identifier_counts()
    {
        Assert.True(ValueExplorer.IsAnswer(0x05, [0x61, 0x05, 0x00]));
        Assert.False(ValueExplorer.IsAnswer(0x05, [0x7F, 0x21, 0x12]));
        Assert.False(ValueExplorer.IsAnswer(0x05, [0x61, 0x06, 0x00]));
        Assert.False(ValueExplorer.IsAnswer(0x05, [0x61, 0x05]));
        Assert.False(ValueExplorer.IsAnswer(0x05, null));
    }

    [Fact]
    public void The_recording_saves_as_csv_with_the_replies_in_hex()
    {
        var csv = ValueExplorer.ToCsv(WarmUp(2)).Split('\n', StringSplitOptions.TrimEntries);

        Assert.Equal("seconds,coolant,rpm,21 05", csv[0]);
        Assert.StartsWith("0.0,20,800,6105", csv[1]);
    }

    [Fact]
    public async Task A_lost_request_is_asked_once_more_but_a_refusal_is_not()
    {
        var asked = 0;
        Assert.Equal([0x61, 0x55, 0x52], await ValueExplorer.AskAsync(0x55, r => { Assert.Equal([0x21, 0x55], r); return Task.FromResult<byte[]?>(++asked == 1 ? null : [0x61, 0x55, 0x52]); }));
        Assert.Equal(2, asked);

        asked = 0;
        Assert.False(ValueExplorer.IsAnswer(0x56, await ValueExplorer.AskAsync(0x56, _ => { asked++; return Task.FromResult<byte[]?>([0x7F, 0x21, 0x12]); })));
        Assert.Equal(1, asked);

        asked = 0;
        Assert.Null(await ValueExplorer.AskAsync(0x57, _ => { asked++; return Task.FromResult<byte[]?>(null); }));
        Assert.Equal(2, asked);
    }

    [Fact]
    public void The_share_of_missing_answers_is_counted()
    {
        var none = new Dictionary<string, double>();
        var both = new Dictionary<byte, byte[]> { [1] = [0x61, 1, 0], [2] = [0x61, 2, 0] };
        var one = new Dictionary<byte, byte[]> { [1] = [0x61, 1, 0] };
        Assert.Equal(0.25, ValueExplorer.Unanswered([new(0, none, both), new(1, none, one)], 2));
        Assert.Equal(0, ValueExplorer.Unanswered([], 2));
    }
}
