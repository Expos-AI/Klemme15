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

using System.Collections.ObjectModel;
using Avalonia.Media;
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

/// <summary>
/// The car drawing: every module sits where it is in the car and lights up as the quick test reaches it;
/// every fault gets a marker on the part it points at.
/// </summary>
public sealed class VehicleViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly IDialogService _dialogs;
    private readonly Dictionary<string, MarkerViewModel> _moduleMarkers = new();
    private CancellationTokenSource? _cts;
    private MarkerViewModel? _selected;
    private bool _isScanning;
    private string _progressText = "";
    private double _progress;
    private string? _error;
    private string? _discovery;
    private bool _isDiscovering;
    private string? _warning;
    private bool _confirmClearAll;

    public VehicleViewModel(SessionState session, IDialogService dialogs)
    {
        _session = session;
        _dialogs = dialogs;
        Topology = new TopologyOverlayViewModel(session) { PageBusy = () => _isScanning || _isDiscovering };
        RunCommand = new AsyncCommand(RunAsync, () => _session.IsConnected && !_session.IsSnapshot && !_session.IsWatching && _session.BusyWith is null && !_isScanning && !_isDiscovering, e => Error = Problems.Describe(e));
        CancelCommand = new RelayCommand(() => _cts?.Cancel(), () => _isScanning);
        ClearSelectionCommand = new RelayCommand(() => Select(null));
        AskClearAllCommand = new RelayCommand(() => ConfirmClearAll = true, () => HasAnythingToClear && !_session.IsSnapshot);
        CancelClearAllCommand = new RelayCommand(() => ConfirmClearAll = false);
        ClearAllCommand = new AsyncCommand(ClearAllAsync, () => _session.IsConnected && !_session.IsSnapshot && !_session.IsWatching && _session.BusyWith is null && !_isScanning && !_isDiscovering, e => Error = Problems.Describe(e));
        DiscoverCommand = new AsyncCommand(DiscoverAsync, () => _session.Backend is IModuleDiscovery && !_session.IsWatching && _session.BusyWith is null && !_isScanning && !_isDiscovering, e => Error = Problems.Describe(e));
        ExportHtmlCommand = new AsyncCommand(() => ExportAsync("html"), () => _session.LastScan is not null);
        ExportMarkdownCommand = new AsyncCommand(() => ExportAsync("md"), () => _session.LastScan is not null);
        CopyForumCommand = new AsyncCommand(CopyForumAsync, () => _session.LastScan is not null);
        ExportJsonCommand = new AsyncCommand(() => ExportAsync("json"), () => _session.LastScan is not null);
        TellUsCommand = new AsyncCommand(TellUsAsync, () => CanTellUs);

        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.IsWatching) or nameof(SessionState.BusyWith)) OnUi(() => { RunCommand.RaiseCanExecuteChanged(); ClearAllCommand.RaiseCanExecuteChanged(); DiscoverCommand.RaiseCanExecuteChanged(); Topology.RaiseCanRun(); });
            if (e.PropertyName == nameof(SessionState.Backend))
            {
                RunCommand.RaiseCanExecuteChanged();
                DiscoverCommand.RaiseCanExecuteChanged();
                Raise(nameof(IsConnected));
                Raise(nameof(NotConnected));
                OnUi(() =>
                {
                    // A scan running against the old cable or car stops; nothing said about that car stays up.
                    _cts?.Cancel();
                    Discovery = null;
                    ConfirmClearAll = false;
                    Warning = null;
                    FrmNotice = null;
                    ClearResult = null;
                    Error = null;
                    CopiedText = "";
                    Rebuild();
                });
            }
        };
        _session.ScanUpdated += () => OnUi(Rebuild);
    }

    public override string Title => Tr.Get("main.page.vehicle");
    public override Geometry Icon => Icons.Car;

    public ObservableCollection<MarkerViewModel> Markers { get; } = [];
    public ObservableCollection<FaultItemViewModel> Faults { get; } = [];

    /// <summary>Dash (Check Control) messages from the cluster: active first, then its history.</summary>
    public ObservableCollection<CheckControlItem> DashMessages { get; } = [];
    public bool HasDashMessages => DashMessages.Count > 0;
    public int ActiveDashMessages => DashMessages.Count(m => !m.IsHistory);
    public bool DashRed => DashMessages.Any(m => m.IsRed);
    public bool DashYellow => !DashRed && DashMessages.Any(m => m.IsYellow);
    public bool DashNone => HasDashMessages && !DashRed && !DashYellow;
    public string DashHeading => ActiveDashMessages switch
    {
        0 => Tr.Get("vehicle.dash.none"),
        1 => Tr.Get("vehicle.dash.one"),
        var n => Tr.F("vehicle.dash.many", n),
    };

    /// <summary>Shown when the triangle has a reason but the fault memory is empty.</summary>
    public bool DashExplainsTriangle => ActiveDashMessages > 0 && (_session.LastScan?.TotalFaults ?? 0) == 0;
    public string? DashNote => _session.LastScan?.CheckControlNote;
    public bool HasDashNote => !HasDashMessages && DashNote is not null;

    public bool IsConnected => _session.IsConnected;
    public bool NotConnected => !_session.IsConnected;
    public bool HasScan => _session.LastScan is not null;
    public bool HasFaults => Faults.Count > 0;
    public bool NoFaultsAfterScan => HasScan && !HasFaults;

    public string NoFaultsText => _session.LastScan?.UnreadEcus is > 0
        ? Tr.Get("vehicle.noFaultsUnread")
        : Tr.Get("vehicle.noFaults");

    /// <summary>Faults or Shadow / Info memory entries anywhere: both are cleared, as ISTA does.</summary>
    public bool HasAnythingToClear => _session.LastScan?.Ecus.Any(e => e.Faults.Count > 0) == true;
    public bool BeforeScan => _session.IsConnected && !HasScan && !_isScanning;

    public string Summary
    {
        get
        {
            if (_session.LastScan is not { } s) return "";
            var faults = s.TotalFaults == 1 ? Tr.Get("vehicle.summary.oneFault") : Tr.F("vehicle.summary.faults", s.TotalFaults);
            var battery = s.BatteryVoltage is { } v ? " " + Tr.F("vehicle.summary.battery", $"{v:0.0}") : "";
            var dash = s.ActiveCheckControl switch { 0 => "", 1 => " " + Tr.Get("vehicle.summary.oneDash"), var n => " " + Tr.F("vehicle.summary.dash", n) };
            // In EDIABAS mode a slow cable setting shows up as modules that don't answer, not as an error.
            var few = _session.Backend is IJobRunner && !_session.IsDemo && !_session.IsSnapshot && s.RespondingEcus < 4 && s.Ecus.Count > 8
                ? " " + Tr.Get("vehicle.summary.fewAnswered")
                : "";
            var unread = UnreadNote(s) is { } u ? " " + u : "";
            var extras = SilentExtrasNote(s) is { } x ? " " + x : "";
            return Tr.F("vehicle.summary.answered", s.RespondingEcus, s.Ecus.Count, $"{s.Elapsed.TotalSeconds:0.0}") + $"{extras} {faults}.{dash}{battery}{few}{unread}";
        }
    }

    /// <summary>VehicleScanResult.SilentExtrasNote in the app's language.</summary>
    public static string? SilentExtrasNote(VehicleScanResult s)
    {
        var silent = s.Ecus.Where(e => e.Status == EcuScanStatus.NoResponse).ToList();
        var extras = silent.Count(e => e.Ecu.Optional);
        if (extras == 0) return null;
        if (extras == silent.Count)
            return silent.Count == 1 ? Tr.Get("vehicle.silent.oneExtra") : Tr.F("vehicle.silent.allExtras", silent.Count);
        var others = string.Join(", ", silent.Where(e => !e.Ecu.Optional).Select(e => e.Ecu.Name));
        return silent.Count - extras == 1 ? Tr.F("vehicle.silent.someExtrasOne", extras, silent.Count, others)
            : Tr.F("vehicle.silent.someExtrasMany", extras, silent.Count, others);
    }

    /// <summary>VehicleScanResult.UnreadNote in the app's language.</summary>
    public static string? UnreadNote(VehicleScanResult s) => s.UnreadEcus switch
    {
        0 => null,
        1 => Tr.Get("vehicle.unread.one"),
        var n => Tr.F("vehicle.unread.many", n),
    };

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (!Set(ref _isScanning, value)) return;
            RunCommand.RaiseCanExecuteChanged();
            CancelCommand.RaiseCanExecuteChanged();
            DiscoverCommand.RaiseCanExecuteChanged();
            Topology.RaiseCanRun();
            Raise(nameof(BeforeScan));
        }
    }

    public string ProgressText { get => _progressText; private set => Set(ref _progressText, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    public string? Error
    {
        get => _error;
        set { if (Set(ref _error, value)) Raise(nameof(HasError)); }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    // ------------------------------------------------------------------ selection

    public MarkerViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!Set(ref _selected, value)) return;
            foreach (var p in new[] { nameof(HasSelection), nameof(NoSelection), nameof(SelectedTitle), nameof(SelectedKind), nameof(SelectedInfo), nameof(SelectedFaults), nameof(SelectedHasFaults) })
                Raise(p);
        }
    }

    public bool HasSelection => _selected is not null;
    public bool NoSelection => _selected is null;
    public string SelectedTitle => _selected is null ? "" : _selected.IsFaultSource ? _selected.Detail : _selected.Ecu?.Name ?? _selected.Label;
    public string SelectedKind => _selected?.Kind == MarkerKind.FaultSource ? Tr.Get("vehicle.kind.faultSource") : Tr.Get("vehicle.kind.module");
    public IReadOnlyList<FaultItemViewModel> SelectedFaults => _selected?.Faults ?? [];
    public bool SelectedHasFaults => SelectedFaults.Count > 0;

    public string SelectedInfo
    {
        get
        {
            if (_selected is null) return "";
            if (_selected.IsFaultSource) return Tr.Get("vehicle.info.faultSource");
            var ecu = _selected.Ecu!;
            var result = _session.LastScan?.Ecus.FirstOrDefault(e => e.Ecu.Id == ecu.Id);
            var status = result?.Status switch
            {
                EcuScanStatus.Ok when result.FaultsUnread => Tr.Get("vehicle.info.unread"),
                EcuScanStatus.Ok => Tr.Get("vehicle.info.ok"),
                EcuScanStatus.Faults => Tr.Get("vehicle.info.faults"),
                EcuScanStatus.NoResponse => Tr.Get("vehicle.info.noResponse"),
                EcuScanStatus.Error => Tr.F("vehicle.info.error", result.Error),
                _ => Tr.Get("vehicle.info.notAsked"),
            };
            var ident = result?.Identity?.Summary;
            var lines = new List<string>();
            if (ModuleGlossary.For(ecu) is { } what) lines.Add(what);
            lines.Add(Tr.F("vehicle.info.address", ecu.AddressHex));
            lines.Add(status);
            if (!string.IsNullOrWhiteSpace(ident)) lines.Add(ident);
            if (result?.Note is { } note) lines.Add(note);
            if (!ecu.Verified) lines.Add(Tr.Get("vehicle.info.unverified"));
            return string.Join("\n", lines);
        }
    }

    public RelayCommand ClearSelectionCommand { get; }

    public void Select(MarkerViewModel? marker)
    {
        if (_selected is not null) _selected.IsSelected = false;
        Selected = marker == _selected ? null : marker;
        if (_selected is not null) _selected.IsSelected = true;
    }

    /// <summary>Selects the marker for a fault (used by "Show on car" on the Faults page).</summary>
    public void ShowFault(Fault fault, EcuDefinition ecu)
    {
        var item = Faults.FirstOrDefault(f => f.Fault.Code == fault.Code && f.Ecu.Id == ecu.Id);
        if (item?.Marker is { } m && m != _selected) Select(m);
    }

    // ------------------------------------------------------------------ commands

    public AsyncCommand RunCommand { get; }
    public RelayCommand AskClearAllCommand { get; }
    public RelayCommand CancelClearAllCommand { get; }
    public AsyncCommand ClearAllCommand { get; }

    /// <summary>Shown above the drawing, e.g. a low battery before a scan.</summary>
    public string? Warning
    {
        get => _warning;
        private set { if (Set(ref _warning, value)) Raise(nameof(HasWarning)); }
    }

    public bool HasWarning => !string.IsNullOrEmpty(_warning);

    private string? _frmNotice;
    private bool _frmFragile;

    /// <summary>What the quick test found out about the footwell module (FRM3 or not), shown above the car.</summary>
    public string? FrmNotice
    {
        get => _frmNotice;
        private set { if (Set(ref _frmNotice, value)) { Raise(nameof(HasFrmNotice)); Raise(nameof(FrmFragile)); Raise(nameof(FrmSafe)); } }
    }

    public bool HasFrmNotice => !string.IsNullOrEmpty(_frmNotice);

    /// <summary>One line above the car; the full rules are one click away. Writes still show the full warning where they happen.</summary>
    public string FrmShort { get => _frmShort; private set => Set(ref _frmShort, value); }
    private string _frmShort = "";
    public bool FrmFragile => HasFrmNotice && _frmFragile;
    public bool FrmSafe => HasFrmNotice && !_frmFragile;

    private void UpdateFrmNotice(VehicleScanResult scan)
    {
        var frm = scan.Ecus.FirstOrDefault(e => FrmGuard.IsFootwellModule(e.Ecu) && e.Identity is not null);
        if (frm is null) { FrmNotice = null; return; }
        var a = FrmGuard.Assess(frm.Identity);
        // Only a confirmed FRM3 gets the loud banner; an unidentified one still gets the strict rules, said calmly.
        _frmFragile = a.Generation == FrmGeneration.Frm3;
        FrmShort = _frmFragile
            ? Tr.F("vehicle.frm.fragile", a.Label)
            : frm.Identity!.PartNumber is { } p ? Tr.F("vehicle.frm.strictPart", a.Label, p) : Tr.F("vehicle.frm.strict", a.Label);
        FrmNotice = frm.Identity!.PartNumber is { } pn ? Tr.F("vehicle.frm.noticePart", a.Label, pn, a.Advice) : $"{a.Label}: {a.Advice}";
    }

    public bool ConfirmClearAll
    {
        get => _confirmClearAll;
        set { if (Set(ref _confirmClearAll, value)) Raise(nameof(NotConfirmClearAll)); }
    }

    public bool NotConfirmClearAll => !_confirmClearAll;

    public string ClearAllQuestion =>
        Tr.F("vehicle.clear.question", _session.LastScan?.Ecus.Count(e => e.Faults.Count > 0) ?? 0) +
        (_session.LastScan?.Ecus.Any(e => e.Ecu.IsEngine && e.Faults.Count > 0) == true ? " " + Tr.Get("vehicle.clear.engineOff") : "");

    /// <summary>Clears every module that reported faults, then runs the quick test again.</summary>
    private async Task ClearAllAsync()
    {
        ConfirmClearAll = false;
        if (_session.Backend is not { } backend || _session.LastScan is not { } scan) return;
        await Topology.StopAndWaitAsync();
        var failed = new List<string>();
        var skipped = new List<string>();
        var cleared = new HashSet<string>();
        var clearing = _session.ClaimBus("Clearing faults");
        try
        {
            foreach (var e in scan.Ecus.Where(e => e.Faults.Count > 0))
            {
                if (!ReferenceEquals(_session.Backend, backend)) return;   // the cable dropped or another car was chosen
                try
                {
                    if (!_session.IsDemo)
                    {
                        var guard = await WriteGuard.CheckAsync(backend, e.Ecu, e.Identity, WriteKind.ClearFaults,
                            _session.Vehicle?.Modules.FirstOrDefault(m => m.IsEngine), _session.Measurements);
                        if (!guard.Allowed) { skipped.Add($"{e.Ecu.Name} ({guard.Reason})"); continue; }
                    }
                    try { await backend.ClearFaultsAsync(e.Ecu); }
                    catch (BackgroundNotClearedException ex) { _session.Log.Note(ex.Message); }   // its faults were cleared; the quick test shows what it kept
                    cleared.Add(e.Ecu.Id);
                }
                catch (Exception ex) when (ex is DiagnosticException or NotSupportedException or TimeoutException) { failed.Add(e.Ecu.Name); }
            }
        }
        finally { clearing.Dispose(); }
        // Only modules that were actually cleared: faults of a module left alone or that refused are still the old ones,
        // not faults that came back.
        var before = scan.Ecus.Where(e => cleared.Contains(e.Ecu.Id))
            .SelectMany(e => e.Faults.Where(f => !f.IsInfo).Select(f => (e.Ecu.Id, f.Code))).ToHashSet();
        if (await ScanAsync())
        {
            // Faults that came straight back are active now: say so on each of them, not only in the summary.
            if (_session.LastScan is { } after) _session.PublishScan(ClearCheck.Mark(after, before));
            ClearResult = AfterClear(before, _session.LastScan, scan.Ecus.Where(e => cleared.Contains(e.Ecu.Id)).Select(e => e.Ecu).ToList());
        }
        else if (ReferenceEquals(_session.Backend, backend))
            ClearResult = Tr.Get("vehicle.clear.checkStopped");
        else return;
        var problems = new List<string>();
        if (failed.Count > 0) problems.Add(Tr.F("vehicle.clear.failed", string.Join(", ", failed)));
        if (skipped.Count > 0) problems.Add(Tr.F("vehicle.clear.skipped", string.Join("; ", skipped)));
        if (problems.Count > 0) Error = string.Join("\n", problems);
    }

    private string? _clearResult;

    /// <summary>What the quick test after "Clear all" found: faults that came straight back, background entries kept.</summary>
    public string? ClearResult { get => _clearResult; private set { if (Set(ref _clearResult, value)) Raise(nameof(HasClearResult)); } }
    public bool HasClearResult => !string.IsNullOrEmpty(_clearResult);

    internal static string? AfterClear(IReadOnlySet<(string Ecu, string Code)> before, VehicleScanResult? after, IReadOnlyList<EcuDefinition> cleared)
    {
        if (after is null) return null;
        // A module that didn't answer afterwards has an empty list too, which mustn't count as "nothing came back".
        var unread = ClearCheck.NotReadAgain(cleared, after);
        before = before.Where(b => unread.All(u => u.Id != b.Ecu)).ToHashSet();
        var back = after.Ecus.SelectMany(e => e.Faults.Where(f => !f.IsInfo && before.Contains((e.Ecu.Id, f.Code))).Select(f => $"{e.Ecu.Name}: {f.Code}")).ToList();
        var kept = after.Ecus.Where(e => e.Faults.Any(f => f.IsInfo)).Select(e => e.Ecu.Name).ToList();
        var parts = new List<string>();
        if (before.Count > 0)
            parts.Add(back.Count == 0 ? Tr.Get("vehicle.clear.noneBack")
                : back.Count == 1 ? Tr.F("vehicle.clear.backOne", string.Join(", ", back))
                : Tr.F("vehicle.clear.backMany", string.Join(", ", back)));
        if (unread.Count > 0)
            parts.Add(Tr.F("vehicle.clear.notReadAgain", string.Join(", ", unread.Select(u => u.Name))));
        if (kept.Count > 0)
            parts.Add(Tr.F("vehicle.clear.kept", string.Join(", ", kept)));
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    /// <summary>
    /// Low voltage makes modules log false faults, which is why dealer tools want a charger connected.
    /// Reads the battery voltage through the engine computer when the car reports it.
    /// </summary>
    /// <summary>Engine values read with the battery check, kept for the health snapshot.</summary>
    private IReadOnlyDictionary<string, double> _engineReadings = new Dictionary<string, double>();

    private async Task<double?> CheckBatteryAsync(IDiagnosticBackend backend, VehicleFamily vehicle, bool afterScan = false)
    {
        _engineReadings = new Dictionary<string, double>();
        var engine = vehicle.Modules.FirstOrDefault(m => m.IsEngine);
        if (engine is null) return null;
        try
        {
            // The standard OBD value first; many BMW engine computers (MSV70 among them) don't answer it, so then
            // BMW's own battery voltage measurement. Engine speed, coolant and fuel trims ride along for the health history.
            var signals = new EngineSignals(backend, engine, _session.Measurements);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(afterScan ? 15 : 5));
            var read = await signals.ReadAsync(["voltage"], cts.Token);
            var all = new Dictionary<string, double>(read);
            try
            {
                using var more = new CancellationTokenSource(TimeSpan.FromSeconds(afterScan ? 15 : 6));
                foreach (var kv in await signals.ReadAsync(["rpm", "coolant", "ltft1", "ltft2"], more.Token)) all[kv.Key] = kv.Value;
            }
            catch (Exception) { /* the extras are optional */ }
            // The cable dropped meanwhile: this reading is of a car that isn't connected any more.
            if (!ReferenceEquals(_session.Backend, backend)) return null;
            _engineReadings = all;
            double? v = read.TryGetValue("voltage", out var volts) ? volts : null;
            _session.Voltage = v;
            Warning = v switch
            {
                < 12.0 => Tr.F("vehicle.battery.low", $"{v:0.0}")
                          + (FrmGuard.FamiliesWithFrm.Contains(vehicle.Id)
                              ? " " + Tr.Get("vehicle.battery.lowFrm")
                              : ""),
                < 12.4 => Tr.F("vehicle.battery.engineOff", $"{v:0.0}"),
                > 15.2 => Tr.F("vehicle.battery.high", $"{v:0.0}"),
                _ => null,
            };
            return v;
        }
        catch (Exception) { return null; }
    }
    public AsyncCommand DiscoverCommand { get; }

    /// <summary>Result of "Find other modules", shown in the side panel.</summary>
    public string? Discovery
    {
        get => _discovery;
        private set { if (Set(ref _discovery, value)) Raise(nameof(HasDiscovery)); }
    }

    public bool HasDiscovery => !string.IsNullOrEmpty(_discovery);

    private async Task DiscoverAsync()
    {
        if (_session.Backend is not IModuleDiscovery discovery || _session.Vehicle is not { } vehicle) return;
        var addresses = Klemme15.Data.VehicleDatabase.UnlistedAddresses(vehicle);
        await Topology.StopAndWaitAsync();
        _isDiscovering = true;
        DiscoverCommand.RaiseCanExecuteChanged();
        RunCommand.RaiseCanExecuteChanged();
        ClearAllCommand.RaiseCanExecuteChanged();
        Discovery = Tr.F("vehicle.discover.asking", addresses.Count);
        // Discovery talks on the cable like the quick test does, so other pages wait for it the same way.
        var bus = _session.ClaimBus("The quick test");
        var done = false;
        try
        {
            var progress = new UiProgress<int>(n => Discovery = Tr.F("vehicle.discover.progress", n, addresses.Count));
            var found = await discovery.DiscoverAsync(addresses, progress);
            Discovery = found.Count == 0
                ? Tr.Get("vehicle.discover.none")
                : (found.Count == 1 ? Tr.Get("vehicle.discover.foundOne") : Tr.F("vehicle.discover.foundMany", found.Count)) + "\n"
                  + string.Join("\n", found.Select(m => $"{m.AddressHex}  {m.Identity.Summary}"))
                  + "\n" + Tr.Get("vehicle.discover.report");
            foreach (var m in found) _session.Log.Note($"Discovered module at {m.AddressHex}: {m.Identity.Summary}");
            done = true;
        }
        finally
        {
            bus.Dispose();
            // A failed search mustn't leave "Asking N other addresses..." behind; the error says what happened.
            if (!done) Discovery = null;
            _isDiscovering = false;
            Topology.RaiseCanRun();
            DiscoverCommand.RaiseCanExecuteChanged();
            RunCommand.RaiseCanExecuteChanged();
            ClearAllCommand.RaiseCanExecuteChanged();
        }
    }
    public RelayCommand CancelCommand { get; }
    public AsyncCommand ExportHtmlCommand { get; }
    public AsyncCommand ExportMarkdownCommand { get; }
    public AsyncCommand ExportJsonCommand { get; }
    public AsyncCommand TellUsCommand { get; }

    /// <summary>Live values pinned to the car drawing.</summary>
    public TopologyOverlayViewModel Topology { get; }

    public override void OnHidden() => Topology.Stop();

    public override void OnShown()
    {
        RunCommand.RaiseCanExecuteChanged();
        if (Markers.Count == 0) Rebuild();
    }

    private Task RunAsync() => ScanAsync();

    /// <summary>Runs the quick test; true when it went all the way through on the same cable and car.</summary>
    private async Task<bool> ScanAsync()
    {
        var backend = _session.Backend;
        var vehicle = _session.Vehicle;
        if (backend is null || vehicle is null) return false;
        await Topology.StopAndWaitAsync();

        Error = null;
        Warning = null;
        ClearResult = null;
        Select(null);
        _session.PublishScan(null);
        // The quick test holds the cable: live data, tests and service functions on other pages wait for it.
        using var bus = _session.ClaimBus("The quick test");
        IsScanning = true;
        _cts = new CancellationTokenSource();
        ProgressText = Tr.Get("vehicle.progress.battery");
        // On DS2 cars the engine values come over OBD-II, whose slow wake-up takes six seconds and leaves the engine computer
        // waiting for OBD-II requests. There the battery is read after the quick test, when it's already awake (issue #52).
        var batteryLast = backend is not IJobRunner && vehicle.Modules.Any(m => m.Protocol == BusProtocol.Ds2);
        _engineReadings = new Dictionary<string, double>();
        var battery = batteryLast ? null : await CheckBatteryAsync(backend, vehicle);
        var progress = new UiProgress<ScanProgress>(p =>
        {
            Progress = p.Total == 0 ? 0 : 100.0 * p.Done / p.Total;
            ProgressText = ProgressMessage(p);
            if (p.Current is { } cur && _moduleMarkers.TryGetValue(cur.Id, out var asking)) asking.State = MarkerState.Asking;
            if (p.Latest is { } r && _moduleMarkers.TryGetValue(r.Ecu.Id, out var done)) done.State = StateOf(r);
        });

        try
        {
            var scan = await new VehicleScanner(backend, _session.Codes).ScanAsync(
                vehicle.Modules, $"{vehicle.Id} {_session.Model?.Name}".Trim(), progress, _cts.Token);
            // The cable dropped or another car was chosen mid-scan: this result belongs to nothing on screen now.
            if (!ReferenceEquals(_session.Backend, backend)) { ProgressText = ""; return false; }
            if (batteryLast && !scan.Cancelled && scan.Ecus.Any(r => r.Ecu.IsEngine && r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults))
            {
                ProgressText = Tr.Get("vehicle.progress.battery");
                battery = await CheckBatteryAsync(backend, vehicle, afterScan: true);
                if (!ReferenceEquals(_session.Backend, backend)) { ProgressText = ""; return false; }
            }
            Progress = 100;
            ProgressText = scan.Cancelled ? Tr.Get("vehicle.progress.stopped") : "";
            var final = scan with { BatteryVoltage = battery };
            if (!scan.Cancelled && !_session.IsDemo && backend is IJobRunner
                && CableCheck.EdiabasPartialHelp(scan.RespondingEcus,
                       scan.Ecus.Any(r => r.Ecu.IsEngine && r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults),
                       scan.Ecus.Count(r => CableCheck.IsNoFile(r.Error))) is { } partial)
                Warning = partial;
            else if (!scan.Cancelled && !_session.IsDemo && scan.RespondingEcus == 0)
                Warning = CableCheck.NoAnswerHelp(dcan: vehicle.Cable == "DCan");
            else if (!scan.Cancelled && !_session.IsDemo && vehicle.Cable == "KLine" && (CableCheck.KLinePartialHelp(scan) ?? CableCheck.KLineNoEngineHelp(scan)) is { } pins)
                Warning = pins;
            _session.RecordHealth(final, _engineReadings);
            _session.PublishScan(_session.WithHealth(final));
            UpdateFrmNotice(scan);
            return !scan.Cancelled;
        }
        finally
        {
            IsScanning = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    private static MarkerState StateOf(EcuScanResult r) => r.Status switch
    {
        EcuScanStatus.Ok when r.FaultsUnread => MarkerState.Unread,
        EcuScanStatus.Ok => MarkerState.Ok,
        EcuScanStatus.Faults => r.Faults.Any(f => f.State == FaultState.Present && !f.IsInfo) ? MarkerState.Active : MarkerState.Stored,
        EcuScanStatus.NoResponse => MarkerState.Absent,
        EcuScanStatus.Error => MarkerState.Stored,
        _ => MarkerState.Idle,
    };

    /// <summary>The scanner's progress in the app's language (its own Message is English, for the log).</summary>
    private static string ProgressMessage(ScanProgress p)
    {
        if (p.Latest is { } r)
            return r.Status switch
            {
                EcuScanStatus.Ok => Tr.F("vehicle.progress.ok", r.Ecu.Name),
                EcuScanStatus.Faults => Tr.F("vehicle.progress.faults", r.Ecu.Name),
                EcuScanStatus.NoResponse => Tr.F("vehicle.progress.noResponse", r.Ecu.Name),
                _ => Tr.F("vehicle.progress.error", r.Ecu.Name),
            };
        // Every module asked: what's left is the cluster's dash messages.
        if (p.Current is { } cur) return p.Done >= p.Total ? Tr.Get("vehicle.progress.dash") : Tr.F("vehicle.progress.asking", cur.Name);
        return p.Message == "Reading VIN" ? Tr.Get("vehicle.progress.vin") : Tr.Get("vehicle.progress.probe");
    }

    /// <summary>Rebuilds every marker and the fault list from the vehicle and the latest scan.</summary>
    private void Rebuild()
    {
        var selectedId = _selected?.Id;
        Select(null);
        Markers.Clear();
        Faults.Clear();
        DashMessages.Clear();
        _moduleMarkers.Clear();
        var cc = _session.LastScan?.CheckControl ?? [];
        foreach (var m in cc.Where(m => m.Active).Concat(cc.Where(m => !m.Active).Take(8))) DashMessages.Add(new CheckControlItem(m));

        if (_session.Vehicle is { } vehicle)
        {
            foreach (var ecu in vehicle.Modules.Where(m => m.Position is not null))
            {
                var m = new MarkerViewModel(MarkerKind.Module, ecu.Id, ecu.Id.Split('.').Last(), ecu.Position!.Value, Select)
                {
                    Ecu = ecu,
                    Detail = ModuleGlossary.Describe(ecu),
                };
                _moduleMarkers[ecu.Id] = m;
            }
            MarkerLayout.SpreadModules(_moduleMarkers.Values.ToList());
            foreach (var m in _moduleMarkers.Values) Markers.Add(m);
        }

        if (_session.LastScan is { } scan)
        {
            var sources = new Dictionary<string, MarkerViewModel>();
            foreach (var result in scan.Ecus)
            {
                if (_moduleMarkers.TryGetValue(result.Ecu.Id, out var mm)) mm.State = StateOf(result);
                foreach (var fault in result.Faults.Where(f => !f.IsInfo))
                {
                    var where = _session.Locate(fault, result.Ecu);
                    var item = new FaultItemViewModel(fault, result.Ecu, where?.Title, where?.IsComponent == true);
                    Faults.Add(item);
                    if (where is null) continue;

                    MarkerViewModel marker;
                    if (!where.IsComponent && mm is not null) marker = mm;   // the module itself is the best we know
                    else
                    {
                        var key = $"{where.Position.X:0},{where.Position.Y:0}";
                        if (!sources.TryGetValue(key, out marker!))
                        {
                            marker = new MarkerViewModel(MarkerKind.FaultSource, "src:" + key, where.Title, where.Position, Select) { Detail = where.Title };
                            sources[key] = marker;
                        }
                    }
                    marker.Faults.Add(item);
                    if (marker.IsFaultSource)
                        marker.State = marker.Faults.Any(f => f.IsActive) ? MarkerState.Active : MarkerState.Stored;
                    if (mm is not null && marker != mm) mm.Faults.Add(item);
                    item.Marker = marker;
                    item.ShowCommand = new RelayCommand(() => Select(item.Marker));
                }
            }
            foreach (var s in sources.Values)
                s.Label = string.Join("  ", s.Faults.Select(f => f.Code).Distinct());
            MarkerLayout.CombineCrowdedLabels(sources.Values.ToList(), Markers.Where(m => m.IsModule).ToList());
            foreach (var s in sources.Values)
                Markers.Add(s);   // fault sources drawn above modules
        }

        // Active faults first, then by module.
        var ordered = Faults.OrderByDescending(f => f.IsActive).ThenBy(f => f.ModuleName).ToList();
        Faults.Clear();
        foreach (var f in ordered) Faults.Add(f);

        foreach (var p in new[] { nameof(HasScan), nameof(HasFaults), nameof(NoFaultsAfterScan), nameof(NoFaultsText), nameof(BeforeScan), nameof(Summary), nameof(ClearAllQuestion),
                                  nameof(HasDashMessages), nameof(ActiveDashMessages), nameof(DashRed), nameof(DashYellow), nameof(DashNone), nameof(DashHeading),
                                  nameof(DashExplainsTriangle), nameof(DashNote), nameof(HasDashNote) })
            Raise(p);
        AskClearAllCommand.RaiseCanExecuteChanged();
        ExportHtmlCommand.RaiseCanExecuteChanged();
        ExportMarkdownCommand.RaiseCanExecuteChanged();
        ExportJsonCommand.RaiseCanExecuteChanged();
        CopyForumCommand.RaiseCanExecuteChanged();
        TellUsCommand.RaiseCanExecuteChanged();
        Raise(nameof(CanTellUs));
        if (selectedId is not null && Markers.FirstOrDefault(m => m.Id == selectedId) is { } again) Select(again);
    }

    public AsyncCommand CopyForumCommand { get; }

    private string _copied = "";

    /// <summary>"Copied: paste it into your forum post" after the forum summary was copied.</summary>
    public string CopiedText { get => _copied; private set => Set(ref _copied, value); }

    private async Task CopyForumAsync()
    {
        if (_session.LastScan is not { } scan) return;
        var car = _session.Model is { } m ? $"{_session.Vehicle?.Id} {m.Name} ({m.Engine})" : null;
        var text = ReportWriter.ToForumPost(scan, car);
        if (await _dialogs.CopyTextAsync(text))
            CopiedText = Tr.Get("vehicle.copied");
        else
            await _dialogs.SaveTextAsync(Tr.Get("vehicle.saveForumTitle"), $"klemme15-forum-{scan.Started:yyyyMMdd-HHmm}.md", "md", text);
    }

    /// <summary>A quick test of a real car: a demo, a snapshot or a played-back recording proves nothing about a car.</summary>
    public bool CanTellUs => _session.LastScan is { Cancelled: false } && _session is { IsDemo: false, IsSnapshot: false, IsReplay: false };

    /// <summary>Opens the test report form in the browser with this quick test filled in. Nothing is sent until the owner sends it there.</summary>
    private async Task TellUsAsync()
    {
        if (_session.LastScan is not { } scan) return;
        var car = string.Join(" ", new[] { scan.Chassis ?? _session.Vehicle?.Id, _session.Model?.Name, _session.Model?.EngineCode }.Where(s => !string.IsNullOrEmpty(s)));
        var computer = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "Mac" : "Linux";
        var version = typeof(VehicleViewModel).Assembly.GetName().Version?.ToString(3) ?? "";
        await _dialogs.OpenUrlAsync(CarReport.Url(scan, car, version, computer, _session.SupportsJobs, _session.TestResults));
    }

    private async Task ExportAsync(string ext)
    {
        if (_session.LastScan is not { } scan) return;
        var content = ext switch
        {
            "json" => ReportWriter.ToJson(scan),
            "md" => ReportWriter.ToMarkdown(scan),
            _ => ReportWriter.ToHtml(scan),
        };
        var name = $"klemme15-{scan.Chassis?.Replace(' ', '-')}-{scan.Started:yyyyMMdd-HHmm}.{ext}";
        await _dialogs.SaveTextAsync(Tr.Get("vehicle.saveReportTitle"), name, ext, content);
    }
}
