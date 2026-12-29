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
using System.Diagnostics;
using Klemme15.Protocols.Framing;
using Klemme15.Protocols.Transport;

namespace Klemme15.Protocols.Channels;

/// <summary>BMW DS2 on the K-line (9600 baud, 8 data bits, even parity). Used by E46-era modules.</summary>
public sealed class Ds2Channel(ITransport transport)
{
    public const int BaudRate = 9600;
    public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromMilliseconds(800);

    private readonly RequestPacer _pacer = new();
    internal TimeSpan RushedWithin { set => _pacer.RushedWithin = value; }

    /// <summary>A request that was stopped before its answer came: the module may still send it.</summary>
    private (byte Ecu, byte[] Request, long Until)? _owed;

    public void Open()
    {
        if (!transport.IsOpen) transport.Open();
        transport.Configure(BaudRate, SerialParity.Even);
        transport.SetBreak(false);
        transport.SetDtr(false);
        transport.SetRts(false);
        transport.DiscardInput();
        _pacer.Opened();
        _owed = null;
    }

    /// <summary>Returns the response frame (Data[0] is the status byte, "busy" when it stayed busy) or null on no answer.</summary>
    public Ds2Frame? Request(byte ecu, ReadOnlySpan<byte> data, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var request = Ds2Frame.Build(ecu, data);
        var key = Convert.ToHexString(request);
        var wait = timeout ?? ResponseTimeout;
        var isRead = data.Length > 0 && data[0] is Ds2.Identify or Ds2.ReadFaultMemory or Ds2.ReadStatus;
        var again = false;
        if (_owed is { } owed)
        {
            // An answer says which module it's from, not which request it's for, and only one side can talk at a time.
            var left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), owed.Until);
            if (left > TimeSpan.Zero) BusReader.ReadUntil(transport, left, buf => Find(Echo.Strip(owed.Request, buf), owed.Ecu, owed.Request, true) is not null, ct);
            _owed = null;
        }
        for (var tries = 1; ; tries++)
        {
            var rushed = _pacer.Wait(ct);
            transport.DiscardInput();
            transport.Write(request);
            var until = Stopwatch.GetTimestamp() + (long)(wait.TotalSeconds * Stopwatch.Frequency);
            Ds2Frame? response = null;
            try
            {
                var received = BusReader.ReadUntil(transport, wait, buf =>
                {
                    response = Find(Echo.Strip(request, buf), ecu, request, true);
                    return response is not null;
                }, ct);
                response ??= Find(Echo.Strip(request, received), ecu, request, false);
            }
            catch (OperationCanceledException)
            {
                _owed = (ecu, request, until);
                throw;
            }

            if (response is null)
            {
                var repeat = !again && _pacer.AskAgain(key, ecu, isRead, rushed, wait);
                _pacer.Learn(key, false, rushed);
                if (!repeat) return null;
                again = true;
                continue;
            }
            _pacer.Heard(ecu);
            _pacer.Learn(key, true, rushed);
            if (response.Data[0] != Ds2Frame.StatusBusy || tries >= 3) return response;
            PreciseTime.Delay(100);
        }
    }

    /// <summary>
    /// A KWP2000 request on the DS2 line (<see cref="KwpStarFrame"/>). Returns the answer's data (5A 80 ..., or 7F ... for a
    /// refusal), or null when nothing answered.
    /// </summary>
    public byte[]? RequestKwp(byte target, ReadOnlySpan<byte> data, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var request = KwpStarFrame.Build(target, KwpStarFrame.Tester, data);
        var key = Convert.ToHexString(request);
        var wait = timeout ?? ResponseTimeout;
        var isRead = data[0] is Kwp2000.ReadEcuIdentification or Kwp2000.ReadDtcByStatus;
        var again = false;
        // A DS2 answer still on its way can't be mistaken for one of these, but it has to be off the line first.
        if (_owed is { } owed)
        {
            var left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), owed.Until);
            if (left > TimeSpan.Zero) BusReader.ReadUntil(transport, left, buf => Find(Echo.Strip(owed.Request, buf), owed.Ecu, owed.Request, true) is not null, ct);
            _owed = null;
        }
        for (var tries = 1; ; tries++)
        {
            var rushed = _pacer.Wait(ct);
            transport.DiscardInput();
            transport.Write(request);
            var received = BusReader.ReadUntil(transport, wait, buf => Answer(buf, target) is not null, ct);
            var answer = Answer(received, target);
            if (answer is null)
            {
                var repeat = !again && _pacer.AskAgain(key, target, isRead, rushed, wait);
                _pacer.Learn(key, false, rushed);
                if (!repeat) return null;
                again = true;
                continue;
            }
            // "Still working": the real answer follows by itself, up to five seconds later.
            if (BmwFastChannel.IsResponsePending(answer))
            {
                received = BusReader.ReadUntil(transport, TimeSpan.FromSeconds(5),
                    buf => Answer(buf, target) is { } a && !BmwFastChannel.IsResponsePending(a), ct, received);
                answer = Answer(received, target)!;
            }
            _pacer.Heard(target);
            _pacer.Learn(key, true, rushed);
            // Busy, or a routine that isn't finished: ask again.
            if (answer is not [0x7F, _, 0x21 or 0x23] || !isRead || tries >= 3) return answer;
            PreciseTime.Delay(100);
        }
    }

    /// <summary>The module's answer: the first one that isn't "still working", else that. The cable's echo goes to the module, so it's never taken for one.</summary>
    private static byte[]? Answer(ReadOnlySpan<byte> buf, byte module)
    {
        byte[]? pending = null;
        var i = 0;
        while (KwpStarFrame.Find(buf, module, KwpStarFrame.Tester, ref i) is { } data)
        {
            if (!BmwFastChannel.IsResponsePending(data)) return data;
            pending = data;
        }
        return pending;
    }

    /// <param name="more">
    /// Bytes may still be coming: an answer that has started is waited for, instead of looking inside it for a shorter one
    /// (the body module is address 00, so zeros in its data can look like one).
    /// </param>
    private static Ds2Frame? Find(ReadOnlySpan<byte> buf, byte ecu, byte[] request, bool more)
    {
        var i = 0;
        while (i + 3 <= buf.Length)
        {
            if (Ds2Frame.TryParseAt(buf, i, out var f))
            {
                // A leftover echo parses as a valid frame too, so skip anything identical to our request.
                if (f.Address == ecu && f.Data.Length > 0 && !buf.Slice(i, buf[i + 1]).SequenceEqual(request)) return f;
                i += buf[i + 1];
            }
            else if (more && buf[i] == ecu && buf[i + 1] >= 4 && i + buf[i + 1] > buf.Length) return null;
            else i++;
        }
        return null;
    }

    public static void EnsureOk(Ds2Frame? response, string what)
    {
        if (response is null) throw new DiagnosticException(CoreText.F($"{what}: no answer from the module. Check the ignition is on and try again."));
        var status = response.Data[0];
        if (status == Ds2Frame.StatusOk) return;
        var text = status switch
        {
            Ds2Frame.StatusRejected => CoreText.T("the module refused"),
            Ds2Frame.StatusError => CoreText.T("the module reported an error"),
            Ds2Frame.StatusBusy => CoreText.T("the module is busy; try again in a moment"),
            _ => CoreText.F($"the module answered with status {status:X2}"),
        };
        throw new DiagnosticException($"{what}: {text}");
    }
}

/// <summary>DS2 command bytes common to most E-series K-line modules.</summary>
public static class Ds2
{
    public const byte Identify = 0x00;
    public const byte ReadFaultMemory = 0x04;
    public const byte ClearFaultMemory = 0x05;

    /// <summary>Status read: read-only (the MS42's live values, the MRS3's circuit status).</summary>
    public const byte ReadStatus = 0x0B;
}
