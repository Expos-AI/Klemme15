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

using Avalonia;
using Avalonia.Styling;
using Klemme15.App.Services;
using Klemme15.Data;

using Klemme15.Core;

namespace Klemme15.App.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private PageViewModel _currentPage;
    private string _theme;

    /// <param name="database">An already-loaded database (the splash loads it in the background); loaded here if omitted.</param>
    /// <param name="startup">What the splash already found (fault texts, BMW files, ports); null to look on the Garage page.</param>
    public MainViewModel(IDialogService dialogs, AppSettings settings, VehicleDatabase? database = null, StartupInfo? startup = null)
    {
        Settings = settings;
        _dialogs = dialogs;
        Session = new SessionState(database ?? VehicleDatabase.Load());
        Garage = new GarageViewModel(Session, dialogs, settings, () => CurrentPage = Vehicle!, startup);
        Vehicle = new VehicleViewModel(Session, dialogs);
        Faults = new FaultsViewModel(Session, (fault, ecu) =>
        {
            CurrentPage = Vehicle;
            Vehicle.ShowFault(fault, ecu);
        }, url => _ = dialogs.OpenUrlAsync(url));
        DisplayUnits.System = settings.Units switch
        {
            "US" => UnitSystem.US,
            "Metric" => UnitSystem.Metric,
            _ => DisplayUnits.ForRegion(Tr.ComputerRegion),
        };
        Readings = new ReadingsViewModel(Session, settings, dialogs);
        Faults.FaultData = Garage;
        Faults.OpenReadings = ecu =>
        {
            CurrentPage = Readings;
            Readings.ShowModule(ecu.Id, "");
        };
        Faults.Purchase = new PurchaseCheckViewModel(Session, dialogs);
        Faults.Drain = new DrainFinderViewModel(Session);
        Faults.Share = new SnapshotShareViewModel(Session, dialogs, typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "");
        // One panel open at a time above the faults list.
        Faults.Share.PropertyChanged += (_, e) => { if (e.PropertyName == "IsOpen" && Faults.Share.IsOpen) { Faults.Purchase!.IsOpen = false; Faults.Drain!.IsOpen = false; } };
        Faults.Purchase!.PropertyChanged += (_, e) => { if (e.PropertyName == "IsOpen" && Faults.Purchase.IsOpen) { Faults.Share.IsOpen = false; Faults.Drain!.IsOpen = false; } };
        Faults.Drain!.PropertyChanged += (_, e) => { if (e.PropertyName == "IsOpen" && Faults.Drain.IsOpen) { Faults.Share.IsOpen = false; Faults.Purchase.IsOpen = false; } };
        Faults.GuideActions = new GuideActions(
            (ecuId, filter) => { CurrentPage = Readings; Readings.ShowModule(ecuId, filter); },
            () => CurrentPage = Live!,
            id => { CurrentPage = Tests!; Tests!.SelectById(id); },
            id => { CurrentPage = Service!; Service!.SelectById(id); });
        Live = new LiveViewModel(Session, dialogs, settings);
        Service = new ServiceViewModel(Session, settings, dialogs);
        Coding = new CodingViewModel(Session, settings, dialogs);
        Analyse = new AnalyseViewModel(dialogs)
        {
            ShippedBaselines = () => Session.Database.Baselines,
            EngineCode = () => Session.Model?.FullEngineCode,
            ChassisName = () => Session.Vehicle?.Id,
            ModelName = () => Session.Model?.Name,
            Store = new BaselineStore(AppFolder.In("baselines")),
        };
        Live.AnalyseRecording = csv =>
        {
            Analyse.Load(Klemme15.Core.DataLog.Parse(csv), Tr.Get("main.analyseRecording"));
            CurrentPage = Analyse;
        };
        Tests = new TestsViewModel(Session, url => _ = dialogs.OpenUrlAsync(url)) { ExperimentalOn = () => settings.ExperimentalService, Dialogs = dialogs };
        Tests.OpenPage = id =>
        {
            switch (id)
            {
                case "quick-test": CurrentPage = Vehicle; break;
                case "drain-finder": CurrentPage = Faults; Faults.Drain!.IsOpen = true; break;
                case "ghost-hunter": CurrentPage = Ghost!; break;
            }
        };
        Expert = new ExpertViewModel(Session, settings, dialogs);
        Ghost = new TriggerViewModel(Session, typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "")
        {
            OpenSnapshot = data => Garage.OpenSnapshotAsync(data),
        };
        Log = new LogViewModel(Session, dialogs);
        Session.SnapshotOpened += snapshot =>
        {
            if (snapshot.HasLive) Analyse.Load(Klemme15.Core.DataLog.Parse(snapshot.LiveCsv), Tr.Get("main.analyseSnapshotLive"));
            CurrentPage = Faults;
        };
        Pages = [Garage, Vehicle, Faults, Readings, Tests, Live, Ghost, Service, Coding, Analyse, Expert, Log];
        _currentPage = Garage;
        _theme = Services.AppThemes.Names.Contains(settings.Theme) ? settings.Theme : "Dark";
        ToggleThemeCommand = new RelayCommand(() => Theme = Services.AppThemes.Next(_theme));
        AboutCommand = new RelayCommand(() => _ = dialogs.ShowAboutAsync(Version));
        SupportCommand = new RelayCommand(() => _ = dialogs.OpenUrlAsync(Services.Links.Support));
        PrivacyCommand = new RelayCommand(() => _ = ShowNotices is { } show ? show() : dialogs.OpenUrlAsync(Services.Links.Legal));
        CoffeeCommand = new RelayCommand(() => _ = dialogs.OpenUrlAsync(Services.Links.Coffee));

        DismissInterruptedCommand = new RelayCommand(Session.DismissInterrupted);
        _settings = settings;
        CheckUpdatesCommand = new AsyncCommand(() => CheckForUpdateAsync(manual: true), () => !_checkingUpdate);
        DownloadUpdateCommand = new RelayCommand(() => { if (_update is { } u) _ = dialogs.OpenUrlAsync(u.DownloadUrl); });
        UpdateNotesCommand = new RelayCommand(() => { if ((_update?.ReleaseUrl ?? _notesUrl) is { } url) _ = dialogs.OpenUrlAsync(url); });
        InstallUpdateCommand = new AsyncCommand(InstallUpdateAsync);
        CancelUpdateCommand = new RelayCommand(() => _updateDownload?.Cancel());
        RestartForUpdateCommand = new AsyncCommand(RestartForUpdateAsync);
        SkipUpdateCommand = new RelayCommand(() =>
        {
            if (_update is { } u) { _settings.SkippedUpdate = u.Tag; _settings.Save(); }
            SetUpdate(null, "");
        });
        DismissUpdateCommand = new RelayCommand(() =>
        {
            _updateDownload?.Cancel();
            _staged?.Dispose();
            _staged = null;
            _notesUrl = null;
            SetUpdate(null, "");
        });
        AllowUpdateChecksCommand = new RelayCommand(() => AnswerUpdateQuestion(true));
        DeclineUpdateChecksCommand = new RelayCommand(() => AnswerUpdateQuestion(false));
        if (_settings.CheckUpdatesOnStart == true && (_settings.LastUpdateCheck is not { } last || DateTimeOffset.Now - last > TimeSpan.FromHours(20)))
            _ = CheckForUpdateAsync(manual: false);
        CloseSnapshotCommand = new AsyncCommand(async () => { await Session.DisconnectAsync(); CurrentPage = Garage; }, () => !Session.JobRunning);
        Session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.BusyWith) or nameof(SessionState.IsWatching))
                OnUi(RaiseCableBusy);
            if (e.PropertyName is nameof(SessionState.Interrupted))
                OnUi(() => { Raise(nameof(HasInterrupted)); Raise(nameof(InterruptedAdvice)); Raise(nameof(InterruptedHeadline)); });
            if (e.PropertyName is nameof(SessionState.Backend) or nameof(SessionState.Model) or nameof(SessionState.Connection) or nameof(SessionState.Voltage) or nameof(SessionState.Snapshot))
                foreach (var p in new[] { nameof(CarTitle), nameof(CarSubtitle), nameof(Connection), nameof(IsConnected), nameof(HasCar), nameof(IsSnapshot), nameof(SnapshotBanner), nameof(SnapshotNote), nameof(HasSnapshotNote) })
                    Raise(p);
        };
    }

    public AppSettings Settings { get; }
    public SessionState Session { get; }
    public GarageViewModel Garage { get; }
    public VehicleViewModel Vehicle { get; }
    public FaultsViewModel Faults { get; }
    public ReadingsViewModel Readings { get; }
    public LiveViewModel Live { get; }
    public ServiceViewModel Service { get; }
    public CodingViewModel Coding { get; }
    public AnalyseViewModel Analyse { get; }
    public TestsViewModel Tests { get; }
    public ExpertViewModel Expert { get; }
    public TriggerViewModel Ghost { get; }
    public LogViewModel Log { get; }
    public IReadOnlyList<PageViewModel> Pages { get; }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        set
        {
            var previous = _currentPage;
            if (value is not null && Set(ref _currentPage, value))
            {
                previous?.OnHidden();
                value.OnShown();
                RaiseCableBusy();
            }
        }
    }

    public bool HasCar => Session.Model is not null && Session.IsConnected;
    public string CarTitle => Session.Model is { } m && Session.IsConnected ? $"{Session.Vehicle?.Id} {m.Name}" : Tr.Get("main.noCar");
    public string CarSubtitle => Session.Model is { } m && Session.IsConnected ? m.Engine : Tr.Get("main.pickCar");
    public string Connection => Session.VoltageText.Length > 0 ? $"{Session.Connection}, {Session.VoltageText}" : Session.Connection;
    public bool IsConnected => Session.IsConnected;
    public bool IsSnapshot => Session.IsSnapshot;
    public bool HasInterrupted => Session.HasInterrupted;
    public string InterruptedAdvice => Session.InterruptedAdvice;
    public string InterruptedHeadline => Session.InterruptedHeadline;
    public RelayCommand DismissInterruptedCommand { get; }

    // ---------------------------------------------------------------- updates

    private readonly AppSettings _settings;
    private readonly IDialogService _dialogs;
    private Klemme15.Data.AvailableUpdate? _update;
    private string _updateMessage = "";
    private bool _checkingUpdate;

    /// <summary>The running version, for comparing with the newest release.</summary>
    public static System.Version CurrentVersion => typeof(MainViewModel).Assembly.GetName().Version ?? new System.Version(0, 0, 0);

    public AsyncCommand CheckUpdatesCommand { get; }
    public RelayCommand DownloadUpdateCommand { get; }
    public RelayCommand UpdateNotesCommand { get; }
    public RelayCommand SkipUpdateCommand { get; }
    public RelayCommand DismissUpdateCommand { get; }
    public RelayCommand AllowUpdateChecksCommand { get; }
    public RelayCommand DeclineUpdateChecksCommand { get; }

    /// <summary>A newer version is available: the banner with Update now, Download, What's new and Skip.</summary>
    public bool HasUpdate => _update is not null && !IsUpdating && !UpdateReady;

    // ---- installing it (SelfUpdate does the work; nothing is downloaded before Update now is pressed)

    private Klemme15.Data.StagedUpdate? _staged;
    private CancellationTokenSource? _updateDownload;
    private string? _notesUrl;

    public AsyncCommand InstallUpdateCommand { get; }
    public RelayCommand CancelUpdateCommand { get; }
    public AsyncCommand RestartForUpdateCommand { get; }

    /// <summary>Closes the window so the new version can take over (set by the desktop app).</summary>
    public Action? CloseForUpdate { get; set; }

    /// <summary>The program that would be replaced. A test sets its own.</summary>
    internal string? ProgramPath { get; set; } = Environment.ProcessPath;
    internal Func<Klemme15.Data.AvailableUpdate, string, IProgress<double>, CancellationToken, Task<Klemme15.Data.StagedUpdate>> DownloadUpdate { get; set; } =
        (update, folder, progress, ct) => Klemme15.Data.SelfUpdate.DownloadAsync(update, folder, progress, ct: ct);

    /// <summary>This Klemme15 can replace itself; if not, Download opens the browser as before.</summary>
    public bool CanInstallUpdate => HasUpdate && _canReplace;
    public bool OnlyDownload => HasUpdate && !_canReplace;
    private bool _canReplace;
    public bool IsUpdating => _updateDownload is not null;
    public bool UpdateReady => _staged is not null;
    public bool HasUpdateNotes => HasUpdate || UpdateReady || _notesUrl is not null;

    private async Task InstallUpdateAsync()
    {
        if (_update is not { } update || IsUpdating || ProgramPath is not { } exe) return;
        using var cancel = _updateDownload = new CancellationTokenSource();
        var name = update.Tag;
        SetUpdate(update, Tr.F("main.updateDownloading", name, 0));
        // Late progress must not write over the result.
        var progress = new UiProgress<double>(p => { if (_updateDownload == cancel) SetUpdate(update, Tr.F("main.updateDownloading", name, (int)(p * 100))); });
        var message = "";
        try
        {
            _staged = await Task.Run(() => DownloadUpdate(update, Path.GetDirectoryName(exe)!, progress, cancel.Token));
            message = Tr.F("main.updateReady", name);
        }
        catch (OperationCanceledException) { message = Tr.F("main.updateAvailable", name, CurrentVersion.ToString(3)); }
        catch (Klemme15.Data.UpdateException e)
        {
            message = e.Problem switch
            {
                Klemme15.Data.UpdateProblem.Download => Tr.Get("main.updateNoDownload"),
                Klemme15.Data.UpdateProblem.Checksum => Tr.Get("main.updateBadFile"),
                _ => Tr.Get("main.updateNoFolder"),
            };
            _canReplace &= e.Problem == Klemme15.Data.UpdateProblem.Download;   // trying again helps only there
        }
        finally
        {
            _updateDownload = null;
            OnUi(() => SetUpdate(update, message));
        }
    }

    private async Task RestartForUpdateAsync()
    {
        if (_staged is not { } staged || _update is not { } update) return;
        if (CableInUse) { SetUpdate(update, Tr.F("main.updateBusy", update.Tag)); return; }
        if ((Session.IsConnected || Live.IsRecording || Analyse.HasData)
            && (!await _dialogs.ConfirmAsync(Tr.Get("main.updateTitle"), Tr.Get("main.updateText"), Tr.Get("main.updateRestart")) || CableInUse)) return;
        try
        {
            await Session.DisconnectAsync();
            staged.StartFinishing();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or Klemme15.Data.UpdateException)
        {
            // Windows or a virus scanner wouldn't start the new version. This one goes on as it is.
            _staged = null;
            staged.Dispose();
            _canReplace = false;
            SetUpdate(update, Tr.Get("main.updateFailed"));
            return;
        }
        CloseForUpdate?.Invoke();
    }

    /// <summary>The first start after an update: says that it worked, or that nothing was changed.</summary>
    public void ShowUpdateResult(bool installed)
    {
        _notesUrl = installed ? $"{Klemme15.Data.UpdateCheck.Releases}/tag/v{CurrentVersion.ToString(3)}" : null;
        SetUpdate(null, installed ? Tr.F("main.updated", CurrentVersion.ToString(3)) : Tr.Get("main.updateFailed"));
    }

    /// <summary>"Klemme15 v0.99.24 is available (you have 0.99.23)." or the result of a manual check.</summary>
    public string UpdateMessage => _updateMessage;
    public bool HasUpdateMessage => _updateMessage.Length > 0;

    /// <summary>Ask once whether to check on start (the privacy policy promises no network access unless asked).</summary>
    public bool AskUpdateChecks => _settings.CheckUpdatesOnStart is null && _settings.AcceptedNotice > 0;

    private void SetUpdate(Klemme15.Data.AvailableUpdate? update, string message)
    {
        _update = update;
        _updateMessage = message;
        foreach (var p in new[] { nameof(HasUpdate), nameof(UpdateMessage), nameof(HasUpdateMessage), nameof(CanInstallUpdate), nameof(OnlyDownload), nameof(IsUpdating), nameof(UpdateReady), nameof(HasUpdateNotes) }) Raise(p);
    }

    private void AnswerUpdateQuestion(bool yes)
    {
        _settings.CheckUpdatesOnStart = yes;
        _settings.Save();
        Raise(nameof(AskUpdateChecks));
        if (yes) _ = CheckForUpdateAsync(manual: false);
    }

    /// <summary>Shows the "newer version" banner for an update found elsewhere (the screenshot tool uses it).</summary>
    public void ShowAvailableUpdate(Klemme15.Data.AvailableUpdate update)
    {
        _canReplace = Klemme15.Data.SelfUpdate.CanReplace(ProgramPath);
        var message = Tr.F("main.updateAvailable", update.Tag, CurrentVersion.ToString(3));
        SetUpdate(update, Klemme15.Data.SelfUpdate.IsScoop(ProgramPath) ? $"{message} {Tr.Get("main.updateScoop")}" : message);
    }

    /// <summary>Raised once the first-launch notice is accepted, so the update question can appear.</summary>
    public void NoticeAccepted() => Raise(nameof(AskUpdateChecks));

    private async Task CheckForUpdateAsync(bool manual)
    {
        if (_checkingUpdate || IsUpdating || UpdateReady) return;
        _checkingUpdate = true;
        OnUi(CheckUpdatesCommand.RaiseCanExecuteChanged);
        if (manual) OnUi(() => SetUpdate(null, Tr.Get("main.checking")));
        try
        {
            var update = await Klemme15.Data.UpdateCheck.CheckAsync(CurrentVersion);
            _settings.LastUpdateCheck = DateTimeOffset.Now;
            _settings.Save();
            var current = CurrentVersion.ToString(3);
            OnUi(() =>
            {
                if (update is not null && (manual || update.Tag != _settings.SkippedUpdate))
                    ShowAvailableUpdate(update);
                else
                    SetUpdate(null, manual ? Tr.F("main.upToDate", current) : "");
            });
        }
        catch (Exception) when (!manual) { /* a quiet check on start never bothers anyone */ }
        catch (Exception)
        {
            OnUi(() => SetUpdate(null, Tr.Get("main.checkFailed")));
        }
        finally
        {
            _checkingUpdate = false;
            OnUi(CheckUpdatesCommand.RaiseCanExecuteChanged);
        }
    }

    // ---------------------------------------------------------------- who is using the cable

    /// <summary>The page running what holds the cable, when it isn't the page on screen.</summary>
    private PageViewModel? BusyPage => Session.IsWatching ? Ghost : Session.BusyWith is null ? null : Session.BusyPageKey switch
    {
        "vehicle" => Vehicle, "faults" => Faults, "readings" => Readings, "live" => Live, "tests" => Tests,
        "service" => Service, "coding" => Coding, "expert" => Expert, "ghost" => Ghost,
        // A guided test that doesn't drive a part claims the cable under its own title.
        _ => Tests.IsRunning ? Tests : null,
    };

    /// <summary>
    /// Why buttons that talk to the car are greyed out: something else holds the cable (the Ghost Hunter watching, a live
    /// recording, a test or service function still running). Hidden on the page that's running it.
    /// </summary>
    public string? CableBusy
    {
        get
        {
            var what = Session.IsWatching ? Tr.Get("main.busyGhost")
                : Session.BusyWith == "Live data" ? Tr.Get("main.busyLive")
                : Session.BusyWith == "coding" ? Tr.Get("main.busyCoding")
                : Session.BusyWith == "The quick test" ? Tr.Get("main.busyQuickTest")
                : Session.BusyWith == "Clearing faults" ? Tr.Get("main.busyClearing")
                : Session.BusyWith == "Reading the mileage" ? Tr.Get("main.busyMileage")
                : Session.BusyName is { } b ? Tr.F("main.busyOther", b) : null;
            if (what is null || BusyPage is { } page && page == _currentPage) return null;
            return Tr.F("main.busyWait", what);
        }
    }

    public bool HasCableBusy => CableBusy is not null;
    public bool CanGoToBusy => BusyPage is not null;
    private RelayCommand? _goToBusy;
    public RelayCommand GoToBusyCommand => _goToBusy ??= new(() => { if (BusyPage is { } p) CurrentPage = p; });

    private void RaiseCableBusy()
    {
        Raise(nameof(CableBusy)); Raise(nameof(HasCableBusy)); Raise(nameof(CanGoToBusy));
    }

    private string? _problem;

    /// <summary>An unexpected error, in plain words, shown in a banner until dismissed.</summary>
    public string? Problem { get => _problem; private set { if (Set(ref _problem, value)) Raise(nameof(HasProblem)); } }
    public bool HasProblem => !string.IsNullOrEmpty(_problem);
    private RelayCommand? _dismissProblem;
    public RelayCommand DismissProblemCommand => _dismissProblem ??= new(() => Problem = null);

    /// <summary>Shows a message in the problem banner (dismissable), for things to tell the user that aren't errors now.</summary>
    public void ShowNotice(string text) => OnUi(() => Problem = text);

    public void ShowProblem(Exception e)
    {
        try { Session.Log.Note($"Error: {e}"); } catch (Exception) { }
        OnUi(() => Problem = Problems.Describe(e));
    }
    public AsyncCommand CloseSnapshotCommand { get; }
    public string SnapshotBanner => Session.SnapshotBanner;
    public string SnapshotNote => Session.Snapshot?.Manifest.Note is { Length: > 0 } n ? Tr.F("main.ownerSays", n) : "";
    public bool HasSnapshotNote => SnapshotNote.Length > 0;

    /// <summary>"Dark", "Light" or "Garage" (high contrast, for daylight).</summary>
    public string Theme
    {
        get => _theme;
        set
        {
            if (!Services.AppThemes.Names.Contains(value) || !Set(ref _theme, value)) return;
            ApplyTheme();
            Settings.Theme = value;
            Settings.Save();
            Raise(nameof(IsDark));
            Raise(nameof(ThemeTip));
        }
    }

    public bool IsDark { get => _theme == "Dark"; set => Theme = value ? "Dark" : "Light"; }

    public string ThemeTip => _theme switch
    {
        "Dark" => Tr.Get("main.themeDark"),
        "Light" => Tr.Get("main.themeLight"),
        _ => Tr.Get("main.themeGarage"),
    };

    public RelayCommand ToggleThemeCommand { get; }
    public RelayCommand AboutCommand { get; }
    public RelayCommand SupportCommand { get; }
    public RelayCommand PrivacyCommand { get; }

    /// <summary>Opens "Safety, legal and transparency" in the app (set by the desktop app; elsewhere the web page opens).</summary>
    public Func<Task>? ShowNotices { get; set; }
    public RelayCommand CoffeeCommand { get; }
    public bool HasCoffee => !string.IsNullOrWhiteSpace(Services.Links.Coffee);

    public void ApplyTheme()
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = Services.AppThemes.Variant(_theme);
    }

    public string Version => $"Klemme15 {typeof(MainViewModel).Assembly.GetName().Version?.ToString(3)}";

    /// <summary>
    /// Closing the window while a job changes or drives something on the car would cut it off: ask first.
    /// True when it's fine to close.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!Session.JobRunning) return true;
        return await _dialogs.ConfirmAsync(Tr.Get("main.closeJobTitle"), Tr.F("main.closeJobText", Session.BusyName ?? ""), Tr.Get("main.closeJobConfirm"));
    }

    /// <summary>
    /// True when the app can change language now. Everything on screen is built again in the new language, so a running
    /// job is never cut off for it, and a connected car, a recording or an open log is only closed after asking.
    /// </summary>
    public async Task<bool> ConfirmLanguageSwitchAsync()
    {
        if (CableInUse) return false;
        if (!Session.IsConnected && !Live.IsRecording && !Analyse.HasData) return true;
        // Something can start using the cable while the question is open, so look again after the answer.
        return await _dialogs.ConfirmAsync(Tr.Get("main.languageTitle"), Tr.Get("main.languageText"), Tr.Get("main.languageConfirm")) && !CableInUse;
    }

    private bool CableInUse => Session.JobRunning || Session.IsWatching || Session.BusyWith is not null;

    public void Shutdown()
    {
        // A download that wasn't restarted into is thrown away; one that was started stays for the new version.
        _updateDownload?.Cancel();
        _staged?.Dispose();
        Ghost.StopWatching();
        Live.Stop();
        Readings.OnHidden();
        Readings.Recorder.Stop();
        Tests.OnHidden();
        Settings.Save();
        _ = Session.DisconnectAsync();
    }
}
