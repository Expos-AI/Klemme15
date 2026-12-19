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
using System.Collections.ObjectModel;
using Avalonia.Media;
using Klemme15.Core;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

/// <summary>Where a guide step's buttons take the user.</summary>
public sealed record GuideActions(Action<string, string> OpenReadings, Action OpenLive, Action<string>? OpenTest = null, Action<string>? OpenService = null);

public sealed class FaultGroupViewModel : ViewModelBase
{
    private readonly GuideActions? _guideActions;
    private readonly SessionState _session;
    private readonly Action<Fault, EcuDefinition> _showOnCar;
    private readonly Action<string> _openUrl;
    private bool _confirming;
    private string? _message;

    private readonly Func<FaultVerdict, bool> _visible;

    public FaultGroupViewModel(SessionState session, EcuDefinition ecu, IReadOnlyList<Fault> faults, Action<Fault, EcuDefinition> showOnCar, Action<string> openUrl, GuideActions? guideActions = null, Func<FaultVerdict, bool>? visible = null)
    {
        _visible = visible ?? (_ => true);
        _guideActions = guideActions;
        _session = session;
        _showOnCar = showOnCar;
        _openUrl = openUrl;
        Ecu = ecu;
        Fill(faults);
        // A snapshot is read-only: nothing can be cleared on someone else's car.
        AskClearCommand = new RelayCommand(() => Confirming = true, () => !_session.IsSnapshot);
        CancelClearCommand = new RelayCommand(() => Confirming = false);
        ClearCommand = new AsyncCommand(ClearAsync, () => !_session.IsSnapshot && !_session.IsWatching && _session.BusyWith is null, e => Message = Problems.Describe(e));
    }

    public EcuDefinition Ecu { get; }

    /// <summary>Called after this module was cleared and read again, so every page shows the new state.</summary>
    public Action<EcuDefinition, IReadOnlyList<Fault>, string>? Cleared { get; set; }

    /// <summary>Every fault of the module, including hidden background entries.</summary>
    public IReadOnlyList<Fault> All { get; private set; } = [];

    /// <summary>Opens this module on the Readings page (set when readings are available).</summary>
    public RelayCommand? ReadingsCommand { get; set; }
    public bool CanOpenReadings => ReadingsCommand is not null && _session.Readings is not null;
    public string Name => Ecu.Name;
    public string Address => Ecu.AddressHex;
    public ObservableCollection<FaultItemViewModel> Faults { get; } = [];
    public string CountText => Faults.Count == All.Count
        ? (Faults.Count == 1 ? "1 entry" : $"{Faults.Count} entries")
        : $"{Faults.Count} of {All.Count} entries shown";

    public bool Confirming
    {
        get => _confirming;
        set { if (Set(ref _confirming, value)) { Raise(nameof(NotConfirming)); Raise(nameof(ShowEngineOffAdvice)); } }
    }

    public bool NotConfirming => !_confirming;

    /// <summary>Shown under the clear question for an engine computer.</summary>
    public string EngineOffAdvice => ClearAdvice.EngineOff;
    public bool ShowEngineOffAdvice => _confirming && Ecu.IsEngine;

    public string? Message
    {
        get => _message;
        set { if (Set(ref _message, value)) Raise(nameof(HasMessage)); }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);

    public RelayCommand AskClearCommand { get; }
    public RelayCommand CancelClearCommand { get; }
    public AsyncCommand ClearCommand { get; }

    private void Fill(IEnumerable<Fault> faults)
    {
        Faults.Clear();
        All = faults.ToList();
        foreach (var f in faults.Where(f => _visible(FaultTriage.Assess(f))).OrderBy(f => FaultTriage.Assess(f).Priority).ThenBy(f => f.IsInfo))
        {
            var where = _session.Locate(f, Ecu);
            var item = new FaultItemViewModel(f, Ecu, where?.Title, where?.IsComponent == true)
            {
                SourceLinks = f.Sources.Where(u => u.StartsWith("http", StringComparison.Ordinal))
                                       .Select(u => new SourceLink(u, _openUrl)).DistinctBy(l => l.Label).ToList(),
            };
            // Only faults the car drawing places (background entries and faults with no known spot aren't drawn).
            if (!f.IsInfo && where is not null) item.ShowCommand = new RelayCommand(() => _showOnCar(f, Ecu));
            item.TranslateCommand = new RelayCommand(() => _openUrl(item.TranslateUrl));
            if (!f.IsInfo && where is { IsComponent: true } part && !_session.IsSnapshot)
            {
                var query = PartSearch.Query(part.Title, _session.Vehicle, _session.Model);
                item.FindPartCommand = new RelayCommand(() => _openUrl(PartSearch.Url(query)));
                item.FindPartTip = $"Searches the web for \"{query}\" in your browser. Test the part first: a fault code alone doesn't prove it's bad.";
            }
            if (_session.Database.Guides.For(f, Ecu) is { } guide) item.Guide = BuildGuide(guide);
            if (_session.Database.Checks.For(f, Ecu) is { } check) item.Check = BuildGuide(check);
            if (_session.Database.ChainsFor(f.Code).FirstOrDefault() is { } chain && _guideActions?.OpenTest is { } openTest)
            {
                item.ChainTitle = chain.Title;
                item.RunChainCommand = new RelayCommand(() => openTest(chain.Id));
            }
            Faults.Add(item);
        }
        Raise(nameof(CountText));
    }

