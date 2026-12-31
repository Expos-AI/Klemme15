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
using Klemme15.Protocols.Channels;
using Klemme15.Protocols.Framing;
using Klemme15.Protocols.Transport;

namespace Klemme15.Protocols;

public enum CableMode
{
    /// <summary>E46 and older: K-line (DS2 + OBD-II). Cable switch in K-line position.</summary>
    KLine,
    /// <summary>E9x and other 2007+ E-series: D-CAN. Cable switch in D-CAN position.</summary>
    DCan,
    /// <summary>
    /// E60 family before March 2007: the same messages as on D-CAN at the same speed, but over the K-line on OBD pin 7
    /// (EDIABAS calls it BMW-FAST). Cable switch in K-line position.
    /// </summary>
    KLineFast,
}

public sealed record NativeBackendOptions
{
    public CableMode Mode { get; init; } = CableMode.DCan;

    /// <summary>How long to wait for a module that may not be fitted. Short = fast scans.</summary>
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>How long to wait for a module that is fitted (null: each protocol's own default). Tests shorten it.</summary>
    public TimeSpan? ResponseTimeout { get; init; }

    /// <summary>Refuse to connect when the cable reports ignition off (only for cables with a working DSR line).</summary>
    public bool RequireIgnition { get; init; }
}

/// <summary>
/// Talks to the car with Klemme15's own protocol implementation. Needs no BMW software or files.
/// What it can decode is limited by the open database; EDIABAS mode covers the rest.
/// </summary>
public sealed class NativeBackend : IDiagnosticBackend, IModuleDiscovery, IPresenceProbe, IRawRequests, ICheckControlReader, IConnectionWatch
{
    private readonly ITransport _transport;
    private readonly NativeBackendOptions _options;
    private readonly SemaphoreSlim _bus = new(1, 1);
    private readonly BmwFastChannel _fast;
    private readonly Ds2Channel _ds2;
    private readonly KLineObdChannel _obd;
    private enum LineState { Closed, BmwFast, Ds2, Obd }
    private LineState _line = LineState.Closed;
    private IReadOnlySet<byte>? _present;

    /// <summary>OBD values a module didn't answer, counted; after <see cref="SilentLimit"/> misses they aren't asked again.</summary>
    private readonly Dictionary<(byte Address, byte Pid), int> _silentPids = [];
    private readonly Dictionary<(byte Address, byte Pid), DateTime> _silentSince = [];
    private const int SilentLimit = 2;

    /// <summary>OBD values that have arrived at least once on this connection.</summary>
    private readonly HashSet<(byte Address, byte Pid)> _given = [];

    /// <summary>A silenced value is tried again after this long, so a glitch on a long drive doesn't drop it for good.</summary>
    private static readonly TimeSpan SilentRetry = TimeSpan.FromSeconds(30);

    private bool Silenced((byte Address, byte Pid) key)
    {
        if (_silentPids.GetValueOrDefault(key) < SilentLimit) return false;
        if (DateTime.UtcNow - _silentSince.GetValueOrDefault(key) < SilentRetry) return true;
        _silentPids[key] = SilentLimit - 1;   // one more try; a miss silences it again for another 30 s
        return false;
    }

    /// <summary>The PIDs each engine computer says it supports (PIDs 00, 20, 40), or null when it didn't say.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<byte, HashSet<byte>?> _supportedPids = [];   // the live data list looks at it while the bus is busy

    /// <summary>
    /// DS2 engine computers that didn't answer OBD-II on the K-line (the MS42 in issue #40). Each try costs about eight
    /// seconds of wake-up attempts, so after one failure their faults and values come over DS2 only.
    /// </summary>
    private readonly HashSet<byte> _noObd = [];

    /// <summary>DS2 modules' part numbers from their ident, asked once: which engine computers' DS2 values can be read, and
    /// which airbag module variant's fault meanings apply.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<byte, string?> _ds2Parts = new();
    private readonly Dictionary<byte, int> _bitmapTries = [];

    /// <summary>
    /// How long to wait for a module that didn't answer the broadcast. Not every module answers the broadcast: on a real
    /// E90 the junction box and seat module didn't, yet answered directly (the seat module after 80 ms), and with 100 ms
    /// the steering column switches, which other tools reach on the same car, were reported missing. 300 ms leaves
    /// room for a module behind a gateway, at the cost of a few seconds per quick test.
    /// </summary>
    internal static readonly TimeSpan AbsentConfirmTimeout = TimeSpan.FromMilliseconds(300);

    /// <summary>The wait for a module that didn't answer the broadcast: never longer than the normal wait.</summary>
    private TimeSpan AbsentWait => AbsentConfirmTimeout < _options.ProbeTimeout ? AbsentConfirmTimeout : _options.ProbeTimeout;

    public NativeBackend(ITransport transport, NativeBackendOptions? options = null)
    {
        _transport = transport;
        _options = options ?? new NativeBackendOptions();
        _fast = new BmwFastChannel(transport) { Dtr = _options.Mode == CableMode.KLineFast };
        _ds2 = new Ds2Channel(transport);
        _obd = new KLineObdChannel(transport);
        if (_options.ResponseTimeout is { } wait)
        {
            _fast.ResponseTimeout = wait;
            _ds2.ResponseTimeout = wait;
        }
    }

    /// <summary>Raised once, off the bus thread, when the cable itself is gone (unplugged, port lost).</summary>
    public event Action<string>? ConnectionLost;
    private int _lostReported;

    public string Name => $"Klemme15 native ({(_options.Mode == CableMode.DCan ? "D-CAN" : "K-line")})";

    public BackendCapabilities Capabilities =>
        BackendCapabilities.Identify | BackendCapabilities.ReadFaults | BackendCapabilities.ClearFaults |
        BackendCapabilities.LiveData | BackendCapabilities.ReadVin;

