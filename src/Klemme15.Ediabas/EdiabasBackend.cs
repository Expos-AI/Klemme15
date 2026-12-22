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

using System.Globalization;
using EdiabasLib;
using Klemme15.Core;

namespace Klemme15.Ediabas;

public sealed record EdiabasOptions
{
    /// <summary>Folder holding the user's own SGBD files (*.prg, *.grp), e.g. C:\EDIABAS\Ecu.</summary>
    public required string EcuPath { get; init; }

    /// <summary>Cable port, e.g. "COM3".</summary>
    public required string ComPort { get; init; }

    /// <summary>The port is an ELM327 OBD adapter (Bluetooth or USB) rather than a K+DCAN cable. D-CAN cars only.</summary>
    public bool Elm327 { get; init; }

    /// <summary>
    /// Asks the car, before EdiabasLib takes the cable, which module addresses are fitted (one broadcast, a second
    /// or two). The quick test then asks only those modules: a module that isn't there costs EDIABAS about four
    /// seconds of waiting, and a car has thirty of them. Null, or a failed probe, means every module is asked.
    /// </summary>
    public Func<CancellationToken, Task<IReadOnlySet<byte>?>>? PresenceProbe { get; init; }

    /// <summary>SGBDs to ask for the VIN (usually the engine's), tried in order.</summary>
    public IReadOnlyList<string> VinSgbds { get; init; } = [];

    /// <summary>User-chosen live values, Source = "ediabas:SGBD/JOB/RESULT" or "ediabas:SGBD/JOB/RESULT/ARGS".</summary>
    public IReadOnlyList<LiveParameter> LiveFavorites { get; init; } = [];

    public TrafficLog? Log { get; init; }

    /// <summary>Records every telegram and its answer to a session recording (.k15log). Disposed with the backend.</summary>
    public Klemme15.Protocols.Recording.K15LogRecorder? Recorder { get; init; }

    /// <summary>Plays a recording made in EDIABAS mode back instead of using the cable.</summary>
    public Klemme15.Protocols.Recording.K15Log? Replay { get; init; }
}

/// <summary>
/// Runs jobs from the user's own BMW SGBD files through EdiabasLib. Gives the deepest coverage
/// (every module, BMW fault texts, all status jobs) but needs those files. Runs on Windows, macOS and Linux.
/// </summary>
public sealed class EdiabasBackend(EdiabasOptions options) : IDiagnosticBackend, IJobRunner, IModuleReadings, IMeasurementReader, ICheckControlReader, IRequestCapture
{
    private readonly List<RequestCapture> _captures = [];
    private Elm327Adapter? _elm;
    private MacSerialAdapter? _mac;

    /// <summary>Records every telegram BMW's jobs send, and the answers, until the capture is disposed.</summary>
    public RequestCapture StartCapture()
    {
        var capture = new RequestCapture(c => { lock (_captures) _captures.Remove(c); });
        lock (_captures) _captures.Add(capture);
        return capture;
    }

    private void Seen(byte[] sent, byte[]? received)
    {
        if (options.Recorder is { } recorder)
        {
            recorder.Add(Klemme15.Protocols.Recording.LogKind.Tx, sent);
            recorder.Add(Klemme15.Protocols.Recording.LogKind.Rx, received ?? []);
        }
        RequestCapture[] active;
        lock (_captures)
        {
            if (_captures.Count == 0) return;
            active = [.. _captures];
        }
        foreach (var c in active) c.Add(sent, received);
    }

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, string> _resolved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _variants = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<ModuleReading>> _readingCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> _resultComments = new(StringComparer.OrdinalIgnoreCase);
    private EdiabasNet? _ediabas;
    private CancellationToken _jobToken;

    /// <summary>Group file name -> the file that answered for that module (its exact variant when known).</summary>
    private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Files whose module didn't answer, and when. A job against one of them within <see cref="SilentFor"/> fails at
    /// once instead of waiting six seconds on the bus again: after a failed identification every later job on that
    /// file (job lists, voltage reads) would otherwise wait just as long.
    /// </summary>
    private readonly Dictionary<string, DateTime> _silent = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan SilentFor = TimeSpan.FromSeconds(45);

    /// <summary>This car answered through a named group (D_MOTOR) after its address group (D_0012) stayed silent.</summary>
    private bool _namedFirst;

    /// <summary>"D_0012": a group file named after the module's address, as used on cars with D-CAN.</summary>
    private static bool IsAddressGroup(string sgbd) =>
        sgbd.Length == 6 && sgbd.StartsWith("D_00", StringComparison.OrdinalIgnoreCase) && sgbd.Skip(4).All(Uri.IsHexDigit);

    // EdiabasLib reads BMW's files in the Windows-1252 code page. Modern .NET doesn't include that code page until it
    // is registered, and without it EdiabasLib fails the moment it is first used ("The type initializer for
    // 'EdiabasLib.EdiabasNet' threw an exception"). This runs once, before the first EdiabasNet is created.
    static EdiabasBackend() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    public string Name => $"EDIABAS ({(options.Elm327 ? "ELM327 on " : "")}{options.ComPort}, {options.EcuPath})";

