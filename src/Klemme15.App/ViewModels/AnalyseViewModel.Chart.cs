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
using Klemme15.App.Controls;
using Klemme15.Core;

namespace Klemme15.App.ViewModels;

/// <summary>A channel that can be drawn on the time chart, with a tick to show it.</summary>
public sealed class ChartChannelViewModel(LogChannel channel, Action changed) : ViewModelBase
{
    private bool _shown;
    public LogChannel Channel { get; } = channel;
    public string Name => Klemme15.Core.GhostHunter.SignalLabels.ShownColumn(Channel.Name);
    public string Label => Channel.Unit.Length > 0 ? $"{Name} ({DisplayUnits.Name(Channel.Unit)})" : Name;
    public bool IsShown { get => _shown; set { if (Set(ref _shown, value)) changed(); } }
}

/// <summary>The time chart: chosen values over time, zoomable, with a second recording laid over it to compare runs.</summary>
public sealed partial class AnalyseViewModel
{
    /// <summary>Four lines at once stay readable; a fifth tick replaces nothing, it's just not drawn.</summary>
    public const int MaxChartLines = 4;

    private DataLog? _compare;
    private string? _compareName;

    public ObservableCollection<ChartChannelViewModel> ChartChannels { get; } = [];
    public IReadOnlyList<TimeSeries> ChartSeries { get; private set; } = [];
    public string CompareTitle => _compareName is null ? "" : Tr.Get("analyse.compareTitle");
    public bool HasCompare => _compare is not null;
    public AsyncCommand CompareCommand { get; private set; } = null!;
    public RelayCommand ClearCompareCommand { get; private set; } = null!;

    /// <summary>The cursor in seconds from the start, shared with the playback slider.</summary>
    public double CursorSeconds
    {
        get => _log.Count == 0 ? 0 : (_log.Times[Math.Clamp(_position, 0, _log.Count - 1)] - _log.Times[0]).TotalSeconds;
        set { if (_log.Count > 0) Position = _log.SampleAt(_log.Times[0] + TimeSpan.FromSeconds(value)); }
    }

    private void InitChart()
    {
        CompareCommand = new AsyncCommand(CompareAsync, () => HasData, e => Status = e.Message);
        ClearCompareCommand = new RelayCommand(() =>
        {
            _compare = null;
            _compareName = null;
            RaiseChart();
        }, () => _compare is not null);
    }

    private void LoadChart()
    {
        ChartChannels.Clear();
        foreach (var c in _log.Channels.Where(c => c.HasData)) ChartChannels.Add(new ChartChannelViewModel(c, RaiseChart));
        // Start with engine speed, load and the first fuel trim, like the plots below.
        foreach (var pick in new[] { _scatterX, _mapY, _scatterY })
            if (pick is not null && ChartChannels.FirstOrDefault(c => c.Channel == pick.Channel) is { } vm && ChartChannels.Count(c => c.IsShown) < 3)
                vm.IsShown = true;
        RaiseChart();
    }

    private async Task CompareAsync()
    {
        var text = await _dialogs.OpenTextAsync(Tr.Get("analyse.compareDialog"), Tr.Get("analyse.csvFilter"), ["*.csv", "*.txt"]);
        if (text is null) return;
        var log = DataLog.Parse(text);
        if (log.Count == 0) { Status = Tr.Get("analyse.noRowsShort"); return; }
        var shared = ChartChannels.Count(c => log.Channel(c.Channel.Name)?.HasData == true);
        _compare = WithTotalTrims(log);
        _compareName = "the second recording";
        Status = shared == 0 ? Tr.Get("analyse.nothingShared") : "";
        RaiseChart();
    }

    private void RaiseChart()
    {
        var series = new List<TimeSeries>();
        var colour = 0;
        foreach (var c in ChartChannels.Where(c => c.IsShown).Take(MaxChartLines))
        {
            var other = _compare?.Channel(c.Channel.Name);
            var values = c.Channel.Samples.Concat(other?.Samples ?? []).Where(v => v is not null).Select(v => v!.Value).ToList();
            double min = values.Count > 0 ? values.Min() : 0, max = values.Count > 0 ? values.Max() : 1;
            series.Add(new TimeSeries(c.Name, DisplayUnits.Name(c.Channel.Unit), Seconds(_log), c.Channel.Samples, colour, false, min, max));
            if (other is { HasData: true } && _compare is { } compare)
                series.Add(new TimeSeries(c.Name, DisplayUnits.Name(c.Channel.Unit), Seconds(compare), other.Samples, colour, true, min, max));
            colour++;
        }
        ChartSeries = series;
        Raise(nameof(ChartSeries));
        Raise(nameof(CompareTitle));
        Raise(nameof(HasCompare));
        ClearCompareCommand.RaiseCanExecuteChanged();
    }

    private static IReadOnlyList<double> Seconds(DataLog log) =>
        log.Times.Select(t => (t - log.Times[0]).TotalSeconds).ToList();
}