    public bool? IgnitionOn => _transport.IsOpen ? _transport.IgnitionOn : null;

    public Task ConnectAsync(CancellationToken ct = default) => OnBus(() =>
    {
        try
        {
            if (!_transport.IsOpen) _transport.Open();
        }
        catch (Exception e) when (e is not DiagnosticException)
        {
            throw new DiagnosticException(CoreText.F($"Could not open {_transport.Name}: {e.Message}"), e);
        }
        if (_options.RequireIgnition && _transport.IgnitionOn == false)
            throw new DiagnosticException(CoreText.T("Ignition appears to be OFF (cable reports no terminal 15). Turn the key to position 2 and try again."));
        if (Fast) UseFast();
        else UseDs2();
        return true;
    }, ct);

    private static readonly System.Buffers.SearchValues<byte> VinCharacters = System.Buffers.SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"u8);

    public Task<string?> ReadVinAsync(CancellationToken ct = default) => OnBus(() =>
    {
        if (Fast)
        {
            UseFast();
            // KWP2000 readEcuIdentification option 0x90 = VIN, asked of the engine ECU.
            var r = _fast.Request(0x12, [Kwp2000.ReadEcuIdentification, 0x90], ct: ct);
            // An engine computer that was never given its VIN answers with zeros or FF: then OBD-II is asked instead.
            if (r is { Length: >= 19 } && r[0] == 0x5A && r[1] == 0x90 && r.AsSpan(2, 17).IndexOfAnyExcept(VinCharacters) < 0)
                return Encoding.ASCII.GetString(r, 2, 17);
            var obd = _fast.Request(0x12, [0x09, 0x02], ct: ct);
            return obd is null ? null : Obd2.DecodeVin([obd]);
        }
        UseObd();
        var answers = _obd.Request([0x09, 0x02], ct);
        _obdSpoke = true;   // it throws when the wake-up fails
        return Obd2.DecodeVin(answers);
    }, ct);

    /// <summary>
    /// D-CAN only: one functional identification request; every fitted module answers with its own address.
    /// Lets the quick test skip absent option modules fast. Null when nothing answered (not supported on this car).
    /// </summary>
    public Task<IReadOnlySet<byte>?> ProbePresentAsync(CancellationToken ct = default) => OnBus<IReadOnlySet<byte>?>(() =>
    {
        _present = null;
        // Not on the K-line, where every module shares one wire: answers sent at the same time would garble each other.
        if (_options.Mode != CableMode.DCan) return null;
        UseFast();
        var answers = _fast.RequestFunctional([Kwp2000.TesterPresent], TimeSpan.FromMilliseconds(700), ct);
        // A real 2006 E90 ignored 0xDF; BMW's own jobs address all modules at 0xEF.
        if (answers.Count == 0)
            answers = _fast.RequestFunctional([Kwp2000.TesterPresent], TimeSpan.FromMilliseconds(700), ct, BmwFastChannel.FunctionalEf);
        if (answers.Count == 0) return null;
        _present = answers.Select(a => a.Source).ToHashSet();
        return _present;
    }, ct);

    /// <summary>
    /// The fitted modules for EDIABAS mode, which waits seconds on each absent one: whoever answers the broadcast, plus
    /// whoever answers when asked by address. Fitted modules can ignore the broadcast: a 2006 E90's head unit, junction
    /// box and seat module did. Null when the broadcast isn't supported on this car.
    /// </summary>
    public async Task<IReadOnlySet<byte>?> FindFittedAsync(IReadOnlyList<byte> addresses, CancellationToken ct = default)
    {
        if (await ProbePresentAsync(ct).ConfigureAwait(false) is not { } heard) return null;
        var asked = await DiscoverAsync(addresses.Distinct().Where(a => !heard.Contains(a)).ToList(), ct: ct).ConfigureAwait(false);
        return heard.Concat(asked.Select(m => m.Address)).ToHashSet();
    }

    public Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default) => OnBus(() =>
    {
        switch (ProtocolFor(ecu))
        {
            case BusProtocol.BmwFast:
            {
                UseFast();
                var wait = _present is not null && !_present.Contains(ecu.Address) ? AbsentWait : _options.ProbeTimeout;
                var r = _fast.Request(ecu.Address, [Kwp2000.ReadEcuIdentification, 0x80], wait, ct);
                if (r is null) return null;
                if (r[0] == 0x7F)   // answers but refuses ident: still present
                    return new EcuIdentity { Raw = new Dictionary<string, string> { ["negative"] = Convert.ToHexString(r) } };
                return ParseKwpIdent(r.Length > 2 ? r[2..] : []);
            }
            case BusProtocol.Ds2:
            {
                return IdentifyOnKLine(ecu, ct);
            }
            default:
            {
                UseObd();
                var r = _obd.Request([0x01, 0x00], ct);
                return r.Count == 0 ? null : new EcuIdentity
                {
                    Variant = "OBD-II",
                    Raw = new Dictionary<string, string> { ["protocol"] = _obd.Protocol.ToString() },
                };
            }
        }
    }, ct);

    /// <summary>Modules on the DS2 line that answered only in KWP2000 (<see cref="KwpStarFrame"/>).</summary>
    private readonly HashSet<string> _kwpOnly = [];
    /// <summary>Modules that could speak either, and answered DS2.</summary>
    private readonly HashSet<string> _ds2Only = [];
    /// <summary>The engine computer took the OBD-II wake-up on the K-line.</summary>
    private bool _obdSpoke;