    public BackendCapabilities Capabilities =>
        BackendCapabilities.Identify | BackendCapabilities.ReadFaults | BackendCapabilities.ClearFaults |
        BackendCapabilities.LiveData | BackendCapabilities.ReadVin | BackendCapabilities.Jobs;

    public bool? IgnitionOn => null;

    /// <summary>The module addresses the car says are fitted, when the probe found a believable number of them.</summary>
    private IReadOnlySet<byte>? _present;

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        _present = null;
        if (options.PresenceProbe is { } probe && Directory.Exists(options.EcuPath))
        {
            try
            {
                var found = await probe(ct).ConfigureAwait(false);
                // Fewer than four answers isn't a believable car: don't let a weak probe hide modules.
                if (found is { Count: >= 4 })
                {
                    _present = found;
                    options.Log?.Note($"{found.Count} modules answered the broadcast ({string.Join(" ", found.Order().Select(a => a.ToString("X2")))}); EDIABAS will ask only those");
                }
                else options.Log?.Note("The broadcast didn't show which modules are fitted; EDIABAS will ask every module");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                options.Log?.Note($"Couldn't check which modules are fitted ({e.Message}); EDIABAS will ask every module");
            }
            // Give the operating system a moment to release the port before EdiabasLib opens it.
            await Task.Delay(250, ct).ConfigureAwait(false);
        }
        await ConnectEdiabasAsync(ct).ConfigureAwait(false);
    }

    private Task ConnectEdiabasAsync(CancellationToken ct) => Locked(() =>
    {
        if (!Directory.Exists(options.EcuPath))
            throw new DiagnosticException(CoreText.F($"SGBD folder not found: {options.EcuPath}"));
        if (!Directory.EnumerateFiles(options.EcuPath, "*.prg").Any())
            throw new DiagnosticException(CoreText.F($"No .prg files in {options.EcuPath}. Point Klemme15 at the Ecu folder of your own EDIABAS install."));

        _ediabas?.Dispose();
        _silent.Clear();
        _namedFirst = false;
        lock (_aliases) _aliases.Clear();
        EdiabasNet ediabas;
        try { ediabas = new EdiabasNet(); }
        catch (TypeInitializationException e)
        {
            // Say what actually went wrong inside EdiabasLib, not just that something did.
            var cause = e.InnerException ?? e;
            throw new DiagnosticException(CoreText.F($"EDIABAS mode couldn't start ({cause.GetType().Name}: {cause.Message}). Please report this with the Log page's contents; Klemme15 still works without EDIABAS mode."), e);
        }
        if (options.Replay is { } replay)
        {
            // Playback: every telegram is answered from the recording, nothing goes to a cable.
            ediabas.EdInterfaceClass = new ReplayInterface(replay);
            ediabas.SetConfigProperty("EcuPath", options.EcuPath);
            ediabas.AbortJobFunc = () => _jobToken.IsCancellationRequested;
            _ediabas = ediabas;
            options.Log?.Note($"EDIABAS playing back a recording, SGBDs from {options.EcuPath}");
            return true;
        }
        var iface = new CapturingInterface(Seen);
        ediabas.EdInterfaceClass = iface;
        iface.ComPort = options.ComPort;
        _elm?.Dispose();
        _elm = null;
        if (options.Elm327)
        {
            _elm = new Elm327Adapter(ediabas, options.ComPort, Elm327Adapter.DefaultBaudRate);
            _elm.Hook(iface);
        }
        _mac?.Dispose();
        _mac = null;
        if (MacSerialAdapter.Needed(options.Elm327))
        {
            // macOS refuses 10,400 baud through SerialPort, which EdiabasLib uses on its own (issue #40).
            _mac = new MacSerialAdapter(ediabas, options.ComPort);
            _mac.Hook(iface);
        }
        ediabas.SetConfigProperty("EcuPath", options.EcuPath);
        ediabas.AbortJobFunc = () => _jobToken.IsCancellationRequested;
        _ediabas = ediabas;
        options.Log?.Note($"EDIABAS ready on {options.ComPort}, SGBDs from {options.EcuPath}");
        return true;
    }, ct);

    public async Task<string?> ReadVinAsync(CancellationToken ct = default)
    {
        foreach (var sgbd in options.VinSgbds.Where(SgbdExists))
        {
            try
            {
                var sets = await RunJobAsync(sgbd, "AIF_LESEN", "", ct);
                var vin = sets.SelectMany(s => s).FirstOrDefault(kv => kv.Key == "AIF_FG_NR").Value;
                if (!string.IsNullOrWhiteSpace(vin)) return vin.Trim();
            }
            catch (DiagnosticException) { /* try next */ }
        }
        return null;
    }

    /// <summary>The start of the message for a module whose BMW file isn't in the user's folder (the quick test counts these).</summary>
    public static string NoFileMessage => CableCheck.EdiabasNoFile;

    public async Task<EcuIdentity?> IdentifyAsync(EcuDefinition ecu, CancellationToken ct = default)
    {
        var identity = await IdentifyOnceAsync(ecu, ct).ConfigureAwait(false);
        // The engine must answer: every car has one. When it doesn't while a shortcut is in use (the broadcast's list,
        // or asking named groups only), the shortcut may be wrong for this car: drop them and ask once more.
        if (identity is null && ecu.IsEngine && (_present is not null || _namedFirst))
        {
            options.Log?.Note("The engine didn't answer; asking again without the shortcuts (every module, every group file)");
            _present = null;
            _namedFirst = false;
            _silent.Clear();
            identity = await IdentifyOnceAsync(ecu, ct).ConfigureAwait(false);
        }
        return identity;
    }

    private async Task<EcuIdentity?> IdentifyOnceAsync(EcuDefinition ecu, CancellationToken ct)
    {
        // The car already said this address isn't fitted. The engine is always asked: everything else depends on it.
        if (_present is { } present && !present.Contains(ecu.Address) && !ecu.IsEngine) return null;
        var candidates = ecu.Sgbd.Where(SgbdExists).ToList();
        if (candidates.Count == 0 && SgbdExists($"D_{ecu.Address:X4}"))
            candidates.Add($"D_{ecu.Address:X4}");   // EDIABAS convention for E6x/E9x group files
        // Without a file EDIABAS can't ask the module at all. For the engine, and for modules whose named group file
        // every complete BMW install has, say so instead of reporting a module that "didn't answer". Modules listed
        // only by address may simply not exist on this car's software, so they stay a quiet "no answer".
        if (candidates.Count == 0 && !ecu.IsEngine && !ecu.Sgbd.Any(n => !IsAddressGroup(n))) return null;
        if (candidates.Count == 0)
        {
            var looked = string.Join(", ", ecu.Sgbd.Append($"D_{ecu.Address:X4}").Distinct());
            options.Log?.Note($"{ecu.Name}: no BMW file for it in {options.EcuPath} (looked for {looked})");
            throw new DiagnosticException(NoFileMessage + CoreText.F($" (looked for {looked}). Copy the complete Ecu folder from your BMW software, or switch EDIABAS mode off for the quick test."));
        }
        // Once this car has shown it answers through the named groups and not the address ones, ask only the named
        // group for every other module: waiting out a silent address group first costs seconds per module.
        if (_namedFirst && candidates.Any(c => !IsAddressGroup(c))) candidates = candidates.Where(c => !IsAddressGroup(c)).ToList();
        var addressGroupSilent = false;
        foreach (var sgbd in candidates)
        {
            try
            {
                var sets = await RunJobAsync(sgbd, "IDENT", "", ct);
                _resolved[ecu.Id] = sgbd;
                if (addressGroupSilent && !IsAddressGroup(sgbd)) _namedFirst = true;
                var all = Merge(sets);
                // Run later jobs against the exact variant file, so EDIABAS doesn't re-identify every time.
                if (Get(all, "VARIANTE") is { } variant && SgbdExists(variant)) _variants[ecu.Id] = variant;
                // Whatever group name a caller uses for this module from now on means the file that answered.
                lock (_aliases)
                    foreach (var name in candidates.Append($"D_{ecu.Address:X4}"))
                        _aliases[name] = _variants.TryGetValue(ecu.Id, out var exact) ? exact : sgbd;
                return new EcuIdentity
                {
                    Variant = Get(all, "VARIANTE"),
                    PartNumber = Get(all, "ID_BMW_NR"),
                    HardwareVersion = Get(all, "ID_HW_NR"),
                    SoftwareVersion = Get(all, "ID_SW_NR", "ID_SW_NR_MCV", "ID_SW_NR_FSV"),
                    CodingIndex = Get(all, "ID_COD_INDEX"),
                    DiagnosticIndex = Get(all, "ID_DIAG_INDEX"),
                    Supplier = Get(all, "ID_LIEF_TEXT", "ID_LIEF_NR"),
                    ProductionDate = Get(all, "ID_DATUM"),
                    Raw = all,
                };
            }
            catch (DiagnosticException e)
            {
                if (IsAddressGroup(sgbd) && IsNoResponse(e.Message)) addressGroupSilent = true;
                // No answer through this group file, or the wrong file for this car: try the next one. A 2006 E90
                // answered through the named groups (D_MOTOR, D_LDM) while its address groups (D_0012) stayed silent.
            }
        }
        return null;
    }

    /// <summary>
    /// Reads fault memory the way ISTA does on E-series cars: FS_LESEN for the list, FS_LESEN_DETAIL for each
    /// fault's details (mileage, frequency, environment conditions), then the info memory with IS_LESEN.
    /// Texts come from the car's own SGBD, matched to the module variant that answered.
    /// </summary>
    public Task<IReadOnlyList<Fault>> ReadFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
        Locked<IReadOnlyList<Fault>>(() =>
        {
            var sgbd = SgbdFor(ecu);
            var faults = new List<Fault>();
            faults.AddRange(ReadMemory(ecu, sgbd, "FS_LESEN", "FS_LESEN_DETAIL", isInfo: false, ct));
            try
            {
                if (JobExists("IS_LESEN"))
                    faults.AddRange(ReadMemory(ecu, sgbd, "IS_LESEN", "IS_LESEN_DETAIL", isInfo: true, ct));
            }
            catch (DiagnosticException) { /* info memory is a bonus */ }
            foreach (var shadowJob in new[] { "FS_LESEN_SHADOW", "FS_SHADOW_LESEN" })
            {
                try
                {
                    if (!JobExists(shadowJob)) continue;
                    faults.AddRange(ReadMemory(ecu, sgbd, shadowJob, "", isInfo: true, ct, shadow: true));
                    break;
                }
                catch (DiagnosticException) { /* shadow memory is a bonus */ }
            }
            return Collapse(faults);
        }, ct);

    /// <summary>
    /// Some modules list the same background entry many times over (a cruise control module reported one overvoltage
    /// entry ten times, identical down to the mileage). Identical info and shadow entries are shown once, with a count.
    /// Real faults are never merged.
    /// </summary>
    internal static IReadOnlyList<Fault> Collapse(IReadOnlyList<Fault> faults)
    {
        var result = new List<Fault>();
        foreach (var group in faults.GroupBy(f => !f.IsInfo && !f.IsShadow ? Guid.NewGuid().ToString()
                     : $"{f.IsShadow}|{f.Code}|{string.Join(";", f.Details.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))}"))
        {
            var first = group.First();
            var count = group.Count();
            result.Add(count == 1 ? first : first with { Details = new Dictionary<string, string>(first.Details) { [CoreText.Key("Identical entries")] = count.ToString(CultureInfo.InvariantCulture) } });
        }
        return result;
    }

    private const int MaxDetailReads = 25;

    private IEnumerable<Fault> ReadMemory(EcuDefinition ecu, string sgbd, string listJob, string detailJob, bool isInfo, CancellationToken ct, bool shadow = false)
    {
        var sets = RunJobCore(sgbd, listJob, "", ct);
        var variant = sets.SelectMany(x => x).FirstOrDefault(kv => kv.Key == "VARIANTE").Value ?? sgbd;
        var withDetail = detailJob.Length > 0 && JobExists(detailJob);
        var detailsRead = 0;
        foreach (var set in sets.Where(x => x.ContainsKey("F_ORT_NR")))
        {
            ct.ThrowIfCancellationRequested();
            var hasNumber = long.TryParse(set["F_ORT_NR"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number);
            var code = hasNumber ? number.ToString("X4", CultureInfo.InvariantCulture) : set["F_ORT_NR"];

            var all = new Dictionary<string, string>(set.ToDictionary(kv => kv.Key, kv => kv.Value), StringComparer.OrdinalIgnoreCase);
            if (withDetail && hasNumber && detailsRead < MaxDetailReads)
            {
                try
                {
                    foreach (var kv in Merge(RunJobCore(sgbd, detailJob, $"0x{number:X}", ct))) all[kv.Key] = kv.Value;
                    detailsRead++;
                }
                catch (DiagnosticException) { /* details are optional */ }
            }

            yield return new Fault
            {
                EcuId = ecu.Id,
                Code = code,
                Source = FaultSource.Bmw,
                State = isInfo ? FaultState.Stored : StateFrom(all.GetValueOrDefault("F_VORHANDEN_TEXT")),
                IsInfo = isInfo,
                IsShadow = shadow,
                Description = all.TryGetValue("F_ORT_TEXT", out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null,
                Confidence = "official",
                Sources = [$"Your SGBD file for this module ({variant})"],
                Details = DetailsFrom(all),
            };
        }
    }

    private static FaultState StateFrom(string? present)
    {
        if (string.IsNullOrWhiteSpace(present)) return FaultState.Unknown;
        var p = present.ToLowerInvariant();
        if (p.Contains("nicht") || p.Contains("not ")) return FaultState.Stored;
        if (p.Contains("sporad") || p.Contains("intermit")) return FaultState.Intermittent;
        return FaultState.Present;
    }

    /// <summary>The fault details ISTA shows: mileage, frequency, fault type and environment conditions.</summary>
    private static Dictionary<string, string> DetailsFrom(Dictionary<string, string> r)
    {
        var d = new Dictionary<string, string>();
        static bool Useful(string? v) => !string.IsNullOrWhiteSpace(v) && v.Trim() is not "--" and not "-" and not "0xFFFF" and not "-1";   // -1: the module doesn't keep this figure
        void Add(string label, string? value, string? unit = null)
        {
            if (Useful(value)) d[label] = unit is null ? value!.Trim() : $"{value!.Trim()} {unit}";
        }

        Add(CoreText.Key("Mileage"), r.GetValueOrDefault("F_UW_KM"), "km");
        Add(CoreText.Key("Occurrences"), r.GetValueOrDefault("F_HFK"));
        Add(CoreText.Key("Logged"), r.GetValueOrDefault("F_LZ"));
        Add(CoreText.Key("Status"), r.GetValueOrDefault("F_VORHANDEN_TEXT"));
        Add(CoreText.Key("Warning lamp"), r.GetValueOrDefault("F_WARNUNG_TEXT"));
        Add(CoreText.Key("OBD code"), r.GetValueOrDefault("F_PCODE_STRING") ?? r.GetValueOrDefault("F_SAE_CODE_STRING"));

        var types = new List<string>();
        var typeCount = int.TryParse(r.GetValueOrDefault("F_ART_ANZ"), out var tc) ? tc : 6;
        for (var i = 1; i <= Math.Min(typeCount, 9); i++)
            if (r.GetValueOrDefault($"F_ART{i}_TEXT") is { } t && Useful(t)) types.Add(t.Trim());
        if (types.Count > 0) d[CoreText.Key("Fault type")] = string.Join("; ", types.Distinct());

        var envCount = int.TryParse(r.GetValueOrDefault("F_UW_ANZ"), out var ec) ? ec : 0;
        for (var i = 1; i <= Math.Min(envCount, 12); i++)
        {
            var name = r.GetValueOrDefault($"F_UW{i}_TEXT");
            var value = r.GetValueOrDefault($"F_UW{i}_WERT");
            if (!Useful(name) || !Useful(value)) continue;
            var unit = r.GetValueOrDefault($"F_UW{i}_EINH");
            d[name!.Trim()] = Useful(unit) && unit!.Trim() != "1" ? $"{value!.Trim()} {unit.Trim()}" : value!.Trim();
        }
        return d;
    }

    /// <summary>
    /// The cluster's Check Control list with BMW's own jobs: STATUS_CHECKCONTROL_LESEN (active IDs, 2 bytes each in
    /// STAT_CC_NUMMERN) and, where the cluster has it, STATUS_CHECKCONTROL_HISTORY (STAT_CC_ID per entry, with mileage).
    /// </summary>
    public Task<CheckControlReading?> ReadCheckControlAsync(EcuDefinition cluster, CancellationToken ct = default) =>
        Locked<CheckControlReading?>(() =>
        {
            var sgbd = SgbdFor(cluster);
            try { _ediabas?.ResolveSgbdFile(sgbd); }
            catch (Exception) { return null; }
            if (!JobExists("STATUS_CHECKCONTROL_LESEN"))
            {
                options.Log?.Note($"{sgbd} has no STATUS_CHECKCONTROL_LESEN job in these BMW files, so the dash messages can't be read in EDIABAS mode");
                return null;
            }

            var sets = RunJobCore(sgbd, "STATUS_CHECKCONTROL_LESEN", "", ct);
            var all = Merge(sets);
            var count = CheckControlParser.ParseInt(all.GetValueOrDefault("STAT_CC_ID_ANZAHL") ?? all.GetValueOrDefault("STAT_ANZAHL"));
            var active = CheckControlParser.ParseEdiabasList(all.GetValueOrDefault("STAT_CC_NUMMERN"), count);

            var history = new List<CheckControlHistoryEntry>();
            try
            {
                if (JobExists("STATUS_CHECKCONTROL_HISTORY"))
                    foreach (var set in RunJobCore(sgbd, "STATUS_CHECKCONTROL_HISTORY", "", ct))
                        if (CheckControlParser.ParseInt(set.GetValueOrDefault("STAT_CC_ID")) is { } id && !CheckControlParser.IsPlaceholder(id))
                            history.Add(new CheckControlHistoryEntry(id,
                                long.TryParse(set.GetValueOrDefault("STAT_GWSZ_STAND_WERT"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var km) ? km : null));
            }
            catch (DiagnosticException) { /* history is a bonus */ }
            return new CheckControlReading(active, history, all.GetValueOrDefault("_TEL_ANTWORT"));
        }, ct);

    /// <summary>Clears the fault memory (FS_LOESCHEN) and, where the module has one, the Shadow / Info memory (IS_LOESCHEN), as ISTA does.</summary>
    public Task ClearFaultsAsync(EcuDefinition ecu, CancellationToken ct = default) =>
        Locked(() =>
        {
            var sgbd = SgbdFor(ecu);
            RunJobCore(sgbd, "FS_LOESCHEN", "", ct);
            try { if (JobExists("IS_LOESCHEN")) RunJobCore(sgbd, "IS_LOESCHEN", "", ct); }
            catch (DiagnosticException e) { throw new BackgroundNotClearedException(CoreText.F($"{e.Message}. Its fault memory was cleared."), e); }
            return true;
        }, ct);

    public IReadOnlyList<LiveParameter> GetLiveParameters(EcuDefinition ecu)
    {
        var names = new HashSet<string>(ecu.Sgbd, StringComparer.OrdinalIgnoreCase);
        if (_resolved.TryGetValue(ecu.Id, out var r)) names.Add(r);
        if (_variants.TryGetValue(ecu.Id, out var v)) names.Add(v);
        return options.LiveFavorites.Where(p => Parse(p) is { } loc && names.Contains(loc.Sgbd)).ToList();
    }

    public async Task<IReadOnlyList<LiveValue>> ReadLiveAsync(EcuDefinition ecu, IReadOnlyList<LiveParameter> parameters, CancellationToken ct = default)
    {
        var values = new List<LiveValue>();
        // Group by job so each job runs once even if several results are shown.
        foreach (var group in parameters.Select(p => (p, loc: Parse(p))).Where(x => x.loc is not null).GroupBy(x => (x.loc!.Value.Sgbd, x.loc.Value.Job, x.loc.Value.Args)))
        {
            Dictionary<string, string> results;
            if (!JobPolicy.CanRepeat(group.Key.Job))
            {
                values.AddRange(group.Select(x => new LiveValue(x.p, null, CoreText.T("this job does more than read, so it isn't run as a live value"), DateTimeOffset.Now)));
                continue;
            }
            try { results = Merge(await RunJobAsync(group.Key.Sgbd, group.Key.Job, group.Key.Args, ct)); }
            catch (DiagnosticException e)
            {
                values.AddRange(group.Select(x => new LiveValue(x.p, null, e.Message, DateTimeOffset.Now)));
                continue;
            }
            foreach (var (p, loc) in group)
            {
                results.TryGetValue(loc!.Value.Result, out var text);
                double? number = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
                values.Add(new LiveValue(p, number, text ?? CoreText.T("no result"), DateTimeOffset.Now));
            }
        }
        return values;
    }

    // ------------------------------------------------------------------ IMeasurementReader

    private readonly Dictionary<string, Dictionary<string, string>> _measurementArgs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads BMW measurement values by result name with the module's STATUS_MESSWERTBLOCK_LESEN job. The argument for
    /// each value comes from the MESSWERTETAB table in the user's own file for this module version.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, double>> ReadMeasurementsAsync(EcuDefinition ecu, IReadOnlyList<string> resultNames, CancellationToken ct = default)
    {
        var sgbd = ReadingSgbd(ecu);
        Dictionary<string, string>? args;
        lock (_measurementArgs) _measurementArgs.TryGetValue(sgbd, out args);
        if (args is null)
        {
            args = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var row in await RunJobAsync(sgbd, "_TABLE", "MESSWERTETAB", ct))
                {
                    var arg = row.FirstOrDefault(kv => kv.Key.Equals("ARG", StringComparison.OrdinalIgnoreCase)).Value;
                    var result = row.FirstOrDefault(kv => kv.Key.Equals("RESULTNAME", StringComparison.OrdinalIgnoreCase)).Value;
                    if (!string.IsNullOrWhiteSpace(arg) && arg != "-" && !string.IsNullOrWhiteSpace(result)) args.TryAdd(result.Trim(), arg.Trim());
                }
            }
            catch (DiagnosticException) { /* no measurement table in this file */ }
            lock (_measurementArgs) _measurementArgs[sgbd] = args;
        }

        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var wanted = resultNames.Where(args.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (wanted.Count == 0) return values;
        var sets = await RunJobAsync(sgbd, "STATUS_MESSWERTBLOCK_LESEN", "JA;" + string.Join(';', wanted.Select(w => args[w])), ct);
        foreach (var (k, v) in sets.SelectMany(x => x))
            if (wanted.Contains(k, StringComparer.OrdinalIgnoreCase) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                values[k] = d;
        return values;
    }

    // ------------------------------------------------------------------ IModuleReadings

    public string? VariantOf(EcuDefinition ecu) =>
        _variants.TryGetValue(ecu.Id, out var v) ? v.ToUpperInvariant() : null;

    private string ReadingSgbd(EcuDefinition ecu) => _variants.TryGetValue(ecu.Id, out var v) ? v : SgbdFor(ecu);

    /// <summary>Every STATUS_ job of the module's variant that runs without arguments, with BMW's description.</summary>
    public async Task<IReadOnlyList<ModuleReading>> ListReadingsAsync(EcuDefinition ecu, CancellationToken ct = default)
    {
        var sgbd = ReadingSgbd(ecu);
        lock (_readingCache)
            if (_readingCache.TryGetValue(sgbd, out var cached)) return cached;

        var list = new List<ModuleReading>();
        foreach (var job in await ListJobsAsync(sgbd, ct))
        {
            if (!job.StartsWith("STATUS_", StringComparison.OrdinalIgnoreCase)) continue;
            // The virtual jobs below only read the SGBD file; nothing is sent to the car.
            var args = await RunJobAsync(sgbd, "_ARGUMENTS", job, ct);
            if (args.Any(set => set.ContainsKey("ARG"))) continue;
            var comments = await RunJobAsync(sgbd, "_JOBCOMMENTS", job, ct);
            var comment = comments.SelectMany(set => set).Where(kv => kv.Key.StartsWith("JOBCOMMENT", StringComparison.OrdinalIgnoreCase))
                .OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
            list.Add(new ModuleReading(job, comment));
        }
        lock (_readingCache) _readingCache[sgbd] = list;
        return list;
    }

    /// <summary>Runs one reading job and returns its values, pairing each STAT_x_WERT with its STAT_x_EINH unit.</summary>
    public async Task<IReadOnlyList<ReadingValue>> ReadAsync(EcuDefinition ecu, string job, CancellationToken ct = default)
    {
        var sgbd = ReadingSgbd(ecu);
        var comments = await ResultCommentsAsync(sgbd, job, ct);
        var sets = await RunJobAsync(sgbd, job, "", ct);
        var values = new List<ReadingValue>();
        foreach (var set in sets)
        {
            foreach (var (name, text) in set)
            {
                if (IsSystemResult(name) || ResultParts.Match(name) is { Success: true } e && e.Groups[2].Value.Equals("EINH", StringComparison.OrdinalIgnoreCase)) continue;
                // STAT_x_WERT, STAT_x_WERT1 ... pair with STAT_x_EINH1 or the shared STAT_x_EINH.
                var m = ResultParts.Match(name);
                var stem = m.Success ? m.Groups[1].Value : name;
                var index = m.Success ? m.Groups[3].Value : "";
                var unit = set.GetValueOrDefault(stem + "_EINH" + index) ?? set.GetValueOrDefault(stem + "_EINH");
                // A _TEXT result next to a _WERT one only describes it in words; keep it when it's the only one.
                if (m.Success && m.Groups[2].Value.Equals("TEXT", StringComparison.OrdinalIgnoreCase) && set.ContainsKey(stem + "_WERT" + index)) continue;
                double? number = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
                values.Add(new ReadingValue(name, text, number, string.IsNullOrWhiteSpace(unit) ? null : unit.Trim(), comments.GetValueOrDefault(name)));
            }
        }
        return values;
    }

    public string PinSource(EcuDefinition ecu, string job, string result) => $"ediabas:{ReadingSgbd(ecu)}/{job}/{result}";

    private async Task<Dictionary<string, string>> ResultCommentsAsync(string sgbd, string job, CancellationToken ct)
    {
        var key = sgbd + "/" + job;
        lock (_resultComments)
            if (_resultComments.TryGetValue(key, out var cached)) return cached;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var set in await RunJobAsync(sgbd, "_RESULTS", job, ct))
            {
                if (!set.TryGetValue("RESULT", out var result)) continue;
                var comment = set.Where(kv => kv.Key.StartsWith("RESULTCOMMENT", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                if (comment is not null) map[result] = comment;
            }
        }
        catch (DiagnosticException) { }   // comments are a nicety; readings work without them
        lock (_resultComments) _resultComments[key] = map;
        return map;
    }

    private static readonly System.Text.RegularExpressions.Regex ResultParts =
        new(@"^(.*)_(WERT|TEXT|EINH)(\d*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static bool IsSystemResult(string name) =>
        name.Equals("JOB_STATUS", StringComparison.OrdinalIgnoreCase) || name.Equals("VARIANTE", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("_", StringComparison.Ordinal) || name.Equals("SAETZE", StringComparison.OrdinalIgnoreCase)
        || name.Equals("JOBNAME", StringComparison.OrdinalIgnoreCase) || name.Equals("OBJECT", StringComparison.OrdinalIgnoreCase)
        || name.Equals("UBATTCURRENT", StringComparison.OrdinalIgnoreCase) || name.Equals("IGNITIONCURRENT", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("ID_SGBD", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ IJobRunner

    public async Task<IReadOnlyList<string>> ListJobsAsync(string sgbd, CancellationToken ct = default)
    {
        var sets = await RunJobAsync(sgbd, "_JOBS", "", ct);
        return sets.Select(s => s.GetValueOrDefault("JOBNAME")).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> RunJobAsync(string sgbd, string job, string arguments, CancellationToken ct = default) =>
        // Every job goes through here, so the refusals hold for the Expert page, the command line and service functions alike.
        JobPolicy.Refusal(sgbd, job, arguments) is { } refusal
            ? Task.FromException<IReadOnlyList<IReadOnlyDictionary<string, string>>>(new DiagnosticException(refusal))
            : Locked<IReadOnlyList<IReadOnlyDictionary<string, string>>>(() => RunJobCore(sgbd, job, arguments, ct), ct);

    /// <summary>True if the currently resolved SGBD has this job.</summary>
    private bool JobExists(string job)
    {
        try { return _ediabas?.IsJobExisting(job) == true; }
        catch (Exception) { return false; }
    }

    /// <summary>Runs one job. Caller must hold the lock.</summary>
    private IReadOnlyList<IReadOnlyDictionary<string, string>> RunJobCore(string sgbd, string job, string arguments, CancellationToken ct)
    {
            var ediabas = _ediabas ?? throw new DiagnosticException(CoreText.T("Not connected"));
            _jobToken = ct;
            lock (_aliases) if (_aliases.TryGetValue(sgbd, out var answered)) sgbd = answered;
            // Only reads skip a module that was silent a moment ago. A switch-off or a write is always sent: the part may be
            // running even though the answer to switching it on got lost.
            if (job != "IDENT" && JobPolicy.IsRead(job) && _silent.TryGetValue(sgbd, out var since) && DateTime.UtcNow - since < SilentFor)
                throw new DiagnosticException(CoreText.F($"{sgbd} {job}: the module didn't answer a moment ago (EDIABAS_IFH_0009), so Klemme15 didn't ask again."));
            try
            {
                options.Log?.Note($"Job {sgbd} {job} {arguments}".TrimEnd());
                ediabas.ResolveSgbdFile(sgbd);
                // A group file stands for whichever module answered: check again with the file it turned out to be.
                if (JobPolicy.Refusal(ediabas.SgbdFileName ?? sgbd, job, arguments) is { } refusal) throw new DiagnosticException(refusal);
                ediabas.ArgString = arguments ?? "";
                ediabas.ArgBinaryStd = null;
                ediabas.ResultsRequests = "";
                ediabas.ExecuteJob(job);

                // Set 0 holds system results (VARIANTE, JOBNAME, SAETZE); job results follow.
                _silent.Remove(sgbd);
                var sets = ediabas.ResultSets ?? [];
                var converted = sets.Select((set, index) =>
                    (IReadOnlyDictionary<string, string>)set.ToDictionary(kv => kv.Key, kv => Format(kv.Value), StringComparer.OrdinalIgnoreCase)).ToList();

                var status = converted.Skip(1).Select(s => s.GetValueOrDefault("JOB_STATUS")).LastOrDefault(s => s is not null);
                if (status is not null && !status.Equals("OKAY", StringComparison.OrdinalIgnoreCase) && job != "_JOBS")
                    throw new DiagnosticException($"{sgbd} {job}: {status}");

                // Keep VARIANTE from the system set, return the job's own sets.
                var system = converted.Count > 0 ? converted[0] : new Dictionary<string, string>();
                var result = converted.Skip(1).ToList();
                if (system.TryGetValue("VARIANTE", out var variant))
                    result.Insert(0, new Dictionary<string, string> { ["VARIANTE"] = variant });
                return result;
            }
            catch (DiagnosticException) { throw; }
            catch (Exception e)
            {
                ct.ThrowIfCancellationRequested();   // an aborted job is a cancellation, not an error
                var text = EdiabasNet.GetExceptionText(e, false, false);
                options.Log?.Note($"  -> {text}");
                if (IsNoResponse(text)) _silent[sgbd] = DateTime.UtcNow;
                throw new DiagnosticException($"{sgbd} {job}: {text}", e);
            }
    }

    public async ValueTask DisposeAsync()
    {
        // Wait for a running job to finish so it never touches a disposed EdiabasNet.
        _jobToken = new CancellationToken(canceled: true);
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            _ediabas?.Dispose();
            _ediabas = null;
            _elm?.Dispose();
            _elm = null;
            _mac?.Dispose();
            _mac = null;
            options.Recorder?.Dispose();
        }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------ helpers

    private string SgbdFor(EcuDefinition ecu) =>
        _variants.TryGetValue(ecu.Id, out var v) ? v
        : _resolved.TryGetValue(ecu.Id, out var s) ? s
        : ecu.Sgbd.FirstOrDefault(SgbdExists) ?? $"D_{ecu.Address:X4}";

    private bool SgbdExists(string name) =>
        File.Exists(Path.Combine(options.EcuPath, name + ".prg")) || File.Exists(Path.Combine(options.EcuPath, name + ".grp"));

    private static bool IsNoResponse(string message) =>
        message.Contains("IFH-0009", StringComparison.OrdinalIgnoreCase) || message.Contains("IFH_0009", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("NO RESPONSE", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> Merge(IEnumerable<IReadOnlyDictionary<string, string>> sets)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in sets)
            foreach (var kv in set)
                all.TryAdd(kv.Key, kv.Value);
        return all;
    }

    private static string? Get(Dictionary<string, string> d, params string[] keys) =>
        keys.Select(k => d.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private static string Format(EdiabasNet.ResultData data) => data.OpData switch
    {
        null => "",
        string s => s,
        byte[] bytes => Convert.ToHexString(bytes),
        double d => d.ToString("0.###", CultureInfo.InvariantCulture),
        float f => f.ToString("0.###", CultureInfo.InvariantCulture),
        IFormattable n => n.ToString(null, CultureInfo.InvariantCulture),
        var other => other.ToString() ?? "",
    };

    private readonly record struct JobLocator(string Sgbd, string Job, string Result, string Args);

    private static JobLocator? Parse(LiveParameter p)
    {
        if (!p.Source.StartsWith("ediabas:", StringComparison.OrdinalIgnoreCase)) return null;
        var parts = p.Source["ediabas:".Length..].Split('/', 4);
        return parts.Length >= 3 ? new JobLocator(parts[0], parts[1], parts[2], parts.Length == 4 ? parts[3] : "") : null;
    }

    private async Task<T> Locked<T>(Func<T> work, CancellationToken ct)
    {
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try { return await Task.Run(work, ct).ConfigureAwait(false); }
        finally { _lock.Release(); }
    }

    private Task Locked(Func<bool> work, CancellationToken ct) => Locked<bool>(work, ct);
}
