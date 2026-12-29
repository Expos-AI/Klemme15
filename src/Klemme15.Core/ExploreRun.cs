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

namespace Klemme15.Core;

/// <summary>
/// One recording for a new reading map (docs/READING-MAPS.md), the same for the app and the command line: finds which
/// local identifiers a module answers, then reads them over and over next to values Klemme15 already knows. Only
/// "21 xx" reads go to the module. What was recorded is kept however the run ends: stopped, or the cable pulled.
/// </summary>
public sealed class ExploreRun(
    Func<byte[], CancellationToken, Task<byte[]?>> ask,
    Func<CancellationToken, Task<IReadOnlyDictionary<string, double>>> references,
    string? vin = null)
{
    public const int FirstId = 0x01, LastId = 0xFE;

    /// <summary>Passes in a row without a single answer before the run gives up. Cranking the engine costs one or two.</summary>
    public const int PassesBeforeGivingUp = 5;

    /// <summary>Requests in a row without a reply before the rest of a pass is skipped, so a silent module doesn't take a minute.</summary>
    private const int SilentRequests = 6;

    private readonly List<byte> _identifiers = [];
    private readonly List<ExploreSample> _samples = [];

    /// <summary>The identifiers the module answers with data.</summary>
    public IReadOnlyList<byte> Identifiers => _identifiers;
    public IReadOnlyList<ExploreSample> Samples => _samples;

    /// <summary>Why the recording ended early (the cable, the ignition), or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Every identifier was asked for, so an empty <see cref="Identifiers"/> means the module has none.</summary>
    public bool AskedAll { get; private set; }

    /// <summary>The pause between passes.</summary>
    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Asks for every identifier once (twice when nothing comes back). An answer holding the VIN is left out for good.</summary>
    public async Task FindAsync(Action<int, int>? progress = null, CancellationToken ct = default)
    {
        _identifiers.Clear();
        AskedAll = false;
        for (var id = FirstId; id <= LastId; id++)
        {
            ct.ThrowIfCancellationRequested();
            var reply = await ValueExplorer.AskAsync((byte)id, r => ask(r, ct));
            if (ValueExplorer.IsAnswer((byte)id, reply) && !ValueExplorer.HoldsVin(reply, vin)) _identifiers.Add((byte)id);
            progress?.Invoke(id, _identifiers.Count);
        }
        AskedAll = true;
    }

    /// <summary>Reads every identifier again and again for <paramref name="length"/>, or until stopped.</summary>
    public async Task RecordAsync(TimeSpan length, Action<ExploreSample>? added = null, CancellationToken ct = default)
    {
        _samples.Clear();
        Problem = null;
        if (_identifiers.Count == 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var failed = 0;
        try
        {
            while (clock.Elapsed < length)
            {
                ct.ThrowIfCancellationRequested();
                string? problem = null;
                try
                {
                    var known = await references(ct);
                    var replies = new Dictionary<byte, byte[]>();
                    var silent = 0;
                    foreach (var id in _identifiers)
                    {
                        ct.ThrowIfCancellationRequested();
                        var reply = await ValueExplorer.AskAsync(id, r => ask(r, ct));
                        silent = reply is null ? silent + 1 : 0;
                        if (ValueExplorer.IsAnswer(id, reply) && !ValueExplorer.HoldsVin(reply, vin)) replies[id] = reply!;
                        if (replies.Count == 0 && silent >= SilentRequests) break;
                    }
                    if (replies.Count > 0)
                    {
                        var sample = new ExploreSample(clock.Elapsed.TotalSeconds, known, replies);
                        _samples.Add(sample);
                        added?.Invoke(sample);
                    }
                    else problem = CoreText.T("The module stopped answering.");
                }
                catch (Exception e) when (e is DiagnosticException or TimeoutException) { problem = e.Message; }

                failed = problem is null ? 0 : failed + 1;
                if (failed >= PassesBeforeGivingUp) { Problem = problem; return; }
                await Task.Delay(Pause, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* stopped: what's recorded counts */ }
    }

    /// <summary>The share of answers (0 to 1) that never came.</summary>
    public double Missing => ValueExplorer.Unanswered(_samples, _identifiers.Count);

    /// <summary>The recording as CSV, under a comment line that says which car and module version it's from.</summary>
    public string ToCsv(string about) => $"# {OneLine(about)}{Environment.NewLine}{ValueExplorer.ToCsv(_samples)}";

    /// <summary>What a map's author has to know about the car: nothing that says whose it is.</summary>
    public static string About(string version, string family, string? model, EcuDefinition ecu, string? variant, EcuIdentity? identity, bool demo) =>
        CoreText.InEnglish(() => string.Join(", ", new[]
        {
            demo ? "DEMO CAR (made-up values)" : null,
            $"Klemme15 {version}", $"{family} {model}".Trim(), ecu.Id,
            variant is null ? "version not settled" : $"version {variant}",
            identity?.PartNumber is { Length: > 0 } part ? $"part {part}" : null,
            identity?.Raw.TryGetValue("variantIndex", out var index) == true ? $"variant index {index}" : null,
        }.Where(x => x is not null)));

    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');

    public static string FileName(EcuDefinition ecu, DateTime now, bool demo) =>
        $"{(demo ? "demo-" : "")}explore-{ecu.Id.Replace('.', '-')}-{now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)}";
}
