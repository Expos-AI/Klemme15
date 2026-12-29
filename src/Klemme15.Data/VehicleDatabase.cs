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
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Klemme15.Core;

namespace Klemme15.Data;

/// <summary>Where on the car drawing a fault points, and what to check there.</summary>
public sealed record FaultLocation(SchematicPoint Position, string Title, bool IsComponent);

/// <summary>
/// Loads the built-in community database, then layers any JSON files found in a user folder on top,
/// so people can add or fix entries without rebuilding the app.
/// </summary>
public sealed class VehicleDatabase : IFaultCodeDatabase, IFaultCodeDetails, IFaultDescriber, ICheckControlCatalog
{
    private readonly List<IOfficialFaultSource> _official = [];

    /// <summary>Official fault dictionaries the user has made available (their BMW files, a downloaded database), checked in order.</summary>
    public IReadOnlyList<IOfficialFaultSource> OfficialSources => _official;

    private GuideLibrary? _guides;

    /// <summary>Measurement tables from the optional full database download, used for native module readings.</summary>
    public IMeasurementTables? Measurements { get; set; }

    private static readonly Lazy<IReadOnlyList<ReadingMap>> ShippedMaps = new(() =>
    {
        var assembly = Assembly.GetExecutingAssembly();
        var maps = new List<ReadingMap>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("Klemme15.ReadingMaps.", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            maps.AddRange(Core.ReadingMaps.Load(reader.ReadToEnd()));
        }
        return maps;
    });

    /// <summary>The reading maps that ship with Klemme15 (docs/reading-maps), each for one module version.</summary>
    public IReadOnlyList<ReadingMap> ReadingMaps { get; init; } = ShippedMaps.Value;

    /// <summary>Klemme15's troubleshooting guides (db/guides.json).</summary>
    public GuideLibrary Guides => _guides ??= GuideLibrary.Load();

    private IReadOnlyList<DiagnosticChain>? _chains;

    /// <summary>Community diagnostic chains (db/chains.json). Chains that don't validate are left out and listed in LoadWarnings.</summary>
    public IReadOnlyList<DiagnosticChain> Chains
    {
        get
        {
            if (_chains is not null) return _chains;
            if (DbText.ReadBuiltIn("chains.json") is not { } json) return _chains = [];
            var (chains, problems) = ChainLoader.Load(json);
            foreach (var p in problems) _warnings.Add($"chains.json: {p}");
            return _chains = chains;
        }
    }

    private IReadOnlyList<BaselineProfile>? _baselines;

    /// <summary>"Known good" baselines shipped with Klemme15 (db/baselines.json). Profiles that don't validate are skipped.</summary>
    public IReadOnlyList<BaselineProfile> Baselines
    {
        get
        {
            if (_baselines is not null) return _baselines;
            using var doc = DbText.OpenBuiltIn("baselines.json");
            if (doc is null) return _baselines = [];
            var list = new List<BaselineProfile>();
            foreach (var item in doc.RootElement.EnumerateArray())
                if (BaselineProfile.Parse(item.GetRawText()) is { } profile) list.Add(profile);
                else _warnings.Add($"baselines.json: a profile didn't validate ({(item.TryGetProperty("id", out var id) ? id.GetString() : "no id")})");
            return _baselines = list;
        }
    }

    /// <summary>The chains offered for a fault code (BMW or OBD-II).</summary>
    /// <param name="model">The car, when known: chains for other engines are left out.</param>
    public IEnumerable<DiagnosticChain> ChainsFor(string code, VehicleModel? model = null) =>
        Chains.Where(c => c.Faults.Contains(code, StringComparer.OrdinalIgnoreCase) && c.NotForEngine(model) is null);

    private IReadOnlyList<RetrofitGuide>? _retrofits;

    /// <summary>What common swaps and retrofits need (db/retrofits.json).</summary>
    public IReadOnlyList<RetrofitGuide> Retrofits
    {
        get
        {
            if (_retrofits is not null) return _retrofits;
            using var doc = DbText.OpenBuiltIn("retrofits.json");
            if (doc is null) return _retrofits = [];
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            return _retrofits = doc.RootElement.GetProperty("retrofits").EnumerateArray()
                .Select(e => e.Deserialize<RetrofitGuide>(options)).OfType<RetrofitGuide>().ToList();
        }
    }

    private GuideLibrary? _checks;

    /// <summary>Multimeter checks (db/checks.json), offered on faults next to the troubleshooting guide.</summary>
    public GuideLibrary Checks => _checks ??= GuideLibrary.LoadChecks();

    private ServiceLibrary? _service;

    /// <summary>Klemme15's service functions (db/service.json).</summary>
    public ServiceLibrary Service => _service ??= ServiceLibrary.Load();

    private Klemme15.Core.Coding.VerifiedCodingLibrary? _verifiedCoding;

    /// <summary>Where this database reads user overrides from (set when it was loaded).</summary>
    public string OverrideFolder { get; private set; } = UserFolder;

