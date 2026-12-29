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

namespace Klemme15.App.ViewModels;

public enum RecorderStep { Ready, Finding, Recording, Done }

/// <summary>
/// Records what the engine computer answers during a cold start, so its values can be found and put in a reading map
/// (docs/READING-MAPS.md): the app's version of "klemme15 explore". Sends read requests only. It keeps recording when
/// another page is opened, and holds the cable meanwhile. A safety copy is written every minute, because a cold start
/// can't be repeated until the next morning.
/// </summary>
public sealed class MapRecorderViewModel : ViewModelBase
{
    public const string BusId = "Recording for a map";

    private readonly SessionState _session;
    private readonly IDialogService _dialogs;
    private CancellationTokenSource? _cts;
    private RecorderStep _step;
    private bool _open;
    private double _progress;
    private string _status = "", _now = "", _summary = "";
    private string? _hint, _csv, _name, _issue, _copy, _leftover;

    public MapRecorderViewModel(SessionState session, IDialogService dialogs)
    {
        _session = session;
        _dialogs = dialogs;
        OpenCommand = new RelayCommand(() => IsOpen = true);
        CloseCommand = new RelayCommand(() => IsOpen = false);
        StartCommand = new AsyncCommand(RunAsync, () => CanStart);
        StopCommand = new RelayCommand(Stop, () => IsRunning);
        SaveCommand = new AsyncCommand(async () => { await SaveAsync(); }, () => _csv is not null && !IsRunning);
        ShareCommand = new AsyncCommand(ShareAsync, () => CanShare && !IsRunning);
        SaveLeftoverCommand = new AsyncCommand(SaveLeftoverAsync, () => _leftover is not null);
        DeleteLeftoverCommand = new RelayCommand(() => { Delete(_leftover); FindLeftover(); }, () => _leftover is not null);
        _session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionState.Backend)) OnUi(() => { Stop(); RaiseState(); });
            if (e.PropertyName is nameof(SessionState.BusyWith) or nameof(SessionState.IsWatching)) OnUi(RaiseState);
        };
    }

    /// <summary>How long a recording takes: 15 minutes on a car, enough for a cold engine to warm up; a minute on a demo car.</summary>
    internal TimeSpan? Length { get; set; }
    private TimeSpan RecordFor => Length ?? TimeSpan.FromMinutes(_session.IsDemo ? 1 : 15);

    public static string Folder => AppFolder.In("recordings", "maps");

    private EcuDefinition? Engine => _session.Vehicle?.Modules.FirstOrDefault(m => m.IsEngine);

    // ---------------------------------------------------------------- what the page shows

    public bool IsOpen
    {
        get => _open;
        set { if (Set(ref _open, value) && value) { FindLeftover(); RaiseState(); } }
    }

    /// <summary>There's a car to record. Whether it can be done on this one is in <see cref="Unavailable"/>.</summary>
    public bool IsOffered => _session.IsConnected && !_session.IsSnapshot && !_session.IsReplay && Engine is not null;

    /// <summary>Why this car can't be recorded, or null when it can.</summary>
    public string? Unavailable =>
        !IsOffered ? Tr.Get("readings.rec.connectFirst")
        : _session.Backend is not IRawRequests ? Tr.Get("readings.rec.notEdiabas")
        : Engine!.Protocol != BusProtocol.BmwFast ? Tr.Get("readings.rec.notKLine")
        : null;
    public bool IsUnavailable => Unavailable is not null;
    public bool IsAvailable => Unavailable is null;

    public RecorderStep Step
    {
        get => _step;
        private set { if (Set(ref _step, value)) RaiseState(); }
    }

    public bool IsRunning => _step is RecorderStep.Finding or RecorderStep.Recording;
    public bool IsRecording => _step == RecorderStep.Recording;
    public bool IsDone => _step == RecorderStep.Done;
    public bool IsDemo => _session.IsDemo;
    public bool CanStart => IsAvailable && !IsRunning && !_session.IsWatching && _session.BusyWith is null;

    /// <summary>A recording worth sharing: from a real car, with something in it.</summary>
    public bool CanShare => IsDone && _issue is not null;
    public bool HasRecording => IsDone && _csv is not null;

    /// <summary>0 to 100, of the step that's running.</summary>
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    /// <summary>Coolant and engine speed right now, so the owner sees the recording is alive.</summary>
    public string Now { get => _now; private set => Set(ref _now, value); }
    public string? Hint { get => _hint; private set { Set(ref _hint, value); Raise(nameof(HasHint)); } }
    public bool HasHint => _hint is not null;
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    public bool HasLeftover => _leftover is not null && !IsRunning;
    public string LeftoverText => _leftover is { } file ? Tr.F("readings.rec.leftover", File.GetLastWriteTime(file)) : "";

    public RelayCommand OpenCommand { get; }
    public RelayCommand CloseCommand { get; }
    public AsyncCommand StartCommand { get; }
    public RelayCommand StopCommand { get; }
    public AsyncCommand SaveCommand { get; }
    public AsyncCommand ShareCommand { get; }
    public AsyncCommand SaveLeftoverCommand { get; }
    public RelayCommand DeleteLeftoverCommand { get; }

    private void RaiseState()
    {
        foreach (var name in new[] { nameof(IsOffered), nameof(Unavailable), nameof(IsUnavailable), nameof(IsAvailable), nameof(IsRunning), nameof(IsRecording),
                     nameof(IsDone), nameof(IsDemo), nameof(CanStart), nameof(CanShare), nameof(HasRecording), nameof(HasLeftover), nameof(LeftoverText) })
            Raise(name);
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        ShareCommand.RaiseCanExecuteChanged();
        SaveLeftoverCommand.RaiseCanExecuteChanged();
        DeleteLeftoverCommand.RaiseCanExecuteChanged();
    }

    // ---------------------------------------------------------------- recording

    /// <summary>Stops the recording. What was recorded so far is kept.</summary>
    public void Stop() => _cts?.Cancel();

    private async Task RunAsync()
    {
        if (!CanStart || Engine is not { } engine || _session.Backend is not { } backend || backend is not IRawRequests raw || _session.Vehicle is not { } vehicle) return;
        var cts = _cts = new CancellationTokenSource();
        var demo = _session.IsDemo;
        var identity = _session.IdentityOf(engine);
        var variant = _session.SettledVariant(engine);
        var known = backend.GetLiveParameters(engine).Where(p => p.Id is "coolant" or "rpm" or "iat").ToList();
        var length = RecordFor;
        var run = new ExploreRun(
            (request, ct) => raw.RequestAsync(engine, request, ct),
            async ct => known.Count == 0 ? new Dictionary<string, double>()
                : (await backend.ReadLiveAsync(engine, known, ct)).Where(v => v.Value is not null).ToDictionary(v => v.Parameter.Id, v => v.Value!.Value),
            _session.LastScan?.Vin);
        var about = ExploreRun.About(Version, vehicle.Id, _session.Model?.Name, engine, variant, identity, demo);
        _csv = _issue = _copy = null;
        _name = ExploreRun.FileName(engine, DateTime.Now, demo);
        Summary = Now = "";
        Hint = null;
        Progress = 0;
        Status = Tr.F("readings.rec.finding", 0, 0);
        Step = RecorderStep.Finding;

        using var bus = _session.ClaimBus(BusId);
        using var awake = SleepGuard.Hold(Tr.Get("readings.rec.title"));
        string? failed = null;
        try
        {
            await run.FindAsync((id, found) => OnUi(() =>
            {
                Progress = 100.0 * id / ExploreRun.LastId;
                Status = Tr.F("readings.rec.finding", id * 100 / ExploreRun.LastId, found);
            }), cts.Token);
            if (run.Identifiers.Count > 0)
            {
                Step = RecorderStep.Recording;
                Progress = 0;
                Status = Tr.F("readings.rec.recording", length.TotalMinutes.ToString("0", CultureInfo.CurrentCulture), 0);
                var copied = 0.0;
                await run.RecordAsync(length, sample => OnUi(() =>
                {
                    Show(run, sample, length);
                    if (demo || sample.Seconds - copied < 60 && run.Samples.Count > 1) return;
                    copied = sample.Seconds;
                    Copy(run.ToCsv(about));
                }), cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is DiagnosticException or TimeoutException or NotSupportedException) { failed = e.Message; }
        finally
        {
            if (_cts == cts) _cts = null;
            cts.Dispose();
        }
        Finish(run, about, vehicle, engine, variant, demo, failed ?? run.Problem);
    }

    private static string Version => typeof(MapRecorderViewModel).Assembly.GetName().Version?.ToString(3) ?? "";

    private void Show(ExploreRun run, ExploreSample sample, TimeSpan length)
    {
        if (!IsRecording) return;   // a late update after it ended
        var left = length - TimeSpan.FromSeconds(sample.Seconds);
        Progress = Math.Clamp(100 * sample.Seconds / length.TotalSeconds, 0, 100);
        Status = Tr.F("readings.rec.recording", Math.Max(0, Math.Ceiling(left.TotalMinutes)).ToString("0", CultureInfo.CurrentCulture), run.Samples.Count);
        var coolant = sample.References.TryGetValue("coolant", out var c) ? DisplayUnits.Temperature(c) : "--";
        var speed = sample.References.TryGetValue("rpm", out var r) ? $"{r.ToString("0", CultureInfo.CurrentCulture)} {DisplayUnits.Name("rpm")}" : "--";
        Now = Tr.F("readings.rec.now", coolant, speed);
        var first = run.Samples[0].References;
        Hint = first.TryGetValue("coolant", out var start) && start >= 50 ? Tr.F("readings.rec.warm", DisplayUnits.Temperature(start))
            : sample.References.TryGetValue("rpm", out var now) && now < 200 && sample.Seconds > 5 ? Tr.Get("readings.rec.startEngine")
            : null;
    }

    private void Finish(ExploreRun run, string about, VehicleFamily vehicle, EcuDefinition engine, string? variant, bool demo, string? problem)
    {
        Hint = problem is null ? null : Tr.F("readings.rec.problem", problem);
        Now = "";
        if (run.Samples.Count == 0)
        {
            // Every identifier was asked and none answered: that's a result. Stopped or cut off before that isn't.
            Status = Summary = "";
            if (problem is null && run.AskedAll && run.Identifiers.Count == 0) Summary = Tr.F("readings.rec.none", engine.Name);
            Step = Summary.Length > 0 ? RecorderStep.Done : RecorderStep.Ready;
            return;
        }
        _csv = run.ToCsv(about);
        if (!demo)
        {
            Copy(_csv);
            _issue = Links.ShareRecording($"{vehicle.Id} {_session.Model?.Name}".Trim(), about, variant);
        }
        var last = TimeSpan.FromSeconds(run.Samples[^1].Seconds);
        var text = Tr.F("readings.rec.summary", run.Identifiers.Count, run.Samples.Count, Math.Max(1, Math.Round(last.TotalMinutes)).ToString("0", CultureInfo.CurrentCulture));
        var temperatures = run.Samples.Where(s => s.References.ContainsKey("coolant")).Select(s => s.References["coolant"]).ToList();
        if (temperatures.Count > 1) text += " " + Tr.F("readings.rec.coolant", DisplayUnits.Temperature(temperatures[0]), DisplayUnits.Temperature(temperatures[^1]));
        if (run.Missing >= 0.05) text += " " + Tr.F("readings.rec.missing", run.Missing.ToString("P0", CultureInfo.CurrentCulture));
        Summary = text;
        Status = "";
        Step = RecorderStep.Done;
    }

    // ---------------------------------------------------------------- files

    private async Task<bool> SaveAsync()
    {
        if (_csv is null || !await _dialogs.SaveTextAsync(Tr.Get("readings.rec.saveTitle"), _name ?? "explore", "csv", _csv)) return false;
        Delete(_copy);
        _copy = null;
        Status = Tr.Get("readings.rec.saved");
        return true;
    }

    /// <summary>Saves the file, then opens the form on GitHub to attach it. Nothing is sent from here.</summary>
    private async Task ShareAsync()
    {
        if (_issue is not { } issue || !await SaveAsync()) return;
        await _dialogs.OpenUrlAsync(issue);
        Status = Tr.Get("readings.rec.shared");
    }

    /// <summary>The safety copy in Klemme15's own folder. A full disk must not stop the recording.</summary>
    private void Copy(string csv)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, $"unsaved-{_name}.csv");
            SafeFile.Write(path, csv, overwrite: true);
            _copy = path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _session.Log.Note($"Couldn't write the recording's safety copy: {e.Message}"); }
    }

    private void FindLeftover()
    {
        try
        {
            _leftover = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "unsaved-*.csv").Where(f => f != _copy).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _leftover = null; }
        RaiseState();
    }

    private async Task SaveLeftoverAsync()
    {
        if (_leftover is not { } file) return;
        var name = Path.GetFileNameWithoutExtension(file)["unsaved-".Length..];
        if (!await _dialogs.SaveTextAsync(Tr.Get("readings.rec.saveTitle"), name, "csv", await File.ReadAllTextAsync(file))) return;
        Delete(file);
        FindLeftover();
    }

    private static void Delete(string? file)
    {
        try { if (file is not null) File.Delete(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
