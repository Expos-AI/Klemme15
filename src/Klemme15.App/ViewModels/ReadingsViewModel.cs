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
using Avalonia.Media;
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Data;

namespace Klemme15.App.ViewModels;

/// <summary>A module you can read from.</summary>
public sealed class ReadingModuleViewModel(EcuDefinition ecu, bool answered) : ViewModelBase
{
    private bool _isSelected;
    public EcuDefinition Ecu { get; } = ecu;
    public string Name => Ecu.Name;
    public string Address => Ecu.AddressHex;
    public bool Answered { get; } = answered;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public RelayCommand? SelectCommand { get; set; }
}

/// <summary>One value from a reading, labelled in English.</summary>
public sealed class ReadingValueViewModel : ViewModelBase
{
    private readonly Action<ReadingValueViewModel>? _pin;
    private bool _pinned;

    public ReadingValueViewModel(ReadingValue value, Action<ReadingValueViewModel>? pin)
    {
        Value = value;
        _pin = pin;
        Label = ReadingLabels.ResultLabel(value);
        PinCommand = new RelayCommand(() => _pin?.Invoke(this));
    }

    public ReadingValue Value { get; }
    public string Label { get; }
    public string Name => Value.Name;
    public string Text => Value.Number is { } raw && DisplayUnits.Convert(raw, Units.Normalize(Value.Unit)).Value is var d
        ? d.ToString(Math.Abs(d) >= 1000 ? "0" : Decimals is { } n ? "0." + new string('0', n) : "0.###", CultureInfo.CurrentCulture)
        : ReadingLabels.ValueText(Value.Text);

    /// <summary>Decimals shared by the values of one reading with the same unit, so a column of numbers lines up (0.48 and 5.00, not 5).</summary>
    public int? Decimals { get; set; }

    /// <summary>The decimals a number needs, up to three ("0.48" needs 2, "5" needs 0).</summary>
    public static int DecimalsOf(double d)
    {
        var text = Math.Abs(d).ToString("0.###", CultureInfo.InvariantCulture);
        var dot = text.IndexOf('.');
        return dot < 0 ? 0 : text.Length - dot - 1;
    }
    public string Unit => DisplayUnits.Unit(Units.Normalize(Value.Unit));
    public string? Comment => Value.Comment;
    public bool CanPin => _pin is not null && Value.Number is not null && !_pinned;
    public bool IsPinned { get => _pinned; set { Set(ref _pinned, value); Raise(nameof(CanPin)); } }
    public RelayCommand PinCommand { get; }
}

/// <summary>One status reading (a BMW job) and its latest values.</summary>
public sealed class ReadingItemViewModel : ViewModelBase
{
    private readonly Func<ReadingItemViewModel, Task> _read;
    private bool _busy, _watch;
    private string? _error;
    private string _updated = "";

    public ReadingItemViewModel(ModuleReading reading, Func<ReadingItemViewModel, Task> read, Func<bool>? busFree = null)
    {
        Reading = reading;
        _read = read;
        Title = ReadingLabels.JobTitle(reading);
        Group = ReadingLabels.GroupOf(reading);
        Note = ReadingLabels.MapNote(reading.Map);
        ReadCommand = new AsyncCommand(() => _read(this), () => !_busy && (busFree?.Invoke() ?? true));
        Values.CollectionChanged += (_, _) => Raise(nameof(HasValues));
    }

    public ModuleReading Reading { get; }
    public string Job => Reading.Job;
    public string Title { get; }
    public string Group { get; }

    /// <summary>For a value from a reading map: the car it was worked out on.</summary>
    public string? Note { get; }
    public bool HasNote => Note is not null;

    /// <summary>BMW's own description, shown as a tooltip.</summary>
    public string Tooltip => Reading.Map is { } map ? $"{Reading.Job}: {map.Observed}" : Reading.Comment is { } c ? $"{Reading.Job}: {c}" : Reading.Job;

    public ObservableCollection<ReadingValueViewModel> Values { get; } = [];
    public bool HasValues => Values.Count > 0;
    public string? Error { get => _error; set { Set(ref _error, value); Raise(nameof(HasError)); } }
    public bool HasError => _error is not null;
    public string Updated { get => _updated; set => Set(ref _updated, value); }
    public bool IsBusy { get => _busy; set { Set(ref _busy, value); ReadCommand.RaiseCanExecuteChanged(); } }

