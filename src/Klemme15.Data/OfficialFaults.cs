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
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>The official meaning found for one code, and how sure we are which module variant it belongs to.</summary>
public sealed record OfficialMatch(string Variant, OfficialEntry Entry, string SourceName, bool VariantConfirmed, IReadOnlyList<string> Alternatives);

/// <summary>
/// Picks the right per-variant fault dictionary for a module and looks a code up in it.
/// The same hex code can mean different things on different variants (e.g. 5E1A on DSC_87 vs DXC_90),
/// so the variant is taken from the module's own answer whenever possible.
/// </summary>
public static class OfficialLookup
{
    public static OfficialMatch? Find(IReadOnlyList<IOfficialFaultSource> sources, EcuDefinition ecu, EcuIdentity? identity, string? engine, string code)
    {
        if (sources.Count == 0 || !TryParseCode(code, out var number)) return null;
        var (candidates, confirmed) = Candidates(sources, ecu, identity, engine);

        var hits = new List<(string Variant, OfficialEntry Entry, string Source)>();
        foreach (var v in candidates)
        {
            foreach (var s in sources)
            {
                if (s.HasVariant(v) && s.Lookup(v, number) is { } e && !IsPlaceholder(e.Text))
                {
                    hits.Add((v, e, s.Name));
                    break;
                }
            }
        }
        if (hits.Count == 0) return null;

        var first = hits[0];
        var key = Normalize(Clean(first.Entry.Text, code));
        var alternatives = hits.Skip(1)
            .Where(h => Normalize(Clean(h.Entry.Text, code)) != key)
            .GroupBy(h => Normalize(Clean(h.Entry.Text, code)))
            .Take(3)
            .Select(g => $"{g.First().Variant.ToUpperInvariant()}: {Clean(g.First().Entry.English ?? g.First().Entry.Text, code)}")
            .ToList();

        return new OfficialMatch(first.Variant.ToUpperInvariant(), first.Entry, first.Source, confirmed || hits.Count == 1 && candidates.Count == 1, alternatives);
    }

    /// <summary>
    /// The module's variant when the module itself settled it (its name, part number or variant index), else null. For
    /// whatever would show wrong values on another variant, such as a reading map: a likely one isn't enough there.
    /// </summary>
    public static string? ConfirmedVariant(IReadOnlyList<IOfficialFaultSource> sources, EcuDefinition ecu, EcuIdentity? identity, string? engine) =>
        Candidates(sources, ecu, identity, engine) is ({ Count: 1 } only, true) ? only[0].ToUpperInvariant() : null;

    private static bool IsM54Computer(string variant) =>
        variant.StartsWith("ms43", StringComparison.Ordinal) || variant.StartsWith("ms45", StringComparison.Ordinal);

    /// <summary>
    /// E46-era versions known to answer DS2: the MS41, MS42, MS43 and the M cars' MSS5x engine computers, and the brake
    /// computers before the MK60.
    /// </summary>
    private static bool SpeaksDs2(string variant) =>
        variant.StartsWith("ms41", StringComparison.Ordinal) || variant.StartsWith("ms42", StringComparison.Ordinal)
        || variant.StartsWith("ms43", StringComparison.Ordinal) || variant.StartsWith("mss5", StringComparison.Ordinal)
        || variant is "dsc_e46" or "dsc57" or "ascmk20";

