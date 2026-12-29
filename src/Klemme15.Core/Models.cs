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

/// <summary>Diagnostic protocol an ECU speaks natively.</summary>
public enum BusProtocol
{
    /// <summary>BMW DS2 on the K-line, 9600 baud 8E1 (E36/E38/E39/E46/E53/E83/E85).</summary>
    Ds2,

    /// <summary>KWP2000 with BMW-FAST framing on D-CAN (E6x/E7x/E8x/E9x).</summary>
    BmwFast,

    /// <summary>Generic OBD-II only (ISO 9141-2 / ISO 14230 on K-line).</summary>
    Obd2,
}

/// <summary>One control unit as described by the open database.</summary>
public sealed record EcuDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required byte Address { get; init; }
    public required BusProtocol Protocol { get; init; }

    /// <summary>
    /// DS2 modules only: the address where later versions of this module answer KWP2000 on the same K-line, for when it
    /// stays silent in DS2 (the E46's MS45 engine computer at 12, its MK60 brake computer at 29). Null when none is known.
    /// </summary>
    public byte? KwpAddress { get; init; }

    public string Category { get; init; } = "Other";

    /// <summary>EDIABAS group/variant files to try, in order (e.g. "D_0012", "D_MOTOR").</summary>
    public IReadOnlyList<string> Sgbd { get; init; } = [];

    /// <summary>Chassis codes this definition applies to (e.g. "E46", "E90").</summary>
    public IReadOnlyList<string> Chassis { get; init; } = [];

    /// <summary>
    /// EDIABAS variant names (SGBD file names, e.g. "msv70") this module can be on this chassis, most likely first.
    /// Used to pick the right official fault dictionary; the exact one is confirmed from the module's own ident when possible.
    /// </summary>
    public IReadOnlyList<string> Variants { get; init; } = [];

    /// <summary>
    /// BMW part numbers (last 7 digits) known to belong to a variant, from a cited source, for modules whose variants
    /// number their faults differently (the E46 airbag module: MRS3 and MRS4). A variant listed here but missing from
    /// the user's fault dictionaries gets no official texts rather than another variant's.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> VariantParts { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The variant this part number belongs to, per <see cref="VariantParts"/>.</summary>
    public string? VariantOfPart(string? part) =>
        part is null ? null : VariantParts.FirstOrDefault(kv => kv.Value.Contains(part)).Key;

    /// <summary>True once someone has confirmed this entry on a real car.</summary>
    public bool Verified { get; init; }

    /// <summary>True for the engine ECU, which also answers generic OBD-II requests.</summary>
    public bool IsEngine { get; init; }

    /// <summary>Approximate location on the top-view car drawing (1000 x 460, front at left).</summary>
    public SchematicPoint? Position { get; init; }

    /// <summary>Fitted only with certain options; not answering is normal.</summary>
    public bool Optional { get; init; }

    /// <summary>Id of the module this one lives inside (e.g. navigation inside the head unit).</summary>
    public string? PartOf { get; init; }

    /// <summary>When it's fitted, other names, caveats.</summary>
    public string? Note { get; init; }

    public string AddressHex => $"0x{Address:X2}";
    public override string ToString() => $"{Id} ({AddressHex})";
}

/// <summary>Identification read from an ECU. Every field is optional because ECUs differ.</summary>
public sealed record EcuIdentity
{
    public string? PartNumber { get; init; }
    public string? HardwareVersion { get; init; }
    public string? SoftwareVersion { get; init; }
    public string? CodingIndex { get; init; }
    public string? DiagnosticIndex { get; init; }
    public string? Supplier { get; init; }
    public string? ProductionDate { get; init; }
    public string? Variant { get; init; }

    /// <summary>In <see cref="Raw"/>: the address a K-line module answered KWP2000 at, after staying silent in DS2.</summary>
    public const string KwpOnKLine = "kwpOnKLine";

    /// <summary>Everything the ECU returned, for display and bug reports.</summary>
    public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();

    public string Summary
    {
        get
        {
            var parsed = string.Join("  ", new[]
            {
                Variant is null ? null : CoreText.F($"Variant {Variant}"),
                PartNumber is null ? null : CoreText.F($"Part {PartNumber}"),
                HardwareVersion is null ? null : CoreText.F($"HW {HardwareVersion}"),
                SoftwareVersion is null ? null : CoreText.F($"SW {SoftwareVersion}"),
                CodingIndex is null ? null : CoreText.F($"CI {CodingIndex}"),
                ProductionDate is null ? null : CoreText.F($"made {ProductionDate}"),
            }.Where(s => s is not null));
            if (parsed.Length > 0) return parsed;
            // Not decoded yet: show the start of the raw reply so it can be studied.
            if (Raw.TryGetValue("hex", out var hex) && hex.Length > 0)
                return "ID " + string.Join(" ", hex.Chunk(2).Take(12).Select(c => new string(c))) + (hex.Length > 24 ? " ..." : "");
            if (Raw.TryGetValue("negative", out var neg)) return CoreText.F($"Answered, ident refused ({neg})");
            return "";
        }
    }
}

