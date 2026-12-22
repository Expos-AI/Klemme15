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

using Klemme15.App.Services;
using Klemme15.Core;

namespace Klemme15.App.ViewModels;

public enum MarkerKind { Module, FaultSource }

public enum MarkerState
{
    /// <summary>Not asked yet.</summary>
    Idle,
    /// <summary>Being asked right now during a scan.</summary>
    Asking,
    /// <summary>Module answered, no faults.</summary>
    Ok,
    /// <summary>Stored fault(s).</summary>
    Stored,
    /// <summary>A fault is active right now.</summary>
    Active,
    /// <summary>Module did not answer (not fitted, or asleep).</summary>
    Absent,
    /// <summary>Module answered, but its fault memory couldn't be read: drawn like a module not asked yet, never green.</summary>
    Unread,
}

/// <summary>Keeps fault labels on the car drawing from printing over each other.</summary>
public static class MarkerLayout
{
    // A label starts just right of its dot and is roughly this wide per code at the drawing's label size.
    private const double PerCode = 52, RowHeight = 30;

    /// <summary>
    /// Groups fault sources whose label would run into the next dot (cylinders side by side), and lets the rightmost
    /// of each group show all the group's codes, left to right. Clicking any dot still shows its own faults.
    /// </summary>
    public static void CombineCrowdedLabels(IReadOnlyList<MarkerViewModel> sources, IReadOnlyList<MarkerViewModel>? modules = null)
    {
        foreach (var s in sources) { s.LabelShownByNeighbour = false; s.LabelOnLeft = false; }
        var ordered = sources.OrderBy(s => s.X).ToList();
        var groups = new List<List<MarkerViewModel>>();
        foreach (var s in ordered)
        {
            var g = groups.FirstOrDefault(g => g.Any(o => Math.Abs(o.Y - s.Y) < RowHeight && s.X - o.X < 16 + PerCode * Codes(o).Count));
            if (g is null) groups.Add([s]); else g.Add(s);
        }
        foreach (var g in groups.Where(g => g.Count > 1))
        {
            var last = g[^1];
            last.Label = string.Join("  ", g.SelectMany(Codes).Distinct());
            foreach (var o in g.Take(g.Count - 1)) o.LabelShownByNeighbour = true;
        }
        if (modules is null) return;
        // A fault label that would print over a module's square or name moves to the left of its dot, if that side is clear.
        foreach (var s in sources.Where(s => s.ShowLabel))
        {
            var width = PerCode * s.Label.Split("  ", StringSplitOptions.RemoveEmptyEntries).Length;
            bool Hits(double from, double to) => modules.Any(m =>
                Math.Abs(m.Y - s.Y) < RowHeight * 0.7 && m.X + 8 + ModuleLabelWidth(m) > from && m.X - 8 < to);
            if (Hits(s.X + 18, s.X + 21 + width) && !Hits(s.X - 12 - width, s.X - 18)) s.LabelOnLeft = true;
        }
    }

    private static double ModuleLabelWidth(MarkerViewModel m) => m.ShowLabel ? 7 + 8 * m.Label.Length : 0;

    /// <summary>
    /// Nudges module markers apart so no square or name prints over another (families with 40 to 50 modules put several
    /// in the same spot). Each marker keeps its place if it's free, and otherwise moves the shortest way up or down.
    /// The result depends only on the family, so the Garage preview and the Vehicle page agree.
    /// </summary>
    public static void SpreadModules(IReadOnlyList<MarkerViewModel> modules)
    {
        const double height = 19, gap = 5, step = 5, maxShift = 90;
        var placed = new List<(double Left, double Right, double Y)>();
        foreach (var m in modules.OrderBy(m => m.Y).ThenBy(m => m.X))
        {
            double left = m.X - 9, right = m.X + 9 + 7 + 8 * m.Label.Length;
            bool Free(double y) => y is >= 14 and <= 446 && !placed.Any(p => Math.Abs(p.Y - y) < height && p.Left < right + gap && left < p.Right + gap);
            var y = m.Y;
            for (var shift = step; !Free(y) && shift <= maxShift; shift += step)
                y = Free(m.Y + shift) ? m.Y + shift : Free(m.Y - shift) ? m.Y - shift : y;
            if (y != m.Y) m.MoveTo(m.X, y);
            placed.Add((left, right, y));
        }
    }

