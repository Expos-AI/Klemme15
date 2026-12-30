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
using Klemme15.App.Services;
using Klemme15.Core;
using Klemme15.Core.Coding;

namespace Klemme15.App.ViewModels;

/// <summary>One step of the quick-codes setup checklist.</summary>
public sealed record SetupStep(bool Done, string Title, string Detail)
{
    public bool NotDone => !Done;
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>
/// Quick codes: a guided setup that gets a module to one-click coding. Two routes, both offline and without BMW data in
/// Klemme15: (1) the user's own NCS Expert, found automatically, verified once against its latest reading; (2) teaching
/// Klemme15 from any coding tool the user already has, by reading the module before and after they change one option.
/// Either way the result is a map for this exact module that can be shared so the next owner needs no setup at all.
/// </summary>
public sealed partial class CodingViewModel
{
    private IReadOnlyList<CodingBlock>? _learnBefore;
    private CodingLearner.Learned? _learned;
    private CodingToggle? _learnOption;
    private bool _learnTurnedOn = true;
    private string _learnStatus = "";
    private string _learnChanges = "";

    public ObservableCollection<SetupStep> SetupSteps { get; } = [];
    public bool ShowSetup => SetupSteps.Count > 0;
    public string SetupHeadline { get; private set; } = "";

    public AsyncCommand VerifyLatestCommand { get; private set; } = null!;
    public AsyncCommand LearnBeforeCommand { get; private set; } = null!;
    public AsyncCommand LearnAfterCommand { get; private set; } = null!;
    public AsyncCommand LearnSaveCommand { get; private set; } = null!;
    public AsyncCommand ShareCommand { get; private set; } = null!;
    public RelayCommand OpenGuideCommand { get; private set; } = null!;
    public RelayCommand OpenBmwCommand { get; private set; } = null!;