    /// <summary>
    /// Community-verified coding maps (the embedded db/coding-verified.json plus any the user dropped in their override
    /// folder, whose entries are appended). Lets the comfort toggles work on a matching module without NCS data.
    /// </summary>
    public Klemme15.Core.Coding.VerifiedCodingLibrary VerifiedCoding => _verifiedCoding ??= LoadVerifiedCoding();

    private Klemme15.Core.Coding.VerifiedCodingLibrary LoadVerifiedCoding()
    {
        string? shipped = null;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Klemme15.Data.coding-verified.json"))
            if (stream is not null) { using var reader = new StreamReader(stream); shipped = reader.ReadToEnd(); }
        static string? Read(string path) { try { return File.Exists(path) ? File.ReadAllText(path) : null; } catch (IOException) { return null; } }
        var maps = new List<CodingMapEntry>();
        void Add(string? json, CodingMapOrigin origin)
        {
            foreach (var e in Klemme15.Core.Coding.VerifiedCodingLibrary.Load(json).Entries) maps.Add(new(e, origin));
        }
        // Order matters: for the same module, the first map that has an option wins (shipped, then downloaded, then yours).
        Add(shipped, CodingMapOrigin.Shipped);
        Add(Read(Path.Combine(OverrideFolder, CommunityMapsFile)), CodingMapOrigin.Downloaded);
        Add(Read(Path.Combine(OverrideFolder, "coding-verified.json")), CodingMapOrigin.Yours);
        _codingMaps = maps;
        return Klemme15.Core.Coding.VerifiedCodingLibrary.FromEntries(maps.Select(m => m.Map));
    }

    private IReadOnlyList<CodingMapEntry>? _codingMaps;

    /// <summary>Every coding map Klemme15 knows, with where it came from (for the library on the Coding page).</summary>
    public IReadOnlyList<CodingMapEntry> CodingMaps
    {
        get { _ = VerifiedCoding; return _codingMaps ?? []; }
    }

    public const string CommunityMapsFile = "coding-community.json";

    /// <summary>The project's releases, newest first.</summary>
    public const string ReleasesApi = "https://api.github.com/repos/Expos-AI/Klemme15/releases?per_page=5";
    public const string CommunityMapsAsset = "coding-verified.json";

