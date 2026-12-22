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

using System.Reflection;
using System.Text.Json;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>One step of a troubleshooting guide.</summary>
/// <param name="Text">What to do or check, in plain words.</param>
/// <param name="Module">Short module name whose readings help ("DME", "DSC"), or null.</param>
/// <param name="Readings">Search text for the Readings page ("trim", "VANOS"), used with <see cref="Module"/>.</param>
/// <param name="Live">True when the generic Live data page shows what this step needs.</param>
/// <param name="Engines">Only for these engines (e.g. "N54"); empty for all.</param>
/// <param name="Service">Id of the service function this step needs (db/service.json), shown as a shortcut; or null.</param>
public sealed record GuideStep(string Text, string? Module, string? Readings, bool Live, IReadOnlyList<string> Engines, string? Service = null);

/// <summary>A troubleshooting guide for a family of faults (lean mixture, misfire, VANOS...).</summary>
public sealed record Guide(
    string Id,
    string Title,
    string Summary,
    IReadOnlyList<string> Safety,
    IReadOnlyList<GuideStep> Steps,
    IReadOnlyList<string> ObdCodes,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> Modules,
    IReadOnlyList<string>? Sources = null,
    IReadOnlyList<string>? Faults = null)
{
    /// <summary>
    /// Exact faults this guide is for, as "module id/code" ("E46.GM5/3D"), or "module id/variant/code" when the
    /// module's variants number their faults differently ("E46.MRS/MRS3/1A"). An exact fault wins over keywords.
    /// </summary>
    public IReadOnlyList<string> FaultList => Faults ?? [];

    /// <summary>True when this guide names this exact fault.</summary>
    public bool IsFor(Fault fault)
    {
        var variant = fault.ProvenVariant;
        // EDIABAS mode writes an older module's one-byte code with four digits (003D).
        bool Same(string code) => code.Equals(fault.Code, StringComparison.OrdinalIgnoreCase)
            || code.Length == 2 && fault.Code.Length == 4 && fault.Code.StartsWith("00", StringComparison.Ordinal) && fault.Code.EndsWith(code, StringComparison.OrdinalIgnoreCase);
        return FaultList.Any(f => f.Split('/') switch
        {
            [var ecu, var code] => ecu.Equals(fault.EcuId, StringComparison.OrdinalIgnoreCase) && Same(code),
            [var ecu, var vr, var code] => ecu.Equals(fault.EcuId, StringComparison.OrdinalIgnoreCase) && Same(code)
                                           && vr.Equals(variant, StringComparison.OrdinalIgnoreCase),
            _ => false,
        });
    }

    /// <summary>Where the guide's facts come from.</summary>
    public IReadOnlyList<string> SourceList => Sources ?? [];

    /// <summary>A reference guide (no codes or keywords): only listed in the guide library, never attached to a fault.</summary>
    public bool ReferenceOnly => ObdCodes.Count == 0 && Keywords.Count == 0 && FaultList.Count == 0;

    /// <summary>Steps that apply to this engine (all steps when the engine is unknown).</summary>
    public IReadOnlyList<GuideStep> StepsFor(string? engine) =>
        Steps.Where(s => s.Engines.Count == 0 || engine is null
                         || s.Engines.Any(e => engine.StartsWith(e, StringComparison.OrdinalIgnoreCase))).ToList();
}

/// <summary>
/// Klemme15's own troubleshooting guides (db/guides.json, written by contributors). A guide is offered for a fault
/// when its OBD-II code is listed, or when the fault's meaning mentions one of the guide's keywords.
/// </summary>
public sealed class GuideLibrary
{
    private readonly List<Guide> _guides;

    private GuideLibrary(List<Guide> guides) => _guides = guides;

    public IReadOnlyList<Guide> All => _guides;

    public static GuideLibrary Load() => Load("guides.json", "guides");

    /// <summary>The multimeter checks (db/checks.json): same shape as guides, offered alongside them.</summary>
    public static GuideLibrary LoadChecks() => Load("checks.json", "checks");

    private static GuideLibrary Load(string file, string root)
    {
        using var doc = DbText.OpenBuiltIn(file);
        if (doc is null) return new GuideLibrary([]);
        static IReadOnlyList<string> List(JsonElement e, string name) =>
            e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
        var guides = doc.RootElement.GetProperty(root).EnumerateArray().Select(g => new Guide(
            g.GetProperty("id").GetString()!,
            g.GetProperty("title").GetString()!,
            g.GetProperty("summary").GetString()!,
            List(g, "safety"),
            g.GetProperty("steps").EnumerateArray().Select(s => new GuideStep(
                s.GetProperty("text").GetString()!,
                s.TryGetProperty("module", out var m) ? m.GetString() : null,
                s.TryGetProperty("readings", out var r) ? r.GetString() : null,
                s.TryGetProperty("live", out var l) && l.ValueKind == JsonValueKind.True,
                List(s, "engines"),
                s.TryGetProperty("service", out var sv) ? sv.GetString() : null)).ToList(),
            List(g, "obd").Select(c => c.ToUpperInvariant()).ToList(),
            List(g, "keywords").Select(k => k.ToLowerInvariant()).ToList(),
            List(g, "modules"),
            List(g, "sources"),
            List(g, "faults"))).ToList();
        return new GuideLibrary(guides);
    }

    private static readonly Dictionary<string, System.Text.RegularExpressions.Regex> Patterns = new();

    /// <summary>"lean" matches the whole word only; "*raddrehzahl*" also inside longer (compound) words.</summary>
    private static System.Text.RegularExpressions.Regex KeywordRegex(string keyword)
    {
        lock (Patterns)
        {
            if (Patterns.TryGetValue(keyword, out var r)) return r;
            var core = System.Text.RegularExpressions.Regex.Escape(keyword.Trim('*'));
            var pattern = (keyword.StartsWith('*') ? "" : @"(?<![\p{L}\d])") + core + (keyword.EndsWith('*') ? "" : @"(?![\p{L}\d])");
            return Patterns[keyword] = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        }
    }

    /// <summary>The best guide for a fault, or null. An exact OBD-II code wins over a keyword match.</summary>
    public Guide? For(Fault fault, EcuDefinition ecu)
    {
        var module = ecu.Id.Split('.').Last();
        bool ModuleOk(Guide g) => g.Modules.Count == 0 || g.Modules.Contains(module, StringComparer.OrdinalIgnoreCase);

        if (fault.Source == FaultSource.Obd2)
            if (_guides.FirstOrDefault(g => g.ObdCodes.Contains(fault.Code.ToUpperInvariant())) is { } byCode) return byCode;
        if (_guides.FirstOrDefault(g => g.IsFor(fault)) is { } exact) return exact;

        var text = fault.MatchText.ToLowerInvariant();
        if (text.Length == 0) return null;
        return _guides
            .Where(ModuleOk)
            .Select(g => (g, hits: g.Keywords.Count(k => KeywordRegex(k).IsMatch(text))))
            .Where(x => x.hits > 0)
            .OrderByDescending(x => x.hits)
            .Select(x => x.g)
            .FirstOrDefault();
    }
}
