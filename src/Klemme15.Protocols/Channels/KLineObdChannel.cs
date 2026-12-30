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

using System.Diagnostics;
using Klemme15.Core;
using Klemme15.Protocols.Framing;
using Klemme15.Protocols.Transport;

namespace Klemme15.Protocols.Channels;

public enum KLineObdProtocol { None, Iso14230, Iso9141 }

/// <summary>
/// Generic OBD-II on the K-line at 10400 baud. Tries ISO 14230 fast init first, then ISO 9141-2
/// 5-baud init. Keeps the session alive automatically and re-initializes after another protocol
/// (DS2) has used the line.
/// </summary>
public sealed class KLineObdChannel(ITransport transport)
{
    public const int BaudRate = 10400;
    private const byte Functional = 0x33;
    private const byte Tester = 0xF1;

    private readonly Stopwatch _sinceLastTx = new();

    private readonly Stopwatch _sinceAnswer = new();
    private int _unanswered;
    private bool _fastWorks;
    private bool _slowWorks;

    public KLineObdProtocol Protocol { get; private set; }
    public bool IsConnected => Protocol != KLineObdProtocol.None && _sinceLastTx.Elapsed < TimeSpan.FromSeconds(4.5) && !Dropped;

    /// <summary>
    /// Several requests in a row went unanswered: the engine computer was reset (starting the engine does that) and forgot
    /// the session, so it needs a new wake-up. Without one it would stay silent for as long as it's asked.
    /// </summary>
    private bool Dropped => _unanswered >= 3 && _sinceAnswer.Elapsed > TimeSpan.FromSeconds(2);

    /// <summary>Call when another protocol used the K-line; the OBD session is gone.</summary>
    public void Invalidate() => Protocol = KLineObdProtocol.None;

    public bool Connect(CancellationToken ct = default)
    {
        if (!transport.IsOpen) transport.Open();
        transport.Configure(BaudRate, SerialParity.None);
        transport.SetDtr(false);
        transport.SetRts(false);
        Protocol = KLineObdProtocol.None;
        // One that took the slow wake-up before gets it straight away, and when it misses that, everything from the start:
        // a single missed wake-up isn't a silent engine computer (issue #52).
        var connected = _slowWorks && SlowInit(ct);
        if (!connected)
        {
            connected = FastInit(ct);
            ct.ThrowIfCancellationRequested();
            // One that took the fast wake-up before will again; the slow one costs six seconds.
            if (connected) (_fastWorks, _slowWorks) = (true, false);
            else connected = !_fastWorks && SlowInit(ct);
        }
        if (connected)
        {
            _slowWorks |= !_fastWorks;
            _unanswered = 0;
            _sinceAnswer.Restart();
        }
        return connected;
    }

    private bool FastInit(CancellationToken ct)
    {
        transport.SetBreak(false);
        PreciseTime.Delay(350);                 // W5: bus idle before init
        transport.DiscardInput();
        transport.SetBreak(true);               // TiniL: 25 ms low
        PreciseTime.Delay(25);
        transport.SetBreak(false);              // then 25 ms high
        PreciseTime.Delay(25);
        var start = KwpFrame.Build(Functional, Tester, [0x81], 0xC0);
        transport.Write(start);
        byte[]? positive = null;
        BusReader.ReadUntil(transport, TimeSpan.FromMilliseconds(600), buf =>
        {
            positive = KwpFrame.ParseAll(Echo.Strip(start, buf))
                .FirstOrDefault(f => f.Target == Tester && f.Data.Length > 0 && f.Data[0] == 0xC1)?.Data;
            return positive is not null;
        }, ct);
        if (positive is null) return false;
        Protocol = KLineObdProtocol.Iso14230;
        _sinceLastTx.Restart();
        PreciseTime.Delay(60);
        return true;
    }