    /// <summary>
    /// Fetches the community coding maps from the newest published release (only when the user asks), not from the
    /// main branch: a change only reaches anyone once a release is built, and the file must match the checksum
    /// published with that release. Nothing is applied here; <see cref="ApplyCommunityMaps"/> does that once the owner
    /// has seen what changed. Only well-formed maps for modules Klemme15 may code are kept.
    /// </summary>
    public async Task<CommunityMapsUpdate> FetchCommunityMapsAsync(HttpClient? http = null, CancellationToken ct = default)
    {
        var own = http is null;
        http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ReleasesApi);
            req.Headers.UserAgent.ParseAdd("Klemme15");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            string? tag = null, mapsUrl = null, sumsUrl = null;
            foreach (var release in doc.RootElement.EnumerateArray())
            {
                if (release.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                string? maps = null, sums = null;
                foreach (var asset in release.GetProperty("assets").EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString();
                    var url = asset.GetProperty("browser_download_url").GetString();
                    if (name == CommunityMapsAsset) maps = url;
                    else if (name == "SHA256SUMS.txt") sums = url;
                }
                if (maps is null || sums is null) continue;   // releases from before maps were published with them
                (tag, mapsUrl, sumsUrl) = (release.GetProperty("tag_name").GetString(), maps, sums);
                break;
            }
            if (mapsUrl is null || sumsUrl is null || !IsReleaseFile(mapsUrl) || !IsReleaseFile(sumsUrl))
                throw new DiagnosticException(CoreText.T("No release has published the community maps yet. Try again after the next update."));

            var bytes = await http.GetByteArrayAsync(mapsUrl, ct);
            if (bytes.Length > 4 << 20) throw new DiagnosticException(CoreText.T("The community maps file is larger than it should be, so it wasn't used."));
            var sumsText = await http.GetStringAsync(sumsUrl, ct);
            var expected = sumsText.Split('\n').Select(l => l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .FirstOrDefault(p => p.Length == 2 && p[1].TrimStart('*') == CommunityMapsAsset)?[0];
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            if (expected is null || !actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new DiagnosticException(CoreText.T("The downloaded community maps don't match the checksum published with the release, so they weren't used."));

            var downloaded = Klemme15.Core.Coding.VerifiedCodingLibrary.Load(System.Text.Encoding.UTF8.GetString(bytes)).Entries;
            return CommunityMapsUpdate.Compare(tag ?? "", downloaded, CurrentCommunityMaps());
        }
        finally
        {
            if (own) http.Dispose();
        }
    }

    private static bool IsReleaseFile(string url) =>
        url.StartsWith("https://github.com/Expos-AI/Klemme15/releases/download/", StringComparison.Ordinal);

    private IReadOnlyList<Klemme15.Core.Coding.VerifiedCoding> CurrentCommunityMaps()
    {
        var path = Path.Combine(OverrideFolder, CommunityMapsFile);
        try { return File.Exists(path) ? Klemme15.Core.Coding.VerifiedCodingLibrary.Load(File.ReadAllText(path)).Entries : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DiagnosticException or System.Text.Json.JsonException) { return []; }
    }

    /// <summary>Uses the maps the owner agreed to, after seeing what changed.</summary>
    public void ApplyCommunityMaps(CommunityMapsUpdate update)
    {
        Directory.CreateDirectory(OverrideFolder);
        File.WriteAllText(Path.Combine(OverrideFolder, CommunityMapsFile), Klemme15.Core.Coding.CodingLearner.ToFileJson(update.Maps));
        _verifiedCoding = null;
        _codingMaps = null;
    }

    /// <summary>
    /// Adds maps from a file someone shared (the JSON from "Share this map", a single entry or a whole file). Only well-formed
    /// maps for modules Klemme15 may code are taken. Returns how many were added.
    /// </summary>
    public int ImportCodingMaps(string json)
    {
        var trimmed = json.Trim();
        var maps = Klemme15.Core.Coding.VerifiedCodingLibrary.Load(trimmed.StartsWith('{') && !trimmed.Contains("\"entries\"") ? $"[{trimmed}]" : trimmed).Entries;
        foreach (var m in maps) SaveUserCoding(m with { Source = m.Source ?? "imported" });
        return maps.Count;
    }

    /// <summary>
    /// Saves a map the user verified or taught Klemme15 on their own car into coding-verified.json in their override
    /// folder (merged by module), so the options work from now on. Returns the file's path.
    /// </summary>
    public string SaveUserCoding(Klemme15.Core.Coding.VerifiedCoding entry)
    {
        var path = Path.Combine(OverrideFolder, "coding-verified.json");
        var existing = File.Exists(path) ? Klemme15.Core.Coding.VerifiedCodingLibrary.Load(File.ReadAllText(path)).Entries : [];
        var merged = Klemme15.Core.Coding.CodingLearner.Merge(existing, entry);
        Directory.CreateDirectory(OverrideFolder);
        File.WriteAllText(path, Klemme15.Core.Coding.CodingLearner.ToFileJson(merged));
        _verifiedCoding = null;   // reload with the new entry
        _codingMaps = null;
        return path;
    }

    /// <summary>Replaces the official sources (e.g. after the user downloads a database or picks their BMW folder).</summary>
    public void SetOfficialSources(IEnumerable<IOfficialFaultSource> sources)
    {
        _official.Clear();
        _official.AddRange(sources);
        CheckControl.SetOfficialSources(_official.OfType<ICheckControlTextSource>());
    }

    private CheckControlCatalog? _checkControl;

    /// <summary>The Check Control (dash message) list: db/check-control.json plus the user's override.</summary>
    public CheckControlCatalog CheckControl
    {
        get
        {
            if (_checkControl is null)
            {
                _checkControl = CheckControlCatalog.Load(OverrideFolder);
                _checkControl.SetOfficialSources(_official.OfType<ICheckControlTextSource>());
            }
            return _checkControl;
        }
    }

    public CheckControlInfo? LookupCheckControl(int id) => CheckControl.LookupCheckControl(id);
    public (string Text, string Source)? OfficialCheckControlText(int id) => CheckControl.OfficialCheckControlText(id);

    private static readonly string[] Files = ["modules.json", "obd-generic.json", "obd-codes.json", "bmw-codes.json", "components.json", "vehicles.json"];

    private readonly Dictionary<string, EcuDefinition> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, string? Hint)> _obd = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<BmwCodeEntry>> _bmw = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One researched meaning of a BMW code; <see cref="Engines"/> limits it to certain engines.</summary>
    private sealed record BmwCodeEntry(string Text, string? Hint, string? Component, string? Confidence, IReadOnlyList<string> Sources, IReadOnlyList<string>? Engines, bool Harmless = false,
        IReadOnlyList<string>? Variants = null)
    {
        /// <summary>
        /// A meaning written for certain module versions is only for a module known to be one of them. The E46's engine
        /// computers reuse every number: the MS42's A8 is a stuck thermostat, the MS43's isn't.
        /// </summary>
        public bool IsFor(string? variant) => Variants is null || variant is not null && Variants.Contains(variant, StringComparer.OrdinalIgnoreCase);
    }
    private readonly Dictionary<string, CarComponent> _components = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(Regex Match, string Component)> _rules = [];
    private readonly List<VehicleFamily> _vehicles = [];
    private readonly List<string> _warnings = [];

    public IReadOnlyList<VehicleFamily> Vehicles => _vehicles;
    public IReadOnlyCollection<EcuDefinition> Modules => _modules.Values;
    public IReadOnlyCollection<CarComponent> Components => _components.Values;
    public IReadOnlyList<string> LoadWarnings => _warnings;

    /// <summary>Default per-user override folder, e.g. %APPDATA%/Klemme15/db.</summary>
    public static string UserFolder
    {
        get
        {
            var appData = AppFolder.Parent;
            var current = Path.Combine(appData, "Klemme15", "db");
            var legacy = Path.Combine(appData, "OpenHood", "db");   // before the rename
            return !Directory.Exists(current) && Directory.Exists(legacy) ? legacy : current;
        }
    }

