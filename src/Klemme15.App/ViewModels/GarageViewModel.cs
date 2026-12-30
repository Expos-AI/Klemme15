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
    public string Name => Family.Id == "E9x" ? "E90 / E91 / E92 / E93" : Family.Id == "E60E" ? "E60 (2003–2/2007)" : Family.IsBeta ? Tr.F("garage.familyBeta", Family.Id) : Family.Id;
    public string Years => Family.Years;

    /// <summary>The short label on the family's chip; 13 full-width rows pushed the model list off small screens.</summary>
    public string ChipName => Family.Id == "E9x" ? "E90–E93" : Family.Id == "E60E" ? "E60 (2003–2/2007)" : Family.IsBeta ? Tr.F("garage.familyBeta", Family.Id) : Family.Id;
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
    private string _faultDataStatus = Tr.Get("garage.checkingFaultData");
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

        // While a job is changing the car, or anything else holds the cable, switching cars or disconnecting would cut
        // it off (or publish its result onto the next car): these wait.
        OpenDemoCommand = new AsyncCommand(() => ConnectAsync(demo: true), () => Idle && _model is not null, e => Error = Problems.Describe(e));
        OpenSnapshotCommand = new AsyncCommand(OpenSnapshotAsync, () => Idle, e => Error = Problems.Describe(e));
        CompareSnapshotsCommand = new AsyncCommand(CompareSnapshotsAsync, null, e => Error = Problems.Describe(e));
        PlayRecordingCommand = new AsyncCommand(PlayRecordingAsync, () => Idle, e => Error = Problems.Describe(e));
        ConnectCarCommand = new AsyncCommand(() => ConnectAsync(demo: false), () => Idle && _model is not null && (_port is not null || UsesNetwork), e => Error = Problems.Describe(e));
        ShowCableCommand = new RelayCommand(() => ShowCable = true);
        DisconnectCommand = new AsyncCommand(_session.DisconnectAsync, () => _session.IsConnected && Idle);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        CheckCableCommand = new RelayCommand(() => _ = CheckCableAsync(tryOpen: !_session.IsConnected, pressed: true), () => _port is not null && !UsesNetwork && !_busy);
        BrowseEdiabasCommand = new AsyncCommand(BrowseEdiabasAsync);
        DownloadFaultDataCommand = new AsyncCommand(DownloadFaultDataAsync, () => !_downloading, e => { _downloading = false; DownloadText = null; FaultDataStatus = Tr.F("garage.downloadFailed", e.Message); DownloadFaultDataCommand?.RaiseCanExecuteChanged(); DownloadReadingsCommand?.RaiseCanExecuteChanged(); });
        OpenFaultDataPageCommand = new AsyncCommand(() => _dialogs.OpenUrlAsync(FaultDataDownload.ProjectUrl));
        OpenFaultDataLicenseCommand = new AsyncCommand(() => _dialogs.OpenUrlAsync(FaultDataDownload.LicenseUrl));
        ChooseEcuFolderCommand = new AsyncCommand(ChooseEcuFolderAsync);
        DownloadReadingsCommand = new AsyncCommand(DownloadReadingsAsync, () => !_downloading,
            e => { _downloading = false; DownloadText = null; FaultDataStatus = Tr.F("garage.downloadFailed", e.Message); DownloadReadingsCommand?.RaiseCanExecuteChanged(); DownloadFaultDataCommand.RaiseCanExecuteChanged(); });

        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.JobRunning) or nameof(SessionState.BusyWith) or nameof(SessionState.IsWatching))
            {
                OnUi(RaiseCommands);
                return;
            }
            if (e.PropertyName is nameof(SessionState.Status))
            {
                OnUi(RaiseStatus);
                return;
            }
            if (e.PropertyName is not nameof(SessionState.Backend)) return;
            // The note about the last recording belongs to that session only.
            if (!_session.IsConnected || _session.IsSnapshot) RecordingNote = "";
            RaiseCommands();
            Raise(nameof(IsConnected));
            Raise(nameof(ShowStartHere));
            Raise(nameof(ShowConnectHelp));
            Raise(nameof(ShowErrorAbove));
            Raise(nameof(DisconnectText));
            RaiseStatus();
        };
        _session.HistoryChanged += () => OnUi(RebuildCars);
        RebuildCars();
        RebuildPreview();
        // Only at the start: pressing Refresh later mustn't bring back an address the owner has cleared.
        if (Klemme15.Protocols.Transport.NetworkTransport.IsNetworkAddress(settings.Port)) NetworkAddress = settings.Port!;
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
    public string DownloadButtonText => FaultDataDownload.ReadManifest() is null ? Tr.F("garage.downloadFaultDb", FaultDataDownload.ApproxSize) : Tr.Get("garage.updateFaultDb");
    public string FaultDataProject => FaultDataDownload.ProjectUrl.Replace("https://", "");

    public AsyncCommand DownloadFaultDataCommand { get; }
    public AsyncCommand OpenFaultDataPageCommand { get; }
    public AsyncCommand OpenFaultDataLicenseCommand { get; }
    public AsyncCommand ChooseEcuFolderCommand { get; }
    public AsyncCommand DownloadReadingsCommand { get; }
    public string DownloadReadingsText => _session.Database.Measurements is null
        ? Tr.F("garage.addReadings", Klemme15.DataImport.FullDatabaseImport.ApproxSize) : Tr.Get("garage.updateReadings");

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
        if (!await _dialogs.ConfirmAsync(Tr.Get("garage.noticeTitle"), FaultDataDownload.Notice, Tr.Get("garage.noticeAccept"))) return false;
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
                DownloadText = Tr.Get("garage.downloadingFaultDbFirst");
                await FaultDataDownload.DownloadAsync(_session.Database);
            }
            var progress = new UiProgress<double>(p =>
            {
                if (!finished) DownloadText = p < 1 ? Tr.F("garage.downloadingFull", p) : Tr.Get("garage.extractingReadings");
            });
            var count = await Klemme15.DataImport.FullDatabaseImport.DownloadAsync(_session.Database, progress: progress);
            finished = true;
            DownloadText = null;
            await RefreshFaultDataAsync();
            FaultDataStatus += " " + Tr.F("garage.readingsAdded", count);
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
        DownloadReadingsCommand.RaiseCanExecuteChanged();
        DownloadText = Tr.Get("garage.downloadStarting");
        // Progress updates are posted to the UI thread and can arrive after the download has finished;
        // once it's done they're ignored, so the status can't get stuck on "Checking and unpacking...".
        var finished = false;
        var progress = new UiProgress<double>(p =>
        {
            if (!finished) DownloadText = p < 1 ? Tr.F("garage.downloading", p) : Tr.Get("garage.unpacking");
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
        DownloadReadingsCommand.RaiseCanExecuteChanged();
        await RefreshFaultDataAsync();
        FaultDataStatus += " " + Tr.F("garage.faultDbInstalled", manifest.Variants);
    }

    private async Task ChooseEcuFolderAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Tr.Get("garage.pickEcuFolder"));
        if (folder is null) return;
        // The main ISTA or INPA folder is as good as the Ecu folder inside it (issue #53).
        folder = await Task.Run(() => EdiabasLocator.EcuFolderIn(folder));
        _settings.EcuFolder = folder;
        _settings.Save();
        await RefreshFaultDataAsync();
        if (EdiabasLocator.CountPrg(folder) == 0) FaultDataStatus += " " + Tr.F("garage.noPrgHere", folder);
    }

    /// <summary>What we know about the user's SGBD files, shown under the EDIABAS option.</summary>
    public string EdiabasStatus { get => _ediabasStatus; private set => Set(ref _ediabasStatus, value); }

    /// <summary>Looks for the user's EDIABAS/ISTA SGBD files and switches EDIABAS mode on when found.</summary>
    private async Task FindEdiabasAsync()
    {
        if (!string.IsNullOrWhiteSpace(_ediabasPath) && EdiabasLocator.CountPrg(_ediabasPath) > 0)
        {
            EdiabasStatus = Tr.F("garage.ediabasUsing", EdiabasLocator.CountPrg(_ediabasPath), _ediabasPath);
            return;
        }
        EdiabasStatus = Tr.Get("garage.ediabasLooking");
        var found = _startup is { EdiabasSearched: true } done ? done.Ediabas : await Task.Run(EdiabasLocator.Find);
        if (found is null)
        {
            EdiabasStatus = Tr.Get("garage.ediabasNone");
            return;
        }
        EdiabasPath = found.Path;
        UseEdiabas = true;
        EdiabasStatus = Tr.F("garage.ediabasFound", found.PrgCount, found.Origin, found.Path);
    }

    public override string Title => Tr.Get("main.page.garage");
    public override Geometry Icon => Icons.Garage;

    public IReadOnlyList<FamilyOption> Families { get; }
    public IReadOnlyList<VehicleModel> Models => _family.Family.Models;
    public string ModelsHeading => Tr.F("garage.modelsHeading", _family.Family.Name, Models.Count);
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
            RebuildCars();   // the cards show mileage
        }
    }
    public bool MetricUnits { get => !UsUnits; set { if (value) UsUnits = false; } }

    /// <summary>"Like the computer" first, then every language Klemme15 has. The choice is saved in the settings.</summary>
    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
        [new("auto", Tr.F("garage.languageAuto", Tr.Languages.First(l => l.Code == Tr.SystemLanguage).Name)),
         .. Tr.Languages.Select(l => new LanguageOption(l.Code, l.Name))];

    private LanguageOption? _language;
    public LanguageOption? Language
    {
        get => _language ??= LanguageOptions.FirstOrDefault(o => o.Code == (_settings.Language ?? "auto")) ?? LanguageOptions[0];
        set
        {
            if (value is null || value == Language) return;
            _language = value;
            _settings.Language = value.Code == "auto" ? null : value.Code;
            _settings.Save();
            Raise(nameof(Language));
            var next = value.Code == "auto" ? Tr.SystemLanguage : value.Code;
            ShowLanguageNote(next != Tr.Language);
            if (next != Tr.Language && SwitchLanguage is { } change) _ = SwitchNowAsync(change);
        }
    }
    /// <summary>
    /// Changes the running app to the saved language (set by the desktop app). False when it stays as it is, because a
    /// job is using the cable or the owner said not now: the choice is then used from the next start.
    /// </summary>
    public Func<Task<bool>>? SwitchLanguage { get; set; }

    private bool _switchingLanguage;

    private async Task SwitchNowAsync(Func<Task<bool>> change)
    {
        if (_switchingLanguage) return;
        _switchingLanguage = true;
        try { if (await change()) ShowLanguageNote(false); }
        catch (Exception e) { Error = Problems.Describe(e); }
        finally { _switchingLanguage = false; }
    }

    private void ShowLanguageNote(bool atNextStart)
    {
        LanguageNote = atNextStart ? Tr.Get("garage.languageRestart") : "";
        Raise(nameof(LanguageNote));
        Raise(nameof(HasLanguageNote));
    }

    /// <summary>Remembers the car picked on this page, so it's still picked when the page is built again.</summary>
    public void RememberCar()
    {
        _settings.VehicleId = _family.Family.Id;
        _settings.ModelId = _model?.Id ?? _settings.ModelId;
        _settings.Save();
    }

    public string LanguageNote { get; private set; } = "";
    public bool HasLanguageNote => LanguageNote.Length > 0;

    public string? FamilyNote => _family.Family.Note;
    public bool HasFamilyNote => _family.Family.Note is not null;

    public string CableHint => _family.Family.Cable != "DCan"
        ? Tr.Get("garage.cableHintKLine")
        : Tr.Get("garage.cableHintDCan");

    public string DemoSummary
    {
        get
        {
            if (_model is null) return "";
            var n = _model.DemoFaults.Count;
            return n == 1 ? Tr.F("garage.demoSummaryOne", _model.Name, _model.ModuleIds.Count) : Tr.F("garage.demoSummaryOther", _model.Name, _model.ModuleIds.Count, n);
        }
    }

    public bool ShowCable { get => _showCable; set { if (Set(ref _showCable, value)) { Raise(nameof(ShowConnectHelp)); Raise(nameof(ShowErrorAbove)); } } }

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
        : UsesNetwork ? Tr.Get("garage.networkUsed")
        : Tr.Get("garage.networkFormat");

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
        Busy = true;
        try { await PlayRecordingCoreAsync(); }
        finally { Busy = false; }
    }

    private async Task PlayRecordingCoreAsync()
    {
        Error = null;
        if (await _dialogs.OpenBytesAsync(Tr.Get("garage.pickRecording"), Tr.Get("garage.recordingFileType"), ["*.k15log"]) is not { } file) return;
        Klemme15.Protocols.Recording.K15Log recording;
        try { recording = Klemme15.Protocols.Recording.K15Log.Read(file.Data); }
        catch (DiagnosticException e) { Error = e.Message; return; }
        if (recording.Exchanges.Count == 0) { Error = Tr.Get("garage.recordingEmpty"); return; }
        if (recording.Info.Model is { } id) SelectModel(id);
        if (_family is null || _model is null || !_family.Family.Id.Equals(recording.Info.Vehicle, StringComparison.OrdinalIgnoreCase))
        {
            Error = Tr.F("garage.recordingUnknownCar", recording.Info.Vehicle);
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
        catch (OperationCanceledException) { Error = Tr.Get("garage.recordingNoConnect"); return; }
        RecordingNote = Tr.F("garage.playing", file.Name, recording.Duration, recording.Info.Started)
                        + (recording.Complete ? "" : " " + Tr.Get("garage.recordingIncomplete"));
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

    /// <summary>What is open now. A snapshot's own line already says nothing is connected, so it isn't called "Connected".</summary>
    public string ConnectedText => !_session.IsConnected ? "" : _session.IsSnapshot ? _session.Status : Tr.F("garage.connected", _session.Status);

    /// <summary>Why the last connection ended (the cable stopped answering, or the ignition reminder), or "Connecting...".</summary>
    public string StatusNote => !_session.IsConnected && _session.Status != Tr.Get("session.notConnected") ? _session.Status : "";
    public bool HasStatusNote => StatusNote.Length > 0;

    public string DisconnectText => _session.IsSnapshot ? Tr.Get("garage.closeSnapshot") : Tr.Get("garage.disconnect");

    private void RaiseStatus()
    {
        Raise(nameof(ConnectedText));
        Raise(nameof(StatusNote));
        Raise(nameof(HasStatusNote));
    }

    /// <summary>Nothing else holds the cable or is changing the car, so switching cars or disconnecting can't cut anything off.</summary>
    private bool Idle => !_busy && !_session.JobRunning && _session.BusyWith is null && !_session.IsWatching;

    /// <summary>A connect, recording or snapshot is being opened here: every other way to switch cars waits for it.</summary>
    private bool Busy
    {
        get => _busy;
        set { _busy = value; RaiseCommands(); }
    }

    private void RaiseCommands()
    {
        OpenDemoCommand.RaiseCanExecuteChanged();
        OpenSnapshotCommand.RaiseCanExecuteChanged();
        PlayRecordingCommand.RaiseCanExecuteChanged();
        ConnectCarCommand.RaiseCanExecuteChanged();
        DisconnectCommand.RaiseCanExecuteChanged();
        CheckCableCommand.RaiseCanExecuteChanged();
    }

    public string? Error
    {
        get => _error;
        set { if (Set(ref _error, value)) { Raise(nameof(HasError)); Raise(nameof(ShowConnectHelp)); Raise(nameof(ShowErrorAbove)); } }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    /// <summary>The error under the buttons; with the cable panel's own error and help showing, it's shown there only.</summary>
    public bool ShowErrorAbove => HasError && !ShowConnectHelp;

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
            SearchNote = note ?? (matches.Count > 12 ? Tr.F("garage.searchMore", matches.Count - 12) : "");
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
    public string StartCableStep => _family.Family.Cable != "DCan" ? Tr.Get("garage.startStep2KLine") : Tr.Get("garage.startStep2DCan");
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
        Tr.Get("garage.helpIgnition"),
        _family.Family.Cable != "DCan"
            ? Tr.Get("garage.helpSwitchKLine")
            : Tr.Get("garage.helpSwitchDCan"),
        Tr.Get("garage.helpCheckCable"),
        Tr.Get("garage.helpOtherPrograms"),
        Tr.Get("garage.helpRightCar"),
        Tr.Get("garage.helpUsbPort"),
    ];
    public bool ShowConnectHelp => HasError && ShowCable && !_session.IsConnected;
    public AsyncCommand OpenCableGuideCommand => _openCableGuide ??= new AsyncCommand(() => _dialogs.OpenUrlAsync(Services.Links.CableGuide));
    private AsyncCommand? _openCableGuide;
    public AsyncCommand OpenTutorialsCommand => _openTutorials ??= new AsyncCommand(() => _dialogs.OpenUrlAsync(Services.Links.Tutorials));
    private AsyncCommand? _openTutorials;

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
        if (await _dialogs.OpenBytesAsync(Tr.Get("garage.pickFirstSnapshot"), Tr.Get("garage.snapshotFileType"), ["*.k15"]) is not { } first) return;
        if (await _dialogs.OpenBytesAsync(Tr.Get("garage.pickSecondSnapshot"), Tr.Get("garage.snapshotFileType"), ["*.k15"]) is not { } second) return;
        Klemme15.Core.SnapshotComparison result;
        try { result = Klemme15.Core.SnapshotDiff.Compare(Klemme15.Core.SnapshotFile.Read(first.Data), Klemme15.Core.SnapshotFile.Read(second.Data)); }
        catch (Klemme15.Core.SnapshotException e) { Error = e.Message; return; }
        CompareResult = Tr.F("garage.compareResult", first.Name, second.Name, result.Headline);
        await _dialogs.SaveTextAsync(Tr.Get("garage.saveComparison"), $"klemme15-comparison-{DateTime.Now:yyyyMMdd-HHmm}.html", "html", Klemme15.Core.SnapshotDiff.ToHtml(result));
    }

    private async Task OpenSnapshotAsync()
    {
        Error = null;
        var file = await _dialogs.OpenBytesAsync(Tr.Get("garage.pickSnapshot"), Tr.Get("garage.snapshotFileType"), ["*.k15"]);
        if (file is not { } f) return;
        await OpenSnapshotAsync(f.Data);
    }

    /// <summary>Opens a snapshot's bytes (from the button, or a .k15 file the app was started with).</summary>
    /// <summary>Opens a snapshot; returns why it couldn't (also shown in the Garage), or null when it opened.</summary>
    public async Task<string?> OpenSnapshotAsync(byte[] data)
    {
        Error = null;
        // Also reached from the Ghost Hunter and a file the app was started with, not only the button.
        if (!Idle) return Error = _session.BusyName is { } name ? Tr.F("garage.waitFor", name) : Tr.Get("garage.waitForConnect");
        Busy = true;
        try
        {
            var snapshot = Klemme15.Core.SnapshotFile.Read(data);
            if (snapshot.Manifest.ModelId is { } id) SelectModel(id);
            await _session.OpenSnapshotAsync(snapshot);
            return null;
        }
        catch (Klemme15.Core.SnapshotException e) { return Error = e.Message; }
        finally { Busy = false; }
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
        if (pressed) CableCheckNote = Tr.Get("garage.checkingCable");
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
    public string CarsNote => Tr.Get("garage.carsNote");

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
                Detail = fitted ? ModuleGlossary.Describe(ecu) : ModuleGlossary.Describe(ecu) + "\n" + Tr.Get("garage.notFitted"),
            });
        }
        MarkerLayout.SpreadModules(preview);
        foreach (var m in preview) PreviewMarkers.Add(m);
    }

    private void RefreshPorts()
    {
        var chosen = _port;   // emptying the list also empties the box
        Ports.Clear();
        try
        {
            foreach (var p in _startup?.Ports ?? PortDiscovery.List()) Ports.Add(p);
        }
        catch (Exception e)
        {
            Error = Tr.F("garage.portsFailed", e.Message);
        }
        // The cable the owner picked stays picked; a port that's no diagnostic cable gives way to one that is.
        Port = Ports.FirstOrDefault(p => p.LikelyKDCan && p.Name == chosen?.Name)
               ?? Ports.FirstOrDefault(p => p.Name == _settings.Port) ?? Ports.FirstOrDefault(p => p.LikelyKDCan)
               ?? Ports.FirstOrDefault(p => p.Name == chosen?.Name) ?? Ports.FirstOrDefault();
        Raise(nameof(NoPorts));
    }

    private async Task BrowseEdiabasAsync()
    {
        var folder = await _dialogs.PickFolderAsync(Tr.Get("garage.pickEdiabasFolder"));
        if (folder is not null) EdiabasPath = await Task.Run(() => EdiabasLocator.EcuFolderIn(folder));
    }

    private async Task ConnectAsync(bool demo)
    {
        if (_model is null) return;
        Error = null;
        // Busy from the start: the pre-flight below already lets go of the cable.
        Busy = true;
        ConnectionSettings settings;
        try
        {
            // Pre-flight: a port another program holds can't work, so say so instead of timing out against the car.
            // Klemme15's own connection holds the port: let go of it first, or the check would blame "another program".
            if (!demo && !UsesNetwork) await _session.DisconnectAsync();
            if (!demo && !UsesNetwork && !_elm327 && (await CheckCableAsync(tryOpen: true)).FirstOrDefault(f => f.PortInUse) is { } busy)
            {
                Error = $"{busy.Title}. {busy.Detail}";
                return;
            }
            settings = new ConnectionSettings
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
                Error = Tr.Get("garage.connectTimeout");
                return;
            }
        }
        finally
        {
            Busy = false;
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
            ? Tr.F("garage.recordingTo", Path.GetFileName(recordingFile), SessionRecordingsFolder)
            : "";
        _onConnected();
    }
}

/// <summary>One entry in the Garage's language list.</summary>
public sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name;
}