public enum FaultState
{
    /// <summary>Fault is active right now.</summary>
    Present,
    /// <summary>Fault occurred earlier and is stored in memory.</summary>
    Stored,
    /// <summary>Fault seen but not yet confirmed (maturing / sporadic).</summary>
    Intermittent,
    Unknown,
}

public enum FaultSource { Bmw, Obd2 }

/// <summary>One fault memory entry.</summary>
public sealed record Fault
{
    public required string EcuId { get; init; }

    /// <summary>Display code: "2A82" for BMW codes, "P0171" for OBD-II.</summary>
    public required string Code { get; init; }

    public required FaultSource Source { get; init; }
    public FaultState State { get; init; } = FaultState.Unknown;
    public string? Description { get; init; }

    /// <summary>Practical advice (where to look, common causes), if the database has any.</summary>
    public string? Hint { get; init; }

    /// <summary>True when this code is normally harmless on its own (see the hint for when it isn't).</summary>
    public bool UsuallyHarmless { get; init; }

    /// <summary>How sure the description is: "official" (from the car's own SGBD), "high", "medium", or null for generic OBD-II text.</summary>
    public string? Confidence { get; init; }

    /// <summary>Where the description comes from (URLs for community entries).</summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    /// <summary>True for entries from the info or shadow memory rather than the fault memory.</summary>
    public bool IsInfo { get; init; }

    /// <summary>True for entries from the shadow memory (noticed, but never counted as a fault).</summary>
    public bool IsShadow { get; init; }

    /// <summary>Extra detail: frequency, symptom, mileage, raw status byte...</summary>
    public IReadOnlyDictionary<string, string> Details { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Where <see cref="Description"/> came from: "bmw-en" (BMW's English), "bmw-de" (BMW's German, untranslated),
    /// "bmw-de-glossary" (BMW's German put into English with Klemme15's glossary), "community", "obd", "klemme15-generic" (a general meaning from the code range and module), or null.
    /// </summary>
    public string? DescriptionOrigin { get; init; }

    /// <summary>The module version this fault was read from, when the module itself settled it (its part number or its own answer); else null.</summary>
    public string? ProvenVariant => Details.TryGetValue("variant", out var v) ? v : VariantConfirmed ? ModuleVariant : null;

    /// <summary>BMW's own wording for this code (often German), from the user's BMW files or the optional fault database.</summary>
    public string? OfficialText { get; init; }

    /// <summary>Which module variant the official text belongs to (e.g. "MSV70").</summary>
    public string? ModuleVariant { get; init; }

    /// <summary>True when the variant was identified from the module itself (variant name or part number), not guessed.</summary>
    public bool VariantConfirmed { get; init; }

    /// <summary>Where the official text came from ("your BMW files", "bmw-unified-db").</summary>
    public string? OfficialSource { get; init; }

    /// <summary>Different meanings of the same code on other possible module variants ("MSV80: ...").</summary>
    public IReadOnlyList<string> Alternatives { get; init; } = [];

    /// <summary>The English meaning when <see cref="Description"/> is shown in another language (null otherwise).</summary>
    public string? EnglishDescription { get; init; }

    /// <summary>Everything that says what the fault is, for keyword matching in any language: the meaning, its English and BMW's wording.</summary>
    public string MatchText => string.Join(" | ", new[] { Description, EnglishDescription, OfficialText }.Where(t => t is not null));

    public string DisplayDescription => Description ?? CoreText.T("No description in database yet (please contribute one)");

    /// <summary><see cref="DisplayDescription"/> for reading: the ". Tip: " that marks the advice is in the app's language too.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ShownDescription => DisplayDescription.Replace(". Tip: ", $". {CoreText.T("Tip")}: ", StringComparison.Ordinal);

    /// <summary>"Shadow / Info memory" for background entries, otherwise the fault state.</summary>
    public string MemoryLabel => IsInfo || IsShadow ? CoreText.T(InfoMemoryLabel) : State switch
    {
        FaultState.Present => CoreText.T("Present"),
        FaultState.Stored => CoreText.T("Stored"),
        FaultState.Intermittent => CoreText.T("Intermittent"),
        _ => CoreText.T(State.ToString()),
    };

    public static readonly string InfoMemoryLabel = CoreText.Key("Shadow / Info memory");
}

public enum EcuScanStatus { Ok, Faults, NoResponse, Error, Skipped }

public sealed record EcuScanResult
{
    public required EcuDefinition Ecu { get; init; }
    public required EcuScanStatus Status { get; init; }
    public EcuIdentity? Identity { get; init; }
    public IReadOnlyList<Fault> Faults { get; init; } = [];
    public string? Error { get; init; }