    /// <summary>
    /// The module's possible variants, most likely first: the variant the module named (EDIABAS mode), the one its
    /// BMW part number belongs to, or the ones made for this engine. Confirmed when the module itself pinned it down.
    /// </summary>
    public static (List<string> Candidates, bool Confirmed) Candidates(IReadOnlyList<IOfficialFaultSource> sources, EcuDefinition ecu, EcuIdentity? identity, string? engine)
    {
        bool Has(string v) => sources.Any(s => s.HasVariant(v));

        // 1. The module named its variant (EDIABAS mode).
        if (identity?.Variant is { Length: > 0 } named && Has(named.ToLowerInvariant()))
            return ([named.ToLowerInvariant()], true);

        var candidates = ecu.Variants.Select(v => v.ToLowerInvariant()).Where(Has).ToList();
        // It answered KWP2000 after staying silent in DS2, so it can't be a version that speaks DS2 (issue #52).
        if (identity?.Raw.ContainsKey(EcuIdentity.KwpOnKLine) == true) candidates.RemoveAll(SpeaksDs2);

        // BMW fitted the M54 with the Siemens MS43 and MS45 only, so another family's texts never apply to one.
        if (ecu.IsEngine && engine?.StartsWith("M54", StringComparison.OrdinalIgnoreCase) == true && candidates.Any(IsM54Computer))
            candidates.RemoveAll(v => !IsM54Computer(v));

        // The variant index the module gave when it identified itself: BMW's group files pick the variant with it.
        // It only narrows: when no candidate lists the index, the list stays as it was.
        int? index = identity?.Raw is { } raw && raw.TryGetValue("variantIndex", out var vi)
            && int.TryParse(vi, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var ix) ? ix : null;
        List<string> ByIndex(List<string> pool)
        {
            if (index is not { } i) return pool;
            var hit = pool.Where(v => sources.Any(s => s.IndexesOf(v).Contains(i))).ToList();
            return hit.Count > 0 ? hit : pool;
        }

        // 2. The module's BMW part number belongs to exactly one known variant. A variant our own data ties the part to
        //    wins; when that variant's dictionary isn't available, there are no texts rather than another variant's
        //    (an E46 MRS3 airbag module numbers its faults differently from the MRS4, issue #40).
        if (PartDigits(identity?.PartNumber) is { } part)
        {
            if (ecu.VariantOfPart(part) is { } ours)
                return Has(ours) ? ([ours], true) : ([], true);
            var byPart = candidates.Where(v => sources.Any(s => s.PartNumbersOf(v).Contains(part))).ToList();
            if (byPart.Count == 1) return (byPart, true);

            // 2b. The part number sits in BMW's flash records for one engine computer family: only that family's
            //     variants apply, even when none of them has what's asked for, so an MEV9 never gets the MEV17's
            //     measurement table or texts (issue #41: an N46 with an MEV9.2 was read with the MEV17's values).
            if (sources.Select(s => s.FamilyOfPart(part)).FirstOrDefault(f => f is not null) is { } family)
            {
                var inFamily = ByIndex(candidates.Where(v => v.StartsWith(family, StringComparison.OrdinalIgnoreCase)).ToList());
                return (inFamily, inFamily.Count == 1);
            }
        }

        // 2c. The variant index (an MEV9 for the N46 answers 0x11, which no other petrol engine computer uses, issue #41).
        var indexed = ByIndex(candidates);
        var byIndex = indexed.Count < candidates.Count;
        candidates = indexed;

        // 3. Engine computers: keep the ones made for this engine, exact engine code first
        //    (MSV70 is "N52"; MSV80 is "N52KP"), then the rest in database order.
        if (engine is { Length: > 0 })
        {
            var forEngine = candidates.Where(v =>
            {
                var engines = sources.SelectMany(s => s.EnginesOf(v)).ToList();
                return engines.Count == 0 || engines.Any(e => engine.StartsWith(e, StringComparison.OrdinalIgnoreCase) || e.StartsWith(engine, StringComparison.OrdinalIgnoreCase));
            }).ToList();
            if (forEngine.Count > 0)
                candidates = forEngine.OrderBy(v => sources.SelectMany(s => s.EnginesOf(v)).Any(e => e.Equals(engine, StringComparison.OrdinalIgnoreCase)) ? 0 : 1).ToList();
        }
        return (candidates, candidates.Count == 1 && (byIndex || ecu.Variants.Count(v => Has(v.ToLowerInvariant())) == 1));
    }

    /// <summary>Most likely variant of a module among those <paramref name="usable"/> accepts (e.g. ones with a measurement table).</summary>
    public static string? ResolveVariant(IReadOnlyList<IOfficialFaultSource> sources, EcuDefinition ecu, EcuIdentity? identity, string? engine, Func<string, bool> usable) =>
        Candidates(sources, ecu, identity, engine).Candidates.FirstOrDefault(usable);

