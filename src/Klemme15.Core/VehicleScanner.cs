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

namespace Klemme15.Core;

/// <summary>Scan progress. <paramref name="Current"/> is the module being asked right now, if any.</summary>
public sealed record ScanProgress(int Done, int Total, EcuScanResult? Latest, string Message, EcuDefinition? Current = null);

/// <summary>
/// The "quick test": identify every ECU, then read its fault memory. Absent modules are skipped
/// as soon as they fail to answer the identify request, which is what keeps a full scan fast.
/// </summary>
public sealed class VehicleScanner(IDiagnosticBackend backend, IFaultCodeDatabase? codes = null)
{
    /// <summary>How many times to retry an ECU that answered identify but failed later.</summary>
    public int Retries { get; init; } = 1;

    public async Task<VehicleScanResult> ScanAsync(
        IReadOnlyList<EcuDefinition> ecus,
        string? chassis,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        var started = DateTimeOffset.Now;
        var total = Stopwatch.StartNew();
        var results = new List<EcuScanResult>(ecus.Count);
        var cancelled = false;

        // One broadcast tells us which modules are fitted, so absent ones can be skipped quickly.
        if (backend is IPresenceProbe probe)
        {
            progress?.Report(new ScanProgress(0, ecus.Count, null, "Finding fitted modules"));
            try { await probe.ProbePresentAsync(ct); }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception) { /* fall back to asking every module */ }
        }