    /// <summary>Non-fatal remark, e.g. "fault memory needs EDIABAS mode for this module".</summary>
    public string? Note { get; init; }

    /// <summary>
    /// The module answered but its fault memory couldn't be read (no decoder for it without BMW files). Its fault list
    /// is empty because nothing was read, not because nothing is stored: never show it as "no faults" (issue #40, an
    /// E46 airbag module with its warning light on).
    /// </summary>
    public bool FaultsUnread { get; init; }

    public TimeSpan Elapsed { get; init; }
}

public sealed record VehicleScanResult
{
    public required DateTimeOffset Started { get; init; }
    public required string Backend { get; init; }
    public string? Vin { get; init; }
    public string? Chassis { get; init; }
    public bool? IgnitionOn { get; init; }
    public required IReadOnlyList<EcuScanResult> Ecus { get; init; }
    public TimeSpan Elapsed { get; init; }
    public bool Cancelled { get; init; }

    /// <summary>Battery voltage measured before the scan, if the car reports it.</summary>
    public double? BatteryVoltage { get; init; }

    /// <summary>Check Control (dash) messages the cluster reported: the active ones first, then its history.</summary>
    public IReadOnlyList<CheckControlMessage> CheckControl { get; init; } = [];

    /// <summary>Why the Check Control list couldn't be read, if it couldn't (null when read, or not attempted).</summary>
    public string? CheckControlNote { get; init; }

    public int ActiveCheckControl => CheckControl.Count(m => m.Active);

    /// <summary>The cluster's warning history told as events (null when the cluster gave no history).</summary>
    public CarStoryResult? Story { get; init; }

    /// <summary>Trends across earlier scans of this car on this computer (null when there is no history).</summary>
    public HealthSummary? Health { get; init; }

    public int RespondingEcus => Ecus.Count(e => e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults);

    /// <summary>
    /// Says how many of the modules that didn't answer are extras not every car has (navigation, phone, park distance
    /// control), so an owner isn't left wondering what's wrong with them. Null when none of them are.
    /// </summary>
    public string? SilentExtrasNote
    {
        get
        {
            var silent = Ecus.Where(e => e.Status == EcuScanStatus.NoResponse).ToList();
            var extras = silent.Count(e => e.Ecu.Optional);
            if (extras == 0) return null;
            if (extras == silent.Count)
                return silent.Count == 1 ? CoreText.T("The one that didn't answer is an extra not every car has.") : CoreText.F($"The {silent.Count} that didn't answer are all extras not every car has.");
            var others = silent.Where(e => !e.Ecu.Optional).Select(e => e.Ecu.Name).ToList();
            return others.Count == 1 ? CoreText.F($"{extras} of the {silent.Count} that didn't answer are extras not every car has; the other is {others[0]}.")
                : CoreText.F($"{extras} of the {silent.Count} that didn't answer are extras not every car has; the others are {string.Join(", ", others)}.");
        }
    }

    /// <summary>Modules that answered but whose fault memory couldn't be read.</summary>
    public int UnreadEcus => Ecus.Count(e => e.FaultsUnread && e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults);

    /// <summary>One sentence about the modules whose faults weren't read, or null when every answering module was read.</summary>
    public string? UnreadNote => UnreadEcus switch
    {
        0 => null,
        1 => CoreText.T("1 module answered but its fault memory couldn't be read, so its faults aren't shown: without BMW files Klemme15 can't decode it yet, and EDIABAS mode reads it in full. A warning light for it can still mean a stored fault."),
        var n => CoreText.F($"{n} modules answered but their fault memory couldn't be read, so their faults aren't shown: without BMW files Klemme15 can't decode them yet, and EDIABAS mode reads them in full. A warning light for one of them can still mean a stored fault."),
    };
    public int TotalFaults => Ecus.Sum(e => e.Faults.Count(f => !f.IsInfo));
    public int InfoEntries => Ecus.Sum(e => e.Faults.Count(f => f.IsInfo));
}

/// <summary>A value that can be read live (RPM, coolant temperature, ...).</summary>
public sealed record LiveParameter
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Unit { get; init; } = "";

    /// <summary>Backend-specific locator, e.g. "obd:0C" or "ediabas:D_0012/STATUS_MOTORDREHZAHL/STAT_MOTORDREHZAHL_WERT".</summary>
    public required string Source { get; init; }

    public double? Min { get; init; }
    public double? Max { get; init; }
}