    private void InitQuickCodes()
    {
        VerifyLatestCommand = new AsyncCommand(VerifyLatestAsync, () => CanTalk && _module is not null && LatestTrace() is not null, e => Verification = e.Message);
        LearnBeforeCommand = new AsyncCommand(LearnBeforeAsync, () => CanTalk && _learnOption is not null, e => LearnStatus = e.Message);
        LearnAfterCommand = new AsyncCommand(LearnAfterAsync, () => CanTalk && _learnBefore is not null, e => LearnStatus = e.Message);
        LearnSaveCommand = new AsyncCommand(LearnSaveAsync, () => _learned?.Entry is not null && !_busy, e => LearnStatus = e.Message);
        ShareCommand = new AsyncCommand(ShareAsync, () => ShareableEntry() is not null && !_busy, e => Status = e.Message);
        OpenGuideCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.QuickCodesGuide));
        OpenBmwCommand = new RelayCommand(() => _ = _dialogs.OpenUrlAsync(Links.BmwAftersales));
    }

    // ------------------------------------------------------------------ setup checklist

    private NcsLocator.NcsInstall? Install => NcsLocator.FromDaten(_settings.NcsFolder) ?? NcsLocator.Find();

    private (string Path, DateTime Written)? LatestTrace() => Install is { } i ? NcsLocator.LatestTrace(i) : null;

    private (CodingModuleItem? For, IReadOnlyList<CodingToggle> Options) _moduleOptions = (null, []);

    /// <summary>The same list for as long as the module stays selected: a new one would make the drop-down on the page
    /// choose again, and that throws away the reading made before the change.</summary>
    private IReadOnlyList<CodingToggle> ModuleOptions
    {
        get
        {
            if (_moduleOptions.For != _selected)
                _moduleOptions = (_selected, _selected is { } m ? CodingToggles.All.Where(t => t.Module.Equals(CodingProtocol.ShortName(m.Ecu), StringComparison.OrdinalIgnoreCase)).ToList() : []);
            return _moduleOptions.Options;
        }
    }

    private void UpdateSetup()
    {
        SetupSteps.Clear();
        SetupHeadline = "";
        if (_selected is { } m && ModuleOptions.Count > 0)
        {
            var ready = HasPresets || Toggles.Any(t => t.CanTurnOn || t.CanTurnOff);
            if (_shared is not null && _module is null)
                SetupHeadline = ready ? Tr.Get("coding.setup.readyShared") : Tr.Get("coding.setup.sharedNeedsRead");
            else
            {
                SetupHeadline = ready ? Tr.Get("coding.setup.ready") : Tr.Get("coding.setup.headline");
                var trace = LatestTrace();
                SetupSteps.Add(new(_blocks is not null, Tr.Get("coding.setup.step.read"), _blocks is null ? Tr.Get("coding.setup.step.readHint") : ""));
                SetupSteps.Add(new(_library is not null, Tr.Get("coding.setup.step.find"),
                    _library is not null ? Tr.F("coding.setup.step.found", _library.Folder)
                    : Tr.Get("coding.setup.step.findHint")));
                SetupSteps.Add(new(trace is { } t && DateTime.Now - t.Written < TimeSpan.FromHours(12), Tr.Get("coding.setup.step.ncsRead"),
                    trace is { } tr ? Tr.F("coding.setup.step.latest", tr.Written)
                    : Tr.F("coding.setup.step.ncsHowTo", NcsChassis, CodingProtocol.ShortName(m.Ecu))));
                SetupSteps.Add(new(IsVerified, Tr.Get("coding.setup.step.verify"), IsVerified ? "" : Tr.Get("coding.setup.step.verifyHint")));
                SetupSteps.Add(new(ready, Tr.Get("coding.setup.step.use"), ready ? "" : (Experimental ? "" : Tr.Get("coding.setup.step.useHint"))));
            }
        }
        Raise(nameof(SetupSteps));
        Raise(nameof(ShowSetup));
        Raise(nameof(SetupHeadline));
        Raise(nameof(HasSetupHeadline));
        Raise(nameof(LearnOptions));
        Raise(nameof(CanLearn));
        VerifyLatestCommand?.RaiseCanExecuteChanged();
        ShareCommand?.RaiseCanExecuteChanged();
        LearnBeforeCommand?.RaiseCanExecuteChanged();
    }

    public bool HasSetupHeadline => SetupHeadline.Length > 0;

    /// <summary>The NCS Expert chassis name for this family (E9x cars are listed as E89 in NCS Expert).</summary>
    private string NcsChassis => (_session.Vehicle?.Id ?? "") switch
    {
        "E9x" or "E8x" or "E89" => "E89",
        "E60" or "E60E" => "E60",
        "E70" => "E70",
        var other => other,
    };

    private async Task VerifyLatestAsync()
    {
        if (LatestTrace() is not { } t) return;
        string text;
        try { text = await File.ReadAllTextAsync(t.Path); }
        catch (IOException e) { Verification = Tr.F("coding.verify.cantRead", t.Path, e.Message); return; }
        Verification = Tr.F("coding.verify.using", t.Written);
        await VerifyWithTraceAsync(text);
        UpdateSetup();
    }

    // ------------------------------------------------------------------ teach from another tool

    public IReadOnlyList<CodingToggle> LearnOptions => ModuleOptions;
    public bool CanLearn => _selected is not null && LearnOptions.Count > 0 && _session.Backend is IRawRequests;

    public CodingToggle? LearnOption
    {
        get => _learnOption;
        set { if (Set(ref _learnOption, value)) { if (value is not null) _learnKept = null; _learnBefore = null; _learned = null; LearnChanges = ""; LearnStatus = ""; RefreshLearn(); } }
    }

    public bool LearnTurnedOn { get => _learnTurnedOn; set { if (Set(ref _learnTurnedOn, value)) Raise(nameof(LearnTurnedOff)); } }
    public bool LearnTurnedOff { get => !_learnTurnedOn; set => LearnTurnedOn = !value; }
    public string LearnStatus { get => _learnStatus; private set => Set(ref _learnStatus, value); }
    public string LearnChanges { get => _learnChanges; private set { if (Set(ref _learnChanges, value)) Raise(nameof(HasLearnChanges)); } }
    public bool HasLearnChanges => _learnChanges.Length > 0;

    /// <summary>The reading made before the change. Only one program can use the cable, so the owner disconnects here to
    /// use the other tool and connects again: the reading has to outlast that. Kept in memory only.</summary>
    private sealed record KeptReading(string EcuId, string? PartNumber, string? CodingIndex, string? Vin, CodingToggle Option, bool TurnedOn, IReadOnlyList<CodingBlock> Before);

    private KeptReading? _learnKept;

    /// <summary>Picks up the reading made before the change, when this is the same module of the same car.</summary>
    private void ResumeLearning()
    {
        if (_learnKept is not { } kept || _selected is not { } m || m.Ecu.Id != kept.EcuId || m.Identity?.PartNumber != kept.PartNumber
            || m.Identity?.CodingIndex != kept.CodingIndex || !ModuleOptions.Contains(kept.Option)) return;
        if (kept.Vin is { } was && _session.LastScan?.Vin is { } now && was != now) return;
        _learnOption = kept.Option;
        _learnBefore = kept.Before;
        LearnTurnedOn = kept.TurnedOn;
        LearnStatus = NowChangeIt();
        Raise(nameof(LearnOption));
        RefreshLearn();
    }

    private string NowChangeIt() => LearnTurnedOn ? Tr.F("coding.learn.nowTurnOn", _learnBefore!.Count, _learnOption!.ShownTitle)
        : Tr.F("coding.learn.nowTurnOff", _learnBefore!.Count, _learnOption!.ShownTitle);

    private void ResetLearning()
    {
        _learnOption = null;
        _learnBefore = null;
        _learned = null;
        LearnStatus = "";
        LearnChanges = "";
        Raise(nameof(LearnOption));
        RefreshLearn();
    }

    private void RefreshLearn()
    {
        LearnBeforeCommand?.RaiseCanExecuteChanged();
        LearnAfterCommand?.RaiseCanExecuteChanged();
        LearnSaveCommand?.RaiseCanExecuteChanged();
    }

    private async Task LearnBeforeAsync()
    {
        if (_selected is not { } m || _learnOption is null) return;
        await Busy(async () =>
        {
            LearnStatus = Tr.Get("coding.learn.readingBefore");
            _learnBefore = await CodingProtocol.DiscoverAsync(Raw, m.Ecu, new UiProgress<string>(x => LearnStatus = x));
            _learned = null;
            LearnChanges = "";
            _learnKept = new(m.Ecu.Id, m.Identity?.PartNumber, m.Identity?.CodingIndex, _session.LastScan?.Vin, _learnOption, LearnTurnedOn, _learnBefore);
            LearnStatus = NowChangeIt();
            _session.Log.Note($"Coding learn ({m.Name}): before reading, {_learnBefore.Count} blocks");
            return 0;
        });
        RefreshLearn();
    }

    private async Task LearnAfterAsync()
    {
        if (_selected is not { } m || _learnOption is null || _learnBefore is null) return;
        await Busy(async () =>
        {
            LearnStatus = Tr.Get("coding.learn.readingAfter");
            var after = await CodingProtocol.DiscoverAsync(Raw, m.Ecu, new UiProgress<string>(x => LearnStatus = x));
            _learned = CodingLearner.Learn(m.Ecu, m.Identity, _session.Vehicle?.Id ?? "", _learnOption, LearnTurnedOn, _learnBefore, after);
            LearnChanges = string.Join("\n", _learned.Changes.Select(c => c.ToString()));
            LearnStatus = _learned.Entry is null ? _learned.Message
                : Tr.F("coding.learn.confirm", _learned.Message);
            _session.Log.Note($"Coding learn ({m.Name}): {_learned.Message}");
            return 0;
        });
        RefreshLearn();
    }

    private Task LearnSaveAsync()
    {
        if (_learned?.Entry is not { } entry || _selected is not { } m) return Task.CompletedTask;
        var path = _session.Database.SaveUserCoding(entry);
        _shared = _session.Database.VerifiedCoding.For(m.Ecu, m.Identity);
        LearnStatus = Tr.F("coding.learn.saved", path, entry.PartNumber);
        _learned = null;
        _learnBefore = null;
        _learnKept = null;
        FillToggles();
        RefreshLearn();
        RebuildLibrary();
        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------ sharing

    /// <summary>The map for this module that can be shared: verified against NCS Expert now, or one saved on this computer.</summary>
    private VerifiedCoding? ShareableEntry()
    {
        if (_selected is not { } m) return null;
        if (_evidence is { } ev && IsVerified && VerifiedCodingExport.FromEvidence(m.Ecu, m.Identity, _session.Vehicle?.Id ?? "", ev) is { } fromNcs) return fromNcs;
        return _session.Database.VerifiedCoding.For(m.Ecu, m.Identity);
    }

    private async Task ShareAsync()
    {
        if (ShareableEntry() is not { } entry) return;
        var json = VerifiedCodingExport.ToJson(entry);
        await _dialogs.CopyTextAsync(json);
        await _dialogs.OpenUrlAsync(Links.ShareCodingMap($"Coding map: {entry.Module} part {entry.PartNumber} CI {entry.CodingIndex}", json));
        Status = Tr.Get("coding.shared");
    }
}
