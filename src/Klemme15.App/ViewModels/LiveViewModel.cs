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
using System.Globalization;
using System.Text;
using Avalonia.Media;
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

public sealed class LiveParameterViewModel(LiveParameter parameter) : ViewModelBase
{
    private const int HistoryLength = 120;
    // In the car's own unit; converted when shown, so switching units never mixes the two.
    private readonly Queue<double> _history = new();
    private bool _isSelected;
    private string _value = "--";
    private string? _note;
    private bool _hasNumber;
    private double? _min, _max;
    private IReadOnlyList<double> _points = [];

    public LiveParameter Parameter { get; } = parameter;
    /// <summary>The name as shown. Recordings and formulas keep <see cref="LiveParameter.Name"/>, which is the same in every language.</summary>
    public string Name => CoreText.T(Parameter.Name);

    /// <summary>Whether a formula means this value: by its name as shown or as recorded.</summary>
    public bool IsCalled(string name) =>
        Parameter.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>A value the owner added (from the search here, the Readings page or the Expert page), which they can remove again.</summary>
    public bool IsAdded { get; init; }
    public RelayCommand? RemoveCommand { get; init; }
    /// <summary>The unit as shown (°F and mph in US units); recordings keep the car's own metric unit.</summary>
    public string Unit => DisplayUnits.Unit(Parameter.Unit);

    /// <summary>Why there's no number ("not reported by this engine computer"), shown small under the dash.</summary>
    public string? Note { get => _note; private set { if (Set(ref _note, value)) Raise(nameof(HasNote)); } }
    public bool HasNote => !string.IsNullOrEmpty(_note);
    public bool HasNumber { get => _hasNumber; private set => Set(ref _hasNumber, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public string Value { get => _value; private set => Set(ref _value, value); }
    public IReadOnlyList<double> Points { get => _points; private set => Set(ref _points, value); }
    public string Range => _min is null ? "" : Tr.F("live.range", Shown(_min.Value).ToString("0.#", CultureInfo.CurrentCulture), Shown(_max!.Value).ToString("0.#", CultureInfo.CurrentCulture));
    public double? Latest { get; private set; }

    /// <summary>What a healthy car shows for this value (from a cited source), most specific first; empty when not known.</summary>
    public IReadOnlyList<Klemme15.Data.NormalValue> Normal { get; set; } = [];
    public bool HasNormal => Normal.Count > 0;

    /// <summary>"Healthy, engine warm at idle: 700-800 rpm", one line per condition, in the units shown.</summary>
    public string NormalText => string.Join("\n", Normal.Select(n =>
    {
        var (low, unit) = (DisplayUnits.Convert(n.Low, n.Unit).Value, DisplayUnits.Unit(n.Unit));
        var lo = low.ToString("0.##", CultureInfo.CurrentCulture);
        var range = n.High is { } h
            ? $"{lo}\u2013{DisplayUnits.Convert(h, n.Unit).Value.ToString("0.##", CultureInfo.CurrentCulture)} {unit}"
            : Tr.F("live.atLeast", $"{lo} {unit}");
        return Tr.F("live.normal", n.When, range.TrimEnd());
    }));

    public string NormalSources => Tr.F("live.normalSource", string.Join("\n", Normal.Select(n => n.Source).Distinct()));

    private double Shown(double raw) => DisplayUnits.Convert(raw, Parameter.Unit).Value;

    private static string Text(double d) => d.ToString(Math.Abs(d) >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture);

    /// <summary>Shows what's already here in the units just chosen.</summary>
    public void UnitsChanged()
    {
        if (Latest is { } raw) Value = Text(Shown(raw));
        Points = _history.Select(Shown).ToArray();
        Raise(nameof(Unit));
        Raise(nameof(Range));
        Raise(nameof(NormalText));
    }

    public void Update(LiveValue v)
    {
        Value = v.Value is { } raw ? Text(Shown(raw)) : "--";
        HasNumber = v.Value is not null;
        Note = v.Value is null ? v.Text : null;
        Latest = v.Value;
        if (v.Value is not { } x) return;
        _min = _min is null ? x : Math.Min(_min.Value, x);
        _max = _max is null ? x : Math.Max(_max.Value, x);
        _history.Enqueue(x);
        while (_history.Count > HistoryLength) _history.Dequeue();
        Points = _history.Select(Shown).ToArray();
        Raise(nameof(Range));
    }

    public void Reset()
    {
        _history.Clear();
        _min = _max = null;
        Latest = null;
        Points = [];
        Value = "--";
        HasNumber = false;
        Note = null;
        Raise(nameof(Range));
    }
}

/// <summary>One value the search found, with a button to add it to the list or take it off again.</summary>
public sealed class FoundValueViewModel : ViewModelBase
{
    private readonly Func<string, bool> _isAdded;
    private bool _busy;

    public FoundValueViewModel(FoundValue found, Func<string, bool> isAdded, Func<FoundValueViewModel, Task> add, Action<string> remove)
    {
        Found = found;
        _isAdded = isAdded;
        AddCommand = new AsyncCommand(async () =>
        {
            IsBusy = true;
            try { await add(this); }
            finally { IsBusy = false; }
        }, () => !_busy && !IsAdded);
        RemoveCommand = new RelayCommand(() => { remove(Job); Refresh(); }, () => IsAdded);
    }

    public FoundValue Found { get; }
    public string Job => Found.Reading.Job;
    public string Title => Found.Title;
    public string Group => CoreText.T(Found.Group);
    public string Tooltip => Found.Reading.Comment is { } c ? $"{Job}: {c}" : Job;
    public bool IsAdded => _isAdded(Job);
    public bool IsBusy { get => _busy; private set { if (Set(ref _busy, value)) AddCommand.RaiseCanExecuteChanged(); } }
    public AsyncCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }

    public void Refresh()
    {
        Raise(nameof(IsAdded));
        AddCommand.RaiseCanExecuteChanged();
        RemoveCommand.RaiseCanExecuteChanged();
    }
}

public sealed partial class LiveViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly IDialogService _dialogs;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _cts;
    private bool _running;
    private string _rate = "";
    private string? _error;
    private StringBuilder? _recording;