    private static List<string> Codes(MarkerViewModel m) => m.Faults.Select(f => f.Code).Distinct().ToList();
}

/// <summary>One dot on the car drawing: a module, or the place a fault comes from.</summary>
public sealed class MarkerViewModel : ViewModelBase
{
    private MarkerState _state;
    private bool _isSelected;
    private string _detail = "";
    private string _label;

    public MarkerViewModel(MarkerKind kind, string id, string label, SchematicPoint at, Action<MarkerViewModel>? onSelect = null)
    {
        Kind = kind;
        Id = id;
        _label = label;
        X = at.X;
        Y = at.Y;
        SelectCommand = new RelayCommand(() => onSelect?.Invoke(this));
    }

    public MarkerKind Kind { get; }
    public string Id { get; }
    public string Label { get => _label; set => Set(ref _label, value); }
    public double X { get; private set; }
    public double Y { get; private set; }

    /// <summary>Moves the marker (layout only, before it's shown): module positions are approximate anyway.</summary>
    public void MoveTo(double x, double y) { X = x; Y = y; }

    /// <summary>Top-left of the 16 x 16 anchor cell, centred on the point.</summary>
    public double Left => X - 8;
    public double Top => Y - 8;

    public bool IsModule => Kind == MarkerKind.Module;
    public bool IsFaultSource => Kind == MarkerKind.FaultSource;

    public EcuDefinition? Ecu { get; init; }
    public List<FaultItemViewModel> Faults { get; } = [];

    public MarkerState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            foreach (var p in new[] { nameof(IsIdle), nameof(IsAsking), nameof(IsOk), nameof(IsStored), nameof(IsActive), nameof(IsAbsent), nameof(ShowLabel), nameof(ShowLabelRight), nameof(ShowLabelLeft) })
                Raise(p);
        }
    }

    public bool IsIdle => _state is MarkerState.Idle or MarkerState.Unread;
    public bool IsAsking => _state == MarkerState.Asking;
    public bool IsOk => _state == MarkerState.Ok;
    public bool IsStored => _state == MarkerState.Stored;
    public bool IsActive => _state == MarkerState.Active;
    public bool IsAbsent => _state == MarkerState.Absent;

    /// <summary>Modules show their short name unless absent; fault sources show their codes, unless a neighbour shows them.</summary>
    public bool ShowLabel => IsFaultSource ? !_labelShownByNeighbour : _state != MarkerState.Absent;
    public bool ShowLabelRight => ShowLabel && !_labelOnLeft;
    public bool ShowLabelLeft => ShowLabel && _labelOnLeft;

    private bool _labelOnLeft;

    /// <summary>Set when the label, printed to the right, would run over a module on the drawing: it goes left instead.</summary>
    public bool LabelOnLeft
    {
        get => _labelOnLeft;
        set { if (Set(ref _labelOnLeft, value)) { Raise(nameof(ShowLabelRight)); Raise(nameof(ShowLabelLeft)); } }
    }

    private bool _labelShownByNeighbour;

    /// <summary>
    /// Set when this fault source sits so close to another (two cylinders side by side) that their labels would print
    /// over each other: the rightmost one of the group then shows every code, and this one shows none.
    /// </summary>
    public bool LabelShownByNeighbour
    {
        get => _labelShownByNeighbour;
        set { if (Set(ref _labelShownByNeighbour, value)) { Raise(nameof(ShowLabel)); Raise(nameof(ShowLabelRight)); Raise(nameof(ShowLabelLeft)); } }
    }

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    /// <summary>Tooltip text.</summary>
    public string Detail { get => _detail; set => Set(ref _detail, value); }

    public RelayCommand SelectCommand { get; }
}

/// <summary>A fault as shown in lists: what it is, where it comes from, and which marker shows it.</summary>
public sealed class FaultItemViewModel(Fault fault, EcuDefinition ecu, string? origin, bool originIsComponent) : ViewModelBase
{
    public Fault Fault { get; } = fault;
    public EcuDefinition Ecu { get; } = ecu;
    public string Code => Fault.Code;
    private const string TipMarker = ". Tip: ";

