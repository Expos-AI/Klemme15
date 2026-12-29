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

using System.Text.RegularExpressions;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>
/// Turns BMW's job and result names (STATUS_L_SONDE, STAT_LAMBDA_SONDE_WERT) and their German comments into
/// short English labels, and sorts readings into groups a person troubleshooting a car looks for.
/// </summary>
public static class ReadingLabels
{
    /// <summary>Groups in display order; first match on the job name (and comment) wins.</summary>
    private static readonly (string Group, Regex Match)[] Groups =
    [
        (CoreText.Key("Oxygen sensors and mixture"), R(@"L_?SONDE|LAMBDA|LSH|LSU|GEMISCH|\bLS\b|LS[ _-]?HEIZ|NERNST|\bADD\b|STATUS_ADD|STATUS_INT|ADAPTION_GEMISCH|INTEGRATOR|TRIM")),
        (CoreText.Key("Misfires and smooth running"), R(@"LAUFRUHE|\bAUSSETZER|VERBRENNUNGSAUSSETZ|\bLRP|MISFIRE|SEGMENTZEIT|\bLUR\b")),
        (CoreText.Key("VANOS and camshafts"), R(@"VANOS|NOCKEN|\bENWS|\bANWS|^NW|_NW|EXZENTER|\bVVT|VALVETRONIC|\bEXWE")),
        (CoreText.Key("Ignition and knock"), R(@"KLOPF|^KB\d|ZUEND|^ZW_|^ZS\d|IGNITION")),
        (CoreText.Key("Fuel system"), R(@"^EV\d|INJEKT|KRAFTSTOFF|^EKP|RAIL|^HDP|MENGEN|TANK|^DMTL|^TEV|EINSPRITZ")),
        (CoreText.Key("Intake, exhaust, throttle and pedal"), R(@"ABGAS|^AGK|PEDAL|FAHRERWUNSCH|LUFTFUELLUNG|DROSSEL|^DK|_DK|^PWG|^FWV|^LMM|^HFM|LUFTMASSE|SAUG|^DISA|ANSAUG|AN_LUFT|LADEDRUCK|^SDF|BOOST|WASTEGATE|^UDF|UMGEBUNGSDRUCK|^SLP|^SLV|SEKUNDAER")),
        (CoreText.Key("Switches and states"), R(@"SCHALTER|TASTER|DIGITAL|FUNKTION|BETRIEBSZUST|^STATE|^SPT$|^TTEMP|^ODS$|OELDRUCKSCH")),
        (CoreText.Key("Engine oil"), R(@"OELSTAND|OELNIVEAU|OELWECHSEL|OELQUAL|OELDRUCK|OELZUSTAND|\bOEL\b|^OEL|^ODS$")),
        (CoreText.Key("Temperatures"), R(@"TEMP|THERMOSTAT|^KFT|KUEHL|^TKA|^TOEL")),
        (CoreText.Key("Battery, alternator and power"), R(@"^UBAT|BATTERIE|SPANNUNG|^IBS|GENERATOR|DFMONITOR|STROM|^BSD|ENERGIE|KL15|KL30|KLEMME|^SR$|STARTRELAIS")),
        (CoreText.Key("Wheels, brakes and stability"), R(@"^RAD|RADGESCHW|RADDREHZ|BREMS|^BLS|^BLTS|DRUCK_HZ|GIER|QUER|LENKW|^LWS|^DSC|^ABS")),
        (CoreText.Key("Gearbox and clutch"), R(@"GETRIEBE|^GANG|^KUP|KUPPLUNG|WAHL|^EGS|WANDLER")),
        (CoreText.Key("Lights and warning lamps"), R(@"LICHT|LAMPE|LEUCHTE|BLINK|SCHEINW|XENON|^LED|^MIL$|^EML$|^FGRL")),
        (CoreText.Key("Climate, fans and comfort"), R(@"KLIMA|GEBLAESE|HEIZ|KOMPRESSOR|^KOREL|LUEFTER|^EBL|SITZ|FENSTER|SPIEGEL|TUER|^ZV_|VERRIEGEL")),
        (CoreText.Key("Counters and identification"), R(@"ZAEHLER|STUNDEN|KM_|KILOMETER|IDENT|NUMMER|VERSION|CODIER")),
    ];

    public static string OtherGroup { get; } = CoreText.Key("Other readings");

    /// <summary>Values from a reading map get a group of their own, first: they come from owners' cars, not from BMW's tables.</summary>
    public static string MapGroup { get; } = CoreText.Key("Worked out on owners' cars (experimental)");

    /// <summary>Names used in the maps that ship with Klemme15, so each has a translation.</summary>
    public static IReadOnlyList<string> MapNames { get; } =
        [CoreText.Key("Coolant temperature"), CoreText.Key("Engine speed"), CoreText.Key("Engine speed (steps of 10)")];

    public static IReadOnlyList<string> GroupOrder { get; } = [MapGroup, .. Groups.Select(g => g.Group), OtherGroup];