    public static VehicleDatabase Load(string? overrideFolder = null)
    {
        var db = new VehicleDatabase { OverrideFolder = overrideFolder ?? UserFolder };
        foreach (var name in Files)
        {
            db.LoadEmbedded(name);
            var path = Path.Combine(overrideFolder ?? UserFolder, name);
            if (File.Exists(path))
            {
                try { db.Apply(name, File.ReadAllText(path)); }
                catch (Exception e) { db._warnings.Add($"{path}: {e.Message}"); }
            }
        }
        return db;
    }

    public VehicleFamily? FindVehicle(string id) =>
        _vehicles.FirstOrDefault(v => v.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public VehicleModel? FindModel(string id) =>
        _vehicles.SelectMany(v => v.Models).FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public VehicleFamily? FamilyOf(VehicleModel model) => FindVehicle(model.FamilyId);

    public CarComponent? FindComponent(string id) => _components.GetValueOrDefault(id);

    /// <summary>Addresses worth probing for modules this family's database doesn't list (skips functional/tester addresses).</summary>
    public static IReadOnlyList<byte> UnlistedAddresses(VehicleFamily family) =>
        Enumerable.Range(0, 0xF0).Select(i => (byte)i)
            .Where(a => a != 0xDF && family.Modules.All(m => m.Address != a))
            .ToList();

    public string? DescribeObd(string code) => DescribeObd(code, false);

    /// <summary>An OBD-II meaning; <paramref name="local"/> gives it in the database language (see <see cref="DbText"/>).</summary>
    private string? DescribeObd(string code, bool local)
    {
        string Tx(string s) => local ? DbText.T(s) : s;
        // ". Tip: " stays as it is in every language: the Faults page splits the tip off at it.
        if (_obd.TryGetValue(code, out var entry))
            return entry.Hint is null ? Tx(entry.Text) : $"{Tx(entry.Text)}. Tip: {Tx(entry.Hint)}";
        return Tx(ObdCodes.Fallback(code));
    }

    public string? DescribeBmw(string ecuId, string code) => LookupBmw(ecuId, code)?.Text;

    public CodeInfo? LookupBmw(string ecuId, string code) => LookupBmw(ecuId, code, null);

    /// <summary>
    /// Looks up a BMW code, preferring the meaning recorded for this engine. If the only meaning on file
    /// is for a different engine, it is returned with a warning, because engine computers reuse numbers.
    /// </summary>
    public CodeInfo? LookupBmw(string ecuId, string code, string? engine) => LookupBmw(ecuId, code, engine, false, null);

    private CodeInfo? LookupBmw(string ecuId, string code, string? engine, bool local, string? variant)
    {
        string? Tx(string? s) => local ? DbText.T(s) : s;
        var list = MeaningsFor(ecuId, code, variant);
        if (list.Count == 0) return null;
        static bool Matches(BmwCodeEntry e, string eng) => e.Engines!.Any(x => eng.StartsWith(x, StringComparison.OrdinalIgnoreCase) || x.StartsWith(eng, StringComparison.OrdinalIgnoreCase));
        var pick = engine is not null ? list.FirstOrDefault(e => e.Engines is not null && Matches(e, engine)) : null;
        pick ??= list.FirstOrDefault(e => e.Engines is null);
        var text = Tx(pick?.Text);
        if (pick is null)
        {
            pick = list[0];
            var engines = string.Join("/", pick.Engines!);
            text = engine is null
                ? Format(local, "{0} (meaning recorded for {1} engines)", Tx(pick.Text), engines)
                : Format(local, "{0} (meaning recorded for {1}; may differ on your {2})", Tx(pick.Text), engines, engine);
        }
        return new CodeInfo(text!, Tx(pick.Hint), pick.Confidence, pick.Sources, pick.Component, pick.Harmless);
    }

    /// <summary>
    /// The researched meanings that apply to this module: its own, or, once the module has proven its version, those of
    /// the same version in another K-line family (an MS43 is the same computer in an E46 and an E39).
    /// </summary>
    private List<BmwCodeEntry> MeaningsFor(string ecuId, string code, string? variant)
    {
        _modules.TryGetValue(ecuId, out var ecu);
        // EDIABAS mode writes a DS2 module's one-byte code with four digits (00A8), the K-line reading with two (A8).
        if (ecu?.Protocol == BusProtocol.Ds2 && code.Length == 4 && code.StartsWith("00", StringComparison.Ordinal)
            && !_bmw.ContainsKey($"{ecuId}/{code}")) code = code[2..];
        var own = _bmw.TryGetValue($"{ecuId}/{code}", out var all) ? all.Where(e => e.IsFor(variant)).ToList() : [];
        if (own.Count > 0 || variant is null || ecu?.Protocol != BusProtocol.Ds2) return own;
        var kind = ecuId[ecuId.IndexOf('.')..];
        return _modules.Values.Where(m => m.Protocol == BusProtocol.Ds2 && m.Id.EndsWith(kind, StringComparison.OrdinalIgnoreCase))
            .SelectMany(m => _bmw.GetValueOrDefault($"{m.Id}/{code}") ?? [])
            .Where(e => e.Variants is not null && e.IsFor(variant)).ToList();
    }

    private static string Format(bool local, string format, params object?[] args) =>
        local ? DbText.F(format, args) : string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args);

