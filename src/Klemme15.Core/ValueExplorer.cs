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

namespace Klemme15.Core;

/// <summary>One moment of an exploration: the trusted reference values and each local identifier's reply.</summary>
public sealed record ExploreSample(double Seconds, IReadOnlyDictionary<string, double> References, IReadOnlyDictionary<byte, byte[]> Replies);

/// <summary>A byte (or two) in one reply that moved together with a reference value.</summary>
public sealed record ExploreCandidate(byte LocalId, int Byte, int Bits, string Reference, double Correlation, double FirstRaw, double LastRaw, double Factor, double Offset)
{
    /// <summary>The read request that holds it, as a reading map writes it.</summary>
    public string Request => $"21 {LocalId:X2}";
}

/// <summary>
/// Works out where a module keeps a value without anyone's BMW files, the way docs/READING-MAPS.md asks: read every
/// local identifier the module answers (KWP2000 service 21, a read), record them while the car does something that
/// moves a value Klemme15 already reads in a trusted way (coolant temperature and engine speed over OBD-II during a
/// warm-up), and find the bytes that follow it. The result is a list of candidates to confirm on the car, not a
/// finished map: an oil temperature, for example, rises with the coolant but isn't the coolant.
/// </summary>
public static class ValueExplorer
{
    /// <summary>The only request sent: read data by local identifier.</summary>
    public const byte ReadByLocalId = 0x21;

    /// <summary>Whether <paramref name="reply"/> is a positive answer to "21 <paramref name="localId"/>" with data.</summary>
    public static bool IsAnswer(byte localId, byte[]? reply) =>
        reply is { Length: > 2 } && reply[0] == ReadByLocalId + 0x40 && reply[1] == localId;

    /// <summary>
    /// Asks for one local identifier, and once more when nothing came back: a request can get lost (issue #41), and an
    /// identifier missed in the first step would never be recorded. A refusal is an answer, so it isn't asked again.
    /// </summary>
    public static async Task<byte[]?> AskAsync(byte localId, Func<byte[], Task<byte[]?>> ask) =>
        await ask([ReadByLocalId, localId]) ?? await ask([ReadByLocalId, localId]);

