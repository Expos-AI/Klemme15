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

/// <summary>
/// KWP2000 over D-CAN using BMW-FAST framing. The K+DCAN cable (switch in D-CAN position)
/// converts these serial frames to CAN at 115200 baud, so we only deal with frames here.
/// </summary>
public sealed class BmwFastChannel(ITransport transport)
{
    public const int BaudRate = 115200;
    public byte TesterAddress { get; init; } = 0xF1;

    /// <summary>
    /// The cable's DTR line. On for cars that speak this over the K-line (E60 before March 2007): that's how BMW's own
    /// software and EdiabasLib hold it there, and the recorded exchanges with such cars were made that way (issue #53).
    /// </summary>
    public bool Dtr { get; init; }

    /// <summary>Normal wait for an answer.</summary>
    public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromMilliseconds(1000);

    /// <summary>Upper limit when an ECU keeps answering "response pending" (7F xx 78).</summary>
    public TimeSpan PendingLimit { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The pause kept between an answer and the next request. Zero until this car shows it needs one: on the E91 318i in
    /// issue #41 about a third of the requests sent right after an answer were lost, and nearly none after a wait.
    /// </summary>
    public TimeSpan Pause => _pacer.Pause;

    private readonly RequestPacer _pacer = new();
    internal TimeSpan RushedWithin { set => _pacer.RushedWithin = value; }

    /// <summary>How often a request is sent in all while the module says it's busy (7F xx 21: "repeat the request").</summary>
    private const int BusyTries = 3;

    public void Open()
    {
        if (!transport.IsOpen) transport.Open();
        transport.Configure(BaudRate, SerialParity.None);
        transport.SetDtr(Dtr);
        transport.SetRts(false);
        transport.DiscardInput();
        _pacer.Opened();
    }

    /// <summary>
    /// Send one request; returns the ECU's response payload (positive or negative), or null on no answer.
    /// </summary>
    public byte[]? Request(byte ecu, ReadOnlySpan<byte> data, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var request = KwpFrame.Build(ecu, TesterAddress, data);
        var asked = data.ToArray();
        var key = Convert.ToHexString(request);
        var wait = timeout ?? ResponseTimeout;
        var again = false;
        for (var tries = 1; ; tries++)
        {
            var rushed = _pacer.Wait(ct);
            var payload = Exchange(request, asked, ecu, wait, ct);
            if (payload is null)
            {
                var repeat = !again && _pacer.AskAgain(key, ecu, IsRead(asked[0]), rushed, wait);
                _pacer.Learn(key, false, rushed);
                if (!repeat) return null;
                again = true;
                continue;
            }
            _pacer.Learn(key, true, rushed);
            // Busy means the module did nothing with the request, so sending it again is safe whatever it asks.
            if (payload.Length < 3 || payload[0] != 0x7F || payload[2] != 0x21 || tries >= BusyTries) return payload;
            if (ct.WaitHandle.WaitOne(100)) ct.ThrowIfCancellationRequested();
        }
    }

    private byte[]? Exchange(byte[] request, byte[] asked, byte ecu, TimeSpan wait, CancellationToken ct)
    {
        transport.DiscardInput();
        transport.Write(request);

        var sincePending = Stopwatch.StartNew();
        byte[] received = [];
        var pending = 0;
        while (true)
        {
            byte[]? payload = null, working = null;
            var seen = 0;
            // The answer can arrive in the same piece as "still working", so everything received is kept and looked at.
            received = BusReader.ReadUntil(transport, wait, buf =>
            {
                seen = 0;
                var body = Echo.Strip(request, buf);
                for (var at = 0; KwpFrame.TryFind(body, ecu, TesterAddress, ref at, out var data);)
                {
                    if (!Answers(asked, data)) continue;
                    if (!IsResponsePending(data)) { payload = data; return true; }
                    working = data;
                    seen++;
                }
                return seen > pending;
            }, ct, received);

            if (payload is null && seen <= pending) return null;
            _pacer.Heard(ecu);
            if (payload is not null) return payload;
            if (sincePending.Elapsed >= PendingLimit) return working;
            pending = seen;
            wait = TimeSpan.FromMilliseconds(5000); // P2* extended
        }
    }

    /// <summary>
    /// Whether <paramref name="data"/> answers <paramref name="asked"/>: the same service, and for values the same
    /// identifier. A late answer to an earlier request would otherwise be shown as this one's.
    /// </summary>
    private static bool Answers(byte[] asked, byte[] data)
    {
        if (data[0] == 0x7F) return data.Length < 2 || data[1] == asked[0];
        if (data[0] != (byte)(asked[0] + 0x40)) return false;
        var identifier = asked[0] switch { 0x01 or 0x21 => 1, 0x22 => 2, _ => 0 };
        for (var i = 1; i <= identifier && i < asked.Length && i < data.Length; i++)
            if (data[i] != asked[i]) return false;
        return true;
    }

    /// <summary>Services that only read, so asking twice can't do anything twice.</summary>
    private static bool IsRead(byte service) =>
        service is 0x01 or 0x03 or 0x09 or Kwp2000.ReadDtcByStatus or Kwp2000.ReadEcuIdentification or 0x21 or 0x22 or Kwp2000.TesterPresent;

    /// <summary>Functional (broadcast) address: every module on D-CAN may answer.</summary>
    public const byte Functional = 0xDF;

    /// <summary>The functional address BMW's own diagnostic jobs use ("FUNKTIONAL" in DIAGNOSE_AUFRECHT).</summary>
    public const byte FunctionalEf = 0xEF;

    /// <summary>
    /// Sends one request to all modules at once and collects every answer that arrives within <paramref name="window"/>.
    /// Returns source address and payload for each module that answered.
    /// </summary>
    public IReadOnlyList<(byte Source, byte[] Data)> RequestFunctional(ReadOnlySpan<byte> data, TimeSpan window, CancellationToken ct = default, byte address = Functional)
    {
        var request = KwpFrame.Build(address, TesterAddress, data);
        _pacer.Wait(ct);
        transport.DiscardInput();
        transport.Write(request);
        var buf = BusReader.ReadUntil(transport, window, _ => false, ct);
        var answers = new Dictionary<byte, byte[]>();
        foreach (var f in KwpFrame.ParseAll(Echo.Strip(request, buf)))
            if (f.Target == TesterAddress && f.Data.Length > 0 && !IsResponsePending(f.Data))
                answers.TryAdd(f.Source, f.Data);
        _pacer.HeardBroadcast(answers.Keys);
        return answers.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    internal static bool IsResponsePending(byte[] p) => p.Length >= 3 && p[0] == 0x7F && p[2] == 0x78;

    /// <summary>Throws a readable error for a negative response.</summary>
    public static void EnsurePositive(byte[]? response, byte service, string what)
    {
        if (response is null) throw new DiagnosticException(CoreText.F($"{what}: no answer from the module. Check the ignition is on and try again."));
        if (response[0] == (byte)(service + 0x40)) return;
        if (response[0] == 0x7F && response.Length >= 3)
            throw new DiagnosticException(CoreText.F($"{what}: the module refused ({Kwp2000.NegativeResponseText(response[2])})."));
        throw new DiagnosticException(CoreText.F($"{what}: the module gave an answer Klemme15 doesn't understand. The traffic log (Log page) has it; please send it in."));
    }
}

public static class Kwp2000
{
    public const byte ReadDtcByStatus = 0x18;
    public const byte ClearDtc = 0x14;
    public const byte ReadEcuIdentification = 0x1A;
    public const byte TesterPresent = 0x3E;

    public static string NegativeResponseText(byte code) => code switch
    {
        0x10 => CoreText.T("it said no without a reason"),
        0x11 => CoreText.T("it doesn't offer this"),
        0x12 => CoreText.T("it doesn't accept this request"),
        0x21 => CoreText.T("it's busy; try again in a moment"),
        0x22 => CoreText.T("conditions aren't right: ignition on, engine off unless the step says otherwise"),
        0x31 => CoreText.T("a value is out of its range"),
        0x33 => CoreText.T("it's locked for this"),
        0x78 => CoreText.T("it's still working"),
        0x80 => CoreText.T("it isn't in the right mode for this"),
        _ => CoreText.F($"refusal code {code:X2}"),
    };

    /// <summary>
    /// ISO 14230 statusOfDTC: bits 5-6 hold the storage state (01 stored, 10 maturing, 11 present).
    /// Real E90 modules also report entries with state 00; they are in fault memory, so treat them as stored.
    /// The BMW meaning of every bit is not confirmed yet, so the raw byte is always shown too.
    /// </summary>
    public static FaultState StateFromStatus(byte status) => ((status >> 5) & 0x03) switch
    {
        0b11 => FaultState.Present,
        0b10 => FaultState.Intermittent,
        _ => FaultState.Stored,
    };
}