    public Fault Describe(Fault fault, EcuDefinition ecu, EcuIdentity? identity) => Describe(fault, ecu, identity, null);

    /// <summary>
    /// Fills in what a fault means. Order of preference for the headline text: BMW's own English, our researched
    /// community meaning, BMW's German put through the glossary, BMW's German as is. BMW's original wording, the
    /// module variant and community tips are always attached when known, so nothing is hidden.
    /// </summary>
    public Fault Describe(Fault fault, EcuDefinition ecu, EcuIdentity? identity, string? engine, string? fallbackText = null)
    {
        if (fault.Source == FaultSource.Obd2)
        {
            if (fault.Description is not null) return fault;
            var obd = DescribeObd(fault.Code);
            if (DbText.Translated && obd is not null)
                return fault with { Description = DescribeObd(fault.Code, true), EnglishDescription = obd, DescriptionOrigin = "obd" };
            return fault with { Description = obd ?? fallbackText, DescriptionOrigin = obd is null ? null : "obd" };
        }

        var match = OfficialLookup.Find(_official, ecu, identity, engine, fault.Code);
        // The version the module proved to be: from its part number (DS2), its own answer (EDIABAS), or the fault database.
        var proven = fault.Details.GetValueOrDefault("variant") ?? identity?.Variant ?? (match is { VariantConfirmed: true } ? match.Variant : null);
        var community = LookupBmw(ecu.Id, fault.Code, engine, false, proven)
                        ?? LookupShared(ecu, identity?.Variant ?? match?.Variant, fault.Code, engine);

        // EDIABAS mode already read BMW's text live from the car's own SGBD.
        string? officialText = fault.Confidence == "official" && fault.Description is not null ? fault.Description : null;
        string? officialEnglish = null;
        if (match is not null)
        {
            officialText ??= OfficialLookup.Clean(match.Entry.Text, fault.Code);
            if (match.Entry.English is { } en) officialEnglish = GermanGlossary.Polish(OfficialLookup.Clean(en, fault.Code));
        }

        string? description; string? origin; string? confidence;
        if (officialEnglish is not null) { description = officialEnglish; origin = "bmw-en"; confidence = "official"; }
        else if (community is not null) { description = community.Text; origin = "community"; confidence = community.Confidence; }
        else if (officialText is not null && GermanGlossary.Translate(officialText) is { } approx) { description = approx; origin = "bmw-de-glossary"; confidence = "official"; }
        else if (officialText is not null) { description = officialText; origin = "bmw-de"; confidence = "official"; }
        else { description = fault.Description ?? fallbackText; origin = description is null ? null : fault.DescriptionOrigin; confidence = fault.Confidence; }

        string? generalHint = null;
        if (description is null)
        {
            // Never leave a code without a meaning: the number range and module give a likely one, with next steps.
            (description, generalHint) = FaultFallback.For(fault, ecu, _official.Count > 0);
            origin = FaultFallback.Origin;
            confidence = null;
        }

        // In another language: BMW's own words beat a translation (they're German, and BMW wrote them), then our
        // researched meaning translated, then whatever English there is. The English stays for keyword matching.
        string? english = null;
        var hint = fault.Hint ?? community?.Hint ?? generalHint;
        if (DbText.Translated && origin != FaultFallback.Origin)
        {
            english = description;
            var local = community is null ? null
                : LookupBmw(ecu.Id, fault.Code, engine, true, proven) ?? LookupShared(ecu, identity?.Variant ?? match?.Variant, fault.Code, engine, true);
            if (officialText is not null) { description = officialText; origin = "bmw-de"; }
            else description = local?.Text ?? DbText.T(description);
            hint = fault.Hint is { } own ? DbText.T(own) : local?.Hint ?? generalHint;
            if (description == english) english = null;
        }

        return fault with
        {
            Description = description,
            DescriptionOrigin = origin,
            Confidence = confidence,
            EnglishDescription = english,
            Hint = hint,
            UsuallyHarmless = fault.UsuallyHarmless || community?.UsuallyHarmless == true,
            Sources = community?.Sources is { Count: > 0 } src ? src : fault.Sources,
            OfficialText = officialText,
            ModuleVariant = match?.Variant ?? (fault.Confidence == "official" ? identity?.Variant : null),
            VariantConfirmed = match?.VariantConfirmed ?? (fault.Confidence == "official" && identity?.Variant is not null),
            OfficialSource = match?.SourceName ?? (officialText is not null ? CoreText.T("your BMW files (EDIABAS)") : null),
            Alternatives = match?.Alternatives ?? [],
        };
    }