    /// <summary>"2A82", "0x2A82" or "01" → number.</summary>
    public static bool TryParseCode(string code, out int number)
    {
        var c = code.Trim();
        if (c.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) c = c[2..];
        return int.TryParse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Last 7 digits of a BMW part number ("7 551 012" → "7551012").</summary>
    public static string? PartDigits(string? partNumber)
    {
        if (partNumber is null) return null;
        var digits = new string(partNumber.Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= 7 ? digits[^7..] : null;
    }

    /// <summary>Removes the code BMW repeats at the start of many texts ("2A82 Einlass-VANOS", "5E1A - CAN ...").</summary>
    public static string Clean(string text, string code)
    {
        var t = System.Net.WebUtility.HtmlDecode(text).Trim();
        if (TryParseCode(code, out var n))
        {
            var m = Regex.Match(t, @"^(0x)?([0-9A-Fa-f]{2,6})\s*(-|:)?\s+");
            if (m.Success && int.TryParse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var lead) && lead == n)
                t = t[m.Length..];
        }
        t = t.TrimEnd('.', ' ');
        return t.Length == 0 ? text.Trim() : t;
    }

    private static string Normalize(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9äöüß]+", "");

    private static bool IsPlaceholder(string text)
    {
        var t = text.Trim();
        return t.Length == 0 || t.Trim('-', ' ').Length == 0 || t.Contains("nicht bedatet", StringComparison.OrdinalIgnoreCase) || t.Equals("unbekannter Fehlerort", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// The JSON mirror of bmw-unified-db (github.com/gediz/bmw-unified-db), downloaded by the user into their
/// own data folder: one variants/&lt;sgbd&gt;.json per module variant. Not shipped with Klemme15.
/// </summary>
public sealed class UnifiedDbSource(string folder) : IOfficialFaultSource
{
    private sealed record Variant(Dictionary<int, OfficialEntry> Codes, HashSet<string> Engines, HashSet<string> Parts, HashSet<int> Indexes);
    private readonly Dictionary<string, Variant?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public string Name => CoreText.T("bmw-unified-db (BMW data, downloaded by you)");
    public string Folder { get; } = folder;

    private string PathOf(string variant) => System.IO.Path.Combine(Folder, "variants", variant.ToLowerInvariant() + ".json");

    public bool HasVariant(string variant) => File.Exists(PathOf(variant));

    public OfficialEntry? Lookup(string variant, int code) => Load(variant)?.Codes.GetValueOrDefault(code);
    public IReadOnlyCollection<string> EnginesOf(string variant) => (IReadOnlyCollection<string>?)Load(variant)?.Engines ?? [];
    public IReadOnlyCollection<string> PartNumbersOf(string variant) => (IReadOnlyCollection<string>?)Load(variant)?.Parts ?? [];

    private Dictionary<string, HashSet<int>>? _indexes;

    /// <summary>Variant indexes from the variant's own file and the database's ecu-index.json (missing from older downloads).</summary>
    public IReadOnlyCollection<int> IndexesOf(string variant)
    {
        lock (_lock)
        {
            if (_indexes is null)
            {
                _indexes = new(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var file = System.IO.Path.Combine(Folder, "ecu-index.json");
                    if (File.Exists(file))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
                        if (doc.RootElement.ValueKind == JsonValueKind.Array)
                            foreach (var row in doc.RootElement.EnumerateArray())
                            {
                                if (row.ValueKind != JsonValueKind.Object
                                    || !row.TryGetProperty("sgbd", out var s) || s.ValueKind != JsonValueKind.String
                                    || !row.TryGetProperty("sgbdIndex", out var i) || i.ValueKind != JsonValueKind.String) continue;
                                if (OfficialLookup.TryParseCode(i.GetString()!, out var n))
                                {
                                    if (!_indexes.TryGetValue(s.GetString()!, out var set)) _indexes[s.GetString()!] = set = [];
                                    set.Add(n);
                                }
                            }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
            }
            return [.. (Load(variant)?.Indexes ?? []).Union(_indexes.GetValueOrDefault(variant) ?? [])];
        }
    }

    private Dictionary<string, string>? _families;

    /// <summary>The engine computer family a part number belongs to, from the flash records kept with the download.</summary>
    public string? FamilyOfPart(string part)
    {
        lock (_lock)
        {
            if (_families is null)
            {
                _families = [];
                var dir = System.IO.Path.Combine(Folder, "variants");
                if (Directory.Exists(dir))
                    foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
                    {
                        var stem = System.IO.Path.GetFileNameWithoutExtension(file);
                        if (FaultDataDownload.FamilyPrefix(stem) is not { } prefix) continue;
                        foreach (var p in PartNumbersOf(stem)) _families.TryAdd(p, prefix);
                    }
            }
            return _families.GetValueOrDefault(part);
        }
    }

    /// <summary>Number of module variants available.</summary>
    public int VariantCount => Directory.Exists(System.IO.Path.Combine(Folder, "variants"))
        ? Directory.EnumerateFiles(System.IO.Path.Combine(Folder, "variants"), "*.json").Count() : 0;

    private Variant? Load(string variant)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(variant, out var cached)) return cached;
            Variant? v = null;
            try
            {
                var path = PathOf(variant);
                if (File.Exists(path))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
                    var root = doc.RootElement;
                    var codes = new Dictionary<int, OfficialEntry>();
                    if (root.TryGetProperty("dtcs", out var dtcs))
                    {
                        foreach (var d in dtcs.EnumerateArray())
                        {
                            if (!OfficialLookup.TryParseCode(Str(d, "code") ?? "", out var n)) continue;
                            var de = Str(d, "location_text");
                            if (de is null) continue;
                            var en = Str(d, "location_text_en");
                            // FORTTEXTE (fault memory) wins over IORTTEXTE (info memory) when both define a code.
                            if (!codes.ContainsKey(n) || Str(d, "source_table") == "FORTTEXTE")
                                codes[n] = new OfficialEntry(de, string.IsNullOrWhiteSpace(en) ? null : en);
                        }
                    }
                    var engines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    // Engine codes as BMW writes them (N52, N52KP, M54); the family only when no variant is given.
                    if (root.TryGetProperty("engines", out var eng))
                        foreach (var e in eng.EnumerateArray())
                            if (Str(e, "relation") == "engine_ecu" && (Str(e, "engine_variant") ?? Str(e, "engine")) is { } code)
                                engines.Add(code);
                    var parts = new HashSet<string>();
                    if (root.TryGetProperty("hardware_numbers", out var hw))
                        foreach (var h in hw.EnumerateArray())
                            if (OfficialLookup.PartDigits(Str(h, "hwnr")) is { } p) parts.Add(p);
                    var indexes = new HashSet<int>();
                    if (root.TryGetProperty("routes", out var routes) && routes.ValueKind == JsonValueKind.Array)
                        foreach (var r in routes.EnumerateArray())
                            if (OfficialLookup.TryParseCode(Str(r, "sgbd_index") ?? "", out var i)) indexes.Add(i);
                    v = new Variant(codes, engines, parts, indexes);
                }
            }
            catch (Exception) { v = null; }   // a damaged file must never break a scan
            _cache[variant] = v;
            return v;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}

/// <summary>
/// The user's own EDIABAS "Ecu" folder (installed with ISTA, INPA or EDIABAS). Fault texts are read from
/// the FORTTEXTE table of each variant's .prg file on the user's machine; nothing is copied into Klemme15.
/// </summary>
public sealed class SgbdFolderSource : IOfficialFaultSource, ICheckControlTextSource
{
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<int, OfficialEntry>?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public SgbdFolderSource(string folder)
    {
        Folder = folder;
        if (Directory.Exists(folder))
            foreach (var f in Directory.EnumerateFiles(folder, "*.*").Where(f => f.EndsWith(".prg", StringComparison.OrdinalIgnoreCase)))
                _files[System.IO.Path.GetFileNameWithoutExtension(f)] = f;
    }

    public string Folder { get; }
    public string Name => CoreText.T("your BMW files");
    public int VariantCount => _files.Count;

    public bool HasVariant(string variant) => _files.ContainsKey(variant);
    public IReadOnlyCollection<string> EnginesOf(string variant) => [];
    public IReadOnlyCollection<string> PartNumbersOf(string variant) => [];

    private Dictionary<int, string>? _ccTexts;

    /// <summary>
    /// BMW's Check Control text for an ID, from the CCM_TEXT_TABELLE of a cluster file in the user's folder (only some
    /// clusters carry one; the IDs are shared across E-series clusters, but a text can come from another model's file).
    /// </summary>
    public string? CheckControlText(int id)
    {
        lock (_lock)
        {
            if (_ccTexts is null)
            {
                _ccTexts = [];
                foreach (var (name, path) in _files.Where(f => f.Key.StartsWith("komb", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var rows = SgbdFile.Open(path).ReadTable("CCM_TEXT_TABELLE");
                        if (rows is null) continue;
                        foreach (var row in rows)
                            if (row.TryGetValue("CC_NR", out var nr) && row.TryGetValue("CC_TEXT", out var text) &&
                                CcNumber(nr) is { } n && CleanCc(text) is { Length: > 0 } clean && !clean.StartsWith('#'))
                                _ccTexts.TryAdd(n, clean);
                    }
                    catch (Exception) { /* unreadable file: skip */ }
                }
            }
            return _ccTexts.GetValueOrDefault(id);
        }
    }

    private static int? CcNumber(string nr)
    {
        var t = nr.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return int.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : null;
        return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Joins BMW's display line breaks ("Vor- sichtig" → "Vorsichtig") and drops format placeholders.</summary>
    public static string CleanCc(string text)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(text, @"(\p{Ll})- (\p{Ll})", "$1$2");
        t = t.Replace("%s", "").Trim();
        return System.Text.RegularExpressions.Regex.Replace(t, @"\s{2,}", " ");
    }

    public OfficialEntry? Lookup(string variant, int code)
    {
        lock (_lock)
        {
            if (!_cache.TryGetValue(variant, out var table))
            {
                table = null;
                if (_files.TryGetValue(variant, out var path))
                {
                    try
                    {
                        var f = SgbdFile.Open(path);
                        table = new Dictionary<int, OfficialEntry>();
                        foreach (var name in new[] { "IORTTEXTE", "FORTTEXTE" })   // fault memory last, so it wins
                            foreach (var row in f.ReadTable(name) ?? [])
                                if (row.TryGetValue("ORT", out var ort) && row.TryGetValue("ORTTEXT", out var text) && OfficialLookup.TryParseCode(ort, out var n))
                                    table[n] = new OfficialEntry(text, null);
                    }
                    catch (Exception) { table = null; }
                }
                _cache[variant] = table;
            }
            return table?.GetValueOrDefault(code);
        }
    }
}
