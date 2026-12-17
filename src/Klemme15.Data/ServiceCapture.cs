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

using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>One request a module was sent during a service function, and its answer, as hex.</summary>
/// <param name="Target">The module's address.</param>
/// <param name="Request">The diagnostic request without the telegram around it (the service byte first).</param>
/// <param name="Reply">The module's answer without the telegram around it, or null when it didn't answer.</param>
public sealed record CaptureRequest(string Target, string Request, string? Reply, double Seconds);

/// <summary>
/// What a service function sent to the car in EDIABAS mode and what the car answered, saved so an owner can share it.
/// Each request was decided by BMW's job in the owner's own files and observed on their car; with one of these, the
/// function can be added for that module version without BMW files (see docs/CAPTURES.md). The VIN is removed.
/// </summary>
public sealed record ServiceCapture
{
    public const string FormatName = "klemme15-service-capture";

    public string Format { get; init; } = FormatName;
    public int FormatVersion { get; init; } = 1;
    public string Klemme15 { get; init; } = "";
    public string Date { get; init; } = "";
    public required string Function { get; init; }
    public required string Title { get; init; }
    public required string Module { get; init; }
    public required string Variant { get; init; }
    public IReadOnlyList<string> Jobs { get; init; } = [];

    public const string BmwFast = "bmw-fast";
    public const string Ds2 = "ds2";

    /// <summary>How the module was spoken to: <see cref="BmwFast"/> (also for files saved before this was recorded) or <see cref="Ds2"/>.</summary>
    public string Protocol { get; init; } = BmwFast;
    public IReadOnlyDictionary<string, string> Choices { get; init; } = new Dictionary<string, string>();
    public bool Succeeded { get; init; }
    public string Result { get; init; } = "";

    /// <summary>The requests to the module the function was for, in order.</summary>
    public IReadOnlyList<CaptureRequest> Requests { get; init; } = [];

    /// <summary>Telegrams in another format or to other modules: counted, not kept.</summary>
    public int Skipped { get; init; }

    /// <summary>Pieces that looked like a VIN and were blanked.</summary>
    public int VinsRemoved { get; init; }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads a capture file. Throws <see cref="DiagnosticException"/> saying what is wrong with it.</summary>
    public static ServiceCapture Load(string json)
    {
        if (json.Length > 4 << 20) throw new DiagnosticException("That file is too large to be a service capture.");
        ServiceCapture? capture;
        try { capture = JsonSerializer.Deserialize<ServiceCapture>(json, Json); }
        catch (JsonException e) { throw new DiagnosticException($"That file isn't a Klemme15 service capture: {e.Message}"); }
        if (capture is null || capture.Format != FormatName) throw new DiagnosticException("That file isn't a Klemme15 service capture.");
        return capture;
    }

    /// <summary>
    /// Builds the shareable capture from the raw telegrams: only telegrams to the function's module (BMW-FAST, or DS2 on
    /// older K-line modules), each paired with that module's answer, with anything shaped like a VIN blanked.
    /// </summary>
    public static ServiceCapture From(ServiceFunction f, string variant, EcuDefinition ecu, IReadOnlyList<string> jobs,
        IReadOnlyDictionary<string, string> choices, ServiceOutcome outcome, IReadOnlyList<CapturedExchange> exchanges, string appVersion)
    {
        var requests = new List<CaptureRequest>();
        var skipped = 0;
        var vins = 0;
        var start = exchanges.Count > 0 ? exchanges[0].At : DateTimeOffset.Now;
        var ds2 = ecu.Protocol == BusProtocol.Ds2;
        foreach (var x in exchanges)
        {
            byte target;
            byte[] request;
            var parsed = ds2 ? Telegram.TryParseDs2(x.Sent, out target, out request) : Telegram.TryParseBmwFast(x.Sent, out target, out _, out request);
            if (!parsed || target != ecu.Address)
            {
                skipped++;
                continue;
            }
            byte[]? reply = null;
            if (x.Received is { } received)
            {
                if (ds2 && Telegram.TryParseDs2(received, out var addr, out var d2) && addr == ecu.Address) reply = d2;
                else if (!ds2 && Telegram.TryParseBmwFast(received, out _, out var from, out var data) && from == ecu.Address) reply = data;
            }
            vins += Telegram.RemoveVins(request);
            if (reply is not null) vins += Telegram.RemoveVins(reply);
            requests.Add(new CaptureRequest(ecu.Address.ToString("X2"), Convert.ToHexString(request),
                reply is null ? null : Convert.ToHexString(reply), Math.Round((x.At - start).TotalSeconds, 2)));
        }
        return new ServiceCapture
        {
            Klemme15 = appVersion,
            Date = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            Function = f.Id,
            Title = f.Title,
            Module = ecu.Id,
            Variant = variant.ToLowerInvariant(),
            Jobs = jobs,
            Protocol = ds2 ? Ds2 : BmwFast,
            Choices = choices,
            Succeeded = outcome.Success,
            Result = outcome.Message,
            Requests = requests,
            Skipped = skipped,
            VinsRemoved = vins,
        };
    }
}

/// <summary>What a reviewer needs to know about a capture before a function is added without BMW files.</summary>
/// <param name="Usable">True when every request is one Klemme15 may send itself and the module accepted each one.</param>
/// <param name="Findings">Plain sentences about the capture, one per point.</param>
/// <param name="Recipe">The steps to add to tools/service-catalog/build_service.py, or null when it isn't usable.</param>
public sealed record CaptureReview(bool Usable, IReadOnlyList<string> Findings, string? Recipe);