    /// <summary>
    /// Asks a K-line module who it is: in DS2 and, when it stays silent and later versions of it are known to speak KWP2000
    /// on the same line (<see cref="EcuDefinition.KwpAddress"/>), in that. Remembers which one it answered.
    /// </summary>
    private EcuIdentity? IdentifyOnKLine(EcuDefinition ecu, CancellationToken ct)
    {
        UseDs2();
        if (!_kwpOnly.Contains(ecu.Id) && _ds2.Request(ecu.Address, [Ds2.Identify], _options.ProbeTimeout, ct) is { } r)
        {
            _ds2Only.Add(ecu.Id);
            var identity = ParseDs2Ident(r.Data.Length > 1 ? r.Data[1..] : []);
            if (!Busy(r)) _ds2Parts[ecu.Address] = identity.PartNumber;
            return identity;
        }
        if (ecu.KwpAddress is not { } address || _ds2Only.Contains(ecu.Id)) return OverObd();
        var answer = _ds2.RequestKwp(address, [Kwp2000.ReadEcuIdentification, 0x80], _options.ProbeTimeout, ct);
        // The engine computer matters most, so one lost answer isn't the last word (issue #52).
        if (ecu.IsEngine) answer ??= _ds2.RequestKwp(address, [Kwp2000.ReadEcuIdentification, 0x80], _options.ProbeTimeout, ct);
        if (answer is null) return OverObd();
        _kwpOnly.Add(ecu.Id);
        var kwp = answer[0] == 0x7F
            ? new EcuIdentity { Raw = new Dictionary<string, string> { ["negative"] = Convert.ToHexString(answer) } }
            : ParseKwpIdent(answer.Length > 2 ? answer[2..] : []);
        _ds2Parts[ecu.Address] = kwp.PartNumber;
        // The variant index is left out: it's only known to tell the E90 family's module versions apart.
        var raw = kwp.Raw.Where(p => p.Key != "variantIndex").ToDictionary(p => p.Key, p => p.Value);
        raw[EcuIdentity.KwpOnKLine] = $"{address:X2}";
        return kwp with { Raw = raw };

        // An engine computer that only answers OBD-II is there all the same, and its standard codes can be read.
        EcuIdentity? OverObd() => ecu.IsEngine && _obdSpoke
            ? new EcuIdentity { Variant = "OBD-II", Raw = new Dictionary<string, string> { ["protocol"] = "OBD-II" } } : null;
    }

    /// <summary>Whether this module speaks KWP2000 on the DS2 line; asks it when nothing has yet.</summary>
    private bool SpeaksKwp(EcuDefinition ecu, CancellationToken ct)
    {
        if (ecu.KwpAddress is null || ProtocolFor(ecu) != BusProtocol.Ds2) return false;
        if (!_kwpOnly.Contains(ecu.Id) && !_ds2Only.Contains(ecu.Id)) IdentifyOnKLine(ecu, ct);
        return _kwpOnly.Contains(ecu.Id);
    }

    /// <summary>The faults in a KWP2000 "read faults by status" answer: a count, then two code bytes and a status byte each.</summary>
    private static IEnumerable<Fault> KwpFaults(EcuDefinition ecu, byte[] r)
    {
        var count = r[1];
        for (int i = 2, n = 0; i + 2 < r.Length && n < count; i += 3, n++)
        {
            var status = r[i + 2];
            yield return new Fault
            {
                EcuId = ecu.Id,
                Code = $"{r[i]:X2}{r[i + 1]:X2}",
                Source = FaultSource.Bmw,
                State = Kwp2000.StateFromStatus(status),
                Details = new Dictionary<string, string>
                {
                    ["status"] = $"0x{status:X2}",
                    ["symptom"] = $"0x{status & 0x1F:X2}",
                    ["warning lamp"] = (status & 0x80) != 0 ? "requested" : "off",
                },
            };
        }
    }

    /// <summary>Fault memory of a module that speaks KWP2000 on the DS2 line; an engine computer's standard OBD-II codes as well.</summary>
    private List<Fault> ReadKwpFaultsOnKLine(EcuDefinition ecu, CancellationToken ct)
    {
        var faults = new List<Fault>();
        DiagnosticException? failed = null;
        try
        {
            UseDs2();
            var what = CoreText.F($"Reading faults from {ecu.Name}");
            var r = _ds2.RequestKwp(ecu.KwpAddress!.Value, [Kwp2000.ReadDtcByStatus, 0x02, 0xFF, 0xFF], KwpFaultWait, ct);
            BmwFastChannel.EnsurePositive(r, Kwp2000.ReadDtcByStatus, what);
            faults.AddRange(KwpFaults(ecu, r!));
        }
        catch (DiagnosticException e) when (ecu.IsEngine && !_noObd.Contains(ecu.Address)) { failed = e; }
        if (!ecu.IsEngine || _noObd.Contains(ecu.Address)) return faults;
        try
        {
            UseObd();
            foreach (var p in _obd.Request([0x03], ct)) faults.AddRange(ObdFaults(ecu, Obd2.DecodeDtcs(p, hasCountByte: false)));
        }
        catch (DiagnosticException)
        {
            if (failed is not null) throw failed;
            _noObd.Add(ecu.Address);   // awake, and still no OBD-II
        }
        return faults;
    }

    /// <summary>A long fault list takes its time at 9600 baud: 40 faults are 130 ms on the line, and the module may think first.</summary>
    private TimeSpan KwpFaultWait => _options.ResponseTimeout ?? TimeSpan.FromMilliseconds(1200);