    /// <summary>The same database, with BMW codes read for a specific engine (e.g. "N52").</summary>
    /// <summary>The family whose modules the researched meanings were written for.</summary>
    public const string ResearchedFamily = "E9x";

    /// <summary>Added to a shared meaning's tip, so it's clear where the research was done.</summary>
    public const string SharedNote = "Researched on the E90 family, which uses the same module version.";

    /// <summary>
    /// A researched meaning from the E90 family for the same module in another family (1 Series, X1, Z4, and some 5 Series
    /// and X5 modules), but only when it is the same module version: the version the car's module reported, or, when
    /// that isn't known, when every version this family can have is also an E90-family version.
    /// </summary>
    public CodeInfo? LookupShared(EcuDefinition ecu, string? variant, string code, string? engine) => LookupShared(ecu, variant, code, engine, false);

    private CodeInfo? LookupShared(EcuDefinition ecu, string? variant, string code, string? engine, bool local)
    {
        var dot = ecu.Id.IndexOf('.');
        if (dot < 0 || ecu.Id.StartsWith(ResearchedFamily + ".", StringComparison.OrdinalIgnoreCase)) return null;
        var sourceId = ResearchedFamily + ecu.Id[dot..];
        if (!_modules.TryGetValue(sourceId, out var source) || source.Protocol != ecu.Protocol || source.Variants.Count == 0) return null;
        bool Shared(string v) => source.Variants.Contains(v, StringComparer.OrdinalIgnoreCase);
        var same = variant is not null ? Shared(variant) : ecu.Variants.Count > 0 && ecu.Variants.All(Shared);
        if (!same || !_bmw.ContainsKey($"{sourceId}/{code}")) return null;
        // An engine code only when the meaning was researched for this engine: no "may differ" guesses across families.
        if (ecu.IsEngine && (engine is null || !_bmw[$"{sourceId}/{code}"].Any(e => e.Engines is null || e.Engines.Any(x => engine.StartsWith(x, StringComparison.OrdinalIgnoreCase) || x.StartsWith(engine, StringComparison.OrdinalIgnoreCase))))) return null;
        var note = local ? DbText.T(SharedNote) : SharedNote;
        return LookupBmw(sourceId, code, engine, local, variant) is { } info
            ? info with { Hint = string.IsNullOrWhiteSpace(info.Hint) ? note : $"{info.Hint.TrimEnd()} {note}" }
            : null;
    }

    public IFaultCodeDatabase ForEngine(string? engine) => engine is null ? this : new EngineCodes(this, engine);

    private sealed class EngineCodes(VehicleDatabase inner, string engine) : IFaultCodeDatabase, IFaultCodeDetails, IFaultDescriber, ICheckControlCatalog
    {
        public CheckControlInfo? LookupCheckControl(int id) => inner.LookupCheckControl(id);
        public (string Text, string Source)? OfficialCheckControlText(int id) => inner.OfficialCheckControlText(id);
        public Fault Describe(Fault fault, EcuDefinition ecu, EcuIdentity? identity) => inner.Describe(fault, ecu, identity, engine);
        public string? DescribeObd(string code) => inner.DescribeObd(code);
        public string? DescribeBmw(string ecuId, string code) => LookupBmw(ecuId, code)?.Text;
        public CodeInfo? LookupBmw(string ecuId, string code) => inner.LookupBmw(ecuId, code, engine);
    }

    /// <summary>
    /// Where to point on the drawing for a fault: the component the code implicates when we know it,
    /// otherwise the module that reported it.
    /// </summary>
    public FaultLocation? Locate(Fault fault, EcuDefinition ecu, VehicleModel? demoModel = null)
    {
        string? componentId = null;
        if (demoModel is not null)
            componentId = demoModel.DemoFaults.FirstOrDefault(d => d.ModuleId == ecu.Id && d.Code.Equals(fault.Code, StringComparison.OrdinalIgnoreCase))?.Component;
        if (componentId is null && fault.Source == FaultSource.Bmw)
            componentId = MeaningsFor(ecu.Id, fault.Code, fault.ProvenVariant).Select(k => k.Component).FirstOrDefault(c => c is not null);
        if (componentId is null && fault.Source == FaultSource.Obd2)
        {
            foreach (var (match, component) in _rules)
            {
                var m = match.Match(fault.Code);
                if (m.Success) { componentId = m.Result(component); break; }
            }
        }
        if (componentId is not null && _components.TryGetValue(componentId, out var c))
            return new FaultLocation(c.Position, c.Name, true);
        if (ecu.Position is { } p) return new FaultLocation(p, ecu.Name, false);
        // Modules inside another one (e.g. navigation inside the head unit) point at their host.
        if (ecu.PartOf is { } host && _modules.TryGetValue(host, out var parent) && parent.Position is { } pp)
            return new FaultLocation(pp, $"{parent.Name} ({ecu.Name})", false);
        return null;
    }

    /// <summary>Fault descriptions for a demo car: the real database plus the demo's own made-up BMW codes.</summary>
    public IFaultCodeDatabase ForDemo(VehicleModel model) => new DemoCodes(this, model);