public sealed record LiveValue(LiveParameter Parameter, double? Value, string? Text, DateTimeOffset Timestamp)
{
    public string Display => Value is { } v ? $"{v:0.##} {Parameter.Unit}".Trim() : Text ?? "--";
}

/// <summary>A point on the 1000 x 460 top-view car drawing (front at left, driver side at bottom).</summary>
public readonly record struct SchematicPoint(double X, double Y);

/// <summary>Something on the car a fault can come from, e.g. "Cylinder 3" or "Thermostat".</summary>
public sealed record CarComponent(string Id, string Name, SchematicPoint Position);

/// <summary>A fault the demo car carries.</summary>
public sealed record DemoFault
{
    public required string ModuleId { get; init; }

    /// <summary>"P0171" for OBD-II, or a 4-digit hex BMW-format code.</summary>
    public required string Code { get; init; }

    public bool Present { get; init; }

    /// <summary>Description for made-up BMW-format demo codes.</summary>
    public string? Text { get; init; }

    /// <summary>Component id the fault points at on the drawing.</summary>
    public string? Component { get; init; }

    public bool IsObd => Code.Length == 5 && char.IsLetter(Code[0]);
}

/// <summary>One model within a family, e.g. the E90 335i.</summary>
public sealed record VehicleModel
{
    public required string Id { get; init; }
    public required string FamilyId { get; init; }
    public required string Name { get; init; }
    public string Body { get; init; } = "";
    public string Years { get; init; } = "";
    public string Engine { get; init; } = "";
    public string Drive { get; init; } = "";

    /// <summary>Modules the demo car of this model has fitted.</summary>
    public IReadOnlyList<string> ModuleIds { get; init; } = [];

    public IReadOnlyList<DemoFault> DemoFaults { get; init; } = [];

    /// <summary>Check Control IDs the demo car's cluster shows (the dash triangle without a fault code).</summary>
    public IReadOnlyList<int> DemoCheckControl { get; init; } = [];

    /// <summary>Engine code from <see cref="Engine"/>, e.g. "N52", "N54", "M54".</summary>
    public string? EngineCode =>
        System.Text.RegularExpressions.Regex.Match(Engine, @"^[NMS]\d{2}[A-Z]{0,2}") is { Success: true } m ? m.Value : null;

    /// <summary>
    /// BMW-style engine code with fuel and size, e.g. "N52B30" (petrol, 3.0 L) or "M57D30" (diesel), so baselines for
    /// a 2.5 L and a 3.0 L N52 are kept apart. Null when the engine text doesn't say.
    /// </summary>
    public string? FullEngineCode
    {
        get
        {
            if (EngineCode is not { } code) return null;
            var size = System.Text.RegularExpressions.Regex.Match(Engine, @"(\d)\.(\d)\s*L");
            if (!size.Success) return code;
            return $"{code}{(IsDiesel ? 'D' : 'B')}{size.Groups[1].Value}{size.Groups[2].Value}";
        }
    }

    /// <summary>A diesel engine (M47, M57, M67, N47, N57, or "diesel" in the engine text).</summary>
    public bool IsDiesel => EngineCode is "M47" or "M57" or "M67" or "N47" or "N57" || Engine.Contains("diesel", StringComparison.OrdinalIgnoreCase);

    public int IdleRpm { get; init; } = 700;
    public bool Turbo { get; init; }
}

/// <summary>A chassis family that shares modules and protocols, e.g. E46 or E9x.</summary>
public sealed record VehicleFamily(string Id, string Name, string Years, string Cable, IReadOnlyList<EcuDefinition> Modules, IReadOnlyList<VehicleModel> Models)
{
    /// <summary>A note for families that are still being mapped with testers (shown in the Garage), or null.</summary>
    public string? Note { get; init; }

    /// <summary>The model by its id or name. Where one entry covers several ("316i / 318i / 320i"), any of them finds it.</summary>
    public VehicleModel? FindModel(string? wanted)
    {
        bool Is(string s) => s.Equals(wanted, StringComparison.OrdinalIgnoreCase);
        return Models.FirstOrDefault(m => Is(m.Id) || Is(m.Name))
            ?? Models.FirstOrDefault(m => m.Name.Split(" / ").Any(Is));
    }

    /// <summary>In beta: not yet tested on a real car.</summary>
    public bool IsBeta => Note is not null;
}

/// <summary>What to tell an owner before clearing faults.</summary>
public static class ClearAdvice
{
    /// <summary>
    /// Shown before an engine computer's faults are cleared. The owner in issue #40 reported the engine stopping when
    /// faults were cleared with it running.
    /// </summary>
    public const string EngineOff =
        "Switch the engine off and leave the ignition on first: an E46 owner's engine stopped when its faults were cleared with it running.";
}