    /// <summary>The recording's columns, fixed when it starts, so every row lines up with the header.</summary>
    private List<LiveParameterViewModel> _columns = [];

    /// <summary>When the recording started: its time column counts seconds from here, so a drive past midnight doesn't jump back.</summary>
    private DateTime _recordingStarted;

    /// <summary>
    /// Writes the header once per recording. Stopping and starting again keeps the same columns (blank for values no longer
    /// ticked): a second header in the same file would label the later rows wrongly on the Analyse page.
    /// </summary>
    private void StartColumns()
    {
        if (_recording is not { Length: 0 }) return;
        _columns = Selected.ToList();
        Row("time," + string.Join(",", _columns.Select(p => $"\"{p.Parameter.Name} ({p.Parameter.Unit})\"")));
    }

    /// <summary>A copy of the recording on disk while it runs, so a crash or a flat laptop battery doesn't lose it.</summary>
    private RecordingAutosave? _autosave;
    private string? _recovered = RecordingAutosave.Leftovers(RecordingAutosave.DefaultFolder).FirstOrDefault();

    private void Row(string line)
    {
        _recording?.AppendLine(line);
        _autosave?.AppendLine(line);
    }

    /// <summary>A recording from a session that ended without saving it.</summary>
    public bool HasRecovered => _recovered is not null;
    public string RecoveredText => _recovered is { } file
        ? Tr.F("live.recovered", RecordingAutosave.When(file))
        : "";
    public RelayCommand OpenRecoveredCommand { get; }
    public RelayCommand DiscardRecoveredCommand { get; }

    private void ForgetRecovered(bool delete)
    {
        if (delete)
            foreach (var file in RecordingAutosave.Leftovers(RecordingAutosave.DefaultFolder, _autosave?.Path))
                try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _recovered = null;
        Raise(nameof(HasRecovered));
        Raise(nameof(RecoveredText));
    }

    /// <summary>The recording that was saved last, until a new one starts.</summary>
    private string? _saved;

    /// <summary>Hands the current recording's CSV text to the Analyse page.</summary>
    public Action<string>? AnalyseRecording { get; set; }