    public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => OnBus<IReadOnlyList<Fault>>(() =>
    {
        var faults = new List<Fault>();
        switch (ProtocolFor(ecu))
        {
            case BusProtocol.BmwFast:
            {
                UseFast();
                var r = _fast.Request(ecu.Address, [Kwp2000.ReadDtcByStatus, 0x02, 0xFF, 0xFF], ct: ct);
                BmwFastChannel.EnsurePositive(r, Kwp2000.ReadDtcByStatus, CoreText.F($"Reading faults from {ecu.Name}"));
                faults.AddRange(KwpFaults(ecu, r!));
                if (InfoMemory.Offered(ecu))
                {
                    // Info / shadow memory ($22 2000): a bonus, so a refusal or silence is fine.
                    try { faults.AddRange(InfoMemory.Parse(ecu, _fast.Request(ecu.Address, InfoMemory.Request, TimeSpan.FromMilliseconds(400), ct))); }
                    catch (DiagnosticException) { }
                }
                if (ecu.IsEngine)
                {
                    var obd = _fast.Request(ecu.Address, [0x03], ct: ct);
                    if (obd is not null) faults.AddRange(ObdFaults(ecu, Obd2.DecodeDtcs(obd, hasCountByte: true)));
                }
                break;
            }
            case BusProtocol.Ds2 when SpeaksKwp(ecu, ct):
                faults.AddRange(ReadKwpFaultsOnKLine(ecu, ct));
                break;
            case BusProtocol.Ds2 when ecu.IsEngine:
            {
                // OBD-II first: standard codes with meanings. An engine computer that doesn't answer it (the MS42 in
                // issue #40) still answers DS2, so its own fault memory is read instead.
                if (!_noObd.Contains(ecu.Address))
                {
                    // BMW's own fault memory as well, when the part number says which engine computer this is: it holds
                    // faults the standard codes don't. It's asked first, before OBD-II starts a session of its own.
                    var own = OwnEngineFaults(ecu, ct);
                    try
                    {
                        UseObd();
                        foreach (var p in _obd.Request([0x03], ct))
                            faults.AddRange(ObdFaults(ecu, Obd2.DecodeDtcs(p, hasCountByte: false)));
                        faults.InsertRange(0, own ?? []);
                        break;
                    }
                    catch (DiagnosticException) when (own is not null)
                    {
                        _noObd.Add(ecu.Address);   // awake, and still no OBD-II
                        faults.AddRange(own);
                        break;
                    }
                    catch (DiagnosticException) { /* DS2 below */ }
                }
                UseDs2();
                faults.AddRange(Ds2FaultMemory.Read(ecu, request =>
                {
                    var reply = _ds2.Request(ecu.Address, request, ct: ct);
                    // Only an engine computer that is awake and answers DS2 is known not to do OBD-II: with the ignition
                    // off it answers neither, and OBD-II is worth asking again later.
                    if (reply is not null) _noObd.Add(ecu.Address);
                    return reply;
                }, Ds2Part(ecu, ct))
                    ?? throw new DiagnosticException(CoreText.F($"{ecu.Name} answered neither OBD-II on the K-line nor Klemme15's DS2 fault request. If the car has the round 20-pin plug and the 16-pin socket, try the other one.")));
                break;
            }
            case BusProtocol.Ds2 when !ecu.IsEngine:
            {
                // DS2 fault memory is read page by page (see Ds2FaultMemory). A module that refuses that is asked the
                // plain way; its answer is kept in the traffic log, so an owner who shares a snapshot with the log gives
                // what's needed to write that module's decoder.
                UseDs2();
                var paged = Ds2FaultMemory.Read(ecu, request => _ds2.Request(ecu.Address, request, ct: ct), Ds2Part(ecu, ct));
                if (paged is not null) { faults.AddRange(paged); break; }
                var raw = _ds2.Request(ecu.Address, [Ds2.ReadFaultMemory], ct: ct);
                var answered = raw is { Data.Length: > 0 } && raw.Data[0] == Ds2Frame.StatusOk;
                throw new NotSupportedException(answered
                    ? CoreText.F($"Klemme15 read this module's fault memory ({raw!.Data.Length - 1} bytes, kept in the traffic log) but can't decode it yet. EDIABAS mode reads it in full. To help decode it, share a snapshot with the traffic log, and say which faults or warning lights the car has.")
                    : CoreText.T("This module refused both ways Klemme15 asks for DS2 faults. Use EDIABAS mode, or share a snapshot with the traffic log so a decoder can be written."));
            }
            default:
            {
                UseObd();
                foreach (var p in _obd.Request([0x03], ct))
                    faults.AddRange(ObdFaults(ecu, Obd2.DecodeDtcs(p, hasCountByte: false)));
                break;
            }
        }
        return faults.DistinctBy(f => (f.Source, f.Code)).ToList();
    }, ct);