public static class CaptureReviewer
{
    /// <summary>Requests a function may send without BMW files (the same rule ServiceTests enforces on the catalog).</summary>
    public static readonly IReadOnlySet<byte> NativeServices = new HashSet<byte> { 0x21, 0x30, 0x31, 0x32, 0x33 };

    /// <summary>Requests the connection itself takes care of (diagnostic session, keep-alive): left out of a recipe.</summary>
    public static readonly IReadOnlySet<byte> Housekeeping = new HashSet<byte> { 0x10, 0x3E };

    /// <summary>Requests that only read; harmless, but left out of a recipe unless they're the function's result.</summary>
    public static readonly IReadOnlySet<byte> Reads = new HashSet<byte> { 0x18, 0x1A, 0x21, 0x22 };

    public static CaptureReview Review(ServiceCapture c)
    {
        var findings = new List<string>();
        var usable = true;
        findings.Add($"{c.Title} on {c.Module} ({c.Variant.ToUpperInvariant()}), Klemme15 {c.Klemme15}, {c.Date}. BMW's jobs: {string.Join(", ", c.Jobs)}.");
        if (!c.Succeeded)
        {
            usable = false;
            findings.Add($"The function didn't finish on the car ({c.Result}). Only a capture of a successful run can become a recipe.");
        }
        if (c.Requests.Count == 0)
        {
            usable = false;
            findings.Add("No requests to the module were captured.");
        }
        if (c.Protocol == ServiceCapture.Ds2)
        {
            // Kept as evidence: a function for a DS2 module without BMW files needs a DS2 runner, which isn't built yet.
            usable = false;
            findings.Add("This is a DS2 module (an E46-era K-line car). The capture is kept as evidence for a version that works without BMW files; Klemme15 can't run DS2 recipes yet, so it isn't turned into one now.");
        }

        var steps = new List<string>();
        var stops = new List<string>();
        foreach (var r in c.Requests)
        {
            byte[] request;
            try { request = Convert.FromHexString(r.Request); }
            catch (FormatException) { usable = false; findings.Add($"Request {r.Request} isn't valid hex."); continue; }
            if (request.Length == 0) continue;
            var service = request[0];
            byte[]? reply = null;
            try { reply = r.Reply is null ? null : Convert.FromHexString(r.Reply); }
            catch (FormatException) { usable = false; findings.Add($"The answer to {r.Request} isn't valid hex."); }

            if (Housekeeping.Contains(service)) continue;
            if (!NativeServices.Contains(service) && !Reads.Contains(service))
            {
                usable = false;
                findings.Add($"Request {r.Request} uses service {service:X2} ({Describe(service)}). Klemme15 only sends routines, output control and reads itself, so this function stays EDIABAS-only.");
                continue;
            }
            if (reply is null)
            {
                usable = false;
                findings.Add($"The module didn't answer {r.Request}.");
                continue;
            }
            if (reply.Length >= 3 && reply[0] == 0x7F)
            {
                // A module that says "busy, wait" and then answers is normal; any other refusal makes the capture unusable.
                if (reply[2] == 0x78) continue;
                usable = false;
                findings.Add($"The module refused {r.Request} ({ServiceRunner.NegativeResponse(reply[2])}).");
                continue;
            }
            if (reply[0] != service + 0x40)
            {
                usable = false;
                findings.Add($"The answer to {r.Request} ({r.Reply}) isn't a positive reply to it.");
                continue;
            }
            if (Reads.Contains(service) && service != 0x21) continue;   // identification and value reads around the job
            var expect = Convert.ToHexString(reply.AsSpan(0, Math.Min(reply.Length, 2)));
            var step = $"N(\"{r.Request}\", \"{expect}\")";
            // A routine stopped at the end is the stop request that hands the part back.
            if (service == 0x32) stops.Add($"\"{r.Request}\"");
            else steps.Add(step);
        }
        if (usable && steps.Count == 0)
        {
            usable = false;
            findings.Add("The capture has no routine or output request, so there's nothing to send without BMW files.");
        }
        if (c.VinsRemoved > 0) findings.Add($"{c.VinsRemoved} piece(s) that looked like a VIN were blanked before the file was saved.");
        if (c.Skipped > 0) findings.Add($"{c.Skipped} telegram(s) to other modules or in another format were left out.");
        if (usable)
            findings.Add("Every request is one Klemme15 may send itself, and the module accepted each one. Add it for this module version only, keep it experimental, and mark it verified only after a second car confirms it.");
        var recipe = usable
            ? $"native_steps=[{string.Join(", ", steps)}]" + (stops.Count > 0 ? $", native_stop=[{string.Join(", ", stops)}]" : "") + $", only=[\"{c.Variant}\"]"
            : null;
        return new CaptureReview(usable, findings, recipe);
    }

    private static string Describe(byte service) => service switch
    {
        0x11 => "restarting the module",
        0x14 => "clearing faults",
        0x27 => "security access",
        0x2E or 0x3B or 0x3D => "writing data",
        0x2C => "defining a record",
        0x34 or 0x35 or 0x36 or 0x37 => "a download",
        0x31 or 0x32 or 0x33 => "a routine",
        _ => "not a routine, output or read",
    };
}
