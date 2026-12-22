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

using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>
/// Optional, user-initiated download of the bmw-unified-db fault dictionaries (JSON mirror) from that project's
/// own GitHub releases. Klemme15 does not host or ship this data: it is BMW-derived and published by a third party
/// (github.com/gediz/bmw-unified-db). The download is checked against the release's SHA256SUMS, and only the module
/// variants for the cars Klemme15 supports are kept.
/// </summary>
public static class FaultDataDownload
{
    public const string ProjectUrl = "https://github.com/gediz/bmw-unified-db";
    public const string LicenseUrl = "https://github.com/gediz/bmw-unified-db/blob/main/CREDITS.md";
    public const string AssetUrl = ProjectUrl + "/releases/latest/download/json.tar.gz";
    public const string SumsUrl = ProjectUrl + "/releases/latest/download/SHA256SUMS";
    public const string AssetName = "json.tar.gz";
    public const string ApproxSize = "13 MB";

    /// <summary>
    /// Said before every first download (app and command line): what this data is, whose it is, and that using it is
    /// the user's choice and responsibility. Klemme15 only fetches it from the project, on request.
    /// </summary>
    public const string Notice =
        "This download comes from bmw-unified-db, an independent community project (github.com/gediz/bmw-unified-db), " +
        "not from Klemme15 and not from BMW. It contains fault texts and engine values derived from BMW's own diagnostic " +
        "data, which that project says is copyrighted by BMW and published for interoperability and right to repair. " +
        "Klemme15 doesn't include or host it: it downloads it from that project only when you ask, checks its checksum, " +
        "and keeps it on your computer. Whether you may use it where you live, and on what terms, is your responsibility; " +
        "the project's own terms apply. You don't need it: Klemme15 works without it, with its own researched meanings.";

    /// <summary>Chassis the kept variants must be listed for (E9x is filed under E89 in BMW's data).</summary>
    private static readonly HashSet<string> Chassis = new(StringComparer.OrdinalIgnoreCase)
        { "E46", "E89", "E90", "E91", "E92", "E93", "E81", "E82", "E87", "E88" };

    /// <summary>Default folder: %APPDATA%/Klemme15/bmw-unified-db.</summary>
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Klemme15", "bmw-unified-db");

    public sealed record Manifest(string Source, string? Release, string Sha256, DateTimeOffset Downloaded, int Variants);

    public static Manifest? ReadManifest(string? folder = null)
    {
        var path = Path.Combine(folder ?? DefaultFolder, "klemme15-download.json");
        try { return File.Exists(path) ? JsonSerializer.Deserialize<Manifest>(File.ReadAllText(path)) : null; }
        catch (Exception) { return null; }
    }