        string? vin = null;
        async Task ReadVin(int done)
        {
            if (cancelled || !backend.Capabilities.HasFlag(BackendCapabilities.ReadVin)) return;
            progress?.Report(new ScanProgress(done, ecus.Count, null, "Reading VIN"));
            try { vin = await backend.ReadVinAsync(ct); }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception) { /* VIN is optional */ }
        }
        // On DS2 cars the VIN comes over OBD-II, whose wake-up leaves the engine computer waiting for OBD-II requests, and
        // the engine is the first module asked. So there it comes last (issue #52).
        var vinLast = ecus.Any(e => e.Protocol == BusProtocol.Ds2);
        if (!vinLast) await ReadVin(0);

        foreach (var ecu in cancelled ? Array.Empty<EcuDefinition>() : ecus)
        {
            if (ct.IsCancellationRequested) { cancelled = true; break; }
            progress?.Report(new ScanProgress(results.Count, ecus.Count, null, $"Asking {ecu.Name}", ecu));
            EcuScanResult result;
            try
            {
                result = await ScanEcuAsync(ecu, ct);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                break;
            }
            results.Add(result);
            progress?.Report(new ScanProgress(results.Count, ecus.Count, result, $"{ecu.Name}: {result.Status}"));
        }

        if (vinLast)
        {
            await ReadVin(results.Count);
            // The wake-up may have reached an engine computer that was silent before.
            var silent = results.FindIndex(r => r.Ecu.IsEngine && r.Status == EcuScanStatus.NoResponse);
            if (!cancelled && silent >= 0)
            {
                try
                {
                    results[silent] = await ScanEcuAsync(results[silent].Ecu, ct);
                    progress?.Report(new ScanProgress(results.Count, ecus.Count, results[silent], $"{results[silent].Ecu.Name}: {results[silent].Status}"));
                }
                catch (OperationCanceledException) { cancelled = true; }
            }
        }

        IReadOnlyList<CheckControlMessage> cc = [];
        string? ccNote = null;
        CarStoryResult? story = null;
        if (!cancelled)
        {
            try { (cc, ccNote, story) = await ReadCheckControlAsync(results, progress, ecus.Count, ct); }
            catch (OperationCanceledException) { cancelled = true; }
        }

        return new VehicleScanResult
        {
            CheckControl = cc,
            CheckControlNote = ccNote,
            Story = story,
            Started = started,
            Backend = backend.Name,
            Vin = vin,
            Chassis = chassis,
            IgnitionOn = backend.IgnitionOn,
            Ecus = results,
            Elapsed = total.Elapsed,
            Cancelled = cancelled,
        };
    }

    /// <summary>
    /// Asks the instrument cluster which Check Control messages it shows (the dash warnings that aren't fault codes).
    /// Only when the cluster answered the scan; never fatal.
    /// </summary>
    private async Task<(IReadOnlyList<CheckControlMessage>, string?, CarStoryResult?)> ReadCheckControlAsync(
        IReadOnlyList<EcuScanResult> results, IProgress<ScanProgress>? progress, int total, CancellationToken ct)
    {
        var cluster = results.FirstOrDefault(r => CheckControlDescriber.IsCluster(r.Ecu) && r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults);
        if (cluster is null) return ([], null, null);
        if (backend is not ICheckControlReader reader) return ([], CoreText.T("This connection can't read dash messages (Check Control)."), null);
        progress?.Report(new ScanProgress(results.Count, total, null, "Reading dash messages (Check Control)", cluster.Ecu));
        try
        {
            var reading = await reader.ReadCheckControlAsync(cluster.Ecu, ct);
            if (reading is null) return ([], CoreText.T("The instrument cluster didn't report its dash messages (Check Control)."), null);
            var catalog = codes as ICheckControlCatalog;
            var story = reading.History.Count > 0 ? CarStory.Build(reading.History, catalog) : null;
            return (CheckControlDescriber.Describe(reading, catalog), null, story);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return ([], CoreText.F($"Couldn't read the dash messages (Check Control): {e.Message}"), null); }
    }

    /// <summary>Reads only the Check Control messages (for a refresh without a full scan).</summary>
    public async Task<(IReadOnlyList<CheckControlMessage> Messages, string? Note)> ReadCheckControlAsync(EcuDefinition cluster, CancellationToken ct = default)
    {
        if (backend is not ICheckControlReader reader) return ([], CoreText.T("This connection can't read dash messages (Check Control)."));
        var reading = await reader.ReadCheckControlAsync(cluster, ct);
        return reading is null
            ? ([], CoreText.T("The instrument cluster didn't report its dash messages (Check Control)."))
            : (CheckControlDescriber.Describe(reading, codes as ICheckControlCatalog), null);
    }

    public async Task<EcuScanResult> ScanEcuAsync(EcuDefinition ecu, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        Exception? last = null;
        EcuIdentity? answered = null;
        for (var attempt = 0; attempt <= Retries; attempt++)
        {
            try
            {
                var identity = await backend.IdentifyAsync(ecu, ct);
                answered ??= identity;
                if (identity is null)
                    return new EcuScanResult { Ecu = ecu, Status = EcuScanStatus.NoResponse, Elapsed = sw.Elapsed };

                IReadOnlyList<Fault> faults = [];
                string? note = null;
                var unread = false;
                if (backend.Capabilities.HasFlag(BackendCapabilities.ReadFaults))
                {
                    try { faults = Describe(await backend.ReadFaultsAsync(ecu, ct), ecu, identity); }
                    catch (NotSupportedException e) { note = e.Message; unread = true; }
                }

                return new EcuScanResult
                {
                    Ecu = ecu,
                    Status = faults.Any(f => !f.IsInfo) ? EcuScanStatus.Faults : EcuScanStatus.Ok,
                    Identity = identity,
                    Faults = faults,
                    Note = note,
                    FaultsUnread = unread,
                    Elapsed = sw.Elapsed,
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                last = e;
            }
        }
        // It answered, but reading its faults failed every time: say so, not "error" in the colour of stored faults
        // (issue #40: an E46's engine computer, whose faults need a cable speed macOS refused, looked like it had faults).
        if (answered is not null)
            return new EcuScanResult
            {
                Ecu = ecu, Status = EcuScanStatus.Ok, Identity = answered, FaultsUnread = true, Elapsed = sw.Elapsed,
                Note = CoreText.F($"It answered, but its faults couldn't be read: {last?.Message}"),
            };
        return new EcuScanResult { Ecu = ecu, Status = EcuScanStatus.Error, Error = last?.Message, Elapsed = sw.Elapsed };
    }

    /// <summary>Fills in descriptions, tips and sources, using the module's identity to pick the right dictionary.</summary>
    public IReadOnlyList<Fault> Describe(IReadOnlyList<Fault> faults, EcuDefinition ecu, EcuIdentity? identity)
    {
        if (codes is IFaultDescriber describer) return faults.Select(f => describer.Describe(f, ecu, identity)).ToList();
        return Describe(faults);
    }

    /// <summary>Fills in descriptions, tips and sources the backend did not supply.</summary>
    public IReadOnlyList<Fault> Describe(IReadOnlyList<Fault> faults)
    {
        if (codes is null) return faults;
        return faults.Select(f =>
        {
            if (f.Description is not null) return f;
            if (f.Source == FaultSource.Bmw && codes is IFaultCodeDetails details && details.LookupBmw(f.EcuId, f.Code) is { } info)
                return f with { Description = info.Text, Hint = info.Hint, Confidence = info.Confidence, Sources = info.Sources ?? [], UsuallyHarmless = info.UsuallyHarmless };
            return f with { Description = f.Source == FaultSource.Obd2 ? codes.DescribeObd(f.Code) : codes.DescribeBmw(f.EcuId, f.Code) };
        }).ToList();
    }
}