    private sealed class DemoCodes(VehicleDatabase inner, VehicleModel model) : IFaultCodeDatabase, IFaultCodeDetails, IFaultDescriber, ICheckControlCatalog
    {
        public CheckControlInfo? LookupCheckControl(int id) => inner.LookupCheckControl(id);
        public (string Text, string Source)? OfficialCheckControlText(int id) => inner.OfficialCheckControlText(id);
        public Fault Describe(Fault fault, EcuDefinition ecu, EcuIdentity? identity) =>
            inner.Describe(fault, ecu, identity, model.EngineCode,
                model.DemoFaults.FirstOrDefault(d => d.ModuleId == ecu.Id && d.Code.Equals(fault.Code, StringComparison.OrdinalIgnoreCase))?.Text);

        public string? DescribeObd(string code) => inner.DescribeObd(code);

        public string? DescribeBmw(string ecuId, string code) => LookupBmw(ecuId, code)?.Text;

        public CodeInfo? LookupBmw(string ecuId, string code) =>
            model.DemoFaults.FirstOrDefault(d => d.ModuleId == ecuId && d.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) is { Text: { } t }
                ? new CodeInfo(t)
                : inner.LookupBmw(ecuId, code, model.EngineCode);
    }

    // ------------------------------------------------------------------ loading

    private void LoadEmbedded(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Klemme15.Data.{name}")
            ?? throw new InvalidOperationException($"Built-in database file {name} is missing from the build");
        using var reader = new StreamReader(stream);
        Apply(name, reader.ReadToEnd());
    }

    private void Apply(string name, string json)
    {
        // Fault meanings stay English here (guides and triage match on them) and are translated in Describe.
        if (name is not ("bmw-codes.json" or "obd-codes.json" or "obd-generic.json")) json = DbText.Localize(name, json);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        switch (name)
        {
            case "modules.json":
                foreach (var m in root.GetProperty("modules").EnumerateArray())
                {
                    var def = ParseModule(m);
                    _modules[def.Id] = def;
                }
                break;
            case "obd-generic.json":
                foreach (var c in root.GetProperty("codes").EnumerateObject())
                    _obd.TryAdd(c.Name, (c.Value.GetString()!, null));
                break;
            case "obd-codes.json":
                foreach (var c in root.GetProperty("codes").EnumerateObject())
                    _obd[c.Name] = (c.Value.GetProperty("text").GetString()!, c.Value.TryGetProperty("hint", out var h) ? h.GetString() : null);
                break;
            case "bmw-codes.json":
                foreach (var module in root.GetProperty("modules").EnumerateObject())
                    foreach (var c in module.Value.EnumerateObject())
                    {
                        var key = $"{module.Name}/{c.Name}";
                        var list = new List<BmwCodeEntry>();
                        if (c.Value.ValueKind == JsonValueKind.Array)
                            list.AddRange(c.Value.EnumerateArray().Select(ParseCode));
                        else
                            list.Add(ParseCode(c.Value));
                        _bmw[key] = list;   // later files (user overrides) replace earlier entries
                    }
                break;
            case "components.json":
                if (root.TryGetProperty("components", out var comps))
                    foreach (var c in comps.EnumerateObject())
                        _components[c.Name] = new CarComponent(c.Name, c.Value.GetProperty("name").GetString()!, ParsePoint(c.Value.GetProperty("pos")));
                if (root.TryGetProperty("rules", out var rules))
                {
                    _rules.Clear();
                    foreach (var r in rules.EnumerateArray())
                        _rules.Add((new Regex(r.GetProperty("match").GetString()!, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
                                    r.GetProperty("component").GetString()!));
                }
                break;
            case "vehicles.json":
                foreach (var v in root.GetProperty("vehicles").EnumerateArray())
                    AddFamily(v);
                break;
        }
    }

    private void AddFamily(JsonElement v)
    {
        var id = v.GetProperty("id").GetString()!;
        var modules = new List<EcuDefinition>();
        foreach (var mid in v.GetProperty("modules").EnumerateArray().Select(x => x.GetString()!))
        {
            if (_modules.TryGetValue(mid, out var def)) modules.Add(def);
            else _warnings.Add($"vehicles.json: {id} lists unknown module {mid}");
        }

        var models = new List<VehicleModel>();
        if (v.TryGetProperty("models", out var ms))
        {
            foreach (var m in ms.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object) continue;
                var model = ParseModel(id, m);
                foreach (var missing in model.ModuleIds.Where(x => !_modules.ContainsKey(x)))
                    _warnings.Add($"vehicles.json: model {model.Id} lists unknown module {missing}");
                foreach (var f in model.DemoFaults)
                {
                    if (!model.ModuleIds.Contains(f.ModuleId)) _warnings.Add($"vehicles.json: model {model.Id} has a demo fault in a module it doesn't fit ({f.ModuleId})");
                    if (f.Component is { } c && !_components.ContainsKey(c)) _warnings.Add($"vehicles.json: model {model.Id} demo fault points at unknown component {c}");
                }
                models.Add(model);
            }
        }

        _vehicles.RemoveAll(x => x.Id == id);
        _vehicles.Add(new VehicleFamily(
            id,
            v.GetProperty("name").GetString()!,
            v.TryGetProperty("years", out var years) ? years.GetString() ?? "" : "",
            v.GetProperty("cable").GetString()!,
            modules,
            models)
        {
            Note = v.TryGetProperty("note", out var note) ? note.GetString() : null,
        });
    }

