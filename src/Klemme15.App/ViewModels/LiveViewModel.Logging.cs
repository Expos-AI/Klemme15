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
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Serial;

namespace Klemme15.App.ViewModels;

/// <summary>Presets, formula values and a wideband on the Live data page: the tools for logging a car properly.</summary>
public sealed partial class LiveViewModel
{
    // ------------------------------------------------------------------ presets

    public ObservableCollection<string> PresetNames { get; } = [];
    private string? _preset;
    private string _presetName = "";
    private string _toolsStatus = "";

    /// <summary>Choosing a preset ticks exactly its values (the ones this connection has).</summary>
    public string? Preset
    {
        get => _preset;
        set
        {
            if (!Set(ref _preset, value) || value is null) return;
            if (_settings.LivePresets.FirstOrDefault(p => p.Name == value) is not { } preset) return;
            var wanted = preset.Sources.ToHashSet(StringComparer.Ordinal);
            foreach (var p in Parameters) p.IsSelected = wanted.Contains(p.Parameter.Source);
            var missing = wanted.Count(s => Parameters.All(p => p.Parameter.Source != s));
            PresetName = value;
            ToolsStatus = missing == 0 ? Tr.F("live.preset.loaded", value) : Tr.F("live.preset.loadedMissing", value, missing);
            DeletePresetCommand.RaiseCanExecuteChanged();
        }
    }

    public string PresetName { get => _presetName; set { if (Set(ref _presetName, value ?? "")) SavePresetCommand.RaiseCanExecuteChanged(); } }
    public string ToolsStatus { get => _toolsStatus; private set => Set(ref _toolsStatus, value); }
    public RelayCommand SavePresetCommand { get; private set; } = null!;
    public RelayCommand DeletePresetCommand { get; private set; } = null!;

    private void InitTools()
    {
        SavePresetCommand = new RelayCommand(SavePreset, () => _presetName.Trim().Length > 0 && Parameters.Any(p => p.IsSelected));
        DeletePresetCommand = new RelayCommand(DeletePreset, () => _preset is not null);
        AddFormulaCommand = new RelayCommand(AddFormula, () => _formulaName.Trim().Length > 0 && _formulaText.Trim().Length > 0);
        ConnectWidebandCommand = new AsyncCommand(ConnectWidebandAsync, () => _wideband is null && _widebandPort is not null, e => WidebandStatus = Problems.Describe(e));
        DisconnectWidebandCommand = new AsyncCommand(DisconnectWidebandAsync, () => _wideband is not null);
        RefreshWidebandPortsCommand = new RelayCommand(RefreshWidebandPorts);
        foreach (var p in _settings.LivePresets) PresetNames.Add(p.Name);
        RefreshWidebandPorts();
        _widebandPort = _settings.WidebandPort is { } saved && WidebandPorts.Contains(saved) ? saved : null;
        _widebandBaud = _settings.WidebandBaud.ToString(CultureInfo.InvariantCulture);
        _widebandPoll = _settings.WidebandPoll;
        _widebandShows = Enum.TryParse<WidebandShows>(_settings.WidebandShows, out var shows) ? shows : WidebandShows.Detect;
        _stoich = _settings.WidebandStoichiometric.ToString(CultureInfo.InvariantCulture);
    }

    private void SavePreset()
    {
        var name = _presetName.Trim();
        var sources = Parameters.Where(p => p.IsSelected).Select(p => p.Parameter.Source).ToList();
        _settings.LivePresets.RemoveAll(p => p.Name == name);
        _settings.LivePresets.Add(new AppSettings.LivePreset { Name = name, Sources = sources });
        _settings.Save();
        if (!PresetNames.Contains(name)) PresetNames.Add(name);
        _preset = name;
        Raise(nameof(Preset));
        DeletePresetCommand.RaiseCanExecuteChanged();
        ToolsStatus = Tr.F("live.preset.saved", name, sources.Count);
    }

    private void DeletePreset()
    {
        if (_preset is not { } name) return;
        _settings.LivePresets.RemoveAll(p => p.Name == name);
        _settings.Save();
        PresetNames.Remove(name);
        _preset = null;
        Raise(nameof(Preset));
        DeletePresetCommand.RaiseCanExecuteChanged();
        ToolsStatus = Tr.F("live.preset.deleted", name);
    }

    // ------------------------------------------------------------------ formulas

    private string _formulaName = "", _formulaUnit = "", _formulaText = "";
    private readonly Dictionary<string, Formula> _formulas = new(StringComparer.Ordinal);

    public string FormulaName { get => _formulaName; set { if (Set(ref _formulaName, value ?? "")) AddFormulaCommand.RaiseCanExecuteChanged(); } }
    public string FormulaUnit { get => _formulaUnit; set => Set(ref _formulaUnit, value ?? ""); }
    public string FormulaText { get => _formulaText; set { if (Set(ref _formulaText, value ?? "")) AddFormulaCommand.RaiseCanExecuteChanged(); } }
    public RelayCommand AddFormulaCommand { get; private set; } = null!;