    public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) => OnBus(() =>
    {
        switch (ProtocolFor(ecu))
        {
            case BusProtocol.BmwFast:
                UseFast();
                BmwFastChannel.EnsurePositive(_fast.Request(ecu.Address, [Kwp2000.ClearDtc, 0xFF, 0xFF], ct: ct), Kwp2000.ClearDtc, CoreText.F($"Clearing faults in {ecu.Name}"));
                if (ecu.IsEngine) _fast.Request(ecu.Address, [0x04], ct: ct);
                ClearInfoMemory(ecu, ct);
                break;
            case BusProtocol.Ds2 when SpeaksKwp(ecu, ct):
                UseDs2();
                BmwFastChannel.EnsurePositive(_ds2.RequestKwp(ecu.KwpAddress!.Value, [Kwp2000.ClearDtc, 0xFF, 0xFF], KwpFaultWait, ct), Kwp2000.ClearDtc, CoreText.F($"Clearing faults in {ecu.Name}"));
                if (ecu.IsEngine && !_noObd.Contains(ecu.Address))
                {
                    // The standard codes too; its own memory is already cleared, so no answer here isn't a failure.
                    try { UseObd(); _obd.Request([0x04], ct); }
                    catch (DiagnosticException) { }
                }
                break;
            case BusProtocol.Ds2 when !ecu.IsEngine || _noObd.Contains(ecu.Address):
                // An engine computer that didn't answer OBD-II had its faults read over DS2, so they're cleared there too.
                UseDs2();
                Ds2Channel.EnsureOk(_ds2.Request(ecu.Address, [Ds2.ClearFaultMemory], ct: ct), CoreText.F($"Clearing faults in {ecu.Name}"));
                break;
            default:
                UseObd();
                if (!_obd.Request([0x04], ct).Any(p => p.Length > 0 && p[0] == 0x44))
                    throw new DiagnosticException(CoreText.T("Clearing the engine codes: the engine computer didn't confirm it. Switch the engine off, leave the ignition on, and try again."));
                if (_ownFaults.Contains(ecu.Address))
                {
                    // Its own fault memory was read too, so it's cleared too.
                    UseDs2();
                    Ds2Channel.EnsureOk(_ds2.Request(ecu.Address, [Ds2.ClearFaultMemory], ct: ct), CoreText.F($"Clearing faults in {ecu.Name}"));
                }
                break;
        }
        return true;
    }, ct);

    /// <summary>
    /// Clears the Shadow / Info memory the way ISTA does (IS_LOESCHEN, <c>$31 06</c>), but only after the module has
    /// confirmed it has one by answering <c>$22 2000</c>. A module without one is left alone.
    /// </summary>
    private void ClearInfoMemory(EcuDefinition ecu, CancellationToken ct)
    {
        if (!InfoMemory.Offered(ecu)) return;
        var probe = _fast.Request(ecu.Address, InfoMemory.Request, TimeSpan.FromMilliseconds(400), ct);
        if (!InfoMemory.Supported(probe)) return;
        var reply = _fast.Request(ecu.Address, InfoMemory.ClearRequest, ct: ct);
        // Some modules (seen on a real E90: footwell module, junction box, cruise control) keep their info memory and say
        // so with "not supported". That's the module's choice, not a failure: its fault memory was still cleared.
        if (InfoMemory.Declined(reply)) return;
        if (!InfoMemory.Cleared(reply))
            throw new BackgroundNotClearedException(reply is { Length: > 2 } && reply[0] == 0x7F
                ? CoreText.F($"Clearing the background entries in {ecu.Name}: the module refused ({Kwp2000.NegativeResponseText(reply[2])}). Its fault memory was cleared.")
                : CoreText.F($"Clearing the background entries in {ecu.Name}: the module didn't confirm it. Its fault memory was cleared."));
    }

    /// <summary>
    /// The cluster's Check Control list: <c>$21 09</c> for what's showing now, <c>$21 0F</c> for the history.
    /// Both raw replies go to the traffic log, so an unexpected layout can be reported and fixed.
    /// </summary>
    public Task<CheckControlReading?> ReadCheckControlAsync(EcuDefinition cluster, CancellationToken ct = default) => OnBus<CheckControlReading?>(() =>
    {
        if (ProtocolFor(cluster) != BusProtocol.BmwFast) return null;
        UseFast();
        var active = _fast.Request(cluster.Address, CheckControlParser.ActiveRequest, ct: ct);
        var ids = CheckControlParser.ParseActive(active);
        if (ids is null) return null;
        byte[]? history = null;
        try { history = _fast.Request(cluster.Address, CheckControlParser.HistoryRequest, ct: ct); }
        catch (DiagnosticException) { /* history is a bonus */ }
        return new CheckControlReading(ids, CheckControlParser.ParseHistory(history), CheckControlParser.Hex(active), history is null ? null : CheckControlParser.Hex(history));
    }, ct);

    private static readonly byte[] ReadServices = [0x01, 0x03, 0x07, 0x09, 0x17, 0x18, 0x19, 0x1A, 0x21, 0x22, Kwp2000.TesterPresent];

    /// <summary>One raw request to a BMW-FAST (D-CAN or KWP on K-line) module; the reply as received, or null on no reply.</summary>
    public Task<byte[]?> RequestAsync(EcuDefinition ecu, byte[] request, CancellationToken ct = default) => OnBus<byte[]?>(() =>
    {
        // Whoever asks (a service function, coding, a contributed reading map): the forbidden requests never reach the cable.
        if (JobPolicy.RequestRefusal(ecu, request) is { } refusal) throw new DiagnosticException(refusal);
        if (ProtocolFor(ecu) != BusProtocol.BmwFast)
            throw new NotSupportedException(CoreText.F($"{ecu.Name} uses the older DS2 protocol; module readings for it need EDIABAS mode for now."));
        // Nobody has written to one of these cars with Klemme15 yet, so it only reads from them.
        if (_options.Mode == CableMode.KLineFast && !(request.Length > 0 && ReadServices.Contains(request[0])))
            throw new NotSupportedException(CoreText.T("On an E60 or E61 built before March 2007, Klemme15 only reads for now. Service functions and coding need EDIABAS mode."));
        UseFast();
        return _fast.Request(ecu.Address, request, TimeSpan.FromMilliseconds(400), ct);
    }, ct);

    public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu) =>
        // DS2 values for an engine computer whose layout is known, or that hasn't identified itself yet (they then say so).
        ecu.IsEngine && ProtocolFor(ecu) == BusProtocol.Ds2
            && (!_ds2Parts.TryGetValue(ecu.Address, out var part) || part is not null && Ds2EngineValues.KnownParts.Contains(part))
            ? [.. Reported(ecu), .. Ds2EngineValues.Parameters]
        : ecu.IsEngine || ecu.Protocol == BusProtocol.Obd2 ? Reported(ecu) : [];

    /// <summary>The OBD-II values, without the ones this engine computer has said it doesn't have.</summary>
    private IReadOnlyList<LiveParameter> Reported(EcuDefinition ecu) =>
        _supportedPids.TryGetValue(ecu.Address, out var supported) && supported is not null
            ? [.. Obd2.AllParameters.Where(p => !Obd2.TryGetPid(p, out var pid) || supported.Contains(pid.Id))]
            : Obd2.AllParameters;

    public Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default) =>
        OnBus<IReadOnlyList<LiveValue>>(() =>
        {
            var values = new List<LiveValue>(parameters.Count);
            var ds2 = parameters.Where(Ds2EngineValues.IsDs2).ToList();
            if (ds2.Count > 0) values.AddRange(ReadDs2Engine(ecu, ds2, ct));
            var obd = parameters.Where(p => !Ds2EngineValues.IsDs2(p)).ToList();
            if (obd.Count == 0) return values;
            var noObd = CoreText.T("the engine computer doesn't answer OBD-II here; see the (DS2) values");
            if (_noObd.Contains(ecu.Address) && ds2.Count > 0)
            {
                // This engine computer didn't answer OBD-II; its DS2 values are read instead, so don't wait on it again.
                values.AddRange(obd.Select(p => new LiveValue(p, null, noObd, DateTimeOffset.Now)));
                return values;
            }
            HashSet<byte>? supported;
            try { supported = SupportedPids(ecu, ct); }
            catch (DiagnosticException) when (ds2.Count > 0)
            {
                if (values.Any(v => v.Value is not null)) _noObd.Add(ecu.Address);   // awake, and still no OBD-II
                values.AddRange(obd.Select(p => new LiveValue(p, null, noObd, DateTimeOffset.Now)));
                return values;
            }
            var missed = new List<(byte Address, byte Pid)>();
            var answered = false;
            foreach (var p in obd)
            {
                ct.ThrowIfCancellationRequested();
                double? value = null;
                string? note = null;
                if (!Obd2.TryGetPid(p, out var pid)) { }
                else if (supported is not null && !supported.Contains(pid.Id))
                    note = CoreText.T("not reported by this engine computer");
                else if (!Silenced((ecu.Address, pid.Id)))
                {
                    try { value = ObdRequest(ecu, [0x01, pid.Id], ct).Select(r => Obd2.DecodeResponse(r, pid)).FirstOrDefault(v => v is not null); }
                    catch (DiagnosticException) when (_given.Any(g => g.Address == ecu.Address))
                    {
                        // The K-line session was lost and the engine computer isn't back yet. It gave values before, so
                        // live data carries on without them and picks up again when it answers.
                        values.AddRange(obd.Skip(values.Count - ds2.Count).Select(q => new LiveValue(q, null, "no data", DateTimeOffset.Now)));
                        return values;
                    }
                    // A value the engine computer never answers (PID 0x42 on an MSV70) would cost a timeout on every update.
                    var key = (ecu.Address, pid.Id);
                    if (value is null) missed.Add(key);
                    else
                    {
                        answered = true;
                        _given.Add(key);
                        _silentPids[key] = 0;
                    }
                }
                values.Add(new LiveValue(p, value, value is null ? note ?? CoreText.T("no data") : null, DateTimeOffset.Now));
            }
            foreach (var key in missed)
            {
                // Nothing answered, though this value has before: the car went quiet for a moment (starting the engine does
                // that), which says nothing about the value, so it's asked again on the next update.
                if (!answered && _given.Contains(key)) continue;
                if ((_silentPids[key] = _silentPids.GetValueOrDefault(key) + 1) == SilentLimit) _silentSince[key] = DateTime.UtcNow;
            }
            return values;
        }, ct);

    /// <summary>Engine computers that gave their own fault memory over DS2 next to the standard OBD-II codes.</summary>
    private readonly HashSet<byte> _ownFaults = [];

    /// <summary>
    /// The faults in a DS2 engine computer's own memory, or null when it didn't give them or its version isn't known
    /// (the same number means different things on different engine computers). A bonus next to OBD-II, so it never fails.
    /// </summary>
    private IReadOnlyList<Fault>? OwnEngineFaults(EcuDefinition ecu, CancellationToken ct)
    {
        if (ecu.VariantParts.Count == 0) return null;
        try
        {
            UseDs2();
            var part = Ds2Part(ecu, ct);
            if (ecu.VariantOfPart(part) is null) return null;
            var faults = Ds2FaultMemory.Read(ecu, request => _ds2.Request(ecu.Address, request, ct: ct), part);
            if (faults is not null) _ownFaults.Add(ecu.Address);
            return faults;
        }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// The part number of a DS2 module whose fault meanings depend on it (the airbag module, the engine computer), asking its ident when the
    /// quick test hasn't. Null for other modules, so no extra request is sent to them.
    /// </summary>
    private string? Ds2Part(EcuDefinition ecu, CancellationToken ct)
    {
        if (ecu.VariantParts.Count == 0) return null;
        if (_ds2Parts.TryGetValue(ecu.Address, out var known)) return known;
        var ident = _ds2.Request(ecu.Address, [Ds2.Identify], ct: ct);
        var part = ident is { Data.Length: > 1 } && ident.Data[0] == Ds2Frame.StatusOk ? ParseDs2Ident(ident.Data[1..]).PartNumber : null;
        if (ident is not null && !Busy(ident)) _ds2Parts[ecu.Address] = part;
        return part;
    }

    /// <summary>Reads the DS2 engine values with one status request (see <see cref="Ds2EngineValues"/>).</summary>
    private List<LiveValue> ReadDs2Engine(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct)
    {
        UseDs2();
        if (!_ds2Parts.TryGetValue(ecu.Address, out var part))
        {
            var ident = _ds2.Request(ecu.Address, [Ds2.Identify], ct: ct);
            part = ident is { Data.Length: > 1 } && ident.Data[0] == Ds2Frame.StatusOk ? ParseDs2Ident(ident.Data[1..]).PartNumber : null;
            if (ident is not null && !Busy(ident)) _ds2Parts[ecu.Address] = part;
        }
        if (part is null || !Ds2EngineValues.KnownParts.Contains(part))
            return parameters.Select(p => new LiveValue(p, null, part is null ? CoreText.T("the engine computer didn't identify itself") : Ds2EngineValues.UnknownEngine, DateTimeOffset.Now)).ToList();
        var reply = _ds2.Request(ecu.Address, Ds2EngineValues.Request, ct: ct);
        var data = reply?.Data ?? [];
        return parameters.Select(p => Ds2EngineValues.Decode(p, data) is { } v
            ? new LiveValue(p, v, null, DateTimeOffset.Now)
            : new LiveValue(p, null, reply is null ? CoreText.T("no answer") : CoreText.T("no data"), DateTimeOffset.Now)).ToList();
    }

    private IEnumerable<byte[]> ObdRequest(EcuDefinition ecu, byte[] request, CancellationToken ct)
    {
        if (Fast)
        {
            UseFast();
            var r = _fast.Request(ecu.Address, request, TimeSpan.FromMilliseconds(300), ct);
            return r is null ? [] : [r];
        }
        UseObd();
        return _obd.Request(request, ct);
    }

    /// <summary>
    /// Asks once which PIDs the engine computer supports (the standard bitmaps at PIDs 00, 20 and 40), so values it
    /// doesn't have are never asked for. On a K-line car each unanswered value costs a timeout of a second or more,
    /// which made the first live readings slow. Null when it doesn't answer the bitmaps: then every value is tried.
    /// </summary>
    private HashSet<byte>? SupportedPids(EcuDefinition ecu, CancellationToken ct)
    {
        if (_supportedPids.TryGetValue(ecu.Address, out var known)) return known;
        var set = new HashSet<byte>();
        var complete = false;
        foreach (var basePid in new byte[] { 0x00, 0x20, 0x40 })
        {
            byte[]? reply;
            try { reply = ObdRequest(ecu, [0x01, basePid], ct).FirstOrDefault(r => r.Length >= 6 && r[0] == 0x41 && r[1] == basePid); }
            catch (TimeoutException) { reply = null; }
            if (reply is null) break;
            foreach (var id in Obd2.DecodeSupported(basePid, reply.AsSpan(2, 4))) set.Add(id);
            // The last bit says whether the next bitmap exists; when it doesn't, the list is complete.
            if (!set.Contains((byte)(basePid + 0x20)) || basePid == 0x40) { complete = true; break; }
        }
        if (complete && set.Count > 0) return _supportedPids[ecu.Address] = set;
        // A bitmap went unanswered (a dropped reply on a busy line): don't trust a partial list. Ask everything this time,
        // try the bitmaps again next time, and give up on them after a few tries.
        var tries = _bitmapTries[ecu.Address] = _bitmapTries.GetValueOrDefault(ecu.Address) + 1;
        if (tries >= 3) _supportedPids[ecu.Address] = null;
        return null;
    }

    /// <summary>Asks each address for its identification with a short timeout; only modules that answer are returned.</summary>
    public async Task<IReadOnlyList<DiscoveredModule>> DiscoverAsync(IReadOnlyList<byte> addresses, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var found = new List<DiscoveredModule>();
        var timeout = AbsentWait;
        for (var i = 0; i < addresses.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var address = addresses[i];
            var identity = await OnBus<EcuIdentity?>(() =>
            {
                if (Fast)
                {
                    UseFast();
                    var r = _fast.Request(address, [Kwp2000.ReadEcuIdentification, 0x80], timeout, ct);
                    if (r is null) return null;
                    return r[0] == 0x7F
                        ? new EcuIdentity { Raw = new Dictionary<string, string> { ["negative"] = Convert.ToHexString(r) } }
                        : ParseKwpIdent(r.Length > 2 ? r[2..] : []);
                }
                UseDs2();
                var d = _ds2.Request(address, [Ds2.Identify], timeout, ct);
                return d is null ? null : ParseDs2Ident(d.Data.Length > 1 ? d.Data[1..] : []);
            }, ct);
            if (identity is not null) found.Add(new DiscoveredModule(address, identity));
            progress?.Report(i + 1);
        }
        return found;
    }

    public async ValueTask DisposeAsync()
    {
        // Let an in-flight request finish before closing the port underneath it.
        await _bus.WaitAsync().ConfigureAwait(false);
        try
        {
            try { _transport.Close(); } catch { /* already gone */ }
            _transport.Dispose();
            _line = LineState.Closed;
        }
        finally { _bus.Release(); }
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>The car speaks BMW-FAST, over D-CAN or the K-line.</summary>
    private bool Fast => _options.Mode is CableMode.DCan or CableMode.KLineFast;

    private BusProtocol ProtocolFor(EcuDefinition ecu)
    {
        // An ECU defined for one cable mode may be reached by OBD-II in the other.
        if (Fast) return BusProtocol.BmwFast;
        return ecu.Protocol == BusProtocol.BmwFast ? BusProtocol.Obd2 : ecu.Protocol;
    }

    private void UseFast()
    {
        if (_line == LineState.BmwFast) return;
        _fast.Open();
        _line = LineState.BmwFast;
    }

    private void UseDs2()
    {
        if (_line == LineState.Ds2) return;
        _ds2.Open();
        _obd.Invalidate();
        _line = LineState.Ds2;
    }

    private void UseObd()
    {
        if (_line != LineState.Obd) _obd.Invalidate();
        _line = LineState.Obd;
    }

    private static bool Busy(Ds2Frame f) => f.Data.Length > 0 && f.Data[0] == Ds2Frame.StatusBusy;

    private static IEnumerable<Fault> ObdFaults(EcuDefinition ecu, IEnumerable<string> codes) =>
        codes.Select(c => new Fault { EcuId = ecu.Id, Code = c, Source = FaultSource.Obd2, State = FaultState.Stored });

    /// <summary>
    /// BMW's KWP2000 identification ($1A 80) on D-CAN cars, as confirmed on a real E90's modules:
    /// bytes 0-5 the part number as packed digits (00 00 07 56 16 84 = 7561684), then the hardware, coding,
    /// diagnostic and variant indexes, two characters, the production date as packed digits (20 06 04 18 =
    /// 2006-04-18) and the supplier number. Anything that doesn't fit falls back to <see cref="ParseIdent"/>.
    /// </summary>
    internal static EcuIdentity ParseKwpIdent(byte[] data)
    {
        if (data.Length < 17) return ParseIdent(data);
        var digits = Convert.ToHexString(data, 0, 6);
        if (!digits.All(char.IsAsciiDigit)) return ParseIdent(data);
        var part = digits.TrimStart('0');
        if (part.Length is < 6 or > 8) return ParseIdent(data);

        string? date = null;
        var d = Convert.ToHexString(data, 12, 4);
        if (d.All(char.IsAsciiDigit) && int.Parse(d[..4]) is >= 1990 and <= 2035 && int.Parse(d[4..6]) is >= 1 and <= 12 && int.Parse(d[6..8]) is >= 1 and <= 31)
            date = $"{d[..4]}-{d[4..6]}-{d[6..8]}";
        var basic = ParseIdent(data);
        var raw = new Dictionary<string, string>(basic.Raw)
        {
            // Two bytes: 06F0 is a CCC, 0900 the plain radio at the same address. All 14 modules of a 2004 E60 520i matched
            // the version EDIABAS named this way (issue #53).
            ["variantIndex"] = (data[8] << 8 | data[9]).ToString("X2"),
        };
        return new EcuIdentity
        {
            PartNumber = part,
            HardwareVersion = data[6].ToString("X2"),
            CodingIndex = data[7].ToString("X2"),
            DiagnosticIndex = data[8].ToString("X2"),
            ProductionDate = date,
            Supplier = data[16].ToString("X2"),
            Raw = raw,
        };
    }

    /// <summary>
    /// A DS2 module's ident. Engine and gearbox computers give their part number as text; most other E46-era modules
    /// give it as packed digits in the first four bytes, a flag digit and then the seven digits (the airbag module in
    /// issue #40 answers 86 90 54 91 for part 6905491, the part number DS2PlusPlus lists for the MRS3).
    /// </summary>
    internal static EcuIdentity ParseDs2Ident(byte[] data)
    {
        var identity = ParseIdent(data);
        if (identity.PartNumber is not null || data.Length < 4) return identity;
        var digits = Convert.ToHexString(data, 0, 4)[1..];
        return digits.All(char.IsAsciiDigit) ? identity with { PartNumber = digits } : identity;
    }

    /// <summary>
    /// Ident layouts differ per ECU, so keep everything raw and pull out the obvious bits:
    /// the BMW part number is the first run of 7 digits.
    /// </summary>
    internal static EcuIdentity ParseIdent(byte[] data)
    {
        var ascii = new string(data.Select(b => b is >= 0x20 and < 0x7F ? (char)b : '.').ToArray());
        string? part = null;
        for (var i = 0; i + 7 <= ascii.Length; i++)
        {
            var run = ascii.Substring(i, 7);
            if (run.All(char.IsDigit)) { part = run; break; }
        }
        return new EcuIdentity
        {
            PartNumber = part,
            Raw = new Dictionary<string, string>
            {
                ["hex"] = Convert.ToHexString(data),
                ["text"] = ascii,
            },
        };
    }

    private async Task<T> OnBus<T>(Func<T> work, CancellationToken ct)
    {
        await _bus.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(work, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException || e is InvalidOperationException or TimeoutException && !TransportOpen())
        {
            // The cable is gone. Release the port so a reconnect can open it again, and tell the session once, so every
            // page stops instead of each one finding out by itself.
            _line = LineState.Closed;
            try { _transport.Close(); } catch (Exception) { /* already gone */ }
            var message = CoreText.F($"The cable stopped responding ({e.Message}). It may have been unplugged: check the plug at both ends, then connect again.");
            if (Interlocked.Exchange(ref _lostReported, 1) == 0 && ConnectionLost is { } lost) _ = Task.Run(() => lost(message));
            throw new DiagnosticException(message, e);
        }
        catch (TimeoutException e)
        {
            _line = LineState.Closed;
            throw new DiagnosticException(CoreText.F($"Cable error: {e.Message}. Is the cable still plugged in?"), e);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or FormatException or OverflowException or KeyNotFoundException or InvalidOperationException)
        {
            // The last line of defence against a damaged or unexpected answer: a clear message, never a crash.
            _line = LineState.Closed;
            throw new DiagnosticException(CoreText.F($"Klemme15 couldn't read the module's answer: it was damaged or in a layout it doesn't know ({e.GetType().Name}). Try again; the traffic log (Log page) has the bytes."), e);
        }
        finally
        {
            _bus.Release();
        }
    }

    private Task OnBus(Func<bool> work, CancellationToken ct) => OnBus<bool>(work, ct);

    private bool TransportOpen()
    {
        try { return _transport.IsOpen; } catch (Exception) { return false; }
    }
}