    public static string GroupOf(ModuleReading reading) => reading.Map is null ? GroupOf(reading.Job, reading.Comment) : MapGroup;
    public static string JobTitle(ModuleReading reading) => reading.Map is { } map ? CoreText.T(map.Name) : JobTitle(reading.Job, reading.Comment);
    public static string ResultLabel(ReadingValue value) => value.Map is { } map ? CoreText.T(map.Name) : ResultLabel(value.Name, value.Comment);

    /// <summary>Where a mapped value comes from, for the line under its name. Null for BMW's own readings.</summary>
    public static string? MapNote(MapField? map) => map is null ? null
        : map.ConfirmedOn is { Length: > 0 } car
            ? CoreText.F($"Worked out from recordings of one car ({car}). Not confirmed on a second car yet, so compare it with the gauges.")
            : CoreText.T("Not confirmed on a car yet, so compare it with the gauges.");

    public static string GroupOf(string job, string? comment)
    {
        // The job name is the most reliable signal; the description (without BMW's boilerplate) breaks ties.
        var name = System.Text.RegularExpressions.Regex.Replace(job, "^(STATUS_|STAT_)|_(WERT|TEXT)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var (group, match) in Groups)
            if (match.IsMatch(name)) return group;
        if (CleanComment(comment) is { } text)
        {
            var upper = GermanGlossary.Normalize(text).ToUpperInvariant();
            foreach (var (group, match) in Groups)
                if (match.IsMatch(upper)) return group;
        }
        return OtherGroup;
    }

    /// <summary>English title for a reading job, from BMW's comment when it translates well, else from the job name.</summary>
    public static string JobTitle(string job, string? comment)
    {
        // Values BMW never named: "STAT_0x440D_WERT".
        if (Regex.Match(job, @"^STAT_0x([0-9A-Fa-f]{4})_WERT$") is { Success: true } unnamed && CleanComment(comment) is null)
            return DbText.F("Unnamed value 0x{0}", unnamed.Groups[1].Value.ToUpperInvariant());
        var cleaned = CleanComment(comment);
        // In German, BMW's own German wording is the best label there is.
        if (cleaned is not null && DbText.Language == "de") return cleaned;
        if (cleaned is not null && GermanGlossary.Translate(cleaned) is { } en) return en;
        var fromName = FromName(Regex.Replace(job, "^STAT_|_(WERT|TEXT)$", "", RegexOptions.IgnoreCase), "STATUS_");
        // Prefer readable German over a name that is mostly abbreviations.
        return cleaned is not null && fromName.Count(char.IsUpper) > fromName.Length / 2 ? cleaned : fromName;
    }

    /// <summary>English label for one result value.</summary>
    public static string ResultLabel(string result, string? comment)
    {
        var cleaned = CleanComment(comment);
        if (cleaned is not null && cleaned.Length <= 80 && DbText.Language == "de") return cleaned;
        if (cleaned is not null && cleaned.Length <= 80 && GermanGlossary.Translate(cleaned) is { } en) return en;
        return FromName(Regex.Replace(result, "_(WERT|EINH|TEXT|INFO)(\\d*)$", " $2", RegexOptions.IgnoreCase).Trim(), "STAT_");
    }

    /// <summary>Text values ("nicht betaetigt", "Klappe offen") in English when the glossary knows them.</summary>
    public static string ValueText(string text) =>
        DbText.Language != "de" && text.Any(char.IsLetter) && GermanGlossary.Translate(text) is { } en ? en : text;

    /// <summary>Removes protocol details BMW puts in comments ("0x30C101", "$22 40 08", "KWP 2000* ...", "NO_CON ...").</summary>
    public static string? CleanComment(string? comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) return null;
        var t = comment.Trim();
        t = Regex.Replace(t, @"\b(KWP\s?2000\*?|KWP2000:?|UDS:?)\b.*$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\bNO_CON\b.*$", "");
        t = Regex.Replace(t, @"\b(ReadDataBy\w+|DynamicallyDefinedLocalIdentifier|DDLI)\b", "");
        t = Regex.Replace(t, @"\$\s?[0-9A-Fa-f]{2}\b(\s[0-9A-Fa-f]{2}\b)*", "");
        t = Regex.Replace(t, @"\b0x[0-9A-Fa-f]+\b", "");
        t = Regex.Replace(t, @"^\s*(Auslesen|Lesen)\s+(des|der|von|eines|einer)?\s*", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s+(auslesen|lesen)\s*$", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"\s{2,}", " ").Trim(' ', ':', '-', ',', '.');
        return t.Length < 3 ? null : char.ToUpperInvariant(t[0]) + t[1..];
    }

    /// <summary>"STATUS_L_SONDE_2_H" → "L sonde 2 h" with known words translated ("Lambda sensor ...").</summary>
    private static string FromName(string name, string prefix)
    {
        var n = name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? name[prefix.Length..] : name;
        var words = n.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w =>
        {
            var lower = w.ToLowerInvariant();
            if (w.Length >= 4 && DbText.Language != "de" && GermanGlossary.Translate(lower) is { } en) return en.ToLowerInvariant();
            return w.Length <= 3 ? w : lower;
        });
        var s = string.Join(' ', words).Trim();
        return s.Length == 0 ? name : char.ToUpperInvariant(s[0]) + s[1..];
    }

    private static Regex R(string pattern) => new(pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase);
}