    public LiveViewModel(SessionState session, IDialogService dialogs, AppSettings settings)
    {
        _session = session;
        _dialogs = dialogs;
        _settings = settings;
        InitTools();
        StartCommand = new AsyncCommand(RunAsync, () => _session.IsConnected && !_session.IsWatching && _session.BusyWith is null && !_running && Parameters.Any(p => p.IsSelected), e => Error = e is IOException or TimeoutException or UnauthorizedAccessException
            ? Tr.F("live.connectionLost", e.Message)
            : e.Message);
        StopCommand = new RelayCommand(Stop, () => _running);
        RecordCommand = new RelayCommand(() =>
        {
            _recording = new StringBuilder();
            _saved = null;
            _recordingStarted = DateTime.UtcNow;
            try { _autosave = new RecordingAutosave(RecordingAutosave.DefaultFolder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _autosave = null; }   // record in memory only
            if (_running) StartColumns();
            Raise(nameof(IsRecording));
            RaiseCommands();
        }, () => _recording is null);
        SaveRecordingCommand = new AsyncCommand(SaveRecordingAsync, () => _recording is not null, e => Error = Problems.Describe(e));
        AnalyseCommand = new RelayCommand(() => { if ((_recording?.ToString() ?? _saved) is { } csv) AnalyseRecording?.Invoke(csv); },
            () => (_recording is not null || _saved is not null) && AnalyseRecording is not null);
        OpenRecoveredCommand = new RelayCommand(() =>
        {
            if (_recovered is not { } file) return;
            try { AnalyseRecording?.Invoke(File.ReadAllText(file)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Error = Tr.F("live.openFailed", e.Message); }
        });
        DiscardRecoveredCommand = new RelayCommand(() => ForgetRecovered(delete: true));
        _session.UnitsChanged += () => OnUi(() => { foreach (var p in Parameters) p.UnitsChanged(); });
        _session.PropertyChanged += (_, e) =>
        {
            // A new car or a lost cable: LoadParameters stops a running live session first, as the Ghost Hunter does.
            if (e.PropertyName == nameof(SessionState.Backend)) OnUi(() => { _catalog = null; Found.Clear(); FindStatus = ""; LoadParameters(); });
            // The engine computer named its version a moment after connecting: other values can be offered now. A live
            // session someone already started goes on with what it has.
            if (e.PropertyName == nameof(SessionState.Readings)) OnUi(() => { _catalog = null; if (!_running) LoadParameters(); });
            if (e.PropertyName is nameof(SessionState.IsWatching) or nameof(SessionState.BusyWith)) OnUi(StartCommand.RaiseCanExecuteChanged);
        };
    }

    public override string Title => Tr.Get("main.page.live");
    public override Geometry Icon => Icons.Live;

    public ObservableCollection<LiveParameterViewModel> Parameters { get; } = [];
    public IEnumerable<LiveParameterViewModel> Selected => Parameters.Where(p => p.IsSelected);
    public bool IsRunning { get => _running; private set { if (Set(ref _running, value)) RaiseCommands(); } }
    public bool IsRecording => _recording is not null;
    public string Rate { get => _rate; private set => Set(ref _rate, value); }
    public bool HasParameters => Parameters.Count > 0;
    public string EmptyText => _session.IsSnapshot ? Tr.Get("live.empty.snapshot")
        : _session.IsConnected
        ? Tr.Get("live.empty.noValues")
        : Tr.Get("live.empty.notConnected");

    public string? Error
    {
        get => _error;
        set { if (Set(ref _error, value)) Raise(nameof(HasError)); }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    public AsyncCommand StartCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand RecordCommand { get; }
    public AsyncCommand SaveRecordingCommand { get; }
    public RelayCommand AnalyseCommand { get; }

    /// <summary>
    /// Leaving the page pauses live data (unless it's recording), so the quick test, readings and service functions
    /// have the bus to themselves: on a real E90, background polling doubled the quick test's time.
    /// </summary>
    public override void OnHidden()
    {
        if (_recording is null) Stop();
    }

    public override void OnShown()
    {
        if (Parameters.Count == 0) LoadParameters();
        else AddFavorites();   // values added on the Readings or Expert page since
        Raise(nameof(CanFind));
        Raise(nameof(FindHint));
        Raise(nameof(EmptyText));
        StartCommand.RaiseCanExecuteChanged();
    }

    public void Stop() => _cts?.Cancel();

    private EcuDefinition? Engine => _session.Vehicle?.Modules.FirstOrDefault(m => m.IsEngine);

    private void LoadParameters()
    {
        Stop();
        foreach (var p in Parameters) p.PropertyChanged -= OnParameterChanged;
        Parameters.Clear();
        if (_session.Backend is { } backend && Engine is { } engine)
        {
            var defaults = new HashSet<string> { "rpm", "coolant", "iat", "load", "stft1", "ltft1", "voltage", "speed" };
            var added = _settings.LiveFavorites.Select(f => f.Source).ToHashSet(StringComparer.Ordinal);
            foreach (var p in backend.GetLiveParameters(engine))
                Track(added.Contains(p.Source) ? Added(p) : new LiveParameterViewModel(p),
                    defaults.Contains(p.Id) || p.Source.StartsWith("ediabas:", StringComparison.Ordinal)
                    || p.Source.StartsWith("ds2:", StringComparison.Ordinal));   // an E46-era engine's own values, in case it doesn't answer OBD-II
            AddFavorites();
            AddWideband();
            AddFormulas();
        }
        Raise(nameof(HasParameters));
        Raise(nameof(Selected));
        Raise(nameof(EmptyText));
        Raise(nameof(CanFind));
        Raise(nameof(FindHint));
        StartCommand.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// Takes values off the list that the engine computer turned out not to have, so none sits there empty. Which ones
    /// it has is only known once it has been asked, after the list is first shown.
    /// </summary>
    private void DropUnreported(IDiagnosticBackend backend, EcuDefinition engine, IEnumerable<LiveParameterViewModel> read)
    {
        var empty = read.Where(p => p.Latest is null && !p.IsAdded && !ReadHere(p.Parameter.Source) && !PinnedReadings.IsReadingSource(p.Parameter.Source)).ToList();
        if (empty.Count == 0) return;
        var offered = backend.GetLiveParameters(engine).Select(p => p.Source).ToHashSet(StringComparer.Ordinal);
        var gone = empty.Where(p => !offered.Contains(p.Parameter.Source)).ToList();
        if (gone.Count == 0) return;
        foreach (var p in gone)
        {
            p.PropertyChanged -= OnParameterChanged;
            Parameters.Remove(p);
        }
        Raise(nameof(HasParameters));
        Raise(nameof(Selected));
        StartCommand.RaiseCanExecuteChanged();
    }

    private void Track(LiveParameterViewModel vm, bool selected)
    {
        vm.Normal = Klemme15.Data.NormalValues.For(vm.Parameter, _session.Model?.EngineCode);
        vm.IsSelected = selected;
        vm.PropertyChanged += OnParameterChanged;
        Parameters.Add(vm);
    }

    private LiveParameterViewModel Added(LiveParameter p) =>
        new(p) { IsAdded = true, RemoveCommand = new RelayCommand(() => Remove(p.Source)) };

    /// <summary>
    /// Adds the owner's saved values this connection can read and the list doesn't have yet: BMW-file jobs in EDIABAS
    /// mode, module readings otherwise. They start ticked, since the owner chose them.
    /// </summary>
    private void AddFavorites()
    {
        if (_session.Backend is not { } backend || Engine is null) return;
        var changed = false;
        foreach (var f in _settings.LiveFavorites)
        {
            if (Parameters.Any(p => p.Parameter.Source == f.Source) || !CanRead(backend, f.Source)) continue;
            Track(Added(f.ToParameter()), true);
            changed = true;
        }
        if (!changed) return;
        Raise(nameof(HasParameters));
        Raise(nameof(Selected));
        StartCommand.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// True when this connection reads the saved value: jobs need EDIABAS mode, and a module reading needs the same kind
    /// of readings it was added from (a value added on the demo car isn't read from a real one) and a car with that module.
    /// </summary>
    private bool CanRead(IDiagnosticBackend backend, string source)
    {
        if (source.StartsWith("ediabas:", StringComparison.Ordinal)) return backend is IJobRunner;
        return PinnedReadings.Parse(source) is { } at && Module(at.Ecu) is { } ecu && _session.Readings is { } readings
               && readings.PinSource(ecu, at.Job, at.Result) == source;
    }

    private EcuDefinition? Module(string id) =>
        _session.Vehicle?.Modules.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private void Remove(string source)
    {
        _settings.LiveFavorites.RemoveAll(f => f.Source == source);
        _settings.Save();
        foreach (var p in Parameters.Where(p => p.Parameter.Source == source).ToList())
        {
            p.PropertyChanged -= OnParameterChanged;
            Parameters.Remove(p);
        }
        foreach (var f in Found) f.Refresh();
        Raise(nameof(HasParameters));
        Raise(nameof(Selected));
        StartCommand.RaiseCanExecuteChanged();
    }

    // ------------------------------------------------------------------ finding values to add

    private IReadOnlyList<ModuleReading>? _catalog;
    private string _findText = "";
    private string _findStatus = "";
    private int _findVersion;

    /// <summary>The engine computer's readings can be searched: with the free measurement data, in EDIABAS mode, or on a demo car.</summary>
    public bool CanFind => _session.IsConnected && !_session.IsSnapshot && Engine is { } engine && _session.Readings is { } r && r.Supports(engine);

    public string FindHint => _session.IsSnapshot || !_session.IsConnected ? ""
        : CanFind ? Tr.Get("live.findHint.search")
        : _session.ObdValuesOnly
            ? Tr.Get("live.findHint.obdOnly")
        : _session.Readings is not null
            ? Tr.Get("live.findHint.unknownVersion")
            : Klemme15.BackendFactory.EdiabasAvailable ? Tr.Get("live.findHint.downloadOrEdiabas") : Tr.Get("live.findHint.download");

    public string FindText
    {
        get => _findText;
        set { if (Set(ref _findText, value ?? "")) _ = SearchAsync(); }
    }

    public string FindStatus { get => _findStatus; private set => Set(ref _findStatus, value); }
    public ObservableCollection<FoundValueViewModel> Found { get; } = [];

    private async Task SearchAsync()
    {
        var version = ++_findVersion;
        if (!CanFind || Engine is not { } engine || _session.Readings is not { } readings) return;
        if (_findText.Trim().Length < 2) { Found.Clear(); FindStatus = ""; return; }
        try
        {
            if (_catalog is null)
            {
                FindStatus = Tr.Get("live.find.looking");
                var backend = _session.Backend;
                var list = await readings.ListReadingsAsync(engine);
                if (!ReferenceEquals(_session.Backend, backend)) return;   // that list belongs to another car
                _catalog = list;
            }
        }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
        {
            FindStatus = Tr.F("live.find.listFailed", e.Message);
            return;
        }
        if (version != _findVersion) return;   // the owner kept typing
        Found.Clear();
        foreach (var f in ValueFinder.Find(_catalog, _findText))
            Found.Add(new FoundValueViewModel(f, IsAddedJob, AddAsync, RemoveJob));
        FindStatus = Found.Count == 0 ? Tr.F("live.find.nothing", _findText.Trim()) : "";
    }

    private bool IsAddedJob(string job) => Engine is { } engine && _session.Readings is { } readings
        && _settings.LiveFavorites.Any(f => PinnedOrJob(f.Source, engine, readings, job));

    /// <summary>True when a saved value comes from this reading of the engine computer.</summary>
    private static bool PinnedOrJob(string source, EcuDefinition engine, IModuleReadings readings, string job) =>
        source == readings.PinSource(engine, job, job) || source.StartsWith(readings.PinSource(engine, job, "").TrimEnd('/') + "/", StringComparison.Ordinal);

    private void RemoveJob(string job)
    {
        if (Engine is not { } engine || _session.Readings is not { } readings) return;
        foreach (var source in _settings.LiveFavorites.Select(f => f.Source).Where(s => PinnedOrJob(s, engine, readings, job)).ToList())
            Remove(source);
    }

    /// <summary>Reads the value once (for its unit, and to see the car reports it), then adds it, ticked, to the list.</summary>
    private async Task AddAsync(FoundValueViewModel found)
    {
        if (Engine is not { } engine || _session.Readings is not { } readings) return;
        Error = null;
        IReadOnlyList<ReadingValue> values;
        try { values = await readings.ReadAsync(engine, found.Job); }
        catch (Exception e) when (e is DiagnosticException or NotSupportedException or TimeoutException)
        {
            FindStatus = Tr.F("live.find.didntGive", found.Title, e.Message);
            return;
        }
        if (values.Count == 0) { FindStatus = Tr.F("live.find.didntReport", found.Title); return; }
        foreach (var v in values)
        {
            var source = readings.PinSource(engine, found.Job, v.Name);
            if (_settings.LiveFavorites.Any(f => f.Source == source)) continue;
            var name = values.Count == 1 ? found.Title : ReadingLabels.ResultLabel(v);
            _settings.LiveFavorites.Add(new AppSettings.FavoriteParameter { Id = source, Name = name, Unit = Units.Normalize(v.Unit) ?? "", Source = source });
        }
        _settings.Save();
        AddFavorites();
        found.Refresh();
        FindStatus = values.Count == 1
            ? Tr.F("live.find.addedOne", found.Title)
            : Tr.F("live.find.addedMany", values.Count, found.Title);
    }

    private void OnParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LiveParameterViewModel.IsSelected)) return;
        Raise(nameof(Selected));
        StartCommand.RaiseCanExecuteChanged();
        SavePresetCommand.RaiseCanExecuteChanged();
    }

    private string? _linkProblem;

    /// <summary>Set while the car has gone quiet (a loose or failing cable, the ignition off), so the page doesn't just look frozen.</summary>
    public string? LinkProblem
    {
        get => _linkProblem;
        private set { if (Set(ref _linkProblem, value)) Raise(nameof(HasLinkProblem)); }
    }

    public bool HasLinkProblem => _linkProblem is not null;

    /// <summary>Checks once a second while live data runs: a read that hangs never reaches the end of an update.</summary>
    private async Task WatchLinkAsync(LinkWatch watch, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(1000, ct);
                var problem = LinkText(watch.Check(DateTimeOffset.Now));
                if (problem is not null) OnUi(() => { if (!ct.IsCancellationRequested) LinkProblem = problem; });
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task RunAsync()
    {
        if (_session.Backend is not { } backend || Engine is not { } engine) return;
        Error = null;
        var selected = Selected.ToList();
        foreach (var p in selected) p.Reset();
        StartColumns();

        _cts = new CancellationTokenSource();
        IsRunning = true;
        Rate = _session.Vehicle?.Cable == "KLine" && !_session.IsDemo ? Tr.Get("live.waking") : "";
        using var bus = _session.ClaimBus("Live data");
        var watch = new LinkWatch();
        watch.Start(DateTimeOffset.Now);
        _ = WatchLinkAsync(watch, _cts.Token);
        var frames = 0;
        var started = DateTime.UtcNow;
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                // Values ticked or unticked while running take effect on the next update.
                selected = Selected.ToList();
                if (selected.Count == 0)
                {
                    // Nothing to read is not the car going quiet: keep the watch fresh so no false warning shows.
                    watch.Start(DateTimeOffset.Now);
                    await Task.Delay(200, _cts.Token);
                    continue;
                }
                var byId = selected.DistinctBy(p => p.Parameter.Id).ToDictionary(p => p.Parameter.Id);
                var tick = System.Diagnostics.Stopwatch.GetTimestamp();
                // Ticked values, plus any value a ticked formula needs (read, but not shown as ticked or recorded).
                var inputs = FormulaInputs(selected);
                foreach (var p in inputs) byId.TryAdd(p.Parameter.Id, p);
                var toRead = selected.Concat(inputs).Where(p => !ReadHere(p.Parameter.Source)).ToList();
                var fromBackend = toRead.Where(p => !PinnedReadings.IsReadingSource(p.Parameter.Source)).Select(p => p.Parameter).ToList();
                var fromReadings = toRead.Where(p => PinnedReadings.IsReadingSource(p.Parameter.Source)).Select(p => p.Parameter).ToList();
                IReadOnlyList<LiveValue> values = fromBackend.Count > 0 ? await backend.ReadLiveAsync(engine, fromBackend, _cts.Token) : [];
                if (fromReadings.Count > 0 && _session.Readings is { } readings && _session.Vehicle is { } vehicle)
                    values = [.. values, .. await PinnedReadings.ReadAsync(readings, vehicle.Modules, fromReadings, _cts.Token)];
                foreach (var v in values)
                    if (byId.TryGetValue(v.Parameter.Id, out var vm)) vm.Update(v);
                watch.Completed(values, DateTimeOffset.Now);
                DropUnreported(backend, engine, toRead);
                // The wideband and the formulas last, so a formula sees this update's values.
                foreach (var v in ReadWideband(selected.Concat(inputs)).ToList())
                    if (byId.TryGetValue(v.Parameter.Id, out var vm)) vm.Update(v);
                // A formula another one needs is worked out first (the deepest found last, so in reverse), and each
                // result is stored before the next is worked out, so a formula of a formula sees this update's value.
                foreach (var v in EvaluateFormulas(Enumerable.Reverse(inputs).Concat(selected)))
                    if (byId.TryGetValue(v.Parameter.Id, out var vm)) vm.Update(v);
                LinkProblem = LinkText(watch.Check(DateTimeOffset.Now));
                // Two modules can both report "Battery voltage (V)": the first one ticked keeps the column.
                var shown = new Dictionary<string, double?>();
                foreach (var p in selected)
                    shown.TryAdd(string.IsNullOrEmpty(p.Parameter.Unit) ? p.Parameter.Name : $"{p.Parameter.Name} ({p.Parameter.Unit})", p.Latest);
                _session.LiveBuffer.Add(DateTimeOffset.Now, shown);
                // By id, not by the entry the column started with: reconnecting makes a new list of values.
                if (_recording is not null)
                    Row((DateTime.UtcNow - _recordingStarted).TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                        string.Join(",", _columns.Select(p => byId.TryGetValue(p.Parameter.Id, out var now) ? now.Latest?.ToString(CultureInfo.InvariantCulture) ?? "" : "")));
                frames++;
                var seconds = (DateTime.UtcNow - started).TotalSeconds;
                if (seconds > 0) Rate = Tr.F("live.rate", (frames / seconds).ToString("0.0", CultureInfo.CurrentCulture));
                // Pace to about 25 updates a second at most. A read that already took that long (many values, a slow
                // module) goes straight on: the old fixed 50 ms pause on top of every read halved the rate for nothing.
                var took = System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(40 - took, 5, 40)), _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            LinkProblem = null;
            if (frames == 0) Rate = "";
            IsRunning = false;
            _cts.Cancel();   // a failed read ends here too: stop the link watch, or it shows a false warning later
            _cts.Dispose();
            _cts = null;
        }
    }

    private async Task SaveRecordingAsync()
    {
        if (_recording is null) return;
        var text = _recording.ToString();
        // Keep the recording until it's really saved: cancelling the dialog, or a save that fails, loses nothing.
        if (!await _dialogs.SaveTextAsync(Tr.Get("live.saveDialogTitle"), $"klemme15-live-{DateTime.Now:yyyyMMdd-HHmm}.csv", "csv", text)) return;
        _recording = null;
        _saved = text;   // Analyse still opens it, without looking for the file again
        _autosave?.Discard();   // it's saved where the owner wants it; the safety copy isn't needed any more
        _autosave = null;
        Raise(nameof(IsRecording));
        RaiseCommands();
    }

    private void RaiseCommands()
    {
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        RecordCommand.RaiseCanExecuteChanged();
        SaveRecordingCommand.RaiseCanExecuteChanged();
        AnalyseCommand.RaiseCanExecuteChanged();
    }

    /// <summary>The "car stopped answering" warning in the owner's language.</summary>
    private static string? LinkText(LinkTrouble? trouble) => trouble switch
    {
        null => null,
        { Seconds: { } seconds } => Tr.F("live.link.quiet", seconds),
        _ => Tr.Get("live.link.empty"),
    };
}