    /// <summary>
    /// Whether a reply spells out a VIN: 17 characters in a row that a VIN can hold with a digit among them, or this
    /// car's own number, whole or its last 7. Recordings are made to be shared, so such a reply is never kept.
    /// </summary>
    public static bool HoldsVin(byte[]? reply, string? vin = null)
    {
        if (reply is null) return false;
        var run = 0;
        var digit = false;
        foreach (var b in reply)
        {
            if (b is >= (byte)'0' and <= (byte)'9' or >= (byte)'A' and <= (byte)'Z' && b is not ((byte)'I' or (byte)'O' or (byte)'Q'))
            {
                digit |= b <= (byte)'9';
                if (++run >= 17 && digit) return true;
            }
            else { run = 0; digit = false; }
        }
        return vin is { Length: >= 7 } && reply.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(vin[^7..].ToUpperInvariant())) >= 0;
    }

    /// <summary>The share of expected answers (0 to 1) that never came during the recording.</summary>
    public static double Unanswered(IReadOnlyList<ExploreSample> samples, int identifiers) =>
        samples.Count == 0 || identifiers == 0 ? 0 : 1 - samples.Sum(s => s.Replies.Count) / (double)(samples.Count * identifiers);

    /// <summary>
    /// Pearson correlation of each changing byte (and each big-endian pair) with the reference, best first. Only
    /// candidates at or above <paramref name="minCorrelation"/> (either sign) are kept.
    /// </summary>
    public static IReadOnlyList<ExploreCandidate> Analyse(IReadOnlyList<ExploreSample> samples, string reference, double minCorrelation = 0.9, int max = 12)
    {
        var found = new List<ExploreCandidate>();
        var ids = samples.SelectMany(s => s.Replies.Keys).Distinct().Order();
        foreach (var id in ids)
        {
            var rows = samples.Where(s => s.References.ContainsKey(reference) && s.Replies.TryGetValue(id, out var r) && IsAnswer(id, r)).ToList();
            if (rows.Count < 8) continue;
            var length = rows.Min(s => s.Replies[id].Length);
            var target = rows.Select(s => s.References[reference]).ToArray();
            for (var b = 2; b < length; b++)
            {
                Consider(id, b, 8, rows.Select(s => (double)s.Replies[id][b]).ToArray());
                if (b + 1 < length) Consider(id, b, 16, rows.Select(s => (double)(s.Replies[id][b] << 8 | s.Replies[id][b + 1])).ToArray());
            }

            void Consider(byte localId, int at, int bits, double[] raw)
            {
                if (raw.Distinct().Count() < 3) return;   // a flag or a constant, not a measured value
                var r = Correlation(raw, target);
                if (double.IsNaN(r) || Math.Abs(r) < minCorrelation) return;
                var (factor, offset) = Fit(raw, target);
                found.Add(new ExploreCandidate(localId, at, bits, reference, r, raw[0], raw[^1], factor, offset));
            }
        }
        // A 16-bit pair whose high byte never moves says nothing the 8-bit low byte doesn't: keep the shorter one.
        return found
            .Where(c => !(c.Bits == 16 && found.Any(o => o.Bits == 8 && o.LocalId == c.LocalId && o.Byte == c.Byte + 1 && Math.Abs(o.Correlation - c.Correlation) < 0.001)))
            .OrderByDescending(c => Math.Abs(c.Correlation))
            .ThenBy(c => c.Bits)
            .Take(max)
            .ToList();
    }

    public static double Correlation(double[] x, double[] y)
    {
        var n = Math.Min(x.Length, y.Length);
        if (n < 3) return double.NaN;
        double mx = 0, my = 0;
        for (var i = 0; i < n; i++) { mx += x[i]; my += y[i]; }
        mx /= n; my /= n;
        double sxy = 0, sxx = 0, syy = 0;
        for (var i = 0; i < n; i++) { var dx = x[i] - mx; var dy = y[i] - my; sxy += dx * dy; sxx += dx * dx; syy += dy * dy; }
        return sxx == 0 || syy == 0 ? double.NaN : sxy / Math.Sqrt(sxx * syy);
    }

    /// <summary>Least-squares line from raw to reference: reference ≈ raw × factor + offset.</summary>
    public static (double Factor, double Offset) Fit(double[] raw, double[] reference)
    {
        var n = Math.Min(raw.Length, reference.Length);
        double mx = raw.Take(n).Average(), my = reference.Take(n).Average(), sxy = 0, sxx = 0;
        for (var i = 0; i < n; i++) { sxy += (raw[i] - mx) * (reference[i] - my); sxx += (raw[i] - mx) * (raw[i] - mx); }
        var factor = sxx == 0 ? 0 : sxy / sxx;
        return (Math.Round(factor, 4), Math.Round(my - factor * mx, 2));
    }

    /// <summary>The samples as CSV: time, the references, then each local identifier's reply in hex.</summary>
    public static string ToCsv(IReadOnlyList<ExploreSample> samples)
    {
        var refs = samples.SelectMany(s => s.References.Keys).Distinct().Order(StringComparer.Ordinal).ToList();
        var ids = samples.SelectMany(s => s.Replies.Keys).Distinct().Order().ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "seconds" }.Concat(refs).Concat(ids.Select(i => $"21 {i:X2}"))));
        foreach (var s in samples)
            sb.AppendLine(string.Join(",", new[] { s.Seconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) }
                .Concat(refs.Select(r => s.References.TryGetValue(r, out var v) ? v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : ""))
                .Concat(ids.Select(i => s.Replies.TryGetValue(i, out var b) ? Convert.ToHexString(b) : ""))));
        return sb.ToString();
    }
}
