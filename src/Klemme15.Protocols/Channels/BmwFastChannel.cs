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

    /// <summary>Normal wait for an answer.</summary>
    public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromMilliseconds(1000);

    /// <summary>Upper limit when an ECU keeps answering "response pending" (7F xx 78).</summary>
    public TimeSpan PendingLimit { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The pause kept between an answer and the next request. Zero until this car shows it needs one: on the E91 318i in
    /// issue #41 about a third of the requests sent right after an answer were lost, and nearly none after a wait.
    /// </summary>
    public TimeSpan Pause { get; private set; }

    private static readonly TimeSpan PauseStep = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(60);
    private readonly Stopwatch _sinceAnswer = new();
    private readonly HashSet<string> _answered = [];
    private readonly HashSet<string> _missed = [];

    private void KeepPause(CancellationToken ct)
    {
        if (Pause == TimeSpan.Zero || !_sinceAnswer.IsRunning) return;
        var left = Pause - _sinceAnswer.Elapsed;
        if (left > TimeSpan.Zero && ct.WaitHandle.WaitOne(left)) ct.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// Learns the pause. Only a request that is known to get an answer counts as lost, so a module that isn't fitted, or a
    /// value the engine computer never reports, doesn't slow a healthy connection down.
    /// </summary>
    private void Learn(string request, bool answered, bool rushed)
    {
        if (_answered.Count + _missed.Count > 4096) { _answered.Clear(); _missed.Clear(); }
        bool lost;
        if (answered) { _answered.Add(request); lost = _missed.Remove(request); }
        else if (!rushed) return;
        else if (!(lost = _answered.Contains(request))) _missed.Add(request);
        if (lost && Pause < LongestPause) Pause += PauseStep;
    }

    public void Open()
    {
        if (!transport.IsOpen) transport.Open();
        transport.Configure(BaudRate, SerialParity.None);
        transport.SetDtr(false);
        transport.SetRts(false);
        transport.DiscardInput();
    }

    /// <summary>
    /// Send one request; returns the ECU's response payload (positive or negative), or null on no answer.
    /// </summary>
    public byte[]? Request(byte ecu, ReadOnlySpan<byte> data, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var request = KwpFrame.Build(ecu, TesterAddress, data);
        KeepPause(ct);
        var rushed = _sinceAnswer.IsRunning && _sinceAnswer.Elapsed < LongestPause;
        var key = Convert.ToHexString(request);
        transport.DiscardInput();
        transport.Write(request);

        var wait = timeout ?? ResponseTimeout;
        var pendingDeadline = DateTime.UtcNow + PendingLimit;
        while (true)
        {
            byte[]? payload = null;
            BusReader.ReadUntil(transport, wait, buf =>
            {
                payload = FindResponse(Echo.Strip(request, buf), ecu);
                return payload is not null;
            }, ct);

            if (payload is null) { Learn(key, false, rushed); return null; }
            _sinceAnswer.Restart();
            if (IsResponsePending(payload) && DateTime.UtcNow < pendingDeadline)
            {
                wait = TimeSpan.FromMilliseconds(5000); // P2* extended
                continue;
            }
            Learn(key, true, rushed);
            return payload;
        }
    }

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
        KeepPause(ct);
        transport.DiscardInput();
        transport.Write(request);
        var buf = BusReader.ReadUntil(transport, window, _ => false, ct);
        var answers = new Dictionary<byte, byte[]>();
        foreach (var f in KwpFrame.ParseAll(Echo.Strip(request, buf)))
            if (f.Target == TesterAddress && f.Data.Length > 0 && !IsResponsePending(f.Data))
                answers.TryAdd(f.Source, f.Data);
        return answers.Select(kv => (kv.Key, kv.Value)).ToList();
    }

    private byte[]? FindResponse(ReadOnlySpan<byte> buf, byte ecu) =>
        KwpFrame.TryFind(buf, ecu, TesterAddress, out var data) ? data : null;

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