    /// <summary>Progress: 0..1 while downloading, then 1 while unpacking.</summary>
    public static async Task<Manifest> DownloadAsync(VehicleDatabase db, string? folder = null, IProgress<double>? progress = null,
        HttpClient? http = null, CancellationToken ct = default)
    {
        folder ??= DefaultFolder;
        var ownClient = http is null;
        http ??= new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.TryParseAdd("Klemme15");
        try
        {
            // Pin to one release so the checksum and the archive always match.
            var release = await LatestTagAsync(http, ct);
            var assetUrl = release is null ? AssetUrl : $"{ProjectUrl}/releases/download/{release}/{AssetName}";
            var sumsUrl = release is null ? SumsUrl : $"{ProjectUrl}/releases/download/{release}/SHA256SUMS";

            var sums = await http.GetStringAsync(sumsUrl, ct);
            var expected = sums.Split('\n')
                .Select(l => l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(p => p.Length == 2 && p[1].TrimStart('*') == AssetName)?[0]
                ?? throw new DiagnosticException($"The fault database release does not list {AssetName}. Try again later or download it by hand from {ProjectUrl}.");

            using var response = await http.GetAsync(assetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            var buffer = new MemoryStream();
            var lastPct = -1;
            await using (var body = await response.Content.ReadAsStreamAsync(ct))
            {
                var chunk = new byte[81920];
                int n;
                while ((n = await body.ReadAsync(chunk, ct)) > 0)
                {
                    buffer.Write(chunk, 0, n);
                    // Report whole percents only, so the UI isn't flooded with thousands of updates.
                    var pct = total > 0 ? (int)(Math.Min(0.99, (double)buffer.Length / total.Value) * 100) : -1;
                    if (pct > lastPct) { lastPct = pct; progress?.Report(pct / 100.0); }
                }
            }

            progress?.Report(1);
            var actual = await Task.Run(() => Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))).ToLowerInvariant(), ct).ConfigureAwait(false);
            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new DiagnosticException("The downloaded fault database failed its checksum, so it was not used. Please try again.");

            buffer.Position = 0;
            // Checksum and unpacking take a second or two: keep them off the caller's (UI) thread.
            var count = await Task.Run(() => Unpack(buffer, folder, db), ct).ConfigureAwait(false);
            var manifest = new Manifest(assetUrl, release, actual, DateTimeOffset.Now, count);
            File.WriteAllText(Path.Combine(folder, "klemme15-download.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
            return manifest;
        }
        finally
        {
            if (ownClient) http.Dispose();
        }
    }

    /// <summary>Installs an already-downloaded json.tar.gz (for offline machines). Returns the number of variants kept.</summary>
    public static int InstallFromFile(string archive, VehicleDatabase db, string? folder = null)
    {
        folder ??= DefaultFolder;
        using var file = File.OpenRead(archive);
        var hash = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        file.Position = 0;
        var count = Unpack(file, folder, db);
        var manifest = new Manifest(Path.GetFileName(archive), null, hash, DateTimeOffset.Now, count);
        File.WriteAllText(Path.Combine(folder, "klemme15-download.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        return count;
    }

    private static int Unpack(Stream gz, string folder, VehicleDatabase db)
    {
        var wanted = new HashSet<string>(db.Modules.SelectMany(m => m.Variants), StringComparer.OrdinalIgnoreCase);
        var staging = folder + ".new";
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(Path.Combine(staging, "variants"));

        var count = 0;
        using (var unzip = new GZipStream(gz, CompressionMode.Decompress, leaveOpen: true))
        using (var tar = new TarReader(unzip))
        {
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null) continue;
                var name = entry.Name.Replace('\\', '/');
                var file = Path.GetFileName(name);
                if (name.EndsWith("/index.json", StringComparison.Ordinal) && !name.Contains("/variants/", StringComparison.Ordinal))
                {
                    using var copy = File.Create(Path.Combine(staging, "index.json"));
                    entry.DataStream.CopyTo(copy);
                    continue;
                }
                if (name.EndsWith("/ecu-index.json", StringComparison.Ordinal) && !name.Contains("/variants/", StringComparison.Ordinal))
                {
                    // Which variant index picks which variant: tells versions of one module apart (issue #41).
                    using var copy = File.Create(Path.Combine(staging, "ecu-index.json"));
                    entry.DataStream.CopyTo(copy);
                    continue;
                }
                if (!name.Contains("/variants/", StringComparison.Ordinal) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                // Never trust names from an archive: keep plain file names only.
                if (file.Contains("..", StringComparison.Ordinal) || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;

                var data = new MemoryStream();
                entry.DataStream.CopyTo(data);
                var stem = Path.GetFileNameWithoutExtension(file);
                if (!wanted.Contains(stem) && FamilyPrefix(stem) is null && !ForOurChassis(data)) continue;
                File.WriteAllBytes(Path.Combine(staging, "variants", file.ToLowerInvariant()), data.ToArray());
                count++;
            }
        }
        if (count == 0) throw new DiagnosticException("The fault database archive had no usable module data.");

        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.Move(staging, folder);
        return count;
    }

    private static readonly System.Text.RegularExpressions.Regex FlashFamily =
        new(@"^(mv|me)(\d{1,2})(\d{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// BMW's flash records for an engine computer family are named after it: MV946 is the MEV9 for the N46, MV1746 the
    /// MEV17 for the N46, ME1745 the ME17 for the N45. They have no fault texts, but they list the hardware part number
    /// of every engine computer in the family, which tells an MEV9 from an MEV17 when the engine code alone can't
    /// (issue #41). Returns the prefix of the family's diagnostic variants ("mev9n46"), or null for any other file.
    /// </summary>
    public static string? FamilyPrefix(string name)
    {
        var m = FlashFamily.Match(name);
        if (!m.Success) return null;
        return (m.Groups[1].Value.Equals("mv", StringComparison.OrdinalIgnoreCase) ? "mev" : "me") + m.Groups[2].Value + "n" + m.Groups[3].Value;
    }

    private static bool ForOurChassis(MemoryStream json)
    {
        try
        {
            json.Position = 0;
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("chassis", out var c) && c.ValueKind == JsonValueKind.Array
                && c.EnumerateArray().Any(x => x.GetString() is { } s && Chassis.Contains(s))
                && doc.RootElement.TryGetProperty("dtcs", out var d) && d.GetArrayLength() > 0;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Tag of the latest bmw-unified-db release (e.g. "v1.2.0"), or null when GitHub can't be asked.</summary>
    public static async Task<string?> LatestTagAsync(HttpClient http, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/gediz/bmw-unified-db/releases/latest");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var res = await http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            return tag is { Length: > 0 } && tag.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_') ? tag : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException) { return null; }
    }
}