    /// <summary>Included in auto-refresh.</summary>
    public bool Watch { get => _watch; set => Set(ref _watch, value); }

    public AsyncCommand ReadCommand { get; }

    public bool Matches(string filter) =>
        filter.Length == 0
        || Title.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Job.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Group.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || CoreText.T(Group).Contains(filter, StringComparison.OrdinalIgnoreCase)
        || (Reading.Comment?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);
}

public sealed class ReadingGroupViewModel(string name, IReadOnlyList<ReadingItemViewModel> items)
{
    public string Name { get; } = name;
    public IReadOnlyList<ReadingItemViewModel> Items { get; } = items;
    public string Count => Items.Count == 1 ? Tr.Get("readings.oneReading") : Tr.F("readings.nReadings", Items.Count);
}

/// <summary>
/// Readings: every status value a module offers (sensor values, switch states, adaptation values), computed by
/// BMW's own job scripts from the user's files, read with BMW's measurement tables, or with a reading map from another
/// owner's car, grouped and labelled in English. Read-only: nothing is changed on the car.
/// </summary>
public sealed class ReadingsViewModel : PageViewModel
{
    private readonly SessionState _session;
    private readonly AppSettings _settings;
    private ReadingModuleViewModel? _module;
    private List<ReadingItemViewModel> _all = [];
    private string _filter = "";
    private string _status = "";
    private string? _error;
    private bool _loading, _autoRefresh;
    private Task _refreshLoop = Task.CompletedTask;
    private CancellationTokenSource? _cts;

