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

/// <summary>One telegram sent to the car and the module's answer, exactly as they went over the cable.</summary>
public sealed record CapturedExchange(DateTimeOffset At, byte[] Sent, byte[]? Received);

/// <summary>
/// Backends that can record the raw telegrams a job sends while it runs. EDIABAS mode offers this: BMW's job, from the
/// owner's own files, decides what is sent, and the capture is what the car itself saw. That is how a service function
/// can later work without BMW files, from evidence recorded on a real car rather than copied from BMW's software.
/// </summary>
public interface IRequestCapture
{
    /// <summary>Starts recording every telegram until the returned capture is disposed.</summary>
    RequestCapture StartCapture();
}

/// <summary>Telegrams recorded between <see cref="IRequestCapture.StartCapture"/> and <see cref="Dispose"/>.</summary>
public sealed class RequestCapture(Action<RequestCapture> ended) : IDisposable
{
    /// <summary>More than this many telegrams isn't a service function any more; the rest is dropped.</summary>
    public const int MaxExchanges = 2000;

    private readonly List<CapturedExchange> _exchanges = [];
    private bool _ended;

    public void Add(byte[] sent, byte[]? received)
    {
        lock (_exchanges)
            if (!_ended && _exchanges.Count < MaxExchanges)
                _exchanges.Add(new CapturedExchange(DateTimeOffset.Now, sent.ToArray(), received?.ToArray()));
    }

    public IReadOnlyList<CapturedExchange> Exchanges
    {
        get { lock (_exchanges) return _exchanges.ToList(); }
    }

    public void Dispose()
    {
        lock (_exchanges)
        {
            if (_ended) return;
            _ended = true;
        }
        ended(this);
    }
}

/// <summary>Reads diagnostic telegrams as EDIABAS hands them to the cable.</summary>
public static class Telegram
{
    /// <summary>
    /// A BMW-FAST telegram (D-CAN cars, and K-line modules that speak KWP2000): a format byte 0x80 + data length, the
    /// target address, the source address, then the data. A length of 0 means the length is in the next byte. Anything
    /// after the data (a checksum) is ignored. False for anything else, such as DS2 telegrams on older K-line modules.
    /// </summary>
    public static bool TryParseBmwFast(ReadOnlySpan<byte> telegram, out byte target, out byte source, out byte[] data)
    {
        target = source = 0;
        data = [];
        if (telegram.Length < 4 || (telegram[0] & 0xC0) != 0x80) return false;
        var length = telegram[0] & 0x3F;
        var start = 3;
        if (length == 0)
        {
            if (telegram.Length < 5) return false;
            length = telegram[3];
            start = 4;
        }
        if (length == 0 || telegram.Length < start + length) return false;
        target = telegram[1];
        source = telegram[2];
        data = telegram.Slice(start, length).ToArray();
        return true;
    }

    /// <summary>
    /// A DS2 telegram (E46-era K-line modules): the module's address, the telegram's total length, the data, then an
    /// XOR checksum over everything before it. The same shape both ways; in an answer the data starts with the status
    /// byte. Anything after the telegram is ignored. False when the length or the checksum doesn't fit.
    /// </summary>
    public static bool TryParseDs2(ReadOnlySpan<byte> telegram, out byte address, out byte[] data)
    {
        address = 0;
        data = [];
        if (telegram.Length < 4) return false;
        var length = telegram[1];
        if (length < 4 || length > telegram.Length) return false;
        byte xor = 0;
        for (var i = 0; i < length - 1; i++) xor ^= telegram[i];
        if (xor != telegram[length - 1]) return false;
        address = telegram[0];
        data = telegram[2..(length - 1)].ToArray();
        return true;
    }

    /// <summary>
    /// Zeroes anything in the bytes that reads as a VIN: 17 ASCII letters and digits from the VIN alphabet (with at
    /// least one of each), or BMW's short VIN (two letters and five digits, or one letter and six digits). Also whatever
    /// a module answers when it's asked for its VIN. Returns how many were removed.
    /// </summary>
    public static int RemoveVins(byte[] bytes)
    {
        var removed = RemoveVinAnswers(bytes);
        removed += ZeroRuns(bytes, 17, run => run.Any(IsLetter) && run.Any(IsDigit));
        removed += ZeroRuns(bytes, 7, run => IsLetter(run[0]) && (IsLetter(run[1]) || IsDigit(run[1])) && run[2..].All(IsDigit));
        return removed;
    }

    /// <summary>
    /// The answer to KWP2000 "read the VIN" (1A 90, answered 5A 90): the full or the short VIN. The checksum behind it can
    /// look like one more letter or digit, so the length isn't relied on.
    /// </summary>
    private static int RemoveVinAnswers(byte[] bytes)
    {
        var removed = 0;
        for (var i = 0; i + 9 <= bytes.Length; i++)
        {
            if (bytes[i] != 0x5A || bytes[i + 1] != 0x90) continue;
            var rest = bytes.AsSpan(i + 2, Math.Min(18, bytes.Length - i - 2));
            var length = rest.IndexOfAnyExcept(VinChars);
            if (length < 0) length = rest.Length;
            if (length < 7) continue;
            rest[..length].Clear();
            removed++;
        }
        return removed;
    }

    /// <summary>
    /// Zeroes the VIN in an engine computer's OBD-II answers on the K-line (service 09, value 02): five messages of four
    /// characters each, numbered 1 to 5, each with a checksum that would give them away. Returns how many were cleared.
    /// </summary>
    public static int RemoveObdVin(byte[] bytes)
    {
        var removed = 0;
        for (var i = 0; i + 3 < bytes.Length; i++)
        {
            if (bytes[i] != 0x49 || bytes[i + 1] != 0x02 || bytes[i + 2] is < 1 or > 5) continue;
            // One message holding all of it (D-CAN) is left to RemoveVins, which knows where it ends.
            if (bytes[i + 2] == 1 && bytes.Length >= i + 20 && bytes.AsSpan(i + 3, 17).IndexOfAnyExcept(VinChars) < 0) continue;
            bytes.AsSpan(i + 3, Math.Min(5, bytes.Length - i - 3)).Clear();
            removed++;
        }
        return removed;
    }

    private static readonly System.Buffers.SearchValues<byte> VinChars = System.Buffers.SearchValues.Create("0123456789ABCDEFGHJKLMNPRSTUVWXYZ"u8);

    private static int ZeroRuns(byte[] bytes, int length, Func<byte[], bool> looksLikeVin)
    {
        var removed = 0;
        for (var i = 0; i + length <= bytes.Length; i++)
        {
            var run = bytes.AsSpan(i, length);
            var all = true;
            foreach (var b in run) if (!IsVinChar(b)) { all = false; break; }
            if (!all) continue;
            // Only a whole token: the byte before and after must not be VIN characters either.
            if (i > 0 && IsVinChar(bytes[i - 1])) continue;
            if (i + length < bytes.Length && IsVinChar(bytes[i + length])) continue;
            if (!looksLikeVin(run.ToArray())) continue;
            run.Clear();
            removed++;
            i += length - 1;
        }
        return removed;
    }

    private static bool IsLetter(byte b) => b is >= (byte)'A' and <= (byte)'Z' && b is not ((byte)'I' or (byte)'O' or (byte)'Q');
    private static bool IsDigit(byte b) => b is >= (byte)'0' and <= (byte)'9';
    private static bool IsVinChar(byte b) => IsLetter(b) || IsDigit(b);
}
