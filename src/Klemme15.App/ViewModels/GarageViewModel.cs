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
using Klemme15.Serial;

namespace Klemme15.App.ViewModels;

public sealed class FamilyOption(VehicleFamily family) : ViewModelBase
{
    private bool _isSelected;
    public VehicleFamily Family { get; } = family;
    public string Name => Family.Id == "E9x" ? "E90 / E91 / E92 / E93" : Family.IsBeta ? Family.Id + " beta" : Family.Id;
    public string Years => Family.Years;

    /// <summary>The short label on the family's chip; 13 full-width rows pushed the model list off small screens.</summary>
    public string ChipName => Family.Id == "E9x" ? "E90–E93" : Family.IsBeta ? Family.Id + " beta" : Family.Id;
    public string Tip => $"{Family.Name}, {Family.Years}";
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public RelayCommand? SelectCommand { get; set; }
}

/// <summary>A car that matches the Garage's search box.</summary>
public sealed class CarSearchResult(VehicleMatch match, Action<string> pick)
{
    public string Title => $"{match.Family.Id} {match.Model.Name}";
    public string Detail => $"{match.Model.Years}, {match.Model.Engine}";
    public RelayCommand PickCommand { get; } = new(() => pick(match.Model.Id));
}

public sealed class CableFindingViewModel(CableFinding finding)
{
    public string Title => finding.Title;
    public string Detail => finding.Detail;
    public bool IsWarn => finding.Level == CheckLevel.Warn;
    public bool IsAsk => finding.Level == CheckLevel.Ask;
    public bool IsGood => finding.Level == CheckLevel.Good;
    public bool IsInfo => finding.Level == CheckLevel.Info;
}