    private bool SlowInit(CancellationToken ct)
    {
        transport.SetBreak(false);
        if (ct.WaitHandle.WaitOne(2600)) ct.ThrowIfCancellationRequested();   // let ECUs drop any half-started session
        // 0x33 at 5 baud: start bit (0), 8 data bits LSB first, stop bit (1). 200 ms per bit.
        try
        {
            transport.SetBreak(true);
            PreciseTime.Delay(200);
            for (var bit = 0; bit < 8; bit++)
            {
                ct.ThrowIfCancellationRequested();
                transport.SetBreak(((Functional >> bit) & 1) == 0);
                PreciseTime.Delay(200);
            }
        }
        catch (OperationCanceledException) { transport.Note("Slow OBD-II wake-up stopped halfway"); throw; }
        finally { transport.SetBreak(false); }   // stopped halfway: don't leave the line held low
        transport.Note("Slow OBD-II wake-up sent (address 33 at 5 baud)");
        transport.DiscardInput();

        var sync = BusReader.ReadUntil(transport, TimeSpan.FromMilliseconds(1500), b => b.Length >= 3 && b[^3] == 0x55, ct);
        var idx = Array.LastIndexOf(sync, (byte)0x55);
        if (idx < 0 || idx + 2 >= sync.Length)
        {
            transport.Note("No answer to the slow wake-up");
            return false;
        }
        var kb2 = sync[idx + 2];
        PreciseTime.Delay(35);                  // W4
        var inverted = new[] { (byte)~kb2 };
        transport.Write(inverted);
        const byte invertedAddress = unchecked((byte)~Functional);   // 0xCC
        var ack = BusReader.ReadUntil(transport, TimeSpan.FromMilliseconds(500), b => b.Contains(invertedAddress), ct);
        if (!ack.Contains(invertedAddress)) return false;
        // The second key byte says what the engine computer speaks: 8F is KWP2000 (ISO 14230), 08 or 94 is ISO 9141-2.
        Protocol = kb2 == 0x8F ? KLineObdProtocol.Iso14230 : KLineObdProtocol.Iso9141;
        _sinceLastTx.Restart();
        PreciseTime.Delay(60);
        return true;
    }

    /// <summary>Send an OBD request; returns one payload per answering ECU.</summary>
    public IReadOnlyList<byte[]> Request(ReadOnlySpan<byte> data, CancellationToken ct = default)
    {
        if (!IsConnected && !Connect(ct))
            throw new DiagnosticException(CoreText.T("The engine computer didn't answer on the K-line. Check the ignition is on and the cable's switch is on K-line, then try again."));

        var wait = 60 - _sinceLastTx.Elapsed.TotalMilliseconds;      // P3min between requests
        if (wait > 0) PreciseTime.Delay(wait);

        var request = Protocol == KLineObdProtocol.Iso14230
            ? KwpFrame.Build(Functional, Tester, data, 0xC0)
            : Iso9141Frame.BuildRequest(data);
        transport.DiscardInput();
        transport.Write(request);
        var proto = Protocol;
        // Wait for the first answer, then keep listening briefly: the gearbox ECU may answer too.
        var raw = BusReader.ReadUntil(transport, TimeSpan.FromMilliseconds(300),
            buf => Parse(proto, Echo.Strip(request, buf)).Count > 0, ct);
        // Fault codes and the VIN take several answers, and the standard allows 50 ms between them; the cable can hold
        // the bytes back for another 16. A single value doesn't wait that long.
        var several = data[0] is 0x03 or 0x07 or 0x09;
        byte[] Rest() => transport.ReadUntilIdle(TimeSpan.FromMilliseconds(several ? 70 : 50), TimeSpan.FromMilliseconds(several ? 70 : 30));
        byte[] all = [.. raw, .. Rest()];
        // "Still working" (7F xx 78): the real answer follows, up to five seconds later.
        static bool Working(byte[] p) => BmwFastChannel.IsResponsePending(p);
        var answers = Parse(proto, Echo.Strip(request, all));
        if (answers.Count > 0 && answers.All(Working))
        {
            all = [.. BusReader.ReadUntil(transport, TimeSpan.FromSeconds(5), buf => Parse(proto, Echo.Strip(request, buf)).Any(p => !Working(p)), ct, all), .. Rest()];
            answers = Parse(proto, Echo.Strip(request, all));
            if (answers.Any(p => !Working(p))) answers.RemoveAll(Working);
        }
        _sinceLastTx.Restart();
        if (answers.Count == 0) _unanswered++;
        else
        {
            _unanswered = 0;
            _sinceAnswer.Restart();
        }
        return answers;
    }

    private static List<byte[]> Parse(KLineObdProtocol proto, ReadOnlySpan<byte> body) =>
        proto == KLineObdProtocol.Iso14230
            ? KwpFrame.ParseAll(body).Where(f => f.Target == Tester).Select(f => f.Data).ToList()
            : Iso9141Frame.ParseResponses(body);
}