    private static VehicleModel ParseModel(string familyId, JsonElement m)
    {
        string Str(string p) => m.TryGetProperty(p, out var x) ? x.GetString() ?? "" : "";
        var demo = m.TryGetProperty("demo", out var d) ? d : default;
        var faults = new List<DemoFault>();
        if (demo.ValueKind == JsonValueKind.Object && demo.TryGetProperty("faults", out var fs))
        {
            foreach (var f in fs.EnumerateArray())
            {
                faults.Add(new DemoFault
                {
                    ModuleId = f.GetProperty("module").GetString()!,
                    Code = f.GetProperty("code").GetString()!,
                    Present = f.TryGetProperty("present", out var p) && p.ValueKind == JsonValueKind.True,
                    Text = f.TryGetProperty("text", out var t) ? t.GetString() : null,
                    Component = f.TryGetProperty("component", out var c) ? c.GetString() : null,
                });
            }
        }
        return new VehicleModel
        {
            Id = Str("id"),
            FamilyId = familyId,
            Name = Str("name"),
            Body = Str("body"),
            Years = Str("years"),
            Engine = Str("engine"),
            Drive = Str("drive"),
            ModuleIds = m.TryGetProperty("modules", out var mods) ? mods.EnumerateArray().Select(x => x.GetString()!).ToList() : [],
            DemoFaults = faults,
            DemoCheckControl = demo.ValueKind == JsonValueKind.Object && demo.TryGetProperty("checkControl", out var cc) && cc.ValueKind == JsonValueKind.Array
                ? cc.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)).Select(x => x.GetInt32()).ToList()
                : [],
            IdleRpm = demo.ValueKind == JsonValueKind.Object && demo.TryGetProperty("idle", out var idle) ? idle.GetInt32() : 700,
            Turbo = demo.ValueKind == JsonValueKind.Object && demo.TryGetProperty("turbo", out var turbo) && turbo.ValueKind == JsonValueKind.True,
        };
    }

    private static BmwCodeEntry ParseCode(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.String) return new BmwCodeEntry(e.GetString()!, null, null, null, [], null);
        string? Str(string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        List<string>? List(string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.GetString()!).ToList() : null;
        return new BmwCodeEntry(Str("text") ?? "", Str("hint"), Str("component"), Str("confidence"), List("sources") ?? [], List("engines"),
            e.TryGetProperty("usually_harmless", out var h) && h.ValueKind == JsonValueKind.True, List("variants"));
    }

    private static SchematicPoint ParsePoint(JsonElement e)
    {
        var a = e.EnumerateArray().Select(x => x.GetDouble()).ToArray();
        return new SchematicPoint(a[0], a[1]);
    }

    private static EcuDefinition ParseModule(JsonElement m)
    {
        string? Str(string p) => m.TryGetProperty(p, out var v) ? v.GetString() : null;
        bool Bool(string p) => m.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
        var id = Str("id") ?? throw new FormatException("module without id");
        return new EcuDefinition
        {
            Id = id,
            Name = Str("name") ?? id,
            Address = byte.Parse(Str("address") ?? throw new FormatException($"{id}: no address"), NumberStyles.HexNumber),
            Protocol = Enum.Parse<BusProtocol>(Str("protocol") ?? "Obd2", ignoreCase: true),
            KwpAddress = Str("kwpAddress") is { } kwp ? byte.Parse(kwp, NumberStyles.HexNumber) : null,
            Category = Str("category") ?? "Other",
            Sgbd = m.TryGetProperty("sgbd", out var s) ? s.EnumerateArray().Select(x => x.GetString()!).ToList() : [],
            Variants = m.TryGetProperty("variants", out var vs) ? vs.EnumerateArray().Select(x => x.GetString()!).ToList() : [],
            VariantParts = m.TryGetProperty("variantParts", out var vp)
                ? vp.EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => (IReadOnlyList<string>)p.Value.EnumerateArray().Select(x => x.GetString()!).ToList())
                : new Dictionary<string, IReadOnlyList<string>>(),
            Chassis = [id.Split('.')[0]],
            IsEngine = Bool("engine"),
            Verified = Bool("verified"),
            Position = m.TryGetProperty("pos", out var pos) ? ParsePoint(pos) : null,
            Optional = Bool("optional"),
            PartOf = Str("partOf"),
            Note = Str("note"),
        };
    }
}

public enum CodingMapOrigin { Shipped, Downloaded, Yours }

/// <summary>One coding map and where it came from.</summary>
public sealed record CodingMapEntry(Klemme15.Core.Coding.VerifiedCoding Map, CodingMapOrigin Origin);