    private void AddFormula()
    {
        var name = _formulaName.Trim();
        Formula formula;
        try { formula = Formula.Parse(_formulaText); }
        catch (FormatException e) { ToolsStatus = e.Message; return; }
        if (Parameters.Any(p => p.IsCalled(name) && !p.Parameter.Source.StartsWith("calc:", StringComparison.Ordinal)))
        {
            ToolsStatus = Tr.F("live.formula.nameTaken", name);
            return;
        }
        var unknown = formula.References.Where(r => Parameters.All(p => !p.IsCalled(r))).ToList();
        if (unknown.Count > 0)
        {
            ToolsStatus = Tr.F("live.formula.unknown", string.Join(" " + Tr.Get("live.formula.or") + " ", unknown.Select(u => $"{{{u}}}")));
            return;
        }
        // Saved with the names recordings use, so it still works after the language is changed.
        foreach (var r in formula.References)
            if (Parameters.First(p => p.IsCalled(r)).Parameter.Name is var recorded && !recorded.Equals(r, StringComparison.OrdinalIgnoreCase))
                formula = Formula.Parse(formula.Text.Replace($"{{{r}}}", $"{{{recorded}}}", StringComparison.OrdinalIgnoreCase));
        _settings.LiveFormulas.RemoveAll(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var saved = new AppSettings.LiveFormula { Name = name, Unit = _formulaUnit.Trim(), Expression = formula.Text };
        _settings.LiveFormulas.Add(saved);
        _settings.Save();
        RemoveSource(saved.Source);
        _formulas[saved.Source] = formula;
        TrackFormula(saved, selected: true);
        FormulaName = FormulaUnit = FormulaText = "";
        ToolsStatus = Tr.F("live.formula.added", name);
    }

    private void TrackFormula(AppSettings.LiveFormula f, bool selected)
    {
        var source = f.Source;
        var vm = new LiveParameterViewModel(f.ToParameter())
        {
            IsAdded = true,
            RemoveCommand = new RelayCommand(() =>
            {
                _settings.LiveFormulas.RemoveAll(x => x.Source == source);
                _settings.Save();
                _formulas.Remove(source);
                RemoveSource(source);
            }),
        };
        Track(vm, selected);
        RaiseListChanged();
    }

    /// <summary>The owner's formulas, added after the values they read.</summary>
    private void AddFormulas()
    {
        foreach (var f in _settings.LiveFormulas)
        {
            if (Parameters.Any(p => p.Parameter.Source == f.Source)) continue;
            try { _formulas[f.Source] = Formula.Parse(f.Expression); }
            catch (FormatException) { continue; }   // a hand-edited settings file; leave it out
            TrackFormula(f, selected: false);
        }
    }

    /// <summary>
    /// Values the ticked formulas need, so they're read even when they aren't ticked themselves: car values, the wideband
    /// and other formulas (with what those need in turn), in the order found.
    /// </summary>
    private List<LiveParameterViewModel> FormulaInputs(IReadOnlyCollection<LiveParameterViewModel> selected)
    {
        var found = new List<LiveParameterViewModel>();
        var seen = new HashSet<LiveParameterViewModel>(selected);
        var pending = new Queue<LiveParameterViewModel>(selected);
        while (pending.Count > 0)
        {
            if (!_formulas.TryGetValue(pending.Dequeue().Parameter.Source, out var formula)) continue;
            var names = formula.References;
            foreach (var p in Parameters.Where(p => names.Any(p.IsCalled) && seen.Add(p)))
            {
                found.Add(p);
                pending.Enqueue(p);
            }
        }
        return found;
    }

    /// <summary>Works out every ticked formula from the latest values (in the car's own units).</summary>
    private IEnumerable<LiveValue> EvaluateFormulas(IEnumerable<LiveParameterViewModel> selected)
    {
        double? ValueOf(string name) => Parameters.FirstOrDefault(p => p.IsCalled(name))?.Latest;
        foreach (var p in selected)
            if (_formulas.TryGetValue(p.Parameter.Source, out var formula))
            {
                var value = formula.Evaluate(ValueOf);
                yield return new LiveValue(p.Parameter, value, value is null ? Tr.Get("live.formula.waiting") : null, DateTimeOffset.Now);
            }
    }

    // ------------------------------------------------------------------ wideband

    private WidebandReader? _wideband;
    private string? _widebandPort;
    private string _widebandBaud = "9600", _widebandPoll = "", _stoich = "14.7", _widebandStatus = "";
    private WidebandShows _widebandShows = WidebandShows.Detect;

    public ObservableCollection<string> WidebandPorts { get; } = [];
    /// <summary>In the order of <see cref="WidebandShows"/>.</summary>
    public IReadOnlyList<string> WidebandShowsChoices { get; } = [Tr.Get("live.wb.showsDetect"), Tr.Get("live.wb.showsAfr"), Tr.Get("live.wb.showsLambda")];
    public int WidebandShowsIndex { get => (int)_widebandShows; set { if (value >= 0) WidebandShows = (WidebandShows)value; } }
    public string? WidebandPort { get => _widebandPort; set { if (Set(ref _widebandPort, value)) ConnectWidebandCommand.RaiseCanExecuteChanged(); } }
    public string WidebandBaud { get => _widebandBaud; set => Set(ref _widebandBaud, value ?? ""); }
    public string WidebandPoll { get => _widebandPoll; set => Set(ref _widebandPoll, value ?? ""); }
    public string Stoichiometric { get => _stoich; set => Set(ref _stoich, value ?? ""); }
    public WidebandShows WidebandShows { get => _widebandShows; set => Set(ref _widebandShows, value); }
    public string WidebandStatus { get => _widebandStatus; private set => Set(ref _widebandStatus, value); }
    public bool WidebandConnected => _wideband is not null;
    public AsyncCommand ConnectWidebandCommand { get; private set; } = null!;
    public AsyncCommand DisconnectWidebandCommand { get; private set; } = null!;
    public RelayCommand RefreshWidebandPortsCommand { get; private set; } = null!;

    private void RefreshWidebandPorts()
    {
        var keep = _widebandPort;
        WidebandPorts.Clear();
        try
        {
            foreach (var p in PortDiscovery.List()) WidebandPorts.Add(p.Name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
        WidebandPort = keep is not null && WidebandPorts.Contains(keep) ? keep : null;
    }

    private async Task ConnectWidebandAsync()
    {
        if (_widebandPort is not { } port) return;
        if (_session.Port is { } carPort && carPort.Equals(port, StringComparison.OrdinalIgnoreCase))
        {
            WidebandStatus = Tr.Get("live.wb.carCable");
            return;
        }
        if (!int.TryParse(_widebandBaud, NumberStyles.Integer, CultureInfo.InvariantCulture, out var baud) || baud is < 300 or > 1_000_000)
        {
            WidebandStatus = Tr.Get("live.wb.badBaud");
            return;
        }
        if (!double.TryParse(_stoich.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var stoich) || stoich is < 5 or > 20)
        {
            WidebandStatus = Tr.Get("live.wb.badStoich");
            return;
        }
        var setup = new WidebandSetup { Port = port, BaudRate = baud, Poll = _widebandPoll.Trim(), Shows = _widebandShows, Stoichiometric = stoich };
        _wideband = await Task.Run(() => WidebandReader.Open(setup));
        _settings.WidebandPort = port;
        _settings.WidebandBaud = baud;
        _settings.WidebandPoll = setup.Poll;
        _settings.WidebandShows = _widebandShows.ToString();
        _settings.WidebandStoichiometric = stoich;
        _settings.Save();
        AddWideband();
        WidebandStatus = Tr.F("live.wb.listening", port);
        RaiseWideband();
    }

    private async Task DisconnectWidebandAsync()
    {
        if (_wideband is not { } reader) return;
        _wideband = null;
        await reader.DisposeAsync();
        RemoveSource(WidebandLine.LambdaParameter.Source);
        RemoveSource(WidebandLine.AfrParameter.Source);
        WidebandStatus = Tr.Get("live.wb.stopped");
        RaiseWideband();
    }

    private void RaiseWideband()
    {
        Raise(nameof(WidebandConnected));
        ConnectWidebandCommand.RaiseCanExecuteChanged();
        DisconnectWidebandCommand.RaiseCanExecuteChanged();
    }

    private void AddWideband()
    {
        if (_wideband is null) return;
        foreach (var p in new[] { WidebandLine.LambdaParameter, WidebandLine.AfrParameter })
            if (Parameters.All(x => x.Parameter.Source != p.Source)) Track(new LiveParameterViewModel(p), true);
        RaiseListChanged();
    }

    private IEnumerable<LiveValue> ReadWideband(IEnumerable<LiveParameterViewModel> selected)
    {
        var latest = _wideband?.Latest;
        foreach (var p in selected.Where(p => WidebandLine.IsWidebandSource(p.Parameter.Source)))
        {
            double? value = latest is { } r ? p.Parameter.Source == WidebandLine.LambdaParameter.Source ? r.Lambda : r.AirFuelRatio : null;
            yield return new LiveValue(p.Parameter, value, value is null ? Tr.Get("live.wb.noReading") : null, DateTimeOffset.Now);
        }
    }

    // ------------------------------------------------------------------ shared

    private void RemoveSource(string source)
    {
        foreach (var p in Parameters.Where(p => p.Parameter.Source == source).ToList())
        {
            p.PropertyChanged -= OnParameterChanged;
            Parameters.Remove(p);
        }
        RaiseListChanged();
    }

    private void RaiseListChanged()
    {
        Raise(nameof(HasParameters));
        Raise(nameof(Selected));
        StartCommand.RaiseCanExecuteChanged();
        SavePresetCommand?.RaiseCanExecuteChanged();
    }

    /// <summary>Sources read by the page itself rather than by the connection: formulas and the wideband.</summary>
    private static bool ReadHere(string source) => source.StartsWith("calc:", StringComparison.Ordinal) || WidebandLine.IsWidebandSource(source);
}