    /// <summary>What the code means (without the practical tip).</summary>
    public string Description
    {
        get
        {
            var text = Fault.DisplayDescription;
            var i = text.IndexOf(TipMarker, StringComparison.Ordinal);
            return i < 0 ? text : text[..i];
        }
    }

    /// <summary>Practical advice from the database, if any.</summary>
    public string? Tip
    {
        get
        {
            if (Fault.Hint is { Length: > 0 } hint) return hint;
            var text = Fault.DisplayDescription;
            var i = text.IndexOf(TipMarker, StringComparison.Ordinal);
            return i < 0 ? null : text[(i + TipMarker.Length)..];
        }
    }

    public bool HasTip => Tip is not null;

    /// <summary>Where the meaning comes from, so people know how far to trust it.</summary>
    public string Provenance => Fault.DescriptionOrigin switch
    {
        "bmw-en" => Tr.F("fault.provBmwEn", Fault.OfficialSource ?? Tr.Get("fault.yourBmwData")),
        "bmw-de-glossary" => Tr.Get("fault.provDeGlossary"),
        "bmw-de" => Tr.Get("fault.provDe"),
        "klemme15-generic" => Tr.Get("fault.provGeneric"),
        _ => LegacyProvenance,
    };

    private string LegacyProvenance => Fault.Confidence switch
    {
        "official" => Tr.Get("fault.provOfficial"),
        "high" => Fault.Sources.Count switch
        {
            0 => Tr.Get("fault.provHigh"),
            1 => Tr.Get("fault.provHighOne"),
            var n => Tr.F("fault.provHighMany", n),
        },
        "medium" => Tr.Get("fault.provMedium"),
        _ when Fault.Source == FaultSource.Obd2 && Fault.Description is not null => Tr.Get("fault.provObd"),
        _ when Fault.Description is null => Tr.Get("fault.provNone"),
        _ => "",
    };

    public bool HasProvenance => Provenance.Length > 0;

    /// <summary>The same without the colon that leads into the source links, where the links aren't shown.</summary>
    public string ProvenanceAlone => Provenance.TrimEnd(':');

    /// <summary>BMW's original wording when the headline is something else (community text or a translation).</summary>
    public string? OfficialLine => Fault.OfficialText is { } t && t != Fault.Description ? Tr.F("fault.bmwText", t) : null;
    public bool HasOfficialLine => OfficialLine is not null;

    /// <summary>Which module version the meaning belongs to, and how sure we are.</summary>
    public string? VariantLine => Fault.ModuleVariant is not { } v ? null
        : Fault.VariantConfirmed ? Tr.F("fault.variantConfirmed", v)
        : Tr.F("fault.variantGuess", v);
    public bool HasVariantLine => VariantLine is not null;

    /// <summary>Same code, different meaning on other versions of this module.</summary>
    public string? AlternativesText => Fault.Alternatives.Count == 0 || Fault.VariantConfirmed ? null
        : Tr.Get("fault.alternatives") + string.Join("  |  ", Fault.Alternatives);
    public bool HasAlternatives => AlternativesText is not null;

    /// <summary>Offered while the headline is still BMW's German or only a glossary translation.</summary>
    public bool CanTranslate => !Klemme15.Data.DbText.Translated && Fault.OfficialText is not null && Fault.DescriptionOrigin is "bmw-de" or "bmw-de-glossary";
    public string TranslateUrl => "https://translate.google.com/?sl=de&tl=en&op=translate&text=" + Uri.EscapeDataString(Fault.OfficialText ?? "");
    public RelayCommand? TranslateCommand { get; set; }

    private GuideViewModel? _guide;
    private bool _guideOpen;

    /// <summary>Troubleshooting guide for this fault, if there is one.</summary>
    public GuideViewModel? Guide { get => _guide; set { _guide = value; Raise(nameof(HasGuide)); } }
    public bool HasGuide => _guide is not null;
    public bool GuideOpen { get => _guideOpen; set { Set(ref _guideOpen, value); Raise(nameof(GuideButtonText)); if (value) Expanded = true; } }
    public string GuideButtonText => _guideOpen ? Tr.Get("fault.hideSteps") : Tr.Get("fault.troubleshoot");

    // ------------------------------------------------------------------ one line until opened

    private bool _expanded;