    public ReadingsViewModel(SessionState session, AppSettings settings, IDialogService dialogs)
    {
        Recorder = new MapRecorderViewModel(session, dialogs);
        Recorder.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MapRecorderViewModel.IsOpen)) RaiseShown(); };
        _session = session;
        _settings = settings;
        ReadAllCommand = new AsyncCommand(ReadAllAsync, () => _session.Readings is not null && _all.Count > 0 && !_loading && CanRead);
        StopCommand = new RelayCommand(() => { _cts?.Cancel(); AutoRefresh = false; }, () => _cts is not null);
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SessionState.Backend) or nameof(SessionState.Readings)) OnUi(Reload);
            if (e.PropertyName is nameof(SessionState.BusyWith) or nameof(SessionState.IsWatching)) OnUi(BusChanged);
        };
        _session.ScanUpdated += () => OnUi(RebuildModules);
    }

    public override string Title => Tr.Get("main.page.readings");
    public override Geometry Icon => Icons.Readings;

    public ObservableCollection<ReadingModuleViewModel> Modules { get; } = [];
    public ObservableCollection<ReadingGroupViewModel> Groups { get; } = [];

    /// <summary>Records the engine computer for a new reading map, in place of the list while it's open.</summary>
    public MapRecorderViewModel Recorder { get; }
    public bool ShowsList => Available && !Recorder.IsOpen;
    public bool ShowsUnavailable => !Available && !Recorder.IsOpen;
    public bool ShowsModule => HasModule && !Recorder.IsOpen;

    private void RaiseShown()
    {
        Raise(nameof(ShowsList));
        Raise(nameof(ShowsUnavailable));
        Raise(nameof(ShowsModule));
    }

    public bool Available => _session.Readings is not null;
    public bool NotAvailable => _session.IsConnected && !Available;
    public bool NotConnected => !_session.IsConnected;

    /// <summary>What to do when readings aren't available, for this connection and this build.</summary>
    public string NotAvailableText => _session.IsSnapshot
        ? Tr.Get("readings.snapshot")
        : Tr.Get("readings.needTable")
          + (Klemme15.BackendFactory.EdiabasAvailable ? " " + Tr.Get("readings.orEdiabas") : "")
          + " " + Tr.Get("readings.liveAnyway");

    /// <summary>Readings work, but none of the modules that answered has a table yet.</summary>
    public bool NoModules => Available && Modules.Count == 0;
    public bool HasModule => _module is not null && Available;

    public string ModuleTitle => _module?.Name ?? "";
    public string VariantText => _module is null || _session.Readings?.VariantOf(_module.Ecu) is not { } v ? ""
        : _session.IsDemo ? Tr.Get("readings.demoValues")
        : _session.Readings is Klemme15.Protocols.MappedReadings native
            ? native.HasTable(_module.Ecu) ? Tr.F("readings.variantNative", v) : Tr.F("readings.variantMap", v)
            : Tr.F("readings.variantEdiabas", v);

    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value ?? "")) Regroup(); }
    }

    public string Status { get => _status; private set => Set(ref _status, value); }
    public string? Error { get => _error; private set { Set(ref _error, value); Raise(nameof(HasError)); } }
    public bool HasError => _error is not null;
    public bool IsLoading { get => _loading; private set { Set(ref _loading, value); ReadAllCommand.RaiseCanExecuteChanged(); } }

    /// <summary>Re-reads the watched readings (or every visible one if none are watched) every second.</summary>
    public bool AutoRefresh
    {
        get => _autoRefresh;
        set
        {
            // Unticking always works; ticking waits until nothing else is using the cable.
            if (value && !_autoRefresh && !BusFree) { Raise(nameof(AutoRefresh)); return; }
            if (!Set(ref _autoRefresh, value)) return;
            if (value) _refreshLoop = RefreshLoopAsync();
            else _cts?.Cancel();
        }
    }

    public AsyncCommand ReadAllCommand { get; }
    public RelayCommand StopCommand { get; }

    /// <summary>What this page holds the cable as, so live data, the quick test and the Ghost Hunter wait for it.</summary>
    private const string BusId = "Readings";

    /// <summary>Nothing else (live data, the quick test, the Ghost Hunter, this page's own reading) is using the cable.</summary>
    private bool BusFree => !_session.IsWatching && _session.BusyWith is null;

    /// <summary>A read can start: the cable is free, or only this page's own auto-refresh holds it (a read stops it first).</summary>
    private bool CanRead => BusFree || _autoRefresh && !_session.IsWatching && _session.BusyWith == BusId;

    /// <summary>Stops auto-refresh and waits until its loop has let go of the cable; true when the cable is then free.</summary>
    private async Task<bool> StopRefreshAsync()
    {
        if (_autoRefresh)
        {
            AutoRefresh = false;
            try { await _refreshLoop; } catch (Exception) { /* the loop reports its own errors */ }
        }
        return BusFree;
    }

    /// <summary>Something other than this page holds the cable: reading now would talk over it.</summary>
    public bool IsBusElsewhere => _session.IsWatching || _session.BusyWith is { } busy && busy != BusId;
    public string BusyText => _session.BusyName is { } name ? Tr.F("readings.busy", name) : "";

    private void BusChanged()
    {
        ReadAllCommand.RaiseCanExecuteChanged();
        foreach (var item in _all) item.ReadCommand.RaiseCanExecuteChanged();
        Raise(nameof(IsBusElsewhere));
        Raise(nameof(BusyText));
    }

    /// <summary>Stop talking to the module when the user leaves the page, so other pages have the bus.</summary>
    public override void OnHidden()
    {
        AutoRefresh = false;
        _cts?.Cancel();
    }

    public override void OnShown()
    {
        if (Modules.Count == 0) Reload();
    }

    /// <summary>Selects a module by id (used by "Readings" on the Faults page).</summary>
    public void ShowModule(string ecuId, string? filter = null)
    {
        if (Modules.Count == 0) Reload();
        Recorder.IsOpen = false;
        if (filter is not null) Filter = filter;
        if (Modules.FirstOrDefault(m => m.Ecu.Id == ecuId) is { } module && module != _module) Select(module);
    }

    private void Reload()
    {
        AutoRefresh = false;
        RebuildModules();
        Raise(nameof(Available));
        Raise(nameof(NotAvailable));
        Raise(nameof(NotAvailableText));
        Raise(nameof(NotConnected));
        Raise(nameof(HasModule));
        RaiseShown();
    }

    private void RebuildModules()
    {
        var keep = _module?.Ecu.Id;
        Modules.Clear();
        if (_session.Vehicle is not { } vehicle || _session.Readings is null) { Select(null); return; }

        var scan = _session.LastScan;
        bool Answered(EcuDefinition e) => scan?.Ecus.Any(r => r.Ecu.Id == e.Id && r.Status is EcuScanStatus.Ok or EcuScanStatus.Faults) ?? false;
        var readings = _session.Readings;
        var modules = vehicle.Modules
            .Where(m => (scan is null || Answered(m)) && readings!.Supports(m))
            .OrderByDescending(m => m.IsEngine).ThenBy(m => m.Category).ThenBy(m => m.Name)
            .Select(m => new ReadingModuleViewModel(m, Answered(m)))
            .ToList();
        foreach (var m in modules)
        {
            m.SelectCommand = new RelayCommand(() => Select(m));
            Modules.Add(m);
        }
        Status = scan is null ? Tr.Get("readings.tipQuickTest") : "";
        Raise(nameof(NoModules));
        Select(Modules.FirstOrDefault(m => m.Ecu.Id == keep) ?? Modules.FirstOrDefault());
    }

    private async void Select(ReadingModuleViewModel? module)
    {
        AutoRefresh = false;
        _cts?.Cancel();   // a "Read all" of the module (or car) shown before
        foreach (var m in Modules) m.IsSelected = m == module;
        _module = module;
        _all = [];
        Groups.Clear();
        Error = null;
        Raise(nameof(HasModule));
        Raise(nameof(ShowsModule));
        Raise(nameof(ModuleTitle));
        Raise(nameof(VariantText));
        if (module is null || _session.Readings is not { } readings) { IsLoading = false; return; }

        IsLoading = true;
        Status = Tr.F("readings.finding", module.Name);
        try
        {
            var list = await readings.ListReadingsAsync(module.Ecu);
            if (_module != module) return;
            _all = list.Select(r => new ReadingItemViewModel(r, item => ReadAloneAsync(module.Ecu, item), () => CanRead)).ToList();
            Regroup();
            Raise(nameof(VariantText));
            Status = _all.Count == 0
                ? Tr.F("readings.noneOffered", module.Name)
                : Tr.F("readings.listed", _all.Count);
        }
        catch (Exception e)
        {
            if (_module != module) return;
            Error = Tr.F("readings.listFailed", e.Message);
            Status = "";
        }
        finally
        {
            if (_module == module) IsLoading = false;   // else the module picked since is still loading
        }
    }

    private void Regroup()
    {
        Groups.Clear();
        var visible = _all.Where(i => i.Matches(_filter.Trim())).ToList();
        foreach (var name in ReadingLabels.GroupOrder)
        {
            var items = visible.Where(i => i.Group == name).OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (items.Count > 0) Groups.Add(new ReadingGroupViewModel(CoreText.T(name), items));
        }
    }

    /// <summary>One reading on its own (its Read button), holding the cable while it runs.</summary>
    private async Task ReadAloneAsync(EcuDefinition ecu, ReadingItemViewModel item)
    {
        if (!await StopRefreshAsync()) return;
        using var bus = _session.ClaimBus(BusId);
        await ReadOneAsync(ecu, item);
    }

    private async Task ReadOneAsync(EcuDefinition ecu, ReadingItemViewModel item, CancellationToken ct = default)
    {
        if (_session.Readings is not { } readings) return;
        item.IsBusy = true;
        try
        {
            var values = await readings.ReadAsync(ecu, item.Job, ct);
            OnUi(() => ShowValues(ecu, item, values));
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            OnUi(() => item.Error = e.Message);
        }
        finally
        {
            OnUi(() => item.IsBusy = false);
        }
    }

    private void ShowValues(EcuDefinition ecu, ReadingItemViewModel item, IReadOnlyList<ReadingValue> values)
    {
        if (_session.Readings is not { } readings) return;
        item.Values.Clear();
        foreach (var v in values)
        {
            var source = readings.PinSource(ecu, item.Job, v.Name);
            // Any reading can be watched on the Live data page: BMW-file jobs in EDIABAS mode, module readings otherwise.
            var vm = new ReadingValueViewModel(v, value => Pin(ecu, item, value)) { IsPinned = _settings.LiveFavorites.Any(f => f.Source == source) };
            item.Values.Add(vm);
        }
        // Values with the same unit in one reading get the same number of decimals, when any of them has decimals.
        foreach (var unit in item.Values.Where(v => v.Value.Number is not null).GroupBy(v => v.Unit))
        {
            var places = unit.Max(v => ReadingValueViewModel.DecimalsOf(v.Value.Number!.Value));
            if (places > 0 && unit.Count() > 1)
                foreach (var v in unit.Where(v => Math.Abs(v.Value.Number!.Value) < 1000)) v.Decimals = places;
        }
        item.Error = values.Count == 0 ? Tr.Get("readings.noValues") : null;
        item.Updated = DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    }

    private void Pin(EcuDefinition ecu, ReadingItemViewModel item, ReadingValueViewModel value)
    {
        if (_session.Readings is not { } readings) return;
        var source = readings.PinSource(ecu, item.Job, value.Name);
        if (_settings.LiveFavorites.All(f => f.Source != source))
        {
            // The car's own unit: the Live data page converts to US units itself.
            _settings.LiveFavorites.Add(new AppSettings.FavoriteParameter { Id = source, Name = value.Label, Unit = Units.Normalize(value.Value.Unit) ?? "", Source = source });
            _settings.Save();
        }
        value.IsPinned = true;
        Status = Tr.F("readings.added", value.Label);
    }

    private async Task ReadAllAsync()
    {
        if (_module is not { } module || !await StopRefreshAsync()) return;
        // Read all replaces auto-refresh rather than running beside it, so the box mustn't stay ticked.
        AutoRefresh = false;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        StopCommand.RaiseCanExecuteChanged();
        var items = Groups.SelectMany(g => g.Items).ToList();
        var done = 0;
        // Once another module is picked, the line under the title is about that one.
        void Say(string text) { if (_module == module) Status = text; }
        using var bus = _session.ClaimBus(BusId);
        try
        {
            if (_session.Readings is IBatchReadings batch)
            {
                // Many values per request: seconds instead of a minute for a whole engine computer.
                foreach (var chunk in items.Chunk(40))
                {
                    cts.Token.ThrowIfCancellationRequested();
                    Say(Tr.F("readings.readingBatch", done + chunk.Length, items.Count));
                    foreach (var i in chunk) i.IsBusy = true;
                    IReadOnlyDictionary<string, IReadOnlyList<ReadingValue>> values;
                    try { values = await batch.ReadManyAsync(module.Ecu, chunk.Select(i => i.Job).ToList(), cts.Token); }
                    finally { foreach (var i in chunk) i.IsBusy = false; }
                    foreach (var item in chunk)
                        ShowValues(module.Ecu, item, values.TryGetValue(item.Job, out var v) ? v : []);
                    done += chunk.Length;   // counted once read, so "Stopped after" says what really arrived
                }
                Say(Tr.F("readings.readDone", items.Count, DateTime.Now));
                return;
            }
            foreach (var item in items)
            {
                cts.Token.ThrowIfCancellationRequested();
                Say(Tr.F("readings.readingOne", done + 1, items.Count, item.Title));
                await ReadOneAsync(module.Ecu, item, cts.Token);
                if (!cts.IsCancellationRequested) done++;
            }
            Say(Tr.F("readings.readDone", items.Count, DateTime.Now));
        }
        catch (OperationCanceledException) { Say(Tr.F("readings.stopped", done)); }
        finally
        {
            if (_cts == cts) _cts = null;
            StopCommand.RaiseCanExecuteChanged();
        }
    }

    private async Task RefreshLoopAsync()
    {
        if (_module is not { } module) { AutoRefresh = false; return; }
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        StopCommand.RaiseCanExecuteChanged();
        using var bus = _session.ClaimBus(BusId);
        try
        {
            while (!cts.IsCancellationRequested && _module == module)
            {
                var watched = _all.Where(i => i.Watch).ToList();
                var items = watched.Count > 0 ? watched : Groups.SelectMany(g => g.Items).Where(i => i.HasValues).ToList();
                if (items.Count == 0) { Status = Tr.Get("readings.readFirst"); AutoRefresh = false; break; }
                foreach (var item in items) await ReadOneAsync(module.Ecu, item, cts.Token);
                Status = items.Count == 1 ? Tr.F("readings.refreshingOne", DateTime.Now) : Tr.F("readings.refreshingMany", items.Count, DateTime.Now);
                await Task.Delay(TimeSpan.FromSeconds(1), cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (_cts == cts) _cts = null;
            StopCommand.RaiseCanExecuteChanged();
        }
    }
}