/// <summary>Start page: choose the car, then open its demo or connect the cable.</summary>
public sealed class GarageViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly IDialogService _dialogs;
    private readonly AppSettings _settings;
    private readonly Action _onConnected;
    private FamilyOption _family;
    private VehicleModel? _model;
    private PortInfo? _port;
    private bool _showCable;
    private bool _useEdiabas;
    private string? _ediabasPath;
    private bool _trustDsr;
    private string? _error;
    private bool _busy;
    private string _ediabasStatus = "";
    private string _faultDataStatus = "Checking for official BMW fault texts...";
    private string? _downloadText;
    private bool _downloading;
    private StartupInfo? _startup;

    public GarageViewModel(SessionState session, IDialogService dialogs, AppSettings settings, Action onConnected, StartupInfo? startup = null)
    {
        _startup = startup;
        _session = session;
        _dialogs = dialogs;
        _settings = settings;
        _onConnected = onConnected;

        Families = session.Database.Vehicles.Select(f => new FamilyOption(f)).ToList();
        foreach (var f in Families) f.SelectCommand = new RelayCommand(() => SelectFamily(f));
        _family = Families.FirstOrDefault(f => f.Family.Id == settings.VehicleId) ?? Families[0];
        _family.IsSelected = true;
        _model = _family.Family.Models.FirstOrDefault(m => m.Id == settings.ModelId) ?? _family.Family.Models.FirstOrDefault();
        _useEdiabas = settings.UseEdiabas && EdiabasAvailable;
        _ediabasPath = settings.EdiabasPath;
        _elm327 = settings.Elm327;
        _trustDsr = settings.TrustDsr;
        _recordSessions = settings.RecordSessions;

        // While a job is changing the car, switching cars or disconnecting would cut it off: these wait.
        OpenDemoCommand = new AsyncCommand(() => ConnectAsync(demo: true), () => !_busy && !_session.JobRunning && _model is not null, e => Error = Problems.Describe(e));
        OpenSnapshotCommand = new AsyncCommand(OpenSnapshotAsync, () => !_busy && !_session.JobRunning, e => Error = Problems.Describe(e));
        CompareSnapshotsCommand = new AsyncCommand(CompareSnapshotsAsync, null, e => Error = Problems.Describe(e));
        PlayRecordingCommand = new AsyncCommand(PlayRecordingAsync, () => !_busy && !_session.JobRunning, e => Error = Problems.Describe(e));
        ConnectCarCommand = new AsyncCommand(() => ConnectAsync(demo: false), () => !_busy && !_session.JobRunning && _model is not null && (_port is not null || UsesNetwork), e => Error = Problems.Describe(e));
        ShowCableCommand = new RelayCommand(() => ShowCable = true);
        DisconnectCommand = new AsyncCommand(_session.DisconnectAsync, () => _session.IsConnected && !_session.JobRunning);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        CheckCableCommand = new RelayCommand(() => _ = CheckCableAsync(tryOpen: !_session.IsConnected, pressed: true), () => _port is not null && !UsesNetwork && !_busy);
        BrowseEdiabasCommand = new AsyncCommand(BrowseEdiabasAsync);
        DownloadFaultDataCommand = new AsyncCommand(DownloadFaultDataAsync, () => !_downloading, e => { _downloading = false; DownloadText = null; FaultDataStatus = $"Download failed ({e.Message}). Check your internet connection and try again."; DownloadFaultDataCommand?.RaiseCanExecuteChanged(); });
        OpenFaultDataPageCommand = new AsyncCommand(() => _dialogs.OpenUrlAsync(FaultDataDownload.ProjectUrl));
        OpenFaultDataLicenseCommand = new AsyncCommand(() => _dialogs.OpenUrlAsync(FaultDataDownload.LicenseUrl));
        ChooseEcuFolderCommand = new AsyncCommand(ChooseEcuFolderAsync);
        DownloadReadingsCommand = new AsyncCommand(DownloadReadingsAsync, () => !_downloading,
            e => { _downloading = false; DownloadText = null; FaultDataStatus = $"Download failed ({e.Message}). Check your internet connection and try again."; DownloadReadingsCommand?.RaiseCanExecuteChanged(); DownloadFaultDataCommand.RaiseCanExecuteChanged(); });

        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.JobRunning))
            {
                foreach (var c in new[] { OpenDemoCommand, OpenSnapshotCommand, PlayRecordingCommand, ConnectCarCommand, DisconnectCommand }) c.RaiseCanExecuteChanged();
                return;
            }
            if (e.PropertyName is not nameof(SessionState.Backend)) return;
            DisconnectCommand.RaiseCanExecuteChanged();
            Raise(nameof(IsConnected));
            Raise(nameof(ShowStartHere));
            Raise(nameof(ShowConnectHelp));
            Raise(nameof(ConnectedText));
        };
        _session.HistoryChanged += () => OnUi(RebuildCars);
        RebuildCars();
        RebuildPreview();
        RefreshPorts();
        if (EdiabasAvailable) _ = FindEdiabasAsync();
        if (startup?.Official is { } official) ShowFaultData(official);
        else _ = RefreshFaultDataAsync();
        _startup = null;   // only for the first look; later refreshes look again
    }

    // ------------------------------------------------------------------ official fault texts

    /// <summary>Which official BMW fault texts this computer has.</summary>
    public string FaultDataStatus { get => _faultDataStatus; private set => Set(ref _faultDataStatus, value); }

    private bool _needsFaultData;

    /// <summary>True until the user has official fault texts (download or own files); shows the prompt at the top.</summary>
    public bool NeedsFaultData { get => _needsFaultData; private set => Set(ref _needsFaultData, value); }

    /// <summary>Download progress text, or null when not downloading.</summary>
    public string? DownloadText { get => _downloadText; private set { Set(ref _downloadText, value); Raise(nameof(IsDownloading)); } }
    public bool IsDownloading => _downloadText is not null;
    public string DownloadButtonText => FaultDataDownload.ReadManifest() is null ? $"Download fault database ({FaultDataDownload.ApproxSize})" : "Update fault database";
    public string FaultDataProject => FaultDataDownload.ProjectUrl.Replace("https://", "");

    public AsyncCommand DownloadFaultDataCommand { get; }
    public AsyncCommand OpenFaultDataPageCommand { get; }
    public AsyncCommand OpenFaultDataLicenseCommand { get; }
    public AsyncCommand ChooseEcuFolderCommand { get; }
    public AsyncCommand DownloadReadingsCommand { get; }
    public string DownloadReadingsText => _session.Database.Measurements is null
        ? $"Add engine readings ({Klemme15.DataImport.FullDatabaseImport.ApproxSize})" : "Update engine readings";

    /// <summary>
    /// Downloads the full database once and keeps only the engine measurement tables, so the Readings page works
    /// without BMW's files. Fetches the fault dictionaries first if they aren't installed yet.
    /// </summary>
    /// <summary>
    /// The opt-in for third-party, BMW-derived data: the first time, the notice says what it is and whose it is, and
    /// the download only starts after a deliberate "Download it".
    /// </summary>
    private async Task<bool> AcceptFaultDataAsync()
    {
        if (_settings.AcceptedFaultDataNotice) return true;
        if (!await _dialogs.ConfirmAsync("Third-party BMW data", FaultDataDownload.Notice, "Download it")) return false;
        _settings.AcceptedFaultDataNotice = true;
        _settings.Save();
        return true;
    }

    private async Task DownloadReadingsAsync()
    {
        if (!await AcceptFaultDataAsync()) return;
        _downloading = true;
        DownloadFaultDataCommand.RaiseCanExecuteChanged();
        DownloadReadingsCommand.RaiseCanExecuteChanged();
        var finished = false;
        try
        {
            if (FaultDataDownload.ReadManifest() is null)
            {
                DownloadText = "Downloading fault database first...";
                await FaultDataDownload.DownloadAsync(_session.Database);
            }
            var progress = new Progress<double>(p =>
            {
                if (!finished) DownloadText = p < 1 ? $"Downloading full database... {p:P0}" : "Checking and extracting engine tables (this takes a minute)...";
            });
            var count = await Klemme15.DataImport.FullDatabaseImport.DownloadAsync(_session.Database, progress: progress);
            finished = true;
            DownloadText = null;
            await RefreshFaultDataAsync();
            FaultDataStatus += $" Added readings for {count} engine computers; the large download was deleted again.";
        }
        finally
        {
            finished = true;
            DownloadText = null;
            _downloading = false;
            DownloadFaultDataCommand.RaiseCanExecuteChanged();
            DownloadReadingsCommand.RaiseCanExecuteChanged();
            Raise(nameof(DownloadReadingsText));
        }
    }

    private async Task RefreshFaultDataAsync()
    {
        var folder = _settings.EcuFolder ?? _settings.EdiabasPath;
        ShowFaultData(await Task.Run(() => OfficialSetup.Apply(_session.Database, folder)));
    }

    private void ShowFaultData(OfficialStatus status)
    {
        FaultDataStatus = status.Summary;
        NeedsFaultData = !status.Any;
        Raise(nameof(DownloadButtonText));
    }

    private async Task DownloadFaultDataAsync()
    {
        if (!await AcceptFaultDataAsync()) return;
        _downloading = true;
        DownloadFaultDataCommand.RaiseCanExecuteChanged();
        DownloadText = "Starting download...";
        // Progress updates are posted to the UI thread and can arrive after the download has finished;
        // once it's done they're ignored, so the status can't get stuck on "Checking and unpacking...".
        var finished = false;
        var progress = new Progress<double>(p =>
        {
            if (!finished) DownloadText = p < 1 ? $"Downloading... {p:P0}" : "Checking and unpacking...";
        });
        FaultDataDownload.Manifest manifest;
        try
        {
            manifest = await FaultDataDownload.DownloadAsync(_session.Database, progress: progress);
        }
        finally
        {
            finished = true;
            DownloadText = null;
        }
        _downloading = false;
        DownloadFaultDataCommand.RaiseCanExecuteChanged();
        await RefreshFaultDataAsync();
        FaultDataStatus += $" Installed {manifest.Variants} module dictionaries (checksum verified). Rescan to see the new meanings.";
    }

    private async Task ChooseEcuFolderAsync()
    {
        var folder = await _dialogs.PickFolderAsync("Choose your BMW Ecu folder (from ISTA, INPA or EDIABAS: the one with .prg files)");
        if (folder is null) return;
        _settings.EcuFolder = folder;
        _settings.Save();
        await RefreshFaultDataAsync();
    }

    /// <summary>What we know about the user's SGBD files, shown under the EDIABAS option.</summary>
    public string EdiabasStatus { get => _ediabasStatus; private set => Set(ref _ediabasStatus, value); }

    /// <summary>Looks for the user's EDIABAS/ISTA SGBD files and switches EDIABAS mode on when found.</summary>
    private async Task FindEdiabasAsync()
    {
        if (!string.IsNullOrWhiteSpace(_ediabasPath) && EdiabasLocator.CountPrg(_ediabasPath) > 0)
        {
            EdiabasStatus = $"Using {EdiabasLocator.CountPrg(_ediabasPath)} SGBD files in {_ediabasPath}.";
            return;
        }
        EdiabasStatus = "Looking for EDIABAS, INPA or ISTA files on this computer...";
        var found = _startup is { EdiabasSearched: true } done ? done.Ediabas : await Task.Run(EdiabasLocator.Find);
        if (found is null)
        {
            EdiabasStatus = "No EDIABAS files found. Klemme15 will use its own built-in connection; choose a folder if you have them elsewhere.";
            return;
        }
        EdiabasPath = found.Path;
        UseEdiabas = true;
        EdiabasStatus = $"Found {found.PrgCount} SGBD files from {found.Origin} in {found.Path}. Fault texts will match ISTA's for your exact modules.";
    }

    public override string Title => "Garage";
    public override Geometry Icon => Icons.Garage;

    public IReadOnlyList<FamilyOption> Families { get; }
    public IReadOnlyList<VehicleModel> Models => _family.Family.Models;
    public string ModelsHeading => $"{_family.Family.Name}: pick your model ({Models.Count})";
    public ObservableCollection<MarkerViewModel> PreviewMarkers { get; } = [];
    public ObservableCollection<PortInfo> Ports { get; } = [];

    public VehicleModel? Model
    {
        get => _model;
        set
        {
            if (value is null || !Set(ref _model, value)) return;
            RebuildPreview();
            foreach (var p in new[] { nameof(ModelTitle), nameof(Engine), nameof(Drive), nameof(Body), nameof(Years), nameof(DemoSummary) })
                Raise(p);
            OpenDemoCommand.RaiseCanExecuteChanged();
            ConnectCarCommand.RaiseCanExecuteChanged();
        }
    }

    public string ModelTitle => _model is null ? "" : $"{_family.Family.Id} {_model.Name}";
    public string Engine => _model?.Engine ?? "";
    public string Drive => _model?.Drive ?? "";
    public string Body => _model?.Body ?? "";
    public string Years => _model?.Years ?? "";
    /// <summary>Show miles, mph, °F and psi instead of km, km/h, °C and kPa. Files Klemme15 writes stay metric.</summary>
    public bool UsUnits
    {
        get => DisplayUnits.IsUs;
        set
        {
            if (value == DisplayUnits.IsUs) return;
            DisplayUnits.System = value ? UnitSystem.US : UnitSystem.Metric;
            _settings.Units = value ? "US" : "Metric";
            _settings.Save();
            Raise(nameof(UsUnits));
            Raise(nameof(MetricUnits));
            _session.RefreshViews();
        }
    }
    public bool MetricUnits { get => !UsUnits; set { if (value) UsUnits = false; } }

    public string? FamilyNote => _family.Family.Note;
    public bool HasFamilyNote => _family.Family.Note is not null;

    public string CableHint => _family.Family.Cable == "KLine"
        ? "Set the cable switch to K-line. Ignition on (key position 2)."
        : "Set the cable switch to D-CAN. Ignition on (key position 2).";

    public string DemoSummary
    {
        get
        {
            if (_model is null) return "";
            var n = _model.DemoFaults.Count;
            return $"The demo {_model.Name} has {_model.ModuleIds.Count} modules and {(n == 1 ? "1 fault" : $"{n} faults")} waiting to be found.";
        }
    }

    public bool ShowCable { get => _showCable; set { if (Set(ref _showCable, value)) Raise(nameof(ShowConnectHelp)); } }

    public PortInfo? Port
    {
        get => _port;
        set
        {
            if (!Set(ref _port, value)) return;
            ConnectCarCommand.RaiseCanExecuteChanged();
            CheckCableCommand?.RaiseCanExecuteChanged();
            _ = CheckCableAsync(tryOpen: false);
        }
    }

    public bool NoPorts => Ports.Count == 0 && !UsesNetwork;

    private string _networkAddress = "";

    /// <summary>A Wi-Fi or network cable: rfc2217://192.168.4.1:2217 or tcp://host:port. Takes precedence over the port list.</summary>
    public string NetworkAddress
    {
        get => _networkAddress;
        set
        {
            if (!Set(ref _networkAddress, value?.Trim() ?? "")) return;
            Raise(nameof(UsesNetwork));
            Raise(nameof(NetworkHint));
            Raise(nameof(NoPorts));
            ConnectCarCommand.RaiseCanExecuteChanged();
        }
    }

    public bool UsesNetwork => Klemme15.Protocols.Transport.NetworkTransport.IsNetworkAddress(_networkAddress);

    public string NetworkHint => _networkAddress.Length == 0 ? ""
        : UsesNetwork ? "Klemme15 will connect over the network instead of USB."
        : "Use rfc2217://address:port (or tcp://address:port), e.g. rfc2217://192.168.4.1:2217";

    private string? PortName => UsesNetwork ? _networkAddress : _port?.Name;
    public bool EdiabasAvailable => BackendFactory.EdiabasAvailable;
    public bool UseEdiabas { get => _useEdiabas; set => Set(ref _useEdiabas, value); }

    private bool _elm327;

    /// <summary>The port is an ELM327 OBD adapter rather than a K+DCAN cable (D-CAN cars).</summary>
    public bool Elm327 { get => _elm327; set => Set(ref _elm327, value); }
    public string? EdiabasPath { get => _ediabasPath; set => Set(ref _ediabasPath, value); }
    public bool TrustDsr { get => _trustDsr; set => Set(ref _trustDsr, value); }

    private bool _recordSessions;
    /// <summary>Record sessions with a real car, to play back later without it.</summary>
    public bool RecordSessions
    {
        get => _recordSessions;
        set { if (Set(ref _recordSessions, value)) { _settings.RecordSessions = value; _settings.Save(); } }
    }

    /// <summary>Where session recordings are kept, and how many: the oldest are removed past this.</summary>
    public static string SessionRecordingsFolder => Path.Combine(Klemme15.Core.RecordingAutosave.DefaultFolder, "sessions");
    public const int KeptSessionRecordings = 20;

    private string _recordingNote = "";
    public string RecordingNote { get => _recordingNote; private set { if (Set(ref _recordingNote, value)) Raise(nameof(HasRecordingNote)); } }
    public bool HasRecordingNote => _recordingNote.Length > 0;

    public AsyncCommand PlayRecordingCommand { get; private set; } = null!;

    /// <summary>Opens a session recording and plays it back as if the car were connected. Nothing is sent anywhere.</summary>
    private async Task PlayRecordingAsync()
    {
        Error = null;
        if (await _dialogs.OpenBytesAsync("Play back a session recording", "Klemme15 session recording", ["*.k15log"]) is not { } file) return;
        Klemme15.Protocols.Recording.K15Log recording;
        try { recording = Klemme15.Protocols.Recording.K15Log.Read(file.Data); }
        catch (DiagnosticException e) { Error = e.Message; return; }
        if (recording.Exchanges.Count == 0) { Error = "That recording is empty: it was stopped before anything was read from the car."; return; }
        if (recording.Info.Model is { } id) SelectModel(id);
        if (_family is null || _model is null || !_family.Family.Id.Equals(recording.Info.Vehicle, StringComparison.OrdinalIgnoreCase))
        {
            Error = $"That recording is from a {recording.Info.Vehicle}, which this version of Klemme15 doesn't know. Update Klemme15 to play it.";
            return;
        }
        // A recording made in EDIABAS mode plays back through EDIABAS with the BMW files chosen here.
        var settings = new ConnectionSettings
        {
            VehicleId = _family.Family.Id, ModelId = _model.Id, Replay = recording,
            EdiabasPath = recording.Info.Cable == BackendFactory.EdiabasCable ? _ediabasPath : null,
        };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await _session.ConnectAsync(settings, _family.Family, _model, cts.Token); }
        catch (DiagnosticException e) { Error = e.Message; return; }
        catch (OperationCanceledException) { Error = "The recording didn't get as far as connecting to the car, so there is nothing to play back."; return; }
        RecordingNote = $"Playing {file.Name}: {recording.Duration:h\\:mm\\:ss} recorded on {recording.Info.Started:d MMM yyyy}."
                        + (recording.Complete ? "" : " The file stops early (the recording wasn't closed); everything before that plays.");
        _onConnected();
    }

    /// <summary>The file for a new session recording, after removing the oldest ones past the limit. Null when the folder can't be used.</summary>
    private static string? NewSessionRecording()
    {
        try
        {
            Directory.CreateDirectory(SessionRecordingsFolder);
            foreach (var old in new DirectoryInfo(SessionRecordingsFolder).GetFiles("*.k15log").OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeptSessionRecordings - 1))
                old.Delete();
            return Path.Combine(SessionRecordingsFolder, $"session-{DateTime.Now:yyyyMMdd-HHmmss}.k15log");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    public bool IsConnected => _session.IsConnected;
    public string ConnectedText => _session.IsConnected ? $"Connected: {_session.Status}" : "";

    public string? Error
    {
        get => _error;
        set { if (Set(ref _error, value)) { Raise(nameof(HasError)); Raise(nameof(ShowConnectHelp)); } }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    // ---------------------------------------------------------------- find my car

    private string _search = "";

    /// <summary>What the owner typed to find their car: "2011 328i", "E92", "X5 diesel".</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (!Set(ref _search, value ?? "")) return;
            var (matches, note) = VehicleSearch.Find(Families.Select(f => f.Family), _search);
            SearchResults.Clear();
            foreach (var m in matches.Take(12)) SearchResults.Add(new CarSearchResult(m, id => { SelectModel(id); Search = ""; }));
            SearchNote = note ?? (matches.Count > 12 ? $"{matches.Count - 12} more: add the year or model to narrow it down." : "");
            foreach (var p in new[] { nameof(IsSearching), nameof(NotSearching), nameof(SearchNote), nameof(HasSearchNote) }) Raise(p);
        }
    }

    public ObservableCollection<CarSearchResult> SearchResults { get; } = [];
    public string SearchNote { get; private set; } = "";
    public bool HasSearchNote => SearchNote.Length > 0;
    public bool IsSearching => _search.Trim().Length > 0;
    public bool NotSearching => !IsSearching;

    // ---------------------------------------------------------------- start here, and help when it won't connect

    /// <summary>Three steps for someone new, until they've scanned a real car or closed it.</summary>
    public bool ShowStartHere => !_settings.HideStartHere && !HasCars && !_session.IsConnected;
    public string StartCableStep => $"Plug the K+DCAN cable into the port under the dashboard and your laptop. Set its switch to {(_family.Family.Cable == "KLine" ? "K-line" : "D-CAN")} for this car, turn the ignition on (engine off), then press Connect to my car.";
    public RelayCommand HideStartHereCommand => _hideStartHere ??= new RelayCommand(() =>
    {
        _settings.HideStartHere = true;
        _settings.Save();
        Raise(nameof(ShowStartHere));
    });
    private RelayCommand? _hideStartHere;

    /// <summary>What to check, in order, when the car didn't answer.</summary>
    public IReadOnlyList<string> ConnectHelp =>
    [
        "Ignition on: key in position 2, or press Start without the brake. The dash lights should be on.",
        _family.Family.Cable == "KLine"
            ? "Cable switch on K-line for this car. Unplug the cable, move the switch, plug it back in."
            : "Cable switch on D-CAN for this car. Unplug the cable, move the switch, plug it back in.",
        "Press Check cable above. It tells you if the port is busy, the cable is a clone, or its latency setting is too high.",
        "Close other diagnostic programs (INPA, ISTA, NCS Expert): only one program can use the cable.",
        "Right car? A 2006 or early 2007 car can need the other switch position: try it once.",
        "Try another USB port, plugged straight into the laptop rather than through a hub.",
    ];
    public bool ShowConnectHelp => HasError && ShowCable && !_session.IsConnected;
    public AsyncCommand OpenCableGuideCommand => _openCableGuide ??= new AsyncCommand(() => _dialogs.OpenUrlAsync(Services.Links.CableGuide));
    private AsyncCommand? _openCableGuide;

    public AsyncCommand OpenDemoCommand { get; }
    public AsyncCommand OpenSnapshotCommand { get; }

    /// <summary>Compares two snapshot files (before and after a repair, or two cars) and saves the result as a page.</summary>
    public AsyncCommand CompareSnapshotsCommand { get; }
    public string CompareResult { get => _compareResult; private set { if (Set(ref _compareResult, value)) Raise(nameof(HasCompareResult)); } }
    public bool HasCompareResult => _compareResult.Length > 0;
    private string _compareResult = "";

    private async Task CompareSnapshotsAsync()
    {
        Error = null;
        CompareResult = "";
        if (await _dialogs.OpenBytesAsync("Compare: pick the first (earlier) snapshot", "Klemme15 snapshot", ["*.k15"]) is not { } first) return;
        if (await _dialogs.OpenBytesAsync("Compare: pick the second (later) snapshot", "Klemme15 snapshot", ["*.k15"]) is not { } second) return;
        Klemme15.Core.SnapshotComparison result;
        try { result = Klemme15.Core.SnapshotDiff.Compare(Klemme15.Core.SnapshotFile.Read(first.Data), Klemme15.Core.SnapshotFile.Read(second.Data)); }
        catch (Klemme15.Core.SnapshotException e) { Error = e.Message; return; }
        CompareResult = $"{first.Name} compared with {second.Name}: {result.Headline}";
        await _dialogs.SaveTextAsync("Save the comparison", $"klemme15-comparison-{DateTime.Now:yyyyMMdd-HHmm}.html", "html", Klemme15.Core.SnapshotDiff.ToHtml(result));
    }

    private async Task OpenSnapshotAsync()
    {
        Error = null;
        var file = await _dialogs.OpenBytesAsync("Open a snapshot", "Klemme15 snapshot", ["*.k15"]);
        if (file is not { } f) return;
        await OpenSnapshotAsync(f.Data);
    }

    /// <summary>Opens a snapshot's bytes (from the button, or a .k15 file the app was started with).</summary>
    /// <summary>Opens a snapshot; returns why it couldn't (also shown in the Garage), or null when it opened.</summary>
    public async Task<string?> OpenSnapshotAsync(byte[] data)
    {
        Error = null;
        try
        {
            var snapshot = Klemme15.Core.SnapshotFile.Read(data);
            if (snapshot.Manifest.ModelId is { } id) SelectModel(id);
            await _session.OpenSnapshotAsync(snapshot);
            return null;
        }
        catch (Klemme15.Core.SnapshotException e) { return Error = e.Message; }
    }
    public AsyncCommand ConnectCarCommand { get; }
    public RelayCommand ShowCableCommand { get; }
    public AsyncCommand DisconnectCommand { get; }
    public RelayCommand RefreshPortsCommand { get; }

    // ---------------------------------------------------------------- cable check

    public RelayCommand CheckCableCommand { get; }
    public ObservableCollection<CableFindingViewModel> CableFindings { get; } = [];
    public bool HasCableFindings => CableFindings.Count > 0;

    /// <summary>What the last press of Check cable found, so a check that finds nothing new still says it ran.</summary>
    public string? CableCheckNote
    {
        get => _cableCheckNote;
        private set { if (Set(ref _cableCheckNote, value)) Raise(nameof(HasCableCheckNote)); }
    }
    private string? _cableCheckNote;
    public bool HasCableCheckNote => CableCheckNote is not null;

    /// <summary>
    /// Checks the cable behind the selected port: FTDI or not, known signs of a cloned chip, the latency timer, and
    /// (when tryOpen) whether another program has the port. Reads only what the computer knows; nothing goes to the car.
    /// </summary>
    private int _cableCheck;

    private async Task<IReadOnlyList<CableFinding>> CheckCableAsync(bool tryOpen, bool pressed = false)
    {
        var mine = ++_cableCheck;
        if (pressed) CableCheckNote = "Checking the cable...";
        IReadOnlyList<CableFinding> findings = [];
        if (_port is { } port && !UsesNetwork)
        {
            // Off the UI thread: the registry walk, and opening a port (a Bluetooth COM port can hang for seconds).
            try { findings = await Task.Run(() => CableCheck.Assess(CableInspector.Read(port.Name, tryOpen))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        }
        if (mine != _cableCheck) return findings;   // a newer check (another port picked) replaced this one
        CableFindings.Clear();
        foreach (var f in findings) CableFindings.Add(new CableFindingViewModel(f));
        Raise(nameof(HasCableFindings));
        if (pressed) CableCheckNote = CableCheck.CheckedNote(findings, DateTime.Now);
        return findings;
    }
    public AsyncCommand BrowseEdiabasCommand { get; }

    public void SelectFamily(FamilyOption option)
    {
        if (option == _family) return;
        _family.IsSelected = false;
        _family = option;
        _family.IsSelected = true;
        Raise(nameof(Models));
        Raise(nameof(ModelsHeading));
        Raise(nameof(CableHint));
        Raise(nameof(StartCableStep));
        Raise(nameof(ConnectHelp));
        Raise(nameof(FamilyNote));
        Raise(nameof(HasFamilyNote));
        Model = _family.Family.Models.FirstOrDefault();
    }

    /// <summary>Every real car scanned on this computer, newest first (from the local health history).</summary>
    public System.Collections.ObjectModel.ObservableCollection<CarCardViewModel> Cars { get; } = [];
    public bool HasCars => Cars.Count > 0;
    public string CarsNote => "Saved on this computer after every quick test, never uploaded. Pick a car to select its model; its trends are on the Faults page after the next quick test.";

    private void RebuildCars()
    {
        Cars.Clear();
        try
        {
            foreach (var latest in _session.History.Cars().Take(12))
                Cars.Add(new CarCardViewModel(latest, _session.History.Load(latest.CarKey), SelectModel, _session.ForgetCar));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Raise(nameof(HasCars));
        Raise(nameof(ShowStartHere));
    }

    /// <summary>Selects a model by id (used by the screenshot tool and saved settings).</summary>
    public void SelectModel(string modelId)
    {
        var family = Families.FirstOrDefault(f => f.Family.Models.Any(m => m.Id == modelId));
        if (family is null) return;
        SelectFamily(family);
        Model = family.Family.Models.First(m => m.Id == modelId);
    }

    private void RebuildPreview()
    {
        PreviewMarkers.Clear();
        if (_model is null) return;
        var preview = new List<MarkerViewModel>();
        foreach (var ecu in _family.Family.Modules.Where(m => m.Position is not null))
        {
            var fitted = _model.ModuleIds.Contains(ecu.Id);
            preview.Add(new MarkerViewModel(MarkerKind.Module, ecu.Id, ecu.Id.Split('.').Last(), ecu.Position!.Value)
            {
                Ecu = ecu,
                State = fitted ? MarkerState.Idle : MarkerState.Absent,
                Detail = fitted ? ModuleGlossary.Describe(ecu) : $"{ModuleGlossary.Describe(ecu)}\n(Not fitted to this model's demo car.)",
            });
        }
        MarkerLayout.SpreadModules(preview);
        foreach (var m in preview) PreviewMarkers.Add(m);
    }

    private void RefreshPorts()
    {
        Ports.Clear();
        try
        {
            foreach (var p in _startup?.Ports ?? PortDiscovery.List()) Ports.Add(p);
        }
        catch (Exception e)
        {
            Error = $"Couldn't list serial ports ({e.Message}). Unplug the cable, plug it back in and press Refresh.";
        }
        if (Klemme15.Protocols.Transport.NetworkTransport.IsNetworkAddress(_settings.Port)) NetworkAddress = _settings.Port!;
        Port = Ports.FirstOrDefault(p => p.Name == _settings.Port) ?? Ports.FirstOrDefault(p => p.LikelyKDCan) ?? Ports.FirstOrDefault();
        Raise(nameof(NoPorts));
    }

    private async Task BrowseEdiabasAsync()
    {
        var folder = await _dialogs.PickFolderAsync("Choose your EDIABAS Ecu folder (the one with .prg files)");
        if (folder is not null) EdiabasPath = folder;
    }

    private async Task ConnectAsync(bool demo)
    {
        if (_model is null) return;
        Error = null;
        // Pre-flight: a port another program holds can't work, so say so instead of timing out against the car.
        // Klemme15's own connection holds the port: let go of it first, or the check would blame "another program".
        if (!demo && !UsesNetwork) await _session.DisconnectAsync();
        if (!demo && !UsesNetwork && !_elm327 && (await CheckCableAsync(tryOpen: true)).FirstOrDefault(f => f.Title.Contains("in use", StringComparison.Ordinal)) is { } busy)
        {
            Error = $"{busy.Title}. {busy.Detail}";
            return;
        }
        _busy = true;
        OpenDemoCommand.RaiseCanExecuteChanged();
        ConnectCarCommand.RaiseCanExecuteChanged();
        var settings = new ConnectionSettings
        {
            VehicleId = _family.Family.Id,
            ModelId = _model.Id,
            Port = demo ? null : PortName,
            Demo = demo,
            EdiabasPath = !demo && _useEdiabas ? _ediabasPath : null,
            Elm327 = !demo && _elm327,
            TrustDsr = _trustDsr,
            RecordTo = !demo && _recordSessions ? NewSessionRecording() : null,
            LiveFavorites = _settings.LiveFavorites.Select(f => f.ToParameter()).ToList(),
        };
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await _session.ConnectAsync(settings, _family.Family, _model, cts.Token);
        }
        catch (DiagnosticException e)
        {
            Error = e.Message;
            return;
        }
        catch (OperationCanceledException)
        {
            Error = "Connecting took longer than 30 seconds, so Klemme15 stopped. Check the ignition and the cable, then try again.";
            return;
        }
        finally
        {
            _busy = false;
            OpenDemoCommand.RaiseCanExecuteChanged();
            ConnectCarCommand.RaiseCanExecuteChanged();
        }

        _settings.VehicleId = _family.Family.Id;
        _settings.ModelId = _model.Id;
        _settings.Port = PortName ?? _settings.Port;
        _settings.UseDemo = demo;
        _settings.UseEdiabas = _useEdiabas;
        _settings.Elm327 = _elm327;
        _settings.EdiabasPath = _ediabasPath;
        _settings.TrustDsr = _trustDsr;
        _settings.Save();
        RecordingNote = settings.RecordTo is { } recordingFile
            ? $"Recording this session to {Path.GetFileName(recordingFile)} in {SessionRecordingsFolder}. It holds what the car answers, which includes the VIN: share it only with people you trust."
            : "";
        _onConnected();
    }
}