    /// <summary>
    /// The card shows one line (code, state, meaning, verdict) until opened; then the tip, where to look, the stored
    /// details, sources and actions. Nothing is left out, it's just not all on screen at once.
    /// </summary>
    public bool Expanded
    {
        get => _expanded;
        set { if (Set(ref _expanded, value)) { Raise(nameof(Collapsed)); Raise(nameof(ExpandText)); Raise(nameof(DescriptionLines)); } }
    }
    public bool Collapsed => !_expanded;
    public string ExpandText => _expanded ? Tr.Get("fault.less") : Tr.Get("fault.more");
    public RelayCommand ToggleExpandCommand => _toggleExpand ??= new RelayCommand(() => Expanded = !Expanded);
    private RelayCommand? _toggleExpand;

    /// <summary>Two lines while closed, all of it when open.</summary>
    public int DescriptionLines => _expanded ? 0 : 2;

    /// <summary>How many extra things open up, so a closed card says there's more ("tip, where to look, 3 sources").</summary>
    public string MoreHint
    {
        get
        {
            var parts = new List<string>();
            if (HasTip) parts.Add(Tr.Get("fault.hintTip"));
            parts.Add(Tr.Get("fault.hintWhere"));
            if (HasGuide) parts.Add(Tr.Get("fault.hintSteps"));
            if (HasCheck) parts.Add(Tr.Get("fault.hintCheck"));
            if (HasDetails) parts.Add(Tr.Get("fault.hintDetails"));
            if (HasSourceLinks) parts.Add(SourceLinks.Count == 1 ? Tr.Get("fault.oneSource") : Tr.F("fault.sources", SourceLinks.Count));
            return string.Join(", ", parts);
        }
    }
    public RelayCommand ToggleGuideCommand => _toggle ??= new RelayCommand(() => GuideOpen = !GuideOpen);
    private RelayCommand? _toggle;

    /// <summary>A community diagnostic chain written for this fault, and the command that opens it on the Tests page.</summary>
    public string? ChainTitle { get; set; }
    public bool HasChain => ChainTitle is not null;
    public string ChainButtonText => Tr.Get("fault.runChain");
    public RelayCommand? RunChainCommand { get; set; }

    private GuideViewModel? _check;
    private bool _checkOpen;

    /// <summary>A multimeter check for the part this fault is about, if there is one.</summary>
    public GuideViewModel? Check { get => _check; set { _check = value; Raise(nameof(HasCheck)); } }
    public bool HasCheck => _check is not null;
    public bool CheckOpen { get => _checkOpen; set { Set(ref _checkOpen, value); Raise(nameof(CheckButtonText)); if (value) Expanded = true; } }
    public string CheckButtonText => _checkOpen ? Tr.Get("fault.hideCheck") : Tr.Get("fault.howToCheck");
    public RelayCommand ToggleCheckCommand => _toggleCheck ??= new RelayCommand(() => CheckOpen = !CheckOpen);
    private RelayCommand? _toggleCheck;

    /// <summary>Clickable source links (community entries only).</summary>
    public IReadOnlyList<SourceLink> SourceLinks { get; init; } = [];
    public bool HasSourceLinks => SourceLinks.Count > 0;
    public string ModuleName => Ecu.Name;
    public bool IsActive => Fault.State == FaultState.Present && !Fault.IsInfo;

    /// <summary>Klemme15's answer to "does this need fixing?".</summary>
    public FaultVerdict Verdict => _verdict ??= FaultTriage.Assess(Fault);
    private FaultVerdict? _verdict;
    public string VerdictLabel => Verdict.Label switch
    {
        "Fix now" => Tr.Get("fault.verdictFixNow"),
        "Check it" => Tr.Get("fault.verdictCheckIt"),
        "Background" => Tr.Get("fault.verdictBackground"),
        "Probably harmless" => Tr.Get("fault.verdictHarmless"),
        var other => other,
    };
    public string VerdictAdvice => Klemme15.Data.DbText.F(Verdict.AdviceTemplate, [.. Verdict.AdviceArgs]);
    public bool FixNow => Verdict.Priority == FaultPriority.FixNow;
    public bool CheckIt => Verdict.Priority == FaultPriority.CheckIt;
    public bool IsBackground => Verdict.Priority == FaultPriority.Background;
    public bool IsStored => !IsActive && !Fault.IsInfo;
    public bool IsInfo => Fault.IsInfo;