    private GuideViewModel BuildGuide(Guide guide)
    {
        var modules = _session.Vehicle?.Modules ?? [];
        var steps = guide.StepsFor(_session.Model?.EngineCode).Select((step, i) =>
        {
            // "DME" in a guide means this car family's engine module (E9x.DME, E46.DME).
            var target = step.Module is { } m ? modules.FirstOrDefault(x => x.Id.EndsWith("." + m, StringComparison.OrdinalIgnoreCase)) : null;
            RelayCommand? readings = target is not null && step.Readings is { } filter && _guideActions is { } a && _session.Readings is not null
                ? new RelayCommand(() => a.OpenReadings(target.Id, filter)) : null;
            RelayCommand? live = step.Live && _guideActions is { } b && _session.IsConnected ? new RelayCommand(b.OpenLive) : null;
            RelayCommand? service = step.Service is { } id && _guideActions?.OpenService is { } openService
                                    && _session.Database.Service.All.Any(f => f.Id == id)
                ? new RelayCommand(() => openService(id)) : null;
            return new GuideStepViewModel(i + 1, step.Text, readings, live, service);
        }).ToList();
        return new GuideViewModel(guide.Title, guide.Summary, guide.Safety, steps, guide.SourceList.Select(u => new SourceLink(u, _openUrl)).ToList());
    }

    private async Task ClearAsync()
    {
        Confirming = false;
        if (_session.Backend is not { } backend) return;
        var identity = _session.LastScan?.Ecus.FirstOrDefault(e => e.Ecu.Id == Ecu.Id)?.Identity;
        if (!_session.IsDemo)
        {
            var guard = await WriteGuard.CheckAsync(backend, Ecu, identity, WriteKind.ClearFaults,
                _session.Vehicle?.Modules.FirstOrDefault(m => m.IsEngine), _session.Measurements);
            if (!guard.Allowed) { Message = $"Not cleared: {guard.Reason}"; return; }
        }
        await backend.ClearFaultsAsync(Ecu);
        var remaining = new VehicleScanner(backend, _session.Codes).Describe(await backend.ReadFaultsAsync(Ecu), Ecu, identity);
        Fill(remaining);
        var real = remaining.Count(f => !f.IsInfo);
        Message = real == 0
            ? "Fault memory cleared. Drive the car, then read it again to see which faults come back." + (remaining.Count > 0 ? " The module kept its background entries: many modules don't let those be cleared, and they never light a warning." : "")
            : "Cleared, but these came straight back: their cause is still there.";
        Cleared?.Invoke(Ecu, remaining, Message);
    }
}