    public string StateText => Fault.IsShadow || Fault.IsInfo ? CoreText.T(Fault.InfoMemoryLabel) : Fault.State switch
    {
        // The MRS3 airbag module's circuit status (issue #40) isn't confirmed on a car yet, so it says so.
        FaultState.Present when Fault.Details.ContainsKey(ClearCheck.CameBack) => Tr.Get("fault.activeCameBack"),
        FaultState.Present when Fault.Details.ContainsKey("state") => Tr.Get("fault.activeUnconfirmed"),
        FaultState.Stored when Fault.Details.ContainsKey("state") => Tr.Get("fault.storedUnconfirmed"),
        FaultState.Present => Tr.Get("fault.active"),
        FaultState.Intermittent => Tr.Get("fault.intermittent"),
        FaultState.Stored => Tr.Get("fault.stored"),
        // DS2 modules on E46-era cars: whether the fault is active now isn't decoded yet (issue #40).
        _ => Tr.Get("fault.stateUnknown"),
    };

    /// <summary>The state for the narrow list next to the car drawing; the full sentence is its tooltip.</summary>
    public string StateShort => StateText == Tr.Get("fault.stateUnknown") ? Tr.Get("fault.stateUnknownShort") : StateText;

    public string SourceText => Fault.Source == FaultSource.Obd2 ? "OBD-II" : "BMW";

    /// <summary>"Check here" text: the component the code points at, or the module itself.</summary>
    public string Where => origin is null ? Tr.F("fault.reportedBy", Ecu.Name)
        : originIsComponent ? origin
        : Tr.F("fault.noPart", origin);

    // "cameBack" and "state" are flags for StateText above, not something the module stored.
    private IEnumerable<KeyValuePair<string, string>> StoredDetails =>
        Fault.Details.Where(kv => kv.Key is not (ClearCheck.CameBack or "state"));

    public string Details => string.Join("   ", StoredDetails.Select(kv => $"{CoreText.T(kv.Key)}: {Klemme15.Data.DbText.T(kv.Value)}"));
    public bool HasDetails => StoredDetails.Any();

    public MarkerViewModel? Marker { get; set; }
    public RelayCommand? ShowCommand { get; set; }
    public bool CanShowOnCar => ShowCommand is not null;

    /// <summary>A web search for the part this fault points at, for this car (only when a part is known).</summary>
    public RelayCommand? FindPartCommand { get; set; }
    public bool CanFindPart => FindPartCommand is not null;
    public string? FindPartTip { get; set; }
}

/// <summary>A source URL shown as a short link (its site name).</summary>
/// <summary>One numbered step of a troubleshooting guide, with optional shortcuts to readings or live data.</summary>
public sealed class GuideStepViewModel(int number, string text, RelayCommand? readings, RelayCommand? live, RelayCommand? service = null)
{
    public string Number { get; } = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string Text { get; } = text;
    public RelayCommand? ReadingsCommand { get; } = readings;
    public RelayCommand? LiveCommand { get; } = live;
    public bool HasReadings => ReadingsCommand is not null;
    public bool HasLive => LiveCommand is not null;
    public RelayCommand? ServiceCommand { get; } = service;
    public bool HasService => ServiceCommand is not null;
}

/// <summary>A troubleshooting guide shown under a fault.</summary>
public sealed class GuideViewModel(string title, string summary, IReadOnlyList<string> safety, IReadOnlyList<GuideStepViewModel> steps,
    IReadOnlyList<SourceLink>? sources = null)
{
    public IReadOnlyList<SourceLink> Sources { get; } = sources ?? [];
    public bool HasSources => Sources.Count > 0;
    public string Title { get; } = title;
    public string Summary { get; } = summary;
    public IReadOnlyList<string> Safety { get; } = safety;
    public bool HasSafety => Safety.Count > 0;
    public IReadOnlyList<GuideStepViewModel> Steps { get; } = steps;
}

public sealed class SourceLink(string url, Action<string> open)
{
    public string Url { get; } = url;
    public string Label { get; } = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;
    public RelayCommand OpenCommand { get; } = new(() => open(url));
}