public sealed class FaultsViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly Action<Fault, EcuDefinition> _showOnCar;
    private readonly Action<string> _openUrl;
    private string? _error;

    public FaultsViewModel(SessionState session, Action<Fault, EcuDefinition> showOnCar, Action<string> openUrl)
    {
        _session = session;
        _showOnCar = showOnCar;
        _openUrl = openUrl;
        RefreshCommand = new AsyncCommand(RefreshAsync, () => _session.IsConnected && !_session.IsSnapshot && _session.LastScan is not null && !_session.IsWatching && _session.BusyWith is null, e => Error = Problems.Describe(e));
        _session.ScanUpdated += () => OnUi(Rebuild);
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.Backend) or nameof(SessionState.LastScan)) RefreshCommand.RaiseCanExecuteChanged();
        };
    }

    public override string Title => "Faults";
    public override Geometry Icon => Icons.Faults;

    public ObservableCollection<FaultGroupViewModel> Groups { get; } = [];

    /// <summary>Faults that most likely share one cause (a voltage dip, one module the others lost contact with).</summary>
    public ObservableCollection<CauseGroup> Causes { get; } = [];
    public bool HasCauses => Causes.Count > 0;

    /// <summary>The car's story: every dash warning the instrument cluster remembers, grouped into moments and explained.</summary>
    public ObservableCollection<StoryItem> Story { get; } = [];
    public bool HasStory => Story.Count > 0;
    public string StoryHeadline => _session.LastScan?.Story is { } s
        ? $"Your car's story: {s.Entries} warnings the instrument cluster remembers" + (s.LastKm is { } km ? $", up to ~{DisplayUnits.Distance(km)}" : "")
        : Story.Count > 0 ? "Your car's story: when its faults were stored" : "";
    /// <summary>Whether faults could be placed on the timeline, and why not when they couldn't.</summary>
    public string StoryNote { get => _storyNote; private set { if (Set(ref _storyNote, value)) Raise(nameof(ShowStoryNote)); } }
    public bool ShowStoryNote => _storyOpen && _storyNote.Length > 0;
    private string _storyNote = "";
    private bool _storyOpen = true;
    public bool StoryOpen { get => _storyOpen; set { if (Set(ref _storyOpen, value)) { Raise(nameof(StoryToggleText)); Raise(nameof(ShowStoryNote)); } } }
    public string StoryToggleText => _storyOpen ? "Hide" : "Show";
    public RelayCommand ToggleStoryCommand => new(() => StoryOpen = !StoryOpen);

    /// <summary>What changed across every scan of this car on this computer.</summary>
    public ObservableCollection<TrendItem> Trends { get; } = [];
    public bool HasTrends => Trends.Count > 0;
    private string _trendsHeadline = "";
    public string TrendsHeadline { get => _trendsHeadline; private set => Set(ref _trendsHeadline, value); }
    private string _trendsNote = "";
    public string TrendsNote { get => _trendsNote; private set => Set(ref _trendsNote, value); }

    private void RebuildTrends()
    {
        Trends.Clear();
        TrendsHeadline = TrendsNote = "";
        if (_session.LastScan?.Health is { } h)
        {
            foreach (var t in h.Trends) Trends.Add(new TrendItem(t));
            TrendsHeadline = $"Health over time: {h.Scans} quick test{(h.Scans == 1 ? "" : "s")} since {h.Since.LocalDateTime:d MMM yyyy}";
            TrendsNote = Trends.Count > 0
                ? (h.MadeUp ? "A made-up history for the demo car. " : "") + "Klemme15 compares every quick test of this car on this computer, so slow changes show up before they become faults."
                : h.Scans < 3
                    ? "Nothing to compare yet. Each quick test is saved on this computer; after a few, slow changes (a battery resting lower, fuel trims creeping) show up here."
                    : "Nothing is drifting. Battery, charging, fuel trims and faults look the same as in earlier quick tests.";
        }
        Raise(nameof(HasTrends));
        Raise(nameof(ShowTrendsCard));
    }

    public bool ShowTrendsCard => TrendsHeadline.Length > 0;

    /// <summary>"Buying this car?" (set by the main window, which owns the dialogs).</summary>
    public PurchaseCheckViewModel? Purchase { get; set; }

    /// <summary>"Battery going flat?": the battery drain finder.</summary>
    public DrainFinderViewModel? Drain { get; set; }

    /// <summary>"Share snapshot" (set by the main window, which owns the dialogs).</summary>
    public SnapshotShareViewModel? Share { get; set; }

    /// <summary>Navigates to the Readings page for a module.</summary>
    public Action<EcuDefinition>? OpenReadings { get; set; }

    /// <summary>Navigation for the buttons in troubleshooting guides.</summary>
    public GuideActions? GuideActions { get; set; }

    private bool _showBackground;
    private bool _showAllDetails;

    /// <summary>Open every fault card at once (tips, where to look, stored details, sources).</summary>
    public bool ShowAllDetails
    {
        get => _showAllDetails;
        set
        {
            if (!Set(ref _showAllDetails, value)) return;
            foreach (var g in Groups) foreach (var f in g.Faults) f.Expanded = value;
        }
    }

    /// <summary>Show info/shadow memory and typical leftovers of battery work too.</summary>
    public bool ShowBackground { get => _showBackground; set { if (Set(ref _showBackground, value)) Rebuild(); } }

    private IEnumerable<Fault> AllFaults => _session.LastScan?.Ecus.SelectMany(e => e.Faults) ?? [];
    public bool IsEmpty => Groups.Count == 0;
    public int FixNowCount => AllFaults.Count(f => FaultTriage.Assess(f).Priority == FaultPriority.FixNow);
    public int CheckCount => AllFaults.Count(f => FaultTriage.Assess(f).Priority == FaultPriority.CheckIt);
    public int BackgroundCount => AllFaults.Count(f => FaultTriage.Assess(f).Priority == FaultPriority.Background);
    public int ActiveCount => FixNowCount;
    public int StoredCount => CheckCount;
    public int InfoCount => BackgroundCount;
    public bool HasBackground => BackgroundCount > 0;
    public string Headline => !AllFaults.Any() ? (_session.LastScan?.UnreadEcus is > 0 ? "No faults read" : "No faults")
        : $"{FixNowCount} to fix now, {CheckCount} worth checking, {BackgroundCount} background";
    public string Verdict => !AllFaults.Any() ? ""
        : _session.IsSnapshot ? (FixNowCount > 0 ? "Start with the faults marked red; they were active when this snapshot was taken." : "No faults were active when this snapshot was taken.")
        : FixNowCount > 0 ? "Start with the faults marked red; they are active now."
        : CheckCount > 0 ? "No active faults. Clear the stored faults, drive for a few days and read them again; only those that return need repair."
        : "No repairs needed. Only background entries remain (info memory and records left by battery work).";

    public string EmptyText => _session.LastScan is null
        ? "Run a quick test on the Vehicle page. Every fault the modules report will be listed here."
        : AllFaults.Any() ? "Only background entries: tick 'Show background entries' to see them."
        : _session.LastScan?.UnreadNote is { } unread ? "No faults in the modules Klemme15 could read. " + unread
        : "No faults in any module that answered.";

    public string? Error
    {
        get => _error;
        set { if (Set(ref _error, value)) Raise(nameof(HasError)); }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);
    public AsyncCommand RefreshCommand { get; }

    private (string EcuId, string Text, DateTimeOffset Scan)? _clearNote;

    /// <summary>One module cleared on this page: every page (headline, car drawing, snapshot, buyer's check) gets the new state.</summary>
    private void OnModuleCleared(EcuDefinition ecu, IReadOnlyList<Fault> remaining, string message)
    {
        if (_session.LastScan is not { } scan) return;
        _clearNote = (ecu.Id, message, scan.Started);
        var ecus = scan.Ecus.Select(e => e.Ecu.Id == ecu.Id ? e with { Faults = remaining, Status = remaining.Count > 0 ? EcuScanStatus.Faults : EcuScanStatus.Ok } : e).ToList();
        _session.PublishScan(scan with { Ecus = ecus });
        if (!Groups.Any(g => g.Ecu.Id == ecu.Id)) Notice = $"{ecu.Name}: {message}";
    }

    private string? _notice;

    /// <summary>The result of clearing a module that then had nothing left to list.</summary>
    public string? Notice { get => _notice; private set { if (Set(ref _notice, value)) Raise(nameof(HasNotice)); } }
    public bool HasNotice => !string.IsNullOrEmpty(_notice);

    private void Rebuild()
    {
        Groups.Clear();
        if (_session.LastScan is { } scan)
            foreach (var e in scan.Ecus.Where(e => e.Faults.Count > 0).OrderByDescending(e => e.Faults.Any(f => f.State == FaultState.Present)))
            {
                var ecu = e.Ecu;
                var group = new FaultGroupViewModel(_session, ecu, e.Faults, _showOnCar, _openUrl, GuideActions,
                    v => _showBackground || v.Priority != FaultPriority.Background)
                {
                    ReadingsCommand = OpenReadings is { } open ? new RelayCommand(() => open(ecu)) : null,
                    Cleared = OnModuleCleared,
                };
                if (_clearNote is { } note && note.EcuId == ecu.Id && note.Scan == scan.Started) group.Message = note.Text;
                foreach (var item in group.Faults) item.Expanded = _showAllDetails;
                if (group.Faults.Count > 0) Groups.Add(group);
            }
        Causes.Clear();
        if (_session.LastScan is { } latest)
            foreach (var c in RootCause.Find(latest)) Causes.Add(c);
        Raise(nameof(HasCauses));
        RebuildTrends();
        Story.Clear();
        // Newest first: what happened most recently is what people ask about.
        var timeline = _session.LastScan is { } scanned ? IncidentTimeline.Build(scanned) : null;
        foreach (var incident in (timeline?.Incidents ?? []).Reverse()) Story.Add(new StoryItem(incident));
        StoryNote = timeline switch
        {
            { FaultsWithMileage: > 0, FaultsWithoutMileage: 0 } => "Faults are placed by the mileage their module stored with them.",
            { FaultsWithMileage: > 0 } t => $"Faults are placed by the mileage their module stored with them. {t.FaultsWithoutMileage} fault{(t.FaultsWithoutMileage == 1 ? "" : "s")} carry no mileage and aren't shown here.",
            { FaultsWithoutMileage: > 0, Incidents.Count: > 0 } when _session.Backend is not IJobRunner && !_session.IsSnapshot && !_session.IsDemo =>
                "Faults aren't on this timeline: the mileage a module stores with a fault is read in EDIABAS mode (your own BMW files).",
            _ => "",
        };
        foreach (var p in new[] { nameof(HasStory), nameof(StoryHeadline), nameof(IsEmpty), nameof(EmptyText), nameof(Headline), nameof(ActiveCount), nameof(StoredCount), nameof(Verdict),
                     nameof(FixNowCount), nameof(CheckCount), nameof(BackgroundCount), nameof(HasBackground), nameof(ShowFaultDataPrompt), nameof(FaultDataPrompt) })
            Raise(p);
    }

    private GarageViewModel? _faultData;

    /// <summary>Where the free fault database download lives (the Garage), so this page can offer it where it's needed.</summary>
    public GarageViewModel? FaultData
    {
        get => _faultData;
        set
        {
            _faultData = value;
            if (value is null) return;
            var needed = value.NeedsFaultData;
            value.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(GarageViewModel.NeedsFaultData) or nameof(GarageViewModel.DownloadText) or nameof(GarageViewModel.FaultDataStatus))
                    foreach (var p in new[] { nameof(ShowFaultDataPrompt), nameof(FaultDataPrompt) }) Raise(p);
                if (e.PropertyName != nameof(GarageViewModel.NeedsFaultData)) return;
                // Just installed: read the faults again so they come back with BMW's own text.
                var justInstalled = needed && !value.NeedsFaultData;
                needed = value.NeedsFaultData;
                if (justInstalled && Unexplained > 0 && RefreshCommand.CanExecute(null)) RefreshCommand.Execute(null);
            };
        }
    }

    /// <summary>Faults on this page that have only a general meaning (or none), for want of BMW's own text.</summary>
    private int Unexplained => Groups.SelectMany(g => g.Faults).Count(f =>
        f.Fault.Description is null || f.Fault.DescriptionOrigin == "klemme15-generic");

    /// <summary>
    /// Offered on a real car when some codes have only a general meaning and the free fault database isn't installed:
    /// that download gives BMW's own text for every code, which is most of what makes a scan as useful as a dealer's.
    /// </summary>
    public bool ShowFaultDataPrompt => _faultData is { NeedsFaultData: true } && !_session.IsDemo && Unexplained > 0;

    public string FaultDataPrompt => _faultData?.DownloadText ?? (Unexplained == 1
        ? "1 code here only has a general meaning. The optional fault database from the bmw-unified-db project (third-party, BMW-derived) gives BMW's own text for every code."
        : $"{Unexplained} codes here only have a general meaning. The optional fault database from the bmw-unified-db project (third-party, BMW-derived) gives BMW's own text for every code.");

    /// <summary>Re-read fault memory of every module that answered in the last scan.</summary>
    private async Task RefreshAsync()
    {
        Error = null;
        Notice = null;
        _clearNote = null;
        if (_session.Backend is not { } backend || _session.LastScan is not { } scan) return;
        var scanner = new VehicleScanner(backend, _session.Codes);
        var updated = new List<EcuScanResult>();
        var silent = new List<string>();
        foreach (var e in scan.Ecus)
        {
            if (e.Status is EcuScanStatus.Ok or EcuScanStatus.Faults && e.Note is null)
            {
                // One module that stops answering mustn't stop the others: keep its last result and say so.
                try
                {
                    var faults = scanner.Describe(await backend.ReadFaultsAsync(e.Ecu), e.Ecu, e.Identity);
                    updated.Add(e with { Faults = faults, Status = faults.Count > 0 ? EcuScanStatus.Faults : EcuScanStatus.Ok });
                }
                catch (Exception ex) when (ex is DiagnosticException or TimeoutException)
                {
                    silent.Add(e.Ecu.Name);
                    updated.Add(e);
                }
            }
            else updated.Add(e);
        }
        _session.PublishScan(scan with { Ecus = updated });
        if (silent.Count > 0)
            Error = $"{string.Join(", ", silent)} didn't answer this time, so {(silent.Count == 1 ? "its" : "their")} faults are from the last read. Check the ignition is on and read again.";
    }
}
